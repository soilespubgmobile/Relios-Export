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
            if (akis.Length > 16 * 1024 * 1024) throw new InvalidDataException("Yarım kalan liste çok büyük.");
            // Katı okuma: eksik ya da boş (null) alan, bilinmeyen seçenek değeri liste geri yüklenmeden reddedilir
            // (0.23.8'e kadar eksik içerikli liste geri yüklenince program kapanıyordu).
            var k = JsonSerializer.Deserialize<KuyrukKaydi>(akis, AyarDosyasi.KatiSecenekler);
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

    /// <summary>
    /// Okunamayan listenin kopyası "yarim-liste.okunamayan.json" olarak saklanır (öncekinin yerine), liste kaldırılır:
    /// yeni liste kaydı beklemez. Taşınamazsa false (sonraki kayıt listenin yerine yazar).
    /// </summary>
    internal static bool OkunamayaniSakla(string yol)
    {
        try
        {
            File.Move(yol, Path.ChangeExtension(yol, ".okunamayan.json"), overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    internal static void Sil(string yol)
    {
        try { File.Delete(yol); File.Delete(yol + ".tmp"); }
        catch (DirectoryNotFoundException) { }
    }
}
