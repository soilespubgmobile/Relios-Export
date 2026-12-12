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

Kullanım: python kare_izgarasi.py [--tipik | --ortalama] <ffprobe> <video> [<video> …]
(--tipik: kaynağın zamanları korunuyorsa x265'e verilen tipik kare hızı, 0.24.0)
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
                            "packet=pts,dts,flags:stream=time_base,r_frame_rate,avg_frame_rate,start_time:format=start_time,format_name",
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


def program_karari(veri):
    """Programın dışa aktarmadaki kararı (MediaProbe.KaynakZamaniniOku; Smoke'un KAYNAK_ZAMANI satırı): görüntü izinde
    değişken kare hızı (|ortalama - r| > %0,5) taramadan önce sayılır, sonra karar(). Kararın kendisi karar()'la aynıdır;
    yalnızca kesintili kaptaki değişken kare hızlı kaynakta neden "değişken kare hızı" olur."""
    izler = veri.get("streams") or []
    if len(izler) == 1:
        r, ort = (kesir(izler[0].get(k)) for k in ("r_frame_rate", "avg_frame_rate"))
        if r is not None and ort is not None and abs(r[0] * ort[1] - ort[0] * r[1]) * 1000 > ort[0] * r[1] * 5:
            return {"korunur": True, "neden": "değişken kare hızı", "fr": None, "kayma": Fraction(0), "yuvalar": []}
    return karar(veri)


# Tipik kare hızı (0.24.0; programın KareIzgarasi.TipikKareHizi'sinin eşi, tam kesirle): kaynağın zamanları korunuyorsa
# Kararlı bölümlerin kare sayısıyla ağırlıklı alt ortancası. Düzenli düşen karelerde 8 aralık kullanılır.
TIPIK_PENCERE = 8
TIPIK_EN_COK = 1000
STANDART_HIZLAR = [(10, 1), (12, 1), (15, 1), (20, 1), (24000, 1001), (24, 1), (25, 1), (30000, 1001), (30, 1), (48000, 1001),
                   (48, 1), (50, 1), (60000, 1001), (60, 1), (72, 1), (90, 1), (96, 1), (100, 1), (120000, 1001), (120, 1),
                   (144, 1), (240, 1)]


def kareleri_oku(ffprobe, yol):
    p = subprocess.run([ffprobe, "-v", "error", "-threads", "auto", "-select_streams", "V:0", "-show_entries",
                        "frame=pts,duration:stream=time_base,duration_ts:format=format_name", "-of", "json", str(yol)],
                       capture_output=True, encoding="utf-8", errors="replace", timeout=600)
    return {} if p.returncode else json.loads(p.stdout)


def sunum(veri):
    if set(veri.get("format", {}).get("format_name", "").split(",")) & KESINTILI:
        return None
    izler, kareler = veri.get("streams") or [], veri.get("frames") or []
    if len(izler) != 1 or len(kareler) < 2:
        return None
    tb = kesir(izler[0].get("time_base"))
    z = [f.get("pts") for f in kareler]
    if not tb or None in z or any(a >= b for a, b in zip(z, z[1:])):
        return None
    return z, tb


def ortalama_kare_hizi(veri):
    s = sunum(veri)
    if not s:
        return None
    z, tb = s
    son = veri["frames"][-1].get("duration", 0)
    sure = z[-1] - z[0] + son if son > 0 else veri["streams"][0].get("duration_ts", 0)
    if sure <= z[-1] - z[0]:
        return None
    h = Fraction(len(z), sure) / Fraction(*tb)
    if h >= TIPIK_EN_COK:
        return None
    if max(h.numerator, h.denominator) > 2**31 - 1:
        h = Fraction(yuvarla(h.numerator * 1000, h.denominator), 1000)
    return (h.numerator, h.denominator) if h else None


def tipik_kare_hizi(veri):
    s = sunum(veri)
    if not s:
        return None
    zamanlar, tb = s
    n, bas, bolumler = len(zamanlar) - 1, 0, []
    while bas < n:
        son = bas + 1
        az = cok = zamanlar[son] - zamanlar[bas]
        while son < n:
            d = zamanlar[son + 1] - zamanlar[son]
            az, cok = min(az, d), max(cok, d)
            if cok - az > max(int(az >= 3), az // 20):
                break
            son += 1
        adet = son - bas
        if adet >= (2 if n < 2 * TIPIK_PENCERE else TIPIK_PENCERE):
            adim = adet if adet < 8 else adet // 4 * 2
            toplam = sum(zamanlar[i + adim] - zamanlar[i] for i in range(bas, son - adim + 1))
            bolumler.append((Fraction(adim * (adet - adim + 1), toplam), adet + int(son == n)))
        bas = son
    agirlik = sum(w for _, w in bolumler)
    if agirlik and agirlik * 2 >= n:
        orta = (agirlik - 1) // 2
        for hiz, w in sorted(bolumler):
            if orta < w:
                h = hiz / Fraction(*tb)
                break
            orta -= w
    else:
        k = min(TIPIK_PENCERE, n)
        hizlar = sorted(Fraction(k) / ((zamanlar[i + k] - zamanlar[i]) * Fraction(*tb))
                        for i in range(n + 1 - k) if zamanlar[i + k] > zamanlar[i])
        if not hizlar:
            return None
        h = hizlar[(len(hizlar) - 1) // 2]
    if h < 1:
        return (1, 1)
    if h >= TIPIK_EN_COK:
        return None
    adaylar = [(abs(h - Fraction(*s)), sira, s) for sira, s in enumerate(STANDART_HIZLAR)
               if abs(h - Fraction(*s)) <= Fraction(*s) / 200]
    if adaylar:
        return min(adaylar)[2]
    if h.numerator > 2**31 - 1 or h.denominator > 2**31 - 1:
        h = Fraction(yuvarla(h.numerator * 1000, h.denominator), 1000)
    return (h.numerator, h.denominator)


def program_tipik(veri, ffprobe=None, yol=None, ortalama=False):
    """Programın tipik kare hızı (Smoke'un TIPIK_KARE_HIZI satırı): yalnızca kaynağın zamanları korunuyorsa."""
    k = program_karari(veri)
    if not k["korunur"] or k["neden"] in ("kesintili kap", "zaman geri gidiyor", "zaman damgası eksik", "zamanlar okunamadı"):
        return None
    kareler = kareleri_oku(ffprobe, yol) if ffprobe else veri
    return ortalama_kare_hizi(kareler) if ortalama else tipik_kare_hizi(kareler)


def tipik_satir(tipik):
    """Smoke'un TIPIK_KARE_HIZI satırıyla aynı biçim."""
    return "TIPIK_KARE_HIZI=" + ("%d/%d" % tipik if tipik else "-")


def izgara_zamanlari(sonuc):
    """Izgarada çıktının kare zamanları (sn, çıktının zaman çizgisinde); kaynağın zamanları korunuyorsa None."""
    if sonuc["korunur"]:
        return None
    return [Fraction(y) / Fraction(*sonuc["fr"]) for y in sonuc["yuvalar"]]


def izgara_beklenen(sonuc, kaynak_zamanlari):
    """Izgarada kaynağın çözülen karelerinin çıktıdaki zamanları (sn, kesir): round((t + kayma) · r) / r (FFmpeg'in vfr
    kipi; yarımlar sıfırdan uzağa). Paketlerden değil karelerden: kimi kaynakta paket sayısı kare sayısından fazla
    (ör. AVI'den gelen H.263I: 10 paket, 5 kare); kareler paketlerin alt kümesi olduğu için yine ızgaradadır."""
    fr = Fraction(*sonuc["fr"])
    beklenen = []
    for t in kaynak_zamanlari:
        x = (t + sonuc["kayma"]) * fr
        beklenen.append(Fraction(yuvarla(x.numerator, x.denominator)) / fr)
    return beklenen


def kaynak_zamani_korunur(ffprobe, yol):
    return karar(oku(ffprobe, yol))["korunur"]


def _sn(metin):
    return Fraction(Decimal(metin)) if metin not in (None, "N/A") else Fraction(0)


def dosya_baslangici(veri):
    """Dosyanın start_time'ı (sn, kesir). FFmpeg -copyts olmadan her zamandan bunu çıkarır (ts_offset)."""
    return _sn(veri.get("format", {}).get("start_time"))


def video_baslangici(veri):
    """Programın MediaInfo.VideoBaslangici'si: max(0, görüntü izinin start_time - dosyanın start_time), sn (kesir)."""
    izler = veri.get("streams") or [{}]
    return max(Fraction(0), _sn(izler[0].get("start_time")) - dosya_baslangici(veri))


HEVC = {"X265", "HevcNvenc"}
MUTLAK_PAY = Fraction(1, 48000)
BASLANGIC_PAYI = Fraction(1, 1000)


def zaman_denetimi(ffprobe, kaynak, kodlayici, kaynak_zamanlari, cikti_zamanlari, smoke_satiri=None):
    """Kaynak kare hızındaki çıktının kare zamanlarını programın kuralıyla (KareIzgarasi, 0.23.9) denetler; uymazsa
    AssertionError. Zamanlar sunum sırasında, sn (kesir; ffprobe'un best_effort_timestamp · taban'ı).

    - Görüntü kopyası ya da kaynağın zamanları korunuyor: kare sayısı aynı, her kare kaynağınkiyle en çok 1/48000 sn
      farklı (0.23.5'ten beri); kaynağın zamanlarından dosyanın başlangıcı çıkarılır (FFmpeg'in ts_offset'i: ör. AAC'nin
      ön dolgusuyla -21 ms'den başlayan MKV'de çıktının görüntüsü 21 ms'de başlar).
    - Izgara: kare sayısı aynı; zamanlar ilk kareye göre tam yuva / kare hızı (izgara_beklenen); ilk kare x264 / NVENC'te
      kendi yuvasında, HEVC'de (iki aşama: NUT → hevc.exe → son birleştirmede -itsoffset VideoBaslangici) kaynağın
      görüntü başlangıcında, en çok 1 ms (MOV'un düzenleme listesi başlangıcı milisaniyeye yuvarlar).

    smoke_satiri verilirse programın KAYNAK_ZAMANI satırı bu eşin satırıyla aynı olmalı."""
    veri = oku(ffprobe, kaynak)
    sonuc = program_karari(veri)
    if smoke_satiri is not None:
        assert smoke_satiri == satir(sonuc), f"KAYNAK_ZAMANI farklı: program {smoke_satiri!r}, eş {satir(sonuc)!r}"
    t, u = list(kaynak_zamanlari), list(cikti_zamanlari)
    if kodlayici == "Kopyala" or sonuc["korunur"]:
        assert len(t) == len(u), f"Kare sayısı: kaynak {len(t)}, çıktı {len(u)}"
        bas = dosya_baslangici(veri)
        fark = max((abs(a - bas - b) for a, b in zip(t, u)), default=Fraction(0))
        assert fark <= MUTLAK_PAY, f"Kaynağın kare zamanları korunmadı: en büyük fark {float(fark):.6f} sn"
        return {"kip": "kopya" if kodlayici == "Kopyala" else "korunur", "neden": sonuc["neden"], "kare": len(u)}
    z = izgara_beklenen(sonuc, t)
    assert len(z) == len(u), f"Kare sayısı: kaynak {len(t)}, çıktı {len(u)}"
    assert all(b > a for a, b in zip(z, z[1:])), "Kaynağın kareleri ızgarada aynı yuvaya düşüyor"
    fark = max(abs((b - u[0]) - (a - z[0])) for a, b in zip(z, u))
    assert fark == 0, f"Izgara zamanları: ilk kareye göre en büyük fark {float(fark):.9f} sn"
    beklenen = video_baslangici(veri) if kodlayici in HEVC else z[0]
    assert abs(u[0] - beklenen) <= BASLANGIC_PAYI, f"İlk kare {float(u[0]):.6f} sn, beklenen {float(beklenen):.6f} sn"
    return {"kip": "izgara", "kare_hizi": "%d/%d" % sonuc["fr"], "kare": len(u), "ilk": float(u[0])}


def smoke_satiri(gunluk):
    """Smoke günlüğündeki KAYNAK_ZAMANI satırı (yoksa None)."""
    return next((s.strip() for s in gunluk.splitlines() if s.startswith("KAYNAK_ZAMANI=")), None)


def satir(sonuc):
    """Smoke'un KAYNAK_ZAMANI satırıyla aynı biçim (CI karşılaştırır)."""
    if sonuc["korunur"]:
        return "KAYNAK_ZAMANI=korunur NEDEN=" + sonuc["neden"]
    return f"KAYNAK_ZAMANI=izgara KARE_HIZI={sonuc['fr'][0]}/{sonuc['fr'][1]} KARE={len(sonuc['yuvalar'])}"


if __name__ == "__main__":
    tipik = len(sys.argv) > 1 and sys.argv[1] == "--tipik"
    ortalama = len(sys.argv) > 1 and sys.argv[1] == "--ortalama"
    arg = sys.argv[2:] if tipik or ortalama else sys.argv[1:]
    if len(arg) < 2:
        sys.exit(__doc__)
    for yol in arg[1:]:
        veri = oku(arg[0], yol)
        if tipik or ortalama:
            sonuc = tipik_satir(program_tipik(veri, arg[0], yol, ortalama))
            print(yol + ": " + (sonuc.replace("TIPIK_", "ORTALAMA_") if ortalama else sonuc))
        else:
            print(yol + ": " + satir(program_karari(veri)))
