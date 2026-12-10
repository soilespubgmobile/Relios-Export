"""Recheck the 98 decoder names left open in 0.23.7 with the approved Windows engine."""
import argparse
import hashlib
import json
import re
import subprocess
import zipfile
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
from urllib.parse import urlsplit

TOOLS = Path(__file__).resolve().parent


def download(url, path):
    args = ['curl.exe', '--fail', '--silent', '--show-error', '--location', '--retry', '2', '--max-time', '240']
    result = subprocess.run([*args, '--output', path, url])
    if result.returncode == 6 and urlsplit(url).hostname in {'samples.ffmpeg.org', 'fate-suite.ffmpeg.org'}:
        result = subprocess.run([*args, '--resolve', f'{urlsplit(url).hostname}:443:79.124.17.100', '--output', path, url])
    result.check_returncode()


def prepare(specs, path):
    path.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(TOOLS/'kodlayici-ornekleri/cozucu238.zip') as archive:
        for name in archive.namelist():
            if name != Path(name).name:
                raise ValueError(name)
            (path/name).write_bytes(archive.read(name))

    def fetch(spec):
        if 'sha256' not in spec:
            return
        dest = path/spec['input']
        if dest.is_file():
            with dest.open('rb') as stream:
                if hashlib.file_digest(stream, 'sha256').hexdigest() == spec['sha256']:
                    return
        if 'url' in spec:
            download(spec['url'], dest)
        elif 'asterisk' in spec:
            header = path/'ex_ilbc.h'
            download(spec['asterisk'], header)
            frame = bytes(int(b,16) for b in re.findall(r'0x([0-9a-fA-F]{2})',header.read_text().split('};')[0]))
            assert len(frame) == 50
            dest.write_bytes(b'#!iLBC30\n'+frame*4)
        with dest.open('rb') as stream:
            assert hashlib.file_digest(stream, 'sha256').hexdigest() == spec['sha256'], dest
    with ThreadPoolExecutor(4) as pool:
        list(pool.map(fetch,specs))


def verify(spec, ff, folder):
    name, kind = spec['decoder'], spec['type']
    proc = subprocess.run([ff,'-hide_banner','-h','decoder='+name], capture_output=True, timeout=15)
    helptext = (proc.stdout+proc.stderr).decode('utf8','replace')
    registered = ('Decoder '+name+' ') in helptext
    row = dict(decoder=name, registered=registered)
    if not registered:
        return dict(row,state='çözücü kaydı eksik',ok=False)
    if spec.get('gpu'):
        return dict(row,state='fiziksel GPU gerektiriyor')
    if 'input' not in spec:
        return dict(row,state=spec['state'])
    file = folder/spec['input'] if 'sha256' in spec else spec['input']
    if isinstance(file, Path):
        with file.open('rb') as stream:
            assert hashlib.file_digest(stream,'sha256').hexdigest() == spec['sha256'], file
    sel = 'v' if kind=='video' else 'a'
    output = ['-pix_fmt','rgb24','-f','rawvideo'] if kind=='video' else ['-ac','1','-ar','16000','-f','s16le']
    cmd = [ff,'-v','error','-nostdin','-xerror','-threads','1',*spec['args'],'-c:'+sel,name,'-i',file,
           '-map','0:'+str(spec['stream']),'-frames:'+sel,'2' if kind=='video' else '12','-threads','1',*output,'-']
    p = subprocess.run(cmd, capture_output=True, timeout=90)
    size, digest = len(p.stdout), hashlib.sha256(p.stdout).hexdigest()
    row.update(bytes=size,exit=p.returncode,decoded_sha256=digest)
    if p.returncode:
        row['detail']=p.stderr.decode('utf8','replace')[:320]
    if spec['state'] == 'denendi, doğrulanamadı':
        return dict(row,state='çözüldü' if not p.returncode and size else 'denendi, doğrulanamadı')
    ok = not p.returncode and size == spec['bytes']
    if 'decoded_sha256' in spec:
        row['matches_pc'] = digest == spec['decoded_sha256']
    return dict(row,ok=ok,state=spec['state'] if ok else 'doğrulama hatası')


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('--samples',type=Path,required=True)
    parser.add_argument('--prepare',action='store_true')
    parser.add_argument('--ffmpeg',type=Path)
    parser.add_argument('--report',type=Path)
    args=parser.parse_args()
    specs=json.loads((TOOLS/'cozucu238-ornekler.json').read_text('utf8'))
    if args.prepare:
        prepare(specs,args.samples)
    else:
        if not args.ffmpeg or not args.report:
            parser.error('--ffmpeg ve --report gerekli')
        with ThreadPoolExecutor(3) as pool:
            results=list(pool.map(lambda s:verify(s,args.ffmpeg.resolve(),args.samples),specs))
        args.report.write_text(json.dumps(results,ensure_ascii=False,indent=2),'utf8')
        for row in results:
            print(row['decoder'],row['state'],row.get('bytes',''))
        raise SystemExit(int(any(row.get('ok') is False for row in results)))
