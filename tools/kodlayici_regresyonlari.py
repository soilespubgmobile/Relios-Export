"""0.23.2'de bulunan üç kodlayıcı sorunu için yeniden üretim ve kontrol örnekleri."""
import argparse
import itertools
import json
import subprocess
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from medya_capraz import run
from dort_kodlayici_dogrula import COMMON


def export(smoke, source, output, encoder, settings):
    output.mkdir()
    cmd = [smoke, source, output, "--profil", "tiktok", "--kodlayici-kontrol"]
    for opt in COMMON + ["Video.Kodlayici=" + encoder, "Ses.Kaynak=Sessiz"] + settings:
        cmd += ["--ayarla", opt]
    result = subprocess.run(cmd, capture_output=True, encoding="utf-8", errors="replace", timeout=120)
    media = [p for p in output.iterdir() if p.suffix in (".mp4", ".mov")]
    return result, media


def yuv_hash(ff, source):
    return run(ff, "-v", "error", "-xerror", "-i", source, "-map", "0:v:0", "-an", "-c:v", "rawvideo",
               "-pix_fmt", "yuv444p", "-threads:v", "1", "-fps_mode", "passthrough", "-f", "hash", "-hash", "sha256", "-").strip()


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--smoke", type=Path, required=True)
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--cpu-only", action="store_true", help="x264 ve x265 örneklerini çalıştır")
    args = parser.parse_args()
    root = args.out.resolve()
    root.mkdir(parents=True, exist_ok=False)
    smoke = args.smoke.resolve()
    ff = smoke.parent / "ffmpeg" / "ffmpeg.exe"
    src = root / "yuv444p.mkv"
    run(ff, "-v", "error", "-f", "lavfi", "-i", "testsrc2=size=640x360:rate=30", "-vf",
        "format=yuv444p,setparams=range=limited:color_primaries=bt709:color_trc=bt709:colorspace=bt709",
        "-t", "2", "-threads:v", "1", "-c:v", "ffv1", "-color_range", "tv", "-color_primaries",
        "bt709", "-color_trc", "bt709", "-colorspace", "bt709", src)
    ref = yuv_hash(ff, src)
    results = []
    for name, tweaks in (("varsayilan", []), ("vbv-kapali", ["VbvMaks=null", "VbvTampon=null"]),
                          ("p-atlama-kapali", ["HizliPAtlama=false"])):
        options = ["Video.X264." + x for x in (["Mod=SabitQp", "Qp=0", "Profil=high444", "OnAyar=fast"] + tweaks)]
        proc, files = export(smoke, src, root / ("x264-" + name), "X264", options)
        actual = yuv_hash(ff, files[0]) if proc.returncode == 0 and len(files) == 1 else None
        results.append(dict(id="x264-" + name, expected=ref, actual=actual, ok=actual == ref))
    for preset, ctu in (("placebo", 16), ("placebo", 32), ("placebo", 64), ("medium", 16)):
        name = f"x265-{preset}-ctu{ctu}"
        proc, files = export(smoke, src, root / name, "X265", ["Video.X265.OnAyar="+preset, f"Video.X265.Ctu={ctu}"])
        error_text = next((s for s in (proc.stdout + proc.stderr).splitlines() if s.startswith("HATA")), "")
        if proc.returncode == 0:
            run(ff, "-v", "error", "-xerror", "-i", files[0], "-f", "null", "-")
        correct_rejection = not files and ("ctu" in error_text.lower() or "blok" in error_text.lower())
        results.append(dict(id=name, returncode=proc.returncode, error=error_text,
                            ok=proc.returncode == 0 or (ctu == 16 and preset == "placebo" and correct_rejection)))
    # GOP 30'dan uzun bir klip, sonraki intra yenileme döngüsüne geçer.
    gpu_cases = () if args.cpu_only else itertools.product((False, True), ("disabled", "middle", "each"))
    for refresh, bref in gpu_cases:
        name = f"nvenc-intra{int(refresh)}-{bref}"
        options = ["Video.BoyutSecimi=1920x1080", "Video.Nvenc.OnAyar=p6", "Video.Nvenc.Ayar=hq",
                   "Video.Nvenc.Profil=high", "Video.Nvenc.Mod=SabitQp", "Video.Nvenc.Qp=20",
                   "Video.Nvenc.Seviye=auto", "Video.Nvenc.Ref=3", "Video.Nvenc.BKare=4",
                   "Video.Nvenc.BRefModu="+bref, "AnahtarKare.Birim=Kare", "AnahtarKare.EnBuyuk=30",
                   "AnahtarKare.IntraYenileme="+str(refresh)]
        proc, files = export(smoke, src, root / name, "Nvenc", options)
        if proc.returncode:
            msg = next((l for l in (proc.stdout + proc.stderr).splitlines() if l.startswith("HATA")), "")
            expected = refresh and bref != "disabled" and not files and "referans" in msg.lower()
            results.append(dict(id=name, returncode=proc.returncode, error=msg, ok=expected))
        else:
            p = subprocess.run([ff, "-v", "error", "-xerror", "-i", files[0], "-f", "null", "-"],
                               capture_output=True, encoding="utf-8", errors="replace", timeout=120)
            results.append(dict(id=name, decode_returncode=p.returncode, error=p.stderr[:350], ok=p.returncode == 0))
    (root / "regression.json").write_text(json.dumps(results, ensure_ascii=False, indent=2), "utf-8")
    for row in results: print(row["id"], "OK" if row["ok"] else "FARK", flush=True)
    return int(any(not r["ok"] for r in results))


if __name__ == "__main__":
    raise SystemExit(main())
