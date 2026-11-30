using System.Globalization;
using System.IO;
using System.Text;
using ReliosExport.Core.Ayarlar;

namespace ReliosExport.Core;

/// <summary>Kaynağın HDR aktarım eğrisi.</summary>
public enum HdrAktarim
{
    /// <summary>HDR değil (SDR).</summary>
    Yok,

    /// <summary>PQ (SMPTE ST 2084): HDR10, HDR10+, Dolby Vision'ın HDR10 tabanlı profilleri.</summary>
    Pq,

    /// <summary>HLG (ARIB STD-B67): telefonların çoğu (iPhone HDR), dronlar, yayın.</summary>
    Hlg,
}

/// <summary>
/// HDR kaynağın SDR'ye çevrilmesi için dışa aktarmada hazırlanan bilgi: dönüşüm tablolarının (LUT) klasörü ve kaynağın
/// ölçülen en parlak yeri (<see cref="Tepe"/>: referans beyaza göre, 1 = 203 nit).
/// </summary>
/// <param name="Klasor">Dönüşüm tablolarının yazıldığı klasör (dışa aktarma bitince silinir).</param>
/// <param name="Tepe">En parlak yer, referans beyaza (203 nit) göre; ton eşleme bunu SDR'nin beyazına getirir.</param>
/// <param name="Olculdu">Tepe videodan ölçüldü (değilse varsayılan: 1000 nit).</param>
public sealed record HdrPlani(string Klasor, double Tepe, bool Olculdu)
{
    /// <summary>En parlak yer, nit.</summary>
    public double TepeNit => Tepe * Hdr.ReferansBeyaz;

    /// <summary>Ton eşleme yapılır mı: en parlak yer referans beyazın %25'inden fazla üstündeyse.</summary>
    public bool TonEsleme => Tepe > Hdr.TonEslemeEsigi;
}

/// <summary>
/// HDR (PQ / HLG, BT.2020) → SDR (BT.709) dönüşümü. Kaynak HDR'yse program onu kendiliğinden SDR'ye çevirir (çıktı her
/// zaman H.264 BT.709 SDR): HDR görüntü HDR olarak çevrilmeden BT.709 diye kodlanınca renkler soluk, gri görünüyordu.
/// Yöntem (BT.2100, BT.2408, BT.2087; 1 Aralık 2026'da gerçek videolardan üretilen HDR karelerle ölçüldü, kaynağın SDR
/// aslına göre CIEDE2000):
/// <list type="number">
/// <item>YUV → R'G'B' (kayan noktalı, kaynağın matrisi ve aralığı).</item>
/// <item>Aktarım → doğrusal ışık, referans beyaza (203 nit) göre: PQ'de nit / 203; HLG'de BT.2100'ün ekran dönüşümü (OOTF,
/// parlaklığa göre, 1000 nit ekran, sistem gaması 1,2), sonra nit / 203. BT.2408: HDR'nin referans beyazı (203 nit)
/// SDR'nin beyazına (%100) denk gelir; ten, gökyüzü, yüzler bu aralıktadır.</item>
/// <item>BT.2020 → BT.709 renkleri (doğrusal ışıkta 3×3 matris; BT.709 dışındaki doygun renkler kırpılır).</item>
/// <item>Referans beyazın üstündeki parlak yerler (güneş, lamba, parıltı): ölçülen en parlak yer SDR'nin beyazına
/// getirilir (FFmpeg tonemap'in mobius eğrisi: referans beyazın %30'una kadar ışık aynen kalır, üstü yumuşakça
/// sıkıştırılır; en büyük RGB'ye göre, renk tonu korunur). En parlak yer ölçülür (bütün video, 8×8'lik ortalamalar:
/// tek pikselin gürültüsü, renk kenarlarındaki taşmalar sayılmaz): görüntünün kullanmadığı parlaklık SDR'nin aralığını
/// boşa harcamaz.</item>
/// <item>Doğrusal → BT.709 SDR sinyali (BT.1886 ekranı, gama 2,4), sonra YUV BT.709 sınırlı aralık.</item>
/// </list>
/// Sonuç (ölçüm): referans beyazın altındaki görüntüde ortalama ΔE 0,1–0,15 (gözle fark edilmez); zimg (zscale)
/// HLG'yi renk renk çözüyor (BT.2100'den farklı; kırmızı %30 parlak): ΔE 1,31. Ayrıntı: GELISTIRME.md.
/// HDR'nin parlaklık bilgisi (mastering display, MaxCLL / MaxFALL, ortam bilgisi, ICC) çıktıya taşınmaz: SDR dosyada
/// yanlış olurdu (x264 ve MOV / MP4 yazıcısı onları kaynaktan alıp yazıyordu).
/// </summary>
public static class Hdr
{
    /// <summary>BT.2408: HDR'nin referans beyazı (nit); SDR'nin beyazına (%100) eşlenir.</summary>
    public const double ReferansBeyaz = 203;

    /// <summary>HLG'nin çözüldüğü ekranın tepesi (nit): BT.2100'ün nominal ekranı.</summary>
    public const double HlgEkranTepesi = 1000;

    /// <summary>HLG sistem gaması (BT.2100: 1000 nit ekranda 1,2).</summary>
    public const double HlgGama = 1.2;

    /// <summary>
    /// En parlak yer referans beyazın en çok bu katıysa (254 nit) ton eşleme yapılmaz, aşan pay kırpılır. Parlak yeri
    /// olmayan görüntü de doygun renklerin kenarında (4:2:0'ın renk örneklemesi, HLG'nin üstel bölümünde büyüyerek)
    /// referans beyazın %15 üstü ölçülebiliyor (dikey HLG deneme videosu: mavi şeridin kenarı 1,145); ton eşleme o zaman
    /// bütün parlak yerleri boşuna kısardı.
    /// </summary>
    public const double TonEslemeEsigi = 1.25;

    /// <summary>Mobius eğrisinin doğrusal kaldığı yer (referans beyaza göre): bu kadarına kadar ışık aynen kalır.</summary>
    public const double MobiusDogrusal = 0.3;

    /// <summary>PQ'nin en büyük değeri (nit).</summary>
    public const double PqTepesi = 10000;

    /// <summary>Tepe ölçülemezse kullanılan değer (nit): HLG ekranının tepesi, HDR10'un en yaygın ana ekran tepesi.</summary>
    public const double VarsayilanTepeNit = 1000;

    /// <summary>1B tabloların boyutu (FFmpeg lut1d'nin en büyüğü).</summary>
    public const int Boyut1B = 65536;

    /// <summary>3B tablonun (HLG ekran dönüşümü) boyutu: 65 × 65 × 65.</summary>
    public const int Boyut3B = 65;

    // Tabloların dosya adları. Tablonun içeriği değişirse adın sürümü (hdr1) artar.
    private const string PqAdi = "hdr1-pq.cube";
    private const string HlgAdi = "hdr1-hlg.cube";
    private const string SdrAdi = "hdr1-sdr.cube";
    private const string OlcumAdi = "hdr1-olcum.cube";
    private const string EnBuyukAdi = "hdr1-enbuyuk.cube";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // ------------------------------------------------------------------ Kaynak

    /// <summary>ffprobe'un aktarım adından HDR aktarımı ("smpte2084" → PQ, "arib-std-b67" → HLG).</summary>
    public static HdrAktarim AktarimCoz(string? aktarim) => aktarim?.Trim() switch
    {
        "smpte2084" => HdrAktarim.Pq,
        "arib-std-b67" => HdrAktarim.Hlg,
        _ => HdrAktarim.Yok,
    };

    /// <summary>Satırda / ipucunda aktarımın adı.</summary>
    public static string Ad(HdrAktarim a) => a switch
    {
        HdrAktarim.Pq => "PQ",
        HdrAktarim.Hlg => "HLG",
        _ => "SDR",
    };

    /// <summary>
    /// HDR kaynağın renk primerleri: etiket BT.709 ya da P3 (D65) ise o, değilse (BT.2020, etiketsiz, bilinmeyen) BT.2020
    /// (BT.2100'ün primerleri).
    /// </summary>
    public static string Primerler(MediaInfo m) => m.ColorPrimaries?.Trim() switch
    {
        "bt709" => "bt709",
        "smpte432" => "smpte432",
        _ => "bt2020",
    };

    /// <summary>
    /// HDR kaynağın YUV matrisi (FFmpeg scale adı): etiket BT.709 / BT.601 ise o, değilse BT.2020 (sabit olmayan parlaklık;
    /// etiketsiz HDR'de de: BT.2100'ün matrisi).
    /// </summary>
    public static string Matris(MediaInfo m) => m.ColorSpace?.Trim() switch
    {
        "bt709" => "bt709",
        "smpte170m" or "bt470bg" => "bt601",
        "fcc" => "fcc",
        "smpte240m" => "smpte240m",
        _ => "bt2020",
    };

    /// <summary>HDR kaynağın aralığı: etiket tam aralık (pc) ya da piksel biçimi "yuvj" ise tam, değilse sınırlı (tv).</summary>
    public static string Aralik(MediaInfo m) =>
        m.ColorRange?.Trim() == "pc" || (m.PikselBicimi?.StartsWith("yuvj", StringComparison.Ordinal) ?? false) ? "pc" : "tv";

    // ------------------------------------------------------------------ Renk matematiği

    /// <summary>Primerlerin renk koordinatları (x, y): kırmızı, yeşil, mavi; beyaz noktası D65.</summary>
    private static (double Xr, double Yr, double Xg, double Yg, double Xb, double Yb) Koordinatlar(string primerler) => primerler switch
    {
        "bt709" => (0.640, 0.330, 0.300, 0.600, 0.150, 0.060),
        "smpte432" => (0.680, 0.320, 0.265, 0.690, 0.150, 0.060),
        _ => (0.708, 0.292, 0.170, 0.797, 0.131, 0.046),
    };

    private const double BeyazX = 0.3127;
    private const double BeyazY = 0.3290;

    /// <summary>Doğrusal RGB → XYZ matrisi (beyaz D65, Y = 1).</summary>
    public static double[,] RgbXyz(string primerler)
    {
        var (xr, yr, xg, yg, xb, yb) = Koordinatlar(primerler);
        double[,] p =
        {
            { xr / yr, xg / yg, xb / yb },
            { 1, 1, 1 },
            { (1 - xr - yr) / yr, (1 - xg - yg) / yg, (1 - xb - yb) / yb },
        };
        double[] w = [BeyazX / BeyazY, 1, (1 - BeyazX - BeyazY) / BeyazY];
        var s = Carp(Ters(p), w);
        var m = new double[3, 3];
        for (var i = 0; i < 3; i++)
        {
            for (var j = 0; j < 3; j++)
            {
                m[i, j] = p[i, j] * s[j];
            }
        }

        return m;
    }

    /// <summary>Kaynağın doğrusal RGB'si → BT.709 doğrusal RGB (aynı beyaz noktası, D65). BT.2020 için BT.2087'nin matrisi.</summary>
    public static double[,] Bt709Matrisi(string primerler) => Carp(Ters(RgbXyz("bt709")), RgbXyz(primerler));

    /// <summary>Parlaklık katsayıları (Y satırı): BT.2020'de 0,2627 / 0,6780 / 0,0593.</summary>
    public static (double R, double G, double B) Parlaklik(string primerler)
    {
        var m = RgbXyz(primerler);
        return (m[1, 0], m[1, 1], m[1, 2]);
    }

    private static double[,] Ters(double[,] a)
    {
        var det = (a[0, 0] * ((a[1, 1] * a[2, 2]) - (a[1, 2] * a[2, 1])))
                  - (a[0, 1] * ((a[1, 0] * a[2, 2]) - (a[1, 2] * a[2, 0])))
                  + (a[0, 2] * ((a[1, 0] * a[2, 1]) - (a[1, 1] * a[2, 0])));
        var t = new double[3, 3];
        t[0, 0] = ((a[1, 1] * a[2, 2]) - (a[1, 2] * a[2, 1])) / det;
        t[0, 1] = ((a[0, 2] * a[2, 1]) - (a[0, 1] * a[2, 2])) / det;
        t[0, 2] = ((a[0, 1] * a[1, 2]) - (a[0, 2] * a[1, 1])) / det;
        t[1, 0] = ((a[1, 2] * a[2, 0]) - (a[1, 0] * a[2, 2])) / det;
        t[1, 1] = ((a[0, 0] * a[2, 2]) - (a[0, 2] * a[2, 0])) / det;
        t[1, 2] = ((a[0, 2] * a[1, 0]) - (a[0, 0] * a[1, 2])) / det;
        t[2, 0] = ((a[1, 0] * a[2, 1]) - (a[1, 1] * a[2, 0])) / det;
        t[2, 1] = ((a[0, 1] * a[2, 0]) - (a[0, 0] * a[2, 1])) / det;
        t[2, 2] = ((a[0, 0] * a[1, 1]) - (a[0, 1] * a[1, 0])) / det;
        return t;
    }

    private static double[,] Carp(double[,] a, double[,] b)
    {
        var c = new double[3, 3];
        for (var i = 0; i < 3; i++)
        {
            for (var j = 0; j < 3; j++)
            {
                c[i, j] = (a[i, 0] * b[0, j]) + (a[i, 1] * b[1, j]) + (a[i, 2] * b[2, j]);
            }
        }

        return c;
    }

    private static double[] Carp(double[,] a, double[] v) =>
    [
        (a[0, 0] * v[0]) + (a[0, 1] * v[1]) + (a[0, 2] * v[2]),
        (a[1, 0] * v[0]) + (a[1, 1] * v[1]) + (a[1, 2] * v[2]),
        (a[2, 0] * v[0]) + (a[2, 1] * v[1]) + (a[2, 2] * v[2]),
    ];

    // SMPTE ST 2084 (PQ) sabitleri.
    private const double M1 = 2610.0 / 16384;
    private const double M2 = 2523.0 / 4096 * 128;
    private const double C1 = 3424.0 / 4096;
    private const double C2 = 2413.0 / 4096 * 32;
    private const double C3 = 2392.0 / 4096 * 32;

    /// <summary>PQ sinyali (0..1) → nit (0..10000).</summary>
    public static double PqCoz(double e)
    {
        var ep = Math.Pow(Math.Clamp(e, 0, 1), 1 / M2);
        return PqTepesi * Math.Pow(Math.Max(ep - C1, 0) / (C2 - (C3 * ep)), 1 / M1);
    }

    /// <summary>Nit (0..10000) → PQ sinyali (0..1).</summary>
    public static double PqKodla(double nit)
    {
        var y = Math.Pow(Math.Clamp(nit / PqTepesi, 0, 1), M1);
        return Math.Pow((C1 + (C2 * y)) / (1 + (C3 * y)), M2);
    }

    // ARIB STD-B67 (HLG) sabitleri.
    private const double HlgA = 0.17883277;
    private const double HlgB = 0.28466892;
    private const double HlgC = 0.55991073;

    /// <summary>HLG sinyali (0..1) → sahnenin doğrusal ışığı (0..1; BT.2100 ters OETF).</summary>
    public static double HlgSahne(double e)
    {
        e = Math.Clamp(e, 0, 1);
        return e <= 0.5 ? e * e / 3 : (Math.Exp((e - HlgC) / HlgA) + HlgB) / 12;
    }

    /// <summary>
    /// HLG sinyali (R'G'B') → ekranın ışığı (0..1, ekranın tepesine göre; BT.2100 OOTF, parlaklığa göre, siyah 0):
    /// Fd = Ys^(γ−1) · E. Ys: sahnenin ışığının parlaklığı (kaynağın primerlerinin Y katsayılarıyla).
    /// </summary>
    public static (double R, double G, double B) HlgEkran(double r, double g, double b, (double R, double G, double B) y)
    {
        var sr = HlgSahne(r);
        var sg = HlgSahne(g);
        var sb = HlgSahne(b);
        var ys = (y.R * sr) + (y.G * sg) + (y.B * sb);
        var k = ys > 0 ? Math.Pow(ys, HlgGama - 1) : 0;
        return (k * sr, k * sg, k * sb);
    }

    /// <summary>
    /// FFmpeg tonemap süzgecinin mobius eğrisi (vf_tonemap.c ile aynı; <paramref name="tepe"/> 1'e gelir): ışık
    /// <paramref name="j"/>'ye kadar aynen kalır.
    /// </summary>
    public static double Mobius(double x, double j, double tepe)
    {
        if (x <= j)
        {
            return x;
        }

        var a = -j * j * (tepe - 1) / ((j * j) - (2 * j) + tepe);
        var b = ((j * j) - (2 * j * tepe) + tepe) / Math.Max(tepe - 1, 1e-6);
        return ((b * b) + (2 * b * j) + (j * j)) / (b - a) * (x + a) / (x + b);
    }

    // ------------------------------------------------------------------ Tablolar (.cube)

    /// <summary>1B tablo: N değer (giriş 0..1), her satırda üç kanal için aynı değer.</summary>
    private static byte[] Tablo1B(Func<double, double> f)
    {
        var sb = new StringBuilder(Boyut1B * 36);
        sb.Append("LUT_1D_SIZE ").Append(Boyut1B.ToString(Inv)).Append('\n');
        for (var i = 0; i < Boyut1B; i++)
        {
            var d = Sayi(f(i / (double)(Boyut1B - 1)));
            sb.Append(d).Append(' ').Append(d).Append(' ').Append(d).Append('\n');
        }

        return Encoding.ASCII.GetBytes(sb.ToString());
    }

    /// <summary>Tablodaki sayı: en çok 9 ondalık, üs yazımı yok (FFmpeg'in okuyucusu için sade).</summary>
    private static string Sayi(double v) => (double.IsFinite(v) ? v : 0).ToString("0.#########", Inv);

    /// <summary>PQ sinyali → doğrusal ışık, referans beyaza göre (nit / 203; 0..49,26).</summary>
    public static byte[] PqTablosu() => Tablo1B(e => PqCoz(e) / ReferansBeyaz);

    /// <summary>HLG ekran ışığı (3B tablonun çıktısı, (Fd / Lw)^(1/2,4)) → doğrusal ışık, referans beyaza göre (Fd / 203).</summary>
    public static byte[] HlgTablosu() => Tablo1B(v => Math.Pow(v, 2.4) * HlgEkranTepesi / ReferansBeyaz);

    /// <summary>Doğrusal ışık (SDR beyazına göre) → BT.709 SDR sinyali (BT.1886 ekranı, gama 2,4; 1'in üstü kırpılır).</summary>
    public static byte[] SdrTablosu() => Tablo1B(l => Math.Pow(Math.Clamp(l, 0, 1), 1 / 2.4));

    /// <summary>Ölçüm: doğrusal ışık (10000 nit'e göre, 0..1) → PQ sinyali (16 bit hassasiyetle okunur).</summary>
    public static byte[] OlcumTablosu() => Tablo1B(t => PqKodla(t * PqTepesi));

    /// <summary>
    /// HLG ekran dönüşümü (3B, 65³): HLG R'G'B' → (Fd / Lw)^(1/2,4) (BT.2100 OOTF, parlaklığa göre: renkler birlikte;
    /// 1/2,4'üncü kuvvet, 3B tablonun aradeğerlemesi koyu yerlerde de hassas kalsın diye). Satır sırası .cube'unki:
    /// kırmızı en hızlı değişir.
    /// </summary>
    public static byte[] HlgEkranTablosu(string primerler)
    {
        var y = Parlaklik(primerler);
        var n = Boyut3B;
        var sb = new StringBuilder(n * n * n * 30);
        sb.Append("LUT_3D_SIZE ").Append(n.ToString(Inv)).Append('\n');
        for (var b = 0; b < n; b++)
        {
            for (var g = 0; g < n; g++)
            {
                for (var r = 0; r < n; r++)
                {
                    var (fr, fg, fb) = HlgEkran(r / (double)(n - 1), g / (double)(n - 1), b / (double)(n - 1), y);
                    sb.Append(Sayi7(fr)).Append(' ').Append(Sayi7(fg)).Append(' ').Append(Sayi7(fb)).Append('\n');
                }
            }
        }

        return Encoding.ASCII.GetBytes(sb.ToString());

        static string Sayi7(double v) => Math.Pow(Math.Clamp(v, 0, 1), 1 / 2.4).ToString("0.#######", Inv);
    }

    /// <summary>Ölçüm: R, G, B'nin en büyüğü üç kanalda (2 × 2 × 2; dört yüzlü aradeğerlemeyle kesin).</summary>
    public static byte[] EnBuyukTablosu()
    {
        var sb = new StringBuilder("LUT_3D_SIZE 2\n");
        for (var b = 0; b < 2; b++)
        {
            for (var g = 0; g < 2; g++)
            {
                for (var r = 0; r < 2; r++)
                {
                    sb.Append(Math.Max(r, Math.Max(g, b)) == 1 ? "1 1 1\n" : "0 0 0\n");
                }
            }
        }

        return Encoding.ASCII.GetBytes(sb.ToString());
    }

    private static string HlgEkranAdi(string primerler) => "hdr1-hlg-ekran-" + primerler + ".cube";

    /// <summary>
    /// Kaynağın gerektirdiği tabloları <paramref name="klasor"/>'e yazar (önce geçici adla, sonra yerine: yarım dosya
    /// okunmaz). Klasör dışa aktarmaya özeldir, bitince silinir.
    /// </summary>
    public static void TablolariYaz(string klasor, MediaInfo media)
    {
        Directory.CreateDirectory(klasor);
        Yaz(SdrAdi, SdrTablosu());
        Yaz(OlcumAdi, OlcumTablosu());
        Yaz(EnBuyukAdi, EnBuyukTablosu());
        if (media.HdrAktarimi == HdrAktarim.Hlg)
        {
            Yaz(HlgAdi, HlgTablosu());
            Yaz(HlgEkranAdi(Primerler(media)), HlgEkranTablosu(Primerler(media)));
        }
        else
        {
            Yaz(PqAdi, PqTablosu());
        }

        void Yaz(string ad, byte[] icerik)
        {
            var yol = Path.Combine(klasor, ad);
            var gecici = yol + ".yaziliyor";
            File.WriteAllBytes(gecici, icerik);
            File.Move(gecici, yol, overwrite: true);
        }
    }

    // ------------------------------------------------------------------ Süzgeçler

    /// <summary>
    /// Süzgeç zincirine yazılan dosya yolu: ters bölü yerine bölü (Windows ikisini de kabul eder), sonra FFmpeg'in iki
    /// kaçış düzeyi: seçeneğin değeri (\ ' :; ":" sürücü harfinde de var), süzgeç zinciri (\ ' [ ] , ;). Boşluk, Türkçe
    /// harf, "%", "=" olduğu gibi kalır (kullanıcı adı ve geçici klasör her şey olabilir).
    /// </summary>
    public static string SuzgecYolu(string yol)
    {
        var bir = new StringBuilder();
        foreach (var c in yol.Replace('\\', '/'))
        {
            if (c is '\\' or '\'' or ':')
            {
                bir.Append('\\');
            }

            bir.Append(c);
        }

        var iki = new StringBuilder();
        foreach (var c in bir.ToString())
        {
            if (c is '\\' or '\'' or '[' or ']' or ',' or ';')
            {
                iki.Append('\\');
            }

            iki.Append(c);
        }

        return iki.ToString();
    }

    private static string Dosya(string klasor, string ad) => SuzgecYolu(Path.Combine(klasor, ad));

    /// <summary>HDR'nin parlaklık bilgisi (genel yan bilgi): SDR çıktıya taşınmaz.</summary>
    private static readonly string[] SilinenYanBilgiler =
    [
        "MASTERING_DISPLAY_METADATA",
        "CONTENT_LIGHT_LEVEL",
        "AMBIENT_VIEWING_ENVIRONMENT",
        "ICC_PROFILE",
    ];

    /// <summary>
    /// Kaynağın YUV'sinden doğrusal ışığa (BT.709 renkleri, referans beyaz 1) kadar olan süzgeçler: kayan noktalı R'G'B'
    /// (kaynağın matrisi, aralığı), aktarım (PQ: 1B tablo; HLG: ekran dönüşümü 3B + 1B tablo), BT.709 renkleri.
    /// </summary>
    private static IEnumerable<string> DogrusalaKadar(MediaInfo media, string klasor, string olcekleme)
    {
        yield return string.Create(Inv,
            $"scale=in_color_matrix={Matris(media)}:in_range={Aralik(media)}:flags={olcekleme}+accurate_rnd+full_chroma_int");
        yield return "format=gbrpf32le";
        if (media.HdrAktarimi == HdrAktarim.Hlg)
        {
            yield return $"lut3d=file={Dosya(klasor, HlgEkranAdi(Primerler(media)))}:interp=tetrahedral";
            yield return $"lut1d=file={Dosya(klasor, HlgAdi)}:interp=cubic";
        }
        else
        {
            yield return $"lut1d=file={Dosya(klasor, PqAdi)}:interp=cubic";
        }

        if (Primerler(media) != "bt709")
        {
            yield return Karistirici(Bt709Matrisi(Primerler(media)));
        }

        // Kareler artık doğrusal ışık, BT.709 renkleri (tonemap doğrusal olmayan karede her kare uyarı yazıyor).
        yield return "setparams=color_primaries=bt709:color_trc=linear";
    }

    /// <summary>colorchannelmixer: doğrusal ışıkta 3×3 renk matrisi.</summary>
    public static string Karistirici(double[,] m)
    {
        string[] adlar = ["rr", "rg", "rb", "gr", "gg", "gb", "br", "bg", "bb"];
        var parcalar = new List<string>();
        for (var i = 0; i < 3; i++)
        {
            for (var j = 0; j < 3; j++)
            {
                // 7 ondalığa yuvarlanınca sıfır olan değer "0.0000000" yazılır ("-0.0000000" değil).
                var d = Math.Abs(m[i, j]) < 5e-8 ? 0 : m[i, j];
                parcalar.Add(adlar[(i * 3) + j] + "=" + d.ToString("0.0000000", Inv));
            }
        }

        return "colorchannelmixer=" + string.Join(':', parcalar);
    }

    /// <summary>
    /// Kodlamadaki HDR → SDR dönüşümü (ölçeklemeden önce, kaynağın boyutunda): sonuç kayan noktalı BT.709 R'G'B'
    /// (SDR sinyali, 0..1); ardından gelen ölçekleme YUV BT.709 sınırlı aralığa çevirir.
    /// </summary>
    public static List<string> DonusumZinciri(MediaInfo media, HdrPlani plan, string olcekleme)
    {
        var z = SilinenYanBilgiler.Select(t => "sidedata=mode=delete:type=" + t).ToList();
        z.AddRange(DogrusalaKadar(media, plan.Klasor, olcekleme));
        if (plan.TonEsleme)
        {
            z.Add(string.Create(Inv,
                $"tonemap=tonemap=mobius:param={MobiusDogrusal.ToString("0.0##", Inv)}:desat=0:peak={plan.Tepe.ToString("0.000000", Inv)}"));
        }

        z.Add($"lut1d=file={Dosya(plan.Klasor, SdrAdi)}:interp=cubic");
        z.Add("setparams=color_primaries=bt709:color_trc=bt709");
        return z;
    }

    /// <summary>
    /// En parlak yerin ölçümü (bütün video; yalnızca görüntü okunur): doğrusal ışık (BT.709 renkleri), 10000 nit'e göre
    /// (FFmpeg'in ölçekleyicisi kayan noktalı değerleri 0..1'e kırpıyor: referans beyaza göre 1'in üstü kayboluyordu),
    /// 8×8'lik ortalamalar (doğrusal ışıkta; tek pikselin gürültüsü ve renk kenarlarındaki taşmalar sayılmaz: 4×4'te
    /// parlak yeri olmayan görüntü %4 parlak ölçülüyordu, 8×8'de en çok %0,5), PQ'ye kodlanıp R, G, B'nin en büyüğü,
    /// karenin en büyüğü (16 bit RGB'nin bir düzlemi YUV gibi okunur: signalstats YMAX). Ölçekleyici kodlamadakiyle aynı. Kırpılacaksa yalnızca çıktıda kalan
    /// yer ölçülür. Ekran kartıyla çözme açıksa ölçüm de öyle (aynı kareler).
    /// </summary>
    public static List<string> OlcumKomutu(ProfilAyarlari a, MediaInfo media, string input, string klasor)
    {
        var args = new List<string> { "-hide_banner", "-nostdin", "-y" };
        if (a.Video.Kodlayici == VideoKodlayici.Nvenc && a.Video.Nvenc.GpuCozme)
        {
            args.AddRange(["-hwaccel", "cuda"]);
        }

        args.AddRange(["-i", input, "-map", "0:v:0", "-an", "-sn", "-dn"]);
        var vf = new List<string>();
        if (ArgsBuilder.NvdecBicimi(a, media) is { } nvdec)
        {
            vf.Add("format=" + nvdec);
        }

        if (ArgsBuilder.KirpmaSuzgeci(a, media) is { } kirp)
        {
            vf.Add(kirp);
        }

        vf.AddRange(DogrusalaKadar(media, klasor, a.Video.Olcekleme));
        var olcek = (ReferansBeyaz / PqTepesi).ToString("0.0###", Inv);
        vf.Add($"colorchannelmixer=rr={olcek}:gg={olcek}:bb={olcek}");
        vf.Add("scale=iw/8:ih/8:flags=area");
        vf.Add($"lut1d=file={Dosya(klasor, OlcumAdi)}:interp=cubic");
        vf.Add($"lut3d=file={Dosya(klasor, EnBuyukAdi)}:interp=tetrahedral");
        // 16 bit tamsayıya RGB olarak, sonra düzlemler dönüştürülmeden YUV'a (signalstats yalnızca YUV okur): Y = G = R = B =
        // en büyük, 0..65535. Ölçekleyicinin tam aralıklı YUV'u kullanılmaz: FFmpeg 9.0'da kayan noktalı RGB'den tam aralıklı
        // 16 bit YUV'a 1,0 → 65535 yerine 65792 (%0,4 fazla; 1000 nit'te en parlak yer %2,7 fazla ölçülüyordu; 6.1'de 65535).
        vf.Add("format=gbrp16le");
        vf.Add("mergeplanes=format=yuv444p16le");
        vf.Add("signalstats");
        vf.Add("metadata=mode=print:key=lavfi.signalstats.YMAX");
        args.AddRange(["-vf", string.Join(',', vf), "-progress", "pipe:1", "-stats_period", "0.5", "-f", "null", "-"]);
        return args;
    }

    /// <summary>
    /// Ölçümün çıktısından en parlak yer (referans beyaza göre): karelerin YMAX'larının en büyüğü (16 bit PQ) → nit / 203.
    /// Okunamazsa null.
    /// </summary>
    public static double? TepeOku(IEnumerable<string> satirlar)
    {
        const string Anahtar = "lavfi.signalstats.YMAX=";
        var enCok = -1;
        foreach (var s in satirlar)
        {
            var i = s.IndexOf(Anahtar, StringComparison.Ordinal);
            if (i >= 0 && int.TryParse(s.AsSpan(i + Anahtar.Length).Trim(), NumberStyles.Integer, Inv, out var v))
            {
                enCok = Math.Max(enCok, v);
            }
        }

        return enCok < 0 ? null : TepeDegeri(enCok / 65535.0);
    }

    /// <summary>16 bit PQ sinyali (0..1) → referans beyaza göre tepe (en az 0, en çok 10000 / 203).</summary>
    public static double TepeDegeri(double pq) => Math.Clamp(PqCoz(pq) / ReferansBeyaz, 0, PqTepesi / ReferansBeyaz);

    /// <summary>Kaynağın tahmini kare sayısı (ölçümün ilerlemesi için); bilinmiyorsa 0.</summary>
    public static double KareSayisi(MediaInfo media)
    {
        var sure = media.VideoSuresi > 0 ? media.VideoSuresi : media.DurationSeconds;
        return sure > 0 && media.FrameRate > 0 ? Math.Max(1, Math.Round(sure * media.FrameRate)) : 0;
    }

    /// <summary>Satırdaki kısa bilgi: "HDR (HLG) → SDR".</summary>
    public static string BilgiMetni(MediaInfo media) => "HDR (" + Ad(media.HdrAktarimi) + ") → SDR";

    /// <summary>
    /// İpucundaki açıklama: ör. "HDR (HLG) kaynak SDR'ye (BT.709) çevrildi: en parlak yer 812 nit; parlak yerler
    /// yumuşakça sıkıştırıldı (ton eşleme)".
    /// </summary>
    public static string Aciklama(MediaInfo media, HdrPlani plan)
    {
        var tr = CultureInfo.GetCultureInfo("tr-TR");
        var nit = Math.Round(plan.TepeNit).ToString("#,0", tr);
        var tepe = plan.Olculdu ? $"en parlak yer {nit} nit" : $"en parlak yer ölçülemedi, {nit} nit kabul edildi";
        var ton = plan.TonEsleme
            ? "referans beyazın (203 nit) üstündeki parlak yerler yumuşakça sıkıştırıldı (ton eşleme)"
            : plan.Tepe <= 1
                ? "görüntü referans beyazın (203 nit) altında: ton eşleme gerekmedi"
                : "en parlak yer referans beyaza (203 nit) yakın: ton eşleme gerekmedi, aşan küçük pay kırpıldı";
        return $"HDR ({Ad(media.HdrAktarimi)}) kaynak SDR'ye (BT.709) çevrildi: {tepe}; {ton}";
    }

    /// <summary>
    /// Dolby Vision 5. profilin uyarısı: o profilde görüntünün kendisi Dolby'nin kendi renk uzayında (IPT), Dolby
    /// Vision'ın bilgisi olmadan doğru renklere çevrilemez (FFmpeg'in o dönüşümü yok); renkler yeşil / mor görünebilir.
    /// </summary>
    public static string? DolbyVisionNotu(MediaInfo media) =>
        media.DolbyVisionProfili == 5
            ? "Dolby Vision 5. profil: bu biçimin renkleri çevrilemiyor, yeşil / mor görünebilir"
            : null;
}
