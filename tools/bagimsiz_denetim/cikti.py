"""Bağımsız çıktı denetimi: kap, akışlar, etiketler, x264 / x265 bilgi satırı, kare zamanları (kaynakla), ses."""
import json, re, subprocess, sys
from fractions import Fraction

def probe(yol, *ek):
    return json.loads(subprocess.check_output(["ffprobe", "-v", "error", "-of", "json", *ek, yol]))

def kareler(yol):
    j = probe(yol, "-select_streams", "v:0", "-show_entries", "frame=pts,duration,pict_type,key_frame",
              "-show_entries", "stream=time_base")
    tb = Fraction(j["streams"][0]["time_base"]) if j.get("streams") else None
    return [(Fraction(f["pts"]) * tb, Fraction(f.get("duration", 0)) * tb, f.get("pict_type"), f.get("key_frame"))
            for f in j["frames"]]

def bilgi_satiri(yol):
    v = open(yol, "rb").read()
    m = re.search(rb"x264 - core (\d+) r(\d+) (\w+) - H\.264/MPEG-4 AVC codec - Copyleft 2003-\d+ - "
                  rb"http://www\.videolan\.org/x264\.html - options: ([\x20-\x7e]+)", v)
    if m:
        se = dict(kv.split("=", 1) for kv in m.group(4).decode().split() if "=" in kv)
        return f"x264 core {m.group(1).decode()} r{m.group(2).decode()} {m.group(3).decode()}", se
    m = re.search(rb"x265 \(build \d+\) - [^\x00]{0,80}", v)
    return (m.group(0).decode("ascii", "replace").split(" - H.265")[0], {}) if m else ("?", {})

for yol in sys.argv[1:]:
    ad = yol.rsplit("/", 1)[-1]
    j = probe(yol, "-show_format", "-show_streams")
    f = j["format"]
    print(f"== {ad}  ({f['format_name']}, {int(f['size']):,} bayt, {float(f['duration']):.4f} sn, "
          f"major_brand={f.get('tags', {}).get('major_brand')}, creation_time={f.get('tags', {}).get('creation_time')})")
    for s in j["streams"]:
        t = s.get("tags", {})
        if s["codec_type"] == "video":
            print(f"   görüntü: {s['codec_name']} {s.get('codec_tag_string')} {s.get('profile')} seviye {s.get('level')} "
                  f"{s['width']}x{s['height']} {s.get('pix_fmt')} SAR {s.get('sample_aspect_ratio')} "
                  f"r={s.get('r_frame_rate')} avg={s.get('avg_frame_rate')} kare={s.get('nb_frames')} "
                  f"renk={s.get('color_range')}/{s.get('color_space')}/{s.get('color_primaries')}/{s.get('color_transfer')} "
                  f"dil={t.get('language')} işleyici={t.get('handler_name')} bit_hızı={s.get('bit_rate')}")
        elif s["codec_type"] == "audio":
            print(f"   ses: {s['codec_name']} {s.get('profile')} {s.get('sample_rate')} Hz {s.get('channels')} kanal "
                  f"{s.get('channel_layout')} bit_hızı={s.get('bit_rate')} dil={t.get('language')} "
                  f"işleyici={t.get('handler_name')} süre={s.get('duration')}")
        else:
            print(f"   diğer akış: {s['codec_type']} {s.get('codec_name')} {t}")
    surum, se = bilgi_satiri(yol)
    print(f"   kodlayıcı: {surum}")
    if se:
        anahtar = ["crf", "vbv_maxrate", "vbv_bufsize", "ref", "bframes", "b_pyramid", "b_adapt", "keyint",
                   "keyint_min", "scenecut", "rc_lookahead", "threads", "me", "subme", "trellis", "8x8dct",
                   "weightp", "aq", "psy_rd", "deblock", "open_gop", "cabac", "rc"]
        print("   x264: " + " ".join(f"{k}={se.get(k)}" for k in anahtar))
