using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using ReliosExport.Core;
using ReliosExport.Core.Ayarlar;

/// <summary>
/// 0.17.0: Instagram profili (varsayılanı, komutu, tahmini boyutu), kullanıcının kendi varsayılanı (kaydetme, dönme,
/// silme, ayar dosyası) ve ayar dosyasının eski sürümlerle uyumu (0.16.1'in okuyabileceği biçim). Varsayılan menüsündeki
/// fark listesinin adları arayüz taramasında denetlenir (seçenek adları arayüz kodunda).
/// </summary>
internal static partial class BirimKontrol
{
    /// <summary>0.16.1'in profil adları: ayar dosyasını okuduğu türlerin yerine (bilmediği ad → dosyanın tamamı okunamaz).</summary>
    private enum EskiProfil
    {
        TikTok,
        YouTube,
    }

    private sealed class EskiOnAyar
    {
        [JsonPropertyName("ad")]
        public string Ad { get; set; } = string.Empty;

        [JsonPropertyName("profil")]
        public EskiProfil Profil { get; set; }

        [JsonPropertyName("ayarlar")]
        public ProfilAyarlari Ayarlar { get; set; } = new();
    }

    /// <summary>0.16.1'in AppSettings sınıfının ayar dosyasındaki hâli (alan adları ve türleri birebir).</summary>
    private sealed class EskiAyarDosyasi
    {
        [JsonPropertyName("kayit_yeri")]
        public string? OutputFolder { get; set; }

        [JsonPropertyName("platform")]
        public string? Platform { get; set; }

        [JsonPropertyName("profiller")]
        public Dictionary<EskiProfil, ProfilAyarlari> Profiller { get; set; } = [];

        [JsonPropertyName("on_ayarlar")]
        public List<EskiOnAyar> OnAyarlar { get; set; } = [];
    }

    private static EskiAyarDosyasi? EskiSurumOkur(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<EskiAyarDosyasi>(json, AyarDosyasi.Secenekler);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Yaz(AppSettings a) => JsonSerializer.Serialize(a, AyarDosyasi.Secenekler);

    private static string Alanlar(string json) =>
        string.Join(",", JsonNode.Parse(json)!.AsObject().Select(p => p.Key));

    private static string Anahtarlar(string json, string alan) =>
        JsonNode.Parse(json)![alan] is JsonObject o ? string.Join(",", o.Select(p => p.Key)) : "yok";

    private static void KodlayiciSinirlari()
    {
        var a = Varsayilanlar.TikTok0230();
        a.Video.Kodlayici = VideoKodlayici.X264;
        var x = a.Video.X264;
        x.Mod = X264Modu.Crf;
        x.Crf = 23;
        x.CrfTavani = 32.5;
        x.VbvMaks = 1200;
        x.VbvTampon = 2400;
        Kontrol("x264 etkin VBV ve CRF üst sınırı", "True", ArgsBuilder.X264KomutMetni(a, 30).Contains("crf-max=32.5").ToString());
        x.VbvTampon = null;
        Kontrol("x264 tamponsuzken CRF tavanı uygulanmaz", "False", ArgsBuilder.X264KomutMetni(a, 30).Contains("crf-max=").ToString());
        x.VbvTampon = 2400;
        x.CrfTavani = 20;
        Kontrol("x264 hedef CRF'den küçük tavan etkinleşmez", "False", ArgsBuilder.X264KomutMetni(a, 30).Contains("crf-max=").ToString());

        var h = a.Video.X265;
        a.Video.Kodlayici = VideoKodlayici.X265;
        h.BKare = 3;
        h.UyarlamaliB = 2;
        h.BPiramit = true;
        h.AgirlikliP = false;
        h.AgirlikliB = true;
        h.QpMin = 12;
        h.QpMax = 42;
        h.CbQpOfseti = -2;
        h.CrQpOfseti = 3;
        string Hevc(int? kbps = null) => ArgsBuilder.KomutMetni(HevcSecenekleri.Olustur(a, 30, kbps));
        foreach (string secenek in new[] { "b-adapt=2", "b-pyramid=1", "weightp=0", "weightb=1", "qpmin=12", "qpmax=42", "cbqpoffs=-2", "crqpoffs=3" })
            Kontrol("x265 komutu " + secenek, "True", Hevc().Contains(secenek).ToString());
        h.Ayar = "animation";
        h.DeblockTc = -3;
        Kontrol("x265 tek tC ofseti animation beta değerini korur", "True", Hevc().Contains("deblock=-3,1").ToString());
        h.DeblockBeta = 2;
        Kontrol("x265 iki deblock ofseti ve sırası", "True", Hevc().Contains("deblock=-3,2").ToString());
        h.Deblock = false;
        Kontrol("x265 filtre kapalıyken ofsetler atlanır", "True", Hevc().Contains("deblock=false").ToString());
        h.DeblockTc = h.DeblockBeta = null;
        h.Deblock = true;
        Kontrol("x265 açık filtre hız ayarındaki ofsetleri korur", "True", Hevc().Contains("deblock=true").ToString());
        h.Deblock = null;
        Kontrol("x265 otomatik filtre komuta eklenmez", "False", Hevc().Contains("deblock=").ToString());
        h.BKare = 0;
        Kontrol("x265 B-kare kapalıyken B ayarları uygulanmaz", "False",
            new[] { "b-adapt=", "b-pyramid=", "weightb=" }.Any(s => Hevc().Contains(s)).ToString());
        h.Mod = HevcModu.Kayipsiz;
        Kontrol("Kayıpsız x265 QP ve renk ofsetlerini atlar", "False",
            new[] { "qpmin=", "qpmax=", "cbqpoffs=", "crqpoffs=" }.Any(s => Hevc().Contains(s)).ToString());

        foreach (var kod in new[] { VideoKodlayici.Nvenc, VideoKodlayici.HevcNvenc })
        {
            a.Video.Kodlayici = kod;
            var n = a.Video.Nvenc;
            var hn = a.Video.HevcNvenc;
            n.Ayar = "hq";
            n.Mod = NvencModu.DegiskenBitHizi;
            hn.Mod = HevcModu.BitHizi;
            n.QpMin = hn.QpMin = null;
            n.QpMax = hn.QpMax = 36;
            n.CbQpOfseti = hn.CbQpOfseti = -2;
            n.CrQpOfseti = hn.CrQpOfseti = 3;
            string Komut() => kod == VideoKodlayici.Nvenc ? ArgsBuilder.NvencKomutMetni(a, 30) : Hevc();
            foreach (string secenek in new[] { "-qmin 0 -qmax 36", "-qp_cb_offset -2", "-qp_cr_offset 3" })
                Kontrol(kod + " " + secenek, "True", Komut().Contains(secenek).ToString());
            if (kod == VideoKodlayici.HevcNvenc)
            {
                hn.Referans = 2;
                Kontrol("NVIDIA HEVC iki referans kare", "True", Komut().Contains("-refs 2").ToString());
                hn.Referans = null;
                Kontrol("NVIDIA HEVC otomatik referans seçimi", "False", Komut().Contains("-refs ").ToString());
            }
            n.QpMin = hn.QpMin = 40;
            bool reddedildi = false;
            try { _ = Komut(); } catch (InvalidOperationException) { reddedildi = true; }
            Kontrol(kod + " ters QP aralığı reddedilir", "True", reddedildi.ToString());
            n.Mod = NvencModu.Cbr;
            hn.Mod = HevcModu.Cbr;
            Kontrol(kod + " CBR QP sınırlarını atlar", "False", Komut().Contains("-qmin").ToString());
            n.Ayar = "lossless";
            hn.Mod = HevcModu.Kayipsiz;
            Kontrol(kod + " kayıpsız mod renk ofsetlerini atlar", "False", Komut().Contains("qp_cb_offset").ToString());
        }
    }

    private static void Instagram()
    {
        var eskiHevc = JsonSerializer.Deserialize<VideoAyarlari>(
            """{"Hevc10Bit":true,"HevcKalite":19,"Kodlayici":"Nvenc","EkKodlayici":"HevcNvenc"}""", AyarDosyasi.Secenekler)!;
        Kontrol("0.18.0 ortak kalite ve bit derinliği iki HEVC motoruna aktarılır", "19 19 True True",
            $"{eskiHevc.X265.Kalite} {eskiHevc.HevcNvenc.Kalite} {eskiHevc.X265.OnBit} {eskiHevc.HevcNvenc.OnBit}");
        eskiHevc.X265.Kalite = 28;
        eskiHevc.X265.OnBit = false;
        eskiHevc.HevcNvenc.OnAyar = "p7";
        var kopya = AyarDosyasi.Kopyala(eskiHevc);
        Kontrol("HEVC donanım ayarları bağımsız saklanır", "28 False 19 True p7",
            $"{kopya.X265.Kalite} {kopya.X265.OnBit} {kopya.HevcNvenc.Kalite} {kopya.HevcNvenc.OnBit} {kopya.HevcNvenc.OnAyar}");
        var ornek = Varsayilanlar.TikTok0230();
        ornek.Video.X264.PsyRd = null;
        ornek.Video.X264.PsyTrellis = 0.21;
        ornek.Video.X264.Ayar = "animation";
        Kontrol("Tek Psy-Trellis değerinde animation Psy-RD korunur", "True",
            ArgsBuilder.X264KomutMetni(ornek, 30).Contains("psy-rd=0.40,0.21").ToString());
        ornek.Video.Kodlayici = VideoKodlayici.X265;
        ornek.Video.X265.Mod = HevcModu.Kayipsiz;
        var reddedildi = false;
        try { _ = HevcSecenekleri.Olustur(ornek, 30, 800); } catch (InvalidOperationException) { reddedildi = true; }
        Kontrol("Kayıpsız HEVC ile hedef boyut çakışması", "True", reddedildi.ToString());
        ornek.Video.Kodlayici = VideoKodlayici.HevcNvenc;
        ornek.Video.HevcNvenc.Ayar = "uhq";
        ornek.Video.HevcNvenc.BKare = 3;
        var uyumsuz = false;
        try { _ = HevcSecenekleri.Olustur(ornek, 30, null); } catch (InvalidOperationException) { uyumsuz = true; }
        Kontrol("UHQ ve üç B-kare ön kontrolde engellenir", "True", uyumsuz.ToString());
        ornek.Video.HevcNvenc.BKare = 4;
        ornek.Video.HevcNvenc.IleriBakis = 16;
        ornek.Video.HevcNvenc.IleriBakisSeviyesi = 3;
        var nvidiaKomutu = ArgsBuilder.KomutMetni(HevcSecenekleri.Olustur(ornek, 30, null));
        Kontrol("UHQ, dört B-kare ve ileri bakış seviyesi komuta yansır", "True",
            (nvidiaKomutu.Contains("-tune uhq") && nvidiaKomutu.Contains("-bf 4") && nvidiaKomutu.Contains("-lookahead_level 3")).ToString());
        var ayarlar = new AppSettings();
        var temel = ayarlar.ProfilAyari(Profiles.YouTube);
        var ozel = ayarlar.ProfilEkle("Arşiv", Profiles.YouTube);
        var ar = ayarlar.ProfilAyari(ozel);
        ar.Video.Kodlayici = VideoKodlayici.X265;
        ar.Video.Hevc10Bit = true;
        ar.Video.HedefMb = 80;
        Kontrol("Özel profil kaynak profilden bağımsız", "X264", temel.Video.Kodlayici.ToString());
        ayarlar.KendiVarsayilaniKaydet(ozel, ar, DateTimeOffset.Now);
        var fabrika = ar.Kopya();
        fabrika.Video.HevcKalite = 18;
        ayarlar.FabrikaKaydet(ozel, new KendiVarsayilan { Ayarlar = fabrika });
        ayarlar.Platform = ozel.Kimlik;
        var yeniden = AppSettings.Oku(JsonSerializer.Serialize(ayarlar, AyarDosyasi.Secenekler))!;
        var sekme = yeniden.TumProfiller().Single(x => x.Kimlik == yeniden.Platform);
        Kontrol("Yeni sekme adı ve dosya eki yeniden açılınca", "Arşiv _Arşiv", sekme.DisplayName + " " + sekme.FileSuffix);
        var gec = yeniden.ProfilAyari(sekme).Video;
        Kontrol("HEVC derinlik ve boyut ayarı dosyadan döner", "X265 True 80", $"{gec.Kodlayici} {gec.Hevc10Bit} {gec.HedefMb}");
        Kontrol("Fabrika ve kişisel varsayılan bağımsız", "18 23", $"{yeniden.Fabrika(sekme).Video.HevcKalite} {yeniden.Varsayilan(sekme).Video.HevcKalite}");
        yeniden.KendiVarsayilaniSil(sekme);
        Kontrol("Kişisel varsayılan silinince seçilen fabrika", "18", yeniden.Varsayilan(sekme).Video.HevcKalite.ToString());
        var tekrar = false;
        try { yeniden.ProfilEkle("  Arşiv  ", sekme); } catch (ArgumentException) { tekrar = true; }
        Kontrol("Aynı isimle ikinci sekme engellenir", "True", tekrar.ToString());
        Kontrol("UNC yolu yerel diskten önce reddedilir", "False", YerelYol.Uygun(@"\\sunucu\paylasim\video.mp4").ToString());
        Kontrol("URL dosya olarak kabul edilmez", "False", YerelYol.Uygun("https:" + "//example.invalid/video.mp4").ToString());

        Console.WriteLine();
        Console.WriteLine("--- Instagram profili (0.17.0): varsayılan, komut, tahmini boyut");
        Kontrol("Profillerin sırası (arayüzdeki gibi)", "TikTok,Instagram,YouTube", string.Join(",", Profiles.All.Select(p => p.DisplayName)));
        Kontrol("Instagram: adı", "Instagram", Profiles.Get(ExportProfileId.Instagram).DisplayName);
        Kontrol("Instagram: dosya adı eki", "_Instagram", Profiles.Instagram.FileSuffix);
        Kontrol("Instagram: Varsayilanlar.For", AyarDosyasi.Yaz(Varsayilanlar.Instagram()), AyarDosyasi.Yaz(Varsayilanlar.For(ExportProfileId.Instagram)));
        var ig = Varsayilanlar.Instagram();
        Kontrol("Instagram: kodlayıcı x264, MOV", "X264 Mov", $"{ig.Video.Kodlayici} {ig.Video.Kap}");
        Kontrol("Instagram: boyut ve kare hızı kaynakla aynı", "Kaynak Kaynak", $"{ig.Video.Cozunurluk} {ig.Video.KareHiziModu}");
        Kontrol("Instagram: ses FDK AAC-LC 192 kb/s CBR 48 kHz stereo", "FdkAac aac_low Cbr 192 48000 Stereo",
            $"{ig.Ses.Kodlayici} {ig.Ses.Fdk.Profil} {ig.Ses.Fdk.Mod} {ig.Ses.Fdk.BitHizi} {ig.Ses.OrnekHizi} {ig.Ses.Kanal}");
        Kontrol("Instagram: LUFS eşitleme açık, -14, tepe -1", "True -14 True -1",
            $"{ig.Ses.Esitleme} {ig.Ses.EsitlemeHedef} {ig.Ses.Sinirlayici} {ig.Ses.SinirlayiciTavan}");
        Kontrol("Instagram: anahtar kare 30 fps'e göre 15, kapalı GOP", "Kare30 15 - - False False",
            $"{ig.AnahtarKare.Birim} {ig.AnahtarKare.EnBuyuk} {ig.AnahtarKare.EnKucuk?.ToString() ?? "-"} {ig.AnahtarKare.SahneDegisimi?.ToString() ?? "-"} {ig.AnahtarKare.AcikGop} {ig.AnahtarKare.IntraYenileme}");
        Kontrol("Instagram: NVENC'i Her platform · Dengeli'ninki",
            JsonSerializer.Serialize(Varsayilanlar.OnerilenHerPlatform(yuksek: false).Video.Nvenc, AyarDosyasi.Secenekler),
            JsonSerializer.Serialize(ig.Video.Nvenc, AyarDosyasi.Secenekler));

        var x = KomutMetni(Kaynak(1920, 1080, 60, "h264", "High", 42), ig);
        Iceriyor("Instagram x264 1080p60", x, " -preset veryslow ");
        Iceriyor("Instagram x264 1080p60", x, " -profile:v high ");
        Iceriyor("Instagram x264 1080p60: CRF 23, en yüksek 12000, tampon 24000", x, ":crf=23:vbv-maxrate=12000:vbv-bufsize=24000");
        Iceriyor("Instagram x264 1080p60: 4 referans kare, 2 B-kare", x, ":ref=4:");
        Iceriyor("Instagram x264 1080p60: 2 B-kare", x, ":bframes=2:");
        Iceriyor("Instagram x264 1080p60: anahtar kare 30 (yarım saniye)", x, ":keyint=30:");
        Iceriyor("Instagram x264 1080p60: seviye kaynaktan (4.2; 4 referans kare 4.2'nin DPB'sine sığar)", x, " -level:v 4.2 ");
        Icermiyor("Instagram x264: açık GOP yok", x, "open-gop");
        Icermiyor("Instagram x264: en az anahtar kare x264'ün", x, "min-keyint");
        x = KomutMetni(Kaynak(1080, 1920, 30000.0 / 1001, "h264", "High", 40), ig);
        Iceriyor("Instagram x264 1080×1920 29,97: anahtar kare 15", x, ":keyint=15:");
        Iceriyor("Instagram x264 1080×1920 29,97: seviye kaynaktan (4.0: 12000 / 24000 ve 4 referans kare sığar)", x, " -level:v 4.0 ");

        var m = new MediaInfo(1080, 1920, 1, 1, 0, 60, true, 30, "bt709", "bt709", "tv")
        {
            SesAkislari = [new SesAkisi(1, "aac", 44100, 2, null, 128)],
        };
        // (12000 + 192) × 60 = 731 520 kbit + tampon payı 24000 × 0,9 = 21 600 kbit → 753 120 kbit = 94 140 000 bayt = 94,1 MB
        Kontrol("Instagram varsayılanı 60 sn (CRF 23, en yüksek 12000, tampon 24000, AAC 192)", "en çok 94,1 MB",
            BoyutTahmini.Hesapla(ig, m, ArgsBuilder.SesSec(ig.Ses, m, "YOK.mp4"))?.Metin ?? "yok");

        // Ayar sürümü değişmedi (Instagram yeni bir profil; geçiş yok): kayıtlı TikTok / YouTube ayarı olduğu gibi okunur.
        Kontrol("Ayar sürümü 15 (0.24.0: TikTok x265 geçişi)", "15", ProfilAyarlari.GuncelSurum.ToString());
        var ilk = new AppSettings().ProfilAyari(ExportProfileId.Instagram);
        Kontrol("Kaydı olmayan Instagram: fabrika ayarı", AyarDosyasi.Yaz(Varsayilanlar.Instagram()), AyarDosyasi.Yaz(ilk));
    }

    private static void KendiVarsayilanlari()
    {
        Console.WriteLine();
        Console.WriteLine("--- Kendi varsayılanın: kaydet, dön, sil, ayar dosyası");
        var d = new AppSettings();
        var yt = ExportProfileId.YouTube;
        Kontrol("Kendi varsayılanı yokken varsayılan fabrika ayarı", AyarDosyasi.Yaz(Varsayilanlar.YouTube()), AyarDosyasi.Yaz(d.Varsayilan(yt)));
        Kontrol("Kendi varsayılanı yokken KendiVarsayilani null", "null", d.KendiVarsayilani(yt) is null ? "null" : "var");

        var benim = Varsayilanlar.YouTube();
        benim.Video.X264.Crf = 20;
        benim.Ses.Seviye = 1.5;
        var zaman = new DateTimeOffset(2026, 12, 1, 1, 20, 0, TimeSpan.FromHours(3));
        d.KendiVarsayilaniKaydet(yt, benim, zaman);
        Kontrol("Kaydedince varsayılan kendi varsayılanı", AyarDosyasi.Yaz(benim), AyarDosyasi.Yaz(d.Varsayilan(yt)));
        Kontrol("Kaydedince zamanı", zaman.ToString("O"), d.KendiVarsayilani(yt)?.Zaman.ToString("O") ?? "yok");
        benim.Video.X264.Crf = 30;
        Kontrol("Kaydedilen bir kopya (sonradan değişen ayar ona geçmez)", "20", d.Varsayilan(yt).Video.X264.Crf.ToString());
        var kopya = d.Varsayilan(yt);
        kopya.Video.X264.Crf = 31;
        Kontrol("Varsayilan her çağrıda yeni kopya (değiştirilen kopya kendi varsayılanını değiştirmez)", "20", d.Varsayilan(yt).Video.X264.Crf.ToString());
        Kontrol("Başka profil etkilenmez (TikTok yine fabrika ayarı)", AyarDosyasi.Yaz(Varsayilanlar.TikTok()), AyarDosyasi.Yaz(d.Varsayilan(ExportProfileId.TikTok)));
        Kontrol("Kaydı olmayan profilin ayarı kendi varsayılanından", "20", new Func<string>(() =>
        {
            var e = new AppSettings();
            e.KendiVarsayilaniKaydet(yt, d.Varsayilan(yt), zaman);
            return e.ProfilAyari(yt).Video.X264.Crf.ToString();
        })());

        // Ayar dosyası: yazılıp okununca aynı (zaman, ayarlar).
        var json = Yaz(d);
        Kontrol("Ayar dosyasında kendi varsayılanların alanı", "YouTube", Anahtarlar(json, "kendi_varsayilanlar"));
        var okunan = AppSettings.Oku(json);
        Kontrol("Okununca kendi varsayılanı aynı", AyarDosyasi.Yaz(d.Varsayilan(yt)), okunan is null ? "okunamadı" : AyarDosyasi.Yaz(okunan.Varsayilan(yt)));
        Kontrol("Okununca zamanı aynı", zaman.ToString("O"), okunan?.KendiVarsayilani(yt)?.Zaman.ToString("O") ?? "yok");

        // Kendi varsayılanı sonraki sürümlerin ayar geçişine girmez (ön ayar gibi): eski sürüm numarasıyla kaydedilmiş bir
        // kendi varsayılanının sesi olduğu gibi kalır.
        var eski = Varsayilanlar.YouTube();
        eski.Surum = 10;
        Varsayilanlar.PlatformSesi(eski.Ses);
        var e2 = new AppSettings();
        e2.KendiVarsayilanlar[yt] = new KendiVarsayilan { Zaman = zaman, Ayarlar = eski };
        Kontrol("Eski sürümde kaydedilmiş kendi varsayılanının sesi kalır (ön ayar gibi)", "Wav", e2.Varsayilan(yt).Ses.Kodlayici.ToString());
        Kontrol("Kendi varsayılanı okunurken bugünkü sürüm numarası", ProfilAyarlari.GuncelSurum.ToString(), e2.Varsayilan(yt).Surum.ToString());

        Kontrol("Sil: silindi", "True", d.KendiVarsayilaniSil(yt).ToString());
        Kontrol("Sil: varsayılan yine fabrika ayarı", AyarDosyasi.Yaz(Varsayilanlar.YouTube()), AyarDosyasi.Yaz(d.Varsayilan(yt)));
        Kontrol("Sil: ikinci kez silinecek bir şey yok", "False", d.KendiVarsayilaniSil(yt).ToString());
        Kontrol("Sil: ayar dosyasında kendi varsayılanların alanı yok", "yok", Anahtarlar(Yaz(d), "kendi_varsayilanlar"));

        // Bozuk kayıtlar: değeri olmayan kendi varsayılanı atlanır.
        var bozuk = AppSettings.Oku("""{ "kendi_varsayilanlar": { "YouTube": null, "TikTok": { "zaman": "2026-12-01T01:20:00+03:00", "ayarlar": null } } }""");
        Kontrol("Bozuk kendi varsayılanı atlanır (değer yok / ayar yok)", "0", bozuk?.KendiVarsayilanlar.Count.ToString() ?? "okunamadı");
    }

    private static void AyarDosyasiUyumu()
    {
        Console.WriteLine();
        Console.WriteLine("--- Ayar dosyası: 0.16.1 ve öncesiyle uyum, bilinmeyen profil adları");
        var d = new AppSettings { OutputFolder = @"C:\Kayit", Platform = "TikTok" };
        d.ProfilAyari(ExportProfileId.TikTok);
        d.ProfilAyari(ExportProfileId.YouTube);
        d.OnAyarlar.Add(new KayitliOnAyar { Ad = "dans", Profil = ExportProfileId.TikTok, Ayarlar = Varsayilanlar.TikTok() });
        var json = Yaz(d);
        Kontrol("Yalnızca TikTok / YouTube: alanlar 0.16.1'deki gibi", "kayit_yeri,platform,profiller,on_ayarlar", Alanlar(json));
        Kontrol("Yalnızca TikTok / YouTube: profiller", "TikTok,YouTube", Anahtarlar(json, "profiller"));
        var eski = EskiSurumOkur(json);
        Kontrol("Yalnızca TikTok / YouTube: 0.16.1 okur", "TikTok,YouTube 1", eski is null ? "okunamadı" : $"{string.Join(",", eski.Profiller.Keys)} {eski.OnAyarlar.Count}");

        // Instagram, Instagram ön ayarı ve kendi varsayılanı: ayrı alanlarda; 0.16.1 dosyayı yine okur (onları yok sayar).
        d.ProfilAyari(ExportProfileId.Instagram);
        d.OnAyarlar.Add(new KayitliOnAyar { Ad = "reels", Profil = ExportProfileId.Instagram, Ayarlar = Varsayilanlar.Instagram() });
        d.KendiVarsayilaniKaydet(ExportProfileId.Instagram, Varsayilanlar.Instagram(), DateTimeOffset.Now);
        d.Platform = "Instagram";
        json = Yaz(d);
        Kontrol("Instagram ile: alanlar", "kayit_yeri,platform,profiller,profiller_ek,on_ayarlar,on_ayarlar_ek,kendi_varsayilanlar", Alanlar(json));
        Kontrol("Instagram ile: profiller (0.16.1'in okuduğu)", "TikTok,YouTube", Anahtarlar(json, "profiller"));
        Kontrol("Instagram ile: profiller_ek", "Instagram", Anahtarlar(json, "profiller_ek"));
        Kontrol("Instagram ile: on_ayarlar yalnızca TikTok / YouTube'unkiler", "dans",
            string.Join(",", JsonNode.Parse(json)!["on_ayarlar"]!.AsArray().Select(o => o!["ad"]!.GetValue<string>())));
        Kontrol("Instagram ile: on_ayarlar_ek Instagram'ınkiler", "reels",
            string.Join(",", JsonNode.Parse(json)!["on_ayarlar_ek"]!.AsArray().Select(o => o!["ad"]!.GetValue<string>())));
        eski = EskiSurumOkur(json);
        Kontrol("Instagram ile: 0.16.1 dosyayı okur (TikTok, YouTube ve onların ön ayarı)", "TikTok,YouTube dans",
            eski is null ? "okunamadı" : $"{string.Join(",", eski.Profiller.Keys)} {string.Join(",", eski.OnAyarlar.Select(o => o.Ad))}");
        Kontrol("Instagram ile: 0.16.1 kayıt yerini okur", @"C:\Kayit", eski?.OutputFolder ?? "yok");
        var okunan = AppSettings.Oku(json);
        Kontrol("Instagram ile: yeniden okununca aynı dosya", json, okunan is null ? "okunamadı" : Yaz(okunan));
        Kontrol("Instagram ile: ön ayarlar (iki alan birleşir)", "dans,reels", okunan is null ? "okunamadı" : string.Join(",", okunan.OnAyarlar.Select(o => o.Ad)));

        // Bilinmeyen profil adı (sonraki bir sürümün) ve sayı: atlanır; tanınan profil okunur.
        var tt = AyarDosyasi.Yaz(Varsayilanlar.TikTok());
        var bilinmeyen = AppSettings.Oku($$"""{ "profiller": { "TikTok": {{tt}}, "Snapchat": {{tt}}, "2": {{tt}}, "tiktok ": {{tt}} }, "profiller_ek": { "Pinterest": {{tt}} } }""");
        Kontrol("Bilinmeyen profil adı ve sayı atlanır", "TikTok", bilinmeyen is null ? "okunamadı" : string.Join(",", bilinmeyen.Profiller.Keys));
        Kontrol("Profil adı büyük / küçük harf duyarsız (0.16.1 gibi)", "YouTube", AppSettings.ProfilAdi("youtube")?.ToString() ?? "null");
        Kontrol("Profil adı: sayı tanınmaz", "null", AppSettings.ProfilAdi("1")?.ToString() ?? "null");
        Kontrol("Profil adı: boş tanınmaz", "null", AppSettings.ProfilAdi(string.Empty)?.ToString() ?? "null");

        // Boş / eksik alanlar programı düşürmez.
        foreach (var (ad, metin) in new[]
                 {
                     ("on_ayarlar null", """{ "on_ayarlar": null }"""),
                     ("on_ayarlar içinde null", """{ "on_ayarlar": [ null ] }"""),
                     ("profiller null", """{ "profiller": null }"""),
                     ("profil değeri null", """{ "profiller": { "TikTok": null } }"""),
                     ("ön ayarın ayarı null", """{ "on_ayarlar": [ { "ad": "x", "profil": "TikTok", "ayarlar": null } ] }"""),
                     ("dosya null", "null"),
                     ("boş nesne", "{}"),
                 })
        {
            var a = AppSettings.Oku(metin);
            var sonuc = a is null ? "okunamadı" : "okundu";
            if (a is not null)
            {
                // Okunan dosya kullanılabilir olmalı: profil ayarı, ön ayarların listesi, kaydedilişi.
                a.ProfilAyari(ExportProfileId.TikTok);
                foreach (var o in a.OnAyarlar)
                {
                    _ = AyarDosyasi.Yaz(o.Ayarlar);
                }

                _ = Yaz(a);
            }

            Kontrol("Ayar dosyası: " + ad, "okundu", sonuc);
        }

        Kontrol("Ön ayarın ayarı null: boş ayarla okunur (yüklenince fabrika ayarı)", "1",
            AppSettings.Oku("""{ "on_ayarlar": [ { "ad": "x", "profil": "TikTok", "ayarlar": null } ] }""")?.OnAyarlar.Count.ToString() ?? "okunamadı");

        // Bu sürümün okuyamadığı dosya (bilinmeyen profilin ön ayarı, bozuk JSON): okunamadı → kopyası saklanır.
        Kontrol("Bilinmeyen profilin ön ayarı: dosya okunamaz", "okunamadı",
            AppSettings.Oku("""{ "on_ayarlar": [ { "ad": "x", "profil": "Snapchat", "ayarlar": {} } ] }""") is null ? "okunamadı" : "okundu");
        Kontrol("Bozuk JSON: okunamaz", "okunamadı", AppSettings.Oku("{ \"profiller\": ") is null ? "okunamadı" : "okundu");
        Kontrol("Okunamayan dosyanın kopyasının adı", "ayarlar.okunamayan.json", Path.GetFileName(AppSettings.OkunamayanDosya));
    }
}
