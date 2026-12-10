"""Relios'un gerçek dışa aktarma yoluyla renk, kodlayıcı, kap ve ses seçeneklerini çaprazlar."""
import argparse
import itertools
import json
from pathlib import Path
import subprocess
import tempfile


def run(*args):
    result = subprocess.run(args, capture_output=True, encoding="utf-8", errors="replace", timeout=150)
    if result.returncode:
        raise RuntimeError((result.stderr or result.stdout)[-1300:])
    return result.stdout


def require(ok, message):
    if not ok:
        raise ValueError(message)


def fixtures(root, ff, hevc):
    raw = root / "ham.nut"
    test = "testsrc2=s=320x240:r=24000/1001"
    run(ff, "-v", "error", "-f", "lavfi", "-i", test, "-frames:v", "24", "-pix_fmt", "yuv420p10le",
        "-c:v", "rawvideo", "-threads:v", "1", raw)
    external = root / "kısa harici.flac"
    run(ff, "-v", "error", "-f", "lavfi", "-i", "sine=frequency=750:sample_rate=44100:d=0.4", "-c:a", "flac", external)
    sources = []
    for tag, codec, acodec in [("bt709","h264","aac"), ("smpte2084","hevc","flac"),
                               ("arib-std-b67","hevc","ac3"), ("prores","prores","pcm_f32le")]:
        src = root / (tag + ".mkv")
        trc = "bt709" if tag == "prores" else tag
        hdr = codec == "hevc"
        color = ["-color_range","tv","-colorspace","bt2020nc" if hdr else "bt709",
                 "-color_trc",trc,"-color_primaries","bt2020" if hdr else "bt709"]
        if hdr:
            video = root / (tag + ".mp4")
            run(hevc, "-v","error","-i",raw,"-c:v","libx265","-preset","ultrafast",*color,video)
            inp, enc = ["-i",video], ["-c:v","copy","-bsf:v",
                f"hevc_metadata=colour_primaries=9:transfer_characteristics={16 if tag=='smpte2084' else 18}:matrix_coefficients=9", *color]
        else:
            inp = ["-f","lavfi","-i",test]
            enc = ["-c:v","libx264","-preset","veryfast"] if codec == "h264" else ["-c:v","prores_ks","-pix_fmt","yuv422p10le"]
            enc += ["-vf","setparams=color_primaries=bt709:color_trc=bt709:colorspace=bt709", *color]
        run(ff,"-v","error",*inp,"-f","lavfi","-i","sine=frequency=440:sample_rate=48000",
            "-t","1.001","-map","0:v:0","-map","1:a:0",*enc,"-ac","6" if hdr else "2","-c:a",acodec,src)
        sources.append((src,codec,trc))
    return sources, external


def examine(fp, path):
    return json.loads(run(fp,"-v","error","-count_frames","-show_streams","-of","json",path))["streams"]


def video_hash(ff, path):
    return run(ff,"-v","error","-i",path,"-map","0:v:0","-c:v","copy","-f","hash","-")


def check(smoke, root, gpu):
    engines = smoke.parent / "ffmpeg"
    ff, fp = engines / "ffmpeg.exe", engines / "ffprobe.exe"
    sources, external = fixtures(root, ff, engines / "hevc.exe")
    modes = [("X264",8),("X265",8),("X265",10),("Kopyala",0)]
    if gpu:
        modes += [("Nvenc",8),("HevcNvenc",8),("HevcNvenc",10)]
    rows = []
    for src, source_codec, transfer in sources:
        source_video = next(s for s in examine(fp, src) if s["codec_type"] == "video")
        require(source_video["color_transfer"] == transfer, "Kaynak aktarım etiketi")
        source_hash = video_hash(ff, src)
        for (encoder, depth), audio in itertools.product(modes, ("sessiz","aac","pcm24","harici")):
            label = f"{src.stem}-{encoder}-{depth}-{audio}"
            dest = root / label
            # ProRes kopyası MOV içine yazılır. WAV seçimi de uygulamada MOV üretir.
            mov = audio == "pcm24" or (encoder == "Kopyala" and source_codec == "prores")
            opts = [f"Video.Kodlayici={encoder}","Video.BoyutSecimi=kaynak","Video.KareHiziSecimi=kaynak",
                    "Video.Kap=" + ("Mov" if mov else "Mp4"), "Video.X264.OnAyar=ultrafast",
                    "Video.X265.OnAyar=ultrafast","Video.Hevc10Bit="+str(depth==10),
                    "Ses.Kaynak="+("Sessiz" if audio=="sessiz" else "VideonunSesi"),
                    "Ses.Kodlayici="+("Wav" if audio=="pcm24" else "FdkAac"),
                    "Ses.WavBit=Bit24", "Ses.OrnekHizi="+("44100" if audio=="pcm24" else "48000"),
                    "Ses.Kanal="+("Mono" if audio=="pcm24" else "Stereo"),
                    "Ses.Esitleme="+str(audio=="harici"),"Ses.Sinirlayici="+str(audio=="harici")]
            cmd = [smoke,src,dest]
            if audio == "harici":
                cmd += ["--ses",external]
            for opt in opts:
                cmd += ["--ayarla",opt]
            row = {"deneme":label}
            try:
                run(*cmd)
                files = list(dest.iterdir())
                require(len(files)==1,"Tek tamamlanmış çıktı bekleniyordu")
                output = files[0]
                require(output.suffix==(".mov" if mov else ".mp4"),"Dosya biçimi")
                streams = examine(fp,output)
                v = next(s for s in streams if s["codec_type"]=="video")
                expected = source_codec if encoder=="Kopyala" else "hevc" if encoder in ("X265","HevcNvenc") else "h264"
                require(v["codec_name"]==expected and (v["width"],v["height"])==(320,240),"Görüntü/çözünürlük")
                require(int(v["nb_read_frames"])==int(source_video["nb_read_frames"]) and abs(float(v["duration"])-1.001)<0.07,"Kare sayısı/süre")
                require(v.get("color_transfer")==(transfer if encoder=="Kopyala" else "bt709"),"Aktarım etiketi")
                if encoder=="Kopyala":
                    require(video_hash(ff,output)==source_hash,"Kopyada görüntü paketleri")
                else:
                    require(v["pix_fmt"]==("yuv420p10le" if depth==10 else "yuv420p"),"Piksel biçimi")
                    require(v["color_space"]=="bt709" and v["color_primaries"]=="bt709","Renk matrisi/primerleri")
                tracks = [s for s in streams if s["codec_type"]=="audio"]
                require(len(tracks)==int(audio!="sessiz"),"Ses izi sayısı")
                if tracks:
                    a = tracks[0]
                    require(a["codec_name"]==("pcm_s24le" if audio=="pcm24" else "aac"),"Ses kodlayıcısı")
                    require(int(a["sample_rate"])==(44100 if audio=="pcm24" else 48000) and a["channels"]==(1 if audio=="pcm24" else 2),"Örnekleme hızı/kanal")
                    require(abs(float(a["duration"])-1.001)<0.12,"Ses zaman çizgisi")
                run(ff,"-v","error","-xerror","-i",output,"-map","0:v","-map","0:a?","-f","null","-")
                row["bayt"] = output.stat().st_size
            except (RuntimeError, ValueError, OSError, KeyError, StopIteration, subprocess.TimeoutExpired) as exc:
                row["hata"] = str(exc)
                print(label, str(exc)[-320:], flush=True)
            rows.append(row)
    return rows


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--smoke",type=Path,required=True)
    parser.add_argument("--sonuc",type=Path,required=True)
    parser.add_argument("--gpu",action="store_true")
    args = parser.parse_args()
    with tempfile.TemporaryDirectory(prefix="Relios-medya-") as folder:
        results = check(args.smoke.resolve(), Path(folder), args.gpu)
    args.sonuc.write_text(json.dumps(results,ensure_ascii=False,indent=2),"utf-8")
    failed = sum("hata" in row for row in results)
    print(f"Çapraz medya deneyi: {len(results)} deneme, {failed} fark.")
    raise SystemExit(int(failed>0))
