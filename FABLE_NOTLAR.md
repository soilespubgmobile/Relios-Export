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
- ffmpeg-dogrula 48717079864: yeşil (08:35'te bitti). Bütün adımlar geçti: Birim kontrol, Tum deneme videolari, Kaynak zamani, 0.17.1 ile ayni, Diger ayarlar, ses adımları, iki kopya, HDR → SDR, Tahmini boyut, Onerilen ayarlar, x264 seviye [CI, adım durumları; adım günlüklerini satır satır okumadım].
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
- kombinasyon bu dalda çalışmadığı için sonucu yok.
- `kararlilik237.py`, `ProfilYedegi.cs` ve arayüz dosyalarının farkı satır satır okunmadı.

---

## 5. 0.24.0 adayı, PC kabul testi öncesi bağımsız inceleme: `claude/export-0.24.0` @ a1b222a

12 Aralık 2026, 13:00 (TR). İncelenen: `git diff 716537c..a1b222a -- app/` (24 dosya, +666 / −90). Kod değiştirilmedi; program derlenip çalıştırılmadı (.NET SDK yok). Satır numaraları a1b222a'daki dosyalara göre.

**Dayanak işaretleri**

- **[K]** = a1b222a'nın kaynağını okudum (dosya:satır).
- **[Ö]** = kendi ölçümüm: Linux, FFmpeg 6.1.1 + libx265 3.5 (Ubuntu paketi). Program FFmpeg 9.0.3 + x265 4.3 kullanıyor.
- **[B]** = kendi benzetimim: `TipikKareHizi`'ni C# kodundan Python'a yeniden yazdım; deponun eşi `tools/kare_izgarasi.py --tipik` denediğim örnekte aynı sonucu verdi.
- **[x265 3.5]** = x265 3.5'in kaynağını okudum (Ubuntu arşivindeki kaynak paketi). 4.3'ü okumadım.
- **[Ç]** = çıkarım; Windows'ta ölçülmedi, PC testinde doğrulanmalı.

CI (kendi okumam, 12 Aralık 12:55): a1b222a'da app-build 48952580941 ✓, kombinasyon 48952585304 ✓, ffmpeg-dogrula 48952583482 sürüyordu.

### 5.1 Karar

- Diff'te çökme ya da veri kaybı yolu bulmadım. v15 geçişi, `LimitSao` ve `EkKodlayici` alanları sağlam.
- Dokuz riskli nokta var (5.2). İkisi orta: x265'in bit hızı hedefli kiplerinde değişken kare hızlı kaynakta bit hızının kayması (B1, ölçtüm) ve kuyruk işaretinin her eski sürümü kabul etmesi (B2).
- F1, F2, F3, F5 doğru; F4 büyük ölçüde zararsız (5.3). Hiçbiri testi ertelemeyi gerektirmiyor; B1 ve B2'nin beklenen sonucu testten önce tanımlanmalı, yoksa test "hata mı, tasarım mı" sorusunda takılır.

### 5.2 Diff'te bulunanlar (önem sırasıyla)

**B1 [Orta] x265 bit hızı hedefli kipler + değişken kare hızı: fps = tipik hız, ortalama bit hızını ve hedef boyutu kaydırıyor.**
`HevcSecenekleri.cs:16-19, 190`, `VideoCiktisi.cs:133`. `fps=` yalnız CRF için değil, Bit hızı / İki geçiş / CBR / Hedef MB'de de veriliyor. x265 kare başına bit = bit hızı / fps hesaplar; gerçek ortalama = istenen × (ortalama fps / fps parametresi).
[Ö] 10 sn 30 fps + 2 sn 120 fps (ortalama 45 fps), `-b:v 1000k`: fps=30 → 1532 kb/s, fps=120 → 367 kb/s, fps=45 → 997 kb/s. Bu klipte programın tipik hızı 30/1 [B]: hedefin %53 üstü.
Sonuç: Hedef MB'de tipik < ortalama ise ilk kodlama aşar, ikinci kodlama kurtarır (iki kat süre); tipik > ortalama ise dosya hedefin çok altında kalır (kalite boşa gider, uyarı yok). CRF + en yüksek bit hızında (TikTok varsayılanı) aynı oran VBV'ye de uygulanır [Ç]: anlık en yüksek ≈ 6000 × (anlık fps / tipik).
0.23.9'da fps FFmpeg'in tahminiydi, o da ortalamadan sapabiliyordu; yeni olan seçimin bilinçli yapılması. Öneri: bit hızı hedefli kiplerde ortalama kare hızı (kare sayısı / süre), CRF'de tipik.

**B2 [Orta] Kuyruk işareti 1–14 arası her sürümü kabul ediyor; tamamlarken profilin o anki içeriğini o sürümden baştan yükseltiyor.**
`KuyrukGecisi.cs:43-51, 57-75`; `KuyrukKaydi.cs:24` (kayıt sürümü 1..15 kabul); `AppSettings.cs:215-221, 237-241, 263-268`. [K]
İşaret < 3 (YouTube) ya da < 4 (TikTok) ise sonraki açılışta profil fabrika ayarına döner; < 6 ise kap MOV olur; < 10 ise eşitleme açılır. Kullanıcının liste bittikten sonra yaptığı değişiklikler de gider.
Gerçek kullanımda yarım liste yazan bütün sürümlerin ayar sürümü 14, yani yalnız elle bozulmuş ya da bulandırılmış kayıtta olur; ama test planında bulandırma var. Öneri: işareti yalnız 14 için kabul et ya da tamamlamada yalnız sürüm 15 adımını uygula.

**B3 [Düşük-orta] Tamamlama "o anki içeriğe" bakıyor: bilerek seçilen eski x264 ayarı bir kez geri alınır.**
`KuyrukGecisi.cs:62-71`, `AppSettings.cs:338-356`. [K] Eski liste biter, kullanıcı "TikTok x264 (önceki)" ön ayarını yükler (içeriği tam `TikTok0230()`), programı kapatıp açar: profil sessizce x265'e döner. Teslim dosyasında bu ön ayar olduğu için senaryo gerçekçi. İkinci yüklemede kalır (işaret silinmiş olur). Öneri: işareti, kullanıcı ön ayar yükleyince ya da varsayılana dönünce sil; ya da teslim notuna yaz.

**B4 [Düşük] İşaret ile kayıt ayrı dosyalarda; işaret kaybolabilir ya da hiç tamamlanmayabilir.**
`MainWindow.Kuyruk.cs:83, 157-158`, `MainWindow.xaml.cs:364, 748-761`, `AppSettings.cs:359`. [K]
(a) Geri yüklemeden sonra kayıt Surum 15 ile yeniden yazılır; `ayarlar.json` o sırada yazılamazsa (salt okunur klasör, kilitli dosya) ve program o hâlde sonlanırsa işaret yok olur, ikinci geri yüklemede yeniden konmaz (15 kabul edilmez): profil kalıcı x264'te kalır. Olağan kapanışta program "Ayarlar diske kaydedilemedi" diye sorar; çökmede sormaz.
(b) Tamamlama yalnız açılışta, bekleyen liste yokken çalışır. Listede hep bitmeyen bir satır varsa (bulunamayan kaynak) ya da kullanıcı her kapanışta yarım liste bırakıyorsa geçiş hiç olmaz.

**B5 [Düşük] HEVC ara klasörünün adı yarım dosya adından 1 karakter uzun; yarım ad tam 255 karakterse klasör oluşturulamaz.**
`FfmpegRunner.cs:242-247, 1048, 868`. [K] `YarimDosyaAdi` 255'i aşınca GUID'li ada geçiyor, ama tam 255'te geçmiyor; `…part-hevc` adı 256 olur. TikTok + `.mov` için kaynak adının gövdesi 229, 230 ya da 231 karakter (işlem numarası 5, 4, 3 onaltılık hane). Satır "Hata: …" olur (sistemin İngilizce iletisi), günlük yazılmaz. 0.23.9'da yoktu.

**B6 [Düşük] Ara klasörün oluşturulması ve ilk silinmesi `try` bloğunun dışında.**
`FfmpegRunner.cs:851-868` (`try` 873'te). [K] Oluşturma hata verirse günlük yazılmaz; ses ölçümü ve deneme kodlamaları (uzun videoda dakikalar) daha önce yapıldığı için boşa gider.

**B7 [Düşük] Silinemeyen ara klasör sessizce kalır.**
`FfmpegRunner.cs:1054-1068` (10 × 200 ms), `:171` (iptalde 10 sn bekleme). [K][Ç] `hevc.mp4` başka bir süreçte açıksa (oynatıcı, Explorer küçük resmi, antivirüs, eşitleme istemcisi) çıktı tamamdır ama klasörde tam boyutlu `hevc.mp4` kalır. Bildirim yok, sonraki açılışta temizlik yok.

**B8 [Düşük, kuramsal] Aynı işlem numaralı kalıntı.**
`FfmpegRunner.cs:862-866`. [K][Ç] Baştaki silme 2 sn sonra vazgeçip devam eder. Çökmüş kopyanın öksüz `hevc.exe`'si hâlâ yazıyorsa ve yeni kopya aynı işlem numarasını aldıysa iki süreç aynı `hevc.mp4`'e yazabilir. Ada GUID eklemek bunu kaldırır.

**B9 [Düşük] `TipikKareHizi` sınır durumları.** `KareIzgarasi.cs:183-261`. [B]
- Ortanca kare sayısına göre, süreye göre değil: 3 sn 30 fps + 3 sn 120 fps → 120/1. Süresi uzun ama karesi az olan yavaş bölüm düşük kalitede kalır (devir notundaki kendi ölçümünüz: 30 fps'lik bölüme 120 verilince −4,3 dB).
- Paket sayılıyor, kare değil: alan başına paket (PAFF) → 2 kat; görünmeyen alt-ref paketi her 6 karede → 30 yerine 34,3, her 4 karede → 39,8. Gerçek dosyayla doğrulamadım.
- 16 kareden kısa klipte tek uzun boşluk sonucu belirler: 9 kare 60 fps + 10 sn sonra son kare → 1/1.
- İki bölümün sınırındaki pencere ortanca olabilir: 10 sn 30 fps + 2,5 sn 120 fps (kare sayısı eşit) → 960/23 (41,7).

**B10 [Bilgi] Kare zamanı taraması artık değişken kare hızlı kaynakta her kodlayıcıda çalışıyor.**
`MediaProbe.cs:616-629`; sonuç yalnız x265'te kullanılıyor (`HevcSecenekleri.cs:17`). [K] x264 / NVENC / HEVC NVENC'te uzun kayıtta gereksiz bekleme ve bellek (JSON).

**B11 [Bilgi] Boş alan uyarısı tahmin yokken hiç çıkmıyor.**
`OnKontrol.cs:62-71`, `BoyutTahmini.cs:129-131`. [K] 4K60'ta (en düşük VBV hesabı 11 664 kb/s > 6000), sınırsız CRF'de ve HEVC NVENC'te tahmin yok; ara dosya + çıktı için uyarı da yok. Ön deneme `fps=` parametresiz (`OnKontrol.cs:79`): zararsız.

**Sorun bulmadıklarım**

- v15 (`AppSettings.cs:338-356, 364-365`): `LimitSao` boşken yazılmıyor, `EkKodlayici` x264'te boş; `AyniAyar` iki tarafta aynı JSON'u üretiyor. Kişisel profiller `Yukselt`'ten hiç geçmiyor (`OzelProfiller.cs:197-198`): olduğu gibi kalıyorlar. [K]
- limit-sao, SAO'yu hız ayarı ya da tune kapattıysa (ultrafast, superfast, grain) x265'te sessizce kapanıyor (`encoder.cpp:3913`). [x265 3.5]
- Yazma izni olmayan klasör (5.3, F4). Kodlayıcı adları, pencere, ipuçları. [K]

### 5.3 F1–F5

**F1: doğru, önemsiz.** [B] Milisaniye tabanında 30 → 30000/1001, 59,94 → 60/1, 120 → 120000/1001; ek olarak 48 → 48000/1001, 144 → 1000/7, 240 → 8000/33. Yalnız zamanları korunan kaynakta kullanılıyor; etki %0,1–1. Düzeltmeye değmez.

**F2: doğru ama dar; düşük-orta.** `VideoCiktisi.cs:132-145`. [K][x265 3.5]
- `x265.stats` yalnız x265'in kipi "İki geçiş" iken yazılıyor (Hedef MB açık olsa da: `VideoCiktisi.cs:132`). TikTok varsayılanı (tek geçiş CRF) ve başka kipteki Hedef MB (tek geçiş bit hızı: `HevcSecenekleri.cs:28`) etkilenmez.
- `x265_fopen` = `_wfopen`, `\\?\` eklemiyor (`common.cpp:197-208`); en uzun ad `x265.stats.cutree.temp` (`ratecontrol.cpp:685-688`). Yol = çıktının tam yolu + 37–39 karakter (işlem numarasının hane sayısına göre): çıktının tam yolu 221–223 karakterden uzunsa 260'ı aşar.
- `hevc.exe` uzun yol bildirimi taşısa bile Windows'ta `LongPathsEnabled` varsayılan kapalı. İkilisini inceleyemedim.
- `hevc.mp4` (çıktı yolu + 23–25) FFmpeg'in kendi uzun yol desteğine kalıyor; 9.0.3 kaynağını okuyamadım. [Ç]
- Hata olursa temiz: kodlayıcı açılmaz, satır hatalı olur. Öneri: istatistik dosyaları (küçük) `%TEMP%`'te kalsın.

**F3: doğru; orta (veri kaybı yok, disk ve işlemci).** [K][Ç]
- Job Object yok; açılışta `*.part` / `*.part-hevc` temizliği yok.
- HEVC aşamasında boru uygulamanın içinden geçiyor (`VideoCiktisi.cs:180-190`, `FfmpegRunner.cs:150-156`): uygulama ölürse `ffmpeg.exe` kırık boruyla, `hevc.exe` girdi bitti diye kendiliğinden kapanır ve geçerli görünen, yarım bir `hevc.mp4` bırakır. H.264'te ve son birleştirmede öksüz `ffmpeg.exe` işi sonuna kadar sürdürür.
- Yeni olan: kalıntının yeri. 0.23.9'da `%TEMP%`'teydi, şimdi kullanıcının çıktı klasöründe.
- Temizlik eklenecekse `*.part*` kalıbıyla silmeyin: Firefox yarım indirmeleri `.part` adını kullanır, varsayılan kayıt yeri İndirilenler. Yalnız `*.<onaltılık>.part-hevc` klasörü, işlem numarası ölü ve içinde yalnız `hevc.mp4` / `x265.stats*` varsa.

**F4: büyük ölçüde yanlış alarm; düşük.** [K] `OnKontrol.KlasoruDene` (`OnKontrol.cs:14-34`) ara klasörden önce çalışıyor; yazılamayan klasörde "Kayıt klasörü bekleniyor" durumu açılıyor (`MainWindow.xaml.cs:1516-1521`). Geriye kalan: dosya oluşturmaya izin verip klasöre vermeyen ACL ve B5; ikisinde de satır Türkçe iletiyle hatalı olur (`HataAciklamasi.cs:82`), günlük yazılmaz.

**F5: doğru, 0.24.0'a özgü değil; düşük-orta.** [Ö][K]
- [Ö] Büyüyen MKV: okuma başladığında 120 paket vardı, çıktı 256 kare oldu, FFmpeg kod 0 ile bitti (hata yok).
- Program kaynağı en az beş ayrı geçişte okuyor (bilgi, kare zamanları, ses ölçümü, görüntü, ses); her biri başka uzunluk görür. `Dogrula` süre farkı > 0,35 sn ise çıktıyı `.dogrulanamadi` adıyla saklar (`VideoCiktisi.cs:228-230`).
- x265 slow gerçek zamandan yavaş: okuyucu kaydı hiç yakalayamaz, iş kayıt durana kadar sürer; hızlı kodlayıcıda (NVENC) fark 0,35 sn'nin altında kalıp doğrulamadan geçebilir.
- Öneri: dışa aktarmadan önce ve sonra kaynağın boyutunu ve değişme zamanını karşılaştır.

### 5.4 PC testine eklenecek 20 vaka

Codex'in P0–P3'ünü ve taslağındaki başlıkları yinelemedim. Her vakada "beklenen" doğru davranış, "tahmin" bugünkü kodun yapacağını düşündüğüm şey.

1. **Ad uzunluğu uçurumu.** Kaynak adının gövdesi 226–236 karakter, her uzunluk; TikTok x265 ve HEVC NVENC. Beklenen: hepsi kodlanır. Tahmin: bir uzunlukta hata (B5).
2. **Uzun yol × x265 iki geçiş.** Çıktının tam yolu 215, 221, 224, 230, 245, 259 karakter; tek geçiş TikTok 236–259. Önce `LongPathsEnabled` değerini ve `hevc.exe` bildirimini kaydet (değiştirme). Tahmin: 221–223'ten sonra iki geçiş açılmaz (F2).
3. **Özel karakterli ad × x265 iki geçiş ve tek geçiş.** `'` `%` `=` `;` `,` `#` `&` `[ ]`, emoji, Türkçe, birleşik aksan (NFD), sağdan sola yazı. Beklenen: ASCII adlıyla aynı kare sayısı; kalıntı yok. İstatistik yolu artık çıktı adını içeriyor.
4. **Değişken kare hızı × x265 bit hızı kipleri.** 10 sn 30 + 2 sn 120 fps, tersi (kare çoğunluğu 120) ve gerçek ekran kaydı; Bit hızı, İki geçiş, CBR, Hedef MB. Ölç: gerçek ortalama bit hızı, boyut, ikinci kodlama oldu mu. Tahmin: istenen × ortalama / tipik (B1).
5. **Tipik hız: paket ≠ kare.** VP8 WebM, PAFF H.264 (MKV ve MP4), yumuşak telecine MPEG-2, baştan kırpılmış düzenleme listeli MOV, açık GOP HEVC. `X265_KARE_HIZI` ile çözülen karelerin ortanca hızını (`ffprobe -show_frames`) karşılaştır; fark > %5 bulgu (B9).
6. **Tipik hız: kare çoğunluğu ≠ süre çoğunluğu.** 3 sn 30 + 3 sn 120 fps ve gerçek iPhone ağır çekim. Bölüm bölüm VMAF NEG / PSNR ve 1 sn bit hızı tepeleri, 0.23.9 x264 çıktısıyla. Karar: yavaş bölümdeki kayıp kabul edilir mi (B9).
7. **Uç zamanlar** (Codex'in 1 / 59 kare vakasına ek). 2 kare 20 sn arayla; 9 kare + 10 sn sonra son kare; 0,2 fps; 240 fps; 1000 fps. Beklenen: kare sayısı ve zamanlar kaynakla aynı, x265 hata vermez; SEI'deki fps'i kaydet.
8. **Bulandırılmış işaret.** Yarım listede `Ayarlar.Surum` 1, 3, 5, 9, 11, 13 (TikTok, YouTube, Instagram); ayrıca `ayarlar.json`'a elle `kuyruk_gecisleri`. Geri yükle, bitir, profili değiştir (MP4, CRF, eşitleme kapalı), kapat, aç. Beklenen: değişiklikler kalır. Tahmin: kalmaz (B2).
9. **İşaret + bilerek x264.** 0.23.9 listesi geri yüklenir, biter, "TikTok x264 (önceki)" yüklenir, kapat / aç. Ayrı: geri yükle, başlatmadan "Varsayılana dön". Karar gerektirir (B3).
10. **İşaretin ömrü.** (a) Listede bulunamayan kaynak, üç açılış, Sil, açılış. (b) Eski TikTok listesinden sonra hep bekleyen yeni YouTube listesi. (c) `ayarlar.json` salt okunurken geri yükle, uygulamayı sonlandır, aç, geri yükle, bitir, aç (B4).
11. **Ara dosya kilitliyken.** `hevc.mp4`'ü silme paylaşımı olmadan açık tut (oynatıcı ya da PowerShell); bitiş, iptal ve hata yollarında. Explorer büyük simge görünümünde açıkken. Beklenen: çıktı doğru; kalıntı varsa kullanıcı görür. Tahmin: sessiz kalıntı (B7).
12. **Yabancı `.part` dosyaları.** Çıktı klasörüne `film.mov.part`, `x.part.mov`, `klasor.part-hevc\dosya` koy, özetlerini al; 20 dışa aktarma, iptal, sonlandırma. Beklenen: hiçbiri değişmez. Ek: işlem numarasını okuyup tam ara klasör adıyla sahte klasör koy; program onu siler (`FfmpegRunner.cs:862-866`), belgelensin.
13. **Oturum ve güç.** HEVC ve NVENC kodlarken: 2 dk uyku, uyan; oturumu kapat / yeniden başlat isteği (onay penceresi, kalıntı); NVENC sırasında ekran kartı sürücüsünü yeniden başlat (Win+Ctrl+Shift+B); uzak masaüstü bağlan / ayır. Programda uyku önleme yok; 28 dk'lık x265 işinde bilgisayar uyuyabilir.
14. **Kayıt sürerken kaynak.** OBS MKV, parçalı MOV, klasik MOV; x265 (yavaş) ve NVENC (hızlı). Beklenen: açık hata ya da uyarı; kayıt bozulmaz. Tahmin: klasik MOV okuma hatası, diğerleri `.dogrulanamadi` ya da sessiz kısa çıktı (F5).
15. **Çıkarılabilir ve FAT sürücü.** exFAT ve FAT32 USB'ye HEVC; FAT32'de 4 GB'ı aşan `hevc.mp4` (kayıpsız 4K). HEVC aşamasında USB'yi çıkar, "Kayıt klasörü bekleniyor"da geri tak: eski ara klasör siliniyor mu, iş sürüyor mu.
16. **Hedef MB ikinci kodlama × HEVC.** İlk kodlama aşsın (4. vakanın kaynağı). İkinci başlamadan ilk `hevc.mp4` silinmiş mi; ikinci sırasında iptal; ikinci de aşarsa `.hedef-asildi` ve kalıntı yok.
17. **İki kopya aynı çıktıya HEVC.** 0.24.0 iki ayrı klasörden, sonra 0.23.9 + 0.24.0; aynı video, aynı klasör, aynı anda; biri iptal. Beklenen: `ad` ve `ad_2`, kimse ötekinin ara klasörünü silmez.
18. **Gerçek ayar dosyasının kopyası.** `fabrika_ayarlari.TikTok` (Kopyala + Sessiz) ve değiştirilmiş ses varken v15. "Varsayılana dön" ve "Fabrika ayarına dön" ne yüklüyor, fabrika notu ne yazıyor; x265 + 44,1 kHz karışık durumda dışa aktarma.
19. **Gömülü motor kaybolursa.** Kuyruk ortasında çıkarılmış `hevc.exe` / `ffmpeg.exe` silinir ya da kilitlenir. Beklenen: her satır temiz hata, program kapanmaz, yeniden açınca düzelir.
20. **Bölge biçimi.** Windows bölge biçimi ar-SA, fa-IR, de-DE iken kısa TikTok, Hedef MB ve iki geçiş. Komutlardaki sayılar, `fps=`, günlük adı, tarih. Kullanıcının onayıyla; test sonunda geri alınır.

### 5.5 Testin kullanıcının verisine zarar verebileceği noktalar

1. **Canlı ayar klasörü.** Bozuk ya da üst sürümden gelen `ayarlar.json` okununca program fabrika ayarıyla açılır ve ilk kayıtta dosyanın yerine yazar; `ayarlar.okunamayan.json` her seferinde üzerine yazılır (`AppSettings.cs:404`), `yarim-liste.okunamayan.json` da (`KuyrukKaydi.cs:59`). 0.23.9, 0.24.0'ın dosyasını açarsa Surum 15 olan her profili ve ön ayarı fabrika ayarına çevirir. Bulandırma ve sürüm geçişi yalnız LAB'daki kopyalarda; `E:\Relios Export\ayarlar.json` ve teslim klasörlerinin özeti testten önce ve sonra alınmalı.
2. **Teslim dosyasındaki kayıt yeri İndirilenler.** İlk açılışta çıktılar ve ara klasörler gerçek İndirilenler'e gider. LAB kopyasında önce `kayit_yeri` LAB'a çevrilmeli. Bulandırılmış yarım liste de kayıt yerini değiştirir (`MainWindow.Kuyruk.cs:162`): listelerdeki `CiktiKlasoru` LAB içinde olmalı.
3. **`*.part*` kalıbıyla temizlik.** İndirilenler'de Firefox'un yarım indirmeleri `.part` adını taşır. Test betikleri yalnız LAB içinde, tam yolla silmeli; yolunda boş kalabilecek değişken olan silme komutu olmamalı.
4. **Süreç sonlandırma.** `taskkill /IM ffmpeg.exe` kullanıcının başka programlarının ffmpeg'ini ve varsa süren 0.23.9 işini de öldürür. Yalnız test kopyasının süreç ağacındaki işlem numaraları.
5. **Aynı exe iki kez.** Test exe'si kullanıcının açık programıyla aynı yol ve sürümdeyse ikinci açılış yeni pencere açmaz, açık olanı öne getirir (`AppPaths.cs:66-72`): otomasyon kullanıcının gerçek listesine ve ayarlarına tıklar. Test exe'si kendi klasöründe, canlı kopya kapalı olmalı.
6. **Disk doldurma.** C:, D:, E: doldurulmamalı (süren OBS kaydı, tarayıcı, `ayarlar.json` yazımı bozulur). Yalnız ayrı USB ya da sabit boyutlu sanal disk.
7. **Kaynak dosyalar.** Bozma, silme, taşıma, kayıt sürerken okuma denemeleri yalnız kopyalarla ve atılacak bir OBS kaydıyla; D:'deki asıllar salt okunur kalmalı.
8. **Güç ve oturum denemeleri.** Oturumu kapatma, uyku ve sürücü sıfırlama diğer programlardaki kaydedilmemiş işi ve testi süren Codex oturumunu da keser. En sona, kullanıcı başındayken.
9. **NVENC yükü.** 273 birleşim ve eşzamanlılık denemeleri kullanıcı OBS'te kayıt ya da yayın yaparken çalışmamalı (oturum sınırı, düşen kare).
10. **Sistem ayarları.** Güvenlik duvarı kuralı, bölge biçimi, `LongPathsEnabled`: önceki değer kaydedilip geri konmalı; `LongPathsEnabled` hiç değiştirilmemeli (F2'yi gizler). Geçici klasör topluca silinmemeli: açık olan canlı kopyanın gömülü motorları (`AppContext.BaseDirectory\ffmpeg`) ve HDR tabloları (`%TEMP%\Relios Export`) oradadır [Ç].

Programın kendisinde veri riski olarak yalnız şunu gördüm: HEVC işi başlarken çıktı klasöründe tam `<çıktı adı>.<işlem numarası>.part-hevc` adlı klasör varsa içindekilerle silinir (`FfmpegRunner.cs:862-866`). Adın rastlantıyla tutması beklenmez; bağlantı noktası (junction) ise .NET hedefi değil bağlantıyı siler [Ç].

### 5.6 Bu bölümde sınanamayanlar

- FFmpeg 9.0.3 kaynağı yine okunmadı (ffmpeg.org daha önce kapalıydı; başka yoldan aramadım). `-x265-stats` seçeneği yerel 6.1.1'de yok; CI'daki iki geçiş denemeleri geçtiği için 9.0.3'te var sayıyorum.
- x265 4.3 kaynağı okunmadı (3.5 okundu). `hevc.exe` ikilisi incelenmedi (uzun yol bildirimi).
- Windows'a özgü her şey çıkarım: boru kapanınca alt süreçlerin davranışı, uzun yol, Explorer / antivirüs kilitleri, işlem numarası yeniden kullanımı.
- Program derlenmedi; C# davranışı okunarak çıkarıldı. NVENC denenmedi.
- B9'daki paket ≠ kare durumları gerçek VP8 / PAFF dosyasıyla doğrulanmadı.
