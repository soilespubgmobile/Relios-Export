"""Render archived 0.23.7 failures with the application and its bundled, network-disabled engines."""
import argparse
import hashlib
import json
import math
import subprocess
from array import array
from fractions import Fraction
from pathlib import Path

from kararlilik237 import times
from kare_izgarasi import smoke_satiri, zaman_denetimi

TOOLS = Path(__file__).resolve().parent
BASE = TOOLS / 'kodlayici-ornekleri/v01_h264_320x180_30.mp4'


def run(*args):
    result = subprocess.run(list(map(str, args)), capture_output=True, timeout=180)
    if result.returncode:
        log = (result.stdout + result.stderr).decode('utf8', 'replace')
        details = [line for line in log.splitlines() if 'NVENC bu kadar küçük' in line]
        raise RuntimeError('\n'.join(details[:1]) + log[-1600:])
    return result.stdout


def verify_color(ff, src, out):
    def planes(path):
        return run(ff, '-v', 'error', '-i', path, '-frames:v', '1', '-pix_fmt', 'yuv420p', '-f', 'rawvideo', '-')

    raw, actual = planes(src), planes(out)
    n = 256 * 256
    assert len(raw) == len(actual) == n * 3 // 2
    error = 0
    for i, y in enumerate(raw[:n]):
        c = (i // 512) * 128 + i % 256 // 2
        cg, co = raw[n+c]-128, raw[n+n//4+c]-128
        r, g, b = [min(255, max(0, v)) for v in (y-cg+co, y+cg, y-cg-co)]
        expected = 16 + 219/255 * (.2126*r + .7152*g + .0722*b)
        error += abs(actual[i]-expected)
    assert error/n < 3, error/n
    return round(error/n, 4)


def verify_audio(ff, external, out, seconds):
    def pcm(path):
        samples = array('h')
        samples.frombytes(run(ff, '-v', 'error', '-i', path, '-map', '0:a:0', '-af', 'asetpts=PTS-STARTPTS',
                              '-t', str(float(seconds)), '-ar', '16000', '-ac', '1', '-f', 's16le', '-'))
        return samples
    a, b = pcm(external), pcm(out)
    assert len(a) == len(b) == round(seconds * 16000)
    correlation = sum(x*y for x, y in zip(a,b)) / math.sqrt(sum(x*x for x in a)*sum(y*y for y in b))
    assert correlation > .99, correlation
    return {'samples_16k':len(b), 'correlation':round(correlation, 7)}


def main(args):
    src_dir, dest, smoke = args.sources.resolve(), args.out.resolve(), args.smoke.resolve()
    dest.mkdir(parents=True, exist_ok=True)
    ff = smoke.parent/'ffmpeg/ffmpeg.exe'
    fp = ff.with_name('ffprobe.exe')
    for name, spec in json.loads((TOOLS/'kararlilik238-kaynaklar.json').read_text()).items():
        assert hashlib.sha256((src_dir/name).read_bytes()).hexdigest() == spec['sha256'], name

    def remux(codec, original, ext, audio):
        dst = dest/(codec+ext)
        inputs = ['-i', BASE, '-map', '0:V:0', '-map', '1:a:0', '-t', '0.6'] if audio else ['-map','0:V:0','-an']
        run(ff,'-v','error','-y','-i',src_dir/original,*inputs,'-c','copy','-strict','-2',dst)
        return dst

    dpx = remux('dpx','dpx.dpx','.mkv',True)
    vvc = remux('vvc','vvc.vvc','.mp4',False)
    sources = [
        ('DXV3', src_dir/'dxv.mov', (256,256), False),
        ('DVCPRO-HD', src_dir/'dvcpro.mov', (1248,702), False),
        ('H263I', remux('h263i','h263i.avi','.mkv',True), (260,180), False),
        ('MetaSound', BASE, (320,180), False),
        ('DPX', dpx, (640,360), True),
        ('VVC', vvc, (640,360), True),
        ('DPX-source', dpx, (130,130), False),
    ]
    rows = []
    for name, src, geometry, resize in sources:
        source_times = times(fp,src)
        for codec in ['X264','X265'] + (['Nvenc','HevcNvenc'] if args.gpu else []):
            row = dict(source=name, encoder=codec, ok=False)
            path = dest/(name+'-'+codec)
            path.mkdir(exist_ok=True)
            cmd = [smoke,src,path,'--profil','youtube']
            options = ['Video.Kodlayici='+codec, 'Ses.Esitleme=false','Ses.Sinirlayici=false','Ses.Kodlayici=Wav','Ses.Kanal=Stereo']
            if resize:
                options += ['Video.Cozunurluk=Hedef','Video.Genislik=640','Video.Yukseklik=360','Video.Oran=OrtadanKirp']
            if name == 'MetaSound':
                cmd += ['--ses',src_dir/'metasound.asf']
            for option in options:
                cmd += ['--ayarla',option]
            try:
                log = run(*cmd)
                (path/'render.log').write_bytes(log)
                out = max((p for p in path.iterdir() if p.suffix in ('.mov','.mp4') and '.part.' not in p.name),key=lambda p:p.stat().st_mtime_ns)
                run(ff,'-v','error','-xerror','-i',out,'-map','0:V:0','-map','0:a?','-f','null','-')
                decoded = times(fp,out)
                # 0.23.9: kaynağın zamanları korunuyorsa her kare kaynağınkiyle (≤ 1/48000 sn); ızgarada kare hızı ızgarasında
                # (kare_izgarasi.zaman_denetimi). Programın KAYNAK_ZAMANI satırı bağımsız eşinkiyle aynı olmalı.
                row['zaman'] = zaman_denetimi(fp, src, codec, [t for t, _ in source_times], [t for t, _ in decoded],
                                              smoke_satiri(log.decode('utf8', 'replace')))
                stream = json.loads(run(fp,'-v','error','-select_streams','V:0','-show_streams','-of','json',out))['streams'][0]
                assert (stream['width'],stream['height']) == geometry and stream['sample_aspect_ratio']=='1:1'
                assert stream['codec_name']==('h264' if codec in ('X264','Nvenc') else 'hevc')
                if name == 'DXV3':
                    assert stream['color_space']=='bt709' and stream['color_range']=='tv'
                    row['mean_luma_error_8bit']=verify_color(ff,src,out)
                if name == 'MetaSound':
                    row.update(verify_audio(ff,src_dir/'metasound.asf',out,sum(source_times[-1])))
                row.update(ok=True,frames=len(decoded),dimensions=list(geometry),sha256=hashlib.sha256(out.read_bytes()).hexdigest())
            except Exception as exc:
                if (name == 'DPX-source' and codec == 'Nvenc' and 'NVENC bu kadar küçük' in str(exc)
                        and not any(p.suffix in ('.mov', '.mp4') for p in path.iterdir())):
                    row.update(ok=True, supported=False, warning='NVENC minimum frame dimension')
                else:
                    row['error'] = repr(exc)
            rows.append(row)
            print(name,codec,row.get('error','OK'),flush=True)
    (dest/'sonuc.json').write_text(json.dumps(rows,ensure_ascii=False,indent=2),'utf8')
    return int(any(not r['ok'] for r in rows))


if __name__ == '__main__':
    parser=argparse.ArgumentParser()
    for name in ('smoke','sources','out'):
        parser.add_argument('--'+name,type=Path,required=True)
    parser.add_argument('--gpu',action='store_true')
    raise SystemExit(main(parser.parse_args()))
