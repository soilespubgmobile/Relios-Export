using System.IO;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using ReliosExport.Core.Ayarlar;

namespace ReliosExport.Core;

public static class Tools
{
    /// <summary>
    /// ffmpeg.exe ve ffprobe.exe'nin klasörü. Tek exe sürümünde ikisi programın içine gömülüdür;
    /// .NET ilk açılışta onları geçici klasöre açar (AppContext.BaseDirectory\ffmpeg) ve sonraki
    /// açılışlarda aynısını kullanır. Gömülü değilse programın yanındaki "ffmpeg" klasörüne bakılır.
    /// </summary>
    public static string Folder { get; } = FindFolder();

    private static string FindFolder()
    {
        var bundled = Path.Combine(AppContext.BaseDirectory, "ffmpeg");
        if (File.Exists(Path.Combine(bundled, "ffmpeg.exe")) && File.Exists(Path.Combine(bundled, "ffprobe.exe")))
        {
            return bundled;
        }

        return Path.Combine(AppPaths.AppFolder, "ffmpeg");
    }

    public static string Ffmpeg => Path.Combine(Folder, "ffmpeg.exe");

    public static string Ffprobe => Path.Combine(Folder, "ffprobe.exe");

    public static bool Available => File.Exists(Ffmpeg) && File.Exists(Ffprobe);

    public static string? MissingMessage()
    {
        if (!File.Exists(Ffmpeg) || !File.Exists(Ffprobe))
        {
            return $"FFmpeg bulunamadı. ffmpeg.exe ve ffprobe.exe şu klasörde olmalı:\n{Folder}";
        }

        return null;
    }
}

public sealed class FfmpegRunner
{
    internal static ProcessStartInfo MotorKomutu(IReadOnlyList<string> args, string? motor, bool borudanOkur)
    {
        var psi = new ProcessStartInfo(motor ?? Tools.Ffmpeg)
        {
            RedirectStandardInput = borudanOkur,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        // Baştaki + yinelenen satırları birleştiren varsayılan bayrağı korur.
        psi.ArgumentList.Add("-loglevel");
        psi.ArgumentList.Add("+level+info");
        foreach (var a in args)
        {
            psi.ArgumentList.Add(a);
        }

        return psi;
    }

    /// <summary>
    /// ffmpeg'i çalıştırır. <paramref name="onProgress"/> 0..1 arası ilerleme bildirir: <paramref name="toplamKare"/>
    /// biliniyorsa kodlanan kare sayısından, değilse ffmpeg'in bildirdiği zamandan (geri gitmez). ffmpeg'in zamanı
    /// okunan yeri gösterir: x264 önden bakış ve B-kareler yüzünden kareleri geriden kodlar (TikTok ayarında ~266 kare),
    /// okuma bitince zaman bildirilmez; zamana göre ilerleme 30 saniyelik videoda %85'te duruyor, kalan kareler
    /// kodlanınca birden bitiyordu (GitHub'da ölçüldü). Başarısız olursa ffmpeg'in son hata satırlarıyla birlikte
    /// istisna fırlatır.
    /// </summary>
    public static async Task RunAsync(
        IReadOnlyList<string> args,
        double durationSeconds,
        IProgress<double>? onProgress,
        CancellationToken ct,
        List<string>? tumCikti = null,
        double toplamKare = 0, string? motor = null, Stream? girdi = null)
    {
        var psi = MotorKomutu(args, motor, girdi != null);
        using var p = new Process { StartInfo = psi, EnableRaisingEvents = true };

        // Hata günlüğü için ffmpeg'in çıktısı: ilk 200 satır (ayarlar, kodlayıcı açılışı) ve son 400 satır.
        var errHead = new List<string>();
        var errTail = new Queue<string>();
        var atlanan = 0;
        bool hataSatiriVar = false;
        p.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is null)
            {
                return;
            }

            lock (errTail)
            {
                // Günlüğün ortası kısaltılsa bile hata görüldüğü bilgisi kaybolmasın.
                hataSatiriVar |= HataAciklamasi.HataSatiri(e.Data);
                tumCikti?.Add(e.Data);
                if (errHead.Count < 200)
                {
                    errHead.Add(e.Data);
                    return;
                }

                errTail.Enqueue(e.Data);
                if (errTail.Count > 400)
                {
                    errTail.Dequeue();
                    atlanan++;
                }
            }
        };
        var enCok = 0.0;
        void Bildir(double oran)
        {
            // Kodlama bitmeden %100 gösterilmez; ilerleme geri gitmez.
            oran = Math.Clamp(oran, 0, 0.995);
            if (oran > enCok)
            {
                enCok = oran;
                onProgress?.Report(oran);
            }
        }

        p.OutputDataReceived += (_, e) =>
        {
            // -progress pipe:1 → "frame=123" (kodlanan görüntü karesi), "out_time_us=12345678" (okunan yer).
            if (e.Data is not { } line)
            {
                return;
            }

            if (toplamKare > 0)
            {
                if (line.StartsWith("frame=", StringComparison.Ordinal)
                    && long.TryParse(line.AsSpan(6), NumberStyles.Integer, CultureInfo.InvariantCulture, out var kare))
                {
                    Bildir(kare / toplamKare);
                }
            }
            else if (line.StartsWith("out_time_us=", StringComparison.Ordinal)
                     && durationSeconds > 0
                     && long.TryParse(line.AsSpan(12), NumberStyles.Integer, CultureInfo.InvariantCulture, out var us))
            {
                Bildir(us / 1_000_000.0 / durationSeconds);
            }
        };

        using var grup = MotorGrubu.Baslat(p);

        async Task Aktar()
        {
            if (girdi is null) return;
            using var hedef = p.StandardInput.BaseStream;
            try { await girdi.CopyToAsync(hedef, 262144, ct).ConfigureAwait(false); }
            catch (IOException) when (p.HasExited && p.ExitCode != 0) { }
        }
        var aktarma = Aktar();
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();

        try
        {
            await p.WaitForExitAsync(ct);
        }
        catch (OperationCanceledException)
        {
            try
            {
                p.Kill(entireProcessTree: true);
                // Kill hemen döner; ffmpeg gerçekten kapanmadan yarım dosya silinemez.
                p.WaitForExit(10_000);
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // zaten kapanmış
            }

            throw;
        }

        try { await aktarma; }
        catch (IOException) when (p.ExitCode != 0) { }
        if (p.ExitCode != 0)
        {
            string gunluk;
            List<string> son;
            lock (errTail)
            {
                var satirlar = new List<string>(errHead);
                if (atlanan > 0)
                {
                    satirlar.Add($"... ({atlanan} satır atlandı) ...");
                }

                satirlar.AddRange(errTail);
                gunluk = string.Join(Environment.NewLine, satirlar);
                son = errHead.Concat(errTail).Where(l => !string.IsNullOrWhiteSpace(l)).TakeLast(8).ToList();
            }

            var aciklama = HataAciklamasi.MotorMesaji(psi.FileName, p.ExitCode, gunluk, hataSatiriVar);
            throw new FfmpegHatasi(aciklama + Environment.NewLine + string.Join(Environment.NewLine, son), gunluk, p.ExitCode)
            {
                CalistirilanKomut = $"\"{psi.FileName}\" " + ArgsBuilder.KomutMetni(psi.ArgumentList)
            };
        }

        onProgress?.Report(1);
    }
}

/// <summary>Tek bir videoyu seçilen profilin ayarlarına göre dışa aktarır.</summary>
public static class Exporter
{
    public static string OutputPathFor(string input, string outputFolder, ExportProfile profile, string extension = ".mp4")
    {
        var govde = Path.GetFileNameWithoutExtension(input);
        string Ad(string sira)
        {
            var son = profile.FileSuffix + sira + extension;
            var uzunluk = Math.Min(govde.Length, 255 - son.Length);
            if (uzunluk < govde.Length && uzunluk > 0 && char.IsHighSurrogate(govde[uzunluk - 1])) uzunluk--;
            return govde[..uzunluk] + son;
        }
        var path = Path.Combine(outputFolder, Ad(""));
        var i = 2;
        while (File.Exists(path))
        {
            path = Path.Combine(outputFolder, Ad($"_{i}"));
            i++;
        }

        return path;
    }

    // Sabit uzunluk: çıktı adı 255 birim olsa bile hem yarım dosya hem "-hevc" bileşeni sığar.
    public static string YarimDosyaAdi(string output, string uzanti) =>
        Path.Combine(Path.GetDirectoryName(output) ?? "", $"relios-{Environment.ProcessId:x}-{Guid.NewGuid():N}.part{uzanti}");

    /// <summary>
    /// Biten yarım dosyayı çıktının adına taşır ve taşındığı adı döndürür. Çıktının adı dışa aktarmanın başında seçilir;
    /// kodlama sürerken o adla bir dosya oluştuysa (ör. programın başka bir kopyası aynı adlı videoyu önce bitirdi)
    /// üzerine yazılmaz, emek de boşa gitmez: sıradaki boş ad (<paramref name="sonrakiAd"/>: "_2", "_3" …) denenir.
    /// Dosya başka bir nedenle taşınamıyorsa hata olduğu gibi çıkar.
    /// </summary>
    public static string Yerlestir(string temp, string output, Func<string> sonrakiAd)
    {
        for (var deneme = 0; ; deneme++)
        {
            try
            {
                File.Move(temp, output, overwrite: false);
                return output;
            }
            catch (IOException) when (deneme < 100 && File.Exists(output) && File.Exists(temp))
            {
                output = sonrakiAd();
            }
        }
    }

    /// <summary>
    /// Doğrulamayı geçemeyen çıktının saklandığı yol: "&lt;çıktı&gt;.dogrulanamadi&lt;uzantı&gt;" ya da
    /// "&lt;çıktı&gt;.hedef-asildi&lt;uzantı&gt;"; <paramref name="sira"/> 2'den başlayarak "_2", "_3" … (ad alınmışsa). Ad
    /// 255 karakteri aşmaz (gövde kısaltılır).
    /// </summary>
    public static string SaklamaYolu(string output, string ek, string uzanti, int sira)
    {
        var govde = Path.GetFileNameWithoutExtension(output);
        var son = ek + (sira > 1 ? "_" + sira.ToString(CultureInfo.InvariantCulture) : string.Empty) + uzanti;
        var uzunluk = Math.Clamp(255 - son.Length, 0, govde.Length);
        if (uzunluk < govde.Length && uzunluk > 0 && char.IsHighSurrogate(govde[uzunluk - 1])) uzunluk--;
        return Path.Combine(Path.GetDirectoryName(output) ?? string.Empty, govde[..uzunluk] + son);
    }

    /// <summary>
    /// Doğrulamayı geçemeyen çıktıyı (<see cref="VideoCiktisi.Dogrula"/>) ayrı adla saklar (<see cref="SaklamaYolu"/>) ve
    /// satırda gösterilecek hatayı döndürür: ilk satırda neden ve saklanan dosyanın adı, günlükte beklenen / ölçülen
    /// değerler ve dosyanın tam yolu. Dosya taşınamazsa (izin, disk) hata yine döner, dosya silinir.
    /// </summary>
    internal static FfmpegHatasi DogrulanamayaniSakla(Exception neden, ProfilAyarlari a, string temp, string output, string uzanti,
        bool yenidenDenendi = true)
    {
        var ek = neden is BoyutAsildi ? ".hedef-asildi" : ".dogrulanamadi";
        var sira = 1;
        string Sonraki()
        {
            string yol;
            do
            {
                yol = SaklamaYolu(output, ek, uzanti, ++sira);
            }
            while (File.Exists(yol) && sira < 10000);
            return yol;
        }

        string? saklanan = null;
        try
        {
            var ilk = SaklamaYolu(output, ek, uzanti, 1);
            saklanan = Yerlestir(temp, File.Exists(ilk) ? Sonraki() : ilk, Sonraki);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // Saklanamadı: dosya silinir (finally), hata yine gösterilir.
        }

        var tr = CultureInfo.GetCultureInfo("tr-TR");
        var aciklama = neden is BoyutAsildi b
            ? yenidenDenendi
                ? string.Create(tr, $"Çıktı hedef boyutu ikinci kodlamada da aştı: {BoyutTahmini.Yaz(b.Bayt)} ({b.Bayt:N0} bayt), hedef en çok {a.Video.HedefMb} MB.")
                : string.Create(tr, $"Çıktı hedef boyutu aştı: {BoyutTahmini.Yaz(b.Bayt)} ({b.Bayt:N0} bayt), hedef en çok {a.Video.HedefMb} MB. Daha düşük bit hızıyla yeniden kodlamaya yer yok (görüntü bit hızı {VideoCiktisi.EnAzButceKbps} kb/s'nin altına iner): MB değerini artır.")
            : neden.Message;
        var yer = saklanan is null
            ? " Dosya saklanamadı."
            : " Dosya ayrı adla saklandı: " + Path.GetFileName(saklanan);
        return new FfmpegHatasi(aciklama + yer,
            "Doğrulama: " + aciklama + Environment.NewLine + (saklanan is null ? "Dosya saklanamadı (taşınamadı)." : "Saklanan dosya: " + saklanan));
    }

    /// <summary>
    /// Tanı için (programın kendisi kullanmaz; deneme aracı yazar): sesin her denemesinin ayarı ve ölçümü, ölçümün
    /// yinelenmesi.
    /// </summary>
    public static Action<string>? DenemeIzi { get; set; }

    /// <summary>
    /// Ölçer komutunu (<see cref="Esitleme.OlcumFiltresi"/> ile biten) çalıştırır, yüksekliği ve gerçek tepeyi okur.
    /// FFmpeg'in ölçeri +10 LUFS'un üstündeki blokları +10 sayar (<see cref="Esitleme.OlcerUstSiniri"/>): ses o kadar
    /// yüksek olabilecekse (gerçek tepe ve kanal sayısıyla, <see cref="Esitleme.OlcumKisilmasi"/>) ölçüm ses kısılarak
    /// yinelenir; yükseklik ve aralık ondan (kısılan kadar eklenir), gerçek tepe ilk ölçümden (0,001 hassasiyetle).
    /// <paramref name="kanal"/>: ölçülen sesin kanal sayısı (en çok).
    /// </summary>
    private static async Task<(SesOlcum? Olcum, (double Db, bool Hassas)? Tepe)> Olc(
        IReadOnlyList<string> komut, int kanal, CancellationToken ct)
    {
        var cikti = new List<string>();
        await FfmpegRunner.RunAsync(komut, 0, null, ct, cikti);
        var gunluk = string.Join('\n', cikti);
        var olcum = ArgsBuilder.OlcumOku(gunluk);
        var tepe = ArgsBuilder.TepeOku(gunluk);
        if (tepe is { } t && Esitleme.OlcumKisilmasi(t.Db, kanal) is var kis && kis > 0)
        {
            var ikinci = new List<string>();
            await FfmpegRunner.RunAsync(ArgsBuilder.OlcumuKis(komut, kis), 0, null, ct, ikinci);
            var kisik = ArgsBuilder.OlcumOku(string.Join('\n', ikinci));
            DenemeIzi?.Invoke(string.Create(CultureInfo.InvariantCulture,
                $"OLCUM_KISILDI={kis} ILK={olcum?.Yukseklik.ToString("0.000", CultureInfo.InvariantCulture) ?? "-"} KISIK={kisik?.Yukseklik.ToString("0.000", CultureInfo.InvariantCulture) ?? "-"}"));
            olcum = kisik is null ? olcum : kisik with { Yukseklik = kisik.Yukseklik + kis, Tepe = t.Db, TepeHassas = t.Hassas };
        }

        return (olcum, tepe);
    }

    /// <param name="onInfo">Kaynak incelendikten sonra kısa bilgi verir (ör. "1920×1080 · 60 fps · 9:16 kırpılıyor").</param>
    /// <param name="onEsitleme">LUFS eşitleme açıksa, bitince eşitlemenin raporu (ölçüm, karar, çıktının ölçülen yüksekliği).</param>
    /// <param name="onNot">
    /// Programın ayarlarda yaptığı her değişikliğin kısa açıklaması (kodlayıcının açamadığı ya da oynatıcıların
    /// çözemediği birleşimde en yakın çalışan ayar; ör. "AAC-LD yalnızca 22,05–48 kHz'te çalınabiliyor: 48 kHz"):
    /// baştakiler kodlama başlamadan, x264'ün açılışta reddettiği ayarın düzeltmesi olduğu anda. Satırın ipucuna yazılır.
    /// </param>
    public static async Task<string> ExportAsync(
        string input,
        string outputFolder,
        ExportProfile profile,
        ProfilAyarlari ayarlar,
        IProgress<double>? progress,
        Action<string>? onInfo,
        CancellationToken ct,
        Action<EsitlemeRaporu>? onEsitleme = null,
        Action<string>? onNot = null, string? elleSes = null, OnKontrol? onKontrol = null)
    {
        // Kodlama sürerken arayüzde ayar değişse bile bu video başladığı ayarlarla biter.
        YerelYol.Denetle(input);
        YerelYol.Denetle(outputFolder);
        if (elleSes != null) YerelYol.Denetle(elleSes);
        using var izleyici = new KaynakIzleyici(input, mesaj => UyariYaz(input, mesaj, onNot));
        var a = ayarlar.Kopya();
        MediaInfo media;
        try
        {
            media = await MediaProbe.ProbeAsync(Tools.Ffprobe, input, ct);
            if (a.Video.KareHiziModu == KareHiziModu.Kaynak || a.Video.Kodlayici == VideoKodlayici.Kopyala)
                media = await MediaProbe.SonKareyiOku(Tools.Ffprobe, input, media, ct);
            if (ArgsBuilder.KareIzgarasiGerekli(a))
            {
                bool x265 = a.Video.Kodlayici == VideoKodlayici.X265;
                if (x265 || !media.DegiskenKareHizi) onInfo?.Invoke("Kare zamanları okunuyor");
                media = await MediaProbe.KaynakZamaniniOku(Tools.Ffprobe, input, media, ct, x265);
                DenemeIzi?.Invoke(media.KaynakZamani?.Satir ?? KareIzgarasi.Okunamadi.Satir);
            }
        }
        catch (FfmpegHatasi ex)
        {
            // Okunamayan video (bozuk, yarım kopyalanmış, silinmiş): okuma komutu ve çıktısı günlüğe yazılır.
            ex.GunlukDosyasi = HataAciklamasi.GunlukYaz(input, OkumaGunlugu(ex, input, profile, a));
            throw;
        }

        if (elleSes != null && a.Ses.Kaynak != SesKaynagi.Sessiz && !File.Exists(elleSes))
            throw new FileNotFoundException("Seçilen harici ses dosyası bulunamadı: " + elleSes, elleSes);
        var ses = await ArgsBuilder.SesSecAsync(Tools.Ffprobe, a.Ses, media, input, ct, elleSes);
        try
        {
            await (onKontrol ?? new OnKontrol()).Calistir(outputFolder, a, media, ses, onInfo, onNot, ct);
        }
        catch (FfmpegHatasi ex)
        {
            ex.GunlukDosyasi = HataAciklamasi.GunlukYaz(input, GunlukMetni(ex, input, profile, media, a, ses, null, []));
            throw;
        }

        // HDR (PQ / HLG) kaynak SDR'ye çevrilir: dönüşüm tabloları dışa aktarmaya özel geçici klasöre yazılır, videonun en
        // parlak yeri ölçülür. Klasör dışa aktarma bitince (hata ya da iptalde de) silinir.
        string? hdrKlasoru = null;
        try
        {
            if (media.IsHdr && a.Video.Kodlayici != VideoKodlayici.Kopyala)
            {
                hdrKlasoru = Path.Combine(Path.GetTempPath(), "Relios Export", "hdr-" + Guid.NewGuid().ToString("N"));
                media = await HdrHazirla(input, hdrKlasoru, profile, a, media, ses, onInfo, onNot, ct);
            }

            try
            {
                return await DisaAktarAsync(input, outputFolder, profile, a, media, ses, progress, onInfo, ct, onEsitleme, onNot);
            }
            catch (BoyutAsildi ex)
            {
                var pay = VideoCiktisi.YenidenDenemePayi(a, ex.Bayt);
                onInfo?.Invoke("Boyut sınırı için daha düşük bit hızıyla yeniden kodlanıyor");
                return await DisaAktarAsync(input, outputFolder, profile, a, media, ses, progress, onInfo, ct, onEsitleme, onNot, pay);
            }
        }
        finally
        {
            if (hdrKlasoru is not null)
            {
                KlasoruSil(hdrKlasoru);
            }
        }
    }

    /// <summary>
    /// HDR kaynağın SDR'ye dönüşümünü hazırlar: dönüşüm tabloları yazılır, videonun en parlak yeri ölçülür (bütün video,
    /// yalnızca görüntü okunur; ilerlemesi satırda). Ölçülemezse 1000 nit kabul edilir.
    /// </summary>
    private static async Task<MediaInfo> HdrHazirla(
        string input,
        string klasor,
        ExportProfile profile,
        ProfilAyarlari a,
        MediaInfo media,
        SesSecimi ses,
        Action<string>? onInfo,
        Action<string>? onNot,
        CancellationToken ct)
    {
        Hdr.TablolariYaz(klasor, media);
        var komut = Hdr.OlcumKomutu(a, media, input, klasor);
        var cikti = new List<string>();
        var bilgi = Describe(media, a, ses) + " · en parlak yer ölçülüyor";
        onInfo?.Invoke(bilgi);
        IProgress<double>? ilerleme = null;
        if (onInfo is { } bildir)
        {
            ilerleme = new Progress<double>(p => bildir(bilgi + " %" + ((int)(p * 100)).ToString(CultureInfo.InvariantCulture)));
        }

        try
        {
            await FfmpegRunner.RunAsync(komut, media.DurationSeconds, ilerleme, ct, cikti, Hdr.KareSayisi(media));
        }
        catch (FfmpegHatasi ex)
        {
            // Ölçüm de hata günlüğüne yazılır (satırdaki "Günlük" düğmesi açar).
            ex.GunlukDosyasi = HataAciklamasi.GunlukYaz(input, GunlukMetni(ex, input, profile, media, a, ses, null, [komut]));
            throw;
        }

        var tepe = Hdr.TepeOku(cikti);
        var plan = new HdrPlani(klasor, tepe ?? (Hdr.VarsayilanTepeNit / Hdr.ReferansBeyaz), tepe is not null);
        DenemeIzi?.Invoke(string.Create(CultureInfo.InvariantCulture,
            $"HDR_AKTARIM={Hdr.Ad(media.HdrAktarimi)} HDR_TEPE={plan.Tepe:0.0000} HDR_NIT={plan.TepeNit:0.0} HDR_OLCULDU={plan.Olculdu} HDR_TON={plan.TonEsleme} HDR_KAREDEN={media.HdrKareden}"));
        onNot?.Invoke(Hdr.Aciklama(media, plan));
        return media with { HdrPlani = plan };
    }

    /// <summary>Geçici klasörü siler; silinemezse (bir an kilitli) sonra silinir, asıl sonucu gizlemez.</summary>
    private static void KlasoruSil(string klasor)
    {
        try
        {
            Directory.Delete(klasor, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Geçici klasör sonra silinir.
        }
    }

    /// <summary><see cref="ExportAsync"/>'in kaynak okunduktan (ve HDR dönüşümü hazırlandıktan) sonraki kısmı.</summary>
    private static async Task<string> DisaAktarAsync(
        string input,
        string outputFolder,
        ExportProfile profile,
        ProfilAyarlari a,
        MediaInfo media,
        SesSecimi ses,
        IProgress<double>? progress,
        Action<string>? onInfo,
        CancellationToken ct,
        Action<EsitlemeRaporu>? onEsitleme,
        Action<string>? onNot, double butcePayi = 1)
    {
        var uzanti = ArgsBuilder.Uzanti(a, ses);
        var output = OutputPathFor(input, outputFolder, profile, uzanti);
        var temp = YarimDosyaAdi(output, uzanti);
        await using var alan = new KodlamaAlani(temp, mesaj => UyariYaz(input, mesaj, onNot));
        try
        {
            // Klasör oluşturma izni, dosya oluşturma izninden ayrı olabilir. Ses ölçümünden önce dene.
            alan.Hazirla(a, uzanti);
        }
        catch (FfmpegHatasi ex)
        {
            ex.GunlukDosyasi = HataAciklamasi.GunlukYaz(input, GunlukMetni(ex, input, profile, media, a, ses, null, []));
            throw;
        }

        var ekler = new List<string>();
        foreach (var bastaki in Notlar(media, a, ses))
        {
            onNot?.Invoke(bastaki);
        }

        onInfo?.Invoke(Describe(media, a, ses));
        EsitlemeRaporu? rapor = null;
        SesOlcum? olcum = null;
        var duzeltme = new SesDuzeltme();
        if (ses.Tur != SesSecimTuru.Yok && (a.Ses.Esitleme || a.Ses.Sinirlayici))
        {
            // 1. geçiş: sesin yüksekliği ve gerçek tepesi ölçülür (yalnızca ses okunur, kısa sürer; kanal sayısı ve
            // örnekleme hızı çıktıdaki gibi). LUFS eşitleme açıksa karar: dokunulmaz ya da bütün ses aynı miktarda
            // (sabit kazanç) hedefe. Tepe koruması kaynağın tepesiyle başlar (sınırlayıcı açıksa ya da eşitleme sesi
            // değiştiriyorsa).
            onInfo?.Invoke(Describe(media, a, ses) + " · ses ölçülüyor");
            // Ölçüm, denemeler ve kodlama aynı süreyle (aynı adlı harici ses videonun süresine tam getirilir).
            var sesSuresi = ArgsBuilder.SesSuresi(media, ses);
            var olcumKomutu = ArgsBuilder.OlcumKomutu(a.Ses, input, ses, sesSuresi);

            // Ölçülen sesin kanal sayısı (en çok): ölçerin üst sınırı için.
            var olcumKanali = ArgsBuilder.OlcumKanali(a.Ses, ses);
            (SesOlcum? Olcum, (double Db, bool Hassas)? Tepe) kaynak;
            try
            {
                kaynak = await Olc(olcumKomutu, olcumKanali, ct);
            }
            catch (FfmpegHatasi ex)
            {
                // Ölçüm de hata günlüğüne yazılır (satırdaki "Günlük" düğmesi açar).
                ex.GunlukDosyasi = HataAciklamasi.GunlukYaz(input, GunlukMetni(ex, input, profile, media, a, ses, null, [olcumKomutu]));
                throw;
            }

            // Seviye (elle kazanç) ölçümün zincirine girmez, ölçülene eklenir: kayan noktalı zincirde kazanç doğrusaldır;
            // ölçer +10 LUFS'un üstünü saymaz, -70'in altını sessiz sayar (+30 dB'deki 10 kanallı ses 2,5 LU kısık,
            // -60 dB'deki ses sessiz ölçülüyordu).
            var seviye = a.Ses.Seviye;
            var kaynakOlcum = kaynak.Olcum is { } ko ? ko with { Yukseklik = ko.Yukseklik + seviye, Tepe = ko.Tepe + seviye } : null;
            var kaynakTepe = kaynak.Tepe?.Db + seviye;
            var hedef = a.Ses.EsitlemeHedef;
            var tavan = a.Ses.SinirlayiciTavan;
            var kayipli = Esitleme.KayipliMi(a.Ses);
            var denemeDosyasi = kayipli
                ? Path.Combine(Path.GetTempPath(), "Relios Export", "deneme-" + Guid.NewGuid().ToString("N") + ".m4a")
                : null;

            // Deneme (yalnızca ses): ses kodlamadaki zincirle ölçülür; çıktının sesi AAC ise önce AAC'ye çevrilir
            // (ölçülen, çözülen sesinki: oynatıcıların ve platformların duyduğu). Ölçülen yüksekliği ve gerçek tepeyi
            // döndürür.
            async Task<(SesOlcum? Olcum, (double Db, bool Hassas)? Tepe)> Dene(SesOlcum? o, SesDuzeltme d)
            {
                var denemeler = new List<List<string>>();
                if (denemeDosyasi is not null)
                {
                    denemeler.Add(ArgsBuilder.DenemeKodlamaKomutu(a.Ses, input, ses, sesSuresi, o, d.Telafi, denemeDosyasi,
                        d.TasmaPayi, d.Sinirla));
                    denemeler.Add(Esitleme.SonucOlcumKomutu(denemeDosyasi));
                }
                else
                {
                    denemeler.Add(ArgsBuilder.DenemeOlcumKomutu(a.Ses, input, ses, sesSuresi, o, d.Telafi, d.TasmaPayi, d.Sinirla));
                }

                try
                {
                    if (denemeDosyasi is not null)
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(denemeDosyasi)!);
                        await FfmpegRunner.RunAsync(denemeler[0], 0, null, ct);
                    }

                    var sonuc = await Olc(denemeler[^1], olcumKanali, ct);
                    DenemeIzi?.Invoke(string.Create(CultureInfo.InvariantCulture,
                        $"DENEME telafi={d.Telafi:0.00} pay={d.TasmaPayi:0.00} sinirla={d.Sinirla} olcum={(o is null ? "yok" : "var")}"
                        + $" yukseklik={sonuc.Olcum?.Yukseklik.ToString("0.000", CultureInfo.InvariantCulture) ?? "-"}"
                        + $" tepe={sonuc.Tepe?.Db.ToString("0.000", CultureInfo.InvariantCulture) ?? "-"}"));
                    return sonuc;
                }
                catch (FfmpegHatasi ex)
                {
                    ex.GunlukDosyasi = HataAciklamasi.GunlukYaz(input, GunlukMetni(ex, input, profile, media, a, ses, rapor, denemeler));
                    throw;
                }
            }

            try
            {
                // Kararın ölçümü: sesin çıktıdaki hâli. Kaynağın ölçümü kodlamadan önceki sesinkidir; AAC'de çözülen ses
                // ondan kısık olabilir (AAC tizleri keser; FDK'nin DRC ayarlarıyla çözücü sesi kısıp sıkıştırır; çok
                // düşük kesim frekansı sesin çoğunu siler), sınırlayıcı (elle yükseltmede ya da tavanı aşan tepede)
                // yüksek sesi kısar. Ses o zaman bir kez kazançsız denenir (AAC'de kodlanıp çözülür), "zaten yüksek" /
                // "hedefte" kararı çıktının gerçek yüksekliğiyle verilir. Kazanç: zincirde sınırlayıcı yoksa çıktıdaki
                // hâlinden (AAC'nin kaybı, DRC, kesim kazançla değişmez); varsa kaynağın ölçümünden (sınırlayıcının
                // kıstığı kazançla değişir, ses kısılınca hiç çalışmayabilir: kısılan ses hedefin üstünde kalıyordu),
                // gerisi denemelerle telafi edilir; kodlayıcıya giren ses tam ölçeği aşıyorsa da (elle yükseltme, kayan
                // noktalı kaynak) kaynağın ölçümünden: kazançsız denemede kodlayıcı tepeleri kırpar, kazanç değişince
                // kırpılan pay da değişir. WAV'da sınırlayıcı yoksa ölçüm zaten çıktının sesidir (aynı kanallar, aynı
                // hız). Tepe: kaynağınki (kodlayıcıya giren sesin tahmini).
                var ilk = new SesDuzeltme(Sinirla: a.Ses.Sinirlayici && kaynakTepe is { } t0 && t0 + Esitleme.TepePayi > tavan);
                (SesOlcum? Olcum, (double Db, bool Hassas)? Tepe)? ilkSonuc = null;
                if (a.Ses.Esitleme)
                {
                    var kazancOlcum = kaynakOlcum;
                    double? kararYukseklik = null;
                    var ilkSinirlayici = ArgsBuilder.SinirlayiciVar(a.Ses, null, 0, 0, ilk.Sinirla);
                    if (kaynakOlcum is not null && (kayipli || ilkSinirlayici))
                    {
                        onInfo?.Invoke(Describe(media, a, ses) + " · sesin çıktıdaki yüksekliği ölçülüyor");
                        ilkSonuc = await Dene(null, ilk);
                        if (ilkSonuc.Value.Olcum is { } cikis)
                        {
                            kararYukseklik = cikis.Yukseklik;
                            if (!ilkSinirlayici && kaynakOlcum.Tepe + Esitleme.TepePayi <= 0)
                            {
                                kazancOlcum = kaynakOlcum with { Yukseklik = cikis.Yukseklik };
                            }
                        }
                    }

                    rapor = Esitleme.KararVer(a.Ses, kazancOlcum, kararYukseklik) with { KaynakYukseklik = kaynakOlcum?.Yukseklik };
                    onInfo?.Invoke(Describe(media, a, ses, rapor));
                }

                // Ölçüm yalnızca ses yükseltilecek / kısılacaksa zincire girer (dokunulmayan sesin yüksekliği aynı kalır).
                var uygulandi = rapor is { Uygulandi: true };
                olcum = uygulandi ? rapor!.Olcum : null;

                // Tepe koruması: sınırlayıcı açıksa (ya da eşitleme sesi değiştiriyorsa: kutu kapalı olsa da) çıktının
                // gerçek tepesi tavanı aşmaz; AAC'de çözülen sesinki. AAC kodlaması ve örnekleme hızı dönüşümü tepeyi
                // biraz yükseltir (kullanıcının videolarında AAC 128 kb/s 0,1–1 dB): ses kodlanıp ölçülür, aşarsa
                // sınırlayıcı aşağı çekilip yeniden denenir. Tepesi tavanın altında kalan sese dokunulmaz (WAV'da bit bit
                // aynı).
                var koruma = a.Ses.Sinirlayici || uygulandi;
                double Kazanc(SesDuzeltme d) => uygulandi ? hedef - olcum!.Yukseklik + d.Telafi : 0;
                bool Sinirlayici(SesDuzeltme d) => ArgsBuilder.SinirlayiciVar(a.Ses, olcum, d.Telafi, d.TasmaPayi, d.Sinirla);

                // Çok kısık ses ya da hedef: ölçerin mutlak kapısı (-70 LUFS) bazı blokları saymaz, kazanç çıktının
                // seviyesinde denenip düzeltilir.
                var kisik = uygulandi && Math.Min(olcum!.Yukseklik, hedef) < Esitleme.KisikSinir;

                // Yükseklik denemesi: sınırlayıcı tepeleri kıstıkça yükseklik hedefin altında kalır; AAC tizleri kestiği
                // için yükseklik biraz düşer (kullanıcının OBS kaydında 128 kb/s'de 0,16 LU); çok kısık seste ölçer
                // sonucu kaydırır: ölçülen fark kadar telafi edilir (iki yönlü, 0,02 LU içine kadar).
                bool YukseklikDenemesi(SesDuzeltme d) => uygulandi && (kayipli || Sinirlayici(d) || kisik);

                // Kaynağın tepesi (kazançla) tavanı zaten aşıyorsa sınırlayıcı baştan zincirde (ses yükseltilmese de).
                if (koruma && kaynakTepe is { } kt && !Sinirlayici(duzeltme) && kt + Kazanc(duzeltme) + Esitleme.TepePayi > tavan)
                {
                    duzeltme = duzeltme with { Sinirla = true };
                }

                // Tepe denemesi gerekmez: ses sessiz ya da tavandan çok kısık (kodlama tepeyi olağan seste TepeDenemesiPayi kadar
                // yükseltse de tavanı aşmaz). FDK'nin DRC'si açıksa çözücü sesi yükseltebilir: her zaman denenir. Denemeye
                // girilince tepe (koruma varken) her denemede okunur: telafi kazancı artırabilir.
                var tepeDenemesi = koruma && kaynakTepe is { } kt2
                    && (kt2 + Kazanc(duzeltme) + Esitleme.TepeDenemesiPayi > tavan || Esitleme.DrcVar(a.Ses));
                double? ilkTepe = null;
                var tasma = 0.0;
                var sinir = false;
                var denendi = false;
                var denemelerBitti = false;
                var ilerlemeYok = false;
                if (tepeDenemesi || YukseklikDenemesi(duzeltme))
                {
                    // Gerekirse telafi ve sınırlayıcının tavanı düzeltilip yeniden denenir; kodlama denenmiş bir ayarla
                    // yapılır (denemeler biterse tepesi tavanın altında ölçülen ayarla).
                    var denenenler = new List<(SesDuzeltme D, double? Yukseklik, bool TepeTamam)>();
                    var noktalar = new List<YukseklikDenemesi>();
                    for (var d = 0; d < Esitleme.EnCokDeneme; d++)
                    {
                        var yukseklikDenemesi = YukseklikDenemesi(duzeltme);
                        onInfo?.Invoke(Describe(media, a, ses, rapor) + (yukseklikDenemesi
                            ? (kayipli
                                ? (Sinirlayici(duzeltme) ? " · sınırlayıcının ve AAC'nin payı ölçülüyor" : " · AAC'nin payı ölçülüyor")
                                : (Sinirlayici(duzeltme) ? " · sınırlayıcının payı ölçülüyor" : " · çıktının yüksekliği ölçülüyor"))
                            : (kayipli ? " · AAC'nin tepeye etkisi ölçülüyor" : " · tepe ölçülüyor")));

                        // Kazançsız ilk deneme kararın ölçümüyle aynı zincirse yeniden yapılmaz.
                        var denemeSonucu = ilkSonuc is { } ilkS && olcum is null && duzeltme == ilk
                            ? ilkS
                            : await Dene(olcum, duzeltme);
                        ilkSonuc = null;
                        denendi = true;
                        var tepe = koruma ? denemeSonucu.Tepe : null;
                        double? yukseklik = null;
                        if (yukseklikDenemesi)
                        {
                            if (denemeSonucu.Olcum is not { } olculen)
                            {
                                break;
                            }

                            yukseklik = olculen.Yukseklik;
                        }

                        if (koruma && tepe is null)
                        {
                            break;
                        }

                        ilkTepe ??= tepe?.Db;
                        denenenler.Add((duzeltme, yukseklik, tepe is not { } tp || Esitleme.TepeTavandaMi(tp.Db, tp.Hassas, tavan)));
                        var giris = Esitleme.GirisTepesi(kaynakTepe, Kazanc(duzeltme), Sinirlayici(duzeltme), tavan - duzeltme.TasmaPayi);

                        // Adım bütün önceki yükseklik denemeleriyle (sınırlayıcının payı değişse de: Esitleme.TelafiAdimi).
                        var (yeni, sinirda, gorulen) = Esitleme.DenemeAdimi(
                            duzeltme, tasma, yukseklik, hedef, tepe?.Db, tepe?.Hassas ?? false, tavan, giris, noktalar);
                        tasma = gorulen;
                        if (yukseklikDenemesi)
                        {
                            // Telafi sınırına bir kez gelindiyse (gereken telafi 6 dB'yi aştı) sonra hedefe yakın bir ayar
                            // seçilse de sınır görüldü: hedefe ulaşılamadıysa nedeni budur.
                            sinir |= sinirda;
                        }

                        if (yukseklik is { } yk)
                        {
                            noktalar.Add(new YukseklikDenemesi(duzeltme.Telafi, duzeltme.TasmaPayi, yk));
                        }

                        if (yeni is null)
                        {
                            // Hedefe gelinmeden durduysa (telafi sınırında değil): hedefin iki yanındaki denemeler arasında
                            // 0,01 dB kaldı, daha yakın ayar yok.
                            ilerlemeYok = yukseklik is { } yd && Math.Abs(yd - hedef) > Esitleme.KayipliPayi && !sinirda;
                            break;
                        }

                        duzeltme = yeni;
                        if (rapor is not null)
                        {
                            rapor = rapor with { Telafi = duzeltme.Telafi, TelafiSiniri = sinir, Kayipli = kayipli, TasmaPayi = duzeltme.TasmaPayi };
                        }
                    }

                    // Kodlama denenmiş bir ayarla: son deneme tamamsa (tepe tavanın altında, yükseklik hedefte) o; değilse
                    // (denemeler bitti, hedefe gelinemedi) tepesi tavanın altında ölçülen denemelerden hedefe en yakını
                    // (yükseklik denenmediyse sınırlayıcıyı en az kısanı); hiçbiri değilse telafi sabit, yalnızca
                    // sınırlayıcı aşağı çekilerek denenir.
                    if (koruma && denenenler.Count > 0)
                    {
                        var son = denenenler[^1];
                        var sonuDenendi = son.D == duzeltme;
                        denemelerBitti = !sonuDenendi;
                        // Hedefe en yakını; yükseklikleri 0,02 LU içinde eşit olanlardan sese en az kazanç ekleyeni (sınırlayıcı
                        // doyduysa daha fazla kazanç yüksekliği artırmaz, tepeleri daha çok ezer).
                        var uygun = denenenler.Where(x => x.TepeTamam)
                            .OrderBy(x => x.Yukseklik is { } y ? Math.Round(Math.Abs(y - hedef) / Esitleme.KayipliPayi) : 0)
                            .ThenBy(x => x.Yukseklik is null ? 0 : Math.Abs(x.D.Telafi))
                            .ThenBy(x => x.D.TasmaPayi)
                            .ToList();

                        // Son deneme hedefte ve tepesi tavanın altındaysa kodlama onunla.
                        var sonTamam = sonuDenendi && son.TepeTamam
                            && (son.Yukseklik is not { } sy || Math.Abs(sy - hedef) <= Esitleme.KayipliPayi);
                        if (sonTamam)
                        {
                            sinir = false;
                        }
                        else if (uygun.Count > 0)
                        {
                            duzeltme = uygun[0].D;
                        }
                        else if (!sonuDenendi)
                        {
                            for (var d = 0; d < Esitleme.EnCokDeneme; d++)
                            {
                                onInfo?.Invoke(Describe(media, a, ses, rapor) + (kayipli ? " · AAC'nin tepeye etkisi ölçülüyor" : " · tepe ölçülüyor"));
                                if ((await Dene(olcum, duzeltme)).Tepe is not { } tepe)
                                {
                                    break;
                                }

                                var giris = Esitleme.GirisTepesi(kaynakTepe, Kazanc(duzeltme), Sinirlayici(duzeltme), tavan - duzeltme.TasmaPayi);
                                var (yeni, _, gorulen) = Esitleme.DenemeAdimi(duzeltme, tasma, null, hedef, tepe.Db, tepe.Hassas, tavan, giris);
                                tasma = gorulen;
                                if (yeni is null)
                                {
                                    break;
                                }

                                duzeltme = yeni;
                            }
                        }
                    }
                }

                // Sınırlayıcıyı tepe koruması mı koydu (yoksa zincirde olmayacaktı: ses yükseltilmiyor ya da tepe aşmıyordu).
                var sinirlayici = Sinirlayici(duzeltme);
                var tepeZorla = sinirlayici && !ArgsBuilder.SinirlayiciVar(a.Ses, olcum, duzeltme.Telafi);
                if (rapor is null && (tepeZorla || duzeltme.TasmaPayi > 0))
                {
                    // Eşitleme kapalı: yalnızca tepe koruması çalıştı, satıra ve ipucuna yazılsın.
                    rapor = new EsitlemeRaporu(EsitlemeKarari.Kapali, kaynakOlcum, hedef, tavan);
                }

                if (rapor is not null)
                {
                    rapor = rapor with
                    {
                        Telafi = duzeltme.Telafi,
                        TelafiSiniri = sinir,
                        DenemelerBitti = denemelerBitti,
                        YakinAyarYok = ilerlemeYok,
                        Kayipli = kayipli && denendi,
                        TasmaPayi = duzeltme.TasmaPayi,
                        Tasma = tasma,
                        TepeZorla = tepeZorla,
                        IlkTepe = ilkTepe,
                        SinirlayiciCalisti = sinirlayici,
                        KisikOlcum = kisik && denendi,
                    };
                    onInfo?.Invoke(Describe(media, a, ses, rapor));
                }
            }
            finally
            {
                if (denemeDosyasi is not null)
                {
                    DeleteQuietly(denemeDosyasi);
                }
            }
        }

        var hazirVideo = alan.HazirVideo;
        var gecis = alan.GecisKlasoru == null ? null : Path.Combine(alan.GecisKlasoru, "gecis");
        KomutPlani Plan() => ArgsBuilder.Olustur(a, media, input, ses, temp, gecis, olcum,
            duzeltme.Telafi, duzeltme.TasmaPayi, duzeltme.Sinirla, hazirVideo);
        var plan = new KomutPlani([], uzanti);
        try
        {
            var kbps = VideoCiktisi.Butce(a, media, ses, butcePayi);
            plan = Plan();
            if (hazirVideo is not null)
            {
                onInfo?.Invoke(a.Video.KodlayiciOzeti);
                var motor = Path.Combine(Tools.Folder, "hevc.exe");
                if (!File.Exists(motor)) throw new FileNotFoundException("HEVC motoru eksik.", motor);
                var bildirim = progress is null ? null : new Progress<double>(p => progress.Report(p * 0.9));
                await VideoCiktisi.HevcYaz(a, media, input, hazirVideo, kbps, motor, bildirim, ct, alan.GecisKlasoru);
            }
            var n = plan.Gecisler.Count;
            var duzeltmeler = 0;
            for (var i = 0; i < n; i++)
            {
                var basla = (double)i / n;
                var ilerleme = progress is null ? null : new Progress<double>(p => progress.Report(hazirVideo is null ? basla + p / n : 0.9 + 0.1 * p));
                try
                {
                    // Tanı için (deneme aracı yazar): kodlamanın gerçek komutu (HDR'de ölçülen tepe ve tabloların yeriyle).
                    DenemeIzi?.Invoke("KODLAMA_KOMUTU=" + ArgsBuilder.KomutMetni(plan.Gecisler[i]));
                    await FfmpegRunner.RunAsync(plan.Gecisler[i], media.DurationSeconds, ilerleme, ct, toplamKare: ToplamKare(media, a));
                }
                catch (FfmpegHatasi ex) when (duzeltmeler < EnCokX264Duzeltmesi)
                {
                    // x264 açılışta reddettiyse ve ayar düzeltilebiliyorsa (çok düşük 2 / 3 geçiş bit hızı, matrisle
                    // olanaksız QP sınırı): x264'ün söylediği değerle bu geçiş (ve sonrakiler) yeniden. Bellek yetmediyse
                    // (iş parçacığı / önden bakış azaltıldı) bütün geçişler baştan: geçişler aynı ayarlarla kodlanmalı.
                    if (ArgsBuilder.X264Duzelt(ex.Gunluk, a, coktu: ex.Coktu) is not { } duzeltmeNotu)
                    {
                        throw;
                    }

                    duzeltmeler++;
                    ekler.Add(duzeltmeNotu);
                    onNot?.Invoke(duzeltmeNotu);
                    onInfo?.Invoke(Describe(media, a, ses, rapor, ekler));
                    plan = Plan();
                    i = ArgsBuilder.BellekYetmedi(ex.Gunluk) ? -1 : i - 1;
                }
            }

            string dogrulama;
            try
            {
                dogrulama = await VideoCiktisi.Dogrula(temp, a, media, ses, ct);
            }
            catch (Exception ex) when (ex is InvalidDataException
                                       || (ex is BoyutAsildi b && (butcePayi < 1 || !VideoCiktisi.YenidenDenenebilir(a, media, ses, b.Bayt))))
            {
                // Tam yazılmış, okunabilen ama doğrulamayı geçemeyen çıktı (ya da hedef boyutu ikinci kodlamada da aşan, ya
                // da ilk kodlamada aşan ama ikinci kodlamanın görüntü bütçesi 32 kb/s'nin altına inecek olan: 0.23.9)
                // silinmez: ayrı adla saklanır, satır hatalı olur, günlükte beklenen / ölçülen değerler ve dosyanın yeri yazar.
                // Yarım kalan ya da iptal edilen dosya yine silinir (finally). İlk kodlamada aşılan boyut: daha düşük bit
                // hızıyla yeniden kodlanır (ExportAsync).
                ct.ThrowIfCancellationRequested();
                throw DogrulanamayaniSakla(ex, a, temp, output, uzanti, yenidenDenendi: butcePayi < 1);
            }

            ct.ThrowIfCancellationRequested();
            onNot?.Invoke(dogrulama);
            output = Yerlestir(temp, output, () => OutputPathFor(input, outputFolder, profile, uzanti));
            progress?.Report(1);
        }
        catch (FfmpegHatasi ex)
        {
            ex.GunlukDosyasi = HataAciklamasi.GunlukYaz(input, GunlukMetni(ex, input, profile, media, a, ses, rapor, plan.Gecisler));
            throw;
        }
        finally
        {
            DeleteQuietly(temp);
        }

        if (rapor is { Uygulandi: true } or { TepeZorla: true } or { TasmaPayi: > 0 })
        {
            // Ses değiştirildiyse (eşitleme ya da tepe koruması) sonucu: çıktının sesi bir kez daha ölçülür (yalnızca ses
            // okunur). Ölçülemese de video hazırdır.
            onInfo?.Invoke(Describe(media, a, ses, rapor, ekler) + " · çıktının sesi ölçülüyor");
            try
            {
                if ((await Olc(Esitleme.SonucOlcumKomutu(output), ArgsBuilder.OlcumKanali(a.Ses, ses), ct)).Olcum is { } sonuc)
                {
                    rapor = rapor with { SonucYukseklik = sonuc.Yukseklik, SonucTepe = sonuc.Tepe };
                }
            }
            catch (Exception ex) when (ex is FfmpegHatasi or OperationCanceledException or InvalidOperationException
                                           or System.ComponentModel.Win32Exception)
            {
                // Sonuç yazılmaz; çıktı dosyası tamamdır.
            }
        }

        if (rapor is not null)
        {
            onEsitleme?.Invoke(rapor);
        }

        return output;
    }

    /// <summary>
    /// Çıktının tahmini görüntü karesi sayısı (ilerleme çubuğu için): görüntünün süresi × çıktının kare hızı; görüntü izinin
    /// süresi bilinmiyorsa dosyanınki. Bilinmiyorsa 0 (ilerleme ffmpeg'in zamanından).
    /// </summary>
    public static double ToplamKare(MediaInfo media, ProfilAyarlari a)
    {
        var sure = media.VideoSuresi > 0 ? media.VideoSuresi : media.DurationSeconds;
        return sure > 0 ? Math.Max(1, Math.Round(sure * ArgsBuilder.CiktiKareHizi(a, media))) : 0;
    }

    /// <summary>x264'ün açılışta reddettiği ayar en çok bu kadar kez düzeltilip yeniden denenir.</summary>
    public const int EnCokX264Duzeltmesi = 8;

    /// <summary>Hata günlüğünün içeriği: kaynak, bilgi, açıklama, komutlar, ffmpeg çıktısı ve ayarlar.</summary>
    private static string GunlukMetni(
        FfmpegHatasi ex,
        string input,
        ExportProfile profile,
        MediaInfo media,
        ProfilAyarlari a,
        SesSecimi ses,
        EsitlemeRaporu? rapor,
        IReadOnlyList<IReadOnlyList<string>> komutlar)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Relios Export · hata günlüğü · " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
        sb.AppendLine("Kaynak : " + input);
        sb.AppendLine("Profil : " + profile.DisplayName);
        sb.AppendLine("Bilgi  : " + Describe(media, a, ses, rapor));
        sb.AppendLine("Açıklama: " + ex.Message);
        sb.AppendLine();
        if (komutlar.Count == 0 && ex.CalistirilanKomut is { } komut)
        {
            sb.AppendLine("Komut 1/1: " + komut);
        }
        for (var i = 0; i < komutlar.Count; i++)
        {
            sb.AppendLine($"Komut {i + 1}/{komutlar.Count}: \"{Tools.Ffmpeg}\" " + ArgsBuilder.KomutMetni(komutlar[i]));
        }

        sb.AppendLine();
        sb.AppendLine("----- ffmpeg çıktısı -----");
        sb.AppendLine(ex.Gunluk);
        sb.AppendLine();
        sb.AppendLine("----- ayarlar -----");
        sb.AppendLine(AyarDosyasi.Yaz(a));
        return sb.ToString();
    }

    /// <summary>Video okunamadığında (kodlamadan önce) günlük: okuma komutu ve ffprobe çıktısı.</summary>
    private static string OkumaGunlugu(FfmpegHatasi ex, string input, ExportProfile profile, ProfilAyarlari a)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Relios Export · hata günlüğü · " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
        sb.AppendLine("Kaynak : " + input);
        sb.AppendLine("Profil : " + profile.DisplayName);
        sb.AppendLine("Açıklama: " + ex.Message);
        sb.AppendLine();
        sb.AppendLine($"Komut 1/1: \"{Tools.Ffprobe}\" " + ArgsBuilder.KomutMetni(MediaProbe.ProbeArgumanlari(input)));
        sb.AppendLine();
        sb.AppendLine("----- ffprobe çıktısı -----");
        sb.AppendLine(ex.Gunluk);
        sb.AppendLine();
        sb.AppendLine("----- ayarlar -----");
        sb.AppendLine(AyarDosyasi.Yaz(a));
        return sb.ToString();
    }

    internal static void UyariYaz(string input, string mesaj, Action<string>? onNot)
    {
        var gunluk = HataAciklamasi.GunlukYaz(input, input + Environment.NewLine + mesaj);
        onNot?.Invoke("Uyarı: " + mesaj + (gunluk == null ? "" : " · Günlük: " + gunluk));
    }

    public static string HevcAraKlasoru(string yarimDosya, string uzanti) => yarimDosya[..^uzanti.Length] + "-hevc";

    internal static async Task<bool> AraKlasoruSil(string klasor, int deneme = 10, bool? istatistik = null)
    {
        for (int i = 0; i < deneme; i++)
        {
            try
            {
                if ((File.GetAttributes(klasor) & FileAttributes.ReparsePoint) != 0) return false;
                var dosyalar = Directory.GetFileSystemEntries(klasor);
                if (dosyalar.Any(d => !KodlamaAlani.BilinenDosya(Path.GetFileName(d)) ||
                        (istatistik != true && Path.GetFileName(d).StartsWith("gecis-", StringComparison.Ordinal)) ||
                        (istatistik == true && Path.GetFileName(d) == "hevc.mp4") ||
                        (File.GetAttributes(d) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)) return false;
                foreach (var dosya in dosyalar) File.Delete(dosya);
                Directory.Delete(klasor);
                return true;
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return true; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (i + 1 < deneme) await Task.Delay(200);
            }
        }
        return false;
    }

    /// <summary>
    /// Yarım kalan geçici dosyayı siler. Dosya bir an kilitli kalırsa birkaç kez dener;
    /// silinemese bile asıl sonucu (iptal / hata) gizlemez.
    /// </summary>
    private static void DeleteQuietly(string path)
    {
        for (var i = 0; i < 10 && File.Exists(path); i++)
        {
            try
            {
                File.Delete(path);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(200);
            }
        }
    }

    /// <summary>
    /// Programın bu kaynakta ayarlarda yaptığı değişiklikler (kodlayıcının açamadığı ya da oynatıcıların çözemediği
    /// birleşimde en yakın çalışan ayar), görüntü önce: ör. "Main profilde kayıpsız yok: CRF 1", "geçmeli 4:2:0'da
    /// yükseklik 4'ün katı: 1350 → 1348", "AAC-LD yalnızca 22,05–48 kHz'te çalınabiliyor: 48 kHz".
    /// </summary>
    public static List<string> Notlar(MediaInfo media, ProfilAyarlari a, SesSecimi ses)
    {
        var notlar = new List<string>();
        if (a.Video.Kodlayici != VideoKodlayici.Kopyala && Hdr.DolbyVisionNotu(media) is { } dv)
        {
            notlar.Add(dv);
        }

        if (ArgsBuilder.X264KayipsizNotu(a, media) is { } kayipsiz)
        {
            // Kayıpsız yalnızca High 4:4:4'te; profil her ayarın önüne geçer.
            notlar.Add(kayipsiz);
        }

        if (ArgsBuilder.YukseklikNotu(a, media) is { } yukseklik)
        {
            notlar.Add(yukseklik);
        }

        if (ArgsBuilder.KisitliIntraNotu(a, media) is { } kisitli)
        {
            notlar.Add(kisitli);
        }

        if (ArgsBuilder.AramaAraligiNotu(a, media) is { } arama)
        {
            notlar.Add(arama);
        }

        if (ArgsBuilder.FdkKarari(a.Ses, ses)?.Not is { } fdk)
        {
            // Ör. "FDK AAC LC 48 kHz stereo sesi en çok 576 kb/s kodlar", "HE-AAC v2 yalnızca stereo sesi kodlar: ...".
            notlar.Add(fdk);
        }

        return notlar;
    }

    /// <summary>
    /// Kaynağın kısa Türkçe özeti: çözünürlük, kare hızı, kırpma, hangi sesin kullanılacağı ve programın ayarlarda yaptığı
    /// değişiklikler (<see cref="Notlar"/>; <paramref name="ekler"/>: kodlarken yapılanlar, ör. x264'ün düzeltmesi).
    /// </summary>
    public static string Describe(
        MediaInfo media, ProfilAyarlari a, SesSecimi ses, EsitlemeRaporu? esitleme = null, IReadOnlyList<string>? ekler = null)
    {
        var tr = CultureInfo.GetCultureInfo("tr-TR");
        var text = $"{media.DisplayWidth}×{media.DisplayHeight}";
        if (media.FrameRate > 0)
        {
            text += " · " + media.FrameRate.ToString("0.##", tr) + " fps";
        }

        if (a.Video.Kodlayici != VideoKodlayici.Kopyala && ArgsBuilder.KirpilacakMi(a, media))
        {
            text += " · kırpılıyor";
        }

        if (media.IsHdr && a.Video.Kodlayici != VideoKodlayici.Kopyala)
        {
            // HDR kaynak SDR'ye (BT.709) çevrilir: "HDR (HLG) → SDR".
            text += " · " + Hdr.BilgiMetni(media);
        }

        if (a.Video.Kodlayici != VideoKodlayici.Kopyala && Hdr.DolbyVisionNotu(media) is { } dv)
        {
            text += " · " + dv;
        }

        if (a.Video.Kodlayici != VideoKodlayici.Kopyala && a.AnahtarKare.Birim != AralikBirimi.Kare)
        {
            // Kare hızına göre hesaplanan anahtar kare aralığı (ör. 60 fps'te GOP 100 / 51).
            var (g, m) = AnahtarKareHesabi.Aralik(a.AnahtarKare, ArgsBuilder.CiktiKareHizi(a, media));
            if (g is { } enBuyuk)
            {
                text += " · GOP " + enBuyuk + (m is { } enKucuk ? " / " + enKucuk : string.Empty);
            }
        }

        var nvenc = a.Video.Kodlayici == VideoKodlayici.Nvenc;
        if (a.Video.Kodlayici is (VideoKodlayici.X264 or VideoKodlayici.Nvenc) && (nvenc ? a.Video.Nvenc.Seviye : a.Video.X264.Seviye) == ArgsBuilder.Kaynak)
        {
            // Kaynağın seviyesi çıktının bit hızına / tamponuna / boyutuna yetmiyorsa yükseltilir (NVENC aşan
            // seviyeyle kodlamayı hiç başlatmaz; x264 başlatır ama dosya yazdığı seviyeye uymazdı).
            var kaynakSeviye = ArgsBuilder.SeviyeCoz(ArgsBuilder.Kaynak, media);
            var seviye = nvenc ? ArgsBuilder.NvencSeviyesi(a, media) : ArgsBuilder.X264Seviyesi(a, media);
            if (kaynakSeviye.Length > 0 && seviye != kaynakSeviye)
            {
                text += $" · seviye {kaynakSeviye} → {seviye}";
            }
        }

        if (ArgsBuilder.X264KayipsizNotu(a, media) is { } kayipsiz)
        {
            // Ör. "Main profilde kayıpsız yok: CRF 1" (kayıpsız yalnızca High 4:4:4'te; profil her ayarın önüne geçer).
            text += " · " + kayipsiz;
        }

        if (ArgsBuilder.YukseklikNotu(a, media) is { } yukseklik)
        {
            text += " · " + yukseklik;
        }

        if (ArgsBuilder.KisitliIntraNotu(a, media) is { } kisitli)
        {
            text += " · " + kisitli;
        }

        if (ArgsBuilder.AramaAraligiNotu(a, media) is { } arama)
        {
            text += " · " + arama;
        }

        foreach (var ek in ekler ?? [])
        {
            text += " · " + ek;
        }

        text += " · Ses: " + ses.Aciklama;
        if (ArgsBuilder.FdkKarari(a.Ses, ses)?.Not is { } fdk)
        {
            // Ör. "FDK AAC LC 48 kHz stereo sesi en çok 576 kb/s kodlar", "HE-AAC v2 yalnızca stereo sesi kodlar: ...".
            text += " · " + fdk;
        }

        if (esitleme is not null)
        {
            // Ör. "-21,3 → -14 LUFS (yalnızca yükseltilir)", "-9,2 LUFS · zaten yüksek, dokunulmuyor"
            text += " · " + esitleme.BilgiMetni;
        }

        return text;
    }
}
