using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using ReliosExport.Arayuz;
using ReliosExport.Core;
using ReliosExport.Core.Ayarlar;

namespace ReliosExport;

public partial class MainWindow
{
    private void OnFabrikaYap(object sender, RoutedEventArgs e)
    {
        VarsayilanMenusu.IsOpen = false;
        GirisKutulari.Uygula(this);
        var p = SelectedProfile;
        var fark = AyarFarklari.Bul(_ayarlar, _settings.Fabrika(p));
        if (fark.Count == 0) return;
        if (!ConfirmDialog.Ask(this, $"{p.DisplayName} fabrika ayarını değiştir?",
            FarkListesi(fark, OnaydakiFarklar, f => f.Metin), "Devam et", "Vazgeç", true)) return;
        if (!ConfirmDialog.Ask(this, "Fabrika ayarı kaydedilsin mi?",
            $"“Fabrika ayarına dön” {p.DisplayName} için bundan sonra bu ayarları açacak. Kişisel varsayılanın varsa ayrıca saklanır.",
            "Fabrika ayarı yap", "Vazgeç")) return;
        _settings.FabrikaKaydet(p, new KendiVarsayilan { Zaman = DateTimeOffset.Now, Ayarlar = _ayarlar.Kopya() });
        _varsayilanlar.Remove(p);
        KaydetHemen();
        VarsayilanDugmesiniYaz();
    }

    private static string SesSureNotu(FileItem item)
    {
        if (item.Medya is not { } m || item.HariciAkis?.Sure is not > 0) return "Süre bilgisi bekleniyor.";
        var d = ArgsBuilder.SesSuresi(m, new SesSecimi(SesSecimTuru.HariciDosya));
        if (d <= 0) return "Video süresi okunamadı.";
        var ses = item.HariciAkis.Sure;
        var fark = ses - d;
        var islem = Math.Abs(fark) < .025 ? "Süreler eşleşiyor." : fark > 0 ? $"Sondan {fark:0.##} sn kesilecek." : $"Sona {-fark:0.##} sn sessizlik eklenecek.";
        return $"Video {d:0.##} sn · Ses {ses:0.##} sn. {islem}";
    }

    private void OnDosyaMenusu(object sender, RoutedEventArgs e)
    {
        if (IsBusy || sender is not Button { DataContext: FileItem item } b) return;
        var menu = DosyaMenusu(item);
        menu.PlacementTarget = b;
        menu.IsOpen = true;
    }

    internal ContextMenu DosyaMenusu(FileItem item)
    {
        SonuclariGuncelle(item);
        var menu = new ContextMenu();
        void Ekle(string ad, Func<Task> islem)
        {
            var satir = new MenuItem { Header = ad };
            satir.Click += async (_, _) =>
            {
                try { await islem(); }
                catch (OperationCanceledException) { }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "Relios Export"); }
            };
            menu.Items.Add(satir);
        }
        Ekle("Yalnız bu videoyu işle", () => VideolariIsle(item));
        if (OncekiCikti(item) is { } onceki)
            Ekle("Önceki çıktıyı aç", () =>
            {
                if (!File.Exists(onceki)) throw new FileNotFoundException("Önceki çıktı bulunamadı.", onceki);
                OpenExplorer($"\"{onceki}\"");
                return Task.CompletedTask;
            });
        if (item.State == ItemState.Done && item.AyarFarkli)
            Ekle("Yeniden işlemek için sıraya al", () =>
            {
                item.Reset();
                SonDenemeyiSakla(item, SelectedProfile.Kimlik);
                item.AyarFarkli = false;
                BekliyorYaz(item);
                OnListChanged();
                KuyruguKaydet();
                return Task.CompletedTask;
            });
        if (item.KaynakSorunu || item.State == ItemState.Failed || !File.Exists(item.Path))
        {
            Ekle("Yeniden denetle", () => KaynagiDene(item));
            Ekle("Kaynağı seç…", async () =>
            {
                var sec = new OpenFileDialog { Title = "Bu satırın kaynak videosunu seç", Filter = "Videolar|" + string.Join(';', VideoExtensions.Select(x => "*" + x)) + "|Tüm dosyalar|*.*" };
                if (sec.ShowDialog(this) == true) await KaynagiDegistir(item, sec.FileName);
            });
        }
        Ekle("Harici ses dosyası seç…", async () =>
        {
            var sec = new OpenFileDialog { Title = "Bu videoda kullanılacak sesi seç", Filter = "Ses dosyaları|*.wav;*.flac;*.m4a;*.aac;*.mp3;*.ogg;*.opus;*.aif;*.aiff;*.wma;*.mka|Tüm dosyalar|*.*" };
            if (sec.ShowDialog(this) != true) return;
            YerelYol.Denetle(sec.FileName);
            var akis = await MediaProbe.ProbeAudioAsync(Tools.Ffprobe, sec.FileName, default)
                ?? throw new InvalidDataException("Bu dosyada ses izi bulunamadı.");
            await item.GuncelMedyayiOku();
            item.ElleSes = item.HariciSes = item.HariciAkisYolu = sec.FileName;
            item.HariciAkis = akis;
            await KaynagiDene(item);
            KuyruguKaydet();
            MessageBox.Show(this, Path.GetFileName(sec.FileName) + "\n" + SesSureNotu(item)
                + (_ayarlar.Ses.Kaynak == SesKaynagi.Sessiz ? "\nProfil sessiz. Sesi kullanmak için Ses → Kaynak seçimini değiştir." : ""), "Harici ses");
        });
        if (item.ElleSes != null) Ekle("Otomatik ses seçimine dön", async () =>
        {
            item.ElleSes = null;
            KuyruguKaydet();
            item.HariciAkis = null;
            item.HariciAkisYolu = null;
            await KaynagiDene(item);
        });
        Ekle("A/B · 10 saniye karşılaştır…", async () =>
        {
            GirisKutulari.Uygula(this);
            await item.GuncelMedyayiOku();
            if (IsBusy || !_files.Contains(item)) return;
            var pencere = new SahnePenceresi(item, SelectedProfile, _ayarlar.Kopya()) { Owner = this };
            if (pencere.ShowDialog() == true && pencere.Secilen is { } secilen)
                SahnePenceresi.Uygula(_ayarlar.Video, secilen);
        });
        if (item.Sonuclar.TryGetValue(SelectedProfile.Kimlik, out var sonuc) && File.Exists(sonuc.Cikti))
            Ekle(sonuc.CiktiDegisti ? "Son başarılı işlemin ayarlarını ön ayar olarak kaydet…" : "Bu çıktının ayarlarını ön ayar olarak kaydet…", () =>
            {
                var dlg = CiktiOnAyarPenceresi(item);
                dlg.ShowDialog();
                return Task.CompletedTask;
            });
        return menu;
    }

    internal OnAyarPenceresi CiktiOnAyarPenceresi(FileItem item)
    {
        var sonuc = item.Sonuclar[SelectedProfile.Kimlik];
        if (!File.Exists(sonuc.Cikti)) throw new FileNotFoundException("Çıktı bulunamadı.", sonuc.Cikti);
        var a = AyarDosyasi.Oku(sonuc.Girdi.Ayarlar) ?? throw new InvalidDataException("Çıktının profil ayarları okunamadı.");
        var dlg = new OnAyarPenceresi(_settings, SelectedProfile, a) { Owner = this };
        dlg.CiktidanKayit(sonuc.Cikti, sonuc.CiktiDegisti);
        return dlg;
    }

    internal async Task KaynagiDene(FileItem item)
    {
        if (IsBusy || !_files.Contains(item)) return;
        item.SonDenemeler.Remove(SelectedProfile.Kimlik);
        item.Reset();
        item.SesSorunu = item.KaynakSorunu = false;
        item.Medya = null;
        item.HariciAkis = null;
        item.HariciAkisYolu = null;
        item.SesAdaylariniOku();
        item.Status = "Kaynak inceleniyor…";
        await InceleAsync(item);
        if (!IsBusy && _files.Contains(item))
        {
            SonuclariGuncelle();
            BekleyenleriYaz();
            KuyruguKaydet();
        }
    }

    internal async Task KaynagiDegistir(FileItem item, string yol)
    {
        int indeks = _files.IndexOf(item);
        if (IsBusy || indeks < 0) return;
        YerelYol.Denetle(yol);
        if (_files.Any(f => f != item && AyniYol(f.Path, yol)))
            throw new InvalidOperationException("Seçtiğin video zaten listede.");
        if (AyniYol(item.Path, yol)) { await KaynagiDene(item); return; }
        var yeni = new FileItem(yol) { ElleSes = item.ElleSes };
        item.IncelemeSirasi++;
        _files[indeks] = yeni;
        KuyruguKaydet();
        await KaynagiDene(yeni);
    }
}
