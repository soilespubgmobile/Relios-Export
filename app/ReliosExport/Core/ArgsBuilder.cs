using System.Globalization;
using System.IO;
using ReliosExport.Core.Ayarlar;

namespace ReliosExport.Core;

/// <summary>Kaynağı hedef en-boy oranına ortadan kırpma hesabının sonucu.</summary>
public sealed record CropPlan(int Width, int Height, int X, int Y, bool IsNeeded);

public enum SesSecimTuru { Yok, Video, HariciDosya }

/// <summary>
/// Çıktıya hangi sesin gireceği: videonun kendi sesi, aynı adlı harici dosya ya da hiç.
/// <paramref name="Kanal"/>: seçilen sesin kanal sayısı (bilinmiyorsa null); mono ses stereoya tam seviyede açılsın diye.
/// <paramref name="Iz"/>: videonun kaçıncı ses izi (0'dan; ffmpeg -map 0:a:N). <paramref name="IzOzeti"/>: videoda
/// birden fazla ses izi varsa hangisinin seçildiği (ör. "2. iz · PCM 24 bit · 48 kHz · stereo").
/// </summary>
public sealed record SesSecimi(SesSecimTuru Tur, string? Dosya = null, int? Kanal = null, int Iz = 0, string? IzOzeti = null)
{
    /// <summary>Seçilen sesin örnekleme hızı (Hz; bilinmiyorsa null). LUFS eşitlemeden sonra "kaynakla aynı" hız için.</summary>
    public int? OrnekHizi { get; init; }

    /// <summary>Seçilen sesin kanal düzeni (ffprobe adı; bilinmiyorsa null). FDK AAC'de "kaynakla aynı" kanal için.</summary>
    public string? Duzen { get; init; }

    public static readonly SesSecimi Yok = new(SesSecimTuru.Yok);

    public string Aciklama => Tur switch
    {
        SesSecimTuru.HariciDosya => Path.GetFileName(Dosya) ?? "harici ses",
        SesSecimTuru.Video => IzOzeti is null ? "videonun sesi" : $"videonun sesi ({IzOzeti})",
        _ => "ses yok",
    };
}

/// <summary>
/// LUFS eşitlemede sesin ölçülen değerleri (ITU-R BS.1770-4 / EBU R128; FFmpeg'in ebur128 ölçeri, bkz.
/// <see cref="Esitleme.OlcumFiltresi"/>): tümleşik yükseklik (LUFS, 0,001 hassasiyetle), gerçek tepe (dBTP; çerçeve
/// bilgisinden 0,001 doğrusal hassasiyetle, yoksa özetten 0,1) ve yükseklik aralığı (LU, özetten 0,1).
/// </summary>
public sealed record SesOlcum(double Yukseklik, double Tepe, double Aralik)
{
    /// <summary>Gerçek tepe çerçeve bilgisinden (0,001 doğrusal) okundu; değilse özetten (0,1 dB).</summary>
    public bool TepeHassas { get; init; }
}

/// <summary>
/// Sesin denemelerden sonraki düzeltmesi; kodlama ve denemeler aynı düzeltmeyle yapılır. <paramref name="Telafi"/>:
/// LUFS eşitlemede sese eklenen kazanç (dB): sınırlayıcının kıstığı ve AAC'nin düşürdüğü pay. <paramref name="TasmaPayi"/>:
/// sınırlayıcı tavanın bu kadar (dB) altında çalışır (AAC kodlaması ve örnekleme hızı dönüşümü tepeyi biraz yükseltir).
/// <paramref name="Sinirla"/>: sınırlayıcı her durumda zincirde (ses yükseltilmese de: deneme, çıktının tepesinin
/// tavanı aştığını gösterdi).
/// </summary>
public sealed record SesDuzeltme(double Telafi = 0, double TasmaPayi = 0, bool Sinirla = false);

/// <summary>Bir dışa aktarmanın ffmpeg komutları (2 / 3 geçişte birden fazla) ve çıktı uzantısı.</summary>
public sealed record KomutPlani(IReadOnlyList<IReadOnlyList<string>> Gecisler, string Uzanti);

/// <summary>Profil ayarları + kaynak bilgisinden ffmpeg komut satırını üretir.</summary>
public static class ArgsBuilder
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Kaynak videoyu hedef en-boy oranına ortadan kırpma planı (oran zaten aynıysa kırpmaz).</summary>
    public static CropPlan PlanCrop(MediaInfo m, double target)
    {
        // ffmpeg döndürmeyi otomatik uyguladığı için kırpma döndürülmüş görüntüye göre yapılır.
        var w = m.DisplayWidth;
        var h = m.DisplayHeight;
        var sar = m.Rotation is 90 or 270 ? 1.0 / m.Sar : m.Sar;
        var displayAspect = w * sar / h;

        if (Math.Abs(displayAspect - target) < 0.002)
        {
            return new CropPlan(w, h, 0, 0, IsNeeded: false);
        }

        if (displayAspect > target)
        {
            // Kaynak daha geniş: yanlardan kırp.
            // En az 2 piksel (çok dar hedefte, ör. 16×8192, kırpma genişliği 0 çıkıp ffmpeg'i durduruyordu).
            var cw = Math.Max(2, Even(h * target / sar));
            cw = Math.Min(cw, w - (w % 2));
            return new CropPlan(cw, h, (w - cw) / 2, 0, IsNeeded: true);
        }

        // Kaynak daha dar (ör. 9:19.5 telefon kaydı): üstten/alttan kırp.
        var ch = Math.Max(2, Even(w * sar / target));
        ch = Math.Min(ch, h - (h % 2));
        return new CropPlan(w, ch, 0, (h - ch) / 2, IsNeeded: true);
    }

    /// <summary>Kaynak videoyu 9:16'ya ortadan kırpma planı.</summary>
    public static CropPlan PlanCrop916(MediaInfo m) => PlanCrop(m, 9.0 / 16.0);

    private static readonly double[] YayginOranlar =
        [9.0 / 16, 16.0 / 9, 1, 4.0 / 5, 5.0 / 4, 3.0 / 4, 4.0 / 3, 2.0 / 3, 3.0 / 2, 9.0 / 21, 21.0 / 9];

    /// <summary>
    /// Hedef boyutun en-boy oranı. Yaygın bir orana çok yakınsa (%0,5) o oran kullanılır:
    /// 1216×2160 tam 9:16 değildir (0,563); hedefteki gibi önce 9:16'ya kırpılıp sonra ölçeklenir.
    /// </summary>
    public static double HedefOran(int w, int h)
    {
        var r = (double)w / h;
        foreach (var c in YayginOranlar)
        {
            if (Math.Abs(r - c) / c < 0.005)
            {
                return c;
            }
        }

        return r;
    }

    /// <summary>Bu ayarlarla kaynak kırpılacak mı (ekranda bilgi için).</summary>
    public static bool KirpilacakMi(ProfilAyarlari a, MediaInfo m) =>
        a.Video.Cozunurluk == CozunurlukModu.Hedef
        && a.Video.Oran == OranUyumu.OrtadanKirp
        && PlanCrop(m, HedefOran(a.Video.Genislik, a.Video.Yukseklik)).IsNeeded;

    /// <summary>Ayarlara göre kullanılacak ses: aynı adlı dosya, videonun sesi ya da hiç.</summary>
    public static SesSecimi SesSec(SesAyarlari s, MediaInfo media, string input)
    {
        switch (s.Kaynak)
        {
            case SesKaynagi.Sessiz:
                return SesSecimi.Yok;
            case SesKaynagi.AyniAdliDosyaOncelikli when HariciSes.Bul(input) is { } dosya:
                return new SesSecimi(SesSecimTuru.HariciDosya, dosya);
            default:
                if (!media.HasAudio)
                {
                    return SesSecimi.Yok;
                }

                var izler = media.SesAkislari;
                var iz = VideoSesIzi(izler);
                var akis = iz < izler.Count ? izler[iz] : null;
                return new SesSecimi(
                    SesSecimTuru.Video,
                    null,
                    akis is { Kanal: > 0 } ? akis.Kanal : null,
                    iz,
                    izler.Count > 1 && akis is not null ? $"{iz + 1}. iz · {akis.Ozet}" : null)
                {
                    OrnekHizi = akis is { OrnekHizi: > 0 } ? akis.OrnekHizi : null,
                    Duzen = akis?.Duzen,
                };
        }
    }

    /// <summary>
    /// Videonun hangi ses izi kullanılır: kayıpsız ses (WAV / PCM, FLAC, ALAC...) varsa o, yoksa ilk iz.
    /// Aynı videoda hem WAV hem AAC varsa FDK AAC'ye WAV'dan çevrilir (AAC'yi yeniden sıkıştırmak kalite kaybettirir).
    /// </summary>
    public static int VideoSesIzi(IReadOnlyList<SesAkisi> izler)
    {
        for (var i = 0; i < izler.Count; i++)
        {
            if (KayipsizMi(izler[i].Codec))
            {
                return i;
            }
        }

        return 0;
    }

    /// <summary>
    /// Sesin süresi (sn): ölçüm, telafi denemesi ve kodlama aynı süreyle yapılır. Aynı adlı harici ses videonun süresine
    /// tam getirilir (video izinin süresi; bilinmiyorsa dosyanın süresi): uzunsa kesilir, kısaysa sonu sessizlikle
    /// doldurulur. Videonun kendi sesinde dosyanın süresi (ölçüm bununla sınırlanır).
    /// </summary>
    public static double SesSuresi(MediaInfo media, SesSecimi ses)
    {
        if (ses.Tur == SesSecimTuru.HariciDosya && media.VideoSunumSonu > 0) return media.VideoSunumSonu;
        if (ses.Tur != SesSecimTuru.HariciDosya || media.VideoSuresi <= 0)
        {
            return media.DurationSeconds;
        }

        return media.DurationSeconds > 0 ? Math.Min(media.VideoSuresi, media.DurationSeconds) : media.VideoSuresi;
    }

    /// <summary>
    /// Sesin çıktıdaki uzunluğu (sn; 0: dokunulmaz): aynı adlı harici ses <see cref="SesSuresi"/>'ne tam getirilir; videonun
    /// kendi sesi gecikme verilmişse dosyanın süresine (gecikme sesi zamanda kaydırır, dosyanın süresini değiştirmez:
    /// artı gecikmede sonu kesilir, eksi gecikmede sonu sessizlikle dolar; gecikme sesin hepsini dışarıda bıraksa da ses
    /// izi sessiz olarak dosyada kalır). Gecikme yoksa videonun sesine dokunulmaz (WAV'da bit bit aynı kalır).
    /// <paramref name="sure"/>: <see cref="SesSuresi"/>.
    /// </summary>
    public static double SesUzunlugu(SesAyarlari s, SesSecimi ses, double sure) =>
        ses.Tur == SesSecimTuru.HariciDosya || (ses.Tur == SesSecimTuru.Video && s.Gecikme != 0) ? Math.Max(0, sure) : 0;

    /// <summary>
    /// Sesin uzunluk filtresi: süre biliniyorsa ses tam o süreye getirilir (uzunsa kesilir, kısaysa sonu sessizlikle
    /// doldurulur); ölçümde de aynı filtre kullanıldığı için ölçülen ses çıktıdakiyle örnek örnek aynıdır. Süre
    /// bilinmiyorsa (yalnızca harici seste) yalnızca doldurulur (kodlamada video bitince <c>-shortest</c> keser).
    /// </summary>
    private static string HariciUzunluk(double sure)
    {
        if (sure <= 0)
        {
            return "apad";
        }

        // Önce doldurulur, sonra sesin zaman çizgisinde tam D'de kesilir: ses geç başlıyorsa da (ör. 0,5 sn sonra) dosyanın
        // sonunda biter ("atrim=end=D,apad=whole_dur=D" geç başlayan seste D'yi sesin başından sayar, sonu taşardı).
        var d = sure.ToString("0.######", Inv);
        return $"apad,atrim=end={d}";
    }

    /// <summary>Ses codec'i kayıpsız mı (ffprobe adı).</summary>
    public static bool KayipsizMi(string? codec) =>
        codec is not null
        && (codec.StartsWith("pcm_", StringComparison.Ordinal)
            || codec is "flac" or "alac" or "wavpack" or "tta" or "truehd" or "mlp" or "ape" or "s302m");

    /// <summary>
    /// <see cref="SesSec"/> + aynı adlı harici dosyanın kanal sayısı (ffprobe ile). Kanal sayısı bilinmezse
    /// ses yine çalışır, yalnızca mono → stereo açılışı ffmpeg'in varsayılanıyla (-3 dB) olur.
    /// </summary>
    public static async Task<SesSecimi> SesSecAsync(string ffprobe, SesAyarlari s, MediaInfo media, string input, CancellationToken ct, string? elleSes = null)
    {
        var ses = elleSes is null || s.Kaynak == SesKaynagi.Sessiz
            ? SesSec(s, media, input)
            : new SesSecimi(SesSecimTuru.HariciDosya, elleSes);
        if (ses is { Tur: SesSecimTuru.HariciDosya, Dosya: { } dosya })
        {
            try
            {
                if (await MediaProbe.ProbeAudioAsync(ffprobe, dosya, ct) is { } akis)
                {
                    ses = ses with
                    {
                        Kanal = akis.Kanal > 0 ? akis.Kanal : null,
                        OrnekHizi = akis.OrnekHizi > 0 ? akis.OrnekHizi : null,
                        Duzen = akis.Duzen,
                    };
                }
            }
            catch (Exception ex) when (ex is FfmpegHatasi or InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
            {
                // Okunamazsa ffmpeg kodlarken asıl hatayı söyler.
            }
        }

        return ses;
    }

    public static KomutPlani Olustur(
        ProfilAyarlari a,
        MediaInfo media,
        string input,
        SesSecimi ses,
        string output,
        string? gecisDosyasi = null,
        SesOlcum? olcum = null,
        double telafi = 0,
        double tasmaPayi = 0,
        bool sinirla = false, string? hazirVideo = null)
    {
        var v = a.Video;
        if (v.Hevc && hazirVideo is null)
            throw new InvalidOperationException("HEVC için önce kodlanan video izi gerekiyor.");
        var gecisSayisi = v.Kodlayici == VideoKodlayici.X264
            ? v.X264.Mod switch { X264Modu.IkiGecis => 2, X264Modu.UcGecis => 3, _ => 1 }
            : 1;
        gecisDosyasi ??= Path.Combine(Path.GetTempPath(), "relios-export-gecis");

        var gecisler = new List<IReadOnlyList<string>>();
        if (gecisSayisi == 1)
        {
            gecisler.Add(Komut(a, media, input, ses, output, gecis: 0, gecisDosyasi, olcum, telafi, tasmaPayi, sinirla, hazirVideo));
        }
        else
        {
            // 2 geçiş: 1 → 2. 3 geçiş: 1 → 3 (okur ve yazar) → 2 (son).
            gecisler.Add(Komut(a, media, input, ses, "-", gecis: 1, gecisDosyasi));
            if (gecisSayisi == 3)
            {
                gecisler.Add(Komut(a, media, input, ses, "-", gecis: 3, gecisDosyasi));
            }

            gecisler.Add(Komut(a, media, input, ses, output, gecis: 2, gecisDosyasi, olcum, telafi, tasmaPayi, sinirla));
        }

        return new KomutPlani(gecisler, Uzanti(a, ses));
    }

    /// <summary>
    /// Dışa aktarma kaynağın zaman çizgisini okumalı mı (<see cref="MediaProbe.KaynakZamaniniOku"/>): kaynak kare hızında
    /// görüntü kodlanırken (x264, NVENC, HEVC) kareler ya kaynağın kare hızı ızgarasına oturur ya da kaynağın zamanları
    /// korunur (<see cref="KareIzgarasi"/>). Görüntü kopyalanırken ve sabit kare hızında (fps süzgeci) gerekmez.
    /// </summary>
    public static bool KareIzgarasiGerekli(ProfilAyarlari a) =>
        a.Video.KareHiziModu == KareHiziModu.Kaynak && a.Video.Kodlayici != VideoKodlayici.Kopyala;

    /// <summary>Çıktı uzantısı: MOV seçiliyse ya da ses WAV ise .mov (MP4'e PCM ses girmez), değilse .mp4.</summary>
    public static string Uzanti(ProfilAyarlari a, SesSecimi? ses = null) =>
        ses?.Tur == SesSecimTuru.Yok && a.Video.Kap == KapBicimi.Mp4 ? ".mp4" : a.Uzanti;

    private static List<string> Komut(
        ProfilAyarlari a,
        MediaInfo media,
        string input,
        SesSecimi ses,
        string output,
        int gecis,
        string gecisDosyasi,
        SesOlcum? olcum = null,
        double telafi = 0,
        double tasmaPayi = 0,
        bool sinirla = false, string? hazirVideo = null)
    {
        var v = a.Video;
        var sonGecis = gecis is 0 or 2;
        var sesVar = sonGecis && ses.Tur != SesSecimTuru.Yok;
        var harici = sesVar && ses.Tur == SesSecimTuru.HariciDosya;

        var args = new List<string> { "-hide_banner", "-nostdin", "-y" };
        if (v.Kodlayici == VideoKodlayici.Nvenc && v.Nvenc.GpuCozme)
        {
            args.AddRange(["-hwaccel", "cuda"]);
        }

        args.AddRange(["-i", input]);
        if (harici)
        {
            args.AddRange(["-i", ses.Dosya!]);
        }

        if (hazirVideo is not null)
        {
            if (media.VideoBaslangici > 0) args.AddRange(["-itsoffset", media.VideoBaslangici.ToString("R", Inv)]);
            args.AddRange(["-i", hazirVideo]);
        }
        args.AddRange(["-map", hazirVideo is null ? "0:V:0" : harici ? "2:v:0" : "1:v:0"]);
        if (sesVar)
        {
            args.AddRange(["-map", harici ? "1:a:0" : "0:a:" + ses.Iz.ToString(Inv)]);
        }

        args.AddRange(
        [
            // Kaynaktaki genel etiketler (ör. Topaz, TikTok etiketleri) çıktıya taşınmasın.
            "-map_metadata", "-1",
            "-map_chapters", "-1",
        ]);

        if (v.Kodlayici is VideoKodlayici.X264 or VideoKodlayici.Nvenc)
        {
            // Kare zamanları (0.23.9; KareIzgarasi): kaynak kare hızında kaynağın zamanları ızgaraya oturmuyorsa olduğu gibi
            // korunur (passthrough; zaman tabanı filtreninki: 1/fps tabanı birbirine yakın kareleri yuvarlardı, 0.23.5).
            // Değilse ve sabit kare hızında (fps süzgeci) FFmpeg'in "vfr" kipi: her kare kendi yuvasında, kare atılmaz,
            // çoğaltılmaz (geç başlayan görüntünün başı doldurulmaz); 0.17.1'in tek geçişteki seçeneksiz kipi (FFmpeg 9'da
            // MOV / MP4'te seçeneksiz kip vfr; "-f null" ilk geçişte passthrough olurdu, 0.17.1 çok geçişte cfr veriyordu:
            // geç başlayan görüntüde baş çoğalıyordu). Bütün geçişlerde açıkça yazılır: geçişler aynı kareleri kodlar.
            if (v.KareHiziModu == KareHiziModu.Kaynak && media.KaynakZamaniKorunur)
            {
                args.AddRange(["-fps_mode:v", "passthrough", "-enc_time_base:v", "filter"]);
            }
            else
            {
                args.AddRange(["-fps_mode:v", "vfr"]);
            }
        }

        if (v.Hevc || v.Kodlayici == VideoKodlayici.Kopyala)
        {
            args.AddRange(["-c:v", "copy"]);
            args.AddRange(["-metadata:s:v:0", "language=eng"]);
            if (v.Hevc)
            {
                // NUT ham kareleri renk primeri/aktarım etiketini taşımayabilir. Filtrelenmiş
                // BT.709 görüntünün etiketini hem HEVC SPS hem MP4/MOV başlığına yaz.
                args.AddRange(["-tag:v", "hvc1", "-bsf:v", "hevc_metadata=colour_primaries=1:transfer_characteristics=1:matrix_coefficients=1:video_full_range_flag=0",
                    "-color_range", "tv", "-colorspace", "bt709", "-color_trc", "bt709", "-color_primaries", "bt709"]);
            }
        }
        else
        {
            args.AddRange(["-vf", string.Join(',', VideoFiltreleri(a, media))]);

            if (v.Kodlayici == VideoKodlayici.X264)
            {
                X264(args, a, media, gecis, gecisDosyasi);
            }
            else
            {
                Nvenc(args, a, CiktiKareHizi(a, media), media);
            }

            args.AddRange(
            [
                "-color_range", "tv",
                "-colorspace", "bt709",
                "-color_primaries", "bt709",
                "-color_trc", "bt709",
                "-metadata:s:v:0", "language=eng",
            ]);
        }

        if (sonGecis && media.SonKareZamani is double son)
        {
            // Yeniden sıralanan paketin DTS aralığı, kendisinden sonraki görüntü süresinden uzun olabilir.
            // Hiçbir paketin gösterimi kaynak izinin sonunu aşmamalı.
            var kalan = string.Create(Inv, $"max(1\\,round({media.VideoSunumSonu:R}/TB)-PTS)");
            var sure = string.Create(Inv, $"setts=pts=PTS:dts=DTS:duration=if(eq(PTS\\,round({son:R}/TB))\\,{kalan}\\,min(DURATION\\,{kalan}))");
            int bsf = args.IndexOf("-bsf:v");
            if (bsf < 0) args.AddRange(["-bsf:v", sure]);
            else args[bsf + 1] += "," + sure;
        }
        if (!sonGecis)
        {
            args.AddRange(["-an", "-progress", "pipe:1", "-stats_period", "0.5", "-f", "null", output]);
            return args;
        }

        if (sesVar)
        {
            Ses(args, a.Ses, harici, ses.Kanal, olcum, ses.OrnekHizi, telafi, SesUzunlugu(a.Ses, ses, SesSuresi(media, ses)),
                tasmaPayi, sinirla, ses.Duzen);
        }

        args.AddRange(
        [
            // Encoded date / Tagged date: dosyanın oluşturma ve değiştirme zamanı = kodlamanın başladığı an.
            // ffmpeg "now"ı bilgisayarın saatinden alır ve MP4 / MOV kuralı gereği UTC olarak dosyanın (mvhd) ve
            // her izin (tkhd, mdhd) başlığına yazar. Kaynağın tarihi yukarıda -map_metadata -1 ile taşınmaz.
            "-metadata", "creation_time=now",
            "-movflags", v.Hevc ? "+faststart+write_colr" : "+faststart",
            "-progress", "pipe:1",
            "-stats_period", "0.5",
            output,
        ]);

        return args;
    }

    // --------------------------------------------------------------------------- Video

    internal static List<string> VideoFiltreleri(ProfilAyarlari a, MediaInfo media)
    {
        var v = a.Video;
        var filters = new List<string>();
        if (NvdecBicimi(a, media) is { } nvdec)
        {
            filters.Add("format=" + nvdec);
        }

        if (v.KareHiziModu == KareHiziModu.Sabit)
        {
            // Önce kare hızı (gereksiz ölçekleme yapılmasın), ör. 60 → 29.97.
            var hedefFps = CiktiKareHizi(a, media);
            var sure = media.VideoSuresi > 0 ? media.VideoSuresi : media.DurationSeconds;
            filters.Add("fps=" + v.KareHizi + (sure > 0 && sure * hedefFps < 1 ? ":eof_action=pass" : ""));
        }

        // HDR (PQ / HLG) kaynak önce SDR'ye (BT.709) çevrilir: kaynağın boyutunda, kırpmadan sonra, ölçeklemeden önce
        // (sonuç kayan noktalı R'G'B'; ardından gelen ölçekleme YUV BT.709'a çevirir). SDR kaynakta boş.
        var hdr = HdrZinciri(a, media);

        // Ölçekleme + renk: Limited (TV) aralık, BT.709 matris. Etiketsiz kaynakta ffmpeg BT.601 varsayar;
        // HD görüntüde bu renkleri kaydırır. Bu yüzden etiketsiz HD kaynak BT.709 kabul edilir.
        // Matris BT.709'a çevriliyorsa (etiketsiz SD = BT.601, BT.601 etiketli, SDR BT.2020 …) ve çıktı 4:4:4 ise renk
        // örnekleri tam çözünürlükte aradeğerlenir, yuvarlama hassas (accurate_rnd+full_chroma_int; 0.17.1): FFmpeg YUV → YUV
        // matris dönüşümünü R'G'B' üzerinden yapıyor; yoksa renk kenarlarında büyük hata kalıyor (kayıpsız 4:4:4, CIEDE2000
        // ortalama / %99 / en çok: SD BT.601 8 bit 0,80 / 9,1 / 33,6 → 0,23 / 0,75 / 2,2; SDR BT.2020 10 bit 0,85 / 3,2 / 21,5
        // → 0,30 / 0,94 / 2,1). Yalnızca full_chroma_int (0.17.0) 8 bitte etkisiz, 10 bitte bununla bit bit aynı.
        // 4:2:0 / 4:2:2 çıktıda 0.16.1'deki gibi: orada yalnızca full_chroma_int 10 bitte daha kötüydü (renk düzlemlerinde
        // -0,5 kayma; SDR BT.2020 0,58 → 0,74), accurate_rnd ile ortalama hata düşüyor ama keskin renk kenarlarında büyük
        // hata artıyor (renk örneklemesi zaten yarıda). BT.709 kaynakta matris dönüşmez: değişen bir şey yok.
        var tamRenk = v.HassasYuvarlama || (MatrisCevriliyor(media) && PikselBicimi(a, media) == "yuv444p");
        var flags = "flags=" + v.Olcekleme + (tamRenk ? "+accurate_rnd+full_chroma_int" : string.Empty);
        var matris = InputMatrix(media);
        if (SdrRenkUyarisi(a, media) is { } uyari) throw new InvalidOperationException(uyari);
        var ycgco = !media.IsHdr && media.ColorSpace == "ycgco";
        if (ycgco)
        {
            // DXV3 HQ stores full-range texture components. Convert only the matrix here;
            // the original transfer and primaries are handled by the existing SDR stages below.
            var full = media.ColorRange == "pc" || (media.VideoCodec == "dxv" && media.ColorRange is null or "unknown" or "unspecified");
            filters.Add($"colorspace=all=bt709:ispace=ycgco:irange={(full ? "pc" : "tv")}:iprimaries=bt709:itrc=bt709:range=tv:fast=1");
            matris = "bt709";
        }
        if (!media.IsHdr && media.ColorTransfer is "smpte428" or "bt1361e")
        {
            var trc = media.ColorTransfer == "smpte428" ? 17 : 12;
            var giris = ycgco ? "bt709" : media.ColorSpaceUnknown ? matris : media.ColorSpace == "bt2020nc" ? "bt2020" : media.ColorSpace;
            var primer = media.ColorPrimaries is null or "unknown" or "unspecified" ? "bt709" : media.ColorPrimaries;
            var aralik = !ycgco && media.ColorRange == "pc" ? "pc" : "tv";
            filters.Add($"scale=iw:ih:in_color_matrix={giris}:in_range={aralik}:in_primaries={primer}:in_transfer={trc}:out_color_matrix=bt709:out_range=tv:out_primaries=bt709:out_transfer=bt709,format=yuv444p12le");
            matris = "bt709";
        }
        else if (!media.IsHdr && media.ColorPrimaries is "bt2020" or "smpte432")
        {
            // Primerleri ilk ölçeklemeden önce, özgün matris ve aktarım bilgisiyle dönüştür.
            var giris = ycgco ? "bt709" : media.ColorSpaceUnknown ? (matris == "bt709" ? "bt709" : "smpte170m") : media.ColorSpace;
            var aralik = !ycgco && media.ColorRange == "pc" ? "pc" : "tv";
            if (giris is not ("bt709" or "fcc" or "bt470bg" or "smpte170m" or "smpte240m" or "bt2020nc"))
            {
                filters.Add($"scale=iw:ih:in_color_matrix={matris}:out_color_matrix=bt709:out_range=tv,format=yuv444p12le");
                giris = "bt709";
                aralik = "tv";
            }
            var aktarim = media.ColorTransfer switch
            {
                "bt470m" => "gamma22",
                "bt470bg" => "gamma28",
                null or "" or "unknown" or "unspecified" => "bt709",
                _ => media.ColorTransfer
            };
            filters.Add($"colorspace=all=bt709:range=tv:ispace={giris}:irange={aralik}:iprimaries={media.ColorPrimaries}:itrc={aktarim}");
            matris = "bt709";
        }
        var renk = $"in_color_matrix={matris}:out_range=tv:out_color_matrix=bt709";

        var kat = YukseklikKati(a, media);
        if (v.Cozunurluk == CozunurlukModu.Kaynak)
        {
            // Boyut aynı kalır (kare piksele açılır, çift sayıya yuvarlanır; geçmeli 4:2:0'da yükseklik 4'ün katına);
            // yalnızca renk dönüşür.
            filters.AddRange(hdr);
            var (width, height) = CiktiBoyutu(a, media);
            filters.Add(string.Create(Inv, $"scale={width}:{height}:{flags}:{renk}"));
        }
        else
        {
            var w = v.Genislik - (v.Genislik % 2);
            var h = v.Yukseklik - (v.Yukseklik % kat);
            switch (v.Oran)
            {
                case OranUyumu.OrtadanKirp:
                    if (KirpmaSuzgeci(a, media) is { } kirp)
                    {
                        filters.Add(kirp);
                    }

                    filters.AddRange(hdr);
                    filters.Add(string.Create(Inv, $"scale={w}:{h}:{flags}:{renk}"));
                    break;
                case OranUyumu.KenarEkle:
                    filters.AddRange(hdr);
                    filters.Add(string.Create(Inv,
                        $"scale={w}:{h}:force_original_aspect_ratio=decrease:reset_sar=1:force_divisible_by=2:{flags}:{renk}"));
                    filters.Add(string.Create(Inv, $"pad={w}:{h}:-1:-1:color=black"));
                    break;
                default:
                    filters.AddRange(hdr);
                    if (OnOlcek(media.DisplayWidth, media.DisplayHeight, w, h, v.Olcekleme) is { } on)
                    {
                        // Önce küçülen boyut (renk dönüşümsüz), sonra büyütme ve renk.
                        filters.Add(string.Create(Inv, $"scale={on.W}:{on.H}:{flags}"));
                    }

                    filters.Add(string.Create(Inv, $"scale={w}:{h}:{flags}:{renk}"));
                    break;
            }
        }

        filters.Add("setsar=1");
        filters.Add("format=" + PikselBicimi(a, media));
        // Renk primeri ve aktarım her zaman BT.709 etiketlenir (hedef video gibi).
        // FFmpeg 7.1 ve sonrası bu ikisini kareden alıyor; -color_primaries / -color_trc
        // tek başına etiketsiz kaynakta işe yaramıyor.
        filters.Add("setparams=color_primaries=bt709:color_trc=bt709");
        return filters;
    }

    /// <summary>
    /// Ortadan kırpmanın süzgeci (çıktının oranı kaynağınkinden farklıysa; ör. 16:9 → 9:16); kırpılmayacaksa null.
    /// HDR ölçümü de yalnızca çıktıda kalan yeri ölçer.
    /// </summary>
    public static string? KirpmaSuzgeci(ProfilAyarlari a, MediaInfo media)
    {
        var v = a.Video;
        if (v.Cozunurluk == CozunurlukModu.Kaynak || v.Oran != OranUyumu.OrtadanKirp)
        {
            return null;
        }

        var kat = YukseklikKati(a, media);
        var oran = HedefOran(v.Genislik - v.Genislik % 2, v.Yukseklik - v.Yukseklik % kat).ToString("R", Inv);
        // A filter graph is reconfigured on size changes. Evaluate the same even rounding as PlanCrop
        // against the current frame, including its SAR, and keep FFmpeg's centered crop coordinates.
        var width = $"if(gte(dar-{oran},0.002),min(iw,max(2,2*ceil(floor(ih*{oran}/sar+0.5)/2))),iw)";
        var height = $"if(gte({oran}-dar,0.002),min(ih,max(2,2*ceil(floor(iw*sar/{oran}+0.5)/2))),ih)";
        return $"crop=w='{width}':h='{height}'";
    }

    /// <summary>
    /// HDR kaynağın SDR'ye dönüşümü (<see cref="Hdr.DonusumZinciri"/>); SDR kaynakta boş. Dönüşüm dışa aktarmada hazırlanır
    /// (<see cref="MediaInfo.HdrPlani"/>: tablolar, ölçülen tepe); hazırlanmadıysa hata: HDR kaynak hiçbir zaman
    /// çevrilmeden kodlanmaz.
    /// </summary>
    private static List<string> HdrZinciri(ProfilAyarlari a, MediaInfo media)
    {
        if (!media.IsHdr)
        {
            return [];
        }

        var plan = media.HdrPlani
                   ?? throw new InvalidOperationException("HDR kaynağın SDR'ye dönüşümü hazırlanmadı (MediaInfo.HdrPlani).");
        return Hdr.DonusumZinciri(media, plan, a.Video.Olcekleme);
    }

    /// <summary>
    /// Esnetmede bir boyut küçülüp öbürü büyürken (ör. 320×180 → 16×8192) Spline ve Lanczos'ta FFmpeg'in ölçekleyicisi
    /// açılmıyordu ("Failed initializing scaling graph"; GitHub'da ölçüldü: Spline 8 kat küçültme + 16 kat büyütmede,
    /// Lanczos 40 kat + 16 katta; ikisi de küçülüyor ya da büyüyorsa, 7680×4320 → 16×16 bile, çalışıyor). O zaman önce
    /// küçülen boyut(lar) aynı ölçekleyiciyle hedefe (büyüyen boyut kaynakta kalır), sonra büyütme: 576 hedefte 0 hata.
    /// Gerekmiyorsa null.
    /// </summary>
    public static (int W, int H)? OnOlcek(int kw, int kh, int hw, int hh, string olcekleme)
    {
        if (olcekleme is not ("spline" or "lanczos"))
        {
            return null;
        }

        var kuculur = hw < kw || hh < kh;
        var buyur = hw > kw || hh > kh;
        return kuculur && buyur ? (Math.Min(hw, kw), Math.Min(hh, kh)) : null;
    }

    /// <summary>
    /// Kaynak ekran kartıyla çözülüyorsa (NVDEC) karelerin önce çevrileceği piksel biçimi: kaynağın işlemcide
    /// çözülünce geldiği biçim. NVDEC kareleri NV12 / P010 olarak verir; ölçekleme ve renk dönüşümü bu biçimleri
    /// işlemcide çözülen karelerden (yuv420p / yuv420p10le) farklı işler, sonuç bit bit aynı olmaz (kullanıcının
    /// kartında ölçüldü: VP9 480p'de 0,37 dB düşük). NV12 → yuv420p ve P010 → yuv420p10le kayıpsızdır (yalnızca
    /// düzlemlerin yeri değişir); bu çevirmeyle ekran kartıyla çözmenin sonucu işlemciyle çözmeyle aynı olur.
    /// "yuvj" biçimlerinin yerine aynı biçimin normal adı (aralık karenin bilgisinde kalır; ffmpeg de aynısını yapar).
    /// Ekran kartı kaynağı çözemezse (ör. ProRes) ffmpeg işlemcide çözer; çevirme o zaman etkisizdir.
    /// </summary>
    public static string? NvdecBicimi(ProfilAyarlari a, MediaInfo? media)
    {
        if (a.Video.Kodlayici != VideoKodlayici.Nvenc || !a.Video.Nvenc.GpuCozme
            || media?.PikselBicimi?.Trim() is not { Length: > 0 } p)
        {
            return null;
        }

        return p.StartsWith("yuvj", StringComparison.Ordinal) ? "yuv" + p[4..] : p;
    }

    private static string PikselBicimi(ProfilAyarlari a, MediaInfo? media)
    {
        if (a.Video.Hevc) return a.Video.Hevc10Bit ? "yuv420p10le" : "yuv420p";
        var profil = ProfilCoz(a.Video.Kodlayici == VideoKodlayici.X264 ? a.Video.X264.Profil : a.Video.Nvenc.Profil, media);
        return profil switch
        {
            "high10" => "yuv420p10le",
            "high422" => "yuv422p",
            "high444" or "high444p" => "yuv444p",
            _ => "yuv420p",
        };
    }

    /// <summary>Çıktının kare hızı (anahtar kare aralığı saniye olarak verildiğinde gerekir).</summary>
    public static double CiktiKareHizi(ProfilAyarlari a, MediaInfo media)
    {
        var v = a.Video;
        if (v.KareHiziModu == KareHiziModu.Sabit && Bicim.KesirCoz(v.KareHizi) is { } f)
        {
            return f;
        }

        return media.FrameRate > 0 ? media.FrameRate : 30;
    }

    private static int? Kare(AnahtarKareAyarlari k, double? deger, double fps) => AnahtarKareHesabi.Kare(k, deger, fps);

    private static void X264(List<string> args, ProfilAyarlari a, MediaInfo media, int gecis, string gecisDosyasi)
    {
        var p = X264Parametreleri(a, CiktiKareHizi(a, media), media);
        X264Bayraklari(args, a, gecis, gecisDosyasi, media);
        args.AddRange(["-x264-params", string.Join(':', p)]);
    }

    internal static List<string> H264OnKontrolSecenekleri(ProfilAyarlari a, MediaInfo media)
    {
        var args = new List<string>();
        if (a.Video.Kodlayici == VideoKodlayici.X264)
            X264(args, a, media, 0, string.Empty);
        else
            Nvenc(args, a, CiktiKareHizi(a, media), media);
        args.AddRange(["-pix_fmt", PikselBicimi(a, media)]);
        return args;
    }

    /// <summary>-x264-params değeri (ayar penceresindeki önizleme için de kullanılır).</summary>
    public static string X264ParametreMetni(ProfilAyarlari a, double fps) => string.Join(':', X264Parametreleri(a, fps));

    // --------------------------------------------------------------------------- Önizleme

    /// <summary>Ayar penceresindeki "Komut" sekmesi: x264 için ffmpeg'e verilecek video seçenekleri (tek geçiş).</summary>
    public static string X264KomutMetni(ProfilAyarlari a, double fps)
    {
        var args = new List<string>();
        X264Bayraklari(args, a, 0, string.Empty, null);
        args.AddRange(["-x264-params", X264ParametreMetni(a, fps)]);
        return KomutMetni(args);
    }

    /// <summary>Ayar penceresindeki "Komut" sekmesi: NVENC için ffmpeg'e verilecek video seçenekleri.</summary>
    public static string NvencKomutMetni(ProfilAyarlari a, double fps)
    {
        var args = new List<string>();
        Nvenc(args, a, fps, null);
        return KomutMetni(args);
    }

    /// <summary>Ayar penceresindeki "Komut" sekmesi: ses seçenekleri (videonun kendi sesi için).</summary>
    public static string SesKomutMetni(SesAyarlari s)
    {
        var args = new List<string>();
        Ses(args, s, harici: false);
        return KomutMetni(args);
    }

    /// <summary>Komut satırı görünümü: boşluk içeren değerler tırnak içinde.</summary>
    public static string KomutMetni(IEnumerable<string> args) =>
        string.Join(' ', args.Select(x => x.Length == 0 || x.Contains(' ') || x.Contains('"') ? "\"" + x.Replace("\"", "\\\"") + "\"" : x));

    private static List<string> X264Parametreleri(ProfilAyarlari a, double fps, MediaInfo? media = null)
    {
        var x = a.Video.X264;
        var k = a.AnahtarKare;
        var cbr = x.Mod == X264Modu.Cbr;
        var ekHiz = X264EkHizKontrolu(x);
        bool kayipsiz = X264KayipsizMi(a, media, ekHiz);
        var p = new List<string>();

        // Profilin sınırları x264'teki gibi her ayarın önüne geçer (x264 --profile: "overrides all other settings").
        // FFmpeg profili -x264-params'tan önce uygular; ayar penceresindeki değerler (hepsi -x264-params'ta) profili
        // ezmesin diye profilin izin vermediği değerler yazılmaz: Baseline'da B-kare, 8x8 DCT, ağırlıklı P, özel niceleme
        // matrisi, geçmeli kodlama (CABAC'ı program yalnızca kapatır); Main'de 8x8 DCT ve özel matris. Yazılsalardı dosya seçilen profilde
        // olmazdı (ör. Baseline + 3 B-kare → High). Kayıpsız (QP 0, 8 bitte CRF 1'in altı) yalnızca High 4:4:4'te:
        // X264Kayipsiz.
        var profil = ProfilCoz(x.Profil, media);
        var baseline = profil == "baseline";
        var main = baseline || profil == "main";

        void Ekle(string key, object? value)
        {
            switch (value)
            {
                case null:
                    return;
                case bool b:
                    p.Add($"{key}={(b ? 1 : 0)}");
                    return;
                default:
                    p.Add(string.Create(Inv, $"{key}={value}"));
                    return;
            }
        }

        static string Iki(double d) => d.ToString("0.00", Inv);

        // Sıra, hedef videodaki "Encoding settings" satırıyla doğrulanan komutla aynıdır.
        Ekle("threads", x.IsParcacigi);
        Ekle("ref", x.Ref);
        if (!x.Deblock)
        {
            Ekle("no-deblock", true);
        }
        else if (x.DeblockAlfa is { } da && x.DeblockBeta is { } db)
        {
            p.Add(string.Create(Inv, $"deblock={da},{db}"));
        }

        Ekle("me", x.Me);
        Ekle("subme", x.AltPiksel);
        if (x.PsyRd.HasValue || x.PsyTrellis.HasValue)
        {
            // x264 bu ikiliyi birlikte alır. Boş bırakılan taraf seçili tune değerini korur.
            double rd = x.PsyRd ?? (x.Ayar switch { "animation" => 0.4, "stillimage" => 2, _ => 1 });
            double pt = x.PsyTrellis ?? (x.Ayar switch { "film" => 0.15, "grain" => 0.25, "stillimage" => 0.7, _ => 0 });
            p.Add($"psy-rd={Iki(rd)},{Iki(pt)}");
        }

        Ekle("mixed-refs", x.KarisikRef);
        // Geçmeli (MBAFF) kodlamada çerçeve iş parçacıklarıyla x264 küçük arama aralığında düşüyor ("Assertion failed:
        // a->l0.me16x16.mv[1] <= h->mb.mv_max_spel[1]"; GitHub'da ölçüldü: merange 4 + umh, 1080p'de 32, 576'da 16 iş
        // parçacığından itibaren): en az 16 (x264'ün varsayılanı). Bkz. AramaAraligiNotu.
        Ekle("merange", GecmeliAramaAraligi(a, media) ?? x.MeAraligi);
        Ekle("chroma-me", x.KromaMe);
        Ekle("trellis", x.Trellis);
        // x264 dosyaya kullanılan özelliklerin gerektirdiği en düşük profili yazar: 8x8 DCT kapalıysa High
        // istense de "Main" yazılır. Profil "kaynakla aynı" iken kaynak High ise High'ın özelliği açılır.
        var kaynakHigh = x.Profil == Kaynak && media is not null && profil == "high";
        Ekle("8x8dct", kaynakHigh ? true : main && x.Dct8x8 == true ? null : x.Dct8x8);
        Ekle("cqm", main && x.Cqm is { } cqm && !string.Equals(cqm, "flat", StringComparison.OrdinalIgnoreCase) ? null : x.Cqm);
        Ekle("deadzone-inter", x.OluBolgeInter);
        Ekle("deadzone-intra", x.OluBolgeIntra);
        // Kayıpsız 4:4:4 kodlamada hızlı P atlama bazı renk örneklerini değiştirebilir.
        Ekle("fast-pskip", kayipsiz ? false : x.HizliPAtlama);
        Ekle("nr", x.GurultuAzaltma);
        Ekle("dct-decimate", x.DctSeyreltme);
        Ekle("interlaced", x.Gecmeli && !baseline);
        Ekle("bluray-compat", x.BlurayUyumlu);
        // Geçmeli (MBAFF) kodlamada kısıtlı intra tahmin yazılmaz: x264 ikisi birlikteyken bazı karelerde çözülemeyen akış
        // üretiyor (FFmpeg: "left block unavailable for requested intra4x4 mode"; GitHub'da ölçüldü: ikisi birlikte 64
        // kodlamanın 1'inde, ayrı ayrı 0). Bkz. KisitliIntraNotu.
        Ekle("constrained-intra", x.KisitliIntra && !(x.Gecmeli && !baseline));
        Ekle("bframes", baseline && x.BKare is > 0 ? null : x.BKare);
        Ekle("weightp", baseline && x.AgirlikliP is > 0 ? null : x.AgirlikliP);
        var aralik = AnahtarKareHesabi.Aralik(k, fps);
        Ekle("keyint", aralik.EnBuyuk);
        Ekle("min-keyint", aralik.EnKucuk);
        Ekle("scenecut", k.SahneDegisimi);
        Ekle("intra-refresh", k.IntraYenileme);
        Ekle("rc-lookahead", x.IleriBakis);
        Ekle("mbtree", x.MbAgaci);
        var (crf, qp) = X264Kayipsiz(x, profil);
        switch (x.Mod)
        {
            case X264Modu.Crf:
                if (ekHiz is null) Ekle("crf", crf.ToString("0.##", Inv));
                if (x.CrfTavani is { } tavan && tavan > crf && !kayipsiz && X264Vbv(x).Tampon.HasValue)
                    Ekle("crf-max", tavan.ToString("0.##", Inv));
                break;
            case X264Modu.SabitQp:
                if (ekHiz is null) Ekle("qp", qp);
                break;
        }

        if (x.Qcomp is { } qc)
        {
            p.Add("qcomp=" + Iki(qc));
        }

        Ekle("qpmin", x.QpMin);
        Ekle("qpmax", x.QpMax);
        Ekle("qpstep", x.QpAdim);
        if (!kayipsiz)
        {
            Ekle("vbv-maxrate", cbr ? x.BitHizi : x.VbvMaks);
            Ekle("vbv-bufsize", cbr ? x.VbvTampon ?? x.BitHizi * 2 : x.VbvTampon);
            Ekle("nal-hrd", cbr ? "cbr" : x.NalHrd);
            Ekle("filler", cbr || x.Dolgu);
        }
        if (x.IpOrani is { } ip)
        {
            p.Add("ipratio=" + Iki(ip));
        }

        Ekle("aq-mode", x.AqModu);
        if (x.AqGucu is { } aq)
        {
            p.Add("aq-strength=" + Iki(aq));
        }

        // Hedefte olmayan, yalnızca değiştirildiğinde yazılan ayarlar.
        Ekle("lookahead-threads", x.IleriBakisIsParcacigi);
        Ekle("b-bias", x.BSapma);
        Ekle("b-adapt", x.BUyarlamali);
        Ekle("b-pyramid", x.BPiramit);
        Ekle("direct", x.DogrudanMv);
        if (!x.AgirlikliB)
        {
            Ekle("weightb", false);
        }

        Ekle("slices", x.Dilim);
        Ekle("slice-max-size", x.DilimBayt);
        if (!x.Cabac)
        {
            Ekle("cabac", false);
        }

        Ekle("partitions", x.Bolumler);
        if (!x.Psy)
        {
            Ekle("psy", false);
        }

        if (x.PbOrani is { } pb)
        {
            p.Add("pbratio=" + Iki(pb));
        }

        Ekle("chroma-qp-offset", x.KromaQpOfseti);
        if (x.CplxBlur is { } cb)
        {
            p.Add("cplxblur=" + Iki(cb));
        }

        if (x.QBlur is { } qb)
        {
            p.Add("qblur=" + Iki(qb));
        }

        if (!kayipsiz && x.VbvBaslangic is { } vi)
        {
            p.Add("vbv-init=" + Iki(vi));
        }

        if (x.Aud)
        {
            Ekle("aud", true);
        }

        if (x.PicStruct)
        {
            Ekle("pic-struct", true);
        }

        if (k.AcikGop)
        {
            Ekle("open-gop", true);
        }

        if (!string.IsNullOrWhiteSpace(x.EkParametreler))
        {
            foreach (var ek in x.EkParametreler.Split(':', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                // x264'ün ayar adları küçük harflidir ve büyük / küçük harfe duyarlıdır: "CRF=20" x264'te tanınmaz (FFmpeg
                // yalnızca uyarır, ayar sessizce düşer). Ad küçük harfe çevrilir, değer olduğu gibi kalır.
                var kv = ek.Split('=', 2, StringSplitOptions.TrimEntries);
                string ad = kv[0].Replace('_', '-').ToLowerInvariant();
                // FFmpeg aynı sözlük anahtarını yerinde günceller. Hız kontrolünü
                // tek kez yazarak son qp/crf/bitrate tercihinin sırasını koru.
                if (kv.Length == 2 && ad is "qp" or "crf" or "bitrate")
                    continue;
                if (kayipsiz && ad is ("vbv-maxrate" or "vbv-bufsize" or "vbv-init" or "nal-hrd" or "filler" or "fast-pskip" or "no-fast-pskip"))
                    continue;
                p.Add(kv.Length == 2 ? kv[0].ToLowerInvariant() + "=" + kv[1] : kv[0].ToLowerInvariant());
            }
            if (ekHiz is { } hiz) p.Add(hiz.Ad + "=" + hiz.Deger);
        }

        return p;
    }

    /// <summary>
    /// x264'ün CRF / QP değeri. Kayıpsız kodlama (QP 0; 8 bitte CRF 1'in altı: x264 bunu da kayıpsız kodlar) yalnızca
    /// High 4:4:4 Predictive profilinde var: seçilen profil Baseline / Main / High / High 10 / High 4:2:2 ise x264 aracı
    /// "... profile doesn't support lossless" der (FFmpeg'den geçince hata vermez, dosya High 4:4:4 olur, seçilen profil
    /// tutmaz). Profil her ayarın önüne geçtiği için o profildeki en yüksek kalite kullanılır: QP 1, CRF 1. Profil
    /// otomatikse ya da High 4:4:4 ise dokunulmaz (kayıpsız). High 10'da CRF 0 kayıpsız değildir (x264 10 bitte CRF'yi
    /// 12 kaydırır): dokunulmaz.
    /// </summary>
    public static (double Crf, int Qp) X264Kayipsiz(X264Ayarlari x, string profil)
    {
        var sinirli = profil is "baseline" or "main" or "high" or "high10" or "high422";
        var crf = sinirli && profil != "high10" && x.Crf < 1 ? 1 : x.Crf;
        var qp = sinirli && x.Qp <= 0 ? 1 : x.Qp;
        return (crf, qp);
    }

    /// <summary>
    /// x264'ün açılışta reddettiği ama düzeltilebilen ayar (günlükteki iletisinden; x264'ün kendi hesabıyla): ayarı
    /// <paramref name="a"/>'da düzeltip kısa açıklamasını döndürür; düzeltilecek bir şey yoksa null.
    /// <list type="bullet">
    /// <item>2 / 3 geçişte bit hızı bu videoda erişilemeyecek kadar düşük ("requested bitrate is too low. estimated
    /// minimum is N kbps"; kısa ve küçük videoda kare başlıkları bile N kb/s tutar): N'nin %2 fazlasıyla.</item>
    /// <item>Düz olmayan nicemleme matrisiyle (JVT) en yüksek QP x264'ün izin verdiği en düşük QP'nin altında ("Impossible
    /// QP constraints for CQM (min=X, max=Y)"; JVT'de 8 bitte en az 1, 10 bitte 7, eksi kroma QP ofsetinde daha fazla):
    /// en yüksek QP X.</item>
    /// <item>Bellek yetmedi ("malloc of size N failed", "Cannot allocate memory"; x264'ün belleği iş parçacığı ve önden
    /// bakış sayısıyla büyür: 2160×3840'ta iş parçacığı başına ~0,35 GB, 128 iş parçacığı ~47 GB): her denemede bir
    /// adım: işlemcinin kullanabileceğinden (x264'ün kendi seçtiği, mantıksal işlemci × 1,5) fazla iş parçacığı yarıya,
    /// sonra 60'tan uzun önden bakış yarıya (en az 60), sonra iş parçacığı, sonra önden bakış. Ek parametrelerde yazılı
    /// değere dokunulmaz. <paramref name="islemci"/>: mantıksal işlemci sayısı (boşsa bu bilgisayarınki).</item>
    /// </list>
    /// </summary>
    public static string? X264Duzelt(string gunluk, ProfilAyarlari a, int? islemci = null, bool coktu = false)
    {
        if (a.Video.Kodlayici != VideoKodlayici.X264)
        {
            return null;
        }

        var x = a.Video.X264;
        if (BellekYetmedi(gunluk))
        {
            var boyut = System.Text.RegularExpressions.Regex.Match(gunluk, @"malloc of size (\d+) failed");
            var neden = boyut.Success && long.TryParse(boyut.Groups[1].Value, NumberStyles.Integer, Inv, out var bayt)
                ? $"Bellek yetmedi (x264 {Math.Max(1, (bayt + (1 << 20) - 1) >> 20)} MB daha ayıramadı)"
                : "Bellek yetmedi";
            var otomatik = X264OtomatikIsParcacigi(islemci ?? Environment.ProcessorCount);
            int? isParcacigi = EkDeger(x, "threads") is null ? x.IsParcacigi ?? otomatik : null;
            int? ileriBakis = EkDeger(x, "rc-lookahead") is null ? x.IleriBakis ?? X264HizAyarininIleriBakisi(x.OnAyar, x.Ayar) : null;
            if (isParcacigi is { } fazla && fazla > otomatik)
            {
                x.IsParcacigi = Math.Max(1, fazla / 2);
                return $"{neden}: iş parçacığı {fazla} → {x.IsParcacigi}";
            }

            if (ileriBakis is { } uzun && uzun > 60)
            {
                x.IleriBakis = uzun / 2 < 70 ? 60 : uzun / 2;
                return $"{neden}: önden bakış {uzun} → {x.IleriBakis} kare";
            }

            if (isParcacigi is { } t && t > 1)
            {
                x.IsParcacigi = t / 2;
                return $"{neden}: iş parçacığı {t} → {x.IsParcacigi}";
            }

            if (ileriBakis is { } la && la > 0)
            {
                x.IleriBakis = la / 2;
                return $"{neden}: önden bakış {la} → {x.IleriBakis} kare";
            }

            return null;
        }

        if (coktu || gunluk.Contains("Assertion failed", StringComparison.Ordinal))
        {
            // x264 çöktü. Geçmeli kodlamada çok iş parçacığıyla x264'ün iç denetimi düşüyor ("mv_max_spel"; arama aralığı
            // 16'nın altındayken; program onu zaten en az 16 yapar): iş parçacığı 1. JVT gibi bir nicemleme matrisi çok
            // düşük QP ve eksi kroma QP ofsetiyle erişim ihlaline yol açıyor (GitHub'da ölçüldü: QP 8 ve altı, kroma -3 ve
            // altı): düz matris.
            if (gunluk.Contains("mv_max_spel", StringComparison.Ordinal) && x.Gecmeli && x.IsParcacigi != 1)
            {
                var eskiIs = x.IsParcacigi?.ToString(Inv) ?? "otomatik";
                x.IsParcacigi = 1;
                return $"x264 geçmeli kodlamada çok iş parçacığıyla düştü: iş parçacığı {eskiIs} → 1";
            }

            if (x.Cqm is { } matrisAdi && !matrisAdi.Equals("flat", StringComparison.OrdinalIgnoreCase))
            {
                x.Cqm = "flat";
                return $"x264 {matrisAdi.ToUpperInvariant()} nicemleme matrisiyle bu ayarlarda düştü: düz matris";
            }

            return null;
        }

        var dusuk = System.Text.RegularExpressions.Regex.Match(gunluk, @"requested bitrate is too low\. estimated minimum is (\d+) kbps");
        if (dusuk.Success && x.Mod is X264Modu.IkiGecis or X264Modu.UcGecis
            && int.TryParse(dusuk.Groups[1].Value, NumberStyles.Integer, Inv, out var enAz))
        {
            // En yüksek bit hızı (VBV) ortalamadan düşükse x264 CBR sayar ve ortalamayı ona indirir ("max bitrate less than
            // average bitrate, assuming CBR"): kodlanan bit hızı en yüksek bit hızıdır, o yükseltilir (ortalama da en az o).
            var vbvKisitli = x.VbvMaks is > 0 && x.VbvMaks < x.BitHizi;
            var eski = vbvKisitli ? x.VbvMaks!.Value : x.BitHizi;
            var yeni = Math.Max((int)Math.Ceiling(enAz * 1.02) + 1, eski + 1);
            if (yeni > 1_000_000)
            {
                return null;
            }

            var gecis = x.Mod == X264Modu.IkiGecis ? 2 : 3;
            if (vbvKisitli)
            {
                x.VbvMaks = yeni;
                x.BitHizi = Math.Max(x.BitHizi, yeni);
                return $"en yüksek bit hızı {Bicim.BitHizi(eski)} bu videoda {gecis} geçişle kodlanamıyor "
                       + $"(x264: en az {enAz} kb/s): {Bicim.BitHizi(yeni)}";
            }

            x.BitHizi = yeni;
            return $"{Bicim.BitHizi(eski)} bu videoda {gecis} geçişle kodlanamıyor (x264: en az {enAz} kb/s): {Bicim.BitHizi(yeni)}";
        }

        var cqm = System.Text.RegularExpressions.Regex.Match(gunluk, @"Impossible QP constraints for CQM \(min=(\d+), max=(-?\d+)\)");
        if (cqm.Success && int.TryParse(cqm.Groups[1].Value, NumberStyles.Integer, Inv, out var qpEnAz)
            && int.TryParse(cqm.Groups[2].Value, NumberStyles.Integer, Inv, out var qpEnCok))
        {
            var matris = (x.Cqm ?? "JVT").ToUpperInvariant();
            if (x.QpMax is { } qpMax && qpMax < qpEnAz)
            {
                x.QpMax = qpEnAz;
                return $"{matris} nicemleme matrisiyle en yüksek QP en az {qpEnAz} olabilir (x264): qpmax {qpMax} → {qpEnAz}";
            }

            if (x.QpMin is { } qpMin && qpMin >= qpEnAz && qpMin > qpEnCok && qpEnCok >= 0)
            {
                x.QpMin = qpEnCok;
                return $"{matris} nicemleme matrisiyle en düşük QP en çok {qpEnCok} olabilir (x264): qpmin {qpMin} → {qpEnCok}";
            }

            if (x.Cqm is { } c && !c.Equals("flat", StringComparison.OrdinalIgnoreCase))
            {
                // Matrisin kendisi bu ayarlarla (ör. eksi kroma QP ofseti, psy) hiçbir QP'de kullanılamıyor.
                x.Cqm = "flat";
                return $"{matris} nicemleme matrisi bu ayarlarla kullanılamıyor (x264: QP en az {qpEnAz}, en çok {qpEnCok}): düz matris";
            }
        }

        return null;
    }

    /// <summary>Geçmeli (MBAFF) kodlamada x264'ün güvenle kullanabildiği en küçük arama aralığı (piksel).</summary>
    public const int GecmeliEnAzAramaAraligi = 16;

    /// <summary>
    /// Geçmeli kodlamada arama aralığı en az <see cref="GecmeliEnAzAramaAraligi"/> yapıldıysa yeni değer (tek iş
    /// parçacığında gerekmez), değilse null.
    /// </summary>
    public static int? GecmeliAramaAraligi(ProfilAyarlari a, MediaInfo? media)
    {
        var x = a.Video.X264;
        return a.Video.Kodlayici == VideoKodlayici.X264 && x.Gecmeli && ProfilCoz(x.Profil, media) != "baseline"
               && x.IsParcacigi != 1 && x.MeAraligi is { } r && r < GecmeliEnAzAramaAraligi
            ? GecmeliEnAzAramaAraligi
            : null;
    }

    /// <summary>Geçmeli kodlamada arama aralığı büyütüldüyse kısa açıklama, değilse null.</summary>
    public static string? AramaAraligiNotu(ProfilAyarlari a, MediaInfo? media) =>
        GecmeliAramaAraligi(a, media) is { } yeni
            ? $"geçmeli kodlamada arama aralığı en az {yeni} (x264 daha küçüğünde çok iş parçacığıyla düşüyor): {a.Video.X264.MeAraligi} → {yeni}"
            : null;

    /// <summary>
    /// Geçmeli kodlamada kısıtlı intra tahmin kapatıldıysa kısa açıklama (satırdaki bilgi için), değilse null. Bkz.
    /// <see cref="X264Parametreleri"/>.
    /// </summary>
    public static string? KisitliIntraNotu(ProfilAyarlari a, MediaInfo? media)
    {
        var x = a.Video.X264;
        return a.Video.Kodlayici == VideoKodlayici.X264 && x.KisitliIntra && x.Gecmeli && ProfilCoz(x.Profil, media) != "baseline"
            ? "geçmeli kodlamada kısıtlı intra tahmin kapatıldı (x264 ikisi birlikteyken çözülemeyen kare üretebiliyor)"
            : null;
    }

    /// <summary>Günlükte bellek ayrılamadığı yazıyor mu (x264: "malloc of size N failed"; FFmpeg: "Cannot allocate memory").</summary>
    public static bool BellekYetmedi(string gunluk) =>
        gunluk.Contains("malloc of size", StringComparison.OrdinalIgnoreCase)
        || gunluk.Contains("Cannot allocate memory", StringComparison.OrdinalIgnoreCase);

    /// <summary>x264'ün iş parçacığı sayısı boşken kendi seçtiği değer (çerçeve iş parçacıklarında mantıksal işlemci × 1,5).</summary>
    public static int X264OtomatikIsParcacigi(int islemci) => Math.Max(1, islemci * 3 / 2);

    /// <summary>x264 hız ayarının (preset) ve ayarının (tune) önden bakışı (rc-lookahead; x264'teki gibi).</summary>
    private static int X264HizAyarininIleriBakisi(string? onAyar, string? ayar)
    {
        var n = onAyar?.Trim().ToLowerInvariant() switch
        {
            "ultrafast" or "superfast" => 0,
            "veryfast" => 10,
            "faster" => 20,
            "fast" => 30,
            "slow" => 50,
            "slower" or "veryslow" or "placebo" => 60,
            _ => 40, // x264'ün varsayılanı (medium)
        };

        foreach (var t in (ayar ?? string.Empty).Split(new[] { ',', '.', '/', '-', '+' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (t.Equals("zerolatency", StringComparison.OrdinalIgnoreCase))
            {
                n = 0;
            }
        }

        return n;
    }

    /// <summary>
    /// x264 kayıpsız mı kodlayacak: 8 bitte CRF 0 (1'in altı) ya da QP 0, kayıpsız olabilen profilde (otomatik / High
    /// 4:4:4; <see cref="X264Kayipsiz"/>). x264 kayıpsızda sabit QP'ye geçer ve VBV'yi (en yüksek bit hızı / tampon) yok
    /// sayar. 10 bitte CRF 0 kayıpsız değildir (x264'te QP 12).
    /// </summary>
    public static bool X264KayipsizMi(ProfilAyarlari a, MediaInfo? m) =>
        X264KayipsizMi(a, m, X264EkHizKontrolu(a.Video.X264));

    internal static (string Ad, string Deger)? X264EkHizKontrolu(X264Ayarlari x)
    {
        (string, string)? son = null;
        foreach (var ek in x.EkParametreler.Split(':', StringSplitOptions.RemoveEmptyEntries))
        {
            // Ad küçük harfe çevrilir (X264Parametreleri gibi): "CRF=20" de hız kontrolüdür.
            var kv = ek.Split('=', 2, StringSplitOptions.TrimEntries);
            var ad = kv[0].ToLowerInvariant();
            if (kv.Length == 2 && ad is "qp" or "crf" or "bitrate")
                son = (ad, kv[1]);
        }
        return son;
    }

    private static bool X264KayipsizMi(ProfilAyarlari a, MediaInfo? m, (string Ad, string Deger)? ekHiz)
    {
        if (a.Video.Kodlayici != VideoKodlayici.X264)
        {
            return false;
        }

        var x = a.Video.X264;
        if (ekHiz is { } hiz)
            return hiz.Ad switch
            {
                "qp" => int.TryParse(hiz.Deger, NumberStyles.Integer, Inv, out var q) && q == 0
                    || hiz.Deger.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                    && uint.TryParse(hiz.Deger.AsSpan(2), NumberStyles.AllowHexSpecifier, Inv, out var h) && h == 0,
                "crf" => double.TryParse(hiz.Deger, NumberStyles.Float, Inv, out var c)
                    && c < 1 && PikselBicimi(a, m) != "yuv420p10le",
                _ => false,
            };
        var (crf, qp) = X264Kayipsiz(x, ProfilCoz(x.Profil, m));
        return x.Mod switch
        {
            X264Modu.Crf => crf < 1 && PikselBicimi(a, m) != "yuv420p10le",
            X264Modu.SabitQp => qp <= 0,
            _ => false,
        };
    }

    /// <summary>
    /// Kayıpsız ayar profil yüzünden değiştiyse kısa açıklama (satırdaki bilgi için), değilse null. Bkz. <see cref="X264Kayipsiz"/>.
    /// </summary>
    public static string? X264KayipsizNotu(ProfilAyarlari a, MediaInfo? media)
    {
        var x = a.Video.X264;
        if (a.Video.Kodlayici != VideoKodlayici.X264 || X264EkHizKontrolu(x).HasValue)
        {
            return null;
        }

        var profil = ProfilCoz(x.Profil, media);
        var (crf, qp) = X264Kayipsiz(x, profil);
        return x.Mod switch
        {
            X264Modu.Crf when crf != x.Crf => $"{Bicim.ProfilAdi(profil)} profilde kayıpsız yok: CRF {Bicim.Sayi(crf)}",
            X264Modu.SabitQp when qp != x.Qp => $"{Bicim.ProfilAdi(profil)} profilde kayıpsız yok: QP {qp}",
            _ => null,
        };
    }

    // --------------------------------------------------------------------------- Kaynakla aynı profil / seviye

    /// <summary>Ayarlarda profil ve seviye için "kaynakla aynı" değeri.</summary>
    public const string Kaynak = "kaynak";

    /// <summary>
    /// "kaynak" profilini çözer: H.264 kaynakta aynı profil (Baseline / Main / High; çıktı 8 bit 4:2:0 olduğu
    /// için High 10 / 4:2:2 / 4:4:4 → High). Başka codec'lerde (HEVC, AV1, ProRes...) H.264 karşılığı
    /// olmadığından Main. Kaynak bilinmiyorsa (ayar penceresi önizlemesi) "(kaynak)".
    /// </summary>
    public static string ProfilCoz(string profil, MediaInfo? m)
    {
        if (profil != Kaynak)
        {
            return profil;
        }

        if (m is null)
        {
            return "(kaynak)";
        }

        if (m.VideoCodec != "h264" || string.IsNullOrEmpty(m.VideoProfil))
        {
            return "main";
        }

        return m.VideoProfil.Contains("Baseline", StringComparison.OrdinalIgnoreCase) ? "baseline"
            : m.VideoProfil.Contains("High", StringComparison.OrdinalIgnoreCase) ? "high"
            : "main";
    }

    /// <summary>
    /// "kaynak" seviyesini çözer: H.264 kaynakta aynı seviye (42 → "4.2", 9 → "1b"); başka codec'lerde
    /// seviyeler H.264'le aynı anlamda olmadığından otomatik (boş: x264 / NVENC kendisi seçer).
    /// </summary>
    public static string SeviyeCoz(string seviye, MediaInfo? m)
    {
        if (seviye != Kaynak)
        {
            return seviye;
        }

        if (m is null)
        {
            return "(kaynak)";
        }

        if (m.VideoCodec != "h264" || m.VideoSeviye is not { } l)
        {
            return string.Empty;
        }

        // Tanınmayan değer (bozuk ya da boş seviye bilgisi) ffmpeg'e verilirse kodlayıcı açılmaz: otomatik.
        var s = l == 9 ? "1b" : string.Create(Inv, $"{l / 10}.{l % 10}");
        return H264Seviye.Sira(s) >= 0 ? s : string.Empty;
    }

    /// <summary>Çıktı görüntüsünün boyutu (ölçekleme ve kırpmadan sonra).</summary>
    public static (int Genislik, int Yukseklik) CiktiBoyutu(ProfilAyarlari a, MediaInfo m)
    {
        var v = a.Video;
        var kat = YukseklikKati(a, m);
        if (v.Cozunurluk == CozunurlukModu.Kaynak)
        {
            // Filtredeki gibi: scale=trunc(iw*sar/2)*2:trunc(ih/kat)*kat (döndürme ffmpeg'de önce uygulanır).
            var sar = m.Rotation is 90 or 270 ? 1.0 / m.Sar : m.Sar;
            return ((int)Math.Floor(m.DisplayWidth * sar / 2) * 2, m.DisplayHeight / kat * kat);
        }

        return (v.Genislik - (v.Genislik % 2), v.Yukseklik - (v.Yukseklik % kat));
    }

    /// <summary>
    /// Çıktı yüksekliğinin katı: x264'te geçmeli (interlaced) kodlamada 4:2:0 görüntünün yüksekliği 4'ün katı olmalı
    /// (iki alanın her birinde renk satırları çift sayıda; değilse x264 "height not divisible by 4" deyip açılmaz,
    /// ör. 1080×1350); öteki durumlarda 2. Baseline'da geçmeli kodlama yok (yalnızca ilerleyen).
    /// </summary>
    public static int YukseklikKati(ProfilAyarlari a, MediaInfo? m) =>
        a.Video.Kodlayici == VideoKodlayici.X264 && a.Video.X264.Gecmeli
        && ProfilCoz(a.Video.X264.Profil, m) != "baseline"
        && PikselBicimi(a, m).StartsWith("yuv420", StringComparison.Ordinal) ? 4 : 2;

    /// <summary>Geçmeli 4:2:0'da hedef yükseklik 4'ün katına indiyse kısa açıklama (satırdaki bilgi); yoksa null.</summary>
    public static string? YukseklikNotu(ProfilAyarlari a, MediaInfo? m)
    {
        if (YukseklikKati(a, m) != 4)
        {
            return null;
        }

        int? istenen = a.Video.Cozunurluk != CozunurlukModu.Kaynak
            ? a.Video.Yukseklik - (a.Video.Yukseklik % 2)
            : m is not null ? m.DisplayHeight / 2 * 2 : null;
        return istenen is { } h && h % 4 != 0
            ? $"geçmeli 4:2:0'da yükseklik 4'ün katı: {h} → {h / 4 * 4}"
            : null;
    }

    /// <summary>NVENC'in sınırlı en yüksek bit hızı (kb/s); sınırsızsa (kayıpsızda da) null.</summary>
    private static int? NvencBitHizi(NvencAyarlari n) => n.Kayipsiz ? null : n.Mod switch
    {
        NvencModu.Cbr => n.BitHizi,
        NvencModu.DegiskenBitHizi => n.MaksBitHizi ?? n.BitHizi,
        NvencModu.SabitKalite => n.MaksBitHizi,
        _ => null,
    };

    /// <summary>
    /// NVENC'in VBV tamponu (kbit). Boşsa: CBR'de bit hızı kadar (1 saniye; seviye sınırına sığar), VBR'de
    /// ffmpeg'in varsayılanı olan bit hızının 2 katı. Sabit kalite / QP'de yok: ffmpeg sabit kalitede tamponu
    /// yok sayar (nvenc.c: "CQ mode shall discard avg bitrate/vbv buffer size"), kart seviyenin tamponunu kullanır.
    /// Kayıpsızda da yok (bit hızı sınırı yoktur).
    /// </summary>
    private static int? NvencTampon(NvencAyarlari n) => n.Kayipsiz ? null : n.Mod switch
    {
        NvencModu.Cbr => n.Tampon ?? n.BitHizi,
        NvencModu.DegiskenBitHizi => n.Tampon ?? n.BitHizi * 2,
        _ => null,
    };

    /// <summary>
    /// Sabit kalitede kartın kullanacağı tampon (kbit): seviyenin en büyük tamponu (ffmpeg verilen tamponu yok
    /// sayar). "En çok" boyut tahmini için; seviye bilinmiyorsa (otomatik) çıktıya yeten en düşük seviyeninki.
    /// </summary>
    public static int? NvencSabitKaliteTamponu(ProfilAyarlari a, MediaInfo media)
    {
        var n = a.Video.Nvenc;
        var profil = NvencProfili(n, media);
        var high = profil.StartsWith("high", StringComparison.Ordinal);
        var seviye = NvencSeviyesi(a, media);
        if (H264Seviye.Sira(seviye) < 0)
        {
            var (w, h) = CiktiBoyutu(a, media);
            seviye = H264Seviye.EnAz(w, h, CiktiKareHizi(a, media), NvencBitHizi(n), null, NvencEnAzDpb(n, profil), high)
                     ?? string.Empty;
        }

        return H264Seviye.EnFazlaTampon(seviye, high);
    }

    /// <summary>
    /// NVENC'e verilecek seviye. "kaynak" ise kaynağın seviyesi; ama çıktının boyutu, kare hızı, bit hızı,
    /// tamponu ya da referans kare sayısı o seviyenin sınırını aşıyorsa yeten en düşük seviye. NVENC aşan
    /// seviyeyi kabul etmez ("Invalid Level"), kodlamayı hiç başlatmaz.
    /// </summary>
    public static string NvencSeviyesi(ProfilAyarlari a, MediaInfo? media)
    {
        var n = a.Video.Nvenc;
        var seviye = SeviyeCoz(n.Seviye, media);
        if (n.Seviye != Kaynak || media is null || string.IsNullOrEmpty(seviye))
        {
            return seviye;
        }

        var profil = NvencProfili(n, media);
        var (w, h) = CiktiBoyutu(a, media);

        // DPB, referans kare sayısı kadar verilir (NvencDpb; B-kare varsa en az 2 ya da 3); boşsa seviyeye göre
        // seçildiği için B-karenin gerektirdiği kadar yeter.
        // Kaynağın zamanları korunuyorsa (değişken kare hızı, ızgaraya oturmayan kareler) ortalama hız kartın gördüğü anlık
        // hızı temsil etmez: seviyeyi kart seçer. Izgarada kart ızgaranın kare hızını görür (FFmpeg'in kodlayıcıya verdiği;
        // ortalamadan en çok %0,5 farklı): büyüğü sayılır.
        if (a.Video.KareHiziModu == KareHiziModu.Kaynak && media.KaynakZamaniKorunur)
            return string.Empty;
        var fps = CiktiKareHizi(a, media);
        if (a.Video.KareHiziModu == KareHiziModu.Kaynak && media.KaynakZamani is { KareHizi: > 0 } izgara)
            fps = Math.Max(fps, izgara.KareHizi);
        var gerekli = H264Seviye.EnAz(
            w, h, fps, NvencBitHizi(n), NvencTampon(n),
            Math.Max(n.Ref ?? 1, NvencEnAzDpb(n, profil)),
            high: profil.StartsWith("high", StringComparison.Ordinal));
        return H264Seviye.EnYuksek(seviye, gerekli);
    }

    /// <summary>
    /// NVENC'in DPB'si (dosyadaki referans kare tamponu, max_num_ref_frames). ffmpeg'de -refs yalnızca bir karenin
    /// kaç kareye baktığıdır; DPB ayrı ayardır (-dpb_size) ve boşsa kart kendisi seçer (6 kare). 1080p'de 4.x
    /// seviyeleri en fazla 4 kare taşır: kartın seçtiği 6 kare seviyeyi aşar ve NVENC "Invalid Level" verir.
    /// Bu yüzden referans kare sayısı verilmişse DPB de o kadar (B-karenin gerektirdiğinden az değil, bkz.
    /// NvencEnAzDpb); verilmemişse ve seviye belliyse seviyenin taşıyabildiği kadar (en fazla kartın seçeceği 6
    /// kare). Seviye otomatikse kart seçer.
    /// </summary>
    private static int? NvencDpb(NvencAyarlari n, string seviye, string profil, ProfilAyarlari a, MediaInfo? media)
    {
        if (n.Ref is { } r)
        {
            return Math.Max(r, NvencEnAzDpb(n, profil));
        }

        if (media is null || H264Seviye.Sira(seviye) < 0)
        {
            return null;
        }

        // Elle seçilen seviye B-karenin gerektirdiğini taşıyamıyorsa kart "Invalid Level" verir (açıklaması: seviye düşük).
        var (w, h) = CiktiBoyutu(a, media);
        return H264Seviye.EnFazlaDpb(seviye, w, h) is { } enFazla
            ? Math.Max(Math.Min(6, enFazla), NvencEnAzDpb(n, profil))
            : null;
    }

    /// <summary>
    /// NVENC'in profili. Kayıpsızda ffmpeg profili yok sayar, dosya her zaman High 4:4:4 Predictive olur; seçilen
    /// profil yalnızca renk örneklemesini belirler (PikselBicimi: High 4:4:4 → 4:4:4, ötekiler → 4:2:0). Baseline'ın
    /// sınırları (B-kare, CABAC, ağırlıklı tahmin yok) kayıpsızda geçerli değildir: 4:2:0'da "high" sayılır.
    /// </summary>
    private static string NvencProfili(NvencAyarlari n, MediaInfo? media) =>
        n.Kayipsiz
            ? (ProfilCoz(n.Profil, media) == "high444p" ? "high444p" : "high")
            : ProfilCoz(n.Profil, media);

    /// <summary>
    /// B-kare sayısı. Baseline profilde B-kare yoktur; ağırlıklı tahmin de B-karelerle birlikte kullanılamaz
    /// (NVENC "Weighted Prediction not supported with B-frames" verip hiç açılmaz). İkisinde de 0.
    /// </summary>
    private static int? NvencBKare(NvencAyarlari n, string profil) =>
        profil == "baseline" || NvencAgirlikliTahmin(n, profil) ? 0 : n.BKare;

    /// <summary>Ağırlıklı tahmin (Baseline profilde yoktur).</summary>
    private static bool NvencAgirlikliTahmin(NvencAyarlari n, string profil) => n.AgirlikliTahmin && profil != "baseline";

    /// <summary>
    /// B-karenin gerektirdiği en az DPB: B-kare referans olarak kullanılıyorsa 3 (NVENC "DPB size should be greater
    /// than or equal to 3 for B as reference" verip açılmaz; kullanıcının kartında denendi), yalnızca B-kare varsa
    /// 2 (önceki ve sonraki kare), B-kare yoksa 1. B-kare sayısı boşsa kartın varsayılanı B-kareli sayılır.
    /// </summary>
    private static int NvencEnAzDpb(NvencAyarlari n, string profil) => NvencBKare(n, profil) switch
    {
        0 => 1,
        null => 3,
        _ => n.BRefModu == "disabled" ? 2 : 3,
    };

    /// <summary>
    /// Entropi kodlaması: Baseline ve High 4:4:4 profilde kart yalnızca CAVLC kullanır (Baseline'da CABAC yoktur;
    /// NVENC 4:4:4'ü yalnızca CAVLC ile kodlar, CABAC seçilse de; kullanıcının kartında denendi).
    /// </summary>
    private static string NvencEntropi(NvencAyarlari n, string profil) =>
        profil is "baseline" or "high444p" ? "cavlc" : n.Kodlama;

    /// <summary>
    /// x264'e verilecek seviye. "kaynak" ise kaynağın seviyesi; ama çıktının boyutu, kare hızı, VBV'si (en yüksek
    /// bit hızı / tampon) ya da referans kareleri (DPB) o seviyenin sınırını aşıyorsa yeten en düşük seviye
    /// (NVENC'teki gibi). x264 aşan seviyeyle de kodlar, yalnızca uyarır; ama dosya kendi yazdığı seviyeye uymazdı.
    /// </summary>
    public static string X264Seviyesi(ProfilAyarlari a, MediaInfo? media)
    {
        var x = a.Video.X264;
        var seviye = SeviyeCoz(x.Seviye, media);
        if (x.Seviye != Kaynak || media is null || string.IsNullOrEmpty(seviye))
        {
            return seviye;
        }

        var (w, h) = CiktiBoyutu(a, media);
        var fps = CiktiKareHizi(a, media);
        var (vbvMaks, vbvTampon) = X264KayipsizMi(a, media) ? (null, null) : X264Vbv(x);
        var gerekli = H264Seviye.EnAz(
            w, h, fps, vbvMaks, vbvTampon, X264Dpb(x, AnahtarKareHesabi.Aralik(a.AnahtarKare, fps).EnBuyuk, media),
            high: X264HighYazilirMi(x, media));
        return H264Seviye.EnYuksek(seviye, gerekli);
    }

    /// <summary>
    /// x264'ün kullanacağı VBV (kb/s, kbit); kullanmayacaksa (null, null). x264 VBV'yi yalnızca tampon verilince
    /// kullanır: CRF'de en yüksek bit hızı da gerekir (yoksa tamponu yok sayar), ortalama bit hızı ve 2 / 3 geçişte
    /// en yüksek bit hızı boşsa ortalamaya eşitlenir; sabit QP'de VBV yoktur. Ek parametrelerdeki değer önce gelir.
    /// </summary>
    private static (int? Maks, int? Tampon) X264Vbv(X264Ayarlari x)
    {
        if (x.Mod == X264Modu.SabitQp)
        {
            return (null, null);
        }

        var cbr = x.Mod == X264Modu.Cbr;
        var maks = EkSayi(x, "vbv-maxrate") ?? (cbr ? x.BitHizi : x.VbvMaks);
        var tampon = EkSayi(x, "vbv-bufsize") ?? (cbr ? x.VbvTampon ?? x.BitHizi * 2 : x.VbvTampon);
        if (tampon is not > 0)
        {
            return (null, null);
        }

        if (maks is > 0)
        {
            return (maks, tampon);
        }

        // En yüksek bit hızı yok: CRF'de x264 tamponu yok sayar; ortalama bit hızında "assuming CBR" der.
        if (x.Mod == X264Modu.Crf)
        {
            return (null, null);
        }

        return (x.BitHizi, tampon);
    }

    /// <summary>
    /// Seviyenin taşıması gereken DPB (çözücünün saklayacağı kare sayısı), x264'ün hesabıyla: B-kare varsa en az 2,
    /// B-piramitte (x264 piramidi 2'den az B-karede kapatır) en az 4; referans kare sayısı açıkça verildiyse en az o
    /// kadar. Referans boşsa ffmpeg hız ayarının referansını seviyenin taşıyabileceğine kendisi kısar (seviyeyi
    /// zorlamaz). Boş bırakılan B-kare hız ayarından (preset / tune); ek parametrelerdeki değer önce gelir.
    /// </summary>
    private static int X264Dpb(X264Ayarlari x, int? anahtarKareAraligi, MediaInfo? media = null)
    {
        var refs = EkSayi(x, "ref") ?? x.Ref;
        // Baseline'da B-kare yoktur (profil her ayarın önüne geçer; ek parametrelerdeki değer yine önce gelir).
        var bKare = EkSayi(x, "bframes") ?? (ProfilCoz(x.Profil, media) == "baseline" ? 0 : x.BKare ?? X264HizAyarininBKaresi(x.OnAyar, x.Ayar));
        if (x.BlurayUyumlu || EkSayi(x, "bluray-compat") is > 0)
        {
            // x264 Blu-ray uyumunda en çok 6 referans, 3 B-kare kullanır.
            refs = refs is { } r ? Math.Min(r, 6) : (int?)null;
            bKare = Math.Min(bKare, 3);
        }

        bKare = Math.Clamp(bKare, 0, anahtarKareAraligi is { } g && g > 1 ? Math.Min(16, g - 1) : 16);
        var piramit = EkDeger(x, "b-pyramid") ?? x.BPiramit ?? "normal";
        var bKareIcin = bKare >= 2 && piramit is not ("none" or "0") ? 4 : bKare > 0 ? 2 : 1;
        return Math.Max(refs is { } n ? Math.Clamp(n, 1, 16) : 1, bKareIcin);
    }

    /// <summary>x264 hız ayarının (preset) ve ayarının (tune) B-kare sayısı (x264'teki gibi).</summary>
    private static int X264HizAyarininBKaresi(string? onAyar, string? ayar)
    {
        var bKare = onAyar?.Trim().ToLowerInvariant() switch
        {
            "ultrafast" => 0,
            "veryslow" => 8,
            "placebo" => 16,
            _ => 3, // x264'ün varsayılanı
        };

        // x264 tune'ları hız ayarından sonra ve yazıldıkları sırayla uygular.
        foreach (var t in (ayar ?? string.Empty).Split(new[] { ',', '.', '/', '-', '+' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            switch (t.ToLowerInvariant())
            {
                case "animation":
                    bKare += 2;
                    break;
                case "zerolatency":
                    bKare = 0;
                    break;
            }
        }

        return bKare;
    }

    /// <summary>
    /// x264 dosyaya özelliklerin gerektirdiği en düşük profili yazar; High'ın 1,25 kat bit hızı / tampon sınırı
    /// yalnızca dosya gerçekten High (8x8 DCT ya da düz olmayan niceleme matrisi) olunca geçerli. Profil "kaynakla
    /// aynı" ve kaynak High ise program 8x8 DCT'yi açar. Emin olunamayan durumda Main sınırı (daha yüksek seviye).
    /// </summary>
    private static bool X264HighYazilirMi(X264Ayarlari x, MediaInfo? media)
    {
        var profil = ProfilCoz(x.Profil, media);
        if (!profil.StartsWith("high", StringComparison.Ordinal))
        {
            return false;
        }

        // Ek parametreler komutun sonunda (x264 son değeri kullanır); sonra programın açtığı 8x8 DCT; sonra ayar /
        // hız ayarı (yalnızca ultrafast 8x8 DCT'yi kapatır).
        var ek = EkSayi(x, "8x8dct");
        var dct = ek is not null
            ? ek > 0
            : (x.Profil == Kaynak && profil == "high")
              || (x.Dct8x8 ?? !string.Equals(x.OnAyar, "ultrafast", StringComparison.OrdinalIgnoreCase));
        var cqm = x.Cqm is { } c && !string.Equals(c, "flat", StringComparison.OrdinalIgnoreCase);
        return dct || cqm;
    }

    /// <summary>
    /// Ek x264 parametrelerinde (anahtar=değer:anahtar=değer) anahtarın son değeri (x264 sonuncuyu kullanır);
    /// "no-anahtar=1" 0 sayılır (x264'teki gibi); yoksa null.
    /// </summary>
    private static string? EkDeger(X264Ayarlari x, string anahtar)
    {
        string? deger = null;
        foreach (var parca in x.EkParametreler.Split(':', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var esit = parca.IndexOf('=');
            var ad = (esit < 0 ? parca : parca[..esit]).Trim().Replace('_', '-').ToLowerInvariant();
            if (ad == anahtar)
            {
                deger = esit < 0 ? "1" : parca[(esit + 1)..].Trim();
            }
            else if (ad == "no-" + anahtar)
            {
                var v = esit < 0 ? "1" : parca[(esit + 1)..].Trim().ToLowerInvariant();
                deger = v is "0" or "false" or "no" ? "1" : "0";
            }
        }

        return deger;
    }

    /// <summary>Ek parametredeki sayı; açık / kapalı değerleri (true / yes, false / no) 1 / 0 sayılır.</summary>
    private static int? EkSayi(X264Ayarlari x, string anahtar) => EkDeger(x, anahtar)?.ToLowerInvariant() switch
    {
        null => null,
        "true" or "yes" => 1,
        "false" or "no" => 0,
        var d => int.TryParse(d, NumberStyles.Integer, Inv, out var n) ? n : (int?)null,
    };

    private static void X264Bayraklari(List<string> args, ProfilAyarlari a, int gecis, string gecisDosyasi, MediaInfo? media)
    {
        var x = a.Video.X264;
        var profil = ProfilCoz(x.Profil, media);
        var seviye = X264Seviyesi(a, media);
        args.AddRange(["-c:v", "libx264", "-preset", x.OnAyar]);
        if (!string.IsNullOrEmpty(x.Ayar))
        {
            args.AddRange(["-tune", x.Ayar]);
        }

        if (!string.IsNullOrEmpty(profil))
        {
            args.AddRange(["-profile:v", profil]);
        }

        if (!string.IsNullOrEmpty(seviye))
        {
            args.AddRange(["-level:v", seviye]);
        }

        if (x.Mod is X264Modu.OrtalamaBitHizi or X264Modu.IkiGecis or X264Modu.UcGecis or X264Modu.Cbr)
        {
            args.AddRange(["-b:v", x.BitHizi.ToString(Inv) + "k"]);
        }

        if (gecis != 0)
        {
            args.AddRange(["-pass", gecis.ToString(Inv), "-passlogfile", gecisDosyasi]);
            if (gecis == 1)
            {
                args.AddRange(["-fastfirstpass", x.HizliIlkGecis ? "1" : "0"]);
            }
        }
    }

    internal static void NvencQpSinirlari(List<string> args, int? min, int? maks)
    {
        if (min > maks) throw new InvalidOperationException("En küçük QP, en büyük QP'den büyük olamaz.");
        // NVENC, üst sınırı ancak alt sınır da verilirse uygular. 0, desteklenen en düşük QP'dir.
        if (min.HasValue || maks.HasValue) args.AddRange(["-qmin", (min ?? 0).ToString(Inv)]);
        if (maks.HasValue) args.AddRange(["-qmax", maks.Value.ToString(Inv)]);
    }

    private static void Nvenc(List<string> args, ProfilAyarlari a, double fps, MediaInfo? media)
    {
        var n = a.Video.Nvenc;
        var profil = NvencProfili(n, media);
        var seviye = NvencSeviyesi(a, media);
        var k = a.AnahtarKare;
        args.AddRange(["-c:v", "h264_nvenc", "-preset", n.OnAyar]);
        if (!string.IsNullOrEmpty(n.Ayar))
        {
            args.AddRange(["-tune", n.Ayar]);
        }

        // Kayıpsızda ffmpeg profili yok sayar (nvenc.c yalnızca kayıpsız değilken yazar); kart High 4:4:4 Predictive kullanır.
        if (!string.IsNullOrEmpty(profil) && !n.Kayipsiz)
        {
            args.AddRange(["-profile:v", profil]);
        }

        if (!string.IsNullOrEmpty(seviye))
        {
            args.AddRange(["-level:v", seviye]);
        }

        static string Kb(int v) => v.ToString(Inv) + "k";
        if (n.Kayipsiz)
        {
            // Kayıpsızda ffmpeg kodlama modunu ve kaliteyi yok sayar, sabit QP 0 kullanır (nvenc.c set_lossless);
            // komut da bunu söylesin. -b:v 0: sabit QP'deki gibi (verilmezse ffmpeg'in 2 Mb/s'i HRD'ye yazılır).
            args.AddRange(["-rc", "constqp", "-qp", "0", "-b:v", "0"]);
        }
        else
        {
            switch (n.Mod)
            {
                case NvencModu.SabitKalite:
                    args.AddRange(["-rc", "vbr", "-cq", n.Cq.ToString(Inv), "-b:v", "0"]);
                    break;
                case NvencModu.SabitQp:
                    // -b:v 0: verilmezse ffmpeg'in varsayılanı (2 Mb/s, tampon 4000 kbit) dosyanın HRD başlığına yazılır,
                    // oysa sabit QP'de bit hızı sınırı yoktur (kullanıcının kartında denendi: 12,6 Mb/s'lik dosyada
                    // "2000 kb/s"). 0 ile kart kendi varsayılanını yazar; görüntü bit bit aynı kalır.
                    args.AddRange(["-rc", "constqp", "-qp", n.Qp.ToString(Inv), "-b:v", "0"]);
                    break;
                case NvencModu.DegiskenBitHizi:
                    args.AddRange(["-rc", "vbr", "-b:v", Kb(n.BitHizi)]);
                    break;
                default:
                    args.AddRange(["-rc", "cbr", "-b:v", Kb(n.BitHizi)]);
                    break;
            }
        }

        // En yüksek bit hızı yalnızca VBR ve sabit kalitede: CBR'de kart onu yok sayar (bit hızı sabittir), kayıpsızda
        // bit hızı sınırı yoktur.
        if (n.MaksBitHizi is { } mx && !n.Kayipsiz && n.Mod is NvencModu.DegiskenBitHizi or NvencModu.SabitKalite)
        {
            args.AddRange(["-maxrate", Kb(mx)]);
        }

        // Tampon yalnızca CBR ve VBR'de (sabit kalitede ffmpeg yok sayar, QP'de yoktur). CBR'de boşsa bit hızı
        // kadar (1 saniye): ffmpeg'in varsayılanı (2 katı) Main@4.1 / 4.2'nin tampon sınırını (62500 kbit) aşar ve
        // NVENC seviyeyi reddeder. VBR'de boşsa ffmpeg'e bırakılır (2 katı).
        if ((n.Mod == NvencModu.Cbr || (n.Mod == NvencModu.DegiskenBitHizi && n.Tampon is not null))
            && NvencTampon(n) is { } tb)
        {
            args.AddRange(["-bufsize", Kb(tb)]);
        }

        if (!n.Kayipsiz)
        {
            if (n.Mod == NvencModu.DegiskenBitHizi) NvencQpSinirlari(args, n.QpMin, n.QpMax);
            if (n.CbQpOfseti is { } cb) args.AddRange(["-qp_cb_offset", cb.ToString(Inv)]);
            if (n.CrQpOfseti is { } cr) args.AddRange(["-qp_cr_offset", cr.ToString(Inv)]);
        }

        args.AddRange(["-multipass", n.CokGecis]);
        if (n.IleriBakis is { } la)
        {
            args.AddRange(["-rc-lookahead", la.ToString(Inv)]);
            if (la > 0 && n.IleriBakisSeviyesi is { } derinlik)
                args.AddRange(["-lookahead_level", derinlik.ToString(Inv)]);
        }

        // Kayıpsızda uyarlamalı niceleme yoktur: kart açılmaz ("Adaptive quantization is not supported with lossless
        // encoding"; kullanıcının kartında denendi). QP her yerde 0 olduğundan AQ'nun değiştireceği bir şey de yoktur.
        var uzamsalAq = n.UzamsalAq && !n.Kayipsiz;
        if (n.SikiGop && !n.Kayipsiz && n.Mod is NvencModu.DegiskenBitHizi or NvencModu.Cbr)
            args.AddRange(["-strict_gop", "1"]);
        args.AddRange(["-spatial-aq", uzamsalAq ? "1" : "0"]);
        if (uzamsalAq)
        {
            args.AddRange(["-aq-strength", n.AqGucu.ToString(Inv)]);
        }

        args.AddRange(["-temporal-aq", n.ZamansalAq && !n.Kayipsiz ? "1" : "0"]);
        var bKare = NvencBKare(n, profil);
        if (bKare is { } bf)
        {
            args.AddRange(["-bf", bf.ToString(Inv)]);
            if (bf > 0)
            {
                args.AddRange(["-b_ref_mode", n.BRefModu]);
            }
        }

        // Uyarlamalı B-kare kapalı: B-kareler hep aynı dizilir. B-kare yoksa söylenecek bir şey yok; sayı boşsa (kartın
        // ön ayarı B-kare koyar) yine verilir.
        if (!n.UyarlamaliB && bKare is not 0)
        {
            args.AddRange(["-b_adapt", "0"]);
        }

        if (n.Ref is { } refs)
        {
            args.AddRange(["-refs", refs.ToString(Inv)]);
        }

        if (NvencDpb(n, seviye, profil, a, media) is { } dpb)
        {
            args.AddRange(["-dpb_size", dpb.ToString(Inv)]);
        }

        if (NvencAgirlikliTahmin(n, profil))
        {
            args.AddRange(["-weighted_pred", "1"]);
        }

        // Baseline'da CABAC yoktur (kaynak Baseline ise "kaynakla aynı" profil buna düşer); 4:4:4'te kart CAVLC kullanır.
        args.AddRange(["-coder", NvencEntropi(n, profil)]);

        if (AnahtarKareHesabi.NvidiaAraligi(k, fps, bKare) is { } g)
        {
            args.AddRange(["-g", g.ToString(Inv)]);
        }

        if (k.SahneDegisimi == 0)
        {
            args.AddRange(["-no-scenecut", "1"]);
        }

        if (k.IntraYenileme)
        {
            args.AddRange(["-intra-refresh", "1"]);
        }

        if (!string.IsNullOrWhiteSpace(n.EkParametreler))
        {
            args.AddRange(n.EkParametreler.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        }

        // Tek dilim yenileme de NVENC içinde intra yenilemeyi açar.
        bool intra = NvencYenilemeSecenegi(args, "intra-refresh");
        bool tekDilim = NvencYenilemeSecenegi(args, "single-slice-intra-refresh");
        if (intra || tekDilim)
        {
            for (int i = args.Count - 2; i >= 0; i--)
                if (NvencSecenekKapsami(args[i], "b_ref_mode") is not null)
                    args.RemoveRange(i, 2);
            args.AddRange(["-b_ref_mode", "disabled"]);
        }
    }

    // Boş kapsam tüm akışları, :v / :V ve :0 tek çıktı videosunu seçer.
    // FFmpeg ayrıca video seçeneklerinin kısa -vSEÇENEK biçimini kabul eder.
    private static string? NvencSecenekKapsami(string arg, string ad)
    {
        if (!arg.StartsWith('-')) return null;
        int ikiNokta = arg.IndexOf(':');
        string anahtar = ikiNokta < 0 ? arg : arg[..ikiNokta];
        if (anahtar != "-" + ad && anahtar != "-v" + ad) return null;
        return ikiNokta < 0 ? "" : arg[ikiNokta..];
    }

    private static bool NvencYenilemeSecenegi(List<string> args, string ad)
    {
        bool acik = false, kosulluAcik = false;
        for (int i = 0; i + 1 < args.Count; i++)
        {
            var kapsam = NvencSecenekKapsami(args[i], ad);
            if (kapsam is null) continue;
            var deger = args[i + 1];
            bool etkin = int.TryParse(deger, NumberStyles.Integer, Inv, out var sayi)
                ? sayi == 1
                : deger.ToLowerInvariant() is "true" or "y" or "yes" or "enable" or "enabled" or "on";
            if (kapsam is "" or ":" or ":v" or ":V" or ":0" or ":v:0" or ":V:0")
            {
                // Eşdeğer yazımları aynı sözlük anahtarına indir. Son seçimi hem FFmpeg hem denetim kullanır.
                args[i] = "-" + ad;
                acik = etkin;
            }
            else if (etkin && NvencVideoSecilebilir(kapsam))
            {
                // Etiket, kimlik veya iç içe akış seçici ancak muxer'da kesinleşir.
                // Videoya uygulanabilen bir yenilemede referans B-kare kullanma.
                kosulluAcik = true;
            }
        }
        return acik || kosulluAcik;
    }

    private static bool NvencVideoSecilebilir(string kapsam)
    {
        var parca = kapsam[1..].Split(':', 3);
        if (parca[0] is "a" or "s" or "d" or "t") return false;
        var indeks = parca[0] is "v" or "V" && parca.Length > 1 ? parca[1] : parca[0];
        return !int.TryParse(indeks, NumberStyles.None, Inv, out var n) || n == 0;
    }

    // --------------------------------------------------------------------------- Ses

    /// <summary>
    /// Sesin yüksekliğini değiştirmeden önceki filtreler: gecikme, seviye, kanal düzeni. LUFS eşitlemede ölçüm de
    /// bunlardan sonraki sese yapılır (kodlamada sabit kazanç aynı yerde durur). Çıktının kanal sayısına (mono / stereo)
    /// her zaman burada inilir (ölçümde, denemelerde ve kodlamada aynı yerde, aynı matrisle; <see cref="KanalDegisimi"/>):
    /// yükseklik çıktıdaki kanallarla ölçülür, sınırlayıcı çıktıdaki kanalları sınırlar. FDK AAC'de kanal "kaynakla aynı"
    /// ise ses burada FDK'nin kodlayabildiği düzene çevrilir (<see cref="FdkDuzenDonusumu"/>).
    /// </summary>
    private static List<string> OnSesFiltreleri(SesAyarlari s, int? kaynakKanal, string? kaynakDuzen = null, bool seviyesiz = false, bool harici = false)
    {
        var af = new List<string>();
        if (harici) af.Add("asetpts=PTS-STARTPTS");
        if (s.Gecikme > 0)
        {
            af.Add(string.Create(Inv, $"adelay={s.Gecikme}:all=1"));
        }
        else if (s.Gecikme < 0)
        {
            // atrim sınırı en yakın ses örneğine yuvarlar. Aynı tam zaman adımını çıkarmak,
            // ör. 11025 Hz ve 250 ms'de yarım kalan örneğin sonraki paketleri kaydırmasını önler.
            af.Add(string.Create(Inv, $"atrim=start={(-s.Gecikme / 1000.0):0.###},asetpts=PTS-round({(-s.Gecikme / 1000.0):0.###}/TB)"));
        }

        if (s.Seviye != 0 && !seviyesiz)
        {
            af.Add(string.Create(Inv, $"volume={s.Seviye:0.#}dB"));
        }

        if (s.Kanal == KanalModu.Stereo && kaynakKanal == 1)
        {
            // Mono ses iki kanala aynen (tam seviyede) yazılır: ffmpeg'in "-ac 2" açılışı her kanalı -3 dB kısar,
            // video stereo çalınınca kaynaktan sessiz kalırdı. Oynatıcılar da mono sesi iki hoparlöre aynen verir.
            af.Add("pan=stereo|c0=c0|c1=c0");
        }
        else if (s.Kanal == KanalModu.Mono && kaynakKanal != 1)
        {
            // Stereo → mono: ffmpeg'in "-ac 1" ile yaptığının aynısı (iki kanalın yarısı); başka kanal sayısında
            // ffmpeg'in kendi indirmesi (ölçekli: KanalDegisimi).
            af.Add(kaynakKanal == 2 ? "pan=mono|c0=0.5*c0+0.5*c1" : KanalDegisimi("mono"));
        }
        else if (s.Kanal == KanalModu.Stereo && kaynakKanal is > 2)
        {
            af.Add(KanalDegisimi("stereo"));
        }

        if (FdkDuzenDonusumu(s, kaynakKanal, kaynakDuzen) is { } duzen)
        {
            af.Add(KanalDegisimi(duzen));
        }

        return af;
    }

    /// <summary>
    /// Kanal düzeni değişimi (ör. 5.1 → stereo): FFmpeg'in kendi matrisi (orta ve arka kanallar -3 dB, LFE düşer),
    /// katsayıların toplamı 1'i aşmayacak biçimde ölçeklenir (rematrix_maxval=1): "-ac 2" ile 16 bit sese inilince
    /// olanın aynısı, kırpılmaz. Filtre olarak açıkça yazılır: "aformat" ile bırakılınca indirmeyi FFmpeg'in biçim
    /// görüşmesi belirliyordu, zincirin devamına göre tam sayı (ölçekli) ya da kayan noktalı (ölçeksiz) yapıyordu;
    /// 5.0 → stereo ölçümde ve kodlamada 7,6 dB farklı çıkabiliyordu (ölçüm doğruyken çıktı kısık kalıyordu).
    /// </summary>
    private static string KanalDegisimi(string duzen) => "aresample=ochl=" + duzen + ":rematrix_maxval=1";

    /// <summary>
    /// Titreşim (dither) yalnızca 16 bit çıktıda: FDK AAC (16 bit girer) ve 16 bit WAV. 24 / 32 bitte gereksizdir
    /// (en düşük bit -144 dB'nin altında); üstelik FFmpeg'in gürültü biçimlendiren titreşimi (Shibata) 24 / 32 bit
    /// çıktıda sesi bozuyor: -40 LUFS'luk ses yüksek bir gürültüyle -4 LUFS çıkıyor (8–48 kHz'te, ölçüldü).
    /// </summary>
    public static bool TitresimVar(SesAyarlari s) =>
        s.Titresim != Titresim.Yok && (s.Kodlayici == SesKodlayici.FdkAac || s.WavBit == WavBitDerinligi.Bit16);

    /// <summary>
    /// Çıktıdaki sesin örnekleme hızı: FDK AAC'de FDK'nin kodlayacağı hız (<see cref="FdkUyumu.Hesapla"/>: 12 hızdan
    /// biri; AAC-LD / ELD 22,05–48 kHz), WAV'da seçilen hız ya da kaynağınki. Bilinmiyorsa null.
    /// </summary>
    public static int? CiktiHizi(SesAyarlari s, SesSecimi ses) =>
        s.Kodlayici == SesKodlayici.FdkAac
            ? FdkKarari(s, ses)?.OrnekHizi
            : s.OrnekHizi ?? ses.OrnekHizi;

    /// <summary>
    /// FDK AAC'de kanal "kaynakla aynı" iken kaynağın düzeni FDK'de yoksa (ör. 5.1(side), quad, 2.1, 7.1.4) FDK'nin
    /// kodlayacağı düzen (<see cref="FdkUyumu.Duzen"/>; FFmpeg de aynısını seçerdi, program açıkça yazar ki kodlayıcının
    /// göreceği kanal sayısı önceden bilinsin); düzen zaten uygunsa ya da kanal sayısı bilinmiyorsa null.
    /// </summary>
    private static string? FdkDuzenDonusumu(SesAyarlari s, int? kaynakKanal, string? kaynakDuzen)
    {
        if (s.Kodlayici != SesKodlayici.FdkAac || s.Kanal != KanalModu.Kaynak || kaynakKanal is not > 0)
        {
            return null;
        }

        var hedef = FdkUyumu.Duzen(kaynakDuzen, kaynakKanal.Value);
        return string.Equals(hedef, kaynakDuzen?.Trim(), StringComparison.OrdinalIgnoreCase) ? null : hedef;
    }

    /// <summary>
    /// FDK AAC'nin kodlayacağı örnekleme hızı: seçilen hız (örnekleme "kaynakla aynı" ise kaynağınki); FDK'de olmayan hız
    /// (ör. 192 kHz) en yakınına çevrilir (<see cref="FdkUyumu.Hiz"/>). Bilinmiyorsa null.
    /// </summary>
    private static int? FdkHizi(SesAyarlari s, int? kaynakHz) =>
        (s.OrnekHizi ?? kaynakHz) is { } hz ? FdkUyumu.Hiz(hz) : null;

    /// <summary>
    /// FDK AAC'nin kodlayacağı profil ve bit hızı (<see cref="FdkUyumu.Hesapla"/>): HE-AAC v2 yalnızca stereo, HE-AAC 16
    /// kHz'in altında yok, AAC-LD / ELD 7.1'de yok; bit hızı FDK'nin bu hız ve kanal düzenindeki sınırına çekilir.
    /// Çıktının sesi FDK AAC değilse null. Satırdaki bilgi ve tahmini boyut da bunu kullanır.
    /// </summary>
    public static FdkUyumu.Karar? FdkKarari(SesAyarlari s, SesSecimi ses) =>
        s.Kodlayici != SesKodlayici.FdkAac || ses.Tur == SesSecimTuru.Yok
            ? null
            : FdkKarari(s, FdkHizi(s, ses.OrnekHizi), ses.Kanal, ses.Duzen);

    /// <summary>
    /// FDK AAC'de sesin çevrileceği hız (<paramref name="istenen"/>: seçilen hız ya da sınırlayıcının döneceği hız;
    /// null: kaynağınki): FDK'nin kodlayacağı hız (<see cref="FdkUyumu.Hesapla"/>). Hız seçilmemişse ve kaynağınkiyle
    /// aynıysa null (dönüşüm yok).
    /// </summary>
    private static int? FdkCiktiHizi(SesAyarlari s, int? istenen, int? kaynakHz, int? kaynakKanal, string? kaynakDuzen)
    {
        if ((istenen ?? kaynakHz) is not { } hz)
        {
            return null;
        }

        var son = FdkKarari(s, FdkUyumu.Hiz(hz), kaynakKanal, kaynakDuzen).OrnekHizi ?? FdkUyumu.Hiz(hz);
        return istenen is not null || son != kaynakHz ? son : null;
    }

    private static FdkUyumu.Karar FdkKarari(SesAyarlari s, int? hz, int? kaynakKanal, string? kaynakDuzen)
    {
        var duzen = s.Kanal switch
        {
            KanalModu.Mono => "mono",
            KanalModu.Stereo => "stereo",
            _ => kaynakKanal is > 0 ? FdkUyumu.Duzen(kaynakDuzen, kaynakKanal.Value) : null,
        };
        return FdkUyumu.Hesapla(s.Fdk, hz, duzen);
    }

    private static string Db(double d) => d.ToString("0.0#", Inv);

    /// <summary>Tepe sınırlayıcının öne bakma süresi (ms): FFmpeg alimiter'ın "attack" değeri (varsayılanı da 5).</summary>
    public const int SinirlayiciAtakMs = 5;

    /// <summary>
    /// Sınırlayıcının sesi geciktirdiği örnek sayısı (çalıştığı 192 kHz'te): öne bakma tamponu 192000 × 5 ms = 960 örnek,
    /// gecikme bunun bir eksiği (FFmpeg af_alimiter.c; tek darbeyle ölçüldü: 959). Zincirde bu kadar örnek baştan atılır,
    /// sona bu kadar sessizlik eklenir, zaman damgaları bu kadar geri alınır (<see cref="SesFiltreleri"/>).
    /// </summary>
    public const int SinirlayiciGecikmesi = (192000 * SinirlayiciAtakMs / 1000) - 1;

    /// <summary>soxr ve seçilen dönüşüm kalitesi: Yüksek soxr'un varsayılanı (20 bit), Çok yüksek 28, En yüksek 33 bit.</summary>
    private static string SoxrAyari(SesAyarlari s) => s.Kalite switch
    {
        DonusumKalitesi.Yuksek => "resampler=soxr",
        DonusumKalitesi.CokYuksek => "resampler=soxr:precision=28",
        _ => "resampler=soxr:precision=33",
    };

    /// <summary>
    /// LUFS eşitlemenin ölçüm geçişi: sesi yalnızca okur (görüntü yok); ölçer değerleri ffmpeg çıktısına yazar
    /// (okumak için <see cref="OlcumOku"/>). <paramref name="sureSaniye"/>: <see cref="SesSuresi"/>. Videonun kendi
    /// sesi bu süreyle sınırlanır; aynı adlı harici ses, kodlamadaki gibi tam bu süreye getirilir (uzunsa kesilir,
    /// kısaysa sonu sessizlikle doldurulur): ölçülen ses çıktıdakiyle aynı uzunluktadır. Seviye (elle kazanç) zincire
    /// girmez: ölçülen yüksekliğe ve tepeye eklenir (ölçer +10 LUFS'un üstünü saymaz, -70'in altını sessiz sayar;
    /// zincirdeki her şey kayan noktalı ve doğrusaldır).
    /// </summary>
    public static List<string> OlcumKomutu(SesAyarlari s, string input, SesSecimi ses, double sureSaniye)
    {
        var harici = ses.Tur == SesSecimTuru.HariciDosya;
        var args = new List<string> { "-hide_banner", "-nostdin", "-nostats", "-i", harici ? ses.Dosya! : input };
        args.AddRange(["-map", harici ? "0:a:0" : "0:a:" + ses.Iz.ToString(Inv), "-vn", "-sn", "-dn"]);
        if (sureSaniye > 0 && !harici)
        {
            args.AddRange(["-t", sureSaniye.ToString("0.###", Inv)]);
        }

        var af = OnSesFiltreleri(s, ses.Kanal, ses.Duzen, seviyesiz: true, harici: harici);
        if (CiktiHizi(s, ses) is { } hz && hz != ses.OrnekHizi)
        {
            // Ses çıktının hızında ölçülür: hız dönüşümü sesin en tizini keser (48 → 44,1 kHz'te beyaz gürültüde
            // 0,25 LU); ölçülen yükseklik çıktıdakiyle aynı olsun.
            af.Add(string.Create(Inv, $"aresample={hz}:{SoxrAyari(s)}"));
        }

        if (SesUzunlugu(s, ses, sureSaniye) is > 0 and var uzunluk)
        {
            af.Add(HariciUzunluk(uzunluk));
        }

        af.Add(Esitleme.OlcumFiltresi);
        args.AddRange(["-af", string.Join(',', af), "-f", "null", "-"]);
        return args;
    }

    /// <summary>
    /// Ölçülen (çıktıdaki) sesin kanal sayısı, en çok: mono / stereo seçiliyse o; kaynakla aynıysa kaynağınki (FDK AAC
    /// kodlayamadığı düzeni daha az kanala indirir). Ölçerin üst sınırı için (<see cref="Esitleme.OlcumKisilmasi"/>).
    /// </summary>
    public static int OlcumKanali(SesAyarlari s, SesSecimi ses) => s.Kanal switch
    {
        KanalModu.Mono => 1,
        KanalModu.Stereo => 2,
        _ => Math.Max(1, ses.Kanal ?? 2),
    };

    /// <summary>
    /// Ölçer komutunun (<see cref="Esitleme.OlcumFiltresi"/> ile biten süzgeç zinciri) ölçerden hemen önce sesi
    /// <paramref name="db"/> kadar kısan kopyası: ölçerin üst sınırını (<see cref="Esitleme.OlcerUstSiniri"/>) aşabilecek
    /// kadar yüksek ses için (yükseklik kısılan kadar eklenerek okunur).
    /// </summary>
    public static List<string> OlcumuKis(IReadOnlyList<string> komut, double db) =>
        komut.Select(x => x.Contains(Esitleme.OlcumFiltresi, StringComparison.Ordinal)
            ? x.Replace(Esitleme.OlcumFiltresi, string.Create(Inv, $"volume=-{db:0.##}dB,") + Esitleme.OlcumFiltresi, StringComparison.Ordinal)
            : x).ToList();

    /// <summary>
    /// Ölçerin ffmpeg çıktısından değerleri okur: tümleşik yükseklik son "lavfi.r128.I=" satırından (her 100 ms'de
    /// yazılır; sonuncusu bütün sesin değeri), gerçek tepe <see cref="TepeOku"/> ile, yükseklik aralığı en sondaki
    /// özetten ("Summary:"). Ses sessizse ya da 0,4 saniyeden kısaysa ölçer -70 LUFS yazar; o zaman ya da okunamazsa
    /// null: eşitleme yapılmaz (sessiz sesi yükseltmeye çalışmak hata verir).
    /// </summary>
    public static SesOlcum? OlcumOku(string gunluk)
    {
        var iler = System.Text.RegularExpressions.Regex.Matches(gunluk, @"lavfi\.r128\.I=(\S+)");
        var ozet = gunluk.LastIndexOf("Summary:", StringComparison.Ordinal);
        if (iler.Count == 0 || ozet < 0)
        {
            return null;
        }

        var aralik = System.Text.RegularExpressions.Regex.Match(gunluk[ozet..], @"LRA:\s+(\S+) LU");
        if (Sayi(iler[^1].Groups[1].Value) is not { } i || i <= Esitleme.MutlakKapi
            || TepeOku(gunluk) is not { } tepe || !double.IsFinite(tepe.Db)
            || !aralik.Success || Sayi(aralik.Groups[1].Value) is not { } lra)
        {
            return null;
        }

        return new SesOlcum(i, tepe.Db, lra) { TepeHassas = tepe.Hassas };
    }

    private static double? Sayi(string metin) =>
        double.TryParse(metin, NumberStyles.Float, Inv, out var d) && double.IsFinite(d) ? d : null;

    /// <summary>
    /// Ölçerin gerçek tepesi (dBTP): son "lavfi.r128.true_peak=" satırından (doğrusal, 0,001 hassasiyetle; bütün sesin
    /// en büyüğü; Hassas). Çerçeve bilgisi her 100 ms'de yazılır, sesin son ~100 ms'si ancak özette sayılır: özetteki
    /// (0,1 dB'ye yuvarlı) tepe daha yüksekse o alınır. Çerçeve bilgisi yoksa özetten. Sessiz seste eksi sonsuz;
    /// okunamazsa null.
    /// </summary>
    public static (double Db, bool Hassas)? TepeOku(string gunluk)
    {
        double? ozetTepe = null;
        var ozet = gunluk.LastIndexOf("Summary:", StringComparison.Ordinal);
        if (ozet >= 0 && System.Text.RegularExpressions.Regex.Match(gunluk[ozet..], @"True peak:\s+Peak:\s+(\S+) dBFS") is { Success: true } t)
        {
            ozetTepe = t.Groups[1].Value == "-inf" ? double.NegativeInfinity : Sayi(t.Groups[1].Value);
        }

        var satirlar = System.Text.RegularExpressions.Regex.Matches(gunluk, @"lavfi\.r128\.true_peak=(\S+)");
        if (satirlar.Count > 0 && Sayi(satirlar[^1].Groups[1].Value) is { } dogrusal && dogrusal >= 0)
        {
            var db = dogrusal > 0 ? 20 * Math.Log10(dogrusal) : double.NegativeInfinity;
            return ozetTepe is { } o && o > db + Esitleme.TepePayi + 1e-9 ? (o, false) : (db, true);
        }

        return ozetTepe is { } yalniz ? (yalniz, false) : null;
    }

    /// <summary>
    /// Sesin zincirinde sınırlayıcı var mı: ses elle yükseltiliyor (artı dB) ve kutu açık; LUFS eşitlemenin kazancı
    /// (telafi dahil) tepeyi sınırlayıcının tavanının (tavan - taşma payı) üstüne çıkarıyor (kutu kapalı olsa da); ya da
    /// tepe koruması sınırlayıcıyı zincire koydu (<paramref name="sinirla"/>: deneme, çıktının tepesinin tavanı aştığını
    /// gösterdi).
    /// </summary>
    public static bool SinirlayiciVar(SesAyarlari s, SesOlcum? olcum, double telafi = 0, double tasmaPayi = 0, bool sinirla = false) =>
        sinirla
        || (s.Sinirlayici && s.Seviye > 0)
        || (s.Esitleme && olcum is not null
            && Esitleme.SinirlanirMi(olcum, s.EsitlemeHedef, s.SinirlayiciTavan - tasmaPayi, telafi));

    /// <summary>
    /// Sesin filtre zinciri (kodlamada ve denemelerde aynı). LUFS eşitlemede bütün ses aynı miktarda (sabit kazanç:
    /// hedef - ölçülen + telafi) hedefe getirilir; sesin dengesi değişmez. Kazanç tepeyi tavanın üstüne çıkaracaksa
    /// sınırlayıcı (kutu kapalı olsa da) tepeleri tavanda tutar. Sınırlayıcı tavanın <paramref name="tasmaPayi"/> kadar
    /// altında çalışır (AAC kodlaması ve örnekleme hızı dönüşümü tepeyi biraz yükseltir; denemede ölçülen kadar);
    /// <paramref name="sinirla"/>: ses yükseltilmese de zincirde (tepe koruması). <paramref name="hedefHz"/>: çıktının
    /// örnekleme hızı (null: kaynakla aynı ve dönüşüm yok; FDK AAC'de her zaman FDK'nin kodlayabildiği hız).
    /// <paramref name="uzunluk"/>: ses bu süreye tam getirilir (<see cref="SesUzunlugu"/>, <see cref="HariciUzunluk"/>;
    /// 0: dokunulmaz). <paramref name="harici"/>: aynı adlı harici ses (süresi bilinmiyorsa yalnızca doldurulur, video
    /// bitince kesilir). <paramref name="olcumIcin"/>: zincir ölçülecek (kodlanmayacak; WAV denemesi): hız FDK'ye göre
    /// seçilmez.
    /// </summary>
    private static List<string> SesFiltreleri(
        SesAyarlari s, bool harici, int? kaynakKanal, SesOlcum? olcum, double telafi, int? kaynakHz, double uzunluk,
        out int? hedefHz, double tasmaPayi = 0, bool sinirla = false, bool olcumIcin = false, string? kaynakDuzen = null, bool sonluDeneme = false)
    {
        var esitleme = s.Esitleme && olcum is not null;
        var af = OnSesFiltreleri(s, kaynakKanal, kaynakDuzen, harici: harici);
        if (esitleme)
        {
            // Telafi de kazançtır: AAC'nin payı da tepeyi tavanın üstüne çıkarabilir (tepe tavana çok yakınsa).
            af.Add($"volume={Db(s.EsitlemeHedef - olcum!.Yukseklik + telafi)}dB");
        }

        // Sınırlayıcı 192 kHz'te (4 kat örneklemede) çalışır: örneklerin arasındaki gerçek tepeler de tavanda kalır.
        // Kaynağın hızında çalışsaydı yalnızca örnekleri sınırlardı; tiz ya da sıkıştırılmış seste gerçek tepe tavanı
        // birkaç dB aşabilir, 44,1 kHz kaynak 48 kHz'e çevrilirken tam ölçekte kırpılabilirdi.
        var sinirlayici = SinirlayiciVar(s, olcum, telafi, tasmaPayi, sinirla);
        if (sinirlayici)
        {
            af.Add("aresample=192000:" + SoxrAyari(s));

            // Tavan doğrusal değere çevrilir (-1 dB = 0,891); otomatik seviye kapalı (sesi kendisi yükseltmez).
            // Sınırlayıcı sesi öne bakma süresi kadar (5 ms; 192 kHz'te 959 örnek) geciktirir. Gecikme burada giderilir
            // (senkron kaymaz): sona 959 örnek sessizlik eklenir (sınırlayıcının içinde kalan son ses de çıksın), baştaki
            // 959 örnek atılır, zaman damgaları 959 örnek geri alınır. Sınırlayıcının kendi "latency" seçeneği aynı işi
            // yapar, ama sesin zaman damgasında tek örneklik bir düzensizlik bile olsa (CapCut'ın dışa aktardığı
            // dosyalarda var) telafiyi o andan sonra bırakır: 0.16.0'a kadar çıktının ses izinde 5 ms'lik boşluk kalıyor,
            // sonrası 5 ms geç etiketleniyordu. Ses örnekleri eskisiyle bit bit aynıdır; kaynağın zaman çizgisi
            // (düzensizlikleriyle birlikte) sınırlayıcısız yoldaki gibi aynen korunur.
            var tavan = Math.Pow(10, (s.SinirlayiciTavan - tasmaPayi) / 20);
            var gecikme = SinirlayiciGecikmesi.ToString(Inv);
            af.Add("apad=pad_len=" + gecikme);
            af.Add(string.Create(Inv, $"alimiter=limit={tavan:0.######}:attack={SinirlayiciAtakMs}:level=0"));
            af.Add("atrim=start_sample=" + gecikme);
            af.Add("asetpts=PTS-" + gecikme);
        }

        // 192 kHz'ten dönüş: örnekleme hızı "kaynakla aynı" ise kaynağın hızına. FDK AAC yalnızca 12 hızı kodlar: başka
        // hızdaki ses (ör. 192 kHz kaynak) burada, seçilen dönüşüm kalitesiyle en yakınına çevrilir (yoksa FFmpeg kendi
        // varsayılan dönüşümüyle çevirirdi; sınırlayıcıdan sonra "-ar 192000" ise FDK'yi hiç açmazdı).
        hedefHz = s.OrnekHizi ?? (sinirlayici ? kaynakHz ?? 48000 : null);
        if (s.Kodlayici == SesKodlayici.FdkAac && !olcumIcin)
        {
            hedefHz = FdkCiktiHizi(s, hedefHz, kaynakHz, kaynakKanal, kaynakDuzen);
        }

        var titresim = TitresimVar(s);
        var kaliteVar = s.Kalite != DonusumKalitesi.Yuksek || titresim;
        if (hedefHz is not null || kaliteVar)
        {
            var r = new List<string>();
            if (hedefHz is { } hz)
            {
                r.Add(hz.ToString(Inv));
            }

            r.Add(SoxrAyari(s));

            if (titresim)
            {
                r.Add("dither_method=" + s.Titresim switch
                {
                    Titresim.Ucgen => "triangular",
                    Titresim.UcgenYuksekGecis => "triangular_hp",
                    _ => "shibata",
                });
            }

            af.Add("aresample=" + string.Join(':', r));
        }

        if (uzunluk > 0 || (harici && !sonluDeneme))
        {
            // Harici ses videonun süresine tam getirilir: kısaysa sonu sessizlikle doldurulur, uzunsa kesilir; gecikmeli
            // video sesi dosyanın süresine (SesUzunlugu). En sonda (çıktının örnekleme hızında): çıktıdaki ses, ölçülen ve
            // telafi denemesinde kodlanan sesle örnek örnek aynı. Eskiden "-shortest" sesi video bitince son AAC karesinde
            // (en çok ~23 ms önce) kesiyordu; sesin sonu kısıksa ölçülen yükseklik 0,05 LU kadar kayıyordu.
            af.Add(HariciUzunluk(uzunluk));
        }

        return af;
    }

    /// <summary>
    /// Kayıpsız (WAV) çıktıda deneme: sesin kodlamadaki filtre zinciri (sabit kazanç, sınırlayıcı) uygulanıp yüksekliği
    /// ve gerçek tepesi ölçülür (yalnızca ses okunur). Sınırlayıcı tepeleri kıstıkça yükseklik hedefin altında kalır:
    /// eksik kadar telafi eklenip yeniden denenir; tepe tavanı aşarsa (örnekleme hızı dönüşümü) sınırlayıcı aşağı
    /// çekilir. <paramref name="olcum"/>: LUFS eşitlemenin ölçümü (yükseklik değiştirilmeyecekse null: kazanç yok).
    /// <paramref name="sureSaniye"/>: <see cref="SesSuresi"/> (harici ses kodlamadaki gibi tam bu süreye getirilir).
    /// </summary>
    public static List<string> DenemeOlcumKomutu(
        SesAyarlari s, string input, SesSecimi ses, double sureSaniye, SesOlcum? olcum, double telafi,
        double tasmaPayi = 0, bool sinirla = false)
    {
        var harici = ses.Tur == SesSecimTuru.HariciDosya;
        var args = new List<string> { "-hide_banner", "-nostdin", "-nostats", "-i", harici ? ses.Dosya! : input };
        args.AddRange(["-map", harici ? "0:a:0" : "0:a:" + ses.Iz.ToString(Inv), "-vn", "-sn", "-dn"]);
        if (sureSaniye > 0 && !harici)
        {
            args.AddRange(["-t", sureSaniye.ToString("0.###", Inv)]);
        }

        // Ses yalnızca süresi biliniyorsa kodlamadaki gibi kesilip doldurulur (süresiz doldurma bitmezdi).
        var uzunluk = SesUzunlugu(s, ses, sureSaniye);
        var af = SesFiltreleri(s, harici, ses.Kanal, olcum, telafi, ses.OrnekHizi, uzunluk, out _,
            tasmaPayi, sinirla, olcumIcin: true, kaynakDuzen: ses.Duzen, sonluDeneme: true);
        af.Add(Esitleme.OlcumFiltresi);
        args.AddRange(["-af", string.Join(',', af), "-f", "null", "-"]);
        return args;
    }

    /// <summary>
    /// AAC çıktıda deneme, 1. adım: ses kodlamadaki zincir (sabit kazanç + telafi, gerekirse sınırlayıcı) ve aynı
    /// kodlayıcı ayarlarıyla (FDK AAC) geçici dosyaya kodlanır (yalnızca ses). 2. adımda dosya
    /// <see cref="Esitleme.SonucOlcumKomutu"/> ile ölçülür. FDK AAC aynı sesten aynı sonucu verdiği için ölçülen
    /// yükseklik ve gerçek tepe, asıl kodlamadaki sesinkidir (çözülünce). <paramref name="olcum"/>: LUFS eşitlemenin
    /// ölçümü (yükseklik değiştirilmeyecekse null: kazanç yok). <paramref name="sureSaniye"/>: <see cref="SesSuresi"/>
    /// (harici ses kodlamadaki gibi tam bu süreye getirilir: deneme dosyasındaki ses çıktıdakiyle aynı uzunlukta).
    /// </summary>
    public static List<string> DenemeKodlamaKomutu(
        SesAyarlari s, string input, SesSecimi ses, double sureSaniye, SesOlcum? olcum, double telafi, string cikti,
        double tasmaPayi = 0, bool sinirla = false)
    {
        var harici = ses.Tur == SesSecimTuru.HariciDosya;
        var args = new List<string> { "-hide_banner", "-nostdin", "-nostats", "-y", "-i", harici ? ses.Dosya! : input };
        args.AddRange(["-map", harici ? "0:a:0" : "0:a:" + ses.Iz.ToString(Inv), "-vn", "-sn", "-dn"]);
        if (sureSaniye > 0 && !harici)
        {
            args.AddRange(["-t", sureSaniye.ToString("0.###", Inv)]);
        }

        // Ses yalnızca süresi biliniyorsa kodlamadaki gibi kesilip doldurulur (süresiz doldurma bitmezdi).
        Ses(args, s, harici, ses.Kanal, olcum, ses.OrnekHizi, telafi, SesUzunlugu(s, ses, sureSaniye), tasmaPayi, sinirla, ses.Duzen, sonluDeneme: true);
        args.AddRange(["-f", "mp4", cikti]);
        return args;
    }

    private static void Ses(
        List<string> args, SesAyarlari s, bool harici, int? kaynakKanal = null, SesOlcum? olcum = null,
        int? kaynakHz = null, double telafi = 0, double uzunluk = 0, double tasmaPayi = 0, bool sinirla = false,
        string? kaynakDuzen = null, bool sonluDeneme = false)
    {
        var af = SesFiltreleri(s, harici, kaynakKanal, olcum, telafi, kaynakHz, uzunluk, out var hedefHz, tasmaPayi, sinirla,
            kaynakDuzen: kaynakDuzen, sonluDeneme: sonluDeneme);
        if (af.Count > 0)
        {
            args.AddRange(["-af", string.Join(',', af)]);
        }

        if (s.Kodlayici == SesKodlayici.FdkAac)
        {
            var f = s.Fdk;
            // Profil ve bit hızı FDK'nin bu hız ve kanal düzeninde açabildiği (FdkUyumu): FDK'nin sınıra kendisi
            // çektiği bit hızı komutta da gerçek değeriyle yazılır; açmadığı birleşimde en yakın açılan profil.
            var karar = FdkKarari(s, hedefHz ?? (kaynakHz is { } khz ? FdkUyumu.Hiz(khz) : (int?)null), kaynakKanal, kaynakDuzen);
            args.AddRange(["-c:a", "libfdk_aac", "-profile:a", karar.Profil]);
            if (karar.Mod == FdkModu.Cbr)
            {
                args.AddRange(["-b:a", (karar.BitHizi ?? f.BitHizi).ToString(Inv) + "k"]);
            }
            else
            {
                // VBR kipi FdkUyumu'nun kararı (AAC-ELD'de SBR'siz en düşük kipe çıkabilir).
                args.AddRange(["-vbr", ((int)karar.Mod).ToString(Inv)]);
            }

            if (f.Kesim > 0)
            {
                // FFmpeg'in FDK AAC sınırı: (örnekleme hızı + 255) / 256 ile 20000 Hz arası (48 kHz'te en az 188).
                var hz = hedefHz ?? kaynakHz ?? 48000;
                args.AddRange(["-cutoff", Math.Clamp(f.Kesim, (hz + 255) >> 8, FdkAyarlari.EnCokKesim).ToString(Inv)]);
            }

            if (!f.Afterburner)
            {
                args.AddRange(["-afterburner", "0"]);
            }

            if (f.Sinyal != "default")
            {
                args.AddRange(["-signaling", f.Sinyal]);
            }

            void Opt(string name, int? value)
            {
                if (value is { } x)
                {
                    args.AddRange([name, x.ToString(Inv)]);
                }
            }

            Opt("-drc_profile", f.DrcProfili);
            Opt("-comp_profile", f.SikistirmaProfili);
            Opt("-drc_target_ref", f.DrcHedef);
            Opt("-comp_target_ref", f.SikistirmaHedef);
            Opt("-prog_ref", f.ProgramSeviyesi);
        }
        else
        {
            args.AddRange(["-c:a", s.WavBit switch
            {
                WavBitDerinligi.Bit16 => "pcm_s16le",
                WavBitDerinligi.Bit24 => "pcm_s24le",
                WavBitDerinligi.Bit32 => "pcm_s32le",
                _ => "pcm_f32le",
            }]);
        }

        if (hedefHz is { } ar)
        {
            args.AddRange(["-ar", ar.ToString(Inv)]);
        }

        if (s.Kanal != KanalModu.Kaynak)
        {
            args.AddRange(["-ac", s.Kanal == KanalModu.Mono ? "1" : "2"]);
        }

        args.AddRange(["-metadata:s:a:0", "language=eng"]);
        if (harici && uzunluk <= 0 && !sonluDeneme)
        {
            // Videonun süresi bilinmiyorsa: ses sessizlikle doldurulur (apad), video bitince kesilir.
            args.Add("-shortest");
        }
    }

    /// <summary>Kaynak renk matrisi: etiket varsa ffmpeg okur (auto), yoksa çözünürlüğe göre BT.709 / BT.601.</summary>
    /// <summary>
    /// Görüntünün matrisi BT.709'a çevriliyor mu: YUV kaynağın matrisi (etiketi ya da etiketsizse boyuta göre varsayılan)
    /// BT.709 değil (ör. BT.601, BT.2020). HDR kaynakta dönüşüm zinciri R'G'B' verir (matris orada çevrilir): hayır.
    /// </summary>
    public static bool MatrisCevriliyor(MediaInfo m)
    {
        if (m.IsHdr)
        {
            return false;
        }

        var matris = InputMatrix(m) == "auto" ? m.ColorSpace : InputMatrix(m);
        return matris is not (null or "" or "bt709" or "gbr" or "rgb");
    }

    internal static string? SdrRenkUyarisi(ProfilAyarlari a, MediaInfo? m)
    {
        if (m is null || m.IsHdr || a.Video.Kodlayici == VideoKodlayici.Kopyala) return null;
        var tanim = m.ColorSpace == "bt2020c" ? m.ColorSpace :
            m.ColorTransfer is "log100" or "log316" ? m.ColorTransfer : null;
        return tanim is null ? null : $"Kaynağın ‘{tanim}’ renk tanımı gömülü motorda BT.709'a dönüştürülemiyor. Özgün rengi korumak için uygun bir kapta Görüntüyü kopyala seçilebilir.";
    }

    public static string InputMatrix(MediaInfo m)
    {
        if (!m.ColorSpaceUnknown)
        {
            return "auto";
        }

        var w = m.DisplayWidth;
        var h = m.DisplayHeight;
        return Math.Min(w, h) >= 720 || Math.Max(w, h) >= 1280 ? "bt709" : "bt601";
    }

    private static int Even(double v)
    {
        var r = (int)Math.Round(v, MidpointRounding.AwayFromZero);
        return r % 2 == 0 ? r : r + 1;
    }
}
