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
    internal static FfmpegHatasi KaynakOkumaHatasi(string motor, int kod, string cikti)
    {
        var aciklama = HataAciklamasi.MotorMesaji(motor, kod, cikti, !string.IsNullOrWhiteSpace(cikti),
            $"HEVC için kaynak görüntü okunamadı (kod {kod}).");
        return new FfmpegHatasi(aciklama + Environment.NewLine + cikti, cikti, kod);
    }

    internal static bool HedefKayipsizCakisiyor(ProfilAyarlari a, MediaInfo? m) =>
        a.Video.HedefMb > 0 && (a.Video.Kodlayici switch
        {
            VideoKodlayici.X264 => ArgsBuilder.X264KayipsizMi(a, m),
            VideoKodlayici.Nvenc => a.Video.Nvenc.Kayipsiz,
            VideoKodlayici.X265 or VideoKodlayici.HevcNvenc => a.Video.EtkinHevc.Mod == HevcModu.Kayipsiz,
            _ => false
        });

    internal static string? HedefEkKalite(VideoAyarlari v)
    {
        if (v.HedefMb <= 0) return null;
        if (v.Kodlayici == VideoKodlayici.X264)
        {
            if (ArgsBuilder.X264EkHizKontrolu(v.X264) is { Ad: "qp" or "crf" } ek) return ek.Ad;
            foreach (var p in v.X264.EkParametreler.Split(':', StringSplitOptions.RemoveEmptyEntries))
            {
                var ad = p.Split('=', 2)[0].Trim().Replace('_', '-');
                if (ad is "vbv-maxrate" or "vbv-bufsize") return ad;
            }
        }
        if (v.Kodlayici == VideoKodlayici.Nvenc)
        {
            var kelimeler = v.Nvenc.EkParametreler.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i + 1 < kelimeler.Length; i++)
            {
                var sec = kelimeler[i].ToLowerInvariant().Split(':');
                if (sec.Length > 1 && sec[1] is not ("v" or "0")) continue;
                if (sec[0] is "-qp" or "-cq" or "-b" or "-maxrate" or "-bufsize" ||
                    sec[0] == "-rc" && kelimeler[i+1] is "constqp" or "0") return kelimeler[i];
            }
        }
        return null;
    }

    internal static string? HedefCakismaUyarisi(ProfilAyarlari a, MediaInfo? m)
    {
        if (a.Video.HedefMb == 0) return null;
        if (a.Video.Kodlayici == VideoKodlayici.Kopyala)
            return "Görüntü kopyalanırken hedef boyut uygulanamaz.";
        if (HedefEkKalite(a.Video) is { } ek)
            return $"Hedef boyut ile {(a.Video.Kodlayici == VideoKodlayici.Nvenc ? "NVENC" : "x264")} ek parametresi ‘{ek}’ birlikte kullanılamaz. Ek parametreyi veya boyut sınırını kaldır.";
        return HedefKayipsizCakisiyor(a, m) ? "Kayıpsız kodlama ile hedef boyut birlikte kullanılamaz." : null;
    }

    internal static void BitHizinaGec(VideoAyarlari v)
    {
        switch (v.Kodlayici)
        {
            case VideoKodlayici.X264: v.X264.Mod = X264Modu.IkiGecis; break;
            case VideoKodlayici.Nvenc:
                v.Nvenc.Ayar = "hq";
                v.Nvenc.Mod = NvencModu.DegiskenBitHizi;
                break;
            case VideoKodlayici.X265:
            case VideoKodlayici.HevcNvenc: v.EtkinHevc.Mod = HevcModu.BitHizi; break;
        }
    }

    /// <summary>Hedef boyutta görüntünün en düşük bit hızı (kb/s): altında kodlama başlatılmaz.</summary>
    internal const int EnAzButceKbps = 32;

    /// <summary>
    /// Hedef boyutta görüntünün bit hızı (kb/s, aşağı yuvarlanmış, sınırsız; atmaz): MB ondalıktır, kap başlıkları, ses
    /// paketleri ve kodlayıcı sapması için yer bırakılır. <paramref name="pay"/>: ilk çıktı hedefi aştıysa küçültme
    /// (<see cref="YenidenDenemePayi"/>).
    /// </summary>
    internal static double ButceKbps(ProfilAyarlari a, MediaInfo m, SesSecimi ses, double pay = 1)
    {
        var toplamKbit = (a.Video.HedefMb * 1000000d * 0.94 - 8192) * 8 / 1000;
        var sesKbit = BoyutTahmini.SesBitHizi(a.Ses, ses) * BoyutTahmini.SesSuresi(a, m, ses);
        return Math.Floor((toplamKbit - sesKbit) / BoyutTahmini.VideoSuresi(m) * pay);
    }

    /// <summary>İlk çıktı hedef boyutu aşınca ikinci kodlamanın küçültme payı (dışa aktarma ve doğrulama aynı hesabı kullanır).</summary>
    internal static double YenidenDenemePayi(ProfilAyarlari a, long bayt) => 0.85 * a.Video.HedefMb * 1000000 / bayt;

    /// <summary>
    /// İlk çıktı hedef boyutu aştığında daha düşük bit hızıyla yeniden kodlanabilir mi: ikinci kodlamanın görüntü bütçesi
    /// en az <see cref="EnAzButceKbps"/> olmalı (0.23.9; değilse ilk çıktı ".hedef-asildi" adıyla saklanır, günlük yazılır).
    /// </summary>
    internal static bool YenidenDenenebilir(ProfilAyarlari a, MediaInfo m, SesSecimi ses, long bayt) =>
        bayt > 0 && BoyutTahmini.VideoSuresi(m) > 0 && ButceKbps(a, m, ses, YenidenDenemePayi(a, bayt)) >= EnAzButceKbps;

    public static int? Butce(ProfilAyarlari a, MediaInfo m, SesSecimi ses, double pay = 1)
    {
        if (a.Video.HedefMb == 0) return null;
        if (HedefCakismaUyarisi(a, m) is { } uyari)
            throw new InvalidOperationException(uyari);
        var videoSuresi = BoyutTahmini.VideoSuresi(m);
        if (videoSuresi <= 0)
            throw new InvalidOperationException("Süre okunamadığı için boyut hedefi hesaplanamadı.");

        var deger = ButceKbps(a, m, ses, pay);
        if (deger < EnAzButceKbps) throw new InvalidOperationException("Ses ve kap bilgileri bu hedefe sığmıyor. MB değerini artır veya ses bit hızını düşür.");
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
            n.Mod = NvencModu.DegiskenBitHizi;
            n.BitHizi = kbps;
            n.MaksBitHizi = kbps;
            n.Tampon = kbps;
        }
        return kbps;
    }

    public static async Task HevcYaz(ProfilAyarlari a, MediaInfo m, string input, string output, int? kbps,
        string motor, IProgress<double>? progress, CancellationToken ct, string? gecisKlasoru)
    {
        bool ikiGecis = a.Video.Kodlayici == VideoKodlayici.X265 && a.Video.X265.Mod == HevcModu.IkiGecis;
        var secenekler = HevcSecenekleri.Olustur(a, ArgsBuilder.CiktiKareHizi(a, m), kbps, HevcSecenekleri.KaynakKareHizi(a, m));
        // İki geçişin küçük dosyaları kısa bir yolda, büyük görüntü ise çıktının yanında.
        var istatistik = ikiGecis ? Path.Combine(gecisKlasoru!, "x265.stats") : "";
        int toplam = ikiGecis ? 2 : 1;
        for (int gecis = 1; gecis <= toplam; gecis++)
        {
            List<string> args = ["-hide_banner", "-nostdin", "-y", "-f", "nut",
                // NUT ham karelerin renk uzayını taşımayabilir. Kareler zaten ana motorda BT.709'a çevrildi.
                "-colorspace", "bt709", "-color_range", "tv", "-color_primaries", "bt709", "-color_trc", "bt709",
                "-i", "pipe:0", "-map", "0:v:0",
                "-an", "-map_metadata", "-1", "-map_chapters", "-1", "-fps_mode", "passthrough", "-enc_time_base", "demux", .. secenekler];
            if (ikiGecis)
                args.AddRange(["-pass", gecis.ToString(CultureInfo.InvariantCulture), "-x265-stats", istatistik]);
            if (gecis < toplam)
                args.AddRange(["-movflags", "empty_moov+frag_keyframe", "-f", "mp4", "-progress", "pipe:1", "NUL"]);
            else
                args.AddRange(["-tag:v", "hvc1", "-progress", "pipe:1", output]);
            int biten = gecis - 1;
            var ilerleme = toplam == 1 || progress == null ? progress : new Progress<double>(p => progress.Report((biten + p) / toplam));
            await HevcGecisi(a, m, input, args, motor, ilerleme, ct);
        }
    }

    private static async Task HevcGecisi(ProfilAyarlari a, MediaInfo m, string input, List<string> args,
        string motor, IProgress<double>? progress, CancellationToken ct)
    {
        // Filtre ve kaynak çözücü onaylı motorda. NUT borusu kare zamanlarını ve 10 bit örnekleri taşır. Kare zamanları
        // H.264'teki kuralla (0.23.9, KareIzgarasi): kaynak kare hızında kaynağın zamanları ızgaraya oturmuyorsa korunur
        // (filtrenin zaman tabanı); oturuyorsa ızgara NUT'tan önce bir kez seçilir ("vfr": zaman tabanı 1/kare hızı; filtre
        // tabanı kalsaydı Matroska'nın milisaniyelik zamanları 16 / 17 ms olarak HEVC'ye geçerdi). Sabit kare hızında fps
        // süzgecinin çıktısı zaten ızgarada (filtrenin tabanı 1/kare hızı).
        var zaman = a.Video.KareHiziModu == KareHiziModu.Kaynak && !m.KaynakZamaniKorunur
            ? new[] { "-fps_mode", "vfr" }
            : new[] { "-fps_mode", "passthrough", "-enc_time_base", "filter" };
        string[] komut = ["-hide_banner", "-nostdin", "-loglevel", "error", "-i", input, "-map", "0:V:0", "-an",
            "-vf", string.Join(',', ArgsBuilder.VideoFiltreleri(a, m)), "-c:v", "rawvideo", "-threads:v", "1",
            .. zaman, "-f", "nut", "pipe:1"];
        // Tanı için (yalnızca deneme aracı yazar; uygulamada boş, davranışı değiştirmez): borunun ilk aşaması (süzgeç
        // zinciri: HDR dönüşümü, ölçekleme, kare zamanları) ve HEVC motorunun komutu. H.264'teki KODLAMA_KOMUTU satırının eşi.
        Exporter.DenemeIzi?.Invoke("KODLAMA_KOMUTU=" + ArgsBuilder.KomutMetni(komut));
        Exporter.DenemeIzi?.Invoke("HEVC_KOMUTU=" + ArgsBuilder.KomutMetni(args));
        await HevcBorusundaKodla(komut, args, motor, m.DurationSeconds, Exporter.ToplamKare(m, a), progress, ct);
    }

    internal static async Task HevcBorusundaKodla(IReadOnlyList<string> komut, IReadOnlyList<string> args, string motor,
        double sure, double kare, IProgress<double>? progress, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(Tools.Ffmpeg)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
        };
        foreach (var arg in komut) psi.ArgumentList.Add(arg);
        using var kaynak = new Process { StartInfo = psi };
        using var grup = MotorGrubu.Baslat(kaynak);
        var hata = kaynak.StandardError.ReadToEndAsync();
        // Boruya yazan kaynak -loglevel error ile başlatılır.
        FfmpegHatasi KaynakHatasi(string cikti) => KaynakOkumaHatasi(psi.FileName, kaynak.ExitCode, cikti);
        static bool KaynakKapandi(int? kod, string cikti) =>
            kod is int k && (HataAciklamasi.CokmeMi(k) || (k is -1 or 1 && string.IsNullOrWhiteSpace(cikti)));
        try
        {
            await FfmpegRunner.RunAsync(args, sure, progress, ct,
                toplamKare: kare, motor: motor, girdi: kaynak.StandardOutput.BaseStream);
            await kaynak.WaitForExitAsync(ct);
            if (kaynak.ExitCode != 0) throw KaynakHatasi(await hata);
        }
        catch (FfmpegHatasi ex) when (kaynak.HasExited && kaynak.ExitCode != 0 && !ct.IsCancellationRequested)
        {
            // Kaynak motoru kapandığında ikinci motor yalnızca boş boru görebilir.
            // Ters yönde, kodlayıcı kapanınca kaynağın kırık boru iletisi asıl hatayı gizlemesin.
            var cikti = await hata;
            if (KaynakKapandi(kaynak.ExitCode, cikti) && !KaynakKapandi(ex.CikisKodu, ex.Gunluk))
                throw KaynakHatasi(cikti);
            throw;
        }
        finally
        {
            if (!kaynak.HasExited) kaynak.Kill(entireProcessTree: true);
            await kaynak.WaitForExitAsync();
            await hata;
        }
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
        var tr = CultureInfo.GetCultureInfo("tr-TR");
        var sorun = new List<string>();
        if (m.VideoCodec != codec) sorun.Add($"görüntü {m.VideoCodec ?? "yok"}, beklenen {codec}");
        if ((m.Width, m.Height) != (w, h)) sorun.Add($"boyut {m.Width}×{m.Height}, beklenen {w}×{h}");
        if (m.HasAudio != sesVar || m.SesAkislari.Count != (sesVar ? 1 : 0))
            sorun.Add($"ses izi {m.SesAkislari.Count}, beklenen {(sesVar ? 1 : 0)}");
        if (sesVar && m.SesAkislari.FirstOrDefault() is { } audio &&
            (a.Ses.Kodlayici == SesKodlayici.FdkAac ? audio.Codec != "aac" : !audio.Codec.StartsWith("pcm_")))
            sorun.Add($"ses {audio.Codec}, beklenen {(a.Ses.Kodlayici == SesKodlayici.FdkAac ? "aac" : "pcm")}");
        if (a.Video.Hevc && m.PikselBicimi != (a.Video.Hevc10Bit ? "yuv420p10le" : "yuv420p"))
            sorun.Add($"HEVC piksel biçimi {m.PikselBicimi}, beklenen {(a.Video.Hevc10Bit ? "yuv420p10le" : "yuv420p")}");
        if (a.Video.Hevc && (m.ColorSpace != "bt709" || m.ColorPrimaries != "bt709" || m.ColorTransfer != "bt709" || m.ColorRange != "tv"))
            sorun.Add($"renk etiketleri {m.ColorSpace}/{m.ColorPrimaries}/{m.ColorTransfer}/{m.ColorRange}, beklenen SDR BT.709 (bt709/bt709/bt709/tv)");
        var fps = ArgsBuilder.CiktiKareHizi(a, kaynak);
        if (!kopya && a.Video.KareHiziModu == KareHiziModu.Sabit && Math.Abs(m.FrameRate - fps) > Math.Max(.02, fps * .002))
            sorun.Add(string.Create(tr, $"kare hızı {m.FrameRate:0.###}, beklenen {fps:0.###}"));
        if (m.DurationSeconds <= 0 || size <= 0) sorun.Add("boş çıktı");
        var izin = Math.Max(.35, 2 / Math.Max(1, fps));
        if (kaynak.VideoSuresi > 0 && m.VideoSuresi > 0 && Math.Abs(kaynak.VideoSuresi - m.VideoSuresi) > izin)
            sorun.Add(string.Create(tr, $"görüntü süresi {m.VideoSuresi:0.000} sn, beklenen {kaynak.VideoSuresi:0.000} sn (en çok ±{izin:0.00} sn)"));
        if (sorun.Count > 0) throw new InvalidDataException("Çıktı doğrulanamadı: " + string.Join("; ", sorun) + ".");
        return $"Doğrulandı · {m.VideoCodec} · {m.Width}×{m.Height} · {m.FrameRate:0.##} fps · {m.PikselBicimi} · {(m.HasAudio ? m.SesAkislari[0].Ozet : "sessiz")} · {size / 1e6:0.##} MB";
    }
}
