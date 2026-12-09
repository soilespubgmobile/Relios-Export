using System.Windows;
using System.Windows.Controls;
using ReliosExport.Core;
using ReliosExport.Arayuz;

namespace ReliosExport;

public partial class ProfilEklePenceresi : Window
{
    private readonly AppSettings _ayarlar;
    public ExportProfile? Sonuc { get; private set; }

    public ProfilEklePenceresi(AppSettings ayarlar, ExportProfile secili)
    {
        InitializeComponent();
        _ayarlar = ayarlar;
        Temel.ItemsSource = ayarlar.TumProfiller().ToList();
        Temel.SelectedItem = secili;
        Loaded += (_, _) => Ad.Focus();
    }

    protected override void OnSourceInitialized(EventArgs e) { base.OnSourceInitialized(e); WindowTheme.Apply(this); }

    private void OnOlustur(object sender, RoutedEventArgs e)
    {
        if (Temel.SelectedItem is not ExportProfile p) return;
        try { Sonuc = _ayarlar.ProfilEkle(Ad.Text, p); DialogResult = true; }
        catch (ArgumentException ex) { Hata.Text = ex.Message; Ad.Focus(); }
    }
}

public partial class MainWindow
{
    private RadioButton SekmeEkle(ExportProfile p)
    {
        var sekme = new RadioButton { Content = p.DisplayName, Tag = p, GroupName = "Platform",
            Margin = new Thickness(2,0,0,0), Style = (Style)FindResource("PillTab") };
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
}
