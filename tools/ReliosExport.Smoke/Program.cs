using System.Globalization;
using ReliosExport.Core;
using ReliosExport.Core.Ayarlar;

// Relios Export'un kodlama kodunu (app/ReliosExport/Core) arayüz olmadan çalıştıran deneme aracı.
// Kullanım: ReliosExport.Smoke.exe <kaynak video> <çıktı klasörü> [--profil tiktok|tiktok-0239|tiktok-nvenc|tiktok-916|instagram|youtube|onerilen-<anahtar>] [--ayar ayar.json]
//           [--ayarla Yol=Deger ...] [--sadece-komut]
//           ReliosExport.Smoke.exe --birim-kontrol   (video gerektirmeyen kontroller)
//           ReliosExport.Smoke.exe --teslim-ayarlari <ayarlar.json> [kayıt yeri]   (0.24.0 teslim klasörünün temiz ayar dosyası)
//   --ayar          profil ayarlarını JSON dosyasından alır (yoksa profilin fabrika ayarları)
//   --ayarla        tek bir ayarı değiştirir, ör. --ayarla Video.X264.Mod=IkiGecis --ayarla Ses.Kodlayici=Wav
//   --sadece-komut  kodlamaz; komutları yer tutucularla (KAYNAK, SES, CIKTI) yazar
// ffmpeg.exe ve ffprobe.exe bu exe'nin yanındaki "ffmpeg" klasöründe olmalı (programdaki gibi).

// Türkçe karakterler günlükte bozulmasın.
Console.OutputEncoding = System.Text.Encoding.UTF8;

// Video gerektirmeyen kontroller: seviye hesabı, NVENC komutu, veri klasörü.
if (args.Length >= 1 && args[0] == "--birim-kontrol")
{
    return BirimKontrol.Calistir();
}

// 0.24.0: teslim klasörünün temiz ayar dosyası (üç profil fabrika ayarında, test kalıntısı yok, dört ön ayar); programın
// sınıflarıyla yazılır ve yeniden okunup denetlenir (TeslimAyarlari). Kullanım: --teslim-ayarlari <ayarlar.json> [kayıt yeri]
if (args.Length >= 2 && args[0] == "--teslim-ayarlari")
{
    return TeslimAyarlari.Yaz(args[1], args.Length >= 3 ? args[2] : null);
}

// Kombinasyon denemesinin kapsam denetimi için programın bütün ayarları (yol, tür, enum değerleri), JSON satırları.
if (args.Length >= 1 && args[0] == "--ayar-alanlari")
{
    foreach (var alan in AyarAlanlari(typeof(ProfilAyarlari), string.Empty))
    {
        Console.WriteLine(alan);
    }

    return 0;
}

if (args.Length < 2)
{
    Console.Error.WriteLine("Kullanım: ReliosExport.Smoke <kaynak> <çıktı klasörü> [--profil tiktok|tiktok-nvenc|tiktok-916|instagram|youtube] [--ayar dosya.json] [--sadece-komut]");
    return 2;
}

var input = args[0];
var outDir = args[1];
var profil = Profiles.TikTok;
ProfilAyarlari? ayarlar = null;
var degisiklikler = new List<string>();
var sadeceKomut = false;
string? hariciSes = null;
double? iptalSn = null;
for (var i = 2; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--profil" when i + 1 < args.Length:
            var ad = args[++i].ToLowerInvariant();
            profil = ad switch
            {
                "youtube" => Profiles.YouTube,
                "instagram" => Profiles.Instagram,
                _ => Profiles.TikTok,
            };
            if (ad == "tiktok-916")
            {
                // Hazır ön ayar: dikey 9:16 (x264, 1216x2160, 29,97 fps) — doğrulama bunu kullanır.
                ayarlar = Varsayilanlar.Dikey916();
            }
            else if (ad == "tiktok-0239")
            {
                // 0.16.0–0.23.9'un TikTok varsayılanı (x264 veryslow CRF 24, 8000 / 12000, FDK AAC 44,1 kHz, yalnızca kısık sesi
                // yükselt): 0.24.0'dan beri "TikTok x264 (önceki)" ön ayarı; x264'e bağlı eski doğrulamalar bunu kullanır.
                ayarlar = Varsayilanlar.TikTok0230();
            }
            else if (ad == "tiktok-nvenc")
            {
                // 0.10.0'a kadar TikTok varsayılanı: NVENC CBR 34375 kb/s, 30 karede bir anahtar kare, WAV 16 bit 48 kHz.
                ayarlar = Varsayilanlar.TikTokNvenc();
            }
            else if (ad.StartsWith("onerilen-", StringComparison.Ordinal))
            {
                // Ön ayar penceresindeki önerilen ayarlar, anahtarıyla: onerilen-her-platform-yuksek, -her-platform-dengeli,
                // -capcut, -after-effects, -mobil (eski adlar: onerilen-38m = mobil, onerilen-1717504691091 = after-effects).
                var anahtar = ad["onerilen-".Length..] switch
                {
                    "38m" => "mobil",
                    "1717504691091" => "after-effects",
                    var x => x,
                };
                ayarlar = Varsayilanlar.Onerilenler().FirstOrDefault(o => o.Anahtar == anahtar)?.Ayarlar
                          ?? throw new InvalidOperationException("Önerilen ayar yok: " + anahtar);
            }
            break;
        case "--ayar" when i + 1 < args.Length:
            ayarlar = AyarDosyasi.Oku(File.ReadAllText(args[++i]))
                      ?? throw new InvalidOperationException("Ayar dosyası okunamadı: " + args[i]);
            break;
        case "--ayarla" when i + 1 < args.Length:
            degisiklikler.Add(args[++i]);
            break;
        case "--ses" when i + 1 < args.Length:
            hariciSes = args[++i];
            break;
        case "--iptal" when i + 1 < args.Length:
            // 0.24.0: dışa aktarma bu kadar saniye sonra iptal edilir (iptalde yarım dosyanın ve HEVC ara klasörünün
            // silindiği denetlenir: IPTAL_ONCESI= / PARCA_KALAN= satırları).
            iptalSn = double.Parse(args[++i], CultureInfo.InvariantCulture);
            break;
        case "--sadece-komut":
            sadeceKomut = true;
            break;
    }
}

ayarlar ??= Varsayilanlar.For(profil.Id);
foreach (var d in degisiklikler)
{
    Ayarla(ayarlar, d);
    Console.WriteLine("Ayar: " + d);
}

// Doğrulama (kombinasyon denemesi) ayarların son hâlini okur: tek satır JSON.
Console.WriteLine("AYAR_JSON=" + System.Text.Json.JsonSerializer.Serialize(ayarlar, new System.Text.Json.JsonSerializerOptions
{
    Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
}));

Console.WriteLine($"ffmpeg: {Tools.Ffmpeg} (bulundu: {Tools.Available})");
if (!Tools.Available)
{
    return 3;
}

var media = await MediaProbe.ProbeAsync(Tools.Ffprobe, input, CancellationToken.None);
// Kaynak kare hızında kare zamanları (0.23.9, KareIzgarasi): dışa aktarma da okur; komutlar bu kararla yazılır. Doğrulama
// satırı tools/kare_izgarasi.py'nin satırıyla karşılaştırır.
media = await MediaProbe.KaynakZamaniniOku(Tools.Ffprobe, input, media, CancellationToken.None,
    ayarlar.Video.Kodlayici == VideoKodlayici.X265 && ArgsBuilder.KareIzgarasiGerekli(ayarlar));
Console.WriteLine(media.KaynakZamani!.Satir);
// Kaynağın zamanları korunuyorsa karelerin çoğunun kare hızı (0.24.0; x265'e verilir): tools/kare_izgarasi.py --tipik ile aynı satır.
Console.WriteLine(media.KaynakZamani.TipikSatir);
Console.WriteLine("ORTALAMA_KARE_HIZI=" + (media.KaynakZamani.OrtalamaKareHizi ?? "-"));
// x265'e verilecek kare hızı (HevcSecenekleri.KaynakKareHizi; x265 değilse, ızgarada ya da sabit kare hızında "-").
Console.WriteLine("X265_KARE_HIZI=" + (HevcSecenekleri.KaynakKareHizi(ayarlar, media) ?? "-"));
var ses = await ArgsBuilder.SesSecAsync(Tools.Ffprobe, ayarlar.Ses, media, input, CancellationToken.None, hariciSes);
Console.WriteLine($"Profil: {profil.DisplayName}");
Console.WriteLine($"Kaynak: {Exporter.Describe(media, ayarlar, ses)}");
Console.WriteLine($"Video: {ayarlar.Video.Ozet} · {ayarlar.Video.KodlayiciOzeti}");
Console.WriteLine($"Ses ayarı: {ayarlar.Ses.KaynakOzeti} · {ayarlar.Ses.KodlayiciOzeti}");

// HDR kaynak: renk bilgisi (doğrulama "HDR_KAYNAK=" satırını okur). Dönüşüm dışa aktarmada hazırlanır (tablolar, ölçülen
// tepe); komutlar yer tutucuyla (HDR_TABLOLARI, tepe 1000 nit) yazılır.
Console.WriteLine($"HDR_KAYNAK={Hdr.Ad(media.HdrAktarimi)} KAREDEN={media.HdrKareden} PRIMER={media.ColorPrimaries ?? "-"} MATRIS={media.ColorSpace ?? "-"} ARALIK={media.ColorRange ?? "-"} DV={media.DolbyVisionProfili?.ToString(CultureInfo.InvariantCulture) ?? "-"}");
var komutMedya = media.IsHdr
    ? media with { HdrPlani = new HdrPlani("HDR_TABLOLARI", Hdr.VarsayilanTepeNit / Hdr.ReferansBeyaz, false) }
    : media;
var plan = ArgsBuilder.Olustur(ayarlar, komutMedya, input, ses, "CIKTI" + ArgsBuilder.Uzanti(ayarlar, ses), "GECIS", hazirVideo: ayarlar.Video.Hevc ? "HEVC.mp4" : null);
if (args.Contains("--kodlayici-kontrol"))
{
    try
    {
        var a = ayarlar.Kopya();
        var kbps = VideoCiktisi.Butce(a, media, ses);
        var secenekler = a.Video.Hevc
            ? HevcSecenekleri.Olustur(a, ArgsBuilder.CiktiKareHizi(a, media), kbps, HevcSecenekleri.KaynakKareHizi(a, media))
            : ArgsBuilder.Olustur(a, komutMedya, input, ses, "CIKTI" + ArgsBuilder.Uzanti(a, ses), "GECIS").Gecisler[^1];
        Console.WriteLine("KODLAYICI_JSON=" + System.Text.Json.JsonSerializer.Serialize(secenekler));
    }
    catch (InvalidOperationException ex)
    {
        Console.Error.WriteLine("HATA: " + ex.Message);
        return 5;
    }
}
for (var g = 0; g < plan.Gecisler.Count; g++)
{
    var komut = string.Join(' ', plan.Gecisler[g].Select(a =>
        a == input ? "KAYNAK" : ses.Dosya is { } d && a == d ? "SES" : a.Contains(' ') ? $"\"{a}\"" : a));
    Console.WriteLine($"Komut {g + 1}/{plan.Gecisler.Count}: ffmpeg {komut}");
}

// Doğrulama tahmini boyutu gerçek dosyayla karşılaştırır (ASCII satır).
if (BoyutTahmini.Hesapla(ayarlar, media, ses) is { } tahmin)
{
    Console.WriteLine($"TAHMIN_BAYT={tahmin.Bayt} TAHMIN_TUR={tahmin.Tur}");
    Console.WriteLine("Tahmini boyut: " + tahmin.Metin);
}

if (sadeceKomut)
{
    return 0;
}

var last = -1;
var progress = new Progress<double>(p =>
{
    var pc = (int)(p * 100);
    if (pc / 20 != last / 20)
    {
        last = pc;
        Console.WriteLine($"  %{pc}");
    }
});

// Sesin her denemesi (telafi, pay, ölçülen yükseklik / tepe) ve ölçümün kısılarak yinelenmesi: tanı için.
Exporter.DenemeIzi = Console.WriteLine;
// Çıktı klasöründeki yarım dosyalar ve HEVC ara klasörleri ("*.part*", 0.24.0): iptal denemesi okur.
string Parcalar() => Directory.Exists(outDir)
    ? string.Join(';', Directory.GetFileSystemEntries(outDir, "*.part*").Select(Path.GetFileName).Order(StringComparer.Ordinal))
    : string.Empty;
using var iptal = new CancellationTokenSource();
if (iptalSn is { } sn)
{
    _ = Task.Run(async () =>
    {
        await Task.Delay(TimeSpan.FromSeconds(sn));
        Console.WriteLine("IPTAL_ONCESI=" + Parcalar());
        await iptal.CancelAsync();
    });
}

try
{
    var output = await Exporter.ExportAsync(
        input, outDir, profil, ayarlar, progress, info => Console.WriteLine("Bilgi: " + info), iptal.Token,
        r =>
        {
            // Doğrulama ASCII satırları okur (ESITLEME_...): karar, satırda gösterilecek yazı, ölçülen sonuç.
            Console.WriteLine("ESITLEME_KARAR=" + r.Karar + (r.Sinirli ? "/Sinirli" : string.Empty));
            Console.WriteLine("ESITLEME_TELAFI=" + r.Telafi.ToString("0.00", CultureInfo.InvariantCulture));

            // Hedefe ulaşılamadıysa nedeni: telafi sınırı (6 dB yetmedi), kodlayıcı sıçrıyor (daha yakın ayar yok), denemeler bitti.
            Console.WriteLine("ESITLEME_BAYRAK=" + string.Join(',', new[]
            {
                r.HedefeUlasilamadi ? "ulasilamadi" : null,
                r.TelafiSiniri ? "telafi_siniri" : null,
                r.YakinAyarYok ? "yakin_ayar_yok" : null,
                r.DenemelerBitti ? "denemeler_bitti" : null,
            }.Where(x => x is not null)));
            if (r.SonucYukseklik is { } sy)
            {
                Console.WriteLine("ESITLEME_SONUC=" + sy.ToString("0.00", CultureInfo.InvariantCulture));
            }

            // Tepe koruması: sınırlayıcının tavandan aşağı çekildiği pay, sınırlayıcıyı koruma mı koydu, ilk denemenin tepesi.
            Console.WriteLine("TEPE_PAYI=" + r.TasmaPayi.ToString("0.00", CultureInfo.InvariantCulture)
                              + " TEPE_ZORLA=" + r.TepeZorla
                              + " TEPE_ILK=" + (r.IlkTepe?.ToString("0.000", CultureInfo.InvariantCulture) ?? "-")
                              + " TEPE_SONUC=" + (r.SonucTepe?.ToString("0.000", CultureInfo.InvariantCulture) ?? "-"));

            Console.WriteLine("Eşitleme kararı: " + r.Karar + (r.Sinirli ? " (sınırlayıcı, telafi " + r.Telafi.ToString("0.00", CultureInfo.InvariantCulture) + " dB)" : string.Empty));
            Console.WriteLine("Eşitleme satırı: " + (r.SatirMetni ?? "-"));
            if (r.SonucYukseklik is { } y)
            {
                Console.WriteLine("Eşitleme sonucu: " + y.ToString("0.00", CultureInfo.InvariantCulture)
                                  + " LUFS, tepe " + (r.SonucTepe?.ToString("0.00", CultureInfo.InvariantCulture) ?? "-") + " dBTP");
            }

            Console.WriteLine("Eşitleme ayrıntısı:");
            Console.WriteLine(r.Ayrinti);
            if (r.KaynakYukseklik is { } ky)
            {
                Console.WriteLine("ESITLEME_KAYNAK=" + ky.ToString("0.00", CultureInfo.InvariantCulture)
                                  + " ESITLEME_OLCUM=" + (r.Olcum?.Yukseklik.ToString("0.00", CultureInfo.InvariantCulture) ?? "-")
                                  + " ESITLEME_KARAR_YUKSEKLIK=" + (r.KararYukseklik?.ToString("0.00", CultureInfo.InvariantCulture) ?? "-")
                                  + (r.KisikOlcum ? " ESITLEME_KISIK=1" : string.Empty));
            }
        },
        // Programın ayarlarda yaptığı değişiklikler (doğrulama "NOT=" satırlarını okur).
        ayarNotu => Console.WriteLine("NOT=" + ayarNotu), elleSes: hariciSes);
    Console.WriteLine("Çıktı: " + output);
    Console.WriteLine("PARCA_KALAN=" + Parcalar());
    return 0;
}
catch (OperationCanceledException) when (iptal.IsCancellationRequested)
{
    Console.WriteLine("IPTAL_EDILDI=1");
    Console.WriteLine("PARCA_KALAN=" + Parcalar());
    return 6;
}
catch (FfmpegHatasi ex)
{
    Console.WriteLine("HATA: " + ex.Message);
    Console.WriteLine("Günlük: " + (ex.GunlukDosyasi ?? "(yazılamadı)"));
    // 0.24.0: hatada da yarım dosya ve HEVC ara klasörü kalmamalı (FfmpegRunner'ın finally'si).
    Console.WriteLine("PARCA_KALAN=" + Parcalar());
    return 5;
}
catch (InvalidOperationException ex)
{
    // Başlamadan reddedilen ayar (ör. ön kontrolde 32 kb/s'nin altına inen hedef boyut): program satırda Türkçe iletiyi
    // gösterir; deneme aracı da yakalanmamış istisnayla değil 5 koduyla biter (0.23.9, Codex'in RTX testi).
    Console.WriteLine("HATA: " + ex.Message);
    Console.WriteLine("PARCA_KALAN=" + Parcalar());
    return 5;
}

// Ayar nesnesinin yazılabilir her alanı (iç içe ayar nesnelerine girerek): {"yol", "tur", "bos", "degerler"}.
static IEnumerable<string> AyarAlanlari(Type tip, string onek)
{
    foreach (var p in tip.GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
    {
        if (p.SetMethod is not { IsPublic: true } || p.GetIndexParameters().Length > 0)
        {
            continue;
        }

        var yol = onek + p.Name;
        if (typeof(Gozlenebilir).IsAssignableFrom(p.PropertyType))
        {
            foreach (var alt in AyarAlanlari(p.PropertyType, yol + "."))
            {
                yield return alt;
            }

            continue;
        }

        var alttaki = Nullable.GetUnderlyingType(p.PropertyType);
        var t = alttaki ?? p.PropertyType;
        var bos = alttaki is not null || (!t.IsValueType && new System.Reflection.NullabilityInfoContext().Create(p).WriteState
            == System.Reflection.NullabilityState.Nullable);
        var degerler = t.IsEnum ? Enum.GetNames(t) : [];
        yield return System.Text.Json.JsonSerializer.Serialize(new { yol, tur = t.Name, bos, degerler, json = p.GetCustomAttributes(typeof(System.Text.Json.Serialization.JsonIgnoreAttribute), true).Length == 0 });
    }
}

// "Video.X264.BitHizi=4000" gibi bir ifadeyle ayar nesnesindeki tek bir özelliği değiştirir ("null": boş).
static void Ayarla(object kok, string ifade)
{
    var esit = ifade.IndexOf('=');
    if (esit <= 0)
    {
        throw new ArgumentException("--ayarla Yol=Deger biçiminde olmalı: " + ifade);
    }

    var yol = ifade[..esit].Split('.');
    var metin = ifade[(esit + 1)..];
    var hedef = kok;
    for (var i = 0; i < yol.Length - 1; i++)
    {
        hedef = hedef.GetType().GetProperty(yol[i])?.GetValue(hedef)
                ?? throw new ArgumentException("Ayar bulunamadı: " + string.Join('.', yol[..(i + 1)]));
    }

    var p = hedef.GetType().GetProperty(yol[^1]) ?? throw new ArgumentException("Ayar bulunamadı: " + ifade[..esit]);
    var tip = Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType;
    object? deger = metin == "null" ? null
        : tip.IsEnum ? Enum.Parse(tip, metin)
        : tip == typeof(string) ? metin
        : Convert.ChangeType(metin, tip, CultureInfo.InvariantCulture);
    p.SetValue(hedef, deger);
}
