using System.Globalization;
using System.Numerics;
using System.Text.Json;

namespace ReliosExport.Core;

/// <summary>
/// Kaynak kare hızında görüntünün zaman çizgisinin kararı (<see cref="KareIzgarasi"/>): kaynağın zamanları korunur mu,
/// yoksa kareler kaynağın kare hızı ızgarasına mı oturur. <paramref name="Ayrinti"/>: korunuyorsa nedeni, ızgarada kare
/// hızı ve kare sayısı ("30000/1001 KARE=240"). <paramref name="KareHizi"/>: ızgaranın kare hızı (FFmpeg'in kodlayıcıya
/// verdiği; kaynağın zamanları korunuyorsa 0).
/// </summary>
public sealed record KaynakZamani(bool Korunur, string Ayrinti, double KareHizi = 0)
{
    /// <summary>Tanı satırı (Smoke ve deneme aracı yazar; tools/kare_izgarasi.py aynı satırı üretir).</summary>
    public string Satir => Korunur
        ? "KAYNAK_ZAMANI=korunur NEDEN=" + Ayrinti
        : "KAYNAK_ZAMANI=izgara KARE_HIZI=" + Ayrinti;

    /// <summary>
    /// Kaynağın zamanları korunuyorsa karelerin çoğunun kare hızı ("30000/1001"; <see cref="KareIzgarasi.KareHizlariniEkle"/>):
    /// x265'e CRF modunda bu verilir (<see cref="HevcSecenekleri.KaynakKareHizi"/>). Izgarada ya da hesaplanamadıysa null (x265,
    /// FFmpeg'in tahminini kullanır: 0.24.0'ın ilk hâli).
    /// </summary>
    public string? TipikKareHizi { get; init; }
    /// <summary>Bit bütçesi için çözülen kare sayısı / görüntü süresi. Standart hıza yuvarlanmaz.</summary>
    public string? OrtalamaKareHizi { get; init; }

    /// <summary>Tanı satırı ("TIPIK_KARE_HIZI=30/1", yoksa "-"; tools/kare_izgarasi.py --tipik aynı satırı üretir).</summary>
    public string TipikSatir => "TIPIK_KARE_HIZI=" + (TipikKareHizi ?? "-");
}

/// <summary>
/// Kaynak kare hızında (x264, NVENC, HEVC) görüntünün zaman çizgisi. 11 Aralık 2026'da Claude, Fable ve Codex'in anlaştığı
/// ölçüt (0.23.9; bağımsız eşi tools/kare_izgarasi.py, tam kesirle):
/// <para>
/// FFmpeg 9'da MOV / MP4 çıktıda kip seçilmezse kip "vfr"dir (0.17.1'in tek geçişi): her kare
/// x = (pts + kayma) · taban · r yuvasına yuvarlanır (kayma = -format.start_time, FFmpeg'in ts_offset'i; r = kaynağın
/// kare hızı, av_guess_frame_rate). Kareler o yuvalarda kalır: çıktının kare hızı sabittir. Ama iki kare aynı yuvaya
/// düşerse FFmpeg birini atar ya da kaydırır, kareler ızgaraya dağınıksa yarım kareye kadar oynar (0.23.5'in düzelttiği
/// hata). Bu yüzden ızgara yalnızca şu kaynakta seçilir; değilse kaynağın zamanları olduğu gibi korunur
/// (passthrough + -enc_time_base filter; 0.23.5):
/// </para>
/// <list type="bullet">
/// <item>kap zaman kesintisine izin vermiyor (mpegts, mpeg, flv, ogg …: FFmpeg zamanları kendisi düzeltebilir);</item>
/// <item>taban, r ve ortalama kare hızı biliniyor, |ortalama − r| ≤ %0,5;</item>
/// <item>her paketin gösterim zamanı var (atılan "D" paketler sayılmaz), kod çözme sırasında zaman geri gitmiyor;</item>
/// <item>sunum sırasında yuvalar kesin artıyor, hiçbiri eksi değil, hiçbir kare iki yuvanın ortasında değil (FFmpeg'in
/// yuvarlama hassasiyeti içinde);</item>
/// <item>yuvadan sapmaların yayılımı en çok yarım kare: max(d) − min(d) ≤ 0,5 (d = x − yuva; Fable).</item>
/// </list>
/// <para>
/// Izgarada çıktı 0.17.1'inkiyle aynı kipte kodlanır (bütün geçişlerde açıkça "-fps_mode:v vfr"). FFmpeg 6.1.1'de 41 kaynakta
/// ızgara denendi: kare sayısı ve sıra aynı, zamanlar tam yuva / r (MOV'un düzenleme listesi başlangıcı milisaniyeye yuvarlar).
/// </para>
/// </summary>
public static class KareIzgarasi
{
    /// <summary>Zaman kesintisine izin veren kaplar (FFmpeg 9.0.3'te AVFMT_TS_DISCONT bayraklı okuyucular).</summary>
    private static readonly HashSet<string> KesintiliKaplar = new(StringComparer.OrdinalIgnoreCase)
    {
        "mpegts", "mpegtsraw", "mpeg", "flv", "live_flv", "hls", "m4v", "ogg", "dhav", "dvdvideo", "ty", "rcwt",
    };

    /// <summary>Okunamayan ya da beklenmeyen tarama: kaynağın zamanları korunur (güvenli taraf).</summary>
    public static KaynakZamani Okunamadi { get; } = new(true, "zamanlar okunamadı");

    /// <summary>ffprobe'un bağımsız değişkenleri: görüntü izinin bütün paketlerinin zamanları, taban, kare hızları, kap.</summary>
    public static IReadOnlyList<string> Argumanlar(string yol) =>
    [
        "-v", "error", "-select_streams", "V:0", "-show_entries",
        "packet=pts,dts,flags:stream=time_base,r_frame_rate,avg_frame_rate:format=start_time,format_name",
        "-of", "json", yol,
    ];

    /// <summary>Değişken kare hızlı kaynak (ortalama ≠ r; <see cref="MediaInfo.DegiskenKareHizi"/>): zamanları korunur.</summary>
    public static KaynakZamani Degisken { get; } = new(true, "değişken kare hızı");

    /// <summary>
    /// ffprobe'un JSON çıktısından karar (<see cref="Argumanlar"/>). Beklenmeyen çıktıda kaynağın zamanları korunur.
    /// <paramref name="degiskenKareHizi"/>: kaynak değişken kare hızlı (ortalama ≠ r): karar taramadan önce verilmiştir
    /// (zamanları korunur). x265 için hızlar ayrıca çözülmüş karelerden hesaplanır.
    /// </summary>
    public static KaynakZamani Karar(string json, bool degiskenKareHizi = false)
    {
        var varsayilan = degiskenKareHizi ? Degisken : Okunamadi;
        try
        {
            using var doc = JsonDocument.Parse(json);
            return degiskenKareHizi ? Degisken : Karar(doc.RootElement);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException or OverflowException
                                       or KeyNotFoundException or ArgumentException)
        {
            return varsayilan;
        }
    }

    /// <summary>Tipik kare hızında pencere: bu kadar ardışık sunum aralığı (tek bir yakın kare çifti hızı belirlemez).</summary>
    public const int TipikPencere = 8;

    /// <summary>Tipik kare hızının üst sınırı (dahil değil): üstünde hesap kuşkulu sayılır (null: FFmpeg'in tahmini kalır).</summary>
    public const int TipikEnCok = 1000;

    /// <summary>Tipik kare hızı bunlardan birine ‰5'ten yakınsa o yazılır (ör. milisaniyeye yuvarlı 29,97 → 30000/1001).</summary>
    private static readonly (long Pay, long Payda)[] StandartHizlar =
    [
        (10, 1), (12, 1), (15, 1), (20, 1), (24000, 1001), (24, 1), (25, 1), (30000, 1001), (30, 1), (48000, 1001), (48, 1),
        (50, 1), (60000, 1001), (60, 1), (72, 1), (90, 1), (96, 1), (100, 1), (120000, 1001), (120, 1), (144, 1), (240, 1),
    ];

    internal static IReadOnlyList<string> KareArgumanlari(string yol) =>
    [
        "-v", "error", "-threads", "auto", "-select_streams", "V:0", "-show_entries",
        "frame=pts,duration:stream=time_base,duration_ts:format=format_name", "-of", "json", yol,
    ];

    // Alan çiftleri ve görünmeyen referanslar nedeniyle bir paket bir sunum karesi olmayabilir.
    // Izgara kararını değiştirmeden yalnızca çözülen kareleri say. İlk kareden önceki sessizlik süreye girmez.
    internal static KaynakZamani KareHizlariniEkle(KaynakZamani karar, string json)
    {
        if (!karar.Korunur || karar.Ayrinti is "kesintili kap" or "zaman geri gidiyor" or "zaman damgası eksik" or "zamanlar okunamadı")
            return karar;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("format", out var format) && Metin(format, "format_name") is { } bicim
                && bicim.Split(',').Any(KesintiliKaplar.Contains)) return karar;

            var izler = root.GetProperty("streams");
            if (izler.GetArrayLength() != 1 || Kesir(Metin(izler[0], "time_base")) is not { } tb) return karar;
            var kareler = root.GetProperty("frames");
            var zamanlar = new List<long>(kareler.GetArrayLength());
            long? sonSure = null;
            foreach (var kare in kareler.EnumerateArray())
            {
                if (Tam(kare, "pts") is not { } pts || zamanlar.Count > 0 && pts <= zamanlar[^1]) return karar;
                zamanlar.Add(pts);
                sonSure = Tam(kare, "duration");
            }
            if (zamanlar.Count < 2) return karar;

            var aralik = (Int128)zamanlar[^1] - zamanlar[0];
            Int128 sure = sonSure is > 0 ? aralik + sonSure.Value : Tam(izler[0], "duration_ts") ?? 0;
            var ortalama = sure > aralik ? HizKesri((Int128)zamanlar.Count * tb.Payda, checked(sure * tb.Pay)) : null;
            return karar with { TipikKareHizi = TipikKareHizi(zamanlar, tb), OrtalamaKareHizi = ortalama };
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException or OverflowException
                                       or KeyNotFoundException or ArgumentException) { return karar; }
    }

    /// <summary>Karelerin çoğunun hızı. Sayılar sunum sırasında, taban birimindedir.</summary>
    internal static string? TipikKareHizi(List<long> zamanlar, (long Pay, long Payda) tb)
    {
        if (zamanlar.Count < 2)
        {
            return null;
        }

        // Kararlı bölümleri ayır. Aynı hızdaki 16/17 ms gibi komşu süreler tek bölüm.
        // Uzun boşluğu veya bölüm sınırını aşan bir pencere sahte bir hız üretmesin.
        int n = zamanlar.Count - 1;
        var bolumler = new List<(Int128 Sure, long Adet, int Agirlik)>();
        int agirlik = 0;
        for (int bas = 0; bas < n;)
        {
            int son = bas + 1;
            Int128 az = (Int128)zamanlar[son] - zamanlar[bas], cok = az;
            while (son < n)
            {
                Int128 sure = (Int128)zamanlar[son + 1] - zamanlar[son];
                az = Int128.Min(az, sure);
                cok = Int128.Max(cok, sure);
                if (cok - az > Int128.Max(az >= 3 ? 1 : 0, az / 20)) break;
                son++;
            }

            int adet = son - bas;
            if (adet >= (n < 2 * TipikPencere ? 2 : TipikPencere))
            {
                // Bölümün iki yarısı arasındaki çok sayıda uzun farkı birleştir.
                // Böylece ilk/son ms yuvarlaması 30 ile 30000/1001 seçimini tek başına belirlemez.
                int adim = adet < 8 ? adet : adet / 4 * 2;
                Int128 toplam = 0;
                for (int i = bas; i + adim <= son; i++)
                    toplam += (Int128)zamanlar[i + adim] - zamanlar[i];
                // Her aralık başındaki kareyi temsil eder. Son karenin ardından aralık yoktur.
                int kare = adet + (son == n ? 1 : 0);
                bolumler.Add((toplam, (long)adim * (adet - adim + 1), kare));
                agirlik += kare;
            }
            bas = son;
        }

        Int128 pay, payda;
        if (agirlik > 0 && agirlik * 2 >= n)
        {
            bolumler.Sort((a, b) => (a.Sure * b.Adet).CompareTo(b.Sure * a.Adet));
            int orta = agirlik / 2;
            int j = 0;
            while (orta >= bolumler[j].Agirlik) orta -= bolumler[j++].Agirlik;
            var secim = bolumler[j];
            pay = (Int128)secim.Adet * tb.Payda;
            payda = secim.Sure * tb.Pay;
        }
        else
        {
            // Düzenli kare düşmesi (ör. her beşte bir) veya sürekli titreşim: etkin hız.
            int k = Math.Min(TipikPencere, n);
            var sureler = new List<Int128>();
            for (int i = 0; i + k <= n; i++)
            {
                Int128 sure = (Int128)zamanlar[i + k] - zamanlar[i];
                if (sure > 0) sureler.Add(sure);
            }
            if (sureler.Count == 0) return null;
            sureler.Sort();
            pay = (Int128)k * tb.Payda;
            payda = sureler[sureler.Count / 2] * tb.Pay;
        }
        if (payda <= 0) return null;
        if (pay < payda)
        {
            return "1/1";
        }

        if (pay >= payda * TipikEnCok)
        {
            return null;
        }

        (long Pay, long Payda)? enYakin = null;
        Int128 enAzFark = 0;
        foreach (var s in StandartHizlar)
        {
            // |pay/payda - s.Pay/s.Payda| <= s.Pay/s.Payda · 0,005  ⇔  |pay·s.Payda - s.Pay·payda| · 200 <= s.Pay·payda
            Int128 fark = Int128.Abs(pay * s.Payda - (Int128)s.Pay * payda);
            if (fark * 200 > (Int128)s.Pay * payda)
            {
                continue;
            }

            // Payda ortak, çarpmada yok et.
            if (enYakin is null || fark * enYakin.Value.Payda < enAzFark * s.Payda)
            {
                enYakin = s;
                enAzFark = fark;
            }
        }

        if (enYakin is { } standart)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{standart.Pay}/{standart.Payda}");
        }

        return HizKesri(pay, payda);
    }

    private static string? HizKesri(Int128 pay, Int128 payda)
    {
        if (pay <= 0 || payda <= 0 || pay / payda >= TipikEnCok) return null;
        var bolen = Ebob(pay, payda);
        pay /= bolen;
        payda /= bolen;
        if (pay > int.MaxValue || payda > int.MaxValue)
        {
            // x265 kare hızını 32 bitlik pay / payda olarak okur: 1/1000 hassasiyete yuvarlanır.
            pay = Yuvarla(pay * 1000, payda);
            if (pay == 0) return null;
            payda = 1000;
            bolen = Ebob(pay, payda);
            pay /= bolen;
            payda /= bolen;
        }

        return string.Create(CultureInfo.InvariantCulture, $"{(long)pay}/{(long)payda}");
    }

    private static Int128 Ebob(Int128 a, Int128 b)
    {
        while (b != 0)
        {
            (a, b) = (b, a % b);
        }

        return Int128.Abs(a);
    }

    private static KaynakZamani Karar(JsonElement root)
    {
        static KaynakZamani Koru(string neden) => new(true, neden);

        string? bicim = null;
        string? baslangic = null;
        if (root.TryGetProperty("format", out var format) && format.ValueKind == JsonValueKind.Object)
        {
            bicim = Metin(format, "format_name");
            baslangic = Metin(format, "start_time");
        }

        if (bicim is not null && bicim.Split(',').Any(KesintiliKaplar.Contains))
        {
            return Koru("kesintili kap");
        }

        if (!root.TryGetProperty("streams", out var izler) || izler.ValueKind != JsonValueKind.Array || izler.GetArrayLength() != 1
            || izler[0].ValueKind != JsonValueKind.Object)
        {
            return Koru("görüntü izi yok");
        }

        var iz = izler[0];
        if (Kesir(Metin(iz, "time_base")) is not { } tb || Kesir(Metin(iz, "r_frame_rate")) is not { } r
            || Kesir(Metin(iz, "avg_frame_rate")) is not { } ort)
        {
            return Koru("kare hızı bilinmiyor");
        }

        // |r - ort| > ort * 0,005 (tam kesirle; MediaInfo.DegiskenKareHizi ile aynı sınır).
        var fark = Int128.Abs((Int128)r.Pay * ort.Payda - (Int128)ort.Pay * r.Payda);
        if (fark * 1000 > (Int128)ort.Pay * r.Payda * 5)
        {
            return Koru("değişken kare hızı");
        }

        // av_guess_frame_rate: r_frame_rate; ortalama < 70 ve r > 210 ise ortalama.
        var fr = ort.Pay < 70L * ort.Payda && r.Pay > 210L * r.Payda ? ort : r;
        var basUs = baslangic is null || baslangic == "N/A"
            ? 0
            : decimal.ToInt64(decimal.Truncate(decimal.Parse(baslangic, NumberStyles.Float, CultureInfo.InvariantCulture) * 1_000_000m));

        // FFmpeg: ts_offset = -ic->start_time; paketin zamanına av_rescale_q(ts_offset, 1/1000000, taban) eklenir.
        var kayma = Yuvarla((Int128)(-basUs) * tb.Payda, (Int128)1_000_000 * tb.Pay);
        var payda = (Int128)tb.Payda * fr.Payda;
        var paylar = new List<Int128>();
        long? oncekiDts = null;
        if (!root.TryGetProperty("packets", out var paketler) || paketler.ValueKind != JsonValueKind.Array)
        {
            return Koru("kare yok");
        }

        foreach (var p in paketler.EnumerateArray())
        {
            if (Metin(p, "flags") is { } bayrak && bayrak.Contains('D', StringComparison.Ordinal))
            {
                continue;
            }

            if (Tam(p, "pts") is not { } pts)
            {
                return Koru("zaman damgası eksik");
            }

            if (Tam(p, "dts") is { } dts)
            {
                if (oncekiDts is { } o && dts < o)
                {
                    return Koru("zaman geri gidiyor");
                }

                oncekiDts = dts;
            }

            paylar.Add(((Int128)pts + kayma) * tb.Pay * fr.Pay);
        }

        if (paylar.Count == 0)
        {
            return Koru("kare yok");
        }

        paylar.Sort();

        // FFmpeg x'i 2^-E hassasiyetle yuvarlar, kesirli değere 2^-17 ekler (adjust_frame_pts_to_encoder_tb;
        // E = 29 - log2(r payı), 0..16): tam ortaya bu kadar yakın kare iki yuvadan hangisine düşeceği önceden bilinemez.
        var e = Math.Clamp(29 - BitOperations.Log2((ulong)fr.Pay), 0, 16);
        var m = Math.Min(e, 12);
        Int128? oncekiYuva = null;
        Int128 enAz = 0, enCok = 0;
        foreach (var pay in paylar)
        {
            var yuva = Yuvarla(pay, payda);
            var kalan = pay - yuva * payda;
            if (Int128.Abs(2 * Int128.Abs(kalan) - payda) * ((Int128)1 << m) <= 2 * payda)
            {
                return Koru("kare iki yuvanın ortasında");
            }

            if (yuva < 0)
            {
                return Koru("kare dosyanın başından önce");
            }

            if (oncekiYuva is { } o && yuva <= o)
            {
                return Koru("iki kare aynı yuvada");
            }

            enAz = oncekiYuva is null ? kalan : Int128.Min(enAz, kalan);
            enCok = oncekiYuva is null ? kalan : Int128.Max(enCok, kalan);
            oncekiYuva = yuva;
        }

        if (2 * (enCok - enAz) > payda)
        {
            return Koru("kareler ızgaraya dağınık");
        }

        return new KaynakZamani(false, string.Create(CultureInfo.InvariantCulture, $"{fr.Pay}/{fr.Payda} KARE={paylar.Count}"),
            (double)fr.Pay / fr.Payda);
    }

    /// <summary>Tam sayı bölmesi, en yakına; yarımlar sıfırdan uzağa (FFmpeg'in AV_ROUND_NEAR_INF'i). <paramref name="payda"/> &gt; 0.</summary>
    internal static Int128 Yuvarla(Int128 pay, Int128 payda) =>
        pay >= 0 ? (2 * pay + payda) / (2 * payda) : -((-2 * pay + payda) / (2 * payda));

    /// <summary>"30000/1001" → (30000, 1001); geçersiz ya da sıfırsa null.</summary>
    internal static (long Pay, long Payda)? Kesir(string? metin) =>
        metin?.Split('/') is [var a, var b]
        && long.TryParse(a, NumberStyles.None, CultureInfo.InvariantCulture, out var pay)
        && long.TryParse(b, NumberStyles.None, CultureInfo.InvariantCulture, out var payda)
        && pay > 0 && payda > 0
            ? (pay, payda)
            : null;

    private static string? Metin(JsonElement e, string ad) =>
        e.TryGetProperty(ad, out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() : null;

    private static long? Tam(JsonElement e, string ad) =>
        e.TryGetProperty(ad, out var d) && d.ValueKind == JsonValueKind.Number && d.TryGetInt64(out var t) ? t : null;
}
