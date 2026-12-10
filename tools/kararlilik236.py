"""0.23.6 öncesinde ölçülen on kusuru ve geniş gamutlu SDR çıktısını denetler."""
import argparse
import array
import hashlib
import json
import shutil
import struct
import subprocess
import tempfile
from fractions import Fraction
from pathlib import Path

parser = argparse.ArgumentParser()
parser.add_argument('--smoke', type=Path, required=True)
parser.add_argument('--out', type=Path, required=True)
parser.add_argument('--gpu', action='store_true')
parser.add_argument('--rtx-kayit', type=Path, help='Aynı senaryoları fiziksel RTX çıktıları üzerinde tekrar ölç')
options = parser.parse_args()
app = options.smoke.resolve()
out = options.out.resolve()
out.mkdir(exist_ok=True, parents=True)
fixtures = Path(__file__).resolve().parent / 'kodlayici-ornekleri'
samples = fixtures / 'kararlilik'
ff = app.parent / 'ffmpeg/ffmpeg.exe'
fp = ff.with_name('ffprobe.exe')
base = ['Video.BoyutSecimi=kaynak', 'Video.KareHiziSecimi=kaynak', 'Video.Kap=Mp4',
        'Video.HedefMb=0', 'Video.Nvenc.Seviye=', 'Video.X264.Seviye=', 'Video.Hevc10Bit=false',
        'Ses.Kaynak=VideonunSesi', 'Ses.Kodlayici=FdkAac', 'Ses.Kanal=Stereo',
        'Ses.OrnekHizi=48000', 'Ses.Esitleme=false', 'Ses.Sinirlayici=false']
pcm = ['Video.Kap=Mov', 'Ses.Kodlayici=Wav', 'Ses.WavBit=Bit24']
rows = []
recorded = {}
if options.rtx_kayit:
    recorded = {(r['test'], r['codec']): r for r in json.loads(
        (options.rtx_kayit / 'sonuc.json').read_text(encoding='utf8')) if r.get('sha256')}


def run(*args):
    return subprocess.run(list(map(str, args)), capture_output=True, timeout=180)


def read(*args):
    p = run(*args)
    if p.returncode:
        raise RuntimeError(p.stderr.decode('utf8', 'replace')[-600:])
    return p.stdout


def stream(p, kind):
    return json.loads(read(fp, '-v', 'error', '-select_streams', kind + ':0', '-show_streams', '-of', 'json', p))['streams'][0]


def pts(p):
    j = json.loads(read(fp, '-v', 'error', '-select_streams', 'v:0', '-show_entries',
                        'frame=best_effort_timestamp:stream=time_base', '-of', 'json', p))
    return [int(v['best_effort_timestamp']) * Fraction(j['streams'][0]['time_base']) for v in j['frames']]


def boxes(data):
    pos = 0
    while pos + 8 <= len(data):
        n, tag = struct.unpack_from('>I4s', data, pos)
        header = 8
        if n == 1:
            n, = struct.unpack_from('>Q', data, pos + 8)
            header = 16
        if n == 0:
            n = len(data) - pos
        assert header <= n <= len(data) - pos
        yield tag, data[pos + header:pos + n]
        pos += n


def track_end(p):
    movie = dict(boxes(p.read_bytes()))[b'moov']
    mv = dict(boxes(movie))[b'mvhd']
    scale, = struct.unpack_from('>I', mv, 20 if mv[0] else 12)
    for kind, data in boxes(movie):
        if kind == b'trak':
            track = dict(boxes(data))
            if dict(boxes(track[b'mdia']))[b'hdlr'][8:12] == b'vide':
                h = track[b'tkhd']
                return Fraction(struct.unpack_from('>Q' if h[0] else '>I', h, 28 if h[0] else 20)[0], scale)
    raise ValueError('Video izi yok')


def check(name, codec, source, settings, verify, *, external=None, command=False, conflict=False):
    if options.rtx_kayit and (codec not in ('Nvenc', 'HevcNvenc') or command or conflict):
        return
    folder = out / (name + '-' + codec)
    folder.mkdir(exist_ok=True)
    cmd = [app, source, folder, '--profil', 'youtube']
    if external:
        cmd.extend(['--ses', external])
    for opt in ['Video.Kodlayici=' + codec] + ([] if name.startswith('07-') else base) + settings:
        cmd.extend(['--ayarla', opt])
    if command:
        cmd.extend(['--sadece-komut', '--kodlayici-kontrol'])
    row = dict(test=name, codec=codec)
    try:
        if not options.rtx_kayit:
            p = run(*cmd)
            log = (p.stdout + p.stderr).decode('utf8', 'replace')
            (folder / 'test.log').write_text(log, encoding='utf8')
        if conflict:
            assert p.returncode != 0 and 'birlikte kullanılamaz' in log and not list(folder.glob('*.mp4')), log[-500:]
            result = 'başlamadan uyarı'
        elif command:
            assert p.returncode == 0, log[-500:]
            cmdline = json.loads(next(s.split('=', 1)[1] for s in log.splitlines() if s.startswith('KODLAYICI_JSON=')))
            result = verify(cmdline)
        else:
            if options.rtx_kayit:
                proof = recorded[name, codec]
                file = options.rtx_kayit / proof['file']
                equal(hashlib.sha256(file.read_bytes()).hexdigest(), proof['sha256'])
            else:
                assert p.returncode == 0, log[-750:]
                files = [f for f in folder.iterdir() if f.suffix.lower() in ('.mov', '.mp4')]
                assert len(files) == 1, files
                file = files[0]
            errors = run(ff, '-nostdin', '-v', 'error', '-xerror', '-err_detect', 'explode', '-i', file, '-map', '0:v:0',
                         '-map', '0:a?', '-fps_mode:v', 'passthrough', '-enc_time_base:v', 'demux', '-f', 'null', '-')
            assert not errors.returncode and not errors.stderr.strip(), errors.stderr
            result = verify(file)
            if codec in ('Nvenc', 'HevcNvenc'):
                row.update(file=str(file.relative_to(options.rtx_kayit or out)), sha256=hashlib.sha256(file.read_bytes()).hexdigest())
        row.update(ok=True, observed=result)
    except Exception as e:
        row.update(ok=False, error=str(e))
    rows.append(row)
    print(name, codec, row.get('observed', row.get('error')), flush=True)


def equal(actual, expected):
    assert actual == expected, (actual, expected)
    return actual


def near(actual, expected, tolerance):
    assert abs(actual - expected) <= tolerance, (float(actual), float(expected), tolerance)
    return float(actual)


def tone(p):
    samples = array.array('f')
    samples.frombytes(read(ff, '-v', 'error', '-i', p, '-map', '0:a:0', '-ar', '48000', '-ac', '1', '-f', 'f32le', '-'))
    first = next(i for i, x in enumerate(samples) if abs(x) > .025)
    return float(stream(p, 'a')['start_time']) + first / 48000


def geometry(p, expected):
    frame = read(ff, '-v', 'error', '-i', p, '-frames:v', '1', '-pix_fmt', 'gray', '-threads:v', '1', '-f', 'rawvideo', '-')
    assert len(frame) == 640 * 360
    for y in (0, 180, 359):
        active = [i for i, v in enumerate(frame[640*y:640*(y+1)]) if v > 135]
        equal((min(active), max(active) + 1), expected)
    return expected


def color(p, expected):
    frame = read(ff, '-v', 'error', '-i', p, '-frames:v', '1', '-pix_fmt', 'yuv420p', '-threads:v', '1', '-f', 'rawvideo', '-')
    value = [frame[n] for n in (0, 320*240, 320*240*5//4)]
    assert all(abs(a-b) <= 1 for a, b in zip(value, expected)), (value, expected)
    v = stream(p, 'v')
    equal([v[k] for k in ('color_space', 'color_primaries', 'color_transfer', 'color_range')], ['bt709']*3 + ['tv'])
    return value


def timing(p, src):
    equal(len(pts(p)), len(pts(src)))
    assert pts(p) == pts(src), 'Kare başlangıçları farklı'
    return near(track_end(p), track_end(src), 0.000001)


def audio_end(p, src):
    near(track_end(p), track_end(src), .000001)
    a = stream(p, 'a')
    return near(float(a['start_time']) + float(a['duration']), track_end(src), 1/48000)


def nv_level(x):
    equal('-level:v' in x, False)
    return 'otomatik seviye'


def low_gop(x):
    g = int(x[x.index('-g')+1])
    b = int(x[x.index('-bf')+1]) if '-bf' in x else 4
    assert g > b, (g,b)
    return g


encoders = ['Nvenc', 'HevcNvenc'] if options.rtx_kayit else ['X264', 'X265'] + (['Nvenc', 'HevcNvenc'] if options.gpu else [])
with tempfile.TemporaryDirectory(prefix='relios-isimsiniri-') as temp:
    long_source = Path(temp) / ('k'*235 + '.mp4')
    shutil.copyfile(fixtures / 'v01_h264_320x180_30.mp4', long_source)
    for c in encoders:
        hevc = c in ('X265', 'HevcNvenc')
        for bits in ([8, 10] if hevc else [8]):
            check('01-baslangic-'+str(bits), c, samples/'goruntu-500ms-gec.mov', pcm + ['Video.Hevc10Bit='+str(bits == 10)],
                  lambda p: near(float(stream(p,'v')['start_time']) - float(stream(p,'a')['start_time']), .5, .0001))
        check('02-eksi-gecikme', c, samples/'ses-olay-0.5.mov', pcm + ['Ses.Gecikme=-250'], lambda p: near(tone(p), .65, .0001))
        for sample in ('B0.mp4', 'B3.mp4', 'B3-rtx.mp4', 'goruntu-500ms-gec.mov'):
            src = samples/sample
            check('03-harici-'+src.stem, c, src, pcm, lambda p: audio_end(p,src), external=samples/'uzun-ton-5.wav')
        for sample in ('B0.mp4','B3.mp4','B3-rtx.mp4'):
            src = samples/sample
            for b in ([0,3] if hevc else [None]):
                field = 'X265' if c == 'X265' else 'HevcNvenc'
                settings = ['Ses.Kaynak=Sessiz'] + ([f'Video.{field}.BKare={b}'] if b is not None else [])
                check('04-son-'+src.stem+'-'+str(b), c, src, settings, lambda p: timing(p,src))
        for name, bounds in [('anamorfik',(0,640)),('kare-piksel',(80,560))]:
            check('05-geometri-'+name,c,samples/('beyaz-'+name+'.mp4'), ['Video.Oran=KenarEkle','Video.BoyutSecimi=640x360'],lambda p: geometry(p,bounds))
        if c == 'Nvenc':
            for mb in (0,2):
                check('06-seviye-'+str(mb), c, samples/'B0.mp4', ['Video.Nvenc.Seviye=kaynak',f'Video.HedefMb={mb}'], lambda p: equal(len(pts(p)),108))
        for fps in (1,2):
            check('07-gop-'+str(fps), c, samples/f'd{fps}.mp4', [], lambda p: equal(len(pts(p)),len(pts(samples/f'd{fps}.mp4'))))
        for n in (1,2,3):
            check('08-kisa-'+str(n),c,samples/f'kisa120-{n}.mp4',['Video.KareHiziSecimi=24'],lambda p: equal(len(pts(p)),1))
        check('09-uzun-ad',c,long_source,[],lambda p: equal(len(p.name),247))
        for name, value in [('2020',[110,132,167]),('P3',[111,131,158]),('709',[111,131,152])]:
            check('11-SDR-'+name,c,samples/f'genis-renk-{name}.mp4',[],lambda p: color(p,value))
for sample in ('B0.mp4','B3.mp4','B3-rtx.mp4'):
    src = samples/sample
    check('04-son-'+src.stem,'Kopyala',src,['Ses.Kaynak=Sessiz'],lambda p: timing(p,src))
for c, value in [('X264','vbv-maxrate=8000:vbv-bufsize=8000:bitrate=8000'),('Nvenc','-rc constqp -qp 18'),
                 ('Nvenc','-rc:v constqp -qp:v 0'),('Nvenc','-maxrate 8M -b:v 8M')]:
    check('10-hedef-'+str(len(rows)),c,fixtures/'hedef-12sn.mkv',['Video.HedefMb=2',f'Video.{c}.EkParametreler={value}'],None,conflict=True)
if not options.gpu and not options.rtx_kayit:
    check('06-komut','Nvenc',samples/'B0.mp4',['Video.Nvenc.Seviye=kaynak'],nv_level,command=True)
    for c in ('Nvenc','HevcNvenc'):
        check('07-komut',c,samples/'d1.mp4',[],low_gop,command=True)
(out / 'sonuc.json').write_text(json.dumps(rows, ensure_ascii=False, indent=2), encoding='utf8')
print(sum(r['ok'] for r in rows), '/', len(rows))
raise SystemExit(1 if any(not r['ok'] for r in rows) else 0)
