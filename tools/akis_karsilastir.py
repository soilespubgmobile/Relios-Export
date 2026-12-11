"""İki çıktının görüntü ve ses paketlerini karşılaştırır (ffmpeg-dogrula "0.17.1 ile aynı" adımı, 0.23.9).

Her izde başlık (kodlayıcı, profil, seviye, piksel biçimi, boyut, renk etiketleri, ses biçimi ve extradata'nın MD5'i:
H.264'te SPS / PPS orada) ve paketlerin verisi (MD5), boyutu, anahtar kare bayrağı ve PTS / DTS / süresi ortak zaman
biriminde (izin zaman tabanıyla çarpılmış kesirli saniye) birebir aynı olmalı. İlk PTS'ler ayrı ayrı sıfırlanmaz:
başlangıç kayması da fark sayılır. Kapsayıcının kendi alanları (kodlama tarihi, sürüm yazısı) karşılaştırılmaz.

Kullanım: python akis_karsilastir.py <ffprobe> <birinci çıktı> <ikinci çıktı>
Son satır: "SONUC=aynı (…)" ya da "SONUC=FARK"; FARK'ta çıkış kodu 1.
"""
from fractions import Fraction
import json
import subprocess
import sys


BASLIK = ("codec_name", "profile", "level", "pix_fmt", "width", "height", "sample_aspect_ratio", "color_range",
          "color_space", "color_transfer", "color_primaries", "field_order", "sample_rate", "channels",
          "channel_layout", "initial_padding", "extradata_hash")


def basliklar(ffprobe, yol):
    """{"video": {...}, "audio": {...}}: izin başlık alanları (Fable'ın 4.4-d önerisi: SPS farkı da görülsün)."""
    j = json.loads(subprocess.check_output([
        ffprobe, "-v", "error", "-show_data_hash", "MD5", "-show_entries", "stream=codec_type," + ",".join(BASLIK),
        "-of", "json", str(yol)]))
    return {s["codec_type"]: {k: s.get(k) for k in BASLIK} for s in j["streams"]}


def paketler(ffprobe, yol):
    """{"video": [...], "audio": [...]}: her paket (pts, dts, süre, boyut, anahtar kare, MD5)."""
    j = json.loads(subprocess.check_output([
        ffprobe, "-v", "error", "-show_data_hash", "MD5", "-show_entries",
        "stream=index,codec_type,time_base:packet=stream_index,pts,dts,duration,size,flags,data_hash",
        "-of", "json", str(yol)]))
    izler = {s["index"]: (s["codec_type"], Fraction(s["time_base"])) for s in j["streams"]}
    sonuc = {}
    for p in j.get("packets", []):
        tur, tb = izler[p["stream_index"]]

        def zaman(anahtar):
            deger = p.get(anahtar)
            return None if deger in (None, "N/A") else int(deger) * tb

        sonuc.setdefault(tur, []).append((zaman("pts"), zaman("dts"), zaman("duration"), int(p["size"]),
                                          p.get("flags", "")[:1] == "K", p.get("data_hash")))
    return sonuc


def yaz(paket):
    pts, dts, sure, boyut, anahtar, ozet = paket
    def sn(x):
        return "yok" if x is None else f"{float(x):.6f}"
    return f"pts {sn(pts)} dts {sn(dts)} süre {sn(sure)} {boyut} bayt{' K' if anahtar else ''} {ozet}"


def karsilastir(ffprobe, a, b):
    """("aynı (…)", None) ya da ("FARK", açıklama)."""
    ba, bb = basliklar(ffprobe, a), basliklar(ffprobe, b)
    if set(ba) != set(bb):
        return "FARK", f"izler farklı: {sorted(ba)} / {sorted(bb)}"
    for tur in sorted(ba):
        farkli = [k for k in BASLIK if ba[tur][k] != bb[tur][k]]
        if farkli:
            return "FARK", f"{tur} başlığı: " + ", ".join(f"{k} {ba[tur][k]} / {bb[tur][k]}" for k in farkli)
    pa, pb = paketler(ffprobe, a), paketler(ffprobe, b)
    if set(pa) != set(pb):
        return "FARK", f"izler farklı: {sorted(pa)} / {sorted(pb)}"
    notlar = []
    for tur in sorted(pa):
        x, y = pa[tur], pb[tur]
        for i, (p, q) in enumerate(zip(x, y)):
            if p != q:
                return "FARK", f"{tur} {i}. paket: {yaz(p)} / {yaz(q)}"
        if len(x) != len(y):
            return "FARK", f"{tur} paket sayısı {len(x)} / {len(y)}"
        ilk = next((p[0] for p in x if p[0] is not None), None)
        notlar.append(f"{'görüntü' if tur == 'video' else 'ses' if tur == 'audio' else tur} {len(x)} paket"
                      + ("" if ilk is None else f", ilk {float(ilk):.6f} sn"))
    return "aynı (başlıklar; " + "; ".join(notlar) + ")", None


def main():
    if len(sys.argv) != 4:
        sys.exit(__doc__)
    sonuc, neden = karsilastir(*sys.argv[1:])
    if neden:
        print("Neden: " + neden)
    print("SONUC=" + sonuc)
    return 0 if neden is None else 1


if __name__ == "__main__":
    raise SystemExit(main())
