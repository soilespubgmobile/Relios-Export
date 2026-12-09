using System.Globalization;
using System.Diagnostics;
using System.IO;
using ReliosExport.Core.Ayarlar;

namespace ReliosExport.Core;

internal sealed class BoyutAsildi(long bayt) : IOException("Çıktı hedef boyutu aştı.")
{
    public long Bayt { get; } = bayt;
}

internal static class VideoCiktisi
{
    public static int? Butce(ProfilAyarlari a, MediaInfo m, SesSecimi ses, double pay = 1)
    {
        if (a.Video.HedefMb == 0) return null;
        if (a.Video.Kodlayici == VideoKodlayici.Kopyala)
            throw new InvalidOperationException("Hedef boyut için bir video kodlayıcısı seç veya hedefi 0 yap.");
        if (m.DurationSeconds <= 0)
            throw new InvalidOperationException("Süre okunamadığı için boyut hedefi hesaplanamadı.");

        // MB ondalıktır. Kap başlıkları, ses paketleri ve kodlayıcı sapması için yer bırak.
        var toplam = (a.Video.HedefMb * 1000000d * 0.94 - 8192) * 8 / (1000 * m.DurationSeconds);
        var deger = Math.Floor((toplam - BoyutTahmini.SesBitHizi(a.Ses, ses)) * pay);
        if (deger < 32) throw new InvalidOperationException("Ses ve kap bilgileri bu hedefe sığmıyor. MB değerini artır veya ses bit hızını düşür.");
        var kbps = (int)Math.Min(deger, 1000000);
        if (a.Video.Kodlayici == VideoKodlayici.X264)
        {
            a.Video.X264.Mod = X264Modu.IkiGecis;
            a.Video.X264.BitHizi = kbps;
            a.Video.X264.VbvMaks = kbps;
            a.Video.X264.VbvTampon = kbps;
        }
        else if (a.Video.Kodlayici == VideoKodlayici.Nvenc)
        {
            var n = a.Video.Nvenc;
            if (n.Kayipsiz) n.Ayar = "hq";
            n.Mod = NvencModu.DegiskenBitHizi;
            n.BitHizi = kbps;
            n.MaksBitHizi = kbps;
            n.Tampon = kbps;
        }
        return kbps;
    }

    public static async Task HevcYaz(ProfilAyarlari a, MediaInfo m, string input, string output, int? kbps,
        string motor, IProgress<double>? progress, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(Tools.Ffmpeg)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
        };
        // Filtre ve kaynak çözücü onaylı motorda. NUT borusu kare zamanlarını ve 10 bit örnekleri taşır.
        string[] komut = ["-hide_banner", "-nostdin", "-loglevel", "error", "-i", input, "-map", "0:v:0", "-an",
            "-vf", string.Join(',', ArgsBuilder.VideoFiltreleri(a, m)), "-c:v", "rawvideo", "-threads:v", "1",
            "-fps_mode", "passthrough", "-enc_time_base", "filter", "-f", "nut", "pipe:1"];
        foreach (var arg in komut) psi.ArgumentList.Add(arg);
        using var kaynak = Process.Start(psi) ?? throw new IOException("Kaynak video açılamadı.");
        var hata = kaynak.StandardError.ReadToEndAsync();
        try
        {
            await FfmpegRunner.RunAsync(Hevc(a, m, output, kbps), m.DurationSeconds, progress, ct,
                toplamKare: Exporter.ToplamKare(m, a), motor: motor, girdi: kaynak.StandardOutput.BaseStream);
            await kaynak.WaitForExitAsync(ct);
            if (kaynak.ExitCode != 0) throw new FfmpegHatasi("HEVC için kaynak görüntü okunamadı. " + await hata, await hata);
        }
        finally
        {
            if (!kaynak.HasExited) kaynak.Kill(entireProcessTree: true);
            await kaynak.WaitForExitAsync();
            await hata;
        }
    }

    private static List<string> Hevc(ProfilAyarlari a, MediaInfo m, string output, int? kbps)
    {
        var v = a.Video;
        bool gpu = v.Kodlayici == VideoKodlayici.HevcNvenc;
        string kalite = v.HevcKalite.ToString(CultureInfo.InvariantCulture);
        List<string> args = ["-hide_banner", "-nostdin", "-y", "-f", "nut", "-i", "pipe:0",
            "-map", "0:v:0", "-an", "-map_metadata", "-1", "-map_chapters", "-1", "-fps_mode", "passthrough", "-enc_time_base", "demux",
            "-c:v", gpu ? "hevc_nvenc" : "libx265", "-preset", gpu ? "p5" : "medium",
            "-profile:v", v.Hevc10Bit ? "main10" : "main", "-pix_fmt", v.Hevc10Bit ? (gpu ? "p010le" : "yuv420p10le") : "yuv420p"];
        if (kbps is { } k)
        {
            if (gpu) args.AddRange(["-rc", "vbr"]);
            args.AddRange(["-b:v", $"{k}k", "-maxrate", $"{k}k", "-bufsize", $"{k}k"]);
        }
        else if (gpu && v.HevcKalite == 0)
            args.AddRange(["-rc", "constqp", "-qp", "0"]);
        else if (gpu)
            args.AddRange(["-rc", "vbr", "-cq", kalite, "-b:v", "0"]);
        else
            args.AddRange(["-crf", kalite]);
        var (g, min) = AnahtarKareHesabi.Aralik(a.AnahtarKare, ArgsBuilder.CiktiKareHizi(a, m));
        if (g is > 0) args.AddRange(["-g", g.Value.ToString(CultureInfo.InvariantCulture)]);
        if (!gpu && min is > 0) args.AddRange(["-keyint_min", min.Value.ToString(CultureInfo.InvariantCulture)]);
        args.AddRange(["-colorspace", "bt709", "-color_range", "tv", "-color_primaries", "bt709", "-color_trc", "bt709",
            "-tag:v", "hvc1", "-progress", "pipe:1", output]);
        return args;
    }

    public static async Task<string> Dogrula(string file, ProfilAyarlari a, MediaInfo kaynak, SesSecimi ses, CancellationToken ct)
    {
        var size = new FileInfo(file).Length;
        if (a.Video.HedefMb > 0 && size > a.Video.HedefMb * 1000000L) throw new BoyutAsildi(size);
        var m = await MediaProbe.ProbeAsync(Tools.Ffprobe, file, ct);
        bool kopya = a.Video.Kodlayici == VideoKodlayici.Kopyala;
        string? codec = kopya ? kaynak.VideoCodec : a.Video.Hevc ? "hevc" : "h264";
        var (w, h) = kopya ? (kaynak.Width, kaynak.Height) : ArgsBuilder.CiktiBoyutu(a, kaynak);
        bool sesVar = ses.Tur != SesSecimTuru.Yok;
        var sorun = new List<string>();
        if (m.VideoCodec != codec) sorun.Add($"video {m.VideoCodec}, beklenen {codec}");
        if ((m.Width, m.Height) != (w, h)) sorun.Add($"boyut {m.Width}×{m.Height}, beklenen {w}×{h}");
        if (m.HasAudio != sesVar || m.SesAkislari.Count != (sesVar ? 1 : 0)) sorun.Add("ses izi sayısı");
        if (sesVar && m.SesAkislari.FirstOrDefault() is { } audio &&
            (a.Ses.Kodlayici == SesKodlayici.FdkAac ? audio.Codec != "aac" : !audio.Codec.StartsWith("pcm_"))) sorun.Add("ses biçimi");
        if (a.Video.Hevc && m.PikselBicimi != (a.Video.Hevc10Bit ? "yuv420p10le" : "yuv420p")) sorun.Add("HEVC bit derinliği");
        if (a.Video.Hevc && (m.ColorSpace != "bt709" || m.ColorPrimaries != "bt709" || m.ColorTransfer != "bt709" || m.ColorRange != "tv"))
            sorun.Add("SDR BT.709 renk etiketleri");
        var fps = ArgsBuilder.CiktiKareHizi(a, kaynak);
        if (!kopya && a.Video.KareHiziModu == KareHiziModu.Sabit && Math.Abs(m.FrameRate - fps) > Math.Max(.02, fps * .002)) sorun.Add("kare hızı");
        if (m.DurationSeconds <= 0 || size <= 0) sorun.Add("boş çıktı");
        if (kaynak.VideoSuresi > 0 && m.VideoSuresi > 0 && Math.Abs(kaynak.VideoSuresi - m.VideoSuresi) > Math.Max(.35, 2 / Math.Max(1, fps))) sorun.Add("video süresi");
        if (sorun.Count > 0) throw new InvalidDataException("Çıktı doğrulanamadı: " + string.Join(", ", sorun));
        return $"Doğrulandı · {m.VideoCodec} · {m.Width}×{m.Height} · {m.FrameRate:0.##} fps · {m.PikselBicimi} · {(m.HasAudio ? m.SesAkislari[0].Ozet : "sessiz")} · {size / 1e6:0.##} MB";
    }
}
