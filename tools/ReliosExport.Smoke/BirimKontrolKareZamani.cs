using System.Globalization;
using System.Text;
using ReliosExport.Core;
using ReliosExport.Core.Ayarlar;

/// <summary>
/// 0.23.9: kaynak kare hızında kare zamanları (KareIzgarasi; beklenenler tools/kare_izgarasi.py'nin aynı verideki sonucu),
/// komuttaki kip, NVENC seviyesi, Matroska DURATION'ın iki yorumu, x264 ek parametre adları, doğrulamayı geçemeyen çıktının
/// adı, kesin boş alan alt sınırı, kişisel profil adı / dosya eki çakışması, katı okunan yarım liste.
/// </summary>
internal static partial class BirimKontrol
{
    private static string KareJson(string tb, string r, string ort, string? bas, IEnumerable<(long? Pts, long? Dts, string Bayrak)> paketler,
        string bicim = "matroska,webm")
    {
        // Bu örneklerde paket ve kare bire bir. Alan/alt-ref örneklerinde kareler ayrıca verilir.
        var kareler = paketler.Where(p => !p.Bayrak.Contains('D')).OrderBy(p => p.Pts).Select(p => new { pts = p.Pts });
        var sb = new StringBuilder("{\"frames\":").Append(System.Text.Json.JsonSerializer.Serialize(kareler)).Append(",\"packets\":[");
        var ilk = true;
        foreach (var (pts, dts, bayrak) in paketler)
        {
            if (!ilk) sb.Append(',');
            ilk = false;
            var alanlar = new List<string>();
            if (pts is { } p) alanlar.Add(string.Create(CultureInfo.InvariantCulture, $"\"pts\":{p}"));
            if (dts is { } d) alanlar.Add(string.Create(CultureInfo.InvariantCulture, $"\"dts\":{d}"));
            alanlar.Add($"\"flags\":\"{bayrak}\"");
            sb.Append('{').Append(string.Join(',', alanlar)).Append('}');
        }

        sb.Append($"],\"streams\":[{{\"time_base\":\"{tb}\",\"r_frame_rate\":\"{r}\",\"avg_frame_rate\":\"{ort}\"}}],");
        sb.Append($"\"format\":{{\"format_name\":\"{bicim}\"").Append(bas is null ? string.Empty : $",\"start_time\":\"{bas}\"").Append("}}");
        return sb.ToString();
    }

    private static (long? Pts, long? Dts, string Bayrak) P(long? pts, long? dts = null, string bayrak = "___") => (pts, dts, bayrak);

    private static void KareZamani()
    {
        Console.WriteLine();
        Console.WriteLine("--- Kaynak kare hızında kare zamanları (0.23.9, KareIzgarasi; beklenen: tools/kare_izgarasi.py)");

        long Ms(int k, int fps) => (long)Math.Round(k * 1000.0 / fps);
        var ms30 = Enumerable.Range(0, 300).Select(k => P(Ms(k, 30), Ms(k, 30))).ToList();
        var ms60 = Enumerable.Range(0, 600).Select(k => P(Ms(k, 60), Ms(k, 60))).ToList();
        var gec = Enumerable.Range(0, 30).Select(k => P(500 + Ms(k, 30), 500 + Ms(k, 30))).ToList();
        var ntsc = Enumerable.Range(0, 120).Select(k => P(1001L * k, 1001L * k)).ToList();
        var bosluk = Enumerable.Range(0, 120).Where(k => k is < 40 or > 43).Select(k => P(512L * k, 512L * k)).ToList();
        var bkare = new long[] { 0, 100, 33, 67, 233, 167, 133, 200, 367, 300, 267, 333 }.Select(t => P(t)).ToList();
        var ayni = Enumerable.Range(0, 10).Select(k => P(1500L * k, 1500L * k)).Append(P(13501, 13501)).ToList();
        var orta = Enumerable.Range(0, 48).Select(k => P(2L * k + 1, 2L * k + 1)).ToList();
        var dagin = Enumerable.Range(0, 30).Select(k => P(100L * k + (k % 2 == 0 ? 30 : -30))).ToList();
        var eksik = new[] { P(0, 0), P(null, 33), P(67, 67) };
        var geri = new[] { P(0, 0), P(33, 33), P(67, 20) };
        var atilan = new[] { P(-33, -33, "_D_"), P(0, 0, "K__"), P(33, 33) }
            .Concat(Enumerable.Range(2, 28).Select(k => P(Ms(k, 30)))).ToList();
        var eksi = new[] { P(-1000, -1000), P(-967, -967) }.Concat(Enumerable.Range(0, 30).Select(k => P(Ms(k, 30)))).ToList();
        const string Mp4 = "mov,mp4,m4a,3gp,3g2,mj2";

        (string Ad, string Json, string Beklenen)[] durumlar =
        [
            ("Matroska ms damgalı 30 fps", KareJson("1/1000", "30/1", "30/1", "0.000000", ms30),
                "KAYNAK_ZAMANI=izgara KARE_HIZI=30/1 KARE=300"),
            ("Matroska 60 fps, AAC'li (dosya -21 ms)", KareJson("1/1000", "60/1", "60/1", "-0.021000", ms60),
                "KAYNAK_ZAMANI=izgara KARE_HIZI=60/1 KARE=600"),
            ("Görüntü 500 ms geç başlıyor", KareJson("1/1000", "30/1", "30/1", "0.000000", gec),
                "KAYNAK_ZAMANI=izgara KARE_HIZI=30/1 KARE=30"),
            ("29,97 fps MP4 (1/30000)", KareJson("1/30000", "30000/1001", "30000/1001", "0.000000", ntsc, Mp4),
                "KAYNAK_ZAMANI=izgara KARE_HIZI=30000/1001 KARE=120"),
            ("4 karelik boşluk (atılan kareler)", KareJson("1/15360", "30/1", "30/1", "0.000000", bosluk, Mp4),
                "KAYNAK_ZAMANI=izgara KARE_HIZI=30/1 KARE=116"),
            ("B-kare sırası (gösterim sırası farklı)", KareJson("1/1000", "30/1", "30/1", "0.000000", bkare),
                "KAYNAK_ZAMANI=izgara KARE_HIZI=30/1 KARE=12"),
            ("İki kare 1/90000 sn arayla (aynı yuva)", KareJson("1/90000", "60/1", "60/1", "0.000000", ayni, Mp4),
                "KAYNAK_ZAMANI=korunur NEDEN=iki kare aynı yuvada"),
            ("Kareler iki yuvanın tam ortasında", KareJson("1/48", "24/1", "24/1", "0.000000", orta),
                "KAYNAK_ZAMANI=korunur NEDEN=kare iki yuvanın ortasında"),
            ("Kareler ızgaraya dağınık (±0,3 kare)", KareJson("1/3000", "30/1", "30/1", "0.000000", dagin),
                "KAYNAK_ZAMANI=korunur NEDEN=kareler ızgaraya dağınık"),
            ("Zaman damgası eksik", KareJson("1/1000", "30/1", "30/1", "0.000000", eksik),
                "KAYNAK_ZAMANI=korunur NEDEN=zaman damgası eksik"),
            ("Kod çözme zamanı geri gidiyor", KareJson("1/1000", "30/1", "30/1", "0.000000", geri),
                "KAYNAK_ZAMANI=korunur NEDEN=zaman geri gidiyor"),
            ("Ortalama r'den farklı (60 / 48)", KareJson("1/90000", "60/1", "48/1", "0.000000", ayni, Mp4),
                "KAYNAK_ZAMANI=korunur NEDEN=değişken kare hızı"),
            ("MPEG-TS (kesintiye izin veren kap)", KareJson("1/90000", "30/1", "30/1", "1.400000", ms30, "mpegts"),
                "KAYNAK_ZAMANI=korunur NEDEN=kesintili kap"),
            ("Ortalama kare hızı yok (0/0)", KareJson("1/1000", "30/1", "0/0", "0.000000", ms30),
                "KAYNAK_ZAMANI=korunur NEDEN=kare hızı bilinmiyor"),
            ("Atılan (D) paket sayılmaz", KareJson("1/1000", "30/1", "30/1", "0.000000", atilan),
                "KAYNAK_ZAMANI=izgara KARE_HIZI=30/1 KARE=30"),
            ("Kare dosyanın başından önce", KareJson("1/1000", "30/1", "30/1", "0.000000", eksi),
                "KAYNAK_ZAMANI=korunur NEDEN=kare dosyanın başından önce"),
            ("Dosyanın başlangıcı yok (N/A: 0)", KareJson("1/1000", "30/1", "30/1", null, ms30),
                "KAYNAK_ZAMANI=izgara KARE_HIZI=30/1 KARE=300"),
            ("Paket yok", KareJson("1/1000", "30/1", "30/1", "0.000000", []), "KAYNAK_ZAMANI=korunur NEDEN=kare yok"),
            ("Bozuk çıktı", "{\"packets\": [", "KAYNAK_ZAMANI=korunur NEDEN=zamanlar okunamadı"),
        ];
        foreach (var (ad, json, beklenen) in durumlar)
        {
            Kontrol(ad, beklenen, KareIzgarasi.Karar(json).Satir);
        }

        Kontrol("Izgaranın kare hızı (29,97)", "29.97003",
            KareIzgarasi.Karar(durumlar[3].Json).KareHizi.ToString("0.#####", CultureInfo.InvariantCulture));

        // Komuttaki kip: ızgarada bütün geçişlerde "vfr"; korunurken passthrough + filtrenin zaman tabanı.
        Console.WriteLine();
        Console.WriteLine("--- Komutta kare zamanı kipi (x264 / NVENC; tek ve çok geçiş; sabit kare hızı)");
        var izgara = Kaynak(1920, 1080, 60, "h264", "High", 42) with { KaynakZamani = new KaynakZamani(false, "60/1 KARE=600", 60) };
        var korunur = Kaynak(1920, 1080, 60, "h264", "High", 42) with { KaynakZamani = new KaynakZamani(true, "iki kare aynı yuvada") };
        var degisken = Kaynak(1920, 1080, 60, "h264", "High", 42) with { DegiskenKareHizi = true };
        string Tum(ProfilAyarlari a, MediaInfo m) =>
            string.Join(" | ", ArgsBuilder.Olustur(a, m, "KAYNAK.mkv", SesSecimi.Yok, "CIKTI.mov", "GECIS").Gecisler.Select(g => " " + string.Join(' ', g) + " "));

        var k = Tum(Varsayilanlar.YouTube(), izgara);
        Iceriyor("YouTube, sabit kaynak (ızgara)", k, " -fps_mode:v vfr ");
        Icermiyor("YouTube, sabit kaynak (ızgara)", k, "passthrough");
        k = Tum(Varsayilanlar.YouTube(), korunur);
        Iceriyor("YouTube, ızgaraya oturmayan kaynak", k, " -fps_mode:v passthrough -enc_time_base:v filter ");
        Icermiyor("YouTube, ızgaraya oturmayan kaynak", k, " vfr ");
        k = Tum(Varsayilanlar.YouTube(), degisken);
        Iceriyor("YouTube, değişken kare hızı", k, " -fps_mode:v passthrough -enc_time_base:v filter ");
        k = Tum(Varsayilanlar.YouTube(), Kaynak(1920, 1080, 60, "h264", "High", 42));
        Iceriyor("YouTube, zaman çizgisi okunmamış sabit kaynak (önizleme)", k, " -fps_mode:v vfr ");

        var ikiGecis = Varsayilanlar.YouTube();
        ikiGecis.Video.X264.Mod = X264Modu.IkiGecis;
        ikiGecis.Video.X264.BitHizi = 8000;
        var planIki = ArgsBuilder.Olustur(ikiGecis, izgara, "KAYNAK.mkv", SesSecimi.Yok, "CIKTI.mov", "GECIS");
        Kontrol("2 geçiş, ızgara: her geçişte vfr", "2/2",
            $"{planIki.Gecisler.Count(g => string.Join(' ', g).Contains(" -fps_mode:v vfr ", StringComparison.Ordinal))}/{planIki.Gecisler.Count}");
        var ucGecis = Varsayilanlar.YouTube();
        ucGecis.Video.X264.Mod = X264Modu.UcGecis;
        ucGecis.Video.X264.BitHizi = 8000;
        var planUc = ArgsBuilder.Olustur(ucGecis, korunur, "KAYNAK.mkv", SesSecimi.Yok, "CIKTI.mov", "GECIS");
        Kontrol("3 geçiş, korunur: her geçişte passthrough", "3/3",
            $"{planUc.Gecisler.Count(g => string.Join(' ', g).Contains(" -fps_mode:v passthrough -enc_time_base:v filter ", StringComparison.Ordinal))}/{planUc.Gecisler.Count}");

        var dikey = Varsayilanlar.Dikey916();
        dikey.Video.X264.Mod = X264Modu.IkiGecis;
        dikey.Video.X264.BitHizi = 4000;
        var planSabit = ArgsBuilder.Olustur(dikey, korunur, "KAYNAK.mkv", SesSecimi.Yok, "CIKTI.mp4", "GECIS");
        Kontrol("Sabit 29,97 fps 2 geçiş: her geçişte vfr (cfr baş çoğaltırdı)", "2/2",
            $"{planSabit.Gecisler.Count(g => string.Join(' ', g).Contains(" -fps_mode:v vfr ", StringComparison.Ordinal))}/{planSabit.Gecisler.Count}");
        Icermiyor("Sabit 29,97 fps 2 geçiş", string.Join(" | ", planSabit.Gecisler.Select(g => string.Join(' ', g))), "cfr");
        k = Tum(Varsayilanlar.Dikey916(), izgara);
        Iceriyor("Sabit 29,97 fps tek geçiş", k, " -fps_mode:v vfr ");

        var kopya = Varsayilanlar.YouTube();
        kopya.Video.Kodlayici = VideoKodlayici.Kopyala;
        Icermiyor("Görüntüyü kopyala", Tum(kopya, izgara), "-fps_mode");
        Kontrol("Zaman çizgisi okunur mu: kaynak kare hızı x264", "evet", ArgsBuilder.KareIzgarasiGerekli(Varsayilanlar.YouTube()) ? "evet" : "hayır");
        Kontrol("Zaman çizgisi okunur mu: kopya", "hayır", ArgsBuilder.KareIzgarasiGerekli(kopya) ? "evet" : "hayır");
        Kontrol("Zaman çizgisi okunur mu: sabit kare hızı", "hayır", ArgsBuilder.KareIzgarasiGerekli(Varsayilanlar.Dikey916()) ? "evet" : "hayır");
        var hevc = Varsayilanlar.YouTube();
        hevc.Video.Kodlayici = VideoKodlayici.X265;
        Kontrol("Zaman çizgisi okunur mu: HEVC", "evet", ArgsBuilder.KareIzgarasiGerekli(hevc) ? "evet" : "hayır");

        // NVENC: kaynağın zamanları korunurken seviyeyi kart seçer; ızgarada ortalama ile ızgaranın büyüğüyle.
        k = NvencKomutu(izgara);
        Iceriyor("NVENC, ızgara", k, " -level:v 4.2 ");
        Iceriyor("NVENC, ızgara", k, " -fps_mode:v vfr ");
        k = NvencKomutu(korunur);
        Icermiyor("NVENC, korunur: seviye kartın", k, " -level:v ");
        Iceriyor("NVENC, korunur", k, " -fps_mode:v passthrough -enc_time_base:v filter ");
        // 1280×720: 3.1 en çok 30 fps (108000 MB/sn). Ortalama 29,9 ama ızgara 30,1: 3.2 gerekir.
        var sinir = Kaynak(1280, 720, 29.9, "h264", "High", 31) with { KaynakZamani = new KaynakZamani(false, "301/10 KARE=300", 30.1) };
        k = NvencKomutu(sinir, a => a.Video.Nvenc.Mod = NvencModu.SabitKalite);
        Icermiyor("NVENC seviyesi ızgaranın kare hızıyla (30,1 > 30)", k, " -level:v 3.1 ");

        // Matroska DURATION: FFmpeg izin bitişini, mkvmerge izin uzunluğunu yazar (geç başlayan izde ayrışır).
        Console.WriteLine();
        Console.WriteLine("--- Matroska DURATION'ın iki yorumu (son karenin başlangıcıyla karar)");
        MediaInfo Etiketli(double etiket, double akisBas) => new MediaInfo(1920, 1080, 1, 1, 0, 2, true, 30, "bt709", "bt709", "tv")
        {
            EtikettenSure = true, EtiketSuresi = etiket, AkisBaslangici = akisBas, DosyaBaslangici = 0,
            VideoBaslangici = akisBas, VideoSuresi = Math.Max(0, etiket - akisBas), VideoSunumSonu = etiket,
        };
        string Sure(MediaInfo m) => m.VideoSuresi.ToString("0.000", CultureInfo.InvariantCulture) + " / "
                                    + m.VideoSunumSonu.ToString("0.000", CultureInfo.InvariantCulture);
        // 0,5 sn geç başlayan 1 sn'lik iz (30 kare, son kare 1,4667'de).
        Kontrol("mkvmerge (DURATION = uzunluk 1,0)", "1.000 / 1.500", Sure(MediaProbe.EtiketSuresiniSec(Etiketli(1.0, 0.5), 1.4667)));
        Kontrol("FFmpeg (DURATION = bitiş 1,5)", "1.000 / 1.500", Sure(MediaProbe.EtiketSuresiniSec(Etiketli(1.5, 0.5), 1.4667)));
        Kontrol("Son kare okunamadı: değişmez", "0.500 / 1.000", Sure(MediaProbe.EtiketSuresiniSec(Etiketli(1.0, 0.5), null)));
        Kontrol("İkisine de uymuyor: değişmez", "0.500 / 1.000", Sure(MediaProbe.EtiketSuresiniSec(Etiketli(1.0, 0.5), 1.6)));

        // x264 ek parametre adları küçük harfe: "CRF=20" x264'te tanınmazdı.
        Console.WriteLine();
        Console.WriteLine("--- x264 ek parametre adları, doğrulamayı geçemeyen çıktının adı, kesin alt sınır");
        var buyuk = Varsayilanlar.YouTube();
        buyuk.Video.X264.EkParametreler = "CRF=20:No-Fast-Pskip:Ref=2";
        Kontrol("Ek hız kontrolü büyük harfle", "crf=20", ArgsBuilder.X264EkHizKontrolu(buyuk.Video.X264) is { } hiz ? hiz.Ad + "=" + hiz.Deger : "yok");
        k = " " + string.Join(' ', ArgsBuilder.Olustur(buyuk, izgara, "KAYNAK.mkv", SesSecimi.Yok, "CIKTI.mov", "GECIS").Gecisler[0]) + " ";
        Iceriyor("x264 ek parametreler küçük harf", k, ":no-fast-pskip:ref=2:crf=20 ");
        Icermiyor("x264 ek parametreler küçük harf", k, "CRF");

        var cikti = Path.Combine("D:", "Video", "film_YouTube.mov");
        Kontrol("Doğrulanamayan çıktının adı", "film_YouTube.dogrulanamadi.mov", Path.GetFileName(Exporter.SaklamaYolu(cikti, ".dogrulanamadi", ".mov", 1)));
        Kontrol("Hedefi aşan çıktının ikinci adı", "film_YouTube.hedef-asildi_2.mov", Path.GetFileName(Exporter.SaklamaYolu(cikti, ".hedef-asildi", ".mov", 2)));
        var uzun = Path.Combine("D:", new string('a', 250) + ".mov");
        Kontrol("Uzun adda 255 karakter sınırı", "255", Path.GetFileName(Exporter.SaklamaYolu(uzun, ".dogrulanamadi", ".mov", 12)).Length.ToString(CultureInfo.InvariantCulture));

        var wav = Varsayilanlar.YouTube();
        wav.Ses.Kodlayici = SesKodlayici.Wav;
        wav.Ses.WavBit = WavBitDerinligi.Bit16;
        wav.Ses.OrnekHizi = 48000;
        wav.Ses.Kanal = KanalModu.Stereo;
        var on = Kaynak(1920, 1080, 30, "h264", "High", 40) with { DurationSeconds = 100, VideoSuresi = 100, HasAudio = true };
        var sesSecimi = new SesSecimi(SesSecimTuru.Video, Kanal: 2) { OrnekHizi = 48000 };
        // 48000 × 16 bit × 2 kanal = 1536 kb/s; 100 sn → 19,2 MB; %95 → 18 240 000 bayt (CRF görüntü sayılmaz).
        Kontrol("Kesin alt sınır: WAV ses, x264 CRF", "18240000", BoyutTahmini.EnAz(wav, on, sesSecimi).ToString(CultureInfo.InvariantCulture));
        var cbr = Varsayilanlar.YouTube();
        cbr.Video.X264.Mod = X264Modu.Cbr;
        cbr.Video.X264.BitHizi = 8000;
        // x264 CBR kesin alt sınır değil (0.23.9; FFmpeg 9.0.3: ek parametresiz 1 sn'lik kodlama 0,95 × bit hızının
        // altında, filler=0 + vbv-maxrate ile dolgu tamamen kalkıyor): görüntü sayılmaz, AAC de sayılmaz → 0.
        Kontrol("Kesin alt sınır: x264 CBR, AAC (görüntü sayılmaz)", "0", BoyutTahmini.EnAz(cbr, on, sesSecimi).ToString(CultureInfo.InvariantCulture));
        var kisa = on with { DurationSeconds = 1, VideoSuresi = 1 };
        Kontrol("Kesin alt sınır: x264 CBR, 1 sn, ek parametresiz", "0", BoyutTahmini.EnAz(cbr, kisa, sesSecimi).ToString(CultureInfo.InvariantCulture));
        var cbrEk = Varsayilanlar.YouTube();
        cbrEk.Video.X264.Mod = X264Modu.Cbr;
        cbrEk.Video.X264.BitHizi = 8000;
        cbrEk.Video.X264.EkParametreler = "filler=0:vbv-maxrate=16000";
        Kontrol("Kesin alt sınır: x264 CBR, filler=0 + vbv-maxrate", "0", BoyutTahmini.EnAz(cbrEk, on, sesSecimi).ToString(CultureInfo.InvariantCulture));
        var cbrWav = Varsayilanlar.YouTube();
        cbrWav.Video.X264.Mod = X264Modu.Cbr;
        cbrWav.Video.X264.BitHizi = 8000;
        cbrWav.Ses.Kodlayici = SesKodlayici.Wav;
        cbrWav.Ses.WavBit = WavBitDerinligi.Bit16;
        cbrWav.Ses.OrnekHizi = 48000;
        cbrWav.Ses.Kanal = KanalModu.Stereo;
        // Yalnızca WAV ses sayılır: 18 240 000 bayt (yukarıdaki CRF + WAV ile aynı).
        Kontrol("Kesin alt sınır: x264 CBR + WAV (yalnızca ses)", "18240000", BoyutTahmini.EnAz(cbrWav, on, sesSecimi).ToString(CultureInfo.InvariantCulture));
        Kontrol("Kesin alt sınır: CRF, AAC (bilinmiyor)", "0", BoyutTahmini.EnAz(Varsayilanlar.YouTube(), on, sesSecimi).ToString(CultureInfo.InvariantCulture));
        // Uyarı tahmini x264 CBR'de kalır (yalnızca uyarı; ret değil).
        Kontrol("x264 CBR tahmini var (uyarı için)", "True", (BoyutTahmini.Hesapla(cbr, on, sesSecimi) is { Bayt: > 0 }).ToString());

        // Hedef MB'de ilk çıktı aşınca (0.23.9, Codex'in RTX testi: 1 MB + QP üst sınırı 5): ikinci kodlamanın görüntü bütçesi
        // 32 kb/s'nin altına inecekse yeniden denenmez; ilk çıktı ".hedef-asildi" adıyla saklanır, günlük yazılır (eskiden
        // dosya silinip "ses ve kap" iletisi çıkıyordu). 10 MB hedef, 100 sn, AAC 128: görüntü ~623 kb/s × pay.
        var hedef = Varsayilanlar.YouTube();
        hedef.Video.HedefMb = 10;
        Kontrol("Hedef MB: yeniden deneme payı (×1000)", "425", Math.Round(VideoCiktisi.YenidenDenemePayi(hedef, 20_000_000) * 1000).ToString(CultureInfo.InvariantCulture));
        Kontrol("Hedef MB: 20 MB çıktı yeniden denenir", "True", VideoCiktisi.YenidenDenenebilir(hedef, on, sesSecimi, 20_000_000).ToString());
        Kontrol("Hedef MB: 400 MB çıktı yeniden denenmez (bütçe < 32 kb/s)", "False", VideoCiktisi.YenidenDenenebilir(hedef, on, sesSecimi, 400_000_000).ToString());
        Kontrol("Hedef MB: eşik = Butce'nin sınırı", "True",
            (VideoCiktisi.ButceKbps(hedef, on, sesSecimi, VideoCiktisi.YenidenDenemePayi(hedef, 400_000_000)) < VideoCiktisi.EnAzButceKbps).ToString());
        // Sınırın iki yanı (Codex): YenidenDenenebilir ile ikinci Butce aynı yuvarlanmış bütçeyi kullanmalı — tam 32 kb/s
        // yeniden denenir (Butce atmaz), 31 kb/s'de çıktı saklanır (Butce atar).
        long bayt32 = 0, bayt31 = 0;
        for (long b = 100_000_000; b <= 300_000_000 && (bayt32 == 0 || bayt31 == 0); b += 50_000)
        {
            var kbps = VideoCiktisi.ButceKbps(hedef, on, sesSecimi, VideoCiktisi.YenidenDenemePayi(hedef, b));
            if (kbps == 32 && bayt32 == 0) bayt32 = b;
            if (kbps == 31 && bayt31 == 0) bayt31 = b;
        }
        bool Atar(long b)
        {
            try { VideoCiktisi.Butce(hedef.Kopya(), on, sesSecimi, VideoCiktisi.YenidenDenemePayi(hedef, b)); return false; }
            catch (InvalidOperationException) { return true; }
        }
        Kontrol("Hedef MB: bütçe tam 32 kb/s → yeniden denenir, Butce atmaz", "True False",
            bayt32 > 0 ? VideoCiktisi.YenidenDenenebilir(hedef, on, sesSecimi, bayt32) + " " + Atar(bayt32) : "bulunamadı");
        Kontrol("Hedef MB: bütçe 31 kb/s → saklanır, Butce atar", "False True",
            bayt31 > 0 ? VideoCiktisi.YenidenDenenebilir(hedef, on, sesSecimi, bayt31) + " " + Atar(bayt31) : "bulunamadı");
        var saklaKlasoru = Path.Combine(Path.GetTempPath(), "relios-birim-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(saklaKlasoru);
        try
        {
            var yarim = Path.Combine(saklaKlasoru, "film_YouTube.mov.1a.part.mov");
            File.WriteAllBytes(yarim, [1, 2, 3]);
            var hata = Exporter.DogrulanamayaniSakla(new BoyutAsildi(400_000_000), hedef, yarim, Path.Combine(saklaKlasoru, "film_YouTube.mov"), ".mov", yenidenDenendi: false);
            Kontrol("Yeniden denenemeyen aşım: ileti", "True", hata.Message.Contains("Daha düşük bit hızıyla yeniden kodlamaya yer yok", StringComparison.Ordinal).ToString());
            Kontrol("Yeniden denenemeyen aşım: dosya saklandı", "True",
                (File.Exists(Path.Combine(saklaKlasoru, "film_YouTube.hedef-asildi.mov")) && hata.Message.EndsWith("Dosya ayrı adla saklandı: film_YouTube.hedef-asildi.mov", StringComparison.Ordinal)).ToString());
            var ikinci = Path.Combine(saklaKlasoru, "film_YouTube.mov.1b.part.mov");
            File.WriteAllBytes(ikinci, [4, 5]);
            var hata2 = Exporter.DogrulanamayaniSakla(new BoyutAsildi(12_000_000), hedef, ikinci, Path.Combine(saklaKlasoru, "film_YouTube.mov"), ".mov");
            Kontrol("İkinci kodlamada aşım: ileti ve sıradaki ad", "True",
                (hata2.Message.StartsWith("Çıktı hedef boyutu ikinci kodlamada da aştı", StringComparison.Ordinal) && File.Exists(Path.Combine(saklaKlasoru, "film_YouTube.hedef-asildi_2.mov"))).ToString());
        }
        finally
        {
            Directory.Delete(saklaKlasoru, recursive: true);
        }

        // Kişisel profillerde ad ve dosya eki çakışmaz (0.23.8'e kadar "A?" ile "A*" aynı eki, "_A_", alıyordu).
        Console.WriteLine();
        Console.WriteLine("--- Kişisel profil adı ve dosya eki, katı okunan yarım liste");
        var ayar = new AppSettings();
        ayar.ProfilEkle("A?", Profiles.YouTube);
        string Hata(Action eylem)
        {
            try { eylem(); return "kabul"; }
            catch (ArgumentException) { return "ret"; }
        }
        Kontrol("Aynı dosya ekini veren ad (A*)", "ret", Hata(() => ayar.ProfilEkle("A*", Profiles.YouTube)));
        Kontrol("Hazır profilin ekini veren ad (tiktok.)", "ret", Hata(() => ayar.ProfilEkle("tiktok.", Profiles.YouTube)));
        Kontrol("Farklı ad (B?)", "kabul", Hata(() => ayar.ProfilEkle("B?", Profiles.YouTube)));
        Kontrol("Boş ad önerisi (A*)", "A* (2)", ayar.BosProfilAdi("A*"));

        var anahtar1 = Guid.NewGuid().ToString("N");
        var anahtar2 = Guid.NewGuid().ToString("N");
        var bos = AyarDosyasi.Yaz(new ProfilAyarlari());
        var dosya = "{\"ozel_profiller\":{" +
                    $"\"{anahtar1}\":{{\"Ad\":\"A?\",\"Temel\":\"YouTube\",\"Ayarlar\":{bos},\"Fabrika\":{{\"zaman\":\"2026-12-01T00:00:00+03:00\",\"ayarlar\":{bos}}}}}," +
                    $"\"{anahtar2}\":{{\"Ad\":\"A*\",\"Temel\":\"YouTube\",\"Ayarlar\":{bos},\"Fabrika\":{{\"zaman\":\"2026-12-01T00:00:00+03:00\",\"ayarlar\":{bos}}},\"Varsayilan\":{{\"zaman\":\"2026-12-01T00:00:00+03:00\",\"ayarlar\":null}}}}" +
                    "},\"on_ayarlar\":[{\"ad\":\"eski\",\"OzelProfilAdi\":\"A*\",\"profil\":\"YouTube\",\"ayarlar\":" + bos + "}]}";
        var okunan = AppSettings.Oku(dosya);
        Kontrol("Çakışan eski profil yeni ada geçer", "A?, A* (2)", okunan is null ? "okunamadı" : string.Join(", ", okunan.OzelProfiller.Values.Select(p => p.Ad)));
        Kontrol("Ona bağlı ön ayar yeni adı alır", "A* (2)", okunan?.OnAyarlar.FirstOrDefault()?.OzelProfilAdi ?? "yok");
        Kontrol("Ayarsız kendi varsayılan düşer", "yok", okunan?.OzelProfiller.GetValueOrDefault(anahtar2)?.Varsayilan is null ? "yok" : "var");

        // Yarım kalan liste katı okunur: boş (null) ayar bölümü programı kapatmaz, liste reddedilir.
        var klasor = Path.Combine(Path.GetTempPath(), "relios-birim-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(klasor);
        try
        {
            var video = Path.Combine(klasor, "video.mp4");
            File.WriteAllBytes(video, [0]);
            var liste = Path.Combine(klasor, "yarim-liste.json");
            new KuyrukKaydi(1, "YouTube", "YouTube", ExportProfileId.YouTube, Varsayilanlar.YouTube(), klasor,
                [new KuyrukDosyasi(video, null)]).Yaz(liste);
            Kontrol("Programın yazdığı liste okunur", "1", KuyrukKaydi.Oku(liste)?.Dosyalar.Count.ToString(CultureInfo.InvariantCulture) ?? "yok");
            var bozuk = File.ReadAllText(liste);
            var i = bozuk.IndexOf("\"Video\":", StringComparison.Ordinal);
            var j = bozuk.IndexOf("\"Ses\":", StringComparison.Ordinal);
            if (i > 0 && j > i)
            {
                File.WriteAllText(liste, bozuk[..i] + "\"Video\": null," + bozuk[j..]);
                string sonuc;
                try { sonuc = KuyrukKaydi.Oku(liste) is null ? "yok" : "okundu"; }
                catch (System.Text.Json.JsonException) { sonuc = "reddedildi"; }
                Kontrol("Görüntü ayarı boş (null) liste", "reddedildi", sonuc);
                foreach (var tasi in new[] { true, false })
                {
                    var ad = tasi ? "kuyruk" : "ayarlar";
                    var yol2 = Path.Combine(klasor, ad + ".json");
                    var eski = Path.Combine(klasor, ad + ".okunamayan.json");
                    File.WriteAllText(eski, "ilk");
                    for (var n = 0; n < 7; n++)
                    {
                        File.WriteAllText(yol2, $"bozuk{n}");
                        OkunamayanYedegi.Sakla(yol2, tasi);
                        if (n == 1) Kontrol(ad + " iki ayrı yedek", "bozuk0 bozuk1",
                            string.Join(" ", Directory.GetFiles(klasor, ad + ".okunamayan.*.json").Select(File.ReadAllText).Order()));
                    }
                    Kontrol(ad + " tarih ve benzersiz kimlik", "True",
                        Directory.GetFiles(klasor, ad + ".okunamayan.*.json").All(d =>
                            System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(d),
                                "^" + ad + @"\.okunamayan\.[0-9]{8}-[0-9]{6}-[0-9]{7}-[a-f0-9]{32}\.json$")).ToString());
                    Kontrol(ad + " beş tarihli yedek ve eski dosya", $"5 ilk {!tasi}",
                        $"{Directory.GetFiles(klasor, ad + ".okunamayan.*.json").Length} {File.ReadAllText(eski)} {File.Exists(yol2)}");
                }
                Kontrol("Okunamayan liste ayrı adla saklanır", "evet",
                    KuyrukKaydi.OkunamayaniSakla(liste) && Directory.GetFiles(klasor, "yarim-liste.okunamayan.*.json").Length == 1 && !File.Exists(liste) ? "evet" : "hayır");
            }
            else
            {
                Kontrol("Liste dosyasında görüntü / ses ayarı", "var", "yok");
            }
        }
        finally
        {
            try { Directory.Delete(klasor, recursive: true); } catch (IOException) { }
        }

        YerelYolKontrolu();
    }

    /// <summary>Sembolik bağlantı üzerinden ağ paylaşımı yerel sayılmaz (Windows; bağlantı oluşturulamıyorsa atlanır).</summary>
    private static void YerelYolKontrolu()
    {
        Console.WriteLine();
        Console.WriteLine("--- Yerel yol: sembolik bağlantı, subst");
        if (!OperatingSystem.IsWindows())
        {
            Console.WriteLine("Windows değil: atlandı.");
            return;
        }

        var klasor = Path.Combine(Path.GetTempPath(), "relios-yerel-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(klasor);
        try
        {
            Kontrol("Yerel klasör", "yerel", YerelYol.Uygun(Path.Combine(klasor, "cikti.mp4")) ? "yerel" : "ağ");
            Kontrol("UNC yolu", "ağ", YerelYol.Uygun(@"\\sunucu\paylasim\video.mp4") ? "yerel" : "ağ");
            var yerelHedef = Path.Combine(klasor, "hedef");
            Directory.CreateDirectory(yerelHedef);
            var agBaglantisi = Path.Combine(klasor, "ag");
            var yerelBaglanti = Path.Combine(klasor, "yerel");
            try
            {
                // Bağlantı oluşturmak hedefe dokunmaz (sunucu yok: ağa gidilmez).
                Directory.CreateSymbolicLink(agBaglantisi, @"\\relios-olmayan-sunucu\paylasim");
                Directory.CreateSymbolicLink(yerelBaglanti, yerelHedef);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Console.WriteLine("Sembolik bağlantı oluşturulamadı (yetki): atlandı. " + ex.Message);
                return;
            }

            Kontrol("Ağ paylaşımına sembolik bağlantı", "ağ", YerelYol.Uygun(Path.Combine(agBaglantisi, "video.mp4")) ? "yerel" : "ağ");
            Kontrol("Yerel klasöre sembolik bağlantı", "yerel", YerelYol.Uygun(Path.Combine(yerelBaglanti, "video.mp4")) ? "yerel" : "ağ");
        }
        finally
        {
            try { Directory.Delete(klasor, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
