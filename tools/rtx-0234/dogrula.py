"""0.23.4 ile RTX 5060 Ti'de oluşturulan sentetik çıktıları bağımsız yazılım çözücüsüyle doğrula."""
import hashlib
import json
import shutil
import subprocess
import tarfile
import tempfile
from pathlib import Path

root = Path(__file__).resolve().parent
expected = {"nvenc-ek-"+name for name in ("acik", "kapali", "normal", "arti", "buyuk-v", "enabled", "son-kapali")}
bad = {"eski-arti", "eski-buyuk-v"}
manifest = json.loads((root/"dosyalar.json").read_text("utf8"))
assert {r["id"] for r in manifest} == expected | bad and len(manifest) == len(expected | bad)
report = []
with tarfile.open(root/"sentetik.tar.xz", "r:xz") as archive, tempfile.TemporaryDirectory() as folder:
    clip = Path(folder)/"ornek.mov"
    for row in manifest:
        with archive.extractfile(row["id"]+".mov") as src, clip.open("wb") as dst:
            shutil.copyfileobj(src, dst)
        assert hashlib.sha256(clip.read_bytes()).hexdigest() == row["sha256"]
        dec = subprocess.run(["ffmpeg", "-nostdin", "-v", "error", "-xerror", "-err_detect", "explode", "-i", clip,
                              "-map", "0:v:0", "-map", "0:a:0", "-f", "null", "-"], capture_output=True, timeout=120)
        clean = dec.returncode == 0 and not dec.stderr.strip()
        if row["id"] in bad:
            assert b"reference count" in dec.stderr or b"corrupt decoded frame" in dec.stderr, dec.stderr
        else:
            assert clean, dec.stderr
            streams = json.loads(subprocess.check_output(["ffprobe", "-v", "error", "-count_frames", "-show_streams",
                                                          "-of", "json", clip], timeout=120))["streams"]
            v, a = streams
            assert (v["codec_name"],v["width"],v["height"],int(v["nb_read_frames"])) == ("h264",1920,1080,48)
            assert (a["codec_name"], a["channels"]) == ("pcm_s16le",2)
        report.append(dict(**row, decode=clean, exit_code=dec.returncode, ok=True))
        print(row["id"], "OK", flush=True)
Path("rtx-github.json").write_text(json.dumps(report, indent=2), "utf8")
