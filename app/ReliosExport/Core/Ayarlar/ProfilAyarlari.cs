using System.Globalization;
using System.Text.Json.Serialization;

namespace ReliosExport.Core.Ayarlar;

// ======================================================================================
// Bir profilin (TikTok / YouTube) tüm ayarları: Video, Ses ve Anahtar kare.
// Değeri null olan x264 / NVENC ayarları komuta yazılmaz; değeri seçilen ön ayar (preset) belirler.
// ======================================================================================

public enum CozunurlukModu { Kaynak, Hedef }

/// <summary>Kaynağın en-boy oranı hedeften farklıysa ne yapılacağı.</summary>
public enum OranUyumu { OrtadanKirp, KenarEkle, Esnet }

public enum KareHiziModu { Kaynak, Sabit }

public enum VideoKodlayici { X264, Nvenc, X265, HevcNvenc, Kopyala }

public enum X264Modu { Crf, SabitQp, OrtalamaBitHizi, IkiGecis, UcGecis, Cbr }

public enum NvencModu { SabitKalite, SabitQp, DegiskenBitHizi, Cbr }

public enum SesKaynagi { AyniAdliDosyaOncelikli, VideonunSesi, Sessiz }

public enum SesKodlayici { FdkAac, Wav }

public enum KanalModu { Kaynak, Mono, Stereo }

public enum DonusumKalitesi { Yuksek, CokYuksek, EnYuksek }

public enum Titresim { Yok, Ucgen, UcgenYuksekGecis, Shibata }

public enum FdkModu { Cbr, Vbr1, Vbr2, Vbr3, Vbr4, Vbr5 }

public enum WavBitDerinligi { Bit16, Bit24, Bit32, Float32 }

/// <summary>
/// LUFS eşitlemenin yönü. <see cref="YalnizcaYukselt"/>: hedeften kısık ses yükseltilir, hedeften yüksek sese
/// dokunulmaz (YouTube yüksek sesi kendisi kısar). <see cref="IkiYon"/>: kısık ses yükseltilir, yüksek ses kısılır.
/// </summary>
public enum EsitlemeYonu { YalnizcaYukselt, IkiYon }

/// <summary>Çıktı dosyasının kabı. Görüntü ve ses ikisinde de aynıdır; WAV ses her zaman MOV'a yazılır.</summary>
public enum KapBicimi { Mp4, Mov }

/// <summary>
/// Anahtar kare aralığının birimi. <see cref="Kare30"/>: değerler 29,97 fps için yazılır ve çıktının kare hızıyla
/// orantılı uygulanır (aynı süre): 30 fps'te 50 / 26, 60 fps'te 100 / 51.
/// </summary>
public enum AralikBirimi { Kare, Saniye, Kare30 }

public sealed class ProfilAyarlari : Gozlenebilir
{
    private VideoAyarlari _video = new();
    private SesAyarlari _ses = new();
    private AnahtarKareAyarlari _anahtarKare = new();

    public ProfilAyarlari()
    {
        Izle(_video);
        Izle(_ses);
        Izle(_anahtarKare);
    }

    /// <summary>Ayar dosyasının biçim sürümü (ileride değişirse eski kayıtlar okunabilsin).</summary>
    public int Surum { get; set; } = GuncelSurum;

    /// <summary>
    /// 2: YouTube varsayılanı TikTok'un kodlama ayarları + kaynakla aynı boyut / fps oldu.
    /// 3: x264 iş parçacığı 7 → 8; YouTube'da H.264 profili ve seviyesi de kaynakla aynı.
    /// 4: TikTok varsayılanı NVENC CBR 34375 kb/s, kaynakla aynı boyut / fps / profil / seviye
    ///    (eski 9:16 ayarı 0.8.4'e kadar "hazır ön ayar" olarak duruyordu; artık ön ayar listesine program bir şey koymaz).
    /// 5: YouTube'da anahtar kare aralığı 30 fps'e göre (50 / 26, 60 fps'te 100 / 51).
    /// 6: TikTok ve YouTube varsayılan dosya biçimi MOV.
    /// 7: (yalnızca 0.8.6) TikTok NVENC tamponu 55000 kb; 8'de geri alındı.
    /// 8: TikTok NVENC tamponu yine boş (bit hızı kadar); YouTube x264 VBV 34375 kb/s, tampon 55000 kb.
    /// 9: TikTok ve YouTube sesi WAV 16 bit 48 kHz, en yüksek dönüşüm kalitesi (soxr 33 bit), üçgen titreşim.
    /// 10: TikTok ve YouTube'da LUFS eşitleme varsayılan açık (-14, yalnızca kısık ses yükseltilir).
    /// 11: YouTube sesi FDK AAC 128 kb/s 48 kHz, en yüksek dönüşüm kalitesi, üçgen titreşim (TikTok WAV 16 bit kalır).
    /// 12: TikTok varsayılanı x264 veryslow CRF 24 (High, 16 referans kare, önden bakış 250). Anahtar kare
    ///     aralığında hedef 10 sn. Ses FDK AAC 128 kb/s 44,1 kHz. Değiştirilmemiş eski TikTok ayarı yenisine geçer.
    /// 13: TikTok varsayılanında x264'e en yüksek bit hızı 6000 kb/s, tampon 12000 kb (CRF 24 kalır). Değiştirilmemiş
    ///     0.11.0 TikTok videosu yenisine geçer; anahtar kare, ses ve ön ayarlar olduğu gibi kalır.
    /// 14: TikTok varsayılanında en yüksek bit hızı 8000 kb/s (tampon 12000 kalır). Değiştirilmemiş 0.14.0–0.15.0
    ///     TikTok videosu yenisine geçer; anahtar kare, ses ve ön ayarlar olduğu gibi kalır.
    /// 15 (0.24.0): TikTok varsayılanı x265 slow CRF 24, en yüksek bit hızı 6000 kb/s (tampon 12000 kb), limit-sao; ses
    ///     FDK AAC 128 kb/s 48 kHz, LUFS iki yön. 0.16.0–0.23.9'un değiştirilmemiş TikTok videosu ve sesi (ayrı ayrı)
    ///     yenisine geçer; anahtar kare, ön ayarlar, kendi varsayılan ve kayıtlı fabrika ayarı olduğu gibi kalır.
    /// </summary>
    public const int GuncelSurum = 15;

    public VideoAyarlari Video { get => _video; set => Bagla(ref _video, value); }

    public SesAyarlari Ses { get => _ses; set => Bagla(ref _ses, value); }

    public AnahtarKareAyarlari AnahtarKare { get => _anahtarKare; set => Bagla(ref _anahtarKare, value); }

    /// <summary>Çıktı uzantısı: MOV seçiliyse ya da ses WAV ise (MP4'e PCM ses girmez) .mov, değilse .mp4.</summary>
    [JsonIgnore]
    public string Uzanti => Video.Kap == KapBicimi.Mov || (Ses.Kaynak != SesKaynagi.Sessiz && Ses.Kodlayici == SesKodlayici.Wav) ? ".mov" : ".mp4";

    [JsonIgnore]
    public string KapOzeti => Uzanti == ".mov"
        ? Video.Kap == KapBicimi.Mov ? "MOV" : "MOV (WAV ses MP4'e girmez)"
        : "MP4";

    protected override IEnumerable<string> EkBildirimler(string? name) => [nameof(Uzanti), nameof(KapOzeti)];

    public ProfilAyarlari Kopya() => AyarDosyasi.Kopyala(this);
}

// ------------------------------------------------------------------------------- Video

public sealed class VideoAyarlari : Gozlenebilir
{
    private CozunurlukModu _cozunurluk = CozunurlukModu.Hedef;
    private int _genislik = 1216;
    private int _yukseklik = 2160;
    private OranUyumu _oran = OranUyumu.OrtadanKirp;
    private string _olcekleme = "lanczos";
    private bool _hassasYuvarlama;
    private KareHiziModu _kareHiziModu = KareHiziModu.Sabit;
    private string _kareHizi = "30000/1001";
    private VideoKodlayici _kodlayici = VideoKodlayici.X264;
    private KapBicimi _kap = KapBicimi.Mp4;
    private X264Ayarlari _x264 = new();
    private NvencAyarlari _nvenc = new();
    private bool _ozelBoyut;

    public VideoAyarlari()
    {
        Izle(_x265);
        Izle(_hevcNvenc);
        Izle(_x264);
        Izle(_nvenc);
    }

    public CozunurlukModu Cozunurluk { get => _cozunurluk; set => Set(ref _cozunurluk, value); }

    public int Genislik { get => _genislik; set => Set(ref _genislik, Math.Clamp(value, 16, 8192)); }

    public int Yukseklik { get => _yukseklik; set => Set(ref _yukseklik, Math.Clamp(value, 16, 8192)); }

    public OranUyumu Oran { get => _oran; set => Set(ref _oran, value); }

    /// <summary>FFmpeg ölçekleme yöntemi: lanczos, spline, bicubic, bilinear, area, neighbor.</summary>
    public string Olcekleme { get => _olcekleme; set => Set(ref _olcekleme, value); }

    /// <summary>Ölçeklemede hassas yuvarlama (accurate_rnd).</summary>
    public bool HassasYuvarlama { get => _hassasYuvarlama; set => Set(ref _hassasYuvarlama, value); }

    public KareHiziModu KareHiziModu { get => _kareHiziModu; set => Set(ref _kareHiziModu, value); }

    /// <summary>Hedef kare hızı, kesir olarak (ör. 30000/1001).</summary>
    public string KareHizi { get => _kareHizi; set => Set(ref _kareHizi, value); }

    private X265Ayarlari _x265 = new();
    private HevcNvencAyarlari _hevcNvenc = new();
    private bool _x265Okundu;
    private bool _hevcNvencOkundu;
    private int _hedefMb;
    [JsonPropertyOrder(2)]
    public X265Ayarlari X265 { get => _x265; set { _x265Okundu = true; Bagla(ref _x265, value ?? new()); } }
    [JsonPropertyOrder(2)]
    public HevcNvencAyarlari HevcNvenc { get => _hevcNvenc; set { _hevcNvencOkundu = true; Bagla(ref _hevcNvenc, value ?? new()); } }

    [JsonIgnore]
    public HevcAyarlari EtkinHevc => Kodlayici == VideoKodlayici.HevcNvenc ? HevcNvenc : X265;
    [JsonIgnore]
    public bool Hevc10Bit { get => EtkinHevc.OnBit; set => EtkinHevc.OnBit = value; }
    [JsonIgnore]
    public int HevcKalite { get => EtkinHevc.Kalite; set => EtkinHevc.Kalite = value; }

    // 0.18.0 iki motora ortak derinlik ve kalite yazıyordu. Yeni kayıtlar ayrıca iki bağımsız ayar içerir.
    [JsonPropertyName("Hevc10Bit"), JsonPropertyOrder(-2)]
    public bool OrtakOnBit { get => Hevc10Bit; set { if (!_x265Okundu) X265.OnBit = value; if (!_hevcNvencOkundu) HevcNvenc.OnBit = value; } }
    [JsonPropertyName("HevcKalite"), JsonPropertyOrder(-2)]
    public int OrtakKalite { get => HevcKalite; set { if (!_x265Okundu) X265.Kalite = value; if (!_hevcNvencOkundu) HevcNvenc.Kalite = value; } }
    public int HedefMb { get => _hedefMb; set => Set(ref _hedefMb, Math.Clamp(value, 0, 1000000)); }
    [JsonIgnore]
    public bool Hevc => Kodlayici is VideoKodlayici.X265 or VideoKodlayici.HevcNvenc;

    // Eski sürümlerdeki JSON okuyucusu yalnızca iki H.264 değerini tanır.
    [JsonPropertyName("Kodlayici")]
    public VideoKodlayici H264Uyumu
    {
        get => Kodlayici is VideoKodlayici.Nvenc or VideoKodlayici.HevcNvenc ? VideoKodlayici.Nvenc : VideoKodlayici.X264;
        set => Kodlayici = value;
    }
    [JsonPropertyOrder(1), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public VideoKodlayici? EkKodlayici
    {
        get => Hevc || Kodlayici == VideoKodlayici.Kopyala ? Kodlayici : null;
        set { if (value.HasValue) Kodlayici = value.Value; }
    }
    [JsonIgnore]
    public VideoKodlayici Kodlayici { get => _kodlayici; set => Set(ref _kodlayici, value); }

    /// <summary>Dosya biçimi (kap): MP4 ya da MOV.</summary>
    public KapBicimi Kap { get => _kap; set => Set(ref _kap, value); }

    public X264Ayarlari X264 { get => _x264; set => Bagla(ref _x264, value); }

    public NvencAyarlari Nvenc { get => _nvenc; set => Bagla(ref _nvenc, value); }

    /// <summary>
    /// Panelde boyut listesi: "kaynak", "ozel" ya da "GxY". "Özel boyut" seçilince liste orada kalır (genişlik ve
    /// yükseklik kutulardan girilir; o an listedeki bir boyutta olsa da liste o boyuta atlamaz). Bu seçim yalnızca
    /// panelde tutulur, ayar dosyasına yazılmaz: açılışta kutulardaki boyut listede varsa o görünür.
    /// </summary>
    [JsonIgnore]
    public string BoyutSecimi
    {
        get => Cozunurluk == CozunurlukModu.Kaynak ? "kaynak" : _ozelBoyut ? "ozel" : $"{Genislik}x{Yukseklik}";
        set
        {
            if (value == "kaynak")
            {
                _ozelBoyut = false;
                Cozunurluk = CozunurlukModu.Kaynak;
                Bildir(nameof(BoyutSecimi));
                return;
            }

            if (value == "ozel")
            {
                _ozelBoyut = true;
                Cozunurluk = CozunurlukModu.Hedef;
                Bildir(nameof(BoyutSecimi));
                return;
            }

            var p = (value ?? string.Empty).Split('x');
            if (p.Length == 2 && int.TryParse(p[0], out var w) && int.TryParse(p[1], out var h))
            {
                _ozelBoyut = false;
                Genislik = w;
                Yukseklik = h;
                Cozunurluk = CozunurlukModu.Hedef;
                Bildir(nameof(BoyutSecimi));
            }
        }
    }

    /// <summary>Panelde kare hızı listesi: "kaynak" ya da kesir.</summary>
    [JsonIgnore]
    public string KareHiziSecimi
    {
        get => KareHiziModu == KareHiziModu.Kaynak ? "kaynak" : KareHizi;
        set
        {
            if (value == "kaynak")
            {
                KareHiziModu = KareHiziModu.Kaynak;
            }
            else if (Bicim.KesirCoz(value) is not null)
            {
                KareHizi = value!;
                KareHiziModu = KareHiziModu.Sabit;
            }
        }
    }

    [JsonIgnore]
    public string CozunurlukOzeti => Cozunurluk == CozunurlukModu.Kaynak
        ? "Kaynakla aynı"
        : $"{Genislik}×{Yukseklik} · {OranMetni(Oran)} · {OlceklemeAdi(Olcekleme)}";


    [JsonIgnore]
    public string KareHiziOzeti => KareHiziModu == KareHiziModu.Kaynak
        ? "Kaynakla aynı"
        : $"{Bicim.KareHiziMetni(KareHizi)} fps (sabit)";

    [JsonIgnore]
    public string KodlayiciOzeti => (Kodlayici switch
    {
        VideoKodlayici.X264 => X264.Ozet,
        VideoKodlayici.Nvenc => Nvenc.Ozet,
        VideoKodlayici.Kopyala => "Görüntüyü kopyala",
        _ => $"HEVC · {(Kodlayici == VideoKodlayici.X265 ? "x265 CPU" : "NVIDIA NVENC")} · {(Hevc10Bit ? 10 : 8)} bit · {EtkinHevc.Ozet}",
    }) + (HedefMb > 0 ? $" · hedef {HedefMb} MB" : "");

    [JsonIgnore]
    public override string Ozet => $"{CozunurlukOzeti} · {KareHiziOzeti}";

    protected override IEnumerable<string> EkBildirimler(string? name) =>
        [nameof(Hevc), nameof(EtkinHevc), nameof(Hevc10Bit), nameof(HevcKalite), nameof(CozunurlukOzeti), nameof(KareHiziOzeti), nameof(KodlayiciOzeti), nameof(BoyutSecimi), nameof(KareHiziSecimi)];

    public static string OranMetni(OranUyumu o) => o switch
    {
        OranUyumu.OrtadanKirp => "ortadan kırp",
        OranUyumu.KenarEkle => "siyah kenar",
        _ => "esnet",
    };

    public static string OlceklemeAdi(string s) => s switch
    {
        "lanczos" => "Lanczos",
        "spline" => "Spline",
        "bicubic" => "Bicubic",
        "bilinear" => "Bilinear",
        "area" => "Area",
        "neighbor" => "En yakın",
        _ => s,
    };
}

/// <summary>x264 ayarları; ayar penceresinin sekmelerine göre gruplanmıştır.</summary>
public sealed class X264Ayarlari : Gozlenebilir
{
    // --- Ana
    private string _onAyar = "medium";
    private string _ayar = string.Empty;
    private string _profil = "main";
    private string _seviye = "5.0";
    private X264Modu _mod = X264Modu.Crf;
    private double _crf = 18;
    private int _qp = 20;
    private int _bitHizi = 8000;
    private bool _hizliIlkGecis = true;
    private int? _isParcacigi;
    private int? _ileriBakisIsParcacigi;

    // --- Hareket
    private string? _me;
    private int? _meAraligi;
    private int? _altPiksel;
    private string? _dogrudanMv;
    private int? _agirlikliP;
    private bool _agirlikliB = true;
    private bool? _karisikRef;
    private bool? _kromaMe;

    // --- Kare
    private int? _ref;
    private int? _bKare;
    private int? _bSapma;
    private int? _bUyarlamali;
    private string? _bPiramit;
    private int? _ileriBakis;
    private int? _dilim;
    private int? _dilimBayt;
    private bool _deblock = true;
    private int? _deblockAlfa;
    private int? _deblockBeta;
    private bool _cabac = true;
    private bool _gecmeli;

    // --- Analiz
    private string? _bolumler;
    private bool? _dct8x8;
    private int? _trellis;
    private double? _psyRd;
    private double? _psyTrellis;
    private bool _psy = true;
    private int? _oluBolgeInter;
    private int? _oluBolgeIntra;
    private int? _gurultuAzaltma;
    private bool? _mbAgaci;
    private bool? _hizliPAtlama;
    private bool? _dctSeyreltme;

    // --- Niceleyici
    private int? _qpMin;
    private int? _qpMax;
    private int? _qpAdim;
    private double? _ipOrani;
    private double? _pbOrani;
    private int? _kromaQpOfseti;
    private double? _qcomp;
    private double? _cplxBlur;
    private double? _qBlur;
    private string? _cqm;
    private int? _aqModu;
    private double? _aqGucu;

    // --- Gelişmiş
    private int? _vbvMaks;
    private int? _vbvTampon;
    private double? _vbvBaslangic;
    private string? _nalHrd;
    private bool _dolgu;
    private bool _aud;
    private bool _picStruct;
    private bool _blurayUyumlu;
    private bool _kisitliIntra;
    private string _ekParametreler = string.Empty;

    public string OnAyar { get => _onAyar; set => Set(ref _onAyar, value); }

    /// <summary>x264 --tune (boş: yok).</summary>
    public string Ayar { get => _ayar; set => Set(ref _ayar, value); }

    /// <summary>baseline, main, high, high10, high422, high444; boş: otomatik.</summary>
    public string Profil { get => _profil; set => Set(ref _profil, value); }

    /// <summary>Ör. 5.0; boş: otomatik.</summary>
    public string Seviye { get => _seviye; set => Set(ref _seviye, value); }

    public X264Modu Mod { get => _mod; set => Set(ref _mod, value); }

    private double? _crfTavani;
    public double? CrfTavani { get => _crfTavani; set => Set(ref _crfTavani, value is { } v ? Math.Clamp(v, 0, 51) : null); }

    public double Crf { get => _crf; set => Set(ref _crf, Math.Clamp(value, 0, 51)); }

    public int Qp { get => _qp; set => Set(ref _qp, Math.Clamp(value, 0, 69)); }

    /// <summary>kb/s (ortalama, 2/3 geçiş ve CBR modlarında).</summary>
    public int BitHizi { get => _bitHizi; set => Set(ref _bitHizi, Math.Clamp(value, 1, 1_000_000)); }

    public bool HizliIlkGecis { get => _hizliIlkGecis; set => Set(ref _hizliIlkGecis, value); }

    public int? IsParcacigi { get => _isParcacigi; set => Set(ref _isParcacigi, value); }

    public int? IleriBakisIsParcacigi { get => _ileriBakisIsParcacigi; set => Set(ref _ileriBakisIsParcacigi, value); }

    public string? Me { get => _me; set => Set(ref _me, Bos(value)); }

    public int? MeAraligi { get => _meAraligi; set => Set(ref _meAraligi, value); }

    public int? AltPiksel { get => _altPiksel; set => Set(ref _altPiksel, value); }

    public string? DogrudanMv { get => _dogrudanMv; set => Set(ref _dogrudanMv, Bos(value)); }

    public int? AgirlikliP { get => _agirlikliP; set => Set(ref _agirlikliP, value); }

    public bool AgirlikliB { get => _agirlikliB; set => Set(ref _agirlikliB, value); }

    public bool? KarisikRef { get => _karisikRef; set => Set(ref _karisikRef, value); }

    public bool? KromaMe { get => _kromaMe; set => Set(ref _kromaMe, value); }

    public int? Ref { get => _ref; set => Set(ref _ref, value); }

    public int? BKare { get => _bKare; set => Set(ref _bKare, value); }

    public int? BSapma { get => _bSapma; set => Set(ref _bSapma, value); }

    public int? BUyarlamali { get => _bUyarlamali; set => Set(ref _bUyarlamali, value); }

    public string? BPiramit { get => _bPiramit; set => Set(ref _bPiramit, Bos(value)); }

    public int? IleriBakis { get => _ileriBakis; set => Set(ref _ileriBakis, value); }

    public int? DilimBayt { get => _dilimBayt; set => Set(ref _dilimBayt, value is > 0 ? value : null); }

    public int? Dilim { get => _dilim; set => Set(ref _dilim, value); }

    public bool Deblock { get => _deblock; set => Set(ref _deblock, value); }

    public int? DeblockAlfa { get => _deblockAlfa; set => Set(ref _deblockAlfa, value); }

    public int? DeblockBeta { get => _deblockBeta; set => Set(ref _deblockBeta, value); }

    public bool Cabac { get => _cabac; set => Set(ref _cabac, value); }

    /// <summary>Geçmeli (interlaced) kodlama.</summary>
    public bool Gecmeli { get => _gecmeli; set => Set(ref _gecmeli, value); }

    public string? Bolumler { get => _bolumler; set => Set(ref _bolumler, Bos(value)); }

    public bool? Dct8x8 { get => _dct8x8; set => Set(ref _dct8x8, value); }

    public int? Trellis { get => _trellis; set => Set(ref _trellis, value); }

    public double? PsyRd { get => _psyRd; set => Set(ref _psyRd, value); }

    public double? PsyTrellis { get => _psyTrellis; set => Set(ref _psyTrellis, value); }

    public bool Psy { get => _psy; set => Set(ref _psy, value); }

    public int? OluBolgeInter { get => _oluBolgeInter; set => Set(ref _oluBolgeInter, value); }

    public int? OluBolgeIntra { get => _oluBolgeIntra; set => Set(ref _oluBolgeIntra, value); }

    public int? GurultuAzaltma { get => _gurultuAzaltma; set => Set(ref _gurultuAzaltma, value); }

    public bool? MbAgaci { get => _mbAgaci; set => Set(ref _mbAgaci, value); }

    public bool? HizliPAtlama { get => _hizliPAtlama; set => Set(ref _hizliPAtlama, value); }

    public bool? DctSeyreltme { get => _dctSeyreltme; set => Set(ref _dctSeyreltme, value); }

    public int? QpMin { get => _qpMin; set => Set(ref _qpMin, value); }

    public int? QpMax { get => _qpMax; set => Set(ref _qpMax, value); }

    public int? QpAdim { get => _qpAdim; set => Set(ref _qpAdim, value); }

    public double? IpOrani { get => _ipOrani; set => Set(ref _ipOrani, value); }

    public double? PbOrani { get => _pbOrani; set => Set(ref _pbOrani, value); }

    public int? KromaQpOfseti { get => _kromaQpOfseti; set => Set(ref _kromaQpOfseti, value); }

    public double? Qcomp { get => _qcomp; set => Set(ref _qcomp, value); }

    public double? CplxBlur { get => _cplxBlur; set => Set(ref _cplxBlur, value); }

    public double? QBlur { get => _qBlur; set => Set(ref _qBlur, value); }

    public string? Cqm { get => _cqm; set => Set(ref _cqm, Bos(value)); }

    public int? AqModu { get => _aqModu; set => Set(ref _aqModu, value); }

    public double? AqGucu { get => _aqGucu; set => Set(ref _aqGucu, value); }

    public int? VbvMaks { get => _vbvMaks; set => Set(ref _vbvMaks, value); }

    public int? VbvTampon { get => _vbvTampon; set => Set(ref _vbvTampon, value); }

    public double? VbvBaslangic { get => _vbvBaslangic; set => Set(ref _vbvBaslangic, value); }

    public string? NalHrd { get => _nalHrd; set => Set(ref _nalHrd, Bos(value)); }

    public bool Dolgu { get => _dolgu; set => Set(ref _dolgu, value); }

    public bool Aud { get => _aud; set => Set(ref _aud, value); }

    public bool PicStruct { get => _picStruct; set => Set(ref _picStruct, value); }

    public bool BlurayUyumlu { get => _blurayUyumlu; set => Set(ref _blurayUyumlu, value); }

    public bool KisitliIntra { get => _kisitliIntra; set => Set(ref _kisitliIntra, value); }

    /// <summary>x264-params sonuna eklenecek serbest ayarlar (anahtar=değer:anahtar=değer).</summary>
    public string EkParametreler { get => _ekParametreler; set => Set(ref _ekParametreler, value ?? string.Empty); }

    [JsonIgnore]
    public string ModOzeti => Mod switch
    {
        X264Modu.Crf => "CRF " + Bicim.Sayi(Crf),
        X264Modu.SabitQp => "Sabit QP " + Qp,
        X264Modu.OrtalamaBitHizi => Bicim.BitHizi(BitHizi) + " ortalama",
        X264Modu.IkiGecis => Bicim.BitHizi(BitHizi) + " · 2 geçiş",
        X264Modu.UcGecis => Bicim.BitHizi(BitHizi) + " · 3 geçiş",
        _ => Bicim.BitHizi(BitHizi) + " CBR",
    };

    [JsonIgnore]
    public override string Ozet =>
        $"x264 · {ModOzeti} · {OnAyar} · {Bicim.ProfilSeviye(Profil, Seviye)}";

    protected override IEnumerable<string> EkBildirimler(string? name) => [nameof(ModOzeti)];

    private static string? Bos(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

/// <summary>NVENC H.264 (ekran kartı) ayarları.</summary>
public sealed class NvencAyarlari : Gozlenebilir
{
    private string _onAyar = "p7";
    private string _ayar = "hq";
    private string _profil = "high";
    private string _seviye = string.Empty;
    private NvencModu _mod = NvencModu.SabitKalite;
    private int _cq = 19;
    private int _qp = 20;
    private int _bitHizi = 12000;
    private int? _maksBitHizi;
    private int? _tampon;
    private string _cokGecis = "fullres";
    private int? _ileriBakis = 32;
    private bool _uzamsalAq = true;
    private int _aqGucu = 8;
    private bool _zamansalAq = true;
    private int? _bKare = 3;
    private string _bRefModu = "middle";
    private bool _uyarlamaliB = true;
    private int? _ref;
    private bool _agirlikliTahmin;
    private string _kodlama = "cabac";
    private bool _gpuCozme;
    private string _ekParametreler = string.Empty;

    /// <summary>p1 (en hızlı) … p7 (en kaliteli).</summary>
    public string OnAyar { get => _onAyar; set => Set(ref _onAyar, value); }

    /// <summary>hq, ll, ull, lossless.</summary>
    public string Ayar { get => _ayar; set => Set(ref _ayar, value); }

    /// <summary>baseline, main, high, high444p; boş: otomatik.</summary>
    public string Profil { get => _profil; set => Set(ref _profil, value); }

    public string Seviye { get => _seviye; set => Set(ref _seviye, value); }

    public NvencModu Mod { get => _mod; set => Set(ref _mod, value); }

    public int Cq { get => _cq; set => Set(ref _cq, Math.Clamp(value, 0, 51)); }

    public int Qp { get => _qp; set => Set(ref _qp, Math.Clamp(value, 0, 51)); }

    public int BitHizi { get => _bitHizi; set => Set(ref _bitHizi, Math.Clamp(value, 1, 1_000_000)); }

    public int? MaksBitHizi { get => _maksBitHizi; set => Set(ref _maksBitHizi, value); }

    public int? Tampon { get => _tampon; set => Set(ref _tampon, value); }

    /// <summary>disabled, qres, fullres.</summary>
    public string CokGecis { get => _cokGecis; set => Set(ref _cokGecis, value); }

    /// <summary>
    /// Önden bakış (kare). Boşsa kartın ön ayarınınki: p7'de kart yine önden bakar (sahne değişiminde anahtar kare,
    /// uyarlamalı B-kare; kullanıcının kartında ölçüldü), yani boş "kapalı" demek değildir.
    /// </summary>
    public int? IleriBakis { get => _ileriBakis; set => Set(ref _ileriBakis, value); }

    public bool UzamsalAq { get => _uzamsalAq; set => Set(ref _uzamsalAq, value); }

    public int AqGucu { get => _aqGucu; set => Set(ref _aqGucu, Math.Clamp(value, 1, 15)); }

    public bool ZamansalAq { get => _zamansalAq; set => Set(ref _zamansalAq, value); }

    public int? BKare { get => _bKare; set => Set(ref _bKare, value); }

    /// <summary>disabled, each, middle.</summary>
    public string BRefModu { get => _bRefModu; set => Set(ref _bRefModu, value); }

    /// <summary>
    /// Uyarlamalı B-kare (b_adapt). Açıkken kart hızlı sahnelerde B-kare yerine P-kare koyabilir; kapalıyken B-kareler
    /// hep aynı dizilir (1 B-karede IPBPB). Kullanıcının kartında ölçüldü (0.13.1, 38m örneği, 193 kare, 1 B-kare): p7'de
    /// önden bakış kutusu boşken de kart B-kareleri uyarlıyordu (73 B-kare, hızlı yerlerde PPPP); "-b_adapt 0" ile 90
    /// B-kare, her GOP IPBPB…BPP (önden bakış boşken de 16'yken de).
    /// </summary>
    private int? _ileriBakisSeviyesi;
    public int? IleriBakisSeviyesi
    {
        get => _ileriBakisSeviyesi;
        set => Set(ref _ileriBakisSeviyesi, value is { } n ? Math.Clamp(n, 0, 3) : null);
    }

    private int? _qpMin;
    public int? QpMin { get => _qpMin; set => Set(ref _qpMin, value is { } v ? Math.Clamp(v, 0, 51) : null); }

    private int? _qpMax;
    public int? QpMax { get => _qpMax; set => Set(ref _qpMax, value is { } v ? Math.Clamp(v, 0, 51) : null); }

    private int? _cbQpOfseti;
    public int? CbQpOfseti { get => _cbQpOfseti; set => Set(ref _cbQpOfseti, value is { } v ? Math.Clamp(v, -12, 12) : null); }

    private int? _crQpOfseti;
    public int? CrQpOfseti { get => _crQpOfseti; set => Set(ref _crQpOfseti, value is { } v ? Math.Clamp(v, -12, 12) : null); }

    private bool _sikiGop;
    public bool SikiGop { get => _sikiGop; set => Set(ref _sikiGop, value); }

    public bool UyarlamaliB { get => _uyarlamaliB; set => Set(ref _uyarlamaliB, value); }

    public int? Ref { get => _ref; set => Set(ref _ref, value); }

    public bool AgirlikliTahmin { get => _agirlikliTahmin; set => Set(ref _agirlikliTahmin, value); }

    /// <summary>cabac, cavlc.</summary>
    public string Kodlama { get => _kodlama; set => Set(ref _kodlama, value); }

    /// <summary>Kaynağı da ekran kartıyla çöz (NVDEC).</summary>
    public bool GpuCozme { get => _gpuCozme; set => Set(ref _gpuCozme, value); }

    /// <summary>Komuta eklenecek serbest ffmpeg seçenekleri (ör. -surfaces 32).</summary>
    public string EkParametreler { get => _ekParametreler; set => Set(ref _ekParametreler, value ?? string.Empty); }

    /// <summary>
    /// Kayıpsız ayar (tune lossless): görüntü bit bit aynı kalır. ffmpeg kodlama modunu, kaliteyi ve profili yok
    /// sayar (nvenc.c: sabit QP 0); dosyanın profili her zaman High 4:4:4 Predictive olur. Uyarlamalı niceleme (AQ)
    /// kayıpsızda yoktur: kart açılmaz ("Adaptive quantization is not supported with lossless encoding").
    /// </summary>
    [JsonIgnore]
    public bool Kayipsiz => Ayar == "lossless";

    [JsonIgnore]
    public string ModOzeti => Kayipsiz ? "Kayıpsız" : Mod switch
    {
        NvencModu.SabitKalite => "Sabit kalite " + Cq,
        NvencModu.SabitQp => "Sabit QP " + Qp,
        NvencModu.DegiskenBitHizi => Bicim.BitHizi(BitHizi) + " VBR",
        _ => Bicim.BitHizi(BitHizi) + " CBR",
    };

    [JsonIgnore]
    public override string Ozet =>
        $"NVENC · {ModOzeti} · {OnAyar} · {Bicim.ProfilSeviye(Kayipsiz ? "high444p" : Profil, Seviye)}";

    protected override IEnumerable<string> EkBildirimler(string? name) => [nameof(ModOzeti), nameof(Kayipsiz)];
}

// ------------------------------------------------------------------------------- Ses

public sealed class SesAyarlari : Gozlenebilir
{
    private SesKaynagi _kaynak = SesKaynagi.AyniAdliDosyaOncelikli;
    private int _gecikme;
    private double _seviye;
    private int? _ornekHizi = 48000;
    private DonusumKalitesi _kalite = DonusumKalitesi.Yuksek;
    private Titresim _titresim = Titresim.Yok;
    private KanalModu _kanal = KanalModu.Stereo;
    private SesKodlayici _kodlayici = SesKodlayici.FdkAac;
    private FdkAyarlari _fdk = new();
    private WavBitDerinligi _wavBit = WavBitDerinligi.Bit24;
    private bool _sinirlayici = true;
    private double _sinirlayiciTavan = -1;
    private bool _esitleme;
    private double _esitlemeHedef = -14;
    private EsitlemeYonu _esitlemeYonu = EsitlemeYonu.YalnizcaYukselt;

    public SesAyarlari()
    {
        Izle(_fdk);
    }

    public SesKaynagi Kaynak { get => _kaynak; set => Set(ref _kaynak, value); }

    /// <summary>Milisaniye; eksi değer sesi öne alır (baştan keser).</summary>
    public int Gecikme { get => _gecikme; set => Set(ref _gecikme, Math.Clamp(value, -60_000, 60_000)); }

    /// <summary>Desibel; 0 değiştirmez.</summary>
    public double Seviye { get => _seviye; set => Set(ref _seviye, Math.Clamp(Math.Round(value, 1), -60, 30)); }

    /// <summary>Hz; null: kaynakla aynı. Ayar dosyasında 1 Hz'in altı "kaynakla aynı" sayılır, 768 kHz'in üstü 768 kHz.</summary>
    public int? OrnekHizi { get => _ornekHizi; set => Set(ref _ornekHizi, value is > 0 ? Math.Min(value.Value, 768_000) : null); }

    public DonusumKalitesi Kalite { get => _kalite; set => Set(ref _kalite, value); }

    public Titresim Titresim { get => _titresim; set => Set(ref _titresim, value); }

    public KanalModu Kanal { get => _kanal; set => Set(ref _kanal, value); }

    public SesKodlayici Kodlayici { get => _kodlayici; set => Set(ref _kodlayici, value); }

    public FdkAyarlari Fdk { get => _fdk; set => Bagla(ref _fdk, value); }

    public WavBitDerinligi WavBit { get => _wavBit; set => Set(ref _wavBit, value); }

    /// <summary>
    /// Tepe sınırlayıcı: çıktının gerçek tepesi (örneklerin arası dahil; AAC'de çözülen sesinki) hiçbir zaman tavanı
    /// aşmaz, taşma (cızırtı) olmaz. Ses önce kodlanıp ölçülür: AAC kodlaması ya da örnekleme hızı dönüşümü tepeyi
    /// yükseltiyorsa sınırlayıcı o kadar aşağıda çalışır; ses yükseltilmese de tepesi tavanı aşan seste tepeleri tutar.
    /// Tepesi tavanın altında kalan sese dokunmaz.
    /// </summary>
    public bool Sinirlayici { get => _sinirlayici; set => Set(ref _sinirlayici, value); }

    /// <summary>Sınırlayıcının tavanı (dB, tam ölçeğe göre); LUFS eşitlemede gerçek tepe (dBTP) sınırı da budur.</summary>
    public double SinirlayiciTavan { get => _sinirlayiciTavan; set => Set(ref _sinirlayiciTavan, Math.Clamp(Math.Round(value, 1), -12, -0.1)); }

    /// <summary>
    /// LUFS eşitleme (EBU R128): ses önce ölçülür, sonra hedef yüksekliğe getirilir (iki geçiş). TikTok ve YouTube
    /// varsayılanında açık (<see cref="Varsayilanlar.PlatformSesi"/>); burada kapalı başlar ki eşitlemeden önce
    /// kaydedilmiş ön ayarlar (alanı yok) kaydedildiği gibi, eşitlemesiz yüklensin.
    /// </summary>
    public bool Esitleme { get => _esitleme; set => Set(ref _esitleme, value); }

    /// <summary>LUFS eşitlemenin hedefi (tümleşik yükseklik, LUFS).</summary>
    public double EsitlemeHedef { get => _esitlemeHedef; set => Set(ref _esitlemeHedef, Math.Clamp(Math.Round(value, 1), -40, -5)); }

    /// <summary>LUFS eşitlemenin yönü: yalnızca kısık sesi yükselt (varsayılan) ya da iki yönde.</summary>
    public EsitlemeYonu EsitlemeYonu { get => _esitlemeYonu; set => Set(ref _esitlemeYonu, value); }

    /// <summary>
    /// Sınırlayıcı bu ayarlarla devreye girebilir mi: açık (tepesi tavanı aşan seste) ya da LUFS eşitleme sesi
    /// yükseltiyor (kutu kapalı olsa da).
    /// </summary>
    [JsonIgnore]
    public bool SinirlayiciEtkin => Sinirlayici || Esitleme;

    [JsonIgnore]
    public string KaynakOzeti => Kaynak switch
    {
        SesKaynagi.AyniAdliDosyaOncelikli => "Aynı adlı ses dosyası (yoksa videonun sesi)",
        SesKaynagi.VideonunSesi => "Videonun kendi sesi",
        _ => "Sessiz",
    };

    [JsonIgnore]
    public string GecikmeOzeti => Gecikme == 0 ? "Yok" : $"{Gecikme} ms";

    [JsonIgnore]
    public string SeviyeOzeti
    {
        get
        {
            var metin = Seviye == 0 ? "Değişmez (0 dB)" : $"{(Seviye > 0 ? "+" : string.Empty)}{Bicim.Sayi(Seviye)} dB";
            if (Esitleme)
            {
                metin += $" · {Bicim.Sayi(EsitlemeHedef)} LUFS" + (EsitlemeYonu == EsitlemeYonu.YalnizcaYukselt ? " (yalnızca yükseltme)" : string.Empty);
            }

            if (Sinirlayici)
            {
                metin += $" · sınırlayıcı {Bicim.Sayi(SinirlayiciTavan)} dB";
            }

            return metin;
        }
    }

    [JsonIgnore]
    public string OrnekHiziOzeti => (OrnekHizi is { } hz ? Bicim.Khz(hz) : "Kaynakla aynı") + " · " + KaliteMetni(Kalite)
        + (Titresim == Titresim.Yok ? string.Empty : " · titreşim");

    [JsonIgnore]
    public string KanalOzeti => Kanal switch
    {
        KanalModu.Stereo => "Stereo",
        KanalModu.Mono => "Mono",
        _ => "Kaynakla aynı",
    };

    [JsonIgnore]
    public string KodlayiciOzeti => Kodlayici == SesKodlayici.FdkAac
        ? Fdk.Ozet
        : "WAV · " + WavMetni(WavBit) + " · MOV kabı";

    [JsonIgnore]
    public override string Ozet => KaynakOzeti;

    protected override IEnumerable<string> EkBildirimler(string? name) =>
        [nameof(KaynakOzeti), nameof(GecikmeOzeti), nameof(SeviyeOzeti), nameof(OrnekHiziOzeti), nameof(KanalOzeti), nameof(KodlayiciOzeti)];

    public static string KaliteMetni(DonusumKalitesi k) => k switch
    {
        DonusumKalitesi.Yuksek => "yüksek kalite",
        DonusumKalitesi.CokYuksek => "çok yüksek kalite",
        _ => "en yüksek kalite",
    };

    public static string WavMetni(WavBitDerinligi b) => b switch
    {
        WavBitDerinligi.Bit16 => "16 bit",
        WavBitDerinligi.Bit24 => "24 bit",
        WavBitDerinligi.Bit32 => "32 bit",
        _ => "32 bit float",
    };
}

public sealed class FdkAyarlari : Gozlenebilir
{
    private string _profil = "aac_low";
    private FdkModu _mod = FdkModu.Cbr;
    private int _bitHizi = 128;
    private int _kesim;
    private bool _afterburner = true;
    private string _sinyal = "default";
    private int? _drcProfili;
    private int? _sikistirmaProfili;
    private int? _drcHedef;
    private int? _sikistirmaHedef;
    private int? _programSeviyesi;

    /// <summary>aac_low (LC), aac_he (HE-AAC), aac_he_v2 (HE-AAC v2), aac_ld, aac_eld.</summary>
    public string Profil { get => _profil; set => Set(ref _profil, value); }

    public FdkModu Mod { get => _mod; set => Set(ref _mod, value); }

    /// <summary>kb/s (CBR).</summary>
    public int BitHizi { get => _bitHizi; set => Set(ref _bitHizi, Math.Clamp(value, 8, 800)); }

    /// <summary>
    /// Kesim frekansı (Hz); 0: otomatik. En çok 20000 (FFmpeg'in FDK AAC sınırı; üstü kodlayıcıyı açmaz). En az
    /// sınırı örnekleme hızına bağlıdır (48 kHz'te 188): komut yazılırken ona yükseltilir.
    /// </summary>
    public int Kesim { get => _kesim; set => Set(ref _kesim, Math.Clamp(value, 0, EnCokKesim)); }

    public const int EnCokKesim = 20000;

    public bool Afterburner { get => _afterburner; set => Set(ref _afterburner, value); }

    /// <summary>default, implicit, explicit_sbr, explicit_hierarchical.</summary>
    public string Sinyal { get => _sinyal; set => Set(ref _sinyal, value); }

    public int? DrcProfili { get => _drcProfili; set => Set(ref _drcProfili, value); }

    public int? SikistirmaProfili { get => _sikistirmaProfili; set => Set(ref _sikistirmaProfili, value); }

    public int? DrcHedef { get => _drcHedef; set => Set(ref _drcHedef, Seviye(value)); }

    public int? SikistirmaHedef { get => _sikistirmaHedef; set => Set(ref _sikistirmaHedef, Seviye(value)); }

    public int? ProgramSeviyesi { get => _programSeviyesi; set => Set(ref _programSeviyesi, Seviye(value)); }

    /// <summary>DRC / sıkıştırma hedefi ve program seviyesi: FFmpeg'de -31 ile 0 dB arası (dışı kodlayıcıyı açmaz).</summary>
    private static int? Seviye(int? v) => v is { } x ? Math.Clamp(x, -31, 0) : null;

    [JsonIgnore]
    public override string Ozet =>
        "FDK AAC · " + ProfilAdi(Profil) + " · " + (Mod == FdkModu.Cbr ? $"CBR {BitHizi} kb/s" : "VBR " + ((int)Mod));

    public static string ProfilAdi(string p) => p switch
    {
        "aac_low" => "LC",
        "aac_he" => "HE-AAC",
        "aac_he_v2" => "HE-AAC v2",
        "aac_ld" => "LD",
        "aac_eld" => "ELD",
        _ => p,
    };
}

// ------------------------------------------------------------------------------- Anahtar kare

public sealed class AnahtarKareAyarlari : Gozlenebilir
{
    private AralikBirimi _birim = AralikBirimi.Kare;
    private double? _enBuyuk = 50;
    private double? _enKucuk = 26;
    private int? _sahneDegisimi = 0;
    private bool _acikGop;
    private bool _intraYenileme;

    public AralikBirimi Birim { get => _birim; set => Set(ref _birim, value); }

    /// <summary>İki anahtar kare arası en fazla (kare ya da saniye); null: kodlayıcı varsayılanı.</summary>
    public double? EnBuyuk { get => _enBuyuk; set => Set(ref _enBuyuk, value); }

    /// <summary>En az (kare ya da saniye); null: otomatik.</summary>
    public double? EnKucuk { get => _enKucuk; set => Set(ref _enKucuk, value); }

    /// <summary>Sahne değişiminde anahtar kare eşiği (x264 scenecut); 0: kapalı, null: varsayılan (40).</summary>
    public int? SahneDegisimi { get => _sahneDegisimi; set => Set(ref _sahneDegisimi, value); }

    public bool AcikGop { get => _acikGop; set => Set(ref _acikGop, value); }

    public bool IntraYenileme { get => _intraYenileme; set => Set(ref _intraYenileme, value); }

    [JsonIgnore]
    public string AralikOzeti
    {
        get
        {
            var b = Birim == AralikBirimi.Saniye ? "sn" : "kare";
            var buyuk = EnBuyuk is { } x ? $"en fazla {Bicim.Sayi(x)} {b}" : "en fazla varsayılan";
            var kucuk = EnKucuk is { } y ? $"en az {Bicim.Sayi(y)} {b}" : "en az otomatik";
            if (Birim == AralikBirimi.Kare30)
            {
                // Ör. "en fazla 50 kare · en az 26 kare (30 fps'e göre; 60 fps'te 100 / 51)"
                var ornek = AnahtarKareHesabi.Aralik(this, 60);
                var altmis = ornek.EnBuyuk is { } g
                    ? $"; 60 fps'te {g}" + (ornek.EnKucuk is { } m ? $" / {m}" : string.Empty)
                    : string.Empty;
                return $"{buyuk} · {kucuk} (30 fps'e göre{altmis})";
            }

            return $"{buyuk} · {kucuk}";
        }
    }

    [JsonIgnore]
    public string SahneOzeti => SahneDegisimi switch
    {
        null => "Varsayılan (40)",
        0 => "Kapalı",
        { } v => "Eşik " + v,
    };

    [JsonIgnore]
    public override string Ozet => AralikOzeti;

    [JsonIgnore]
    public string DigerOzeti => (AcikGop ? "Açık GOP" : "Kapalı GOP") + (IntraYenileme ? " · intra yenileme" : string.Empty);

    protected override IEnumerable<string> EkBildirimler(string? name) =>
        [nameof(AralikOzeti), nameof(SahneOzeti), nameof(DigerOzeti)];
}

// ------------------------------------------------------------------------------- Biçim

/// <summary>Türkçe sayı / birim biçimleri (arayüz) ve komut satırı için değişmez biçim.</summary>
public static class Bicim
{
    public static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    public static string Sayi(double v) => v.ToString("0.##", Tr);

    public static string BitHizi(int kbps) => kbps >= 1000 && kbps % 100 == 0
        ? (kbps / 1000.0).ToString("0.#", Tr) + " Mb/s"
        : kbps.ToString(Tr) + " kb/s";

    public static string Khz(int hz) => (hz / 1000.0).ToString("0.###", Tr) + " kHz";

    public static string ProfilSeviye(string profil, string seviye)
    {
        if (profil == "kaynak" && seviye == "kaynak")
        {
            return "Profil ve seviye kaynakla aynı";
        }

        var p = string.IsNullOrEmpty(profil) ? "Otomatik profil" : ProfilAdi(profil);
        return seviye switch
        {
            "" => p + " (seviye otomatik)",
            "kaynak" => p + " (seviye kaynakla aynı)",
            _ => $"{p}@L{seviye}",
        };
    }

    public static string ProfilAdi(string p) => p switch
    {
        "baseline" => "Baseline",
        "main" => "Main",
        "high" => "High",
        "high10" => "High 10",
        "high422" => "High 4:2:2",
        "high444" => "High 4:4:4",
        "high444p" => "High 4:4:4",
        "kaynak" => "Kaynak profili",
        _ => p,
    };

    /// <summary>"30000/1001" → "29,97".</summary>
    public static string KareHiziMetni(string kesir) =>
        KesirCoz(kesir) is { } f ? f.ToString("0.###", Tr) : kesir;

    public static double? KesirCoz(string? kesir)
    {
        if (string.IsNullOrWhiteSpace(kesir))
        {
            return null;
        }

        var parts = kesir.Split('/');
        if (parts.Length == 2
            && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var a)
            && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var b)
            && a > 0 && b > 0)
        {
            return a / b;
        }

        return double.TryParse(kesir, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v > 0 ? v : null;
    }
}
