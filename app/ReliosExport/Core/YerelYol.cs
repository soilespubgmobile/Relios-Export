using System.IO;
using System.Runtime.InteropServices;
using System.Security;

namespace ReliosExport.Core;

public static class YerelYol
{
    /// <summary>
    /// Yol yerel diskte mi (program çevrimdışı çalışır: ağ konumundaki dosya okunmaz, oraya yazılmaz). UNC yolu ve ağ
    /// sürücüsü reddedilir. 0.23.9: yerel görünen ama ağa giden yollar da: subst ile ağ konumuna bağlanan sürücü, sembolik
    /// bağlantı ya da bağlantı noktası (junction) üzerinden ağ paylaşımı. Hedefler yalnızca yerel bilgilerle çözülür
    /// (bağlantının kendi kaydı, DOS aygıt adı): ağa dokunulmaz. Çözülemeyen durumda 0.23.8'in sonucu (sürücünün türü)
    /// geçerlidir: yerel yol yanlışlıkla reddedilmez.
    /// </summary>
    public static bool Uygun(string? yol)
    {
        if (string.IsNullOrWhiteSpace(yol)) return false;
        if (yol.StartsWith(@"\\") || yol.StartsWith("//") || yol.Contains("://", StringComparison.Ordinal)) return false;
        if (!OperatingSystem.IsWindows()) return true;
        string tam;
        try
        {
            tam = Path.GetFullPath(yol);
            var kok = Path.GetPathRoot(tam);
            if (kok == null || new DriveInfo(kok).DriveType == DriveType.Network) return false;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        { return false; }

        try
        {
            return GercekYolYerel(tam, 0) ?? true;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException
                                       or SecurityException)
        { return true; }
    }

    public static void Denetle(string yol)
    {
        if (!Uygun(yol)) throw new InvalidOperationException("Çevrimdışı kullanım için yerel diskte bir dosya veya klasör seç.");
    }

    /// <summary>
    /// Yolun gerçek yeri yerel mi: subst sürücüsünün hedefi ve yoldaki (var olan) her bileşenin bağlantı hedefi izlenir.
    /// true yerel, false ağ, null karar verilemedi.
    /// </summary>
    private static bool? GercekYolYerel(string tam, int derinlik)
    {
        if (derinlik > 16) return null;
        if (tam.StartsWith(@"\??\", StringComparison.Ordinal)) tam = @"\\?\" + tam[4..];
        if (tam.StartsWith(@"\\", StringComparison.Ordinal))
        {
            // "\\sunucu\paylaşım" ya da "\\?\UNC\sunucu\paylaşım": ağ. "\\?\Volume{…}\": yerel birim. "\\?\C:\…": yerel yol.
            if (!tam.StartsWith(@"\\?\", StringComparison.Ordinal) && !tam.StartsWith(@"\\.\", StringComparison.Ordinal)) return false;
            var govde = tam[4..];
            if (govde.StartsWith(@"UNC\", StringComparison.OrdinalIgnoreCase)) return false;
            if (govde.StartsWith("Volume{", StringComparison.OrdinalIgnoreCase)) return true;
            tam = govde;
        }

        var kok = Path.GetPathRoot(tam);
        if (string.IsNullOrEmpty(kok) || kok.Length < 2 || kok[1] != ':') return null;
        if (new DriveInfo(kok).DriveType == DriveType.Network) return false;
        if (SubstHedefi(kok[..2]) is { } hedef)
        {
            return GercekYolYerel(Path.Join(hedef, tam[kok.Length..]), derinlik + 1);
        }

        var parca = kok;
        foreach (var ad in tam[kok.Length..].Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries))
        {
            parca = Path.Join(parca, ad);
            FileSystemInfo bilgi = new DirectoryInfo(parca);
            if (!bilgi.Exists)
            {
                bilgi = new FileInfo(parca);
                if (!bilgi.Exists) break; // gerisi henüz yok (ör. yazılacak çıktı)
            }

            if (bilgi.LinkTarget is { } baglanti)
            {
                if (baglanti.StartsWith(@"\??\", StringComparison.Ordinal)) baglanti = @"\\?\" + baglanti[4..];
                var mutlak = baglanti.StartsWith(@"\\", StringComparison.Ordinal)
                    ? baglanti
                    : Path.GetFullPath(baglanti, Path.GetDirectoryName(parca) ?? kok);
                return GercekYolYerel(Path.Join(mutlak, tam[parca.Length..]), derinlik + 1);
            }
        }

        return true;
    }

    /// <summary>subst ile bir klasöre bağlanan sürücünün hedefi ("\\?\C:\klasör", "\\?\UNC\sunucu\paylaşım"); değilse null.</summary>
    private static string? SubstHedefi(string surucu)
    {
        var tampon = new char[4096];
        var n = QueryDosDevice(surucu, tampon, (uint)tampon.Length);
        if (n == 0) return null;
        var son = Array.IndexOf(tampon, '\0');
        var ilk = new string(tampon, 0, son >= 0 ? son : (int)Math.Min(n, (uint)tampon.Length));
        return ilk.StartsWith(@"\??\", StringComparison.Ordinal) ? @"\\?\" + ilk[4..] : null;
    }

    [DllImport("kernel32.dll", EntryPoint = "QueryDosDeviceW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern uint QueryDosDevice(string aygit, [Out] char[] hedef, uint uzunluk);
}
