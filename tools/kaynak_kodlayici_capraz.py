"""Arşivdeki her deneme kaynağını dört kodlayıcı ve HEVC'nin iki derinliğiyle açar."""
import argparse
import itertools
import json
import sys
from pathlib import Path

sys.path.insert(0,str(Path(__file__).resolve().parent))
from dort_kodlayici_dogrula import inspect, COMMON
from medya_capraz import examine, require


def main():
    cli=argparse.ArgumentParser()
    for key in ("smoke","ci","out"):cli.add_argument("--"+key,required=True,type=Path)
    args=cli.parse_args()
    smoke=args.smoke.resolve();ff=smoke.parent/"ffmpeg"/"ffmpeg.exe";fp=ff.with_name("ffprobe.exe")
    root=args.out.resolve();root.mkdir(exist_ok=False)
    srcroot=args.ci.resolve(); manifest=json.loads((srcroot/"manifest.json").read_text("utf8"))
    count=errors=0
    for i, item in enumerate(manifest):
        src=srcroot/item["dosya"];streams=examine(fp,src)
        v=next(s for s in streams if s["codec_type"]=="video")
        audio_source=bool(item["harici"]) or any(s["codec_type"]=="audio" for s in streams)
        for n,(codec,depth) in enumerate((("X264",8),("Nvenc",8),("X265",8),("X265",10),("HevcNvenc",8),("HevcNvenc",10))):
            opts=COMMON+["Video.Kodlayici="+codec,"Video.X264.OnAyar=veryfast","Video.X264.Profil=high",
                         "Video.X265.OnAyar=veryfast","Video.X265.IsParcacigi=2",
                         "Video.Nvenc.Ayar=hq","Video.Nvenc.Profil=high","Video.Nvenc.Seviye=auto",
                         "Video.Nvenc.GpuCozme="+str((i+n)%2==1),"Video.Hevc10Bit="+str(depth==10)]
            wav=(i+n)%3==1
            opts+=["Ses.Kodlayici="+("Wav" if wav else "FdkAac"),"Ses.WavBit=Bit24",
                   "Ses.Kanal="+("Mono" if wav else "Stereo"),"Ses.OrnekHizi="+("44100" if wav else "48000"),
                   "Ses.Esitleme="+str((i+n)%5==0),"Ses.Sinirlayici="+str((i+n)%4==0)]
            tag=f"{item['ad']}-{codec}-{depth}";folder=root/tag;folder.mkdir()
            case=dict(id=tag,codec=codec,src=src,settings=opts,external=srcroot/item["harici"] if item["harici"] else None)
            row=dict(id=tag,codec=codec,depth=depth,sample=item["ad"],settings=opts)
            try:
                # inspect dosyanın tamamını iki akışla çözer ve kanıt için akış bilgilerini döndürür.
                ret=inspect(smoke,case,folder,ff,fp)
                row.update(ret)
                require(ret["pix"]==("yuv420p10le" if depth==10 else "yuv420p"),"Piksel biçimi")
                require(len(ret["audio_streams"])==int(audio_source),"Ses izi sayısı")
                if audio_source:
                    a=ret["audio_streams"][0]
                    require(a==(dict(codec="pcm_s24le",rate=44100,channels=1) if wav else dict(codec="aac",rate=48000,channels=2)),"Ses özellikleri")
                require(ret["extension"]==(".mov" if wav and audio_source else ".mp4"),"Çıktı kabı")
                if item["ad"]!="v05":
                    require(ret["frames"]==int(v["nb_read_frames"]),"Kaynakla aynı kare sayısı")
                elif "duration" in v:
                    require(abs(ret["video_duration"]-float(v["duration"]))<0.12,"VFR süre farkı")
            except Exception as e:
                row.update(result="review",error=str(e));errors+=1;print("REVIEW",tag,e,flush=True)
            count+=1
            with (root/"results.jsonl").open("a",encoding="utf-8") as f:f.write(json.dumps(row,ensure_ascii=False)+"\n")
    print("COMPLETE",count,errors,flush=True)

if __name__=="__main__":main()
