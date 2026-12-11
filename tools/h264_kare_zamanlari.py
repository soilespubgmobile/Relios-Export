"""H.264 kaynak zamanları ve hedef boyutu çakışması. Süreler tam kesirle karşılaştırılır.

0.23.9: kaynak kare hızında kaynağın zamanları ızgaraya oturmuyorsa (kare_izgarasi.py; v05_vfr.mp4, vfr-30-60.mp4) korunur:
komutta "-fps_mode:v passthrough -enc_time_base:v filter", çıktının zamanları ve süresi kaynağınkiyle birebir. Izgaraya
oturuyorsa (hedef-12sn.mkv) komutta "-fps_mode:v vfr" ve passthrough yok, kareler kaynağın kare hızı ızgarasında
(kare_izgarasi.zaman_denetimi). Sabit kare hızında da "-fps_mode:v vfr" (fps süzgeci ızgarayı kurar)."""
import argparse
import hashlib
import json
from fractions import Fraction
from pathlib import Path
import subprocess

from kodlayici_regresyonlari import SOURCES, export
from medya_capraz import require, run
from kare_izgarasi import kaynak_zamani_korunur, smoke_satiri, zaman_denetimi


def mutlak(fp, path):
    """Görüntü karelerinin sunum zamanları (sn, kesir; ilk kareye göre kaydırılmadan)."""
    data = json.loads(run(fp, "-v", "error", "-select_streams", "v:0", "-show_frames",
                          "-show_entries", "frame=best_effort_timestamp:stream=time_base", "-of", "json", path))
    tick = Fraction(data["streams"][0]["time_base"])
    return [int(frame["best_effort_timestamp"]) * tick for frame in data["frames"]]


def timeline(fp, path):
    data = json.loads(run(fp, "-v", "error", "-select_streams", "v:0", "-show_frames",
                          "-show_entries", "frame=best_effort_timestamp:stream=time_base,duration_ts,codec_name",
                          "-of", "json", path))
    stream = data["streams"][0]
    tick = Fraction(stream["time_base"])
    pts = [int(frame["best_effort_timestamp"]) * tick for frame in data["frames"]]
    require(pts and all(b > a for a, b in zip(pts, pts[1:])), "Geçersiz gösterim zamanları")
    return [t - pts[0] for t in pts], int(stream["duration_ts"]) * tick if "duration_ts" in stream else None


def verify(ff, fp, src, out, fixed=False, codec="X264", log=None):
    result = subprocess.run([ff, "-nostdin", "-v", "error", "-xerror", "-err_detect", "explode", "-i", out,
                             "-map", "0:v:0", "-map", "0:a:0", "-fps_mode:v", "passthrough", "-enc_time_base:v",
                             "demux", "-f", "null", "-"], capture_output=True, timeout=90)
    require(result.returncode == 0 and not result.stderr.strip(), result.stderr.decode("utf8", "replace"))
    pts, duration = timeline(fp, out)
    original, src_duration = timeline(fp, src)
    if fixed:
        require(len(pts) == 90 and all(t == Fraction(i, 30) for i, t in enumerate(pts)), "Sabit 30 FPS")
        return dict(kare=len(pts), sure=str(duration), kip="sabit")
    zaman = zaman_denetimi(fp, src, codec, mutlak(fp, src), mutlak(fp, out), smoke_satiri(log) if log else None)
    if zaman["kip"] == "korunur":
        require(len(original) == len(pts), f"Kareler {len(original)} / {len(pts)}")
        diff = max(abs(a-b) for a, b in zip(pts, original))
        require(diff == 0 and (src_duration is None or duration == src_duration), f"PTS farkı {diff} sn, süreler {duration} / {src_duration}")
    return dict(sure=str(duration), **zaman)


SETTINGS = ["Video.BoyutSecimi=kaynak", "Video.KareHiziSecimi=kaynak", "Video.Kap=Mp4",
            "Ses.Kaynak=VideonunSesi", "Ses.Kodlayici=FdkAac", "Ses.Kanal=Stereo",
            "Ses.OrnekHizi=48000", "Ses.Esitleme=false", "Ses.Sinirlayici=false"]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--smoke", type=Path, required=True)
    ap.add_argument("--out", type=Path, required=True)
    ap.add_argument("--gpu", action="store_true")
    opts = ap.parse_args()
    smoke, root = opts.smoke.resolve(), opts.out.resolve()
    root.mkdir(parents=True)
    ff = smoke.parent/"ffmpeg"/"ffmpeg.exe"
    fp = ff.with_name("ffprobe.exe")
    rows = []
    def check(name, fn, *args):
        try:
            row = dict(id=name, ok=True, **fn(name, *args))
        except Exception as exc:
            row = dict(id=name, ok=False, error=str(exc))
        rows.append(row)
        print(name, "OK" if row["ok"] else row["error"], flush=True)

    def encode(name, source, codec, extra, target, fixed=False):
        command = codec == "Nvenc" and not opts.gpu
        params, out = export(smoke, root/name, source, "youtube", codec,
                             SETTINGS+[f"Video.HedefMb={target}", *extra], command)
        log = (root/name/"komut.txt").read_text("utf-8")
        korunur = not fixed and kaynak_zamani_korunur(fp, source)
        kip = params[params.index("-fps_mode:v")+1] if "-fps_mode:v" in params else None
        if korunur:
            require(kip == "passthrough" and params[params.index("-enc_time_base:v")+1] == "filter", "Kaynak zaman tabanı")
        else:
            require(kip == "vfr" and "-enc_time_base:v" not in params and "passthrough" not in params, f"Izgara kipi: {kip}")
        if command:
            return dict(mode="komut", kip=kip)
        result = verify(ff, fp, source, out, fixed, codec, log)
        size = out.stat().st_size
        require(not target or 0 < size <= target*1000000, f"Hedef aşıldı {size}")
        return dict(mode="kodlama", **result, bayt=size, file=out.relative_to(root).as_posix(),
                    sha256=hashlib.sha256(out.read_bytes()).hexdigest())

    mix = SOURCES/"vfr-30-60.mp4"
    for codec in ("X264", "Nvenc"):
        for label, source in [("48", SOURCES/"v05_vfr.mp4"), ("120", mix)]:
            for target in (0, 2):
                check(f"{codec}-{label}-{target}mb", encode, source, codec, [], target)
        check(codec+"-sabit30", encode, mix, codec, ["Video.KareHiziSecimi=30"], 0, True)
    for mode in ("IkiGecis", "UcGecis"):
        check("x264-"+mode, encode, mix, "X264", ["Video.X264.Mod="+mode], 0)

    def conflict(name, raw, target):
        dest = root/name
        dest.mkdir()
        src = SOURCES/"hedef-12sn.mkv"
        cmd = [smoke, src, dest, "--profil", "youtube", "--kodlayici-kontrol"]
        for setting in ["Video.Kodlayici=X264", *SETTINGS, f"Video.HedefMb={target}", "Video.X264.Profil=high",
                        "Video.X264.Mod=Crf", "Video.X264.Crf=20", "Video.X264.EkParametreler="+raw]:
            cmd.extend(["--ayarla", setting])
        r = subprocess.run(cmd, capture_output=True, encoding="utf8", errors="replace", timeout=120)
        if target:
            message = next((s for s in (r.stdout+"\n"+r.stderr).splitlines() if s.startswith("HATA:")), "")
            require(r.returncode == 5 and raw.split("=")[0] in message and "Ek parametreyi veya boyut sınırını kaldır" in message
                    and not list(dest.iterdir()), "Başlangıç kontrolü: " + message)
            return dict(uyari=message, dosya=0)
        files = list(dest.glob("*.mp4"))
        require(r.returncode == 0 and len(files) == 1, r.stderr)
        return verify(ff, fp, src, files[0], codec="X264", log=r.stdout)
    for raw in ("qp=20", "crf=20"):
        for limit in (0, 2):
            check(f"{raw}-{limit}mb", conflict, raw, limit)
    (root/"vfr-sonuc.json").write_text(json.dumps(rows, ensure_ascii=False, indent=2), "utf8")
    return int(any(not r["ok"] for r in rows))


if __name__ == "__main__":
    raise SystemExit(main())
