# Bağımsız denetim araçları (programın parçası değil)

0.23.9 teslim denetiminde (11 Aralık 2026) Claude'un kullandığı, programdan ve CI'dan bağımsız yazılmış araçlar.
Linux'ta yerel FFmpeg / ffprobe ile çalışır (`python3 -I <araç> …`).

- `paket.py <exe> <klasör>`: .NET tek dosya paketini açar (imza `8b1202b9…3318ee3b2dce24b36aae`), her dosyanın SHA-256'sını yazar
  (gömülü ffmpeg / ffprobe / hevc'nin onaylı değerlerle karşılaştırılması için).
- `meta.py <dll>`: derleme başvuruları ve P/Invoke çağrıları (`pip install dnfile`); ağ kodu denetimi.
- `cikti.py <çıktı…>`: kap, akışlar, renk / dil etiketleri, x264 bilgi satırındaki ayarlar, x265 sürümü.
- `zaman.py <kaynak> <çıktı> …`: çözülen karelerin sunum zamanları kaynakla aynı mı, IDR'ler.
- `ses_olc.py <dosya…>`: ITU-R BS.1770-4 tümleşik yükseklik ve gerçek tepe (4× üst örnekleme); EBU 1 kHz −23 dBFS → −22,99.
