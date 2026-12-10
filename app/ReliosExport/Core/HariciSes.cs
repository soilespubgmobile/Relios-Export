using System.IO;

namespace ReliosExport.Core;

/// <summary>
/// Videonun yanındaki aynı adlı ses dosyası:
/// "edit1.mp4" için aynı klasörde "edit1.wav" (ya da başka bir ses biçimi).
/// </summary>
public static class HariciSes
{
    /// <summary>Aranan uzantılar, öncelik sırasıyla (WAV önce).</summary>
    public static readonly string[] Uzantilar =
        [".wav", ".w64", ".flac", ".aif", ".aiff", ".m4a", ".aac", ".mp3", ".opus", ".ogg", ".ac3", ".eac3", ".mka"];

    public static string? Bul(string videoYolu) => AdaylariBul(videoYolu).FirstOrDefault();

    internal static IEnumerable<string> AdaylariBul(string videoYolu)
    {
        var klasor = Path.GetDirectoryName(videoYolu);
        var ad = Path.GetFileNameWithoutExtension(videoYolu);
        if (string.IsNullOrEmpty(klasor) || string.IsNullOrEmpty(ad)) yield break;
        foreach (var uzanti in Uzantilar)
        {
            var yol = Path.Combine(klasor, ad + uzanti);
            if (!string.Equals(yol, videoYolu, StringComparison.OrdinalIgnoreCase) && File.Exists(yol))
                yield return yol;
        }
    }

    /// <summary>Dosya bir ses dosyası mı (listeye video olarak eklenmesin).</summary>
    public static bool SesDosyasiMi(string yol) =>
        Array.Exists(Uzantilar, u => string.Equals(Path.GetExtension(yol), u, StringComparison.OrdinalIgnoreCase));
}
