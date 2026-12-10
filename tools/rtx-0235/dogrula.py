import hashlib
import json
from fractions import Fraction
from pathlib import Path
import subprocess

base = Path(__file__).resolve().parent
inputs = base.parent / "kodlayici-ornekleri"


def timestamps(path):
    raw = subprocess.check_output(["ffprobe", "-v", "error", "-select_streams", "v:0", "-show_entries",
                                   "stream=time_base,duration_ts,codec_name:frame=best_effort_timestamp",
                                   "-of", "json", path], timeout=60)
    data = json.loads(raw)
    stream = data["streams"][0]
    tick = Fraction(stream["time_base"])
    values = [int(fr["best_effort_timestamp"]) * tick for fr in data["frames"]]
    assert stream["codec_name"] == "h264" and values
    return [v - values[0] for v in values], tick*int(stream["duration_ts"])


rows = json.loads((base/"dosyalar.json").read_text("utf8"))
expected = {f"Nvenc-{n}-{size}mb" for n in (48,120) for size in (0,2)} | {"Nvenc-sabit30"}
assert len(rows) == len(expected) and {r["id"] for r in rows} == expected
for row in rows:
    name = row["id"]
    output = base/(name+".mp4")
    assert hashlib.sha256(output.read_bytes()).hexdigest() == row["sha256"]
    source = inputs/("v05_vfr.mp4" if "-48-" in name else "vfr-30-60.mp4")
    original, duration = timestamps(source)
    actual, output_duration = timestamps(output)
    if name.endswith("sabit30"):
        assert actual == [Fraction(i,30) for i in range(90)]
    else:
        assert len(original) == (48 if "-48-" in name else 120)
        assert actual == original and duration == output_duration
    if name.endswith("2mb"):
        assert 0 < output.stat().st_size <= 2000000
    r = subprocess.run(["ffmpeg", "-v", "error", "-xerror", "-err_detect", "explode", "-i", output,
                        "-map", "0:v:0", "-map", "0:a:0", "-fps_mode:v", "passthrough",
                        "-enc_time_base:v", "1:90000", "-f", "null", "-"], capture_output=True, timeout=60)
    assert r.returncode == 0 and not r.stderr.strip(), r.stderr
    row.update(ok=True, kare=len(actual), sure=str(output_duration))
    print(name, len(actual), "kare OK", flush=True)
Path("rtx-vfr.json").write_text(json.dumps(rows,indent=2), "utf8")
