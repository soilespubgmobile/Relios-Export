using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ReliosExport.Core;
using ReliosExport.Core.Ayarlar;

namespace ReliosExport.Arayuz;

/// <summary>
/// Yalnızca GitHub'daki arayüz taraması (--arayuz-taramasi). Ana penceredeki ayar panelinin ve x264 / NVENC /
/// FDK AAC / ön ayar pencerelerinin bütün kutularını, açılır listelerini, onay kutularını ve düğmelerini arayüzden
/// (kullanıcının değiştirdiği yoldan: kutuya yazıp Enter, listeden seçim, onay kutusu, düğmeye basma) tek tek dener:
/// <list type="bullet">
/// <item>ayar gerçekten değişiyor mu, ekranda ayarın geçerli değeri görünüyor mu;</item>
/// <item>değişiklik bir şeye yansıyor mu (FFmpeg komutu ya da satır özeti);</item>
/// <item>değişen komut FFmpeg'de gerçekten çalışıyor mu (küçük deneme videosuyla; NVENC GitHub'da yok);</item>
/// <item>uç değerler (çok büyük / çok küçük sayı) FFmpeg'i bozuyor mu, hatalı yazım ayara yazılmıyor mu, boş kutu;</item>
/// <item>pencerelerde Vazgeç hiçbir şeyi değiştirmiyor, Tamam uyguluyor ve ayar dosyasına yazılıyor mu;</item>
/// <item>"Tümünü hız ayarına bırak", ön ayar kaydet / üzerine yaz / yükle / sil, Varsayılan (onay penceresiyle);</item>
/// <item>WPF bağlama (binding) hatası var mı.</item>
/// </list>
/// Sonunda denenmemiş kutu kalmadığı denetlenir. Ayarlar her denemeden sonra eski hâline döner (o da denetlenir).
/// </summary>
internal static class ArayuzTaramasi
{
    private const string GecisAdi = "tarama-gecis";

    /// <summary>Ön ayar adı: I / ı / İ / i yok (büyük-küçük harf eşleşmesi işletim sisteminin diline bağlı olmasın).</summary>
    private const string OnAyarAdi = "Deneme ön ses";

    /// <summary>WPF bağlama iletilerini toplar; pencereler açılmadan önce kurulur.</summary>
    internal sealed class BaglamaDinleyici : TraceListener
    {
        private readonly StringBuilder _satir = new();

        public List<string> Iletiler { get; } = [];

        public override void Write(string? message) => _satir.Append(message);

        public override void WriteLine(string? message)
        {
            _satir.Append(message);
            Iletiler.Add(_satir.ToString());
            _satir.Clear();
        }
    }

    public static BaglamaDinleyici BaglamaIletileriniDinle()
    {
        var d = new BaglamaDinleyici();
        PresentationTraceSources.Refresh();
        PresentationTraceSources.DataBindingSource.Listeners.Add(d);
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Warning;
        return d;
    }

    /// <summary>Denenecek bir kutu / liste / onay kutusu: hangi pencerede, hangi ayara bağlı.</summary>
    private sealed record Denetim(FrameworkElement Oge, string Anahtar, TabItem? Sekme);

    /// <summary>Denetimin bulunduğu yer: ayarın kendisi, etkisi (komut + özet) ve FFmpeg denemesi.</summary>
    private sealed record Ortam(string Ad, Func<string> Model, Func<Task<string>> Durum, Func<Task<string?>>? Calistir);

    /// <summary>Kodlama denenmedi (NVENC: GitHub'da ekran kartı yok).</summary>
    private const string Atlandi = "\u0000atlandı";

    public static async Task<int> CalistirAsync(MainWindow w, string medya, string cikti, BaglamaDinleyici baglama, StringBuilder rapor)
    {
        var fark = 0;
        var sira = 0;
        var calisan = 0;
        var atlanan = 0;

        void Kontrol(string ad, object? beklenen, object? sonuc, bool ok)
        {
            sira++;
            rapor.AppendLine($"{(ok ? "OK  " : "FARK")} | {sira,4}. {ad} | beklenen: {beklenen} | sonuç: {sonuc}");
            if (!ok)
            {
                fark++;
            }
        }

        void Bilgi(string metin) => rapor.AppendLine("     | " + metin);

        void Durumlu(string ad, bool ok, string iyi, string kotu) => Kontrol(ad, iyi, ok ? iyi : kotu, ok);

        void Bolum(string ad) => rapor.AppendLine().AppendLine("--- " + ad);

        Directory.CreateDirectory(cikti);
        var kaynak = Path.Combine(medya, "minik.mp4");
        var gecis = Path.Combine(cikti, GecisAdi);
        rapor.AppendLine("Arayüz taraması · deneme videosu: " + kaynak);
        var media = await MediaProbe.ProbeAsync(Tools.Ffprobe, kaynak, CancellationToken.None);
        // Dışa aktarmadaki gibi kaynak kare hızının zaman çizgisi de okunur (KareIzgarasi): komutlar aynı kararla yazılır.
        media = await MediaProbe.KaynakZamaniniOku(Tools.Ffprobe, kaynak, media, CancellationToken.None);
        rapor.AppendLine($"Kaynak: {media.Width}×{media.Height} · {media.FrameRate:0.###} fps · {media.DurationSeconds:0.##} sn · ses izi {media.SesAkislari.Count} · {media.KaynakZamani?.Satir}");

        string CiktiYolu(ProfilAyarlari a) => Path.Combine(cikti, "tarama" + ArgsBuilder.Uzanti(a));

        async Task<string> Komut(ProfilAyarlari a)
        {
            var ses = await ArgsBuilder.SesSecAsync(Tools.Ffprobe, a.Ses, media, kaynak, CancellationToken.None);
            var plan = ArgsBuilder.Olustur(a, media, kaynak, ses, CiktiYolu(a), gecis, hazirVideo: a.Video.Hevc ? "HEVC.mp4" : null);
            return string.Join("\n", plan.Gecisler.Select(g => ArgsBuilder.KomutMetni(g)));
        }

        // Komutu FFmpeg'de çalıştırır (x264 ve FDK AAC GitHub'da çalışır; NVENC için ekran kartı yok: atlanır).
        // Sonuç: null = çalıştı (ya da atlandı), değilse hata yazısı.
        async Task<string?> Kodla(ProfilAyarlari a)
        {
            if (a.Video.Kodlayici is VideoKodlayici.Nvenc or VideoKodlayici.HevcNvenc)
            {
                atlanan++;
                return Atlandi;
            }

            var cikis = CiktiYolu(a);
            try
            {
                if (a.Video.Hevc || a.Video.HedefMb > 0)
                {
                    var dosya = await Exporter.ExportAsync(kaynak, cikti, Profiles.TikTok, a, null, null, default);
                    SessizSil(dosya);
                    calisan++;
                    return null;
                }
                var ses = await ArgsBuilder.SesSecAsync(Tools.Ffprobe, a.Ses, media, kaynak, CancellationToken.None);
                var plan = ArgsBuilder.Olustur(a, media, kaynak, ses, cikis, gecis);
                foreach (var g in plan.Gecisler)
                {
                    await FfmpegRunner.RunAsync(g, media.DurationSeconds, null, CancellationToken.None);
                }

                calisan++;
                return File.Exists(cikis) && new FileInfo(cikis).Length > 0 ? null : "çıktı dosyası oluşmadı";
            }
            catch (FfmpegHatasi ex)
            {
                return Kisa(ex.Message, 900);
            }
            catch (Exception ex) when (ex is InvalidOperationException or IOException or Win32Exception or ArgumentException)
            {
                return ex.GetType().Name + ": " + Kisa(ex.Message);
            }
            finally
            {
                SessizSil(cikis);
            }
        }

        async Task<string> AnaDurum()
        {
            await Bosta(w);
            var sb = new StringBuilder();
            foreach (var exp in Mantiksal(w.AyarPaneli).OfType<Expander>())
            {
                sb.Append(exp.Header).Append(" = ").Append(exp.Tag).Append('\n');
            }

            foreach (var t in w.KontrolEtiketler)
            {
                sb.Append(t.Baslik).Append(" = ").Append(t.Deger).Append(" / ").Append(t.Ayrinti).Append('\n');
            }

            return sb + await Komut(w.KontrolAyarlari);
        }

        async Task Calistir(Ortam o, string ad)
        {
            if (o.Calistir is null)
            {
                atlanan++;
                return;
            }

            var hata = await o.Calistir();
            if (hata != Atlandi)
            {
                Kontrol(ad + ": FFmpeg'de çalışıyor", "çalıştı", hata ?? "çalıştı", hata is null);
            }
        }

        var anaOrtam = new Ortam("Ana pencere", () => AyarDosyasi.Yaz(w.KontrolAyarlari), AnaDurum, () => Kodla(w.KontrolAyarlari));

        // ------------------------------------------------------------------ tek denetim denemeleri

        async Task KutuDene(TextBox tb, Ortam o, string anahtar)
        {
            var (kaynakNesne, ozellik) = Kaynak(tb.GetBindingExpression(TextBox.TextProperty));
            var tip = ozellik?.PropertyType;
            var bosOlur = tip is not null && (Nullable.GetUnderlyingType(tip) is not null || tip == typeof(string));
            var ilkMetin = tb.Text;
            var ilkModel = o.Model();
            var ilkDurum = await o.Durum();

            // 1) Geçerli bir değer: ayar değişmeli, ekranda ayarın değeri görünmeli, komuta / özete yansımalı, çalışmalı.
            string? secilen = null;
            foreach (var aday in Adaylar(anahtar, tip, ozellik?.GetValue(kaynakNesne)))
            {
                await Yaz(w, tb, aday);
                if (o.Model() != ilkModel)
                {
                    secilen = aday;
                    break;
                }
            }

            Kontrol($"{anahtar}: yazılan değer ayara geçiyor", "değişti", secilen is null ? "değişmedi" : $"{secilen} → {tb.Text}", secilen is not null);
            if (secilen is not null)
            {
                var gercek = Bicimle(ozellik?.GetValue(kaynakNesne));
                Kontrol($"{anahtar}: kutuda ayarın değeri görünüyor", gercek, tb.Text, tb.Text == gercek);
                Durumlu($"{anahtar} = {tb.Text}: komuta / özete yansıyor", await o.Durum() != ilkDurum, "farklı", "aynı");
                await Calistir(o, $"{anahtar} = {tb.Text}");
            }

            // 2) Uç değerler: ayar sınırlanır ya da kabul edilir; her durumda komut çalışmalı.
            if (tip is not null && tip != typeof(string))
            {
                foreach (var uc in new[] { "99999999", "-99999999" })
                {
                    await Yaz(w, tb, uc);
                    if (o.Model() == ilkModel)
                    {
                        Bilgi($"{anahtar} = {uc}: ayar değişmedi (kutuda {tb.Text})");
                        continue;
                    }

                    if (YavasUc(anahtar, uc))
                    {
                        Bilgi($"{anahtar} = {uc} → {tb.Text}: çok büyük görüntü, FFmpeg denemesi atlandı");
                        continue;
                    }

                    await Calistir(o, $"{anahtar} = {uc} yazılınca ({tb.Text})");
                }
            }

            // 3) Hatalı yazım ayara yazılmaz, kutuda eski değer kalır.
            await Yaz(w, tb, ilkMetin);
            var oncesi = o.Model();
            if (tip is not null && tip != typeof(string))
            {
                await Yaz(w, tb, "abc");
                Durumlu($"{anahtar}: hatalı yazım (abc) ayara yazılmıyor", o.Model() == oncesi, "aynı", "değişti");
                Kontrol($"{anahtar}: hatalı yazımdan sonra kutuda eski değer", ilkMetin, tb.Text, tb.Text == ilkMetin);
            }

            // 4) Boş kutu: değeri olmayan ayar (otomatik / varsayılan) boş kalır; zorunlu değer değişmez.
            await Yaz(w, tb, string.Empty);
            if (bosOlur)
            {
                var deger = ozellik?.GetValue(kaynakNesne);
                Kontrol($"{anahtar}: boş kutu → değer yok (otomatik)", "boş", Bicimle(deger),
                    deger is null || (deger is string s && s.Length == 0));
                await Calistir(o, $"{anahtar} boşken");
            }
            else
            {
                Kontrol($"{anahtar}: boş kutu zorunlu ayarı değiştirmiyor", ilkMetin, tb.Text, o.Model() == oncesi && tb.Text == ilkMetin);
            }

            // 5) Eski değer.
            await Yaz(w, tb, ilkMetin);
            Durumlu($"{anahtar}: eski değere dönüldü", o.Model() == ilkModel, "aynı", "farklı");
        }

        TextBox AnaKutu(string yol) =>
            Mantiksal(w.AyarPaneli).OfType<TextBox>().First(t => t.GetBindingExpression(TextBox.TextProperty)?.ParentBinding.Path.Path == yol);

        async Task ListeDene(ComboBox cb, Ortam o, string anahtar)
        {
            (int G, int Y)? ilkBoyut = anahtar.EndsWith(".Video.BoyutSecimi", StringComparison.Ordinal)
                ? (w.KontrolAyarlari.Video.Genislik, w.KontrolAyarlari.Video.Yukseklik)
                : null;
            var ilkIndeks = cb.SelectedIndex;
            var ilkModel = o.Model();
            var ilkDurum = await o.Durum();
            var etkili = 0;
            var ayni = new List<string>();
            for (var i = 0; i < cb.Items.Count; i++)
            {
                if (i == ilkIndeks)
                {
                    continue;
                }

                var ad = (cb.Items[i] as Secenek)?.Ad ?? cb.Items[i]?.ToString() ?? i.ToString(CultureInfo.InvariantCulture);
                cb.SelectedIndex = i;
                await Bosta(w);

                // Ekrandaki seçim ayarın kendisiyle aynı mı (ayardan yeniden okununca seçim değişmemeli).
                var gorunen = cb.SelectedIndex;
                cb.GetBindingExpression(Selector.SelectedValueProperty)?.UpdateTarget();
                await Bosta(w);
                Kontrol($"{anahtar} → {ad}: ekrandaki seçim ayarla aynı", gorunen, cb.SelectedIndex, cb.SelectedIndex == gorunen);
                Durumlu($"{anahtar} → {ad}: ayar değişiyor", o.Model() != ilkModel, "değişti", "değişmedi");
                if (await o.Durum() != ilkDurum)
                {
                    etkili++;
                }
                else
                {
                    ayni.Add(ad);
                }

                await Calistir(o, $"{anahtar} → {ad}");
            }

            cb.SelectedIndex = ilkIndeks;
            await Bosta(w);

            // "Özel boyut"a dönünce kutulardaki boyut korunur (son seçilen boyut kalır): kullanıcı gibi eski boyut yazılır.
            if (o.Model() != ilkModel && anahtar.EndsWith(".Video.BoyutSecimi", StringComparison.Ordinal) && ilkBoyut is { } eski)
            {
                Durumlu($"{anahtar}: Özel boyut'a dönünce liste orada kalıyor", cb.SelectedValue as string == "ozel", "Özel boyut", cb.SelectedValue?.ToString() ?? "?");
                await Yaz(w, AnaKutu("Video.Genislik"), eski.G.ToString(CultureInfo.InvariantCulture));
                await Yaz(w, AnaKutu("Video.Yukseklik"), eski.Y.ToString(CultureInfo.InvariantCulture));
            }

            Kontrol($"{anahtar}: seçenekler komuta / özete yansıyor", "en az biri", etkili + " seçenek", etkili > 0 || cb.Items.Count <= 1);
            if (ayni.Count > 0)
            {
                Bilgi($"{anahtar}: bu ortamda komutu / özeti değiştirmeyen seçenek: {string.Join(", ", ayni)}");
            }

            // İlk seçime dönünce ayar aynı olmalı; değilse en azından komut ve özet aynı (ör. "Kaynakla aynı" kare hızında
            // son seçilen sabit hız ayar dosyasında kalır ama kullanılmaz).
            var donusModel = o.Model() == ilkModel;
            var donusDurum = donusModel || await o.Durum() == ilkDurum;
            if (!donusModel && donusDurum)
            {
                Bilgi($"{anahtar}: ilk seçime dönünce kullanılmayan bir değer ayarda kaldı (komut ve özet aynı)");
            }

            Durumlu($"{anahtar}: ilk seçime dönüldü (komut ve özet eskisi gibi)", donusDurum, "aynı", "farklı");
        }

        async Task OnayDene(CheckBox ch, Ortam o, string anahtar)
        {
            var ilk = ch.IsChecked;
            var ilkModel = o.Model();
            var ilkDurum = await o.Durum();
            var durumlar = ch.IsThreeState ? new bool?[] { true, false, null } : [true, false];
            foreach (var d in durumlar.Where(x => x != ilk))
            {
                var ad = d switch { true => "açık", false => "kapalı", _ => "hız ayarına göre" };
                ch.IsChecked = d;
                await Bosta(w);
                Durumlu($"{anahtar} = {ad}: ayar değişiyor", o.Model() != ilkModel, "değişti", "değişmedi");
                Durumlu($"{anahtar} = {ad}: komuta / özete yansıyor", await o.Durum() != ilkDurum, "farklı", "aynı");
                await Calistir(o, $"{anahtar} = {ad}");
            }

            ch.IsChecked = ilk;
            await Bosta(w);
            Durumlu($"{anahtar}: ilk duruma dönüldü", o.Model() == ilkModel, "aynı", "farklı");
        }

        async Task Dene(Denetim d, Ortam o)
        {
            switch (d.Oge)
            {
                case TextBox tb:
                    await KutuDene(tb, o, d.Anahtar);
                    break;
                case ComboBox cb:
                    await ListeDene(cb, o, d.Anahtar);
                    break;
                case CheckBox ch:
                    await OnayDene(ch, o, d.Anahtar);
                    break;
            }
        }

        // Görünen ve etkin, henüz denenmemiş denetimleri dener (sekmesi varsa önce sekme seçilir).
        var denenen = new HashSet<string>(StringComparer.Ordinal);
        async Task Gecis(IReadOnlyList<Denetim> liste, Ortam o, FrameworkElement kok)
        {
            foreach (var d in liste)
            {
                if (denenen.Contains(d.Anahtar))
                {
                    continue;
                }

                if (d.Sekme is { IsSelected: false } sekme)
                {
                    sekme.IsSelected = true;
                }

                kok.UpdateLayout();
                await Bosta(w);
                if (!d.Oge.IsVisible || !d.Oge.IsEnabled)
                {
                    continue;
                }

                denenen.Add(d.Anahtar);
                await Dene(d, o);
            }
        }

        // ------------------------------------------------------------------ 1. Ana pencere: ayar paneli
        w.KontrolCiktiKlasoru(cikti);
        var anaDenetimler = Denetimler(w.AyarPaneli, "Ana");
        rapor.AppendLine($"Ana paneldeki denetim: {anaDenetimler.Count} (kutu {anaDenetimler.Count(d => d.Oge is TextBox)}, liste {anaDenetimler.Count(d => d.Oge is ComboBox)}, onay kutusu {anaDenetimler.Count(d => d.Oge is CheckBox)})");

        ProfilAyarlari Ozel(ProfilAyarlari a)
        {
            // Ölçekleme ve kırpma her zaman çalışsın (16:9 kaynak → 9:16 küçük hedef): ölçekleme ayarlarının etkisi görünür.
            a.Video.Cozunurluk = CozunurlukModu.Hedef;
            a.Video.Genislik = 180;
            a.Video.Yukseklik = 320;
            return a;
        }

        var baglamlar = new (string Ad, ExportProfileId Profil, Func<ProfilAyarlari> Hazirla)[]
        {
            ("YouTube · x264 CRF · FDK AAC CBR · 180×320 · eşitleme ve sınırlayıcı açık", ExportProfileId.YouTube, () => Ozel(Varsayilanlar.YouTube())),
            ("YouTube · x264 sabit QP", ExportProfileId.YouTube, () =>
            {
                var a = Ozel(Varsayilanlar.YouTube());
                a.Video.X264.Mod = X264Modu.SabitQp;
                return a;
            }),
            ("YouTube · x264 ortalama bit hızı", ExportProfileId.YouTube, () =>
            {
                var a = Ozel(Varsayilanlar.YouTube());
                a.Video.X264.Mod = X264Modu.OrtalamaBitHizi;
                return a;
            }),
            ("YouTube · ses WAV", ExportProfileId.YouTube, () =>
            {
                var a = Ozel(Varsayilanlar.YouTube());
                a.Ses.Kodlayici = SesKodlayici.Wav;
                return a;
            }),
            ("TikTok · x264 CRF 24 (en çok 8000 kb/s) · FDK AAC 44,1 kHz (0.23.9'un varsayılanı: \"TikTok x264 (önceki)\")", ExportProfileId.TikTok, () => Ozel(Varsayilanlar.TikTok0230())),
            ("Instagram · x264 CRF 23 (en çok 12000 kb/s) · FDK AAC 192 kb/s 48 kHz (varsayılan)", ExportProfileId.Instagram, () => Ozel(Varsayilanlar.Instagram())),
            ("TikTok · NVENC CBR · WAV (0.10.0'ın varsayılanı; GitHub'da ekran kartı yok: komut denetlenir)", ExportProfileId.TikTok, () => Ozel(Varsayilanlar.TikTokNvenc())),
            ("HEVC · işlemci · kalite ve bit derinliği", ExportProfileId.TikTok, () =>
            {
                var a = Ozel(Varsayilanlar.TikTok0230());
                a.Video.Kodlayici = VideoKodlayici.X265;
                return a;
            }),
            ("TikTok · x265 slow CRF 24 (en çok 6000 kb/s) · ileri bakış 60 · limit-sao · FDK AAC 48 kHz · iki yön (varsayılan, 0.24.0)", ExportProfileId.TikTok, () => Ozel(Varsayilanlar.TikTok())),
            ("TikTok · NVENC sabit kalite", ExportProfileId.TikTok, () =>
            {
                var a = Ozel(Varsayilanlar.TikTokNvenc());
                a.Video.Nvenc.Mod = NvencModu.SabitKalite;
                return a;
            }),
            ("TikTok · NVENC sabit QP", ExportProfileId.TikTok, () =>
            {
                var a = Ozel(Varsayilanlar.TikTokNvenc());
                a.Video.Nvenc.Mod = NvencModu.SabitQp;
                return a;
            }),
            ("TikTok · NVENC VBR", ExportProfileId.TikTok, () =>
            {
                var a = Ozel(Varsayilanlar.TikTokNvenc());
                a.Video.Nvenc.Mod = NvencModu.DegiskenBitHizi;
                return a;
            }),
        };

        async Task BaglamaGec(ExportProfileId profil, ProfilAyarlari a)
        {
            (profil switch
            {
                ExportProfileId.YouTube => w.RbYouTube,
                ExportProfileId.Instagram => w.RbInstagram,
                _ => w.RbTikTok,
            }).IsChecked = true;

            await Bosta(w);
            w.KontrolProfilYukle(a);
            w.KontrolIcinTumSatirlariAc();
            w.UpdateLayout();
            await Bosta(w);
        }

        foreach (var (ad, profil, hazirla) in baglamlar)
        {
            Bolum("Ana panel · " + ad);
            await BaglamaGec(profil, hazirla());
            await Gecis(anaDenetimler, anaOrtam, w);

            // Bu bağlamda görünen ayrıntılı ayar penceresi düğmeleri.
            if (ad.StartsWith("YouTube · x264 CRF", StringComparison.Ordinal))
            {
                await X264PenceresiniDene();
                await FdkPenceresiniDene();
            }
            else if (ad.StartsWith("TikTok · NVENC CBR", StringComparison.Ordinal))
            {
                await NvencPenceresiniDene();
            }
        }

        foreach (var kod in new[] { VideoKodlayici.X265, VideoKodlayici.HevcNvenc })
        {
            // x265 bölümü sınıfın kendi değerleriyle (hız ayarı medium): 0.23.9'un TikTok ayarı (0.24.0'ın TikTok
            // varsayılanında x265 slow; o ayrı bağlamda yüklenir).
            var a = Ozel(Varsayilanlar.TikTok0230());
            a.Video.Kodlayici = kod;
            await BaglamaGec(ExportProfileId.TikTok, a);
            foreach (bool kaydet in new[] { false, true })
            {
                var dlg = await DiyalogAc<HevcPenceresi>(w, w.BtnHevcAyrintili);
                Durumlu($"{kod} ayrıntılı ayar penceresi", dlg != null, "açıldı", "açılmadı");
                if (dlg == null) break;
                var panel = kod == VideoKodlayici.X265 ? dlg.X265Ana : dlg.HevcNvencAna;
                var liste = Denetimler(panel, kod.ToString());
                var preset = liste.Select(d => d.Oge).OfType<ComboBox>().First(c =>
                    c.GetBindingExpression(Selector.SelectedValueProperty)?.ParentBinding.Path.Path == "OnAyar");
                string yeni = kod == VideoKodlayici.X265 ? "slow" : "p7";
                preset.SelectedValue = yeni;
                await Bosta(dlg);
                Durumlu($"{kod} seçilen hız komut önizlemesinde", dlg.KomutKutusu.Text.Contains("-preset " + yeni),
                    yeni, dlg.KomutKutusu.Text);
                dlg.Sekmeler.SelectedIndex = 1;
                await Bosta(dlg);
                var detay = kod == VideoKodlayici.X265 ? dlg.X265Detay : dlg.HevcNvencDetay;
                var renk = Denetimler(detay, kod.ToString()).Select(d => d.Oge).OfType<TextBox>().First(t =>
                    t.GetBindingExpression(TextBox.TextProperty)?.ParentBinding.Path.Path == "CbQpOfseti");
                await Yaz(dlg, renk, "-2");
                var renkKomutu = kod == VideoKodlayici.X265 ? "cbqpoffs=-2" : "-qp_cb_offset -2";
                Durumlu($"{kod} renk ofseti önizlemede", dlg.KomutKutusu.Text.Contains(renkKomutu), renkKomutu, dlg.KomutKutusu.Text);
                if (kod == VideoKodlayici.X265 && !kaydet)
                {
                    // 0.24.0: "SAO'yu sınırla (limit-sao)" kutusu SAO kapalıyken (Sao false) kapalı; seçim saklanır, komuta
                    // yalnızca SAO kapalı değilken yazılır.
                    var kutular = Denetimler(detay, kod.ToString()).Select(d => d.Oge).OfType<CheckBox>().ToList();
                    CheckBox Kutu(string yol) => kutular.First(c => c.GetBindingExpression(ToggleButton.IsCheckedProperty)?.ParentBinding.Path.Path == yol);
                    var sao = Kutu("Sao");
                    var limit = Kutu("LimitSao");
                    Esit2("x265 limit-sao kutusu: SAO hız ayarınınken açık", true, limit.IsEnabled);
                    limit.IsChecked = true;
                    await Bosta(dlg);
                    Durumlu("x265 limit-sao: önizlemede limit-sao=1", dlg.KomutKutusu.Text.Contains("limit-sao=1"), "limit-sao=1", dlg.KomutKutusu.Text);
                    sao.IsChecked = false;
                    await Bosta(dlg);
                    Esit2("x265 SAO kapalı: limit-sao kutusu kapalı", false, limit.IsEnabled);
                    Esit2("x265 SAO kapalı: limit-sao seçimi saklanır", true, limit.IsChecked);
                    Durumlu("x265 SAO kapalı: önizlemede sao=0, limit-sao yok",
                        dlg.KomutKutusu.Text.Contains("sao=0") && !dlg.KomutKutusu.Text.Contains("limit-sao"), "sao=0, limit-sao yok", dlg.KomutKutusu.Text);
                    sao.IsChecked = true;
                    await Bosta(dlg);
                    Esit2("x265 SAO açık: limit-sao kutusu açık", true, limit.IsEnabled);
                    Durumlu("x265 SAO açık: önizlemede sao=1:limit-sao=1", dlg.KomutKutusu.Text.Contains("sao=1:limit-sao=1"), "sao=1:limit-sao=1", dlg.KomutKutusu.Text);
                    sao.IsChecked = null;
                    limit.IsChecked = null;
                    await Bosta(dlg);
                    Durumlu("x265 SAO ve limit-sao hız ayarının: önizlemede ikisi de yok",
                        !dlg.KomutKutusu.Text.Contains("sao="), "sao yok", dlg.KomutKutusu.Text);
                }
                Bas(Dugme(dlg, kaydet ? "Tamam" : "Vazgeç"));
                await Kapandi(w, dlg);
                Esit2($"{kod} {(kaydet ? "Tamam" : "Vazgeç")} hız ayarı", kaydet ? yeni : kod == VideoKodlayici.X265 ? "medium" : "p5",
                    w.KontrolAyarlari.Video.EtkinHevc.OnAyar);
                int? renkSonucu = kod == VideoKodlayici.X265 ? w.KontrolAyarlari.Video.X265.CbQpOfseti : w.KontrolAyarlari.Video.HevcNvenc.CbQpOfseti;
                Esit2($"{kod} renk ofseti kaydet veya vazgeç", kaydet ? "-2" : "", renkSonucu?.ToString() ?? "");
            }
        }

        Bolum("Ana panel · denenmeyen denetim kalmadı mı");
        foreach (var d in anaDenetimler.Where(x => !denenen.Contains(x.Anahtar)))
        {
            Durumlu($"{d.Anahtar}: denendi", false, "denendi", "hiçbir bağlamda görünür / etkin olmadı");
        }

        Kontrol("Ana paneldeki bütün denetimler denendi", anaDenetimler.Count, anaDenetimler.Count(d => denenen.Contains(d.Anahtar)),
            anaDenetimler.All(d => denenen.Contains(d.Anahtar)));

        // ------------------------------------------------------------------ 1b. "Özel boyut" seçimi
        Bolum("Boyut listesi: \"Özel boyut\" seçilince liste orada kalır, genişlik / yükseklik kutuları açılır");
        var yt = Varsayilanlar.YouTube();
        yt.Video.Cozunurluk = CozunurlukModu.Kaynak;
        await BaglamaGec(ExportProfileId.YouTube, yt);
        var boyutListesi = anaDenetimler.Select(d => d.Oge).OfType<ComboBox>()
            .First(c => c.GetBindingExpression(Selector.SelectedValueProperty)?.ParentBinding.Path.Path == "Video.BoyutSecimi");
        var genislikKutusu = AnaKutu("Video.Genislik");
        Esit2("Kaynakla aynı: genişlik kutusu gizli", false, genislikKutusu.IsVisible);
        boyutListesi.SelectedValue = "ozel";
        await Bosta(w);
        Esit2("Kaynakla aynı → Özel boyut: listede Özel boyut kalıyor", "ozel", boyutListesi.SelectedValue);
        Esit2("Özel boyut: genişlik kutusu görünüyor", true, genislikKutusu.IsVisible);
        await Yaz(w, genislikKutusu, "1000");
        Esit2("Özel boyut: yazılan genişlik ayara geçti", 1000, w.KontrolAyarlari.Video.Genislik);
        Esit2("Özel boyut: liste yine Özel boyut", "ozel", boyutListesi.SelectedValue);
        boyutListesi.SelectedValue = "1080x1920";
        await Bosta(w);
        Esit2("1080×1920 seçildi: kutularda 1080 × 1920", "1080×1920", $"{genislikKutusu.Text}×{AnaKutu("Video.Yukseklik").Text}");
        boyutListesi.SelectedValue = "ozel";
        await Bosta(w);
        Esit2("1080×1920 → Özel boyut: listede Özel boyut kalıyor (1080×1920'ye atlamıyor)", "ozel", boyutListesi.SelectedValue);
        Esit2("1080×1920 → Özel boyut: kutularda 1080 × 1920 kaldı", "1080×1920", $"{genislikKutusu.Text}×{AnaKutu("Video.Yukseklik").Text}");
        var hataOzel = await Kodla(w.KontrolAyarlari);
        Kontrol("Özel boyut 1080×1920: FFmpeg'de çalışıyor", "çalıştı", hataOzel ?? "çalıştı", hataOzel is null);

        // ------------------------------------------------------------------ 1c. NVENC kayıpsız (ana panel)
        await BaglamaGec(ExportProfileId.TikTok, Ozel(Varsayilanlar.TikTokNvenc()));
        await KayipsizDene("Ana panel", anaDenetimler, w, AnaDurum);

        // ------------------------------------------------------------------ 2. Kutularda Enter / Esc / odaktan çıkma
        Bolum("Kutular: Enter uygular, Esc geri alır, odaktan çıkınca uygulanır");
        await BaglamaGec(ExportProfileId.YouTube, Ozel(Varsayilanlar.YouTube()));
        var gecikmeKutusu = anaDenetimler.Select(d => d.Oge).OfType<TextBox>()
            .First(t => t.GetBindingExpression(TextBox.TextProperty)?.ParentBinding.Path.Path == "Ses.Gecikme");
        var seviyeKutusu = anaDenetimler.Select(d => d.Oge).OfType<TextBox>()
            .First(t => t.GetBindingExpression(TextBox.TextProperty)?.ParentBinding.Path.Path == "Ses.Seviye");
        gecikmeKutusu.Text = "250";
        Durumlu("Enter tuşu olayı gönderildi", Tus(gecikmeKutusu, Key.Enter), "gönderildi", "pencere yok");
        await Bosta(w);
        Esit2("Enter: gecikme ayara geçti", 250, w.KontrolAyarlari.Ses.Gecikme);
        gecikmeKutusu.Text = "777";
        Tus(gecikmeKutusu, Key.Escape);
        await Bosta(w);
        Esit2("Esc: yazılan geri alındı (kutu)", "250", gecikmeKutusu.Text);
        Esit2("Esc: ayar değişmedi", 250, w.KontrolAyarlari.Ses.Gecikme);
        gecikmeKutusu.Focus();
        gecikmeKutusu.Text = "300";
        seviyeKutusu.Focus();
        await Bosta(w);
        Esit2("Odaktan çıkınca (başka kutuya geçince) uygulandı", 300, w.KontrolAyarlari.Ses.Gecikme);
        gecikmeKutusu.Focus();
        gecikmeKutusu.Text = "12,5";
        seviyeKutusu.Focus();
        await Bosta(w);
        Esit2("Tam sayı kutusuna ondalık yazılınca ayar değişmiyor", 300, w.KontrolAyarlari.Ses.Gecikme);
        Esit2("Tam sayı kutusunda eski değer görünüyor", "300", gecikmeKutusu.Text);
        seviyeKutusu.Text = "-2,5";
        Tus(seviyeKutusu, Key.Enter);
        await Bosta(w);
        Esit2("Ondalık kutusunda virgül ondalık ayırıcı", -2.5, w.KontrolAyarlari.Ses.Seviye);
        seviyeKutusu.Text = "-3.5";
        Tus(seviyeKutusu, Key.Enter);
        await Bosta(w);
        Esit2("Ondalık kutusunda nokta da ondalık ayırıcı", -3.5, w.KontrolAyarlari.Ses.Seviye);
        Esit2("Ondalık kutusunda Türkçe virgülle görünüyor", "-3,5", seviyeKutusu.Text);

        // ------------------------------------------------------------------ 3. Varsayılan (düğme, menü, onaylar)
        await VarsayilaniDene();

        // ------------------------------------------------------------------ 4. Ön ayarlar
        await OnAyarlariDene();
        await OzelProfilDene();

        // ------------------------------------------------------------------ 5. Bağlama hataları
        Bolum("WPF bağlama (binding) iletileri");
        var sinama = new TextBlock { DataContext = new X264Ayarlari() };
        sinama.SetBinding(TextBlock.TextProperty, new Binding("BoyleBirOzellikYok"));
        w.AyarPaneli.Children.Add(sinama);
        w.UpdateLayout();
        await Bosta(w);
        w.AyarPaneli.Children.Remove(sinama);
        var yakalandi = baglama.Iletiler.Any(i => i.Contains("BoyleBirOzellikYok", StringComparison.Ordinal));
        Durumlu("Bağlama hatası dinleyicisi çalışıyor (bilerek bozuk bağlama yakalandı)", yakalandi, "yakalandı", "yakalanmadı");
        var bizim = baglama.Iletiler.Where(i => BizimHatamiz(i) && !i.Contains("BoyleBirOzellikYok", StringComparison.Ordinal)).Distinct().ToList();
        rapor.AppendLine($"     | toplanan bağlama iletisi: {baglama.Iletiler.Count}");
        foreach (var ileti in baglama.Iletiler.Where(i => !i.Contains("BoyleBirOzellikYok", StringComparison.Ordinal)).Distinct().Take(40))
        {
            Bilgi(Kisa(ileti, 400));
        }

        Kontrol("Programın kendi bağlamalarında hata yok", 0, bizim.Count + (bizim.Count > 0 ? ": " + Kisa(bizim[0], 300) : string.Empty), bizim.Count == 0);

        rapor.AppendLine().AppendLine($"FFmpeg'de çalıştırılan komut: {calisan} · NVENC (ekran kartı yok) atlanan: {atlanan}");
        rapor.AppendLine($"Arayüz taraması: {sira} kontrol, {fark} fark.");
        SessizSil(Path.Combine(cikti, GecisAdi + "-0.log"));
        return fark;

        // ================================================================== yardımcılar (yerel)

        void Esit2(string ad, object? beklenen, object? sonuc) =>
            Kontrol(ad, beklenen, sonuc, Equals(beklenen?.ToString(), sonuc?.ToString()));

        // ------------------------------------------------------------------ Varsayılan menüsü
        async Task OzelProfilDene()
        {
            Bolum("Kişisel profil ve fabrika ayarını kaydetme");
            w.RbYouTube.IsChecked = true;
            await Bosta(w);
            var once = AyarDosyasi.Yaz(w.KontrolAyarlari);
            var ekle = Mantiksal(w).OfType<Button>().Single(x => Equals(x.Content, "＋ Profil ekle"));
            var pencere = await DiyalogAc<ProfilEklePenceresi>(w, ekle);
            Durumlu("＋ Profil ekle penceresi", pencere != null, "açıldı", "açılmadı");
            if (pencere is null) return;
            var ad = "Gece arşivi";
            if (w.KontrolAyarDosyasi.TumProfiller().Any(p => p.DisplayName == ad)) ad += " " + Guid.NewGuid().ToString("N")[..6];
            pencere.Ad.Text = ad;
            pencere.Temel.SelectedItem = Profiles.YouTube;
            Bas(Mantiksal(pencere).OfType<Button>().Single(x => Equals(x.Content, "Profil oluştur")));
            await Kapandi(w, pencere);
            var profil = pencere.Sonuc ?? throw new InvalidOperationException("Profil eklenemedi.");
            Esit2("Oluşturulan sekme seçildi", ad, w.AyarProfilAdi.Text);
            Esit2("Başlangıç ayarları kopyalandı", once, AyarDosyasi.Yaz(w.KontrolAyarlari));
            w.KontrolAyarlari.Video.Kodlayici = VideoKodlayici.X265;
            w.KontrolAyarlari.Video.Hevc10Bit = true;
            await Bosta(w);
            var kayit = AyarDosyasi.Yaz(w.KontrolAyarlari);
            async Task Karar(bool kaydet)
            {
                w.KontrolVarsayilanMenusu(true);
                var ilk = await DiyalogAc<ConfirmDialog>(w, w.BtnFabrikaYap);
                Durumlu("Fabrika değişikliği ilk onayı", ilk != null, "açıldı", "açılmadı");
                if (ilk == null) return;
                var ikinci = await DiyalogAc<ConfirmDialog>(w, ilk.BtnYes);
                Durumlu("Fabrika değişikliği ikinci onayı", ikinci != null, "açıldı", "açılmadı");
                if (ikinci == null) return;
                Bas(kaydet ? ikinci.BtnYes : ikinci.BtnNo);
                await Kapandi(w, ikinci);
            }
            await Karar(false);
            Esit2("İkinci onaydan vazgeçilince fabrika korunur", once, AyarDosyasi.Yaz(w.KontrolAyarDosyasi.Fabrika(profil)));
            await Karar(true);
            Esit2("İki onayla seçili profilin fabrikası kaydedilir", kayit, AyarDosyasi.Yaz(w.KontrolAyarDosyasi.Fabrika(profil)));
            var sekme = w.ProfilSekmeleri.Children.OfType<RadioButton>().Single(t => Equals(t.Tag, profil));
            Bas(Gorsel(sekme).OfType<Button>().Single());
            await Bosta(w);
            var isim = await DiyalogAc<ProfilEklePenceresi>(w, w.BtnProfilAdiniDegistir) ?? throw new InvalidOperationException("Ad penceresi açılmadı.");
            isim.Ad.Text = "TikTok";
            Bas(isim.Kaydet);
            await Bosta(w);
            Esit2("Aynı profil adı engellenir", true, isim.IsVisible && isim.Hata.Text.Length > 0);
            ad += " 4K";
            isim.Ad.Text = ad;
            Bas(isim.Kaydet);
            await Kapandi(w, isim);
            Esit2("Yeniden adlandırmada profil kimliği aynı", profil.Kimlik, isim.Sonuc?.Kimlik);
            profil = isim.Sonuc!;
            Esit2("Profilin yeni adı seçili sekmede", ad, w.AyarProfilAdi.Text);
            var okunan = AppSettings.Load();
            Esit2("Kişisel profil diskte seçili", profil.Kimlik, okunan.Platform);
            Esit2("Kişisel profilin fabrikası yeniden okunur", kayit, AyarDosyasi.Yaz(okunan.Fabrika(profil)));
            bool hazirKorunuyor = Profiles.All.All(p => !okunan.ProfiliSilmeyiDene(p, false));
            Esit2("Hazır profiller silinemez", true, hazirKorunuyor);
            using (File.Open(Path.Combine(AppPaths.VeriKlasoru, "ayarlar.json"), FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Esit2("Ayar dosyasına yazılamazsa silme geri alınır", true, !okunan.ProfiliSilmeyiDene(profil, true)
                    && okunan.OzelProfiller.ContainsKey(profil.Kimlik) && okunan.Platform == profil.Kimlik && okunan.SilinenKuyrukProfili != profil.Kimlik);
            }
            await SilmeOnayi(w, false);
            Esit2("Vazgeçince kişisel profil diskte kalır", true, AppSettings.Load().OzelProfiller.ContainsKey(profil.Kimlik));

            // İkinci açılışta önceki oturumdan kalan dosyalar henüz ekrana yüklenmemiştir.
            var yol = Path.Combine(cikti, "silme-kuyrugu.json");
            new KuyrukKaydi(1, profil.Kimlik, ad, profil.Id, w.KontrolAyarlari.Kopya(), cikti, [new(kaynak, null)]).Yaz(yol);
            var ikinci = new MainWindow(yol) { Owner = w, Width = w.MinWidth, Height = w.MinHeight };
            ikinci.Show();
            try
            {
                await Bosta(ikinci);
                await SilmeOnayi(ikinci, true);
                Esit2("Seçili profil silinince temel profil seçilir", true, ikinci.RbYouTube.IsChecked);
                Esit2("Bekleyen kuyruk silme sonrasında geri yüklenebilir", true, ikinci.KuyrukBildirimi.IsVisible);
            }
            finally { ikinci.Close(); }
            var yeniden = new MainWindow(yol) { Owner = w };
            yeniden.Show();
            try
            {
                Bas(yeniden.KuyrukGeriYukle);
                await Bosta(yeniden);
                Esit2("Yeniden açılış ve geri yükleme silinmiş profili oluşturmaz", false, yeniden.KontrolAyarDosyasi.OzelProfiller.ContainsKey(profil.Kimlik)
                    || yeniden.KontrolAyarDosyasi.TumProfiller().Any(t => t.DisplayName == ad));
                Esit2("Kuyrukta kaynak ve temel profil ayarları korunur", true, yeniden.KontrolSatirlar.Single().Path == kaynak
                    && yeniden.RbYouTube.IsChecked == true && AyarDosyasi.Yaz(yeniden.KontrolAyarlari) == once);
            }
            finally { yeniden.Close(); }
            w.RbYouTube.IsChecked = true;
            await Bosta(w);
            w.KontrolAyarDosyasi.OnAyarlar.Add(new KayitliOnAyar { Ad = ad, Profil = profil.Id, OzelProfilAdi = ad, Ayarlar = w.KontrolAyarlari.Kopya() });
            await SilmeOnayi(w, true);
            Esit2("Başka sekmenin menüsünden silince seçili sekme korunur", true, w.RbYouTube.IsChecked);
            var son = AppSettings.Load();
            Esit2("Kişisel sekme kalkar ve ad verilmiş ön ayar kalır", true, !son.OzelProfiller.ContainsKey(profil.Kimlik)
                && son.OnAyarlar.Any(o => o.OzelProfilAdi == ad && o.Ad == ad));
            Esit2("YouTube sekmesinin ayarları bağımsız", once, AyarDosyasi.Yaz(w.KontrolAyarlari));

            async Task SilmeOnayi(MainWindow sahip, bool sil)
            {
                var sekme = sahip.ProfilSekmeleri.Children.OfType<RadioButton>().Single(t => Equals(t.Tag, profil));
                sekme.BringIntoView();
                sahip.UpdateLayout();
                var dugme = Gorsel(sekme).OfType<Button>().Single();
                Esit2("Hazır sekmelerde silme menüsü yok", false, Gorsel(sahip.RbYouTube).OfType<Button>().Any());
                Bas(dugme);
                await Bosta(sahip);
                Esit2("Seçenekler doğru kişisel sekmeye bağlı", true, sahip.ProfilMenusu.IsOpen && sahip.ProfilMenusu.PlacementTarget == dugme);
                if (sahip != w) KuyrukTaramasi.MenuluGoruntu(sahip, sahip.ProfilMenuIcerigi, Path.Combine(cikti, "profil-menusu.png"));
                var dlg = await DiyalogAc<ConfirmDialog>(sahip, sahip.BtnProfiliSil)
                    ?? throw new InvalidOperationException("Profil silme onayı açılmadı.");
                Esit2("Silme onayında doğru ad ve güvenli varsayılan", true, dlg.TitleText.Text.Contains(ad) && dlg.BtnNo.IsDefault);
                if (sahip != w) EkranGoruntusu.Pencere(dlg, Path.Combine(cikti, "profil-silme-onayi.png"));
                Bas(sil ? dlg.BtnYes : dlg.BtnNo);
                await Kapandi(sahip, dlg);
            }
        }

        async Task VarsayilaniDene()
        {
            Bolum("Varsayılan menüsü: farkların adları ve değerleri");

            // Her ayarın arayüzde bir adı var: bütün ayarlar değiştirilince (sayı +1, açık / kapalı tersine, metin
            // değişince, boş değer doldurulunca) fark listesinde yol değil ad görünür.
            static void HepsiniDegistir(System.Text.Json.Nodes.JsonNode? n)
            {
                if (n is not System.Text.Json.Nodes.JsonObject o)
                {
                    return;
                }

                foreach (var ad in o.Select(p => p.Key).ToList())
                {
                    switch (o[ad])
                    {
                        case System.Text.Json.Nodes.JsonObject alt:
                            HepsiniDegistir(alt);
                            break;
                        case null:
                            o[ad] = 1;
                            break;
                        case System.Text.Json.Nodes.JsonValue v:
                            o[ad] = v.GetValueKind() switch
                            {
                                JsonValueKind.True => false,
                                JsonValueKind.False => true,
                                JsonValueKind.Number => v.GetValue<double>() + 1,
                                _ => v.GetValue<string>() + "x",
                            };
                            break;
                    }
                }
            }

            var degismis = System.Text.Json.Nodes.JsonNode.Parse(AyarDosyasi.Yaz(Varsayilanlar.TikTok()))!;
            HepsiniDegistir(degismis);
            var hepsi = AyarFarklari.BulMetinden(degismis.ToJsonString(), AyarDosyasi.Yaz(Varsayilanlar.TikTok()));
            Esit2("Bütün ayarlar değişince: arayüzde adı olmayan ayar", "yok",
                hepsi.Where(f => !AyarFarklari.AdiVar(f.Yol) || f.Ad == f.Yol).Select(f => f.Yol).DefaultIfEmpty("yok").Aggregate((x, y) => x + ", " + y));
            // 0.23.9'da 201. 0.24.0'ın TikTok varsayılanında iki alan daha yazılı: x265 limit-sao (null değil) ve EkKodlayici
            // (HEVC seçiliyken yazılır; x264'te null, dosyada yok).
            Esit2("Bütün ayarlar değişince: farklı ayar sayısı (0.24.0: + x265 limit-sao, + EkKodlayici)", 203, hepsi.Count);
            Esit2("Sürüm fark sayılmaz", false, hepsi.Any(f => f.Yol == "Surum"));
            foreach (var (ad, x, y) in new[]
                     {
                         ("YouTube / TikTok", Varsayilanlar.YouTube(), Varsayilanlar.TikTok()),
                         ("Instagram / YouTube", Varsayilanlar.Instagram(), Varsayilanlar.YouTube()),
                         ("TikTok NVENC / TikTok", Varsayilanlar.TikTokNvenc(), Varsayilanlar.TikTok()),
                         ("CapCut / Mobil", Varsayilanlar.OnerilenCapCut(), Varsayilanlar.OnerilenMobil()),
                     })
            {
                var fl = AyarFarklari.Bul(x, y);
                Esit2($"Farklar ({ad}): adı olmayan yok", "yok", fl.Where(f => f.Ad == f.Yol).Select(f => f.Yol).DefaultIfEmpty("yok").Aggregate((p1, p2) => p1 + ", " + p2));
                Durumlu($"Farklar ({ad}): değerler yazılı", fl.All(f => f.Simdi.Length > 0 && f.Diger.Length > 0 && f.Simdi != f.Diger), "yazılı", string.Join(" | ", fl.Select(f => f.Metin)));
            }

            // Farkların yazımı x264 alanlarıyla: 0.23.9'un TikTok ayarı (x264, 44,1 kHz).
            var fa = Varsayilanlar.TikTok0230();
            var fb = Varsayilanlar.TikTok0230();
            Esit2("Aynı ayarlar: fark yok", 0, AyarFarklari.Bul(fa, fb).Count);
            fa.Video.X264.Crf = 22;
            fa.Ses.Kodlayici = SesKodlayici.Wav;
            fa.Ses.Sinirlayici = false;
            fa.Ses.Seviye = -2.5;
            fa.Ses.OrnekHizi = null;
            fa.Video.X264.VbvMaks = null;
            fa.Video.X264.OnAyar = "placebo";
            fa.AnahtarKare.EnBuyuk = 4.5;
            fa.Video.Kap = KapBicimi.Mp4;
            var fl2 = AyarFarklari.Bul(fa, fb);
            string Fk(string yol) => fl2.FirstOrDefault(f => f.Yol == yol)?.Metin ?? "fark yok";
            Esit2("Fark: sayı (varsayılandaki → şu anki)", "x264 · CRF: 24 → 22", Fk("Video.X264.Crf"));
            Esit2("Fark: liste seçeneği adıyla", "Ses · Kodlayıcı: FDK AAC → WAV (PCM, kayıpsız)", Fk("Ses.Kodlayici"));
            Esit2("Fark: açık / kapalı", "Ses · Tepe sınırlayıcı: açık → kapalı", Fk("Ses.Sinirlayici"));
            Esit2("Fark: Türkçe ondalık", "Ses · Değişim (dB): 0 → -2,5", Fk("Ses.Seviye"));
            Esit2("Fark: boş seçenek listedeki adıyla", "Ses · Örnekleme hızı: 44,1 kHz → Kaynakla aynı", Fk("Ses.OrnekHizi"));
            Esit2("Fark: boş kutu (yok), sayı kutudaki gibi", "x264 · En yüksek bit hızı (kb/s): 8000 → yok", Fk("Video.X264.VbvMaks"));
            Esit2("Fark: x264 hız ayarı listedeki adıyla", "x264 · Hız ayarı (preset): veryslow → placebo (en yavaş)", Fk("Video.X264.OnAyar"));
            Esit2("Fark: anahtar kare ondalık", "Anahtar kare · En fazla: 10 → 4,5", Fk("AnahtarKare.EnBuyuk"));
            Esit2("Fark: dosya biçimi", "Dosya biçimi: MOV → MP4", Fk("Video.Kap"));
            Esit2("Fark sayısı", 9, fl2.Count);
            Esit2("Dönüş metni (şu anki → varsayılandaki)", "x264 · CRF: 22 → 24", fl2.First(f => f.Yol == "Video.X264.Crf").DonusMetni);
            Esit2("Fark sırası ayar dosyasındaki gibi (video, ses, anahtar kare)",
                "Video.Kap,Video.X264.OnAyar,Video.X264.Crf,Video.X264.VbvMaks,Ses.Seviye,Ses.OrnekHizi,Ses.Kodlayici,Ses.Sinirlayici,AnahtarKare.EnBuyuk",
                string.Join(",", fl2.Select(f => f.Yol)));

            Bolum("Varsayılan: düğme, menü (Varsayılana dön / Şu anki ayarları varsayılan yap / Fabrika ayarına dön), onaylar");
            var dosya = w.KontrolAyarDosyasi;
            var id = ExportProfileId.YouTube;
            var fabrika = AyarDosyasi.Yaz(Varsayilanlar.YouTube());
            dosya.KendiVarsayilaniSil(id);
            w.KontrolVarsayilanlariUnut();

            string Simdi() => AyarDosyasi.Yaz(w.KontrolAyarlari);
            string DugmeYazisi() => w.VarsayilanYazisi.Text;
            string? Ipucu(FrameworkElement e) => e.ToolTip as string;
            int FarkSayisi() => AyarFarklari.Bul(w.KontrolAyarlari, dosya.Varsayilan(id)).Count;

            async Task<bool> MenuAc()
            {
                if (w.VarsayilanMenusu.IsOpen)
                {
                    w.VarsayilanMenusu.IsOpen = false;
                    await Bosta(w);
                }

                Bas(w.BtnVarsayilan);
                await Bosta(w);
                return w.VarsayilanMenusu.IsOpen;
            }

            // Bölüm 2'den kalan ayarlar (gecikme 300 ms, değişim -3,5 dB ve 180×320) fabrika ayarından farklı.
            await Bosta(w);
            var ilkFark = FarkSayisi();
            Durumlu("Ayarlar fabrika ayarından farklı (bölüm 2'den)", ilkFark > 0, "farklı", "aynı");
            Esit2("Düğme: fark sayısı", $"Varsayılan · {ilkFark} fark", DugmeYazisi());
            Esit2("Düğme: farklıyken kehribar (Tag)", "Farkli", w.BtnVarsayilan.Tag);
            Esit2("Düğme: farklıyken nokta görünür", Visibility.Visible, w.VarsayilanNokta.Visibility);
            Esit2("Düğme: farklıyken onay işareti gizli", Visibility.Collapsed, w.VarsayilanTamam.Visibility);
            var farklar = AyarFarklari.Bul(w.KontrolAyarlari, Varsayilanlar.YouTube());
            Esit2("Farklar: her ayarın arayüzde bir adı var", string.Empty, string.Join(", ", farklar.Where(f => f.Ad == f.Yol).Select(f => f.Yol)));
            Esit2("Farklar: gecikme adıyla ve değerleriyle", "Ses · Gecikme (ms): 0 → 300", farklar.FirstOrDefault(f => f.Yol == "Ses.Gecikme")?.Metin);
            Esit2("Farklar: değişim Türkçe ondalıkla", "Ses · Değişim (dB): 0 → -3,5", farklar.FirstOrDefault(f => f.Yol == "Ses.Seviye")?.Metin);
            Esit2("Farklar: liste seçeneği adıyla (boyut)", "Boyut: Kaynakla aynı → Hedef boyut", farklar.FirstOrDefault(f => f.Yol == "Video.Cozunurluk")?.Metin);

            Durumlu("Menü açıldı", await MenuAc(), "açık", "kapalı");
            Esit2("Menü: hangi varsayılan", "YouTube varsayılanı: fabrika ayarı (programın önerdiği)", w.VarsayilanBilgi.Text);
            Durumlu("Menü: farklar yazılı (gecikme)", w.VarsayilanFark.Text.Contains("• Ses · Gecikme (ms): 0 → 300", StringComparison.Ordinal), "yazılı", w.VarsayilanFark.Text);
            Esit2("Menü: Varsayılana dön tıklanır", true, w.BtnVarsayilanaDon.IsEnabled);
            Esit2("Menü: Şu anki ayarları varsayılan yap tıklanır", true, w.BtnVarsayilanYap.IsEnabled);
            Esit2("Menü: kendi varsayılan yokken Fabrika ayarına dön sönük", false, w.BtnFabrikayaDon.IsEnabled);
            Durumlu("Menü: Fabrika ayarına dön sönükken ipucu nedenini söylüyor", Ipucu(w.BtnFabrikayaDon)?.StartsWith("Kendi varsayılanın yok", StringComparison.Ordinal) == true, "söylüyor", Ipucu(w.BtnFabrikayaDon) ?? "ipucu yok");
            var menuGenisligi = w.VarsayilanMenuIcerigi.ActualWidth;
            Durumlu("Menü: içerik çizildi", menuGenisligi > 300, "çizildi", menuGenisligi.ToString(CultureInfo.InvariantCulture));
            Tus(w.VarsayilanMenuIcerigi, Key.Escape);
            await Bosta(w);
            Esit2("Menü: Esc kapatır", false, w.VarsayilanMenusu.IsOpen);
            Durumlu("Menü kapanınca düğme yine tıklanır (fareyle)", w.BtnVarsayilan.IsHitTestVisible, "tıklanır", "tıklanmıyor");
            await MenuAc();
            Durumlu("Menü açıkken düğme fareyle tıklanmaz (tıklama yalnızca menüyü kapatır)", !w.BtnVarsayilan.IsHitTestVisible, "tıklanmaz", "tıklanır");
            w.VarsayilanMenusu.IsOpen = false;
            await Bosta(w);
            Durumlu("Menü kapanınca (dışarı tıklanınca) düğme yine tıklanır", w.BtnVarsayilan.IsHitTestVisible, "tıklanır", "tıklanmıyor");

            // Varsayılana dön: Vazgeç / onay.
            var degisik = Simdi();
            await MenuAc();
            var onay = await DiyalogAc<ConfirmDialog>(w, w.BtnVarsayilanaDon);
            Durumlu("Varsayılana dön: onay penceresi açıldı", onay is not null, "açıldı", "açılmadı");
            if (onay is not null)
            {
                Esit2("Varsayılana dön: menü kapandı", false, w.VarsayilanMenusu.IsOpen);
                Esit2("Onay penceresinde varsayılan seçim \"Vazgeç\"", true, onay.BtnNo.IsDefault);
                Esit2("Varsayılana dön: başlık", "YouTube ayarları varsayılana dönsün mü?", onay.TitleText.Text);
                Durumlu("Varsayılana dön: değişecek ayarlar yazılı (şu anki → varsayılandaki)", onay.MessageText.Text.Contains("• Ses · Gecikme (ms): 300 → 0", StringComparison.Ordinal), "yazılı", onay.MessageText.Text);
                Durumlu("Varsayılana dön: fabrika ayarının özeti yazılı", onay.MessageText.Text.Contains("YouTube fabrika ayarı: x264 CRF 18", StringComparison.Ordinal), "yazılı", onay.MessageText.Text);
                Esit2("Varsayılana dön: düğme kırmızı", "DangerButton", StilAdi(onay, onay.BtnYes.Style));
                Bas(onay.BtnNo);
                await Kapandi(w, onay);
                Esit2("Vazgeç: ayarlar değişmedi", degisik, Simdi());
            }

            await MenuAc();
            onay = await DiyalogAc<ConfirmDialog>(w, w.BtnVarsayilanaDon);
            if (onay is not null)
            {
                Bas(onay.BtnYes);
                await Kapandi(w, onay);
                Esit2("Varsayılana dön: YouTube fabrika ayarları", fabrika, Simdi());
                await Task.Delay(300);
                Esit2("Varsayılana dön: ayar dosyasına da yazıldı", fabrika, AyarDosyasiOku(id));
            }

            // Her şey varsayılandayken: "Varsayılanda", menüdeki seçenekler sönük, ipuçları nedenini söyler.
            await Bosta(w);
            Esit2("Varsayılanda: düğme yazısı", "Varsayılanda", DugmeYazisi());
            Esit2("Varsayılanda: Tag yok (kehribar değil)", null, w.BtnVarsayilan.Tag);
            Esit2("Varsayılanda: onay işareti görünür", Visibility.Visible, w.VarsayilanTamam.Visibility);
            Esit2("Varsayılanda: nokta gizli", Visibility.Collapsed, w.VarsayilanNokta.Visibility);
            await MenuAc();
            Esit2("Varsayılanda: menüde farklar", "Şu anki ayarlar varsayılanla aynı.", w.VarsayilanFark.Text);
            Esit2("Varsayılanda: Varsayılana dön sönük", false, w.BtnVarsayilanaDon.IsEnabled);
            Esit2("Varsayılanda: Varsayılana dön ipucu", "Ayarlar zaten varsayılanda", Ipucu(w.BtnVarsayilanaDon));
            Esit2("Varsayılanda: Varsayılan yap sönük", false, w.BtnVarsayilanYap.IsEnabled);
            Esit2("Varsayılanda: Varsayılan yap ipucu", "Şu anki ayarlar zaten varsayılan", Ipucu(w.BtnVarsayilanYap));
            w.VarsayilanMenusu.IsOpen = false;
            await Bosta(w);

            // Bir ayar değişince fark sayısı artar; geri alınınca yine varsayılanda (video, ses, anahtar kare, pencereler).
            var fabrikaSeviye = Varsayilanlar.YouTube().Ses.Seviye;
            w.KontrolAyarlari.Ses.Seviye = fabrikaSeviye + 1;
            await Bosta(w);
            Esit2("Bir ayar değişince: 1 fark", "Varsayılan · 1 fark", DugmeYazisi());
            w.KontrolAyarlari.Ses.Seviye = fabrikaSeviye;
            await Bosta(w);
            Esit2("Ayar fabrika değerine geri alınınca yine varsayılanda", "Varsayılanda", DugmeYazisi());
            w.KontrolAyarlari.AnahtarKare.AcikGop = !w.KontrolAyarlari.AnahtarKare.AcikGop;
            await Bosta(w);
            Esit2("Anahtar kare ayarı değişince de fark", "Varsayılan · 1 fark", DugmeYazisi());
            w.KontrolAyarlari.AnahtarKare.AcikGop = !w.KontrolAyarlari.AnahtarKare.AcikGop;
            w.KontrolAyarlari.Video.X264.QpMax = (w.KontrolAyarlari.Video.X264.QpMax ?? 50) - 1;
            await Bosta(w);
            Esit2("Pencerelerdeki (x264) bir ayar değişince de fark", "Varsayılan · 1 fark", DugmeYazisi());
            w.KontrolAyarlari.Video.X264.QpMax = Varsayilanlar.YouTube().Video.X264.QpMax;
            await Bosta(w);
            Esit2("Hepsi geri alınınca yine varsayılanda", "Varsayılanda", DugmeYazisi());

            // Şu anki ayarları varsayılan yap: Vazgeç / onay; sonra "Varsayılana dön" kendi varsayılanına döndürür.
            w.KontrolAyarlari.Ses.Seviye = fabrikaSeviye + 1;
            w.KontrolAyarlari.Video.X264.Crf = 20;
            await Bosta(w);
            Esit2("İki ayar değişti: 2 fark", "Varsayılan · 2 fark", DugmeYazisi());
            var kendiAyar = Simdi();
            await MenuAc();
            onay = await DiyalogAc<ConfirmDialog>(w, w.BtnVarsayilanYap);
            Durumlu("Varsayılan yap: onay penceresi açıldı", onay is not null, "açıldı", "açılmadı");
            if (onay is not null)
            {
                Esit2("Varsayılan yap: başlık", "YouTube: şu anki ayarlar varsayılan olsun mu?", onay.TitleText.Text);
                Durumlu("Varsayılan yap: farklar yazılı (fabrika ayarındaki → şu anki)", onay.MessageText.Text.Contains("• x264 · CRF: 18 → 20", StringComparison.Ordinal), "yazılı", onay.MessageText.Text);
                Esit2("Varsayılan yap (ilk kez): düğme vurgu renginde (hiçbir şey silinmez)", "PrimaryButton", StilAdi(onay, onay.BtnYes.Style));
                Bas(onay.BtnNo);
                await Kapandi(w, onay);
                Esit2("Varsayılan yap → Vazgeç: kendi varsayılan yok", null, dosya.KendiVarsayilani(id)?.Zaman.ToString());
            }

            await MenuAc();
            onay = await DiyalogAc<ConfirmDialog>(w, w.BtnVarsayilanYap);
            var once = DateTimeOffset.Now.AddSeconds(-2);
            if (onay is not null)
            {
                Bas(onay.BtnYes);
                await Kapandi(w, onay);
            }

            var kendi = dosya.KendiVarsayilani(id);
            Durumlu("Varsayılan yap: kendi varsayılan kaydedildi", kendi is not null, "kaydedildi", "kaydedilmedi");
            Esit2("Varsayılan yap: kendi varsayılan şu anki ayarlar", kendiAyar, kendi is null ? null : AyarDosyasi.Yaz(kendi.Ayarlar));
            Durumlu("Varsayılan yap: zamanı şimdi", kendi is not null && kendi.Zaman >= once && kendi.Zaman <= DateTimeOffset.Now.AddSeconds(2), "şimdi", kendi?.Zaman.ToString("O") ?? "yok");
            Esit2("Varsayılan yap: ayarlar değişmedi", kendiAyar, Simdi());
            Esit2("Varsayılan yap: düğme \"Varsayılanda\"", "Varsayılanda", DugmeYazisi());
            await Task.Delay(300);
            var okunan = AppSettings.Oku(File.ReadAllText(Path.Combine(AppPaths.VeriKlasoru, "ayarlar.json")));
            Esit2("Varsayılan yap: ayar dosyasına yazıldı (yeniden okununca aynı)", kendiAyar, okunan?.KendiVarsayilani(id) is { } k2 ? AyarDosyasi.Yaz(k2.Ayarlar) : null);
            Esit2("Varsayılan yap: ayar dosyasında zamanı aynı", kendi?.Zaman.ToString("O"), okunan?.KendiVarsayilani(id)?.Zaman.ToString("O"));
            await MenuAc();
            Durumlu("Kendi varsayılanı varken menü bunu söylüyor", w.VarsayilanBilgi.Text.StartsWith("YouTube varsayılanı: kendi varsayılanın · ", StringComparison.Ordinal), "söylüyor", w.VarsayilanBilgi.Text);
            Esit2("Kendi varsayılanı varken Fabrika ayarına dön tıklanır", true, w.BtnFabrikayaDon.IsEnabled);
            w.VarsayilanMenusu.IsOpen = false;
            await Bosta(w);

            w.KontrolAyarlari.Ses.Seviye = fabrikaSeviye + 2;
            await Bosta(w);
            Esit2("Kendi varsayılanından farklı: 1 fark", "Varsayılan · 1 fark", DugmeYazisi());
            await MenuAc();
            Durumlu("Menü: fark kendi varsayılanına göre (1 → 2)", w.VarsayilanFark.Text.Contains("• Ses · Değişim (dB): 1 → 2", StringComparison.Ordinal), "yazılı", w.VarsayilanFark.Text);
            onay = await DiyalogAc<ConfirmDialog>(w, w.BtnVarsayilanaDon);
            if (onay is not null)
            {
                Durumlu("Varsayılana dön (kendi): metin kendi varsayılanını söylüyor", onay.MessageText.Text.StartsWith("Ayarlar kendi varsayılanına (", StringComparison.Ordinal), "söylüyor", onay.MessageText.Text);
                Durumlu("Varsayılana dön (kendi): fabrika özeti yok", !onay.MessageText.Text.Contains("fabrika ayarı:", StringComparison.Ordinal), "yok", onay.MessageText.Text);
                Bas(onay.BtnYes);
                await Kapandi(w, onay);
            }

            Esit2("Varsayılana dön: kendi varsayılanına döndü (fabrika ayarına değil)", kendiAyar, Simdi());
            Esit2("Varsayılana dön: kendi varsayılan duruyor", kendiAyar, dosya.KendiVarsayilani(id) is { } k3 ? AyarDosyasi.Yaz(k3.Ayarlar) : null);

            // Başka profilin varsayılanı etkilenmez.
            await BaglamaGec(ExportProfileId.TikTok, Varsayilanlar.TikTok());
            Esit2("TikTok: varsayılanı fabrika ayarı (YouTube'unki ona geçmedi)", "TikTok varsayılanı: fabrika ayarı (programın önerdiği)", (await MenuAc() ? w.VarsayilanBilgi.Text : "menü açılmadı"));
            Esit2("TikTok: Varsayılanda", "Varsayılanda", DugmeYazisi());
            w.VarsayilanMenusu.IsOpen = false;
            await BaglamaGec(id, Varsayilanlar.YouTube());
            Esit2("YouTube'a dönünce: fabrika ayarı kendi varsayılanından farklı (2 fark)", "Varsayılan · 2 fark", DugmeYazisi());
            w.KontrolProfilYukle(AyarDosyasi.Oku(kendiAyar)!);
            await Bosta(w);

            // Kendi varsayılanını değiştir (önceki silinir: kırmızı düğme).
            w.KontrolAyarlari.Video.X264.Crf = 21;
            await Bosta(w);
            await MenuAc();
            onay = await DiyalogAc<ConfirmDialog>(w, w.BtnVarsayilanYap);
            if (onay is not null)
            {
                Durumlu("Varsayılan yap (yeniden): önceki kendi varsayılanının yerine geçtiğini söylüyor", onay.MessageText.Text.Contains("Önceki kendi varsayılanın (", StringComparison.Ordinal), "söylüyor", onay.MessageText.Text);
                Durumlu("Varsayılan yap (yeniden): farklar önceki → şu anki", onay.MessageText.Text.Contains("• x264 · CRF: 20 → 21", StringComparison.Ordinal), "yazılı", onay.MessageText.Text);
                Esit2("Varsayılan yap (yeniden): düğme kırmızı (önceki silinir)", "DangerButton", StilAdi(onay, onay.BtnYes.Style));
                Bas(onay.BtnYes);
                await Kapandi(w, onay);
            }

            var ikinci = Simdi();
            Esit2("Varsayılan yap (yeniden): kendi varsayılanı yeni ayarlar", ikinci, dosya.KendiVarsayilani(id) is { } k4 ? AyarDosyasi.Yaz(k4.Ayarlar) : null);

            // Fabrika ayarına dön: Vazgeç / onay.
            await MenuAc();
            onay = await DiyalogAc<ConfirmDialog>(w, w.BtnFabrikayaDon);
            Durumlu("Fabrika ayarına dön: onay penceresi açıldı", onay is not null, "açıldı", "açılmadı");
            if (onay is not null)
            {
                Esit2("Fabrika ayarına dön: başlık", "YouTube fabrika ayarına dönsün mü?", onay.TitleText.Text);
                Durumlu("Fabrika ayarına dön: kendi varsayılanının silineceğini söylüyor", onay.MessageText.Text.StartsWith("Kendi varsayılanın (", StringComparison.Ordinal), "söylüyor", onay.MessageText.Text);
                Durumlu("Fabrika ayarına dön: değişecek ayarlar (şu anki → fabrika)", onay.MessageText.Text.Contains("• x264 · CRF: 21 → 18", StringComparison.Ordinal), "yazılı", onay.MessageText.Text);
                Esit2("Fabrika ayarına dön: düğme kırmızı", "DangerButton", StilAdi(onay, onay.BtnYes.Style));
                Bas(onay.BtnNo);
                await Kapandi(w, onay);
                Esit2("Fabrika → Vazgeç: kendi varsayılan duruyor", ikinci, dosya.KendiVarsayilani(id) is { } k5 ? AyarDosyasi.Yaz(k5.Ayarlar) : null);
                Esit2("Fabrika → Vazgeç: ayarlar değişmedi", ikinci, Simdi());
            }

            await MenuAc();
            onay = await DiyalogAc<ConfirmDialog>(w, w.BtnFabrikayaDon);
            if (onay is not null)
            {
                Bas(onay.BtnYes);
                await Kapandi(w, onay);
            }

            Esit2("Fabrika ayarına dön: kendi varsayılan silindi", null, dosya.KendiVarsayilani(id)?.Zaman.ToString("O"));
            Esit2("Fabrika ayarına dön: ayarlar fabrika ayarı", fabrika, Simdi());
            Esit2("Fabrika ayarına dön: Varsayılanda", "Varsayılanda", DugmeYazisi());
            await Task.Delay(300);
            var sonDosya = File.ReadAllText(Path.Combine(AppPaths.VeriKlasoru, "ayarlar.json"));
            Durumlu("Fabrika ayarına dön: ayar dosyasında kendi varsayılan yok", !sonDosya.Contains("\"kendi_varsayilanlar\"", StringComparison.Ordinal), "yok", "var");
            Esit2("Fabrika ayarına dön: ayar dosyasında YouTube fabrika ayarı", fabrika, AyarDosyasiOku(id));
            await MenuAc();
            Esit2("Fabrika ayarına dönünce menü: fabrika ayarı", "YouTube varsayılanı: fabrika ayarı (programın önerdiği)", w.VarsayilanBilgi.Text);
            Esit2("Fabrika ayarına dönünce: Fabrika ayarına dön yine sönük", false, w.BtnFabrikayaDon.IsEnabled);
            w.VarsayilanMenusu.IsOpen = false;
            await Bosta(w);
        }

        // ------------------------------------------------------------------ x264 penceresi
        async Task X264PenceresiniDene()
        {
            Bolum("x264 penceresi (Tüm x264 ayarları…)");
            var dugme = Dugme(w.AyarPaneli, "Tüm x264 ayarları…");
            var ilkX264 = Json(w.KontrolAyarlari.Video.X264);
            var p = await DiyalogAc<X264Penceresi>(w, dugme);
            Durumlu("x264 penceresi açıldı", p is not null, "açıldı", "açılmadı");
            if (p is null)
            {
                return;
            }

            var liste = Denetimler(p, "x264");
            rapor.AppendLine($"x264 penceresindeki denetim: {liste.Count}");
            var ortam = new Ortam(
                "x264",
                () => Json(p.Sonuc),
                async () =>
                {
                    await Bosta(w);
                    var a = w.KontrolAyarlari.Kopya();
                    a.Video.X264 = AyarDosyasi.Kopyala(p.Sonuc);
                    return p.KomutKutusu.Text + "\n" + await Komut(a);
                },
                () =>
                {
                    var a = w.KontrolAyarlari.Kopya();
                    a.Video.X264 = AyarDosyasi.Kopyala(p.Sonuc);
                    return Kodla(a);
                });

            Kontrol("x264 penceresi: Komut sekmesi dolu ve salt okunur", "dolu, salt okunur", $"{p.KomutKutusu.Text.Length} karakter, salt okunur {p.KomutKutusu.IsReadOnly}",
                p.KomutKutusu.Text.Length > 0 && p.KomutKutusu.IsReadOnly);

            // Koşullu satırlar: kodlama moduna göre CRF / QP / bit hızı / hızlı ilk geçiş; deblock ve psy açıkken alt kutular.
            foreach (var mod in new[] { X264Modu.Crf, X264Modu.SabitQp, X264Modu.OrtalamaBitHizi, X264Modu.IkiGecis })
            {
                p.Sonuc.Mod = mod;
                p.Sonuc.VbvMaks = 6000;
                p.Sonuc.VbvTampon = 12000;
                p.Sonuc.Deblock = true;
                p.Sonuc.Psy = true;
                await Bosta(w);
                await Gecis(liste, ortam, p);
            }

            foreach (var d in liste.Where(x => !denenen.Contains(x.Anahtar)))
            {
                Durumlu($"{d.Anahtar}: denendi", false, "denendi", "görünür / etkin olmadı");
            }

            // "Tümünü hız ayarına bırak": ayrıntılı ayarlar boşalır, ana ayarlar (mod, CRF, hız ayarı...) kalır.
            p.Sonuc.Mod = X264Modu.Crf;
            p.Sonuc.Crf = 21;
            p.Sonuc.Ref = 5;
            p.Sonuc.Me = "umh";
            p.Sonuc.Cabac = false;
            await Bosta(w);
            var birak = Dugme(p, "Tümünü hız ayarına bırak");
            Bas(birak);
            await Bosta(w);
            await Task.Delay(200);
            Esit2("Tümünü hız ayarına bırak: referans kare boşaldı", null, p.Sonuc.Ref);
            Esit2("Tümünü hız ayarına bırak: hareket arama boşaldı", null, p.Sonuc.Me);
            Esit2("Tümünü hız ayarına bırak: CABAC varsayılana döndü", new X264Ayarlari().Cabac, p.Sonuc.Cabac);
            Esit2("Tümünü hız ayarına bırak: mod ve CRF kaldı", "Crf 21", $"{p.Sonuc.Mod} {p.Sonuc.Crf}");
            var refKutusu = liste.Select(d => d.Oge).OfType<TextBox>().First(t => t.GetBindingExpression(TextBox.TextProperty)?.ParentBinding.Path.Path == "Ref");
            Esit2("Tümünü hız ayarına bırak: kutular da boşaldı (yeni ayarlara bağlandı)", string.Empty, refKutusu.Text);

            // Vazgeç: bunca değişiklikten sonra bile ana ayarlar değişmez.
            Bas(Dugme(p, "Vazgeç"));
            await Kapandi(w, p);
            Esit2("x264 penceresi: Vazgeç hiçbir şeyi değiştirmedi", ilkX264, Json(w.KontrolAyarlari.Video.X264));

            // Tamam: değişiklik ana ayarlara geçer ve ayar dosyasına yazılır.
            p = await DiyalogAc<X264Penceresi>(w, dugme);
            if (p is null)
            {
                Durumlu("x264 penceresi yeniden açıldı", false, "açıldı", "açılmadı");
                return;
            }

            refKutusu = Denetimler(p, "x264").Select(d => d.Oge).OfType<TextBox>().First(t => t.GetBindingExpression(TextBox.TextProperty)?.ParentBinding.Path.Path == "Ref");
            SekmesiniSec(refKutusu);
            await Yaz(w, refKutusu, "4");
            Bas(Dugme(p, "Tamam"));
            await Kapandi(w, p);
            Esit2("x264 penceresi: Tamam uyguladı (referans kare 4)", 4, w.KontrolAyarlari.Video.X264.Ref);
            await Task.Delay(1200);
            Durumlu("x264 penceresi: Tamam ayar dosyasına yazıldı", AyarDosyasiOku(ExportProfileId.YouTube)?.Contains("\"Ref\": 4", StringComparison.Ordinal) == true,
                "Ref: 4", "yok");

            // Yeniden açınca kutuda 4 görünür; odaktaki kutuya yazılıp Enter'a basılmadan Tamam: yazılan yine uygulanır.
            p = await DiyalogAc<X264Penceresi>(w, dugme);
            if (p is not null)
            {
                refKutusu = Denetimler(p, "x264").Select(d => d.Oge).OfType<TextBox>().First(t => t.GetBindingExpression(TextBox.TextProperty)?.ParentBinding.Path.Path == "Ref");
                SekmesiniSec(refKutusu);
                await Bosta(w);
                Esit2("x264 penceresi yeniden açılınca referans kare kutusunda 4", "4", refKutusu.Text);
                refKutusu.Focus();
                FocusManager.SetFocusedElement(p, refKutusu);
                refKutusu.Text = "3";
                Bas(Dugme(p, "Tamam"));
                await Kapandi(w, p);
                Esit2("Odaktaki kutuya yazılan, Enter'sız Tamam'da da uygulandı", 3, w.KontrolAyarlari.Video.X264.Ref);
            }

            w.KontrolAyarlari.Video.X264 = AyarDosyasi.Kopyala(Varsayilanlar.YouTube().Video.X264);
            await Bosta(w);
        }

        // ------------------------------------------------------------------ NVENC penceresi
        async Task NvencPenceresiniDene()
        {
            Bolum("NVENC penceresi (Tüm NVENC ayarları…)");
            var dugme = Dugme(w.AyarPaneli, "Tüm NVENC ayarları…");
            var ilk = Json(w.KontrolAyarlari.Video.Nvenc);
            var p = await DiyalogAc<NvencPenceresi>(w, dugme);
            Durumlu("NVENC penceresi açıldı", p is not null, "açıldı", "açılmadı");
            if (p is null)
            {
                return;
            }

            var liste = Denetimler(p, "NVENC");
            rapor.AppendLine($"NVENC penceresindeki denetim: {liste.Count}");
            var ortam = new Ortam(
                "NVENC",
                () => Json(p.Sonuc),
                async () =>
                {
                    await Bosta(w);
                    var a = w.KontrolAyarlari.Kopya();
                    a.Video.Nvenc = AyarDosyasi.Kopyala(p.Sonuc);
                    return p.KomutKutusu.Text + "\n" + await Komut(a);
                },
                null);
            Kontrol("NVENC penceresi: Komut sekmesi dolu ve salt okunur", "dolu, salt okunur", $"{p.KomutKutusu.Text.Length} karakter",
                p.KomutKutusu.Text.Length > 0 && p.KomutKutusu.IsReadOnly);

            foreach (var mod in new[] { NvencModu.Cbr, NvencModu.SabitKalite, NvencModu.SabitQp, NvencModu.DegiskenBitHizi })
            {
                p.Sonuc.Mod = mod;
                p.Sonuc.UzamsalAq = true;
                p.Sonuc.AgirlikliTahmin = false;
                p.Sonuc.BKare = 2;
                await Bosta(w);
                await Gecis(liste, ortam, p);
            }

            foreach (var d in liste.Where(x => !denenen.Contains(x.Anahtar)))
            {
                Durumlu($"{d.Anahtar}: denendi", false, "denendi", "görünür / etkin olmadı");
            }

            // Ağırlıklı tahmin açılınca B-kare satırları kapanır (kart ikisini birlikte kabul etmiyor).
            p.Sonuc.AgirlikliTahmin = true;
            await Bosta(w);
            var bKutusu = liste.Select(d => d.Oge).OfType<TextBox>().First(t => t.GetBindingExpression(TextBox.TextProperty)?.ParentBinding.Path.Path == "BKare");
            Esit2("Ağırlıklı tahmin açıkken B-kare kutusu kapalı", false, bKutusu.IsEnabled);
            var uyarlamaliB = liste.Select(d => d.Oge).OfType<CheckBox>().First(c => c.GetBindingExpression(ToggleButton.IsCheckedProperty)?.ParentBinding.Path.Path == "UyarlamaliB");
            Esit2("Ağırlıklı tahmin açıkken uyarlamalı B-kare kutusu kapalı", false, uyarlamaliB.IsEnabled);
            p.Sonuc.AgirlikliTahmin = false;
            await Bosta(w);

            await KayipsizDene("NVENC penceresi", liste, p, ortam.Durum);

            Bas(Dugme(p, "Vazgeç"));
            await Kapandi(w, p);
            Esit2("NVENC penceresi: Vazgeç hiçbir şeyi değiştirmedi", ilk, Json(w.KontrolAyarlari.Video.Nvenc));

            p = await DiyalogAc<NvencPenceresi>(w, dugme);
            if (p is null)
            {
                Durumlu("NVENC penceresi yeniden açıldı", false, "açıldı", "açılmadı");
                return;
            }

            var gpu = Denetimler(p, "NVENC").Select(d => d.Oge).OfType<CheckBox>().First(c => c.GetBindingExpression(ToggleButton.IsCheckedProperty)?.ParentBinding.Path.Path == "GpuCozme");
            SekmesiniSec(gpu);
            var onceki = gpu.IsChecked == true;
            gpu.IsChecked = !onceki;
            await Bosta(w);
            Bas(Dugme(p, "Tamam"));
            await Kapandi(w, p);
            Esit2("NVENC penceresi: Tamam uyguladı (NVDEC)", !onceki, w.KontrolAyarlari.Video.Nvenc.GpuCozme);
            await Task.Delay(1200);
            Durumlu("NVENC penceresi: Tamam ayar dosyasına yazıldı",
                AyarDosyasiOku(ExportProfileId.TikTok)?.Contains($"\"GpuCozme\": {(!onceki).ToString().ToLowerInvariant()}", StringComparison.Ordinal) == true,
                $"GpuCozme: {(!onceki).ToString().ToLowerInvariant()}", "yok");
            w.KontrolAyarlari.Video.Nvenc = AyarDosyasi.Kopyala(Varsayilanlar.TikTokNvenc().Video.Nvenc);
            await Bosta(w);
        }

        // ------------------------------------------------------------------ NVENC kayıpsız (ana panel ve pencere)
        // Ayar (tune) listesinden "Kayıpsız" seçilince kodlama modu, bit hızı ve AQ kapanır, açıklama görünür; komutta
        // sabit QP 0 olur, AQ / profil / bit hızı sınırı olmaz. Eski ayara dönünce alanlar yeniden açılır.
        async Task KayipsizDene(string yer, IReadOnlyList<Denetim> liste, FrameworkElement kok, Func<Task<string>> durum)
        {
            Bolum(yer + ": Kayıpsız ayar (tune lossless)");
            FrameworkElement? Bul(string ozellik) =>
                liste.FirstOrDefault(d => d.Anahtar.EndsWith("NvencAyarlari." + ozellik, StringComparison.Ordinal))?.Oge;

            async Task<bool> Etkin(FrameworkElement o)
            {
                SekmesiniSec(o);
                kok.UpdateLayout();
                await Bosta(w);
                return o.IsEnabled;
            }

            async Task<bool> NotGorunur()
            {
                var aciklama = Mantiksal(kok).OfType<TextBlock>()
                    .FirstOrDefault(t => t.Name == "NvencKayipsizNotu");
                if (aciklama is null)
                {
                    return false;
                }

                SekmesiniSec(aciklama);
                kok.UpdateLayout();
                await Bosta(w);
                return aciklama.IsVisible;
            }

            if (Bul("Ayar") is not ComboBox ayarListesi)
            {
                Durumlu($"{yer}: Ayar (tune) listesi bulundu", false, "bulundu", "yok");
                return;
            }

            SekmesiniSec(ayarListesi);
            await Bosta(w);
            var ilkAyar = ayarListesi.SelectedValue;
            var kapanacaklar = new[] { "Mod", "BitHizi", "UzamsalAq", "AqGucu", "ZamansalAq" }
                .Select(ad => (Ad: ad, Oge: Bul(ad)))
                .Where(x => x.Oge is not null)
                .ToList();
            Bilgi($"{yer}: kapanması beklenen alanlar: {string.Join(", ", kapanacaklar.Select(x => x.Ad))}");

            ayarListesi.SelectedValue = "lossless";
            await Bosta(w);
            Esit2($"{yer}: Kayıpsız seçildi", "lossless", ayarListesi.SelectedValue);
            foreach (var (ad, oge) in kapanacaklar)
            {
                Esit2($"{yer} · Kayıpsız: {ad} alanı kapalı", false, await Etkin(oge!));
            }

            Durumlu($"{yer} · Kayıpsız: açıklama görünüyor", await NotGorunur(), "görünür", "görünmüyor");
            var komut = await durum();
            foreach (var parca in new[] { "-tune lossless", "-rc constqp -qp 0 -b:v 0", "-spatial-aq 0 -temporal-aq 0" })
            {
                Durumlu($"{yer} · Kayıpsız: komutta {parca}", komut.Contains(parca, StringComparison.Ordinal), "var", "yok");
            }

            foreach (var parca in new[] { "-profile:v", "-aq-strength", "-maxrate", "-bufsize", "-rc cbr", "-rc vbr" })
            {
                Durumlu($"{yer} · Kayıpsız: komutta {parca} yok", !komut.Contains(parca, StringComparison.Ordinal), "yok", "var");
            }

            if (kok is MainWindow)
            {
                Durumlu($"{yer} · Kayıpsız: özette \"NVENC · Kayıpsız\"", komut.Contains("NVENC · Kayıpsız", StringComparison.Ordinal), "var", "yok");
            }

            ayarListesi.SelectedValue = ilkAyar;
            await Bosta(w);
            foreach (var (ad, oge) in kapanacaklar.Where(x => x.Ad != "AqGucu"))
            {
                Esit2($"{yer} · eski ayara ({ilkAyar}) dönünce {ad} alanı açık", true, await Etkin(oge!));
            }

            Durumlu($"{yer} · eski ayara dönünce açıklama gizli", !await NotGorunur(), "gizli", "görünür");
            Durumlu($"{yer} · eski ayara dönünce komutta -tune lossless yok", !(await durum()).Contains("-tune lossless", StringComparison.Ordinal), "yok", "var");
        }

        // ------------------------------------------------------------------ FDK AAC penceresi
        async Task FdkPenceresiniDene()
        {
            Bolum("FDK AAC penceresi (Tüm FDK AAC ayarları…)");
            var dugme = Dugme(w.AyarPaneli, "Tüm FDK AAC ayarları…");
            var ilk = Json(w.KontrolAyarlari.Ses.Fdk);
            var p = await DiyalogAc<FdkPenceresi>(w, dugme);
            Durumlu("FDK AAC penceresi açıldı", p is not null, "açıldı", "açılmadı");
            if (p is null)
            {
                return;
            }

            var liste = Denetimler(p, "FDK");
            rapor.AppendLine($"FDK AAC penceresindeki denetim: {liste.Count}");
            var ortam = new Ortam(
                "FDK",
                () => Json(p.Sonuc),
                async () =>
                {
                    await Bosta(w);
                    var a = w.KontrolAyarlari.Kopya();
                    a.Ses.Fdk = AyarDosyasi.Kopyala(p.Sonuc);
                    return p.KomutKutusu.Text + "\n" + await Komut(a);
                },
                () =>
                {
                    var a = w.KontrolAyarlari.Kopya();
                    a.Ses.Fdk = AyarDosyasi.Kopyala(p.Sonuc);
                    return Kodla(a);
                });
            Kontrol("FDK AAC penceresi: Komut sekmesi dolu ve salt okunur", "dolu, salt okunur", $"{p.KomutKutusu.Text.Length} karakter",
                p.KomutKutusu.Text.Length > 0 && p.KomutKutusu.IsReadOnly);

            foreach (var mod in new[] { FdkModu.Cbr, FdkModu.Vbr3 })
            {
                p.Sonuc.Mod = mod;
                await Bosta(w);
                await Gecis(liste, ortam, p);
            }

            foreach (var d in liste.Where(x => !denenen.Contains(x.Anahtar)))
            {
                Durumlu($"{d.Anahtar}: denendi", false, "denendi", "görünür / etkin olmadı");
            }

            var kesimKutusu = liste.Select(d => d.Oge).OfType<TextBox>().First(t => t.GetBindingExpression(TextBox.TextProperty)?.ParentBinding.Path.Path == "Kesim");
            SekmesiniSec(kesimKutusu);
            p.Sonuc.Mod = FdkModu.Cbr;
            await Bosta(w);
            foreach (var kesim in new[] { "100", "20000", "21000" })
            {
                await Yaz(w, kesimKutusu, kesim);
                await Calistir(ortam, $"FDK kesim frekansı {kesim} yazılınca ({kesimKutusu.Text})");
            }

            p.Sonuc.Mod = FdkModu.Vbr3;
            await Bosta(w);
            await Yaz(w, kesimKutusu, "20000");
            await Calistir(ortam, "FDK VBR 3 + kesim 20000");
            await Yaz(w, kesimKutusu, "0");

            Bas(Dugme(p, "Vazgeç"));
            await Kapandi(w, p);
            Esit2("FDK AAC penceresi: Vazgeç hiçbir şeyi değiştirmedi", ilk, Json(w.KontrolAyarlari.Ses.Fdk));

            p = await DiyalogAc<FdkPenceresi>(w, dugme);
            if (p is null)
            {
                Durumlu("FDK AAC penceresi yeniden açıldı", false, "açıldı", "açılmadı");
                return;
            }

            var bitKutusu = Denetimler(p, "FDK").Select(d => d.Oge).OfType<TextBox>().First(t => t.GetBindingExpression(TextBox.TextProperty)?.ParentBinding.Path.Path == "BitHizi");
            SekmesiniSec(bitKutusu);
            p.Sonuc.Mod = FdkModu.Cbr;
            await Bosta(w);
            await Yaz(w, bitKutusu, "160");
            Bas(Dugme(p, "Tamam"));
            await Kapandi(w, p);
            Esit2("FDK AAC penceresi: Tamam uyguladı (160 kb/s)", 160, w.KontrolAyarlari.Ses.Fdk.BitHizi);
            var hata = await Kodla(w.KontrolAyarlari);
            Kontrol("FDK AAC 160 kb/s ile FFmpeg'de çalışıyor", "çalıştı", hata ?? "çalıştı", hata is null && w.KontrolAyarlari.Video.Kodlayici == VideoKodlayici.X264);
            w.KontrolAyarlari.Ses.Fdk = AyarDosyasi.Kopyala(Varsayilanlar.YouTube().Ses.Fdk);
            await Bosta(w);
        }

        // ------------------------------------------------------------------ ön ayarlar
        async Task OnAyarlariDene()
        {
            Bolum("Ön ayarlar: boş ad, kaydet, üzerine yaz (Vazgeç / Üzerine yaz), yükle, sil (Vazgeç / Sil), Kapat");
            await BaglamaGec(ExportProfileId.YouTube, Ozel(Varsayilanlar.YouTube()));
            var dosya = w.KontrolAyarDosyasi;
            dosya.OnAyarlar.Clear();
            w.KontrolAyarlari.Ses.Gecikme = 111;
            await Bosta(w);

            var p = await DiyalogAc<OnAyarPenceresi>(w, w.BtnOnAyarlar);
            Durumlu("Ön ayar penceresi açıldı", p is not null, "açıldı", "açılmadı");
            if (p is null)
            {
                return;
            }

            var onerilenSayisi = Varsayilanlar.Onerilenler().Count;
            Esit2("Seçenekler: Önerilen / Kayıtlı ayarlarım (sayılarıyla)", $"Önerilen ({onerilenSayisi}) | Kayıtlı ayarlarım (0)",
                $"{p.SekmeOnerilen.Content} | {p.SekmeKayitli.Content}");
            Esit2("Açılınca (kayıtlı ön ayar yok): Önerilen seçili, önerilenler görünüyor", true, p.OnerilenGorunuyor);
            Esit2("Açılınca: kayıtlı liste gizli", Visibility.Collapsed, p.KayitliPanel.Visibility);
            Sec(p.SekmeKayitli);
            await Bosta(w);
            Esit2("Kayıtlı ayarlarım tıklanınca: kayıtlı liste görünüyor", Visibility.Visible, p.KayitliPanel.Visibility);
            Esit2("Kayıtlı ayarlarım tıklanınca: önerilenler gizli", false, p.OnerilenGorunuyor);
            Esit2("Liste boşken \"Henüz kayıtlı ön ayar yok.\" görünüyor", Visibility.Visible, p.BosListe.Visibility);
            Durumlu("Boş liste yazısı ekranda (görünür)", p.BosListe.IsVisible, "görünür", "görünmüyor");
            Sec(p.SekmeOnerilen);
            await Bosta(w);
            Esit2("Önerilen tıklanınca: önerilenler yeniden görünüyor", true, p.OnerilenGorunuyor);
            Esit2("Önerilen tıklanınca: kayıtlı liste gizli", Visibility.Collapsed, p.KayitliPanel.Visibility);
            var kaydet = Dugme(p, "Kaydet");
            p.AdKutusu.Text = "   ";
            Bas(kaydet);
            await Bosta(w);
            Esit2("Boş ad: kaydedilmedi", 0, dosya.OnAyarlar.Count);
            Esit2("Boş ad: uyarı yazıldı", "Önce bir ad yazın.", p.Bilgi.Text);

            p.AdKutusu.Text = OnAyarAdi;
            Bas(kaydet);
            await Bosta(w);
            Esit2("Kaydet: listeye eklendi", OnAyarAdi, string.Join(", ", dosya.OnAyarlar.Select(o => o.Ad)));
            Esit2("Kaydet: kaydedilen ayar şu anki ayar (gecikme 111)", 111, dosya.OnAyarlar.FirstOrDefault()?.Ayarlar.Ses.Gecikme);
            Esit2("Kaydet: ad kutusu temizlendi", string.Empty, p.AdKutusu.Text);
            Esit2("Kaydet: Kayıtlı ayarlarım seçildi (yeni ön ayar görünüyor)", false, p.OnerilenGorunuyor);
            Esit2("Kaydet: seçenek yazısı sayıyı gösteriyor", "Kayıtlı ayarlarım (1)", p.SekmeKayitli.Content);
            Esit2("Kaydet: listede bir satır", 1, Gorsel(p.Liste).OfType<Button>().Count(b => b.Content as string == "Yükle"));
            await Task.Delay(300);
            Durumlu("Kaydet: ayar dosyasına yazıldı", File.ReadAllText(Path.Combine(AppPaths.VeriKlasoru, "ayarlar.json")).Contains(OnAyarAdi, StringComparison.Ordinal),
                OnAyarAdi, "yok");

            // Aynı adla yeniden: üzerine yazma sorulur; Vazgeç değiştirmez, "Üzerine yaz" yazar.
            Bas(Dugme(p, "Kapat"));
            await Kapandi(w, p);
            w.KontrolAyarlari.Ses.Gecikme = 222;
            await Bosta(w);
            p = await DiyalogAc<OnAyarPenceresi>(w, w.BtnOnAyarlar);
            if (p is null)
            {
                Durumlu("Ön ayar penceresi yeniden açıldı", false, "açıldı", "açılmadı");
                return;
            }

            Esit2("Açılınca (kayıtlı ön ayar var): Kayıtlı ayarlarım seçili", false, p.OnerilenGorunuyor);
            kaydet = Dugme(p, "Kaydet");
            p.AdKutusu.Text = OnAyarAdi.ToUpperInvariant();
            var soru = await DiyalogAc<ConfirmDialog>(w, kaydet);
            Durumlu("Aynı ad (büyük/küçük harf farklı): üzerine yazma soruldu", soru is not null, "soruldu", "sorulmadı");
            if (soru is not null)
            {
                Bas(soru.BtnNo);
                await Kapandi(w, soru);
                Esit2("Üzerine yaz → Vazgeç: eski ayar kaldı (gecikme 111)", 111, dosya.OnAyarlar.FirstOrDefault()?.Ayarlar.Ses.Gecikme);
            }

            soru = await DiyalogAc<ConfirmDialog>(w, kaydet);
            if (soru is not null)
            {
                Bas(soru.BtnYes);
                await Kapandi(w, soru);
                Esit2("Üzerine yaz: yeni ayar yazıldı (gecikme 222)", 222, dosya.OnAyarlar.FirstOrDefault()?.Ayarlar.Ses.Gecikme);
                Esit2("Üzerine yaz: yine tek ön ayar", 1, dosya.OnAyarlar.Count);
            }

            // Yükle: ayar değiştirilip ön ayar yüklenince ayarlar geri gelir, pencere kapanır.
            Bas(Dugme(p, "Kapat"));
            await Kapandi(w, p);
            w.KontrolAyarlari.Ses.Gecikme = 999;
            await Bosta(w);
            p = await DiyalogAc<OnAyarPenceresi>(w, w.BtnOnAyarlar);
            if (p is null)
            {
                return;
            }

            var yukle = Gorsel(p.Liste).OfType<Button>().FirstOrDefault(b => b.Content as string == "Yükle");
            Durumlu("Listede Yükle düğmesi var", yukle is not null, "var", "yok");
            if (yukle is not null)
            {
                Bas(yukle);
                await Kapandi(w, p);
                Esit2("Yükle: ön ayarın ayarları yüklendi (gecikme 222)", 222, w.KontrolAyarlari.Ses.Gecikme);
            }

            // Sil: önce Vazgeç (silinmez), sonra Sil.
            p = await DiyalogAc<OnAyarPenceresi>(w, w.BtnOnAyarlar);
            if (p is null)
            {
                return;
            }

            var sil = Gorsel(p.Liste).OfType<Button>().FirstOrDefault(b => b.Content as string == "Sil");
            Durumlu("Listede Sil düğmesi var", sil is not null, "var", "yok");
            if (sil is not null)
            {
                soru = await DiyalogAc<ConfirmDialog>(w, sil);
                if (soru is not null)
                {
                    Bas(soru.BtnNo);
                    await Kapandi(w, soru);
                    Esit2("Sil → Vazgeç: ön ayar duruyor", 1, dosya.OnAyarlar.Count);
                }

                sil = Gorsel(p.Liste).OfType<Button>().FirstOrDefault(b => b.Content as string == "Sil");
                soru = sil is null ? null : await DiyalogAc<ConfirmDialog>(w, sil);
                if (soru is not null)
                {
                    Bas(soru.BtnYes);
                    await Kapandi(w, soru);
                    Esit2("Sil: ön ayar silindi", 0, dosya.OnAyarlar.Count);
                    Esit2("Sil: liste boş yazısı yeniden görünüyor", Visibility.Visible, p.BosListe.Visibility);
                }
            }

            var kapat = Dugme(p, "Kapat");
            Bas(kapat);
            await Kapandi(w, p);
            Durumlu("Kapat: pencere kapandı", !p.IsVisible, "kapandı", "açık");
            await Task.Delay(300);
            Durumlu("Sil: ayar dosyasından da silindi",
                !File.ReadAllText(Path.Combine(AppPaths.VeriKlasoru, "ayarlar.json")).Contains(OnAyarAdi, StringComparison.OrdinalIgnoreCase), "yok", "var");

            // Önerilen ayarlar: programla gelir, yalnızca yüklenir (Sil yok); kullanıcının listesine ve ayar dosyasının ön
            // ayarlarına yazılmaz. Her biri yüklenince ayarlar onunkiyle aynı olur, komutu çalışır.
            Bolum("Önerilen ayarlar: listede, yalnızca Yükle; yüklenince ayarlar aynı, kullanıcının ön ayarlarına yazılmaz, kodlama çalışır");
            var onerilenler = Varsayilanlar.Onerilenler();
            for (var i = 0; i < onerilenler.Count; i++)
            {
                p = await DiyalogAc<OnAyarPenceresi>(w, w.BtnOnAyarlar);
                if (p is null)
                {
                    Durumlu("Ön ayar penceresi açıldı (önerilen)", false, "açıldı", "açılmadı");
                    return;
                }

                Sec(p.SekmeOnerilen);
                await Bosta(w);
                var dugmeler = Gorsel(p.OnerilenListe).OfType<Button>().ToList();
                if (i == 0)
                {
                    var basliklar = Gorsel(p.OnerilenListe).OfType<TextBlock>().Select(t => t.Text)
                        .Where(t => t is Varsayilanlar.GrupHerPlatform or Varsayilanlar.GrupOrnek).ToList();
                    Esit2("Önerilen ayarlar: grup başlıkları sırayla", $"{Varsayilanlar.GrupHerPlatform} | {Varsayilanlar.GrupOrnek}",
                        string.Join(" | ", basliklar));
                    Esit2("Önerilen ayarlar: her kartta etiketler", onerilenler.Sum(o => o.Etiketler.Count),
                        Gorsel(p.OnerilenListe).OfType<TextBlock>().Count(t => onerilenler.Any(o => o.Etiketler.Contains(t.Text))));
                    Esit2("Önerilen ayarlar: her birinin Yükle düğmesi", onerilenler.Count, dugmeler.Count(b => b.Content as string == "Yükle"));
                    Esit2("Önerilen ayarlar: Sil düğmesi yok", 0, dugmeler.Count(b => b.Content as string == "Sil"));
                    Esit2("Önerilen ayarlar: adları", string.Join(" | ", onerilenler.Select(o => o.Ad)),
                        string.Join(" | ", Gorsel(p.OnerilenListe).OfType<TextBlock>().Select(t => t.Text).Where(t => onerilenler.Any(o => o.Ad == t))));
                    Esit2("Önerilen ayarlar: kullanıcının listesi boş kaldı", Visibility.Visible, p.BosListe.Visibility);
                }

                var oyukle = dugmeler.Where(b => b.Content as string == "Yükle").ElementAtOrDefault(i);
                if (oyukle is null)
                {
                    Durumlu($"{onerilenler[i].Ad}: Yükle düğmesi var", false, "var", "yok");
                    continue;
                }

                w.KontrolAyarlari.Ses.Gecikme = 777;
                await Bosta(w);
                Bas(oyukle);
                await Kapandi(w, p);
                Esit2($"{onerilenler[i].Ad}: yüklendi, ayarlar önerilenle aynı", Json(onerilenler[i].Ayarlar), Json(w.KontrolAyarlari));
                Esit2($"{onerilenler[i].Ad}: kullanıcının ön ayarlarına eklenmedi", 0, dosya.OnAyarlar.Count);
                var hata = await Kodla(w.KontrolAyarlari);
                if (hata == Atlandi)
                {
                    // 0.13.1'den beri ekran kartıyla (NVENC): burada ekran kartı yok. Komutu kurulur; kodlama x264'e
                    // çevrilerek denenir (ses, kap, ölçekleme aynı kalır). Gerçek NVENC kodlaması kullanıcının kartında.
                    var nvKomut = ArgsBuilder.NvencKomutMetni(w.KontrolAyarlari, 30);
                    Kontrol($"{onerilenler[i].Ad}: kodlayıcı ekran kartı (NVENC komutu)", "h264_nvenc",
                        nvKomut.Contains("h264_nvenc", StringComparison.Ordinal) ? "h264_nvenc" : Kisa(nvKomut), nvKomut.Contains("h264_nvenc", StringComparison.Ordinal));
                    var x264 = w.KontrolAyarlari.Kopya();
                    x264.Video.Kodlayici = VideoKodlayici.X264;
                    hata = await Kodla(x264);
                    Kontrol($"{onerilenler[i].Ad}: x264'e çevrilince FFmpeg'de çalışıyor", "çalıştı", hata ?? "çalıştı", hata is null);
                }
                else
                {
                    Kontrol($"{onerilenler[i].Ad}: FFmpeg'de çalışıyor", "çalıştı", hata ?? "çalıştı", hata is null);
                }
            }

            await Task.Delay(300);
            var json = File.ReadAllText(Path.Combine(AppPaths.VeriKlasoru, "ayarlar.json"));
            Durumlu("Önerilen ayarlar ayar dosyasının ön ayarlarına yazılmadı",
                onerilenler.All(o => !json.Contains("\"" + o.Ad + "\"", StringComparison.Ordinal)), "yazılmadı", "yazıldı");
        }
    }

    // ====================================================================== statik yardımcılar

    /// <summary>Kökten başlayıp mantıksal ağaçtaki bütün öğeler (gizli satırlar ve seçili olmayan sekmeler dahil).</summary>
    private static IEnumerable<DependencyObject> Mantiksal(DependencyObject kok)
    {
        yield return kok;
        foreach (var c in LogicalTreeHelper.GetChildren(kok))
        {
            if (c is DependencyObject d)
            {
                foreach (var x in Mantiksal(d))
                {
                    yield return x;
                }
            }
        }
    }

    /// <summary>Görsel ağaçtaki öğeler (şablondan üretilen satırlar ve düğmeleri için).</summary>
    private static IEnumerable<DependencyObject> Gorsel(DependencyObject kok)
    {
        yield return kok;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(kok); i++)
        {
            foreach (var x in Gorsel(VisualTreeHelper.GetChild(kok, i)))
            {
                yield return x;
            }
        }
    }

    /// <summary>Ayara bağlı kutular, açılır listeler ve onay kutuları; anahtar: pencere / ayar sınıfı.özellik.</summary>
    private static List<Denetim> Denetimler(DependencyObject kok, string pencere)
    {
        var liste = new List<Denetim>();
        var sayac = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var o in Mantiksal(kok).OfType<FrameworkElement>())
        {
            var be = o switch
            {
                TextBox { IsReadOnly: false } t => t.GetBindingExpression(TextBox.TextProperty),
                ComboBox c => c.GetBindingExpression(Selector.SelectedValueProperty),
                CheckBox c => c.GetBindingExpression(ToggleButton.IsCheckedProperty),
                _ => null,
            };
            if (be is null)
            {
                continue;
            }

            var anahtar = $"{pencere} · {o.DataContext?.GetType().Name ?? "?"}.{be.ParentBinding.Path.Path}";
            if (sayac.TryGetValue(anahtar, out var n))
            {
                sayac[anahtar] = n + 1;
                anahtar += " #" + (n + 1);
            }
            else
            {
                sayac[anahtar] = 1;
            }

            liste.Add(new Denetim(o, anahtar, Sekmesi(o)));
        }

        return liste;
    }

    private static TabItem? Sekmesi(DependencyObject o)
    {
        for (var p = LogicalTreeHelper.GetParent(o); p is not null; p = LogicalTreeHelper.GetParent(p))
        {
            if (p is TabItem t)
            {
                return t;
            }
        }

        return null;
    }

    private static void SekmesiniSec(FrameworkElement o)
    {
        if (Sekmesi(o) is { } t)
        {
            t.IsSelected = true;
        }
    }

    private static Button Dugme(DependencyObject kok, string yazi) =>
        Mantiksal(kok).OfType<Button>().FirstOrDefault(b => b.Content as string == yazi)
        ?? Gorsel(kok).OfType<Button>().First(b => b.Content as string == yazi);

    /// <summary>Bağlamanın kaynağı ve özelliği (değerini okumak için).</summary>
    private static (object? Nesne, PropertyInfo? Ozellik) Kaynak(BindingExpression? be)
    {
        if (be?.ResolvedSource is not { } nesne || be.ResolvedSourcePropertyName is not { } ad)
        {
            return (null, null);
        }

        return (nesne, nesne.GetType().GetProperty(ad));
    }

    private static string Bicimle(object? v) => new Sayi().Convert(v, typeof(string), null, CultureInfo.InvariantCulture) as string ?? string.Empty;

    private static string Json<T>(T a) => JsonSerializer.Serialize(a, AyarDosyasi.Secenekler);

    /// <summary>Kutuya yazılacak geçerli değer adayları: bilinen ayarlar için gerçekçi değer, sonra türüne göre genel adaylar.</summary>
    private static IEnumerable<string> Adaylar(string anahtar, Type? tip, object? simdiki)
    {
        var ozellik = anahtar[(anahtar.LastIndexOf('.') + 1)..];
        var bilinen = ozellik switch
        {
            "Genislik" => "200",
            "Yukseklik" => "356",
            "CrfTavani" => "35",
            "Crf" => "20",
            "Qp" => "25",
            "Cq" => "25",
            "BitHizi" when anahtar.Contains("Fdk", StringComparison.Ordinal) || anahtar.Contains("FDK", StringComparison.Ordinal) => "192",
            "BitHizi" => "3000",
            "MaksBitHizi" => "40000",
            "Tampon" => "50000",
            "Gecikme" => "120",
            "Seviye" => "-3",
            "EsitlemeHedef" => "-16",
            "SinirlayiciTavan" => "-2",
            "Kesim" => "16000",
            "DrcHedef" or "SikistirmaHedef" or "ProgramSeviyesi" => "-20",
            "EnBuyuk" => "60",
            "EnKucuk" => "20",
            "SahneDegisimi" => "30",
            "EkParametreler" when anahtar.StartsWith("NVENC", StringComparison.Ordinal) => "-surfaces 32",
            "EkParametreler" => "aq-strength=0.9",
            "IpOrani" or "PbOrani" => "1.3",
            "Qcomp" => "0.7",
            "CplxBlur" => "15",
            "QBlur" => "0.4",
            "VbvBaslangic" => "0.8",
            "PsyRd" => "1.1",
            "PsyTrellis" => "0.1",
            "AqGucu" when anahtar.StartsWith("NVENC", StringComparison.Ordinal) => "10",
            "AqGucu" => "1.2",
            _ => null,
        };
        if (bilinen is not null)
        {
            yield return bilinen;
        }

        var t = tip is null ? null : Nullable.GetUnderlyingType(tip) ?? tip;
        if (t == typeof(int))
        {
            var s = simdiki is int i ? i : (int?)null;
            if (s is { } v)
            {
                yield return (v + 1).ToString(CultureInfo.InvariantCulture);
                yield return (v - 1).ToString(CultureInfo.InvariantCulture);
            }

            foreach (var x in new[] { "2", "1", "3", "4", "0", "10", "100" })
            {
                yield return x;
            }
        }
        else if (t == typeof(double))
        {
            var s = simdiki is double d ? d : (double?)null;
            if (s is { } v)
            {
                yield return (v + 0.5).ToString("0.###", CultureInfo.InvariantCulture);
                yield return (v - 0.5).ToString("0.###", CultureInfo.InvariantCulture);
            }

            foreach (var x in new[] { "0.5", "1.5", "1", "2", "0.3", "3", "10" })
            {
                yield return x;
            }
        }
        else
        {
            yield return "deneme";
        }
    }

    /// <summary>Çok büyük görüntü (8192 piksel) GitHub'da bir dakika sürer: o uç değerde FFmpeg denenmez.</summary>
    private static bool YavasUc(string anahtar, string uc) =>
        uc == "99999999" && (anahtar.EndsWith(".Video.Genislik", StringComparison.Ordinal) || anahtar.EndsWith(".Video.Yukseklik", StringComparison.Ordinal));

    /// <summary>Kutuya yazıp Enter'a basar (kullanıcının yolu: değer uygulanır, kutuda ayarın geçerli değeri görünür).</summary>
    private static async Task Yaz(Window w, TextBox tb, string metin)
    {
        tb.Text = metin;
        if (!Tus(tb, Key.Enter))
        {
            var be = tb.GetBindingExpression(TextBox.TextProperty);
            be?.UpdateSource();
            be?.UpdateTarget();
        }

        await Bosta(w);
    }

    /// <summary>Kutuya bir tuş olayı gönderir (ayar kutularının Enter / Esc davranışı bu olayla çalışır).</summary>
    private static bool Tus(UIElement e, Key k)
    {
        if (PresentationSource.FromVisual(e) is not { } src)
        {
            return false;
        }

        e.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, src, 0, k) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        return true;
    }

    /// <summary>Seçenek düğmesini (RadioButton) arayüzün seçme yolundan seçer (ön ayar penceresinin seçenekleri).</summary>
    private static void Sec(RadioButton r)
    {
        if (UIElementAutomationPeer.CreatePeerForElement(r)?.GetPattern(PatternInterface.SelectionItem) is ISelectionItemProvider sp)
        {
            sp.Select();
        }
        else
        {
            r.IsChecked = true;
        }
    }

    /// <summary>Düğmeye gerçek tıklama yolundan basar (Vazgeç / Tamam gibi pencere düğmeleri dahil); sıraya konur.</summary>
    private static void Bas(ButtonBase b)
    {
        if (UIElementAutomationPeer.CreatePeerForElement(b)?.GetPattern(PatternInterface.Invoke) is IInvokeProvider ip)
        {
            ip.Invoke();
        }
        else
        {
            MainWindow.KontrolTikla(b);
        }
    }

    /// <summary>Düğmeye basar ve açılan pencereyi bekler (en çok 10 sn).</summary>
    private static async Task<T?> DiyalogAc<T>(Window w, ButtonBase dugme)
        where T : Window
    {
        var once = Application.Current.Windows.OfType<T>().ToList();
        Bas(dugme);
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed.TotalSeconds < 10)
        {
            await Task.Delay(50);
            if (Application.Current.Windows.OfType<T>().FirstOrDefault(x => x.IsVisible && !once.Contains(x)) is { } p)
            {
                p.UpdateLayout();
                await Bosta(w);
                return p;
            }
        }

        return null;
    }

    private static async Task Kapandi(Window w, Window p)
    {
        var sw = Stopwatch.StartNew();
        while (p.IsVisible && sw.Elapsed.TotalSeconds < 10)
        {
            await Task.Delay(50);
        }

        await Bosta(w);
    }

    private static async Task Bosta(Window w) => await w.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);

    /// <summary>Düğme stilinin temadaki adı (ör. "DangerButton"); bulunmazsa "?".</summary>
    private static string StilAdi(FrameworkElement e, Style? stil)
    {
        foreach (var ad in new[] { "DangerButton", "PrimaryButton", "SecondaryButton", "GhostButton" })
        {
            if (ReferenceEquals(e.TryFindResource(ad), stil))
            {
                return ad;
            }
        }

        return "?";
    }

    private static string? AyarDosyasiOku(ExportProfileId id)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppPaths.VeriKlasoru, "ayarlar.json")));
            var p = doc.RootElement.GetProperty(AppSettings.EskiSurumOkur(id) ? "profiller" : "profiller_ek").GetProperty(id.ToString());
            return AyarDosyasi.Oku(p.GetRawText()) is { } a ? AyarDosyasi.Yaz(a) : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Programın kendi bağlamalarındaki hata (şablonların bilinen WPF iletileri değil).</summary>
    private static bool BizimHatamiz(string ileti) =>
        ileti.Contains("Data Error", StringComparison.Ordinal)
        && (ileti.Contains("ReliosExport", StringComparison.Ordinal) || ileti.Contains("Ayarlari", StringComparison.Ordinal)
            || ileti.Contains("FileItem", StringComparison.Ordinal) || ileti.Contains("OnAyar", StringComparison.Ordinal)
            || ileti.Contains("Secenek", StringComparison.Ordinal) || ileti.Contains("OzetParcasi", StringComparison.Ordinal)
            || ileti.Contains("BindingExpression path error", StringComparison.Ordinal));

    private static string Kisa(string s, int en = 220)
    {
        var tek = s.Replace("\r", string.Empty).Replace('\n', ' ').Trim();
        return tek.Length > en ? tek[..en] + "…" : tek;
    }

    private static void SessizSil(string yol)
    {
        try
        {
            if (File.Exists(yol))
            {
                File.Delete(yol);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // önemli değil
        }
    }
}
