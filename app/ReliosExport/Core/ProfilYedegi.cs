using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using ReliosExport.Core.Ayarlar;

namespace ReliosExport.Core;

internal sealed record ProfilYedegi(int Surum, string Ad, ExportProfileId Temel, ProfilAyarlari Ayarlar,
    KendiVarsayilan Fabrika, KendiVarsayilan? Varsayilan)
{
    internal const string Uzanti = ".reliosprofil";
    private static readonly JsonSerializerOptions Secenekler = YedekSecenekleri();

    private static JsonSerializerOptions YedekSecenekleri()
    {
        var tipler = new DefaultJsonTypeInfoResolver();
        tipler.Modifiers.Add(tip =>
        {
            foreach (var alan in tip.Properties)
                if (tip.Type == typeof(KendiVarsayilan) ||
                    (tip.Type == typeof(ProfilAyarlari) && alan.Name is "Surum" or "Video" or "Ses" or "AnahtarKare"))
                    alan.IsRequired = true;
        });
        var secenekler = new JsonSerializerOptions(AyarDosyasi.Secenekler)
        {
            RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true,
            AllowDuplicateProperties = false, TypeInfoResolver = tipler
        };
        secenekler.Converters.Clear();
        secenekler.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
        return secenekler;
    }

    internal static ProfilYedegi Oku(string yol)
    {
        YerelYol.Denetle(yol);
        using var dosya = File.OpenRead(yol);
        if (dosya.Length > 1024 * 1024) throw new InvalidDataException("Profil dosyası çok büyük.");
        ProfilYedegi? p;
        try { p = JsonSerializer.Deserialize<ProfilYedegi>(dosya, Secenekler); }
        catch (JsonException) { throw new InvalidDataException("Dosya geçerli bir Relios Export profili içermiyor."); }
        if (p == null || string.IsNullOrWhiteSpace(p.Ad) || p.Ad.Length > 40 || p.Ad.Any(char.IsControl))
            throw new InvalidDataException("Profil adı okunamadı.");
        if (p.Surum != 1 || !Desteklenir(p.Ayarlar) || !Desteklenir(p.Fabrika.Ayarlar) ||
            (p.Varsayilan != null && !Desteklenir(p.Varsayilan.Ayarlar)))
            throw new InvalidDataException("Bu profil dosyasının sürümü desteklenmiyor.");
        return p;
    }

    private static bool Desteklenir(ProfilAyarlari a) => a.Surum is >= 1 and <= ProfilAyarlari.GuncelSurum;

    internal void Yaz(string yol)
    {
        YerelYol.Denetle(yol);
        if (!Path.GetExtension(yol).Equals(Uzanti, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Dosya uzantısı .reliosprofil olmalı.");
        var gecici = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(yol))!, Path.GetRandomFileName());
        var dosya = new FileStream(gecici, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (dosya)
            {
                JsonSerializer.Serialize(dosya, this, Secenekler);
                dosya.Flush(true);
            }
            File.Move(gecici, yol, true);
        }
        finally { File.Delete(gecici); }
    }
}
