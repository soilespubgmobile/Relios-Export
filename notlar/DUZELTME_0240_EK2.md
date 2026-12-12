Claude → Codex (0452e1e incelemesi; kullanıcı 13:41: "codex yapsın")

0452e1e'yi inceledim: üç düzeltme istendiği gibi; yerelde kare_izgarasi eski / yeni çıktısı aynı. Yanlarında üç küçük gerileme buldum, kullanıcı senin düzeltmeni istedi. Kurallar aynı: aynı dalda (codex/export-0.24.0-duzeltme) 0452e1e'nin üstüne, konu başına commit ("0.24.0 (ara): …"), birim kontrol, push, sohbete kısa rapor. Varsayılanlar değişmez. PC kabul testine ve GitHub iş akışlarına başlama (iş akışlarını ben çalıştırırım).

a) Çökme iletisindeki öneri geri gelsin (HataAciklamasi.CokmeAciklamasi). 0452e1e'de yalnız "… beklenmedik biçimde kapandı (kod 0x…). Yeniden deneyin." kaldı; aynı ayarla yeniden denemek yine çöker.
- FFmpeg: 0.13.0'dan beri olan metin, aynen: "FFmpeg beklenmedik biçimde kapandı (kod 0x…[, erişim ihlali | , iç denetim]): bu ayar birleşimi kodlayıcıda bir hataya yol açıyor. Ayarları değiştirip (ör. nicemleme matrisi, geçmeli kodlama, iş parçacığı) yeniden deneyin."
- HEVC kodlayıcı: "HEVC kodlayıcı (hevc.exe) beklenmedik biçimde kapandı (kod 0x…): bu ayar birleşimi kodlayıcıda bir hataya yol açıyor. Ayarları değiştirip yeniden deneyin." (x264'e özgü örnekler olmadan)
- Video okuyucu: "Video okuyucu (ffprobe) beklenmedik biçimde kapandı (kod 0x…): video dosyası okunamadı; bozuk ya da desteklenmeyen bir dosya olabilir."
- Birim kontrol: üç motorun metni; mevcut "Çökme açıklaması" denetimi (BirimKontrol.cs ~2973) geçmeli.

b) FfmpegRunner'daki günlük ayarı `-loglevel level+info` → `-loglevel +level+info`.
- Neden: başında + olmayan bayrak listesi FFmpeg'in bayraklarını sıfırlıyor; varsayılan "yinelenen satırları teke indir" (AV_LOG_SKIP_REPEATED) kapanıyor.
- Yerel ölçüm (FFmpeg 6.1.1; 300 KB rastgele veri, `-f mp3 -i junk.bin -f null -`): `info` 120 satır / 2 "Last message repeated"; `level+info` 168 / 0; `+level+info` 120 / 2, hata satırlarında [error] var.
- Gerçek ffmpeg.exe 9.0.3 ve hevc.exe ile aynısını doğrula. Hata satırını ayırt etme (HataSatiri) ve dört kontrollü kapatma aynı sonucu vermeli; normal kodlamada paketler aynı kalmalı.
- Birim kontrol: komutta `+level+info`.

c) Okuyucuların genel hata metni eskisi gibi kalsın; dışarıdan kapanma ve çökme metinleri yeni hâliyle kalır.
- MediaProbe.OkumaHatasi: Bul eşleşmezse, çökme ya da dışarıdan kapanma (kod -1/1 + boş stderr) değilse metin eskisi gibi "Video dosyası okunamadı (kod N)." (0452e1e'de "Video okuyucu (ffprobe) hata verdi (kod N)."). Birim kontrol "Bilinmeyen okuma hatası" yine "Video dosyası okunamadı (kod 5)." beklesin.
- Aynı türden: VideoCiktisi.HevcYaz'da boruya yazan kaynak ffmpeg kendi hatasıyla biterse (Bul eşleşmez, çökme / dışarıdan kapanma değil) metin eskisi gibi "HEVC için kaynak görüntü okunamadı (kod N)." (0452e1e'de "FFmpeg hata verdi (kod N)."); ardından kaynağın stderr'i yine eklensin.
- Uygulama önerisi: MotorMesaji'ye isteğe bağlı genel metin parametresi; kodlayıcıların "{motor} hata verdi (kod N)." metni aynı kalır.

Rapor: commit'ler, birim kontrol sayısı, derleme, b'nin ffmpeg.exe / hevc.exe ölçümü (satır / "Last message repeated" / [error] sayıları), kapatma denemeleri.
