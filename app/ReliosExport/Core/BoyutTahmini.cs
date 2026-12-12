using System.Globalization;
using ReliosExport.Core.Ayarlar;

namespace ReliosExport.Core;

/// <summary>Tahminin türü: bit hızı belli (CBR / ortalama) ya da yalnızca üst sınır belli (CRF + VBV gibi).</summary>
public enum TahminTuru { Yaklasik, EnCok, Hedef }

/// <summary>Çıktı dosyasının tahmini boyutu (bayt) ve türü.</summary>
public sealed record BoyutTahmin(long Bayt, TahminTuru Tur)
{
    /// <summary>"tahmini 245 MB" ya da "en çok 1,2 GB".</summary>
    public string Metin => Tur == TahminTuru.Hedef ? $"Hedef ≤ {Bayt / 1_000_000} MB" : (Tur == TahminTuru.EnCok ? "en çok " : "tahmini ") + BoyutTahmini.Yaz(Bayt);
}

/// <summary>
/// Çıktı boyutunun tahmini: (video bit hızı + ses bit hızı) × süre. Video bit hızı ayarlardan belli değilse
/// (CRF / sabit kalite / sabit QP ve üst sınır yok) tahmin yapılmaz. Kap ek yükü (MOV / MP4 başlığı) çok küçüktür.
/// </summary>
public static class BoyutTahmini
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    public static BoyutTahmin? Hesapla(ProfilAyarlari a, MediaInfo m, SesSecimi ses)
    {
        if (a.Video.HedefMb > 0) return new BoyutTahmin(a.Video.HedefMb * 1000000L, TahminTuru.Hedef);
        if (a.Video.Kodlayici == VideoKodlayici.Kopyala) return null;
        if (m.DurationSeconds <= 0 || VideoBitHizi(a, m) is not { } video)
        {
            return null;
        }

        var sesKbps = SesBitHizi(a.Ses, ses);
        var kbit = video.Kbps * VideoSuresi(m) + sesKbps * SesSuresi(a, m, ses);
        if (video.Tur == TahminTuru.EnCok && TamponPayi(a, m) is { } pay)
        {
            // Üst sınırda kodlayıcının tamponu da sayılır: video başında tampondaki bitleri harcayabilir, kısa
            // videoda ortalama en yüksek bit hızının üstüne çıkabilir (ör. 5 sn'de 55000 kb'lık tampon ≈ +%29).
            kbit += pay;
        }

        return new BoyutTahmin((long)Math.Round(kbit * 1000.0 / 8), video.Tur);
    }

    /// <summary>
    /// Çıktının kesin alt sınırı (bayt; ön kontrol boş alan bundan azsa dışa aktarmayı başlatmaz): yalnızca boyutu ayardan
    /// kesin bilinen parça, %5 payla: WAV ses (örnek hızı × bit × kanal × süre). Görüntü hiçbir kodlayıcıda sayılmaz: CRF,
    /// ortalama / değişken bit hızı, hedef boyut, NVENC, HEVC ve kopyada boyut görüntüye bağlı; x264'ün sabit bit hızı
    /// (CBR) da kesin değil (0.23.9, Codex'in FFmpeg 9.0.3 ölçümü: 2000 kb/s, tampon 4000 kbit, ek parametresiz 1 sn'lik
    /// kodlama 202 008 bayt, 0.23.8'in "alt sınırı" 237 500; ek parametrelerde filler=0 ile vbv-maxrate birlikte 12 sn'de
    /// 18 129 bayt). Görüntüde ve AAC'de yetersiz alan yalnızca uyarıdır (<see cref="Hesapla"/>): yanlışlıkla reddedilmesin.
    /// </summary>
    public static long EnAz(ProfilAyarlari a, MediaInfo m, SesSecimi ses)
    {
        if (a.Ses.Kodlayici != SesKodlayici.Wav || ses.Tur == SesSecimTuru.Yok)
        {
            return 0;
        }

        return (long)Math.Max(0, SesBitHizi(a.Ses, ses) * SesSuresi(a, m, ses) * 1000 / 8 * 0.95);
    }

    // Boyut tahmini yoksa yalnız düşük alan uyarısı için bir eşik. Piksel/kare başına 0,1 bit
    // (1080p60 için ~12,4 Mb/s) ve ses. Süre bilinmiyorsa en az 256 MiB çalışma alanını hatırlat.
    // Bu sezgisel değer bekleyen satıra veya EnAz hesabına girmez.
    internal static long DusukAlanEsigi(ProfilAyarlari a, MediaInfo m, SesSecimi ses)
    {
        var (w, h) = ArgsBuilder.CiktiBoyutu(a, m);
        double fps = ArgsBuilder.CiktiKareHizi(a, m);
        var video = (double)w * h * Math.Clamp(fps, 1, 240) * 0.1 / 8 * VideoSuresi(m);
        var toplam = video * (a.Video.Hevc ? 2 : 1) + SesBitHizi(a.Ses, ses) * SesSuresi(a, m, ses) * 125d;
        const long taban = 256L * 1024 * 1024;
        return double.IsFinite(toplam) ? (long)Math.Clamp(toplam, taban, long.MaxValue / 2d) : taban;
    }

    internal static double VideoSuresi(MediaInfo m) => m.VideoSuresi > 0 ? m.VideoSuresi : m.DurationSeconds;

    /// <summary>
    /// Görüntünün tahmini boyutu (bayt; sesi yok): HEVC'nin çıktının yanındaki ara dosyası için (0.24.0, OnKontrol'ün boş
    /// alan denetimi). Hedef boyutta hedefin tamamı; bilinmiyorsa null.
    /// </summary>
    public static long? GoruntuBayti(ProfilAyarlari a, MediaInfo m)
    {
        if (a.Video.HedefMb > 0) return a.Video.HedefMb * 1000000L;
        if (a.Video.Kodlayici == VideoKodlayici.Kopyala || m.DurationSeconds <= 0 || VideoBitHizi(a, m) is not { } video) return null;
        return (long)Math.Round(video.Kbps * VideoSuresi(m) * 1000.0 / 8);
    }

    internal static double SesSuresi(ProfilAyarlari a, MediaInfo m, SesSecimi ses)
    {
        if (ses.Tur == SesSecimTuru.Yok) return 0;
        if (ses.Tur == SesSecimTuru.Video && a.Ses.Gecikme == 0 &&
            m.SesAkislari.ElementAtOrDefault(ses.Iz) is { Sure: > 0 } iz) return iz.Sure;
        return ArgsBuilder.SesSuresi(m, ses);
    }

    /// <summary>
    /// x264'te "en çok" tahmini için en yüksek QP sınırının (qpmax) en az değeri: daha düşük sınırda x264 bit hızını
    /// VBV'nin altına indiremez (QP yükseltilemiyor; qpmax 0'da her kare QP 0), "en çok" söylenemez.
    /// </summary>
    public const int EnCokIcinQpMax = 20;

    /// <summary>
    /// x265'te (CRF + en yüksek bit hızı) tahmin için en yüksek QP sınırının en az değeri: x265'in kendi sınırı (8 bitte 51).
    /// Daha düşük sınırda x265 zor görüntüde bit hızını en yüksek bit hızına indiremez (ffmpeg-dogrula, 11 Aralık: QP 30,
    /// gürültülü 1080p60, 6000 kb/s → 139 Mb/s).
    /// </summary>
    public const int X265TahminIcinQpMax = 51;

    /// <summary>
    /// x264'ün en yüksek QP'de (8 bitte 51) bile harcadığı bit hızının kabası (kb/s): makroblok başına karede 6 bit
    /// (GitHub'da ölçüldü: 3840×2160 25 fps gürültülü görüntü, VBV 100 kb/s, QP 51'de ~5,3 bit; dosya "en çok" tahmininin
    /// 40 katı çıkıyordu). VBV'nin en yüksek bit hızı bunun altındaysa x264 ona uyamaz: "en çok" söylenemez.
    /// </summary>
    public static double EnAzVbvBitHizi(ProfilAyarlari a, MediaInfo m)
    {
        var (w, h) = ArgsBuilder.CiktiBoyutu(a, m);
        return Math.Ceiling(w / 16.0) * Math.Ceiling(h / 16.0) * ArgsBuilder.CiktiKareHizi(a, m) * 6 / 1000;
    }

    /// <summary>
    /// Videonun bit hızı (kb/s) ve tahminin türü; ayarlardan belli değilse null. <paramref name="m"/>: "kaynakla aynı"
    /// profil için (kayıpsız olup olmadığı profile bağlı).
    /// </summary>
    public static (double Kbps, TahminTuru Tur)? VideoBitHizi(ProfilAyarlari a, MediaInfo? m = null)
    {
        var v = a.Video;
        if (v.Hevc)
        {
            var h = v.EtkinHevc;
            if (h.Mod is HevcModu.BitHizi or HevcModu.IkiGecis or HevcModu.Cbr)
            {
                return (h.BitHizi, TahminTuru.Yaklasik);
            }

            // x265 CRF + en yüksek bit hızı (0.24.0, TikTok varsayılanı): "tahmini" (en yüksek bit hızı × süre), "en çok"
            // değil (Codex, 11 Aralık): x265'in VBV'si kesin sınır değil (başlangıçta tamponu harcar, kare iş parçacıklarında
            // yaklaşık; ffmpeg-dogrula'da en yüksek QP 30'la gürültülü 1080p60 "en çok 9,0 MB" yazarken 173,7 MB çıktı).
            // En yüksek QP x265'inkinden (51) düşük verildiyse x265 bit hızını yeterince indiremeyebilir, en yüksek bit hızı en
            // yüksek QP'nin harcadığından azsa da: tahmin yok. HEVC NVENC'te (sabit kalite + en yüksek) kartın tamponu
            // bilinmediğinden tahmin yok.
            if (v.Kodlayici == VideoKodlayici.X265 && h.Mod == HevcModu.Kalite && h.MaksBitHizi is > 0
                && v.X265.QpMax is not < X265TahminIcinQpMax
                && (m is null || h.MaksBitHizi.Value >= EnAzVbvBitHizi(a, m)))
            {
                return (h.MaksBitHizi.Value, TahminTuru.Yaklasik);
            }

            return null;
        }
        if (v.Kodlayici == VideoKodlayici.Nvenc)
        {
            var n = v.Nvenc;
            if (n.Kayipsiz)
            {
                // Kayıpsızda bit hızı görüntünün kendisine bağlıdır (sınırı yoktur): tahmin yapılmaz.
                return null;
            }

            return n.Mod switch
            {
                NvencModu.Cbr => (n.BitHizi, TahminTuru.Yaklasik),
                NvencModu.DegiskenBitHizi => (n.BitHizi, TahminTuru.Yaklasik),
                NvencModu.SabitKalite when n.MaksBitHizi is > 0 => (n.MaksBitHizi.Value, TahminTuru.EnCok),
                _ => null,
            };
        }

        var x = v.X264;
        switch (x.Mod)
        {
            case X264Modu.Cbr:
            case X264Modu.OrtalamaBitHizi:
            case X264Modu.IkiGecis:
            case X264Modu.UcGecis:
                return (x.BitHizi, TahminTuru.Yaklasik);
            case X264Modu.Crf when x.VbvMaks is > 0 && x.VbvTampon is > 0:
                // x264 CRF'de VBV'yi yalnızca ikisi birlikte verilince kullanır (ArgsBuilder.X264Vbv ile aynı kural).
                // Kayıpsızda (8 bit CRF 0) x264 VBV'yi yok sayar; qpmax çok düşükse VBV'ye uyamaz: üst sınır yok.
                if (ArgsBuilder.X264KayipsizMi(a, m) || x.QpMax is < EnCokIcinQpMax
                    || (m is not null && x.VbvMaks.Value < EnAzVbvBitHizi(a, m)))
                {
                    return null;
                }

                return (x.VbvMaks.Value, TahminTuru.EnCok);
            default:
                return null;
        }
    }

    /// <summary>
    /// "En çok" tahmininde tamponun payı (kbit): x264'te tampon × başlangıç doluluğu (vbv-init, boşsa x264'ün
    /// varsayılanı 0,9); NVENC'te ("en çok" yalnızca sabit kalitede) seviyenin en büyük tamponu, çünkü ffmpeg sabit
    /// kalitede verilen tamponu yok sayar ve kart seviyenin tamponunu kullanır. HEVC'de "en çok" yok (x265'in tahmini
    /// "tahmini"dir). Bilinmiyorsa null.
    /// </summary>
    private static double? TamponPayi(ProfilAyarlari a, MediaInfo m)
    {
        var v = a.Video;
        if (v.Kodlayici == VideoKodlayici.Nvenc)
        {
            return v.Nvenc.Mod == NvencModu.SabitKalite ? ArgsBuilder.NvencSabitKaliteTamponu(a, m) : null;
        }

        if (v.Hevc)
        {
            return null;
        }

        var x = v.X264;
        if (x.VbvTampon is not > 0)
        {
            return null;
        }

        // x264 tamponu bir kareden küçük olamaz: en yüksek bit hızı / kare hızı ("VBV buffer size cannot be smaller
        // than one frame"); daha küçük verilince kendisi büyütür.
        var tampon = Math.Max(x.VbvTampon.Value, x.VbvMaks is > 0 ? x.VbvMaks.Value / ArgsBuilder.CiktiKareHizi(a, m) : 0);
        return tampon * Math.Clamp(x.VbvBaslangic ?? 0.9, 0, 1);
    }

    /// <summary>
    /// Sesin bit hızı (kb/s). WAV kesin; FDK AAC CBR kesin (FDK'nin kodlayacağı değer), VBR'de FDK'nin kipin hedeflediği
    /// bit hızı (<see cref="FdkUyumu.VbrBitHizi"/>).
    /// </summary>
    public static double SesBitHizi(SesAyarlari s, SesSecimi ses)
    {
        if (ses.Tur == SesSecimTuru.Yok)
        {
            return 0;
        }

        var kanal = s.Kanal switch
        {
            KanalModu.Mono => 1,
            KanalModu.Stereo => 2,
            _ => ses.Kanal is > 0 ? ses.Kanal.Value : 2,
        };

        if (s.Kodlayici == SesKodlayici.Wav)
        {
            var hz = ArgsBuilder.CiktiHizi(s, ses) ?? 48000;
            var bit = s.WavBit == WavBitDerinligi.Bit16 ? 16 : s.WavBit == WavBitDerinligi.Bit24 ? 24 : 32;
            return hz * bit * kanal / 1000.0;
        }

        // CBR: FDK'nin bu hız ve kanal düzeninde kodlayacağı bit hızı (sınırın dışındakini FDK sınıra çeker); VBR:
        // FDK'nin kipe göre hedefi (AAC-ELD'de kip yükselebilir).
        var f = s.Fdk;
        var karar = ArgsBuilder.FdkKarari(s, ses);
        var duzen = karar?.Duzen ?? (kanal == 1 ? "mono" : kanal == 2 ? "stereo" : FdkUyumu.Duzen(null, kanal));
        var mod = karar?.Mod ?? f.Mod;
        return mod == FdkModu.Cbr
            ? karar?.BitHizi ?? f.BitHizi
            : FdkUyumu.VbrBitHizi(mod, duzen) / 1000.0;
    }

    /// <summary>Ondalık birimler (1 MB = 1.000.000 bayt): "245 MB", "1,2 GB", "850 KB".</summary>
    public static string Yaz(long bayt)
    {
        const double Kb = 1000, Mb = Kb * 1000, Gb = Mb * 1000;
        return bayt >= Gb ? (bayt / Gb).ToString("0.0", Tr) + " GB"
            : bayt >= Mb ? (bayt / Mb).ToString(bayt >= 100 * Mb ? "0" : "0.0", Tr) + " MB"
            : bayt >= Kb ? (bayt / Kb).ToString("0", Tr) + " KB" : bayt.ToString(Tr) + " bayt";
    }
}
