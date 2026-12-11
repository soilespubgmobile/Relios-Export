#!/usr/bin/env python3
"""0.24.0 TikTok CRF / üst sınır ölçümünün özeti (tools/tiktok_crf_olcum.sh'in çıktılarından; programın parçası değil).

Kullanım: python3 -I tiktok_crf_ozet.py <ölçüm klasörü>

Her varyant için: dosya boyutu (MB) ve B0'a (0.23.9'un x264 TikTok'u) oranı, PSNR-Y ortalaması, saniye başına PSNR-Y'nin
B0'dan farkı (en kötü saniye; B0'dan 0,1 dB'den fazla kötü saniye sayısı), SSIM ortalaması, kodlama süresi. Saniye başına
PSNR-Y: o saniyenin karelerinin ortalama MSE'sinden (60 fps: 60 kare).
"""
import math
import os
import re
import sys

KLASOR = sys.argv[1] if len(sys.argv) > 1 else "."
FPS = 60


def psnr_saniye(yol):
    mse = {}
    for satir in open(yol, encoding="utf-8", errors="replace"):
        m = re.search(r"\bn:(\d+).*?\bmse_y:([\d.]+)", satir)
        if m:
            mse.setdefault((int(m.group(1)) - 1) // FPS, []).append(float(m.group(2)))
    return {s: 10 * math.log10(255 ** 2 / max(sum(v) / len(v), 1e-12)) for s, v in mse.items()}, \
        10 * math.log10(255 ** 2 / max(sum(sum(v) for v in mse.values()) / sum(len(v) for v in mse.values()), 1e-12))


def ssim_ort(yol):
    d = [float(m.group(1)) for m in (re.search(r"\bY:([\d.]+)", x) for x in open(yol, encoding="utf-8", errors="replace")) if m]
    return sum(d) / len(d) if d else float("nan")


def oku(ad):
    yol = os.path.join(KLASOR, ad)
    if not (os.path.isfile(yol + ".psnr") and os.path.isfile(yol + ".ssim") and os.path.isfile(yol + ".mov")):
        return None
    saniye, ort = psnr_saniye(yol + ".psnr")
    sure = open(yol + ".sure").read().strip() if os.path.isfile(yol + ".sure") else "?"
    return dict(boyut=os.path.getsize(yol + ".mov"), saniye=saniye, psnr=ort, ssim=ssim_ort(yol + ".ssim"), sure=sure)


ADLAR = {"B0": "x264 0.23.9 TikTok (CRF 24, 8000 / 12000)", "L0": "x265 24 / 6000 sao=0", "L1": "x265 24 / 6000 (şimdiki)",
         "L2": "x265 24 / 8000", "L3": "x265 26 / 8000", "L4": "x265 25 / 8000", "L5": "x265 24 / 6000 la120",
         "L6": "x265 24 / 6000 la250", "L7": "x265 26 / 6000 la250", "L8": "x265 26 / 8000 la250", "L9": "x265 27 / 8000",
         "L10": "x265 27 / 8000 la250", "L11": "x265 25 / 8000 la250"}
b0 = oku("B0")
if not b0:
    sys.exit("B0 yok")
print("| Varyant | MB | / B0 | PSNR-Y ort. | en kötü saniye − B0 | B0'dan kötü saniye (> 0,1 dB) | SSIM-Y | süre sn |")
print("|---|---|---|---|---|---|---|---|")
for ad, metin in ADLAR.items():
    r = oku(ad)
    if not r:
        continue
    farklar = [r["saniye"][s] - b0["saniye"][s] for s in b0["saniye"] if s in r["saniye"]]
    print(f"| {ad} {metin} | {r['boyut'] / 1e6:.2f} | {r['boyut'] / b0['boyut']:.3f} | {r['psnr']:.2f} | "
          f"{min(farklar):+.2f} | {sum(1 for f in farklar if f < -0.1)} / {len(farklar)} | {r['ssim']:.4f} | {r['sure']} |")
