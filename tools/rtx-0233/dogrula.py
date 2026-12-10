"""Aynı RTX çıktılarının SHA-256, ses/görüntü çözümü ve kare sayısını GitHub'da doğrula."""
import base64
import hashlib
import itertools
import json
import os
from pathlib import Path
import shutil
import subprocess
import tarfile
import tempfile
import urllib.request


def run(*args):
    return subprocess.check_output(args, text=True, timeout=120)


root = Path(__file__).resolve().parent
case_ids = {f"nvenc-{rate}-{quality}-{enabled}-{reference}"
            for rate, quality, enabled, reference in itertools.product(
                ("sabit", "degisken"), ("hq", "lossless"), (0, 1), ("disabled", "middle", "each"))}
case_ids.update(("nvenc-ek-acik", "nvenc-ek-kapali"))
config = json.loads((root / "kayit.json").read_text("utf-8"))
report = []
with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    bundle = tmp / "ornekler.tar.xz"
    with bundle.open("wb") as dest:
        for sha in config["blobs"]:
            req = urllib.request.Request(f"https://api.github.com/repos/{os.environ['GITHUB_REPOSITORY']}/git/blobs/{sha}",
                                         headers={"Authorization": "Bearer " + os.environ["GH_TOKEN"],
                                                  "Accept": "application/vnd.github+json"})
            with urllib.request.urlopen(req, timeout=60) as resp:
                dest.write(base64.b64decode(json.load(resp)["content"]))
    assert hashlib.sha256(bundle.read_bytes()).hexdigest() == config["sha256"]
    with tarfile.open(bundle, "r:xz") as archive:
        # Sıralı oku: xz dosyasında her klip için geriye sarma gerektirmez.
        header = archive.next()
        assert header.name == "manifest.json"
        rows = json.load(archive.extractfile(header))
        expected = {r["id"] + ".mov": r for r in rows}
        assert len(rows) == len(case_ids) and set(expected) == {n + ".mov" for n in case_ids}
        while member := archive.next():
            row = expected.pop(member.name)
            clip = tmp / "test.mov"
            with archive.extractfile(member) as src, clip.open("wb") as dst:
                shutil.copyfileobj(src, dst)
            assert hashlib.sha256(clip.read_bytes()).hexdigest() == row["sha256"]
            run("ffmpeg", "-nostdin", "-v", "error", "-xerror", "-err_detect", "explode", "-i", str(clip),
                "-map", "0:v:0", "-map", "0:a:0", "-f", "null", "-")
            data = json.loads(run("ffprobe", "-v", "error", "-count_frames", "-show_streams", "-of", "json", str(clip)))["streams"]
            v = next(s for s in data if s["codec_type"] == "video")
            a = next(s for s in data if s["codec_type"] == "audio")
            count = 30 if "-sabit-" in row["id"] else 48
            assert (v["codec_name"], v["width"], v["height"], int(v["nb_read_frames"])) == ("h264", 1920, 1080, count)
            assert int(row["nb_read_frames"]) == count and a["codec_name"] == "pcm_s16le" and a["channels"] == 2
            report.append(dict(**row, audio=a["codec_name"], ok=True))
            print(row["id"], count, "kare OK", flush=True)
        assert not expected
Path("rtx-github.json").write_text(json.dumps(report, indent=2), "utf-8")
print(len(report), "dosya baştan sona çözüldü")
