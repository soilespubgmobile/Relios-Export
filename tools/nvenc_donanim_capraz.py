"""RTX kartında gerçek NVENC çıktıları ve tam ses/görüntü çözme testi."""
import argparse
import itertools
import json
import subprocess
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from medya_capraz import examine, fixtures, require, run

H264_MODES = ("SabitKalite", "SabitQp", "DegiskenBitHizi", "Cbr", "Kayipsiz")
HEVC_MODES = ("Kalite", "SabitQp", "BitHizi", "Cbr", "Kayipsiz")


def settings(codec, preset, mode, depth, index, audio):
    hevc = codec == "HevcNvenc"
    lossless = mode == "Kayipsiz"
    tune = (("hq", "uhq", "ll", "ull") if hevc else ("hq", "ll", "ull"))[index % (4 if hevc else 3)]
    video = {
        "OnAyar": f"p{preset}", "Ayar": tune, "Mod": mode,
        "BitHizi": "1500", "MaksBitHizi": "3000", "Tampon": "4000",
        "BKare": (0, 2, 3, 4)[index % 4], "UzamsalAq": index % 3 != 0,
        "AqGucu": (1, 8, 15)[index % 3], "ZamansalAq": index % 5 < 2,
        "CokGecis": ("disabled", "qres", "fullres")[index % 3],
        "IleriBakis": (0, 16, 32)[index % 3], "IleriBakisSeviyesi": index % 4,
        "UyarlamaliB": index % 2 == 0, "SikiGop": index % 3 == 1,
        "Qp": (14, 22, 30)[index % 3], "QpMin": 8, "QpMax": 45,
        "CbQpOfseti": (0, -2, 2)[index % 3], "CrQpOfseti": (0, 2, -2)[index % 3],
    }
    if hevc:
        if tune == "uhq" and not lossless: video["BKare"] = 4
        video.update(OnBit=depth == 10, Kalite=(18, 24, 31)[index % 3],
                     BRef=("disabled", "middle", "each")[index % 3],
                     Referans=(1, 3)[index % 2], Duzey=("auto", "4.1", "5.1")[index % 3],
                     Katman=("main", "high")[index % 2])
    else:
        if lossless: video.update(Mod="SabitQp", Ayar="lossless", Profil="high444p")
        else: video["Profil"] = ("kaynak", "baseline", "main", "high", "high444p")[index % 5]
        video.update(Cq=(18, 24, 31)[index % 3], Ref=(1, 3)[index % 2],
                     BRefModu=("disabled", "middle", "each")[index % 3],
                     GpuCozme=index % 3 != 0, AgirlikliTahmin=index % 2 == 1,
                     Kodlama=("cabac", "cavlc")[index % 2],
                     Seviye=("auto", "4.1", "5.1")[index % 3])
    return {
        "Video.Kodlayici": codec, "Video.BoyutSecimi": "kaynak", "Video.KareHiziSecimi": "kaynak",
        "Video.Kap": "Mov" if audio == "pcm24" else "Mp4",
        "Ses.Kaynak": "Sessiz" if audio == "sessiz" else "VideonunSesi",
        "Ses.Kodlayici": "Wav" if audio == "pcm24" else "FdkAac",
        "Ses.WavBit": "Bit24", "Ses.Kanal": "Mono" if audio == "pcm24" else "Stereo",
        "Ses.OrnekHizi": 44100 if audio == "pcm24" else 48000,
        "Ses.Esitleme": audio == "harici", "Ses.Sinirlayici": audio == "harici",
        **{f"Video.{codec}.{key}": value for key, value in video.items()},
    }


def check(args):
    root = args.lab.resolve()
    root.mkdir(parents=True, exist_ok=False)
    smoke = args.smoke.resolve()
    ff = smoke.parent / "ffmpeg" / "ffmpeg.exe"
    fp = ff.with_name("ffprobe.exe")
    sources, external = fixtures(root, ff, ff.with_name("hevc.exe"))
    out = root / "cases"
    out.mkdir()
    result = root / "results.jsonl"
    count = errors = 0
    for preset, m, s in itertools.product(range(1, 8), range(5), range(4)):
        src = sources[s][0]
        for variant, (codec, depth) in enumerate((("Nvenc", 8), ("HevcNvenc", 8), ("HevcNvenc", 10))):
            index = (preset - 1) * 71 + m * 13 + s * 5 + variant
            audio = ("aac", "pcm24", "harici", "sessiz")[(s + m + preset + variant) % 4]
            mode = (H264_MODES if codec == "Nvenc" else HEVC_MODES)[m]
            opts = settings(codec, preset, mode, depth, index, audio)
            tag = f"{codec}-p{preset}-{mode}-{src.stem}-{depth}-{audio}"
            dest = out / tag
            dest.mkdir()
            cmd = [smoke, src, dest, "--profil", "youtube", "--kodlayici-kontrol"]
            if audio == "harici": cmd += ["--ses", external]
            for key, value in opts.items(): cmd += ["--ayarla", f"{key}={value}"]
            row = dict(id=tag, encoder=codec, mode=mode, preset=preset, depth=depth,
                       source=src.stem, audio=audio, settings=opts)
            try:
                proc = subprocess.run(cmd, capture_output=True, encoding="utf-8", errors="replace", timeout=150)
                if proc.returncode:
                    log = proc.stdout + "\n" + proc.stderr
                    (dest / "render.txt").write_text(log, "utf-8")
                    raise RuntimeError(" | ".join(line for line in log.splitlines() if line.startswith(("HATA", "Günlük")))[:450] or log[-400:])
                engine = json.loads(next(line.split("=", 1)[1] for line in proc.stdout.splitlines() if line.startswith("KODLAYICI_JSON=")))
                option = lambda key: engine[engine.index(key) + 1]
                require(option("-c:v") == ("h264_nvenc" if codec == "Nvenc" else "hevc_nvenc"), "NVENC motoru")
                require(option("-preset") == f"p{preset}", "NVENC preset")
                require(option("-rc") == ("vbr", "constqp", "vbr", "cbr", "constqp")[m], "Hız kontrol modu")
                if mode == "Kayipsiz": require(option("-tune") == "lossless" and option("-qp") == "0", "Kayıpsız ayarı")
                files = list(dest.iterdir())
                require(len(files) == 1 and files[0].suffix == (".mov" if audio == "pcm24" else ".mp4"), "Çıktı kabı veya yarım dosya")
                media = files[0]
                streams = examine(fp, media)
                v = next(x for x in streams if x["codec_type"] == "video")
                require(v["codec_name"] == ("h264" if codec == "Nvenc" else "hevc"), "Görüntü biçimi")
                require((v["width"], v["height"], int(v["nb_read_frames"])) == (320, 240, 24), "Kare sayısı veya ölçü")
                require(abs(float(v["duration"]) - 1.001) < 0.07, "Görüntü süresi")
                pixel = "yuv420p10le" if depth == 10 else "yuv420p"
                if codec == "Nvenc" and opts["Video.Nvenc.Profil"] == "high444p": pixel = "yuv444p"
                require(v["pix_fmt"] == pixel, f"Piksel biçimi {v['pix_fmt']} / {pixel}")
                require((v.get("color_transfer"), v.get("color_space"), v.get("color_primaries")) == ("bt709",) * 3, "Renk etiketleri")
                tracks = [x for x in streams if x["codec_type"] == "audio"]
                require(len(tracks) == int(audio != "sessiz"), "Ses izi sayısı")
                if tracks:
                    a = tracks[0]
                    require(a["codec_name"] == ("pcm_s24le" if audio == "pcm24" else "aac"), "Ses kodlayıcısı")
                    require((int(a["sample_rate"]), a["channels"]) == ((44100, 1) if audio == "pcm24" else (48000, 2)), "Ses hızı veya kanalları")
                    require(abs(float(a["duration"]) - 1.001) < 0.12, "Ses süresi")
                run(ff, "-v", "error", "-xerror", "-i", media, "-map", "0:v", "-map", "0:a?", "-f", "null", "-")
                row.update(ok=True, frames=24, bytes=media.stat().st_size, engine=option("-c:v"), args=engine)
            except (KeyError, RuntimeError, ValueError, StopIteration, subprocess.TimeoutExpired, OSError) as exc:
                row.update(ok=False, error=str(exc))
                errors += 1
                print("REVIEW", tag, str(exc)[:450], flush=True)
            count += 1
            with result.open("a", encoding="utf-8") as f: f.write(json.dumps(row, ensure_ascii=False) + "\n")
            if count % 60 == 0: print("GPU", count, "outputs checked;", errors, "review", flush=True)
    print("GPU COMPLETE", count, errors, flush=True)
    return int(errors != 0)


if __name__ == "__main__":
    cli = argparse.ArgumentParser()
    cli.add_argument("--smoke", type=Path, required=True)
    cli.add_argument("--lab", type=Path, required=True)
    raise SystemExit(check(cli.parse_args()))
