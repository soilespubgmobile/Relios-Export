using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using ReliosExport.Arayuz;
using ReliosExport.Core;
using ReliosExport.Core.Ayarlar;

namespace ReliosExport;

public partial class MainWindow
{
    private void OnFabrikaYap(object sender, RoutedEventArgs e)
    {
        VarsayilanMenusu.IsOpen = false;
        GirisKutulari.Uygula(this);
        var p = SelectedProfile;
        var fark = AyarFarklari.Bul(_ayarlar, _settings.Fabrika(p));
        if (fark.Count == 0) return;
        if (!ConfirmDialog.Ask(this, $"{p.DisplayName} fabrika ayarını değiştir?",
            FarkListesi(fark, OnaydakiFarklar, f => f.Metin), "Devam et", "Vazgeç", true)) return;
        if (!ConfirmDialog.Ask(this, "Fabrika ayarı kaydedilsin mi?",
            $"“Fabrika ayarına dön” {p.DisplayName} için bundan sonra bu ayarları açacak. Kişisel varsayılanın varsa ayrıca saklanır.",
            "Fabrika ayarı yap", "Vazgeç")) return;
        _settings.FabrikaKaydet(p, new KendiVarsayilan { Zaman = DateTimeOffset.Now, Ayarlar = _ayarlar.Kopya() });
        _varsayilanlar.Remove(p);
        KaydetHemen();
        VarsayilanDugmesiniYaz();
    }

    private static string SesSureNotu(FileItem item)
    {
        if (item.Medya is not { } m || item.HariciAkis?.Sure is not > 0) return "Süre bilgisi bekleniyor.";
        var d = ArgsBuilder.SesSuresi(m, new SesSecimi(SesSecimTuru.HariciDosya));
        if (d <= 0) return "Video süresi okunamadı.";
        var ses = item.HariciAkis.Sure;
        var fark = ses - d;
        var islem = Math.Abs(fark) < .025 ? "Süreler eşleşiyor." : fark > 0 ? $"Sondan {fark:0.##} sn kesilecek." : $"Sona {-fark:0.##} sn sessizlik eklenecek.";
        return $"Video {d:0.##} sn · Ses {ses:0.##} sn. {islem}";
    }

    private void OnDosyaMenusu(object sender, RoutedEventArgs e)
    {
        if (IsBusy || sender is not Button { DataContext: FileItem item } b) return;
        var menu = new ContextMenu { PlacementTarget = b };
        void Ekle(string ad, Func<Task> islem)
        {
            var satir = new MenuItem { Header = ad };
            satir.Click += async (_, _) =>
            {
                try { await islem(); }
                catch (OperationCanceledException) { }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "Relios Export"); }
            };
            menu.Items.Add(satir);
        }
        Ekle("Yalnız bu videoyu işle", () => VideolariIsle(item));
        if (OncekiCikti(item) is { } onceki)
            Ekle("Önceki çıktıyı aç", () =>
            {
                if (!File.Exists(onceki)) throw new FileNotFoundException("Önceki çıktı bulunamadı.", onceki);
                OpenExplorer($"\"{onceki}\"");
                return Task.CompletedTask;
            });
        if (item.State == ItemState.Done && item.AyarFarkli)
            Ekle("Yeniden işlemek için sıraya al", () =>
            {
                item.Reset();
                SonDenemeyiSakla(item, SelectedProfile.Kimlik);
                item.AyarFarkli = false;
                BekliyorYaz(item);
                OnListChanged();
                KuyruguKaydet();
                return Task.CompletedTask;
            });
        if (item.KaynakSorunu || item.State == ItemState.Failed || !File.Exists(item.Path))
        {
            Ekle("Yeniden denetle", () => KaynagiDene(item));
            Ekle("Kaynağı seç…", async () =>
            {
                var sec = new OpenFileDialog { Title = "Bu satırın kaynak videosunu seç", Filter = "Videolar|" + string.Join(';', VideoExtensions.Select(x => "*" + x)) + "|Tüm dosyalar|*.*" };
                if (sec.ShowDialog(this) == true) await KaynagiDegistir(item, sec.FileName);
            });
        }
        Ekle("Harici ses dosyası seç…", async () =>
        {
            var sec = new OpenFileDialog { Title = "Bu videoda kullanılacak sesi seç", Filter = "Ses dosyaları|*.wav;*.flac;*.m4a;*.aac;*.mp3;*.ogg;*.opus;*.aif;*.aiff;*.wma;*.mka|Tüm dosyalar|*.*" };
            if (sec.ShowDialog(this) != true) return;
            YerelYol.Denetle(sec.FileName);
            var akis = await MediaProbe.ProbeAudioAsync(Tools.Ffprobe, sec.FileName, default)
                ?? throw new InvalidDataException("Bu dosyada ses izi bulunamadı.");
            await item.GuncelMedyayiOku();
            item.ElleSes = item.HariciSes = item.HariciAkisYolu = sec.FileName;
            item.HariciAkis = akis;
            await KaynagiDene(item);
            KuyruguKaydet();
            MessageBox.Show(this, Path.GetFileName(sec.FileName) + "\n" + SesSureNotu(item)
                + (_ayarlar.Ses.Kaynak == SesKaynagi.Sessiz ? "\nProfil sessiz. Sesi kullanmak için Ses → Kaynak seçimini değiştir." : ""), "Harici ses");
        });
        if (item.ElleSes != null) Ekle("Otomatik ses seçimine dön", async () =>
        {
            item.ElleSes = null;
            KuyruguKaydet();
            item.HariciAkis = null;
            item.HariciAkisYolu = null;
            await KaynagiDene(item);
        });
        Ekle("A/B · 10 saniye karşılaştır…", async () =>
        {
            GirisKutulari.Uygula(this);
            await item.GuncelMedyayiOku();
            if (IsBusy || !_files.Contains(item)) return;
            var pencere = new SahnePenceresi(item, SelectedProfile, _ayarlar.Kopya()) { Owner = this };
            if (pencere.ShowDialog() == true && pencere.Secilen is { } secilen)
                SahnePenceresi.Uygula(_ayarlar.Video, secilen);
        });
        Ekle("Bu dosyadan ön ayar oluştur…", () => OrnektenKaydet(item));
        if (item.Sonuclar.TryGetValue(SelectedProfile.Kimlik, out var sonuc) && File.Exists(sonuc.Cikti))
            Ekle("Bu çıktının ayarlarını ön ayar olarak kaydet…", () =>
            {
                var dlg = CiktiOnAyarPenceresi(item);
                dlg.ShowDialog();
                return Task.CompletedTask;
            });
        menu.IsOpen = true;
    }

    internal OnAyarPenceresi CiktiOnAyarPenceresi(FileItem item)
    {
        var sonuc = item.Sonuclar[SelectedProfile.Kimlik];
        if (!File.Exists(sonuc.Cikti)) throw new FileNotFoundException("Çıktı bulunamadı.", sonuc.Cikti);
        var a = AyarDosyasi.Oku(sonuc.Girdi.Ayarlar) ?? throw new InvalidDataException("Çıktının profil ayarları okunamadı.");
        var dlg = new OnAyarPenceresi(_settings, SelectedProfile, a) { Owner = this };
        dlg.CiktidanKayit(sonuc.Cikti);
        return dlg;
    }

    internal async Task KaynagiDene(FileItem item)
    {
        if (IsBusy || !_files.Contains(item)) return;
        item.Reset();
        item.SesSorunu = item.KaynakSorunu = false;
        item.Medya = null;
        item.HariciAkis = null;
        item.HariciAkisYolu = null;
        item.SesAdaylariniOku();
        item.Status = "Kaynak inceleniyor…";
        await InceleAsync(item);
        if (!IsBusy && _files.Contains(item))
        {
            SonuclariGuncelle();
            BekleyenleriYaz();
            KuyruguKaydet();
        }
    }

    internal async Task KaynagiDegistir(FileItem item, string yol)
    {
        int indeks = _files.IndexOf(item);
        if (IsBusy || indeks < 0) return;
        YerelYol.Denetle(yol);
        if (_files.Any(f => f != item && AyniYol(f.Path, yol)))
            throw new InvalidOperationException("Seçtiğin video zaten listede.");
        if (AyniYol(item.Path, yol)) { await KaynagiDene(item); return; }
        var yeni = new FileItem(yol) { ElleSes = item.ElleSes };
        item.IncelemeSirasi++;
        _files[indeks] = yeni;
        KuyruguKaydet();
        await KaynagiDene(yeni);
    }

    internal static async Task<(ProfilAyarlari Ayar, List<string> Alanlar)> OrnegiOku(FileItem item, ProfilAyarlari temel)
    {
        var baslangic = FileItem.DosyaDamgasi.Oku(item.Path);
        var m = await item.GuncelMedyayiOku();
        var a = temel.Kopya();
        var v = a.Video;
        v.HedefMb = 0;
        v.Genislik = m.DisplayWidth;
        v.Yukseklik = m.DisplayHeight;
        v.Cozunurluk = CozunurlukModu.Hedef;
        if (m.KareOrani != null) v.KareHiziSecimi = m.KareOrani;
        var alanlar = new List<string> { $"{v.Genislik}×{v.Yukseklik}", v.KareHiziOzeti };
        if (m.VideoCodec is "hevc" or "h264")
        {
            bool gpu = v.Kodlayici is VideoKodlayici.Nvenc or VideoKodlayici.HevcNvenc;
            v.Kodlayici = m.VideoCodec == "hevc" ? (gpu ? VideoKodlayici.HevcNvenc : VideoKodlayici.X265)
                : (gpu ? VideoKodlayici.Nvenc : VideoKodlayici.X264);
            if (v.Hevc) v.Hevc10Bit = m.PikselBicimi?.Contains("10") == true;
            alanlar.Add(v.KodlayiciOzeti);
            if (m.VideoKbps is { } k && k > 0)
            {
                if (v.Hevc)
                {
                    v.EtkinHevc.Mod = HevcModu.BitHizi;
                    v.EtkinHevc.BitHizi = k;
                    v.EtkinHevc.MaksBitHizi = v.EtkinHevc.Tampon = null;
                }
                else if (gpu) { v.Nvenc.Mod = NvencModu.DegiskenBitHizi; v.Nvenc.BitHizi = k; v.Nvenc.MaksBitHizi = null; }
                else { v.X264.Mod = X264Modu.OrtalamaBitHizi; v.X264.BitHizi = k; v.X264.VbvMaks = v.X264.VbvTampon = null; }
                alanlar.Add($"Video ortalaması {k} kb/s");
            }
        }
        if (Path.GetExtension(item.Path).ToLowerInvariant() is ".mov" or ".mp4")
            v.Kap = Path.GetExtension(item.Path).Equals(".mov", StringComparison.OrdinalIgnoreCase) ? KapBicimi.Mov : KapBicimi.Mp4;
        if (!m.HasAudio) { a.Ses.Kaynak = SesKaynagi.Sessiz; alanlar.Add("Sessiz"); }
        else if (m.SesAkislari[ArgsBuilder.VideoSesIzi(m.SesAkislari)] is { } ses)
        {
            a.Ses.Kaynak = SesKaynagi.VideonunSesi;
            if (ses.OrnekHizi > 0) a.Ses.OrnekHizi = ses.OrnekHizi;
            a.Ses.Kanal = ses.Kanal switch { 1 => KanalModu.Mono, 2 => KanalModu.Stereo, _ => KanalModu.Kaynak };
            if (ses.Codec == "aac")
            {
                a.Ses.Kodlayici = SesKodlayici.FdkAac;
                if (ses.BitHizi >= 8000) { a.Ses.Fdk.Mod = FdkModu.Cbr; a.Ses.Fdk.BitHizi = ses.BitHizi.Value / 1000; }
            }
            else if (ses.Codec.StartsWith("pcm_"))
            {
                a.Ses.Kodlayici = SesKodlayici.Wav;
                a.Ses.WavBit = ses.Codec.StartsWith("pcm_f") ? WavBitDerinligi.Float32 : ses.BitDerinligi switch { 24 => WavBitDerinligi.Bit24, 32 => WavBitDerinligi.Bit32, _ => WavBitDerinligi.Bit16 };
            }
            alanlar.Add(a.Ses.KodlayiciOzeti + " · " + a.Ses.OrnekHiziOzeti);
        }
        if (m.FrameRate > 0)
        {
            var json = await MediaProbe.RunProbeAsync(Tools.Ffprobe, ["-v","error","-select_streams","v:0","-read_intervals","%+30",
                "-show_packets","-show_entries","packet=pts_time,flags","-of","json",item.Path], default);
            using var doc = JsonDocument.Parse(json);
            var ts = doc.RootElement.GetProperty("packets").EnumerateArray()
                .Where(p => p.TryGetProperty("flags", out var f) && f.GetString()?.Contains('K') == true && p.TryGetProperty("pts_time", out _))
                .Select(p => double.TryParse(p.GetProperty("pts_time").GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var t) ? t : double.NaN)
                .Where(double.IsFinite).Order().ToList();
            var aralik = ts.Skip(1).Zip(ts, (son, ilk) => (int)Math.Round((son - ilk) * m.FrameRate)).ToList();
            if (aralik.Count >= 2 && aralik[0] > 0 && aralik.All(x => x == aralik[0]))
            {
                a.AnahtarKare.Birim = AralikBirimi.Kare;
                a.AnahtarKare.EnBuyuk = aralik[0];
                a.AnahtarKare.EnKucuk = null;
                alanlar.Add($"Ölçülen anahtar kare aralığı {aralik[0]} kare");
            }
        }
        if (baslangic != FileItem.DosyaDamgasi.Oku(item.Path)) throw new IOException("Örnek okunurken değişti. Yeniden dene.");
        return (a, alanlar);
    }

    private async Task OrnektenKaydet(FileItem item)
    {
        GirisKutulari.Uygula(this);
        var (a, alanlar) = await OrnegiOku(item, _ayarlar);
        if (!ConfirmDialog.Ask(this, "Örnekten ön ayar oluştur?", string.Join("\n", alanlar)
            + "\n\nCRF ve hız ayarı gibi dosyadan kesin okunamayan değerler seçili profilden gelir.", "Ad ver ve kaydet", "Vazgeç", true)) return;
        var dlg = new OnAyarPenceresi(_settings, SelectedProfile, a) { Owner = this };
        dlg.OrnekAdi(Path.GetFileNameWithoutExtension(item.Path));
        if (dlg.ShowDialog() == true && dlg.Yuklenen is { } secim)
        { _settings.OnAyariYukle(SelectedProfile, secim); AyarlariBagla(); }
        KaydetHemen();
    }
}
