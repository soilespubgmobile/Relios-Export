using System.Windows;
using ReliosExport.Arayuz;
using ReliosExport.Core;
using ReliosExport.Core.Ayarlar;

namespace ReliosExport;

/// <summary>NVENC H.264 (ekran kartı) ayarları. Pencere kopya üzerinde çalışır: "Vazgeç" bir şey değiştirmez.</summary>
public partial class NvencPenceresi : Window
{
    private readonly ProfilAyarlari _onizleme;
    private readonly double _fps;

    public NvencPenceresi(ProfilAyarlari profil)
    {
        InitializeComponent();

        _onizleme = profil.Kopya();
        _fps = PencereOrtak.OnizlemeKareHizi(profil);
        KomutNotu.Text = PencereOrtak.KomutNotu(profil, nvenc: true).Replace("(keyint, min-keyint, scenecut)", "(-g, sahne değişimi)");
        Sonuc = AyarDosyasi.Kopyala(profil.Video.Nvenc);
        Sonuc.Degisti += (_, _) => KomutuYaz();
        _onizleme.Video.Nvenc = Sonuc;
        DataContext = Sonuc;
        KomutuYaz();
    }

    /// <summary>"Tamam" ile kapanınca kullanılacak ayarlar.</summary>
    public NvencAyarlari Sonuc { get; }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowTheme.Apply(this);
    }

    private bool KomutuYaz()
    {
        try
        {
            KomutKutusu.Text = ArgsBuilder.NvencKomutMetni(_onizleme, _fps);
            return true;
        }
        catch (InvalidOperationException ex)
        {
            KomutKutusu.Text = ex.Message;
            return false;
        }
    }

    private void OnTamam(object sender, RoutedEventArgs e)
    {
        GirisKutulari.Uygula(this);
        if (KomutuYaz()) DialogResult = true;
        else Sekmeler.SelectedIndex = Sekmeler.Items.Count - 1;
    }
}
