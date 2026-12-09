using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using ReliosExport.Arayuz;
using ReliosExport.Core;
using ReliosExport.Core.Ayarlar;

namespace ReliosExport;

public partial class SahnePenceresi : Window
{
    private readonly FileItem _dosya;
    private readonly ExportProfile _profil;
    private readonly ProfilAyarlari _ayar;
    private readonly string _klasor = Path.Combine(Path.GetTempPath(), "Relios Export", "ab-" + Guid.NewGuid().ToString("N"));
    private CancellationTokenSource? _iptal;
    private bool _kapanacak;
    private VideoKodlayici _a, _b;
    public VideoKodlayici? Secilen { get; private set; }

    public SahnePenceresi(FileItem dosya, ExportProfile profil, ProfilAyarlari ayar)
    {
        InitializeComponent();
        (_dosya, _profil, _ayar) = (dosya, profil, ayar);
        var secimler = Secenekler.VideoKodlayicilar.Where(x => !Equals(x.Deger, VideoKodlayici.Kopyala)).ToArray();
        Sol.ItemsSource = Sag.ItemsSource = secimler;
        Sol.SelectedValue = ayar.Video.Kodlayici == VideoKodlayici.Kopyala ? VideoKodlayici.X264 : ayar.Video.Kodlayici;
        Sag.SelectedValue = Equals(Sol.SelectedValue, VideoKodlayici.HevcNvenc) ? VideoKodlayici.X265 : VideoKodlayici.HevcNvenc;
        void SecimDegisti(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            SecA.IsEnabled = SecB.IsEnabled = false;
        }
        Sol.SelectionChanged += SecimDegisti;
        Sag.SelectionChanged += SecimDegisti;
        Basla.TextChanged += (_, _) => SecA.IsEnabled = SecB.IsEnabled = false;
        Sure.Text = $"Video {dosya.Medya!.DurationSeconds:0.##} sn";
        Closing += (_, e) => { if (_iptal != null) { e.Cancel = true; _kapanacak = true; _iptal.Cancel(); } };
        Closed += (_, _) => { Oynatici.Close(); Temizle(); };
    }

    private void Temizle()
    {
        try { if (Directory.Exists(_klasor)) Directory.Delete(_klasor, true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private async void OnHazirla(object sender, RoutedEventArgs e) => await KarsilastirAsync();

    internal async Task KarsilastirAsync()
    {
        if (_iptal != null) { _iptal.Cancel(); return; }
        var sure = _dosya.Medya!.VideoSuresi > 0 ? _dosya.Medya.VideoSuresi : _dosya.Medya.DurationSeconds;
        if (!double.TryParse(Basla.Text, out var bas) || !double.IsFinite(bas) || bas < 0 || bas >= sure)
        { Bilgi.Text = "Başlangıç videonun süresi içinde olmalı."; return; }
        _a = (VideoKodlayici)Sol.SelectedValue;
        _b = (VideoKodlayici)Sag.SelectedValue;
        if (_a == _b) { Bilgi.Text = "İki farklı kodlayıcı seç."; return; }
        _iptal = new();
        var ct = _iptal.Token;
        Oynatici.Close();
        Oynat.IsEnabled = SecA.IsEnabled = SecB.IsEnabled = false;
        Basla.IsEnabled = Sol.IsEnabled = Sag.IsEnabled = false;
        Hazirla.Content = "İptal";
        try
        {
            Temizle();
            Directory.CreateDirectory(_klasor);
            Bilgi.Text = "Seçtiğin sahne hazırlanıyor…";
            var ornek = Path.Combine(_klasor, "sahne.mkv");
            var uzunluk = Math.Min(10, sure - bas);
            await FfmpegRunner.RunAsync(["-hide_banner", "-nostdin", "-y", "-ss", bas.ToString("0.######", CultureInfo.InvariantCulture),
                "-i", _dosya.Path, "-t", uzunluk.ToString("0.######", CultureInfo.InvariantCulture), "-map", "0:v:0", "-an",
                "-fps_mode", "passthrough", "-c:v", "ffv1", ornek], uzunluk, null, ct);
            async Task<(string Yol, string Ozet)> Kodla(string ad, VideoKodlayici kod)
            {
                var k = _ayar.Kopya();
                k.Video.Kodlayici = kod;
                k.Video.HedefMb = 0;
                k.Ses.Kaynak = SesKaynagi.Sessiz;
                var zaman = Stopwatch.StartNew();
                var p = new Progress<double>(v => Bilgi.Text = $"{ad} · {k.Video.KodlayiciOzeti} · %{v * 100:0}");
                var cikti = await Exporter.ExportAsync(ornek, Path.Combine(_klasor, ad), _profil, k, p, null, ct);
                return (cikti, $"{ad} · {new FileInfo(cikti).Length / 1e6:0.00} MB · {zaman.Elapsed.TotalSeconds:0.0} sn");
            }
            var sol = await Kodla("A", _a);
            var sag = await Kodla("B", _b);
            var karsilastirma = Path.Combine(_klasor, "karsilastirma.mp4");
            Bilgi.Text = "Eşzamanlı önizleme hazırlanıyor…";
            await FfmpegRunner.RunAsync(["-hide_banner","-nostdin","-y","-i",sol.Yol,"-i",sag.Yol,"-filter_complex",
                "[0:v]scale=640:480:force_original_aspect_ratio=decrease:force_divisible_by=2,pad=640:480:-1:-1,setsar=1[l];[1:v]scale=640:480:force_original_aspect_ratio=decrease:force_divisible_by=2,pad=640:480:-1:-1,setsar=1[r];[l][r]hstack[v]",
                "-map","[v]","-an","-c:v","libx264","-preset","veryfast","-crf","10","-pix_fmt","yuv420p",karsilastirma], uzunluk, null, ct);
            Bilgi.Text = $"{sol.Ozet}     |     {sag.Ozet}     ·     Sessiz video, boyut sınırı kapalı";
            Oynatici.Source = new Uri(karsilastirma);
            Oynatici.Play();
            Oynat.IsEnabled = SecA.IsEnabled = SecB.IsEnabled = true;
        }
        catch (OperationCanceledException) { Bilgi.Text = "Karşılaştırma iptal edildi."; }
        catch (Exception ex) { Bilgi.Text = ex.Message; }
        finally
        {
            _iptal.Dispose(); _iptal = null;
            Basla.IsEnabled = Sol.IsEnabled = Sag.IsEnabled = true;
            Hazirla.Content = "Karşılaştır";
            if (_kapanacak) Close();
        }
    }
    private void Bitti(object sender, RoutedEventArgs e) => Oynatici.Pause();
    private void MedyaHatasi(object sender, ExceptionRoutedEventArgs e) => Bilgi.Text += " · Windows oynatıcısı önizlemeyi açamadı.";
    private void OnOynat(object sender, RoutedEventArgs e) { Oynatici.Position = TimeSpan.Zero; Oynatici.Play(); }
    private void OnSecA(object sender, RoutedEventArgs e) { Secilen = _a; DialogResult = true; }
    private void OnSecB(object sender, RoutedEventArgs e) { Secilen = _b; DialogResult = true; }
    private void OnKapat(object sender, RoutedEventArgs e) => Close();
}
