""".NET tek dosya paketini açar (bağımsız denetim aracı): paket.py <exe> <çıkış klasörü>."""
import struct, sys, zlib, hashlib
from pathlib import Path
IMZA = bytes([0x8b,0x12,0x02,0xb9,0x6a,0x61,0x20,0x38,0x72,0x7b,0x93,0x02,0x14,0xd7,0xa0,0x32,
              0x13,0xf5,0xb9,0xe6,0xef,0xae,0x33,0x18,0xee,0x3b,0x2d,0xce,0x24,0xb3,0x6a,0xae])
b = Path(sys.argv[1]).read_bytes()
cik = Path(sys.argv[2]); cik.mkdir(parents=True, exist_ok=True)
i = b.find(IMZA)
assert i > 0 and b.find(IMZA, i + 1) < 0, "imza bulunamadı ya da birden çok"
bas = struct.unpack_from("<q", b, i - 8)[0]
p = bas
def dize(p):
    n = s = 0
    while True:
        c = b[p]; p += 1; n |= (c & 0x7f) << s; s += 7
        if c < 0x80: break
    return b[p:p + n].decode("utf-8"), p + n
maj, mn, adet = struct.unpack_from("<IIi", b, p); p += 12
kimlik, p = dize(p)
if maj >= 2:
    p += 8 * 4 + 8
print(f"paket sürümü {maj}.{mn}, {adet} dosya, kimlik {kimlik}")
for _ in range(adet):
    off, boy = struct.unpack_from("<qq", b, p); p += 16
    sik = 0
    if maj >= 6:
        sik = struct.unpack_from("<q", b, p)[0]; p += 8
    tur = b[p]; p += 1
    ad, p = dize(p)
    veri = b[off:off + (sik or boy)]
    if sik:
        veri = zlib.decompress(veri, -15)
    assert len(veri) == boy, ad
    hedef = cik / ad.replace("\\", "/")
    hedef.parent.mkdir(parents=True, exist_ok=True)
    hedef.write_bytes(veri)
    print(f"{tur} {boy:>10} {'sıkışık' if sik else '       '} {hashlib.sha256(veri).hexdigest()} {ad}")
