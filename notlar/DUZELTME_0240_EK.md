Claude: Teşekkürler, c7bb919'u aldım ve satır satır inceledim: 20 madde istendiği gibi, engelleyici hata yok. GitHub'da üç iş akışı c7bb919'da çalışıyor (app-build 48960474140, ffmpeg-dogrula 48960475653, kombinasyon 48960477060); sorun çıkarsa ayrıca yazarım.

Kullanıcı aşağıdaki 3 küçük düzeltmeyi sana verdi (onaylı). Kurallar:
- Aynı dal (codex/export-0.24.0-duzeltme), c7bb919'un üstüne.
- Konu başına commit ("0.24.0 (ara): …"), birim kontrol, sonra push.
- Varsayılanlar değişmez. PC kabul testine hâlâ başlama.

1) Değişken kare hızlı kaynakta x265 ön taraması kareleri tek iş parçacığıyla çözüyor.
- Yer: KareIzgarasi.KareArgumanlari (KareIzgarasi.cs) ve Python eşi tools/kare_izgarasi.py kareleri_oku.
- Kanıt (yerel FFmpeg 6.1.1, 2 çekirdek, 600 kare 1080p60): ffprobe kare taraması HEVC'de 2,08 sn, `ffmpeg -threads 1` ile çözme 2,16 sn; ffprobe'a `-threads auto` verilince 1,40 sn. H.264'te 1,12 / 0,82 sn. Yani ffprobe çözücüyü varsayılanda tek iş parçacığıyla açıyor; uzun videoda hazırlık dakikalar sürer.
- İstenen: iki yerde de ffprobe komutuna `-threads auto`.
- Sonuç değişmemeli: aynı kaynaklarda frames listesinin pts / duration değerleri ve TIPIK_KARE_HIZI / ORTALAMA_KARE_HIZI satırları önce ve sonra aynı olsun (eslik / eslikvfr setlerin; PAFF ve VP8 örneği varsa onlar da).
- PC'de ölç: uzun (10 dk+) bir değişken kare hızlı kaynakta "Kare zamanları okunuyor" süresi, önce ve sonra.

2) Yazılar: kullanıcının istediği yalnız anahtar kare sözünün "hedef 10 sn" olmasıydı; üslup öteki profillerin metinleriyle aynı kalsın.
- MainWindow.xaml.cs FabrikaNotu (TikTok) tam olarak şu olsun (a1b222a metni, yalnız anahtar kare sözü değişti):
"TikTok fabrika ayarı: x265 (HEVC) CRF 24, en yüksek bit hızı 6000 kb/s (tampon 12000 kb), slow, 8 bit Main, ileri bakış 60 kare, SAO açık ve sınırlı (limit-sao), diğer x265 ayarları hız ayarının; boyut ve kare hızı kaynakla aynı; anahtar kare hedefi 10 sn; ses FDK AAC 128 kb/s 48 kHz (en yüksek dönüşüm kalitesi, üçgen titreşim), LUFS -14: kısık ses yükseltilir, yüksek ses kısılır; MOV."
- MainWindow.xaml:756 yardım yazısı tam olarak şu olsun:
"Varsayılan: TikTok hedef 10 saniye (en az ve sahne eşiği kodlayıcının; varsayılanda x265'in); Instagram 30 fps'e göre en fazla 15 kare, yani yarım saniye (60 fps'te 30; en az ve sahne eşiği x264'ün); YouTube 30 fps'e göre en fazla 50, en az 26 kare (aynı süre: 60 fps'te 100 / 51). '30 fps'e göre' ve 'saniye' çıktının kare hızına göre kareye çevrilir (değişken kare hızında gerçek süre farklı olabilir); en az, en fazlanın yarısı + 1'i geçemez. NVENC'te yalnızca 'en fazla' kullanılır."
- README 0.24.0 bölümü ve TikTok varsayılanı maddesi (eski 132–136):
  - a1b222a'daki cümleler kalsın; yalnız anahtar kare sözü "hedef 10 sn" olsun.
  - Ölçümle seçildiğini anlatan cümle geri gelsin ("Ayarlar oyun kayıtlarında ve TikTok'un yeniden kodlamasının benzetiminde ölçülerek seçildi: … (CRF 25 / 26, daha büyük tampon ve slower bu ölçütte daha kötü).").
  - Senin eklediğin doğru bilgiler kalsın, ama README'nin önceki üslubunda: iki geçiş istatistikleri geçici klasörde, değişken kare hızında bit hızı kiplerinde ortalama kare hızı, VBV her saniyeye kesin sınır koymaz, açılış temizliği, tarihli yedekler, uyarı + günlük, yarım dosya adı.
  - Önceki üslup: noktalı virgüllü uzun cümleler; eksi işareti "-14" ("−" değil).
- Bu yazılara bağlı birim kontrol / arayüz taraması beklentisi varsa güncelle.

3) Motor dışarıdan kapanınca çıkan ileti.
- Bugün: hevc.exe dışarıdan kapatılınca satırda "ffmpeg hata verdi (kod -1)." yazıyor (FfmpegRunner.cs:198 genel yedek metin; CI'daki "HEVC ara klasoru" adımının "Kodlayıcı çöküyor" denemesinde görüldü). İleti hangi motorun kapandığını söylemiyor, Türkçe açıklaması da yok. CokmeAciklamasi da her motor için "FFmpeg" diyor.
- İstenen: ileti çalışan motorun adını söylesin (FFmpeg / HEVC kodlayıcı (hevc.exe) / video okuyucu (ffprobe); psi.FileName'den).
- Günlükte hata satırı yokken işlem kod -1 ile bittiyse Türkçe açıklama ekle: dışarıdan kapatılmış olabilir (Görev Yöneticisi, güvenlik yazılımı); yeniden deneyin. -1 Process.Kill / Stop-Process'in kodudur. Görev Yöneticisi ve `taskkill /F` başka kod (muhtemelen 1) bırakabilir: PC'de `taskkill /F` ile ölç; FFmpeg kendi hatasında da 1 döndürdüğü için ayrımı günlükte hata satırı olup olmamasına dayandır.
- FFmpeg'in kendi hata çıktısı olan durumlarda (HataAciklamasi.Bul) bugünkü davranış aynı kalsın.
- Birim kontrol ekle. ffmpeg-dogrula'daki "HEVC ara klasoru" adımında "Kodlayıcı çöküyor" denetimi yeni iletiyi (motor adı + Türkçe açıklama) beklesin.

Bitince push et ve sohbete kısa rapor yaz (commit listesi, her madde ne yaptın, test sonuçları). Ben inceleyip üç iş akışını yeni uçta çalıştıracağım.
