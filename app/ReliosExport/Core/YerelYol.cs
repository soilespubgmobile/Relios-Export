using System.IO;

namespace ReliosExport.Core;

public static class YerelYol
{
    public static bool Uygun(string? yol)
    {
        if (string.IsNullOrWhiteSpace(yol)) return false;
        if (yol.StartsWith(@"\\") || yol.StartsWith("//") || yol.Contains("://", StringComparison.Ordinal)) return false;
        if (!OperatingSystem.IsWindows()) return true;
        try
        {
            var kok = Path.GetPathRoot(Path.GetFullPath(yol));
            return kok != null && new DriveInfo(kok).DriveType != DriveType.Network;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        { return false; }
    }

    public static void Denetle(string yol)
    {
        if (!Uygun(yol)) throw new InvalidOperationException("Çevrimdışı kullanım için yerel diskte bir dosya veya klasör seç.");
    }
}
