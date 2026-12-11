"""Kaynak kare hızında görüntünün zaman çizgisi: programın KareIzgarasi'nin (app/ReliosExport/Core/KareIzgarasi.cs)
bağımsız eşi, tam kesirle.

0.23.9 (11 Aralık 2026; Claude, Fable ve Codex'in anlaştığı ölçüt): kaynak kare hızında x264 / NVENC / HEVC kareleri ya
kaynağın kare hızı ızgarasına oturur (FFmpeg'in "vfr" kipi; 0.17.1'in çıktısı: sabit kare hızı) ya da kaynağın zamanları
olduğu gibi korunur (passthrough + -enc_time_base filter; 0.23.5). Izgara yalnızca FFmpeg'in vfr kipinin hiçbir kareyi
atmayacağı, kaydırmayacağı ve kareleri en çok yarım kare oynatacağı kaynakta seçilir.

    x = (pts + kayma) · taban · r        kayma = av_rescale_q(-format.start_time, 1/1000000, taban)
    yuva = round(x) (sunum sırasında), d = x - yuva

Kaynağın zamanları korunur: kesintiye izin veren kap (mpegts, mpeg, flv, ogg …), kare hızı / taban bilinmiyor,
|ortalama - r| > %0,5, zaman damgası eksik, kod çözme sırasında geri giden zaman, yuva < 0, iki kare aynı yuvada,
bir kare iki yuvanın tam ortasında (FFmpeg'in yuvarlama hassasiyeti içinde), max(d) - min(d) > 0,5 kare. Atılan (D)
paketler sayılmaz.

Kullanım: python kare_izgarasi.py <ffprobe> <video> [<video> …]
"""
from decimal import Decimal
from fractions import Fraction
import json
import subprocess
import sys

KESINTILI = {"mpegts", "mpegtsraw", "mpeg", "flv", "live_flv", "hls", "m4v", "ogg", "dhav", "dvdvideo", "ty", "rcwt"}


def kesir(metin):
    """'30000/1001' → (30000, 1001), ffprobe'un yazdığı gibi (sadeleştirilmeden: FFmpeg'in hassasiyeti payın
    büyüklüğüne bağlı); geçersiz ya da sıfırsa None."""
    parca = str(metin).split("/")
    if len(parca) != 2 or not all(p.isascii() and p.isdigit() for p in parca):
        return None
    pay, payda = int(parca[0]), int(parca[1])
    return (pay, payda) if pay > 0 and payda > 0 else None


def yuvarla(pay, payda):
    """Tam sayı bölmesi, en yakına; yarımlar sıfırdan uzağa (FFmpeg'in AV_ROUND_NEAR_INF'i). payda > 0."""
    return (2 * pay + payda) // (2 * payda) if pay >= 0 else -((-2 * pay + payda) // (2 * payda))


def av_log2(x):
    return x.bit_length() - 1


def oku(ffprobe, yol):
    cikti = subprocess.run([ffprobe, "-v", "error", "-select_streams", "V:0", "-show_entries",
                            "packet=pts,dts,flags:stream=time_base,r_frame_rate,avg_frame_rate:format=start_time,format_name",
                            "-of", "json", str(yol)], capture_output=True, encoding="utf-8", errors="replace", timeout=600)
    if cikti.returncode:
        raise RuntimeError(cikti.stderr[-800:])
    return json.loads(cikti.stdout)


def karar(veri):
    """{'korunur': bool, 'neden': str, 'fr': (pay, payda) | None, 'kayma': Fraction (sn), 'yuvalar': [int]}"""
    sonuc = {"korunur": True, "fr": None, "kayma": Fraction(0), "yuvalar": []}

    def koru(neden):
        sonuc["neden"] = neden
        return sonuc

    bicim = veri.get("format", {})
    if set(str(bicim.get("format_name", "")).split(",")) & KESINTILI:
        return koru("kesintili kap")
    izler = veri.get("streams") or []
    if len(izler) != 1:
        return koru("görüntü izi yok")
    tb, r, ort = (kesir(izler[0].get(k)) for k in ("time_base", "r_frame_rate", "avg_frame_rate"))
    if tb is None or r is None or ort is None:
        return koru("kare hızı bilinmiyor")
    if abs(r[0] * ort[1] - ort[0] * r[1]) * 1000 > ort[0] * r[1] * 5:
        return koru("değişken kare hızı")
    fr = ort if ort[0] < 70 * ort[1] and r[0] > 210 * r[1] else r
    baslangic = bicim.get("start_time")
    bas_us = int(Decimal(baslangic) * 1000000) if baslangic not in (None, "N/A") else 0
    kayma = yuvarla(-bas_us * tb[1], 1000000 * tb[0])
    payda = tb[1] * fr[1]
    paylar, onceki_dts = [], None
    for p in veri.get("packets") or []:
        if "D" in str(p.get("flags", "")):
            continue
        if "pts" not in p:
            return koru("zaman damgası eksik")
        if "dts" in p:
            if onceki_dts is not None and p["dts"] < onceki_dts:
                return koru("zaman geri gidiyor")
            onceki_dts = p["dts"]
        paylar.append((p["pts"] + kayma) * tb[0] * fr[0])
    if not paylar:
        return koru("kare yok")
    paylar.sort()
    # FFmpeg x'i 2^-E hassasiyetle yuvarlar, kesirli değere 2^-17 ekler (E = 29 - log2(r payı), 0..16): tam ortaya bu
    # kadar yakın kare iki yuvadan hangisine düşeceği önceden bilinemez.
    e = max(0, min(16, 29 - av_log2(fr[0])))
    m = min(e, 12)
    yuvalar, en_az, en_cok = [], None, None
    for pay in paylar:
        yuva = yuvarla(pay, payda)
        kalan = pay - yuva * payda
        if abs(2 * abs(kalan) - payda) * (1 << m) <= 2 * payda:
            return koru("kare iki yuvanın ortasında")
        if yuva < 0:
            return koru("kare dosyanın başından önce")
        if yuvalar and yuva <= yuvalar[-1]:
            return koru("iki kare aynı yuvada")
        yuvalar.append(yuva)
        en_az = kalan if en_az is None else min(en_az, kalan)
        en_cok = kalan if en_cok is None else max(en_cok, kalan)
    if 2 * (en_cok - en_az) > payda:
        return koru("kareler ızgaraya dağınık")
    sonuc.update(korunur=False, neden="ızgara", fr=fr, kayma=Fraction(kayma) * Fraction(*tb), yuvalar=yuvalar)
    return sonuc


def izgara_zamanlari(sonuc):
    """Izgarada çıktının kare zamanları (sn, çıktının zaman çizgisinde); kaynağın zamanları korunuyorsa None."""
    if sonuc["korunur"]:
        return None
    return [Fraction(y) / Fraction(*sonuc["fr"]) for y in sonuc["yuvalar"]]


def kaynak_zamani_korunur(ffprobe, yol):
    return karar(oku(ffprobe, yol))["korunur"]


def satir(sonuc):
    """Smoke'un KAYNAK_ZAMANI satırıyla aynı biçim (CI karşılaştırır)."""
    if sonuc["korunur"]:
        return "KAYNAK_ZAMANI=korunur NEDEN=" + sonuc["neden"]
    return f"KAYNAK_ZAMANI=izgara KARE_HIZI={sonuc['fr'][0]}/{sonuc['fr'][1]} KARE={len(sonuc['yuvalar'])}"


if __name__ == "__main__":
    if len(sys.argv) < 3:
        sys.exit(__doc__)
    for yol in sys.argv[2:]:
        print(yol + ": " + satir(karar(oku(sys.argv[1], yol))))
