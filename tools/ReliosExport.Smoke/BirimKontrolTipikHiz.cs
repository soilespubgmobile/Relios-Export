using ReliosExport.Core;
using ReliosExport.Core.Ayarlar;

/// <summary>
/// 0.24.0: kaynağın zamanları korunurken x265'e verilen kare hızı (KareIzgarasi.TipikKareHizi; beklenenler
/// tools/kare_izgarasi.py'nin tipik_kare_hizi'sinin aynı verideki sonucu) ve x265 komutundaki "fps" parametresi.
/// </summary>
internal static partial class BirimKontrol
{
    private static void TipikKareHiziKontrol()
    {
        Console.WriteLine();
        Console.WriteLine("--- x265'e verilen kare hızı (0.24.0, KareIzgarasi.TipikKareHizi; beklenen: tools/kare_izgarasi.py --tipik)");

        var kareKomutu = KareIzgarasi.KareArgumanlari("ornek.mp4").ToList();
        int isParcacigi = kareKomutu.IndexOf("-threads");
        Kontrol("VFR kare taramasında çözücü iş parçacıkları otomatik", "True",
            (isParcacigi >= 0 && isParcacigi + 1 < kareKomutu.Count - 1 &&
             kareKomutu[isParcacigi + 1] == "auto" && kareKomutu[^1] == "ornek.mp4").ToString());
        Kontrol("Izgara paket taramasının komutu değişmez", "False",
            KareIzgarasi.Argumanlar("ornek.mp4").Contains("-threads").ToString());

        const string Mp4 = "mov,mp4,m4a,3gp,3g2,mj2";
        List<(long? Pts, long? Dts, string Bayrak)> Liste(int n, Func<int, long> pts) =>
            Enumerable.Range(0, n).Select(k => P(pts(k))).ToList();

        var agir = Liste(330, k => k < 120 ? 40L * k : k < 240 ? 4800 + 10L * (k - 120) : 6000 + 40L * (k - 240));
        var ekran = Liste(246, k => k < 120 ? 20L * k : k < 126 ? 2400 + 600L * (k - 120) : 6000 + 20L * (k - 126));
        var duraklama = Liste(240, k => k < 120 ? 1001L * k : 240120 + 1001L * (k - 120));
        var ms2997 = Liste(300, k => (k * 1001L * 2 + 30) / 60);
        var izgara48 = Enumerable.Range(0, 240).Where(k => k % 5 != 2).Select(k => P(1500L * k)).ToList();
        var s80 = Liste(138, k => Enumerable.Range(0, k).Sum(i => i % 2 == 0 ? 22L : 23L));
        var slayt = Liste(25, k => 48000L * k);
        var cokHizli = Liste(100, k => 50L * k);
        var ayni = Liste(10, _ => 500);
        var cift = new long[] { 0, 4, 8, 12, 16, 20, 24, 28, 32, 34 }.Select(t => P(t)).ToList();
        var buyuk = Liste(20, k => k * 1000000007L);
        // Her ikisi de 30/1'in ms'ye yuvarlanmış zamanları. 8 aralıkla yanlışlıkla 30000/1001 bulunuyordu.
        var bkare = new long[] { 0, 100, 33, 67, 233, 167, 133, 200, 367, 300, 267, 333 }.Select(t => P(t)).ToList();
        var atilan = new[] { P(-33, -33, "_D_"), P(0, 0, "K__"), P(33, 33) }
            .Concat(Enumerable.Range(2, 28).Select(k => P((long)Math.Round(k * 1000.0 / 30)))).ToList();
        var geri = new[] { P(0, 0), P(33, 33), P(67, 20) };
        var eksik = new[] { P(0, 0), P(null, 33), P(67, 67) };
        var mpegts = Liste(300, k => 3000L * k);
        var ms30 = Liste(300, k => (long)Math.Round(k * 1000.0 / 30));

        // (ad, ffprobe JSON'u, değişken kare hızı (ortalama ≠ r: karar taramadan önce), beklenen KAYNAK_ZAMANI, beklenen tipik)
        (string Ad, string Json, bool Degisken, string Karar, string Tipik)[] durumlar =
        [
            ("Ağır çekim: 30 fps, arada 1 sn 120 fps (çoğu 30)", KareJson("1/1200", "120/1", "19800/479", "0.000000", agir, Mp4), true,
                "KAYNAK_ZAMANI=korunur NEDEN=değişken kare hızı", "TIPIK_KARE_HIZI=30/1"),
            ("Ekran kaydı: 60 fps, arada 3 sn 2 fps", KareJson("1/1200", "60/1", "246/7", "0.000000", ekran, Mp4), true,
                "KAYNAK_ZAMANI=korunur NEDEN=değişken kare hızı", "TIPIK_KARE_HIZI=60/1"),
            ("59,94 + 2 sn duraklama", KareJson("1/60000", "60000/1001", "60000/1501", "0.000000", duraklama, Mp4), true,
                "KAYNAK_ZAMANI=korunur NEDEN=değişken kare hızı", "TIPIK_KARE_HIZI=60000/1001"),
            ("Milisaniyeye yuvarlı 29,97 (standart hıza ‰5)", KareJson("1/1000", "30000/1001", "30000/1001", "0.000000", ms2997), true,
                "KAYNAK_ZAMANI=korunur NEDEN=değişken kare hızı", "TIPIK_KARE_HIZI=30000/1001"),
            ("60 fps'den her 5. kare atılmış (48)", KareJson("1/90000", "60/1", "48/1", "0.000000", izgara48, Mp4), true,
                "KAYNAK_ZAMANI=korunur NEDEN=değişken kare hızı", "TIPIK_KARE_HIZI=48/1"),
            ("Standart olmayan hız: 22 / 23 birim (1/600) → 80/3", KareJson("1/600", "30/1", "138/5", "0.000000", s80, Mp4), true,
                "KAYNAK_ZAMANI=korunur NEDEN=değişken kare hızı", "TIPIK_KARE_HIZI=80/3"),
            ("48 sn'de bir kare (1'in altı → 1/1)", KareJson("1/1000", "2/1", "1/48", "0.000000", slayt, Mp4), true,
                "KAYNAK_ZAMANI=korunur NEDEN=değişken kare hızı", "TIPIK_KARE_HIZI=1/1"),
            ("1800 fps (1000 ve üstü: hesaplanmaz)", KareJson("1/90000", "1800/1", "1800/1", "0.000000", cokHizli, Mp4), true,
                "KAYNAK_ZAMANI=korunur NEDEN=değişken kare hızı", "TIPIK_KARE_HIZI=-"),
            ("Tek kare", KareJson("1/1000", "30/1", "15/1", "0.000000", [P(0)]), true,
                "KAYNAK_ZAMANI=korunur NEDEN=değişken kare hızı", "TIPIK_KARE_HIZI=-"),
            ("Bütün kareler aynı zamanda (süre 0)", KareJson("1/1000", "30/1", "30/1", "0.000000", ayni), false,
                "KAYNAK_ZAMANI=korunur NEDEN=iki kare aynı yuvada", "TIPIK_KARE_HIZI=-"),
            ("Çift sayıda pencere: alt ortanca hız (30, 32 değil)", KareJson("1/120", "30/1", "27/1", "0.000000", cift), true,
                "KAYNAK_ZAMANI=korunur NEDEN=değişken kare hızı", "TIPIK_KARE_HIZI=30/1"),
            ("32 bite sığmayan kesir → 1/1000 hassasiyet", KareJson("1/4294967291", "4/1", "5/1", "0.000000", buyuk, Mp4), true,
                "KAYNAK_ZAMANI=korunur NEDEN=değişken kare hızı", "TIPIK_KARE_HIZI=859/200"),
            ("B-kare sırası (gösterim sırasına dizilir)", KareJson("1/1000", "30/1", "25/1", "0.000000", bkare), true,
                "KAYNAK_ZAMANI=korunur NEDEN=değişken kare hızı", "TIPIK_KARE_HIZI=30/1"),
            ("Atılan (D) paket sayılmaz", KareJson("1/1000", "30/1", "25/1", "0.000000", atilan), true,
                "KAYNAK_ZAMANI=korunur NEDEN=değişken kare hızı", "TIPIK_KARE_HIZI=30/1"),
            ("Kod çözme zamanı geri gidiyor", KareJson("1/1000", "30/1", "30/1", "0.000000", geri), false,
                "KAYNAK_ZAMANI=korunur NEDEN=zaman geri gidiyor", "TIPIK_KARE_HIZI=-"),
            ("Zaman damgası eksik", KareJson("1/1000", "30/1", "30/1", "0.000000", eksik), false,
                "KAYNAK_ZAMANI=korunur NEDEN=zaman damgası eksik", "TIPIK_KARE_HIZI=-"),
            ("MPEG-TS (kesintiye izin veren kap)", KareJson("1/90000", "30/1", "30/1", "1.400000", mpegts, "mpegts"), false,
                "KAYNAK_ZAMANI=korunur NEDEN=kesintili kap", "TIPIK_KARE_HIZI=-"),
            ("Izgara (sabit 30 fps): x265'e FFmpeg'in hızı", KareJson("1/1000", "30/1", "30/1", "0.000000", ms30), false,
                "KAYNAK_ZAMANI=izgara KARE_HIZI=30/1 KARE=300", "TIPIK_KARE_HIZI=-"),
            ("Bozuk çıktı, değişken kare hızı", "{\"packets\": [", true,
                "KAYNAK_ZAMANI=korunur NEDEN=değişken kare hızı", "TIPIK_KARE_HIZI=-"),
            ("Bozuk çıktı", "{\"packets\": [", false,
                "KAYNAK_ZAMANI=korunur NEDEN=zamanlar okunamadı", "TIPIK_KARE_HIZI=-"),
        ];
        foreach (var (ad, json, degisken, karar, tipik) in durumlar)
        {
            var z = KareIzgarasi.KareHizlariniEkle(KareIzgarasi.Karar(json, degisken), json);
            Kontrol(ad + " (karar)", karar, z.Satir);
            Kontrol(ad, tipik, z.TipikSatir);
        }

        foreach (var (pay, payda) in new[] { (24, 1), (30, 1), (30000, 1001), (48, 1), (60, 1), (60000, 1001), (120, 1), (144, 1), (240, 1) })
        {
            var zamanlar = Enumerable.Range(0, 600).Select(i => (i * 1000L * payda + pay / 2) / pay + (i >= 300 ? 2000L : 0L)).ToList();
            Kontrol($"Milisaniye tabanında duraklamalı {pay}/{payda}", $"{pay}/{payda}",
                KareIzgarasi.TipikKareHizi(zamanlar, (1, 1000)) ?? "-");
        }
        Kontrol("Kısa 60 fps görüntüde uzun boşluk", "60/1",
            KareIzgarasi.TipikKareHizi([0, 2, 4, 6, 8, 1200, 1202, 1204, 1206], (1, 120)) ?? "-");
        foreach (bool ters in new[] { false, true })
        {
            var z = Enumerable.Range(0, 600).Select(i => (long)(Math.Min(300, i) * (ters ? 1 : 4) + Math.Max(0, i-300) * (ters ? 4 : 1))).ToList();
            Kontrol($"Eşit 30 ve 120 fps bölümleri, ters={ters}", "30/1", KareIzgarasi.TipikKareHizi(z, (1, 120)) ?? "-");
        }
        Kontrol("Süre eşit, kare çoğunluğu korunur", "120/1",
            KareIzgarasi.TipikKareHizi(Enumerable.Range(0, 450).Select(i => (long)(i < 90 ? i * 4 : 360 + i - 90)).ToList(), (1, 120)) ?? "-");

        // Değişken kare hızlı kaynakta karar 0.23.9'unkiyle aynı (taramadan önce, nedeni "değişken kare hızı"), ızgaraya
        // oturan kaynakta da: tarama yalnızca tipik kare hızı ekler.
        Kontrol("Değişken kare hızı: karar 0.23.9'unki", KareIzgarasi.Degisken.Satir,
            KareIzgarasi.Karar(durumlar[0].Json, degiskenKareHizi: true).Satir);
        Kontrol("Izgara: kare hızı 0.23.9'unki", "30", KareIzgarasi.Karar(durumlar[17].Json).KareHizi.ToString(System.Globalization.CultureInfo.InvariantCulture));

        // x265 komutu: kaynağın zamanları korunuyorsa "fps=<tipik>" (x265 parametrelerinin sonunda); ızgarada, sabit kare
        // hızında, NVIDIA'da, H.264'te, tipik kare hızı bilinmiyorsa yok.
        Console.WriteLine();
        Console.WriteLine("--- x265 komutunda kare hızı (HevcSecenekleri.KaynakKareHizi)");
        var korunan = Kaynak(1920, 1080, 60, "h264", "High", 42) with
        {
            DegiskenKareHizi = true,
            KaynakZamani = KareIzgarasi.Degisken with { TipikKareHizi = "60/1" },
        };
        var izgarada = Kaynak(1920, 1080, 30, "h264", "High", 42) with
        {
            KaynakZamani = new KaynakZamani(false, "30/1 KARE=300", 30) { TipikKareHizi = "60/1" },
        };
        var bilinmeyen = Kaynak(1920, 1080, 60, "h264", "High", 42) with { DegiskenKareHizi = true, KaynakZamani = KareIzgarasi.Degisken };
        string X265(ProfilAyarlari a, MediaInfo m) =>
            " " + string.Join(' ', HevcSecenekleri.Olustur(a, ArgsBuilder.CiktiKareHizi(a, m), null, HevcSecenekleri.KaynakKareHizi(a, m))) + " ";

        var tt = Varsayilanlar.TikTok();
        Kontrol("TikTok varsayılanı x265", "X265", tt.Video.Kodlayici.ToString());
        var x = X265(tt, korunan);
        Iceriyor("Kaynağın zamanları korunuyor: x265'e tipik kare hızı", x, ":fps=60/1 ");
        Kontrol("Kaynağın zamanları korunuyor: tek fps parametresi", "1", (x.Split("fps=").Length - 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
        Kontrol("HevcSecenekleri.KaynakKareHizi (korunan)", "60/1", HevcSecenekleri.KaynakKareHizi(tt, korunan) ?? "-");
        Icermiyor("Izgara: fps parametresi yok (kareler FFmpeg'in hızının ızgarasında)", X265(tt, izgarada), "fps=");
        Icermiyor("Tipik kare hızı bilinmiyor: fps parametresi yok", X265(tt, bilinmeyen), "fps=");
        Icermiyor("Zaman çizgisi okunmamış (önizleme): fps parametresi yok",
            X265(tt, Kaynak(1920, 1080, 60, "h264", "High", 42) with { DegiskenKareHizi = true }), "fps=");
        var sabit = Varsayilanlar.TikTok();
        sabit.Video.KareHiziModu = KareHiziModu.Sabit;
        sabit.Video.KareHizi = "30";
        Icermiyor("Sabit kare hızı seçili: fps parametresi yok", X265(sabit, korunan), "fps=");
        var nvidia = Varsayilanlar.TikTok();
        nvidia.Video.Kodlayici = VideoKodlayici.HevcNvenc;
        Kontrol("HEVC NVIDIA: x265 kare hızı yok", "-", HevcSecenekleri.KaynakKareHizi(nvidia, korunan) ?? "-");
        Kontrol("H.264 (x264): x265 kare hızı yok", "-", HevcSecenekleri.KaynakKareHizi(Varsayilanlar.TikTok0230(), korunan) ?? "-");
        var karisik = System.Text.Json.JsonSerializer.Serialize(new
        {
            streams = new[] { new { time_base = "1/120" } },
            packets = Enumerable.Range(0, 1080).Select(i => new { pts = i }),
            frames = Enumerable.Range(0, 540).Select(i => new { pts = 60 + (i < 300 ? 4*i : 1200+i-300), duration = i < 300 ? 4 : 1 })
        });
        var hizlar = KareIzgarasi.KareHizlariniEkle(KareIzgarasi.Degisken, karisik);
        Kontrol("1080 alan paketi, 540 kare, 0,5 sn geç başlar ve 12 sn sürer", "30/1 45/1",
            $"{hizlar.TipikKareHizi} {hizlar.OrtalamaKareHizi}");
        var karisikMedya = korunan with { KaynakZamani = hizlar };
        foreach (var mod in new[] { HevcModu.BitHizi, HevcModu.IkiGecis, HevcModu.Cbr, HevcModu.Kalite })
        {
            var ayar = Varsayilanlar.TikTok();
            ayar.Video.X265.Mod = mod;
            Kontrol("x265 VFR " + mod, mod == HevcModu.Kalite ? "30/1" : "45/1",
                HevcSecenekleri.KaynakKareHizi(ayar, karisikMedya) ?? "-");
        }
        var hedefli = Varsayilanlar.TikTok();
        hedefli.Video.HedefMb = 5;
        Kontrol("x265 hedef MB ortalama hızı kullanır", "45/1", HevcSecenekleri.KaynakKareHizi(hedefli, karisikMedya) ?? "-");
        var atla = MediaProbe.KaynakZamaniniOku("olmayan-motor", "x", korunan, CancellationToken.None).GetAwaiter().GetResult();
        Kontrol("Bilinen VFR, x265 dışı: motor çalışmadan karar", KareIzgarasi.Degisken.Satir, atla.KaynakZamani!.Satir);

        // Anahtar kare aralığı değişmez: CiktiKareHizi'nden (ortalama kare hızı), x265'in kare hızından değil.
        Iceriyor("Anahtar kare aralığı CiktiKareHizi'nden (60 fps × 10 sn)", x, " -g 600 ");
    }

    private static void HevcAraDosyasiKontrol()
    {
        Console.WriteLine();
        Console.WriteLine("--- HEVC ara dosyası çıktının yanında (0.24.0, Exporter.HevcAraKlasoru; boş alan: çıktı + görüntü)");
        if (OperatingSystem.IsWindows())
        {
            // Yalnızca bu denemenin oluşturduğu, standart girdide bekleyen alt işlem.
            using var motor = new System.Diagnostics.Process
            {
                StartInfo = new(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /q")
                { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, CreateNoWindow = true }
            };
            using (var grup = MotorGrubu.Baslat(motor))
                Kontrol("Motor açık grupta çalışıyor", "True", (grup != null && !motor.HasExited).ToString());
            Kontrol("Son tanıtıcı kapandığında motor kapanır", "True", motor.WaitForExit(5000).ToString());
            if (!motor.HasExited) motor.Kill();
        }

        var cikti = Path.Combine(Path.GetTempPath(), "relios-birim-ara", "klip_TikTok.mov");
        var yarim = Exporter.YarimDosyaAdi(cikti, ".mov");
        var ara = Exporter.HevcAraKlasoru(yarim, ".mov");
        Kontrol("Ara klasör çıktının klasöründe", Path.GetDirectoryName(cikti) ?? "", Path.GetDirectoryName(ara) ?? "");
        Kontrol("Ara klasörün adı yarım dosyanınki + \"-hevc\"",
            Path.GetFileNameWithoutExtension(yarim) + "-hevc", Path.GetFileName(ara));
        Kontrol("Ara klasör \"*.part*\" ile bulunur (iptal / iki kopya denetimleri)", "True",
            System.IO.Enumeration.FileSystemName.MatchesSimpleExpression("*.part*", Path.GetFileName(ara)).ToString());
        var uzun = Exporter.YarimDosyaAdi(Path.Combine(Path.GetTempPath(), new string('a', 250) + ".mov"), ".mov");
        Kontrol("Çok uzun adda yarım dosya relios-<guid>: ara klasör de", "True",
            (Path.GetFileName(Exporter.HevcAraKlasoru(uzun, ".mov")).StartsWith("relios-", StringComparison.Ordinal)
             && Exporter.HevcAraKlasoru(uzun, ".mov").EndsWith(".part-hevc", StringComparison.Ordinal)).ToString());

        foreach (int boy in new[] { 254, 255, 256 })
        {
            var govde = new string('a', boy - $".mov.{Environment.ProcessId:x}.part.mov".Length);
            var parca = Exporter.YarimDosyaAdi(Path.Combine(Path.GetTempPath(), govde + ".mov"), ".mov");
            Kontrol($"Eski ad {boy} birimken iki bileşen sığar", "True",
                (Path.GetFileName(parca).Length <= 255 && Path.GetFileName(Exporter.HevcAraKlasoru(parca, ".mov")).Length <= 255).ToString());
        }

        var kok = Directory.CreateTempSubdirectory("relios-ara-").FullName;
        var kaynakDosya = Path.Combine(kok, "buyuyen.mov");
        File.WriteAllText(kaynakDosya, "a");
        var degisim = new List<string>();
        using (new KaynakIzleyici(kaynakDosya, degisim.Add)) { }
        Kontrol("Sabit kaynak uyarısız", "0", degisim.Count.ToString());
        using (new KaynakIzleyici(kaynakDosya, degisim.Add)) File.AppendAllText(kaynakDosya, "b");
        using (new KaynakIzleyici(kaynakDosya, degisim.Add)) File.SetLastWriteTimeUtc(kaynakDosya, DateTime.UtcNow.AddMinutes(-10));
        using (new KaynakIzleyici(kaynakDosya, degisim.Add)) File.Delete(kaynakDosya);
        Kontrol("Büyüme, zaman değişikliği ve kaybolma uyarısı", "3 True",
            $"{degisim.Count} {degisim[0].Contains("2 bayt")}");
        var ornek = Exporter.YarimDosyaAdi(Path.Combine(kok, "a.mov"), ".mov");
        var yer = Exporter.HevcAraKlasoru(ornek, ".mov");
        var notlar = new List<string>();
        var alan = new KodlamaAlani(ornek, notlar.Add);
        var a2 = Varsayilanlar.TikTok();
        a2.Video.X265.Mod = HevcModu.IkiGecis;
        alan.Hazirla(a2, ".mov");
        Kontrol("İstatistik TEMP içinde, görüntü çıktı sürücüsünde", "True",
            (alan.GecisKlasoru!.StartsWith(KodlamaAlani.GeciciKok, StringComparison.Ordinal)
             && alan.HazirVideo == Path.Combine(yer, "hevc.mp4")).ToString());
        File.WriteAllText(Path.Combine(yer, "yabanci.txt"), "koru");
        var ikinciAlan = new KodlamaAlani(ornek, notlar.Add);
        try { ikinciAlan.Hazirla(a2, ".mov"); Kontrol("Klasör çakışması", "ret", "kabul"); }
        catch (FfmpegHatasi ex)
        {
            Kontrol("Ara klasör hatası Türkçe ve günlükte yol var", "True",
                (ex.Message.Contains("oluşturulamadı") && ex.Gunluk.Contains(yer)).ToString());
        }
        ikinciAlan.DisposeAsync().AsTask().GetAwaiter().GetResult();
        alan.DisposeAsync().AsTask().GetAwaiter().GetResult();
        Kontrol("Yabancı dosya korundu ve yolu bildirildi", "True",
            (File.ReadAllText(Path.Combine(yer, "yabanci.txt")) == "koru" && notlar.Single().Contains(yer)).ToString());
        File.Delete(Path.Combine(yer, "yabanci.txt"));
        if (OperatingSystem.IsWindows())
        {
            using var kilit = new FileStream(Path.Combine(yer, "hevc.mp4"), FileMode.CreateNew, FileAccess.Write, FileShare.None);
            Kontrol("Kilitli görüntüde silme başarısız", "False", Exporter.AraKlasoruSil(yer, 1).GetAwaiter().GetResult().ToString());
        }
        Exporter.AraKlasoruSil(yer).GetAwaiter().GetResult();
        var kapanan = Path.Combine(kok, $"relios-7fffffff-{Guid.NewGuid():N}.part.mov");
        var eskiYer = Exporter.HevcAraKlasoru(kapanan, ".mov");
        var baska = Path.Combine(kok, "indirilen.part");
        var benzer = Path.Combine(kok, "relios-7fffffff-baska.part.mov");
        foreach (var d in new[] { ornek, kapanan, baska, benzer }) File.WriteAllText(d, "1");
        Directory.CreateDirectory(eskiYer);
        File.WriteAllText(Path.Combine(eskiYer, "hevc.mp4"), "1");
        var yabanci = Path.Combine(eskiYer, "notlar.txt");
        File.WriteAllText(yabanci, "1");
        KodlamaAlani.KalintilariTemizle(kok).GetAwaiter().GetResult();
        Kontrol("Açılışta yalnız ölü işin yarım dosyası temizlenir", "False True True True True True",
            $"{File.Exists(kapanan)} {File.Exists(ornek)} {File.Exists(baska)} {File.Exists(benzer)} {File.Exists(yabanci)} {File.Exists(Path.Combine(eskiYer, "hevc.mp4"))}");
        File.Delete(yabanci);
        KodlamaAlani.KalintilariTemizle(kok).GetAwaiter().GetResult();
        Kontrol("Ölü işin yalnız görüntü içeren klasörü kaldırıldı", "False", Directory.Exists(eskiYer).ToString());
        foreach (var d in new[] { ornek, baska, benzer }) File.Delete(d);
        Directory.Delete(kok);

        // Silme: içindekilerle (hevc.mp4, x265.stats), yoksa sessiz.
        var klasor = Path.Combine(Path.GetTempPath(), "relios-birim-ara-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(klasor);
        File.WriteAllText(Path.Combine(klasor, "hevc.mp4"), "x");
        File.WriteAllText(Path.Combine(klasor, "x265.stats"), "x");
        Exporter.AraKlasoruSil(klasor).GetAwaiter().GetResult();
        Kontrol("Ara klasör içindekilerle silindi", "False", Directory.Exists(klasor).ToString());
        Exporter.AraKlasoruSil(klasor).GetAwaiter().GetResult();
        Kontrol("Olmayan klasörü silmek sessiz", "False", Directory.Exists(klasor).ToString());

        // Boş alan: HEVC'de görüntü ara dosyada da durur (TikTok varsayılanı 60 sn: 6000 kb/s × 60 = 45 000 000 bayt).
        var m = new MediaInfo(1080, 1920, 1, 1, 0, 60, true, 60, "bt709", "bt709", "tv");
        var alanAyari = Varsayilanlar.TikTok();
        alanAyari.Video.X265.MaksBitHizi = null;
        var sessiz = new SesSecimi(SesSecimTuru.Yok);
        var dortK = new MediaInfo(3840, 2160, 1, 1, 0, 60, true, 60, "bt709", "bt709", "tv");
        Kontrol("Sınırsız 4K60 için ara dosya dahil yalnız alan uyarısı", "True 0 746496000",
            $"{BoyutTahmini.Hesapla(alanAyari, dortK, sessiz) == null} {BoyutTahmini.EnAz(alanAyari, dortK, sessiz)} {BoyutTahmini.DusukAlanEsigi(alanAyari, dortK, sessiz)}");
        Kontrol("Görüntünün tahmini boyutu (TikTok x265, 60 sn)", "45000000",
            BoyutTahmini.GoruntuBayti(Varsayilanlar.TikTok(), m)?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "yok");
        var hedef = Varsayilanlar.TikTok();
        hedef.Video.HedefMb = 50;
        Kontrol("Hedef boyutta görüntü en çok hedef kadar", "50000000",
            BoyutTahmini.GoruntuBayti(hedef, m)?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "yok");
        var sinirsiz = Varsayilanlar.TikTok();
        sinirsiz.Video.X265.MaksBitHizi = null;
        sinirsiz.Video.X265.Tampon = null;
        Kontrol("Boyutu bilinmeyen görüntü (x265 CRF, üst sınır yok)", "yok",
            BoyutTahmini.GoruntuBayti(sinirsiz, m)?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "yok");
    }
}
