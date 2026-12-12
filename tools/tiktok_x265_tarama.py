#!/usr/bin/env python3
"""x265 TikTok taraması (12 Aralık; tiktok-calisma koşusu 48959126191) çözümleyicisi: Fable'ın kabul kuralı
(FABLE_X265_FABRIKA_AYARI.md §4) ile her aday, şimdiki 0.24.0 TikTok fabrika ayarına (x265 slow, CRF 24, 6000 / 12000,
ileri bakış 60, limit-sao) göre değerlendirilir. Programın parçası değil.

Kullanım: python3 -I tiktok_x265_tarama.py ozet.txt   (ya da ölç işlerinin günlükleri: SONUC| satırları)

Referans: ilk grubun ilk varyantı (…,x265:limit-sao=1) CRF 24. A/A: aynı ayar + ":open-gop=0" (program zaten kapalı GOP
yazar: aynı kodlama, koşudan koşuya fark = gürültü tabanı).

Kabul (hepsi, 9 klip):
  1. boyut (toplam görüntü baytı) ≤ ×1,005
  2. en kötü 1 sn penceresinde VMAF NEG: ortalama fark ≥ +0,5 ve hiçbir klipte ≤ −0,5
  3. ortalama VMAF NEG farkı ≥ −0,1
  4. S1 (TikTok benzetimi) VMAF NEG: ortalama fark ≥ −0,1 ve hiçbir klipte < −0,4
  5. CAMBI en çok +0,1 kötü (ortalama)
  6. hız (toplam kodlama süresi oranı) ≥ ×0,85
  7. profil ve seviye aynı
  8. VBV benzetiminde taşma yok
A/A farkının 2 katı içindeki farklar "fark yok" sayılır (o ölçünün o klipteki / ortalamadaki A/A farkı).
"""
import collections
import json
import sys

AA_EK = ":open-gop=0"


def kisa(v: str) -> str:
    if "@" not in v:
        return v
    parca = v.split("@", 1)[1].split(",")
    ad = []
    for x in parca:
        if x.startswith(("Video.X265.MaksBitHizi=", "Video.X265.Tampon=")):
            continue
        if x == "Video.X265.IleriBakis=60":
            continue
        x = x.replace("Video.X265.", "").replace("x265:limit-sao=1", "").lstrip(":")
        if x:
            ad.append(x)
    return ("A/A" if v.endswith(AA_EK) else "+".join(ad)) or "şimdiki"


veri = collections.defaultdict(dict)  # (varyant, crf) -> klip -> kayıt
for yol in sys.argv[1:]:
    for satir in open(yol, encoding="utf-8", errors="replace"):
        i = satir.find("SONUC|")
        if i < 0:
            continue
        try:
            d = json.loads(satir[i + 6:].strip())
        except json.JSONDecodeError:
            continue
        veri[(d["varyant"], float(d["crf"]))][d["klip"]] = d

ref_anahtar = next(((v, c) for (v, c) in veri if c == 24.0 and kisa(v) == "şimdiki"), None)
aa_anahtar = next(((v, c) for (v, c) in veri if c == 24.0 and kisa(v) == "A/A"), None)
if not ref_anahtar:
    sys.exit("referans (şimdiki ayar, CRF 24) yok")
ref = veri[ref_anahtar]
aa = veri.get(aa_anahtar, {})
klipler = sorted(ref)
print(f"{sum(len(x) for x in veri.values())} SONUC satırı; {len(klipler)} klip; referans {kisa(ref_anahtar[0])} CRF 24; "
      f"A/A {'var' if aa else 'YOK'}")


def deger(d: dict, yol: str):
    x = d
    for p in yol.split("."):
        if not isinstance(x, dict) or p not in x:
            return None
        x = x[p]
    return float(x)


OLCULER = {"NEG": "dogrudan.vmaf_neg", "NEG_pen": "dogrudan.vmaf_neg_pencere", "S1": "S1.vmaf_neg",
           "CAMBI": "dogrudan.cambi", "NEG_alt5": "dogrudan.vmaf_neg_alt5", "S1_pen": "S1.vmaf_neg_pencere"}


def farklar(r: dict, olcu: str) -> dict:
    out = {}
    for k in klipler:
        if k in r:
            a, b = deger(r[k], OLCULER[olcu]), deger(ref[k], OLCULER[olcu])
            if a is not None and b is not None:
                out[k] = a - b
    return out


# A/A gürültü tabanı: her ölçü için klip başına |A/A farkı| ve ortalamanın |A/A farkı|
gurultu = {}
for o in OLCULER:
    f = farklar(aa, o) if aa else {}
    gurultu[o] = (f, abs(sum(f.values()) / len(f)) if f else 0.0)


def fark_var(o: str, deger_: float, klip: str | None = None) -> bool:
    kl, ort = gurultu[o]
    esik = 2 * (abs(kl.get(klip, 0.0)) if klip else ort)
    return abs(deger_) > esik


def ozet(anahtar):
    r = veri[anahtar]
    ortak = [k for k in klipler if k in r]
    eksik = len(klipler) - len(ortak)
    boyut = sum(r[k]["bayt"] for k in ortak) / sum(ref[k]["bayt"] for k in ortak)
    hiz = sum(ref[k]["kod_sure"] for k in ortak) / sum(r[k]["kod_sure"] for k in ortak)
    f = {o: farklar(r, o) for o in OLCULER}
    ort = {o: (sum(v.values()) / len(v) if v else float("nan")) for o, v in f.items()}
    en_kotu = {o: (min(v.items(), key=lambda t: t[1]) if v else ("-", float("nan"))) for o, v in f.items()}
    profil = all(r[k].get("profil") == ref[k].get("profil") for k in ortak)
    tasma = sum((r[k].get("vbv") or {}).get("tasma", 0) for k in ortak)
    neden = []
    if eksik:
        neden.append(f"{eksik} klip eksik")
    if boyut > 1.005:
        neden.append(f"boyut ×{boyut:.3f}")
    pen_kotu = [k for k, v in f["NEG_pen"].items() if v <= -0.5 and fark_var("NEG_pen", v, k)]
    if ort["NEG_pen"] < 0.5:
        neden.append(f"pencere ort. {ort['NEG_pen']:+.2f} < +0,5")
    elif not fark_var("NEG_pen", ort["NEG_pen"]):
        neden.append(f"pencere kazancı {ort['NEG_pen']:+.2f} A/A gürültüsü içinde")
    if pen_kotu:
        neden.append("pencere ≤ −0,5: " + ", ".join(pen_kotu))
    if ort["NEG"] < -0.1 and fark_var("NEG", ort["NEG"]):
        neden.append(f"NEG ort. {ort['NEG']:+.2f}")
    s1_kotu = [k for k, v in f["S1"].items() if v < -0.4 and fark_var("S1", v, k)]
    if ort["S1"] < -0.1 and fark_var("S1", ort["S1"]):
        neden.append(f"S1 ort. {ort['S1']:+.2f}")
    if s1_kotu:
        neden.append("S1 < −0,4: " + ", ".join(s1_kotu))
    if ort["CAMBI"] > 0.1 and fark_var("CAMBI", ort["CAMBI"]):
        neden.append(f"CAMBI +{ort['CAMBI']:.2f}")
    if hiz < 0.85:
        neden.append(f"hız ×{hiz:.2f}")
    if not profil:
        neden.append("profil / seviye farklı")
    if tasma:
        neden.append(f"VBV taşması {tasma}")
    return dict(boyut=boyut, hiz=hiz, ort=ort, en_kotu=en_kotu, tasma=tasma, profil=profil, neden=neden)


print("\nA/A gürültü tabanı (ortalama |fark| / klip başına en büyük |fark|):")
for o in OLCULER:
    kl, o_ort = gurultu[o]
    print(f"  {o:8s} {o_ort:.3f} / {max((abs(x) for x in kl.values()), default=0):.3f}")

print("\n| Aday | CRF | boyut | hız | NEG ort. / en kötü | 1 sn pencere ort. / en kötü | S1 ort. / en kötü | CAMBI ort. | "
      "VBV taşma | Sonuç |")
print("|---|---|---|---|---|---|---|---|---|---|")
for anahtar in sorted(veri, key=lambda t: (t != ref_anahtar, t != aa_anahtar, kisa(t[0]), t[1])):
    s = ozet(anahtar)
    o, e = s["ort"], s["en_kotu"]
    sonuc = "referans" if anahtar == ref_anahtar else ("gürültü tabanı" if anahtar == aa_anahtar else
                                                      ("KABUL" if not s["neden"] else "red: " + "; ".join(s["neden"])))
    print(f"| {kisa(anahtar[0])} | {anahtar[1]:g} | ×{s['boyut']:.3f} | ×{s['hiz']:.2f} | "
          f"{o['NEG']:+.2f} / {e['NEG'][1]:+.2f} ({e['NEG'][0]}) | {o['NEG_pen']:+.2f} / {e['NEG_pen'][1]:+.2f} ({e['NEG_pen'][0]}) | "
          f"{o['S1']:+.2f} / {e['S1'][1]:+.2f} ({e['S1'][0]}) | {o['CAMBI']:+.3f} | {s['tasma']} | {sonuc} |")
