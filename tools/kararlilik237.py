"""0.23.7 kaynak zamanı, ana iz, boyut ve SDR regresyonları. Yerel gömülü motorlarla çalışır."""
import argparse
import hashlib
import json
import struct
import subprocess
from fractions import Fraction
from pathlib import Path

from kare_izgarasi import dosya_baslangici, oku, smoke_satiri, zaman_denetimi


def call(*args):
    return subprocess.check_output(list(map(str, args)), stderr=subprocess.PIPE, timeout=180)


def atoms(data):
    pos = 0
    while pos + 8 <= len(data):
        size, tag = struct.unpack_from('>I4s', data, pos)
        head = 8
        if size == 1:
            size = struct.unpack_from('>Q', data, pos + 8)[0]
            head = 16
        size = size or len(data) - pos
        assert head <= size <= len(data) - pos
        yield tag, data[pos + head:pos + size]
        pos += size


def presentation_end(path):
    moov = dict(atoms(path.read_bytes()))[b'moov']
    mv = dict(atoms(moov))[b'mvhd']
    scale = struct.unpack_from('>I', mv, 20 if mv[0] else 12)[0]
    for tag, data in atoms(moov):
        if tag == b'trak':
            track = dict(atoms(data))
            if dict(atoms(track[b'mdia']))[b'hdlr'][8:12] == b'vide':
                tk = track[b'tkhd']
                return Fraction(struct.unpack_from('>Q' if tk[0] else '>I', tk, 28 if tk[0] else 20)[0], scale)
    raise ValueError('Video izi yok')


def times(fp, path):
    j = json.loads(call(fp, '-v', 'error', '-select_streams', 'V:0', '-show_entries',
                        'frame=best_effort_timestamp,duration:stream=time_base', '-of', 'json', path))
    unit = Fraction(j['streams'][0]['time_base'])
    return [(f['best_effort_timestamp'] * unit, f.get('duration', 0) * unit) for f in j['frames']]


def test(args):
    smoke = args.smoke.resolve()
    ff = smoke.parent / 'ffmpeg/ffmpeg.exe'
    fp = ff.with_name('ffprobe.exe')
    root = Path(__file__).resolve().parent / 'kodlayici-ornekleri'
    fixtures = root / 'kararlilik237'
    args.out.mkdir(parents=True, exist_ok=True)
    results, reference = [], {}
    codecs = ['X264', 'X265'] + (['Nvenc', 'HevcNvenc'] if args.gpu else [])

    def one(name, fixture, codec, options=(), external=None, warning=None, profil='youtube', son=False):
        folder = args.out / (name + '-' + codec)
        folder.mkdir(exist_ok=True)
        src = fixtures / fixture  # fixture mutlak yol da olabilir (kodlayici-ornekleri)
        cmd = [smoke, src, folder, '--profil', profil]
        if external:
            cmd += ['--ses', external]
        for opt in ['Video.Kodlayici=' + codec, *options]:
            cmd += ['--ayarla', opt]
        result = subprocess.run(list(map(str, cmd)), capture_output=True, timeout=180)
        log = (result.stdout + result.stderr).decode('utf8', 'replace')
        (folder / 'log.txt').write_text(log, 'utf8')
        row = dict(test=name, codec=codec, source=str(fixture), profil=profil)
        try:
            outputs = sorted((p for p in folder.iterdir() if p.suffix in ('.mov', '.mp4') and '.part.' not in p.name), key=lambda p: p.stat().st_mtime_ns)
            if warning:
                assert result.returncode and not outputs and warning in log and 'KODLAMA_KOMUTU=' not in log, log[-650:]
                row['warning'] = warning
            else:
                assert result.returncode == 0 and outputs, log[-650:]
                out = outputs[-1]
                call(ff, '-v', 'error', '-xerror', '-i', out, '-map', '0:V:0', '-map', '0:a?', '-f', 'null', '-')
                t, u = times(fp, src), times(fp, out)
                # 0.23.9: kaynağın zamanları korunuyorsa her kare kaynağınkiyle (≤ 1/48000 sn); ızgarada kare hızı ızgarasında
                # (kare_izgarasi.zaman_denetimi). Programın KAYNAK_ZAMANI satırı bağımsız eşinkiyle aynı olmalı.
                row['zaman'] = zaman_denetimi(fp, src, codec, [a for a, _ in t], [b for b, _ in u], smoke_satiri(log))
                row.update(frames=len(u), size=out.stat().st_size)
                if codec in ('X265', 'HevcNvenc'):
                    # 0.24.0: x265 kare hızını doğru görmeli (korunan / değişken zamanlarda da): seviye geçerli ve 6.2'yi
                    # aşmaz (yanlış kare hızıyla 8.5 olurdu; Codex'in PC'deki v05_vfr ölçümü: fps 60/1, seviye 3.0).
                    info = json.loads(call(fp, '-v', 'error', '-select_streams', 'V:0', '-show_entries',
                                           'stream=codec_name,codec_tag_string,profile,level', '-of', 'json', out))['streams'][0]
                    row.update(level=info.get('level'), tag=info.get('codec_tag_string'))
                    assert info.get('codec_name') == 'hevc' and 30 <= int(info.get('level') or 0) <= 186, info
                if name.startswith(('gec-', 'son-')) or son:
                    # Çıktının zaman çizgisi kaynağınkinden dosyanın başlangıcı kadar kaymış (FFmpeg'in ts_offset'i).
                    source_end = sum(t[-1]) - dosya_baslangici(oku(fp, src))
                    end = presentation_end(out)
                    row.update(sourceEnd=float(source_end), end=float(end))
                    assert abs(source_end-end) <= Fraction(1,1000), (source_end,end)
                if name.startswith('hedef'):
                    maximum = (1 if name.endswith('sessiz') else 2) * 1000000
                    assert out.stat().st_size <= maximum
                    streams = json.loads(call(fp,'-v','error','-show_streams','-of','json',out))['streams']
                    audio = [s for s in streams if s['codec_type']=='audio']
                    assert (not audio if name.endswith('sessiz') else len(audio)==1 and audio[0]['codec_name']=='pcm_s24le' and abs(float(audio[0]['duration'])-1)<.002)
                if name.startswith('renk-'):
                    pix = call(ff,'-v','error','-i',out,'-map','0:V:0','-threads:v','1','-pix_fmt','yuv444p','-f','rawvideo','-')
                    if name=='renk-akis':
                        reference[codec]=pix
                    else:
                        ref=reference[codec]
                        assert len(pix)==len(ref)
                        diff=sum(abs(a-b) for a,b in zip(pix,ref))/len(ref)
                        row['meanPixelDifference']=round(diff,5)
                        assert diff < 1, diff
                if name=='kapak':
                    assert len(u)==30
                    info=json.loads(call(fp,'-v','error','-select_streams','V:0','-show_streams','-of','json',out))['streams'][0]
                    assert (info['width'],info['height'])==(320,180)
                row['sha256']=hashlib.file_digest(out.open('rb'),'sha256').hexdigest()
            row['ok']=True
        except (AssertionError,ValueError,KeyError,subprocess.SubprocessError) as exc:
            row.update(ok=False,error=str(exc))
        results.append(row)
        print(name,codec,row.get('error','OK'),flush=True)

    for c in codecs:
        for n in ['gec-cfr','gec-vfr']:
            one(n,n+'.mkv',c)
        for n,f in [('son-vfr','vfr-mkv.mkv'),('son-bekle','bekle.mkv')]:
            one(n,f,c,['Ses.Kaynak=Sessiz'])
        for b in (0, 1, 2, 3, 4):
            one('son-seyrek-b'+str(b),'seyrek.mkv',c,['Ses.Kaynak=Sessiz',f'Video.{c}.BKare={b}'])
        one('kapak','kapak-once.mp4',c)
        one('hedef-harici','bir-arti-otuz.mp4',c,['Video.HedefMb=2','Ses.Kodlayici=Wav','Ses.WavBit=Bit24','Ses.Kanal=Stereo','Ses.OrnekHizi=48000'],root/'kararlilik/uzun-ton-5.wav')
        one('hedef-sessiz','bir-arti-300.mp4',c,['Video.HedefMb=1','Ses.Kaynak=Sessiz'])
        for n in ['akis','kare']:
            one('renk-'+n,n+'-renk.mkv',c,['Ses.Kaynak=Sessiz'])
        for trc,mat in [('bt1361e','bt2020nc'),('smpte428','bt709'),('log100','bt2020nc'),('log316','bt2020nc'),('bt709','bt2020c')]:
            warning = mat if mat=='bt2020c' else trc if trc.startswith('log') else None
            one('sdr-'+trc,trc+'-'+mat+'.mp4',c,warning=warning)
    # 0.24.0: TikTok varsayılanı (x265 slow CRF 24, VBV 6000 / 12000, limit-sao; MOV hvc1, AAC 48 kHz). Korunan ve ızgara
    # zamanlar, geç başlayan görüntü, son karenin bitişi; 1/90000 zaman birimli değişken kare hızlı MP4'ler (v05_vfr: iki
    # karesi arasında 1/90000 sn; vfr-30-60: 30 / 60 fps karışık).
    for n, f, o in [('tiktok-gec-cfr', 'gec-cfr.mkv', []), ('tiktok-gec-vfr', 'gec-vfr.mkv', []),
                    ('tiktok-son-vfr', 'vfr-mkv.mkv', ['Ses.Kaynak=Sessiz']), ('tiktok-son-bekle', 'bekle.mkv', ['Ses.Kaynak=Sessiz']),
                    ('tiktok-v05-vfr', root / 'v05_vfr.mp4', []), ('tiktok-vfr-30-60', root / 'vfr-30-60.mp4', [])]:
        one(n, f, 'X265', o, profil='tiktok', son=n.startswith(('tiktok-gec-', 'tiktok-son-')))
    one('kapak','kapak-once.mp4','Kopyala')
    (args.out/'sonuc.json').write_text(json.dumps(results,ensure_ascii=False,indent=2),'utf8')
    return all(r['ok'] for r in results)


if __name__ == '__main__':
    p=argparse.ArgumentParser()
    p.add_argument('--smoke',type=Path,required=True)
    p.add_argument('--out',type=Path,required=True)
    p.add_argument('--gpu',action='store_true')
    raise SystemExit(0 if test(p.parse_args()) else 1)
