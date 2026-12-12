# Relios Export 0.24.0 — düzeltme isteği (Claude → Codex)

12 Aralık 2026. Kullanıcının onayı (12:19): **"Tamam hepsini codex'e söyle çözsün"**. Aşağıdaki bulguların hepsini Codex (GPT-6.3 Astra) düzeltir.
Sıra: **önce düzeltme, sonra yeni commit'te tek seferlik PC kabul testi** (`notlar/PC_TEST_0240.md`). PC testine henüz başlama.

Kaynaklar:
- C = Claude'un kod incelemesi (H1–H6).
- X = Codex'in danışması (`KÖK\work\test-0240\danisma-0240-astra.md`; F0, F2, F6).
- F = Fable'ın notları (`fable/notlar` 6ccfc85, `FABLE_NOTLAR.md` bölüm 5; B1–B11, 5.5).

Satır numaraları `claude/export-0.24.0` @ `a1b222aa46e49b44543804d2f93ea82670318c02` dosyalarına göre.

## Kurallar

1. **Dal ve commit'ler**
   - Taban a1b222a; kendi dalın `codex/export-0.24.0-duzeltme`. `claude/*` dallarına push etme.
   - Konu başına küçük commit; mesaj `0.24.0 (ara): …` ile başlar.
   - Sürüm 0.24.0 kalır (henüz kullanıcıya verilmedi). `ffmpeg-build/` altına dokunma (FFmpeg yeniden derlenir).
2. **Varsayılan değerler değişmez** (TikTok x265 slow / CRF 24 / 6000 / 12000 / ileri bakış 60 …, Instagram, YouTube).
   - Varsayılan yolun davranışını değiştiren bir tasarım seçimi gerekirse **önce görüşünü yaz, kodlama**; Claude kullanıcıya sorar. Böyle işaretli maddeler: 1-b, 9-d, 20.
3. **Kalıcı kurallar**
   - Program tamamen çevrimdışı.
   - Arayüzde başka program adı geçmez.
   - Video / ses dili `eng`.
   - Ayar dosyası eski sürümlerle uyumlu kalır: yeni alan null'da yazılmaz; 0.16.1 / 0.23.9 okuyabilir.
   - XviD4PSP'ye ve ayarlarına dokunma.
4. **Her düzeltmede doğrulama**
   - Birim kontrol: `tools/ReliosExport.Smoke`, `--birim-kontrol`.
   - Gerekiyorsa: uçtan uca / arayüz taraması / ffmpeg-dogrula / kombinasyon beklentileri.
   - Python eşleri C# ile aynı sonucu vermeli (`tools/kare_izgarasi.py` ↔ `KareIzgarasi.cs`).
   - Testi geçirmek için değil, doğru davranışı kanıtlayarak.
5. **Bitince sohbete:**
   - commit listesi;
   - her madde için ne yaptın ve neden (ya da neden yapmadın);
   - yerel test sonuçları (birim kontrol sayısı, varsa PC denemeleri).
   - Claude inceler, GitHub'da üç iş akışını (app-build, ffmpeg-dogrula, kombinasyon) çalıştırır ve birleştirir. Sonra PC testi.
   - Codex'in sözleri bilgi olarak doğrulanır.

## Bulgular

### Ayar geçişi ve yarım liste

**2. B2 (F, orta) · İşaret her eski sürümü kabul ediyor.**
- Yerler: `KuyrukGecisi.cs:43-51, 57-75`, `KuyrukKaydi.cs:24`, `AppSettings.cs:215-221, 237-241, 263-268`.
- Sorun: işaret 1–14 her sürümü kabul ediyor; tamamlarken profil o sürümden baştan yükseltiliyor (< 4: TikTok fabrikaya döner, < 6: MOV, < 10: eşitleme açılır). Kullanıcının liste bittikten sonra yaptığı değişiklikler kaybolur.
- Öneri: işareti yalnız 14 için kabul et ya da tamamlamada yalnız sürüm 15 adımını uygula.

**3. B3 (F) · Bilerek seçilen eski ayar geri alınıyor.**
- Yer: `KuyrukGecisi.cs:62-71`.
- Sorun: eski liste bitince bilerek yüklenen "TikTok x264 (önceki)" sonraki açılışta sessizce x265'e dönüyor.
- Öneri: liste bittikten sonra kullanıcı ön ayar yüklerse, Varsayılana / Fabrika ayarına dönerse ya da profili elle değiştirirse işaret silinsin; kullanıcının seçimi kalsın.

**4. B4 (F, düşük) · İşaret kaybolabiliyor ya da geçiş hiç olmuyor.**
- Yerler: `MainWindow.Kuyruk.cs:83, 157-158`, `MainWindow.xaml.cs:364, 748-761`.
- (a) `ayarlar.json` yazılamazken uygulama sonlanırsa işaret kaybolur.
- (b) Listede hep bekleyen satır varsa geçiş hiç olmaz.
- Sağlam bir çözüm öner ve uygula; olmuyorsa gerekçesini yaz.

**19. F 5.5-1 · Okunamayan dosyanın yedeği her seferinde üzerine yazılıyor.**
- Yerler: `AppSettings.cs:404` (`ayarlar.okunamayan.json`), `KuyrukKaydi.cs:59` (`yarim-liste.okunamayan.json`).
- Sorun: ikinci bozuk açılış ilk yedeği siler; o yedekte kullanıcının gerçek ayarları olabilir.
- Öneri: benzersiz adla sakla (tarih ekli, en çok N adet, en eskisi silinir).

### HEVC ara klasörü ve süreçler

**5. B5 = X-F2 · Tam 255'te klasör adı 256 oluyor.**
- Yerler: `FfmpegRunner.cs:242-247, 1048`.
- Sorun: `YarimDosyaAdi` GUID'li ada yalnız 255'i aşınca geçiyor. Tam 255 birimlik yarım addan 256 birimlik `…part-hevc` klasörü çıkıyor (TikTok + `.mov`'da kaynak gövdesi 229–231 karakter).
- Öneri: eşik ara klasör adını da kapsasın.

**6. B6 (F) + C-H4 / F4'ün kalanı · Hazırlık `try` dışında.**
- Yer: `FfmpegRunner.cs:851-868` (`try` 873'te).
- Sorun: ara klasörün oluşturulması ve ilk silinmesi `try` dışında. Hata günlüğe yazılmaz; uzun ses ölçümü ve denemeler boşa gider.
- Öneri: oluşturmayı ölçümden önce dene. Dosyaya izin verip klasöre vermeyen ACL'de Türkçe ileti + günlük.

**7. B7 (F) · Silinemeyen ara klasör sessizce kalıyor.**
- Yerler: `FfmpegRunner.cs:1054-1068, 171`.
- Sorun: başka süreçte açık `hevc.mp4` yüzünden silinemeyen ara klasör sessizce kalıyor.
- Öneri: satıra / günlüğe kısa Türkçe not (yol). Sonraki açılışta temizlik: 13. madde.

**8. B8 + X-F6 · İşlem numarasına bağlı ad.**
- Yerler: `FfmpegRunner.cs:855-874, 862-866`.
- Sorun: ad işlem numarasına bağlı ve iş başında aynı adlı klasör özyinelemeli siliniyor. Öksüz `hevc.exe` aynı ada yazıyor olabilir; yabancı içerik silinebilir.
- Öneri: ara klasör adına işe özel benzersiz kısa ek. Program yalnız kendi oluşturduğu klasörü siler.

**11. C-H2 = F2 · Uzun yol + x265 iki geçiş.**
- Sorun: `x265.stats*` artık çıktının yanındaki ara klasörde. `x265_fopen` (`_wfopen`) `\\?\` eklemiyor; en uzun ad `x265.stats.cutree.temp`. Çıktının tam yolu ~221–223 karakterden uzunsa iki geçiş açılmaz (`VideoCiktisi.cs:132-145`).
- Öneri: istatistik dosyaları (küçük) `%TEMP%`'te işe özel klasörde; `hevc.mp4` çıktının yanında kalsın. `hevc.mp4`'ün uzun yolu (FFmpeg dosya protokolü) PC'de doğrulanacak.

**12. C-H3 = F3 · Job Object yok.**
- Sorun: uygulama zorla kapanınca `ffmpeg.exe` / `hevc.exe` öksüz kalıyor.
  - HEVC aşamasında boru uygulamanın içinden geçiyor (`VideoCiktisi.cs:180-190`, `FfmpegRunner.cs:150-156`): `hevc.exe` geçerli görünen yarım bir `hevc.mp4` bırakabilir.
  - H.264'te ve son birleştirmede öksüz `ffmpeg.exe` sonuna kadar sürer.
- Öneri: bütün motor süreçleri `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE` iş nesnesinde; ağ / yönetici gerektirmez.

**13. F3 devamı · Açılışta kalıntı temizliği.**
- Kural: yalnız programın kendi ad biçimindeki ara klasörler / yarım dosyalar silinir; sahibi olan işlem ölü ve içinde yalnız `hevc.mp4` / `x265.stats*` varsa.
- **`*.part*` kalıbıyla asla silme**: İndirilenler'de Firefox'un yarım indirmeleri `.part`.
- Hangi klasörlere bakılacağını öner: son kayıt yeri + yarım listedeki çıktı klasörleri.

**15. C-H5 = F5 · Büyüyen kaynak.**
- Öneri: dışa aktarmanın başında ve sonunda kaynağın boyutunu ve değişme zamanını karşılaştır. Değiştiyse satırda uyarı + günlük; çıktı yine doğrulanır.

### Kare hızı ve x265

**1. B1 (F, orta) · x265 bit hızı kipleri + değişken kare hızı.**
- Yerler: `HevcSecenekleri.cs:16-19, 190`, `VideoCiktisi.cs:133`.
- Sorun: `fps=` tipik hız. Gerçek ortalama = istenen × ortalama fps / tipik (Fable, yerel: 10 sn 30 + 2 sn 120 fps, 1000 kb/s → 1532).
- **a:** bit hızı hedefli kiplerde (Bit hızı, İki geçiş, CBR, Hedef MB) ortalama kare hızı (kare sayısı / süre); CRF'de tipik kalır. Uygula.
- **b (görüş, kodlama):** CRF + en yüksek bit hızında (TikTok) anlık 1 sn tepeleri ≈ 6000 × anlık fps / tipik olabilir. Ne yapılmalı?

**9. B9 (F) · `TipikKareHizi` sınır durumları.**
- Yer: `KareIzgarasi.cs:183-261`.
- **a:** paket ≠ kare: PAFF alan paketleri, VP8 görünmeyen alt-ref, telecine. Bayrak / süre ya da çözülen kareyle düzelt.
- **b:** 16 kareden kısa klipte tek uzun boşluk sonucu belirliyor (→ 1/1).
- **c:** bölüm sınırındaki pencere ortanca olabiliyor (960/23).
- **d (görüş, kodlama):** kare çoğunluğu ↔ süre çoğunluğu: 3 sn 30 + 3 sn 120 → 120/1, yavaş bölüm kalite kaybeder. Varsayılan yolu etkiler.
- Python eşi + birim kontrol.

**10. C-H1 = F1 · Milisaniye tabanında NTSC ayrımı kayıyor.**
- Sorun: ms tabanlı değişken kare hızlı kaynakta: 30 → 30000/1001, 59,94 → 60/1, 120 → 120000/1001 (Fable: 48 → 48000/1001, 144 → 1000/7, 240 → 8000/33).
- Öneri: standart hıza yaklaştırmayı ms yuvarlamasına dayanıklı yap (daha uzun pencere / en yakın standart hız). Python eşi + birim kontrol.

**16. B10 = C-H6 · Gereksiz kare zamanı taraması.**
- Sorun: değişken kare hızlı kaynakta tarama her kodlayıcıda yapılıyor; sonuç yalnız x265'te kullanılıyor (`MediaProbe.cs:616-629`).
- Öneri: taramayı yalnız sonucu kullanan yolda yap; x264 / NVENC / HEVC NVENC'te 0.23.9 gibi.

### Diğer

**14.** 6. maddeyle birleşti.

**17. B11 (F) · Tahmin yokken boş alan uyarısı da yok.**
- Yerler: `OnKontrol.cs:62-71`, `BoyutTahmini.cs:129-131`.
- Sorun: tahmin olmayan durumlarda (4K60, sınırsız CRF, HEVC NVENC) ara dosya + çıktı için uyarı çıkmıyor.
- Öneri: yanlış ret olmadan makul bir uyarı. Kesin alt sınır kuralı aynen kalır.

**18. X-F0 · video405'te aralıklı "Bellek yetmedi".**
- Durum: x264 1080×1080, Baseline, seviye 1.1, QP 51, kısıtlı intra, `v03_vp9_sd_etiketsiz.webm`; CI'da son 4 koşunun 2'sinde, yeniden denemede geçiyor.
- İstenen: PC'de yeniden üret, nedeni kanıtla (x264 `malloc` mı, programın tanıması / `X264Duzelt` mi, paralellik mi). Program hatasıysa düzelt.

**20. (Görüş, kodlama) · "En çok 10 sn" anahtar kare sözü değişken kare hızında kesin değil.**
- Neden: aralık, ortalama kare hızından kare sayısı olarak veriliyor.
- Soru: zamana bağlı anahtar kare (ör. `-force_key_frames`) gerekli ve güvenli mi? Varsayılan komutu etkiler.

## Bilinen ve düzeltilmeyecek

- NVENC'e (H.264 / HEVC) değişken kare hızlı kaynakta FFmpeg'in tahmini kare hızı gider. Komut satırından düzeltme yolu yok; RTX'te ölçülür.
- x264 / x265 üst sınır + çok iş parçacığında aynı videonun iki kodlaması birkaç yüz bayt farklı olabilir.
