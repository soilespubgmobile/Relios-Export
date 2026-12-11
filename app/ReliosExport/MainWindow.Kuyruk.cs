using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ReliosExport.Core;
using ReliosExport.Core.Ayarlar;

namespace ReliosExport;

public partial class MainWindow
{
    private readonly string? _kuyrukYolu;
    private KuyrukKaydi? _bekleyenKuyruk;
    private ProfilAyarlari? _islenenKuyrukAyari;
    private bool _kuyrukKarariBekliyor;
    private bool _kuyrukYukleniyor;

    private void OnKuyrukMenusu(object sender, RoutedEventArgs e)
    {
        KuyrukMenuIcerigi.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        KuyrukMenusu.HorizontalOffset = KuyrukMenuDugmesi.ActualWidth - KuyrukMenuIcerigi.DesiredSize.Width;
        KuyrukMenusu.IsOpen = !KuyrukMenusu.IsOpen;
    }

    private void OnKuyrukMenusuAcildi(object sender, EventArgs e) => KuyrukHatirlaSecenegi.Focus();

    private void OnKuyrukTus(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        KuyrukMenusu.IsOpen = false;
        KuyrukMenuDugmesi.Focus();
        e.Handled = true;
    }

    private void OnKuyrukHatirla(object sender, RoutedEventArgs e)
    {
        KuyrukMenusu.IsOpen = false;
        KuyrukMenuDugmesi.Focus();
        _settings.ListeHafizasiKapali = KuyrukHatirlaSecenegi.IsChecked != true;
        bool tercihYazildi = AyarlariDiskeYaz();
        if (_settings.ListeHafizasiKapali) KaydiSil();
        else KuyruguKaydet();
        if (!tercihYazildi) StatusText.Text = "Tercih bu oturumda uygulandı. Ayarlar klasörüne yazılamadı.";
    }

    private void KuyrukKaydiniOku()
    {
        KuyrukHatirlaSecenegi.IsChecked = !_settings.ListeHafizasiKapali;
        if (_kuyrukYolu == null) return;
        if (_settings.ListeHafizasiKapali) { KaydiSil(); return; }
        try
        {
            _bekleyenKuyruk = KuyrukKaydi.Oku(_kuyrukYolu);
            if (_bekleyenKuyruk == null) return;
            KuyrukMesaji.Text = $"{_bekleyenKuyruk.Dosyalar.Count} video yarım kaldı";
            // Geri yükle / sil kararı verilene kadar yeni liste kaydedilmez (kaydedilen liste ezilmesin).
            _kuyrukKarariBekliyor = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or ArgumentException or NotSupportedException)
        {
            // Okunamayan liste geri yüklenemez: kopyası saklanır (yarim-liste.okunamayan.json), yeni liste kaydı beklemez,
            // bildirim yalnızca bilgi verir (0.23.8'e kadar bildirim kapanana kadar liste kaydedilmiyordu).
            _bekleyenKuyruk = null;
            var saklandi = KuyrukKaydi.OkunamayaniSakla(_kuyrukYolu);
            KuyrukMesaji.Text = saklandi ? "Kaydedilmiş liste okunamadı (kopyası saklandı)." : "Kaydedilmiş liste okunamadı.";
            KuyrukMesaji.ToolTip = ex.Message;
            KuyrukGeriYukle.Visibility = Visibility.Collapsed;
        }
        KuyrukBildirimi.Visibility = Visibility.Visible;
    }

    private void KuyruguKaydet()
    {
        if (!_ready || _kuyrukYolu == null || _settings.ListeHafizasiKapali || _kuyrukKarariBekliyor || _kuyrukYukleniyor) return;
        try
        {
            var kalan = _files.Where(f => f.State != ItemState.Done).Select(f => new KuyrukDosyasi(f.Path, f.ElleSes)).ToList();
            if (kalan.Count == 0) KuyrukKaydi.Sil(_kuyrukYolu);
            else
            {
                var p = SelectedProfile;
                new KuyrukKaydi(1, p.Kimlik, p.DisplayName, p.Id, _islenenKuyrukAyari ?? _ayarlar, _outputFolder, kalan).Yaz(_kuyrukYolu);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { StatusText.Text = "Yarım kalan liste kaydedilemedi. " + ex.Message; }
    }

    private void OnKaydiSil(object sender, RoutedEventArgs e) => KaydiSil();

    private void KaydiSil()
    {
        // Kullanıcının kararı her durumda uygulanır: liste silinemese de bekleyen karar kalkar (sonraki kayıt onun yerine
        // yazar; 0.23.8'e kadar silinemeyen liste yeni listenin kaydını süresiz durduruyordu).
        _bekleyenKuyruk = null;
        _kuyrukKarariBekliyor = false;
        KuyrukBildirimi.Visibility = Visibility.Collapsed;
        try
        {
            if (_kuyrukYolu != null) KuyrukKaydi.Sil(_kuyrukYolu);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { StatusText.Text = "Kaydedilmiş liste silinemedi. " + ex.Message; }
    }

    private void OnKuyruguYukle(object sender, RoutedEventArgs e) => KuyruguYukle();

    private bool KuyruguYukle()
    {
        if (_bekleyenKuyruk is not { } k || IsBusy) return false;
        _kuyrukYukleniyor = true;
        try
        {
            KuyruguUygula(k);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException
                                       or KeyNotFoundException or JsonException or NotSupportedException)
        {
            // Liste yüklenemedi (ör. profil eklenemedi): program açık kalır, bildirim nedeni gösterir. Yüklenebilen videolar
            // listede kalır; liste yeniden yüklenmez (iki kez eklenmesin), kaydı "Sil" ile kaldırılır.
            KuyrukMesaji.Text = "Yarım kalan liste yüklenemedi.";
            KuyrukMesaji.ToolTip = ex.Message;
            KuyrukGeriYukle.Visibility = Visibility.Collapsed;
            _bekleyenKuyruk = null;
            OnListChanged();
            return false;
        }
        finally { _kuyrukYukleniyor = false; }
        OnListChanged();
        KaydetHemen();
        return true;
    }

    private void KuyruguUygula(KuyrukKaydi k)
    {
        var profiller = _settings.TumProfiller().ToList();
        bool silinmis = _settings.SilinenKuyrukProfili == k.ProfilKimligi;
        var p = silinmis ? Profiles.Get(k.Temel) : profiller.FirstOrDefault(t => t.Kimlik == k.ProfilKimligi);
        RadioButton sekme;
        if (p == null)
        {
            // Ad ve dosya eki başka bir profilinkiyle çakışmasın (AppSettings.BosProfilAdi).
            p = _settings.ProfilEkle(_settings.BosProfilAdi(k.ProfilAdi), Profiles.Get(k.Temel));
            sekme = SekmeEkle(p);
        }
        else if (p.OzelId != null)
            sekme = ProfilSekmeleri.Children.OfType<RadioButton>().First(t => t.Tag is ExportProfile profil && profil.Kimlik == p.Kimlik);
        else
            sekme = HazirSekme(p.Id);
        sekme.IsChecked = true;
        if (!silinmis)
        {
            // 0.24.0: eski sürümün kaydı (ör. 0.23.9'un x264 TikTok'u, ayar sürümü 14) liste bitene kadar olduğu gibi
            // kullanılır; hazır profil liste bitip program yeniden açılınca yeni sürümün ayar geçişinden geçer
            // (AppSettings.KuyrukGecisleriniTamamla). Kişisel profilin ayarı kullanıcınındır: işaretlenmez.
            if (p.OzelId == null) _settings.KuyrukGecisiniKaydet(p.Id, k.Ayarlar.Surum);
            _settings.OnAyariYukle(p, k.Ayarlar);
        }
        AyarlariBagla();
        _islenenKuyrukAyari = null;
        _settings.OutputFolder = _outputFolder = k.CiktiKlasoru;
        OutputFolderBox.Text = _outputFolder;
        var yollar = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in k.Dosyalar)
        {
            if (!yollar.Add(d.Yol)) continue;
            var item = new FileItem(d.Yol) { ElleSes = d.ElleSes };
            item.SesAdaylariniOku();
            _files.Add(item);
            if (File.Exists(d.Yol) && (!HariciKullanilir(item) || d.ElleSes == null || File.Exists(d.ElleSes)))
            {
                BekliyorYaz(item);
                _ = InceleAsync(item);
            }
            else
            {
                item.SesSorunu = File.Exists(d.Yol);
                item.KaynakSorunu = true;
                item.State = ItemState.Failed;
                item.Status = File.Exists(d.Yol) ? "Seçilen ses dosyası bulunamadı" : "Kaynak video bulunamadı";
                item.Detail = File.Exists(d.Yol) ? d.ElleSes : d.Yol;
            }
        }
        _bekleyenKuyruk = null;
        _kuyrukKarariBekliyor = false;
        KuyrukBildirimi.Visibility = Visibility.Collapsed;
    }
}
