using System.Windows;
using ReliosExport.Arayuz;
using ReliosExport.Core;
using ReliosExport.Core.Ayarlar;

namespace ReliosExport;

public partial class HevcPenceresi : Window
{
    private readonly ProfilAyarlari _profil;
    private readonly bool _gpu;
    public HevcAyarlari Sonuc => _profil.Video.EtkinHevc;

    public HevcPenceresi(ProfilAyarlari profil)
    {
        InitializeComponent();
        _profil = profil.Kopya();
        _gpu = _profil.Video.Kodlayici == VideoKodlayici.HevcNvenc;
        Title = _gpu ? "HEVC · NVIDIA NVENC ayarları" : "HEVC · x265 işlemci ayarları";
        X265Ana.Visibility = X265Detay.Visibility = _gpu ? Visibility.Collapsed : Visibility.Visible;
        HevcNvencAna.Visibility = HevcNvencDetay.Visibility = _gpu ? Visibility.Visible : Visibility.Collapsed;
        KomutNotu.Text = PencereOrtak.KomutNotu(profil, _gpu);
        if (profil.Video.HedefMb > 0)
            KomutNotu.Text += $" Hedef {profil.Video.HedefMb} MB. Gerçek bit hızı süre ve sese göre hesaplanır. Aşağıda örnek olarak 1000 kb/s kullanılır.";
        foreach (var uyari in new[] { X265Butce, HevcNvencButce })
        {
            uyari.Visibility = profil.Video.HedefMb > 0 ? Visibility.Visible : Visibility.Collapsed;
            uyari.Text = $"Hedef {profil.Video.HedefMb} MB. Bu dosyada bit hızı süre ve sese göre hesaplanır. Kayıpsız mod için hedefi 0 yap.";
        }
        Bagla();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowTheme.Apply(this);
    }

    private void Bagla()
    {
        X265Ana.DataContext = X265Detay.DataContext = _profil.Video.X265;
        HevcNvencAna.DataContext = HevcNvencDetay.DataContext = _profil.Video.HevcNvenc;
        Sonuc.Degisti += Degisti;
        KomutuYaz();
    }
    private void Degisti(object? sender, EventArgs e) => KomutuYaz();

    private bool KomutuYaz()
    {
        try
        {
            var args = HevcSecenekleri.Olustur(_profil, PencereOrtak.OnizlemeKareHizi(_profil), _profil.Video.HedefMb > 0 ? 1000 : null);
            string s = ArgsBuilder.KomutMetni(args);
            KomutKutusu.Text = Sonuc.Mod == HevcModu.IkiGecis && !_gpu
                ? s + " -pass 1 -x265-stats <geçici dosya>\n" + s + " -pass 2 -x265-stats <geçici dosya>" : s;
            return true;
        }
        catch (InvalidOperationException ex)
        {
            KomutKutusu.Text = ex.Message;
            return false;
        }
    }

    private void OnOnAyaraBirak(object sender, RoutedEventArgs e)
    {
        GirisKutulari.Uygula(this);
        var eski = Sonuc;
        eski.Degisti -= Degisti;
        if (_gpu) _profil.Video.HevcNvenc = new();
        else _profil.Video.X265 = new();
        var yeni = Sonuc;
        yeni.OnAyar = eski.OnAyar;
        yeni.Ayar = eski.Ayar;
        yeni.OnBit = eski.OnBit;
        yeni.Mod = eski.Mod;
        yeni.Kalite = eski.Kalite;
        yeni.Qp = eski.Qp;
        yeni.BitHizi = eski.BitHizi;
        yeni.MaksBitHizi = eski.MaksBitHizi;
        yeni.Tampon = eski.Tampon;
        Bagla();
    }

    private void OnTamam(object sender, RoutedEventArgs e)
    {
        GirisKutulari.Uygula(this);
        if (KomutuYaz()) DialogResult = true;
        else Sekmeler.SelectedIndex = 2;
    }
}
