"""Kasıtlı sınır birleşimlerini yeniden dener; ilk başarısızlığın kaydını korur."""
import argparse
import json
import time
import sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent))
from dort_kodlayici_dogrula import inspect

def corrections(message, detail):
    words=message.casefold()
    if "Gop Length should be greater" in detail or "gop length" in words:
        return ["AnahtarKare.Birim=Kare","AnahtarKare.EnBuyuk=60","AnahtarKare.EnKucuk=1"]
    if "Weighted Prediction not supported with B-frames" in detail or "ağırlıklı tahmini b-karelerle" in words:
        return ["Video.Nvenc.AgirlikliTahmin=false"]
    if "seviyesini" in words or "düzey" in words:
        return ["Video.Nvenc.Seviye=auto"]
    if "dpb" in words:
        return ["Video.Nvenc.Ref=3","Video.Nvenc.BRefModu=disabled"]
    if "bit hızı" in words or "bitrate" in words or "bit rate" in words:
        return ["Video.Nvenc.BitHizi=4000","Video.Nvenc.MaksBitHizi=6000","Video.Nvenc.Tampon=8000"]
    return []

def main():
    ap=argparse.ArgumentParser()
    for k in ("lab","smoke","ci"): ap.add_argument("--"+k,type=Path,required=True)
    a=ap.parse_args(); root=a.lab.resolve(); suite=root/"gpu-ci"
    dest=root/"ret-tekrar";dest.mkdir(exist_ok=False)
    smoke=a.smoke.resolve(); ff=smoke.parent/"ffmpeg"/"ffmpeg.exe"; fp=ff.with_name("ffprobe.exe")
    verified=set()
    while True:
        rows=[json.loads(line) for line in (suite/"results.jsonl").read_text("utf-8").splitlines() if line.endswith("}")]
        for row in rows:
            if row["result"]!="review" or row["id"] in verified: continue
            verified.add(row["id"])
            c=dict(row,src=a.ci.resolve()/row["src"]);trace=[]
            bad=list(q.name for q in (suite/row["id"]).iterdir() if q.name!="test.log")
            message=row["error"];applied=set();detail=""
            if "Günlük: " in message:
                log=Path(message.split("Günlük: ",1)[1])
                if log.exists(): detail=log.read_text("utf-8-sig",errors="replace")
            initial_detail=next((x.split("failed:")[-1].strip() for x in detail.splitlines() if "InitializeEncoder failed:" in x),"")
            outcome="needs_review"
            for n in range(7):
                opts=[s for s in corrections(message, detail) if s not in applied]
                if not opts: break
                applied.update(opts);c["settings"]=c["settings"]+opts
                folder=dest/(row["id"]+f"-{n+1}");folder.mkdir()
                try:
                    ret=inspect(smoke,c,folder,ff,fp);trace.append(dict(settings=opts,**ret))
                    outcome="recovered";break
                except Exception as e:
                    message=str(e);trace.append(dict(settings=opts,error=message))
                    log=Path(message.split("Günlük: ",1)[1]) if "Günlük: " in message else None
                    detail=log.read_text("utf-8-sig",errors="replace") if log and log.is_file() else ""
            result=dict(id=row["id"],first_error=row["error"],hardware_reason=initial_detail,residue=bad,steps=trace,result=outcome)
            with (dest/"results.jsonl").open("a",encoding="utf-8") as f: f.write(json.dumps(result,ensure_ascii=False)+"\n")
            if outcome!="recovered" or bad:print("REVIEW",row["id"],message,flush=True)
        if len(rows)==266: break
        time.sleep(4)
    print("Recovery checked",len(verified),flush=True)
if __name__=="__main__":main()
