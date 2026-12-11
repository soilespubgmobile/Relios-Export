# Relios Export · Codex’ten Claude’a devir

**11 Aralık 2026, Türkiye.** Son ürün revizyonu `b89ea9f84c755fd93ee0cb5f5f6778dcbb064341`. Geliştirme dalı `codex/export-0.23.8`, herkese açık deponun varsayılan dalı `main`. Bu notu ekleyen commit yalnız belge içerir. Ana dala birleştirme, etiketleme ve GitHub Release yayımlama yapılmadı.

**Teslim durumu.** Altı düzeltme uygulandı, aynı örneklerde dört kodlayıcıyla 24/24 gerçek çıktı geçti. Uygulama ve kombinasyon işleri yeşil. Ayrı FFmpeg doğrulama işi kırmızı. Özellikle YouTube 1080p60 testinde beklenen sabit FPS ile ölçülen değişken FPS farkı açık. Yerel teslim klasöründeki EXE ve kaynak ZIP de son revizyonla henüz eşlenmedi. Kullanıcıdan koşulsuz kararlı sürüm kapanış onayı gelmedi.

## 1. Kullanıcının istekleri, kalıcı kurallar ve “bitti” tanımı

Aşağıdaki kısa alıntılar bu sohbetten. Tarihler commit ve teslim raporlarının tarihleridir. Her mesajın ayrı tarih/saat bilgisi görünmediği için alıntılara tahmini saat atanmadı. Aynı numaralar görüşmenin farklı aşamalarında yeniden kullanıldı.

- **Başlangıç ve 0.17.1.** Önce “githubımdaki programlara bakınca bunlardan farklı, çevrimdışı çalışacak ve işimi kolaylaştıracak yeni bi program fikrin var mı” diye sordu. Ses, görüntü, video ve sosyal medya seçeneklerini değerlendirmemizi istedi. Sonra kapsamı Relios Export’a daralttı. Kendi 0.17.1 yedeğinin kaynak kodu incelendikten sonra fikirlerin topluca sunulmasını ve uygulamadan önce sorulmasını istedi.
- **HEVC ve ayrıntılı ayarlar.** “HEVC hem NVIDIA … 5060 Ti 16 gb hemde işlemcim ile almak istiyorum.” XviD4PSP’nin işlemci H.264/H.265 ve NVIDIA H.264/HEVC seçeneklerine tek tek bakıp yararlı, kararlı ve uzun ömürlü olanları eklemeyi istedi. H.264’te eksik olanların da incelenmesini istedi. AV1 kodlama için “ekleme gerek yok” dedi. Sonraki AV1 isteği **girdi okuma** kapsamındadır.
- **Varsayılanlar ve görünüm.** Restore’daki fabrika ayarını değiştirme ve “şu anki varsayılan” davranışının Export’a mevcut görünümle gelmesini istedi. İlk öneri grubunda 1, 2, 3, 4, 6, 7 ve 8’i seçti. Kullanıcının isim yazabildiği sekme için artı işaretli **＋ Profil ekle** metnini açıkça onayladı. Sonra kişisel profili silmeyi istedi. “Kusursuz uyum olsun”, “farklı birşey miş gibi düşünmiyim” tasarım beklentisi. İsteğe bağlı kuyruk davranışının yeri, kapatılması ve görsel örneğini de sordu.
- **İş akışı önerileri, 10 Aralık.** Sonraki öneri grubunda 1–6 ve 8’i seçti, ardından “7 de ekle” dedi. **9 ve 10 kapsam dışında:** HEVC geçici diski için ilave boş alan göstergesi ve dikey çıktı kadrajını tek karede seçme. Ardından 11–15’in tamamı ve eski kodlayıcı testinde bildirilen 93 kapsam eksiğinin incelenmesi onaylandı. Sonra 16–20 seçildi. Eş adlı videolar için “(2) böyle artarak gidebilir” dedi. Son grupta **21, 22, 23, 26 ve 31** seçildi. 24, 25 ve 27–30 için bu seçimden onay çıkarılmamalı. Numaralar ile uygulanan işlerin karşılığı aşağıdaki sürüm tablosunda.
- **Tahmini ön ayar ve kasıtlı bozuk video.** “Evet, dosyadan tahmin eden seçeneği kaldır.” Başarılı çıktının işlem ayarından ön ayar kaydetmek ve A/B korundu. Son seste kendi yönteminden kaynaklanan örnek için “`stereo` yerine `LFE+LFE2` … bu hatalı videoyu hiç atmadım olarak say” dedi. Bu dosyaya özgü bir ses düzeltmesi için onay verilmedi.
- **Kullanım soruları.** Dosya eklemede ve Başlat’ta hangi kontrolün çalıştığını, hedef boyutun ses ve kap dahil gerçek dosya boyutunu kapsayıp kapsamadığını, A/B’nin aynı bitten olup olmadığını, profili içeri ve dışarı aktarmayı sordu. A/B iki tarafın etkin ayarını kullanır, eşit bit hızı kendiliğinden sağlanmaz. Pozitif hedef ondalık MB’dır, örneğin 50 MB = 50.000.000 bayt. Hedefi sağlayamayan iş başarı sayılmamalı. Yeniliklerin ve kendi deneyebileceği senaryoların adım adım yazılmasını istedi.
- **Kalıcı geliştirme kuralları.** “Tamamen çevrimdışı çalışan, hiçbir ağ kodu içermeyen … stabil bir yapıyla devam edelim.” “Stabil sürümlerden devam ediyoruz.” Bağımlılıkların kararlı sürüm ve tarihlerinin kontrolü, geliştirmede GitHub’ın etkin kullanımı, depo görünürlüğünün doğrulanması, uygun standart test makinesinden yararlanılması ve GitHub Actions sonuçlarının raporlanması istendi. PC’de işlemci ve fiziksel RTX testine açık izin verdi. CPU/GPU, normal ve uç seçenekler, bağdaşmayan birleşimler, kaynak ses/görüntü codec’leri, kaplar, HDR/SDR, kopyalama ve gerçek render kapsamda. Uzun kuyruk dayanıklılık testinde 40 yerine **25 bitmiş çıktı** yeterli dedi. Yeni hata çıkarsa düzeltmeden önce topluca haber verilmesini, “tekte bul bulabildiğin kadar hata” yaklaşımını istedi. Yetkisi verilen düzeltmelerin ardından aynı örneklerle yeniden test edilmesini istedi.
- **YouTube karşılaştırması.** 10m ve 28m kaynaklarının ilk kurulum YouTube profiliyle eşleşmesini istedi. `threads`, `lookahead_threads`, `vbv_maxrate`, `vbv_bufsize`, FPS, anahtar kare ve MOV kabını karşılaştırma dışında bıraktı. “Tamam ozaman sorun yok devam” bu sınırlar içindeki karşılaştırma içindi.
- **Son istek, 11 Aralık.** “Programın desteklediği içine alırken … mp4 mov mkv … ses görüntü”, “mesela av 1 okuyabiliyor” diyerek çıktılardan ayrı olarak **girdi** kapsamını vurguladı. DXV3, DVCPRO HD, H.263I, MetaSound, DPX ve VVC düzeltmelerini, 98 açık kaydın yeniden incelemesini ve PC/GitHub/çevrimdışı sonuçlarını tek tek istedi. Son kararı Claude’un devralması ve Codex’in yalnızca bu notu göndermesidir.

**“Bitti” için aranacak kanıt.** Sorun önce gerçek uygulama yolunda tekrarlanır. Aynı örnek ve ayarlarla x264, x265 ve fiziksel RTX H.264/HEVC denenir. Çıktı tekrar açılıp tam çözülür. Vakaya göre zaman damgaları, son kare, geometri, ses, renk, boyut veya beklenen ret ölçülür. Çevrimdışı test ve GitHub sonucu, başarısızlıklar ve doğrulanamayan kayıtlarla birlikte açıklanır. Kullanıcıya verilen EXE, kaynak ve rapor aynı revizyona bağlanır. “Ömürlük” kararlılık hedefidir; sonlu bir test matrisi her olası bit akışını veya gelecek sürücüyü kanıtlamaz.

## 2. 0.17.1’den 0.23.8’e sürümler

0.17.1 tabanı 1 Aralık 2026 tarihli `57a25e4`. Tarihler aşağıda 2026 Aralık ayına aittir. Ayrıntılı kullanım [README](README.md), eski karar ve kayıtlar [CLAUDE.md](CLAUDE.md) ve [GELISTIRME.md](GELISTIRME.md) içindedir.

| Sürüm | Gün · son revizyon | Değişiklikler |
|---|---|---|
| 0.18.0 | 10 · `61bf79f` | x265 ve NVIDIA HEVC Main/Main 10, görüntüyü kopyalama, ses dahil hedef MB, elle harici ses, sessiz 10 sn A/B, kişisel profil ekleme, kişisel varsayılan ve iki onaylı fabrika ayarı kaydı. Başlat’ta kaynak/klasör/kodlayıcı kontrolü, çıktı izlerini tekrar okuma, başarısız komutu günlüğe alma. |
| 0.19.0 | 10 · `384606b` | CPU ve NVIDIA HEVC ayarları profil başına bağımsız. CRF/CQ, QP, bit hızı, kayıpsız, x265 iki geçiş, NVIDIA çok geçişli analiz, 8/10 bit, komut önizlemesi. NVIDIA ileri bakış düzeyi, UHQ/B-kare uyumu. x264 dilim boyutu ve Psy eşlemesi, H.264 NVENC GOP bit hızı dengelemesi. |
| 0.19.1 | 10 · `59c7b86` | x264’te VBV ile CRF üst sınırı. NVIDIA VBR min/max QP ve Cb/Cr ofsetleri. x265 uyarlamalı/referans B-kare, P/B ağırlıklı tahmin, QP sınırı ve renk ofsetleri. Boş alan hız ayarını korur. |
| 0.19.2 | 10 · `1e2c013` | Etkin ayarla, gerçek boyut ve FPS’te kodlayıcı ön kontrolü. A/B taraflarının bağımsız düzenlenmesi. x265 deblock tC/beta ve HEVC NVENC referans kare sayısı. |
| 0.19.3 | 10 · `fb7e9b9` | Yarım kalan yerel listeyi geri yükleme ya da vazgeçme. İlk kurulumda açık, menüden kapatılabilir. Geri yükleme sonrası Başlat kullanıcıya ait. x265 ön kontrolünde yeniden sıralanan kare zamanlarının doğrulanması. |
| 0.20.0 | 10 · `c623676` | Kişisel sekmede profil adını göstererek onaylı silme. Kalıcı ayar dosyası yazılamazsa profil tutulur. Hazır profiller, ayrı kaydedilmiş ön ayarlar ve bitmiş dosyalar korunur. |
| 0.21.0 | 10 · `a59f16a` | 1 kayıpsız/hedef MB çakışması, 2 ondalık MB ve gerçek boyut, 3 sessiz MP4, 4 okunamayan kaynağı yeniden denetleme/değiştirme, 5 önceki profile dönünce biten çıktı, 6 profil yeniden adlandırma, 7 Temizle’yi geri alma, 8 A/B’de gerçek kareyi %100 inceleme. |
| 0.22.0 | 10 · `2482fd4` | 11 son deneme ve önceki başarılı çıktı, 12 görüntü kopyalama/hedef MB çakışması, 13 yalnız tek video, 14 kişisel profili fabrika/varsayılanıyla yerel `.reliosprofil` dosyasına yazma ve dosyadan ekleme, 15 A/B sahne zamanını girme. Kodlayıcı test kapsamı genişletildi. |
| 0.23.0 | 10 · `1efc7c0` | 16 A/B öncesinde kaynak değişimini algılama, 17 yazılamayan klasörde bekleme ve aynı ayarlarla sürdürme, 18 aynı adlı ses eşleşmelerini gösterme, 19 başarılı çıktının başlangıç ayarını ön ayar yapma, 20 aynı adlı satırlara (2), (3) ekleme. |
| 0.23.1 | 10 · `4e9f326` | Dosyadan **tahmin** eden ön ayar kaldırıldı. Başarılı çıktının ayarını kaydetme kaldı. İşlem sırasında klasör değişince satır güncellenir. Çıkarılmış diskte bekleme ve iptal sınandı. |
| 0.23.2 | 10 · `61370b8` | 21 ayar yazma ve ön ayar silme hataları, 22 aynı yolda değişen çıktı, 23 aynı yolda yenilenen harici ses, 26 profil değişiminde ilk hatalı/iptal denemenin günlüğü, 31 geçersiz yedek seçiminde eski dosyayı temizleme. Ek dört senaryo: kilitli ayarla kapatma, ilk renderı iptal/profil değişimi/yeniden deneme, gerçek disk dolması, 25 bitmiş çıktılık kuyruk. |
| 0.23.3 | 10 · `1431477` | H.264 NVENC intra yenilemede referans B-kareyi kapatma. Kayıpsız x264’te hızlı P atlama ve VBV sınırlarının kaldırılması. x265 placebo + CTU 16 için uyumlu dönüşüm derinliği. |
| 0.23.4 | 10 · `8426a2e` | Ek parametre ile intra yenileme veya kayıpsız QP/CRF etkinleştirildiğinde de H.264 kurallarını uygular. Kısa GOP sürücü reddinde anlaşılır uyarı. |
| 0.23.5 | 10 · `57c41a0` | H.264 kaynakla aynı FPS seçiminde, tek/çok geçişte kaynak kare zamanlarını koruma. Hedef MB etkin ek `qp`/`crf` ile çakışırsa başlatmadan uyarı. |
| 0.23.6 | 10–11 · `159bc87` | On hata ve SDR. Geç başlayan video, eksi ses gecikmesini örneğe yuvarlama, harici sesi video sonunda kesme, son karenin sunum süresi, anamorfik kenar ekleme, NVENC kaynak seviyesi, düşük FPS otomatik GOP, çok kısa klip, uzun dosya adı, gelişmiş seçenek/hedef boyut çakışması. BT.2020/P3 SDR temel renkleri → BT.709 düzeltildi. |
| 0.23.7 | 11 · `717a957` | MKV görüntü başlangıcı, son karenin gösterim bitişi ve yeniden sıralama, kapak yerine ana video izi, seçili ses ve görüntüden boyut bütçesi, eksik SDR etiketini kareden okuma, BT.1361/SMPTE 428 renk dönüşümü ve log100/log316/bt2020c ön kontrolü. |
| 0.23.8 | 11 · `b89ea9f` | Altı kaynak düzeltmesi `f790ea2` ile geldi. İzleyen üç commit örneklerin hazırlanması, 98 çözücü denetimi ve güvenlik duvarı kapsamını değiştirdi. |

### Üç fabrika profili · 0.17.1 karşılaştırması ve onay

Yerleşik reçeteleri üreten [Varsayilanlar.cs](app/ReliosExport/Core/Ayarlar/Varsayilanlar.cs) iki uçta aynı Git blob’una sahip: `a6ee371ec7c6aeb9c1718eb13192f64ae1f1caf8`. Yeni HEVC ayarları ve kullanıcının fabrika ayarını üzerine yazma olanağı eklendi. Temiz kurulum, EXE yanındaki son ayarlar, kişisel varsayılan ve sonradan kaydedilmiş fabrika ayarı farklı sonuç verebilir.

| Profil | Temiz kurulum hedefi |
|---|---|
| TikTok | MOV, kaynak boyutu/FPS, x264 veryslow High CRF 24, VBV 8000/12000, 16 referans, ileri bakış 250, en çok 10 sn GOP. FDK AAC-LC stereo 128 kb/s, 44,1 kHz ve eşitleme açık. |
| Instagram | MOV, kaynak boyutu/FPS, x264 veryslow High CRF 23, VBV 12000/24000, kapalı GOP, 30 FPS bazında en çok 15 kare. FDK AAC-LC stereo 192 kb/s, 48 kHz, −14 LUFS ve −1 dB tepe. |
| YouTube | MOV, kaynak boyutu/FPS, x264 Main CRF 18, uygun kaynak seviyesi, VBV 34375/55000, GOP kaynak hızına ölçeklenir. FDK AAC-LC stereo 128 kb/s, 48 kHz ve eşitleme açık. |

**Çıktı hangi durumda değişti?** Kullanıcı hazır reçeteleri yeniden tasarlamamızı istemedi. Buna karşılık VFR/son kare, geç başlayan ses veya görüntü, SDR renk dönüşümü, MOV görünür alanı, kareden alınan SAR ve değişken boyutlu girdiler için ilgili hata kümelerini düzeltmemizi onayladı. Bu düzeltmeler aynı profilde zamanları, rengi, geometriyi, sesi ve dosya bitlerini değiştirebilir. Harici ses 0.23.8’de ilk çözülen örnekten başlar ve elle girilen gecikme sonra uygulanır. Üç profil ve her girdi için bit eşitliği kanıtı veya aşağıdaki 1080p60 CI sapmasını ayrıca kabul eden kullanıcı onayı yok.

**İki YouTube örneği.** `work/test-0236/youtube-kontrol/{10m,28m}/` altında iki MOV ve kodlama günlükleri var. Kaynak ve render x264 `options` kayıtlarının 46 ortak alanında 10m için 42, 28m için 40 alan eşit. Her ikisinde `threads 60→8`, `lookahead_threads 10→1`, `vbv_maxrate 4000→34375`, `vbv_bufsize 8000→55000`. 28m’de ayrıca `keyint 50→40` ve `keyint_min 26→21`. Kullanıcı bu alanları, FPS’i ve kabı hariç tutup eşleşmeyi kabul etti. 0.23.8’de aynı iki videonun 1.428 ve 260 karesi dört kodlayıcıda korundu; ölçülen en büyük kare başlangıç farkı 0 ms. Bunlar iki somut dosyanın sonucudur.


## 3. 0.23.8 durumu ve açık kayıtlar

İşlemci **AMD Ryzen 7 5700X, 8 çekirdek/16 iş parçacığı**. Ekran kartı **GeForce RTX 5060 Ti 16 GB**, ölçümde sürücü **621.47**. Aşağıdaki her satır için aynı vakayı 0.23.7’de x264, x265, H.264 NVENC ve HEVC NVENC ile yeniden ürettik. 0.23.8’de dört yolun dördünde çıktı alınıp çözüldü. GitHub Windows aynı altı vakayı iki CPU kodlayıcısıyla doğruladı.

| Kaynak | Sorun | Ölçülen sonuç |
|---|---|---|
| DXV3 HQ | YCgCo matrisli görüntü ölçekleme/renk zincirine giremiyordu. | 256×256, BT.709 sınırlı aralık. Dört çıktıda bağımsız YCgCo→RGB→BT.709 hesabıyla 8 bit Y, Cb, Cr ortalama mutlak hataları kanal başına 1 kod değerinin altında. |
| DVCPRO HD | MOV’un temiz görüntü alanı boyut kontrolünde hesaba katılmıyordu. | 960×720 kodlanmış alanın görünen kısmı 936×702. SAR 4:3 uygulanınca kare pikselli çıktı 1248×702. |
| H.263I | Başlıktaki eksik SAR yüzünden kaynak boyutu yanlış yorumlanıyordu. | Kareden 12:11 okundu. 240×180 kaynak → 260×180. Beş karenin gösterim zamanları korundu. |
| MetaSound | İlk çözülen harici ses karesi 5,312 sn’deydi. Bir saniyelik videonun ses izi kayboluyordu. | Bir saniyede 16 kHz mono karşılaştırması tam 16.000 örnek, korelasyon 0,9999987. ±250 ms gecikme × WAV/AAC × dört kodlayıcı testi ayrıca 16/16 geçti. |
| DPX | İlk karede hesaplanan kırpma diğer boyutlardaki karelere sığmıyordu. | 130×130, 140×120, 120×140 ve 140×140 karelerin tümü 640×360 hedefte ve kaynak zamanlarında korundu. |
| VVC/H.266 | Başlıktaki 16×16 ölçü, gerçekte 8×8 başlayan ilk kareyi kırpamıyordu. | 8×8 ve 16×16 iki kare, 640×360 hedefte 0 ve 0,040 saniyede kodlandı. Bu bir **girdi** testi. |

**Ek sınır.** 130×130 DPX kaynak boyutunda x264, x265 ve HEVC NVENC çıktı verdi. H.264 NVENC sürücüsü bu boyutu kabul etmedi. Uygulama ön kontrolde boyutu büyütme uyarısı gösterdi ve yarım çıktı bırakmadı. Bu yüzden yedi yerel senaryo × dört yol = **27 dosya ve 1 beklenen ret**. İlk altı vakadaki 24 dosya bu toplamın içindedir. 97 önceki regresyon, 77 önceki regresyon, 112 çapraz medya denemesi, 1.368 birim kontrolü, WPF dosya-ekleme üzerinden 19/19 kaynak ve iki kullanıcı videosuyla 8/8 dışa aktarma da geçti. Bu gruplar örtüşebilir.

### 98 çözücü

498 ses/görüntü çözücüsü içeren önceki envanterde 400 başarı, 91 örneksiz giriş ve 7 sonuçsuz deneme vardı. 0.23.8 açık olan **98 kaydı** yeniden inceledi. Her kaydın adı, sınıfı, test girdisi veya eksiklik türü [sürümlenmiş envanterde](tools/cozucu238-ornekler.json). Yerel ayrıntılar, dosya özeti, deneme çıkış kodu ve hata iletileri `work/test-0238/audit-98.json` içinde.

| 98 içindeki sonuç | Sayı | Anlamı |
|---|---:|---|
| Dosyadan gerçek görüntü/ses çözüldü | 37 | 36 dosyada GitHub CPU ile PC’deki RGB/PCM SHA-256 birebir aynı. Yerleşik `av1` çözücüsü PC’de CUDA ile doğrulandı. Genel AV1 girdi desteği ile belirli çözücü adını ayır. |
| İç filtre akışı doğrulandı | 1 | `wrapped_avframe` yerel test filtresinde üretildi. Bağımsız dosya başarısı sayılmadı. |
| Dosya biçimi olmayan iç kayıt | 2 | `anull`, `vnull`. Her iki motorda kayıtları mevcut. |
| Örnek var, temiz çözme sonucu yok | 4 | `bintext`, `idf`, `xbin` birer 640×400 RGB kare üretti, demuxer dosya sonunda hata döndürdü. `bitpacked` için kullanılan UYVY AVI, seçilen çözücüyü başlatmadı. |
| Uygun eşleşen örnek bulunamadı | 54 | Motorun listesinde bulunmak tek başına örnek çözme kanıtı değildir. İsimler aşağıda. |

Dosyadan çözülenler içinden **29 kaynak** dışa aktarma motorunda dört ayrı çıktı yoluyla sınandı, **116/116** geçti. İlk 27’sinin 108 çıktısı `audit-app.json`, son ikisinin 8 çıktısı `audit-ek8.json` içinde. Son ikisi Y216 etiketli MOV ile TARGA ve AU içinde G.726LE’dir. Uygun örnekler bazen uyumlu kaba kayıpsız yeniden paketlendi veya video yanında elle seçilmiş harici ses olarak verildi. Diğer 8 kayıt için doğrulama seçilmiş çözücü düzeyinde kaldı. Eski 400 kaydın tamamının 0.23.8’de yeniden test edildiği anlamına gelmez.

**Uygun örnek bulunamayan 54 çözücü**

agm, argo, cdtoons, cpia, cri, hymt, ipu, mscc, msp2, mvha, photocd, prores_raw, prosumer, rtv1, sga, simbiosis_imx, srgc, vmix, wcmv, acelp.kelvin, adpcm_agm, adpcm_circus, adpcm_ima_acorn, adpcm_ima_dat4, adpcm_ima_hvqm2, adpcm_ima_hvqm4, adpcm_ima_magix, adpcm_ima_moflex, adpcm_ima_mtf, adpcm_ima_pda, adpcm_mtaf, adpcm_n64, adpcm_psxc, adpcm_xmd, ahx, apac, atrac3al, atrac3plusal, atrac9, bonk, cbd2_dpcm, ftr, gremlin_dpcm, hca, interplayacm, misc4, mp3adufloat, mp3adu, pcm_lxf, pcm_sga, pcm_vidc, wavarc, wavesynth, xma1

### GitHub koşuları

| Koşu | Revizyon ve sonuç | Kapsam |
|---|---|---|
| [0.23.8 son uygulama derlemesi](https://github.com/soilespubgmobile/Relios-Export/actions/runs/48675168660) | `b89ea9f`, **başarılı** | Windows derleme, gömülü motorlar, ilk açılış, GUI, temel kodlayıcılar, 14 gerçek CPU kaynak testi, 98 çözücü kaydının yeniden incelenmesi. `kararlilik238` artifact 16470180092, `cozucu238` artifact 16468138890. |
| [Son kombinasyon matrisi](https://github.com/soilespubgmobile/Relios-Export/actions/runs/48675218214) | `b89ea9f`, **başarılı** | Sekiz sonucun içinde 4.825/4.825. 472 video, 1.188 ses, 114 çapraz, 312 varsayılan, 45 kenar, 266 NVIDIA komut kontrolü, 2.428 derin senaryo. Hosted Windows fiziksel RTX kodlama yapmadı. |
| [Ayrı FFmpeg doğrulaması](https://github.com/soilespubgmobile/Relios-Export/actions/runs/48675297449) | `b89ea9f`, **tamamlandı, başarısız** | 13 TikTok videosu eski 0.3.0 komut dizisinden farklı çıktı. İkinci grupta 2 fark var. YouTube yatay 1080p60 örneğinde sabit FPS beklenirken değişken kare süreleri [256, 272] raporlandı. TikTok H.264 NVENC komutunda eski scale=trunc(...) metni aranıyor. Komut farkı ile ölçülmüş FPS farkı ayrı ele alınmalı. |
| [İlk 0.23.8 denemesi](https://github.com/soilespubgmobile/Relios-Export/actions/runs/48669519114) | `f790ea2`, başarısız | Örnek sunucusunun DNS adı çözülemedi. SHA-256 ve TLS doğrulaması korunarak örnek hazırlığı ağ engelinden önceye alındı. [Yeniden deneme](https://github.com/soilespubgmobile/Relios-Export/actions/runs/48673269183) başarılı. |
| [Ara uygulama işi](https://github.com/soilespubgmobile/Relios-Export/actions/runs/48674200978) ve [ara matris](https://github.com/soilespubgmobile/Relios-Export/actions/runs/48674288311) | `bf4eb6c`, ikisi de başarılı | Son CI değişikliği altı vakayı ve çözücü taramasını güvenlik duvarı açık pencereye taşıdı. |

**Çevrimdışı doğrulama.** Son uygulama işinde dış bağlantı engelliyken temel çıktı, altı kaynağın 14 CPU senaryosu ve çözücü denetimi çalıştı. Windows Security pozitif kontrolü engellenen deneme bağlantısını yakaladı. Testin izlediği uygulama ve motor yollarına ait bağlantı olayı görülmedi. Yerel programda 25 doğrudan derleme başvurusunun 0’ı System.Net. Paket içinden çıkarılan `ffmpeg.exe`, `ffprobe.exe`, `hevc.exe` derlemelerinde `--disable-network` doğrulandı. Üçü HTTP girdisini `Protocol not found` ile reddetti. Yerel asıl uygulama ve CLI ölçümleri fiziksel RTX/CPU ile, güvenlik duvarı/olay günlüğü deneyi GitHub Windows’ta yapıldı. CI örnek indirme ve GitHub erişimi geliştirme tarafındadır.

**Kararlı sürüm için devralana kalanlar.** Ayrı FFmpeg koşusundaki hataların günlük ve örnek bazında nedeni açık. Eski doğrulayıcı beklentisi, kaynak hazırlığı veya ürün regresyonu ayrımı henüz yapılmadı. 54 örneksiz ve 4 sonuçsuz kaydı başarı hanesine ekleme. Son teslim klasörünü aşağıdaki son EXE ve kaynak revizyonuyla eşleme, metin raporunu/kanıt ZIP’ini oluşturup doğrulama ve kullanıcıya nihai durum sunma işi devredildi.

## 4. Bilgisayardaki dosyalar ve tekrar üretme

Bu bölümde `KÖK` şu gerçek dizindir: `C:\Users\relio\Documents\Codex\2026-12-09\i`. `LAB` = `KÖK\work\test-0238`. Dizinler kullanıcı isteğiyle kaydedildi. Delillerin ve kişisel ayarların kendileri bu notla yayımlanmadı.

| Konum | İçerik |
|---|---|
| `C:\Users\relio\.codex\worktrees\export-0.23.8\Relios-Export` | Etkin Git çalışma kopyası. Önceki 0.23.3–0.23.7 dalları aynı üst dizinin ilgili sürüm klasörlerinde. `KÖK\work\ReliosExport0191` 0.23.2 dalında, `KÖK\work\Relios232Dort` dört senaryoluk ayrı test dalında. |
| `C:\Users\relio\Downloads\Yeni klasör (2)\Relios Export 0.17.1 yedek\` | Kullanıcının başlangıç EXE’si, ayarlar.json, kaynak ZIP’i, Git bundle, onaylı FFmpeg ZIP’i ve notları. Açılmış kaynak `KÖK\work\export0171-kaynak\relios-export-0.17.1`. XviD4PSP referansı `C:\Users\relio\Downloads\XviD4PSP-win64.zip`. |
| `KÖK\outputs\Relios Export <sürüm>\` | 0.18.0’dan 0.23.8’e yukarıda listelenen her sürümün ayrı yerel klasörü ve ayarlar.json kopyası. Eski sürüm klasörlerinde kullanım/doğrulama raporları var. 0.23.6 ve 0.23.7’de test özetleri ve ölçümler de var. |
| `KÖK\outputs\Relios Export 0.23.8\` | Devir anında **üç dosya** var. `Relios Export.exe` 0.23.8+`f790ea2`, SHA-256 `12dd43302c762454b9390b33a1f7402a41dfe0316a8189587c9a22cc99c8fed8`. `Relios-Export-0.23.8-kaynak.zip` Git arşiv yorumundaki commit `bf4eb6c`. `ayarlar.json` 0.23.7 kopyasıyla birebir aynı, SHA-256 `efd55def930879a94b034da04ad87cb6c61508541dc53c02356d6994d41c03a3`. Bu üçlü son revizyona eşlenmiş nihai paket değildir. |
| `LAB\teslim-paket\Relios Export.exe` | Son ürün revizyonundan 0.23.8+`b89ea9f` yerel tek EXE. SHA-256 `300b27b570b105b0aa9d5411c70cae31006766de4f0031c841d96ba9123638c3`. Son Smoke `LAB\teslim-smoke\ReliosExport.Smoke.exe`. Ara EXE’ler `LAB\paket` (`f790ea2`) ve `LAB\final-paket` (`bf4eb6c`). |
| `LAB\sources`, `before`, `final-exact`, `teslim238`, `teslim-offline` | Altı kaynak ve önce/sonra gerçek çıktılar. `before.json`, `exact-24.json`, `teslim238\sonuc.json`, `dxv-renk.json`, `metasound-gecikme.json`, `teslim-unit.log`, `teslim-offline.log`, `offline-protokoller.json`. |
| `LAB\audit-input`, `synthetic`, `ci-samples`, `audit-prepared` | Arşiv kaynakları, üretilmiş örnekler ve kayıpsız paketlemeler. `audit_catalog.py`, `generate.py`, `supplement.py`, `more.py`, `audit_verify.py`, `test_inputs.py`. `audit-98.json`, `audit-app.json`, `audit-ek8.json`, `teslim-pc-98.json`. |
| `LAB\reg236`, `reg237`, `medya.json`, `ui.json`, `user\kullanici.json` | Önceki hata kontrolleri, çapraz medya, gerçek WPF dosya ekleme ve kullanıcı örneklerinin dört kodlayıcıyla sonuçları. Kişisel girdiler `D:\Edit Videoları\MrBeast\10m.mp4` ve `28m.mp4`. |
| Diğer test klasörleri | `KÖK\work\dort232-lab`, `uc-hata-0233`, `uc-hata-0234`, `test-0235`, `test-0236`, `test-0237`. 0.23.7 motor envanteri `work\test-0237\cozucu-envanteri.json`. SDK `KÖK\work\sdk11\dotnet.exe`. |
| `LAB\collect.py`, `matrix.py`, `deliver.py` | Yerel GitHub sonuç toplama, matris birleştirme ve rapor/paket hazırlama yardımcıları. `deliver.py` çalıştırılmadan devredildi. Beklediği `github-build.json`, `github-matrix.json`, `matrix-counts.json` ve logları kontrol et. Yerel `github-cozucu238.json` ve `github-kararlilik238.json` adları tek başına son koşuya aidiyet ispatlamaz; son artifact kimlikleri üstte. |

“**0.23.8 teslim paketi ve çözücü raporu**” iş başlığının hedefi son EXE, aynı Git revizyonunun kaynak ZIP’i, ayarlar kopyası, `0.23.8 - Test sonuçları.txt`, `0.23.8 - 98 çözücü tek tek.txt` ve `0.23.8 - Test kanıtları.zip` idi. Son üçü bu klasörde henüz yok. Ham JSON ve loglar LAB’da mevcut. Not, bu dosyaların teslim edildiği anlamına gelmez.

**RTX ölçümü nasıl yapıldı?** Dört ayrı ayar değeri `Video.Kodlayici=X264`, `X265`, `Nvenc`, `HevcNvenc` ile uygulamanın kendi işlem hattını çağıran Smoke kullanıldı. Kaynakların SHA-256 değerleri manifestten denetlendi. Her çıktı yeniden açıldı ve ses/görüntü tam çözüldü. Karşılaştırmalar seçilen testte geometri, karelerin sunum zamanları, renk veya PCM dalga biçimi üzerinden yapıldı. Ön kontrolün sürücü reddi ayrı kayda girdi. Tekrar üretim için, depo kökünde Windows PowerShell’de, yeni bir sonuç klasörüyle:

```powershell
$lab = 'C:\Users\relio\Documents\Codex\2026-12-09\i\work\test-0238'
python -X utf8 tools/kararlilik238.py --smoke "$lab/teslim-smoke/ReliosExport.Smoke.exe" --sources "$lab/sources" --out "$lab/tekrar-238" --gpu
python -X utf8 tools/cozucu238.py --samples "$lab/ci-samples" --ffmpeg "$lab/teslim-smoke/ffmpeg/ffmpeg.exe" --report "$lab/tekrar-cozucu238.json"
```

İkinci betik CI ile aynı örnek aralıklarını kullanır. CUDA gerektiren yerleşik AV1’in yerel doğrulaması `audit_verify.py` ve `audit-98.json` içinde. [Asıl regresyon betiği](tools/kararlilik238.py) ve [çözücü denetimi](tools/cozucu238.py) ürün kodundan ayrıdır. Sürümlenmiş `tools/kodlayici-ornekleri/cozucu238.zip` sentetik örnekleri içerir. Diğer örnekler CI hazırlığında kaynaktan indirilip özetle doğrulanır. Müşterinin videolarını veya özel ayarlarını test dalına eklemek bu yöntemin gereği değildir.

**Git durumu.** Devir notundan önce `git worktree list` ile bulunan sekiz çalışma kopyasında da `git status --porcelain` boştu. Etkin çalışma kopyasında Git’in yok saydığı `app/ReliosExport/{bin,ffmpeg,obj}/`, `tools/ReliosExport.Smoke/{bin,obj}/` ve `tools/__pycache__/` mevcut. LAB, outputs ve orijinal yedek Git çalışma kopyasının dışında. Bunların hiçbiri bu devirde silinmedi veya taşınmadı.

## 5. Test dalları ve GitHub iş akışlarının ömrü

Kalıcı olan **ürün dalındaki test tarifleri**: mevcut [app-build.yml](.github/workflows/app-build.yml) içine paketleme, yerel test hazırlığı, pencere, çevrimdışı ve regresyon adımları eklendi. Mevcut [kombinasyon.yml](.github/workflows/kombinasyon.yml) kodlayıcı kapsamı için genişletildi. [.github/actions/hevc-motoru](.github/actions/hevc-motoru/action.yml) sabitlenmiş FFmpeg 9.0.3, x265 4.3 ve NVENC başlıklarından ek HEVC motorunu hazırlayan bileşik action’dır. Ana motorun kabul kaydı `ffmpeg-build/ONAYLI_DERLEME` ve `ONAYLI_SHA256` içindedir. [ffmpeg-dogrula.yml](.github/workflows/ffmpeg-dogrula.yml) daha eski, ayrı bir motor ve uçtan uca doğrulama işidir. Actions’a ürünün çevrimdışı çalışma zamanında bağımlılık yoktur.

Aşağıdaki dallar o sürümde **PC’de gerçekten kodlanmış NVIDIA çıktılarını** ayrı Windows koşusunda tekrar okumak, hash, tam çözme ve sürüme özel ölçümleri kontrol etmek için tutuldu. GitHub-hosted Windows’un aynı kartta yeniden kodlama yaptığı sonucunu bunlardan çıkarma. Bunlar sürüme bağlı kanıt dallarıdır. Ürün dağıtımının, otomatik güncellemenin veya kalıcı bir self-hosted RTX servisinin parçası değiller. Dalların otomatik silinme tarihi yok. Devirde mevcut dallar korundu. Actions artifact’larının ömrü deponun saklama süresine bağlıdır.

| Dal | Daldaki ek tarif | Doğrulanmış son koşu |
|---|---|---|
| `test/export-0.23.3-rtx` | `rtx-0233.yml` | [48609160363](https://github.com/soilespubgmobile/Relios-Export/actions/runs/48609160363), başarılı |
| `test/export-0.23.4-rtx` | `rtx-0234.yml` | [48617785845](https://github.com/soilespubgmobile/Relios-Export/actions/runs/48617785845), başarılı |
| `test/export-0.23.5-rtx` | `rtx-0235.yml` | [48631014375](https://github.com/soilespubgmobile/Relios-Export/actions/runs/48631014375), başarılı |
| `test/export-0.23.6-rtx` | `rtx-0236.yml` | [48650097671](https://github.com/soilespubgmobile/Relios-Export/actions/runs/48650097671), başarılı |
| `test/export-0.23.7-rtx` | `rtx-0237.yml` | [48663023223](https://github.com/soilespubgmobile/Relios-Export/actions/runs/48663023223), başarılı |
| `test/export-0.23.7-rtx-final` | Son 0.23.7 çıktıları için `rtx-0237.yml` | [48664361460](https://github.com/soilespubgmobile/Relios-Export/actions/runs/48664361460), başarılı |

`test/0.23.2-dort-senaryo` ayrıca dört eski senaryonun test dalıdır. Disk/pencere işi [48596345103](https://github.com/soilespubgmobile/Relios-Export/actions/runs/48596345103) başarılı, o günkü CPU regresyon işi [48596345363](https://github.com/soilespubgmobile/Relios-Export/actions/runs/48596345363) başarısızdı. Takip eden düzeltmeler 0.23.3–0.23.5 geçmişinde bulunur. Devirde `test/export-0.23.8-rtx` adlı bir uzak dal yok. 0.23.8 için fiziksel kart kanıtı yerel, CPU ve çevrimdışı kontroller ürün dalındaki Actions işindedir.
