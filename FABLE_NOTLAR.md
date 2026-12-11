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
