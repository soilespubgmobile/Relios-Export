"""Değişken kare hızlı kaynakta x265'in kare hızı (0.24.0; programın HevcSecenekleri.KaynakKareHizi'si).

x265'in hız denetimi değişken kare hızını bilmez: her karenin süresini 1 / fps sayar. Kaynağın zamanları korunuyorsa
(passthrough) CRF için tipik hız, bit bütçesinde kare sayısı / görüntü süresi kullanılır.
Bu araç programın çıktısını denetler.

- x265 bilgi notundaki (SEI) "fps=" beklenenle aynı.
- kare sayısı ve her karenin zamanı kaynağınkiyle aynı (kare_izgarasi.zaman_denetimi; 1/48000 sn içinde);
- seviye, en yüksek 1 sn'deki bit ve ortalama bit hızı yalnızca bilgi.

Kullanım: python vfr_x265_kontrol.py <ffprobe> <kaynak> <çıktı> <beklenen fps: 30/1 | 60000/1001>
Çıkış kodu: 0 uygun, 1 fark.
"""
from fractions import Fraction
import json
import os
import re
import subprocess
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import kare_izgarasi as ki  # noqa: E402


def kare_zamanlari(ffprobe, yol):
    """Çözülen karelerin gösterim zamanları (sn, tam kesir: best_effort_timestamp · taban), sıralı."""
    cikti = subprocess.run([ffprobe, "-v", "error", "-select_streams", "v:0", "-show_entries",
                            "frame=best_effort_timestamp:stream=time_base", "-of", "json", yol],
                           capture_output=True, encoding="utf-8", errors="replace", timeout=900)
    if cikti.returncode:
        raise RuntimeError(cikti.stderr[-800:])
    veri = json.loads(cikti.stdout)
    taban = Fraction(veri["streams"][0]["time_base"])
    return sorted(int(k["best_effort_timestamp"]) * taban for k in veri["frames"]
                  if k.get("best_effort_timestamp") not in (None, "N/A"))


def paketler(ffprobe, yol):
    cikti = subprocess.run([ffprobe, "-v", "error", "-select_streams", "v:0", "-show_entries",
                            "packet=pts_time,size:stream=level,profile,codec_tag_string,duration", "-of", "json", yol],
                           capture_output=True, encoding="utf-8", errors="replace", timeout=900)
    if cikti.returncode:
        raise RuntimeError(cikti.stderr[-800:])
    veri = json.loads(cikti.stdout)
    return veri["streams"][0], sorted((float(p["pts_time"]), int(p["size"])) for p in veri["packets"]
                                      if p.get("pts_time") not in (None, "N/A"))


def main():
    if len(sys.argv) != 5:
        sys.exit(__doc__)
    ffprobe, kaynak, cikti, beklenen = sys.argv[1:]
    sorunlar = []
    with open(cikti, "rb") as f:
        bulunan = re.search(rb"fps=([0-9]+/[0-9]+)", f.read())
    fps = bulunan.group(1).decode() if bulunan else None
    if fps != beklenen:
        sorunlar.append(f"x265 kare hızı {fps}, beklenen {beklenen}")
    try:
        sonuc = ki.zaman_denetimi(ffprobe, kaynak, "X265", kare_zamanlari(ffprobe, kaynak), kare_zamanlari(ffprobe, cikti))
    except AssertionError as ex:
        sonuc = None
        sorunlar.append(str(ex))
    iz, pk = paketler(ffprobe, cikti)
    en1 = max(sum(s for t, s in pk if q <= t < q + 1.0) for q, _ in pk) * 8 / 1000 if pk else 0
    # Son kareyi de içeren görüntü süresi. İlk ve son PTS farkı bu kareyi dışarıda bırakır.
    sure = float(iz["duration"]) if iz.get("duration") not in (None, "N/A") else 0
    ort = sum(s for _, s in pk) * 8 / 1000 / sure if sure > 0 else 0
    ort_metin = f"{ort:.0f} kb/s" if sure > 0 else "bilinmiyor"
    bilgi = (f"{iz.get('codec_tag_string')} {iz.get('profile')} seviye {int(iz.get('level', 0)) / 30:.1f}, "
             f"x265 fps={fps}, kare {len(pk)}, zaman: {sonuc['kip'] if sonuc else '?'}, "
             f"en yüksek 1 sn {en1:.0f} kbit, ortalama {ort_metin}")
    print(("FARK " if sorunlar else "OK ") + os.path.basename(cikti) + ": " + bilgi)
    for s in sorunlar:
        print("  " + s)
    return 1 if sorunlar else 0


if __name__ == "__main__":
    sys.exit(main())
