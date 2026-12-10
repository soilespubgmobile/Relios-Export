using System.IO;
using System.Text.Json;
using ReliosExport.Core.Ayarlar;

namespace ReliosExport.Core;

internal sealed record KuyrukDosyasi(string Yol, string? ElleSes);
internal sealed record KuyrukKaydi(int Surum, string ProfilKimligi, string ProfilAdi, ExportProfileId Temel,
    ProfilAyarlari Ayarlar, string CiktiKlasoru, List<KuyrukDosyasi> Dosyalar)
{
    internal static string VarsayilanYol => Path.Combine(AppPaths.VeriKlasoru, "yarim-liste.json");

    internal static KuyrukKaydi? Oku(string yol)
    {
        try
        {
            using var akis = File.OpenRead(yol);
            var k = JsonSerializer.Deserialize<KuyrukKaydi>(akis, AyarDosyasi.Secenekler);
            static bool Yerel(string? s) => !string.IsNullOrWhiteSpace(s) && Path.IsPathFullyQualified(s) && YerelYol.Uygun(s);
            if (k is not { Surum: 1, Dosyalar.Count: > 0, Ayarlar: not null } ||
                k.Ayarlar.Surum is < 1 or > ProfilAyarlari.GuncelSurum || !Enum.IsDefined(k.Temel) ||
                string.IsNullOrWhiteSpace(k.ProfilAdi) || k.ProfilAdi.Length > 40 || k.ProfilAdi.Any(char.IsControl) ||
                !(k.ProfilKimligi == k.Temel.ToString() || Guid.TryParseExact(k.ProfilKimligi, "N", out _)) ||
                !Yerel(k.CiktiKlasoru) || k.Dosyalar.Any(d => d == null || !Yerel(d.Yol) || (d.ElleSes != null && !Yerel(d.ElleSes))))
                throw new InvalidDataException("Yarım kalan liste geçerli bir yerel oturum içermiyor.");
            return k;
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    internal void Yaz(string yol)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(yol)!);
        string gecici = yol + ".tmp";
        try
        {
            using (var akis = new FileStream(gecici, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(akis, this, AyarDosyasi.Secenekler);
                akis.Flush(flushToDisk: true);
            }
            File.Move(gecici, yol, overwrite: true);
        }
        finally { if (File.Exists(gecici)) File.Delete(gecici); }
    }

    internal static void Sil(string yol)
    {
        try { File.Delete(yol); File.Delete(yol + ".tmp"); }
        catch (DirectoryNotFoundException) { }
    }
}
