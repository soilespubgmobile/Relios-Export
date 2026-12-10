"""0.23.2 için işlemci, ekran kartı ve geçersiz seçeneklerle gerçek dışa aktarımlar."""
import argparse
import itertools
import json
import subprocess
import sys
from fractions import Fraction
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from medya_capraz import examine, require, run
from kombinasyon import X264_MODLARI, SEVIYELER, Alan, pairwise
from kodlayici_kapsami import CPU, GPU

PRESETS = "ultrafast superfast veryfast faster fast medium slow slower veryslow placebo".split()
ENCODERS = dict(X264="libx264", X265="libx265", Nvenc="h264_nvenc", HevcNvenc="hevc_nvenc")
SOURCES = ["bt709", "smpte2084", "arib-std-b67", "prores"]
COMMON = ["Video.BoyutSecimi=kaynak", "Video.KareHiziSecimi=kaynak", "Video.Kap=Mp4",
          "Ses.Kaynak=VideonunSesi", "Ses.Kodlayici=FdkAac", "Ses.Kanal=Stereo",
          "Ses.OrnekHizi=48000", "Ses.Esitleme=False", "Ses.Sinirlayici=False"]
PRE = "Video."


def cpu_cases(fix):
    tunes264 = ["film", "animation", "grain", "stillimage", "psnr", "ssim", "fastdecode", "zerolatency", ""]
    tunes265 = ["", "grain", "animation", "fastdecode", "zerolatency", "psnr", "ssim"]
    for i, (preset, mode, src) in enumerate(itertools.product(PRESETS, range(6), SOURCES)):
        for codec, depth in [("X264", 8), ("X265", 8), ("X265", 10)]:
            hevc = codec == "X265"
            code = i + (depth == 10) * 13 + int(hevc) * 7
            rate = ["Kalite", "SabitQp", "BitHizi", "IkiGecis", "Kayipsiz", "Cbr"][mode] if hevc else X264_MODLARI[mode]
            opts = dict(OnAyar=preset, Mod=rate, BitHizi=1800, Qp=24, IsParcacigi=2,
                        BKare=(0, 2, 3)[code % 3], IleriBakis=(8, 12, 20)[code % 3])
            if hevc:
                opts.update(OnBit=depth == 10, Kalite=22, Ayar=tunes265[code % len(tunes265)],
                            Referans=(1, 2, 3)[code % 3], AqModu=code % 4,
                            Sao=code % 2 == 0, Deblock=code % 3 != 0, CuTree=code % 3 == 0)
            else:
                opts.update(Profil=("baseline", "main", "high", "high10", "high422", "high444")[code % 6],
                            Ayar=tunes264[code % len(tunes264)], Ref=(1, 2, 3)[code % 3],
                            HizliIlkGecis=code % 2 == 0, Crf=22, VbvMaks=3500, VbvTampon=6000)
            args = COMMON + ["Video.Kodlayici="+codec] + [f"Video.{codec}.{k}={v}" for k,v in opts.items()]
            a = ("aac", "pcm", "harici", "sessiz")[(code + i // 4) % 4]
            if a == "pcm": args += ["Video.Kap=Mov","Ses.Kodlayici=Wav","Ses.WavBit=Bit24","Ses.OrnekHizi=44100","Ses.Kanal=Mono"]
            if a == "harici": args += ["Ses.Esitleme=true","Ses.Sinirlayici=true"]
            if a == "sessiz": args += ["Ses.Kaynak=Sessiz"]
            pix = "yuv420p10le" if depth == 10 else "yuv420p"
            if not hevc: pix = {"high10":"yuv420p10le","high422":"yuv422p","high444":"yuv444p"}.get(opts["Profil"],"yuv420p")
            yield dict(id=f"{codec}-{preset}-{rate}-{src}-{depth}", codec=codec, src=fix/(src+".mkv"),
                       settings=args, audio=a, external=fix/"kısa harici.flac" if a=="harici" else None,
                       pix=pix, frames=24, size=[320,240])


def gpu_ci_cases(root):
    samples={r["ad"]:r for r in json.loads((root/"manifest.json").read_text("utf-8"))}
    for r in json.loads((root/"durumlar.json").read_text("utf-8")):
        if r["grup"]=="nvenc":
            yield dict(id=r["ad"],codec="Nvenc",profile=r["profil"],src=root/samples[r["kaynak"]]["dosya"],settings=r["ayarla"])


def reject_cases(fix):
    checks = [
        ("X264",["Profil=high444","Mod=SabitQp","Qp=0"],"hedef boyut",True),
        ("Nvenc",["Ayar=lossless"],"hedef boyut",True),
        ("X265",["Mod=Kayipsiz"],"hedef boyut",True),
        ("HevcNvenc",["Mod=Kayipsiz"],"hedef boyut",True),
        ("HevcNvenc",["Mod=IkiGecis"],"Bu kodlama modu",False),
        ("HevcNvenc",["Ayar=uhq","BKare=2"],"UHQ",False),
        ("X265",["Mod=Kalite","MaksBitHizi=null","Tampon=3000"],"CRF tamponu",False),
        ("X265",["Mod=BitHizi","BitHizi=3000","MaksBitHizi=1000"],"En yüksek bit hızı",False),
        ("HevcNvenc",["Mod=BitHizi","BitHizi=3000","MaksBitHizi=1000"],"En yüksek bit hızı",False),
        ("X265",["BKare=4","IleriBakis=2"],"ileri bakış",False),
        ("HevcNvenc",["Mod=BitHizi","QpMin=42","QpMax=8"],"en büyük QP",False),
        ("Nvenc",["Mod=DegiskenBitHizi","QpMin=42","QpMax=8"],"en büyük QP",False),
        ("X265",["Mod=Kalite","QpMin=42","QpMax=8"],"en büyük QP",False),
    ]
    for i,(codec,opts,reason,limit) in enumerate(checks):
        for src in SOURCES:
            settings=COMMON+[f"Video.Kodlayici={codec}"]+[f"Video.{codec}.{x}" for x in opts]
            if limit: settings.append("Video.HedefMb=1")
            yield dict(id=f"ret-{i+1}-{src}",codec=codec,src=fix/(src+".mkv"),settings=settings,expected=reason)


def valid_pairs(fix,codec):
    definitions = CPU if codec=="X265" else GPU
    fields=[]
    for k,(values, *_) in definitions.items():
        vals=values.split()
        if k=="Mod" and codec=="HevcNvenc": vals=[v for v in vals if v!="IkiGecis"]
        fields.append(Alan(k, vals))
    def valid(t):
        if t.get("Ayar")=="uhq" and t.get("BKare") not in (None,"null","4") and t.get("Mod")!="Kayipsiz":return False
        if codec=="X265" and t.get("Tampon") not in (None,"null") and t.get("MaksBitHizi")=="null" and t.get("Mod")=="Kalite": return False
        return True
    rows,total,missing,_=pairwise(fields,valid,232)
    for i,vals in enumerate(rows):
        path=fix/(SOURCES[i%4]+".mkv")
        args=COMMON+["Video.Kodlayici="+codec]+[f"Video.{codec}.{k}="+("" if v=="~" else v) for k,v in vals.items()]
        yield dict(id=f"{codec}-cift-{i+1:03d}",codec=codec,src=path,settings=args,frames=24,size=[320,240],
                   audio="aac",pix="yuv420p10le" if vals["OnBit"]=="true" else "yuv420p",
                   candidate_pairs=total,uncovered_pairs=missing)


def inspect(smoke,c,folder,ff,fp):
    cmd=[smoke,c["src"],folder,"--profil",c.get("profile","youtube"),"--kodlayici-kontrol"]
    if c.get("external"):cmd+=["--ses",c["external"]]
    for opt in c["settings"]:cmd+=["--ayarla",opt]
    p=subprocess.run(cmd,capture_output=True,encoding="utf-8",errors="replace",timeout=240)
    trace=p.stdout+"\n"+p.stderr
    (folder/"test.log").write_text(trace,"utf-8")
    files=[f for f in folder.iterdir() if f.name!="test.log"]
    if c.get("expected"):
        require(p.returncode!=0 and c["expected"].casefold() in trace.casefold(), "Beklenen ret alınmadı: "+c["expected"])
        require(not files,"Geçersiz ayar çıktı bıraktı")
        return dict(result="rejected",reason=c["expected"])
    if p.returncode:
        message=" | ".join(line for line in trace.splitlines() if line.startswith(("HATA", "Günlük")))
        raise ValueError(message[-700:] or trace[-700:])
    require(len(files)==1 and ".part" not in files[0].name,"Çıktı sayısı veya geçici dosya")
    engine=json.loads(next(line.split("=",1)[1] for line in p.stdout.splitlines() if line.startswith("KODLAYICI_JSON=")))
    require(engine[engine.index("-c:v")+1]==ENCODERS[c["codec"]],"Seçilen kodlayıcı")
    v,*audio=examine(fp,files[0])
    require(v["codec_name"]==("hevc" if c["codec"] in ("X265","HevcNvenc") else "h264"),"Kodlayıcı biçimi")
    n=int(v["nb_read_frames"])
    require(n>0,"Boş görüntü")
    if "frames" in c:
        require(n==c["frames"] and [v["width"],v["height"]]==c["size"],"Görüntü sayısı veya ölçü")
        require(v["pix_fmt"]==c["pix"],f"Piksel biçimi {v['pix_fmt']} beklenen {c['pix']}")
        require(v.get("color_transfer")=="bt709" and v.get("color_space")=="bt709","SDR renk etiketi")
        require(abs(float(v["duration"])-1.001)<0.07,"Görüntü süresi")
        a=c["audio"];require(len(audio)==int(a!="sessiz"),"Ses izi sayısı")
        require(files[0].suffix==(".mov" if a=="pcm" else ".mp4"), "Çıktı kabı")
        if audio:
            s=audio[0];require(s["codec_name"]==("pcm_s24le" if a=="pcm" else "aac"),"Ses biçimi")
            require((s["channels"],int(s["sample_rate"]))==((1,44100) if a=="pcm" else (2,48000)),"Ses özellikleri")
            require(abs(float(s["duration"])-1.001)<0.12,"Ses süresi")
    run(ff,"-v","error","-xerror","-threads","2","-i",files[0],"-map","0:v","-map","0:a?","-f","null","-")
    size=files[0].stat().st_size
    files[0].unlink()
    return dict(result="encoded",frames=n,bytes=size,pix=v["pix_fmt"],size=[v["width"],v["height"]],engine=ENCODERS[c["codec"]],
                audio_streams=[dict(codec=q["codec_name"],rate=int(q["sample_rate"]),channels=q["channels"]) for q in audio if q["codec_type"]=="audio"],
                extension=files[0].suffix,video_duration=float(v.get("duration",0)))


def main():
    ap=argparse.ArgumentParser()
    ap.add_argument("suite",choices=["cpu","gpu-ci","invalid","pairs-x265","pairs-hevc"])
    for arg in ("smoke","fixtures","ci","out"):ap.add_argument("--"+arg,type=Path,required=True)
    a=ap.parse_args();root=a.out.resolve();root.mkdir(parents=True,exist_ok=False)
    smoke=a.smoke.resolve();ff=smoke.parent/"ffmpeg"/"ffmpeg.exe";fp=ff.with_name("ffprobe.exe")
    fix=a.fixtures.resolve()
    cases={"cpu":cpu_cases(fix),"invalid":reject_cases(fix),"gpu-ci":gpu_ci_cases(a.ci.resolve()),
           "pairs-x265":valid_pairs(fix,"X265"),"pairs-hevc":valid_pairs(fix,"HevcNvenc")}[a.suite]
    count=errors=0
    for c in cases:
        folder=root/c["id"];folder.mkdir()
        record={**c,"src":c["src"].name,"external":bool(c.get("external"))}
        try:record.update(inspect(smoke,c,folder,ff,fp))
        except Exception as e:
            record.update(result="review",error=str(e));errors+=1
            print("REVIEW",c["id"],str(e)[:280],flush=True)
        count+=1
        with (root/"results.jsonl").open("a",encoding="utf-8") as f:f.write(json.dumps(record,ensure_ascii=False)+"\n")
        if count%100==0:print(a.suite,count,"review",errors,flush=True)
    print("COMPLETE",a.suite,count,errors,flush=True)
    return int(errors!=0)


if __name__=="__main__":
    raise SystemExit(main())
