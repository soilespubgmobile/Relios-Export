#!/usr/bin/env python3
"""Relios Export'un HDR (PQ / HLG) -> SDR ciktisinin denetimi (programin parcasi degil; GitHub'da Windows'ta, numpy ile).

Kullanim: python -I hdr_kontrol.py <kaynak> <cikti> <smoke gunlugu> --aktarim pq|hlg|sdr --primer bt2020|bt709|smpte432
          --tur a|b|s|k [--renk hassas|kodlu|yok] [--kirp] [--kare-hizi-ayni 0|1]
          python -I hdr_kontrol.py --karsi-meta <cikti>   (karsi deneme: HDR bilgisi OLMALI; denetimin isledigini gosterir)
Denetimler:
  * programin okudugu (HDR_KAYNAK), olcum (HDR_TEPE / HDR_TON / HDR_OLCULDU), ipucu notu, gercek kodlama komutu
  * ciktinin etiketleri BT.709 / sinirli aralik; HDR bilgisi (mastering display, MaxCLL, ortam) ne kapta (mdcv / clli /
    amve kutulari, akisin yan bilgisi) ne goruntude (SEI -> karelerin yan bilgisi)
  * kare sayisi, gorunen boyut
  * en parlak yer: kaynagin butun kareleri bagimsiz olculur (hdr_renk.tepe, 8x8), programinkiyle karsilastirilir
  * renk: ciktinin kareleri, kaynagin ayni karelerinin bagimsiz donusumuyle (hdr_renk.sdr, programin tepesiyle)
    CIEDE2000; "a" turunde ayrica SDR asliyla (hdr_kaynaklari.sahne)
"""
import json
import os
import re
import struct
import subprocess
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import hdr_renk as R  # noqa: E402
import hdr_kaynaklari as K  # noqa: E402

rows = []


def chk(ad, beklenen, cikti, ok):
    rows.append(("OK" if ok else "FARK", ad, str(beklenen), str(cikti)))


def run(args, metin=True):
    return subprocess.run(args, capture_output=True, text=metin, stdin=subprocess.DEVNULL,
                          **({"encoding": "utf-8", "errors": "replace"} if metin else {}))


def probe(yol, *ek):
    r = run(["ffprobe", "-v", "error", "-of", "json", *ek, yol])
    return json.loads(r.stdout or "{}")


def video_akisi(yol):
    j = probe(yol, "-show_streams", "-show_format")
    for s in j.get("streams", []):
        if s.get("codec_type") == "video" and not (s.get("disposition") or {}).get("attached_pic"):
            return s, j
    return None, j


HDR_YAN = ("Mastering display metadata", "Content light level metadata", "Ambient viewing environment")


def yan_bilgiler(s):
    return [d.get("side_data_type", "") for d in (s.get("side_data_list") or [])]


# H.264 / HEVC SEI mesajlarinin HDR turleri (ITU-T H.264 D.1, H.265 D.2; numaralar ayni): bitstream'in kendisinden okunur
# (cozucunun bunu kareye mi akisa mi koydugundan bagimsiz; FFmpeg 9.0'da kare yan bilgisinde gorunmuyor).
HDR_SEI = {137: "mastering display (137)", 144: "content light level (144)", 147: "alternative transfer (147)",
           148: "ambient viewing (148)"}


def sei_turleri(yol, kodek="h264"):
    """H.264 ya da HEVC (0.24.0: TikTok varsayilani x265) akisindaki SEI mesajlarinin turleri (butun kareler). HEVC'de NAL
    basligi 2 bayt, SEI NAL turleri 39 (onek) ve 40 (sonek)."""
    hevc = kodek == "hevc"
    r = run(["ffmpeg", "-v", "error", "-nostdin", "-i", yol, "-map", "0:v:0", "-c:v", "copy", "-bsf:v",
             "hevc_mp4toannexb" if hevc else "h264_mp4toannexb", "-f", "hevc" if hevc else "h264", "-"], metin=False)
    veri = r.stdout if r.returncode == 0 else b""
    turler = set()
    bas = [m.end() for m in re.finditer(b"\x00\x00\x01", veri)]
    for k, b in enumerate(bas):
        e = bas[k + 1] - 3 if k + 1 < len(bas) else len(veri)
        if b >= len(veri):
            continue
        if hevc:
            if (veri[b] >> 1) & 0x3F not in (39, 40):
                continue
            ilk = b + 2
        else:
            if veri[b] & 0x1F != 6:
                continue
            ilk = b + 1
        rbsp = re.sub(b"\x00\x00\x03", b"\x00\x00", veri[ilk:e])
        p = 0
        while p < len(rbsp) and rbsp[p] != 0x80:
            tur = 0
            while p < len(rbsp) and rbsp[p] == 0xFF:
                tur += 255
                p += 1
            if p >= len(rbsp):
                break
            tur += rbsp[p]
            p += 1
            boy = 0
            while p < len(rbsp) and rbsp[p] == 0xFF:
                boy += 255
                p += 1
            if p >= len(rbsp):
                break
            boy += rbsp[p]
            p += 1
            turler.add(tur)
            p += boy
    return turler


def kare_yan_bilgileri(yol, adet=3):
    j = probe(yol, "-select_streams", "v:0", "-read_intervals", f"%+#{adet}", "-show_entries", "frame=side_data_list")
    tur = []
    for f in j.get("frames", []):
        tur += [d.get("side_data_type", "") for d in (f.get("side_data_list") or [])]
    return tur


def kutular(veri, bas, son):
    i = bas
    while i + 8 <= son:
        boy, tur = struct.unpack(">I4s", veri[i:i + 8])
        ust = 8
        if boy == 1:
            boy = struct.unpack(">Q", veri[i + 8:i + 16])[0]
            ust = 16
        elif boy == 0:
            boy = son - i
        if boy < ust or i + boy > son:
            return
        yield tur.decode("latin-1"), i + ust, i + boy
        i += boy


def ornek_girdisi_kutulari(yol):
    """MP4 / MOV: goruntu izinin ornek girdisindeki (avc1 / avc3 / hvc1 / hev1) kutular ve colr degerleri."""
    with open(yol, "rb") as f:
        veri = f.read()
    sonuc = []
    colr = None

    def in_(bas, son, yol_):
        nonlocal colr
        for tur, b, s in kutular(veri, bas, son):
            if tur in ("moov", "trak", "mdia", "minf", "stbl"):
                in_(b, s, yol_ + [tur])
            elif tur == "stsd":
                for et, eb, es in kutular(veri, b + 8, s):
                    if et in ("avc1", "avc3", "hvc1", "hev1"):
                        for ct, cb, cs in kutular(veri, eb + 78, es):
                            sonuc.append(ct)
                            if ct == "colr":
                                colr = veri[cb:cs]
    in_(0, len(veri), [])
    return sonuc, colr


def paket_sayisi(yol):
    r = run(["ffprobe", "-v", "error", "-select_streams", "v:0", "-count_packets", "-show_entries", "stream=nb_read_packets",
             "-of", "csv=p=0", yol])
    try:
        return int(r.stdout.strip().split(",")[0])
    except ValueError:
        return 0


def gunluk_oku(yol):
    with open(yol, encoding="utf-8", errors="replace") as f:
        return f.read().splitlines()


def alan(satir, ad):
    m = re.search(rf"(?:^|\s){ad}=(\S+)", satir)
    return m.group(1) if m else None


def kare_oku(yol, n, vf_renk, w, h):
    vf = rf"select=eq(n\,{n}),{vf_renk},format=gbrpf32le"
    r = run(["ffmpeg", "-v", "error", "-nostdin", "-i", yol, "-vf", vf, "-frames:v", "1", "-f", "rawvideo", "-"], metin=False)
    if r.returncode or len(r.stdout) != w * h * 12:
        return None
    a = np.frombuffer(r.stdout, np.float32).reshape(3, h, w)
    return np.stack([a[2], a[0], a[1]], -1).astype(np.float64)


def kaynak_rengi(vs):
    """Programdaki gibi (Hdr.Matris / Aralik): matris etiketi BT.709 / BT.601 degilse BT.2020; aralik pc degilse tv."""
    cs = vs.get("color_space") or ""
    matris = {"bt709": "bt709", "smpte170m": "bt601", "bt470bg": "bt601"}.get(cs, "bt2020")
    aralik = "pc" if vs.get("color_range") == "pc" else "tv"
    return f"scale=in_color_matrix={matris}:in_range={aralik}:flags=lanczos+accurate_rnd+full_chroma_int"


def tum_kareler(yol, vf_renk, w, h, kirp):
    """Kaynagin butun kareleri (sirayla), R'G'B' kayan noktali."""
    vf = (kirp + "," if kirp else "") + vf_renk + ",format=gbrpf32le"
    p = subprocess.Popen(["ffmpeg", "-v", "error", "-nostdin", "-i", yol, "-map", "0:v:0", "-vf", vf, "-f", "rawvideo", "-"],
                         stdout=subprocess.PIPE, stdin=subprocess.DEVNULL)
    boy = w * h * 12
    while True:
        b = p.stdout.read(boy)
        if len(b) < boy:
            break
        a = np.frombuffer(b, np.float32).reshape(3, h, w)
        yield np.stack([a[2], a[0], a[1]], -1).astype(np.float64)
    p.wait()


def kirp_916(gw, gh):
    """Programdaki PlanCrop (9:16, ortadan) karsiligi: kaynak daha genisse yanlardan."""
    hedef = 9 / 16
    if abs(gw / gh - hedef) < 0.002:
        return None
    if gw / gh > hedef:
        cw = int(np.floor(gh * hedef + 0.5))
        cw += cw % 2
        cw = min(cw, gw - gw % 2)
        return cw, gh, (gw - cw) // 2, 0
    ch = int(np.floor(gw / hedef + 0.5))
    ch += ch % 2
    ch = min(ch, gh - gh % 2)
    return gw, ch, 0, (gh - ch) // 2


def de_ozet(d):
    return float(d.mean()), float(np.percentile(d, 95)), float(np.percentile(d, 99)), float(d.max())


ESIK = {"hassas": (0.5, 1.5, 3.0), "kodlu": (2.0, 5.0, 9.0)}   # ortalama, %95, %99
# SDR asliyla: kaynagin kendi kodlama kaybi da (x265 CRF 6, 4:2:0) icinde (yerelde FFmpeg 6.1: 0,42 / 0,88).
ASLI = {"hassas": (0.8, 2.0), "kodlu": (2.5, 6.0)}


def karsi_meta(cikti, zorla=None):
    """Karsi deneme: HDR bilgisi temizlenmeden kodlanan dosyada denetim onu bulmali. cikti: kaynaktan dogrudan kodlama
    (kap ve akis); zorla: x264'e HDR SEI'si acikca verilerek kodlama (gorüntüdeki SEI'yi bulan denetimin kendisi)."""
    s, _ = video_akisi(cikti)
    akis = [t for t in yan_bilgiler(s or {}) if t in HDR_YAN]
    ek = os.path.splitext(cikti)[1].lower()
    kut = ornek_girdisi_kutulari(cikti)[0] if ek in (".mp4", ".mov") else []
    kutu = [t for t in kut if t in ("mdcv", "clli", "amve")]
    chk("Karşı deneme: HDR bilgisi kapta (mdcv / clli)", "var", ",".join(kutu) or "yok", bool(kutu))
    chk("Karşı deneme: HDR bilgisi akışın yan bilgisinde", "var", ",".join(akis) or "yok", bool(akis))
    sei = sorted(HDR_SEI[t] for t in sei_turleri(cikti) if t in HDR_SEI)
    print(f"Bilgi: temizlenmeden kodlamada görüntüdeki HDR SEI: {', '.join(sei) or 'yok'}")
    if zorla:
        zsei = sorted(HDR_SEI[t] for t in sei_turleri(zorla) if t in HDR_SEI)
        chk("Karşı deneme: x264'e verilen HDR SEI'si görüntüde bulunuyor", "137, 144",
            ", ".join(zsei) or "yok", {137, 144} <= sei_turleri(zorla))


def main():
    a = sys.argv[1:]
    if a and a[0] == "--karsi-meta":
        karsi_meta(a[1], a[2] if len(a) > 2 else None)
        return bitir()
    kaynak, cikti, gunluk = a[:3]
    sec = dict(zip(a[3::2], a[4::2]))
    aktarim, primer, tur = sec["--aktarim"], sec.get("--primer", "bt2020"), sec.get("--tur", "a")
    renk = sec.get("--renk", "hassas")
    kirp = sec.get("--kirp", "0") == "1"
    ayni_hiz = sec.get("--kare-hizi-ayni", "1") == "1"
    # 0.24.0: TikTok varsayilani x265 (HEVC). Varsayilan h264.
    kodek = sec.get("--kodek", "h264")
    hdr = aktarim != "sdr"
    log = gunluk_oku(gunluk)

    # 1) Programin okudugu ve olctugu
    ks = next((l for l in log if l.startswith("HDR_KAYNAK=")), "")
    beklenen = {"pq": "PQ", "hlg": "HLG", "sdr": "SDR"}[aktarim]
    chk("Programın okuduğu aktarım", beklenen, alan(ks, "HDR_KAYNAK") or "-", alan(ks, "HDR_KAYNAK") == beklenen)
    iz = next((l for l in log if "HDR_AKTARIM=" in l), "")
    komutlar = [l.split("KODLAMA_KOMUTU=", 1)[1] for l in log if "KODLAMA_KOMUTU=" in l]
    chk("Kodlama komutu günlükte", "en az 1", len(komutlar), len(komutlar) > 0)
    komut = " ".join(komutlar)
    tepe_prog = None
    if hdr:
        tepe_prog = float(alan(iz, "HDR_TEPE") or "nan")
        ton = alan(iz, "HDR_TON")
        chk("Ölçüm yapıldı", "True", alan(iz, "HDR_OLCULDU") or "-", alan(iz, "HDR_OLCULDU") == "True")
        notlar = [l for l in log if l.startswith("NOT=HDR (")]
        chk("İpucu notu", "HDR (…) kaynak SDR'ye (BT.709) çevrildi", notlar[0][4:] if notlar else "yok",
            bool(notlar) and "SDR'ye (BT.709) çevrildi" in notlar[0])
        chk("Komutta HDR bilgisi siliniyor", "sidedata (4 tür)", komut.count("sidedata=mode=delete"),
            all(f"sidedata=mode=delete:type={t}" in komut for t in
                ("MASTERING_DISPLAY_METADATA", "CONTENT_LIGHT_LEVEL", "AMBIENT_VIEWING_ENVIRONMENT", "ICC_PROFILE")))
        chk("Komutta ton eşleme (yalnızca HDR_TON=True)", ton, "tonemap" in komut, ("tonemap" in komut) == (ton == "True"))
    else:
        chk("SDR: ölçüm yok", "yok", "var" if iz else "yok", not iz)
        chk("SDR: komutta HDR dönüşümü yok", "yok", "var" if ("lut1d" in komut or "sidedata" in komut) else "yok",
            "lut1d" not in komut and "sidedata" not in komut)

    # 2) Ciktinin etiketleri ve HDR bilgisi
    vs, _ = video_akisi(cikti)
    ks_, _ = video_akisi(kaynak)
    if not vs or not ks_:
        chk("Çıktı / kaynak okunuyor", "var", "yok", False)
        return bitir()
    etiket = "/".join(str(vs.get(k)) for k in ("color_primaries", "color_transfer", "color_space", "color_range"))
    chk("Çıktı etiketleri", "bt709/bt709/bt709/tv", etiket, etiket == "bt709/bt709/bt709/tv")
    chk("Çıktının kodlayıcısı", kodek, vs.get("codec_name"), vs.get("codec_name") == kodek)
    akis = [t for t in yan_bilgiler(vs) if t in HDR_YAN]
    chk("Akışta HDR bilgisi yok", "yok", ",".join(akis) or "yok", not akis)
    kare = sorted(set(t for t in kare_yan_bilgileri(cikti) if t in HDR_YAN)
                  | set(HDR_SEI[t] for t in sei_turleri(cikti, kodek) if t in HDR_SEI))
    chk("Görüntüde (SEI) HDR bilgisi yok", "yok", ",".join(kare) or "yok", not kare)
    if os.path.splitext(cikti)[1].lower() in (".mp4", ".mov"):
        kut, colr = ornek_girdisi_kutulari(cikti)
        kotu = [t for t in kut if t in ("mdcv", "clli", "amve")]
        chk("Kapta HDR kutusu yok (mdcv / clli / amve)", "yok", ",".join(kotu) or "yok", not kotu)
        deger = "-"
        if colr and len(colr) >= 10:
            deger = colr[:4].decode("latin-1") + " " + "/".join(str(x) for x in struct.unpack(">HHH", colr[4:10]))
            if colr[:4] == b"nclx" and len(colr) >= 11:
                deger += f" tam={colr[10] >> 7}"
        chk("colr kutusu BT.709", "1/1/1 (sınırlı)", deger, deger.split(" ")[-2 if "tam=" in deger else -1:] in (["1/1/1", "tam=0"], ["1/1/1"]))

    # 3) Kare sayisi, gorunen boyut
    gw, gh = int(vs["width"]), int(vs["height"])
    kw, kh = int(ks_["width"]), int(ks_["height"])
    don = 0
    for d in ks_.get("side_data_list") or []:
        if "rotation" in d:
            don = int(round(float(d["rotation"]))) % 360
    if don in (90, 270):
        kw, kh = kh, kw
    plan = kirp_916(kw, kh) if kirp else None
    if not kirp:
        chk("Görünen boyut kaynakla aynı", f"{kw}x{kh}", f"{gw}x{gh}", (gw, gh) == (kw - kw % 2, kh - kh % 2))
    ns, no = paket_sayisi(kaynak), paket_sayisi(cikti)
    if ayni_hiz:
        chk("Kare sayısı kaynakla aynı", ns, no, ns > 0 and ns == no)

    # 4) En parlak yer (bagimsiz olcum, kaynagin butun kareleri)
    vf_renk = kaynak_rengi(ks_)
    pr = R.primer_coz(primer)
    if hdr:
        kirp_suz = f"crop={plan[0]}:{plan[1]}:{plan[2]}:{plan[3]}" if plan else ""
        cw, chh = (plan[0], plan[1]) if plan else (kw, kh)
        tepeler = [R.tepe(f, aktarim, pr) for f in tum_kareler(kaynak, vf_renk, cw, chh, kirp_suz)]
        tepe_py = max(tepeler) if tepeler else float("nan")
        chk("En parlak yer: program ≈ bağımsız ölçüm (±%2)", f"{tepe_py:.4f}", f"{tepe_prog:.4f}",
            tepeler and abs(tepe_prog / tepe_py - 1) <= 0.02)
        if tur == "a" or (tur == "k" and kirp):
            chk(f"Ton eşleme gerekmez (tepe ≤ {R.ESIK})", f"≤ {R.ESIK}", f"{tepe_prog:.4f}", tepe_prog <= R.ESIK)
        else:
            # Kucuk / ince parlak yerlerde (kayan nokta, kenar seridi) kaynagin kendi sikistirmasi (x265, 4:2:0) parlak
            # yerin 8x8 ortalamasini ~%8'e kadar yukseltiyor (GitHub'daki kaynaklarda bagimsiz olcum 1072 nit); programin
            # olcumu bagimsiz olcumle ayrica ±%2 denetlenir.
            pay = 0.05 if tur == "b" else 0.10
            chk(f"Parlak yer 1000 nit (tepe ≈ 4,93, ±%{pay * 100:.0f})", f"{K.TEPE:.3f}", f"{tepe_prog:.4f}",
                abs(tepe_prog / K.TEPE - 1) <= pay)

    # 5) Renk: ciktinin kareleri bagimsiz donusumle (ayni kareler)
    if renk != "yok" and not kirp and ayni_hiz:
        adet = max(ns, 1)
        ort = []
        for n in sorted({0, adet // 2, adet - 1}):
            src = kare_oku(kaynak, n, vf_renk, kw, kh)
            out = kare_oku(cikti, n, "scale=in_color_matrix=bt709:in_range=tv:flags=accurate_rnd+full_chroma_int+bitexact", gw, gh)
            if src is None or out is None:
                chk(f"Kare {n} okunuyor", "var", "yok", False)
                continue
            src, out = src[:gh, :gw], out[:gh, :gw]
            if hdr:
                bek = R.sdr(src, aktarim, tepe_prog, pr)
            elif primer in ("bt2020", "smpte432"):
                kod = np.clip(src, 0, 1)
                linear = np.where(kod < .081, kod / 4.5, ((kod + .099) / 1.099) ** (1/.45))
                hedef = np.clip(linear @ R.matris(primer).T, 0, 1)
                bek = np.where(hedef < .018, hedef * 4.5, 1.099 * hedef ** .45 - .099)
            else:
                bek = src
            d = R.de2000(R.lab(np.clip(bek, 0, 1)), R.lab(np.clip(out, 0, 1)))
            ort.append(de_ozet(d))
            if tur == "a" and hdr and don == 0:
                asli = K.sahne(kw, kh, n, adet)
                da = R.de2000(R.lab(asli), R.lab(np.clip(out, 0, 1)))
                o = de_ozet(da)
                e = ASLI[renk]
                chk(f"Kare {n}: SDR aslıyla (ort / %95)", f"≤ {e[0]} / {e[1]}", f"{o[0]:.3f} / {o[1]:.3f}", o[0] <= e[0] and o[1] <= e[1])
        if ort:
            o = np.array(ort)
            e = ESIK[renk]
            chk(f"Renk ({renk}): bağımsız dönüşümle CIEDE2000 ort / %95 / %99",
                f"≤ {e[0]} / {e[1]} / {e[2]}", f"{o[:, 0].max():.3f} / {o[:, 1].max():.3f} / {o[:, 2].max():.3f} (en çok {o[:, 3].max():.2f})",
                o[:, 0].max() <= e[0] and o[:, 1].max() <= e[1] and o[:, 2].max() <= e[2])
    return bitir()


def bitir():
    w = max([len(r[1]) for r in rows] + [10])
    for st, ad, bek, cik in rows:
        print(f"{st:5} {ad:<{w}}  beklenen: {bek:<22} çıktı: {cik}")
    fark = [r for r in rows if r[0] == "FARK"]
    print(f"\nHDR kontrol: {len(rows)} kontrol, {len(fark)} fark.")
    return 1 if fark else 0


if __name__ == "__main__":
    sys.exit(main())
