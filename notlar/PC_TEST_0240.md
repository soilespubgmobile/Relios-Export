# Relios Export 0.24.0 — tek seferlik kapsamlı PC kabul testi

Bu PC'de (Windows 10 Pro, Ryzen 7 5700X, RTX 5060 Ti 16 GB, NVIDIA 621.47) **Codex (GPT-6.3 Astra)** çalıştırır.
Hazırlayan: Claude (Opus 5.5). Codex'in tarifi `KÖK\work\test-0240\danisma-0240-pc.md` ve Fable 5.2'nin önerileri birleştirildi. Türkçe yaz.

Kullanıcının isteği (12 Aralık 11:24): "Kapsamlı, son kez olacakmış gibi; her kod, her detay, her farklı kombinasyon, mantıklı
mantıksız her şeyi denesin; 1 defa olacak, tekte bulabildiğimiz kadar hata bulalım."

---

## 0. Değişmez kurallar

1. **Hiçbir şeyi düzeltme.** Ürün kodu, depo, dallar, GitHub: dokunma, gönderme yok. Test donanımı (LAB'daki betikler, sarmalayıcılar,
   ölçüm araçları) yazmak serbest. Bulduğun her farkı **kanıtıyla** (vaka, komut, beklenen / ölçülen, dosya yolu) **topluca** raporla.
   İlk hatada durma: bağımsız vakalar sürsün.
2. **Kullanıcının dosyaları yalnız okunur:** `E:\Relios Export\`, `KÖK\outputs\…`, `D:\` medyası, gerçek `ayarlar.json` / yarım liste
   dosyaları, `%LOCALAPPDATA%\Relios Export` (varsa). Her şey LAB'daki kopyalarla. Test exe'sini özgün klasörlerde açma.
   XviD4PSP'ye ve ayarlarına asla dokunma.
3. Sistem ayarı, sürücü, güvenlik duvarı, Store eklentisi, güç / ekran / DPI / dil ayarı değiştirme; yönetici gerektiren adım yok.
   Gerçek diskleri (C:, D:, E:) doldurma. Bu metinde olmayan, geri alınamayan ya da kullanıcı dosyasına dokunan bir adım gerekirse
   **önce kullanıcıya sor**.
4. Bir adım bu PC'de yapılamıyorsa uğraşıp durma: durumu `ÖLÇÜLEMEDİ` ya da `KULLANICI KONTROLÜ` yaz, sonrakine geç.
5. **Pencere açan bütün vakaları tek blokta topla** (arayüz kipleri, gerçek uygulama açılışları, UI otomasyonu). Bloğa başlamadan
   sohbette kullanıcıya "şimdi pencereler açılacak, yaklaşık N dk bilgisayarı kullanma" yaz ve onay bekle.
6. Süre / bellek ölçen vakalar tek başına koşar. Toplu doğruluk vakalarında en çok 2 paralel iş.
7. Kullanım hakkını idareli kullan: uzun kodlamaları kalıcı durum dosyası tutan arka plan betikleriyle çalıştır, 10–20 dakikada bir
   bak, günlüğün tamamını değil özetini oku. Tur sona ererken kalan süreyi ve sıradaki fazı yaz; kullanıcı ya da Claude "devam"
   deyince kaldığın yerden sür (tarifin 8. bölümündeki kurallar; danışmandaki a maddesi: PID + başlangıç zamanı + exe yoluyla eski işi tanı,
   canlı işi ikinci kez başlatma, eksik doğrulamayı yalnız doğrulama olarak sür, kanıtı eksik yarım kodlamayı yeni deneme dizininde baştan al).
8. **Yerler:** çalışma LAB'ı `D:\Relios-LAB\0240-a1b222a-<benzersiz ek>` (kısa yol; `TEMP` / `TMP`, paket açma klasörü ve x265 ara dosyaları
   da burada). Rapor, özetler ve küçük kanıtlar `KÖK\work\test-0240\pc-a1b222a-<tarih-saat>-astra\` (Claude buradan okur). D:'de 30 GiB boş alan
   tamponunun altına inme; temizliği yalnız koşunun kendi envanterine göre yap.
9. **Kullanıcı verisini koruma (Fable'ın notları §5.5):**
   - Teslim `ayarlar.json`'unda `kayit_yeri` = `C:\Users\relio\Downloads`: LAB kopyasında **ilk açılıştan önce** LAB'a çevir; bulandırılmış /
     eski yarım listelerdeki `CiktiKlasoru` da LAB içinde olsun (geri yükleme kayıt yerini değiştirir).
   - **`*.part*` kalıbıyla asla silme** (İndirilenler'de Firefox'un yarım indirmeleri `.part`): yalnız LAB içinde, tam yolla; yolunda boş kalabilecek
     değişken olan silme komutu yazma. TEMP'i topluca silme (açık canlı kopyanın gömülü motorları ve HDR tabloları orada olabilir).
   - Süreçleri **adla değil**, yalnız test kopyasının süreç ağacındaki işlem numaralarıyla sonlandır (`taskkill /IM ffmpeg.exe` yok: başka programların
     ffmpeg'i — ör. `E:\Program Files (x86)\blur` — ve kullanıcının açık işi ölür).
   - Test exe'si kullanıcının canlı kopyasıyla aynı yol ve sürümde olmasın (tek kopya denetimi açık olanı öne getirir); UI otomasyonu her tıklamadan
     önce pencerenin işlem numarasını doğrular.
   - Başta ve sonda SHA-256: `E:\Relios Export\ayarlar.json`, `KÖK\outputs\…\ayarlar.json`, varsa `%LOCALAPPDATA%\Relios Export\*`; fark = HATA (en yüksek önem).
   - NVENC 273 / oturum sınırı ve güç / oturum denemelerinden önce kullanıcıya sor (OBS'te kayıt ya da yayın yapıyorsa bekle).
   - `LongPathsEnabled`, güvenlik duvarı, bölge biçimi gibi değerleri **oku ve kaydet, değiştirme** (`LongPathsEnabled` değişirse F2 gizlenir).

## 1. Aday, kimlikler, beklenen değerler

- `KÖK` = `C:\Users\relio\Documents\Codex\2026-12-09\i`
- Depo `https://github.com/soilespubgmobile/Relios-Export`, dal `claude/export-0.24.0`, **PIN = `a1b222aa46e49b44543804d2f93ea82670318c02`**
  (program `d4b07ef` ile aynı; a1b222a yalnızca CI aracı). Yalnızca bu commit sınanır; ürün sürümü `0.24.0+<PIN>`.
- CI (PIN'de; Claude başlamadan önce yeşil olduğunu yazar): app-build `48952580941`, ffmpeg-dogrula `48952583482`, kombinasyon `48952585304`.
  d4b07ef'teki sayılar: birim kontrol **1622 / 0**, teslim ayar dosyası **19 / 0**, `TESLIM_AYARLAR_SHA256=91c17d39f35b4646023f08739ccced3e25bde08f18b97f473783842571893a9c`,
  uçtan uca **143 / 0**, arayüz taraması **2092 / 0**, kombinasyon **5139 deneme, 0 sorunlu, kapsamda 0 eksik**.
- Onaylı motorlar (`KÖK\work\test-0239\hedef-0239b\bundle\Relios Export\saiHadniTwtI\ffmpeg`): ffmpeg.exe `396ea8c553b04c917b9061c7fa88844bdcf2a1d151c78e4b5acc0ce730a99c86`,
  ffprobe.exe `3d2715596da8832c57706cf4d4219cbdf4c2f7ba41275280d2764c4a4fe7fa2a`, hevc.exe `6e47486e1b79576242774ef8e2765aa243842b84e919d23c7d38b5081e3e0765`.
  SDK `KÖK\work\sdk11\dotnet.exe` (11.0.101). Python `C:\Users\relio\.cache\codex-runtimes\codex-primary-runtime\dependencies\python\python.exe`.
- Önceki sürümler (karşılaştırma için, yalnız LAB kopyası): 0.23.9 `KÖK\outputs\Relios Export 0.23.9\Relios Export.exe` (`a3491d30…`),
  0.23.8 `KÖK\outputs\Relios Export 0.23.8\`, 0.17.1 `C:\Users\relio\Downloads\Yeni klasör (2)\Relios Export 0.17.1 yedek\`.

**Kullanıcının onayladığı TikTok fabrika ayarı** (beklenen değerleri buradan al, programın çıktısından türetme):
x265 HEVC **Main, 8 bit, 4:2:0, slow, CRF 24, en yüksek 6000 kb/s, tampon 12000 kb, rc-lookahead 60**, B-kare slow'un 4'ü, SAO açık +
limit-sao, kare iş parçacığı x265'in, anahtar kare en çok 10 sn (CFR'de), kapalı GOP; boyut ve kare hızı kaynakla aynı; MOV `hvc1`, BT.709 tv;
ses FDK AAC-LC 128 kb/s CBR **48 kHz** stereo, **−14 LUFS iki yön** (kısık yükselir, yüksek kısılır), tepe ≤ −1 dBTP; dil `eng`.
Komut: `-c:v libx265 -preset slow -profile:v main -pix_fmt yuv420p -crf 24 -maxrate 6000k -bufsize 12000k -g <10 sn> -x265-params rc-lookahead=60:limit-sao=1:open-gop=0`
(kaynağın zamanları korunuyorsa sona `:fps=N/D`). Çıktının x265 SEI'sinde `crf=24.0`, `vbv-maxrate=6000`, `vbv-bufsize=12000`, `rc-lookahead=60`,
`bframes=4`, `limit-sao`, `no-open-gop`. Instagram, YouTube ve "TikTok x264 (önceki)" 0.23.9'unkiyle aynı.

## 2. Faz planı ve öncelik

Öncelik sırası Codex'in danışmasındaki gibi (Ö0 → Ö3). Her vaka bitince sonucu kalıcı yaz (tarifin §8 düzeni). Uzun kayıtları en sona
yığma: Ö1 bitince sıraya al, ama süre / bellek ölçen işleri yük ve stres işleriyle üst üste bindirme (kural 6).

| Öncelik | İçerik |
|---|---|
| **Ö0** | Tarif P0: iki temiz publish (bayt bayt aynı), Smoke, gömülü motorlar, boş LAB, girdi envanteri; kullanıcı dosyalarının SHA'ları (başta ve sonda); **F0** (video405); **F6** (önceden var olan klasör) |
| **Ö1** | Tarif P1 (birim / teslim ayarı / v15 / eski yarım liste / arayüz kipleri / her kodlayıcıdan kısa CPU + iki fiziksel NVENC yolu); **F1–F5** (§5; §6'daki H1–H5'in ayrıntısı); HEVC hata ve iptal; kısa zaman / renk / ses vakaları (tarif P2'nin kısa kısımları); G5 (süreç ömrü) |
| **Ö2** | Kalite: 3 gerçek kayıt × (0.23.9 x264 / x265 ileri bakış boş / x265 60) + dar x265 deney grubu (§5-K); HDR telefon; 4K60 bellek; G1 (araçlar `--gpu`, NVENC 273 gerçek kodlama, x265 ve HEVC NVENC ikili); G3a; G4a; tarif P3 (10 ve 28 dk) |
| **Ö3** | G2 (ayar / liste bulandırma), G3b, G4b, G6 (200 iş, 500 satır, NVENC oturum doygunluğu), G7, G8, C (8K, egzotik kaplar, büyüyen dosya çeşitleri) |

Planlama süresi (Codex): **6,5–13 sa** + dar kalite grubu 20–45 dk. İlk 20 GPU vakası ve ilk gerçek CPU kesitinden sonra kalan süreyi yeniden hesapla ve yaz.

## 3. Taban: Codex'in tarifi + ekler

`KÖK\work\test-0240\danisma-0240-pc.md`'yi baştan sona uygula (P0 → P3, kabul ölçütleri, ölçüm kuralları, LAB düzeni, durumlar,
kesinti sonrası sürdürme). Bu metin tariften farklı bir şey söylüyorsa bu metin geçerlidir. Tarif 7d1722e'yi inceledi; aradaki farklar:
4a6edbc ve a1b222a yalnız CI aracı, d4b07ef TikTok rc-lookahead 60.

Ekler ve açıklamalar:
1. **Teslim ayar dosyası:** `ReliosExport.Smoke.exe --teslim-ayarlari <LAB>\teslim\ayarlar.json` çıktısının SHA-256'sı CI'dakiyle aynı olmalı.
   "TikTok fabrika" ön ayarında `"IleriBakis": 60`. Sonra tarifin "Temiz teslim" vakası.
2. **VFR'de x265 kare hızı:** kaynağın zamanları korunuyorsa x265'e `fps=` = karelerin çoğunun hızı (8 aralıklık pencerelerin alt ortancası;
   standart hıza ‰5 yakınsa o). Beklenen: ağır çekim 30/1, ekran kaydı (VUI 30, kareler 60) 60/1, 59,94 + duraklama 60000/1001,
   120 fps patlama + boşluk 120/1, 8 sn 30 + 1 sn 120 + 10 sn 30 → 30/1. `KAYNAK_ZAMANI=`, `TIPIK_KARE_HIZI=`, `X265_KARE_HIZI=`, SEI kesri ve
   gerçek kare zamanları ayrı ayrı yazılsın. (Ayrıca §6 H1.)
3. **HEVC ara klasörü:** `hevc.mp4` ve çok geçişte `x265.stats*` çıktı klasöründe `<çıktı adı>.<işlem no>.part-hevc` içinde; bitişte, iptalde,
   "Durdur ve kapat"ta ve motor hatasında silinmeli, motor kalmamalı. Yazılmakta olan dosyanın boyutunu açık tanıtıcıdan oku.
4. **Boyut yazısı:** x265 CRF + en yüksek bit hızında "tahmini …"; aşılması tek başına hata değil. QpMax < 51 ya da üst sınır yokken tahmin yok.
5. **Eski yarım liste (0.23.9 → 0.24.0):** liste x264 + 44,1 kHz ile bitmeli; liste bitip program kapatılıp açılınca değiştirilmemiş TikTok
   profili x265 + 48 kHz + iki yön + rc-lookahead 60'a geçmeli, `kuyruk_gecisleri` silinmeli; değiştirilmiş ve kişisel profil olduğu gibi.
   Ayrıca: listeyi geri yüklemekten **vazgeçme**, liste sürerken ikinci kez kapatma / açma, iki hazır profilde (TikTok + YouTube) kayıt.
6. **Kodlayıcı adları:** "H.264 · x264 (işlemci)", "H.264 · NVENC (NVIDIA)", "HEVC / H.265 · x265 (işlemci)", "HEVC / H.265 · NVENC (NVIDIA)";
   TikTok'ta NVENC seçilince H.264 NVENC'in eski (0.10.0) ayarları.
7. **Uzun kayıtlar:** `D:\Edit Videoları\MrBeast\10m.mp4` / `28m.mp4` uzun değil (48 / 11 sn). 10 dk: `D:\Mobil Videolar D\2026-09-10 19-36-27.mov`;
   28 dk: `D:\Mobil Videolar D\2026-11-27 15-41-06.mov`'un ilk 1680 sn'si (akış kopyası). Fabrika ayarıyla; ilk dakika / orta / son bellek,
   genel tepe, ara dosya boyutu, iptal sonrası temizlik.
8. **Kalite (Ö2):** son x265 TikTok'u (1) `--profil tiktok-0239` (0.23.9 x264) ve (2) `--profil tiktok --ayarla Video.X265.IleriBakis=null`
   (ileri bakış boş → slow'un 25'i; SEI'den oku) ile 3 gerçek kayıtta karşılaştır; kayıtlar ve kesit seçimi §5-K'de. Ölçüm kuralları §5-K.3–4
   (kare başına `vmaf` ve `vmaf_neg` ayrı; ikisinin de P5'i ve en kötü %5'in ortalaması; 1 sn'lik kayan pencereler; saniyelik PSNR-Y).
   **Dikkat:** önceki GitHub tablolarındaki "NEG p5" aslında standart VMAF'ın P5'i (araç yalnız `vmaf`'ı sıralıyordu); karıştırma.
   Claude'un yerel ölçümü (hareketli kaydın ilk 20 sn'si, x265 3.5): x264 12,74 MB / 36,81 dB; ileri bakış 25 10,99 MB / 36,77, en kötü saniye
   −1,42 dB; ileri bakış 60 11,35 MB / 36,91, −1,04 dB. Bu PC'deki gerçek motorla (x265 4.3, kare iş parçacığı otomatik) doğrula.
9. **Codex'in 02:52 ekleri:** 4K60 bellek (25 ve 60; ilk pakete kadar süre, süreç ağacının tepe private bytes'ı; uzun 4K yoksa
   "sentetik büyütme" diye yaz); kısa çıktı ve kip değişimi (1 / 59 kare, VFR + B-kare 16; iki geçiş, CBR, hedef MB, kayıpsız; kayıpsızda
   çözülen kareler kodlayıcıya verilen biçimdeki referansla bit bit); uzun kayıtlar.
10. **zerolatency:** TikTok'ta x265 ince ayarı "zerolatency" seçilirse fabrikadan kalan `rc-lookahead=60` komutta kalır (bilinçli): komutta
    ve motor günlüğünde gör, hata sayma.

## 4. Genişletme (kullanıcı "her şey" dedi)

Her vakanın **genel kabulü**: program ya geçerli bir çıktı üretir (bağımsız denetimden geçer: `-xerror` tam çözme, boyut / renk BT.709 tv /
dil eng / kap, kare sayısı ve zamanları, ses yüksekliği ve tepe) ya da **anlaşılır Türkçe hata + günlük** verir. Asla: çökme, "Relios Export hata.txt"
(exe klasörü ya da %TEMP%), 10 dk ilerlemesiz takılma, kalan `*.part*` / `*.part-hevc`, açık kalan ffmpeg / hevc, kullanıcı dosyasının değişmesi.

### G1. Depo araçları RTX'te (Ö2)
1. PIN'deki araçları `--gpu` ile çalıştır (her birinin kullanımını PIN'de oku): `kodlayici_kapsami.py` (x265 + HEVC NVENC, her alan),
   `kodlayici_regresyonlari.py`, `kararlilik236.py`, `kararlilik237.py`, `kararlilik238.py`, `h264_kare_zamanlari.py`. Kaynaklar 0.23.9 RTX
   koşusundaki yerlerde (`C:\Users\relio\.codex\worktrees\rtx-0239-553b32b\Relios-Export\tools\kodlayici-ornekleri`, `KÖK\work\test-0239\kaynak-kanitlari.json`).
2. **NVENC 273 birleşim gerçek kodlama:** `kombinasyon.py`'nin belgesinde `--gpu` yazıyor ama uygulanmamış; NVENC grubu (`uret` çıktısında
   `grup=nvenc`, `komut=True`) CI'da yalnız komut denetleniyor. LAB'da bir sarmalayıcı yaz: her durumu `--sadece-komut` olmadan çalıştır;
   kabul: `nvenc_dogrula` (komut) + tam çözme + h264_nvenc, profil / piksel biçimi / seviye ≥ gereken, HRD (CBR'de cbr_flag 1, VBR'de en yüksek /
   tampon; `tools/h264_basliklar.py`), B-kare düzeni (BKare, BRef, UyarlamaliB, ağırlıklı tahminde 0), referans / DPB, IDR aralığı (anahtar kare
   ayarı), ses ve kap denetimleri (kombinasyon'un ses doğrulayıcısı). "x264 SEI yok" NVENC'te hata değildir.
3. **x265 ve HEVC NVENC ikili birleşimleri (CI'da yok: kodlayici_kapsami alanları tek tek değiştiriyor):** `kombinasyon.py`'nin `pairwise()`
   yardımcısıyla X265Ayarlari'nın bütün alanları (OnAyar 10 değer, Ayar 7 tune, Mod 6, OnBit, Kalite 0/18/24/35/51, MaksBitHizi, Tampon,
   BKare 0/4/8/16, IleriBakis 0/10/60/250, UyarlamaliB, BPiramit, AgirlikliP/B, QpMin/QpMax (QpMin > QpMax dahil), Cb/Cr ofsetleri, Referans 1/3/16,
   Hareket 6, AltPiksel 0/7, AramaAraligi, Rd 1/3/6, AqModu 0–4, AqGucu, PsyRd, PsyRdoq, Rdoq, Deblock/Tc/Beta, Sao × LimitSao, CuTree, Wpp,
   IsParcacigi 1/auto, Ctu 16/32/64) + anahtar kare (saniye / kare, 1 kare, açık GOP) + kap; kısa kaynaklarda (2 sn 320×180 ve 1080p, VFR bir tane).
   Aynısını HevcNvencAyarlari için RTX'te. Kabul: genel kabul + SEI / komut / akış aynı kararı gösterir; geçersiz birleşimde (ör. ileri bakış ≤ B-kare)
   program kodlamadan önce anlaşılır hata verir, motor çökmesine kalmaz.
4. Kombinasyonun `varsayilan` grubunu (tiktok, tiktok-0239, instagram, youtube, tiktok-916) bu PC'deki gerçek kaynaklarla (telefon, OBS, D:\ medyası).

### G2. Ayar dosyası, yarım liste ve ön ayar bulandırma (Ö3)
- Hızlı katman: PIN'deki Core kaynaklarıyla LAB'da küçük bir konsol (Smoke gibi) derle ve `AppSettings.Oku` / kuyruk okuyucusunu her
  bulandırılmış dosyaya uygula. Yavaş katman: 20–30 seçili varyantı gerçek exe'yle aç (LAB kopyası), pencere açılınca kapat, sonucu topla.
- Alan düzeyi (her alan için): tür değişimi (metin / sayı / bool / nesne / dizi / null), aralık dışı (eksi, 0, 1e308, 2^31, 2^63, tam sayıya ondalık),
  boş metin, 10 MB metin, denetim karakterleri, geçersiz enum adı ve sayısı, yinelenen anahtar, eksik bölüm (Video / Ses null), `Surum` 0 / −1 / 14 / 15 / 16 / 999 / "15",
  tanınmayan profil adı, null ayarlı ön ayar, bozuk `kendi_varsayilanlar`, `kuyruk_gecisleri` (bilinmeyen profil, 0, −1, 15, 16, metin),
  `kayit_yeri` (yok, UNC, `C:\Windows\System32`, boş, `CON`, göreli yol), geçersiz `platform`.
- Dosya düzeyi: boş, yalnız boşluk, UTF-8 BOM, UTF-16 LE / BE, 10 noktadan kesik, sonda çöp, yorum, sondaki virgül, 1000 düzey iç içe, 100 MB,
  salt okunur, başka süreçte özel kilitli, `ayarlar.json` adında klasör.
- Yarım liste: olmayan kaynak dosyaları, olmayan çıktı klasörü, 10 000 satır, yinelenen satır, Surum 14 / 15 / 16 karışık, silinmiş kişisel profil.
- Kabul: çökme yok; geçersiz dosya `.okunamayan.json` olarak saklanır ve program varsayılanla açılır; kısmen geçersiz alan alan bazında
  sınırlanır / varsayılana döner; diğer profiller ve ön ayarlar sessizce kaybolmaz; program sonra geçerli bir dosya yazabilir.

### G3. Garip / bozuk medya (a: Ö2, b: Ö3)
Kodlayıcılar: TikTok fabrika (x265), YouTube (x264), TikTok + H.264 NVENC; bir kısmında HEVC NVENC ve Kopyala. Kaynakları onaylı ffmpeg ya da
kimliği kaydedilmiş analiz FFmpeg'iyle üret; üretilemeyeni mevcut örneklerden al ya da `ÖLÇÜLEMEDİ` yaz.
- **a (çekirdek):** 0 bayt; uzantısı .mp4 olan metin; ortasından kesik / bozuk MP4 ve MKV; moov'u sonda MP4; parçalı MP4; yalnız ses (WAV, MP3,
  FLAC, M4A); kapak resimli MP3; PNG / JPG; hareketli GIF; 1 / 2 / 59 kare; < 0,1 sn; 1×1, 2×2, 16×16, 1919×1079, 7680×4320 (2 sn), 16384×16;
  kare olmayan piksel (720×576 16:9); döndürme 90 / 180 / 270 + aynalı; geçmeli 1080i (TFF / BFF, PAFF / MBAFF); alfa (ProRes 4444, PNG MOV);
  10 / 12 bit 4:2:2 ve 4:4:4; AV1 10 bit, VP9 profil 2, MPEG-2, MJPEG, DNxHR, FFV1; eksi ve 10 saatlik başlangıç PTS; MPEG-TS 2^33 taşması;
  geri giden ve çift PTS; 5 sn boşluk; akış ortasında çözünürlük değişimi; 1000 fps ve 0,5 fps; ses: 0 iz, 32 iz, 7.1, 24 kanal, 8 / 192 / 384 kHz,
  u8 / s24 / s32 / flt / dbl, Opus 5.1, AC3, EAC3 7.1, TrueHD, DTS, ALAC, FLAC 24/192, büyük-endian PCM, ADPCM, sessiz ses, videodan uzun / kısa
  ses, 1 sn geç başlayan ses, boşluklu ses; aynı adlı harici WAV: kısa, uzun, 8 kHz, 192 kHz, 8 kanal, bozuk başlık, 0 bayt, float.
- **b:** AVI, FLV, MXF, OGV, 3GP, WMV, MPG, Y4M, NUT, M2TS; bölümlü / ekli MKV; zaman kodu ve altyazı izli MOV; birden çok görüntü izi;
  ortasında SPS değişen H.264; DSD (örnek varsa); kayıt sürerken büyüyen MKV ve MOV (ayrı bir ffmpeg yazarken programa ekle; §6 H5).

### G4. Yollar ve dosya sistemi (a: Ö2, b: Ö3)
- **a:** kaynak ve çıktı adlarında Türkçe (ğüşıöçİ), emoji, sağdan sola, birleşik karakter (NFC / NFD), boşluk, `# % & ' [ ] { } ^ ! ; = , ~ @ $ +`;
  250 karakterlik ad; **çıktı yolu 200 / 240 / 255 / 259 / 270 / 300 karakter** × x264 tek / iki geçiş, x265 tek / iki geçiş / hedef MB, HEVC NVENC,
  Kopyala (§6 H2); yazma izni olmayan çıktı klasörü; dosya yazılabilen ama alt klasör oluşturulamayan çıktı klasörü (`icacls` ile yalnız LAB'da;
  §6 H4); çıktı = kaynak klasörü.
- **b:** baştaki / sondaki nokta ve boşluk (`\\?\` ile oluşturulmuş); subst sürücüsü (yalnız LAB, sonra kaldır); junction / sembolik bağlantı;
  UNC (ret beklenir); varsa FAT32 / exFAT'ta 4 GB; kodlarken kaynağı yeniden adlandırma / silme denemesi; çıktı klasörünü silme / yeniden
  adlandırma denemesi; exe'yi %TEMP% altından çalıştırma (veri klasörü %LOCALAPPDATA%\Relios Export olur: o klasör zaten varsa vakayı atla,
  yoksa yalnız testin oluşturduğunu sil).

### G5. Süreç ömrü (Ö1; ayrıntı §5 F3)
Aşamalar: okuma; kare zamanı taraması (uzun VFR); HDR ölçümü (uzun HLG); ses ölçümü ve denemeleri (uzun, eşitlemeli); x264 1. / 2. geçiş;
x265 boru aşaması; x265 iki geçiş arası; son birleştirme (büyük dosyada uzat); doğrulama. Aşamayı hedeflemek için Core'la yazılmış LAB
konsolunda ilerleme / bilgi geri çağrısında `CancellationToken`'ı tetikle; ayrıca Smoke `--iptal <sn>`.
Her aşamada: (1) İptal; (2) "Durdur ve kapat" (gerçek pencere: UI otomasyonu ya da yerleşik kip; yapılamazsa `KULLANICI KONTROLÜ`);
(3) **uygulamayı zorla sonlandır** (`Stop-Process -Force`; Job Object yok: ffmpeg / hevc öksüz kalıyor mu, ne kadar sürüp ne üretiyor, CPU);
(4) motoru (ffmpeg / hevc) sonlandır. Sonra: kalan dosyalar (`*.part*`, `*.part-hevc`, %TEMP%\Relios Export), açık süreçler, günlük, yeniden
açılışta durum (başlangıçta kalıntı temizliği yok: büyük hevc.mp4 kullanıcının klasöründe kalıyor mu), aynı videonun yeniden işlenmesi.
Disk dolması: yalıtılmış kotalı birim yoksa `ÖLÇÜLEMEDİ` (C:/D:/E:'yi doldurma).

### G6. Eşzamanlılık ve yük (Ö3; §5 "Yük" ekiyle)
- Aynı exe ikinci açılış (öne gelme); farklı klasördeki iki kopya aynı kaynağı aynı klasöre aynı anda (x265 + x265, x265 + NVENC): ayrı adlar
  (`_2`), ayrı ara klasörler, bozulma yok (NVENC paket paket tek başına çıktıyla aynı; x265 ölçüyle).
- 200 kısa dışa aktarma döngüsü (Smoke; x265 ve H.264, yarısı aynı klasöre): 0 kalıntı, 0 "taşınamadı / silinemedi", tanıtıcı sayısı sabit.
- Uzun koşuda (28 dk ve 200'lük döngü) uygulama / Smoke sürecinin özel belleği, tanıtıcı ve GDI sayısı.
- NVENC oturum sınırı: 8 paralel dış NVENC kodlaması (onaylı ffmpeg, LAB, testsrc → null) sürerken uygulamanın NVENC işi → anlaşılır Türkçe hata
  ya da başarı; dış işler bitince yeniden deneme başarılı.

### G7. Sürüm geçişleri ve geri dönüş (Ö3)
Gerçek dosyalar (efd55def…, `E:\Relios Export\ayarlar.json` 120e0efd…, bulunursa 0.16.1 / 0.17.1 yedekleri) ve sentetik v1–v15 → 0.24.0 (iki açılış
arası alan alan fark). Geri dönüş: 0.24.0'ın yazdığı dosyayı 0.23.9 ve 0.17.1 LAB kopyalarıyla aç: çökme yok; belgelenen davranış (0.23.9 Surum 15
profilleri fabrikaya çevirir) birebir mi, başka kayıp var mı; sonra 0.24.0'a dönüş.

### G8. Statik denetimler ve oynatma (Ö3)
- PIN'de arayüz metinlerinde / kaynaklarda yasak program adı yok: XviD4PSP, Relios Audio / Mirror / Color / Vision / Guard / Master / Quality Method
  (CapCut ve After Effects yalnız önerilen ayar adlarında). Ağ API'si yok (`tools/offline-check.ps1` kuralları). Bütün çıktılarda video ve ses dili `eng`.
- Windows'ta oynatma: tarif §7.5 (Media Foundation; eklenti satın alma / kurma yok).

## 5. Danışma ekleri (Codex 12 Aralık `danisma-0240-astra.md`; Fable 5.2)

Codex'in `KÖK\work\test-0240\danisma-0240-astra.md`'si bu metnin parçasıdır (a–f ve Ek G). Özü ve Claude'un eklediği beklenenler:

- **F0 · video405 (Ö0):** kombinasyon `video405` (x264, 1080×1080, Baseline, seviye 1.1, QP 51, kısıtlı intra, `v03_vp9_sd_etiketsiz.webm`)
  CI'da aralıklı "Bellek yetmedi" (Smoke kod 5; son 4 koşunun 2'sinde; yeniden denemede geçti; günlükte bellek satırı görünmüyor).
  Danışmadaki plan: aynı `durumlar.json` satırı, aynı kaynak SHA ve etkin komutla önce tek başına 3 kez, sonra CI'daki paralellik (`--paralel 2`)
  ve komşu vakalarla; ham stderr, ilk hata satırı, uygulamanın günlüğü, ayırma hatasını bildiren bileşen, çocuk süreçlerin tepe belleği;
  oluşursa tek değişkenle önce otomatik seviye, sonra `qpmax` boş, sonra ses kapalı. Ayrıca: 50 tekrar (yük yokken ve 2 paralel); x264'ün
  `malloc of size` satırı mı, programın `X264Duzelt` bellek düzeltmesi mi devreye giriyor, yoksa yanlış eşleme mi (`ArgsBuilder` "Bellek
  yetmedi" tanıması) — hangisi olduğunu kanıtla.
- **F1 · H1'in genişletilmişi (Ö1):** MKV / WebM / FLV'de 24, 25, 30000/1001, 30, 50, 60000/1001, 60, 120000/1001, 120; aynı hareket yüksek
  hassasiyetli MP4'te ve ms'lik kapta, birkaç başlangıç fazıyla; düzenli (ızgara) ve gerçekten "korunur" dalına giden sürümler ayrı. Aynı satırda:
  üretim hızı, çözülen PTS, 8 aralıklık tahmin, 32 / 64 aralıklık bağımsız ölçüm, SEI fps, SPS / VUI, seviye, son kare bitişi, gerçek bit hızı.
  Nominal %0,1 farkı ile gerçek kare kayması ayrı sonuçlar.
- **F2 · 255 / 256 (Ö1):** `YarimDosyaAdi` GUID'e yalnız 255'i aşınca geçiyor (`FfmpegRunner.cs` 242–246); `HevcAraKlasoru` uzantıyı (4) atıp
  `-hevc` (5) ekliyor (1048) → tam **255** birimlik `.part.mov` / `.part.mp4` adından **256** birimlik klasör bileşeni. Gerçek PID'nin onaltılık
  uzunluğunu hesaba katarak 254 / 255 / 256 adlar; toplam yol 240 / 259 / 260 / 261 ve üstü; kısa ve uzun kökte x265 tek / iki geçiş, hedef MB,
  HEVC NVENC, x264; `x265.stats`, `.temp`, `.cutree` uzantıları, emoji ve Türkçe yol. Beklenen tasarım: her ad uzunluğunda ya başarı ya anlaşılır
  Türkçe hata + kalıntısız temizlik.
- **F3 · süreç ömrü (G5'in ayrıntısı, Ö1):** iptal / onaylı kapatma / yalnız LAB uygulamasının zorla kapanması / yalnız motorun sonlandırılması ayrı
  vakalar. Zorla kapatmada test yürütücüsünün kendi çocuk temizliği ilk gözlemi maskelemesin: 0 / 2 / 10 / 30. sn'de süreç ağacı, CPU, yazılan bayt;
  sonra yalnız testin kendi kalan süreçlerini temizle. Normal bitiş ve iptalde ara klasör / kısmi dosya kabul edilmez; zorla sonlandırmada kalan
  dosyanın boyutu, yeniden açılış ve aynı adı yeniden üretme. Farklı PID ile açılınca eski kalıntının silineceğini varsayma (silinmez: ölç, yaz).
- **F4 · izin ve kilit (H4, Ö1):** klasör oluşturması reddedilen hedef; yazılabilen ama son yeniden adlandırması engellenen hedef; açık dosya kilidi —
  ayrı ayrı. Salt okunur öznitelik gerçek ret sağlamaz (ACL kullan; yalnız LAB'da). Ön kontrolden sonra izin değişimi; Türkçe satır, günlük ve sonraki
  işin kurtulması. Yalıtılmış kota yoksa gerçek disk dolması `ÖLÇÜLEMEDİ`.
- **F5 · büyüyen kaynak (H5, Ö1):** LAB'da üretimi süren MKV'yi tarama öncesi / tarama sonrası / yazıcı kapanınca içe al; okunan süre, kare sayısı,
  son PTS, boyut; sonra kapanmış dosyayı yeniden içe alıp tam kodla. Anlaşılır ret ya da doğrulanabilir kesit ↔ sessiz bozuk başarı ayrımı.
  Gerçek OBS kaydına dokunma.
- **F6 · önceden var olan `.part-hevc` (Ö0):** iş başında aynı adlı klasör özyinelemeli siliniyor (`FfmpegRunner.cs` 855–874, `AraKlasoruSil`
  1052–1067; ad çıktı adı + PID'ye bağlı). Boş, yalıtılmış LAB'da: aynı adlı klasöre işaret dosyası; ayrı bir eski kalıntı; farklı PID'li çalışan
  işin klasörü. Hangisi silindi, işaretlerin hash'leri. Bağlantı / junction ya da kullanıcı klasörü kullanma.
- **Ayar ve liste (G2'ye ek):** ikinci bozuk açılışta eski `.okunamayan.json`'un üzerine yazılıp yazılmadığı ve sağlam profil kaybı; eski sürüme ters
  geçişte yalnız açılış değil kaydet–kapat–aç sonrası x265, LimitSao, ileri bakış, kuyruk ve kişisel profil alanlarının karşılaştırması.
- **Doğrulama kuralları:** B-kare sayısı üst sınırdır (uyarlamalı kodlama her sahnede ulaşmayabilir); HRD alanının beklenmeyen kipte yokluğu hata değil;
  IDR'yi yalnız anahtar kare bayrağından çıkarma; girdinin iddia edilen özelliğini önce kanıtla (üretici boyutu yuvarlamış, ses düzenini değiştirmiş olabilir).
- **Yük (G6'ya ek):** 200 kısa iş **aynı uygulama sürecinde** ve 500 satır farklı geçerli yollarla; her 25 işte private bytes, tanıtıcı, GDI / USER, yarım
  liste ve çıktı sayısı. Tek kopya denetimini **normal exe** ile yap (yerleşik test kipleri bu denetimi atlar). NVENC oturum sınırını 8 kabul etme:
  önce boştaki oturumları say, yalnız testin kısa işlerini kademeli artır, ilk gerçek retten sonra dur, bir oturum boşalınca yeniden dene; kullanıcının
  çalışan kayıt / kodlama işini etkileme.
- **Araçlar:** VMAF / NEG için `E:\Program Files (x86)\blur\lib\ffmpeg\ffmpeg.exe` (SHA-256 `8f3ea63c1d0b7f08f8067b1cec22a52a80d14f9e9648497c6111cc63d0d5d58a`;
  yalnız LAB kopyası; bilinen eşit ve bozulmuş karelerle sına, NEG modelinin açıldığını ve kare sayısını doğrula; çalışmazsa Gyan **release-full**,
  yayımlanan SHA-256 ile). MediaInfo 25.10. Windows'ta HEVC oynatma: küçük bir Media Foundation Source Reader ile NV12 / P010 çözülmüş örnek isteyip
  HRESULT'ı yaz (eklenti kurma yok). Depoya araç eklenmez; NVENC 273 ve HEVC NVENC için LAB sarmalayıcısı, ayrı ve kodlayıcıya özgü dosya doğrulayıcısıyla
  (komut / gerçek kodlama / beklenen ret / tam çözme / kanıt eksikliği sayaçları ayrı; meşru ret kodlanmış dosya sayısına eklenmez).

### 5-K. Dar x265 kalite deneyi (Codex Ek G4 + Fable; varsayılanı değiştirmez, karar kullanıcının) — Ö2, ana kabulden sonra
**Fable'ın farkları (12 Aralık, `FABLE_X265_FABRIKA_AYARI.md`):** kollar x264 0.23.9 / ileri bakış 25 / 60 (şimdiki) / psy-rd 1,5 / psy-rd 1,0 /
CRF 25 (boyut kolu); aq-strength 0,8 PC'ye **yalnız GitHub taraması kazanç gösterirse**; min-vbv-fullness 20 yalnız tarama kazanç + sıfır VBV ihlali
gösterirse; aq-mode 3 yalnız karanlık sahnede gerileme varsa. 3 gerçek **60 sn** kesit (sakin / orta / yoğun; yoğun kesit çatışmadan ~10 sn önce başlar),
üçüncüsü saklı doğrulama. **Karar ölçüsü kare P5 değil** (aynı ayarın iki koşusunda klip başına 2,0'a kadar oynuyor): S1 sonrası ortalama NEG + dosyada
en kötü 1 sn'lik pencerenin NEG ortalaması + düşüş derinliği (ortanca − en kötü pencere); gürültü tabanı için şimdiki ayar iki kez kodlanır (A/A);
fark A/A farkının iki katını aşmıyorsa "fark yok". psy-rd'de en kötü saniyeden 3 kare dosyada ve S1'den sonra yan yana (son söz gözde). GitHub taraması:
koşu `48958268998` (Fable'ın 45 işlik grubu: A/A, psy-rd 1,5 / 1,0 CRF 24–25, min-vbv-fullness 35 / 20, pbratio 1,2, b-intra, rskip 0, qcomp 0,7,
aq-strength 0,8 CRF 24–25; şimdiki ayarın üstünde) — **PC'ye girecek kolları Claude bu koşunun sonucuyla kesinleştirir**.
1. Kayıtlar: hareketli PUBG `KÖK\work\test-0240\x265-hiz\hareketli\OBS-1080p60.mov` (aslı `D:\Mobil Videolar D\2026-12-04 17-25-14.mov`; açılış etkisi
   için asıl kaydın LAB kopyasında olaydan ≥ 5 sn önce başlayan aynı olay da), `D:\Mobil Videolar D\2026-09-10 19-36-27.mov` (hareket / parlaklık
   taramasıyla en zor 20 sn + farklı içerikli kontrol kesiti), **saklı doğrulama** `D:\Mobil Videolar D\2026-11-27 15-41-06.mov` (59,94; aday seçimine katılmaz).
2. Kollar (fabrika x265'ten tek değişiklik): `Video.X265.PsyRd=1.5`, `Video.X265.PsyRd=1`, `Video.X265.AqGucu=0.8` → ilk iki kaydın zor 20'şer sn'si
   (6 ek kodlama); etkin değeri SEI'den doğrula. İkisi kendi başına yarar gösterirse yalnız en iyi psy + AQ 0,8 birleşimi; gerileme karanlık sahneyle
   sınırlıysa birleşim yerine `aq-mode 3` kontrolü. En iyi aday saklı kayda. Boyut öncelikliyse tek ek kontrol CRF 25 (+ ileri bakış 60).
   CRF 26, slower, 120 / 250 ve büyük tamponlar tekrarlanmaz; 10 / 28 dk yalnız fabrika ayarıyla.
3. Ölçüm: aynı referans görüntü; PTS ve kare eşliği; aynı geometri, renk matrisi ve aralık (beklenmeyen otomatik dönüşüm günlükten elenir);
   kaynak → yükleme ve kaynak → S1 (aynı boyut x265 medium 2300k) ayrı; kare başına `vmaf` ve `vmaf_neg` dizileri; ikisinin P5'i ve en kötü %5'in
   ortalaması; CAMBI, PSNR-Y, kare / paket bitleri, anahtar kareler, çözülen süreler.
4. Düşüş: 1 sn'lik kayan pencereler, 100 ms adım; fabrikanın en düşük NEG verdiği aralıklarda adayın kazancı ve adayın başka yerde yarattığı en büyük kayıp;
   en düşük pencere, en düşük %10 pencerenin ortalaması, aynı penceredeki fark, 1 puandan büyük gerilemenin en uzun kesintisiz süresi.
5. Adil karşılaştırma: aynı exe, motor, ses, preset, kaynak, piksel yolu; kare iş parçacığı otomatik (etkin değer SEI'den); fabrika ve finalist için
   zor kesitte 3 tekrar (oynaklık). Daha çok bit harcayanı doğrudan kazanan sayma.
6. Önerilecek eşikler (yalnız rapor; değişikliği kullanıcı verir): **kalite adayı** görüntü baytı en çok +%0,5, en zor %10 pencerenin NEG
   ortalamasında en az +0,5, 3 gerçek kaydın en az 2'sinde iyileşme; **boyut adayı** en az %3 küçük, doğrudan ve S1 zor pencere ortalamasında en çok
   0,25 kayıp. Doğrulama kaydında tekrarlanan 1 puandan büyük yeni bir düşüş, görünür bantlanma / yazı kaybı ya da %15'ten fazla süre artışı varsa
   öneri yok. En kötü üç sahneyi aynı zamanlarda yan yana kare görüntüsüyle de rapora koy.

### 5-F. Fable 5.2'nin ekleri (`fable/notlar` 6ccfc85, `FABLE_NOTLAR.md` bölüm 5; vakalar ve beklenenler orada da)
Fable'ın kod incelemesindeki bulgular (doğrula ya da çürüt; düzeltme yok). **Beklenen** = doğru tasarım; aksi bulgu olarak yazılır:
- **B1 (orta):** x265'in bit hızı hedefli kiplerinde (Bit hızı, İki geçiş, CBR, Hedef MB) değişken kare hızlı kaynakta `fps=` tipik hız →
  gerçek ortalama ≈ istenen × ortalama fps / tipik (Fable, yerel: 10 sn 30 + 2 sn 120 fps, 1000 kb/s → 1532). **Beklenen:** gerçek ortalama istenenin
  ±%5'i; Hedef MB ilk kodlamada sığar. CRF + en yüksek bit hızında (TikTok) anlık 1 sn tepeleri de ölç (≈ 6000 × anlık fps / tipik?).
- **B2 (orta):** yarım liste işareti 1–14 her sürümü kabul ediyor; tamamlanırken profil o sürümden baştan yükseltiliyor (< 4'te TikTok fabrikaya döner,
  < 6'da MOV, < 10'da eşitleme açılır). **Beklenen:** liste bittikten sonra yapılan değişiklikler kalır.
- **B3:** eski liste bitince bilerek yüklenen "TikTok x264 (önceki)" sonraki açılışta sessizce x265'e dönüyor. **Beklenen:** kullanıcının seçimi kalır.
- **B4:** işaret ile kayıt ayrı dosyalarda: `ayarlar.json` yazılamazken uygulama sonlanırsa işaret kaybolur; listede hep bekleyen satır varsa geçiş hiç olmaz.
- **B5 = F2 (255).** **B6:** ara klasörün oluşturulması ve ilk silinmesi `try` dışında (hata günlüğe yazılmaz; ses ölçümü boşa gider).
  **B7:** silinemeyen ara klasör (başka süreçte açık `hevc.mp4`) sessizce kalır. **B8:** aynı işlem numaralı kalıntıya öksüz `hevc.exe` hâlâ yazıyorsa
  iki süreç aynı dosyaya yazabilir (kuramsal).
- **B9:** `TipikKareHizi` kare sayısına göre (süreye göre değil: 3 sn 30 + 3 sn 120 → 120/1, yavaş bölüm kalite kaybeder), paket sayıyor (PAFF alan
  paketi, VP8 görünmeyen alt-ref → yanlış hız), 16 kareden kısa klipte tek uzun boşluk belirliyor (→ 1/1), iki bölüm sınırında 960/23 gibi kesirler.
- **B10:** değişken kare hızlı kaynakta kare zamanı taraması artık her kodlayıcıda (sonuç yalnız x265'te kullanılıyor): uzun kayıtta x264 / NVENC'te boşa
  bekleme ve bellek — süreyi ölç. **B11:** tahmin yokken (4K60, sınırsız CRF, HEVC NVENC) boş alan uyarısı da yok.
- F1 doğru / önemsiz; F2 yalnız x265 "İki geçiş"te (çıktının tam yolu 221–223 karakterden uzunsa `x265.stats.cutree.temp` 260'ı aşar); F3 doğru,
  orta (HEVC aşamasında boru uygulamanın içinden geçiyor: uygulama ölünce `hevc.exe` geçerli görünen yarım `hevc.mp4` bırakabilir; H.264'te ve son
  birleştirmede öksüz `ffmpeg.exe` sonuna kadar sürer); F4 büyük ölçüde yanlış alarm (klasör ön denemesi önce çalışıyor; kalan: dosyaya izin verip
  klasöre vermeyen ACL); F5 0.24.0'a özgü değil (büyüyen MKV'de çıktı uzunluğu rastlantısal, hata yok).

Fable'ın 20 vakası (§4 ve §5'tekilerle birleştir, yinelenenleri bir kez koş):
1. Kaynak adının gövdesi 226–236 karakter, her uzunluk × TikTok x265 ve HEVC NVENC (B5).
2. Çıktının tam yolu 215, 221, 224, 230, 245, 259 × x265 iki geçiş; tek geçiş TikTok 236–259. Önce `LongPathsEnabled` ve `hevc.exe` bildirimini kaydet.
3. Özel karakterli ad (`' % = ; , # & [ ]`, emoji, Türkçe, NFD, sağdan sola) × x265 tek / iki geçiş (istatistik yolu çıktı adını içeriyor).
4. Değişken kare hızı × x265 Bit hızı / İki geçiş / CBR / Hedef MB: 10 sn 30 + 2 sn 120, tersi (kare çoğunluğu 120), gerçek ekran kaydı; gerçek ortalama,
   boyut, ikinci kodlama oldu mu (B1).
5. Paket ≠ kare: VP8 WebM, PAFF H.264 (MKV ve MP4), yumuşak telecine MPEG-2, baştan kırpılmış düzenleme listeli MOV, açık GOP HEVC; `X265_KARE_HIZI` ↔
   çözülen karelerin ortanca hızı (`ffprobe -show_frames`); fark > %5 bulgu (B9).
6. Kare çoğunluğu ≠ süre çoğunluğu: 3 sn 30 + 3 sn 120 ve gerçek iPhone ağır çekim; bölüm bölüm VMAF NEG / PSNR ve 1 sn bit hızı tepeleri, 0.23.9 x264'le.
7. Uç zamanlar: 2 kare 20 sn arayla; 9 kare + 10 sn sonra son kare; 0,2 / 240 / 1000 fps. Kare sayısı ve zamanlar kaynakla aynı; SEI fps'i yaz.
8. Bulandırılmış işaret: yarım listede `Ayarlar.Surum` 1, 3, 5, 9, 11, 13 (TikTok, YouTube, Instagram) + elle `kuyruk_gecisleri`; geri yükle, bitir,
   profili değiştir (MP4, CRF, eşitleme kapalı), kapat, aç (B2).
9. İşaret + bilerek x264: 0.23.9 listesi geri yüklenir, biter, "TikTok x264 (önceki)" yüklenir, kapat / aç; ayrıca geri yükle, başlatmadan "Varsayılana dön" (B3).
10. İşaretin ömrü: (a) bulunamayan kaynaklı liste, üç açılış, Sil, açılış; (b) eski TikTok listesinden sonra hep bekleyen YouTube listesi; (c) `ayarlar.json`
    salt okunurken geri yükle, uygulamayı sonlandır, aç, geri yükle, bitir, aç (B4).
11. `hevc.mp4` silme paylaşımı olmadan açıkken (PowerShell) bitiş, iptal, hata; Gezgin büyük simge görünümünde açıkken (B7).
12. Çıktı klasöründe yabancı dosyalar (`film.mov.part`, `x.part.mov`, `klasor.part-hevc\dosya`; SHA'ları): 20 dışa aktarma, iptal, sonlandırma → hiçbiri
    değişmez. Tam ara klasör adıyla sahte klasör (F6) ayrı.
13. **Oturum ve güç (en sonda, yalnız kullanıcı başındayken ve onayıyla):** HEVC ve NVENC kodlarken 2 dk uyku / uyanma; oturum kapatma isteği; NVENC
    sırasında sürücü sıfırlama (Win+Ctrl+Shift+B); uzak masaüstü bağlan / ayır. Programda uyku önleme yok (bilgi). Codex'in kendi oturumu da kesilebilir:
    yapılamazsa `KULLANICI KONTROLÜ`.
14. Kayıt sürerken kaynak (F5): MKV, parçalı MOV, klasik MOV; x265 ve NVENC; yazıcı olarak onaylı ffmpeg (OBS'e dokunma).
15. exFAT / FAT32 USB (FAT32'de 4 GB'ı aşan `hevc.mp4`), HEVC aşamasında çıkarma / geri takma: **yalnız kullanıcı bir USB takarsa**; yoksa `ÖLÇÜLEMEDİ`.
16. Hedef MB ikinci kodlama × HEVC (4. vakanın kaynağı): ilk `hevc.mp4` silindi mi, ikincide iptal, ikinci de aşarsa `.hedef-asildi` ve kalıntı yok.
17. İki kopya aynı çıktıya HEVC: iki 0.24.0 ayrı klasörden, sonra 0.23.9 + 0.24.0; aynı video, aynı klasör, aynı anda; biri iptal → `ad` ve `ad_2`,
    kimse ötekinin ara klasörünü silmez.
18. Kullanıcının gerçek ayar dosyasının LAB kopyası (`fabrika_ayarlari.TikTok` = Kopyala + Sessiz ve değiştirilmiş ses varken) v15; "Varsayılana dön" ve
    "Fabrika ayarına dön" ne yüklüyor, fabrika notu ne yazıyor; x265 + 44,1 kHz karışık durumda dışa aktarma.
19. Kuyruk ortasında çıkarılmış gömülü `hevc.exe` / `ffmpeg.exe` silinir ya da kilitlenir: her satır temiz hata, program kapanmaz, yeniden açınca düzelir.
20. Bölge biçimi ar-SA, fa-IR, de-DE: **önce sistem ayarına dokunmadan** Core'la derlenmiş LAB konsolunda / Smoke sarmalayıcısında
    `CultureInfo.DefaultThreadCurrentCulture` ile (komutlardaki sayılar, `fps=`, günlük adı, tarih); gerçek exe'de bölge biçimini değiştirmek yalnız
    kullanıcının açık onayıyla ve sonra geri alınarak.

## 6. Hedefli vakalar (Claude'un kod incelemesi; doğrula ya da çürüt) — Ö1

Vaka tarifleri §5'teki F1–F5'te (H1 ↔ F1, H2 ↔ F2, H3 ↔ F3, H4 ↔ F4, H5 ↔ F5); H6 yalnız burada. Sonuçları H ve F numaralarıyla birlikte yaz.

- **H1 · TipikKareHizi, ms zaman tabanı:** `KareIzgarasi.TipikKareHizi` 8 aralıklık pencerenin alt ortanca hızını alıyor. ms tabanlı (MKV / WebM / FLV)
  değişken kare hızlı kaynakta ±1 ms yuvarlama NTSC ayrımını kaçırıyor; Python eşiyle benzetim: **30 → 30000/1001, 59,94 → 60/1, 120 → 120000/1001**
  (24, 25, 29,97, 50, 60 doğru). Kaynak: ms tabanlı MKV, 30 / 59,94 / 120 fps, 1 sn'lik kare düşmesiyle (değişken kare hızı). Smoke
  `TIPIK_KARE_HIZI` / `X265_KARE_HIZI`, çıktının x265 SEI fps'i ve SPS VUI zamanlaması (num_units_in_tick / time_scale). Beklenen tasarım: 30/1,
  60000/1001, 120/1. Etkisi ~%0,1 (düşük), ama yaz.
- **H2 · Uzun yol + x265 istatistik dosyası:** x265'in `x265.stats*` dosyaları artık çıktının yanındaki ara klasörde (0.23.x'te %TEMP%'teydi).
  hevc.exe / libx265 `\\?\` eklemiyorsa ve hevc.exe uzun yola duyarlı değilse uzun çıktı yolunda iki geçiş / hedef MB açılamayabilir.
  G4a'daki yol uzunluklarıyla: başarı ya da anlaşılır Türkçe hata; kalıntı yok. hevc.exe'nin manifestinde `longPathAware` var mı, bak.
- **H3 · Zorla sonlandırma:** Job Object yok; uygulama ölünce motorlar öksüz kalabilir, başlangıçta `*.part*` temizliği yok (G5-3).
- **H4 · İzin:** alt klasör oluşturulamayan çıktı klasöründe HEVC ara klasörü (`Directory.CreateDirectory`) → hata Türkçe mi, H.264 aynı yerde çalışıyor mu.
- **H5 · Büyüyen kaynak:** kayıt sürerken eklenen MKV / MOV: takılma yok; çıktı okunan kadar ya da anlaşılır hata; doğrulama sonucu kayda geçer.
- **H6 · Değişken kare hızlı uzun kaynakta tarama süresi:** 0.24.0'dan beri değişken kare hızlı kaynakta da bütün paketler okunuyor; uzun telefon
  videosunda (varsa ≥ 10 dk) "Kare zamanları okunuyor" süresi ve bellek; iptal edilebilir mi.

## 7. Hata sayılmayacak bilinen sınırlar (ölç ve yaz)
- NVENC'e (H.264 ve HEVC) değişken kare hızlı kaynakta FFmpeg'in tahmini kare hızı gider; kartın gerçek değeri okunamıyorsa "doğrudan ölçülemedi".
- "En çok 10 sn" anahtar kare sözü değişken kare hızında kesin değil.
- x264 / x265 üst sınır + çok iş parçacığında aynı videonun iki kodlaması birkaç yüz bayt farklı olabilir: bayt değil ölçü karşılaştır.
- x265 seviyeyi tampona bakmadan seçer (720p30'da 3.1'in CPB'si 10000 < 12000): bilgi.
- zerolatency + rc-lookahead 60 (3. bölüm, 10).
- "tahmini" boyutun aşılması tek başına hata değil.

## 8. Rapor
- Rapor klasörü `KÖK\work\test-0240\pc-a1b222a-<tarih-saat>-astra\` (tarif §8): `SONUC.md` + `sonuc.json` + küçük kanıtlar ve özetler; büyük medya
  ve ara çıktılar `D:\Relios-LAB\0240-a1b222a-<ek>` içinde kalır (raporda yolları yaz). Raporun ilk bölümü: gözlenen hatalar, tekrar sayısı,
  kullanıcıya etkisi, kanıt yolları; erişilemeyen ortamlar ve kalan belirsizlikler ayrı.
- Oturum sonunda sohbete kullanıcının Claude'a yapıştıracağı özet: (1) **teslimi etkileyen hatalar** (vaka, beklenen / ölçülen, kanıt yolu);
  (2) diğer bulgular (orta / düşük); (3) vaka sayıları (GEÇTİ / HATA / ÖLÇÜLEMEDİ / KULLANICI KONTROLÜ / BEKLİYOR); (4) kalite tablosu
  (x264 / ileri bakış 25 / 60), dar x265 deneyinin tablosu (§5-K: kol, bayt, NEG ve VMAF ortalama / P5 / en kötü %5, en zor %10 pencere, S1, CAMBI,
  süre; eşiği geçen aday var mı) ve 4K60 bellek tablosu (25 / 60); (5) F0–F6 ve H1–H6'nın sonuçları; (6) doğrudan ölçülemeyenler; (7) kullanıcıya kalan
  kısa kontroller (sürükle-bırak, gerçek TikTok / Instagram / YouTube yüklemesi, oynatıcıda göz kontrolü …); (8) derlenen exe'nin yolu ve SHA-256'sı;
  (9) toplam süre ve kullanılan hak.
- Teslim klasörü yalnız kullanıcı isterse.
