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
    private readonly ProfilAyarlari _solAyar;
    private readonly ProfilAyarlari _sagAyar;
    private readonly string _klasor = Path.Combine(Path.GetTempPath(), "Relios Export", "ab-" + Guid.NewGuid().ToString("N"));
    private CancellationTokenSource? _iptal;
    private bool _kapanacak;
    private (string A, string B)? _asilCiktilar;
    public VideoAyarlari? Secilen { get; private set; }

    public SahnePenceresi(FileItem dosya, ExportProfile profil, ProfilAyarlari ayar)
    {
        InitializeComponent();
        (_dosya, _profil) = (dosya, profil);
        _solAyar = ayar.Kopya();
        _sagAyar = ayar.Kopya();
        _solAyar.Video.HedefMb = _sagAyar.Video.HedefMb = 0;
        var secimler = Secenekler.VideoKodlayicilar.Where(x => !Equals(x.Deger, VideoKodlayici.Kopyala)).ToArray();
        Sol.ItemsSource = Sag.ItemsSource = secimler;
        Sol.SelectedValue = ayar.Video.Kodlayici == VideoKodlayici.Kopyala ? VideoKodlayici.X264 : ayar.Video.Kodlayici;
        Sag.SelectedValue = Equals(Sol.SelectedValue, VideoKodlayici.HevcNvenc) ? VideoKodlayici.X265 : VideoKodlayici.HevcNvenc;
        _solAyar.Video.Kodlayici = (VideoKodlayici)Sol.SelectedValue;
        _sagAyar.Video.Kodlayici = (VideoKodlayici)Sag.SelectedValue;
        Sol.SelectionChanged += (_, _) =>
        {
            if (Sol.SelectedValue is VideoKodlayici kod) _solAyar.Video.Kodlayici = kod;
            SonucuKapat();
        };
        Sag.SelectionChanged += (_, _) =>
        {
            if (Sag.SelectedValue is VideoKodlayici kod) _sagAyar.Video.Kodlayici = kod;
            SonucuKapat();
        };
        Basla.TextChanged += (_, _) => SonucuKapat();
        Sure.Text = $"Video {dosya.Medya!.DurationSeconds:0.##} sn";
        Closing += (_, e) => { if (_iptal != null) { e.Cancel = true; _kapanacak = true; _iptal.Cancel(); } };
        Closed += (_, _) => { Oynatici.Close(); Temizle(); };
    }

    private void SonucuKapat()
    {
        if (SecA.IsEnabled) Bilgi.Text = "Ayar değişti. Yeni sonucu görmek için Karşılaştır’a bas.";
        _asilCiktilar = null;
        KareIncele.IsEnabled = SecA.IsEnabled = SecB.IsEnabled = Oynat.IsEnabled = false;
        Oynatici.Close();
    }

    private void OnTarafAyari(object sender, RoutedEventArgs e)
    {
        var taraf = sender == SolAyar ? _solAyar : _sagAyar;
        var v = taraf.Video;
        if (v.Kodlayici == VideoKodlayici.X264)
        {
            var dlg = new X264Penceresi(taraf) { Owner = this };
            if (dlg.ShowDialog() != true) return;
            v.X264 = dlg.Sonuc;
        }
        else if (v.Kodlayici == VideoKodlayici.Nvenc)
        {
            var dlg = new NvencPenceresi(taraf) { Owner = this };
            if (dlg.ShowDialog() != true) return;
            v.Nvenc = dlg.Sonuc;
        }
        else
        {
            var dlg = new HevcPenceresi(taraf) { Owner = this };
            if (dlg.ShowDialog() != true) return;
            if (dlg.Sonuc is X265Ayarlari x) v.X265 = x;
            if (dlg.Sonuc is HevcNvencAyarlari n) v.HevcNvenc = n;
        }
        SonucuKapat();
    }

    internal static void Uygula(VideoAyarlari hedef, VideoAyarlari secim)
    {
        hedef.Kodlayici = secim.Kodlayici;
        switch (secim.Kodlayici)
        {
            case VideoKodlayici.X264: hedef.X264 = secim.X264; break;
            case VideoKodlayici.Nvenc: hedef.Nvenc = secim.Nvenc; break;
            case VideoKodlayici.X265: hedef.X265 = secim.X265; break;
            case VideoKodlayici.HevcNvenc: hedef.HevcNvenc = secim.HevcNvenc; break;
        }
    }

    private void Temizle()
    {
        try { if (Directory.Exists(_klasor)) Directory.Delete(_klasor, true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private async void OnHazirla(object sender, RoutedEventArgs e) => await KarsilastirAsync();

    internal static bool ZamaniOku(string metin, double sure, out double baslangic)
    {
        baslangic = 0;
        var parcalar = metin.Trim().Split(':');
        var kultur = CultureInfo.InvariantCulture;
        if (parcalar.Length > 3 || !double.TryParse(parcalar[^1].Replace(',', '.'), NumberStyles.AllowDecimalPoint, kultur, out var saniye) ||
            !double.IsFinite(saniye) || saniye < 0 || (parcalar.Length > 1 && saniye >= 60)) return false;
        double toplam = 0;
        for (int i = 0; i < parcalar.Length - 1; i++)
        {
            if (!int.TryParse(parcalar[i], NumberStyles.None, kultur, out int parca) || (i > 0 && parca >= 60)) return false;
            toplam = toplam * 60 + parca;
        }
        baslangic = toplam * 60 + saniye;
        return baslangic < sure;
    }

    internal async Task KarsilastirAsync()
    {
        if (_iptal != null) { _iptal.Cancel(); return; }
        _iptal = new();
        var ct = _iptal.Token;
        Oynatici.Close();
        _asilCiktilar = null;
        KareIncele.IsEnabled = Oynat.IsEnabled = SecA.IsEnabled = SecB.IsEnabled = false;
        Basla.IsEnabled = Sol.IsEnabled = Sag.IsEnabled = SolAyar.IsEnabled = SagAyar.IsEnabled = false;
        Hazirla.Content = "İptal";
        try
        {
            var medya = await _dosya.GuncelMedyayiOku(ct);
            var sure = medya.VideoSuresi > 0 ? medya.VideoSuresi : medya.DurationSeconds;
            Sure.Text = $"Video {sure:0.##} sn";
            if (!ZamaniOku(Basla.Text, sure, out var bas))
            { Bilgi.Text = "Videonun süresi içinde bir başlangıç yaz. Örnek: 42, 02:15 veya 01:12:35."; return; }
            Temizle();
            Directory.CreateDirectory(_klasor);
            Bilgi.Text = "Seçtiğin sahne hazırlanıyor…";
            var ornek = Path.Combine(_klasor, "sahne.mkv");
            var uzunluk = Math.Min(10, sure - bas);
            await FfmpegRunner.RunAsync(["-hide_banner", "-nostdin", "-y", "-ss", bas.ToString("0.######", CultureInfo.InvariantCulture),
                "-i", _dosya.Path, "-t", uzunluk.ToString("0.######", CultureInfo.InvariantCulture), "-map", "0:v:0", "-an",
                "-fps_mode", "passthrough", "-c:v", "ffv1", ornek], uzunluk, null, ct);
            async Task<(string Yol, string Ozet)> Kodla(string ad, ProfilAyarlari taraf)
            {
                var k = taraf.Kopya();
                k.Ses.Kaynak = SesKaynagi.Sessiz;
                var zaman = Stopwatch.StartNew();
                var p = new Progress<double>(v => Bilgi.Text = $"{ad} · {k.Video.KodlayiciOzeti} · %{v * 100:0}");
                var cikti = await Exporter.ExportAsync(ornek, Path.Combine(_klasor, ad), _profil, k, p, null, ct);
                return (cikti, $"{ad} · {new FileInfo(cikti).Length / 1e6:0.00} MB · {zaman.Elapsed.TotalSeconds:0.0} sn");
            }
            var sol = await Kodla("A", _solAyar);
            var sag = await Kodla("B", _sagAyar);
            _asilCiktilar = (sol.Yol, sag.Yol);
            KareIncele.IsEnabled = true;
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
            Basla.IsEnabled = Sol.IsEnabled = Sag.IsEnabled = SolAyar.IsEnabled = SagAyar.IsEnabled = true;
            Hazirla.Content = "Karşılaştır";
            if (_kapanacak) Close();
        }
    }
    private void OnKareIncele(object sender, RoutedEventArgs e)
    {
        if (_asilCiktilar is not { } c || _iptal != null) return;
        Oynatici.Pause();
        new KarePenceresi(c.A, c.B, _klasor, Oynatici.Position) { Owner = this }.ShowDialog();
    }

    private void Bitti(object sender, RoutedEventArgs e) => Oynatici.Pause();
    private void MedyaHatasi(object sender, ExceptionRoutedEventArgs e) => Bilgi.Text += " · Windows oynatıcısı önizlemeyi açamadı.";
    private void OnOynat(object sender, RoutedEventArgs e) { Oynatici.Position = TimeSpan.Zero; Oynatici.Play(); }
    private void OnSecA(object sender, RoutedEventArgs e) { Secilen = _solAyar.Video; DialogResult = true; }
    private void OnSecB(object sender, RoutedEventArgs e) { Secilen = _sagAyar.Video; DialogResult = true; }
    private void OnKapat(object sender, RoutedEventArgs e) => Close();
}
