"""Yerel kaynak ve tamamlanmış çıktıları gösterilen karelerle ve tam çözmeyle doğrular."""
import argparse
import json
import re
import subprocess
import time
from pathlib import Path


def run(cmd):
    p = subprocess.run(cmd, capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=1800)
    if p.returncode:
        raise RuntimeError(p.stderr[-1200:] or str(p.returncode))
    return p.stdout


def verify(probe, source, output):
    src = json.loads(run([probe, "-v", "error", "-threads", "3", "-count_frames", "-select_streams", "v:0",
                          "-show_entries", "stream=codec_name,nb_read_frames,width,height", "-of", "json", source]))["streams"][0]
    info = json.loads(run([probe, "-v", "error", "-show_streams", "-of", "json", output]))["streams"]
    video = next(s for s in info if s["codec_type"] == "video")
    audio = next(s for s in info if s["codec_type"] == "audio")
    log = run([probe.with_name("ffmpeg.exe"), "-v", "error", "-xerror", "-nostdin", "-threads", "3",
               "-i", output, "-map", "0:v:0", "-map", "0:a:0", "-fps_mode", "passthrough",
               "-progress", "pipe:1", "-nostats", "-f", "null", "-"])
    frames = int(re.findall(r"^frame=\s*(\d+)$", log, re.M)[-1])
    expected = int(src["nb_read_frames"])
    row = dict(output=output.name, source_codec=src["codec_name"], source_frames=expected, output_frames=frames,
               video=video["codec_name"], audio=audio["codec_name"], width=video["width"], height=video["height"],
               bytes=output.stat().st_size)
    row["ok"] = ("progress=end" in log and expected == frames and
                 (video["width"], video["height"]) == (src["width"], src["height"]) and
                 row["video"] == "h264" and row["audio"] == "aac" and int(audio["sample_rate"]) == 48000 and
                 int(audio["channels"]) == 2)
    return row


def watch(root, probe):
    scratch = Path((root / "scratch-directory.txt").read_text("utf-8"))
    ledger = root / "decoded-frames.jsonl"
    complete = {json.loads(line)["output"] for line in ledger.read_text("utf-8").splitlines()} if ledger.exists() else set()
    while True:
        for output in sorted((root / "outputs").glob("capture-*_YouTube.mp4")):
            if output.name in complete: continue
            source = next(scratch.glob(output.name.split("_")[0] + ".*"))
            try:
                row = verify(probe, source, output)
            except (RuntimeError, KeyError, ValueError, IndexError, StopIteration, subprocess.TimeoutExpired, OSError) as e:
                row = dict(output=output.name, ok=False, error=str(e))
            with ledger.open("a", encoding="utf-8") as f: f.write(json.dumps(row, ensure_ascii=False) + "\n")
            complete.add(output.name)
            if not row["ok"]: print("VERIFY REVIEW", row, flush=True)
        events = (root / "events.log").read_text("utf-8")
        finish = re.search(r"Render completed: (\d+) recordings", events)
        if finish and len(complete) >= int(finish.group(1)): break
        if "FAIL " in events and not finish: break
        time.sleep(15)
    rows = [json.loads(line) for line in ledger.read_text("utf-8").splitlines()]
    print("Verified recordings", len(rows), "frames", sum(r.get("output_frames", 0) for r in rows),
          "review", sum(not r["ok"] for r in rows), flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("lab", type=Path)
    parser.add_argument("ffprobe", type=Path)
    args = parser.parse_args()
    watch(args.lab.resolve(), args.ffprobe.resolve())
