#!/usr/bin/env python3
"""6000 turu (12 Aralık; tiktok-calisma koşusu 48884790450): SONUC satırlarından varyant / CRF başına, şimdiki 0.24.0
TikTok'a (x265 slow 6000 / 12000 limit-sao CRF 24) ve 0.23.9'un x264'üne (8000 / 12000 CRF 24) göre: toplam boyut oranı,
hız oranı, ölçülerin farkı (ortalama / en kötü klip). VMAF p5 = STANDART VMAF'ın en kötü %5 karesi (tiktok_calisma.py yalnız
"vmaf"ı sıralar; 12 Aralık düzeltmesi: eskiden yanlışlıkla "NEG p5" yazıyordu). CAMBI'de + = daha az bantlanma. Kullanım: python3 -I tiktok_6000_tablo.py ozet.txt (ya da olc işlerinin günlükleri)."""
import json, sys, math, collections

def kisa(v):
    if v.startswith("B0"):
        return "x264 0.23.9"
    p = "slower " if v.startswith("HSLOWER") else ""
    t = "12000"; la = ""
    for x in v.split("@", 1)[1].split(","):
        if x.startswith("Video.X265.Tampon="): t = x.split("=")[1]
        if x.startswith("Video.X265.IleriBakis="): la = " la" + x.split("=")[1]
    return f"{p}6000/{t}{la}"

veri = collections.defaultdict(dict)
for yol in sys.argv[1:]:
    for l in open(yol, errors="replace"):
        i = l.find("SONUC|")
        if i < 0: continue
        try: d = json.loads(l[i + 6:].strip())
        except Exception: continue
        veri[(kisa(d["varyant"]), d["crf"])][d["klip"]] = d

def ssimdb(s): return -10 * math.log10(max(1e-9, 1 - s))
OL = [("dogrudan", "vmaf_neg", "NEG"), ("dogrudan", "vmaf_p5", "VMAF p5"), ("dogrudan", "psnr_y", "PSNR"), ("dogrudan", "ssim", "SSIMdB"),
      ("dogrudan", "cambi", "CAMBI"), ("dogrudan", "vmaf_tel", "tel"), ("S1", "vmaf_neg", "S1 NEG"), ("S2", "vmaf_neg", "S2 NEG")]
def q(d, b, o):
    x = d[b][o]
    return ssimdb(x) if o == "ssim" else x

def satir(ad, crf, karsi):
    r = veri[(ad, crf)]
    ortak = [k for k in sorted(r) if k in karsi]
    if not ortak: return
    oran = sum(r[k]["bayt"] for k in ortak) / sum(karsi[k]["bayt"] for k in ortak)
    hiz = sum(r[k]["kod_fps"] for k in ortak) / sum(karsi[k]["kod_fps"] for k in ortak)
    parca = []
    for b, o, n in OL:
        f = [q(r[k], b, o) - q(karsi[k], b, o) for k in ortak]
        if o == "cambi": f = [-x for x in f]
        parca.append(f"{n} {sum(f)/len(f):+.2f}/{min(f):+.2f}")
    print(f"{ad:22s} CRF{crf:4.0f} n={len(ortak)} boyut×{oran:.3f} hız×{hiz:.2f} | " + " | ".join(parca))

for karsiad, anahtar in (("şimdiki 6000/12000 CRF 24", ("6000/12000", 24.0)), ("x264 0.23.9 CRF 24", ("x264 0.23.9", 24.0))):
    print(f"\n=== {karsiad}'e göre (ortalama / en kötü klip) ===")
    for (ad, crf) in sorted(veri):
        satir(ad, crf, veri[anahtar])
