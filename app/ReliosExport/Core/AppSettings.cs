using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using ReliosExport.Core.Ayarlar;

namespace ReliosExport.Core;

/// <summary>Kullanıcının adını verip kaydettiği ayarlar.</summary>
public sealed class KayitliOnAyar
{
    [JsonPropertyName("ad")]
    public string Ad { get; set; } = string.Empty;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? OzelProfilAdi { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? OzelProfilId { get; set; }
    [JsonIgnore]
    public string ProfilEtiketi => OzelProfilAdi ?? Profil.ToString();

    [JsonPropertyName("profil")]
    public ExportProfileId Profil { get; set; }

    [JsonPropertyName("ayarlar")]
    public ProfilAyarlari Ayarlar { get; set; } = new();
}

/// <summary>Kullanıcının bir profil için kaydettiği kendi varsayılanı (Varsayılan menüsü → "Şu anki ayarları varsayılan yap").</summary>
public sealed class KendiVarsayilan
{
    /// <summary>Kaydedildiği an (menüde "Kendi varsayılanın · 1 Aralık 01:20").</summary>
    [JsonPropertyName("zaman")]
    public DateTimeOffset Zaman { get; set; }

    [JsonPropertyName("ayarlar")]
    public ProfilAyarlari Ayarlar { get; set; } = new();
}

/// <summary>
/// Programın hatırladığı ayarlar: program klasöründeki "ayarlar.json" (taşınabilir, kurulum yok).
/// Klasör yazılamıyorsa ayarlar sessizce kaydedilmez; program yine çalışır.
/// </summary>
public sealed partial class AppSettings
{
    [JsonPropertyName("liste_hafizasi_kapali"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ListeHafizasiKapali { get; set; }

    [JsonPropertyName("kayit_yeri")]
    public string? OutputFolder { get; set; }

    [JsonPropertyName("platform")]
    public string? Platform { get; set; }

    /// <summary>Her profilin son kullanılan ayarları.</summary>
    [JsonIgnore]
    public Dictionary<ExportProfileId, ProfilAyarlari> Profiller { get; set; } = [];

    /// <summary>Kullanıcının adını verip kaydettiği ön ayarlar (bütün profillerinki).</summary>
    [JsonIgnore]
    public List<KayitliOnAyar> OnAyarlar { get; set; } = [];

    /// <summary>Kullanıcının kendi varsayılanları (profil başına en çok bir; olmayan profilin varsayılanı fabrika ayarı).</summary>
    [JsonIgnore]
    public Dictionary<ExportProfileId, KendiVarsayilan> KendiVarsayilanlar { get; set; } = [];

    [JsonIgnore]
    public Dictionary<ExportProfileId, KendiVarsayilan> FabrikaAyarlari { get; set; } = [];

    [JsonPropertyName("fabrika_ayarlari"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, KendiVarsayilan>? FabrikaDosyada
    {
        get => BosIse(FabrikaAyarlari.ToDictionary(p => p.Key.ToString(), p => p.Value));
        set => Ekle(FabrikaAyarlari, value?.Where(p => p.Value?.Ayarlar != null).ToDictionary(p => p.Key, p => p.Value));
    }

    public ProfilAyarlari Fabrika(ExportProfileId id) =>
        FabrikaAyarlari.TryGetValue(id, out var k) && k?.Ayarlar != null
            ? Yukselt(id, k.Ayarlar.Kopya(), onAyar: true) : Varsayilanlar.For(id);

    // ---------------------------------------------------------------- ayar dosyasındaki hâli
    //
    // 0.16.1 ve öncesi "profiller"de yalnızca TikTok ve YouTube anahtarını, "on_ayarlar"da yalnızca bu iki profilin
    // ön ayarını okuyabilir: başka bir profil adı görünce dosyanın tamamını okuyamaz, fabrika ayarlarıyla açılır ve ilk
    // kaydedişte kullanıcının bütün ayarlarının yerine onları yazar. Bu yüzden sonradan gelen profiller (0.17.0:
    // Instagram) ayrı alanlarda durur: eski sürüm onları ve kendi varsayılanları yok sayar (kendi kaydedişinde düşürür),
    // TikTok ve YouTube'un ayarlarını ve ön ayarlarını okur. Okurken tanınmayan profil adı atlanır.

    /// <summary>0.16.1 ve öncesinin okuyabildiği profil.</summary>
    internal static bool EskiSurumOkur(ExportProfileId id) => id is ExportProfileId.TikTok or ExportProfileId.YouTube;

    [JsonPropertyName("profiller")]
    public Dictionary<string, ProfilAyarlari> ProfillerDosyada
    {
        get => Profiller.Where(p => EskiSurumOkur(p.Key)).ToDictionary(p => p.Key.ToString(), p => p.Value);
        set => Ekle(Profiller, value);
    }

    [JsonPropertyName("profiller_ek")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, ProfilAyarlari>? EkProfillerDosyada
    {
        get => BosIse(Profiller.Where(p => !EskiSurumOkur(p.Key)).ToDictionary(p => p.Key.ToString(), p => p.Value));
        set => Ekle(Profiller, value);
    }

    [JsonPropertyName("on_ayarlar")]
    public List<KayitliOnAyar> OnAyarlarDosyada
    {
        get => OnAyarlar.Where(o => EskiSurumOkur(o.Profil)).ToList();
        set => Ekle(OnAyarlar, value);
    }

    [JsonPropertyName("on_ayarlar_ek")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<KayitliOnAyar>? EkOnAyarlarDosyada
    {
        get => BosIse(OnAyarlar.Where(o => !EskiSurumOkur(o.Profil)).ToList());
        set => Ekle(OnAyarlar, value);
    }

    [JsonPropertyName("kendi_varsayilanlar")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, KendiVarsayilan>? KendiVarsayilanlarDosyada
    {
        get => BosIse(KendiVarsayilanlar.ToDictionary(p => p.Key.ToString(), p => p.Value));
        set => Ekle(KendiVarsayilanlar, value?.Where(p => p.Value?.Ayarlar is not null).ToDictionary(p => p.Key, p => p.Value));
    }

    private static void Ekle<T>(Dictionary<ExportProfileId, T> hedef, Dictionary<string, T>? kaynak)
        where T : class
    {
        foreach (var (ad, deger) in kaynak ?? [])
        {
            if (deger is not null && ProfilAdi(ad) is { } id)
            {
                hedef[id] = deger;
            }
        }
    }

    private static void Ekle(List<KayitliOnAyar> hedef, List<KayitliOnAyar>? kaynak)
    {
        foreach (var o in kaynak ?? [])
        {
            if (o is not null)
            {
                o.Ad ??= string.Empty;
                o.Ayarlar ??= new ProfilAyarlari();
                hedef.Add(o);
            }
        }
    }

    /// <summary>Dosyadaki profil adı ("TikTok", "Instagram", "YouTube"); tanınmayan ad (ör. sonraki bir sürümün) ya da
    /// sayı null.</summary>
    internal static ExportProfileId? ProfilAdi(string? ad) =>
        Enum.GetNames<ExportProfileId>().FirstOrDefault(n => string.Equals(n, ad, StringComparison.OrdinalIgnoreCase)) is { } ad2
            ? Enum.Parse<ExportProfileId>(ad2)
            : null;

    private static Dictionary<string, T>? BosIse<T>(Dictionary<string, T> d) => d.Count == 0 ? null : d;

    private static List<T>? BosIse<T>(List<T> l) => l.Count == 0 ? null : l;

    private static string FilePath => Path.Combine(AppPaths.VeriKlasoru, "ayarlar.json");

    /// <summary>Okunamayan ayar dosyasının kopyası: program fabrika ayarlarıyla açılır, ilk kaydedişte dosyanın yerine
    /// yenisini yazar; eski dosya bu adla durur (ör. sonraki bir sürümün yazdığı dosya, o sürüme dönülünce geri alınabilir).</summary>
    public static string OkunamayanDosya => Path.Combine(AppPaths.VeriKlasoru, "ayarlar.okunamayan.json");

    // ---------------------------------------------------------------- varsayılan

    /// <summary>
    /// Profilin varsayılanı: kullanıcının kendi varsayılanı varsa o (kaydedildiği gibi; ön ayar gibi yalnızca bugünkü
    /// sürümün okuyabileceği hâle getirilir), yoksa fabrika ayarı. Her çağrı yeni bir kopya döndürür.
    /// </summary>
    public ProfilAyarlari Varsayilan(ExportProfileId id) =>
        KendiVarsayilanlar.TryGetValue(id, out var k)
            ? Yukselt(id, k.Ayarlar.Kopya(), onAyar: true)
            : Fabrika(id);

    /// <summary>Profilin kendi varsayılanı (yoksa null).</summary>
    public KendiVarsayilan? KendiVarsayilani(ExportProfileId id) => KendiVarsayilanlar.GetValueOrDefault(id);

    /// <summary>Şu anki ayarları profilin kendi varsayılanı yapar (eskisinin yerine).</summary>
    public void KendiVarsayilaniKaydet(ExportProfileId id, ProfilAyarlari a, DateTimeOffset zaman) =>
        KendiVarsayilanlar[id] = new KendiVarsayilan { Zaman = zaman, Ayarlar = a.Kopya() };

    /// <summary>Profilin kendi varsayılanını siler (varsayılanı yeniden fabrika ayarı olur).</summary>
    public bool KendiVarsayilaniSil(ExportProfileId id) => KendiVarsayilanlar.Remove(id);

    /// <summary>Profilin ayarları; kayıt yoksa varsayılanı (kendi varsayılanı ya da fabrika ayarı), bozuksa fabrika ayarı.</summary>
    public ProfilAyarlari ProfilAyari(ExportProfileId id)
    {
        Profiller.TryGetValue(id, out var kayit);
        var a = kayit is null ? Varsayilan(id) : Yukselt(id, kayit, onAyar: false);
        if (!ReferenceEquals(a, kayit))
        {
            Profiller[id] = a;
        }

        return a;
    }

    /// <summary>
    /// Kaydedilmiş bir ön ayarı profilin ayarı yapar. Ön ayar kullanıcının adını verip kaydettiği ayardır:
    /// eski sürümde kaydedildiyse de sesi kaydedildiği gibi kalır (ses varsayılanının değişmesi ona yansımaz).
    /// </summary>
    public ProfilAyarlari OnAyariYukle(ExportProfileId id, ProfilAyarlari kayit)
    {
        KuyrukGecisleri.Remove(id);
        return Profiller[id] = Yukselt(id, kayit, onAyar: true);
    }

    private static ProfilAyarlari Yukselt(ExportProfileId id, ProfilAyarlari? a, bool onAyar)
    {
        // Eski sürümlerde kaydedilmiş YouTube ayarı eski varsayılandır: yenisiyle değişir.
        if (a is null
            || a.Surum is < 1 or > ProfilAyarlari.GuncelSurum
            || (id == ExportProfileId.YouTube && a.Surum < 3)
            || (id == ExportProfileId.TikTok && a.Surum < 4))
        {
            a = Varsayilanlar.For(id);
        }
        else
        {
            if (a.Surum < 3 && a.Video.X264.IsParcacigi == 7)
            {
                // 7 iş parçacığı eski varsayılandı; artık 8 (işlemcinin çekirdek sayısı).
                a.Video.X264.IsParcacigi = 8;
            }

            if (id == ExportProfileId.YouTube && a.Surum < 5
                && a.AnahtarKare is { Birim: AralikBirimi.Kare, EnBuyuk: 50.0, EnKucuk: 26.0 })
            {
                // Eski YouTube varsayılanı (her kare hızında 50 / 26): artık 30 fps'e göre (60 fps'te 100 / 51).
                a.AnahtarKare.Birim = AralikBirimi.Kare30;
            }

            if (a.Surum < 6)
            {
                // Dosya biçimi ayarı yoktu (hep MP4); TikTok ve YouTube'da varsayılan artık MOV.
                a.Video.Kap = KapBicimi.Mov;
            }

            if (id == ExportProfileId.TikTok && a.Surum == 7
                && a.Video.Nvenc is { Mod: NvencModu.Cbr, BitHizi: 34375, Tampon: 55000 })
            {
                // 0.8.6 TikTok tamponunu kendiliğinden 55000 kb yapmıştı; varsayılan yine boş (bit hızı kadar).
                a.Video.Nvenc.Tampon = null;
            }

            if (!onAyar && a.Surum < 9
                && a.Ses is { Kodlayici: SesKodlayici.FdkAac, OrnekHizi: 48000, Kanal: KanalModu.Stereo, Kalite: DonusumKalitesi.Yuksek, Titresim: Titresim.Yok }
                && a.Ses.Fdk is
                {
                    Profil: "aac_low", Mod: FdkModu.Cbr, BitHizi: 128, Kesim: 0, Afterburner: true, Sinyal: "default",
                    DrcProfili: null, SikistirmaProfili: null, DrcHedef: null, SikistirmaHedef: null, ProgramSeviyesi: null,
                })
            {
                // Eski ses varsayılanı (FDK AAC 128 kb/s 48 kHz): artık WAV 16 bit, en yüksek dönüşüm kalitesi,
                // üçgen titreşim. Kullanıcının değiştirdiği ses ayarına dokunulmaz.
                Varsayilanlar.PlatformSesi(a.Ses);
            }

            if (!onAyar && a.Surum < 10)
            {
                // 0.8.9'da LUFS eşitleme varsayılan kapalıydı; artık TikTok ve YouTube'da açık. Ön ayarlar
                // kaydedildiği gibi kalır.
                a.Ses.Esitleme = true;
            }

            if (!onAyar && id == ExportProfileId.YouTube && a.Surum < 11
                && a.Ses is
                {
                    Kodlayici: SesKodlayici.Wav, WavBit: WavBitDerinligi.Bit16, OrnekHizi: 48000, Kanal: KanalModu.Stereo,
                    Kalite: DonusumKalitesi.EnYuksek, Titresim: Titresim.Ucgen,
                })
            {
                // 0.8.9'un YouTube sesi (WAV 16 bit 48 kHz): artık FDK AAC 128 kb/s 48 kHz, en yüksek dönüşüm kalitesi,
                // üçgen titreşim. LUFS eşitleme seçimi, kullanıcının değiştirdiği ses ayarı, TikTok ve ön ayarlar
                // olduğu gibi kalır.
                Varsayilanlar.YouTubeSesi(a.Ses);
            }

            if (id == ExportProfileId.YouTube && a.Surum < 8
                && a.Video.X264 is { VbvMaks: 14000, VbvTampon: 28000 })
            {
                // Eski YouTube varsayılanı (en yüksek bit hızı 14000 kb/s, tampon 28000 kb): artık 34375 / 55000.
                a.Video.X264.VbvMaks = 34375;
                a.Video.X264.VbvTampon = 55000;
            }

            if (!onAyar && id == ExportProfileId.TikTok && a.Surum < 12)
            {
                // 0.10.0'a kadarki TikTok varsayılanı (NVENC CBR 34375 kb/s, 30 karede bir anahtar kare, WAV 16 bit
                // 48 kHz): değiştirilmemiş kısımlar yeni varsayılana geçer (x264 veryslow CRF 24, en çok 10 saniyede bir
                // anahtar kare, FDK AAC 128 kb/s 44,1 kHz). Kullanıcının değiştirdiği kısım, LUFS eşitleme seçimi ve ön
                // ayarlar olduğu gibi kalır.
                // Hedef 0.11.0–0.23.9'un varsayılanı (dondurulmuş); 0.24.0'ın değişikliği aşağıdaki sürüm 15 adımında.
                var eski = Varsayilanlar.TikTokNvenc();
                var yeni = Varsayilanlar.TikTok0230();
                if (AyniAyar(a.Video, eski.Video))
                {
                    a.Video = yeni.Video;
                }

                if (AyniAyar(a.AnahtarKare, eski.AnahtarKare))
                {
                    a.AnahtarKare = yeni.AnahtarKare;
                }

                if (a.Ses is
                    {
                        Kodlayici: SesKodlayici.Wav, WavBit: WavBitDerinligi.Bit16, OrnekHizi: 48000, Kanal: KanalModu.Stereo,
                        Kalite: DonusumKalitesi.EnYuksek, Titresim: Titresim.Ucgen,
                    })
                {
                    Varsayilanlar.TikTokSesi0110(a.Ses);
                }
            }

            if (!onAyar && id == ExportProfileId.TikTok && a.Surum < 13
                && AyniAyar(a.Video, Varsayilanlar.TikTok0110().Video))
            {
                // 0.11.0–0.13.1'in değiştirilmemiş TikTok videosu (x264 CRF 24, bit hızı üst sınırı yok): artık şimdiki
                // varsayılan (0.16.0–0.23.9: en çok 8000 kb/s, tampon 12000 kb; 0.24.0'ın değişikliği sürüm 15 adımında).
                // Kullanıcının değiştirdiği video, anahtar kare, ses ve ön ayarlar olduğu gibi kalır.
                a.Video = Varsayilanlar.TikTok0230().Video;
            }

            if (!onAyar && id == ExportProfileId.TikTok && a.Surum < 14
                && AyniAyar(a.Video, Varsayilanlar.TikTok0140().Video))
            {
                // 0.14.0–0.15.0'ın değiştirilmemiş TikTok videosu (CRF 24, en çok 6000 kb/s, tampon 12000 kb): artık en
                // çok 8000 kb/s (tampon 12000 kalır). Kullanıcının değiştirdiği video, anahtar kare, ses ve ön ayarlar
                // olduğu gibi kalır.
                a.Video = Varsayilanlar.TikTok0230().Video;
            }

            if (!onAyar && id == ExportProfileId.TikTok && a.Surum < 15)
            {
                // 0.16.0–0.23.9'un değiştirilmemiş TikTok videosu (x264 veryslow CRF 24, en çok 8000 kb/s, tampon 12000 kb)
                // ve sesi (FDK AAC 128 kb/s 44,1 kHz, LUFS yalnızca kısık sesi yükseltir): artık 0.24.0'ın varsayılanı
                // (x265 slow CRF 24, en çok 6000 kb/s, tampon 12000 kb, limit-sao; FDK AAC 128 kb/s 48 kHz, LUFS iki yön).
                // Görüntü ve ses ayrı ayrı: kullanıcının değiştirdiği blok (ör. kendi CRF'si, kendi ses yönü), anahtar
                // kare, ön ayarlar, kendi varsayılan, kayıtlı fabrika ayarı ve kişisel profiller olduğu gibi kalır.
                var eski = Varsayilanlar.TikTok0230();
                var yeni = Varsayilanlar.TikTok();
                if (AyniAyar(a.Video, eski.Video))
                {
                    a.Video = yeni.Video;
                }

                if (AyniAyar(a.Ses, eski.Ses))
                {
                    a.Ses = yeni.Ses;
                }
            }
        }

        a.Surum = ProfilAyarlari.GuncelSurum;
        return a;
    }

    /// <summary>İki ayar nesnesi (ör. kayıtlı video ayarı ve eski varsayılan) ayar dosyasında birebir aynı mı.</summary>
    private static bool AyniAyar<T>(T x, T y) =>
        JsonSerializer.Serialize(x, AyarDosyasi.Secenekler) == JsonSerializer.Serialize(y, AyarDosyasi.Secenekler);

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                return Oku(File.ReadAllText(FilePath)) ?? Okunamadi();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Okunamayan dosya (ör. başka bir program açık tutuyor): varsayılanlarla devam.
        }

        return new AppSettings();
    }

    /// <summary>Ayar dosyasının içeriği; bozuksa null.</summary>
    public static AppSettings? Oku(string json)
    {
        try
        {
            var ayarlar = JsonSerializer.Deserialize<AppSettings>(json, AyarDosyasi.Secenekler) ?? new AppSettings();
            ayarlar.OzelProfilAdlariniDuzelt();
            return ayarlar;
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Bozuk ya da bu sürümün okuyamadığı dosya: kopyası saklanır, program fabrika ayarlarıyla açılır.</summary>
    private static AppSettings Okunamadi()
    {
        try
        {
            File.Copy(FilePath, OkunamayanDosya, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Kopyalanamadı: yine varsayılanlarla devam.
        }

        return new AppSettings();
    }

    public void Save() => KaydetmeyiDene();

    public bool KaydetmeyiDene()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.VeriKlasoru);
            var temp = FilePath + ".tmp";
            // Geçici dosya diske yazılıp (Flush(true): işletim sisteminin önbelleğinde kalmaz) sonra eski dosyanın yerine
            // taşınır: elektrik kesilse de ya eski ya yeni dosya tam kalır.
            using (var akis = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(akis, this, AyarDosyasi.Secenekler);
                akis.Flush(flushToDisk: true);
            }

            File.Move(temp, FilePath, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
