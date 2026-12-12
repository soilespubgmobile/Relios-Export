using System.ComponentModel;
using System.IO;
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
            if (klasor != null && !await Exporter.AraKlasoruSil(klasor))
                uyar("Ara klasör temizlenemedi. " + klasor);
    }

    internal static bool BilinenDosya(string ad) => ad is
        "hevc.mp4" or "x265.stats" or "x265.stats.temp" or "x265.stats.cutree" or "x265.stats.cutree.temp"
        or "gecis-0.log" or "gecis-0.log.temp" or "gecis-0.log.mbtree" or "gecis-0.log.mbtree.temp";
}
