using System.IO;
using ReliosExport.Core.Ayarlar;

namespace ReliosExport.Core;

internal sealed class KayitKlasoruHatasi(string klasor, Exception neden)
    : IOException("Kayıt klasörüne yazılamıyor: " + klasor, neden);

public sealed class OnKontrol
{
    // Her başlatmada taze bir oturum açılır. Aynı kuyrukta aynı donanım bir kez denenir.
    private readonly HashSet<string> _denenen = [];

    internal static void KlasoruDene(string klasor)
    {
        try
        {
            YerelYol.Denetle(klasor);
            Directory.CreateDirectory(klasor);
            string yazma = Path.Combine(klasor, ".relios-" + Guid.NewGuid().ToString("N") + ".tmp");
            using var izin = new FileStream(yazma, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            izin.WriteByte(0);
            izin.Flush();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or NotSupportedException)
        { throw new KayitKlasoruHatasi(klasor, ex); }
    }

    internal async Task Calistir(string klasor, ProfilAyarlari a, MediaInfo m, SesSecimi ses,
        Action<string>? bilgi, Action<string>? not, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (ArgsBuilder.SdrRenkUyarisi(a, m) is { } uyari) throw new InvalidOperationException(uyari);
        KlasoruDene(klasor);

        if (ses.Dosya is { } yol && await MediaProbe.ProbeAudioAsync(Tools.Ffprobe, yol, ct) is null)
            throw new InvalidDataException("Harici dosyada okunabilir ses izi bulunamadı: " + yol);
        var deneme = a.Video.HedefMb > 0 ? a.Kopya() : a;
        var hedefKbps = VideoCiktisi.Butce(deneme, m, ses);
        long? bos = null;
        try
        {
            bos = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(klasor))!).AvailableFreeSpace;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }

        if (bos is { } alan)
        {
            // Kesin sığmayacak çıktı (boyutu ayardan kesin bilinen WAV ses bile boş alandan büyük) başlamadan durur: uzun
            // bir kodlama sonunda "disk dolu" ile boşa gitmesin. Tahmin (yaklaşık / en çok / hedef; x264 CBR dahil) boş
            // alandan büyükse yalnızca uyarı: çıktı tahminden küçük olabilir.
            var enAz = BoyutTahmini.EnAz(deneme, m, ses);
            if (enAz > alan)
            {
                throw new IOException(
                    $"Boş alan {BoyutTahmini.Yaz(alan)}, bu çıktı en az {BoyutTahmini.Yaz(enAz)} (WAV ses).",
                    unchecked((int)0x80070070));
            }

            // HEVC (0.24.0): görüntü önce çıktının yanındaki ara dosyaya kodlanır; son birleştirmede ara dosya ile çıktı
            // birlikte durur: gereken alan çıktı + görüntü (FfmpegRunner HevcAraKlasoru).
            if (BoyutTahmini.Hesapla(a, m, ses) is { } tahmin)
            {
                long ara = a.Video.Hevc ? BoyutTahmini.GoruntuBayti(a, m) ?? 0 : 0;
                if (alan < tahmin.Bayt + ara)
                {
                    string mesaj = $"Boş alan {BoyutTahmini.Yaz(alan)} · çıktı tahmini {tahmin.Metin}"
                                   + (ara > 0 ? $" · HEVC ara dosyasıyla {BoyutTahmini.Yaz(tahmin.Bayt + ara)} gerekir" : string.Empty);
                    bilgi?.Invoke(mesaj); not?.Invoke(mesaj);
                }
            }
            else if (alan < BoyutTahmini.DusukAlanEsigi(a, m, ses))
            {
                var mesaj = $"Boş alan {BoyutTahmini.Yaz(alan)}. Çıktı boyutu bilinmiyor. " +
                    (a.Video.Hevc ? "HEVC ara dosyası ve çıktı için " : "Çıktı için ") + "alan yetmeyebilir.";
                bilgi?.Invoke(mesaj);
                not?.Invoke("Uyarı: " + mesaj);
            }
        }

        var v = deneme.Video;
        if (v.Kodlayici == VideoKodlayici.Kopyala) return;
        double fps = ArgsBuilder.CiktiKareHizi(deneme, m);
        var (w, h) = ArgsBuilder.CiktiBoyutu(deneme, m);
        string kaynak = FormattableString.Invariant($"color=s={w}x{h}:r={fps:0.########}");
        var secenekler = v.Hevc ? HevcSecenekleri.Olustur(deneme, fps, hedefKbps, HevcSecenekleri.KaynakKareHizi(deneme, m)) : ArgsBuilder.H264OnKontrolSecenekleri(deneme, m);
        var anahtar = kaynak + " " + ArgsBuilder.KomutMetni(secenekler);
        if (_denenen.Contains(anahtar)) return;
        bilgi?.Invoke($"Ön kontrol · {v.KodlayiciOzeti} · {w}×{h}");
        if (!v.Hevc)
        {
            try
            {
                await FfmpegRunner.RunAsync(["-hide_banner", "-nostdin", "-f", "lavfi", "-i", kaynak,
                    "-frames:v", "1", .. secenekler, "-f", "null", "-"], 0, null, ct);
            }
            catch (FfmpegHatasi ex) when (v.Kodlayici == VideoKodlayici.X264 &&
                ArgsBuilder.X264Duzelt(ex.Gunluk, deneme.Kopya(), coktu: ex.Coktu) != null)
            {
                // Tam kodlama ayarı düzelttikten sonra ilgili geçişleri yeniden başlatır.
                not?.Invoke("x264 ön kontrolünde düzeltilebilir bir ayar bulundu. Kodlama sırasında yeniden denenecek.");
                return;
            }
        }
        else
        {
            string motor = Path.Combine(Tools.Folder, "hevc.exe");
            if (!File.Exists(motor)) throw new FileNotFoundException("HEVC motoru bulunamadı.", motor);
            // x265 4.3 iki referans gecikmesi kullanabilir. Üç ardışık PTS ile ilk DTS tanımlı olur.
            // Test kareleri gerçek kodlama gibi aynı borudan geçer; ham 4K kareler diske yazılmaz.
            string kare = v.Kodlayici == VideoKodlayici.X265 ? "3" : "1";
            string[] ham = ["-hide_banner", "-nostdin", "-loglevel", "error", "-f", "lavfi", "-i", kaynak,
                "-frames:v", kare, "-c:v", "rawvideo", "-threads:v", "1", "-pix_fmt", v.Hevc10Bit ? "yuv420p10le" : "yuv420p",
                "-f", "nut", "pipe:1"];
            string[] kodla = ["-hide_banner", "-nostdin", "-y", "-f", "nut", "-i", "pipe:0",
                "-fps_mode", "passthrough", "-enc_time_base", "demux", .. secenekler,
                "-movflags", "empty_moov+frag_keyframe", "-f", "mp4", "NUL"];
            await VideoCiktisi.HevcBorusundaKodla(ham, kodla, motor, 0, 0, null, ct);
        }
        _denenen.Add(anahtar);
    }
}
