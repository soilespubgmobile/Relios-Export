"""Aynı sekiz NVENC ayarını donanımda veya GitHub komut denetiminde çalıştırır."""
import argparse
import json
import subprocess
import tempfile
from pathlib import Path

from medya_capraz import require
from kodlayici_regresyonlari import decode, option

# Hatalı çıkışta günlükte görülen FFmpeg seçenekleri (GOP, B-kare).
CASES = {"nvenc030": ("1", "0"), "nvenc036": ("1", "2"), "nvenc047": ("1", "4"),
         "nvenc094": ("1", "2"), "nvenc134": ("1", None), "nvenc168": ("1", "2"),
         "nvenc183": ("2", "2"), "nvenc249": ("1", "4")}
MESSAGE = "NVENC için anahtar kare aralığı (GOP) çok kısa. Anahtar kare aralığını artırın veya B-kare sayısını azaltın."


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--smoke", type=Path, required=True)
    ap.add_argument("--fixtures", type=Path, required=True)
    ap.add_argument("--report", type=Path, required=True)
    ap.add_argument("--gpu", action="store_true")
    args = ap.parse_args()
    smoke, inputs = args.smoke.resolve(), args.fixtures.resolve()
    manifest = {r["ad"]: r["dosya"] for r in json.loads((inputs/"manifest.json").read_text("utf-8"))}
    cases = {r["ad"]: r for r in json.loads((inputs/"durumlar.json").read_text("utf-8"))}
    results = []
    for name, expected in CASES.items():
        job = cases[name]
        row = dict(id=name, settings=job["ayarla"], source=manifest[job["kaynak"]])
        try:
            with tempfile.TemporaryDirectory() as tmp:
                dest = Path(tmp)
                cmd = [smoke, inputs/row["source"], dest, "--profil", job["profil"], "--kodlayici-kontrol"]
                for opt in row["settings"]:
                    cmd.extend(["--ayarla", opt])
                if not args.gpu:
                    cmd.append("--sadece-komut")

                def invoke(argv):
                    return subprocess.run(argv, capture_output=True, encoding="utf-8", errors="replace", timeout=180)

                r = invoke(cmd)
                params = json.loads(next(s.split("=", 1)[1] for s in r.stdout.splitlines() if s.startswith("KODLAYICI_JSON=")))
                require(option(params, "-c:v") == "h264_nvenc", str(params))
                gop, bf = option(params, "-g"), option(params, "-bf")
                require((gop, bf) == expected, str((gop, bf)))
                require(not list(dest.iterdir()), "Başarısız deneme dosya bıraktı")
                row.update(gop=gop, bf=bf, mode="komut")
                if args.gpu:
                    lines = (r.stdout + "\n" + r.stderr).splitlines()
                    require(r.returncode != 0 and "HATA: " + MESSAGE in lines, str(lines[-4:]))
                    log = Path(next(s.split(":", 1)[1].strip() for s in lines if s.startswith("Günlük:")))
                    driver = next(s for s in log.read_text("utf-8-sig").splitlines() if "Gop Length should be greater than" in s)
                    # Diğer ayarları koru. İlk yedi örnekte 4K/60 için seviye de otomatik olmalıdır.
                    retry = cmd + ["--ayarla", "AnahtarKare.Birim=Kare", "--ayarla", "AnahtarKare.EnBuyuk=60",
                                   "--ayarla", "AnahtarKare.EnKucuk=1"]
                    if name != "nvenc249":
                        retry.extend(["--ayarla", "Video.Nvenc.Seviye=auto"])
                    fixed = invoke(retry)
                    files = list(dest.iterdir())
                    require(fixed.returncode == 0 and len(files) == 1, fixed.stderr[-400:])
                    decode(smoke.parent/"ffmpeg"/"ffmpeg.exe", files[0])
                    row.update(mode="nvenc", message=MESSAGE, driver=driver, recovered=True)
                else:
                    require(r.returncode == 0, r.stderr[-400:])
            row["ok"] = True
        except Exception as e:
            row.update(ok=False, error=str(e))
        print(name, "OK" if row["ok"] else row["error"], flush=True)
        results.append(row)
    args.report.write_text(json.dumps(results, ensure_ascii=False, indent=2), "utf-8")
    return int(any(not r["ok"] for r in results))


if __name__ == "__main__":
    raise SystemExit(main())
