using System.IO;
using ReliosExport.Core.Ayarlar;

namespace ReliosExport.Core;

public sealed class OnKontrol
{
    // Her başlatmada taze bir oturum açılır. Aynı kuyrukta aynı donanım bir kez denenir.
    private readonly HashSet<string> _denenen = [];

    internal async Task Calistir(string klasor, ProfilAyarlari a, MediaInfo m, SesSecimi ses,
        Action<string>? bilgi, Action<string>? not, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Directory.CreateDirectory(klasor);
        string yazma = Path.Combine(klasor, ".relios-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using var izin = new FileStream(yazma, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            izin.WriteByte(0);
            izin.Flush();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { throw new IOException("Çıktı klasörüne yazılamıyor: " + klasor, ex); }

        if (ses.Dosya is { } yol && await MediaProbe.ProbeAudioAsync(Tools.Ffprobe, yol, ct) is null)
            throw new InvalidDataException("Harici dosyada okunabilir ses izi bulunamadı: " + yol);
        var hedefKbps = a.Video.HedefMb > 0 ? VideoCiktisi.Butce(a.Kopya(), m, ses) : null;
        if (BoyutTahmini.Hesapla(a, m, ses) is { } tahmin)
        {
            try
            {
                var disk = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(klasor))!);
                if (disk.AvailableFreeSpace < tahmin.Bayt)
                {
                    string mesaj = $"Boş alan {BoyutTahmini.Yaz(disk.AvailableFreeSpace)} · çıktı tahmini {tahmin.Metin}";
                    bilgi?.Invoke(mesaj); not?.Invoke(mesaj);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
        }

        var v = a.Video;
        if (v.Kodlayici == VideoKodlayici.Nvenc && !v.Nvenc.Kayipsiz &&
            (v.Nvenc.Mod == NvencModu.DegiskenBitHizi || hedefKbps.HasValue) && v.Nvenc.QpMin > v.Nvenc.QpMax)
            throw new InvalidOperationException("En küçük QP, en büyük QP'den büyük olamaz.");
        var secenekler = v.Hevc ? HevcSecenekleri.Olustur(a, ArgsBuilder.CiktiKareHizi(a, m), hedefKbps) : null;
        var anahtar = secenekler == null ? v.Kodlayici.ToString() : ArgsBuilder.KomutMetni(secenekler);
        if (v.Kodlayici == VideoKodlayici.Kopyala || _denenen.Contains(anahtar)) return;
        bilgi?.Invoke("Ön kontrol · " + v.KodlayiciOzeti);
        if (!v.Hevc)
        {
            await FfmpegRunner.RunAsync(["-hide_banner", "-nostdin", "-f", "lavfi", "-i", "color=s=256x256:r=25",
                "-frames:v", "1", "-c:v", v.Kodlayici == VideoKodlayici.Nvenc ? "h264_nvenc" : "libx264", "-f", "null", "-"], 0, null, ct);
        }
        else
        {
            string motor = Path.Combine(Tools.Folder, "hevc.exe");
            if (!File.Exists(motor)) throw new FileNotFoundException("HEVC motoru bulunamadı.", motor);
            string ornek = Path.Combine(Path.GetTempPath(), "relios-kontrol-" + Guid.NewGuid().ToString("N") + ".nut");
            try
            {
                await FfmpegRunner.RunAsync(["-hide_banner", "-nostdin", "-f", "lavfi", "-i", "color=s=256x256:r=25",
                    "-frames:v", "1", "-c:v", "rawvideo", "-pix_fmt", v.Hevc10Bit ? "yuv420p10le" : "yuv420p", "-f", "nut", ornek], 0, null, ct);
                await FfmpegRunner.RunAsync(["-hide_banner", "-nostdin", "-y", "-f", "nut", "-i", ornek, "-frames:v", "1",
                    .. secenekler!,
                    "-movflags", "empty_moov+frag_keyframe", "-f", "mp4", "NUL"], 0, null, ct, motor: motor);
            }
            finally { if (File.Exists(ornek)) File.Delete(ornek); }
        }
        _denenen.Add(anahtar);
    }
}
