#!/usr/bin/env python3
"""6000 turu (12 Aralık): saniye başına PSNR-Y ve görüntü bit hızı (kbit). tools/tiktok_6000_yerel.sh klasöründe çalıştırılır.
Kullanım: python3 -I tiktok_6000_saniye.py B0 L1 T4 ...  (önce B0)"""
import math, re, subprocess, sys
FPS = 60
def psnr(yol):
    mse = {}
    for s in open(yol, errors="replace"):
        m = re.search(r"\bn:(\d+).*?\bmse_y:([\d.]+)", s)
        if m: mse.setdefault((int(m.group(1)) - 1) // FPS, []).append(float(m.group(2)))
    return {k: 10 * math.log10(255**2 / max(sum(v)/len(v), 1e-12)) for k, v in mse.items()}
def kbit(yol):
    out = subprocess.run(["ffprobe", "-v", "error", "-select_streams", "v:0", "-show_entries", "packet=pts_time,size", "-of", "csv=p=0", yol], capture_output=True, text=True).stdout
    d = {}
    for l in out.split():
        t, b = l.split(",")[:2]
        d[int(float(t))] = d.get(int(float(t)), 0) + int(b) * 8 / 1000
    return d
adlar = sys.argv[1:]
P = {a: psnr(a + ".psnr") for a in adlar}
K = {a: kbit(a + ".mov") for a in adlar}
print("sn | " + " | ".join(f"{a} dB  kbit" for a in adlar))
for s in sorted(P[adlar[0]]):
    print(f"{s:2d} | " + " | ".join(f"{P[a][s]:5.2f} {K[a].get(s,0):6.0f}" for a in adlar))
