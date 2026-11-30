#!/usr/bin/env python3
"""HDR (PQ / HLG) -> SDR donusumunun programdan BAGIMSIZ numpy karsiligi (dogrulama icin; programin parcasi degil).

Programin yontemi (app/ReliosExport/Core/Hdr.cs) standartlardan burada yeniden yazildi:
  ITU-R BT.2100 (PQ EOTF, HLG ters OETF + OOTF, 1000 nit ekran, sistem gamasi 1,2), BT.2087 (BT.2020 -> BT.709,
  dogrusal isikta), BT.2408 (referans beyaz 203 nit = SDR'nin beyazi), BT.1886 (SDR ekrani, gama 2,4), FFmpeg tonemap'in
  mobius egrisi (vf_tonemap.c; en buyuk RGB'ye gore, renk tonu korunur), en parlak yer: dogrusal isikta 8x8'lik
  ortalamalarin en buyuk RGB'si.
Renk farki: CIEDE2000 (Sharma, Wu, Dalal 2005; __main__ tablosuyla denetlenir), CIELAB D65, BT.709 SDR ekraninda.
Kullanim: python -I hdr_renk.py   (kendi kendini denetler)
"""
import numpy as np

REF = 203.0          # BT.2408 referans beyaz (nit)
LW = 1000.0          # HLG ekraninin tepesi (nit)
GAMA = 1.2           # HLG sistem gamasi
J = 0.3              # mobius'un dogrusal kaldigi yer
ESIK = 1.25          # bu kadarina kadar ton esleme yok (programdaki Hdr.TonEslemeEsigi)

PRIMER = {
    "bt709": (0.640, 0.330, 0.300, 0.600, 0.150, 0.060),
    "bt2020": (0.708, 0.292, 0.170, 0.797, 0.131, 0.046),
    "smpte432": (0.680, 0.320, 0.265, 0.690, 0.150, 0.060),
}
D65 = (0.3127, 0.3290)


def rgb_xyz(primer):
    xr, yr, xg, yg, xb, yb = PRIMER[primer]
    p = np.array([[xr / yr, xg / yg, xb / yb], [1, 1, 1],
                  [(1 - xr - yr) / yr, (1 - xg - yg) / yg, (1 - xb - yb) / yb]])
    w = np.array([D65[0] / D65[1], 1, (1 - D65[0] - D65[1]) / D65[1]])
    return p * np.linalg.solve(p, w)


def matris(kaynak, hedef="bt709"):
    """Dogrusal RGB kaynak -> hedef (ayni beyaz)."""
    return np.linalg.inv(rgb_xyz(hedef)) @ rgb_xyz(kaynak)


def primer_coz(etiket):
    return etiket if etiket in ("bt709", "smpte432") else "bt2020"


# --- PQ (SMPTE ST 2084)
M1, M2 = 2610 / 16384, 2523 / 4096 * 128
C1, C2, C3 = 3424 / 4096, 2413 / 4096 * 32, 2392 / 4096 * 32


def pq_coz(e):
    ep = np.clip(e, 0, 1) ** (1 / M2)
    return 10000 * (np.maximum(ep - C1, 0) / (C2 - C3 * ep)) ** (1 / M1)


def pq_kodla(nit):
    y = np.clip(np.asarray(nit, float) / 10000, 0, 1) ** M1
    return ((C1 + C2 * y) / (1 + C3 * y)) ** M2


# --- HLG (ARIB STD-B67 / BT.2100)
HA, HB, HC = 0.17883277, 0.28466892, 0.55991073


def hlg_sahne(e):
    e = np.clip(e, 0, 1)
    return np.where(e <= 0.5, e * e / 3, (np.exp((e - HC) / HA) + HB) / 12)


def hlg_oetf(s):
    s = np.clip(s, 0, 1)
    return np.where(s <= 1 / 12, np.sqrt(3 * s), HA * np.log(np.maximum(12 * s - HB, 1e-12)) + HC)


def hlg_ekran(rgb, primer="bt2020"):
    """HLG R'G'B' -> ekran isigi (nit; parlakliga gore OOTF, siyah 0)."""
    y = rgb_xyz(primer)[1]
    s = hlg_sahne(rgb)
    ys = s @ y
    return LW * s * np.where(ys > 0, ys, 0)[..., None] ** (GAMA - 1)


def hlg_kodla_ekran(nit, primer="bt2020"):
    """Ekran isigi (nit) -> HLG R'G'B' (ters OOTF + OETF)."""
    y = rgb_xyz(primer)[1]
    fd = np.clip(np.asarray(nit, float) / LW, 0, None)
    yd = fd @ y
    ys = np.where(yd > 0, yd ** (1 / GAMA), 0)
    k = np.where(ys > 0, np.maximum(ys, 1e-30) ** (1 - GAMA), 0)
    return hlg_oetf(fd * k[..., None])


def mobius(x, j, tepe):
    a = -j * j * (tepe - 1) / (j * j - 2 * j + tepe)
    b = (j * j - 2 * j * tepe + tepe) / max(tepe - 1, 1e-6)
    return np.where(x <= j, x, (b * b + 2 * b * j + j * j) / (b - a) * (x + a) / (x + b))


# --- BT.1886 (Lw = 1, Lb = 0)
def sdr_coz(v):
    return np.clip(v, 0, None) ** 2.4


def sdr_kodla(l):
    return np.clip(l, 0, 1) ** (1 / 2.4)


def dogrusal(rgb, aktarim, primer="bt2020"):
    """HDR R'G'B' (0..1) -> BT.709 dogrusal isik, referans beyaz = 1."""
    nit = pq_coz(rgb) if aktarim == "pq" else hlg_ekran(rgb, primer)
    return (nit / REF) @ matris(primer).T


def tepe(rgb, aktarim, primer="bt2020", blok=8):
    """Karenin en parlak yeri: dogrusal isikta blok x blok ortalamalarin en buyuk RGB'si (referans beyaza gore)."""
    lin = np.clip(dogrusal(rgb, aktarim, primer), 0, None)
    h, w = (lin.shape[0] // blok) * blok, (lin.shape[1] // blok) * blok
    if h == 0 or w == 0:
        return float(lin.max())
    b = lin[:h, :w].reshape(h // blok, blok, w // blok, blok, 3).mean((1, 3))
    return float(b.max())


def sdr(rgb, aktarim, p, primer="bt2020"):
    """HDR R'G'B' -> SDR BT.709 sinyali (0..1), tepe p ile."""
    lin = dogrusal(rgb, aktarim, primer)
    if p > ESIK:
        s = np.maximum(lin.max(-1, keepdims=True), 1e-6)
        lin = lin * (mobius(s, J, p) / s)
    return sdr_kodla(lin)


# --- CIELAB / CIEDE2000 (BT.709 SDR ekraninda, D65)
_M709 = rgb_xyz("bt709")
_BEYAZ = _M709 @ np.ones(3)


def lab(sinyal709):
    xyz = sdr_coz(np.clip(sinyal709, 0, 1)) @ _M709.T / _BEYAZ
    f = np.where(xyz > (6 / 29) ** 3, np.cbrt(xyz), xyz / (3 * (6 / 29) ** 2) + 4 / 29)
    return np.stack([116 * f[..., 1] - 16, 500 * (f[..., 0] - f[..., 1]), 200 * (f[..., 1] - f[..., 2])], -1)


def de2000(lab1, lab2):
    L1, a1, b1 = lab1[..., 0], lab1[..., 1], lab1[..., 2]
    L2, a2, b2 = lab2[..., 0], lab2[..., 1], lab2[..., 2]
    Cm = (np.hypot(a1, b1) + np.hypot(a2, b2)) / 2
    G = 0.5 * (1 - np.sqrt(Cm ** 7 / (Cm ** 7 + 25 ** 7)))
    a1p, a2p = (1 + G) * a1, (1 + G) * a2
    C1p, C2p = np.hypot(a1p, b1), np.hypot(a2p, b2)
    h1p = np.degrees(np.arctan2(b1, a1p)) % 360
    h2p = np.degrees(np.arctan2(b2, a2p)) % 360
    dLp, dCp, dhp = L2 - L1, C2p - C1p, h2p - h1p
    dhp = np.where(C1p * C2p == 0, 0, np.where(dhp > 180, dhp - 360, np.where(dhp < -180, dhp + 360, dhp)))
    dHp = 2 * np.sqrt(C1p * C2p) * np.sin(np.radians(dhp / 2))
    Lpm, Cpm, hs = (L1 + L2) / 2, (C1p + C2p) / 2, h1p + h2p
    hpm = np.where(C1p * C2p == 0, hs, np.where(np.abs(h1p - h2p) <= 180, hs / 2,
                                                np.where(hs < 360, (hs + 360) / 2, (hs - 360) / 2)))
    T = (1 - 0.17 * np.cos(np.radians(hpm - 30)) + 0.24 * np.cos(np.radians(2 * hpm))
         + 0.32 * np.cos(np.radians(3 * hpm + 6)) - 0.20 * np.cos(np.radians(4 * hpm - 63)))
    dth = 30 * np.exp(-(((hpm - 275) / 25) ** 2))
    Rc = 2 * np.sqrt(Cpm ** 7 / (Cpm ** 7 + 25 ** 7))
    Sl = 1 + 0.015 * (Lpm - 50) ** 2 / np.sqrt(20 + (Lpm - 50) ** 2)
    Sc, Sh = 1 + 0.045 * Cpm, 1 + 0.015 * Cpm * T
    Rt = -np.sin(np.radians(2 * dth)) * Rc
    return np.sqrt((dLp / Sl) ** 2 + (dCp / Sc) ** 2 + (dHp / Sh) ** 2 + Rt * (dCp / Sc) * (dHp / Sh))


def _denetle():
    hata = 0
    # CIEDE2000: Sharma, Wu, Dalal (2005) tablosundan
    for a, b, e in [((50.0, 2.6772, -79.7751), (50.0, 0.0, -82.7485), 2.0425),
                    ((50.0, 3.1571, -77.2803), (50.0, 0.0, -82.7485), 2.8615),
                    ((50.0, -1.3802, -84.2814), (50.0, 0.0, -82.7485), 1.0000),
                    ((50.0, 2.5, 0.0), (73.0, 25.0, -18.0), 27.1492),
                    ((60.2574, -34.0099, 36.2677), (60.4626, -34.1751, 39.4387), 1.2644),
                    ((22.7233, 20.0904, -46.6940), (23.0331, 14.9730, -42.5619), 2.0373),
                    ((2.0776, 0.0795, -1.1350), (0.9033, -0.0636, -0.5514), 0.9082)]:
        d = float(de2000(np.array(a), np.array(b)))
        hata += abs(d - e) >= 1e-3
        print(f"{'OK  ' if abs(d - e) < 1e-3 else 'FARK'} CIEDE2000 {d:.4f} (beklenen {e:.4f})")
    for nit in (0.1, 100, 203, 1000, 10000):
        g = float(pq_coz(pq_kodla(nit)))
        hata += abs(g - nit) > nit * 1e-9
        print(f"{'OK  ' if abs(g - nit) <= nit * 1e-9 else 'FARK'} PQ gidis-donus {nit} nit -> {g}")
    rgb = np.array([[0.2, 0.4, 0.6], [0.75, 0.75, 0.75], [0.9, 0.1, 0.3]])
    g = hlg_kodla_ekran(hlg_ekran(rgb))
    hata += float(np.abs(g - rgb).max()) > 1e-9
    print(f"{'OK  ' if float(np.abs(g - rgb).max()) <= 1e-9 else 'FARK'} HLG gidis-donus en buyuk fark {float(np.abs(g - rgb).max()):.2e}")
    gri = float(hlg_ekran(np.array([0.75, 0.75, 0.75]))[0])
    hata += abs(gri - 203.15) > 0.01
    print(f"{'OK  ' if abs(gri - 203.15) <= 0.01 else 'FARK'} HLG %75 gri -> {gri:.2f} nit (BT.2408: 203)")
    m = matris("bt2020")
    hata += abs(m[0, 0] - 1.6604910021) > 1e-9
    print(f"{'OK  ' if abs(m[0, 0] - 1.6604910021) <= 1e-9 else 'FARK'} BT.2087 rr {m[0, 0]:.10f}")
    print(f"\nhdr_renk: {hata} fark.")
    return hata


if __name__ == "__main__":
    raise SystemExit(1 if _denetle() else 0)
