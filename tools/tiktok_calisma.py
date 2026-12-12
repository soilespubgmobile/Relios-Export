#!/usr/bin/env python3
"""TikTok'a yüklenecek x264 / x265 dosyası için sıkıştırma çalışması. Programın parçası değildir.

Her ayar (varyant) ve CRF için:
  1. Kayıpsız kaynak kesiti programın TikTok komutuyla x264'e (varyant adı H ile başlıyorsa programın HEVC yolundaki
     gibi x265'e: -preset, -profile:v main / main10, -crf, -x265-params; 0.24.0 çalışması) kodlanır (ses yok).
  2. Yükleme dosyası TikTok'un yeniden kodlamasının benzetiminden geçirilir:
       S1: 1080p60 HEVC, x265 medium, 2300 kb/s (TikTok'un 1080p60 sürümü H.265 ~2,2-2,4 Mb/s ölçüldü)
       S2: 720p30 HEVC, x265 medium, 1200 kb/s (yaklaşık)
  3. Yükleme dosyası ve benzetimler kaynağa göre ölçülür: VMAF (v0.6.1 ve telefon), PSNR Y/U/V, SSIM;
     bantlanma (CAMBI, her 5. kare). libvmaf yoksa (yerel) yalnızca PSNR ve SSIM.
Sonuç satırları: 'SONUC|{json}' (varyant) ve 'KAYNAK|{json}' (kaynağın kendisi yüklenseydi).

Kullanım:
  tiktok_calisma.py kaynak --kaynak ref.mkv --ad klip
  tiktok_calisma.py olc --kaynak ref.mkv --ad klip --grup A [--crf 22,24,26,28,30] [--varyant "B0;AQ3@vbv-maxrate=6000"]
  tiktok_calisma.py varyantlar
"""

from __future__ import annotations

import argparse
import math
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import time
from pathlib import Path

FF = os.environ.get("FFMPEG", "ffmpeg")
FP = os.environ.get("FFPROBE", "ffprobe")
ISP = int(os.environ.get("ISP", str(os.cpu_count() or 4)))  # ölçüm / benzetim iş parçacığı

# Programın TikTok varsayılanı (0.11.0-0.13.1): veryslow, CRF, High, ref 16, önden bakış 250, 8 iş parçacığı,
# anahtar kare en çok 10 sn (60 fps'te 600), en az ve sahne eşiği x264'ün.
TEMEL_PARAMS = "threads=8:ref=16:keyint={keyint}:rc-lookahead=250"

# ad: (grup, hız ayarı ya da None, tune ya da None, ek x264 parametreleri, açıklama)
VARYANTLAR: dict[str, tuple[str, str | None, str | None, str, str]] = {
    "B0": ("A", None, None, "", "şimdiki TikTok varsayılanı"),
    "AQ3": ("A", None, None, "aq-mode=3", "AQ kipi 3 (karanlığa öncelik)"),
    "AQ2": ("A", None, None, "aq-mode=2", "AQ kipi 2 (otomatik varyans)"),
    "AQS08": ("A", None, None, "aq-strength=0.8", "AQ gücü 0,8"),
    "AQS12": ("A", None, None, "aq-strength=1.2", "AQ gücü 1,2"),
    "PSY05": ("B", None, None, "psy-rd=0.5,0", "psy-rd 0,5"),
    "PSY0": ("B", None, None, "psy=0", "psy kapalı"),
    "TSSIM": ("B", None, "ssim", "", "tune ssim"),
    "TFILM": ("B", None, "film", "", "tune film"),
    "DBM1": ("C", None, None, "deblock=-1,-1", "deblock -1:-1"),
    "DBP1": ("C", None, None, "deblock=1,1", "deblock 1:1"),
    "QC05": ("C", None, None, "qcomp=0.5", "qcomp 0,5"),
    "QC07": ("C", None, None, "qcomp=0.7", "qcomp 0,7"),
    "CQO2": ("C", None, None, "chroma-qp-offset=2", "kroma QP ofseti +2"),
    "TESA": ("D", None, None, "me=tesa:merange=32", "hareket arama tesa, aralık 32"),
    "SUB11": ("D", None, None, "subme=11", "alt piksel 11"),
    "NOFPS": ("D", None, None, "fast-pskip=0", "hızlı P atlama kapalı"),
    "BF16": ("D", None, None, "bframes=16", "16 B-kare"),
    "PLACEBO": ("E", "placebo", None, "", "placebo hız ayarı"),
    "AQ3S08": ("E", None, None, "aq-mode=3:aq-strength=0.8", "AQ kipi 3, güç 0,8"),
    "AQ3PSY05": ("E", None, None, "aq-mode=3:psy-rd=0.5,0", "AQ kipi 3, psy-rd 0,5"),
    "MR48": ("E", None, None, "merange=48", "arama aralığı 48"),
}

# x265 varyantları (0.24.0 çalışması). Parametre dizisi elle yazılmaz: programın kendisi üretir (Smoke --kodlayici-kontrol,
# HevcSecenekleri; TikTok profili + Video.Kodlayici=X265 + aşağıdaki ayarlar), kodlamayı programın motoru yapar (FFmpeg
# n9.0.3 + x265 4.3, tools/tiktok_hevc_linux.sh; programdaki gibi NUT ham görüntüden). x265'in çıktısı frame-threads'e
# bağlı (kendiliğinden işlemciye göre seçilir): X265_TEMEL'de sabit (programda da sabitlenecek); lookahead-slices hız
# ayarına bağlı, işlemciye değil. ad: (grup, Smoke ayarları, açıklama). "AD@Alan=Değer,Alan=Değer": ek Smoke ayarları
# (ör. HSLOW@Video.X265.AqModu=3 ya da HSLOW@Video.X265.MaksBitHizi=8000,Video.X265.Tampon=12000).
X265_TEMEL = ["Video.Kodlayici=X265", "Video.X265.IsParcacigi=4"]
X265_VARYANTLAR: dict[str, tuple[str, list[str], str]] = {
    "HMED": ("H", ["Video.X265.OnAyar=medium"], "x265 medium"),
    "HSLOW": ("H", ["Video.X265.OnAyar=slow"], "x265 slow"),
    "HSLOWER": ("H", ["Video.X265.OnAyar=slower"], "x265 slower"),
    "HVSLOW": ("H", ["Video.X265.OnAyar=veryslow"], "x265 veryslow"),
    "HM10": ("H", ["Video.X265.OnAyar=slow", "Video.X265.OnBit=True"], "x265 slow, 10 bit (Main 10)"),
}

# TikTok benzetimleri: ad, kısa kenar (None: aynı), kare hızı (None: aynı), x265 bit hızı (kb/s)
BENZETIMLER = [("S1", None, None, 2300), ("S2", 720, 30, 1200)]


def komut(args: list[str], zaman_asimi: float | None = None) -> subprocess.CompletedProcess:
    r = subprocess.run(args, capture_output=True, text=True, errors="replace", timeout=zaman_asimi)
    if r.returncode != 0:
        raise RuntimeError(f"komut başarısız ({r.returncode}): {' '.join(args)}\n{r.stderr[-4000:]}")
    return r


def vmaf_var() -> bool:
    r = subprocess.run([FF, "-hide_banner", "-filters"], capture_output=True, text=True)
    return " libvmaf " in r.stdout


def bilgi(yol: Path) -> dict:
    r = komut([FP, "-v", "error", "-select_streams", "v:0", "-count_packets", "-show_entries",
               "stream=width,height,r_frame_rate,nb_read_packets,pix_fmt", "-of", "json", str(yol)])
    s = json.loads(r.stdout)["streams"][0]
    pay, payda = s["r_frame_rate"].split("/")
    return {"w": int(s["width"]), "h": int(s["height"]), "fps": int(pay) / int(payda),
            "kare": int(s["nb_read_packets"]), "pix": s.get("pix_fmt")}


def akis_bayt(yol: Path) -> int:
    r = komut([FP, "-v", "error", "-select_streams", "v:0", "-show_entries", "packet=size", "-of", "csv=p=0",
               str(yol)])
    return sum(int(x) for x in r.stdout.split() if x.strip().isdigit())


def tb(fps: float) -> int:
    return 30 if round(fps) <= 30 else 60


RENK_DONUSUMU = re.compile(r"csp:(\S+) range:(\S+) sar:\S+ -> w:\d+ h:\d+ fmt:\S+ csp:(\S+) range:(\S+)")


def renk_donusumu_yok(log: str) -> None:
    """Ölçüm grafiğinde hiçbir ölçekleyici renk uzayını / aralığını değiştirmemeli (vf_scale'in ayrıntılı satırı)."""
    for m in RENK_DONUSUMU.finditer(log):
        if m.group(1) != m.group(3) or m.group(2) != m.group(4):
            raise RuntimeError(f"ölçüm grafiğinde renk dönüşümü: {m.group(0)}")


# FFmpeg 7.1'den beri süzgeç grafiği renk uzayını ve aralığını da uzlaştırır: iki girişli süzgeçte (libvmaf, psnr)
# etiketleri farklı iki görüntü (programın x265 çıktısı BT.709 / sınırlı etiketli, kaynak etiketsiz) aynı uzaya
# kendiliğinden çevrilir (etiketsiz = BT.601 sayılır: Y / U / V matris farkı kadar bozulur, ölçü kodlamadan bağımsız
# bir tavana takılır). İki girişe aynı etiket verilir; setparams yalnızca etiketi değiştirir, örneklere dokunmaz.
ETIKET = "setparams=color_primaries=bt709:color_trc=bt709:colorspace=bt709:range=tv,"


def kuyruk_olculeri(v: list[float], pencere: int) -> dict:
    """Kare dizisinin kuyruğu: P5 (480 karede en düşükten 24. kare; eski vmaf_p5 tanımı), en düşük %5'in ortalaması ve
    en kötü kayan pencerenin (pencere = 1 sn'lik kare sayısı) ortalaması. Kareler sunum sırasında (setpts=N)."""
    s = sorted(v)
    n5 = max(1, math.ceil(len(s) * 0.05))
    w = max(1, min(pencere, len(v)))
    t = sum(v[:w])
    en = t
    for i in range(w, len(v)):
        t += v[i] - v[i - w]
        en = min(en, t)
    return {"p5": round(s[max(0, int(len(s) * 0.05) - 1)], 3), "alt5": round(sum(s[:n5]) / n5, 3),
            "pencere": round(en / w, 3)}


def vbv_degerleri(args: list[str]) -> tuple[float, float] | None:
    """Kodlama komutundan en yüksek bit hızı ve tampon (kb/s, kb): x265 -maxrate / -bufsize, x264 vbv-maxrate / -bufsize."""
    if "-maxrate" in args and "-bufsize" in args:
        return (float(args[args.index("-maxrate") + 1].rstrip("k")), float(args[args.index("-bufsize") + 1].rstrip("k")))
    if "-x264-params" in args:
        p = args[args.index("-x264-params") + 1]
        m, b = re.search(r"vbv-maxrate=(\d+)", p), re.search(r"vbv-bufsize=(\d+)", p)
        if m and b:
            return float(m.group(1)), float(b.group(1))
    return None


def vbv_benzetimi(yol: Path, maxrate: float, tampon: float, fps: float, baslangic: float = 0.9) -> dict:
    """Kod çözme sırasında tampon benzetimi (doluluk başta tampon × 0,9; her kare sonrası maxrate / fps dolar, tampon
    üstü kesilir; kare bitleri çıkınca doluluk < 0 ise taşma) ve sunum zamanına göre en yüksek 1 sn'lik bit toplamı."""
    j = json.loads(komut([FP, "-v", "error", "-select_streams", "v:0", "-show_entries", "packet=size,pts_time",
                          "-of", "json", str(yol)]).stdout)
    paketler = j.get("packets", [])
    tb_bit, ek = tampon * 1000, maxrate * 1000 / fps
    dolu = baslangic * tb_bit
    en_az, tasma = dolu, 0
    for pk in paketler:
        dolu -= int(pk["size"]) * 8
        if dolu < 0:
            tasma += 1
        en_az = min(en_az, dolu)
        dolu = min(tb_bit, dolu + ek)
    zs = sorted((float(pk["pts_time"]), int(pk["size"]) * 8) for pk in paketler
                if pk.get("pts_time") not in (None, "N/A"))
    bas, top, tepe = 0, 0, 0
    for z, b in zs:
        top += b
        while zs[bas][0] <= z - 1.0 + 1e-9:
            top -= zs[bas][1]
            bas += 1
        tepe = max(tepe, top)
    return {"tasma": tasma, "en_az_kbit": round(en_az / 1000, 1), "tepe_1sn_kbit": round(tepe / 1000, 1),
            "maxrate": maxrate, "tampon": tampon}


def olc_vmaf(bozuk: Path, kaynak: Path, kaynak_fps: float, hedef_fps: float | None, olcek: tuple[int, int] | None,
             ad: str, gecici: Path, cambi: bool) -> dict:
    """Bozuk akışı kaynağa göre ölçer. Kare sırası zaman damgasından bağımsız (setpts=N)."""
    kt = tb(kaynak_fps)
    d = "[0:v]" + ETIKET
    if olcek:
        d += f"scale={olcek[0]}:{olcek[1]}:flags=bicubic,"
    r = f"[1:v]{ETIKET}settb=1/{kt},setpts=N,"
    if hedef_fps:
        r += f"fps={hedef_fps:g},settb=1/{int(hedef_fps)},setpts=N,"
        d += f"format=yuv420p,settb=1/{int(hedef_fps)},setpts=N[d];"
    else:
        d += f"format=yuv420p,settb=1/{kt},setpts=N[d];"
    r += "format=yuv420p[r];"
    sonuc: dict = {}
    log = gecici / f"{ad}.json"
    if vmaf_var():
        modeller = ("version=vmaf_v0.6.1\\\\:name=vmaf|"
                    "version=vmaf_v0.6.1neg\\\\:name=vmaf_neg|"
                    "version=vmaf_v0.6.1\\\\:name=vmaf_phone\\\\:enable_transform=true")
        g = (d + r + f"[d][r]libvmaf=model={modeller}:feature=name=psnr|name=float_ssim:"
             f"n_threads={ISP}:log_fmt=json:log_path={log}")
        renk_donusumu_yok(komut([FF, "-hide_banner", "-nostdin", "-v", "verbose", "-i", str(bozuk), "-i", str(kaynak),
                                 "-lavfi", g, "-f", "null", "-"]).stderr)
        j = json.loads(log.read_text())
        kareler = j["frames"]
        sonuc["kare"] = len(kareler)
        for anahtar, yeni in (("vmaf", "vmaf"), ("vmaf_neg", "vmaf_neg"), ("vmaf_phone", "vmaf_tel"), ("psnr_y", "psnr_y"),
                              ("psnr_cb", "psnr_u"), ("psnr_cr", "psnr_v"), ("float_ssim", "ssim")):
            v = [k["metrics"][anahtar] for k in kareler if anahtar in k["metrics"]]
            if v:
                sonuc[yeni] = round(sum(v) / len(v), 4)
                if anahtar == "vmaf":
                    sonuc["vmaf_min"] = round(min(v), 3)
                if anahtar in ("vmaf", "vmaf_neg", "psnr_y"):
                    # 12 Aralık: eskiden yalnız standart VMAF'ın P5'i vardı (tablolarda yanlışlıkla "NEG p5" yazıldı)
                    for k, deger in kuyruk_olculeri(v, round(hedef_fps or kaynak_fps)).items():
                        sonuc[f"{yeni}_{k}"] = deger
        if cambi:
            log2 = gecici / f"{ad}.cambi.json"
            g2 = (d + r + f"[d][r]libvmaf=feature=name=cambi:n_subsample=5:n_threads={ISP}:"
                  f"log_fmt=json:log_path={log2}")
            renk_donusumu_yok(komut([FF, "-hide_banner", "-nostdin", "-v", "verbose", "-i", str(bozuk), "-i", str(kaynak),
                                     "-lavfi", g2, "-f", "null", "-"]).stderr)
            k2 = [k["metrics"]["cambi"] for k in json.loads(log2.read_text())["frames"] if "cambi" in k["metrics"]]
            if k2:
                sonuc["cambi"] = round(sum(k2) / len(k2), 4)
                sonuc["cambi_max"] = round(max(k2), 4)
    else:
        # Yerel: PSNR ve SSIM (FFmpeg süzgeçleri)
        st = gecici / f"{ad}.psnr.log"
        g = d + r + f"[d]split[d1][d2];[r]split[r1][r2];[d1][r1]psnr=stats_file={st};[d2][r2]ssim"
        e = komut([FF, "-hide_banner", "-nostdin", "-v", "verbose", "-i", str(bozuk), "-i", str(kaynak), "-lavfi", g,
                   "-f", "null", "-"]).stderr
        renk_donusumu_yok(e)
        ys, us, vs = [], [], []
        for satir in st.read_text().splitlines():
            m = dict(re.findall(r"(\w+):([-\d.inf]+)", satir))
            # Aynı kareler (sonsuz PSNR) ortalamayı bozmasın: libvmaf gibi üstten sınırla (60 dB)
            ys.append(min(60.0, float(m["psnr_y"])))
            us.append(min(60.0, float(m["psnr_u"])))
            vs.append(min(60.0, float(m["psnr_v"])))
        sonuc["kare"] = len(ys)
        sonuc["psnr_y"] = round(sum(ys) / len(ys), 4)
        sonuc["psnr_u"] = round(sum(us) / len(us), 4)
        sonuc["psnr_v"] = round(sum(vs) / len(vs), 4)
        sonuc["psnr_y_min"] = round(min(ys), 3)
        m = re.findall(r"SSIM Y:([\d.]+).*All:([\d.]+)", e)
        if m:
            sonuc["ssim"] = float(m[-1][0])
            sonuc["ssim_all"] = float(m[-1][1])
    return sonuc


def benzet(yukleme: Path, ad: str, gecici: Path, kaynak_bilgi: dict) -> list[tuple[str, Path, dict]]:
    """Yükleme dosyasını TikTok benzetimlerinden geçirir."""
    cikti = []
    for bad, kisa, fps, kbps in BENZETIMLER:
        yol = gecici / f"{ad}_{bad}.mp4"
        vf = []
        w, h = kaynak_bilgi["w"], kaynak_bilgi["h"]
        if fps:
            vf.append(f"settb=1/{tb(kaynak_bilgi['fps'])},setpts=N,fps={fps}")
        if kisa and min(w, h) > kisa:
            if w >= h:
                yw, yh = round(w * kisa / h / 2) * 2, kisa
            else:
                yw, yh = kisa, round(h * kisa / w / 2) * 2
            vf.append(f"scale={yw}:{yh}:flags=bicubic")
        args = [FF, "-hide_banner", "-nostdin", "-v", "error", "-y", "-i", str(yukleme), "-an"]
        if vf:
            args += ["-vf", ",".join(vf)]
        args += ["-c:v", "libx265", "-preset", "medium", "-b:v", f"{kbps}k", "-maxrate", f"{kbps}k", "-bufsize",
                 f"{kbps * 2}k", "-x265-params", f"log-level=error:pools={ISP}:frame-threads=2", str(yol)]
        t0 = time.time()
        renk_donusumu_yok(komut(args[:3] + ["-v", "verbose"] + args[5:]).stderr)
        b = bilgi(yol)
        cikti.append((bad, yol, {"kbps": round(akis_bayt(yol) * 8 / (b["kare"] / b["fps"]) / 1000, 1),
                                 "sure": round(time.time() - t0, 1), "fps": fps}))
    return cikti


def olc_benzetimler(yukleme: Path, kaynak: Path, kb: dict, ad: str, gecici: Path) -> dict:
    sonuc = {}
    for bad, yol, bb in benzet(yukleme, ad, gecici, kb):
        olcek = (kb["w"], kb["h"]) if bad != "S1" else None
        m = olc_vmaf(yol, kaynak, kb["fps"], bb["fps"], olcek, f"{ad}_{bad}", gecici, cambi=bad == "S1")
        m["kbps"] = bb["kbps"]
        m["sure"] = bb["sure"]
        sonuc[bad] = m
        yol.unlink(missing_ok=True)
    return sonuc


def x264_komutu(kaynak: Path, cikti: Path, varyant: str, crf: float, keyint: int) -> list[str]:
    # "AD@a=1:b=2": AD varyantına ek x264 parametreleri (ör. B0@vbv-maxrate=6000:vbv-bufsize=12000)
    ad, _, ek2 = varyant.partition("@")
    _, hiz, tune, ek, _ = VARYANTLAR[ad]
    p = TEMEL_PARAMS.format(keyint=keyint) + f":crf={crf:g}"
    if ek:
        p += ":" + ek
    if ek2:
        p += ":" + ek2
    args = [FF, "-hide_banner", "-nostdin", "-v", "error", "-y", "-i", str(kaynak), "-an", "-c:v", "libx264",
            "-preset", hiz or "veryslow"]
    if tune:
        args += ["-tune", tune]
    args += ["-profile:v", "high", "-level:v", "5.1", "-x264-params", p, str(cikti)]
    return args


SMOKE = os.environ.get("SMOKE", "")
HEVC = os.environ.get("HEVC", "")


def x265_secenekleri(kaynak: Path, varyant: str, crf: float, gecici: Path) -> list[str]:
    """Programın x265 parametre dizisi (HevcSecenekleri) bu varyant ve CRF için.
    "x265:" ile başlayan ek, programda alanı olmayan bir x265 ayarıdır (yalnızca çalışmada denenir; ör.
    "x265:b-intra=1" ya da "x265:tu-intra-depth=3:tu-inter-depth=3"): programın -x265-params dizisinin sonuna eklenir
    (x265 sıradakini sonuncuyla değiştirir)."""
    ad, _, ek = varyant.partition("@")
    _, ayarlar, _ = X265_VARYANTLAR[ad]
    ekler = [x for x in ek.split(",") if x]
    ham = [x[5:] for x in ekler if x.startswith("x265:")]
    alanlar = [x for x in ekler if not x.startswith("x265:")]
    args = [SMOKE, str(kaynak), str(gecici / "smoke"), "--sadece-komut", "--kodlayici-kontrol"]
    for a in X265_TEMEL + ayarlar + [f"Video.X265.Kalite={int(crf)}"] + alanlar:
        args += ["--ayarla", a]
    r = subprocess.run(args, capture_output=True, text=True, timeout=600)
    satir = next((x for x in r.stdout.splitlines() if x.startswith("KODLAYICI_JSON=")), None)
    if satir is None:
        raise RuntimeError("Smoke parametre dizisi vermedi:\n" + r.stdout[-2000:] + r.stderr[-2000:])
    secenekler = json.loads(satir.split("=", 1)[1])
    return ham_ekle(secenekler, ham)


def ham_ekle(secenekler: list[str], ham: list[str]) -> list[str]:
    if not ham:
        return secenekler
    if any(not re.fullmatch(r"[a-z0-9-]+=[^:=\s]+(:[a-z0-9-]+=[^:=\s]+)*", h) for h in ham):
        raise ValueError(f"x265 ayarı yanlış yazılmış: {ham}")
    i = secenekler.index("-x265-params")
    return secenekler[:i + 1] + [secenekler[i + 1] + ":" + ":".join(ham)] + secenekler[i + 2:]


def x265_kodla(kaynak: Path, cikti: Path, secenekler: list[str]) -> None:
    """Programdaki gibi (VideoCiktisi.HevcYaz): kaynak NUT ham görüntü olarak programın HEVC motoruna verilir."""
    p1 = subprocess.Popen([FF, "-hide_banner", "-nostdin", "-v", "error", "-i", str(kaynak), "-map", "0:v:0", "-an",
                           "-c:v", "rawvideo", "-f", "nut", "pipe:1"], stdout=subprocess.PIPE)
    try:
        r = subprocess.run([HEVC, "-hide_banner", "-nostdin", "-v", "error", "-y", "-f", "nut",
                            "-colorspace", "bt709", "-color_range", "tv", "-color_primaries", "bt709",
                            "-color_trc", "bt709", "-i", "pipe:0", "-map", "0:v:0", "-an", "-map_metadata", "-1",
                            "-map_chapters", "-1", "-fps_mode", "passthrough", "-enc_time_base", "demux",
                            *secenekler, "-tag:v", "hvc1", str(cikti)], stdin=p1.stdout, capture_output=True, text=True)
    finally:
        p1.stdout.close()
        p1.wait()
    if r.returncode or p1.returncode:
        raise RuntimeError(f"x265 kodlaması başarısız ({r.returncode}/{p1.returncode}): {r.stderr[-2000:]}")


def profil_seviye(yol: Path) -> str:
    j = json.loads(subprocess.check_output([FP, "-v", "error", "-select_streams", "v:0", "-show_entries",
                                            "stream=profile,level,pix_fmt", "-of", "json", str(yol)]))
    s0 = j["streams"][0]
    return f"{s0.get('profile')}@{s0.get('level')} {s0.get('pix_fmt')}"


def kodlayici_surumu(yol: Path) -> str:
    # x265'in bilgi SEI'si MP4'te hvcC kutusunda (moov dosyanın sonunda): baştan ve sondan bakılır.
    tum = yol.read_bytes()
    veri = tum[:1000000] + tum[-1000000:]
    m = re.search(rb"x264 - core [^\x00]{0,60}", veri) or re.search(rb"x265 \(build [^\x00]{0,60}|HEVC encoder version [^\x00]{0,40}", veri)
    return m.group(0).decode("ascii", "replace").split(" - H.264")[0] if m else "?"


def yaz(onek: str, d: dict) -> None:
    print(f"{onek}|{json.dumps(d, ensure_ascii=False, separators=(',', ':'))}", flush=True)


def x264_surumu(yol: Path) -> str:
    veri = yol.read_bytes()[:400000]
    m = re.search(rb"x264 - core [^\x00]{0,60}", veri)
    return m.group(0).decode("ascii", "replace").split(" - H.264")[0] if m else "?"


def cmd_kaynak(a: argparse.Namespace) -> None:
    kaynak = Path(a.kaynak)
    kb = bilgi(kaynak)
    with tempfile.TemporaryDirectory(dir=a.gecici) as g:
        gecici = Path(g)
        d = {"klip": a.ad, "w": kb["w"], "h": kb["h"], "fps": round(kb["fps"], 3), "kare": kb["kare"]}
        d["dogrudan"] = olc_vmaf(kaynak, kaynak, kb["fps"], None, None, "kaynak", gecici, cambi=True)
        d.update(olc_benzetimler(kaynak, kaynak, kb, "kaynak", gecici))
        yaz("KAYNAK", d)


def cmd_olc(a: argparse.Namespace) -> None:
    kaynak = Path(a.kaynak)
    kb = bilgi(kaynak)
    keyint = round(10 * kb["fps"]) if kb["fps"] else 600
    crfler = [float(x) for x in a.crf.split(",")]
    if a.varyant:
        varyantlar = [v for v in a.varyant.split(";") if v]
    else:
        gruplar = a.grup.split(",")
        varyantlar = ([v for v, t in VARYANTLAR.items() if t[0] in gruplar]
                      + [v for v, t in X265_VARYANTLAR.items() if t[0] in gruplar])
    sure = kb["kare"] / kb["fps"]
    surum_yazildi = False
    for v in varyantlar:
        for crf in crfler:
            with tempfile.TemporaryDirectory(dir=a.gecici) as g:
                gecici = Path(g)
                x265 = v.partition("@")[0] in X265_VARYANTLAR
                yukleme = gecici / f"{v.replace('@', '_').replace(':', '_').replace('=', '-')}_{crf:g}.{'mp4' if x265 else 'mkv'}"
                secenekler = x265_secenekleri(kaynak, v, crf, gecici) if x265 else None
                t0 = time.time()
                kod_args = secenekler if x265 else x264_komutu(kaynak, yukleme, v, crf, keyint)
                if x265:
                    x265_kodla(kaynak, yukleme, secenekler)
                else:
                    komut(kod_args)
                kod_sure = time.time() - t0
                if not surum_yazildi:
                    print(f"KODLAYICI|{kodlayici_surumu(yukleme)}", flush=True)
                    surum_yazildi = True
                bayt = akis_bayt(yukleme)
                d = {"klip": a.ad, "varyant": v, "kod": "x265" if x265 else "x264", "crf": crf, "bayt": bayt,
                     "profil": profil_seviye(yukleme), "secenekler": " ".join(secenekler) if secenekler else None,
                     "kbps": round(bayt * 8 / sure / 1000, 1), "kod_sure": round(kod_sure, 1),
                     "kod_fps": round(kb["kare"] / kod_sure, 2)}
                d["dogrudan"] = olc_vmaf(yukleme, kaynak, kb["fps"], None, None, "yukleme", gecici, cambi=True)
                vbv = vbv_degerleri(kod_args)
                if vbv:
                    d["vbv"] = vbv_benzetimi(yukleme, vbv[0], vbv[1], kb["fps"])
                d.update(olc_benzetimler(yukleme, kaynak, kb, "yukleme", gecici))
                yaz("SONUC", d)


def kare_ozetleri(yol: Path) -> list[str]:
    """Çözülen karelerin md5'leri, sırayla (zaman damgasından bağımsız)."""
    r = komut([FF, "-hide_banner", "-nostdin", "-v", "error", "-i", str(yol), "-map", "0:v:0", "-an",
               "-f", "framemd5", "-"])
    return [s.rsplit(",", 1)[1].strip() for s in r.stdout.splitlines() if s and not s.startswith("#")]


def cmd_program(a: argparse.Namespace) -> None:
    """Programın kendi yolu (Smoke gerçek dışa aktarma: Exporter → VideoCiktisi.HevcYaz → son kap) ile çalışmanın aracı
    (x265_kodla) aynı ayarla aynı kaynağı kodlar; çözülen kareler, akış boyutu ve ölçüler karşılaştırılır."""
    kaynak = Path(a.kaynak)
    kb = bilgi(kaynak)
    sure = kb["kare"] / kb["fps"]
    crf = float(a.crf)
    ad, _, ek = a.varyant.partition("@")
    _, ayarlar, _ = X265_VARYANTLAR[ad]
    alanlar = [x for x in ek.split(",") if x]
    if any(x.startswith("x265:") for x in alanlar):
        raise ValueError("programın yolunda yalnızca programın alanları denenir")
    with tempfile.TemporaryDirectory(dir=a.gecici) as g:
        gecici = Path(g)
        klasor = gecici / "program"
        klasor.mkdir()
        args = [SMOKE, str(kaynak), str(klasor)]
        for x in X265_TEMEL + ayarlar + [f"Video.X265.Kalite={int(crf)}"] + alanlar:
            args += ["--ayarla", x]
        t0 = time.time()
        r = subprocess.run(args, capture_output=True, text=True, errors="replace", timeout=7200)
        t_prog = time.time() - t0
        cikti = next((s.split(": ", 1)[1].strip() for s in r.stdout.splitlines() if s.startswith("Çıktı: ")), None)
        if r.returncode or not cikti:
            raise RuntimeError(f"Smoke dışa aktarması başarısız ({r.returncode}):\n{r.stdout[-3000:]}{r.stderr[-2000:]}")
        for s in r.stdout.splitlines():
            if s.startswith(("KAYNAK_ZAMANI=", "Video:", "NOT=", "Bilgi:")):
                print(f"SMOKE|{s}", flush=True)
        prog = Path(cikti)
        arac = gecici / "arac.mp4"
        secenekler = x265_secenekleri(kaynak, a.varyant, crf, gecici)
        t0 = time.time()
        x265_kodla(kaynak, arac, secenekler)
        t_arac = time.time() - t0
        kp, ka = kare_ozetleri(prog), kare_ozetleri(arac)
        bp, ba = akis_bayt(prog), akis_bayt(arac)
        d = {"klip": a.ad, "varyant": a.varyant, "crf": crf, "cikti": prog.name, "kodlayici": kodlayici_surumu(prog),
             "profil": profil_seviye(prog), "kare_program": len(kp), "kare_arac": len(ka),
             "ayni_kareler": kp == ka, "farkli_kare": sum(1 for x, y in zip(kp, ka) if x != y) + abs(len(kp) - len(ka)),
             "bayt_program": bp, "bayt_arac": ba, "bayt_orani": round(bp / ba, 5),
             "kbps_program": round(bp * 8 / sure / 1000, 1), "sure_program": round(t_prog, 1),
             "sure_arac": round(t_arac, 1), "secenekler": " ".join(secenekler)}
        d["dogrudan_program"] = olc_vmaf(prog, kaynak, kb["fps"], None, None, "program", gecici, cambi=True)
        d["dogrudan_arac"] = olc_vmaf(arac, kaynak, kb["fps"], None, None, "arac", gecici, cambi=True)
        yaz("PROGRAM", d)


def main() -> None:
    p = argparse.ArgumentParser()
    alt = p.add_subparsers(dest="komut", required=True)
    pr = alt.add_parser("program")
    pr.add_argument("--kaynak", required=True)
    pr.add_argument("--ad", required=True)
    pr.add_argument("--varyant", required=True)
    pr.add_argument("--crf", default="24")
    pr.add_argument("--gecici", default=None)
    k = alt.add_parser("kaynak")
    k.add_argument("--kaynak", required=True)
    k.add_argument("--ad", required=True)
    k.add_argument("--gecici", default=None)
    o = alt.add_parser("olc")
    o.add_argument("--kaynak", required=True)
    o.add_argument("--ad", required=True)
    o.add_argument("--grup", default="A")
    o.add_argument("--varyant", default="")
    o.add_argument("--crf", default="22,24,26,28,30")
    o.add_argument("--gecici", default=None)
    alt.add_parser("varyantlar")
    a = p.parse_args()
    if a.komut == "kaynak":
        cmd_kaynak(a)
    elif a.komut == "program":
        cmd_program(a)
    elif a.komut == "olc":
        cmd_olc(a)
    else:
        for v, (gr, hiz, tune, ek, aciklama) in VARYANTLAR.items():
            print(f"{v}\t{gr}\t{hiz or 'veryslow'}\t{tune or '-'}\t{ek or '-'}\t{aciklama}")


if __name__ == "__main__":
    try:
        main()
    except RuntimeError as e:
        print(f"HATA|{e}", file=sys.stderr, flush=True)
        sys.exit(1)
