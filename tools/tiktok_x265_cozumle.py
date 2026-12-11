"""x265 çalışması çözümlemesi: ozet günlüğündeki SONUC satırları → klip / varyant başına RD eğrileri, BD-rate (x264'e göre),
bugünkü varsayılanın (B0@vbv 8000/12000, CRF 24) kalitesine ulaşan CRF ve boyut oranı, TikTok benzetiminden sonra kalite."""
import json, re, sys, math, collections
import numpy as np
from scipy.interpolate import PchipInterpolator

REF_VAR = "B0@vbv-maxrate=8000:vbv-bufsize=12000"
REF_CRF = 24.0
satirlar = []
for yol in sys.argv[1:]:
    for l in open(yol, encoding="utf-8", errors="replace"):
        i = l.find("SONUC|")
        if i >= 0:
            try:
                satirlar.append(json.loads(l[i + 6:].strip()))
            except json.JSONDecodeError:
                pass
veri = collections.defaultdict(dict)  # (klip, varyant) -> crf -> kayıt
for d in satirlar:
    veri[(d["klip"], d["varyant"])][float(d["crf"])] = d
klipler = sorted({k for k, _ in veri})
varyantlar = sorted({v for _, v in veri})
print(f"{len(satirlar)} SONUC satırı, {len(klipler)} klip, {len(varyantlar)} varyant")

def deger(d, yol):
    x = d
    for p in yol.split("."):
        x = x.get(p) if isinstance(x, dict) else None
        if x is None:
            return None
    return float(x)

def ssim_db(s):
    return -10 * math.log10(max(1e-9, 1 - s))

OLCULER = [("dogrudan.vmaf_neg", "dosya VMAF NEG"), ("dogrudan.vmaf", "dosya VMAF"), ("dogrudan.psnr_y", "dosya PSNR-Y"),
           ("dogrudan.ssim", "dosya SSIM(dB)"), ("dogrudan.vmaf_tel", "dosya telefon"), ("dogrudan.cambi", "dosya CAMBI"),
           ("S1.vmaf_neg", "S1 VMAF NEG"), ("S1.psnr_y", "S1 PSNR-Y"), ("S2.vmaf_neg", "S2 VMAF NEG"), ("S2.psnr_y", "S2 PSNR-Y")]

def egri(klip, var, olcu):
    noktalar = []
    for crf, d in sorted(veri.get((klip, var), {}).items()):
        q = deger(d, olcu)
        if q is None:
            continue
        if olcu.endswith("ssim"):
            q = ssim_db(q)
        noktalar.append((crf, d["kbps"], q))
    return noktalar

def bd_rate(ref, test):
    """Bjøntegaard delta rate (%): aynı kalitede test / ref bit hızı farkı; log-oran, PCHIP, ortak kalite aralığı."""
    if len(ref) < 4 or len(test) < 4:
        return None
    def hazirla(n):
        n = sorted(n, key=lambda t: t[2])
        q = np.array([t[2] for t in n]); r = np.log10([t[1] for t in n])
        # kalite kesin artan olmalı
        tut = np.concatenate([[True], np.diff(q) > 1e-9])
        return q[tut], r[tut]
    q1, r1 = hazirla(ref); q2, r2 = hazirla(test)
    lo, hi = max(q1.min(), q2.min()), min(q1.max(), q2.max())
    if hi <= lo or len(q1) < 3 or len(q2) < 3:
        return None
    f1, f2 = PchipInterpolator(q1, r1), PchipInterpolator(q2, r2)
    xs = np.linspace(lo, hi, 200)
    ort = np.trapezoid(f2(xs) - f1(xs), xs) / (hi - lo)
    return (10 ** ort - 1) * 100

def crf_icin(klip, var, olcu, hedef):
    """Kalitenin hedefe eşit olduğu (en yüksek) CRF ve o noktadaki kb/s (CRF'de PCHIP)."""
    n = egri(klip, var, olcu)
    if len(n) < 3:
        return None
    crf = np.array([t[0] for t in n]); kb = np.log10([t[1] for t in n]); q = np.array([t[2] for t in n])
    fq, fk = PchipInterpolator(crf, q), PchipInterpolator(crf, kb)
    xs = np.linspace(crf.min(), crf.max(), 1201)
    ok = xs[fq(xs) >= hedef]
    if not len(ok):
        return None
    c = ok.max()
    return c, 10 ** fk(c)

def ara(klip, var, olcu, c):
    n = egri(klip, var, olcu)
    if len(n) < 3:
        return None
    crf = np.array([t[0] for t in n]); q = np.array([t[2] for t in n]); kb = np.log10([t[1] for t in n])
    if not (crf.min() <= c <= crf.max()):
        return None
    return float(PchipInterpolator(crf, q)(c)), float(10 ** PchipInterpolator(crf, kb)(c))

print("\n## BD-rate (%; eksi = aynı kalitede daha küçük), x264 B0 (sınırsız) ve bugünkü varsayılana (B0@vbv) göre")
for refad in ("B0", REF_VAR):
    print(f"\n### referans {refad}")
    for olcu, ad in OLCULER:
        if olcu.endswith("cambi"):
            continue
        satir = []
        for var in varyantlar:
            if var == refad:
                continue
            bd = [bd_rate(egri(k, refad, olcu), egri(k, var, olcu)) for k in klipler]
            bd = [b for b in bd if b is not None]
            if bd:
                satir.append(f"{var}: ort {np.mean(bd):+.1f} (en kötü {max(bd):+.1f}, n={len(bd)})")
        print(f"- {ad}: " + " · ".join(satir))

print(f"\n## Bugünkü varsayılanın ({REF_VAR}, CRF {REF_CRF:g}) dosya kalitesine ulaşan CRF ve boyut oranı (VMAF NEG)")
for var in varyantlar:
    if var.startswith("B0"):
        continue
    sat = []
    for k in klipler:
        ref = veri.get((k, REF_VAR), {}).get(REF_CRF)
        if not ref:
            continue
        hedef = deger(ref, "dogrudan.vmaf_neg")
        r = crf_icin(k, var, "dogrudan.vmaf_neg", hedef)
        if r:
            sat.append((k, r[0], r[1] / ref["kbps"]))
    if sat:
        print(f"- {var}: " + ", ".join(f"{k} CRF {c:.1f} ×{o:.2f}" for k, c, o in sat)
              + f"  | en düşük CRF {min(s[1] for s in sat):.1f}, boyut ort ×{np.mean([s[2] for s in sat]):.2f}")

print("\n## Tek CRF ile (tam sayılar): bugünkü varsayılana göre kalite farkı (en kötü klip / ort) ve boyut oranı (ort)")
for var in varyantlar:
    if var.startswith("B0"):
        continue
    for c in range(20, 33):
        fark = collections.defaultdict(list); oran = []
        for k in klipler:
            ref = veri.get((k, REF_VAR), {}).get(REF_CRF)
            if not ref:
                continue
            for olcu, _ in OLCULER:
                rq = deger(ref, olcu)
                a = ara(k, var, olcu, c)
                if rq is None or a is None:
                    continue
                if olcu.endswith("ssim"):
                    rq = ssim_db(rq)
                fark[olcu].append(a[0] - rq)
                if olcu == "dogrudan.vmaf_neg":
                    oran.append(a[1] / ref["kbps"])
        if not oran:
            continue
        parca = []
        for olcu, ad in OLCULER:
            if fark[olcu]:
                f = fark[olcu]
                kotu = max(f) if olcu.endswith("cambi") else min(f)
                parca.append(f"{ad} {kotu:+.2f}/{np.mean(f):+.2f}")
        print(f"- {var} CRF {c}: boyut ×{np.mean(oran):.2f} (en büyük ×{max(oran):.2f}) · " + " · ".join(parca))

print("\n## Hız (kodlama kare/sn, ort) ve profil")
for var in varyantlar:
    hiz = [d["kod_fps"] for (k, v), cs in veri.items() if v == var for d in cs.values() if d.get("kod_fps")]
    prof = sorted({d.get("profil") for (k, v), cs in veri.items() if v == var for d in cs.values() if d.get("profil")})
    if hiz:
        print(f"- {var}: {np.mean(hiz):.2f} kare/sn · {prof[:4]}")
