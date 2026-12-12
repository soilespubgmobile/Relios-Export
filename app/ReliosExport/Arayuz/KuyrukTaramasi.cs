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
        void EskiListeGecisiniDene()
        {
            // 0.24.0: 0.23.9'un yarım listesi (TikTok x264, ayar sürümü 14) kendi ayarıyla geri yüklenir; liste beklerken TikTok
            // o ayarda kalır; liste bitip (burada: silinip) program yeniden açılınca değiştirilmemiş TikTok profili yeni fabrika
            // ayarına (x265, 48 kHz, iki yön) geçer, işaret silinir (AppSettings.KuyrukGecisleri).
            string eskiYol = Path.Combine(alan, "eski-yarim-liste.json");
            var eski = Varsayilanlar.TikTok0230();
            eski.Surum = 14;
            new KuyrukKaydi(1, Profiles.TikTok.Kimlik, Profiles.TikTok.DisplayName, ExportProfileId.TikTok, eski, hedef,
                [new(videolar[0], null)]).Yaz(eskiYol);
            MainWindow AcEski()
            {
                var w = new MainWindow(eskiYol) { Owner = sahip };
                w.Show();
                EkranGoruntusu.Bekle(w.Dispatcher);
                return w;
            }
            var e1 = AcEski();
            try
            {
                Dene(e1.KuyrukBildirimi.IsVisible, "eski liste: bildirim görünür");
                Bas(e1.KuyrukGeriYukle);
                Dene(e1.RbTikTok.IsChecked == true && e1.KontrolAyarlari.Video.Kodlayici == VideoKodlayici.X264
                     && e1.KontrolAyarlari.Ses.OrnekHizi == 44100 && e1.KontrolSatirlar.Count == 1,
                    "eski liste kendi ayarıyla geri yüklenir (TikTok x264, 44,1 kHz)");
                Dene(AppSettings.Load().KuyrukGecisleri.GetValueOrDefault(ExportProfileId.TikTok) == 14, "eski liste: işaret kaydedildi (sürüm 14)");
            }
            finally { e1.Close(); }
            var e2 = AcEski();
            try
            {
                Dene(e2.KuyrukBildirimi.IsVisible && AppSettings.Load().KuyrukGecisleri.Count == 0,
                    "bekleyen liste profilin geçişini engellemez");
                e2.RbTikTok.IsChecked = true;
                Dene(e2.KontrolAyarlari.Video.Kodlayici == VideoKodlayici.X265, "hazır profil yeni ayarında");
                Dene(KuyrukKaydi.Oku(eskiYol)?.Ayarlar.Surum == 14, "iş ayarı ayrı, sürümü korunur");
                Bas(e2.KuyrukSil);
                Dene(!File.Exists(eskiYol), "eski liste silindi");
            }
            finally { e2.Close(); }
            var e3 = AcEski();
            try
            {
                e3.RbTikTok.IsChecked = true;
                Dene(!e3.KuyrukBildirimi.IsVisible && AppSettings.Load().KuyrukGecisleri.Count == 0,
                    "liste bitince açılışta işaret silinir");
                Dene(AyarDosyasi.Yaz(e3.KontrolAyarlari) == AyarDosyasi.Yaz(Varsayilanlar.TikTok()),
                    "liste bitince değiştirilmemiş TikTok profili yeni fabrika ayarına geçer (x265, 48 kHz, iki yön)");
            }
            finally { e3.Close(); }
        }
        foreach (var (metin, saniye) in new[] { ("42", 42d), ("02:15", 135d), ("01:12:35", 4355d),
            ("01:12:35,500", 4355.5), ("72:35.25", 4355.25), ("0", 0d) })
            Dene(SahnePenceresi.ZamaniOku(metin, 5000, out var deger) && deger == saniye, "sahne " + metin);
        foreach (var gecersiz in new[] { "1:60", "1:60:00", "-1", "NaN", "1::3", "0:10", "00:09,9.8" })
            Dene(!SahnePenceresi.ZamaniOku(gecersiz, 10, out _), "geçersiz sahne " + gecersiz);
        void YedegiDene()
        {
            var ayarlar = AppSettings.Load();
            var p = ayarlar.ProfilEkle("Yedek denemesi", Profiles.YouTube);
            var video = ayarlar.ProfilAyari(p).Video;
            video.Kodlayici = VideoKodlayici.HevcNvenc;
            video.HedefMb = 30;
            ayarlar.KendiVarsayilaniKaydet(p, ayarlar.ProfilAyari(p), DateTimeOffset.Now);
            video.Kodlayici = VideoKodlayici.X265;
            video.HedefMb = 50;
            string dosya = Path.Combine(alan, "oyun.reliosprofil");
            ayarlar.ProfilYedeginiAl(p).Yaz(dosya);
            var al = new ProfilEklePenceresi(ayarlar, Profiles.YouTube);
            al.YedekSec(dosya);
            al.YedekSec(null);
            Dene(al.Kaydet.IsEnabled && al.Ad.Text == p.DisplayName, "dosya seçimini iptal etmek geçerli yedeği korur");
            var bozukProfil = Path.Combine(alan, "bozuk.reliosprofil");
            File.WriteAllText(bozukProfil, "{");
            al.YedekSec(bozukProfil);
            Dene(!al.Kaydet.IsEnabled && al.Ad.Text.Length == 0 && al.AdNotu.Text.Length == 0 &&
                al.Hata.Text.Length > 0 && al.Sonuc == null, "bozuk dosyadan sonra önceki yedek eklenemez");
            al.YedekSec(dosya);
            Dene(al.Kaydet.IsEnabled && al.Ad.Text == p.DisplayName, "geçerli yedek tekrar seçilebilir");
            al.Close();
            var yedek = ProfilYedegi.Oku(dosya);
            try { ayarlar.YedektenEkle(yedek, p.DisplayName); throw new InvalidOperationException("Aynı ad kabul edildi."); }
            catch (ArgumentException) { }
            var yeni = ayarlar.YedektenEkle(yedek, "Yedekten oyun");
            var tekrar = AppSettings.Load();
            Dene(p.Kimlik != yeni.Kimlik && tekrar.ProfilAyari(yeni).Video.HedefMb == 50 &&
                AyarDosyasi.Yaz(tekrar.ProfilAyari(yeni)) == AyarDosyasi.Yaz(ayarlar.ProfilAyari(p)) &&
                AyarDosyasi.Yaz(tekrar.Fabrika(yeni)) == AyarDosyasi.Yaz(ayarlar.Fabrika(p)) &&
                tekrar.KendiVarsayilani(yeni)?.Ayarlar.Video.Kodlayici == VideoKodlayici.HevcNvenc,
                "güncel ayar, fabrika ve kişisel varsayılan ayrı geri yüklenir");
            var json = File.ReadAllText(dosya);
            foreach (var bozuk in new[] { "{}", json.Replace("\"Surum\": 1,", "\"Surum\": 2,"),
                json.Replace("\"Fabrika\": {", "\"Fabrika\": null, \"bozuk\": {") })
            {
                File.WriteAllText(dosya, bozuk);
                try { ProfilYedegi.Oku(dosya); throw new InvalidOperationException("Bozuk profil kabul edildi."); }
                catch (InvalidDataException) { }
            }
            Dene(ayarlar.ProfiliSilmeyiDene(p, false) && ayarlar.ProfiliSilmeyiDene(yeni, false), "deneme profillerini kaldır");
        }
        YedegiDene();
        EskiListeGecisiniDene();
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
            var ilkSatir = dort.KontrolSatirlar[0];
            var ayarlar = dort.KontrolAyarlari.Video;
            ayarlar.Kodlayici = VideoKodlayici.Kopyala;
            ayarlar.HedefMb = 50;
            Dene(!dort.BtnStart.IsEnabled &&
                dort.HedefUyumsuz.Visibility == Visibility.Visible, "kopya ve hedef başlatılmamalı");
            await dort.VideolariIsle(ilkSatir);
            Dene(ilkSatir.OutputPath == oncekiCikti && ilkSatir.State == ItemState.Done, "tek video da çakışmayı denetler");
            ayarlar.Kodlayici = VideoKodlayici.X264;
            Dene(ayarlar.HedefMb == 50, "kodlayıcı seçimi hedefi korur");
            var oncekiEk = ayarlar.X264.EkParametreler;
            var bekleyen = dort.KontrolSatirlar[1];
            var oncekiDosyalar = Directory.GetFiles(hedef).Order().ToArray();
            foreach (var ek in new[] { "qp", "crf" })
            {
                ayarlar.HedefMb = 2;
                ayarlar.X264.EkParametreler = ek + "=20";
                Dene(!dort.BtnStart.IsEnabled && dort.HedefUyumsuz.Visibility == Visibility.Visible &&
                    dort.HedefUyarisi.Text.Contains("‘" + ek + "’") &&
                    Equals(dort.HedefKodlayiciDugmesi.Content, "Ek parametreleri düzenle…"), ek + " başlatmadan uyarılmalı");
                var durum = bekleyen.State;
                await dort.VideolariIsle(bekleyen);
                Dene(!dort.KontrolMesgul && bekleyen.State == durum && bekleyen.OutputPath == null &&
                    Directory.GetFiles(hedef).Order().SequenceEqual(oncekiDosyalar), ek + " tek satırdan da başlatılmamalı");
                ayarlar.HedefMb = 0;
                Dene(dort.BtnStart.IsEnabled && dort.HedefUyumsuz.Visibility == Visibility.Collapsed &&
                    ayarlar.X264.EkParametreler == ek + "=20", ek + " hedef kaldırılınca kullanılabilir");
            }
            ayarlar.HedefMb = 2;
            ayarlar.X264.EkParametreler = oncekiEk;
            Dene(dort.BtnStart.IsEnabled && dort.HedefUyumsuz.Visibility == Visibility.Collapsed,
                "ek parametre kaldırılınca hedefle başlatılabilir");
            ayarlar.HedefMb = 0;
            var tekrar = dort.VideolariIsle(ilkSatir);
            Bas(dort.BtnStart);
            await tekrar;
            dort.RbInstagram.IsChecked = true;
            dort.RbYouTube.IsChecked = true;
            Dene(ilkSatir.State == ItemState.Canceled && dort.OncekiCikti(ilkSatir) == oncekiCikti &&
                File.Exists(oncekiCikti), "iptal ve önceki çıktı profil yenilemesinde korunur");
            using (File.Open(ilkSatir.Path, FileMode.Open, FileAccess.Read, FileShare.None))
                await dort.VideolariIsle(ilkSatir);
            var hata = ilkSatir.Status;
            dort.RbInstagram.IsChecked = true;
            dort.RbYouTube.IsChecked = true;
            Dene(ilkSatir.State == ItemState.Failed && ilkSatir.Status == hata &&
                dort.OncekiCikti(ilkSatir) == oncekiCikti, "yeniden deneme hatası ve önceki çıktı korunur");
            await dort.VideolariIsle(ilkSatir);
            Dene(ilkSatir.State == ItemState.Done && File.Exists(ilkSatir.OutputPath) && ilkSatir.OutputPath != oncekiCikti &&
                File.Exists(oncekiCikti) && dort.KontrolSatirlar[1].State == ItemState.Waiting &&
                KuyrukKaydi.Oku(yol)?.Dosyalar.Count == 1, "tek video ayrı adla işlenir ve diğer video sırada kalır");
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
        var sonPencere = Ac();
        try { await DosyaAkisiniDene(sonPencere, alan, kaynak, ses); }
        finally { sonPencere.Close(); }
    }

    private static async Task DosyaAkisiniDene(MainWindow w, string alan, string kaynak, string ses)
    {
        static void Dene(bool tamam, string ad)
        {
            if (!tamam) throw new InvalidOperationException("Dosya akışı: " + ad);
        }
        using var sure = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        async Task Bekle(Func<bool> hazir)
        {
            while (!hazir()) await Task.Delay(20, sure.Token);
        }
        w.RbYouTube.IsChecked = true;
        var a = w.KontrolAyarlari;
        a.Video.Kodlayici = VideoKodlayici.X264;
        a.Video.X264.OnAyar = "ultrafast";
        a.Video.X264.Crf = 20;
        a.Video.HedefMb = 0;
        a.Ses.Kaynak = SesKaynagi.AyniAdliDosyaOncelikli;
        var dosyalar = Enumerable.Range(1, 3).Select(n => Path.Combine(
            Directory.CreateDirectory(Path.Combine(alan, "çekim " + n)).FullName, "final.mkv")).ToArray();
        foreach (var dosya in dosyalar) File.Copy(kaynak, dosya);
        string wav = Path.ChangeExtension(dosyalar[0], ".wav"), flac = Path.ChangeExtension(wav, ".flac");
        File.Copy(ses, wav);
        await FfmpegRunner.RunAsync(["-v","error","-i",wav,"-c:a","flac",flac], 0, null, sure.Token);
        w.KontrolEkle([.. dosyalar, flac, wav, dosyalar[1]]);
        var satirlar = w.KontrolSatirlar;
        string[] Menu(FileItem item) => w.DosyaMenusu(item).Items.OfType<System.Windows.Controls.MenuItem>()
            .Select(m => (string)m.Header).ToArray();
        var bekleyenMenu = Menu(satirlar[0]);
        Dene(bekleyenMenu.Any(m => m.StartsWith("A/B")) && !bekleyenMenu.Any(m => m.Contains("ön ayar")),
            "bekleyen videoda A/B görünür, dosyadan ön ayar sunulmaz");
        Dene(satirlar.Select(f => f.ListeAdi).SequenceEqual(["final.mkv","final.mkv (2)","final.mkv (3)"]) &&
            satirlar[0].HariciSes == wav && satirlar[0].Detail?.Contains("final.flac") == true &&
            !w.KontrolDurum.Contains("listede yok"), "aynı adlı videolar, WAV önceliği ve FLAC eşleşmesi");
        var tekSes = Path.Combine(alan, "tek.wav");
        File.Copy(ses, tekSes);
        w.KontrolEkle(flac, tekSes);
        Dene(w.KontrolDurum.Contains("1 ses dosyasının"), "yalnızca eşleşmeyen ses bildirilir");
        w.KontrolCikar(satirlar[1]);
        Dene(satirlar[1].ListeAdi == "final.mkv (2)" && satirlar[1].Path == dosyalar[2], "çıkarma sonrası numara");
        w.KontrolEkle(dosyalar[1]);
        var degisen = satirlar[0];
        await Bekle(() => satirlar.All(f => f.Medya != null));
        await Bekle(() => degisen.HariciAkis?.Sure is > 0.9 and < 1.1);
        await FfmpegRunner.RunAsync(["-y","-v","error","-f","lavfi","-i","sine=sample_rate=48000","-t","3",wav], 0, null, sure.Token);
        w.HariciSesleriYenile();
        Dene(degisen.Detail?.Contains("sessizlik") == false, "eski sessizlik uyarısı hemen kalkar");
        await Bekle(() => degisen.HariciAkis?.Sure is > 2.9 and < 3.1);
        Dene(degisen.Detail?.Contains("Süreler eşleşiyor") == true && degisen.HariciAkis?.OrnekHizi == 48000,
            "aynı yoldaki yeni sesin süre ve örnekleme hızı okunur");
        degisen.ElleSes = wav;
        File.Copy(ses, wav, true);
        w.HariciSesleriYenile();
        await Bekle(() => degisen.Detail?.Contains("2 sn sessizlik") == true);
        degisen.ElleSes = null;
        string guncel = Path.Combine(alan, "yeni.mkv");
        await FfmpegRunner.RunAsync(["-v","error","-f","lavfi","-i","color=s=640x360:r=25","-t","1","-c:v","libx264",guncel], 0, null, sure.Token);
        File.Copy(guncel, degisen.Path, true);
        var medya = await degisen.GuncelMedyayiOku();
        Dene(medya.DisplayWidth == 640 && medya.DisplayHeight == 360, "A/B açılmadan aynı yoldaki yeni video okunur");
        var ab = new SahnePenceresi(degisen, Profiles.YouTube, a.Kopya()) { Owner = w };
        File.Copy(kaynak, degisen.Path, true);
        ab.Basla.Text = "99:00";
        await ab.KarsilastirAsync();
        Dene(degisen.Medya!.DisplayWidth == 320 && ab.Sure.Text.Contains("3 sn"), "açık A/B güncel süreyi okur");
        ab.Close();

        string ilkKlasor = Path.Combine(alan, "ilk çıktı"), yeniKlasor = Path.Combine(alan, "yeni çıktı");
        string kapali = Path.Combine(alan, "klasör yerine dosya");
        File.WriteAllText(kapali, "test");
        w.KontrolCiktiKlasoru(ilkKlasor);
        degisen.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(FileItem.State) && degisen.State == ItemState.Done)
                w.KontrolCiktiKlasoru(kapali);
        };
        var islem = w.VideolariIsle();
        await Bekle(() => w.KlasorUyarisi.IsVisible || islem.IsCompleted);
        Dene(w.KlasorUyarisi.IsVisible && degisen.State == ItemState.Done && satirlar[2].State == ItemState.Waiting &&
            w.BekleyenVideo.Text.EndsWith("(2)"), "ikinci videoda sıra bekler");
        MainWindow.KontrolTikla(w.KlasoruTekrarDene);
        await Task.Delay(200);
        await Bekle(() => w.KlasorUyarisi.IsVisible || islem.IsCompleted);
        Dene(!islem.IsCompleted && satirlar[2].State == ItemState.Waiting, "geçersiz klasöre tekrar deneme");
        w.KayitKlasorunuUygula(yeniKlasor);
        await islem.WaitAsync(sure.Token);
        Dene(satirlar.All(f => f.State == ItemState.Done) && Directory.GetFiles(ilkKlasor).Length == 1 &&
            Directory.GetFiles(yeniKlasor).Length == 2, "tamamlanan video atlanır, kalan iki çıktı yeni klasöre yazılır");
        Dene(degisen.AyarFarkli && !satirlar[1].AyarFarkli && !satirlar[2].AyarFarkli,
            "yalnızca klasör değiştiğinde önceki klasördeki çıktı hemen ayırt edilir");
        var kayitKomutlari = Menu(satirlar[1]).Where(m => m.Contains("ön ayar")).ToArray();
        Dene(kayitKomutlari.SequenceEqual(["Bu çıktının ayarlarını ön ayar olarak kaydet…"]), "çıktıda tek ön ayar komutu");
        a.Video.X264.Crf = 31;
        w.KontrolCiktiKlasoru(kapali);
        islem = w.VideolariIsle(satirlar[1]);
        await Bekle(() => w.KlasorUyarisi.IsVisible || islem.IsCompleted);
        MainWindow.KontrolTikla(w.BtnStart);
        await islem.WaitAsync(sure.Token);
        Dene(satirlar[1].State == ItemState.Canceled && satirlar[2].State == ItemState.Done &&
            !w.KlasorUyarisi.IsVisible && File.Exists(w.OncekiCikti(satirlar[1])), "bekleyen tek işi iptal et");
        var pencere = w.CiktiOnAyarPenceresi(satirlar[1]);
        string ad = "Çıktı " + Guid.NewGuid().ToString("N");
        pencere.ContentRendered += (_, _) =>
        {
            pencere.AdKutusu.Text = ad;
            MainWindow.KontrolTikla(pencere.KaydetDugmesi);
        };
        Dene(pencere.ShowDialog() == true && AppSettings.Load().OnAyarlar.Single(p => p.Ad == ad).Ayarlar.Video.X264.Crf == 20
            && a.Video.X264.Crf == 31, "iptal sonrası son başarılı çıktının başlangıç ayarı diske kaydedilir");
        islem = w.VideolariIsle(satirlar[1]);
        await Bekle(() => w.KlasorUyarisi.IsVisible || islem.IsCompleted);
        File.Delete(kapali);
        Directory.CreateDirectory(kapali);
        a.Video.X264.Crf = 17;
        MainWindow.KontrolTikla(w.KlasoruTekrarDene);
        await islem.WaitAsync(sure.Token);
        Dene(satirlar[1].State == ItemState.Done && Directory.GetFiles(kapali).Length == 1 &&
            AyarDosyasi.Oku(satirlar[1].Sonuclar[Profiles.YouTube.Kimlik].Girdi.Ayarlar)!.Video.X264.Crf == 31
            && Directory.GetFiles(ilkKlasor).Length == 1 && Directory.GetFiles(yeniKlasor).Length == 2,
            "aynı klasör düzeldiğinde yalnızca seçili video devam eder");

        var biten = satirlar[1];
        var cikti = biten.OutputPath!;
        File.SetLastWriteTimeUtc(cikti, File.GetLastWriteTimeUtc(cikti).AddMinutes(-2));
        Dene(Menu(biten).Contains("Son başarılı işlemin ayarlarını ön ayar olarak kaydet…") &&
            biten.Status == "Çıktı dosyası sonradan değişti" && !biten.Status.Contains("MB"),
            "aynı boyutta değişen çıktı ve ön ayarın kaynağı");
        var degismisCikti = w.CiktiOnAyarPenceresi(biten);
        Dene(degismisCikti.Aciklama.Text.Contains("sonradan değişti"), "değişen çıktının ön ayar açıklaması");
        degismisCikti.Close();
        var damga = biten.Sonuclar[Profiles.YouTube.Kimlik].CiktiDamgasi!;
        File.Copy(kaynak, cikti, true);
        File.SetLastWriteTimeUtc(cikti, new DateTime(damga.Zaman, DateTimeKind.Utc));
        Dene(Menu(biten).Any(m => m.StartsWith("Son başarılı")), "zamanı aynı ama boyutu değişen çıktı");
        File.Delete(cikti);
        Dene(!Menu(biten).Any(m => m.Contains("ön ayar")) && biten.State == ItemState.Waiting, "çıktı silinmişse satır yenilenir");

        var ilkDeneme = Path.Combine(alan, "ilk deneme.mkv");
        File.Copy(kaynak, ilkDeneme);
        w.KontrolEkle(ilkDeneme);
        var yeni = satirlar[^1];
        await Bekle(() => yeni.Medya != null);
        using (File.Open(ilkDeneme, FileMode.Open, FileAccess.Read, FileShare.None)) await w.VideolariIsle(yeni);
        string? gunluk = yeni.GunlukYolu;
        string hata = yeni.Status;
        w.RbInstagram.IsChecked = true;
        Dene(yeni.State == ItemState.Waiting && yeni.GunlukYolu == null, "ilk hata başka profile taşınmaz");
        w.RbYouTube.IsChecked = true;
        Dene(yeni.State == ItemState.Failed && yeni.Status == hata && File.Exists(gunluk) && yeni.GunlukYolu == gunluk,
            "ilk denemenin hatası ve günlüğü profil değişince korunur");
        await w.VideolariIsle(yeni);
        w.RbInstagram.IsChecked = true;
        w.RbYouTube.IsChecked = true;
        Dene(yeni.State == ItemState.Done && yeni.GunlukYolu == null, "başarılı tekrar ilk hatayı kaldırır");

        string ayarYolu = Path.Combine(AppPaths.VeriKlasoru, "ayarlar.json");
        var ayarlar = AppSettings.Load();
        var silinecek = ayarlar.OnAyarlar.Single(x => x.Ad == ad);
        var onAyar = new OnAyarPenceresi(ayarlar, Profiles.YouTube, a);
        using (File.Open(ayarYolu, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            string eski = File.ReadAllText(ayarYolu);
            w.KontrolAyarlari.Video.X264.Crf = 22;
            await Bekle(() => w.KayitUyarisi.IsVisible);
            MainWindow.KontrolTikla(w.BtnAyarlariTekrarKaydet);
            onAyar.OnAyariSil(silinecek);
            Dene(w.KayitUyarisi.IsVisible && File.ReadAllText(ayarYolu) == eski &&
                ayarlar.OnAyarlar.Contains(silinecek) && onAyar.Bilgi.Text.Contains("silinemedi"),
                "kilitli ayar dosyası bildirilir ve silinemeyen ön ayar korunur");
        }
        MainWindow.KontrolTikla(w.BtnAyarlariTekrarKaydet);
        Dene(!w.KayitUyarisi.IsVisible && AppSettings.Load().ProfilAyari(Profiles.YouTube).Video.X264.Crf == 22,
            "yeniden dene güncel ayarı diske yazar");
        onAyar.Close();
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
