using System.Text.Json.Serialization;

namespace ReliosExport.Core.Ayarlar;

public enum HevcModu { Kalite, SabitQp, BitHizi, IkiGecis, Cbr, Kayipsiz }

public abstract class HevcAyarlari : Gozlenebilir
{
    private HevcModu _mod = HevcModu.Kalite;
    public HevcModu Mod { get => _mod; set => Set(ref _mod, value); }

    private string _onAyar = "medium";
    public string OnAyar { get => _onAyar; set => Set(ref _onAyar, value); }

    private string _ayar = "";
    public string Ayar { get => _ayar; set => Set(ref _ayar, value); }

    private bool _onBit;
    public bool OnBit { get => _onBit; set => Set(ref _onBit, value); }

    private int _kalite = 23;
    public int Kalite { get => _kalite; set => Set(ref _kalite, Math.Clamp(value, 0, 51)); }

    private int _qp = 23;
    public int Qp { get => _qp; set => Set(ref _qp, Math.Clamp(value, 0, 51)); }

    private int _bitHizi = 8000;
    public int BitHizi { get => _bitHizi; set => Set(ref _bitHizi, Math.Clamp(value, 1, 1000000)); }

    private int? _maksBitHizi;
    public int? MaksBitHizi { get => _maksBitHizi; set => Set(ref _maksBitHizi, value is { } v ? Math.Clamp(v, 1, 1000000) : null); }

    private int? _tampon;
    public int? Tampon { get => _tampon; set => Set(ref _tampon, value is { } v ? Math.Clamp(v, 1, 2000000) : null); }

    private int? _bKare;
    public int? BKare { get => _bKare; set => Set(ref _bKare, value is { } v ? Math.Clamp(v, 0, this is X265Ayarlari ? 16 : 4) : null); }

    private int? _ileriBakis;
    public int? IleriBakis { get => _ileriBakis; set => Set(ref _ileriBakis, value is { } v ? Math.Clamp(v, 0, this is X265Ayarlari ? 250 : 32) : null); }

    [JsonIgnore]
    public override string Ozet => Mod switch
    {
        HevcModu.Kalite => $"{(this is X265Ayarlari ? "CRF" : "CQ")} {Kalite} · {OnAyar}",
        HevcModu.Kayipsiz => $"Kayıpsız · {OnAyar}",
        HevcModu.SabitQp => $"QP {Qp} · {OnAyar}",
        _ => $"{Mod} · {BitHizi} kb/s · {OnAyar}",
    };
}

public sealed class X265Ayarlari : HevcAyarlari
{
    private int? _uyarlamaliB;
    public int? UyarlamaliB { get => _uyarlamaliB; set => Set(ref _uyarlamaliB, value is { } v ? Math.Clamp(v, 0, 2) : null); }

    private bool? _bPiramit;
    public bool? BPiramit { get => _bPiramit; set => Set(ref _bPiramit, value); }

    private bool? _agirlikliP;
    public bool? AgirlikliP { get => _agirlikliP; set => Set(ref _agirlikliP, value); }

    private bool? _agirlikliB;
    public bool? AgirlikliB { get => _agirlikliB; set => Set(ref _agirlikliB, value); }

    private int? _qpMin;
    public int? QpMin { get => _qpMin; set => Set(ref _qpMin, value is { } v ? Math.Clamp(v, 0, 69) : null); }

    private int? _qpMax;
    public int? QpMax { get => _qpMax; set => Set(ref _qpMax, value is { } v ? Math.Clamp(v, 0, 69) : null); }

    private int? _cbQpOfseti;
    public int? CbQpOfseti { get => _cbQpOfseti; set => Set(ref _cbQpOfseti, value is { } v ? Math.Clamp(v, -12, 12) : null); }

    private int? _crQpOfseti;
    public int? CrQpOfseti { get => _crQpOfseti; set => Set(ref _crQpOfseti, value is { } v ? Math.Clamp(v, -12, 12) : null); }

    private int? _referans;
    public int? Referans { get => _referans; set => Set(ref _referans, value is { } v ? Math.Clamp(v, 1, 6) : null); }

    private string _hareket = "";
    public string Hareket { get => _hareket; set => Set(ref _hareket, value); }

    private int? _altPiksel;
    public int? AltPiksel { get => _altPiksel; set => Set(ref _altPiksel, value is { } v ? Math.Clamp(v, 0, 7) : null); }

    private int? _aramaAraligi;
    public int? AramaAraligi { get => _aramaAraligi; set => Set(ref _aramaAraligi, value is { } v ? Math.Clamp(v, 4, 256) : null); }

    private int? _rd;
    public int? Rd { get => _rd; set => Set(ref _rd, value is { } v ? Math.Clamp(v, 1, 6) : null); }

    private int? _aqModu;
    public int? AqModu { get => _aqModu; set => Set(ref _aqModu, value is { } v ? Math.Clamp(v, 0, 4) : null); }

    private double? _aqGucu;
    public double? AqGucu { get => _aqGucu; set => Set(ref _aqGucu, value is { } v ? Math.Clamp(v, 0, 3) : null); }

    private double? _psyRd;
    public double? PsyRd { get => _psyRd; set => Set(ref _psyRd, value is { } v ? Math.Clamp(v, 0, 5) : null); }

    private double? _psyRdoq;
    public double? PsyRdoq { get => _psyRdoq; set => Set(ref _psyRdoq, value is { } v ? Math.Clamp(v, 0, 50) : null); }

    private int? _rdoq;
    public int? Rdoq { get => _rdoq; set => Set(ref _rdoq, value is { } v ? Math.Clamp(v, 0, 2) : null); }

    private bool? _deblock;
    public bool? Deblock { get => _deblock; set => Set(ref _deblock, value); }

    private int? _deblockTc;
    public int? DeblockTc { get => _deblockTc; set => Set(ref _deblockTc, value is { } v ? Math.Clamp(v, -6, 6) : null); }

    private int? _deblockBeta;
    public int? DeblockBeta { get => _deblockBeta; set => Set(ref _deblockBeta, value is { } v ? Math.Clamp(v, -6, 6) : null); }

    private bool? _sao;
    public bool? Sao { get => _sao; set => Set(ref _sao, value); }

    /// <summary>
    /// x265 limit-sao (0.24.0): SAO kararını kareler arası tahmine, CTU'nun uzamsal ilişkisine ve parlaklık / renk
    /// ilişkisine göre erken bitirir. null: x265'in kendi değeri (kapalı). SAO kapalıyken (<see cref="Sao"/> false)
    /// komuta yazılmaz; seçim saklanır, SAO yeniden açılınca geri gelir. Boşken ayar dosyasına yazılmaz: 0.23.9'un
    /// yazdığı biçim değişmez (eski sürüm bilmediği alanı zaten okumaz).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? LimitSao { get => _limitSao; set => Set(ref _limitSao, value); }
    private bool? _limitSao;

    private bool? _cuTree;
    public bool? CuTree { get => _cuTree; set => Set(ref _cuTree, value); }

    private bool? _wpp;
    public bool? Wpp { get => _wpp; set => Set(ref _wpp, value); }

    private int? _isParcacigi;
    public int? IsParcacigi { get => _isParcacigi; set => Set(ref _isParcacigi, value is { } v ? Math.Clamp(v, 1, 16) : null); }

    private int? _ctu;
    public int? Ctu { get => _ctu; set => Set(ref _ctu, value is 16 or 32 or 64 ? value : null); }

}

public sealed class HevcNvencAyarlari : HevcAyarlari
{
    public HevcNvencAyarlari() { OnAyar = "p5"; Ayar = "hq"; }

    private int? _qpMin;
    public int? QpMin { get => _qpMin; set => Set(ref _qpMin, value is { } v ? Math.Clamp(v, 0, 51) : null); }

    private int? _qpMax;
    public int? QpMax { get => _qpMax; set => Set(ref _qpMax, value is { } v ? Math.Clamp(v, 0, 51) : null); }

    private int? _cbQpOfseti;
    public int? CbQpOfseti { get => _cbQpOfseti; set => Set(ref _cbQpOfseti, value is { } v ? Math.Clamp(v, -12, 12) : null); }

    private int? _crQpOfseti;
    public int? CrQpOfseti { get => _crQpOfseti; set => Set(ref _crQpOfseti, value is { } v ? Math.Clamp(v, -12, 12) : null); }

    private string _cokGecis = "disabled";
    public string CokGecis { get => _cokGecis; set => Set(ref _cokGecis, value); }

    private int? _ileriBakisSeviyesi;
    public int? IleriBakisSeviyesi
    {
        get => _ileriBakisSeviyesi;
        set => Set(ref _ileriBakisSeviyesi, value is { } n ? Math.Clamp(n, 0, 3) : null);
    }

    private bool _uzamsalAq;
    public bool UzamsalAq { get => _uzamsalAq; set => Set(ref _uzamsalAq, value); }

    private bool _zamansalAq;
    public bool ZamansalAq { get => _zamansalAq; set => Set(ref _zamansalAq, value); }

    private int _aqGucu = 8;
    public int AqGucu { get => _aqGucu; set => Set(ref _aqGucu, Math.Clamp(value, 1, 15)); }

    private int? _referans;
    public int? Referans { get => _referans; set => Set(ref _referans, value is { } v ? Math.Clamp(v, 1, 7) : null); }

    private string _bRef = "";
    public string BRef { get => _bRef; set => Set(ref _bRef, value); }

    private bool _uyarlamaliB = true;
    public bool UyarlamaliB { get => _uyarlamaliB; set => Set(ref _uyarlamaliB, value); }

    private string _duzey = "auto";
    public string Duzey { get => _duzey; set => Set(ref _duzey, value); }

    private string _katman = "main";
    public string Katman { get => _katman; set => Set(ref _katman, value); }

    private bool _sikiGop;
    public bool SikiGop { get => _sikiGop; set => Set(ref _sikiGop, value); }

}
