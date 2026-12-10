"""Re-measure the synthetic physical RTX output on a second Windows machine."""
import argparse,hashlib,json
from pathlib import Path
from fractions import Fraction
from kararlilik237 import call,times,presentation_end

def main():
    parser=argparse.ArgumentParser()
    parser.add_argument('folder',type=Path)
    parser.add_argument('bin',type=Path)
    parser.add_argument('out',type=Path)
    a=parser.parse_args()
    ff,fp=a.bin/'ffmpeg.exe',a.bin/'ffprobe.exe'
    ref=Path(__file__).resolve().parent/'kodlayici-ornekleri/kararlilik237'
    rows=[]
    files=json.loads((a.folder/'manifest.json').read_text('utf8'))
    references={}
    for item in files:
        src=ref/item['source']
        out=a.folder/item['file']
        row=dict(test=item['test'],codec=item['codec'])
        try:
            with out.open('rb') as f:assert hashlib.file_digest(f,'sha256').hexdigest()==item['sha256']
            call(ff,'-v','error','-xerror','-i',out,'-map','0:V:0','-map','0:a?','-f','null','-')
            v=times(fp,out);s=times(fp,src)
            assert len(v)==len(s) and all(abs(x[0]-y[0])<=Fraction(1,48000) for x,y in zip(v,s))
            name=item['test']
            if name.startswith(('gec-','son-')):
                assert abs(presentation_end(out)-sum(s[-1]))<=Fraction(1,1000)
            streams=json.loads(call(fp,'-v','error','-show_streams','-of','json',out))['streams']
            video=next(x for x in streams if x['codec_type']=='video')
            audio=[x for x in streams if x['codec_type']=='audio']
            assert video['codec_name']==('h264' if item['codec']=='Nvenc' else 'hevc')
            if name=='kapak':assert (video['width'],video['height'],len(v))==(320,180,30)
            if name=='hedef-harici':assert out.stat().st_size<=2000000 and audio[0]['codec_name']=='pcm_s24le' and abs(float(audio[0]['duration'])-1)<.002
            if name=='hedef-sessiz':assert out.stat().st_size<=1000000 and not audio
            if name.startswith('renk-'):
                pix=call(ff,'-v','error','-i',out,'-map','0:V:0','-pix_fmt','yuv444p','-threads:v','1','-f','rawvideo','-')
                if name=='renk-akis':references[item['codec']]=pix
                else:assert pix==references[item['codec']]
            if name.startswith('sdr-'):assert video['color_primaries']=='bt709' and video['color_transfer']=='bt709'
            row.update(ok=True,frames=len(v),bytes=out.stat().st_size)
        except Exception as exc:
            row.update(ok=False,error=str(exc))
        rows.append(row)
    a.out.parent.mkdir(parents=True,exist_ok=True)
    a.out.write_text(json.dumps(rows,indent=2),'utf8')
    print(sum(r['ok'] for r in rows),'/',len(rows))
    return len(rows)==22 and all(r['ok'] for r in rows)
if __name__=='__main__':raise SystemExit(0 if main() else 1)
