#!/usr/bin/env python3
"""HDR (PQ / HLG) deneme kaynaklari (Linux, dagitimin ffmpeg'i + numpy; programin parcasi degil).

Her kaynak bilinen bir SDR goruntusunden (sahne(): renk tablosu + gokyuzu, zemin, ten renkleri, doygun renkler, koyu
ayrinti; kareden kareye kayan bir nesne) BT.2408'e gore uretilir: SDR'nin beyazi = 203 nit (referans beyaz).
  a: yalnizca SDR araligi (en parlak yer 203 nit: ton esleme gerekmez)
  b: parlak yerler 1000 nite genisletilmis (en buyuk RGB > 0,5: 1 -> 1000 nit)
  s: a + kayan 32x32'lik parlak nokta (1000 nit beyaz)
  k: a + sol kenarda parlak serit (1000 nit): 9:16'ya kirpilinca disarida kalir
Sahne kesin formullerle uretilir (rastgele sayi yok): hdr_kontrol.py ayni kareyi yeniden uretip SDR asliyla karsilastirir.
Kullanim: python3 -I hdr_kaynaklari.py <cikti klasoru>   (hdr_manifest.json yazar)
"""
import json
import os
import subprocess
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import hdr_renk as R  # noqa: E402

TEPE = 1000 / R.REF  # 1000 nit, referans beyaza gore


def sahne(w, h, n, adet):
    """SDR BT.709 sinyali (0..1), n. kare (adet karelik video)."""
    y, x = np.mgrid[0:h, 0:w].astype(np.float64)
    u, v = x / w, y / h
    img = np.zeros((h, w, 3))
    # Ust yari: renk tablosu
    ust = v < 0.5
    bars = np.array([[1, 1, 1], [1, 1, 0], [0, 1, 1], [0, 1, 0], [1, 0, 1], [1, 0, 0], [0, 0, 1], [0, 0, 0]], float)
    i = np.minimum((u * 8).astype(int), 7)
    s1 = ust & (v < 0.12)
    img[s1] = bars[i[s1]] * np.where(u[s1] < 0.5, 0.75, 1.0)[:, None]
    s2 = ust & (v >= 0.12) & (v < 0.22)
    img[s2] = u[s2][:, None]                                   # gri rampa
    ten = np.array([[0.94, 0.78, 0.67], [0.87, 0.67, 0.53], [0.73, 0.53, 0.40], [0.55, 0.38, 0.27],
                    [0.36, 0.24, 0.17], [0.98, 0.86, 0.78]])
    s3 = ust & (v >= 0.22) & (v < 0.32)
    img[s3] = ten[np.minimum((u[s3] * 6).astype(int), 5)]       # ten renkleri
    renk = np.array([[1, 0, 0], [0, 1, 0], [0, 0, 1], [1, 0.5, 0], [0.6, 0, 1], [0, 0.7, 0.9]])
    s4 = ust & (v >= 0.32) & (v < 0.44)
    j = np.minimum((u[s4] * 6).astype(int), 5)
    t = (v[s4] - 0.32) / 0.12
    img[s4] = renk[j] * (0.2 + 0.8 * t)[:, None] + (1 - (0.2 + 0.8 * t))[:, None] * 0.5 * t[:, None]
    s5 = ust & (v >= 0.44)
    img[s5] = (u[s5] * 0.12)[:, None] + 0.02 * np.sin(u[s5] * 300)[:, None] + 0.02   # koyu ayrinti
    # Alt yari: gokyuzu, zemin, nesneler
    alt = ~ust
    gok = alt & (v < 0.72)
    tg = (v[gok] - 0.5) / 0.22
    img[gok] = np.stack([0.35 + 0.4 * tg, 0.55 + 0.3 * tg, 0.9 + 0.08 * tg], -1)
    zem = alt & (v >= 0.72)
    doku = 0.5 + 0.25 * np.sin(x[zem] * 0.21) * np.sin(y[zem] * 0.17) + 0.15 * np.sin((x[zem] + y[zem]) * 0.05)
    img[zem] = np.stack([0.30 * doku + 0.10, 0.45 * doku + 0.12, 0.18 * doku + 0.05], -1)
    for cx, cy, r, c in ((0.15, 0.62, 0.06, (0.85, 0.15, 0.12)), (0.38, 0.80, 0.08, (0.95, 0.80, 0.70)),
                         (0.62, 0.66, 0.05, (0.15, 0.65, 0.25)), (0.85, 0.84, 0.07, (0.60, 0.40, 0.90))):
        d = (u - cx) ** 2 + ((v - cy) * h / w) ** 2 < r * r
        img[d] = c
    # Kayan nesne (kareler arasi fark)
    kx = 0.1 + 0.8 * (n / max(adet - 1, 1))
    d = (u - kx) ** 2 + ((v - 0.58) * h / w) ** 2 < 0.03 ** 2
    img[d] = (0.98, 0.92, 0.30)
    return np.clip(img, 0, 1)


def genislet(lin, esik=0.5, tepe=TEPE):
    s = lin.max(-1, keepdims=True)
    k = np.clip((s - esik) / (1 - esik), 0, None)
    s2 = np.where(s > esik, s + (tepe - 1) * k ** 2, s)
    return lin * np.where(s > 1e-9, s2 / np.maximum(s, 1e-9), 1)


def dogrusal_kare(tur, w, h, n, adet):
    """Sahnenin dogrusal isigi (BT.709, referans beyaz 1), tur'a gore parlak yerlerle."""
    lin = R.sdr_coz(sahne(w, h, n, adet))
    if tur == "b":
        lin = genislet(lin)
    elif tur == "s":
        x0 = int((0.2 + 0.6 * n / max(adet - 1, 1)) * (w - 32))
        y0 = int(h * 0.55)
        lin[y0:y0 + 32, x0:x0 + 32] = TEPE
    elif tur == "k":
        lin[:, : max(8, w // 40)] = TEPE
    return lin


def hdr_sinyal(lin709, aktarim, primer):
    lin = lin709 @ R.matris("bt709", primer).T
    nit = np.clip(lin, 0, None) * R.REF
    return R.pq_kodla(nit) if aktarim == "pq" else R.hlg_kodla_ekran(nit, primer)


def kodla(dosya, w, h, fps, adet, tur, aktarim, primer, matris, aralik, kod, etiket=None, ek_giris=(), ek_cikis=()):
    """Kareleri uretip ffmpeg'e (gbrpf32le) verir; kaynagin renk matrisi / araligiyla YUV'ye cevrilir."""
    etiket = etiket or {}
    tr = etiket.get("trc", "smpte2084" if aktarim == "pq" else "arib-std-b67")
    pr = etiket.get("primaries", primer)
    cs = etiket.get("colorspace", "bt2020nc" if matris == "bt2020" else matris)
    pix = kod.get("pix", "yuv420p10le")
    vf = f"scale=out_color_matrix={matris}:out_range={aralik}:flags=accurate_rnd+full_chroma_int+bitexact,format={pix}"
    cmd = ["ffmpeg", "-hide_banner", "-loglevel", "error", "-y", *ek_giris, "-f", "rawvideo", "-pix_fmt", "gbrpf32le",
           "-s", f"{w}x{h}", "-r", str(fps), "-i", "-", "-vf", vf, *kod["arg"]]
    if pr:
        cmd += ["-color_primaries", pr]
    if tr:
        cmd += ["-color_trc", tr]
    if cs:
        cmd += ["-colorspace", cs]
    if aralik and not etiket.get("aralik_yok"):
        cmd += ["-color_range", aralik]
    cmd += [*ek_cikis, dosya]
    p = subprocess.Popen(cmd, stdin=subprocess.PIPE)
    for n in range(adet):
        sig = hdr_sinyal(dogrusal_kare(tur, w, h, n, adet), aktarim, primer).astype(np.float32)
        p.stdin.write(np.stack([sig[..., 1], sig[..., 2], sig[..., 0]]).tobytes())  # gbr
    p.stdin.close()
    if p.wait():
        raise SystemExit(f"kodlanamadi: {dosya}")


X265 = "log-level=error:preset=fast:crf=6"
HDR10 = ":hdr10=1:repeat-headers=1:master-display=G(13250,34500)B(7500,3000)R(34000,16000)WP(15635,16450)L(10000000,1):max-cll=1000,400"
HEVC = {"arg": ["-c:v", "libx265", "-x265-params", X265]}
HEVC10 = {"arg": ["-c:v", "libx265", "-x265-params", X265 + HDR10]}
HEVC_MP4 = {"arg": ["-c:v", "libx265", "-x265-params", X265 + HDR10, "-tag:v", "hvc1"]}
HEVC_ATC = {"arg": ["-c:v", "libx265", "-x265-params", X265 + ":atc-sei=18", "-tag:v", "hvc1"]}

KAYNAKLAR = [
    # dosya, w, h, fps, kare, tur, aktarim, primer, matris, aralik, kodlayici, etiket, aciklama
    ("hdr_pq_a_1080p30.mkv", 1920, 1080, 30, 24, "a", "pq", "bt2020", "bt2020", "tv", HEVC, None,
     "PQ, yalnizca SDR araligi (ton esleme yok), HEVC MKV"),
    ("hdr_pq_b_1080p30_hdr10.mkv", 1920, 1080, 30, 24, "b", "pq", "bt2020", "bt2020", "tv", HEVC10, None,
     "PQ, parlak yerler 1000 nit, HDR10 bilgisi (mastering display, MaxCLL), HEVC MKV"),
    ("hdr_pq_s_1080p60_hdr10.mp4", 1920, 1080, 60, 30, "s", "pq", "bt2020", "bt2020", "tv", HEVC_MP4, None,
     "PQ, kayan parlak nokta, 60 fps, HDR10 bilgisi, HEVC MP4"),
    ("hdr_hlg_a_1080x1920_60.mov", 1080, 1920, 60, 30, "a", "hlg", "bt2020", "bt2020", "tv", HEVC, None,
     "HLG dikey 1080x1920 60 fps (telefon), yalnizca SDR araligi, HEVC MOV"),
    ("hdr_hlg_b_1080p30.mp4", 1920, 1080, 30, 24, "b", "hlg", "bt2020", "bt2020", "tv",
     {"arg": ["-c:v", "libx265", "-x265-params", X265, "-tag:v", "hvc1"]}, None, "HLG, parlak yerler 1000 nit, HEVC MP4"),
    ("hdr_hlg_s_atc.mp4", 1920, 1080, 30, 24, "s", "hlg", "bt2020", "bt2020", "tv", HEVC_ATC, {"trc": "bt2020-10"},
     "HLG yalnizca karede (akis bt2020-10, ATC SEI = HLG), kayan parlak nokta"),
    ("hdr_pq_b_720p25_vp9.webm", 1280, 720, 25, 20, "b", "pq", "bt2020", "bt2020", "tv",
     {"arg": ["-c:v", "libvpx-vp9", "-profile:v", "2", "-crf", "4", "-b:v", "0", "-deadline", "realtime", "-cpu-used", "8"]},
     None, "PQ VP9 profil 2 (10 bit) WebM 720p 25 fps"),
    ("hdr_hlg_b_720p50_av1.mkv", 1280, 720, 50, 20, "b", "hlg", "bt2020", "bt2020", "tv",
     {"arg": ["-c:v", "libsvtav1", "-preset", "12", "-crf", "8"]}, None, "HLG AV1 10 bit MKV 720p 50 fps"),
    ("hdr_pq_b_prores_p3.mov", 1920, 1080, 30, 12, "b", "pq", "smpte432", "bt2020", "tv",
     {"arg": ["-c:v", "prores_ks", "-profile:v", "3"], "pix": "yuv422p10le"}, None,
     "PQ ProRes 422 HQ 10 bit, P3 (D65) primerleri"),
    ("hdr_hlg_b_h264_10bit.mp4", 1280, 720, 30, 20, "b", "hlg", "bt2020", "bt2020", "tv",
     {"arg": ["-c:v", "libx264", "-preset", "fast", "-crf", "4", "-profile:v", "high10"]}, None,
     "HLG H.264 High 10 MP4"),
    ("hdr_pq_b_tam_aralik.mkv", 1920, 1080, 30, 12, "b", "pq", "bt2020", "bt2020", "pc", HEVC, None,
     "PQ tam aralik (full range)"),
    ("hdr_pq_b_etiketsiz.mkv", 1920, 1080, 30, 12, "b", "pq", "bt2020", "bt2020", "tv", HEVC,
     {"primaries": None, "colorspace": None, "aralik_yok": True},
     "PQ yalnizca aktarim etiketli (primer, matris, aralik yok: BT.2020, sinirli kabul edilir)"),
    ("hdr_hlg_b_bt709.mkv", 1920, 1080, 30, 12, "b", "hlg", "bt709", "bt709", "tv", HEVC, {"colorspace": "bt709"},
     "HLG BT.709 primerli ve matrisli"),
    ("hdr_pq_b_4k30.mkv", 3840, 2160, 30, 8, "b", "pq", "bt2020", "bt2020", "tv", HEVC10, None, "PQ 4K 30 fps, HDR10 bilgisi"),
    ("hdr_pq_k_1080p30.mkv", 1920, 1080, 30, 12, "k", "pq", "bt2020", "bt2020", "tv", HEVC, None,
     "PQ, parlak serit yalnizca sol kenarda (9:16'ya kirpilinca disarida: ton esleme gerekmez)"),
    ("sdr_bt2020_10bit.mkv", 1920, 1080, 30, 12, "a", "sdr", "bt2020", "bt2020", "tv", HEVC, {"trc": "bt2020-10"},
     "SDR BT.2020 10 bit (HDR degil: cevrilmemeli)"),
    # 0.17.1: 8 bit BT.601 kaynakta matris donusumu (kayipsiz 4:4:4 ciktida tam cozunurluklu renk; 0.17.0'daki yalnizca
    # full_chroma_int 8 bitte etkisizdi: ortalama / %99 0,80 / 9,1).
    ("sdr_bt601_8bit_sd.mkv", 720, 576, 25, 12, "a", "sdr", "smpte170m", "bt601", "tv",
     {"arg": ["-c:v", "libx264", "-preset", "fast", "-qp", "0"], "pix": "yuv420p"}, None,
     "SDR BT.601 8 bit SD 720x576 25 fps, kayipsiz H.264 (HDR degil; matris BT.709'a cevrilir)"),
]


def sdr_kodla_2020(dosya, w, h, fps, adet, kod):
    """SDR BT.2020 (bt2020-10): BT.709 sahnesi BT.2020 renklerine, BT.1886 ile."""
    vf = "scale=out_color_matrix=bt2020:out_range=tv:flags=accurate_rnd+full_chroma_int+bitexact,format=yuv420p10le"
    cmd = ["ffmpeg", "-hide_banner", "-loglevel", "error", "-y", "-f", "rawvideo", "-pix_fmt", "gbrpf32le", "-s", f"{w}x{h}",
           "-r", str(fps), "-i", "-", "-vf", vf, *kod["arg"], "-color_primaries", "bt2020", "-color_trc", "bt2020-10",
           "-colorspace", "bt2020nc", "-color_range", "tv", dosya]
    p = subprocess.Popen(cmd, stdin=subprocess.PIPE)
    for n in range(adet):
        lin = R.sdr_coz(sahne(w, h, n, adet)) @ R.matris("bt709", "bt2020").T
        sig = R.sdr_kodla(lin).astype(np.float32)
        p.stdin.write(np.stack([sig[..., 1], sig[..., 2], sig[..., 0]]).tobytes())
    p.stdin.close()
    if p.wait():
        raise SystemExit(f"kodlanamadi: {dosya}")


def sdr_kodla_601(dosya, w, h, fps, adet, kod):
    """SDR BT.601 (SD): BT.709 sahnesinin R'G'B' sinyali BT.601 matrisiyle (program renkleri degil yalnizca matrisi cevirir)."""
    vf = f"scale=out_color_matrix=bt601:out_range=tv:flags=accurate_rnd+full_chroma_int+bitexact,format={kod['pix']}"
    cmd = ["ffmpeg", "-hide_banner", "-loglevel", "error", "-y", "-f", "rawvideo", "-pix_fmt", "gbrpf32le", "-s", f"{w}x{h}",
           "-r", str(fps), "-i", "-", "-vf", vf, *kod["arg"], "-color_primaries", "smpte170m", "-color_trc", "smpte170m",
           "-colorspace", "smpte170m", "-color_range", "tv", dosya]
    p = subprocess.Popen(cmd, stdin=subprocess.PIPE)
    for n in range(adet):
        sig = sahne(w, h, n, adet).astype(np.float32)
        p.stdin.write(np.stack([sig[..., 1], sig[..., 2], sig[..., 0]]).tobytes())
    p.stdin.close()
    if p.wait():
        raise SystemExit(f"kodlanamadi: {dosya}")


def main():
    out = sys.argv[1]
    os.makedirs(out, exist_ok=True)
    liste = []
    for (dosya, w, h, fps, adet, tur, aktarim, primer, matris, aralik, kod, etiket, aciklama) in KAYNAKLAR:
        yol = os.path.join(out, dosya)
        if aktarim == "sdr":
            (sdr_kodla_601 if matris == "bt601" else sdr_kodla_2020)(yol, w, h, fps, adet, kod)
        else:
            kodla(yol, w, h, fps, adet, tur, aktarim, primer, matris, aralik, kod, etiket)
        liste.append(dict(dosya=dosya, w=w, h=h, fps=fps, kare=adet, tur=tur, aktarim=aktarim, primer=primer,
                          aciklama=aciklama, donme=0))
        print(f"{dosya}: {os.path.getsize(yol) / 1e6:.1f} MB", flush=True)
    # Dondurme bilgili (90 derece): goruntu 1080x1920
    don = "hdr_pq_b_donuk90.mp4"
    subprocess.run(["ffmpeg", "-hide_banner", "-loglevel", "error", "-y", "-display_rotation:v:0", "90",
                    "-i", os.path.join(out, "hdr_pq_s_1080p60_hdr10.mp4"), "-map", "0", "-c", "copy",
                    os.path.join(out, don)], check=True)
    liste.append(dict(dosya=don, w=1920, h=1080, fps=60, kare=30, tur="s", aktarim="pq", primer="bt2020",
                      aciklama="PQ, 90 derece dondurme bilgili (goruntu 1080x1920), HDR10 bilgisi", donme=90))
    with open(os.path.join(out, "hdr_manifest.json"), "w", encoding="utf-8") as f:
        json.dump(liste, f, ensure_ascii=False, indent=1)
    print(f"{len(liste)} HDR deneme kaynagi hazir.")


if __name__ == "__main__":
    main()
