using System.Runtime.InteropServices;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Win32;
using ReliosExport.Arayuz;
using ReliosExport.Core;
using ReliosExport.Core.Ayarlar;

namespace ReliosExport;

/// <summary>Listedeki bir videonun durumu.</summary>
public enum ItemState
{
    Waiting,
    Running,
    Done,
    Failed,
    Canceled,
}

/// <summary>Listedeki tek bir video.</summary>
public sealed class FileItem : INotifyPropertyChanged
{
    private ItemState _state = ItemState.Waiting;
    private string _status = "Bekliyor";
    private string? _detail;
    private double _progress;
    private string? _gunlukYolu;
    private DateTime? _baslangic;

    internal sealed record DosyaDamgasi(string Yol, long Boyut, long Zaman)
    {
        internal static DosyaDamgasi? Oku(string? yol)
        {
            if (yol == null) return null;
            try
            {
                var dosya = new FileInfo(yol);
                return dosya.Exists ? new(yol, dosya.Length, dosya.LastWriteTimeUtc.Ticks) : null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
        }
    }

    internal sealed record IsinGirdisi(string Ayarlar, string Klasor, DosyaDamgasi? Kaynak, DosyaDamgasi? Ses);
    internal sealed record Deneme(ItemState Durum, string Metin, string? Ayrinti, string? Gunluk);
    internal sealed record Sonuc(IsinGirdisi Girdi, string Cikti, DosyaDamgasi? CiktiDamgasi, string Durum, string? Ayrinti)
    {
        internal bool CiktiDegisti => CiktiDamgasi != DosyaDamgasi.Oku(Cikti);
    }
    internal Dictionary<string, Sonuc> Sonuclar { get; } = [];
    internal Dictionary<string, Deneme> SonDenemeler { get; } = [];
    internal bool AyarFarkli { get; set; }
    internal bool KaynakSorunu { get; set; }
    internal bool SesSorunu { get; set; }
    internal int IncelemeSirasi { get; set; }

    public FileItem(string path) => Path = path;

    /// <summary>Başarısız olduysa ffmpeg günlüğünün yazıldığı dosya.</summary>
    public string? GunlukYolu
    {
        get => _gunlukYolu;
        set
        {
            if (Set(ref _gunlukYolu, value))
            {
                OnChanged(nameof(GunlukGorunur));
            }
        }
    }

    public Visibility GunlukGorunur => _gunlukYolu is null ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>Kodlamanın başladığı an (kalan süre ve toplam süre için).</summary>
    public void Basla() => _baslangic = DateTime.UtcNow;

    /// <summary>Başlangıçtan bu yana geçen süre.</summary>
    public TimeSpan? Gecen => _baslangic is { } b ? DateTime.UtcNow - b : null;

    /// <summary>Tahmini kalan süre (ilerleme hızından); başta güvenilir olmadığı için bir süre gösterilmez.</summary>
    public TimeSpan? Kalan
    {
        get
        {
            if (Gecen is not { } g || _progress < 0.02 || _progress >= 1 || g.TotalSeconds < 3)
            {
                return null;
            }

            return TimeSpan.FromSeconds(g.TotalSeconds * (1 - _progress) / _progress);
        }
    }

    /// <summary>"45 sn", "2 dk 05 sn", "1 sa 12 dk".</summary>
    public static string SureMetni(TimeSpan t)
    {
        var s = (int)Math.Ceiling(t.TotalSeconds);
        return s < 60 ? $"{s} sn" : s < 3600 ? $"{s / 60} dk {s % 60:00} sn" : $"{s / 3600} sa {s % 3600 / 60} dk";
    }

    public string Path { get; }

    public string FileName => System.IO.Path.GetFileName(Path);

    private int _adSirasi = 1;
    public string ListeAdi => _adSirasi == 1 ? FileName : $"{FileName} ({_adSirasi})";

    internal void ListeAdiniGuncelle(int sira)
    {
        if (_adSirasi == sira) return;
        _adSirasi = sira;
        OnChanged(nameof(ListeAdi));
    }

    /// <summary>Videonun yanındaki aynı adlı ses dosyası (yoksa null).</summary>
    public string? ElleSes { get; set; }
    public string? HariciSes { get; set; }
    internal string[] SesAdaylari { get; private set; } = [];

    internal void SesAdaylariniOku()
    {
        SesAdaylari = Core.HariciSes.AdaylariBul(Path).ToArray();
        HariciSes = ElleSes ?? SesAdaylari.FirstOrDefault();
        if (HariciAkisYolu != null && (!string.Equals(HariciAkisYolu, HariciSes, StringComparison.OrdinalIgnoreCase)
            || HariciSesDamgasi != DosyaDamgasi.Oku(HariciSes)))
        {
            HariciAkis = null;
            HariciAkisYolu = null;
            HariciSesDamgasi = null;
        }
    }

    /// <summary>Bittiğinde oluşan dosya.</summary>
    public string? OutputPath { get; set; }

    /// <summary>Kaynağın ffprobe bilgisi (eklenince arka planda okunur; tahmini dosya boyutu için).</summary>
    public MediaInfo? Medya { get; set; }

    private DosyaDamgasi? _medyaDamgasi;
    internal bool MedyaEskidi => _medyaDamgasi != null && _medyaDamgasi != DosyaDamgasi.Oku(Path);

    internal async Task<MediaInfo> GuncelMedyayiOku(CancellationToken ct = default)
    {
        var damga = DosyaDamgasi.Oku(Path);
        if (damga != null && damga == _medyaDamgasi && Medya != null) return Medya;
        Medya = null;
        var medya = await MediaProbe.ProbeAsync(Tools.Ffprobe, Path, ct);
        if (damga == null || damga != DosyaDamgasi.Oku(Path))
            throw new IOException("Video okunurken değişti. Yeniden dene.");
        _medyaDamgasi = damga;
        return Medya = medya;
    }

    /// <summary>Aynı adlı ses dosyasının bilgisi (örnekleme hızı, kanal) ve hangi dosyaya ait olduğu.</summary>
    public SesAkisi? HariciAkis { get; set; }

    public string? HariciAkisYolu { get; set; }
    internal DosyaDamgasi? HariciSesDamgasi { get; set; }

    public ItemState State
    {
        get => _state;
        set => Set(ref _state, value);
    }

    public string Status
    {
        get => _status;
        set => Set(ref _status, value);
    }

    /// <summary>Durum satırının ipucu (hata ayrıntısı ya da kullanılacak ses dosyasının yolu).</summary>
    public string? Detail
    {
        get => _detail;
        set => Set(ref _detail, value);
    }

    public double Progress
    {
        get => _progress;
        set
        {
            if (Set(ref _progress, value))
            {
                OnChanged(nameof(PercentText));
            }
        }
    }

    /// <summary>Türkçe yüzde yazımı ve kalan süre: "%45 · kalan 1 dk 10 sn".</summary>
    public string PercentText =>
        "%" + ((int)Math.Floor(Math.Clamp(_progress, 0, 1) * 100)).ToString(CultureInfo.InvariantCulture)
        + (Kalan is { } k ? " · kalan " + SureMetni(k) : string.Empty);

    public void Reset()
    {
        State = ItemState.Waiting;
        Status = "Bekliyor";
        Detail = null;
        Progress = 0;
        OutputPath = null;
        GunlukYolu = null;
        _baslangic = null;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnChanged(name!);
        return true;
    }
}

public partial class MainWindow : Window
{
    public static readonly DependencyProperty IsBusyProperty =
        DependencyProperty.Register(nameof(IsBusy), typeof(bool), typeof(MainWindow), new PropertyMetadata(false));

    public static readonly DependencyProperty IsDragOverProperty =
        DependencyProperty.Register(nameof(IsDragOver), typeof(bool), typeof(MainWindow), new PropertyMetadata(false));

    private static readonly string[] VideoExtensions =
        [".mp4", ".mov", ".mkv", ".avi", ".webm", ".m4v", ".ts", ".mts", ".m2ts", ".flv", ".wmv"];

    /// <summary>Varsayılan kayıt yeri: kullanıcının İndirilenler klasörü (Windows'ta taşınmışsa yeni yeri).</summary>
    private static readonly string DefaultOutputFolder = IndirilenlerKlasoru();

    private static string IndirilenlerKlasoru()
    {
        try
        {
            // FOLDERID_Downloads
            if (SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out var yolPtr) == 0)
            {
                try
                {
                    if (Marshal.PtrToStringUni(yolPtr) is { Length: > 0 } yol)
                    {
                        return yol;
                    }
                }
                finally
                {
                    Marshal.FreeCoTaskMem(yolPtr);
                }
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            // Aşağıdaki yedek yol kullanılır.
        }

        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    }

    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern int SHGetKnownFolderPath(
        [MarshalAs(UnmanagedType.LPStruct)] Guid rfid, uint dwFlags, IntPtr hToken, out IntPtr ppszPath);

    private readonly ObservableCollection<FileItem> _files = [];
    private readonly Dictionary<string, int> _adSayilari = new(StringComparer.OrdinalIgnoreCase);
    private List<FileItem>? _temizlenen;
    private string? _temizlenenProfil;
    private readonly AppSettings _settings;
    private readonly DispatcherTimer _kayit;
    private readonly bool _ready;
    private ProfilAyarlari _ayarlar = null!;
    private CancellationTokenSource? _cts;
    private TaskCompletionSource? _klasorBeklemesi;
    private string _lastProfile;
    private string _outputFolder;
    private bool _ffmpegOk;
    private bool _closeWhenDone;

    public MainWindow() : this(KuyrukKaydi.VarsayilanYol) { }

    internal MainWindow(string? kuyrukYolu)
    {
        _kuyrukYolu = kuyrukYolu;
        InitializeComponent();

        _settings = AppSettings.Load();
        _outputFolder = YerelYol.Uygun(_settings.OutputFolder) ? _settings.OutputFolder! : DefaultOutputFolder;
        OutputFolderBox.Text = _outputFolder;
        if (string.Equals(_settings.Platform, nameof(ExportProfileId.YouTube), StringComparison.OrdinalIgnoreCase))
        {
            RbYouTube.IsChecked = true;
        }
        else if (string.Equals(_settings.Platform, nameof(ExportProfileId.Instagram), StringComparison.OrdinalIgnoreCase))
        {
            RbInstagram.IsChecked = true;
        }

        // Ayar değişikliği kısa bir beklemeyle kaydedilir (her tuşta diske yazılmasın).
        _kayit = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromMilliseconds(600) };
        _kayit.Tick += (_, _) =>
        {
            KaydetHemen();
        };

        foreach (var profil in _settings.TumProfiller().Where(p => p.OzelId != null))
        {
            var sekme = SekmeEkle(profil);
            if (_settings.Platform == profil.Kimlik) sekme.IsChecked = true;
        }
        _lastProfile = SelectedProfile.Kimlik;
        FileList.ItemsSource = _files;
        _files.CollectionChanged += (_, e) =>
        {
            void Numarala(FileItem item)
            {
                int sira = _adSayilari.GetValueOrDefault(item.FileName) + 1;
                _adSayilari[item.FileName] = sira;
                item.ListeAdiniGuncelle(sira);
            }
            if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Add && e.NewItems?.Count == 1
                && e.NewStartingIndex == _files.Count - 1)
                Numarala(_files[^1]);
            else
            {
                _adSayilari.Clear();
                foreach (var item in _files) Numarala(item);
            }
            OnListChanged();
        };
        VersionText.Text = "Relios Export v" + AppVersion;
        Activated += (_, _) =>
        {
            if (!IsBusy)
            {
                CheckTools();
                HariciSesleriYenile();
                SonuclariGuncelle();
                EtiketleriYaz();
            }
        };

        _ready = true;
        AyarlariBagla();
        CheckTools();
        OnListChanged();
        KuyrukKaydiniOku();
        var yerler = new[] { _outputFolder, _bekleyenKuyruk?.CiktiKlasoru };
        _ = Task.Run(async () =>
        {
            foreach (var yer in yerler.Distinct(StringComparer.OrdinalIgnoreCase))
                await KodlamaAlani.KalintilariTemizle(yer);
            await KodlamaAlani.KalintilariTemizle(KodlamaAlani.GeciciKok, istatistik: true);
        });
        // Başka bir yarım iş geçişi ertelemez. Geri yüklenen işin ayarı listeye ait.
        if (_settings.KuyrukGecisleriniTamamla())
        {
            AyarlariBagla();
            AyarlariDiskeYaz();
        }
    }

    /// <summary>Dışa aktarma sürüyor mu (satırlardaki "çıkar" düğmesi buna bakar).</summary>
    public bool IsBusy
    {
        get => (bool)GetValue(IsBusyProperty);
        private set => SetValue(IsBusyProperty, value);
    }

    /// <summary>Pencerenin üstünde dosya sürükleniyor mu (bırakma alanı vurgusu).</summary>
    public bool IsDragOver
    {
        get => (bool)GetValue(IsDragOverProperty);
        private set => SetValue(IsDragOverProperty, value);
    }

    private static string AppVersion
    {
        get
        {
            var v = typeof(MainWindow).Assembly.GetName().Version;
            return v is null ? "0" : $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";
        }
    }

    private ExportProfile SelectedProfile =>
        ProfilSekmeleri.Children.OfType<RadioButton>().FirstOrDefault(x => x.IsChecked == true)?.Tag as ExportProfile
        ?? (RbYouTube.IsChecked == true ? Profiles.YouTube : RbInstagram.IsChecked == true ? Profiles.Instagram : Profiles.TikTok);

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowTheme.Apply(this);
    }

    // ---------------------------------------------------------------- durum

    private void CheckTools()
    {
        _ffmpegOk = Tools.Available;
        FfmpegBanner.Visibility = _ffmpegOk ? Visibility.Collapsed : Visibility.Visible;
        FfmpegBannerText.Text = $"ffmpeg.exe ve ffprobe.exe şu klasörde olmalı: {Tools.Folder}";
        UpdateStartState();
    }

    private void OnProfileChanged(object sender, RoutedEventArgs e)
    {
        if (!_ready)
        {
            return;
        }

        var id = SelectedProfile.Kimlik;
        if (id != _lastProfile)
        {
            // Yeni profilin kayıtlı sonucu aşağıda AyarlariBagla ile gösterilir.
            foreach (var item in _files)
            {
                if (!item.KaynakSorunu) item.Reset();
                item.AyarFarkli = false;
            }

            _islenenKuyrukAyari = null;
            _lastProfile = id;
        }

        AyarlariBagla();
        OnListChanged();
        _settings.Platform = id;
        if (!_kuyrukYukleniyor) KaydetHemen();
    }

    private void OnListChanged()
    {
        var any = _files.Count > 0;
        DropZone.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
        ListScroller.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        CountText.Text = _files.Count.ToString(CultureInfo.InvariantCulture);
        BtnClear.IsEnabled = any && !IsBusy;
        if (!IsBusy)
        {
            StatusText.Text = IdleStatus();
        }

        if (_ready) EtiketleriYaz();
        UpdateStartState();
    }

    private string IdleStatus()
    {
        var waiting = _files.Count(f => f.State != ItemState.Done);
        var done = _files.Count - waiting;
        if (waiting > 0)
        {
            return $"{waiting} video sırada";
        }

        return done > 0 ? $"{done} video hazır" : string.Empty;
    }

    private void OnHedefiKaldir(object sender, RoutedEventArgs e) => _ayarlar.Video.HedefMb = 0;

    private void OnHedefKodlayici(object sender, RoutedEventArgs e)
    {
        if (_ayarlar.Video.Kodlayici == VideoKodlayici.Kopyala)
        {
            VideoKodlayiciSecimi.Focus();
            VideoKodlayiciSecimi.IsDropDownOpen = true;
        }
        else if (VideoCiktisi.HedefEkKalite(_ayarlar.Video) != null)
        {
            if (_ayarlar.Video.Kodlayici == VideoKodlayici.Nvenc) NvencAyrintilariniAc(true);
            else X264AyrintilariniAc(ekParametreler: true);
        }
        else VideoCiktisi.BitHizinaGec(_ayarlar.Video);
    }

    private void UpdateStartState()
    {
        if (!_ready)
        {
            return;
        }

        bool tekrar = TekrarIslenecekMi;
        string? uyari = _ayarlar == null ? null : _files.Count == 0
            ? VideoCiktisi.HedefCakismaUyarisi(_ayarlar, null)
            : _files.Where(f => tekrar || f.State != ItemState.Done)
                .Select(f => VideoCiktisi.HedefCakismaUyarisi(_ayarlar, f.Medya)).FirstOrDefault(u => u != null);
        var renkUyarisi = _ayarlar == null ? null : _files.Where(f => tekrar || f.State != ItemState.Done)
            .Select(f => ArgsBuilder.SdrRenkUyarisi(_ayarlar, f.Medya) is { } mesaj ? f.ListeAdi + " · " + mesaj : null)
            .FirstOrDefault(mesaj => mesaj != null);
        bool uyumsuz = uyari != null || renkUyarisi != null;
        HedefIslemleri.Visibility = uyari != null ? Visibility.Visible : Visibility.Collapsed;
        HedefUyarisi.Text = uyari ?? renkUyarisi ?? "";
        HedefKodlayiciDugmesi.Content = _ayarlar?.Video.Kodlayici == VideoKodlayici.Kopyala ? "Kodlayıcı seç…"
            : _ayarlar != null && VideoCiktisi.HedefEkKalite(_ayarlar.Video) != null ? "Ek parametreleri düzenle…" : "Bit hızıyla kodla";
        HedefUyumsuz.Visibility = uyumsuz ? Visibility.Visible : Visibility.Collapsed;
        BtnStart.IsEnabled = IsBusy
            ? _cts is { IsCancellationRequested: false }
            : _ffmpegOk && _files.Count > 0 && !uyumsuz;
        if (!IsBusy)
        {
            // Bütün videolar bittiyse düğme "Tekrar işle" olur: hepsi paneldeki o anki ayarlarla yeniden kodlanır.
            BtnStart.Content = tekrar ? "Tekrar işle" : "Başlat";
            BtnStart.ToolTip = uyumsuz ? HedefUyarisi.Text : tekrar
                ? "Bütün videoları şu anki ayarlarla yeniden işler. Önceki dosyalar silinmez; yenileri ayrı adla kaydedilir."
                : null;
        }
    }

    /// <summary>Listede video var ve hepsi bitmiş: Başlat düğmesi hepsini yeniden işler.</summary>
    private bool TekrarIslenecekMi => _files.Count > 0 && _files.All(f => f.State == ItemState.Done);

    // ---------------------------------------------------------------- ayarlar

    /// <summary>Seçili profilin ayarlarını panele bağlar.</summary>
    private void AyarlariBagla()
    {
        if (_ayarlar is not null)
        {
            _ayarlar.Degisti -= OnAyarDegisti;
        }

        if (!IsBusy) _islenenKuyrukAyari = null;
        _ayarlar = _settings.ProfilAyari(SelectedProfile);
        _ayarlar.Degisti += OnAyarDegisti;
        AyarPaneli.DataContext = _ayarlar;
        SonuclariGuncelle();
        ProfilAdiniYaz();
        EtiketleriYaz();
        BekleyenleriYaz();
        VarsayilanDugmesiniYaz();
    }

    private void OnAyarDegisti(object? sender, EventArgs e)
    {
        if (!IsBusy) _islenenKuyrukAyari = null;
        if (!_kuyrukYukleniyor && !IsBusy && SelectedProfile.OzelId == null)
            _settings.KuyrukGecisleri.Remove(SelectedProfile.Id);
        _kayit.Stop();
        _kayit.Start();
        SonuclariGuncelle();
        EtiketleriYaz();
        BekleyenleriYaz();
        VarsayilanDugmesiniYaz();
    }

    /// <summary>Profillerin varsayılanı (kendi varsayılanı ya da fabrika ayarı; Varsayılan düğmesi karşılaştırır). Kendi
    /// varsayılanı değişince o profilinki silinir.</summary>
    private readonly Dictionary<ExportProfile, ProfilAyarlari> _varsayilanlar = [];

    private ProfilAyarlari VarsayilanAyari(ExportProfile id) =>
        _varsayilanlar.TryGetValue(id, out var v) ? v : _varsayilanlar[id] = _settings.Varsayilan(id);

    /// <summary>Menüde ve onay pencerelerinde gösterilen en çok fark sayısı (gerisi "… ve n ayar daha").</summary>
    private const int MenudekiFarklar = 6;

    private const int OnaydakiFarklar = 12;

    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    private static string Sayi(int n) => n.ToString("#,0", Tr);

    /// <summary>Kendi varsayılanının kaydedildiği an, yerel saatle: "1 Aralık 2026 01:20".</summary>
    private static string ZamanMetni(DateTimeOffset t) => t.ToLocalTime().ToString("d MMMM yyyy HH:mm", Tr);

    /// <summary>Farkların listesi (madde imli satırlar); çoksa ilk <paramref name="enCok"/> tanesi.</summary>
    private static string FarkListesi(IReadOnlyList<AyarFarki> farklar, int enCok, Func<AyarFarki, string> metin) =>
        string.Join("\n", farklar.Take(enCok).Select(f => "• " + metin(f)))
        + (farklar.Count > enCok ? $"\n… ve {Sayi(farklar.Count - enCok)} ayar daha" : string.Empty);

    /// <summary>
    /// Ayarlar kartındaki "Varsayılan" düğmesi ve menüsü (Relios Guard'daki gibi): ayarlar profilin varsayılanındaysa
    /// "✓ Varsayılanda", değilse "Varsayılan · n fark" (kehribar). Varsayılan kullanıcının kendi varsayılanı ("Şu anki
    /// ayarları varsayılan yap" ile kaydedilir) ya da yoksa fabrika ayarıdır; karşılaştırma ayar dosyasındaki hâlleriyle
    /// (bütün video, ses ve anahtar kare ayarları). Menü hangi varsayılan olduğunu, farkları (ayarın adı, varsayılandaki ve
    /// şu anki değeri) ve üç seçeneği gösterir; yapılamayan seçenek sönük, ipucu nedenini söyler.
    /// </summary>
    private void VarsayilanDugmesiniYaz()
    {
        var id = SelectedProfile;
        var farklar = AyarFarklari.Bul(_ayarlar, VarsayilanAyari(id));
        var fark = farklar.Count;
        var kendi = _settings.KendiVarsayilani(id);

        BtnVarsayilan.Tag = fark > 0 ? "Farkli" : null;
        VarsayilanTamam.Visibility = fark > 0 ? Visibility.Collapsed : Visibility.Visible;
        VarsayilanNokta.Visibility = fark > 0 ? Visibility.Visible : Visibility.Collapsed;
        VarsayilanYazisi.Text = fark > 0 ? $"Varsayılan · {Sayi(fark)} fark" : "Varsayılanda";

        VarsayilanBilgi.Text = kendi is null
            ? $"{SelectedProfile.DisplayName} varsayılanı: {(_settings.FabrikaKaydi(id) != null ? "kaydettiğin fabrika ayarı" : "fabrika ayarı (programın önerdiği)")}"
            : $"{SelectedProfile.DisplayName} varsayılanı: kendi varsayılanın · {ZamanMetni(kendi.Zaman)}";
        VarsayilanFark.Text = fark == 0
            ? "Şu anki ayarlar varsayılanla aynı."
            : $"Varsayılandan farklı {Sayi(fark)} ayar (varsayılandaki → şu anki):\n" + FarkListesi(farklar, MenudekiFarklar, f => f.Metin);

        BtnVarsayilanaDon.IsEnabled = fark > 0;
        BtnVarsayilanaDon.ToolTip = fark > 0
            ? (kendi is null ? "Ayarlar fabrika ayarına döner (önce sorulur)" : "Ayarlar kendi varsayılanına döner (önce sorulur)")
            : "Ayarlar zaten varsayılanda";
        BtnVarsayilanYap.IsEnabled = fark > 0;
        BtnVarsayilanYap.ToolTip = fark > 0
            ? "Şu anki ayarlar bu profilin varsayılanı olur: \"Varsayılana dön\" bundan sonra bunlara döndürür (önce sorulur)"
            : "Şu anki ayarlar zaten varsayılan";
        BtnFabrikayaDon.IsEnabled = kendi is not null;
        BtnFabrikaYap.IsEnabled = AyarFarklari.Bul(_ayarlar, _settings.Fabrika(id)).Count > 0;
        BtnFabrikayaDon.ToolTip = kendi is null
            ? "Kendi varsayılanın yok. Varsayılana dön seçeneği bu profilin fabrika ayarını uygular."
            : "Kendi varsayılanını kaldırır ve profilin fabrika ayarını uygular.";
    }

    private void OnVarsayilanMenusu(object sender, RoutedEventArgs e)
    {
        GirisKutulari.Uygula(this);
        VarsayilanDugmesiniYaz();
        if (VarsayilanMenusu.IsOpen)
        {
            VarsayilanMenusu.IsOpen = false;
            return;
        }

        // Menünün sağ kenarı düğmenin sağ kenarıyla hizalı.
        VarsayilanMenusu.HorizontalOffset = BtnVarsayilan.ActualWidth - VarsayilanMenuIcerigi.Width;
        VarsayilanMenusu.IsOpen = true;
    }

    /// <summary>Menü açılınca klavye odağı menüde: Tab seçenekler arasında dolaşır, Esc kapatır.</summary>
    private void OnVarsayilanMenusuAcildi(object? sender, EventArgs e) => VarsayilanMenuIcerigi.Focus();

    private void OnVarsayilanMenusuTus(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            VarsayilanMenusu.IsOpen = false;
            BtnVarsayilan.Focus();
            e.Handled = true;
        }
    }

    /// <summary>Profilin fabrika ayarının özeti (onay pencerelerinde).</summary>
    private string FabrikaNotu(ExportProfile id) => _settings.FabrikaKaydi(id) is { } kayit
        ? $"Kaydettiğin fabrika ayarı · {ZamanMetni(kayit.Zaman)} · {kayit.Ayarlar.Video.KodlayiciOzeti}"
        : id.Id switch
    {
        ExportProfileId.YouTube =>
            "YouTube fabrika ayarı: x264 CRF 18, Main profil, en yüksek bit hızı 34375 kb/s, tampon 55000 kb; çözünürlük, kare hızı ve seviye kaynakla aynı; anahtar kare 30 fps'e göre 50 / 26; ses FDK AAC 128 kb/s 48 kHz (en yüksek dönüşüm kalitesi, üçgen titreşim); MOV.",
        ExportProfileId.Instagram =>
            "Instagram fabrika ayarı: x264 CRF 23, en yüksek bit hızı 12000 kb/s (tampon 24000 kb), veryslow, High profil, 4 referans kare, 2 B-kare (diğer x264 ayarları hız ayarının); boyut, kare hızı ve seviye kaynakla aynı; anahtar kare 30 fps'e göre 15 karede bir (kare hızının yarısı; kapalı GOP); ses FDK AAC 192 kb/s 48 kHz (en yüksek dönüşüm kalitesi, üçgen titreşim); MOV.",
        _ =>
            "TikTok fabrika ayarı: x265 (HEVC) CRF 24, en yüksek bit hızı 6000 kb/s (tampon 12000 kb), slow, 8 bit Main, ileri bakış 60 kare, SAO açık ve sınırlı (limit-sao), diğer x265 ayarları hız ayarının; boyut ve kare hızı kaynakla aynı; anahtar kare en çok 10 saniyede bir; ses FDK AAC 128 kb/s 48 kHz (en yüksek dönüşüm kalitesi, üçgen titreşim), LUFS -14: kısık ses yükseltilir, yüksek ses kısılır; MOV.",
    };

    private void OnVarsayilanaDon(object sender, RoutedEventArgs e)
    {
        VarsayilanMenusu.IsOpen = false;
        GirisKutulari.Uygula(this);
        var p = SelectedProfile;
        var varsayilan = _settings.Varsayilan(p);
        var farklar = AyarFarklari.Bul(_ayarlar, varsayilan);
        if (farklar.Count == 0)
        {
            VarsayilanDugmesiniYaz();
            return;
        }

        var kendi = _settings.KendiVarsayilani(p);
        var metin = (kendi is null
                        ? "Video, ses ve anahtar kare ayarlarının hepsi fabrika ayarına döner."
                        : $"Ayarlar kendi varsayılanına ({ZamanMetni(kendi.Zaman)}) döner.")
                    + $"\n\nDeğişecek {Sayi(farklar.Count)} ayar (şu anki → varsayılandaki):\n"
                    + FarkListesi(farklar, OnaydakiFarklar, f => f.DonusMetni)
                    + (kendi is null ? "\n\n" + FabrikaNotu(p) : string.Empty);
        if (!ConfirmDialog.Ask(this, $"{p.DisplayName} ayarları varsayılana dönsün mü?", metin, "Varsayılana dön", "Vazgeç"))
        {
            return;
        }

        _settings.OnAyariYukle(p, varsayilan);
        AyarlariBagla();
        KaydetHemen();
    }

    private void OnVarsayilanYap(object sender, RoutedEventArgs e)
    {
        VarsayilanMenusu.IsOpen = false;
        GirisKutulari.Uygula(this);
        var p = SelectedProfile;
        var farklar = AyarFarklari.Bul(_ayarlar, _settings.Varsayilan(p));
        if (farklar.Count == 0)
        {
            VarsayilanDugmesiniYaz();
            return;
        }

        var kendi = _settings.KendiVarsayilani(p);
        var metin = $"\"Varsayılana dön\" bundan sonra {p.DisplayName} ayarlarını bunlara döndürür. Ön ayarlar ve önerilen ayarlar değişmez; programın fabrika ayarı da silinmez (\"Fabrika ayarına dön\" her zaman geri getirir)."
                    + (kendi is null
                        ? $"\n\nFabrika ayarından farklı {Sayi(farklar.Count)} ayar (fabrika ayarındaki → şu anki):\n"
                        : $"\n\nÖnceki kendi varsayılanın ({ZamanMetni(kendi.Zaman)}) bununla değişir. Farklı {Sayi(farklar.Count)} ayar (önceki → şu anki):\n")
                    + FarkListesi(farklar, OnaydakiFarklar, f => f.Metin);
        if (!ConfirmDialog.Ask(this, $"{p.DisplayName}: şu anki ayarlar varsayılan olsun mu?", metin, "Varsayılan yap", "Vazgeç", tehlikesiz: kendi is null))
        {
            return;
        }

        _settings.KendiVarsayilaniKaydet(p, _ayarlar, DateTimeOffset.Now);
        _varsayilanlar.Remove(p);
        KaydetHemen();
        VarsayilanDugmesiniYaz();
    }

    private void OnFabrikayaDon(object sender, RoutedEventArgs e)
    {
        VarsayilanMenusu.IsOpen = false;
        GirisKutulari.Uygula(this);
        var p = SelectedProfile;
        var kendi = _settings.KendiVarsayilani(p);
        var fabrika = _settings.Fabrika(p);
        var farklar = AyarFarklari.Bul(_ayarlar, fabrika);
        if (kendi is null && farklar.Count == 0) return;
        var metin = (kendi is null ? "Bu profilin fabrika ayarları uygulanır." : $"Kendi varsayılanın ({ZamanMetni(kendi.Zaman)}) silinir ve fabrika ayarı uygulanır.")
                    + (farklar.Count == 0
                        ? "\n\nŞu anki ayarlar zaten fabrika ayarında: yalnızca kendi varsayılanın silinir."
                        : $"\n\nDeğişecek {Sayi(farklar.Count)} ayar (şu anki → fabrika ayarındaki):\n" + FarkListesi(farklar, OnaydakiFarklar, f => f.DonusMetni))
                    + "\n\n" + FabrikaNotu(p);
        if (!ConfirmDialog.Ask(this, $"{p.DisplayName} fabrika ayarına dönsün mü?", metin, "Fabrika ayarına dön", "Vazgeç"))
        {
            return;
        }

        _settings.KendiVarsayilaniSil(p);
        _varsayilanlar.Remove(p);
        _settings.OnAyariYukle(p, fabrika);
        AyarlariBagla();
        KaydetHemen();
    }

    private void OnAyarlariTekrarKaydet(object sender, RoutedEventArgs e) => KaydetHemen();

    private bool AyarlariDiskeYaz()
    {
        bool yazildi = _settings.KaydetmeyiDene();
        KayitUyarisi.Visibility = yazildi ? Visibility.Collapsed : Visibility.Visible;
        return yazildi;
    }

    private bool KaydetHemen()
    {
        _kayit.Stop();
        bool yazildi = AyarlariDiskeYaz();
        KuyruguKaydet();
        return yazildi;
    }

    private void ProfilAdiniYaz()
    {
        var ad = SelectedProfile.DisplayName;
        AyarProfilAdi.Text = IsBusy ? ad + " · değişiklikler sonraki başlatmada geçerli" : ad;
        AyarProfilAdi.ToolTip = IsBusy ? "Kodlanan videolar başlatıldıkları ayarlarla biter." : null;
    }

    /// <summary>Üst çubuktaki kısa özet: seçili profilin ayarlarından (ayrıntısı ipucunda).</summary>
    private void EtiketleriYaz()
    {
        string uzanti = _ayarlar.Uzanti.ToUpperInvariant().TrimStart('.');
        if (_ayarlar.Video.Kap == KapBicimi.Mp4 && _ayarlar.Ses.Kodlayici == SesKodlayici.Wav &&
            _ayarlar.Ses.Kaynak != SesKaynagi.Sessiz && _files.Count > 0)
        {
            bool mp4 = _files.Any(f => f.Medya is { HasAudio: false } && !HariciKullanilir(f));
            bool mov = _files.Any(f => f.Medya is not { HasAudio: false } || HariciKullanilir(f));
            uzanti = mp4 && mov ? "MP4 / MOV" : mp4 ? "MP4" : "MOV";
        }
        ProfileTags.ItemsSource = Etiketler(_ayarlar, uzanti);
    }

    private bool HariciKullanilir(FileItem f) => _ayarlar.Ses.Kaynak != SesKaynagi.Sessiz &&
        (f.ElleSes != null || (_ayarlar.Ses.Kaynak == SesKaynagi.AyniAdliDosyaOncelikli && f.HariciSes != null));

    /// <summary>Üst çubuktaki bir özet: başlık, kısa değer ve üstüne gelince görünen ayrıntı.</summary>
    public sealed record OzetParcasi(string Baslik, string Deger, string Ayrinti);

    private static List<OzetParcasi> Etiketler(ProfilAyarlari a, string kap)
    {
        var v = a.Video;
        var boyut = v.Cozunurluk == CozunurlukModu.Kaynak ? "Kaynak boyut" : $"{v.Genislik}×{v.Yukseklik}";
        var fps = v.KareHiziModu == KareHiziModu.Kaynak ? "kaynak fps" : Bicim.KareHiziMetni(v.KareHizi) + " fps";
        var video = v.Cozunurluk == CozunurlukModu.Kaynak && v.KareHiziModu == KareHiziModu.Kaynak
            ? "Kaynakla aynı"
            : $"{boyut} · {fps}";

        if (v.Kodlayici == VideoKodlayici.Kopyala) video = "Kaynak görüntü · kopya";
        var kodlayici = v.Hevc || v.Kodlayici == VideoKodlayici.Kopyala ? v.KodlayiciOzeti : v.Kodlayici == VideoKodlayici.X264 ? "x264 · " + v.X264.ModOzeti : "NVENC · " + v.Nvenc.ModOzeti;

        var s = a.Ses;
        string ses;
        string sesAyrinti;
        if (s.Kaynak == SesKaynagi.Sessiz)
        {
            ses = "Sessiz";
            sesAyrinti = "Çıktıda ses yok.";
        }
        else
        {
            var hz = s.OrnekHizi is { } h ? Bicim.Khz(h) : "kaynak kHz";
            ses = s.Kodlayici == SesKodlayici.FdkAac
                ? (s.Fdk.Profil == "aac_low" ? "AAC" : FdkAyarlari.ProfilAdi(s.Fdk.Profil)) + " · "
                  + (s.Fdk.Mod == FdkModu.Cbr ? s.Fdk.BitHizi + " kb/s" : "VBR " + (int)s.Fdk.Mod) + " · " + hz
                : "WAV " + SesAyarlari.WavMetni(s.WavBit) + " · " + hz;
            sesAyrinti = $"{s.KaynakOzeti}\n{s.KodlayiciOzeti}\n{s.OrnekHiziOzeti}";
        }

        return
        [
            new("VİDEO", video, $"Boyut: {v.CozunurlukOzeti}\nKare hızı: {v.KareHiziOzeti}"),
            new("KODLAYICI", kodlayici, $"{v.KodlayiciOzeti}\nAnahtar kare: {a.AnahtarKare.AralikOzeti}"),
            new("SES", ses, sesAyrinti),
            new("DOSYA", kap, kap == "MOV" ? a.KapOzeti : kap),
        ];
    }

    private void OnOnAyarlar(object sender, RoutedEventArgs e)
    {
        GirisKutulari.Uygula(this);
        var dlg = new OnAyarPenceresi(_settings, SelectedProfile, _ayarlar) { Owner = this };
        if (dlg.ShowDialog() == true && dlg.Yuklenen is { } yeni)
        {
            _settings.OnAyariYukle(SelectedProfile, yeni);
            AyarlariBagla();
            KaydetHemen();
        }
    }

    private void OnX264Ayrintili(object sender, RoutedEventArgs e) => X264AyrintilariniAc(ekParametreler: false);

    private void X264AyrintilariniAc(bool ekParametreler)
    {
        GirisKutulari.Uygula(this);
        var dlg = new X264Penceresi(_ayarlar) { Owner = this };
        if (ekParametreler) dlg.GelismisSekmesi.IsSelected = true;
        if (dlg.ShowDialog() == true)
        {
            _ayarlar.Video.X264 = dlg.Sonuc;
        }
    }

    private void OnHevcAyrintili(object sender, RoutedEventArgs e)
    {
        GirisKutulari.Uygula(this);
        var dlg = new HevcPenceresi(_ayarlar) { Owner = this };
        if (dlg.ShowDialog() == true)
        {
            if (dlg.Sonuc is X265Ayarlari x) _ayarlar.Video.X265 = x;
            if (dlg.Sonuc is HevcNvencAyarlari n) _ayarlar.Video.HevcNvenc = n;
        }
    }

    private void OnNvencAyrintili(object sender, RoutedEventArgs e) => NvencAyrintilariniAc(false);

    private void NvencAyrintilariniAc(bool ekParametreler)
    {
        GirisKutulari.Uygula(this);
        var dlg = new NvencPenceresi(_ayarlar) { Owner = this };
        if (ekParametreler) dlg.GelismisSekmesi.IsSelected = true;
        if (dlg.ShowDialog() == true)
        {
            _ayarlar.Video.Nvenc = dlg.Sonuc;
        }
    }

    private void OnFdkAyrintili(object sender, RoutedEventArgs e)
    {
        GirisKutulari.Uygula(this);
        var dlg = new FdkPenceresi(_ayarlar) { Owner = this };
        if (dlg.ShowDialog() == true)
        {
            _ayarlar.Ses.Fdk = dlg.Sonuc;
        }
    }

    // ---------------------------------------------------------------- aynı adlı ses

    private FileItem.IsinGirdisi Girdi(FileItem item, ProfilAyarlari a, string ayarMetni)
    {
        var ses = a.Ses.Kaynak == SesKaynagi.Sessiz ? null : item.ElleSes ??
            (a.Ses.Kaynak == SesKaynagi.AyniAdliDosyaOncelikli ? HariciSes.Bul(item.Path) : null);
        return new(ayarMetni, _outputFolder, FileItem.DosyaDamgasi.Oku(item.Path), FileItem.DosyaDamgasi.Oku(ses));
    }

    private void SonuclariGuncelle(FileItem? tek = null)
    {
        if (IsBusy) return;
        string profil = SelectedProfile.Kimlik;
        string? ayar = null;
        IEnumerable<FileItem> satirlar = tek == null ? _files : [tek];
        foreach (var item in satirlar)
        {
            if (item.KaynakSorunu) continue;
            item.Sonuclar.TryGetValue(profil, out var sonuc);
            if (item.SonDenemeler.TryGetValue(profil, out var deneme))
            {
                item.OutputPath = null;
                item.AyarFarkli = false;
                item.Progress = 0;
                item.State = deneme.Durum;
                item.Status = deneme.Metin;
                item.Detail = deneme.Ayrinti;
                item.GunlukYolu = deneme.Gunluk;
            }
            else if (sonuc == null) continue;
            else if (File.Exists(sonuc.Cikti))
            {
                bool degisti = sonuc.CiktiDegisti;
                item.AyarFarkli = degisti || sonuc.Girdi != Girdi(item, _ayarlar, ayar ??= AyarDosyasi.Yaz(_ayarlar));
                item.State = ItemState.Done;
                item.Progress = 1;
                item.OutputPath = sonuc.Cikti;
                item.Status = degisti ? "Çıktı dosyası sonradan değişti" :
                    item.AyarFarkli ? "Ayarlar veya dosya değişti · Önceki çıktı hazır" : sonuc.Durum;
                item.Detail = degisti ? sonuc.Cikti + "\nSon başarılı işlemin ayarları saklanıyor." : sonuc.Ayrinti;
            }
            else
            {
                item.Reset();
                item.AyarFarkli = false;
                item.Sonuclar.Remove(profil);
            }
        }
        UpdateStartState();
    }

    internal string? OncekiCikti(FileItem item) =>
        item.State != ItemState.Done && item.Sonuclar.TryGetValue(SelectedProfile.Kimlik, out var sonuc) &&
        File.Exists(sonuc.Cikti) ? sonuc.Cikti : null;

    private static void SonDenemeyiSakla(FileItem item, string profil)
    {
        item.SonDenemeler[profil] = new(item.State, item.Status, item.Detail, item.GunlukYolu);
    }

    private void BekleyenleriYaz()
    {
        foreach (var item in _files)
        {
            if (item.SesSorunu && !HariciKullanilir(item))
            {
                item.KaynakSorunu = item.SesSorunu = false;
                item.Reset();
                if (item.Medya == null) _ = InceleAsync(item);
            }
            if (item.State == ItemState.Waiting)
            {
                BekliyorYaz(item);
            }
        }
    }

    private void BekliyorYaz(FileItem item)
    {
        var tahmin = TahminMetni(item, _ayarlar) is { } t ? " · " + t : string.Empty;
        switch (_ayarlar.Ses.Kaynak)
        {
            case SesKaynagi.Sessiz:
                item.Status = "Bekliyor · Ses yok (sessiz)" + tahmin;
                item.Detail = null;
                break;
            case var kaynak when (kaynak == SesKaynagi.AyniAdliDosyaOncelikli || item.ElleSes != null) && item.HariciSes is { } ses:
                item.Status = "Bekliyor · Ses: " + Path.GetFileName(ses) + tahmin;
                item.Detail = "Seçilen ses:\n" + ses + "\n" + SesSureNotu(item);
                if (item.ElleSes == null && item.SesAdaylari.Length > 1)
                    item.Detail += "\nÖncelik sırasıyla " + Path.GetFileName(ses) + " seçildi. Diğer eşleşmeler: "
                        + string.Join(", ", item.SesAdaylari.Skip(1).Select(Path.GetFileName));
                break;
            default:
                item.Status = "Bekliyor" + tahmin;
                item.Detail = null;
                break;
        }

        if (_ayarlar.Video.HedefMb > 0)
            item.Detail = (item.Detail is null ? "" : item.Detail + "\n\n") + "Ses dahil dosya sınırı: " + (_ayarlar.Video.HedefMb * 1_000_000L).ToString("N0", CultureInfo.GetCultureInfo("tr-TR")) + " bayt.";
        else if (tahmin.Length > 0)
        {
            item.Detail = (item.Detail is null ? string.Empty : item.Detail + "\n\n")
                          + "Tahmini dosya boyutu: (video + ses bit hızı) × süre. "
                          + "\"En çok\": bit hızının yalnızca üst sınırı belli (ör. CRF + en yüksek bit hızı; tampon payı dahil); gerçek dosya genelde daha küçüktür. "
                          + "Çok karmaşık görüntüde (yoğun kumlanma, parazit) x264'ün en yüksek QP sınırı (qpmax) yüzünden aşılabilir."
                          + (_ayarlar.Video.Kodlayici == VideoKodlayici.X265 && _ayarlar.Video.X265.Mod == HevcModu.Kalite
                              ? " x265'te (sabit kalite + en yüksek bit hızı) tahmin en yüksek bit hızıyla yapılır: gerçek dosya genelde daha küçüktür, "
                                + "videonun başında tampon kadar büyük de olabilir."
                              : string.Empty);
        }
    }

    /// <summary>Bekleyen videonun tahmini çıktı boyutu ("tahmini 245 MB" / "en çok 1,2 GB"); bilinmiyorsa null.</summary>
    private static string? TahminMetni(FileItem item, ProfilAyarlari a)
    {
        if (item.Medya is not { } m)
        {
            return null;
        }

        var ses = a.Ses.Kaynak != SesKaynagi.Sessiz && (item.ElleSes != null || a.Ses.Kaynak == SesKaynagi.AyniAdliDosyaOncelikli) && item.HariciSes is { } dosya
            ? new SesSecimi(SesSecimTuru.HariciDosya, dosya, AyniYol(item.HariciAkisYolu, dosya) ? item.HariciAkis?.Kanal : null)
            {
                OrnekHizi = AyniYol(item.HariciAkisYolu, dosya) ? item.HariciAkis?.OrnekHizi : null,
            }
            : ArgsBuilder.SesSec(a.Ses, m, item.Path);
        return BoyutTahmini.Hesapla(a, m, ses)?.Metin;
    }

    // Aynı anda en fazla iki ffprobe (çok video birden eklenince bilgisayar yorulmasın).
    private readonly SemaphoreSlim _inceleme = new(2);

    /// <summary>Videoyu (ve aynı adlı sesi) arka planda inceler; bitince bekleyen satırın tahmini boyutu yazılır.</summary>
    private async Task InceleAsync(FileItem item)
    {
        if (!Tools.Available)
        {
            return;
        }

        int sira = ++item.IncelemeSirasi;
        await _inceleme.WaitAsync();
        try
        {
            await item.GuncelMedyayiOku();
            if (sira != item.IncelemeSirasi) return;
            if (HariciKullanilir(item) && item.HariciSes is { } dosya && !AyniYol(item.HariciAkisYolu, dosya))
            {
                var damga = FileItem.DosyaDamgasi.Oku(dosya);
                var ses = await MediaProbe.ProbeAudioAsync(Tools.Ffprobe, dosya, CancellationToken.None);
                if (sira != item.IncelemeSirasi || !AyniYol(item.HariciSes, dosya)) return;
                if (damga != FileItem.DosyaDamgasi.Oku(dosya))
                    throw new IOException("Ses dosyası okunurken değişti. Yeniden denetle.");
                if (ses == null && item.ElleSes != null && _ayarlar.Ses.Kaynak != SesKaynagi.Sessiz)
                    throw new InvalidDataException("Seçilen ses dosyası bulunamadı veya okunabilir ses içermiyor.");
                item.HariciAkis = ses;
                item.HariciAkisYolu = damga == null ? null : dosya;
                item.HariciSesDamgasi = damga;
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (sira != item.IncelemeSirasi || IsBusy || !_files.Contains(item) || item.State != ItemState.Waiting) return;
            if (item.Medya != null && !HariciKullanilir(item)) { BekliyorYaz(item); return; }
            item.SesSorunu = item.Medya != null;
            item.KaynakSorunu = true;
            item.State = ItemState.Failed;
            item.Status = item.Medya == null ? "Kaynak okunamadı" : "Ses dosyası okunamadı";
            item.Detail = ex.Message;
            return;
        }
        finally
        {
            _inceleme.Release();
        }

        if (sira == item.IncelemeSirasi && item.State == ItemState.Waiting && _files.Contains(item))
        {
            BekliyorYaz(item);
            EtiketleriYaz();
            UpdateStartState();
        }
    }

    /// <summary>Program dışında ses dosyası eklenmiş / silinmiş olabilir: bekleyenler yeniden aranır.</summary>
    internal void HariciSesleriYenile()
    {
        foreach (var item in _files)
        {
            if (item.State == ItemState.Waiting)
            {
                item.SesAdaylariniOku();
                BekliyorYaz(item);
                if (item.MedyaEskidi || (HariciKullanilir(item) && item.HariciSes is { } dosya && !AyniYol(item.HariciAkisYolu, dosya)))
                {
                    _ = InceleAsync(item);
                }
            }
        }
    }

    // ---------------------------------------------------------------- dosya ekleme

    private void OnDragOver(object sender, DragEventArgs e)
    {
        var ok = !IsBusy && e.Data.GetDataPresent(DataFormats.FileDrop);
        e.Effects = ok ? DragDropEffects.Copy : DragDropEffects.None;
        IsDragOver = ok;
        e.Handled = true;
    }

    private void OnDragLeave(object sender, DragEventArgs e) => IsDragOver = false;

    private void OnDrop(object sender, DragEventArgs e)
    {
        IsDragOver = false;
        if (IsBusy || e.Data.GetData(DataFormats.FileDrop) is not string[] paths)
        {
            return;
        }

        AddPaths(paths);
        Activate();
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.O && Keyboard.Modifiers == ModifierKeys.Control && !IsBusy)
        {
            OnAddFiles(sender, e);
            e.Handled = true;
        }
    }

    private void OnAddFiles(object sender, RoutedEventArgs e)
    {
        if (IsBusy)
        {
            return;
        }

        var dlg = new OpenFileDialog
        {
            Multiselect = true,
            Title = "Video seç",
            Filter = "Videolar|" + string.Join(';', VideoExtensions.Select(x => "*" + x)) + "|Tüm dosyalar|*.*",
        };
        if (dlg.ShowDialog(this) == true)
        {
            AddPaths(dlg.FileNames);
        }
    }

    private void AddPaths(IEnumerable<string> paths)
    {
        if (_kuyrukKarariBekliyor)
        {
            if (_bekleyenKuyruk == null)
            {
                StatusText.Text = "Yeni video eklemek için okunamayan liste kaydını sil.";
                return;
            }
            if (!ConfirmDialog.Ask(this, "Yarım kalan liste", "Yeni videoları kaydedilmiş listeye eklemek ister misin?",
                    "Geri yükle ve ekle", "Vazgeç")) return;
            if (!KuyruguYukle()) return;
        }

        var skipped = 0;
        var sesler = new List<string>();
        foreach (var path in Expand(paths))
        {
            // Ses dosyası listeye eklenmez: aynı adlı videoyla birlikte otomatik kullanılır.
            if (HariciSes.SesDosyasiMi(path))
            {
                sesler.Add(path);
                continue;
            }

            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (!VideoExtensions.Contains(ext))
            {
                skipped++;
                continue;
            }

            if (_files.Any(f => string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var item = new FileItem(path);
            item.SesAdaylariniOku();
            BekliyorYaz(item);
            _files.Add(item);
            _ = InceleAsync(item);
        }

        KuyruguKaydet();
        var eslesmeyen = 0;
        foreach (var ses in sesler.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var eslesenler = _files.Where(f => AyniYol(Path.ChangeExtension(f.Path, Path.GetExtension(ses)), ses)).ToList();
            if (eslesenler.Count == 0 && !_files.Any(f => AyniYol(f.ElleSes, ses))) eslesmeyen++;
            foreach (var item in eslesenler.Where(f => f.State == ItemState.Waiting && !f.SesAdaylari.Contains(ses, StringComparer.OrdinalIgnoreCase)))
            {
                item.SesAdaylariniOku();
                BekliyorYaz(item);
                _ = InceleAsync(item);
            }
        }
        var notlar = new List<string>();
        if (skipped > 0)
        {
            notlar.Add($"{skipped} dosya video olmadığı için eklenmedi");
        }

        if (eslesmeyen > 0)
        {
            notlar.Add($"{eslesmeyen} ses dosyasının aynı adlı videosu listede yok");
        }

        if (notlar.Count > 0)
        {
            StatusText.Text = string.Join(" · ", notlar);
        }
    }

    private static bool AyniYol(string? a, string b)
    {
        if (a is null)
        {
            return false;
        }

        try
        {
            return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    private static IEnumerable<string> Expand(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            if (!YerelYol.Uygun(path)) continue;
            if (Directory.Exists(path))
            {
                IEnumerable<string> inner;
                try
                {
                    inner = Directory.GetFiles(path).OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    continue;
                }

                foreach (var f in inner)
                {
                    yield return f;
                }
            }
            else if (File.Exists(path))
            {
                yield return path;
            }
        }
    }

    private void OnRemoveItem(object sender, RoutedEventArgs e)
    {
        if (!IsBusy && (sender as FrameworkElement)?.DataContext is FileItem item)
        {
            _files.Remove(item);
            KuyruguKaydet();
        }
    }

    private void OnShowItem(object sender, RoutedEventArgs e)
    {
        switch ((sender as FrameworkElement)?.DataContext)
        {
            case FileItem { State: ItemState.Failed, GunlukYolu: { } gunluk } when File.Exists(gunluk):
                // Günlük, .txt dosyalarını açan programla açılır.
                OpenExplorer($"\"{gunluk}\"");
                break;
            case FileItem { OutputPath: { } output } when File.Exists(output):
                OpenExplorer($"/select,\"{output}\"");
                break;
        }
    }


    private void OnClear(object sender, RoutedEventArgs e)
    {
        if (IsBusy || _files.Count == 0) return;
        _temizlenen = _files.ToList();
        _temizlenenProfil = SelectedProfile.Kimlik;
        _files.Clear();
        TemizlemeMesaji.Text = $"{_temizlenen.Count} video listeden çıkarıldı";
        GeriAlBildirimi.Visibility = Visibility.Visible;
        KuyruguKaydet();
    }

    private void OnTemizlemeyiGeriAl(object sender, RoutedEventArgs e)
    {
        if (IsBusy || _temizlenen == null) return;
        var yeni = _files.ToList();
        var onceki = _temizlenen;
        var yeniYollar = yeni.ToDictionary(f => f.Path, StringComparer.OrdinalIgnoreCase);
        _temizlenen = null;
        GeriAlBildirimi.Visibility = Visibility.Collapsed;
        _files.Clear();
        foreach (var item in onceki)
        {
            if (yeniYollar.TryGetValue(item.Path, out var zatenVar)) { _files.Add(zatenVar); continue; }
            if (_temizlenenProfil != SelectedProfile.Kimlik && !item.KaynakSorunu)
            {
                item.Reset();
                item.AyarFarkli = false;
            }
            _files.Add(item);
            if (item.State == ItemState.Waiting && item.Medya == null) _ = InceleAsync(item);
        }
        var yollar = onceki.Select(f => f.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var item in yeni.Where(f => yollar.Add(f.Path))) _files.Add(item);
        SonuclariGuncelle();
        BekleyenleriYaz();
        OnListChanged();
        KuyruguKaydet();
    }

    // ---------------------------------------------------------------- kayıt yeri

    private void OnChooseFolder(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog
        {
            Title = "Kayıt yerini seç",
            InitialDirectory = Directory.Exists(_outputFolder) ? _outputFolder : string.Empty,
        };
        if (dlg.ShowDialog(this) == true)
        {
            if (!YerelYol.Uygun(dlg.FolderName))
            { MessageBox.Show(this, "Çevrimdışı kullanım için yerel bir kayıt klasörü seç.", "Kayıt yeri"); return; }
            KayitKlasorunuUygula(dlg.FolderName);
        }
    }

    internal void KayitKlasorunuUygula(string yol)
    {
        YerelYol.Denetle(yol);
        _settings.OutputFolder = _outputFolder = OutputFolderBox.Text = yol;
        SonuclariGuncelle();
        BekleyenleriYaz();
        KaydetHemen();
        KuyruguKaydet();
        _klasorBeklemesi?.TrySetResult();
    }

    private void OnKlasoruTekrarDene(object sender, RoutedEventArgs e) => _klasorBeklemesi?.TrySetResult();

    private bool KlasorHatasiMi(Exception ex)
    {
        if (ex is KayitKlasoruHatasi) return true;
        try { OnKontrol.KlasoruDene(_outputFolder); return false; }
        catch (KayitKlasoruHatasi) { return true; }
    }

    private async Task KlasoruBekle(FileItem item, CancellationToken token)
    {
        item.Status = "Kayıt klasörü bekleniyor";
        item.Detail = _outputFolder;
        item.Progress = 0;
        BekleyenVideo.Text = "Sıranın devam edeceği video: " + item.ListeAdi;
        StatusText.Text = "Kayıt klasörü bekleniyor";
        _klasorBeklemesi = new(TaskCreationOptions.RunContinuationsAsynchronously);
        KlasorUyarisi.Visibility = Visibility.Visible;
        Taskbar.ProgressState = TaskbarItemProgressState.Paused;
        try { await _klasorBeklemesi.Task.WaitAsync(token); }
        finally
        {
            _klasorBeklemesi = null;
            KlasorUyarisi.Visibility = Visibility.Collapsed;
            Taskbar.ProgressState = TaskbarItemProgressState.Normal;
        }
    }

    private void OnOpenFolder(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(_outputFolder);
            OpenExplorer($"\"{_outputFolder}\"");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText.Text = "Kayıt klasörü açılamadı: " + ex.Message;
        }
    }

    private static void OpenExplorer(string arguments)
    {
        // Yalnızca Windows Gezgini açılır; ağ ya da dış program yok.
        Process.Start(new ProcessStartInfo("explorer.exe", arguments) { UseShellExecute = false })?.Dispose();
    }

    // ---------------------------------------------------------------- dışa aktarma

    private async void OnStartOrCancel(object sender, RoutedEventArgs e)
    {
        if (_cts is not null)
        {
            _cts.Cancel();
            StatusText.Text = "Durduruluyor…";
            UpdateStartState();
            return;
        }

        await VideolariIsle();
    }

    internal async Task VideolariIsle(FileItem? secili = null)
    {
        if (IsBusy || (secili != null && !_files.Contains(secili))) return;
        CheckTools();
        GirisKutulari.Uygula(this);
        var profile = SelectedProfile;
        // Bekleyen / hatalı / iptal edilen varsa yalnızca onlar; hepsi bittiyse (Tekrar işle) hepsi yeniden.
        List<FileItem> queue = secili != null ? [secili] :
            TekrarIslenecekMi ? _files.ToList() : _files.Where(f => f.State != ItemState.Done).ToList();
        if (!_ffmpegOk || queue.Count == 0)
        {
            return;
        }
        if (queue.Select(f => ArgsBuilder.SdrRenkUyarisi(_ayarlar, f.Medya)).FirstOrDefault(u => u != null) is { } renkUyarisi)
        {
            StatusText.Text = renkUyarisi;
            return;
        }
        if (queue.Select(f => VideoCiktisi.HedefCakismaUyarisi(_ayarlar, f.Medya)).FirstOrDefault(u => u != null) is { } uyari)
        {
            StatusText.Text = uyari + " Video → Kodlayıcı bölümünü kontrol et.";
            return;
        }

        // Kuyruktaki her video aynı ayarla kodlanır; kodlama sürerken paneldeki değişiklik sonraki başlatmaya kalır.
        var ayarlar = _ayarlar.Kopya();
        var ayarMetni = AyarDosyasi.Yaz(ayarlar);
        var baslangicKlasoru = _outputFolder;
        if (secili == null) _islenenKuyrukAyari = ayarlar;
        foreach (var item in queue)
        {
            item.Reset();
            item.IncelemeSirasi++;
            item.SesSorunu = item.KaynakSorunu = item.AyarFarkli = false;
            item.SesAdaylariniOku();
        }

        KaydetHemen();
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        var onKontrol = new OnKontrol();
        SetBusy(true);
        var ok = 0;
        var failed = 0;
        var canceled = false;
        FileItem? etkin = null;
        try
        {
            for (var i = 0; i < queue.Count; i++)
            {
                if (token.IsCancellationRequested)
                {
                    canceled = true;
                    break;
                }

                var item = etkin = queue[i];
                var index = i;
                item.State = ItemState.Running;
                item.Status = "Hazırlanıyor…";
                item.Basla();
                ShowOverall(index, queue.Count, 0, null);
                var progress = new Progress<double>(v =>
                {
                    item.Progress = v;
                    ShowOverall(index, queue.Count, v, item.Kalan);
                });

                var notlar = new List<string>();
                string[] Uyarilar() => notlar.Where(n => n.StartsWith("Uyarı: ", StringComparison.Ordinal)).ToArray();
                string UyariSatiri() => Uyarilar().FirstOrDefault() is { } u ? " · " + u.Split(" · Günlük: ")[0] : "";
                try
                {
                    EsitlemeRaporu? esitleme = null;
                    var girdi = Girdi(item, ayarlar, ayarMetni);
                    var output = await Exporter.ExportAsync(
                        item.Path,
                        _outputFolder,
                        profile,
                        ayarlar,
                        progress,
                        info => item.Status = "Kodlanıyor · " + info,
                        token,
                        r => esitleme = r,
                        yeniNot => notlar.Add(yeniNot), item.ElleSes, onKontrol);
                    item.OutputPath = output;
                    item.Progress = 1;
                    item.State = ItemState.Done;
                    KuyruguKaydet();
                    // LUFS eşitleme açıksa sonucu da yazılır: "-14,0 LUFS", "-16,0 LUFS (hedefe ulaşılamadı)", "-9,2 LUFS (dokunulmadı)".
                    item.Status = "Hazır · " + Path.GetFileName(output)
                                  + (item.Gecen is { } sure ? " · " + FileItem.SureMetni(sure) : string.Empty)
                                  + DosyaBoyutu(output)
                                  + (esitleme?.SatirMetni is { } sesSonucu ? " · " + sesSonucu : string.Empty) + UyariSatiri();
                    // Programın ayarlarda yaptığı değişiklikler (ör. FDK'nin açmadığı birleşimde en yakın ayar) ipucunda kalır.
                    item.Detail = output
                                  + (notlar.Count > 0 ? "\n\nAyarlanan:\n" + string.Join("\n", notlar.Select(n => "• " + n)) : string.Empty)
                                  + (esitleme is not null ? "\n\n" + esitleme.Ayrinti : string.Empty);
                    item.Sonuclar[profile.Kimlik] = new(girdi, output, FileItem.DosyaDamgasi.Oku(output), item.Status, item.Detail);
                    item.SonDenemeler.Remove(profile.Kimlik);
                    ok++;
                }
                catch (OperationCanceledException)
                {
                    item.Detail = Uyarilar().Length > 0 ? string.Join("\n", Uyarilar()) : null;
                    throw;
                }
                catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException && KlasorHatasiMi(ex))
                {
                    await KlasoruBekle(item, token);
                    token.ThrowIfCancellationRequested();
                    i--;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    item.State = ItemState.Failed;
                    var metin = HataAciklamasi.Metin(ex);
                    item.Status = "Hata: " + FirstLine(metin) + UyariSatiri();
                    if (Uyarilar().Length > 0) metin += "\n" + string.Join("\n", Uyarilar());
                    item.GunlukYolu = (ex as FfmpegHatasi)?.GunlukDosyasi;
                    item.Detail = metin + (item.GunlukYolu is { } g ? "\n\nAyrıntılı günlük: " + g : string.Empty);
                    item.Progress = 0;
                    SonDenemeyiSakla(item, profile.Kimlik);
                    failed++;
                }
            }
        }
        catch (OperationCanceledException) when (etkin != null)
        {
            etkin.State = ItemState.Canceled;
            etkin.Status = etkin.Sonuclar.ContainsKey(profile.Kimlik) ? "Son işlem iptal edildi" : "İptal edildi";
            if (etkin.Detail?.StartsWith("Uyarı: ", StringComparison.Ordinal) == true)
                etkin.Status += " · " + etkin.Detail.Split(" · Günlük: ")[0];
            else etkin.Detail = null;
            etkin.Progress = 0;
            SonDenemeyiSakla(etkin, profile.Kimlik);
            canceled = true;
        }
        finally
        {
            _cts.Dispose();
            _cts = null;
            if (_files.All(f => f.State == ItemState.Done)) _islenenKuyrukAyari = null;
            SetBusy(false);
            if (!AyniYol(baslangicKlasoru, _outputFolder) || AyarDosyasi.Yaz(_ayarlar) != ayarMetni)
            {
                SonuclariGuncelle();
                BekleyenleriYaz();
                KuyruguKaydet();
            }
        }

        StatusText.Text = Summary(ok, failed, canceled);
        if (_closeWhenDone)
        {
            Close();
        }
    }

    /// <summary>Oluşan dosyanın gerçek boyutu (" · 245 MB"); okunamazsa boş.</summary>
    private static string DosyaBoyutu(string yol)
    {
        try
        {
            return " · " + BoyutTahmini.Yaz(new FileInfo(yol).Length);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return string.Empty;
        }
    }

    private void ShowOverall(int index, int count, double current, TimeSpan? kalan)
    {
        var overall = count == 0 ? 0 : Math.Clamp((index + current) / count, 0, 1);
        Taskbar.ProgressValue = overall;
        // İlerleme yalnızca videonun satırında (çizgi, yüzde, kalan süre); pencerede ikinci bir çizgi yok.
        if (_cts is { IsCancellationRequested: false })
        {
            StatusText.Text = string.Empty;
        }
    }

    private static string Summary(int ok, int failed, bool canceled)
    {
        var parts = new List<string>();
        if (canceled)
        {
            parts.Add("İptal edildi");
        }

        if (ok > 0)
        {
            parts.Add($"{ok} video hazır");
        }

        if (failed > 0)
        {
            parts.Add(ok > 0 ? $"{failed} hatalı" : $"{failed} video hatalı");
        }

        return string.Join(" · ", parts);
    }

    private static string FirstLine(string message)
    {
        var line = message.Split('\n', 2)[0].Trim();
        return line.Length > 160 ? line[..160] + "…" : line;
    }

    private void SetBusy(bool busy)
    {
        IsBusy = busy;
        BtnStart.Content = busy ? "İptal" : TekrarIslenecekMi ? "Tekrar işle" : "Başlat";
        if (busy)
        {
            BtnStart.ToolTip = null;
        }
        BtnStart.Style = (Style)FindResource(busy ? "DangerButton" : "PrimaryButton");
        GeriAlBildirimi.IsEnabled = !busy;
        BtnAdd.IsEnabled = !busy;
        BtnFolder.IsEnabled = !busy;
        ProfilSecimAlani.IsEnabled = !busy;
        RbTikTok.IsEnabled = !busy;
        RbInstagram.IsEnabled = !busy;
        RbYouTube.IsEnabled = !busy;
        BtnClear.IsEnabled = !busy && _files.Count > 0;
        Taskbar.ProgressValue = 0;
        Taskbar.ProgressState = busy ? TaskbarItemProgressState.Normal : TaskbarItemProgressState.None;
        ProfilAdiniYaz();
        if (!busy)
        {
            BekleyenleriYaz();
        }

        UpdateStartState();
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (!IsBusy)
        {
            GirisKutulari.Uygula(this);
            if (!KaydetHemen() && !ConfirmDialog.Ask(this, "Ayarlar diske kaydedilemedi",
                "Son değişikliklerin bu oturumda geçerli. Kaydetmeden kapatmak istiyor musun?",
                "Kaydetmeden kapat", "Pencereye dön"))
            {
                _closeWhenDone = false;
                e.Cancel = true;
            }
            return;
        }

        // Kodlama sürerken pencere hemen kapanmaz: önce ffmpeg durdurulur, yarım dosya silinir.
        e.Cancel = true;
        if (_closeWhenDone)
        {
            return;
        }

        if (ConfirmDialog.Ask(
                this,
                "Dışa aktarma sürüyor",
                "Durdurup kapatılsın mı? Yarım kalan dosya silinir.",
                "Durdur ve kapat",
                "Devam et"))
        {
            _closeWhenDone = true;
            _cts?.Cancel();
        }
    }

    // ---------------------------------------------------------------- derleme kontrolü

    /// <summary>
    /// Yalnızca GitHub'daki pencere kontrolü için: listeye örnek satırlar konur ve ayar satırları açılır,
    /// böylece ekran görüntüsünde arayüzün dolu hâli görünür. Dosyalar diskte yoktur, kodlanmaz.
    /// </summary>
    internal void KontrolIcinDoldur()
    {
        var klasor = Path.Combine(Path.GetTempPath(), "Relios Export örnek");
        var bekleyen = new FileItem(Path.Combine(klasor, "edit1.mp4"))
        {
            HariciSes = Path.Combine(klasor, "edit1.wav"),
            // 60 saniyelik 1080×1920 video. TikTok varsayılanında (CRF, bit hızı üst sınırı yok) tahmin yazılmaz;
            // YouTube'da "en çok" tahmini yazılır (CRF 18 + en yüksek 34375 kb/s, ses FDK AAC 128 kb/s).
            Medya = new MediaInfo(1080, 1920, 1, 1, 0, 60, true, 30, "bt709", "bt709", "tv") { VideoCodec = "h264", VideoProfil = "High", VideoSeviye = 41 },
        };
        BekliyorYaz(bekleyen);
        var calisan = new FileItem(Path.Combine(klasor, "Türkçe ğüşıöç İsim.mov"))
        {
            State = ItemState.Running,
            Status = "Kodlanıyor · 1920×1080 · 60 fps · kırpılıyor · Ses: Türkçe ğüşıöç İsim.wav",
            Progress = 0.42,
        };
        var biten = new FileItem(Path.Combine(klasor, "klip.mp4"))
        {
            State = ItemState.Done,
            Status = "Hazır · klip_TikTok.mp4 · 1 dk 05 sn · 128 MB · -14,0 LUFS",
            Progress = 1,
        };
        var hatali = new FileItem(Path.Combine(klasor, "bozuk.mkv"))
        {
            State = ItemState.Failed,
            Status = "Hata: ffmpeg çalışmadı (kod 1)",
        };
        _files.Add(bekleyen);
        _files.Add(calisan);
        _files.Add(biten);
        _files.Add(hatali);

        foreach (var exp in AyarPaneli.Children.OfType<Expander>().Take(3))
        {
            exp.IsExpanded = true;
        }
    }

    /// <summary>
    /// Yalnızca pencere kontrolü için: listede yalnızca bitmiş videolar kalır; Başlat düğmesi "Tekrar işle"
    /// olmalı. Düğmenin yazısını döndürür.
    /// </summary>
    internal string KontrolIcinHepsiBitti()
    {
        foreach (var item in _files.Where(f => f.State != ItemState.Done).ToList())
        {
            _files.Remove(item);
        }

        if (_files.Count == 0)
        {
            _files.Add(new FileItem(Path.Combine(Path.GetTempPath(), "Relios Export örnek", "klip.mp4")));
        }

        foreach (var item in _files)
        {
            item.State = ItemState.Done;
            item.Status = "Hazır · " + Path.GetFileNameWithoutExtension(item.Path) + "_TikTok.mov";
            item.Progress = 1;
        }

        OnListChanged();
        return BtnStart.Content as string ?? string.Empty;
    }

    /// <summary>Yalnızca pencere kontrolü için: panelin bütün satırları açılır (tam görüntü).</summary>
    internal void KontrolIcinTumSatirlariAc()
    {
        foreach (var exp in AyarPaneli.Children.OfType<Expander>())
        {
            exp.IsExpanded = true;
        }
    }

    /// <summary>Yalnızca pencere kontrolü için: ilk satırın durum yazısı (tahmini boyut görünüyor mu).</summary>
    internal string KontrolIlkSatir => _files.Count > 0 ? _files[0].Status : string.Empty;

    internal ProfilAyarlari KontrolAyarlari => _ayarlar;

    /// <summary>Üst çubuktaki özetler (arayüz taraması: ayar değişikliği özete yansıyor mu).</summary>
    internal IEnumerable<OzetParcasi> KontrolEtiketler => ProfileTags.ItemsSource as IEnumerable<OzetParcasi> ?? [];

    /// <summary>Seçili profile hazır ayarlar yükler (arayüz taraması: her bağlam fabrika ayarlarından başlar).</summary>
    internal void KontrolProfilYukle(ProfilAyarlari a)
    {
        _settings.Profiller[SelectedProfile.Id] = a;
        AyarlariBagla();
    }

    internal AppSettings KontrolAyarDosyasi => _settings;

    /// <summary>Yalnızca denemelerde: Varsayılan menüsünü açar / kapatır (ekran görüntüsü için).</summary>
    internal void KontrolVarsayilanMenusu(bool ac)
    {
        if (ac)
        {
            VarsayilanDugmesiniYaz();
            VarsayilanMenusu.HorizontalOffset = BtnVarsayilan.ActualWidth - VarsayilanMenuIcerigi.Width;
        }

        VarsayilanMenusu.IsOpen = ac;
    }

    /// <summary>Yalnızca denemelerde: varsayılanların önbelleğini siler (kendi varsayılanı dışarıdan değişince).</summary>
    internal void KontrolVarsayilanlariUnut()
    {
        _varsayilanlar.Clear();
        VarsayilanDugmesiniYaz();
    }

    // ---------------------------------------------------------------- uçtan uca deneme (yalnızca GitHub, --uctan-uca)

    /// <summary>Kayıt yeri (ayar dosyasına yazılmaz).</summary>
    internal void KontrolCiktiKlasoru(string yol)
    {
        _outputFolder = yol;
        OutputFolderBox.Text = yol;
    }

    /// <summary>Dosya ekleme: sürükle-bırak ve "Video ekle" ile aynı yol.</summary>
    internal void KontrolEkle(params string[] yollar) => AddPaths(yollar);

    internal IReadOnlyList<FileItem> KontrolSatirlar => _files;

    internal bool KontrolMesgul => IsBusy;

    internal string KontrolDurum => StatusText.Text;

    /// <summary>Satırdaki "çıkar" düğmesi.</summary>
    internal void KontrolCikar(FileItem item) => OnRemoveItem(new FrameworkElement { DataContext = item }, new RoutedEventArgs());

    /// <summary>Bir düğmeye tıklama (yalnızca düğme etkinse; değilse false).</summary>
    internal static bool KontrolTikla(System.Windows.Controls.Primitives.ButtonBase dugme)
    {
        if (!dugme.IsEnabled)
        {
            return false;
        }

        dugme.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        return true;
    }
}
