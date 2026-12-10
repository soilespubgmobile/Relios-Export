using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ReliosExport.Core;

namespace ReliosExport;

public partial class KarePenceresi : Window
{
    private readonly string _sol, _sag, _klasor;
    private readonly double _baslangic;
    private readonly CancellationTokenSource _iptal = new();
    private double[] _zamanA = [], _zamanB = [];
    private int _kare;
    private bool _mesgul, _kapat;

    public KarePenceresi(string sol, string sag, string klasor, TimeSpan konum)
    {
        InitializeComponent();
        (_sol, _sag, _klasor, _baslangic) = (sol, sag, klasor, konum.TotalSeconds);
    }

    protected override void OnSourceInitialized(EventArgs e) { base.OnSourceInitialized(e); WindowTheme.Apply(this); }
    protected override void OnClosed(EventArgs e) { _iptal.Dispose(); base.OnClosed(e); }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (!_mesgul) return;
        e.Cancel = true;
        _kapat = true;
        _iptal.Cancel();
    }

    private static async Task<double[]> KareZamanlari(string yol, CancellationToken ct)
    {
        var json = await MediaProbe.RunProbeAsync(Tools.Ffprobe, ["-v","error","-select_streams","v:0","-show_frames",
            "-show_entries","frame=best_effort_timestamp_time","-of","json",yol], ct);
        using var doc = JsonDocument.Parse(json);
        var zamanlar = new List<double>();
        foreach (var frame in doc.RootElement.GetProperty("frames").EnumerateArray())
        {
            if (!frame.TryGetProperty("best_effort_timestamp_time", out var t) ||
                !double.TryParse(t.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ||
                !double.IsFinite(n) || (zamanlar.Count > 0 && n < zamanlar[^1]))
                throw new InvalidDataException("Karelerin sunum zamanları okunamadı.");
            zamanlar.Add(n);
        }
        if (zamanlar.Count == 0) throw new InvalidDataException("Karşılaştırma çıktısında kare bulunamadı.");
        return zamanlar.Select(t => t - zamanlar[0]).ToArray();
    }

    private static int GosterilenKare(double[] zaman, double saniye)
    {
        int i = Array.BinarySearch(zaman, saniye);
        return i < 0 ? Math.Max(0, ~i - 1) : i;
    }

    private async Task<BitmapSource> Oku(string yol, string ad, int kare)
    {
        var png = Path.Combine(_klasor, "incele-" + ad + ".png");
        await FfmpegRunner.RunAsync(["-hide_banner","-nostdin","-loglevel","error","-y","-i",yol,"-map","0:v:0","-an",
            "-vf",$"select=eq(n\\,{kare})","-frames:v","1","-fps_mode","passthrough","-pix_fmt","rgb48be","-c:v","png","-threads:v","1",
            "-f","image2","-update","1",png], 0, null, _iptal.Token);
        using var f = File.OpenRead(png);
        var bitmap = BitmapDecoder.Create(f, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
        bitmap.Freeze();
        return bitmap;
    }

    private async Task Goster(int istenen, bool ilk = false)
    {
        if (_mesgul) return;
        _mesgul = true;
        Onceki.IsEnabled = Sonraki.IsEnabled = false;
        try
        {
            if (ilk)
            {
                var zaman = await Task.WhenAll(KareZamanlari(_sol, _iptal.Token), KareZamanlari(_sag, _iptal.Token));
                (_zamanA, _zamanB) = (zaman[0], zaman[1]);
                istenen = GosterilenKare(_zamanA, _baslangic);
            }
            int b = GosterilenKare(_zamanB, _zamanA[istenen]);
            var kareler = await Task.WhenAll(Oku(_sol, "A", istenen), Oku(_sag, "B", b));
            _kare = istenen;
            ResimA.Source = kareler[0];
            ResimB.Source = kareler[1];
            BoyutlariYaz();
            AdA.Text = $"A · {kareler[0].PixelWidth} × {kareler[0].PixelHeight}";
            AdB.Text = $"B · {kareler[1].PixelWidth} × {kareler[1].PixelHeight}";
            Bilgi.Text = $"Kare {_kare+1} / {_zamanA.Length} · {_zamanA[_kare]:0.000} sn · %100";
        }
        catch (OperationCanceledException) when (_kapat) { }
        catch (Exception ex) { Bilgi.Text = "Kare okunamadı. " + ex.Message; }
        finally
        {
            _mesgul = false;
            Onceki.IsEnabled = _kare > 0;
            Sonraki.IsEnabled = _kare + 1 < _zamanA.Length;
            if (_kapat) Close();
        }
    }

    private void BoyutlariYaz()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        foreach (var resim in new[] { ResimA, ResimB })
            if (resim?.Source is BitmapSource b)
            {
                resim.Width = b.PixelWidth / dpi.DpiScaleX;
                resim.Height = b.PixelHeight / dpi.DpiScaleY;
            }
    }

    private void OnDpiChanged(object sender, DpiChangedEventArgs e) => BoyutlariYaz();
    private async void OnLoaded(object sender, RoutedEventArgs e) => await Goster(0, ilk: true);
    private async void OnOnceki(object sender, RoutedEventArgs e) => await Goster(_kare - 1);
    private async void OnSonraki(object sender, RoutedEventArgs e) => await Goster(_kare + 1);
    private void OnKaydir(object sender, ScrollChangedEventArgs e)
    {
        if (sender is not ScrollViewer kaynak || (e.HorizontalChange == 0 && e.VerticalChange == 0)) return;
        var hedef = kaynak == AlanA ? AlanB : AlanA;
        if (hedef == null) return;
        if (hedef.HorizontalOffset != kaynak.HorizontalOffset) hedef.ScrollToHorizontalOffset(kaynak.HorizontalOffset);
        if (hedef.VerticalOffset != kaynak.VerticalOffset) hedef.ScrollToVerticalOffset(kaynak.VerticalOffset);
    }
}
