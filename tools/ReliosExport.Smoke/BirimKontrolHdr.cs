using System.Globalization;
using System.Text;
using ReliosExport.Core;
using ReliosExport.Core.Ayarlar;

/// <summary>
/// HDR (PQ / HLG) → SDR dönüşümünün video gerektirmeyen kontrolleri: renk matematiği (BT.2100, BT.2087, BT.2408;
/// beklenenler numpy ile bağımsız hesaplandı), dönüşüm tabloları, süzgeç zinciri ve ölçüm komutu, dosya yolunun kaçışı,
/// kaynağın okunması (akış / kare düzeyinde aktarım, Dolby Vision), satırdaki ve ipucundaki yazılar.
/// </summary>
internal static partial class BirimKontrol
{
    private static void Yakin(string ad, double beklenen, double cikti, double pay) =>
        Kontrol(ad, beklenen.ToString("0.######", CultureInfo.InvariantCulture) + " ±" + pay.ToString("0.######", CultureInfo.InvariantCulture),
            Math.Abs(beklenen - cikti) <= pay
                ? beklenen.ToString("0.######", CultureInfo.InvariantCulture) + " ±" + pay.ToString("0.######", CultureInfo.InvariantCulture)
                : cikti.ToString("0.########", CultureInfo.InvariantCulture));

    /// <summary>HDR kaynak (ffprobe'un okuduğu gibi): 1920×1080 60 fps HEVC 10 bit, BT.2020, sınırlı aralık.</summary>
    private static MediaInfo HdrKaynak(string aktarim, string primer = "bt2020", string matris = "bt2020nc", string aralik = "tv",
        int w = 1920, int h = 1080, int donme = 0) =>
        new(w, h, 1, 1, donme, 10, true, 60, matris, aktarim, aralik)
        {
            ColorPrimaries = primer,
            VideoCodec = "hevc",
            VideoProfil = "Main 10",
            VideoSeviye = 153,
            PikselBicimi = "yuv420p10le",
        };

    /// <summary>Tablonun satırları (ilk satır boyut; 1B'de "DOMAIN_" satırları başlıktan sonra).</summary>
    private static string[] Satirlar(byte[] tablo) => Encoding.ASCII.GetString(tablo).Split('\n', StringSplitOptions.RemoveEmptyEntries);

    private static double[] Degerler(string satir) =>
        satir.Split(' ').Select(x => double.Parse(x, NumberStyles.Float, CultureInfo.InvariantCulture)).ToArray();

    private static void HdrDonusumu()
    {
        Console.WriteLine();
        Console.WriteLine("--- HDR (PQ / HLG) → SDR: renk matematiği (beklenenler numpy ile bağımsız hesaplandı)");

        // BT.2087: BT.2020 → BT.709 (doğrusal ışıkta); renk koordinatlarından.
        var m = Hdr.Bt709Matrisi("bt2020");
        double[,] bt2087 =
        {
            { 1.6604910021, -0.5876411388, -0.0728498633 },
            { -0.1245504745, 1.1328998971, -0.0083494226 },
            { -0.0181507634, -0.100578898, 1.1187296614 },
        };
        string[] adlar = ["rr", "rg", "rb", "gr", "gg", "gb", "br", "bg", "bb"];
        for (var i = 0; i < 3; i++)
        {
            for (var j = 0; j < 3; j++)
            {
                Yakin("BT.2020 → BT.709 " + adlar[(i * 3) + j], bt2087[i, j], m[i, j], 1e-7);
            }
        }

        var p3 = Hdr.Bt709Matrisi("smpte432");
        Yakin("P3 (D65) → BT.709 rr", 1.2249401763, p3[0, 0], 1e-7);
        Yakin("P3 (D65) → BT.709 bg", -0.0786360456, p3[2, 1], 1e-7);
        var bir = Hdr.Bt709Matrisi("bt709");
        Yakin("BT.709 → BT.709 birim (rr)", 1, bir[0, 0], 1e-12);
        Yakin("BT.709 → BT.709 birim (rg)", 0, bir[0, 1], 1e-12);
        foreach (var pr in new[] { "bt2020", "smpte432" })
        {
            var mm = Hdr.Bt709Matrisi(pr);
            for (var i = 0; i < 3; i++)
            {
                // Beyaz (1, 1, 1) beyaz kalır: satırların toplamı 1.
                Yakin($"{pr} → BT.709 beyaz korunur (satır {i + 1})", 1, mm[i, 0] + mm[i, 1] + mm[i, 2], 1e-12);
            }
        }

        var y2020 = Hdr.Parlaklik("bt2020");
        Yakin("BT.2020 parlaklık R (BT.2100: 0,2627)", 0.262700212, y2020.R, 1e-8);
        Yakin("BT.2020 parlaklık G (0,6780)", 0.6779980715, y2020.G, 1e-8);
        Yakin("BT.2020 parlaklık B (0,0593)", 0.0593017165, y2020.B, 1e-8);
        Yakin("BT.709 parlaklık G (0,7152)", 0.7151686788, Hdr.Parlaklik("bt709").G, 1e-8);

        // PQ (ST 2084): BT.2408'in referans beyazı 203 nit = PQ %58.
        Yakin("PQ 100 nit", 0.508078421517399, Hdr.PqKodla(100), 1e-12);
        Yakin("PQ 203 nit (BT.2408: %58)", 0.5806888810416109, Hdr.PqKodla(203), 1e-12);
        Yakin("PQ 1000 nit", 0.751827096247041, Hdr.PqKodla(1000), 1e-12);
        Yakin("PQ 10000 nit", 1, Hdr.PqKodla(10000), 1e-12);
        Yakin("PQ 0,5 → nit", 92.24570899406527, Hdr.PqCoz(0.5), 1e-9);
        Yakin("PQ 1 → 10000 nit", 10000, Hdr.PqCoz(1), 1e-9);
        Yakin("PQ 0 → 0 nit", 0, Hdr.PqCoz(0), 1e-12);
        foreach (var nit in new[] { 0.01, 1, 100, 203, 1000, 4000, 10000 })
        {
            Yakin($"PQ gidiş-dönüş {nit} nit", nit, Hdr.PqCoz(Hdr.PqKodla(nit)), nit * 1e-9);
        }

        // HLG (BT.2100): %75 sinyal 1000 nit ekranda 203 nit (BT.2408'in referans beyazı).
        Yakin("HLG ters OETF 0,5 → 1/12", 1.0 / 12, Hdr.HlgSahne(0.5), 1e-12);
        Yakin("HLG ters OETF 0,75", 0.26496255978640015, Hdr.HlgSahne(0.75), 1e-9);
        Yakin("HLG ters OETF 1 → 1", 1, Hdr.HlgSahne(1), 1e-6);
        var gri75 = Hdr.HlgEkran(0.75, 0.75, 0.75, y2020);
        Yakin("HLG %75 gri → 203 nit (1000 nit ekran)", 203.1521453536661, gri75.R * Hdr.HlgEkranTepesi, 1e-6);
        Yakin("HLG siyah → 0", 0, Hdr.HlgEkran(0, 0, 0, y2020).G, 1e-12);

        // Mobius (FFmpeg tonemap ile aynı): tepe 1'e, doğrusal kısım 0,3'e kadar.
        var tepe = 1000 / 203.0;
        Yakin("Mobius 0,3 → 0,3 (doğrusal kısım)", 0.3, Hdr.Mobius(0.3, 0.3, tepe), 1e-12);
        Yakin("Mobius 1 (tepe 1000 nit)", 0.6786475433442772, Hdr.Mobius(1, 0.3, tepe), 1e-9);
        Yakin("Mobius 2 (tepe 1000 nit)", 0.8553573824586164, Hdr.Mobius(2, 0.3, tepe), 1e-9);
        Yakin("Mobius tepe → 1", 1, Hdr.Mobius(tepe, 0.3, tepe), 1e-9);
        var artan = true;
        var onceki = -1.0;
        for (var x = 0.0; x <= tepe; x += 0.001)
        {
            var yv = Hdr.Mobius(x, 0.3, tepe);
            artan &= yv > onceki;
            onceki = yv;
        }

        Kontrol("Mobius 0..tepe boyunca artıyor", "True", artan.ToString());
        Yakin("Mobius 0,3'te eğim 1 (sağdan)", 1, (Hdr.Mobius(0.300001, 0.3, tepe) - 0.3) / 0.000001, 1e-4);

        Console.WriteLine();
        Console.WriteLine("--- HDR: dönüşüm tabloları (.cube; Türkçe ayarlı bilgisayarda da noktalı sayı)");
        var eskiKultur = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
        try
        {
            var pq = Satirlar(Hdr.PqTablosu());
            Kontrol("PQ tablosu: başlık", "LUT_1D_SIZE 65536", pq[0]);
            Kontrol("PQ tablosu: satır sayısı", "65537", pq.Length.ToString(CultureInfo.InvariantCulture));
            Kontrol("PQ tablosu: üç kanal aynı", "True", (Degerler(pq[30000]).Distinct().Count() == 1).ToString());
            Yakin("PQ tablosu: 0", 0, Degerler(pq[1])[0], 0);
            Yakin("PQ tablosu: orta (32768)", 0.45444709734005456, Degerler(pq[1 + 32768])[0], 1e-9);
            Yakin("PQ tablosu: son (10000 / 203)", 10000 / 203.0, Degerler(pq[^1])[0], 1e-8);

            var sdr = Satirlar(Hdr.SdrTablosu());
            Yakin("SDR tablosu: orta (gama 1/2,4)", 0.7491583014797456, Degerler(sdr[1 + 32768])[0], 1e-9);
            Yakin("SDR tablosu: son", 1, Degerler(sdr[^1])[0], 0);

            var hlg = Satirlar(Hdr.HlgTablosu());
            Yakin("HLG tablosu: orta (V^2,4 · 1000 / 203)", 0.9333571891310126, Degerler(hlg[1 + 32768])[0], 1e-9);
            Yakin("HLG tablosu: son (1000 / 203)", 1000 / 203.0, Degerler(hlg[^1])[0], 1e-8);

            var olcum = Satirlar(Hdr.OlcumTablosu());
            Kontrol("Ölçüm tablosu: satır sayısı", "65537", olcum.Length.ToString(CultureInfo.InvariantCulture));
            Yakin("Ölçüm tablosu: orta (PQ, 5000 nit)", 0.9265483387768852, Degerler(olcum[1 + 32768])[0], 1e-9);
            Yakin("Ölçüm tablosu: 1330. satır (202,9 nit)", 0.5806605541499508, Degerler(olcum[1 + 1330])[0], 1e-9);
            Yakin("Ölçüm tablosu: son", 1, Degerler(olcum[^1])[0], 1e-9);

            var ekran = Satirlar(Hdr.HlgEkranTablosu("bt2020"));
            Kontrol("HLG ekran tablosu: başlık", "LUT_3D_SIZE 65", ekran[0]);
            Kontrol("HLG ekran tablosu: satır sayısı", (1 + (65 * 65 * 65)).ToString(CultureInfo.InvariantCulture),
                ekran.Length.ToString(CultureInfo.InvariantCulture));
            // Kırmızı en hızlı değişir: satır = 1 + b·65² + g·65 + r.
            var gri = Degerler(ekran[1 + (48 * 65 * 65) + (48 * 65) + 48]);
            Yakin("HLG ekran tablosu: %75 gri (R)", 0.5147451406146543, gri[0], 1e-7);
            Yakin("HLG ekran tablosu: %75 gri (B)", 0.5147451406146543, gri[2], 1e-7);
            var renkli = Degerler(ekran[1 + (0 * 65 * 65) + (32 * 65) + 64]);
            Yakin("HLG ekran tablosu: (1, 0,5, 0) R", 0.90922615, renkli[0], 1e-7);
            Yakin("HLG ekran tablosu: (1, 0,5, 0) G", 0.3228591216, renkli[1], 1e-7);
            Yakin("HLG ekran tablosu: (1, 0,5, 0) B", 0, renkli[2], 0);
            Yakin("HLG ekran tablosu: beyaz", 1, Degerler(ekran[^1])[1], 1e-7);

            Kontrol("En büyük tablosu (2×2×2: max(R, G, B))",
                "LUT_3D_SIZE 2|0 0 0|1 1 1|1 1 1|1 1 1|1 1 1|1 1 1|1 1 1|1 1 1",
                string.Join('|', Satirlar(Hdr.EnBuyukTablosu())));

            // Sayı satırları (başlık ve DOMAIN_ satırları dışında): yalnızca rakam, nokta, boşluk.
            var sayilar = new[] { Hdr.PqTablosu(), Hdr.HlgEkranTablosu("bt2020"), Hdr.SdrTablosu(), Hdr.OlcumTablosu(), Hdr.HlgTablosu() }
                .SelectMany(Satirlar)
                .Where(x => !x.StartsWith("LUT_", StringComparison.Ordinal) && !x.StartsWith("DOMAIN_", StringComparison.Ordinal))
                .ToList();
            Kontrol("Tablolarda virgül yok (Türkçe ayar)", "False", sayilar.Any(x => x.Contains(',')).ToString());
            Kontrol("Tablolarda yalnızca rakam, nokta, boşluk (üs, eksi, NaN yok)", "True",
                sayilar.All(x => x.All(c => char.IsAsciiDigit(c) || c is '.' or ' ')).ToString());
            Kontrol("Tablolarda her satırda üç sayı", "True", sayilar.All(x => x.Split(' ').Length == 3).ToString());
            Kontrol("Tablolar aynı içerikle yeniden üretilir", "True",
                Hdr.HlgEkranTablosu("bt2020").AsSpan().SequenceEqual(Hdr.HlgEkranTablosu("bt2020")).ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = eskiKultur;
        }

        Console.WriteLine();
        Console.WriteLine("--- HDR: süzgeç zincirindeki dosya yolu (FFmpeg'in iki kaçış düzeyi)");
        Kontrol("Yol: sürücü harfi ve boşluk",
            @"C\\:/Users/relio/AppData/Local/Temp/Relios Export/hdr-1/hdr1-pq.cube",
            Hdr.SuzgecYolu(@"C:\Users\relio\AppData\Local\Temp\Relios Export\hdr-1\hdr1-pq.cube"));
        Kontrol("Yol: kesme işareti", @"C\\:/Users/O\\\'Brien/a.cube", Hdr.SuzgecYolu(@"C:\Users\O'Brien\a.cube"));
        Kontrol("Yol: köşeli ayraç, virgül, noktalı virgül", @"D\\:/a\[1\]\,b\;c/x.cube", Hdr.SuzgecYolu(@"D:\a[1],b;c\x.cube"));
        Kontrol("Yol: Türkçe harf, %, =", "C\\\\:/Kullanıcılar/Çağrı Şen/%TEMP%=ğüşıöç/x.cube",
            Hdr.SuzgecYolu(@"C:\Kullanıcılar\Çağrı Şen\%TEMP%=ğüşıöç\x.cube"));

        Console.WriteLine();
        Console.WriteLine("--- HDR: kodlamanın süzgeç zinciri (TikTok varsayılanı; tablolar C:\\T\\h)");
        var plan = new HdrPlani(@"C:\T\h", tepe, true);
        string Vf(MediaInfo mi, ProfilAyarlari? a = null)
        {
            var komut = ArgsBuilder.Olustur(a ?? Varsayilanlar.TikTok0230(), mi, "KAYNAK.mov", SesSecimi.Yok, "CIKTI.mov", "GECIS").Gecisler[0].ToList();
            return komut[komut.IndexOf("-vf") + 1];
        }

        var silme = "sidedata=mode=delete:type=MASTERING_DISPLAY_METADATA,sidedata=mode=delete:type=CONTENT_LIGHT_LEVEL,"
                    + "sidedata=mode=delete:type=AMBIENT_VIEWING_ENVIRONMENT,sidedata=mode=delete:type=ICC_PROFILE,";
        var pqVf = Vf(HdrKaynak("smpte2084") with { HdrPlani = plan });
        Kontrol("PQ: zincir",
            silme
            + "scale=in_color_matrix=bt2020:in_range=tv:flags=lanczos+accurate_rnd+full_chroma_int,format=gbrpf32le,"
            + @"lut1d=file=C\\:/T/h/hdr1-pq.cube:interp=cubic,"
            + "colorchannelmixer=rr=1.6604910:rg=-0.5876411:rb=-0.0728499:gr=-0.1245505:gg=1.1328999:gb=-0.0083494:br=-0.0181508:bg=-0.1005789:bb=1.1187297,"
            + "setparams=color_primaries=bt709:color_trc=linear,"
            + "tonemap=tonemap=mobius:param=0.3:desat=0:peak=4.926108,"
            + @"lut1d=file=C\\:/T/h/hdr1-sdr.cube:interp=cubic,"
            + "setparams=color_primaries=bt709:color_trc=bt709,"
            + "scale=1920:1080:flags=lanczos:in_color_matrix=auto:out_range=tv:out_color_matrix=bt709,"
            + "setsar=1,format=yuv420p,setparams=color_primaries=bt709:color_trc=bt709",
            pqVf);

        var hlgVf = Vf(HdrKaynak("arib-std-b67") with { HdrPlani = plan with { Tepe = 1.2 } });
        Iceriyor("HLG", hlgVf,
            @"format=gbrpf32le,lut3d=file=C\\:/T/h/hdr1-hlg-ekran-bt2020.cube:interp=tetrahedral,lut1d=file=C\\:/T/h/hdr1-hlg.cube:interp=cubic,colorchannelmixer=");
        Icermiyor("HLG, tepe 244 nit (ton eşleme gerekmez)", hlgVf, "tonemap");
        Iceriyor("HLG, tepe 244 nit", hlgVf, @"setparams=color_primaries=bt709:color_trc=linear,lut1d=file=C\\:/T/h/hdr1-sdr.cube");

        var hlg709 = Vf(HdrKaynak("arib-std-b67", primer: "bt709", matris: "bt709") with { HdrPlani = plan });
        Iceriyor("HLG BT.709 primerli", hlg709, "scale=in_color_matrix=bt709:in_range=tv:");
        Iceriyor("HLG BT.709 primerli", hlg709, "hdr1-hlg-ekran-bt709.cube");
        Icermiyor("HLG BT.709 primerli (renk matrisi gerekmez)", hlg709, "colorchannelmixer");

        var p3Vf = Vf(HdrKaynak("smpte2084", primer: "smpte432") with { HdrPlani = plan });
        Iceriyor("PQ P3 (D65)", p3Vf, "colorchannelmixer=rr=1.2249402:rg=-0.2249402:rb=0.0000000:gr=-0.0420570:gg=1.0420570:gb=0.0000000:");
        Icermiyor("Renk matrisinde eksi sıfır yok", p3Vf, "-0.0000000");

        var etiketsiz = Vf(HdrKaynak("smpte2084", primer: "unknown", matris: "unknown", aralik: "unknown") with { HdrPlani = plan });
        Iceriyor("PQ etiketsiz matris / aralık: BT.2020, sınırlı", etiketsiz, "scale=in_color_matrix=bt2020:in_range=tv:");
        Iceriyor("PQ etiketsiz primer: BT.2020", etiketsiz, "colorchannelmixer=rr=1.6604910:");
        var tam = Vf(HdrKaynak("smpte2084", aralik: "pc") with { HdrPlani = plan });
        Iceriyor("PQ tam aralık", tam, "scale=in_color_matrix=bt2020:in_range=pc:");

        var kirpma = Varsayilanlar.TikTok0230();
        kirpma.Video.Cozunurluk = CozunurlukModu.Hedef;
        kirpma.Video.Genislik = 1080;
        kirpma.Video.Yukseklik = 1920;
        kirpma.Video.Oran = OranUyumu.OrtadanKirp;
        var kirpVf = Vf(HdrKaynak("smpte2084") with { HdrPlani = plan }, kirpma);
        Iceriyor("Ortadan kırpma: önce kırpma, sonra HDR", kirpVf, ArgsBuilder.KirpmaSuzgeci(kirpma, HdrKaynak("smpte2084")) + "," + silme);
        Iceriyor("Ortadan kırpma: HDR'den sonra ölçek", kirpVf,
            "setparams=color_primaries=bt709:color_trc=bt709,scale=1080:1920:flags=lanczos:");

        var kenar = Varsayilanlar.TikTok0230();
        kenar.Video.Cozunurluk = CozunurlukModu.Hedef;
        kenar.Video.Genislik = 1080;
        kenar.Video.Yukseklik = 1920;
        kenar.Video.Oran = OranUyumu.KenarEkle;
        Iceriyor("Siyah kenar: önce HDR, sonra ölçek + kenar", Vf(HdrKaynak("smpte2084") with { HdrPlani = plan }, kenar),
            "setparams=color_primaries=bt709:color_trc=bt709,scale=1080:1920:force_original_aspect_ratio=decrease");

        var sabit = Varsayilanlar.TikTok0230();
        sabit.Video.KareHiziModu = KareHiziModu.Sabit;
        sabit.Video.KareHizi = "30000/1001";
        Iceriyor("Sabit kare hızı: önce fps, sonra HDR", Vf(HdrKaynak("smpte2084") with { HdrPlani = plan }, sabit),
            "fps=30000/1001," + silme);

        var nvdec = Varsayilanlar.TikTok0230();
        nvdec.Video.Kodlayici = VideoKodlayici.Nvenc;
        nvdec.Video.Nvenc.GpuCozme = true;
        Iceriyor("NVDEC: önce kaynağın piksel biçimi, sonra HDR", Vf(HdrKaynak("arib-std-b67") with { HdrPlani = plan }, nvdec),
            "format=yuv420p10le," + silme);

        var sdrVf = Vf(new MediaInfo(1920, 1080, 1, 1, 0, 10, true, 60, "bt709", "bt709", "tv") { ColorPrimaries = "bt709", PikselBicimi = "yuv420p" });
        Kontrol("SDR kaynak: zincir değişmedi (0.16.1 ile aynı)",
            "scale=1920:1080:flags=lanczos:in_color_matrix=auto:out_range=tv:out_color_matrix=bt709,setsar=1,format=yuv420p,setparams=color_primaries=bt709:color_trc=bt709",
            sdrVf);

        // Matris BT.709'a çevriliyorsa (SD BT.601, SDR BT.2020) ve çıktı 4:4:4 ise renk örnekleri tam çözünürlükte
        // aradeğerlenir, yuvarlama hassas (accurate_rnd+full_chroma_int; 0.17.1). 4:2:0 / 4:2:2 çıktıda 0.16.1'deki gibi
        // (0.17.0'daki yalnızca full_chroma_int 4:2:0'da 10 bitte renkleri biraz kötüleştiriyordu).
        var sd = new MediaInfo(640, 480, 1, 1, 0, 10, true, 25, null, null, null) { PikselBicimi = "yuv420p" };
        var sd601 = new MediaInfo(720, 576, 1, 1, 0, 10, true, 25, "smpte170m", "bt709", "tv") { PikselBicimi = "yuv420p" };
        var sdr2020 = new MediaInfo(1920, 1080, 1, 1, 0, 10, true, 30, "bt2020nc", "bt2020-10", "tv") { ColorPrimaries = "bt2020", PikselBicimi = "yuv420p10le" };
        var hd = new MediaInfo(1920, 1080, 1, 1, 0, 10, true, 30, null, null, null) { PikselBicimi = "yuv420p" };
        var hd709 = new MediaInfo(1920, 1080, 1, 1, 0, 10, true, 30, "bt709", "bt709", "tv") { PikselBicimi = "yuv420p" };
        var rgbKaynak = new MediaInfo(1920, 1080, 1, 1, 0, 10, true, 30, "gbr", "bt709", "pc") { PikselBicimi = "gbrp" };
        ProfilAyarlari X264Profil(string profil)
        {
            var profilAyari = Varsayilanlar.TikTok0230();
            profilAyari.Video.X264.Profil = profil;
            return profilAyari;
        }

        var nvenc444 = Varsayilanlar.TikTok0230();
        nvenc444.Video.Kodlayici = VideoKodlayici.Nvenc;
        nvenc444.Video.Nvenc.Profil = "high444p";
        var nvenc420 = Varsayilanlar.TikTok0230();
        nvenc420.Video.Kodlayici = VideoKodlayici.Nvenc;
        const string Tam = "+accurate_rnd+full_chroma_int";
        foreach (var (ad, kaynak, ayar, beklenen) in new (string, MediaInfo, ProfilAyarlari?, string)[]
                 {
                     ("etiketsiz SD (BT.601 kabul edilir) · 4:2:0: 0.16.1'deki gibi", sd, null, "flags=lanczos:in_color_matrix=bt601:"),
                     ("BT.601 etiketli · 4:2:0: 0.16.1'deki gibi", sd601, null, "flags=lanczos:in_color_matrix=auto:"),
                     ("SDR BT.2020 10 bit · 4:2:0: primer dönüşümünden sonra BT.709", sdr2020, null, "flags=lanczos:in_color_matrix=bt709:"),
                     ("SDR BT.2020 10 bit · High 10 (4:2:0, 10 bit): primer dönüşümünden sonra BT.709", sdr2020, X264Profil("high10"), "flags=lanczos:in_color_matrix=bt709:"),
                     ("BT.601 etiketli · High 4:2:2: 0.16.1'deki gibi", sd601, X264Profil("high422"), "flags=lanczos:in_color_matrix=auto:"),
                     ("BT.601 etiketli · NVENC 4:2:0: 0.16.1'deki gibi", sd601, nvenc420, "flags=lanczos:in_color_matrix=auto:"),
                     ("etiketsiz SD · x264 High 4:4:4: tam çözünürlüklü renk", sd, X264Profil("high444"), $"flags=lanczos{Tam}:in_color_matrix=bt601:"),
                     ("BT.601 etiketli · x264 High 4:4:4: tam çözünürlüklü renk", sd601, X264Profil("high444"), $"flags=lanczos{Tam}:in_color_matrix=auto:"),
                     ("SDR BT.2020 10 bit · x264 High 4:4:4: tam çözünürlüklü renk", sdr2020, X264Profil("high444"), $"flags=lanczos{Tam}:in_color_matrix=bt709:"),
                     ("BT.601 etiketli · NVENC High 4:4:4: tam çözünürlüklü renk", sd601, nvenc444, $"flags=lanczos{Tam}:in_color_matrix=auto:"),
                     ("etiketsiz HD (BT.709 kabul edilir: dönüşmez)", hd, null, "flags=lanczos:in_color_matrix=bt709:"),
                     ("etiketsiz HD · High 4:4:4 (dönüşmez)", hd, X264Profil("high444"), "flags=lanczos:in_color_matrix=bt709:"),
                     ("BT.709 (dönüşmez)", hd709, null, "flags=lanczos:in_color_matrix=auto:"),
                     ("BT.709 · High 4:4:4 (dönüşmez)", hd709, X264Profil("high444"), "flags=lanczos:in_color_matrix=auto:"),
                     ("RGB kaynak (dönüşmez: R'G'B' → YUV)", rgbKaynak, null, "flags=lanczos:in_color_matrix=auto:"),
                     ("RGB kaynak · High 4:4:4 (dönüşmez)", rgbKaynak, X264Profil("high444"), "flags=lanczos:in_color_matrix=auto:"),
                 })
        {
            Iceriyor("Matris dönüşümü: " + ad, Vf(kaynak, ayar), beklenen);
        }

        Iceriyor("Geniş gamutlu SDR kaynak ölçeklemeden önce BT.709 olur", Vf(sdr2020),
            "colorspace=all=bt709:range=tv:ispace=bt2020nc:irange=tv:iprimaries=bt2020");
        // 4:2:0 çıktıda 0.16.1'in zinciri (bütün süzgeç dizisi; 0.17.0'da "+full_chroma_int" vardı).
        Kontrol("Matris dönüşümü: etiketsiz SD · 4:2:0 süzgeç dizisi 0.16.1'inkiyle aynı",
            "scale=640:480:flags=lanczos:in_color_matrix=bt601:out_range=tv:out_color_matrix=bt709,setsar=1,format=yuv420p,setparams=color_primaries=bt709:color_trc=bt709",
            Vf(sd));

        var hassas = Varsayilanlar.TikTok0230();
        hassas.Video.HassasYuvarlama = true;
        Iceriyor("Hassas yuvarlama açıkken her kaynakta",
            Vf(new MediaInfo(1920, 1080, 1, 1, 0, 10, true, 30, "bt709", "bt709", "tv") { PikselBicimi = "yuv420p" }, hassas),
            "flags=lanczos+accurate_rnd+full_chroma_int:in_color_matrix=auto:");
        Kontrol("HDR kaynakta matris dönüşümü sayılmaz (dönüşüm zinciri R'G'B' verir)", "False",
            ArgsBuilder.MatrisCevriliyor(HdrKaynak("smpte2084")).ToString());

        string hata;
        try
        {
            Vf(HdrKaynak("smpte2084"));
            hata = "hata yok";
        }
        catch (InvalidOperationException)
        {
            hata = "InvalidOperationException";
        }

        Kontrol("HDR kaynak dönüşüm hazırlanmadan kodlanmaz", "InvalidOperationException", hata);

        var cikis = string.Join(' ', ArgsBuilder.Olustur(Varsayilanlar.TikTok0230(), HdrKaynak("smpte2084") with { HdrPlani = plan },
            "KAYNAK.mov", SesSecimi.Yok, "CIKTI.mov", "GECIS").Gecisler[0]);
        Iceriyor("HDR çıktısı BT.709 etiketli", cikis, " -color_range tv -colorspace bt709 -color_primaries bt709 -color_trc bt709 ");

        Console.WriteLine();
        Console.WriteLine("--- HDR: en parlak yerin ölçümü");
        var olcumKomutu = string.Join(' ', Hdr.OlcumKomutu(Varsayilanlar.TikTok0230(), HdrKaynak("smpte2084"), "KAYNAK.mov", @"C:\T\h"));
        Iceriyor("Ölçüm komutu: yalnızca görüntü", olcumKomutu, " -i KAYNAK.mov -map 0:V:0 -an -sn -dn -vf ");
        Iceriyor("Ölçüm komutu: doğrusal ışık",
            olcumKomutu,
            "-vf scale=in_color_matrix=bt2020:in_range=tv:flags=lanczos+accurate_rnd+full_chroma_int,format=gbrpf32le,"
            + @"lut1d=file=C\\:/T/h/hdr1-pq.cube:interp=cubic,colorchannelmixer=rr=1.6604910:");
        Iceriyor("Ölçüm komutu: 10000 nit'e göre, 8×8 ortalama, PQ, en büyük RGB, YMAX",
            olcumKomutu,
            @"setparams=color_primaries=bt709:color_trc=linear,colorchannelmixer=rr=0.0203:gg=0.0203:bb=0.0203,scale=iw/8:ih/8:flags=area,"
            + @"lut1d=file=C\\:/T/h/hdr1-olcum.cube:interp=cubic,"
            + @"lut3d=file=C\\:/T/h/hdr1-enbuyuk.cube:interp=tetrahedral,format=gbrp16le,mergeplanes=format=yuv444p16le,signalstats,"
            + "metadata=mode=print:key=lavfi.signalstats.YMAX -progress pipe:1 -stats_period 0.5 -f null -");
        Icermiyor("Ölçüm komutu: tablolar dışında silme yok", olcumKomutu, "sidedata");
        Iceriyor("Ölçüm komutu: kırpılacaksa yalnızca kalan yer",
            string.Join(' ', Hdr.OlcumKomutu(kirpma, HdrKaynak("smpte2084"), "KAYNAK.mov", @"C:\T\h")), "-vf " + ArgsBuilder.KirpmaSuzgeci(kirpma, HdrKaynak("smpte2084")) + ",scale=");
        var olcumNvdec = string.Join(' ', Hdr.OlcumKomutu(nvdec, HdrKaynak("arib-std-b67"), "KAYNAK.mov", @"C:\T\h"));
        Iceriyor("Ölçüm komutu: NVDEC", olcumNvdec, "-hwaccel cuda -i KAYNAK.mov ");
        Iceriyor("Ölçüm komutu: NVDEC", olcumNvdec, "-vf format=yuv420p10le,scale=");
        Iceriyor("Ölçüm komutu: HLG", olcumNvdec, "hdr1-hlg-ekran-bt2020.cube:interp=tetrahedral,lut1d=file=");

        // 1000 nit'in PQ'si 16 bit: 49271 → 4,9261.
        Yakin("Tepe: YMAX 49271 → 1000 nit", 4.926116130076373,
            Hdr.TepeOku(["[Parsed_metadata_14 @ 000001] frame:0    pts:0", "[Parsed_metadata_14 @ 000001] lavfi.signalstats.YMAX=49271"]) ?? -1, 1e-6);
        Yakin("Tepe: karelerin en büyüğü", Hdr.TepeDegeri(50000 / 65535.0),
            Hdr.TepeOku(["lavfi.signalstats.YMAX=31000", "x lavfi.signalstats.YMAX=50000", "lavfi.signalstats.YMAX=12", "lavfi.signalstats.YMAX=bozuk"]) ?? -1, 1e-12);
        Kontrol("Tepe: satır yoksa ölçülemedi", "null", Hdr.TepeOku(["frame:0", "başka satır"])?.ToString(CultureInfo.InvariantCulture) ?? "null");
        Yakin("Tepe: en çok 10000 nit", 10000 / 203.0, Hdr.TepeOku(["lavfi.signalstats.YMAX=65535"]) ?? -1, 1e-9);
        Yakin("Tepe: siyah video", 0, Hdr.TepeOku(["lavfi.signalstats.YMAX=0"]) ?? -1, 1e-12);
        Kontrol("Tepe 1,25'e kadar (254 nit) ton eşleme yok", "False", new HdrPlani("x", 1.25, true).TonEsleme.ToString());
        Kontrol("Tepe 1,26'da ton eşleme", "True", new HdrPlani("x", 1.26, true).TonEsleme.ToString());
        Kontrol("Kare sayısı (10 sn × 60 fps)", "600", Hdr.KareSayisi(HdrKaynak("smpte2084")).ToString(CultureInfo.InvariantCulture));

        Console.WriteLine();
        Console.WriteLine("--- HDR: kaynağın okunması (ffprobe JSON)");
        string Json(string renk, string ek = "") =>
            "{\"streams\":[{\"index\":0,\"codec_type\":\"video\",\"codec_name\":\"hevc\",\"profile\":\"Main 10\",\"width\":3840,\"height\":2160,"
            + "\"pix_fmt\":\"yuv420p10le\",\"avg_frame_rate\":\"30/1\"," + renk + ek + "}],\"format\":{\"duration\":\"5.0\"}}";
        var iphone = MediaProbe.Parse(Json(
            "\"color_range\":\"tv\",\"color_space\":\"bt2020nc\",\"color_transfer\":\"arib-std-b67\",\"color_primaries\":\"bt2020\"",
            ",\"side_data_list\":[{\"side_data_type\":\"DOVI configuration record\",\"dv_version_major\":1,\"dv_profile\":8,\"dv_level\":5,\"dv_bl_signal_compatibility_id\":4},{\"side_data_type\":\"Display Matrix\",\"rotation\":-90}]"));
        Kontrol("iPhone HDR: HLG", "Hlg", iphone.HdrAktarimi.ToString());
        Kontrol("iPhone HDR: Dolby Vision 8", "8", iphone.DolbyVisionProfili?.ToString(CultureInfo.InvariantCulture) ?? "yok");
        Kontrol("iPhone HDR: primer", "bt2020", iphone.ColorPrimaries ?? "yok");
        Kontrol("iPhone HDR: döndürme okunur", "270", iphone.Rotation.ToString(CultureInfo.InvariantCulture));
        Kontrol("iPhone HDR: Dolby Vision 8'de uyarı yok", "yok", Hdr.DolbyVisionNotu(iphone) ?? "yok");
        Kontrol("Akış HDR diyorsa kareye bakılmaz", "False", MediaProbe.KareRengiGerekir(iphone).ToString());

        var hdr10 = MediaProbe.Parse(Json("\"color_range\":\"tv\",\"color_space\":\"bt2020nc\",\"color_transfer\":\"smpte2084\",\"color_primaries\":\"bt2020\""));
        Kontrol("HDR10: PQ", "Pq", hdr10.HdrAktarimi.ToString());
        Kontrol("HDR10: Dolby Vision yok", "yok", hdr10.DolbyVisionProfili?.ToString(CultureInfo.InvariantCulture) ?? "yok");

        var atc = MediaProbe.Parse(Json("\"color_range\":\"tv\",\"color_space\":\"bt2020nc\",\"color_transfer\":\"bt2020-10\",\"color_primaries\":\"bt2020\""));
        Kontrol("ATC SEI'li HLG: akışta SDR", "Yok", atc.HdrAktarimi.ToString());
        Kontrol("ATC SEI'li HLG: kareye bakılır", "True", MediaProbe.KareRengiGerekir(atc).ToString());
        var atcKare = MediaProbe.KareRengiUygula(atc,
            "{\"frames\":[{\"color_range\":\"tv\",\"color_space\":\"bt2020nc\",\"color_primaries\":\"bt2020\",\"color_transfer\":\"arib-std-b67\"}]}");
        Kontrol("ATC SEI'li HLG: kareden HLG", "Hlg", atcKare.HdrAktarimi.ToString());
        Kontrol("ATC SEI'li HLG: kareden okunduğu yazılır", "True", atcKare.HdrKareden.ToString());
        var sdr10 = MediaProbe.KareRengiUygula(atc,
            "{\"frames\":[{\"color_range\":\"tv\",\"color_space\":\"bt2020nc\",\"color_primaries\":\"bt2020\",\"color_transfer\":\"bt2020-10\"}]}");
        Kontrol("BT.2020 SDR (kare de SDR): değişmez", "Yok", sdr10.HdrAktarimi.ToString());
        Kontrol("Kare bilgisi boş: değişmez", "Yok", MediaProbe.KareRengiUygula(atc, "{\"frames\":[]}").HdrAktarimi.ToString());
        var etiketsizAkis = MediaProbe.Parse(Json("\"color_range\":\"unknown\""));
        var etiketsizKare = MediaProbe.KareRengiUygula(etiketsizAkis,
            "{\"frames\":[{\"color_transfer\":\"unknown\"},{\"color_range\":\"tv\",\"color_space\":\"bt2020nc\",\"color_primaries\":\"bt2020\",\"color_transfer\":\"smpte2084\"}]}");
        Kontrol("Etiketsiz akış, kare PQ (bilinmeyen kare atlanır)", "Pq", etiketsizKare.HdrAktarimi.ToString());
        Kontrol("Etiketsiz akış: kareden primer", "bt2020", etiketsizKare.ColorPrimaries ?? "yok");
        Kontrol("Etiketsiz akış: kareden matris", "bt2020nc", etiketsizKare.ColorSpace ?? "yok");
        Kontrol("Etiketsiz akış: kareden aralık", "tv", etiketsizKare.ColorRange ?? "yok");

        var obs = new MediaInfo(1920, 1080, 1, 1, 0, 10, true, 60, "bt709", "bt709", "tv") { ColorPrimaries = "bt709", PikselBicimi = "yuv420p" };
        Kontrol("8 bit BT.709 (OBS kaydı): kareye bakılmaz", "False", MediaProbe.KareRengiGerekir(obs).ToString());
        Kontrol("10 bit BT.709 (telefon): kareye bakılır", "True",
            MediaProbe.KareRengiGerekir(obs with { PikselBicimi = "yuv420p10le" }).ToString());

        var dv5 = MediaProbe.Parse(Json("\"color_range\":\"tv\"",
            ",\"side_data_list\":[{\"side_data_type\":\"DOVI configuration record\",\"dv_profile\":5,\"dv_bl_signal_compatibility_id\":0}]"));
        Kontrol("Dolby Vision 5: profil", "5", dv5.DolbyVisionProfili?.ToString(CultureInfo.InvariantCulture) ?? "yok");
        Kontrol("Dolby Vision 5: uyarı", "Dolby Vision 5. profil: bu biçimin renkleri çevrilemiyor, yeşil / mor görünebilir",
            Hdr.DolbyVisionNotu(dv5) ?? "yok");

        Console.WriteLine();
        Console.WriteLine("--- HDR: satırdaki ve ipucundaki yazılar");
        var pqMedya = HdrKaynak("smpte2084") with { HdrPlani = plan };
        Iceriyor("Satır", Exporter.Describe(pqMedya, Varsayilanlar.TikTok0230(), SesSecimi.Yok), "1920×1080 · 60 fps · HDR (PQ) → SDR · ");
        Iceriyor("Satır: Dolby Vision 5", Exporter.Describe(dv5, Varsayilanlar.TikTok0230(), SesSecimi.Yok), " · Dolby Vision 5. profil: ");
        Kontrol("Ayarlanan notu: Dolby Vision 5", "True",
            Exporter.Notlar(dv5, Varsayilanlar.TikTok0230(), SesSecimi.Yok).Contains(Hdr.DolbyVisionNotu(dv5)!).ToString());
        Kontrol("İpucu: ton eşleme",
            "HDR (PQ) kaynak SDR'ye (BT.709) çevrildi: en parlak yer 1.000 nit; referans beyazın (203 nit) üstündeki parlak yerler yumuşakça sıkıştırıldı (ton eşleme)",
            Hdr.Aciklama(pqMedya, plan));
        Kontrol("İpucu: ton eşleme gerekmedi",
            "HDR (HLG) kaynak SDR'ye (BT.709) çevrildi: en parlak yer 201 nit; görüntü referans beyazın (203 nit) altında: ton eşleme gerekmedi",
            Hdr.Aciklama(HdrKaynak("arib-std-b67"), new HdrPlani("x", 0.99, true)));
        Kontrol("İpucu: referans beyaza yakın (kırpılan küçük pay)",
            "HDR (PQ) kaynak SDR'ye (BT.709) çevrildi: en parlak yer 223 nit; en parlak yer referans beyaza (203 nit) yakın: ton eşleme gerekmedi, aşan küçük pay kırpıldı",
            Hdr.Aciklama(pqMedya, new HdrPlani("x", 1.1, true)));
        Kontrol("İpucu: ölçülemedi",
            "HDR (PQ) kaynak SDR'ye (BT.709) çevrildi: en parlak yer ölçülemedi, 1.000 nit kabul edildi; referans beyazın (203 nit) üstündeki parlak yerler yumuşakça sıkıştırıldı (ton eşleme)",
            Hdr.Aciklama(pqMedya, new HdrPlani("x", Hdr.VarsayilanTepeNit / Hdr.ReferansBeyaz, false)));
    }
}
