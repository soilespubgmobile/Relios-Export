using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ReliosExport.Core;
using ReliosExport.Arayuz;

namespace ReliosExport;

public partial class ProfilEklePenceresi : Window
{
    private readonly AppSettings _ayarlar;
    private readonly ExportProfile? _duzenlenen;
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
            Temel.Visibility = TemelEtiketi.Visibility = Visibility.Collapsed;
            AdNotu.Visibility = Visibility.Visible;
            Kaydet.Content = "Kaydet";
            Ad.Text = secili.DisplayName;
            Ad.SelectAll();
        }
        Loaded += (_, _) => Ad.Focus();
    }

    protected override void OnSourceInitialized(EventArgs e) { base.OnSourceInitialized(e); WindowTheme.Apply(this); }

    private void OnOlustur(object sender, RoutedEventArgs e)
    {
        if (Temel.SelectedItem is not ExportProfile p) return;
        try { Sonuc = _duzenlenen == null ? _ayarlar.ProfilEkle(Ad.Text, p) : _ayarlar.ProfilAdiniDegistir(_duzenlenen, Ad.Text); DialogResult = true; }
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
        foreach (var item in _files) item.Sonuclar.Remove(p.Kimlik);
        if (_temizlenen != null) foreach (var item in _temizlenen) item.Sonuclar.Remove(p.Kimlik);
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
