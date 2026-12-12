"""kare_izgarasi.py'nin kararını FFmpeg'in gerçek "vfr" kodlamasıyla sınar (0.23.9; yerelde ve GitHub'da çalışır).

Her video "-fps_mode:v vfr" ile kodlanır (x264 ultrafast, görüntü 4:2:0, ses AAC; programın ızgara yolundaki kip).
Izgara denen kaynakta: kare sayısı aynı, çıktının kare zamanları ilk kareye göre tam yuva / kare hızı, ilk kare yuvasından
en çok 1 ms (MOV'un düzenleme listesi başlangıcı milisaniyeye yuvarlar). Korunur denen kaynakta vfr'nin attığı / kaydırdığı
kare sayısı bilgi olarak yazılır.

Kullanım: python kare_izgarasi_dene.py <ffmpeg> <ffprobe> <çıktı klasörü> <video> [<video> …]
11 Aralık 2026: FFmpeg 6.1.1 ile 60 kaynakta (depodaki örnekler, test_kaynaklari.sh'in 19 kaynağı, 7 kenar durum) 0 fark.
"""
from fractions import Fraction
import json
from pathlib import Path
import subprocess
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent))  # -I ile de (betiğin klasörü yola eklenmez)
import kare_izgarasi as ki  # noqa: E402


def kareler(ffprobe, yol):
    j = json.loads(subprocess.check_output([ffprobe, "-v", "error", "-select_streams", "V:0", "-show_entries",
                                            "frame=best_effort_timestamp:stream=time_base", "-of", "json", str(yol)]))
    tb = Fraction(j["streams"][0]["time_base"])
    return [f["best_effort_timestamp"] * tb for f in j["frames"]]


def main():
    if len(sys.argv) < 5:
        sys.exit(__doc__)
    ffmpeg, ffprobe, klasor = sys.argv[1], sys.argv[2], Path(sys.argv[3])
    klasor.mkdir(parents=True, exist_ok=True)
    fark = 0
    for kaynak in sys.argv[4:]:
        karar = ki.karar(ki.oku(ffprobe, kaynak))
        cikti = klasor / (Path(kaynak).name + ".mov")
        subprocess.run([ffmpeg, "-v", "error", "-y", "-i", kaynak, "-map", "0:V:0", "-map", "0:a:0?", "-fps_mode:v", "vfr",
                        "-pix_fmt", "yuv420p", "-c:v", "libx264", "-preset", "ultrafast", "-c:a", "aac", str(cikti)], check=True)
        t = kareler(ffprobe, cikti)
        n = len(kareler(ffprobe, kaynak))
        ad = Path(kaynak).name
        if karar["korunur"]:
            print(f"{ad}: korunur ({karar['neden']}); kaynak {n} kare, vfr çıktısı {len(t)} kare")
            continue
        z = ki.izgara_beklenen(karar, kareler(ffprobe, kaynak))
        if len(z) == len(t) and all(a - z[0] == b - t[0] for a, b in zip(z, t)) and abs(z[0] - t[0]) < Fraction(1, 1000):
            print(f"{ad}: OK ızgara {len(t)} kare, ilk {float(t[0]):.6f} sn")
        else:
            fark += 1
            print(f"{ad}: FARK beklenen {len(z)} kare, çıktı {len(t)}, kaynak {n}")
    print(f"{fark} fark")
    return int(fark > 0)


if __name__ == "__main__":
    raise SystemExit(main())
