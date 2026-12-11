using System.Text.Json;
using ReliosExport.Core;
using ReliosExport.Core.Ayarlar;

/// <summary>
/// 0.24.0 teslim klasörünün temiz ayar dosyası (kullanıcı, 11 Aralık: "yaptığım testleri umursama", "programı ilk
/// yüklediğimde bunlar gelmesin", dört ön ayar): etkin TikTok profili 0.23.9'un fabrika ayarı (Referans0239/TikTok.json,
/// ayar sürümü 14: ilk açılışta sürüm 15 geçişi onu yeni fabrika ayarına çevirir; gerçek geçiş böylece sınanır), YouTube ve
/// Instagram kayıtsız (fabrika ayarından başlar), kayıtlı fabrika ayarı / kendi varsayılan / kişisel profil / yarım liste
/// işareti yok; ön ayarlar: "TikTok fabrika", "TikTok x264 (önceki)", "YouTube fabrika", "Instagram fabrika". Dosya
/// programın kendi sınıflarıyla (AppSettings, KayitliOnAyar, AyarDosyasi.Secenekler) yazılır, programın okuyucusuyla yeniden
/// okunup denetlenir. Kullanım: ReliosExport.Smoke.exe --teslim-ayarlari &lt;ayarlar.json&gt; [kayıt yeri]
/// </summary>
internal static class TeslimAyarlari
{
    private const string VarsayilanKayitYeri = @"C:\Users\relio\Downloads";

    internal static readonly (string Ad, ExportProfileId Profil)[] OnAyarAdlari =
    [
        ("TikTok fabrika", ExportProfileId.TikTok),
        ("TikTok x264 (önceki)", ExportProfileId.TikTok),
        ("YouTube fabrika", ExportProfileId.YouTube),
        ("Instagram fabrika", ExportProfileId.Instagram),
    ];

    internal static int Yaz(string yol, string? kayitYeri)
    {
        kayitYeri ??= VarsayilanKayitYeri;
        var tikTok0239 = AyarDosyasi.Oku(Referans("TikTok"))
                         ?? throw new InvalidOperationException("Referans0239/TikTok.json okunamadı.");
        var a = new AppSettings { OutputFolder = kayitYeri, Platform = Profiles.TikTok.Kimlik };
        a.Profiller[ExportProfileId.TikTok] = tikTok0239.Kopya();
        foreach (var (ad, profil) in OnAyarAdlari)
        {
            a.OnAyarlar.Add(new KayitliOnAyar { Ad = ad, Profil = profil, Ayarlar = Beklenen(ad, tikTok0239) });
        }

        // Programın yazdığı gibi: UTF-8, BOM yok (AppSettings.KaydetmeyiDene: JsonSerializer.Serialize(akis, this, Secenekler)).
        File.WriteAllBytes(yol, JsonSerializer.SerializeToUtf8Bytes(a, AyarDosyasi.Secenekler));
        Console.WriteLine("Teslim ayar dosyası yazıldı: " + yol);
        return Denetle(yol, kayitYeri, tikTok0239) ? 0 : 1;
    }

    /// <summary>Ön ayarın dosyaya yazılan hâli.</summary>
    private static ProfilAyarlari Beklenen(string ad, ProfilAyarlari tikTok0239) => ad switch
    {
        "TikTok fabrika" => Varsayilanlar.TikTok(),
        "TikTok x264 (önceki)" => tikTok0239.Kopya(),
        "YouTube fabrika" => Varsayilanlar.YouTube(),
        "Instagram fabrika" => Varsayilanlar.Instagram(),
        _ => throw new ArgumentOutOfRangeException(nameof(ad), ad, null),
    };

    /// <summary>Ön ayar programda yüklenince profilin olması gereken ayarı (ön ayara ayar geçişi uygulanmaz).</summary>
    private static ProfilAyarlari Yuklenince(string ad) => ad switch
    {
        "TikTok fabrika" => Varsayilanlar.TikTok(),
        "TikTok x264 (önceki)" => Varsayilanlar.TikTok0230(),
        "YouTube fabrika" => Varsayilanlar.YouTube(),
        "Instagram fabrika" => Varsayilanlar.Instagram(),
        _ => throw new ArgumentOutOfRangeException(nameof(ad), ad, null),
    };

    private static string Referans(string ad)
    {
        using var akis = typeof(TeslimAyarlari).Assembly.GetManifestResourceStream("Referans0239." + ad + ".json")
                         ?? throw new InvalidOperationException("Referans0239/" + ad + ".json Smoke'a gömülü değil.");
        using var okuyucu = new StreamReader(akis);
        return okuyucu.ReadToEnd().Replace("\r\n", "\n").TrimEnd('\n');
    }

    private static bool Denetle(string yol, string kayitYeri, ProfilAyarlari tikTok0239)
    {
        int ok = 0, fark = 0;
        void K(string ad, string beklenen, string? cikti)
        {
            bool ayni = beklenen == cikti;
            if (ayni) ok++; else fark++;
            Console.WriteLine($"{(ayni ? "OK  " : "FARK")}  {ad}" + (ayni ? string.Empty : $"\n      beklenen: {beklenen}\n      çıktı:    {cikti}"));
        }
        static string Y(ProfilAyarlari a) => AyarDosyasi.Yaz(a).Replace("\r\n", "\n");

        var bayt = File.ReadAllBytes(yol);
        K("UTF-8, BOM yok", "False", (bayt is [0xEF, 0xBB, 0xBF, ..]).ToString());
        var metin = File.ReadAllText(yol);
        var okunan = AppSettings.Oku(metin);
        if (okunan is null)
        {
            Console.WriteLine("FARK  Teslim ayar dosyası programın okuyucusuyla okunamadı.");
            return false;
        }

        using (var belge = JsonDocument.Parse(metin))
        {
            var alanlar = belge.RootElement.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
            K("Dosyanın alanları", "kayit_yeri,on_ayarlar,on_ayarlar_ek,platform,profiller",
                string.Join(',', alanlar.Order(StringComparer.Ordinal)));
        }

        K("Kayıt yeri", kayitYeri, okunan.OutputFolder);
        K("Platform (TikTok seçili açılır)", "TikTok", okunan.Platform);
        K("Yalnızca TikTok profili kayıtlı", "TikTok", string.Join(',', okunan.Profiller.Keys));
        K("Kayıtlı TikTok profili 0.23.9'un fabrika ayarı (sürüm 14), bayt bayt", Referans("TikTok"), Y(okunan.Profiller[ExportProfileId.TikTok]));
        K("Kayıtlı fabrika ayarı / kendi varsayılan / kişisel profil / yarım liste işareti yok", "0 0 0 0",
            $"{okunan.FabrikaAyarlari.Count} {okunan.KendiVarsayilanlar.Count} {okunan.OzelProfiller.Count} {okunan.KuyrukGecisleri.Count}");

        // İlk açılış: etkin TikTok profili sürüm 15 geçişinden geçer; YouTube ve Instagram fabrika ayarından başlar.
        K("İlk açılışta TikTok yeni fabrika ayarına geçer (x265, 48 kHz, iki yön; sürüm 15)", Y(Varsayilanlar.TikTok()),
            Y(okunan.ProfilAyari(ExportProfileId.TikTok)));
        K("YouTube fabrika ayarından başlar", Y(Varsayilanlar.YouTube()), Y(okunan.ProfilAyari(ExportProfileId.YouTube)));
        K("Instagram fabrika ayarından başlar", Y(Varsayilanlar.Instagram()), Y(okunan.ProfilAyari(ExportProfileId.Instagram)));

        // Ön ayarlar: adları, profilleri, dosyadaki hâlleri ve yüklenince profilin ayarı.
        K("Ön ayarlar (ad / profil, sırayla)", string.Join(", ", OnAyarAdlari.Select(o => $"{o.Ad}/{o.Profil}")),
            string.Join(", ", okunan.OnAyarlar.Select(o => $"{o.Ad}/{o.Profil}")));
        foreach (var o in okunan.OnAyarlar)
        {
            if (!OnAyarAdlari.Any(b => b.Ad == o.Ad))
            {
                continue;
            }

            K($"Ön ayar \"{o.Ad}\": dosyadaki ayar", Y(Beklenen(o.Ad, tikTok0239)), Y(o.Ayarlar));
            var bos = new AppSettings();
            K($"Ön ayar \"{o.Ad}\": yüklenince", Y(Yuklenince(o.Ad)), Y(bos.OnAyariYukle(o.Profil, o.Ayarlar.Kopya())));
        }

        Console.WriteLine($"Teslim ayar dosyası: {ok + fark} kontrol, {fark} fark.");
        return fark == 0;
    }
}
