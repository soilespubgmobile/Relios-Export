"""Gerçek dışa aktarma ve bağımsız komut beklentileri. NVIDIA donanımı için --gpu."""
import argparse
import json
import subprocess
import tempfile
from pathlib import Path

# Seçimde tek alan değiştirilir. Etkinleşmesi başka bir ayara bağlıysa o ayar da verilir.
# ':' kodlayıcının parametre sözlüğünü, '-' doğrudan FFmpeg seçeneğini gösterir.
BOS_BOOL = 'null true false'
CPU = {
    'OnAyar': ('ultrafast superfast veryfast faster fast medium slow slower veryslow placebo', '-preset'),
    'Ayar': ('~ grain animation fastdecode zerolatency psnr ssim', '-tune'),
    'Mod': ('Kalite SabitQp BitHizi IkiGecis Cbr Kayipsiz', 'mod'),
    'OnBit': ('false true', 'derinlik'), 'Kalite': ('18 31', '-crf'),
    'Qp': ('0 27', '-qp', 'Mod=SabitQp'), 'BitHizi': ('800 1500', '-b:v/k', 'Mod=BitHizi'),
    'MaksBitHizi': ('null 3000', '-maxrate/k'), 'Tampon': ('null 4000', '-bufsize/k', 'Mod=BitHizi'),
    'BKare': ('null 2', ':bframes'), 'IleriBakis': ('null 12', ':rc-lookahead'),
    'UyarlamaliB': ('null 0 1 2', ':b-adapt'), 'BPiramit': (BOS_BOOL, ':b-pyramid'),
    'AgirlikliP': (BOS_BOOL, ':weightp'), 'AgirlikliB': (BOS_BOOL, ':weightb'),
    'QpMin': ('null 8', ':qpmin'), 'QpMax': ('null 45', ':qpmax'),
    'CbQpOfseti': ('null -2', ':cbqpoffs'), 'CrQpOfseti': ('null 2', ':crqpoffs'),
    'Referans': ('null 3', ':ref'), 'Hareket': ('~ dia hex umh star sea full', ':me'),
    'AltPiksel': ('null 3', ':subme'), 'AramaAraligi': ('null 32', ':merange'),
    'Rd': ('null 4', ':rd'), 'AqModu': ('null 3', ':aq-mode'), 'AqGucu': ('null 1.5', ':aq-strength'),
    'PsyRd': ('null 1.5', ':psy-rd'), 'PsyRdoq': ('null 2', ':psy-rdoq', 'Rdoq=2'),
    'Rdoq': ('null 2', ':rdoq-level'), 'Deblock': (BOS_BOOL, ':deblock'),
    'DeblockTc': ('null -2', ':deblock/tc'), 'DeblockBeta': ('null 2', ':deblock/beta'),
    'Sao': (BOS_BOOL, ':sao'), 'LimitSao': (BOS_BOOL, ':limit-sao'),
    'CuTree': (BOS_BOOL, ':cutree'), 'Wpp': (BOS_BOOL, ':wpp'),
    'IsParcacigi': ('null 2', ':frame-threads'), 'Ctu': ('null 16 32 64', ':ctu'),
}
GPU = {
    'OnAyar': ('p1 p2 p3 p4 p5 p6 p7', '-preset'), 'Ayar': ('hq uhq ll ull', '-tune'),
    'Mod': ('Kalite SabitQp BitHizi Cbr Kayipsiz IkiGecis', 'mod'),
    'OnBit': ('false true', 'derinlik'), 'Kalite': ('18 31', '-cq'),
    'Qp': ('0 27', '-qp', 'Mod=SabitQp'), 'BitHizi': ('800 1500', '-b:v/k', 'Mod=BitHizi'),
    'MaksBitHizi': ('null 3000', '-maxrate/k'), 'Tampon': ('null 4000', '-bufsize/k', 'Mod=BitHizi'),
    'BKare': ('null 2', '-bf'), 'IleriBakis': ('null 12', '-rc-lookahead'),
    'QpMin': ('null 8', '-qmin', 'Mod=BitHizi'), 'QpMax': ('null 45', '-qmax', 'Mod=BitHizi'),
    'CbQpOfseti': ('null -2', '-qp_cb_offset'), 'CrQpOfseti': ('null 2', '-qp_cr_offset'),
    'CokGecis': ('disabled qres fullres', '-multipass'),
    'IleriBakisSeviyesi': ('null 0 1 2 3', '-lookahead_level', 'IleriBakis=16'),
    'UzamsalAq': ('false true', '-spatial-aq/acik'), 'ZamansalAq': ('false true', '-temporal-aq/acik'),
    'AqGucu': ('1 15', '-aq-strength', 'UzamsalAq=true'), 'Referans': ('null 3', '-refs'),
    'BRef': ('~ disabled middle each', '-b_ref_mode', 'BKare=3'),
    'UyarlamaliB': ('true false', '-b_adapt/kapali', 'IleriBakis=16'),
    'Duzey': ('auto 3 3.1 4 4.1 5 5.1 5.2 6 6.1 6.2', '-level'),
    'Katman': ('main high', '-tier', 'Duzey=5'), 'SikiGop': ('false true', '-strict_gop/acik'),
}
X264 = {'CrfTavani': ('null 32', ':crf-max', 'Mod=Crf Crf=18 VbvMaks=3000 VbvTampon=6000'),
        'DilimBayt': ('null 1600', ':slice-max-size')}
NVENC = {
    'IleriBakisSeviyesi': ('null 0 1 2 3', '-lookahead_level', 'IleriBakis=16'),
    'QpMin': ('null 8', '-qmin', 'Mod=DegiskenBitHizi'), 'QpMax': ('null 45', '-qmax', 'Mod=DegiskenBitHizi'),
    'CbQpOfseti': ('null -2', '-qp_cb_offset'), 'CrQpOfseti': ('null 2', '-qp_cr_offset'),
    'SikiGop': ('true false', '-strict_gop/acik', 'Mod=DegiskenBitHizi'),
}
LISTELER = {
    'X264OnAyarlar': 'Video.X265.OnAyar', 'NvencOnAyarlar': 'Video.HevcNvenc.OnAyar',
    'CokGecisler': 'Video.HevcNvenc.CokGecis',
    'X265Modlari': 'Video.X265.Mod', 'HevcNvencModlari': 'Video.HevcNvenc.Mod',
    'X265Tune': 'Video.X265.Ayar', 'HevcNvencTune': 'Video.HevcNvenc.Ayar',
    'HevcHareket': 'Video.X265.Hareket', 'HevcCtu': 'Video.X265.Ctu',
    'HevcBRef': 'Video.HevcNvenc.BRef', 'HevcKatman': 'Video.HevcNvenc.Katman',
    'HevcSeviye': 'Video.HevcNvenc.Duzey',
}
ORTAK = ['Video.BoyutSecimi=kaynak', 'Video.KareHiziSecimi=kaynak', 'Video.Kap=Mp4', 'Ses.Kaynak=Sessiz']


def kontrol(ok, metin):
    if not ok:
        raise ValueError(metin)


def calistir(*cmd):
    return subprocess.run(cmd, capture_output=True, text=True, encoding='utf-8', errors='replace', timeout=120)


def oku(*cmd):
    p = calistir(*cmd)
    kontrol(p.returncode == 0, p.stderr[-450:] or p.stdout[-450:])
    return p.stdout


def satir_json(metin, etiket):
    return json.loads(next(x[len(etiket):] for x in metin.splitlines() if x.startswith(etiket)))


def secenek(args, ad):
    return args[args.index(ad) + 1] if ad in args else None


def komutu_dogrula(args, codec, ad, deger, anahtar):
    gpu = codec == 'HevcNvenc'
    if anahtar == 'derinlik':
        bek = ('p010le' if gpu else 'yuv420p10le') if deger == 'true' else 'yuv420p'
        kontrol(secenek(args, '-pix_fmt') == bek, 'piksel biçimi ' + bek)
        return
    if anahtar == 'mod':
        if gpu:
            bek = {'Kalite': 'vbr', 'SabitQp': 'constqp', 'Kayipsiz': 'constqp', 'BitHizi': 'vbr', 'Cbr': 'cbr'}[deger]
            kontrol(secenek(args, '-rc') == bek, 'NVIDIA hız kontrolü ' + bek)
            if deger == 'Kayipsiz':
                kontrol(secenek(args, '-tune') == 'lossless' and secenek(args, '-qp') == '0', 'kayıpsız NVIDIA')
        else:
            sec = {'Kalite': '-crf', 'SabitQp': '-qp', 'BitHizi': '-b:v', 'IkiGecis': '-b:v'}.get(deger)
            if sec:
                kontrol(sec in args, deger + ' için komut seçeneği')
            else:
                bek = 'lossless=1' if deger == 'Kayipsiz' else 'strict-cbr=1'
                kontrol(bek in secenek(args, '-x265-params').split(':'), bek)
        return
    anahtar, _, bicim = anahtar.partition('/')
    bek = None if deger in ('null', '') else deger
    if bek is not None:
        if bicim == 'k':
            bek += 'k'
        elif bicim == 'tc':
            bek += ',0'
        elif bicim == 'beta':
            bek = '0,' + bek
        elif bicim == 'acik':
            bek = '1' if deger == 'true' else None
        elif bicim == 'kapali':
            bek = '0' if deger == 'false' else None
        elif ad != 'Deblock' and deger in ('true', 'false'):
            bek = '1' if deger == 'true' else '0'
    if anahtar.startswith(':'):
        flag = '-x264-params' if codec == 'X264' else '-x265-params'
        params = dict(p.split('=', 1) for p in (secenek(args, flag) or '').split(':') if '=' in p)
        sonuc = params.get(anahtar[1:])
    else:
        sonuc = secenek(args, anahtar)
    kontrol(sonuc == bek, f'{anahtar} beklenen {bek!r}, okunan {sonuc!r}')


def dene(args):
    smoke = args.smoke.resolve()
    ff = smoke.parent / 'ffmpeg' / 'ffmpeg.exe'
    fp = ff.with_name('ffprobe.exe')
    sonuclar = []
    with tempfile.TemporaryDirectory(prefix='relios-kodlayici-') as alan:
        root = Path(alan)
        kaynak = root / 'kaynak.mp4'
        oku(ff, '-v', 'error', '-f', 'lavfi', '-i', 'testsrc2=size=320x180:rate=24', '-frames:v', '24',
            '-c:v', 'libx264', '-colorspace','bt709','-color_primaries','bt709','-color_trc','bt709', kaynak)

        def paket_ozeti(dosya):
            return oku(ff, '-v', 'error', '-i', dosya, '-map', '0:v:0', '-c', 'copy', '-f', 'hash', '-hash', 'sha256', '-').strip()

        def bir(codec, yol, deger, ayarlar, dogrula=None, ret=None, yedek=None):
            gpu = codec in ('Nvenc', 'HevcNvenc')
            komut = gpu and not args.gpu
            cikti = root / str(len(sonuclar))
            cikti.mkdir()
            cmd = [smoke, kaynak, cikti, '--profil', 'youtube', '--kodlayici-kontrol']
            if yedek is not None:
                dosya = root / 'eski.json'
                dosya.write_text(json.dumps(yedek), 'utf8')
                cmd += ['--ayar', dosya]
            for a in ORTAK + ayarlar:
                cmd += ['--ayarla', a]
            if komut:
                cmd.append('--sadece-komut')
            p = calistir(*cmd)
            tur = 'komut' if komut else 'kodlama'
            if ret:
                kontrol(p.returncode != 0 and ret in (p.stdout + p.stderr) and not list(cikti.iterdir()), 'geçersiz ayar reddedilmedi')
                tur = 'beklenen ret'
            else:
                kontrol(p.returncode == 0, (p.stdout + p.stderr)[-1500:])
                opt = satir_json(p.stdout, 'KODLAYICI_JSON=')
                bek = {'X264': 'libx264', 'Nvenc': 'h264_nvenc', 'X265': 'libx265', 'HevcNvenc': 'hevc_nvenc', 'Kopyala': 'copy'}[codec]
                kontrol(secenek(opt, '-c:v') == bek, f'kodlayıcı {bek}')
                if dogrula:
                    dogrula(opt, satir_json(p.stdout, 'AYAR_JSON='))
                if not komut:
                    dosya, = cikti.glob('*.mp4')
                    info = json.loads(oku(fp, '-v','error','-count_frames','-show_streams','-of','json', dosya))['streams']
                    hevc = codec in ('X265', 'HevcNvenc')
                    kontrol(len(info) == 1 and info[0]['codec_name'] == ('hevc' if hevc else 'h264'), 'çıktının kodlayıcısı veya sesi')
                    kontrol(int(info[0]['nb_read_frames']) == 24 and (info[0]['width'],info[0]['height']) == (320,180), 'çıktı kareleri')
                    if hevc:
                        piksel = 'yuv420p10le' if secenek(opt, '-profile:v') == 'main10' else 'yuv420p'
                        kontrol(info[0]['pix_fmt'] == piksel and info[0]['codec_tag_string'] == 'hvc1', 'HEVC çıktı biçimi')
                    if yol == 'Video.HedefMb' and deger != '0':
                        kontrol(dosya.stat().st_size <= int(deger)*1_000_000, 'hedef boyut aşıldı')
                    if codec == 'Kopyala':
                        kontrol(paket_ozeti(dosya) == paket_ozeti(kaynak), 'kopyalanan görüntü paketleri farklı')
                    oku(ff, '-v','error','-xerror','-i',dosya,'-f','null','-')
            sonuclar.append(dict(yol=yol, deger=deger, tur=tur, codec=codec))

        for codec, alanlar in [('X265', CPU), ('HevcNvenc', GPU), ('X264', X264), ('Nvenc', NVENC)]:
            temel = ['Video.Kodlayici='+codec]
            if codec == 'X265':
                temel += ['Video.X265.OnAyar=fast']
            if codec == 'Nvenc':
                temel += ['Video.Nvenc.Ayar=hq', 'Video.Nvenc.Profil=high']
            for ad, (degerler, anahtar, *kosul) in alanlar.items():
                yol = f'Video.{codec}.{ad}'
                kosullar = [f'Video.{codec}.{x}' for c in kosul for x in c.split()]
                for d in degerler.split():
                    deger = '' if d == '~' else d
                    ret = 'Bu kodlama modu' if codec == 'HevcNvenc' and deger == 'IkiGecis' else None
                    try:
                        bir(codec, yol, deger, temel + kosullar + [yol+'='+deger],
                            lambda opt, _: komutu_dogrula(opt, codec, ad, deger, anahtar), ret)
                    except Exception as ex:
                        raise RuntimeError(f'{yol}={deger}: {ex}') from ex

        # limit-sao yalnızca SAO kapalı değilken yazılır: SAO kapalıyken x265'te anlamı yok; seçim ayarda saklanır.
        def x265_parametreleri(opt):
            return dict(p.split('=', 1) for p in (secenek(opt, '-x265-params') or '').split(':') if '=' in p)
        for limit in ('true', 'false'):
            def sao_kapali(opt, a, limit=limit):
                params = x265_parametreleri(opt)
                kontrol(params.get('sao') == '0' and 'limit-sao' not in params, 'SAO kapalıyken limit-sao yazıldı')
                kontrol(a['Video']['X265'].get('LimitSao') is (limit == 'true'), 'SAO kapalıyken limit-sao seçimi saklanmadı')
            bir('X265', 'limit-sao-sao-kapali', limit, ['Video.Kodlayici=X265', 'Video.X265.OnAyar=fast',
                'Video.X265.Sao=false', 'Video.X265.LimitSao=' + limit], sao_kapali)
        def sao_acik(opt, a):
            params = x265_parametreleri(opt)
            kontrol(params.get('sao') == '1' and params.get('limit-sao') == '1', 'SAO açık + limit-sao')
        bir('X265', 'limit-sao-sao-acik', 'true', ['Video.Kodlayici=X265', 'Video.X265.OnAyar=fast',
            'Video.X265.Sao=true', 'Video.X265.LimitSao=true'], sao_acik)

        for codec in ('X264','Nvenc','X265','HevcNvenc','Kopyala'):
            temel = ['Video.Kodlayici='+codec]
            bir(codec,'Video.Kodlayici',codec,temel)
            for mb in ('0','1'):
                ret = 'Görüntü kopyalanırken hedef boyut uygulanamaz.' if codec == 'Kopyala' and mb == '1' else None
                bir(codec,'Video.HedefMb',mb,temel+['Video.HedefMb='+mb],ret=ret)
            kayipsiz = {
                'X264': ['Video.X264.Profil=high444', 'Video.X264.Mod=SabitQp', 'Video.X264.Qp=0'],
                'Nvenc': ['Video.Nvenc.Ayar=lossless'],
                'X265': ['Video.X265.Mod=Kayipsiz'],
                'HevcNvenc': ['Video.HevcNvenc.Mod=Kayipsiz'],
            }
            if codec in kayipsiz:
                bir(codec,'hedef-kayipsiz','1',temel+kayipsiz[codec]+['Video.HedefMb=1'],
                    ret='Kayıpsız kodlama ile hedef boyut')

        # Eski ortak alanlar, H.264 uyum alanı ve yeni kodlayıcı seçimi JSON sırasıyla sınanır.
        for codec in ('X264','Nvenc','X265','HevcNvenc','Kopyala'):
            eski = 'Nvenc' if codec in ('Nvenc','HevcNvenc') else 'X264'
            video = {'Hevc10Bit':True,'HevcKalite':28,'Kodlayici':eski}
            if codec != eski:
                video['EkKodlayici']=codec
            def uyumu_dogrula(opt, a):
                v = a['Video']
                kontrol(v['Kodlayici'] == eski and v.get('EkKodlayici',eski) == codec, 'eski kodlayıcı seçimi')
                kontrol(all(v[k]['OnBit'] and v[k]['Kalite']==28 for k in ('X265','HevcNvenc')), 'eski 10 bit ve kalite')
            bir(codec,'uyum',codec,[],uyumu_dogrula,yedek={'Video':video})
        for codec in ('X265','HevcNvenc'):
            def panel_dogrula(opt,a):
                v=a['Video'][codec]
                kontrol(v['OnBit'] and v['Kalite']==27,'panelde etkin HEVC ayarı')
            bir(codec,'uyum-panel',codec,['Video.Kodlayici='+codec,'Video.Hevc10Bit=true','Video.HevcKalite=27'],panel_dogrula)

    rapor = dict(denemeler=sonuclar, listeler=LISTELER, uyum=['Video.'+x for x in
                 ('H264Uyumu','EkKodlayici','OrtakOnBit','OrtakKalite','Hevc10Bit','HevcKalite')])
    args.sonuc.write_text(json.dumps(rapor, ensure_ascii=False), 'utf8')
    for tur in ('kodlama','komut','beklenen ret'):
        print(tur, sum(x['tur']==tur for x in sonuclar))
    print('Kodlayıcı kapsamı:', len(sonuclar), 'deneme, 0 fark.')


if __name__ == '__main__':
    p=argparse.ArgumentParser()
    p.add_argument('--smoke',type=Path,required=True)
    p.add_argument('--sonuc',type=Path,required=True)
    p.add_argument('--gpu',action='store_true',help='NVIDIA seçeneklerinin her birini donanımda kodla')
    dene(p.parse_args())
