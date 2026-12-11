# 0.23.9'un fabrika ayarları (bağımsız referans)

0.23.9'un (7e979fd) kendi `AyarDosyasi.Yaz` çıktısı, değiştirilmeden: ffmpeg-dogrula koşusu 48757696297, iş
149891263661, birim kontrol günlüğündeki "beklenen: {…}" blokları (zaman damgası öneki atılarak).

| Dosya | İçerik | SHA-256 |
|---|---|---|
| TikTok.json | 0.23.9 `Varsayilanlar.TikTok()` (= 0.24.0 `TikTok0230()`) | 7537176050d1f3410d6e65a317a2e385e496ba265e80e15ef78911ab70a16b00 |
| Instagram.json | 0.23.9 `Varsayilanlar.Instagram()` | 879ab972608d4415b18f73258650cb937fb0a57e4d0c0b1d39ffddd49a1c0431 |
| YouTube.json | 0.23.9 `Varsayilanlar.YouTube()` | 1f3f047ca5d780f999fbc5508b021de070244ea307998f2fd69f75cde88894ed |

Kullanım (0.24.0): birim kontrol `TikTok0230()`, `Instagram()` ve `YouTube()` çıktısını bunlarla karşılaştırır (yalnızca
`"Surum"` 14 → 15 farkı beklenir); teslim ayar dosyasındaki TikTok profili `TikTok.json`'un kendisidir (Surum 14: açılışta
sürüm 15 geçişi çalışır) ve "TikTok x264 (önceki)" ön ayarı da bu ayardır.
