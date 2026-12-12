using System.Globalization;
using System.Text.Json;
using ReliosExport.Core;
using ReliosExport.Core.Ayarlar;

/// <summary>
/// 0.24.0: eski sürümün yarım listesi (KuyrukKaydi, ör. 0.23.9'un x264 TikTok'u, ayar sürümü 14) kendi ayarıyla biter; hazır
/// profil liste bitip program yeniden açılınca yeni sürümün ayar geçişinden geçer (AppSettings.KuyrukGecisleri, MainWindow:
/// KuyruguUygula işaretler, açılışta KuyrukGecisleriniTamamla).
/// </summary>
internal static partial class BirimKontrol
{
    private static void KuyrukGecisi()
    {
        Console.WriteLine();
        Console.WriteLine("--- Eski yarım liste: iş kendi ayarıyla biter, profil sonra yeni sürüme geçer (0.24.0, AppSettings.KuyrukGecisleri)");
        static string J<T>(T x) => JsonSerializer.Serialize(x, AyarDosyasi.Secenekler);
        static string Isaretler(AppSettings a) =>
            string.Join(',', a.KuyrukGecisleri.OrderBy(p => p.Key).Select(p => $"{p.Key}={p.Value.ToString(CultureInfo.InvariantCulture)}"));
        static string S(double d) => d.ToString(CultureInfo.InvariantCulture);
        var yeni = Varsayilanlar.TikTok();

        // 1) Değiştirilmemiş 0.23.9 TikTok'u (sürüm 14) yarım listeden geri yüklenir (MainWindow.KuyruguUygula'nın sırası).
        var kayit = Varsayilanlar.TikTok0230();
        kayit.Surum = 14;
        var ayar = new AppSettings();
        ayar.KuyrukAyariniYukle(Profiles.Get(ExportProfileId.TikTok), kayit);
        var yuklenen = ayar.ProfilAyari(ExportProfileId.TikTok);
        Kontrol("Geri yüklenen eski liste: TikTok kendi ayarıyla (x264, 44,1 kHz, sürüm 15)", "X264 44100 15",
            $"{yuklenen.Video.Kodlayici} {yuklenen.Ses.OrnekHizi} {yuklenen.Surum}");
        Kontrol("Geri yüklenen eski liste: işaret (TikTok, kaydın sürümü 14)", "TikTok=14", Isaretler(ayar));
        Kontrol("İşaret ayar dosyasında (kuyruk_gecisleri)", "{\"TikTok\":14}", JsonSerializer.Serialize(ayar.KuyrukGecisleriDosyada));
        Kontrol("İşaretli dosyayı 0.16.1 okur (bilmediği alanı atlar)", "okundu", EskiSurumOkur(J(ayar)) is null ? "okunamadı" : "okundu");

        // Program kapanıp açılır, liste hâlâ bekliyor: işaret ve iş ayarı kalır.
        var okunan = AppSettings.Oku(J(ayar))!;
        Kontrol("Okunan dosyada işaret", "TikTok=14", Isaretler(okunan));
        Kontrol("Liste beklerken TikTok kendi ayarında kalır (x264)", "X264", okunan.ProfilAyari(ExportProfileId.TikTok).Video.Kodlayici.ToString());

        // 2) Liste bitti, program yeniden açıldı: geçiş tamamlanır.
        Kontrol("Liste bitince geçiş yapılır", "True", okunan.KuyrukGecisleriniTamamla().ToString());
        var gecti = okunan.ProfilAyari(ExportProfileId.TikTok);
        Kontrol("Değiştirilmemiş video yeni fabrika ayarına geçer (x265)", J(yeni.Video), J(gecti.Video));
        Kontrol("Değiştirilmemiş ses yeni fabrika ayarına geçer (48 kHz, iki yön)", J(yeni.Ses), J(gecti.Ses));
        Kontrol("Anahtar kare aynı kalır", J(yeni.AnahtarKare), J(gecti.AnahtarKare));
        Kontrol("Geçişten sonra sürüm", ProfilAyarlari.GuncelSurum.ToString(CultureInfo.InvariantCulture), gecti.Surum.ToString(CultureInfo.InvariantCulture));
        Kontrol("Geçişten sonra işaret silinir (dosyaya yazılmaz)", "0 False", $"{okunan.KuyrukGecisleri.Count} {J(okunan).Contains("kuyruk_gecisleri", StringComparison.Ordinal)}");
        Kontrol("İkinci açılışta bir şey yapılmaz", "False", okunan.KuyrukGecisleriniTamamla().ToString());

        // 3) Liste sürerken kullanıcı videoyu değiştirdi (CRF 22): video kalır, değiştirilmemiş ses yeni sese geçer.
        var degisik = new AppSettings();
        var k2 = Varsayilanlar.TikTok0230();
        k2.Surum = 14;
        degisik.KuyrukAyariniYukle(Profiles.Get(ExportProfileId.TikTok), k2);
        degisik.ProfilAyari(ExportProfileId.TikTok).Video.X264.Crf = 22;
        degisik.KuyrukGecisleriniTamamla();
        var d2 = degisik.ProfilAyari(ExportProfileId.TikTok);
        Kontrol("Değiştirilen video (x264 CRF 22) kalır", "X264 22", $"{d2.Video.Kodlayici} {S(d2.Video.X264.Crf)}");
        Kontrol("Değiştirilmemiş ses yine yeni sese geçer", J(yeni.Ses), J(d2.Ses));

        // 4) Kendi sesi (LUFS hedefi -16): ses kalır, değiştirilmemiş video yeni fabrika ayarına geçer.
        var sesli = new AppSettings();
        var k3 = Varsayilanlar.TikTok0230();
        k3.Surum = 14;
        k3.Ses.EsitlemeHedef = -16;
        sesli.KuyrukAyariniYukle(Profiles.Get(ExportProfileId.TikTok), k3);
        sesli.KuyrukGecisleriniTamamla();
        var s3 = sesli.ProfilAyari(ExportProfileId.TikTok);
        Kontrol("Kendi sesi (hedef -16, 44,1 kHz) kalır, video yeni fabrika ayarına geçer", $"{J(yeni.Video)} -16 44100",
            $"{J(s3.Video)} {S(s3.Ses.EsitlemeHedef)} {s3.Ses.OrnekHizi}");

        // 5) İşaret kuralları: güncel ya da geçersiz sürüm işaretlenmez; yalnız 14 kabul edilir; dosyadaki tanınmayan
        //    profil adı ve geçersiz sürüm atlanır (kişisel profil MainWindow'da işaretlenmez: ayarı kullanıcınındır).
        var kural = new AppSettings();
        kural.KuyrukGecisiniKaydet(ExportProfileId.TikTok, ProfilAyarlari.GuncelSurum);
        kural.KuyrukGecisiniKaydet(ExportProfileId.YouTube, 0);
        kural.KuyrukGecisiniKaydet(ExportProfileId.Instagram, ProfilAyarlari.GuncelSurum + 1);
        Kontrol("Güncel / geçersiz sürüm işaretlenmez", "0", kural.KuyrukGecisleri.Count.ToString(CultureInfo.InvariantCulture));
        kural.KuyrukGecisiniKaydet(ExportProfileId.TikTok, 14);
        kural.KuyrukGecisiniKaydet(ExportProfileId.TikTok, 12);
        kural.KuyrukGecisiniKaydet(ExportProfileId.TikTok, 14);
        Kontrol("Eski işaretler v14 geçişini geriye çekmez", "TikTok=14", Isaretler(kural));
        var dosyadan = AppSettings.Oku("""{ "kuyruk_gecisleri": { "TikTok": 14, "Snapchat": 13, "YouTube": 0, "Instagram": 99 } }""");
        Kontrol("Dosyadan: tanınmayan ad ve geçersiz sürüm atlanır", "TikTok=14", dosyadan is null ? "okunamadı" : Isaretler(dosyadan));
        var sahte = AppSettings.Oku("""{ "kuyruk_gecisleri": { "TikTok": 1, "Instagram": 13 } }""")!;
        Kontrol("Sahte işaret eski yükseltmeleri çalıştırmaz", "False", sahte.KuyrukGecisleriniTamamla().ToString());
        var yedek = ayar.KuyrukIcin(Profiles.TikTok, yuklenen);
        Kontrol("Yarım liste v14, bağlı profil v15", "14 15", $"{yedek.Surum} {yuklenen.Surum}");
        var kurtar = new AppSettings();
        kurtar.KuyrukAyariniYukle(Profiles.TikTok, yedek);
        Kontrol("Ayar dosyası yokken işaret listeden geri gelir", "TikTok=14", Isaretler(kurtar));
        kurtar.OnAyariYukle(ExportProfileId.TikTok, Varsayilanlar.TikTok0230());
        Kontrol("Bilinçli eski ön ayar otomatik yükselmez", "False X264",
            $"{kurtar.KuyrukGecisleriniTamamla()} {kurtar.ProfilAyari(ExportProfileId.TikTok).Video.Kodlayici}");
        var bosAlan = AppSettings.Oku("""{ "kuyruk_gecisleri": null }""");
        Kontrol("Dosyadan: boş alan okunur", "0", bosAlan is null ? "okunamadı" : bosAlan.KuyrukGecisleri.Count.ToString(CultureInfo.InvariantCulture));
        Kontrol("İşaret yokken dosyaya yazılmaz", "False", J(new AppSettings()).Contains("kuyruk_gecisleri", StringComparison.Ordinal).ToString());

        // 6) Kaydı olmayan profil (yalnızca işaret): geçiş profili oluşturmaz, işaret silinir.
        var kayitsiz = new AppSettings();
        kayitsiz.KuyrukGecisiniKaydet(ExportProfileId.Instagram, 14);
        Kontrol("Kaydı olmayan profilde işaret yalnızca silinir", "True 0 False",
            $"{kayitsiz.KuyrukGecisleriniTamamla()} {kayitsiz.KuyrukGecisleri.Count} {kayitsiz.Profiller.ContainsKey(ExportProfileId.Instagram)}");

        // 7) YouTube kaydı (sürüm 14): sürüm 15 adımı yalnızca TikTok'ta, YouTube olduğu gibi kalır.
        var yt = new AppSettings();
        var ytKayit = Varsayilanlar.YouTube();
        ytKayit.Surum = 14;
        yt.KuyrukAyariniYukle(Profiles.Get(ExportProfileId.YouTube), ytKayit);
        yt.KuyrukGecisleriniTamamla();
        var ytSon = yt.ProfilAyari(ExportProfileId.YouTube);
        Kontrol("YouTube kaydı geçişte değişmez", J(Varsayilanlar.YouTube().Video) + J(Varsayilanlar.YouTube().Ses), J(ytSon.Video) + J(ytSon.Ses));
    }
}
