"""H.264 NVENC intra yenileme, x264 kayıpsız 4:4:4 ve x265 CTU regresyonları."""
import argparse
import hashlib
import itertools
import json
from pathlib import Path

from medya_capraz import require, run


SOURCES = Path(__file__).resolve().parent / "kodlayici-ornekleri"
COMMON = ["Video.BoyutSecimi=kaynak", "Video.KareHiziSecimi=kaynak", "Video.Kap=Mp4",
          "Video.HedefMb=0", "Ses.Kaynak=Sessiz", "AnahtarKare.IntraYenileme=false"]
# 0.23.2'de bozuk dilimlerin gözlendiği TikTok NVENC ayarları.
NVENC = ["Video.BoyutSecimi=1920x1080", "Video.KareHiziSecimi=kaynak",
         "Video.Nvenc.Seviye=auto", "Video.Nvenc.Qp=20", "Video.Nvenc.Mod=SabitQp",
         "Video.Nvenc.Ref=3", "AnahtarKare.Birim=Kare", "Video.Nvenc.BKare=4",
         "Video.Nvenc.EkParametreler=-surfaces 32", "AnahtarKare.EnBuyuk=30", "Video.Nvenc.Kodlama=cabac",
         "Video.Nvenc.ZamansalAq=true", "Video.Nvenc.AgirlikliTahmin=false", "Video.Nvenc.UyarlamaliB=false",
         "Video.Nvenc.Profil=high", "Video.Nvenc.UzamsalAq=false", "Video.Nvenc.MaksBitHizi=50000",
         "AnahtarKare.SahneDegisimi=null", "Video.Nvenc.CokGecis=disabled", "Video.Nvenc.OnAyar=p6",
         "Video.Nvenc.Tampon=55000", "Video.Nvenc.IleriBakis=32", "Video.Nvenc.GpuCozme=false",
         "Video.Nvenc.AqGucu=1"]


def export(smoke, folder, source, profile, codec, settings, command_only=False):
    folder.mkdir()
    cmd = [smoke, source, folder, "--profil", profile, "--kodlayici-kontrol"]
    if command_only:
        cmd.append("--sadece-komut")
    for setting in ["Video.Kodlayici=" + codec, *settings]:
        cmd.extend(["--ayarla", setting])
    log = run(*cmd)
    (folder / "komut.txt").write_text(log, "utf-8")
    params = json.loads(next(line.split("=", 1)[1] for line in log.splitlines() if line.startswith("KODLAYICI_JSON=")))
    files = [p for p in folder.iterdir() if p.suffix.lower() in (".mp4", ".mov")]
    require(len(files) == (0 if command_only else 1), "Beklenmeyen çıktı sayısı")
    return params, next(iter(files), None)


def frames(probe, path):
    return json.loads(run(probe, "-v", "error", "-select_streams", "v:0", "-count_frames", "-show_entries",
                          "stream=codec_name,nb_read_frames,width,height,pix_fmt", "-of", "json", path))["streams"][0]


def decode(ff, path):
    run(ff, "-v", "error", "-xerror", "-err_detect", "explode", "-i", path, "-map", "0:v:0", "-map", "0:a?",
        "-fps_mode:v", "passthrough", "-enc_time_base:v", "demux", "-f", "null", "-")


def video_hash(ff, path):
    return run(ff, "-v", "error", "-xerror", "-i", path, "-map", "0:v:0", "-an", "-c:v", "rawvideo",
               "-pix_fmt", "yuv444p", "-threads:v", "1", "-fps_mode", "passthrough", "-f", "hash", "-hash", "sha256", "-").strip()


def option(params, key):
    return next((v for k, v in reversed(list(zip(params, params[1:]))) if k == key or (":" not in key and k.split(":")[0] == key)), None)


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--smoke", type=Path, required=True)
    ap.add_argument("--out", type=Path, required=True)
    ap.add_argument("--gpu", action="store_true", help="NVENC komutlarını gerçek NVIDIA kartında da kodla")
    args = ap.parse_args()
    smoke, root = args.smoke.resolve(), args.out.resolve()
    root.mkdir(parents=True, exist_ok=False)
    ff = smoke.parent / "ffmpeg" / "ffmpeg.exe"
    fp = ff.with_name("ffprobe.exe")
    src = root / "yuv444p.mkv"
    run(ff, "-v", "error", "-f", "lavfi", "-i", "testsrc2=size=640x360:rate=30", "-vf",
        "format=yuv444p,setparams=range=limited:color_primaries=bt709:color_trc=bt709:colorspace=bt709",
        "-t", "2", "-threads:v", "1", "-c:v", "ffv1", "-color_range", "tv", "-color_primaries",
        "bt709", "-color_trc", "bt709", "-colorspace", "bt709", src)
    reference = video_hash(ff, src)
    results = []

    def record(name, fn, *values):
        try:
            data = fn(name, *values)
            results.append(dict(id=name, ok=True, **data))
        except Exception as exc:
            results.append(dict(id=name, ok=False, error=str(exc)))
        print(name, "OK" if results[-1]["ok"] else results[-1]["error"], flush=True)

    def x264(name, profile, preset, extra):
        settings = COMMON + ["Video.X264." + x for x in ["Mod=SabitQp", "Qp=0", "Profil=high444", "OnAyar="+preset, *extra]]
        _, out = export(smoke, root/name, src, profile, "X264", settings)
        info = frames(fp, out)
        actual = video_hash(ff, out)
        require((info["codec_name"], info["pix_fmt"], int(info["nb_read_frames"])) == ("h264", "yuv444p", 60), str(info))
        require(actual == reference, f"YUV SHA-256 farkı: {reference} / {actual}")
        return dict(yuv=actual, **info)

    for profile, preset in itertools.product(("tiktok", "instagram", "youtube"), ("fast", "slow")):
        record(f"x264-{profile}-{preset}", x264, profile, preset, [])
    for name, extra in [("crf0", ["Mod=Crf", "Crf=0"]), ("vbv-kapali", ["VbvMaks=null", "VbvTampon=null"]),
                        ("p-atlama-kapali", ["HizliPAtlama=false"]),
                        ("ek-parametre", ["EkParametreler=fast-pskip=1:vbv-maxrate=50000:vbv-bufsize=50000"]),
                        ("crf20-ek-qp0", ["Mod=Crf", "Crf=20", "EkParametreler=qp=0"]),
                        ("crf20-ek-crf0", ["Mod=Crf", "Crf=20", "EkParametreler=crf=0"]),
                        ("son-ek-qp0", ["Mod=Crf", "Crf=20", "EkParametreler=qp=19:crf=15:qp=0"])]:
        record("x264-"+name, x264, "tiktok", "fast", extra)

    def x265(name, preset, ctu, ten_bit):
        settings = COMMON + ["Video.X265.OnAyar="+preset, f"Video.X265.Ctu={ctu}", f"Video.X265.OnBit={ten_bit}"]
        _, out = export(smoke, root/name, src, "tiktok", "X265", settings)
        decode(ff, out)
        info = frames(fp, out)
        require((info["codec_name"], info["pix_fmt"], int(info["nb_read_frames"])) ==
                ("hevc", "yuv420p10le" if ten_bit else "yuv420p", 60), str(info))
        return info

    for preset, ctu in [("placebo", 16), ("placebo", 32), ("placebo", 64), ("medium", 16)]:
        for ten_bit in (False, True):
            record(f"x265-{preset}-ctu{ctu}-{'10' if ten_bit else '8'}", x265, preset, ctu, ten_bit)

    def nvenc(name, source, tune, refresh, bref, nframes, extras, effective):
        settings = NVENC + [f"Video.Nvenc.Ayar={tune}", f"Video.Nvenc.BRefModu={bref}",
                            f"AnahtarKare.IntraYenileme={refresh}", *extras]
        params, out = export(smoke, root/name, source, "tiktok-nvenc", "Nvenc", settings, not args.gpu)
        actual = option(params, "-b_ref_mode")
        require(option(params, "-c:v") == "h264_nvenc" and actual == effective and option(params, "-bf") == "4", str(params))
        if not args.gpu:
            return dict(mode="komut", b_ref=actual)
        decode(ff, out)
        info = frames(fp, out)
        require((info["codec_name"], info["width"], info["height"], int(info["nb_read_frames"])) ==
                ("h264", 1920, 1080, nframes), str(info))
        return dict(mode="nvenc", b_ref=actual, file=out.relative_to(root).as_posix(),
                    sha256=hashlib.sha256(out.read_bytes()).hexdigest(), **info)

    for label, file in [("sabit", "v01_h264_320x180_30.mp4"), ("degisken", "v05_vfr.mp4")]:
        source = SOURCES / file
        count = int(frames(fp, source)["nb_read_frames"])
        for tune, refresh, bref in itertools.product(("hq", "lossless"), (False, True), ("disabled", "middle", "each")):
            record(f"nvenc-{label}-{tune}-{int(refresh)}-{bref}", nvenc, source, tune, refresh, bref,
                   count, [], "disabled" if refresh else bref)
    for name, refresh, bref, raw, expected in [
        ("ek-acik", False, "middle", "-intra-refresh:v 1 -b_ref_mode:v each", "disabled"),
        ("ek-kapali", True, "middle", "-intra-refresh:v 0", "middle"),
        ("ek-normal", False, "each", "-intra-refresh:v 1", "disabled"),
        ("ek-arti", False, "each", "-intra-refresh:v +1", "disabled"),
        ("ek-buyuk-v", False, "each", "-intra-refresh:V 1", "disabled"),
        ("ek-enabled", False, "each", "-intra-refresh:V:0 enabled -b_ref_mode:V each", "disabled"),
        ("ek-son-kapali", True, "each", "-intra-refresh:V 1 -intra-refresh:v +0", "each"),
    ]:
        record("nvenc-"+name, nvenc, source, "hq", refresh, bref, count,
               ["Video.Nvenc.EkParametreler="+raw], expected)

    (root/"regresyon.json").write_text(json.dumps(results, ensure_ascii=False, indent=2), "utf-8")
    return int(any(not r["ok"] for r in results))


if __name__ == "__main__":
    raise SystemExit(main())
