using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.IO;
using Microsoft.Win32;
using ReliosExport.Core;
using ReliosExport.Arayuz;

namespace ReliosExport;

public partial class ProfilEklePenceresi : Window
{
    private readonly AppSettings _ayarlar;
    private readonly ExportProfile? _duzenlenen;
    private ProfilYedegi? _yedek;
    internal const string ProfilFiltresi = "Relios Export profili|*.reliosprofil";
    public ExportProfile? Sonuc { get; private set; }

    public ProfilEklePenceresi(AppSettings ayarlar, ExportProfile secili, bool adDegistir = false)
    {
        InitializeComponent();
        _ayarlar = ayarlar;
        Temel.ItemsSource = ayarlar.TumProfiller().ToList();
        Temel.SelectedItem = secili;
        if (adDegistir)
        {
            _duzenlenen = secili;
            Title = "Profil adını değiştir";
            Dosyadan.Visibility = Temel.Visibility = TemelEtiketi.Visibility = Visibility.Collapsed;
            AdNotu.Visibility = Visibility.Visible;
            Kaydet.Content = "Kaydet";
            Ad.Text = secili.DisplayName;
            Ad.SelectAll();
        }
        Loaded += (_, _) => Ad.Focus();
    }

    protected override void OnSourceInitialized(EventArgs e) { base.OnSourceInitialized(e); WindowTheme.Apply(this); }

    private void OnDosyadan(object sender, RoutedEventArgs e)
    {
        var sec = new OpenFileDialog { Title = "Profil dosyasını seç", Filter = ProfilFiltresi };
        YedekSec(sec.ShowDialog(this) == true ? sec.FileName : null);
    }

    internal void YedekSec(string? yol)
    {
        if (yol == null) return;
        try
        {
            _yedek = ProfilYedegi.Oku(yol);
            Kaydet.IsEnabled = true;
            Ad.Text = _yedek.Ad;
            Temel.Visibility = TemelEtiketi.Visibility = Visibility.Collapsed;
            Dosyadan.Content = "Başka dosya seç…";
            Kaydet.Content = "Profili ekle";
            AdNotu.Text = Path.GetFileName(yol) + " · " + _yedek.Temel;
            AdNotu.Visibility = Visibility.Visible;
            Hata.Text = _ayarlar.TumProfiller().Any(p => string.Equals(p.DisplayName, Ad.Text, StringComparison.CurrentCultureIgnoreCase))
                ? "Bu ad kullanılıyor. Yeni profil için başka bir ad yaz." : "";
            Ad.Focus();
            Ad.SelectAll();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException)
        {
            _yedek = null;
            Ad.Clear();
            AdNotu.Text = "";
            AdNotu.Visibility = Temel.Visibility = TemelEtiketi.Visibility = Visibility.Collapsed;
            Kaydet.IsEnabled = false;
            Dosyadan.Content = "Başka dosya seç…";
            Hata.Text = ex.Message;
        }
    }

    private void OnOlustur(object sender, RoutedEventArgs e)
    {
        if (!Kaydet.IsEnabled || Temel.SelectedItem is not ExportProfile p) return;
        try
        {
            if (_duzenlenen != null) Sonuc = _ayarlar.ProfilAdiniDegistir(_duzenlenen, Ad.Text);
            else if (_yedek != null) Sonuc = _ayarlar.YedektenEkle(_yedek, Ad.Text);
            else Sonuc = _ayarlar.ProfilEkle(Ad.Text, p);
            DialogResult = true;
        }
        catch (Exception ex) when (ex is ArgumentException or System.IO.IOException) { Hata.Text = ex.Message; Ad.Focus(); }
    }
}

public partial class MainWindow
{
    private RadioButton SekmeEkle(ExportProfile p)
    {
        var sekme = new RadioButton { Content = p.DisplayName, Tag = p, GroupName = "Platform",
            Margin = new Thickness(2,0,0,0), Padding = new Thickness(12,0,3,0), Style = (Style)FindResource("PillTab"),
            ContentTemplate = (DataTemplate)FindResource("KisiselSekmeIcerigi") };
        sekme.Checked += OnProfileChanged;
        ProfilSekmeleri.Children.Add(sekme);
        return sekme;
    }

    private void OnProfilEkle(object sender, RoutedEventArgs e)
    {
        GirisKutulari.Uygula(this);
        var dlg = new ProfilEklePenceresi(_settings, SelectedProfile) { Owner = this };
        if (dlg.ShowDialog() != true || dlg.Sonuc is not { } p) return;
        var sekme = SekmeEkle(p);
        sekme.IsChecked = true;
        sekme.UpdateLayout();
        sekme.BringIntoView();
        KaydetHemen();
    }

    private RadioButton HazirSekme(ExportProfileId id) => id switch
    {
        ExportProfileId.YouTube => RbYouTube,
        ExportProfileId.Instagram => RbInstagram,
        _ => RbTikTok
    };

    private void OnProfilMenusu(object sender, RoutedEventArgs e)
    {
        if (IsBusy || sender is not Button { Tag: ExportProfile { OzelId: not null } } dugme) return;
        e.Handled = true;
        dugme.BringIntoView();
        ProfilMenusu.PlacementTarget = dugme;
        ProfilMenuIcerigi.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        ProfilMenusu.HorizontalOffset = dugme.ActualWidth - ProfilMenuIcerigi.DesiredSize.Width;
        ProfilMenusu.IsOpen = true;
    }

    private void OnProfilMenusuAcildi(object sender, EventArgs e) => BtnProfilAdiniDegistir.Focus();

    private void OnProfiliKaydet(object sender, RoutedEventArgs e)
    {
        ProfilMenusu.IsOpen = false;
        if (IsBusy || ProfilMenusu.PlacementTarget is not Button { Tag: ExportProfile { OzelId: not null } p }) return;
        GirisKutulari.Uygula(this);
        var sec = new SaveFileDialog { Title = "Profili dosyaya kaydet", Filter = ProfilEklePenceresi.ProfilFiltresi,
            DefaultExt = ProfilYedegi.Uzanti, FileName = p.FileSuffix[1..] + ProfilYedegi.Uzanti };
        if (sec.ShowDialog(this) != true) return;
        try
        {
            _settings.ProfilYedeginiAl(p).Yaz(sec.FileName);
            StatusText.Text = "Profil kaydedildi · " + Path.GetFileName(sec.FileName);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException)
        { StatusText.Text = "Profil kaydedilemedi. " + ex.Message; }
    }

    private void OnProfilMenuTus(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        ProfilMenusu.IsOpen = false;
        ProfilMenusu.PlacementTarget?.Focus();
        e.Handled = true;
    }

    private void OnProfilAdiniDegistir(object sender, RoutedEventArgs e)
    {
        ProfilMenusu.IsOpen = false;
        if (IsBusy || ProfilMenusu.PlacementTarget is not Button { Tag: ExportProfile { OzelId: not null } p } dugme) return;
        dugme.Focus();
        var dlg = new ProfilEklePenceresi(_settings, p, adDegistir: true) { Owner = this };
        if (dlg.ShowDialog() != true || dlg.Sonuc is not { } yeni) return;
        var sekme = ProfilSekmeleri.Children.OfType<RadioButton>().Single(t => Equals(t.Tag, p));
        sekme.Tag = yeni;
        sekme.Content = yeni.DisplayName;
        _varsayilanlar.Remove(p);
        if (sekme.IsChecked == true) AyarlariBagla();
        KuyruguKaydet();
    }

    private void OnProfiliSil(object sender, RoutedEventArgs e)
    {
        ProfilMenusu.IsOpen = false;
        if (IsBusy || ProfilMenusu.PlacementTarget is not Button { Tag: ExportProfile { OzelId: not null } p } dugme) return;
        dugme.Focus();
        var sekme = ProfilSekmeleri.Children.OfType<RadioButton>().First(t => Equals(t.Tag, p));
        bool secili = sekme.IsChecked == true;
        bool bekleyen = _bekleyenKuyruk?.ProfilKimligi == p.Kimlik;
        string mesaj = "Profil sekmesi ve bu profile ait varsayılan ayarlar silinecek. Videoların ve ad vererek kaydettiğin ön ayarlar korunacak.";
        if (bekleyen) mesaj += $" Yarım kalan liste geri yüklenirse {p.Id} ayarlarını kullanacak.";
        else if (secili) mesaj += $" {p.Id} profiline geçilecek.";
        if (!ConfirmDialog.Ask(this, $"“{p.DisplayName}” profili silinsin mi?", mesaj, "Profili sil", "Vazgeç")) return;

        bool kuyrukta = bekleyen || (!_kuyrukKarariBekliyor && secili && _files.Any(f => f.State != ItemState.Done));
        if (!_settings.ProfiliSilmeyiDene(p, kuyrukta))
        {
            StatusText.Text = "Profil silinemedi. Ayarlar dosyasına yazılamadı.";
            return;
        }
        _varsayilanlar.Remove(p);
        foreach (var item in _files.Concat(_temizlenen ?? []))
        {
            item.Sonuclar.Remove(p.Kimlik);
            item.SonDenemeler.Remove(p.Kimlik);
        }
        if (secili)
        {
            var temel = HazirSekme(p.Id);
            // Silme sırasında listede bitmiş videoları yeniden bekliyor durumuna geçirme.
            _lastProfile = p.Id.ToString();
            temel.IsChecked = true;
            temel.BringIntoView();
            temel.Focus();
        }
        ProfilSekmeleri.Children.Remove(sekme);
        ProfilMenusu.PlacementTarget = null;
    }
}
