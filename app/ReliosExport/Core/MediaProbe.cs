using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace ReliosExport.Core;

/// <summary>Kaynaktaki bir ses akışı (bilgi için).</summary>
public sealed record SesAkisi(int Indeks, string Codec, int OrnekHizi, int Kanal, int? BitDerinligi, int? BitHizi)
{
    /// <summary>Kanal düzeni (ffprobe adı: "stereo", "5.1(side)", "quad"...); bilinmiyorsa null.</summary>
    public string? Duzen { get; init; }
    public double Sure { get; init; }

    /// <summary>Ör. "PCM 16 bit · 44,1 kHz · 2 kanal".</summary>
    public string Ozet
    {
        get
        {
            var codec = Codec.StartsWith("pcm_", StringComparison.Ordinal) ? "PCM" : Codec.ToUpperInvariant();
            var parts = new List<string> { codec };
            if (BitDerinligi is { } b && b > 0)
            {
                parts.Add(b + " bit");
            }

            if (OrnekHizi > 0)
            {
                parts.Add(ReliosExport.Core.Ayarlar.Bicim.Khz(OrnekHizi));
            }

            if (Kanal > 0)
            {
                parts.Add(Kanal == 1 ? "mono" : Kanal == 2 ? "stereo" : Kanal + " kanal");
            }

            return string.Join(" · ", parts);
        }
    }
}

/// <summary>ffprobe ile okunan kaynak video bilgisi.</summary>
public sealed record MediaInfo(
    int Width,
    int Height,
    int SarNum,
    int SarDen,
    int Rotation,
    double DurationSeconds,
    bool HasAudio,
    double FrameRate,
    string? ColorSpace,
    string? ColorTransfer,
    string? ColorRange)
{
    /// <summary>Kaynak video codec'i (ffprobe adı: h264, hevc, av1, prores...).</summary>
    public string? KareOrani { get; init; }
    public int? VideoKbps { get; init; }
    public string? VideoCodec { get; init; }

    /// <summary>Kaynak videonun profili (ffprobe adı: "High", "Main", "Constrained Baseline"...).</summary>
    public string? VideoProfil { get; init; }

    /// <summary>Kaynak videonun seviyesi (ffprobe: H.264'te 40 = 4.0, 42 = 4.2, 9 = 1b).</summary>
    public int? VideoSeviye { get; init; }

    /// <summary>Kaynak videonun piksel biçimi (ffprobe adı: yuv420p, yuv420p10le, yuvj420p...); işlemcide çözülünce kareler bu biçimde gelir.</summary>
    public string? PikselBicimi { get; init; }

    /// <summary>
    /// Video izinin süresi (sn): ffprobe'un akış süresi, yoksa Matroska / WebM "DURATION" etiketi; bilinmiyorsa 0
    /// (o zaman dosyanın süresi kullanılır). Aynı adlı harici ses bu süreye tam getirilir.
    /// </summary>
    public double VideoSuresi { get; init; }
    public double VideoBaslangici { get; init; }
    public double VideoSunumSonu { get; init; }
    internal double DosyaBaslangici { get; init; }
    internal uint IzKimligi { get; init; }
    internal bool EtikettenSure { get; init; }
    internal bool IzSonuFarkli { get; init; }
    public bool DegiskenKareHizi { get; init; }
    internal double? SonKareZamani { get; init; }

    /// <summary>Matroska / WebM "DURATION" etiketinin kendisi (sn; <see cref="EtikettenSure"/>); yoksa 0.</summary>
    internal double EtiketSuresi { get; init; }

    /// <summary>Görüntü izinin başlangıcı (ffprobe'un akış start_time'ı, dosyanın başı çıkarılmadan; sn).</summary>
    internal double AkisBaslangici { get; init; }

    /// <summary>
    /// Kaynak kare hızında görüntünün zaman çizgisi (<see cref="KareIzgarasi"/>; dışa aktarmada
    /// <see cref="MediaProbe.KaynakZamaniniOku"/> okur); okunmadıysa null.
    /// </summary>
    public KaynakZamani? KaynakZamani { get; init; }

    /// <summary>
    /// Kaynak kare hızında kaynağın zamanları korunur mu (passthrough; değilse kareler kaynağın kare hızı ızgarasına oturur):
    /// değişken kare hızı (ortalama ≠ r) ya da zaman çizgisinde ızgaraya oturmayan kareler. Dışa aktarma zaman çizgisini her
    /// zaman okur (okunamazsa korunur: <see cref="KareIzgarasi.Okunamadi"/>); okunmadığı yerde (satırdaki tahmin, komut
    /// önizlemesi) yalnızca değişken kare hızı sayılır (0.23.8'deki gibi).
    /// </summary>
    public bool KaynakZamaniKorunur => DegiskenKareHizi || KaynakZamani is { Korunur: true };

    /// <summary>Kaynaktaki ses akışları (ilki çıktıda "videonun sesi" olarak kullanılır).</summary>
    public IReadOnlyList<SesAkisi> SesAkislari { get; init; } = [];

    /// <summary>Kaynakta renk matrisi etiketi yoksa true (ffprobe "unknown" ya da hiç yazmaz).</summary>
    public bool ColorSpaceUnknown => ColorSpace is null or "" or "unknown" or "unspecified" or "reserved";

    /// <summary>Kaynağın renk primerleri (ffprobe adı: bt709, bt2020, smpte432...); yoksa null.</summary>
    public string? ColorPrimaries { get; init; }

    /// <summary>HDR aktarımı (PQ / HLG; <see cref="ColorTransfer"/>'dan).</summary>
    public HdrAktarim HdrAktarimi => Hdr.AktarimCoz(ColorTransfer);

    /// <summary>HDR (PQ / HLG) kaynak mı: program SDR'ye çevirir (<see cref="Hdr"/>).</summary>
    public bool IsHdr => HdrAktarimi != HdrAktarim.Yok;

    /// <summary>
    /// Aktarım karelerden okundu: akışın bilgisi (VUI) SDR (ör. "bt2020-10") diyor, kareler HLG (H.265'in "alternative
    /// transfer characteristics" SEI'si: yayın ve bazı kameralar HLG'yi böyle işaretler).
    /// </summary>
    public bool HdrKareden { get; init; }

    /// <summary>Dolby Vision profili (yapılandırma kaydından, ör. 8 = iPhone HDR); Dolby Vision yoksa null.</summary>
    public int? DolbyVisionProfili { get; init; }

    /// <summary>HDR dönüşümü için dışa aktarmada hazırlanan bilgi (tablolar, ölçülen tepe); hazırlanmadıysa null.</summary>
    public HdrPlani? HdrPlani { get; init; }

    /// <summary>Döndürme uygulandıktan sonraki görüntü genişliği (piksel).</summary>
    public int DisplayWidth => Rotation is 90 or 270 ? GorunurYukseklik : GorunurGenislik;
    private int GorunurGenislik => Width - KirpilanGenislik;
    internal int KirpilanGenislik { get; init; }
    private int GorunurYukseklik => Height - KirpilanYukseklik;
    internal int KirpilanYukseklik { get; init; }
    internal bool KaredenPikselOrani { get; init; }

    /// <summary>Döndürme uygulandıktan sonraki görüntü yüksekliği (piksel).</summary>
    public int DisplayHeight => Rotation is 90 or 270 ? GorunurGenislik : GorunurYukseklik;

    public double Sar => SarDen == 0 || SarNum == 0 ? 1.0 : (double)SarNum / SarDen;
}

public static class MediaProbe
{
    /// <summary>
    /// Videoyu okur. Okunamazsa (bozuk, yarım kopyalanmış, silinmiş dosya) <see cref="FfmpegHatasi"/>: Türkçe açıklama
    /// (<see cref="HataAciklamasi"/>) + ffprobe'un son satırları; tam çıktısı hata günlüğüne yazılır.
    /// </summary>
    public static async Task<MediaInfo> ProbeAsync(string ffprobePath, string inputPath, CancellationToken ct)
    {
        YerelYol.Denetle(inputPath);
        var info = Parse(await RunProbeAsync(ffprobePath, ProbeArgumanlari(inputPath), ct));
        if (info.IzKimligi != 0) info = Mp4Sunumu.Oku(inputPath, info);
        if (info.EtikettenSure && Math.Abs(info.AkisBaslangici) > 0.0005)
        {
            info = await EtiketSuresiniCoz(ffprobePath, inputPath, info, ct);
        }

        if (info.KaredenPikselOrani || KareRengiGerekir(info))
        {
            // Akış HDR demiyor ama 10 bit / BT.2020: aktarım kareden okunur (H.265'in ATC SEI'si yalnızca karelerde).
            try
            {
                info = KareRengiUygula(info, await RunProbeAsync(ffprobePath, KareArgumanlari(inputPath), ct));
            }
            catch (Exception ex) when (ex is FfmpegHatasi or JsonException or InvalidOperationException)
            {
                // Kare okunamadıysa akışın bilgisi kalır.
            }
        }

        return info;
    }

    /// <summary>Okuma komutunun bağımsız değişkenleri (hata günlüğünde de yazar).</summary>
    public static IReadOnlyList<string> ProbeArgumanlari(string inputPath) =>
        ["-v", "error", "-print_format", "json", "-show_format", "-show_streams", inputPath];

    /// <summary>İlk karelerin renk bilgisi (ilk 10 paket çözülür).</summary>
    public static IReadOnlyList<string> KareArgumanlari(string inputPath) =>
    [
        "-v", "error", "-select_streams", "V:0", "-read_intervals", "%+#10",
        "-show_entries", "frame=sample_aspect_ratio,color_transfer,color_primaries,color_space,color_range", "-print_format", "json", inputPath,
    ];

    /// <summary>
    /// Akış HDR demiyor ama kaynak HDR olabilir (10 / 12 / 16 bit, BT.2020 primerleri ya da BT.2020 aktarımı): kareye bakılır.
    /// 8 bit BT.709 kaynakta (OBS kaydı, telefonların SDR videosu, TikTok) bakılmaz.
    /// </summary>
    public static bool KareRengiGerekir(MediaInfo m)
    {
        if (m.IsHdr)
        {
            return false;
        }

        var p = m.PikselBicimi ?? string.Empty;
        var yuksekBit = p.Contains("10", StringComparison.Ordinal) || p.Contains("12", StringComparison.Ordinal)
                        || p.Contains("16", StringComparison.Ordinal) || p.StartsWith("p01", StringComparison.Ordinal);
        return yuksekBit || Bilinmiyor(m.ColorPrimaries) || Bilinmiyor(m.ColorTransfer) || m.ColorPrimaries is "bt2020" || m.ColorTransfer is "bt2020-10" or "bt2020-12";
    }

    /// <summary>
    /// Kare bilgisi HDR diyorsa (PQ / HLG) aktarım ondan; primer, matris ve aralık akışta yoksa onlar da. Değilse değişmez.
    /// </summary>
    public static MediaInfo KareRengiUygula(MediaInfo m, string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("frames", out var kareler) || kareler.ValueKind != JsonValueKind.Array)
        {
            return m;
        }

        foreach (var k in kareler.EnumerateArray())
        {
            string? Tamamla(string? akis, string alan)
            {
                var deger = ReadString(k, alan);
                return Bilinmiyor(akis) && !Bilinmiyor(deger) ? deger : akis;
            }
            if (m.KaredenPikselOrani && ReadString(k, "sample_aspect_ratio") is { } oran
                && TryRatio(oran, out var pay, out var payda))
                m = m with { SarNum = pay, SarDen = payda, KaredenPikselOrani = false };
            var aktarim = ReadString(k, "color_transfer");
            var hdr = Hdr.AktarimCoz(aktarim) != HdrAktarim.Yok;
            m = m with
            {
                ColorTransfer = hdr ? aktarim : Tamamla(m.ColorTransfer, "color_transfer"),
                HdrKareden = hdr,
                ColorPrimaries = Tamamla(m.ColorPrimaries, "color_primaries"),
                ColorSpace = Tamamla(m.ColorSpace, "color_space"),
                ColorRange = Tamamla(m.ColorRange, "color_range"),
            };
            if (hdr) break;
        }
        return m;
    }

    private static bool Bilinmiyor(string? s) => s is null or "" or "unknown" or "unspecified" or "reserved";

    /// <summary>ffprobe çıkış kodu 0 değilse fırlatılan hata: Türkçe açıklama ilk satırda, ardından son 8 satır.</summary>
    public static FfmpegHatasi OkumaHatasi(string stderr, int kod, string motor = "ffprobe")
    {
        var cikti = stderr.Trim();
        // Okuyucu -v error ile çağrılır, dolayısıyla boş olmayan her satır hata bildirir.
        var aciklama = HataAciklamasi.MotorMesaji(motor, kod, cikti, cikti.Length != 0,
            $"Video dosyası okunamadı (kod {kod}).");
        var son = cikti.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => !string.IsNullOrWhiteSpace(l)).TakeLast(8);
        return new FfmpegHatasi(aciklama + Environment.NewLine + string.Join(Environment.NewLine, son), cikti, kod);
    }

    internal static async Task<string> RunProbeAsync(string ffprobePath, IReadOnlyList<string> argumanlar, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(ffprobePath)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            // ffprobe her zaman UTF-8 yazar (Türkçe karakterli dosya adları için).
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8,
        };
        foreach (var a in argumanlar)
        {
            psi.ArgumentList.Add(a);
        }

        using var p = new Process { StartInfo = psi };
        using var grup = MotorGrubu.Baslat(p);
        var stdoutTask = p.StandardOutput.ReadToEndAsync(ct);
        var stderrTask = p.StandardError.ReadToEndAsync(ct);
        try { await p.WaitForExitAsync(ct); }
        catch (OperationCanceledException)
        {
            if (!p.HasExited) p.Kill(entireProcessTree: true);
            await p.WaitForExitAsync();
            throw;
        }
        var json = await stdoutTask;
        var err = await stderrTask;
        if (p.ExitCode != 0)
        {
            throw OkumaHatasi(err, p.ExitCode, psi.FileName);
        }

        return json;
    }

    public static MediaInfo Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        JsonElement? video = null;
        var sesler = new List<SesAkisi>();
        foreach (var s in root.GetProperty("streams").EnumerateArray())
        {
            var type = s.TryGetProperty("codec_type", out var t) ? t.GetString() : null;
            if (type == "video" && video is null && !IsAttachedPicture(s))
            {
                video = s;
            }
            else if (type == "audio")
            {
                sesler.Add(ReadAudio(s));
            }
        }

        var hasAudio = sesler.Count > 0;

        if (video is not { } v)
        {
            throw new InvalidOperationException("Dosyada video akışı yok.");
        }

        var w = v.GetProperty("width").GetInt32();
        var h = v.GetProperty("height").GetInt32();
        var oranBiliniyor = TryRatio(ReadString(v, "sample_aspect_ratio"), out var sn, out var sd);
        var (gorunurW, gorunurH) = GorunurAlan(v, w, h);
        var rotation = ReadRotation(v);
        var duration = ReadDuration(root, v);
        var fps = ReadFrameRate(v);
        root.TryGetProperty("format", out var format);
        double dosyaBas = format.ValueKind == JsonValueKind.Object ? Sayi(format, "start_time") : 0;
        double akisBas = Sayi(v, "start_time");
        double bas = Math.Max(0, akisBas - dosyaBas);
        double sure = ReadStreamDuration(v, out var etiketten, out var etiket);
        var nominal = Oran(ReadString(v, "r_frame_rate"));
        var kimlik = ReadString(v, "id");
        uint iz = 0;
        if (format.ValueKind == JsonValueKind.Object && ReadString(format, "format_name")?.Split(',').Contains("mov") == true
            && kimlik?.StartsWith("0x", StringComparison.OrdinalIgnoreCase) == true)
            uint.TryParse(kimlik[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out iz);
        return new MediaInfo(
            w, h, sn, sd, rotation, duration, hasAudio, fps,
            ReadString(v, "color_space"),
            ReadString(v, "color_transfer"),
            ReadString(v, "color_range"))
        {
            KirpilanGenislik = w - gorunurW,
            KirpilanYukseklik = h - gorunurH,
            KaredenPikselOrani = !oranBiliniyor,
            SesAkislari = sesler,
            KareOrani = new[] { ReadString(v, "avg_frame_rate"), ReadString(v, "r_frame_rate") }
                .FirstOrDefault(x => x?.Split('/') is [var n, var d] && int.TryParse(n, out var u) && u > 0 && int.TryParse(d, out var b) && b > 0),
            VideoKbps = int.TryParse(ReadString(v, "bit_rate"), out var bps) && bps >= 1000 ? bps / 1000 : null,
            ColorPrimaries = ReadString(v, "color_primaries"),
            DolbyVisionProfili = ReadDolbyVision(v),
            VideoCodec = ReadString(v, "codec_name"),
            VideoProfil = ReadString(v, "profile"),
            PikselBicimi = ReadString(v, "pix_fmt"),
            VideoSuresi = sure,
            VideoBaslangici = bas,
            DosyaBaslangici = dosyaBas,
            IzKimligi = iz,
            EtikettenSure = etiketten,
            EtiketSuresi = etiket,
            AkisBaslangici = akisBas,
            VideoSunumSonu = sure > 0 ? bas + sure : 0,
            DegiskenKareHizi = nominal > 0 && fps > 0 && Math.Abs(nominal - fps) > fps * 0.005,
            VideoSeviye = v.TryGetProperty("level", out var lv) && lv.ValueKind == JsonValueKind.Number && lv.TryGetInt32(out var l) && l > 0
                ? l
                : null,
        };
    }

    /// <summary>Yalnızca ses içeren bir dosyayı (ör. aynı adlı WAV) okur; ses yoksa null.</summary>
    public static async Task<SesAkisi?> ProbeAudioAsync(string ffprobePath, string path, CancellationToken ct)
    {
        YerelYol.Denetle(path);
        var json = await RunProbeAsync(ffprobePath, ProbeArgumanlari(path), ct);
        using var doc = JsonDocument.Parse(json);
        foreach (var s in doc.RootElement.GetProperty("streams").EnumerateArray())
        {
            if (s.TryGetProperty("codec_type", out var t) && t.GetString() == "audio")
            {
                var sure = ReadStreamDuration(s, out _);
                return ReadAudio(s) with { Sure = sure > 0 ? sure : ReadDuration(doc.RootElement, s) };
            }
        }

        return null;
    }

    private static SesAkisi ReadAudio(JsonElement s)
    {
        static int Int(JsonElement e, string key)
        {
            if (!e.TryGetProperty(key, out var v))
            {
                return 0;
            }

            if (v.ValueKind == JsonValueKind.Number)
            {
                return v.TryGetInt32(out var n) ? n : 0;
            }

            return v.ValueKind == JsonValueKind.String
                && int.TryParse(v.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var m)
                    ? m
                    : 0;
        }

        var bits = Int(s, "bits_per_raw_sample");
        if (bits == 0)
        {
            bits = Int(s, "bits_per_sample");
        }

        var bitRate = Int(s, "bit_rate");
        var duzen = ReadString(s, "channel_layout");
        return new SesAkisi(
            Int(s, "index"),
            ReadString(s, "codec_name") ?? "?",
            Int(s, "sample_rate"),
            Int(s, "channels"),
            bits > 0 ? bits : null,
            bitRate > 0 ? bitRate : null)
        {
            Duzen = string.IsNullOrWhiteSpace(duzen) ? null : duzen,
            Sure = ReadStreamDuration(s, out _),
        };
    }

    private static bool IsAttachedPicture(JsonElement s) =>
        s.TryGetProperty("disposition", out var d)
        && (IsSet(d, "attached_pic") || IsSet(d, "timed_thumbnails") || IsSet(d, "still_image"));

    private static bool IsSet(JsonElement disposition, string key) =>
        disposition.TryGetProperty(key, out var flag) && flag.GetInt32() == 1;

    private static bool TryRatio(string? value, out int numerator, out int denominator)
    {
        if (value?.Split(':') is [var n, var d] && int.TryParse(n, out numerator)
            && int.TryParse(d, out denominator) && numerator > 0 && denominator > 0)
            return true;
        numerator = denominator = 1;
        return false;
    }

    // FFmpeg, MOV clean aperture kenarlarını filtrelerden ve otomatik döndürmeden önce uygular.
    private static (int Width, int Height) GorunurAlan(JsonElement video, int width, int height)
    {
        if (video.TryGetProperty("side_data_list", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in list.EnumerateArray())
            {
                if (ReadString(item, "side_data_type") != "Frame Cropping") continue;
                int Edge(string name) => item.TryGetProperty(name, out var n) && n.TryGetInt32(out var v) ? v : 0;
                int left = Edge("crop_left"), right = Edge("crop_right"), top = Edge("crop_top"), bottom = Edge("crop_bottom");
                if (left >= 0 && right >= 0 && top >= 0 && bottom >= 0 &&
                    (long)left + right < width && (long)top + bottom < height)
                    return (width - left - right, height - top - bottom);
            }
        }
        return (width, height);
    }

    /// <summary>Dolby Vision yapılandırma kaydının profili ("DOVI configuration record", dv_profile); yoksa null.</summary>
    private static int? ReadDolbyVision(JsonElement v)
    {
        if (!v.TryGetProperty("side_data_list", out var sdl) || sdl.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var sd in sdl.EnumerateArray())
        {
            if (sd.ValueKind == JsonValueKind.Object && sd.TryGetProperty("dv_profile", out var p)
                && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out var profil))
            {
                return profil;
            }
        }

        return null;
    }

    private static int ReadRotation(JsonElement v)
    {
        double? rot = null;
        if (v.TryGetProperty("side_data_list", out var sdl))
        {
            foreach (var sd in sdl.EnumerateArray())
            {
                if (sd.TryGetProperty("rotation", out var r) && r.TryGetDouble(out var val))
                {
                    rot = val;
                }
            }
        }

        if (rot is null
            && v.TryGetProperty("tags", out var tags)
            && tags.TryGetProperty("rotate", out var rt)
            && double.TryParse(rt.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var tv))
        {
            rot = tv;
        }

        var deg = (int)Math.Round(rot ?? 0) % 360;
        if (deg < 0)
        {
            deg += 360;
        }

        return deg;
    }

    private static string? ReadString(JsonElement v, string key) =>
        v.TryGetProperty(key, out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;

    /// <summary>Ortalama kare hızı (ör. 60, 29.97); okunamazsa 0. Yalnızca bilgi için gösterilir.</summary>
    private static double Sayi(JsonElement v, string key) =>
        double.TryParse(ReadString(v, key), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d) ? d : 0;

    private static double Oran(string? text) =>
        text?.Split('/') is [var a, var b] && long.TryParse(a, out var n) && long.TryParse(b, out var d) && n > 0 && d > 0
            ? n / (double)d : 0;

    internal static async Task<MediaInfo> SonKareyiOku(string ffprobe, string yol, MediaInfo m, CancellationToken ct)
    {
        if (!(m.EtikettenSure || m.DegiskenKareHizi || m.IzSonuFarkli) || m.VideoSunumSonu <= 0) return m;
        var bas = Math.Max(m.DosyaBaslangici, m.DosyaBaslangici + m.VideoSunumSonu - 2);
        if (await SonPaketZamani(ffprobe, yol, bas, m.DosyaBaslangici + m.VideoSunumSonu + 2, ct) is { } son)
        {
            double sn = son - m.DosyaBaslangici;
            if (sn >= 0 && sn < m.VideoSunumSonu) return m with { SonKareZamani = sn };
        }

        return m;
    }

    /// <summary>
    /// Matroska / WebM "DURATION" etiketi geç (ya da erken) başlayan görüntü izinde iki türlü yazılır: FFmpeg izin zaman
    /// çizgisindeki bitişini, mkvmerge izin uzunluğunu yazar (11 Aralık 2026, Fable). Son karenin başlangıcı (paketlerden)
    /// bitişten önce olmalı: FFmpeg'in yorumu buna uyuyorsa o (0.23.8'deki gibi), uymuyor ama mkvmerge'ünkü uyuyorsa o;
    /// ikisi de uymuyorsa ya da son kare okunamazsa değişmez. Yalnızca süreyi düzeltir (son karenin zamanı
    /// <see cref="SonKareyiOku"/>'nun işi).
    /// </summary>
    private static async Task<MediaInfo> EtiketSuresiniCoz(string ffprobe, string yol, MediaInfo m, CancellationToken ct)
    {
        var (mutlak, goreli) = EtiketBitisleri(m);
        return EtiketSuresiniSec(m, await SonPaketZamani(ffprobe, yol, m.DosyaBaslangici + Math.Min(mutlak, goreli) - 2,
            m.DosyaBaslangici + Math.Max(mutlak, goreli) + 2, ct));
    }

    /// <summary>"DURATION"ın iki yorumunda izin bitişi (sn, dosyanın başından): FFmpeg'inki (mutlak) ve mkvmerge'ünkü (göreli).</summary>
    private static (double Mutlak, double Goreli) EtiketBitisleri(MediaInfo m) =>
        (m.EtiketSuresi - m.DosyaBaslangici, m.AkisBaslangici - m.DosyaBaslangici + m.EtiketSuresi);

    /// <summary>
    /// <see cref="EtiketSuresiniCoz"/>'un kararı: <paramref name="sonPaket"/> en geç paketin gösterim zamanı (sn, dosyanın
    /// zaman çizgisinde; okunamadıysa null).
    /// </summary>
    internal static MediaInfo EtiketSuresiniSec(MediaInfo m, double? sonPaket)
    {
        if (sonPaket is not { } son || !m.EtikettenSure)
        {
            return m;
        }

        var (mutlak, goreli) = EtiketBitisleri(m);
        var sn = son - m.DosyaBaslangici;
        if (sn < mutlak - 0.0005 || sn >= goreli - 0.0005)
        {
            return m;
        }

        return m with { VideoSuresi = m.EtiketSuresi, VideoSunumSonu = m.VideoBaslangici + m.EtiketSuresi };
    }

    /// <summary>
    /// Görüntü izinin verilen aralıktaki (sn, dosyanın zaman çizgisinde) en geç paketinin gösterim zamanı (sn); okunamazsa
    /// null. Yalnızca paketler okunur (çözme yok).
    /// </summary>
    private static async Task<double?> SonPaketZamani(string ffprobe, string yol, double bas, double son, CancellationToken ct)
    {
        try
        {
            var json = await RunProbeAsync(ffprobe, ["-v", "error", "-select_streams", "V:0", "-read_intervals",
                bas.ToString("0.######", CultureInfo.InvariantCulture) + "%" + son.ToString("0.######", CultureInfo.InvariantCulture),
                "-show_entries", "packet=pts:stream=time_base", "-of", "json", yol], ct);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("packets", out var paketler)
                || paketler.ValueKind != JsonValueKind.Array || !root.TryGetProperty("streams", out var izler)
                || izler.ValueKind != JsonValueKind.Array || izler.GetArrayLength() == 0 || izler[0].ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            double taban = Oran(ReadString(izler[0], "time_base"));
            long? enGec = null;
            foreach (var p in paketler.EnumerateArray())
            {
                if (p.ValueKind == JsonValueKind.Object && p.TryGetProperty("pts", out var pts) && pts.ValueKind == JsonValueKind.Number
                    && pts.TryGetInt64(out var t) && (!enGec.HasValue || t > enGec))
                {
                    enGec = t;
                }
            }

            return enGec.HasValue && taban > 0 ? enGec.Value * taban : null;
        }
        catch (Exception ex) when (ex is FfmpegHatasi or JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    /// Izgara kararı için gerekiyorsa paketleri tara. Değişken olduğu bilinen kaynakta tarama gerekmez.
    /// Yalnızca zamanları korunan x265 işinde ek olarak çözülen karelerin hızlarını oku.
    /// </summary>
    public static async Task<MediaInfo> KaynakZamaniniOku(string ffprobe, string yol, MediaInfo m, CancellationToken ct, bool x265 = false)
    {
        var karar = m.DegiskenKareHizi ? KareIzgarasi.Degisken : KareIzgarasi.Okunamadi;
        try
        {
            if (!m.DegiskenKareHizi)
                karar = KareIzgarasi.Karar(await RunProbeAsync(ffprobe, KareIzgarasi.Argumanlar(yol), ct));
            if (x265 && karar.Korunur && karar.Ayrinti != "kesintili kap")
                karar = KareIzgarasi.KareHizlariniEkle(karar, await RunProbeAsync(ffprobe, KareIzgarasi.KareArgumanlari(yol), ct));
        }
        catch (FfmpegHatasi) { } // Karar korunur. Hız okunamadıysa motorun tahmini kullanılır.
        return m with { KaynakZamani = karar };
    }

    private static double ReadFrameRate(JsonElement v)
    {
        foreach (var key in new[] { "avg_frame_rate", "r_frame_rate" })
        {
            if (v.TryGetProperty(key, out var r) && r.GetString() is { } text)
            {
                var parts = text.Split('/');
                if (parts.Length == 2
                    && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var num)
                    && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var den)
                    && num > 0 && den > 0)
                {
                    return num / den;
                }
            }
        }

        return 0;
    }

    private static double ReadDuration(JsonElement root, JsonElement v)
    {
        static double Read(JsonElement e) =>
            e.TryGetProperty("duration", out var d)
            && double.TryParse(d.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var val)
                ? val
                : 0;

        var fromFormat = root.TryGetProperty("format", out var f) ? Read(f) : 0;
        return fromFormat > 0 ? fromFormat : Read(v);
    }

    /// <summary>
    /// Akışın kendi süresi (sn): "duration" alanı (MP4, MOV, AVI…) ya da Matroska / WebM'in "DURATION" etiketi
    /// ("00:00:25.042000000"); ikisi de yoksa 0.
    /// </summary>
    private static double ReadStreamDuration(JsonElement s, out bool etiketten) => ReadStreamDuration(s, out etiketten, out _);

    private static double ReadStreamDuration(JsonElement s, out bool etiketten, out double etiket)
    {
        etiketten = false;
        etiket = 0;
        if (s.TryGetProperty("duration", out var d) && d.ValueKind == JsonValueKind.String
            && double.TryParse(d.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var sn)
            && double.IsFinite(sn) && sn > 0)
        {
            return sn;
        }

        if (!s.TryGetProperty("tags", out var tags) || tags.ValueKind != JsonValueKind.Object)
        {
            return 0;
        }

        foreach (var t in tags.EnumerateObject())
        {
            // "DURATION" ya da dile göre "DURATION-eng".
            if (!t.Name.StartsWith("DURATION", StringComparison.OrdinalIgnoreCase)
                || t.Value.ValueKind != JsonValueKind.String
                || t.Value.GetString()?.Split(':') is not [var sa, var dk, var sn2]
                || !int.TryParse(sa, NumberStyles.Integer, CultureInfo.InvariantCulture, out var saat)
                || !int.TryParse(dk, NumberStyles.Integer, CultureInfo.InvariantCulture, out var dakika)
                || !double.TryParse(sn2, NumberStyles.Float, CultureInfo.InvariantCulture, out var saniye))
            {
                continue;
            }

            var toplam = (saat * 3600.0) + (dakika * 60.0) + saniye;
            if (double.IsFinite(toplam) && toplam > 0)
            {
                // FFmpeg'in yazdığı Matroska DURATION zaman çizgisindeki bitiştir; mkvmerge'ün yazdığı izin uzunluğu
                // (geç başlayan izde ikisi ayrışır: MediaProbe.EtiketSuresiniCoz son karenin zamanıyla karar verir).
                etiketten = true;
                etiket = toplam;
                return Math.Max(0, toplam - Sayi(s, "start_time"));
            }
        }

        return 0;
    }
}
