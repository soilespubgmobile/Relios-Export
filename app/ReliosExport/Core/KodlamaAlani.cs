using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using ReliosExport.Core.Ayarlar;

namespace ReliosExport.Core;

/// <summary>Bir kodlama denemesinin oluşturduğu dosyalar. Önceki bir işe ait dizin devralınmaz.</summary>
internal sealed class KodlamaAlani(string yarim, Action<string> uyar) : IAsyncDisposable
{
    public string? HazirVideo { get; private set; }
    public string? GecisKlasoru { get; private set; }
    private string? _videoKlasoru;
    internal static string GeciciKok => Path.Combine(Path.GetTempPath(), "Relios Export");

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern bool CreateDirectoryW(string ad, nint guvenlik);

    private static string YeniKlasor(string yol)
    {
        if (OperatingSystem.IsWindows())
        {
            var tam = Path.GetFullPath(yol);
            if (!CreateDirectoryW(tam.StartsWith(@"\\?\", StringComparison.Ordinal) ? tam : @"\\?\" + tam, 0))
                throw new IOException(new Win32Exception().Message);
        }
        else
        {
            if (Path.Exists(yol)) throw new IOException("Aynı adlı bir dosya veya klasör var.");
            Directory.CreateDirectory(yol);
        }
        return yol;
    }

    public void Hazirla(ProfilAyarlari a, string uzanti)
    {
        string yol = Exporter.HevcAraKlasoru(yarim, uzanti);
        try
        {
            if (a.Video.Hevc)
            {
                _videoKlasoru = YeniKlasor(yol);
                HazirVideo = Path.Combine(yol, "hevc.mp4");
            }
            bool x265 = a.Video.Kodlayici == VideoKodlayici.X265 && a.Video.X265.Mod == HevcModu.IkiGecis;
            bool x264 = a.Video.Kodlayici == VideoKodlayici.X264 &&
                (a.Video.HedefMb > 0 || a.Video.X264.Mod is X264Modu.IkiGecis or X264Modu.UcGecis);
            if (x265 || x264)
            {
                yol = Path.Combine(GeciciKok, Path.GetFileName(yarim)[..^uzanti.Length] + "-stats");
                if (x265 && Path.Combine(yol, "x265.stats.cutree.temp").Length >= 260)
                    throw new IOException("Geçici klasörün yolu iki geçiş için çok uzun.");
                Directory.CreateDirectory(GeciciKok);
                GecisKlasoru = YeniKlasor(yol);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            var mesaj = $"Kodlama için ara klasör oluşturulamadı. Yazma iznini ve yolu denetleyin. {yol}";
            throw new FfmpegHatasi(mesaj, mesaj + Environment.NewLine + ex.Message);
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var klasor in new[] { _videoKlasoru, GecisKlasoru })
            if (klasor != null && !await Exporter.AraKlasoruSil(klasor, istatistik: klasor == GecisKlasoru))
                uyar("Ara klasör temizlenemedi. " + klasor);
    }

    // Önceki sürümlerin PID içermeyen veya yalnızca PID içeren adları sahiplik kanıtlamaz.
    internal static async Task KalintilariTemizle(string? klasor, bool istatistik = false)
    {
        if (string.IsNullOrWhiteSpace(klasor) || !Path.IsPathFullyQualified(klasor) || !YerelYol.Uygun(klasor)) return;
        try
        {
            if (!Directory.Exists(klasor) || File.GetAttributes(klasor).HasFlag(FileAttributes.ReparsePoint)) return;
            foreach (var yol in Directory.EnumerateFileSystemEntries(klasor, "relios-*"))
            {
                var es = Regex.Match(Path.GetFileName(yol),
                    @"^relios-([1-9a-f][0-9a-f]{0,7})-[0-9a-f]{12}4[0-9a-f]{3}[89ab][0-9a-f]{15}\.part(-hevc|-stats|\.mov|\.mp4)\z");
                if (!es.Success || (es.Groups[2].Value == "-stats") != istatistik ||
                    !int.TryParse(es.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var pid)
                    || pid <= 0 || !SahibiKapandi(pid)) continue;
                try
                {
                    var tur = File.GetAttributes(yol);
                    if (tur.HasFlag(FileAttributes.ReparsePoint)) continue;
                    if (es.Groups[2].Value.StartsWith('-'))
                    {
                        if (tur.HasFlag(FileAttributes.Directory))
                            await Exporter.AraKlasoruSil(yol, 1, istatistik);
                    }
                    else if (!tur.HasFlag(FileAttributes.Directory)) File.Delete(yol);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // Çıkarılabilir disk ya da kapalı klasör açılışı engellemez.
        }
    }

    private static bool SahibiKapandi(int pid)
    {
        try
        {
            using var islem = Process.GetProcessById(pid);
            return false; // İşlem numarası yeniden kullanılmış da olabilir.
        }
        catch (ArgumentException) { return true; }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or NotSupportedException) { return false; }
    }

    internal static bool BilinenDosya(string ad) => ad is
        "hevc.mp4" or "x265.stats" or "x265.stats.temp" or "x265.stats.cutree" or "x265.stats.cutree.temp"
        or "gecis-0.log" or "gecis-0.log.temp" or "gecis-0.log.mbtree" or "gecis-0.log.mbtree.temp";
}
