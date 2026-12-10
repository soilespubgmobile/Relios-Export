using System.IO;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ReliosExport.Core;
using ReliosExport.Core.Ayarlar;

namespace ReliosExport.Arayuz;

internal static class KuyrukTaramasi
{
    internal static async Task Calistir(Window sahip, string kaynak, string klasor)
    {
        string alan = Directory.CreateDirectory(Path.Combine(klasor, "kuyruk-" + Guid.NewGuid().ToString("N"))).FullName;
        string yol = Path.Combine(alan, "yarim-liste.json");
        string hedef = Path.Combine(alan, "çıktı");
        string ses = Path.Combine(klasor, "elle seçilen.wav");
        string[] videolar = Enumerable.Range(1, 5).Select(n => Path.Combine(alan, $"Sahne {n}.mkv")).ToArray();
        foreach (var ad in videolar) File.Copy(kaynak, ad);
        MainWindow Ac()
        {
            var w = new MainWindow(yol) { Owner = sahip };
            w.Show();
            EkranGoruntusu.Bekle(w.Dispatcher);
            return w;
        }
        static void Dene(bool tamam, string ad)
        {
            if (!tamam) throw new InvalidOperationException("Kuyruk testi: " + ad);
        }
        static void Bas(ButtonBase b) => MainWindow.KontrolTikla(b);
        var ilk = Ac();
        try
        {
            Dene(ilk.KuyrukHatirlaSecenegi.IsChecked == true, "varsayılan açık olmalı");
            ilk.RbYouTube.IsChecked = true;
            ilk.KontrolCiktiKlasoru(hedef);
            ilk.KontrolAyarlari.Video.Kodlayici = VideoKodlayici.X264;
            ilk.KontrolAyarlari.Video.X264.OnAyar = "veryfast";
            ilk.KontrolEkle(videolar);
            Dene(KuyrukKaydi.Oku(yol)?.Dosyalar.Count == 5, "kapatma beklenmeden disk kaydı");
            ilk.KontrolSatirlar[0].ElleSes = ses;
        }
        finally { ilk.Close(); }
        var kayit = KuyrukKaydi.Oku(yol)!;
        Dene(kayit.Dosyalar.Count == 5 && kayit.Dosyalar[0].ElleSes == ses, "beş video ve harici ses kaydı");
        var ikinci = Ac();
        try
        {
            Dene(ikinci.KuyrukBildirimi.IsVisible && ikinci.KontrolSatirlar.Count == 0 && !ikinci.KontrolMesgul, "geri yüklemeden başlatılmamalı");
            EkranGoruntusu.Pencere(ikinci, Path.Combine(klasor, "kuyruk-bildirimi.png"));
            Bas(ikinci.KuyrukGeriYukle);
            Dene(ikinci.KontrolSatirlar.Count == 5 && ikinci.KontrolSatirlar.All(d => d.State == ItemState.Waiting) &&
                ikinci.KontrolSatirlar[0].ElleSes == ses && ikinci.OutputFolderBox.Text == hedef &&
                ikinci.RbYouTube.IsChecked == true && ikinci.KontrolAyarlari.Video.X264.OnAyar == "veryfast", "geri yüklenen kaynak, ses ve profil");
            Bas(ikinci.KuyrukMenuDugmesi);
            EkranGoruntusu.Bekle(ikinci.Dispatcher);
            Dene(ikinci.KuyrukMenusu.IsOpen && ikinci.KuyrukMenuIcerigi.IsVisible, "liste seçenekleri görünür");
            MenuluGoruntu(ikinci, ikinci.KuyrukMenuIcerigi, Path.Combine(klasor, "kuyruk-menusu.png"));
            ikinci.KuyrukMenusu.IsOpen = false;
            ikinci.KontrolSatirlar[0].State = ItemState.Done;
        }
        finally { ikinci.Close(); }
        Dene(KuyrukKaydi.Oku(yol)!.Dosyalar.Count == 4, "tamamlanan satır kayıttan çıkar");
        var uc = Ac();
        try
        {
            Bas(uc.KuyrukGeriYukle);
            Bas(uc.KuyrukMenuDugmesi);
            uc.KuyrukHatirlaSecenegi.IsChecked = false;
            uc.KuyrukHatirlaSecenegi.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Dene(!File.Exists(yol) && uc.KontrolSatirlar.Count == 4 && videolar.All(File.Exists), "kapatma yalnız kaydı silmeli");
        }
        finally { uc.Close(); }
        var dort = Ac();
        try
        {
            Dene(dort.KuyrukHatirlaSecenegi.IsChecked == false && !dort.KuyrukBildirimi.IsVisible, "kapalı tercih saklanmalı");
            dort.KuyrukHatirlaSecenegi.IsChecked = true;
            dort.KuyrukHatirlaSecenegi.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            dort.KontrolCiktiKlasoru(hedef);
            dort.KontrolEkle(videolar[0]);
            Bas(dort.BtnStart);
            using var son = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            while (dort.KontrolMesgul) await Task.Delay(40, son.Token);
            Dene(dort.KontrolSatirlar.Single().State == ItemState.Done && !File.Exists(yol), "son dışa aktarma sonrası kayıt temizlenmeli");
            var oncekiCikti = dort.KontrolSatirlar[0].OutputPath;
            dort.RbInstagram.IsChecked = true;
            dort.RbYouTube.IsChecked = true;
            Dene(dort.KontrolSatirlar[0].State == ItemState.Done && dort.KontrolSatirlar[0].OutputPath == oncekiCikti, "profilin hazır çıktısı");
            var eski = dort.KontrolAyarlari.Video.X264.Crf;
            dort.KontrolAyarlari.Video.X264.Crf = eski == 21 ? 22 : 21;
            Dene(dort.KontrolSatirlar[0].AyarFarkli, "değişen ayarlar");
            dort.KontrolAyarlari.Video.X264.Crf = eski;
            Dene(dort.KontrolSatirlar[0].State == ItemState.Done, "aynı ayarlar yeniden hazır");
            dort.KontrolEkle(videolar[1]);
            dort.KontrolSatirlar[1].ElleSes = ses;
            Bas(dort.BtnClear);
            Dene(dort.KontrolSatirlar.Count == 0 && !File.Exists(yol), "Temizle");
            dort.KontrolEkle(videolar[2]);
            Bas(dort.BtnGeriAl);
            Dene(dort.KontrolSatirlar.Select(f => f.Path).SequenceEqual(videolar.Take(3)) &&
                dort.KontrolSatirlar[0].State == ItemState.Done && dort.KontrolSatirlar[1].ElleSes == ses &&
                KuyrukKaydi.Oku(yol)?.Dosyalar.Count == 2, "geri al, sonradan eklenen video ve seçilen ses");
            string bozukYol = Path.Combine(alan, "okunamayan.mp4");
            File.WriteAllText(bozukYol, "geçersiz");
            dort.KontrolEkle(bozukYol);
            var satir = dort.KontrolSatirlar[^1];
            while (satir.State != ItemState.Failed) await Task.Delay(20, son.Token);
            Dene(satir.Status == "Kaynak okunamadı", "erken kaynak kontrolü");
            File.Copy(kaynak, bozukYol, true);
            await dort.KaynagiDene(satir);
            Dene(satir.State == ItemState.Waiting && satir.Medya != null, "aynı kaynağı tekrar oku");
            var oncekiSes = dort.KontrolAyarlari.Ses.Kaynak;
            satir.ElleSes = Path.Combine(alan, "bulunmayan.wav");
            dort.KontrolAyarlari.Ses.Kaynak = SesKaynagi.VideonunSesi;
            await dort.KaynagiDene(satir);
            Dene(satir.State == ItemState.Failed && satir.SesSorunu, "elle seçilen eksik ses");
            dort.KontrolAyarlari.Ses.Kaynak = SesKaynagi.Sessiz;
            Dene(satir.State == ItemState.Waiting && !satir.KaynakSorunu, "sessiz çıktıda eksik ses gerekmiyor");
            dort.KontrolAyarlari.Ses.Kaynak = oncekiSes;
            satir.ElleSes = ses;
            await dort.KaynagiDegistir(satir, videolar[3]);
            Dene(dort.KontrolSatirlar[^1].Path == videolar[3] && dort.KontrolSatirlar[^1].ElleSes == ses, "kaynağı değiştir");
            Bas(dort.BtnClear);
        }
        finally { dort.Close(); }
        kayit.Yaz(yol);
        var bes = Ac();
        try
        {
            Bas(bes.KuyrukSil);
            Dene(!File.Exists(yol) && !bes.KuyrukBildirimi.IsVisible && videolar.All(File.Exists) && File.Exists(ses), "kaydı sil, dosyaları koru");
        }
        finally { bes.Close(); }
        File.WriteAllText(yol, "{");
        var bozuk = Ac();
        try
        {
            Dene(bozuk.KuyrukBildirimi.IsVisible && !bozuk.KuyrukGeriYukle.IsVisible, "bozuk kayıtla arayüz açılır");
            Bas(bozuk.KuyrukSil);
            Dene(!File.Exists(yol) && videolar.All(File.Exists), "bozuk kaydı güvenli temizle");
        }
        finally { bozuk.Close(); }
    }

    // Popup ayrı bir Windows yüzeyi olduğundan iki gerçek WPF yüzeyini ekran konumlarıyla birlikte yakala.
    internal static void MenuluGoruntu(MainWindow w, FrameworkElement menu, string yol)
    {
        var kok = (FrameworkElement)VisualTreeHelper.GetChild(w, 0);
        Point kose = kok.PointFromScreen(menu.PointToScreen(new Point()));
        var cizim = new DrawingVisual();
        using (var dc = cizim.RenderOpen())
        {
            var alan = new Rect(0, 0, kok.ActualWidth, kok.ActualHeight);
            dc.DrawRectangle(w.Background, null, alan);
            dc.DrawRectangle(new VisualBrush(kok), null, alan);
            dc.DrawRoundedRectangle(new VisualBrush(menu), null, new Rect(kose, menu.RenderSize), 8, 8);
        }
        var goruntu = new RenderTargetBitmap((int)Math.Ceiling(kok.ActualWidth), (int)Math.Ceiling(kok.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        goruntu.Render(cizim);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(goruntu));
        using var f = File.Create(yol);
        png.Save(f);
    }
}
