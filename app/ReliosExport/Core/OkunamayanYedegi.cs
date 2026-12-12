using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace ReliosExport.Core;

internal static class OkunamayanYedegi
{
    // Eski, tarihsiz yedekleri ve kullanıcının kendi kopyalarını döngüye katma.
    public static void Sakla(string yol, bool tasi)
    {
        var dizin = Path.GetDirectoryName(Path.GetFullPath(yol))!;
        var onEk = Path.GetFileNameWithoutExtension(yol) + ".okunamayan.";
        var tarih = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture);
        var hedef = Path.Combine(dizin, $"{onEk}{tarih}-{Guid.NewGuid():N}.json");
        if (tasi) File.Move(yol, hedef);
        else File.Copy(yol, hedef);

        try
        {
            var desen = "^" + Regex.Escape(onEk) + @"[0-9]{8}-[0-9]{6}-[0-9]{7}-[a-f0-9]{32}\.json\z";
            foreach (var eski in Directory.EnumerateFiles(dizin, onEk + "*.json")
                         .Where(f => f != hedef && Regex.IsMatch(Path.GetFileName(f), desen))
                         .OrderDescending(StringComparer.Ordinal).Skip(4))
            {
                if (!File.GetAttributes(eski).HasFlag(FileAttributes.ReparsePoint)) File.Delete(eski);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Yeni yedek alındı. Kilitli bir eski yedek sonraki sefer temizlenebilir.
        }
    }
}
