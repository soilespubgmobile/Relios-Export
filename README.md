# Relios Export

Windows için çevrimdışı video dışa aktarma programı. TikTok, Instagram ve YouTube hazır profillerle gelir.

## 0.24.0

TikTok'un fabrika ayarı HEVC (x265) oldu: slow, CRF 24, en yüksek bit hızı 6000 kb/s (tampon 12000 kb), ileri bakış 60 kare, SAO açık ve sınırlı (limit-sao, yeni ayar), iş parçacığı sayısı x265'in; anahtar kare için hedef 10 sn, kapalı GOP; boyut ve kare hızı kaynakla aynı; MOV (hvc1). Ses FDK AAC 128 kb/s 48 kHz; ses yüksekliği -14 LUFS'a iki yönde getirilir (kısık ses yükseltilir, yüksek ses kısılır). Ayarlar oyun kayıtlarında ve TikTok'un yeniden kodlamasının benzetiminde ölçülerek seçildi: eski x264 TikTok ayarına göre dosya oyun kliplerinde yaklaşık %22, gerçek bir OBS kaydında %11 küçük; 6000 sınırında ileri bakış 60 aynı boyutta en zor karelerin kalitesini artırıyor (CRF 25 / 26, daha büyük tampon ve slower bu ölçütte daha kötü). Instagram ve YouTube'un fabrika ayarları değişmedi.

Ayar geçişi: hiç değiştirilmemiş 0.16.0–0.23.9 TikTok ayarı (görüntü ve ses ayrı ayrı) yeni fabrika ayarına geçer; değiştirilmiş ayar, ön ayarlar, kendi varsayılan, kayıtlı fabrika ayarı ve kişisel profiller olduğu gibi kalır. Eski sürümün yarım listesi geri yüklenirse liste kendi ayarıyla biter; hazır profilin geçişi uygulama yeniden açıldığında bekleyen listeden bağımsız tamamlanır. Elle değişiklik yapıldığında ya da ön ayar yüklendiğinde bu seçim korunur.

Değişken kare hızlı kaynakta x265 için kareler çözücünün otomatik seçtiği iş parçacığı sayısıyla okunur. CRF'de karelerin çoğunun hızı, bit hızı, iki geçiş, CBR ve hedef MB kiplerinde ortalama kare hızı (çözülen kare sayısı / görüntü süresi) kullanılır. VBV her saniyeye kesin bir sınır koymaz. x265'te bekleyen satırda “tahmini” boyut yazar (en yüksek bit hızına göre; kesin sınır değildir). HEVC'nin ara dosyası çıktının yanında, işe özel klasörde durur; iş bitince, iptalde ve hatada silinir; boş alan uyarısı onu da sayar. İki geçişin küçük istatistik dosyaları geçici klasörde tutulur. Ara klasör silinemezse ya da kodlama sırasında kaynak değişirse satırda uyarı gösterilir ve günlük yazılır. Kodlayıcı adları: “H.264 · x264 (işlemci)”, “H.264 · NVENC (NVIDIA)”, “HEVC / H.265 · x265 (işlemci)”, “HEVC / H.265 · NVENC (NVIDIA)”.

Bilgi: HEVC MOV dosyasını Windows'un kendi oynatıcısında açmak için “HEVC Video Uzantıları” gerekir. 0.24.0'ın ayar dosyası 0.23.9 ile açılırsa 0.23.9 bu sürümde kaydedilen ayarları fabrika ayarına döndürür: eski sürüme dönülecekse o sürüm kendi klasöründeki ayar dosyasıyla açılmalı. 0.17.1 x265'i bilmez; TikTok'u x264 ayarıyla açar.

## 0.23.9

“Kaynakla aynı” kare hızında karelerin zamanı kaynağa göre seçilir. Kareleri kare hızının ızgarasına oturan kaynak 0.17.1’deki gibi sabit kare hızıyla çıkar; değişken kare hızlı ya da ızgaraya oturmayan kaynağın zamanları 0.23.5’teki gibi korunur. Aynı kural x264, x265, H.264 ve HEVC NVIDIA kodlamasında, tek ve çok geçişte geçerlidir. Çok geçişte geç başlayan görüntünün başı artık çoğalmaz.

Bilinen sınır: ızgaraya yarım kare kaymış sabit kare hızlı kaynak (ör. 24 fps MKV ile 48 kHz AAC) zamanları korunarak çıkar.

Doğrulamayı geçemeyen çıktı silinmez: `.dogrulanamadi` ekli adla saklanır ve günlük yazılır. Hedef boyutu aşan çıktı bir kez daha düşük bit hızıyla kodlanır; ikinci kodlama da aşarsa ya da ikinci kodlamanın görüntü bit hızı 32 kb/s'nin altına inecekse çıktı `.hedef-asildi` ekli adla saklanır, günlükte neden yazar. Yarım kalan liste bozuk olsa da program açılır. Kişisel profillerin adları ve dosya ekleri çakışmaz. Ağ yolu, sanal sürücü (subst) ya da bağlantı üzerinden de reddedilir. Boş alan yalnızca WAV ses kesin sığmıyorsa dışa aktarmayı durdurur; diğer durumlarda uyarı gösterilir.

## 0.23.8

DXV3 HQ görüntüsü YCgCo matrisinden BT.709’a çevrilir. Kaynak boyutunda DVCPRO HD aktarılırken MOV dosyasının görünür alanı, H.263I aktarılırken çözülmüş karenin piksel oranı kullanılır. DPX ve VVC akışında kare boyutu değiştiğinde ortadan kırpma yeni kareye göre hesaplanır. Harici sesin ilk örneği videonun başlangıcına yerleştirilir. Kullanıcının ses gecikmesi ayarı bundan sonra uygulanır.

## 0.23.7

MKV kaynakta geç başlayan görüntünün süresi ve kaynak kare hızındaki son karenin gösterim bitişi korunur. MP4 kapak resmi, asıl görüntü izinden ayrılır. Hedef boyut hesabı videonun süresini ve seçilen sesin çıktıdaki süresini kullanır.

Eksik SDR renk bilgileri karelerden tamamlanır. BT.1361 ve SMPTE 428 aktarımları BT.709’a dönüştürülür. Gömülü motorun dönüştüremediği log100, log316 ve BT.2020 sabit parlaklık tanımları için Başlat öncesinde açıklama gösterilir.

## 0.23.5

H.264 işlemci ve NVIDIA kodlamasında “Kaynakla aynı” seçeneği, değişken kare hızlı kaydın gösterim zamanlarını tek ve çok geçişli kodlamada korur. Hedef boyutu ile etkin x264 ek parametresi `qp` veya `crf` çakıştığında Başlat düğmesi kapanır. Uyarıdan ek parametreleri düzenleyebilir veya boyut sınırını kaldırabilirsin.

## 0.23.4

H.264 NVENC, ek parametrelerle etkinleştirilen intra yenilemede de referans B-kareleri kapatır. x264, kayıpsız modu belirlerken ek parametrelerdeki etkin QP veya CRF değerini kullanır. NVIDIA sürücüsü kısa GOP nedeniyle kodlamayı reddettiğinde uygulama anahtar kare aralığını artırmayı veya B-kare sayısını azaltmayı önerir.

## 0.23.3

H.264 NVIDIA kodlamasında intra yenileme açıkken referans B-kare kullanımı devre dışı kalır. B-kare sayısı korunur. x264 kayıpsız kodlamada renk örneklerini korumak için hızlı P atlamayı kapatır ve VBV sınırlarını uygulamaz. x265, `placebo` ile 16 piksellik CTU seçildiğinde desteklenen dönüşüm derinliğini kullanır.

## 0.23.2

Ayarlar diske yazılamadığında pencere uyarı gösterir. **Yeniden dene** geçerli ayarları tekrar kaydeder. Silinemeyen ön ayar listede kalır. Geçersiz bir profil yedeği seçersen geçerli bir dosya seçinceye kadar **Profili ekle** düğmesi kapanır.

Program, pencereye döndüğünde aynı yoldaki harici sesin ve başarılı çıktının boyutunu ve son yazma zamanını kontrol eder. Değişen sesin süre ve kanal bilgileri yeniden okunur. Çıktı değişmişse ön ayarı kaydederken son başarılı işlemin ayarlarını kullandığını görürsün. Bir videonun ilk dışa aktarma denemesi hata verirse profil değiştirdikten sonra da o oturumda hata ayrıntısına ve günlüğüne dönebilirsin.

## 0.23.1

Satır menüsünde ön ayar kaydı için **Bu çıktının ayarlarını ön ayar olarak kaydet…** seçeneğini kullanabilirsin. Bu komut o profille başarıyla oluşturulan dosyada görünür. İşlem sırasında kayıt klasörünü değiştirirsen, önceki klasörde biten videonun satırı işlem biter bitmez güncellenir.

## 0.23.0

Farklı klasörlerden gelen aynı adlı videolar listede `final.mp4`, `final.mp4 (2)`, `final.mp4 (3)` olarak görünür. İmleci adın üzerinde tutarak kaynağın tam yolunu görebilirsin. Aynı klasörde videoyla aynı adı taşıyan birden fazla ses varsa, satırın durum ipucu otomatik seçilen sesi ve diğer eşleşmeleri gösterir.

A/B karşılaştırması kaynak videonun boyutunu ve son yazma zamanını denetler. Dosya aynı yolda değişmişse bilgilerini yeniden okur. Başarılı bir çıktının satır menüsündeki **Bu çıktının ayarlarını ön ayar olarak kaydet…** komutu, o video için işlem başlatılırken seçilen ayarları saklar.

Kayıt klasörüne yazılamazsa sıra o videoda bekler. **Yeniden dene** aynı klasörü kullanır. **Klasör seç…** ile yeni bir yerel klasör seçtiğinde işlem aynı videodan, başlangıçtaki ayarlarla devam eder. **İptal** beklemeyi de sonlandırır.

## 0.22.0

Videonun **⋯ → Yalnız bu videoyu işle** komutu tek satırı mevcut profil ile işler. Yeniden deneme iptal edilirse veya hata verirse satır son denemeyi gösterir. Önceki başarılı dosyaya aynı menüden ulaşabilirsin.

Görüntü kopyalama ve hedef boyut birlikte seçildiğinde Video → Kodlayıcı bölümünde boyut sınırını kaldırabilir veya başka bir kodlayıcı seçebilirsin.

Kişisel profilin **⋯ → Profili dosyaya kaydet…** komutu güncel ayarlarını, fabrika ayarını ve varsa kişisel varsayılanını yerel bir `.reliosprofil` dosyasına yazar. **＋ Profil ekle → Dosyadan ekle…** ile yeni bir sekmeye yüklenir. A/B sahne başlangıcı saniye, dakika:saniye veya saat:dakika:saniye kabul eder.

Kodlayıcı testleri GitHub’da x264, x265 ve görüntü kopyalama ile dosya üretir. NVIDIA seçeneklerinde üretilen komutları denetler. NVIDIA ekran kartı olan bir bilgisayarda aynı testler `tools/kodlayici_kapsami.py --smoke <Smoke.exe> --sonuc kodlayici.json --gpu` ile gerçek kodlama yapar.

## 0.21.0

Kayıpsız kodlama ve hedef boyut çakıştığında Video → Kodlayıcı bölümünde birini seçebilirsin. Hedef ve çıktı boyutlarında 1 MB = 1.000.000 bayttır. Sessiz MP4 çıktısı, önceki ses ayarı WAV olsa da MP4 kalır.

Okunamayan dosyanın ⋯ menüsünden yeniden denetleyebilir veya kaynağını seçebilirsin. Aynı oturumda önceki profile dönünce tamamlanan çıktı tekrar görünür. Kişisel profilin ⋯ menüsünden adını değiştirebilirsin. Temizle sonrasındaki Geri al listeyi o oturumda geri getirir. A/B penceresinde Kareyi %100 incele iki asıl çıktının aynı andaki karelerini gösterir. İki görünüm birlikte kaydırılır.

## 0.20.0 kişisel profili silme

Kendi eklediğin sekmede **⋯ → Profili sil…** ile profil adını kontrol edip silmeyi onaylayabilirsin. Videolar ve ayrıca kaydettiğin ön ayarlar korunur. Seçili profili silince program onun temel aldığı hazır profile döner. Silinen profile bağlı yarım kalan liste de geri yüklendiğinde bu hazır profilin ayarlarını kullanır.

## 0.19.3 yarım kalan liste

**Videolar → ⋯ → Yarım kalan listeyi hatırla** başlangıçta açıktır. Bekleyen dosyalar, elle seçilen sesler, profil ayarları ve çıktı klasörü yerel olarak saklanır. Uygulamayı yeniden açtığında **Geri yükle** listeyi getirir. Kodlama **Başlat** ile başlar. Yarım kodlanan video baştan alınır ve hazır durumuna geçmiş videolar geri yüklenmez.

**Listeyi sil** saklanan oturumu temizler. Özelliği menüden kapatmak kaydı siler ve o andan sonra yeni kayıt oluşturulmasını durdurur. Sıradaki işler ve video dosyaları korunur. Son iş tamamlanınca veya açık liste temizlenince kuyruk kaydı kendiliğinden silinir.

## 0.19.2 dışa aktarma ve karşılaştırma

Başlat ön kontrolü, seçilen kodlayıcıyı çıktı boyutu ve kare hızında sınar. x265 için üç test karesi, diğer kodlayıcılar için bir test karesi kullanır. H.264 işlemci ve NVIDIA için profil, piksel biçimi ve kodlayıcı ayarları da kullanılır. Aynı kuyrukta etkin ayar veya boyut değiştiğinde deneme tekrarlanır.

A/B sahne karşılaştırmasında A ve B için aynı kodlayıcıyı seçebilir, her tarafın ayrıntılarını kendi ayar düğmesinden değiştirebilirsin. Kazananı seçmek o kodlayıcının ayarlarını profile uygular. On saniyelik örnek sessiz ve boyut sınırı kapalı hazırlanır. Asıl dışa aktarmanın sesi ve boyut hedefi profilde saklanır.

HEVC işlemci tarafında blok kenarı filtresi ve iki ofseti (tC, beta), HEVC NVIDIA tarafında referans kare sayısı bulunur. Boş değerler hız ayarı veya sürücünün seçimini kullanır. Kayıpsız x265 kodlamasında blok kenarı filtresi geçersizdir.

## 0.19.1 kodlayıcı ayarları

| Kodlayıcı | Yeni ayrıntılı ayarlar |
| --- | --- |
| H.264 işlemci (x264) | Etkin VBV ile CRF üst sınırı. En yüksek bit hızı ve tampon girildiğinde, hedef CRF’den büyük bir değer zor sahnelerde kalite düşüşünü sınırlar. |
| H.264 NVIDIA ve HEVC NVIDIA | VBR için en küçük ve en büyük QP. Cb ve Cr renk bileşenleri için ayrı QP ofsetleri. |
| HEVC işlemci (x265) | Uyarlamalı B-kare seçimi, referans B-kareleri, P ve B karelerinde ayrı ağırlıklı tahmin, en küçük ve en büyük QP, ayrı Cb ve Cr QP ofsetleri. |

Yeni alanlar isteğe bağlıdır. Boş bırakılan alan hız ayarını korur. NVIDIA VBR’de yalnız en büyük QP yazıldığında alt sınır 0 kullanılır. Kayıpsız modda QP sınırları ve renk ofsetleri uygulanmaz. Hedef MB ile bit hızı yeniden hesaplanır. Sıkı bir kalite sınırı yüzünden dosya verilen boyuta sığmazsa uygulama başarı bildirmeden durur.

## 0.19.0 kodlayıcı ayarları

**Video → Kodlayıcı → Tüm HEVC ayarları…** seçili işlemci veya NVIDIA kodlayıcısının ayarlarını açar. Ana sekmede kodlama modu, hız, içerik ayarı, bit derinliği ve bit hızı seçilir. Kare ve kalite sekmesinde kodlayıcıya özgü seçenekler, Komut sekmesinde uygulanacak parametreler görülür. Tamam değişiklikleri kaydeder. İki kodlayıcının ayarları her profilde ayrı saklanır.

x265 sabit kalite, sabit QP, ortalama bit hızı, iki geçiş, CBR ve kayıpsız görüntü kodlayabilir. NVIDIA HEVC tarafında CQ, QP, VBR, CBR ve kayıpsız modlar vardır. NVIDIA çok geçişli analizini çeyrek veya tam çözünürlükte yapabilir. NVIDIA H.264 ve HEVC için ileri bakış derinliği pozitifse 0–3 analiz seviyesi seçilebilir. NVIDIA HEVC’nin UHQ ayarı B-kare sayısını 4 veya otomatik kabul eder. Hedef MB, ses dahil çıktı dosyasını sınırlar ve bit hızını belirler. Kayıpsız HEVC için hedefi sıfıra ayarlayın. Kayıpsızlık kodlayıcıya ulaşan kareleri kapsar. Seçtiğiniz ölçekleme, kare hızı ve renk dönüşümü kodlamadan önce uygulanır.

x264 için en büyük dilim boyutu (bayt) ve NVIDIA H.264 için CBR/VBR modlarında GOP bit hızı dengeleme eklendi. x264 Psy-RD ve Psy-Trellis kutularından biri doldurulduğunda diğerinin değeri seçili içerik ayarından alınır.

## 0.18.0 kullanımı

- **＋ Profil ekle** ile adını yaz ve başlangıç ayarlarını kopyalayacağın profili seç. Her profilin son ayarları, kişisel varsayılanı ve fabrika ayarı ayrı saklanır.
- **Video → Kodlayıcı** altında işlemci için **HEVC / H.265 · x265**, NVIDIA için **HEVC / H.265 · NVENC** bulunur. **10 bit** kapalıyken Main 8 bit, açıkken Main 10 kullanılır. Kalite değeri düştükçe hedef kalite yükselir. 10 bit seçiminde de HDR kaynaklar mevcut BT.709 SDR dönüşümünden geçer.
- Aynı menüde **Görüntüyü kopyala** seçeneği video izini yeniden kodlamadan sesi değiştirir. **Hedef boyut** ses dahil ondalık MB sınırıdır. Sıfır yazıldığında kapanır ve kalite ayarı kullanılır.
- Video satırındaki **⋯** menüsünden farklı adlı bir ses dosyası seçilebilir veya başlangıcı seçilen en çok 10 saniye iki kodlayıcıyla karşılaştırılabilir. A/B önizleme sessiz çalışır ve her iki örneğin dosya boyutunu ve kodlama süresini gösterir.
- **Varsayılan → Şu anki ayarları fabrika ayarı yap** iki onayla seçilen profilin fabrika ayarını kaydeder. **Başlat** kaynak dosyaları, çıktı klasörü ve seçilen kodlayıcıyı yerelde kontrol eder. Biten dosyanın video ve ses bilgileri son ad verilmeden önce yeniden okunur.

GitHub Actions, onaylı 9.0.3 ana motorunun SHA-256 değerlerini doğrular. Görüntü kodlamasında kullanılan ek HEVC motoru FFmpeg 9.0.3, x265 4.3 ve NVENC başlıkları 13.1.15.0 kaynaklarından derlenir. Sürümler ve kaynak kimlikleri `tools/build-hevc.sh` içinde sabittir. Çalışma anında üç araç da tek EXE içinden açılır. Windows test makinesi `tools/offline-check.ps1` ile giden bağlantılar engellenmişken derlemeyi sınar.


- `app/ReliosExport/` : Program (.NET 11 WPF, tek exe; FFmpeg içinde). Arayüz Relios Vision / Relios Color /
  Relios Audio ile aynı tasarım dilinde.
  - Her profilin (TikTok, Instagram, YouTube) kendi ayarları vardır; sağdaki ayar panelinde üç bölüm:
    Video (çözünürlük, kare hızı, x264 / x265 / NVENC), Ses (kaynak, gecikme, seviye, örnekleme, kanal,
    FDK AAC / WAV) ve Anahtar kare. x264, NVENC ve FDK AAC'nin bütün ayarları XviD4PSP'deki gibi
    sekmeli pencerelerde. Ayarlar adıyla ön ayar olarak kaydedilebilir.
  - TikTok varsayılanı (0.24.0): x265 (HEVC, 8 bit Main) slow, CRF 24, en yüksek bit hızı 6000 kb/s (tampon 12000 kb), ileri bakış 60 kare, SAO açık ve sınırlı (limit-sao, yeni ayar),
    iş parçacığı sayısı x265'in; anahtar kare için hedef 10 sn, kapalı GOP; boyut ve kare hızı kaynakla aynı; MOV (hvc1).
    Ses FDK AAC-LC 128 kb/s 48 kHz stereo; ses yüksekliği -14 LUFS'a iki yönde getirilir (kısık ses yükseltilir, yüksek ses kısılır).
    60 saniyelik videonun boyutu yaklaşık 46 MB olarak tahmin edilir (bekleyen satırda "tahmini" yazar). TikTok yüklenen videoyu
    kendisi yeniden kodlar: TikTok'un kendi sayfalarındaki video bilgisine göre 1080p sürümü H.265, dikey 1080×1920
    60 fps PUBG videolarında 2,2–2,4 Mb/s (bütün 1080p 60 fps örneklerde 1,6–3,4 Mb/s); 60 fps yalnızca 1080p sürümde
    kalıyor, 720p ve 540p 30 fps.
    **Önceki x264 sürümlerindeki ölçümler** (0.14.0'da 6000, 0.16.0'da 8000, `tools/tiktok_calisma.py`, `tiktok-calisma.yml`): yedi 1080p60 oyun videosu (Xiph'in
    herkese açık oyun kayıtları) ve kullanıcının PUBG kaydı her ayarla kodlanıp bu dönüşümün benzetiminden (x265,
    1080p60 2,3 Mb/s; 720p30 1,2 Mb/s) geçirildi, kalite kaynağa göre VMAF (telefon modeli dahil), PSNR, SSIM ve
    bantlanma (CAMBI) ile ölçüldü. Zor sahnelerde CRF 24'ün 12–20 Mb/s'i boşa gidiyor: 6000 kb/s üst sınırla dosya
    %26–52'ye iner (kullanıcının 25 sn'lik kaydı 28,6 MB → 17,2 MB), TikTok sonrası kalite farkı telefon VMAF'ında
    ortalama −1,5 (görülebilir fark ≈ 6), bantlanma artmıyor; 8000 kb/s'te −0,7, 4000 kb/s'te −3,8. Üst sınırın
    altında kalan (kolay) sahneler CRF 24'le aynı. x264'ün 22 farklı ayarı da (psy, AQ, qcomp, deblock, tesa,
    subme 11, 16 B-kare, placebo) denendi: TikTok sonrası kazanç ±0,5 VMAF'ı geçmedi, ölçüm puanını artıranlar
    bantlanmayı artırıyor ya da 1,5–3,7 kat yavaş; hız ayarının değerleri kaldı.
    0.16.0'da üst sınır 8000 kb/s (kullanıcı seçti, kalıcılık için): yüklenen video kalıcı, TikTok ileride kalitesini
    artırırsa yüklenen dosyanın kalitesi önem kazanır; dosya boyutu yalnızca yükleme anında önemli. Kullanıcının
    kaydının tamamında (SSIM, dosya / TikTok benzetimi sonrası): sınırsız 28,6 MB 0,9626 / 0,8729; 8000 / 12000 22,1 MB
    0,9513 / 0,8719; 8000 / 16000 22,6 MB 0,9523 / 0,8713; 6000 / 12000 17,2 MB 0,9374 / 0,8692. 8000 / 12000 TikTok
    sonrası 8000 / 16000 ile aynı, dosya %2 küçük; tampon 0.14.0'daki gibi 12000.
    0.16.0'a geçişte son kullanılan ayar 0.10.0'ın, 0.11.0–0.13.1'in ya da 0.14.0–0.15.0'ın değiştirilmemiş TikTok ayarıysa kendiliğinden yenisine geçer;
    kullanıcının değiştirdiği kısım, LUFS eşitleme seçimi ve ön ayarlar olduğu gibi kalır.
  - TikTok'ta NVENC seçilirse 0.10.0'ın varsayılanı kullanılır: ekran kartıyla (NVENC H.264) CBR 34375 kb/s, tampon 1
    saniye; H.264 profili ve seviyesi kaynakla aynı; B-kare yok, 3 referans kare. NVENC seviyeyi katı denetler: kaynağın seviyesi çıktının boyutuna, kare hızına,
    bit hızına ya da tamponuna yetmiyorsa (ör. 34375 kb/s, 4.0 ve altının sınırını aşar) seviye yeten en düşük
    seviyeye çıkar; yoksa kart kodlamayı hiç başlatmaz. Referans kare tamponu (DPB) da referans kare sayısı kadar
    verilir (`-dpb_size`): ffmpeg'de `-refs` yalnızca kare başına referanstır, DPB boş kalınca kart 6 kare seçer
    ve 1080p'de 4.x seviyelerini (en fazla 4 kare) aşar.
  - Ön ayar listesine program kendiliğinden bir şey koymaz; yalnızca kullanıcının kaydettikleri durur.
  - Önerilen ayarlar (0.13.0; 0.13.1'den beri ekran kartıyla; 0.15.0'dan beri beş ayar, iki grup): ön ayar penceresi
    açılınca üstte iki seçenek var, "Önerilen" ve "Kayıtlı ayarlarım"; tıklanan liste görünür (kayıtlı ön ayar varsa
    pencere onunla, yoksa önerilenlerle açılır; kaydedince kayıtlılar). Önerilenler programla gelir, kart kart gösterilir
    (ad, etiketler, açıklama, "Yükle"); yalnızca yüklenir (silinmez, ayar dosyasına ve kayıtlı ön ayarlara yazılmaz).
    Hepsi ekran kartıyla (NVENC p7, çok geçiş, ekran kartıyla çözme); boyut, kare hızı ve seviye kaynakla aynı (seviye
    yetmezse yükselir); ses yüksekliği -14 LUFS, tepe -1 dB. Kodlayıcı x264'e çevrilirse aynı yapı x264'le.
    - HER PLATFORM: "Her platform · Yüksek kalite" (sabit kalite 19, en çok 25 Mb/s, AAC-LC 320 kb/s) ve "Her platform ·
      Dengeli" (sabit kalite 23, en çok 12 Mb/s, AAC-LC 192 kb/s): High, 2 B-kare (referans değil, uyarlamalı), 3
      referans kare, uzamsal AQ, en çok 2 saniyede bir anahtar kare (kapalı GOP), MP4 (hızlı başlatma), 48 kHz stereo.
      YouTube, Instagram, Facebook, X ve TikTok'un yükleme kurallarına uyar (H.264 High, 4:2:0, kapalı GOP, en çok 25
      Mb/s, AAC-LC 48 kHz). x264'te CRF 19 / 23 + aynı üst sınır (tampon 2 sn), 4 referans kare.
    - ÖRNEK DOSYALARDAN (örnek videoların kodlaması ölçüldü; adlar kullanıcının isteğiyle): "CapCut" (1017 (2) videosu:
      NVENC'le kodlanmış; sabit 34,4 Mb/s (CBR), tampon 62,5 Mb (Main 4.1 / 4.2'nin en büyüğü; örneğinki 68,75 ile 4.2'yi
      aşıyor), Main, 3 referans kare, B-kare yok, AQ yok, 30 karede bir anahtar kare, MOV, AAC-LC 192 kb/s 44,1 kHz),
      "After Effects" (eski adı "1717504691091 videosu gibi": VBR 52 Mb/s, en çok 62, tampon 62, Main, 3 referans kare,
      B-kare yok, AQ yok, 30 karede bir anahtar kare, MP4, AAC-LC 512 kb/s 48 kHz), "Mobil" (eski adı "38m videosu gibi":
      VBR 12 Mb/s, en çok 16, tampon 16, High, P-kare tek referans (DPB 2), 1 B-kare (referans değil, hep IPBPB),
      uzamsal AQ, her saniye anahtar kare, MOV, AAC-LC 128 kb/s 44,1 kHz). Üçünde sahne değişiminde ek anahtar kare yok.
      After Effects ve Mobil kullanıcının kartında denendi (0.13.1): H.264 başlıkları, kare düzeni, IDR aralığı ve ses
      örneklerinkiyle aynı.
  - NVENC penceresinde "Uyarlamalı B-kare" (0.13.1, `-b_adapt`): kapalıyken B-kareler hep aynı dizilir (1 B-karede
    IPBPB); açıkken (varsayılan) kart hızlı sahnelerde B-kare yerine P-kare koyabilir. "Önden bakış" kutusu boşsa kartın
    ön ayarınınki kullanılır: p7'de kart yine önden bakar (sahne değişiminde anahtar kare, uyarlamalı B-kare; kullanıcının
    kartında ölçüldü), kutu eskiden "kapalı" yazıyordu.
  - Varsayılan (0.17.0; Relios Guard'daki gibi): ayarlar kartındaki düğme ayarlar profilin varsayılanındaysa
    "✓ Varsayılanda", değilse "Varsayılan · n fark" (kehribar) yazar. Tıklanınca açılan menü hangi varsayılan olduğunu
    ("fabrika ayarı" ya da "kendi varsayılanın · 1 Aralık 2026 01:20"), farkları ayarın arayüzdeki adı ve iki değeriyle
    ("x264 · CRF: 24 → 22") ve üç seçeneği gösterir: "Varsayılana dön", "Şu anki ayarları varsayılan yap" (profilin
    kendi varsayılanı olur; "Varsayılana dön" bundan sonra ona döndürür), "Fabrika ayarına dön" (kendi varsayılanı siler,
    ayarlar programın fabrika ayarı olur). Yapılamayan seçenek sönük, ipucu nedenini söyler; ayarı değiştiren her seçenek
    önce sorar (değişecek ayarlar listelenir). Kendi varsayılanı `ayarlar.json`'da durur, yeni sürümler ona dokunmaz; ön
    ayarlar ve önerilen ayarlar etkilenmez.
  - İlerleme çubuğu (0.13.0) kodlanan kare sayısından ilerler: x264 kareleri önden bakış ve B-kareler yüzünden geriden
    kodlar (TikTok ayarında ~266 kare); FFmpeg'in zamanına göre çubuk %85–90'da durup birden bitiyordu.
  - x264'ün açılışta reddettiği ya da çöktüğü birleşimler (0.13.0) kendiliğinden düzeltilip yeniden kodlanır, satırın
    ipucunda yazar: bellek yetmezse iş parçacığı / önden bakış azaltılır; geçmeli kodlamada kısıtlı intra kapalı ve arama
    aralığı en az 16; 2 / 3 geçişte çok düşük bit hızı x264'ün en azına; nicemleme matrisiyle olanaksız QP aralığında
    düz matris. Bir boyut küçülüp öbürü büyürken Spline / Lanczos önce küçülen boyutta çalışır (FFmpeg açmıyordu).
  - FDK AAC (0.13.0): FDK'nin kodlayamadığı hız, kanal düzeni, profil ve bit hızı en yakın çalışan ayara çevrilir
    (FDK AAC 3.0.0 ile bütün birleşimler ölçüldü); AAC-LD / ELD yalnızca çalınabildiği 22,05–48 kHz'te. Ses gecikmesi
    dosyanın süresini değiştirmez.
  - Instagram varsayılanı (0.17.0): x264 veryslow, High, CRF 23, en yüksek bit hızı 12000 kb/s (tampon 24000 kb),
    4 referans kare, 2 B-kare (diğer x264 ayarları hız ayarının); anahtar kare kare hızının yarısında bir (30 fps'e göre
    15: 60 fps'te 30), kapalı GOP; çözünürlük, kare hızı ve seviye kaynakla aynı; ses FDK AAC-LC 192 kb/s 48 kHz stereo,
    LUFS -14, tepe -1 dB; MOV. Kodlayıcı NVENC'e çevrilirse "Her platform · Dengeli"nin ekran kartı ayarları. Instagram'ın
    yükleme kuralları: H.264, en çok 25 Mb/s, AAC-LC 48 kHz, kapalı GOP. Telefonda Instagram'ın "En yüksek kalitede
    yükle" ayarı açık olmalı (yoksa uygulama videoyu yüklemeden önce küçültüyor).
  - HDR (0.17.0): HDR (PQ / HLG) kaynak kendiliğinden SDR'ye (BT.709) çevrilir, açma / kapama kutusu yok; HDR olmayan
    kaynağa dokunulmaz. Dönüşüm FFmpeg'in kendi süzgeçleriyle ve programın yazdığı tablolarla: R'G'B' kayan noktalı
    (ölçekleyicinin dönüşümüyle), PQ / HLG doğrusal ışığa (HLG BT.2100'deki gibi 1000 nit ekranın ışığına, renk renk değil
    parlaklıktan), BT.2020 / P3 renkleri BT.709'a, referans beyaz (203 nit, BT.2408) SDR'nin beyazı; en parlak yer
    referans beyazın 1,25 katını aşıyorsa üstündeki parlak yerler yumuşakça sıkıştırılır (mobius; altı aynen kalır), en
    parlak yer kodlamadan önce videonun tamamında ölçülür (8×8'lik ortalamalar, ilerleme çubuğunda "en parlak yer
    ölçülüyor"). Kaynağın HDR bilgileri (mastering display, MaxCLL, ICC) çıktıya geçmez; çıktı BT.709 etiketli.
    Dolby Vision 5. profilin renkleri çevrilemez (satırın ipucunda yazar). Program 17 HDR deneme videosuyla (PQ, HLG,
    HEVC / H.264 10 bit / VP9 / AV1 / ProRes, BT.2020 / P3 / BT.709, tam aralık, döndürülmüş, yalnızca karede HLG)
    bağımsız bir dönüşümle karşılaştırılıyor: CIEDE2000 ortalama ~0,2.
  - Matris dönüşümü (0.17.1): kaynağın matrisi BT.709 değilse (etiketsiz SD = BT.601, BT.601 etiketli, SDR BT.2020) ve
    çıktı 4:4:4 ise (High 4:4:4 profil) renk örnekleri tam çözünürlükte aradeğerlenir, yuvarlama hassas
    (`accurate_rnd+full_chroma_int`): FFmpeg YUV → YUV matris dönüşümünü R'G'B' üzerinden yapıyor, renk kenarlarında
    büyük hata kalıyordu (kayıpsız 4:4:4'te CIEDE2000 ortalama / %99: SD BT.601 0,80 / 9,1 → 0,23 / 0,75). 4:2:0 çıktıda
    (bütün varsayılanlar) 0.16.1'deki gibi: 0.17.0'daki yalnızca `full_chroma_int` orada 10 bit kaynakta renkleri biraz
    kötüleştiriyordu (SDR BT.2020: 0,58 → 0,74; gözle görülmez), 8 bit kaynakta etkisizdi. BT.709 kaynakta değişen bir
    şey yok. 0.23.6 ile BT.2020 ve Display P3 SDR kaynaklar, renk primerleri ve aktarım eğrisi kullanılarak BT.709’a dönüştürülür.
  - Varsayılan kayıt yeri: İndirilenler klasörü.
  - Dikey 9:16 ayarı (1216×2160, 29,97 fps, x264 Main@L5.0 CRF 18, FDK AAC 128 kb/s 48 kHz; önceki TikTok
    varsayılanı) yalnızca kodda durur: YouTube varsayılanının temeli ve GitHub doğrulamasının hedef ayarı.
  - YouTube varsayılanı: dikey 9:16 ayarıyla aynı x264 (CRF 18, Main profil) ayarları; ses FDK AAC-LC 128 kb/s 48 kHz;
    çözünürlük, en-boy oranı, kare hızı ve H.264 seviyesi kaynakla aynı. VBV: en yüksek bit hızı 34375 kb/s, tampon 55000 kb
    (kalite yine CRF 18'le belirlenir; bit hızı en çok 34375 kb/s'e çıkar). Anahtar kare aralığı 30 fps'e göre
    50 / 26 ve kare hızıyla orantılı (aynı süre): 25 fps'te 42 / 22, 50 fps'te 83 / 42, 60 fps'te 100 / 51
    (en az, en fazlanın yarısı + 1'i geçemez).
  - x264'te de seviye "kaynakla aynı" iken çıktı kaynağın seviyesini aşıyorsa (boyut, kare hızı, VBV ya da
    referans kareler) yeten en düşük seviye yazılır: ör. 1080p30 4.0 seviyeli kaynak, 34375 kb/s ile 4.1 olur
    (Main 4.0'ın sınırı 20000 kb/s, High'ınki 25000 kb/s). x264 aşan seviyeyle de kodlar ama yalnızca uyarır; dosya kendi yazdığı seviyeye
    uymazdı. Referans kareler x264'ün kendi hesabıyla sayılır (B-kare varsa en az 2, B-piramitte en az 4; boş
    bırakılanlar hız ayarından).
  - TikTok ve YouTube varsayılan dosya biçimi MOV (dikey 9:16 ön ayarı MP4); ses WAV ise dosya her zaman MOV.
  - WAV (PCM) 16 bit sesi (0.10.0'a kadar TikTok sesi, 48 kHz; şimdi TikTok FDK AAC 128 kb/s 44,1 kHz, YouTube FDK AAC-LC 128 kb/s 48 kHz). Platform sesi zaten kendisi sıkıştırır; 16 bit PCM,
    FDK AAC'nin de girişte kullandığı 16 bitlik sesi hiç sıkıştırmadan verir. YouTube'a yükleyip indirerek
    denendi: 128 kb/s AAC yüklemeye göre 15–17 kHz'te 1,7–3,6 dB daha çok ayrıntı kalıyor, altı aynı.
    Dönüşüm en yüksek kalitede (soxr 33 bit); 24 / 32 bit ya da kayan noktalı kaynak 16 bite üçgen titreşimle
    iner (çok kısık yerlerde ve sönen seslerde yuvarlama bozulması olmaz). Kaynak zaten 16 bit 48 kHz ise ses
    bit bit aynı kalır. Son kullanılan ayardaki ses eski varsayılandaysa (FDK AAC 128 kb/s) kendiliğinden geçer;
    adını verip kaydettiğin ön ayarların sesi kaydedildiği gibi kalır.
  - Kaynağın etiketleri (başlık, tarih, kodlayıcı adları) çıktıya taşınmaz. Video ve ses izi İngilizce (eng)
    etiketlenir. Encoded date / Tagged date (dosyanın ve izlerin oluşturma / değiştirme zamanı) kodlamanın
    başladığı an olarak yazılır: bilgisayarın saatinden, MP4 / MOV kuralı gereği UTC (MediaInfo "UTC" diye
    gösterir; Türkiye saatinden 3 saat geri).
  - Videonun yanında aynı adlı ses dosyası (ör. `edit1.mp4` için `edit1.wav`) varsa videonun kendi
    sesi yerine o kullanılır; ses videonun süresine tam getirilir (uzunsa kesilir, kısaysa sonu sessizlikle
    doldurulur). LUFS eşitlemenin ölçümü ve AAC telafi denemesi de aynı uzunlukla yapılır (0.11.1; önceden `-shortest`
    sesi video bitince son AAC karesinde keserdi, sesin sonu kısıksa yükseklik 0,05 LU kadar kayardı). Videoda birden fazla ses izi varsa WAV (PCM) ya da başka kayıpsız iz tercih edilir
    (aynı videoda WAV ve AAC varsa FDK AAC'ye WAV'dan çevrilir), yoksa ilk iz.
    Ses (videonun içindeki PCM / WAV dahil) 48 kHz'e soxr ile çevrilir;
    seviye değişmez. Mono ses stereoya iki kanala tam seviyede açılır (ffmpeg'in `-ac 2` açılışı -3 dB kısardı).
  - Tepe sınırlayıcı (varsayılan açık, -1 dB; 0.12.0): çıktının gerçek tepesi (örneklerin arası dahil; AAC'de çözülen
    sesinki) tavanı aşmaz. AAC kodlaması ve örnekleme hızı dönüşümü tepeyi biraz yükseltir (kullanıcının videolarında
    AAC 128 kb/s'de 0,1–1 dB: -1'de tutulan tepe çözülünce -0,9'a, hazır yüksek müzik 0 dB'nin üstüne çıkıyordu). Ses
    önce yalnızca ses olarak kodlanıp (WAV'da kodlanmadan) ölçülür; tepe tavanı aşıyorsa sınırlayıcı görülen taşma +
    0,1 dB aşağıda çalışır ve yeniden denenir (en çok 10 deneme, LUFS eşitlemenin telafisiyle birlikte; yükseklik yine
    -14). Ses yükseltilmese de tepesi tavanı aşan seste yalnızca tepeler tutulur; tepesi tavanın altında kalan sese
    dokunulmaz (WAV'da bit bit aynı). Kutu kapalıysa dokunulmayan ses olduğu gibi kalır (LUFS eşitleme sesi
    yükseltiyorsa tepe yine tutulur). Platform (TikTok, YouTube) sesi yeniden kodlar: onun kodlayıcısına giren ses
    bizim çözülen sesimizdir, standart (AES TD1008) kodlayıcı girişinde en çok -1 dBTP ister.
  - Sınırlayıcının gecikmesi (0.16.1): sınırlayıcı sesi 5 ms (192 kHz'te 959 örnek) geciktirir; gecikme zincirde
    giderilir (sona 959 örnek sessizlik, baştan 959 örnek kırpma, zaman damgası 959 örnek geri). 0.16.0'a kadar bunu
    FFmpeg'in kendi seçeneği (`alimiter latency=1`) yapıyordu; o seçenek sesin zaman damgasında tek örneklik bir
    düzensizlik görünce (CapCut'ın dışa aktardığı MP4 / MOV dosyalarında var) telafiyi bırakıyor: çıktının ses izinde
    5 ms'lik bir boşluk kalıyor, sonrası 5 ms geç etiketleniyordu (ses örnekleri tam ve yerindeydi; MKV / WebM
    kaynaklarda ve sınırlayıcının girmediği seste sorun yoktu). Yeni zincir düzenli seste eskisiyle bit bit aynı sesi
    verir; kaynağın zaman çizgisi sınırlayıcısız yoldaki gibi aynen korunur (`tools/ses_zaman_kontrol.py`).
  - LUFS eşitleme (0.13.0): sonuç hedefe 0,02 LU içine getirilir; 0,1 LU'dan uzak kalırsa satırda "hedefe ulaşılamadı"
    ve ipucunda nedeni yazar (6 dB'lik telafi yetmedi, sınırlayıcı doydu, çok düşük bit hızında AAC yüksekliği
    sıçrayarak değiştiriyor). Denemeler sınırlayıcının ölçekten bağımsızlığıyla ve hedefin iki yanı daraltılarak yapılır
    (en çok 10). Seviye (elle kazanç) ölçüme girmez, ölçülene eklenir: FFmpeg'in ölçeri +10 LUFS'un üstünü ölçemez
    (çok yüksek seste ölçüm ses kısılarak yinelenir), -70'in altını sessiz sayar.
  - Tek kopya (0.16.1): aynı exe ikinci kez açılırsa yeni pencere açılmaz, açık olan öne gelir (simge durumundaysa
    geri açılır). İki pencere aynı `ayarlar.json`'ı birbirinin üstüne yazmaz, aynı video iki kez işlenmez. Yalnızca
    Windows'un oturuma özel adlandırılmış nesneleri kullanılır (ağ, dosya, kayıt defteri yok); açık kopya 5 saniyede
    yanıt vermezse ya da denetim yapılamazsa program her zamanki gibi açılır. Başka klasördeki kopya ya da başka sürüm
    ayrıca açılabilir. Yarım dosya adı her iş için benzersizdir (`relios-<işlem numarası>-<iş kimliği>.part<uzantı>`).
    Biten dosyanın adı kodlama sırasında alınırsa sıradaki boş ad kullanılır (`_2`, `_3` …).
    Sonraki açılışta yalnızca son kayıt yeri, yarım listenin çıktı konumu ve programın kendi geçici alanı taranır.
    Çalışan işlerin dosyaları, tanınmayan adlar ve yabancı içerik bulunan klasörler korunur.
  - Ayarlar program klasöründeki `ayarlar.json` dosyasında, hata günlükleri `Günlük` klasöründe durur
    (kurulum yok). 0.17.0'ın yazdığı dosyayı 0.16.1 ve öncesi de okur: Instagram'ın ayarları, ön ayarları ve kendi
    varsayılanlar eski sürümlerin bilmediği alanlarda durur (eski sürüm onları yok sayar, TikTok ve YouTube'unkileri
    okur; eski sürüm kaydedince o alanlar düşer). Okunamayan ayar ve yarım liste dosyaları tarih ve benzersiz kimlikle yedeklenir.
    Her biri için son beş yedek saklanır. Eski tarihsiz yedekler korunur. Ayarlar okunamazsa program fabrika ayarlarıyla açılır.
    Program bir arşivin içinden (WinRAR, 7-Zip, zip) açılırsa arşiv programı exe'yi geçici bir
    klasöre açar ve kapanınca siler; o durumda ayarlar ve günlükler `%LOCALAPPDATA%\Relios Export` klasörüne yazılır.
- `ffmpeg-build/` : FFmpeg'in (libfdk_aac dahil, ağ desteği kapalı) Windows 64-bit derlemesi.
  GitHub Actions'ta en son kararlı sürümlerle derlenir. Programın içine gömülen onaylı derleme `ONAYLI_DERLEME`'de
  (çalışma numarası), dosyalarının SHA-256'sı `ONAYLI_SHA256`'da kayıtlıdır: `app-build.yml` indirdiği dosyaları
  bununla karşılaştırır (farklıysa derleme durur). GitHub derleme çıktılarını en çok 90 gün saklar; onaylı arşiv
  `ffmpeg-sakla.yml` ile (aynı dosyalar, yeniden derlemeden) yeniden yüklenir.
- `tools/` : GitHub'daki doğrulama araçları (deneme videoları, çıktı kontrolleri, 0.3.0 komut karşılaştırması,
  kombinasyon denemesi: her ayarın her değeri ve değer çiftleri 78 kaynakla gerçek kodlamayla, 4825 deneme; önerilen
  ayarların (beşi) beklenen kodlamalarla karşılaştırılması; ekran kartıyla kodlanmış önerilen ayar çıktılarını kullanıcının
  bilgisayarında denetleyen `onerilen_nvenc_kontrol.py` ve H.264 başlık özetçisi `h264_basliklar.py`; çıktının ses
  izinin zaman çizgisini denetleyen `ses_zaman_kontrol.py`; HDR deneme videoları ve programdan bağımsız HDR → SDR
  dönüşümü: `hdr_kaynaklari.py`, `hdr_renk.py`, `hdr_kontrol.py`).
- `GELISTIRME.md` : programı ileride geliştirmek için gerekenler (derleme, doğrulama, saklanması gereken dosyalar,
  süresi dolan şeyler).

Not: libfdk_aac içeren FFmpeg derlemesi "nonfree"dir; yalnızca kişisel kullanım içindir,
yeniden dağıtılamaz.
