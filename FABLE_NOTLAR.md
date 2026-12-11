# FABLE_NOTLAR

11 Aralık 2026. İncelenen kod: `codex/export-0.23.8` @ 0d831b2 (ürün b89ea9f); karşılaştırma tabanı `main` (0.17.1). Kod değiştirilmedi; bu dalda yalnızca bu dosya var.

## Özet

**1. iş — karar**

- CLAUDE.md'deki ölçüt ("her kare r_frame_rate ızgarasından < 0,5 kare saparsa CFR, değilse passthrough") doğru da değil, eksiksiz de değil. En yakın ızgara noktasına uzaklık tanım gereği en çok 0,5 karedir; ölçüt hiçbir kaynağı ayırmaz. Hedef de "CFR" olmamalı: `-fps_mode cfr` geç başlayan görüntünün başını ve kare boşluklarını çoğaltır.
- Daha iyi ölçüt var: Opus'un v3'ü (VFR = `DegiskenKareHizi` ya da round(x) kesin artan değil → passthrough; diğerleri 0.17.1 komutu, çok geçişte `-fps_mode vfr`). Yapıca doğru buluyorum; **beş ekle** kabul (bölüm 1.3): tek geçişte de `-fps_mode vfr` açık yazılsın; Sabit kare hızında da çok geçişte `cfr` yerine `vfr`; çakışmasız ama ızgara dışı VFR için karar; yarım kare fazı bilinen sınır; tarama ayrıntıları.
- Sabit kaynakta çıktının 0.17.1 ile bit bit aynı kalması **garanti değil**; yalnızca CI'da iki exe'nin akış özeti karşılaştırılarak kanıtlanabilir (bölüm 1.5).

**2. iş — en önemli bulgular** (tam liste bölüm 2)

1. `MediaProbe.cs:584-586` — mkvmerge'in göreli DURATION etiketi + geç başlayan görüntü → süre kısa okunur → `VideoCiktisi.cs:190` biten çıktıyı siler. Doğrulandı (okuma + etiket yamalı örnek).
2. `ArgsBuilder.cs:352-356` — Sabit kare hızı + çok geçiş + geç başlayan görüntü → `cfr` başı çoğaltır → aynı denetim çıktıyı siler. Ölçüldü (6.1.1).
3. `MainWindow.Kuyruk.cs:102-155`, `KuyrukKaydi.cs:20-25` — yarım kalan liste yüklenirken iç ayarlar doğrulanmıyor, yakalama yok → bozuk kayıtta program kapanır.
4. `MediaProbe.cs:330` — `DegiskenKareHizi` VFR MKV'yi görmüyor (ortalama = r). Ölçüldü.

**Sınama düzeyi**

- **[6.1.1]** = benim ölçümüm: FFmpeg 6.1.1 (Ubuntu), libx264, MOV çıktı. Program 9.0.3 kullanıyor; 9.0.3'ün kaynağına ve ikilisine bu ortamdan erişemedim (ffmpeg.org kapalı, başka yerden almadım).
- **[9.0.3-Opus]** = Opus'un kanalda aktardığı ölçüm; ben doğrulamadım.
- **[okuma]** = koddan çıkarım, çalıştırılmadı. .NET SDK yok: program derlenmedi, komut üretimi okunarak incelendi.
- 9.0.3'te `-fps_mode` verilmeyince MOV / MP4'te VFR kipi seçildiği bilgisi [9.0.3-Opus]. Ben aynı kipi 6.1.1'de `-fps_mode vfr` vererek ölçtüm. 6.1.1'de seçenek verilmezse kip CFR'dir (15 kaynakta `-fps_mode cfr` ile bayt bayt aynı).
- Opus'un taslak kodunu görmedim; yalnızca CLAUDE.md (main 50f4f19) ve kanaldaki tarifini değerlendirdim.

---

## 1. iş — CFR / passthrough ölçütü

x = (PTS − dosya başı) · r, y = (PTS − ilk görüntü PTS'si) · r, kare cinsinden.

### 1.1 Ölçümler [6.1.1]

Sütunlar: 0.23.8 komutu (`-fps_mode:v passthrough -enc_time_base:v filter`), VFR kipi (`-fps_mode vfr`), CFR kipi (`-fps_mode cfr`).

| Kaynak | Özellik | passthrough + filter | vfr | cfr |
|---|---|---|---|---|
| cfr60.mkv | 60 fps, ms damga | 120 kare, taban 1/16000, süre 272 × 79 + 256 × 40 (Variable) | 120, hepsi 256 | 120, hepsi 256 |
| hedef-12sn.mkv | 30 fps, ms damga | 360, süre 528 / 544 karışık | 360, hepsi 512 | 360, hepsi 512 |
| gec-cfr.mkv | görüntü 0,5 sn geç | 30, baş 0,5 | 30, baş 0,5 | **45, baş 0** |
| goruntu-500ms-gec.mov | görüntü 0,5 sn geç | 60, baş 0,5 | 60, baş 0,5 | **75, baş 0** |
| bosluk1.mkv | sabit, 1 kare eksik | 100 | 100, boşluk korunur | **101** (çoğaltma) |
| vfr-30-60.mp4 | gerçek VFR (r 60, ort. 40) | 120 | 120 (v3'te passthrough'a gider) | **180** |
| gec-vfr.mkv | gerçek VFR, r = ortalama | 108 | **86 / 108** | çoğaltır / atar |
| vfr-mkv.mkv | gerçek VFR, r = ortalama | 108 | **85 / 108** | çoğaltır / atar |
| bekle.mkv | gerçek VFR, r = ortalama | 30 | **17 / 30** | çoğaltır / atar |
| titrek047.mkv | tek karelerde +0,467 kare | gerçek zaman | 120 / 120, hepsi 256 (0,48 kare kayma) | — |
| seyrek-duz.mkv | r 15, tek kareler 30 ms geç, çakışma yok | gerçek zaman | 60 / 60, hepsi 1024 (30 ms kayma) | — |
| faz24aac.mkv | 24 fps + AAC; görüntü 21 ms = 0,504 kare geç | 72, süre 672 / 656 karışık | 72, hepsi 512, +0,48 kare kayık | — |

- Gerileme yeniden üretildi: sabit ms damgalı MKV'de 0.23.8 komutu Variable süre veriyor (ilk iki satır). Opus aynı sonucu 9.0.3'te bildiriyor ([256, 272]).
- VFR kipi 95 kaynakta ölçüldü. **round(x) kesin artan olan her kaynakta hiç kare atılmadı ve her kare round(x)'e oturdu.** Tek istisna r'si anlamsız (90000 gibi) kaynaklar; onlar `DegiskenKareHizi` ile zaten passthrough'a gidiyor.
- Opus'un 9.0.3 sayılarıyla örtüşenler: gec-vfr 86 / 108, vfr-mkv 85 / 108, bekle 17 / 30, gec-cfr 30 / 30 baş 0,5, goruntu-500ms-gec 60 / 60 baş 0,5, titrek047 120 / 120, hedef-12sn 360. **Örtüşmeyen:** 09_degisken_kare_hizi — benim ürettiğim örnekte 192 / 192, Opus'ta 187 / 192. Fark açıklanmadı (örnek ya da sürüm). Kaynak iki ölçümde de passthrough'a gittiği için kararı etkilemez.
- CFR kipi kuralı (57 ölçümün 56'sına uyan model): fark 1,1 kareyi aşınca çoğaltır, −1,1'in altında atar; görüntü dosya başından ≥ 0,5 kare geç başlarsa ilk kareyi çoğaltır (mkv-aac / bkare.mkv 90 → 91).
- B-kareli ve düzenleme listeli kaynaklar ayrı bir davranış göstermedi; karar sunum sırasındaki kare zamanına bakıyor.

### 1.2 Opus'un sorularına yanıtlar

- **(iii) eşiği (en büyük sapma ≤ 0,25) gerekli mi?** Kare atma / çoğaltma için gerekmez (yukarıdaki 95 kaynak). Zamanlama sadakati için ayrı bir karar gerekir: 1.3 madde 3.
- **Geç başlayan görüntü:** VFR kipinde korunuyor; baş ızgaraya yuvarlanır (en çok yarım kare). CFR kipinde baş çoğaltılır.
- **Çok geçiş:** `vfr / vfr` ile iki geçiş 8 kaynağın hepsinde aynı kare sayısını verdi, x264 istatistik uyarısı yok. Boşluksuz ve geç başlamayan kaynakta (hedef-12sn 360, cfr60 120, v01 mp4 30) görüntü paketleri `cfr / cfr` ile aynı (framemd5). Geç başlayan / boşluklu kaynakta bilerek farklı (cfr çoğaltıyordu). Seçenek verilmeyen çok geçiş 6.1.1'de kare sayısı tutmadı ve takıldı; her geçişte açık kip şart.
- **setts (`SonKareZamani`, ArgsBuilder.cs:393-402):** VFR kipinde setts'li ve setts'siz çıktı aynı (hedef-12sn, cfr60, gec-cfr, goruntu-500ms-gec, bosluk1, uzunson); hata yok.
- **MKV DURATION / mkvmerge:** doğrulandı, bölüm 2 madde 1.

### 1.3 v3'e ekler ve itirazlar

1. **Tek geçişte de `-fps_mode vfr` açık yazılsın.** Seçenek verilmeyince kip FFmpeg sürümüne bağlı: [6.1.1] CFR, [9.0.3-Opus] VFR. Açık yazılırsa bir sonraki FFmpeg güncellemesi davranışı sessizce değiştiremez. Opus "seçenek yok ≡ vfr, MOV'da bit bit aynı, 5 kaynak" ölçmüş [9.0.3-Opus]; CI'da akış özetiyle bir kez daha kanıtlanması yeter.
2. **Sabit kare hızında da çok geçişte `cfr` kalmamalı.** [6.1.1] gec-cfr.mkv, `-vf fps=30`, iki geçiş: `cfr` → 45 kare, baş 0, süre 1,5 sn; `vfr` → 30 kare, baş 0,5, süre 1,0 sn, iki geçiş aynı. `cfr`'de `Dogrula` çıktıyı siler (bölüm 2 madde 2). `fps` süzgeci ızgarayı zaten kurduğu için `vfr` kipi kare atmaz.
3. **Çakışmasız ama ızgara dışı VFR.** MKV'de ortalama = r olduğu için `DegiskenKareHizi` bunları görmez; çakışma da yoksa v3 bunları 0.17.1 yoluna gönderir ve damgalar ızgaraya çekilir: seyrek-duz.mkv 30 ms (0,455 kare), j0.45.mkv ±0,46 kare, titrek047.mkv 0,48 kare [6.1.1]. Kare kaybı yok; ama 0.23.5'in giderdiği "yuvarlama" bu alt kümede geri gelir. Önerim: tarama zaten yapıldığı için ek koşul — e = y − round(y) sapmalarının yayılımı (en büyük − en küçük) 0,5 kareyi aşarsa passthrough. ms damgalı gerçek sabit kaynak 480 fps'e kadar geçer (yayılım ≈ 1 ms · r). Eşik x'e göre konmamalı: sesi önce başlayan sabit kaynakta faz meşru olarak 0,26-0,28 kare (mkv-aac / bkare.mkv). Kullanıcı kararı: titrek047 gibi kaynak "sabit" mi sayılsın?
4. **Yarım kare fazı (bilinen sınır).** Sabit kaynak dosya başından yaklaşık yarım kare kayık başlarsa round(x) çakışır ve kaynak passthrough'ta kalır, çıktı yine Variable olur. Örnek: FFmpeg'in yazdığı 24 fps + 48 kHz AAC MKV (görüntü 21 ms geç; x = 0,50 / 1,51 / 2,50 …) [6.1.1: faz24aac, faz05]. Ya bilinen sınır olarak yazılsın ya da sonra giderilsin (damgaları ilk kareye göre ızgaraya oturtup passthrough vermek denendi, çalışıyor [6.1.1]).
5. **Tarama ayrıntıları** (tarifte göremediklerim):
   - `discard` bayraklı paketler (MP4 düzenleme listesi) sayılmamalı; `packet=pts` yanında `flags` okunmalı.
   - Alan kodlamalı (PAFF) kaynakta kare başına iki paket olur → passthrough sayılmalı.
   - Tam yarıma pay: FFmpeg x'i kayan noktayla ve sınırlı kesirle hesaplayıp yarımı yukarı itiyor. Yarıma 1/1024 kareden yakın kare de çakışma sayılsın. (6.1 kaynağından hatırladığım kural; 9.0.3'te doğrulamadım.)
   - Büyük MKV'de tarama bütün dosyayı okur. Zaman aşımıyla sessizce yol değiştirmesin (aynı dosya her seferinde aynı yola gitmeli); ilerleme ve iptal olsun.
6. **HEVC yolu** (`VideoCiktisi.cs:121, 140`, hep passthrough): ms damgalı sabit kaynakta aynı Variable süreler orada da var. Kural taşınırsa kodlayıcı tek akışlı NUT borusu okuduğu için "dosya başı" ilk görüntü karesidir; x değil y kullanılmalı.
7. **Testler:** `tools/h264_kare_zamanlari.py:26, 69` `-fps_mode:v passthrough` bekliyor (tarifte güncelleneceği yazıyor). CI'ya eklenmesini önerdiğim örnekler: geç başlayan + Sabit + iki geçiş; yarım kare fazı; çakışmasız ızgara dışı VFR; göreli DURATION etiketli MKV (1.6).

Tarifte doğru bulduklarım: PTS'siz paket / okunamama / kare hızı yok → passthrough; Int128 tam sayı hesabı; tam orta = çakışma; NVENC seviye hesabının `KaynakZamaniKorunur`'a bakması (`ArgsBuilder.cs:1374`).

### 1.4 Hangi sonuç hangi sürüme dayanıyor

| Sonuç | Dayanak |
|---|---|
| 0.23.8 komutu sabit MKV'de Variable süre verir | [6.1.1] + [9.0.3-Opus] |
| Seçenek yokken MOV / MP4 kipi | [6.1.1] CFR; [9.0.3-Opus] VFR |
| round(x) kesin artansa VFR kipi kare atmaz | [6.1.1] 95 kaynak; [9.0.3-Opus] 43 kaynak |
| CFR kipi geç başlayanı / boşluğu çoğaltır | [6.1.1]; gec-cfr 45 ve goruntu-500ms-gec 75 için [9.0.3-Opus] aynı |
| Çok geçişte vfr ≡ cfr (boşluksuz kaynak) | [6.1.1] 3 kaynak; [9.0.3-Opus] 3 kaynak |
| setts zararsız | [6.1.1]; [9.0.3-Opus] |
| Sabit + iki geçiş + geç başlayan → 45 kare | yalnızca [6.1.1] |
| Izgara dışı VFR'nin ızgaraya çekilmesi, yarım kare fazı | yalnızca [6.1.1] |

### 1.5 0.17.1 ile bit bit aynılık

Garanti değil. Kare hızı seçenekleri eşitlense bile 0.23.8 komutu 0.17.1'den farklı [okuma]: MKV kaynakta son geçişe `-bsf:v setts` ekleniyor (`ArgsBuilder.cs:393-402`), görüntü eşlemesi `-map 0:V:0` (`:333`), ölçek / kırpma / renk aşamaları ve x264 parametre yazımı değişti. Ölçebildiğim kadarı [6.1.1]: setts görüntü paketlerini değiştirmiyor; boşluksuz kaynakta `vfr` ve `cfr` aynı paketleri veriyor. Diğer farkların baytı değiştirip değiştirmediğini okuyarak kanıtlayamam.

Garanti için tek yol: CI'da 0.17.1 exe ile düzeltilmiş exe'yi aynı kaynaklarda 9.0.3'le çalıştırıp görüntü akışı özetini (framemd5 / streamhash) karşılaştırmak. Geç başlayan ya da boşluklu kaynakta çok geçiş bilerek farklı çıkar.

### 1.6 Örnek tarifleri (CI için)

- faz24aac: 24 fps, 72 kare, ms tabanlı MKV + AAC 48 kHz ses (FFmpeg MKV yazıcısı görüntüyü 21 ms kaydırır).
- seyrek-duz: r 15, 60 kare, kare zamanı N/15 + 0,030 · (N mod 2), ms tabanlı MKV + PCM.
- titrek047: kare zamanı N/60 + (0,467/60) · (N mod 2), 120 kare, ms tabanlı MKV + PCM.
- Göreli DURATION: gec-cfr.mkv'nin görüntü izindeki `DURATION` etiketi 00:00:01.500 → 00:00:01.000 yapılır (gerçek mkvmerge dosyası daha iyi olur).
- Geç başlayan + Sabit: gec-cfr.mkv, Sabit 30, hedef MB (iki geçiş).

---

## 2. iş — Codex değişikliklerinde hata / kararlılık riski (tek liste, önem sırasıyla)

CLAUDE.md'de zaten yazılı olanlar yeni bulgu sayılmadı; listenin sonunda karşılaştırıldı.

**Yüksek**

1. **Göreli DURATION etiketi → biten çıktı silinir.** `MediaProbe.cs:584-586` etiketten `start_time` çıkarıyor (yorum: "DURATION zaman çizgisindeki bitiştir"). FFmpeg'in yazdığı MKV'de doğru (gec-cfr.mkv: baş 0,5, etiket 1,5 → süre 1,0). mkvmerge / mkvpropedit ise izin kendi süresini yazar (son bitiş − ilk baş; MKVToolNix yazarının açıklaması). Etiketi 1,0'a yamalanmış kopyada kodun hesabı: `VideoSuresi` 0,5 (gerçek 1,0), `VideoSunumSonu` 1,0 (gerçek 1,5). Sonuçlar [okuma]:
   - `VideoCiktisi.cs:190`: |0,5 − 1,0| > max(0,35; 2/fps) → "video süresi" → `FfmpegRunner.cs:837` istisna, `:850` çıktı silinir.
   - `MediaProbe.cs:510`: son kare `VideoSunumSonu`'ndan büyük → `SonKareZamani` hiç atanmaz.
   - `ArgsBuilder.cs:178`: aynı adlı ses dosyası erken kesilir. `FfmpegRunner.cs:894` kare sayısı ve hedef MB bütçesi kısa süreyle hesaplanır.
   - Koşul: mkvmerge ile yazılmış MKV ve görüntü `start_time` > max(0,35 sn; 2/fps). Daha küçük gecikmede çıktı silinmez, son karenin süresi `start_time` kadar kısalır.
   - Gerçek mkvmerge dosyasıyla sınanmadı (araç yok); etiket yamalı örnekle sınandı.

**Orta**

2. **Sabit kare hızı + çok geçiş + geç başlayan görüntü → çıktı silinir.** `ArgsBuilder.cs:352-356` çok geçişte `-fps_mode cfr` veriyor. [6.1.1] gec-cfr.mkv + `fps=30` + iki geçiş: 45 kare, süre 1,5 sn (kaynak 1,0) → `VideoCiktisi.cs:190` farkı 0,5 sn görür → çıktı silinir. Koşul: görüntü ≥ 0,35 sn geç başlıyor. CFR çoğaltmasını Opus 9.0.3'te de ölçmüş (süzgeçsiz). v3 tarifindeki "Sabit'te cfr değişmez" bu hatayı korur.
3. **Yarım kalan liste yüklenirken program kapanır.** [okuma] `KuyrukKaydi.cs:20-25` iç içe `Ayarlar`'ın yalnızca `Surum`'ünü denetliyor. `MainWindow.Kuyruk.cs:102-155` (`KuyruguYukle`) yalnızca `try / finally`, yakalama yok: `:117` `ProfilEkle` ad geçersizse `ArgumentException`, `:121` `.First` sekme yoksa `InvalidOperationException`, `:125` `OnAyariYukle` eksik alanlı ayarla null başvurusu atabilir. İstisna `App.xaml.cs:703-708`'e düşer: hata raporu gösterilir ve program kapanır. Kayıt dosyası yerinde kaldığı için sonraki açılışta aynı düğme yine kapatır.
4. **`DegiskenKareHizi` VFR MKV'yi görmüyor.** `MediaProbe.cs:330` ortalama ile r'yi karşılaştırıyor; MKV'de ffprobe ikisini eşit veriyor (gec-vfr, vfr-mkv: 11714/323; bekle: 900/59) [6.1.1 ffprobe; Opus aynı değerleri bildiriyor]. Etkisi: `ArgsBuilder.cs:1374` NVENC seviyesi VFR MKV'de nominal hızla hesaplanır. v3 taraması (`KaynakZamaniKorunur`) bunu kapatır.
5. **Özel profil yüklemesi eksik doğrulanıyor.** [okuma] `OzelProfiller.cs:30-35` `Varsayilan`'ı, `Temel`'in tanımlı olmasını ve ad uzunluğunu denetlemiyor. `:147` `KendiVarsayilani(p)?.Ayarlar.Kopya()` — `Varsayilan` var ama `Ayarlar`'ı null ise null başvurusu. Çok uzun ad `FfmpegRunner.cs:221-223`'te (`govde[..uzunluk]`) hata verir. `:42` geçersiz karakterler `_` yapıldığı için iki farklı ad aynı dosya son ekine düşebilir. Hepsi elle değişmiş ya da bozuk ayar dosyası gerektirir; son ek çakışması hariç.
6. **Hedef MB taşmasında tek yeniden deneme.** [okuma] `FfmpegRunner.cs:370-374`: ikinci kodlama da hedefi aşarsa iş iki tam kodlamadan sonra başarısız biter, çıktı kalmaz.

**Düşük**

7. `MainWindow.Kuyruk.cs:58-65, 70, 87-98` — yarım kalan liste okunamazsa ya da silinemezse `_kuyrukKarariBekliyor` açık kalır ve `:70` bu sırada hiçbir şey kaydetmez. `KuyrukKaydi.cs:48-52` yalnızca `DirectoryNotFoundException` yakalıyor. Kullanıcı bildirimi kapatmadan çalışırsa yeni liste kaydedilmez. [okuma]
8. `AppSettings.cs:396-400` — ayar dosyası geçici dosyaya yazılıp diske boşaltılmadan `File.Move` ediliyor. Elektrik kesintisinde boş dosya kalabilir → program fabrika ayarlarıyla açılır, özel profiller görünmez (kopya "okunamayan dosya"da kalır, bir sonraki bozulmada üzerine yazılır). [okuma]
9. `ArgsBuilder.cs:914` ve `:1160` — hız kontrolü adı ham `kv[0]` ile karşılaştırılıyor (`:911`'de `ad` küçük harfe çevrilmiş). Ek parametrede `CRF=18` gibi büyük harfli yazım hız kontrolü sayılmaz; kayıpsız / hedef MB mantığı bunu görmez. [okuma]
10. `MediaProbe.cs:513` — `SonKareyiOku` yalnızca `FfmpegHatasi` ve `JsonException` yakalıyor; beklenmeyen JSON biçiminde `InvalidOperationException` dışa aktarmayı başta düşürür. [okuma]
11. `YerelYol.cs:10-15` — yalnızca UNC yolu ve ağ sürücüsü reddediliyor; `subst` ya da klasör bağlantısı (junction) üzerinden ağ hedefi yerel sayılır. [okuma]
12. `OnKontrol.cs:58` — ön kontrol yapay `color` kaynağıyla tek kare deniyor; gerçek kaynağın çözümü ve süzgeç zinciri denenmiyor. `:40-52` boş alan eksikse yalnızca not düşüyor, işi durdurmuyor. Tasarım sınırı. [okuma]

**Doğrulayamadığım şüpheler**

13. Gerçek VFR kaynakta passthrough ile x264 hız kontrolü nominal kare hızını varsayıyor olabilir; hedef MB'de dosya hedefin altında kalır ya da taşıp yeniden denemeye girer. Ölçmedim; 0.17.1'de de aynı olmalı.
14. `FfmpegRunner.cs:150-156, 165-179` — iptalde boru kopyalama görevi beklenmeden çıkılıyor. Görev `IOException` ile biterse `App.xaml.cs:26-30` gereksiz bir hata raporu yazabilir. Yarış durumu; üretemedim.

**CLAUDE.md'de zaten yazılı olanlarla karşılaştırma**

- **`Dogrula` çıktıyı siliyor** (`VideoCiktisi.cs:190`, `FfmpegRunner.cs:850`): Codex'in açıklamasına (amaç başarısız çıktıyı teslim etmemek; ayrı adla saklamak yeter) katılıyorum. Ek gerekçe: denetimin dayandığı kaynak süresi kendisi yanlış olabiliyor (madde 1) ve cfr çoğaltması meşru bir çıktıyı hatalı gösterebiliyor (madde 2). Saklamak iki maddenin zararını da sınırlar.
- **Hedef MB'de VBV en yüksek = tampon = ortalama** (`VideoCiktisi.cs:93-94, 101-102`): Codex "zorunlu değil" diyor; katılıyorum. Kesin sınır zaten bayt denetimi (`:172`) ve %85 yeniden deneme. Kalite etkisini ölçmedim.
- **0.23.5 gerilemesi** (`ArgsBuilder.cs:346-351`): yeniden üretildi [6.1.1], bölüm 1.1.
- **HEVC yolu hep passthrough** (`VideoCiktisi.cs:121, 140`): bölüm 1.3 madde 6.

Baktığım ama hata bulmadığım yerler: `ProfilYedegi.cs`, `Mp4Sunumu.cs`, `HariciSes.cs`, `VideoCiktisi.cs:24-48` (`HedefEkKalite`), `VideoCiktisi.cs:144-167` (boru; kaynak hata verirse iş başarısız sayılıyor).

---

## 3. Sınanamayanlar

- FFmpeg 9.0.3 ile hiçbir ölçüm yapmadım; 9.0.3 kaynağını okumadım.
- Program derlenip çalıştırılmadı; uçtan uca hiçbir dışa aktarma denenmedi.
- Gerçek mkvmerge dosyası, NVENC ve `hevc.exe` yolu denenmedi.
- Arayüz dosyalarından yalnızca `MainWindow.Kuyruk.cs` okundu; `MainWindow.xaml.cs`, `MainWindow.Dosya.cs`, `HevcSecenekleri.cs`, `BoyutTahmini.cs` ve yeni pencereler taranmadı.

---

## 4. 0.23.9 bağımsız inceleme: `claude/export-0.23.9` @ 863700e

11 Aralık 2026, 08:40 (TR). İstenen commit'i (863700e) GitHub'dan okudum. Kod değiştirilmedi; program derlenip çalıştırılmadı.

İnceleme sürerken dala bir commit daha geldi: 1dbb716 (08:24), yalnızca `.github/actions/hevc-motoru/ONAYLI_SHA256` ekliyor. Aşağıdaki her şey 863700e içindir; 1dbb716'nın etkisi 4.4-a'da ayrıca yazılı.

**Dayanak işaretleri**

- **[K]** = kaynak okuma (dal 863700e, dosya:satır).
- **[Ö 6.1.1]** = benim ölçümüm, yerel FFmpeg 6.1.1. Bu bölümde tek ölçüm 4.4-d.
- **[CI]** = GitHub koşusunun sonucu ya da günlüğü (gömülü FFmpeg 9.0.3). Koşuyu ben çalıştırmadım, sonucunu okudum.
- **[B]** = FFmpeg 7.x / 8.0 kaynağından hatırladığım. 9.0.3 değil.
- **[A]** = mesajda aktarılan, doğrulamadım.

**Sınırlar**

- FFmpeg n9.0.3 kaynağını okuyamadım: ffmpeg.org/releases, git.ffmpeg.org ve code.ffmpeg.org bu ortamdan kapalı, başka yerden almadım. 4.1'deki "birebir mi" karşılaştırması bu yüzden [B]'ye ve CI'nın gerçek 9.0.3 kodlamalarına dayanıyor.
- 9.0.3 ile hiçbir ölçüm yapmadım.

**CI durumu (863700e)**

- app-build 48717017005: yeşil. Günlükte birim kontrol 1440 / 0, uçtan uca 142 / 0, arayüz taraması 2084 / 0; kararlilik238, h264_kare_zamanlari ve kararlilik237 adımları geçti [CI].
- ffmpeg-dogrula 48717079864: 08:30'da sürüyordu. 11–21. adımlar yeşil (Birim kontrol, Tum deneme videolari, Kaynak zamani, 0.17.1 ile ayni, Diger ayarlar, ses adımları, iki kopya, HDR → SDR, Tahmini boyut); 22–23 (Onerilen ayarlar, x264 seviye) bitmemişti [CI].
- kombinasyon bu dalda hiç çalışmamış [CI, koşu listesi].
- 1dbb716: app-build 48720485097 kırmızı, ama program yüzünden değil: `kararlilik238` çıktısının yüklenmesi ENOTFOUND verdi, ardından gelen regresyon adımları atlandı (bkz. 4.4-i). Birim kontrol 1440 / 0 ve arayüz taraması 2084 / 0 yine geçti. `ffmpeg-sakla` 48720483719 (hevc işi) yeşil [CI].
- Mesajdaki "app-build 97a3870 yeşil" doğru (48714587417) [CI].

### 4.1 `KareIzgarasi.cs` ve `MediaProbe.KaynakZamaniniOku`

Hata bulmadım. "Birebir" diyemem (9.0.3 kaynağı okunamadı); model [B]'deki vfr koluyla tutarlı ve 9.0.3'ün gerçek kodlamasıyla CI'da doğrulanmış.

- Model: x = (pts + kayma) · tb · r, yuva = round(x), sunum sırasında kesin artan. [B]'deki `video_sync_process` vfr kolunda (delta ≤ −0,6 at; delta > 0,6 ise next_pts = llrint) yuvalar kesin artıyorsa her kare kendi yuvasına oturur, kare atılmaz [K + B, türetme].
- "Kaynak zamani" adımı her deneme videosunda kararı 9.0.3'ün `-fps_mode:v vfr` çıktısıyla karşılaştırıyor ve 863700e'de geçti [CI]. Birim kontrolün 19 yapay zaman çizgisi de geçti (app-build günlüğü, 9909–9928. satırlar) [CI].
- Yarım yuva payı 2^-min(E,12) (`KareIzgarasi.cs:176`), FFmpeg'in 2^-17'lik itmesinden geniş: belirsiz kare "korunur"a gider, güvenli yön [K + B].
- Kare hızı: `av_guess_frame_rate` kuralı uygulanmış. |r − ortalama| > %0,5 zaten "korunur" olduğundan "ortalama < 70 ve r > 210" kolu ızgarada hiç devreye girmez; zararsız [K + B].
- Karar paketlerden veriliyor, FFmpeg çözülen kareleri görüyor. Çözülen kareler paketlerin alt kümesi olduğu sürece güvenli (yuvalar pakette kesin artıyorsa alt kümede de artar). Atılan "D" paketler sayılmıyor (`KareIzgarasi.cs:134`) [K].
- Modellenmeyen tek şey kare süresi: bir boşluktan sonraki karenin süresi 0,1 kareden kısaysa ve kesri [0,5; 0,6 − süre] aralığındaysa FFmpeg yuvayı güncellemez. Sabit kare hızlı kaynakta süre yaklaşık 1 kare olduğundan pratikte oluşmaz; örnekle sınamadım [B, türetme].
- `KesintiliKaplar` listesinin (`KareIzgarasi.cs:48`) 9.0.3'teki AVFMT_TS_DISCONT kaplarının tamamını kapsadığını doğrulayamadım (kaynak okunamadı). Listede olmayan bir kapta zaman geri giderse yine "korunur" (zaman geri gidiyor); ileri sıçrama ise boşluk sayılır [K].
- `KaynakZamaniniOku` (`MediaProbe.cs:616-633`): değişken kare hızında taramadan "korunur"; ffprobe hatası ya da bozuk çıktı "korunur" (güvenli taraf) [K].
- Bütün gerçek kodlamalar `Exporter.ExportAsync`'ten geçiyor ve orada taranıyor (`FfmpegRunner.cs:368-402`; çağıranlar `MainWindow.xaml.cs:1479`, `SahnePenceresi.xaml.cs:154`). Taramasız kodlama yolu bulmadım [K].
- Bilinen sınırlar duruyor: yarım kare fazlı sabit kaynak "korunur" kalır (çıktı Variable); önizleme ve satır tahmini taranmamış kaynakta ızgara komutunu gösterir, gerçek dışa aktarma "korunur" seçebilir (yalnızca gösterim farkı; birim denetimde bilinçli, `BirimKontrolKareZamani.cs:123`) [K].

### 4.2 `ArgsBuilder` / `VideoCiktisi`

Hata bulmadım; kurallar tarif edildiği gibi [K].

- "Korunur": `-fps_mode:v passthrough -enc_time_base:v filter` (`ArgsBuilder.cs:363`). Diğer her durumda bütün geçişlerde `-fps_mode:v vfr` (`ArgsBuilder.cs:367`); cfr kalmamış; Kopyala'da `-fps_mode` yok [K].
- Birim denetimler bunu tek / 2 / 3 geçiş, Sabit kare hızı ve NVENC için ayrı ayrı istiyor (`BirimKontrolKareZamani.cs:115-164`), 863700e'de 0 fark [K + CI].
- HEVC: NUT aşaması ızgarada `-fps_mode vfr`, korunurda `passthrough` + `-enc_time_base filter` (`VideoCiktisi.cs:143-144`); `hevc.exe` `passthrough` + `-enc_time_base demux` (`VideoCiktisi.cs:121`); son birleştirme `-itsoffset VideoBaslangici` (`ArgsBuilder.cs:337`). Zincir tutarlı [K].
- Not, hata değil: ızgarada H.264 çıktının ilk karesi yuvaya (z0 / r), HEVC çıktının ilk karesi kaynağın tam başlangıcına oturur. Aynı kaynakta iki kodlayıcının ses-görüntü farkı yarım kareye kadar ayrışabilir. CI bunu bilerek böyle bekliyor (`tools/kare_izgarasi.py` `zaman_denetimi`) [K].
- HEVC'nin zamanları yalnızca app-build'de (kararlilik237 / 238) sınanıyor; ffmpeg-dogrula `hevc-motoru`'nu kullanmıyor [K].

### 4.3 `BoyutTahmini.EnAz`

Yön doğru, hata bulmadım [K].

- `EnAz` yalnızca WAV sesi sayıyor (`BoyutTahmini.cs:53-61`); ön kontrol yalnızca `enAz > boş alan` ise durduruyor (`OnKontrol.cs:52-58`), tahminin aşması uyarı kalıyor [K].
- Birim denetimler: WAV + CRF 18 240 000; x264 CBR + AAC 0; CBR + `filler=0` + `vbv-maxrate` 0; CBR + WAV 18 240 000 (`BirimKontrolKareZamani.cs:210-233`), 0 fark [K + CI].
- Codex'in bayt ölçümleri (202 008; 237 500; 18 129) [A]: yeniden ölçmedim. 237 500 = 2000 kb/s × 1 sn × %95 hesabıyla tutarlı.
- Düşük: WAV sınırı da her durumda kesin değil. Süre ses izinden, yoksa dosya süresinden geliyor (`BoyutTahmini.cs:65-71`). Başlığı gerçekte olduğundan uzun süre yazan (kesilmiş ya da bozuk) kaynakta alt sınır gerçek çıktıdan büyük olur; boş alan tam o aralıktaysa yanlış "disk dolu" reddi. Etki dar, %5 pay bunu karşılamaz [K].

### 4.4 CI denetimleri

Önce hevc onayı (a–c), sonra karşılaştırma araçları ve adımlar (d–f), sorun görmediklerim (g–h), en sonda koşu kararlılığı ve bilgi (i–j). Her maddenin önemi başında yazılı.

a. **Orta: `hevc-motoru` onayı 863700e'de devrede değil.**
- `.github/actions/hevc-motoru/` altında yalnızca `action.yml` var; `ONAYLI_SHA256` ve `ONAYLI_DERLEME` yok [K, git ls-tree].
- Kayıt yokken akış açık kalıyor: önbellekteki exe denetimsiz kabul ediliyor (`action.yml:35`), yeni derlenen exe'nin özeti yalnızca yazdırılıyor (`action.yml:84-88`) ve exe önbelleğe kaydediliyor (`action.yml:91-96`) [K].
- app-build 48717017005 günlüğü: "Onaylı kayıt yok (ilk onay bekleniyor)", ardından "hevc.exe önbellekten: sha256 6e47486e1b79576242774ef8e2765aa243842b84e919d23c7d38b5081e3e0765" [CI]. Yani "farklıysa durur" henüz geçerli değil.
- Risk: önbellek dala bağlı. main'e birleşince bu önbellek görünmez; kayıt da yoksa `msys2 update: true` ile yeniden derlenir ve sınanan exe yerine denetimsiz yeni bir exe girer.
- Öneri: birleştirmeden önce `ONAYLI_SHA256` = sınanan exe; dalda `ffmpeg-sakla` (hevc) çalıştırılsın; çıkan koşu `ONAYLI_DERLEME`'ye yazılsın. `ffmpeg-sakla`'nın hevc işi kayıt yoksa duruyor (doğru yön) [K].
- **863700e'den sonra (1dbb716):** `ONAYLI_SHA256` eklendi; satır geçerli biçimde ve özeti önbellekteki exe'ninkiyle aynı (6e47486e…). app-build 48720485097 günlüğü: "Onaylı hevc.exe: sha256 6e47486e…", "hevc.exe önbellekten … (onaylı kayıtla aynı)". `ffmpeg-sakla` 48720483719 aynı exe'yi (18 743 296 bayt) 90 günlük çıktı olarak yükledi [K + CI].
- **Kalan eksik:** `ONAYLI_DERLEME` hâlâ yok. Bu hâliyle akış artık kapalı (özet farklıysa durur, `action.yml:84-86`), ama önbelleğin görünmediği yerde (main'e birleşince ya da önbellek boşalınca) saklanan çıktı indirilmez (`action.yml:43`), yeniden derlenir, özet tutmaz ve derleme durur. Güvenli ama kırmızı. Birleştirmeden önce `ONAYLI_DERLEME` = 48720483719 yazılmalı [K].

b. **Düşük: kayıt dosyası bozuksa sessizce "kayıt yok" sayılıyor.** Dosya var ama `<64 hex> hevc.exe` biçiminde satır yoksa (ör. `sha256sum -b`'nin `*hevc.exe` yazımı ya da başka dosya adı) action yine açık kalır (`action.yml:28`, `action.yml:84`). Öneri: dosya varken geçerli satır yoksa hata [K].

c. **Düşük: belge yok.** Hata iletisi GELISTIRME.md'ye yönlendiriyor (`action.yml:86`), GELISTIRME.md'de hevc onayı hiç geçmiyor [K, grep]. Onaylı exe'nin tek kalıcı kopyası 90 günlük çıktı olacak: `ffmpeg-sakla` takvimi hevc'yi de kapsamalı.

d. **Orta-düşük: `tools/akis_karsilastir.py` başlıklara bakmıyor (yanlış negatif).**
- Karşılaştırılan: paketlerin pts / dts / süre / boyut / anahtar bayrağı / MD5'i (`akis_karsilastir.py:19-32`). MOV / MP4'te H.264 SPS / PPS extradata'da durur, pakette değil.
- [Ö 6.1.1]: aynı görüntü, x264 ultrafast, tek iş parçacığı, üç MOV: düz; `-level 5.1` (SPS seviyesi 13 → 51); BT.709 etiketli. Üçünün extradata MD5'i farklı, araç iki karşılaştırmada da "SONUC=aynı" dedi.
- Etki: "0.17.1 ile ayni" adımı SPS'teki bir farkı (seviye, VUI zamanlama / renk, HRD) göremez. Profil ve seviye yeni sürüm için başka adımlarda ayrıca denetleniyor; eksik olan yalnızca "0.17.1'le aynı" iddiasının başlık kısmı.
- Öneri: `stream=extradata_hash,profile,level,pix_fmt` de karşılaştırılsın.

e. **Düşük: "Kaynak zamani" adımında kaynak başına beklenen karar yok.**
- Adım Smoke'un satırını Python eşiyle karşılaştırıyor (`ffmpeg-dogrula.yml:235-272`); ikisi aynı modeli paylaşıyor. `kare_izgarasi_dene.py` yalnızca "ızgara" denen kaynağı gerçek kodlamayla sınıyor, "korunur" denen yalnızca bilgi (`kare_izgarasi_dene.py:42-45`).
- İki uygulama birlikte gereksiz yere "korunur"a kayarsa (sabit kaynaktan Variable çıktı gerilemesinin geri gelmesi) bu adım yeşil kalır. Yakalayanlar: "0.17.1 ile ayni"nin dört kaynağı (ızgara şartı, `ffmpeg-dogrula.yml:316`), "Diger ayarlar" #1 ve `h264_kare_zamanlari.py`.
- Öneri: deneme videoları için beklenen karar tablosu (hangi kaynak ızgara, hangisi korunur).

f. **Düşük: "0.17.1 ile ayni" kapsamı dar.** Dört kaynak, yalnızca tek geçiş x264 medium, 1 iş parçacığı (`ffmpeg-dogrula.yml:296-297`). Çok geçiş (0.17.1'de cfr, şimdi vfr), NVENC ve HEVC bu karşılaştırmada yok [K].

g. **Sorun görmedim:** `tools/kare_izgarasi.py` `zaman_denetimi`. Izgarada beklenti kaynağın çözülen karelerinden kuruluyor; kare sayısı eşit, göreli zamanlar tam, ilk kare 1 ms içinde isteniyor. Korunurda çıktı = kaynak (≤ 1/48000). Smoke satırı eşin satırıyla aynı olmak zorunda [K]. Sınırı: "korunur" kararının gerekli olup olmadığını sınamaz (bkz. e).

h. **Sorun görmedim:** `tools/komut_karsilastir.py`. `-fps_mode:v vfr`'yi karşılaştırmadan önce siliyor; seçeneğin varlığını birim denetimler ayrıca istiyor (`BirimKontrolKareZamani.cs:115-164`). Kırpma ifadesi gerçek kaynakta framemd5 ile sınanıyor; ifade tanınmazsa sessiz geçmiyor, FARK veriyor [K].

i. **Düşük-orta: app-build'de bir çıktı yüklemesi takılınca regresyon adımları atlanıyor (yanlış kırmızı ve eksik kapsam).**
- `kararlilik238` yüklemesi (`app-build.yml:139-142`) çevrimdışı denemeden hemen sonra geliyor; 48720485097'de "Failed to CreateArtifact: Unable to make request: ENOTFOUND" verdi [CI]. Devir notuna göre aynı hata önceki koşularda da görülmüş [A]. Adım başarısız sayılınca sonraki koşulsuz adımlar çalışmıyor.
- 1dbb716'da (48720485097) bu yüzden atlananlar: "Sunum süresi, ses, geometri ve SDR renk regresyonları", "x264 ve x265 gerçek çıktı, H.264 NVENC komut regresyonları", "H.264 kaynak kare zamanları ve hedef boyutu uyarısı", "0.23.7 kaynak izleri, süre, boyut ve renk", tek exe, tek kopya ve uçtan uca adımları [CI].
- Sonuç: program hatası olmadan kırmızı koşu, ve o commit için kare zamanı regresyonları hiç çalışmamış oluyor. 1dbb716 yalnızca kayıt dosyası eklediği için 863700e'nin yeşil koşusu (48717017005) kod açısından geçerli.
- Öneri: tanı amaçlı yükleme adımlarına `continue-on-error: true` (ya da güvenlik duvarı kuralları kalktıktan sonra kısa bekleme ve yeniden deneme).

j. **Bilgi:** uyuşmayan önbellek hiç yenilenmiyor (anahtar aynı, `cache-hit` doğru olduğu için kaydetme adımı atlanır, `action.yml:91-96`): onaydan sonra önbellekte başka exe kalırsa her koşu saklanan çıktıyı indirir. Doğruluk sorunu değil [K].

Düzeltme: önceki özetimde iki şey yanlıştı, raporda kullanmadım. (1) Büyük harfli hex kaydı sorun değil: PowerShell'de `-match` ve `-eq` büyük / küçük harf ayırmaz. (2) "0.17.1 ile ayni"deki geç başlayan örnek onaylı FFmpeg'le üretiliyor: `FFBIN` PATH'e ekleniyor (`ffmpeg-dogrula.yml:113-114`).

### 4.5 Önceki notlarımın (bölüm 1.3 ve 2) 0.23.9'daki karşılığı

Hepsi [K]: farkı (b89ea9f → 863700e) okuyarak; çalıştırmadım.

- Ek 1 (tek geçişte de açık `-fps_mode vfr`): uygulanmış.
- Ek 2 (Sabit kare hızında çok geçişte cfr yerine vfr): uygulanmış.
- Ek 3 (sapma yayılımı > 0,5 kare → korunur): uygulanmış (`KareIzgarasi.cs:196`).
- Ek 4 (yarım kare fazlı sabit kaynak): bilinen sınır olarak bırakılmış.
- Ek 5 (D paketler, alan kodlamalı kaynak): D paketler ayrılıyor; alan kodlamalı kaynak değişken kare hızı kuralıyla "korunur"a gidiyor.
- MKV DURATION (göreli / mutlak): düzeltilmiş (`MediaProbe` `EtiketSuresiniCoz` / `EtiketSuresiniSec`).
- Çok geçişte cfr'nin başı çoğaltması: düzeltilmiş (cfr yok).
- Hedef MB ikinci kez aşılınca çıktısız kalma; doğrulanamayan çıktının silinmesi: düzeltilmiş (`.hedef-asildi` / `.dogrulanamadi` adıyla saklanıyor, günlük yazılıyor).
- Yarım liste: katı okuma (`KuyrukKaydi.cs`), `KuyruguUygula` + yakalama, okunamayan listenin kopyası; silinemeyen liste yeni kaydı durdurmuyor (`MainWindow.Kuyruk.cs`): düzeltilmiş.
- VFR MKV'nin görülmemesi ve NVENC seviyesi: tarama ile düzeltilmiş.
- `OzelProfiller` doğrulama ve dosya eki çakışması: düzeltilmiş.
- `AppSettings` flush: düzeltilmiş (`Flush(flushToDisk: true)`).
- Büyük harfli `CRF=`: düzeltilmiş (ek parametre adları küçük harfe çevriliyor).
- `SonKareyiOku` beklenmeyen JSON: düzeltilmiş.
- `YerelYol` subst / bağlantı: düzeltilmiş (çözülemezse 0.23.8'in sonucu).
- `OnKontrol` boş alan: kesin sınırda durduruyor, şimdi yalnızca WAV (4.3). Ön kontrolün gerçek kaynağı denememesi bilinçli seçim olarak duruyor.

### 4.6 Bu bölümde sınanamayanlar

- FFmpeg 9.0.3 kaynağı okunmadı; 9.0.3 ile ölçüm yok.
- Program derlenmedi; NVENC ve `hevc.exe` yolu denenmedi.
- ffmpeg-dogrula 48717079864'ün son iki adımı (Onerilen ayarlar, x264 seviye) ve kombinasyon sonucu bu not yazılırken yoktu.
- `kararlilik237.py`, `ProfilYedegi.cs` ve arayüz dosyalarının farkı satır satır okunmadı.
