"""Yeni programın TikTok dikey 9:16 komutunu 0.3.0'ınkiyle (XviD4PSP ile doğrulanmış) karşılaştırır.

ffmpeg-dogrula "Tum deneme videolari" adımı çağırır. Bilinçli farklar çıkarılınca komutlar harf harf aynı olmalı:
- x264 iş parçacığı 7 → 8 (işlemcinin 8 çekirdeği), kodlama tarihi (-metadata creation_time=now);
- mono ses iki kanala tam seviyede (pan=stereo|c0=c0|c1=c0);
- HDR kaynakta SDR'ye dönüşüm zinciri (0.17.0);
- görüntü izi -map 0:V:0 (0.23.8: kapak resmi izi seçilmez; tek görüntü izli kaynakta 0:v:0 ile aynı);
- kare zamanı kipi -fps_mode:v vfr (0.23.9: bütün geçişlerde açıkça; 0.3.0'ın MP4 çıktısında seçeneksiz kip FFmpeg 9'da
  zaten vfr);
- kırpma ifadesi crop=w='…':h='…' (0.23.8: görünür alan, kare piksel oranı ve kareden okunan SAR). Komutlar ancak
  kırpma da yer değiştirince aynıysa ve kaynağın kareleri iki kırpmayla da aynı çıkıyorsa (fps + kırpma, framemd5)
  aynı sayılır; 0.3.0'da kırpma yoksa ifade de kareleri değiştirmemeli.

Kullanım: python komut_karsilastir.py <ffmpeg> <kaynak> <yeni komut dosyası> <eski komut dosyası> [--hdr]
Çıktının son satırı: "SONUC=aynı (…)" ya da "SONUC=FARK"; FARK'ta çıkış kodu 1.
"""
import re
import subprocess
import sys
from pathlib import Path

HDR_ZINCIRI = re.compile(r"sidedata=mode=delete:type=MASTERING_DISPLAY_METADATA,.*?setparams=color_primaries=bt709:color_trc=bt709,")
YENI_KIRPMA = re.compile(r"crop=w='[^']*':h='[^']*',")
ESKI_KIRPMA = re.compile(r"-vf fps=30000/1001,(crop=\d+:\d+:\d+:\d+,)?")


def normallestir(yeni, hdr):
    notlar = ["iş parçacığı 8", "kodlama tarihi"]
    n = (yeni.replace(":threads=8:", ":threads=7:").replace("x264-params threads=8:", "x264-params threads=7:")
         .replace(" -metadata creation_time=now", ""))
    if "pan=stereo|c0=c0|c1=c0," in n:
        n = n.replace("pan=stereo|c0=c0|c1=c0,", "")
        notlar.append("mono ses iki kanala tam seviyede")
    if hdr:
        n = HDR_ZINCIRI.sub("", n, count=1)
        notlar.append("HDR → SDR dönüşümü")
    if " -fps_mode:v vfr" in n:
        n = n.replace(" -fps_mode:v vfr", "", 1)
        notlar.append("kare zamanı kipi vfr")
    if "-map 0:V:0 " in n:
        n = n.replace("-map 0:V:0 ", "-map 0:v:0 ", 1)
        notlar.append("görüntü izi 0:V:0")
    return n, notlar


def kareler(ffmpeg, kaynak, suzgec):
    sonuc = subprocess.run([ffmpeg, "-nostdin", "-v", "error", "-i", str(kaynak), "-map", "0:V:0", "-vf", suzgec,
                            "-f", "framemd5", "-"], capture_output=True, timeout=600)
    if sonuc.returncode:
        raise RuntimeError(sonuc.stderr.decode("utf8", "replace")[-800:])
    return sonuc.stdout


def karsilastir(ffmpeg, kaynak, yeni, eski, hdr=False):
    """("aynı (…)", None) ya da ("FARK", açıklama)."""
    n, notlar = normallestir(yeni, hdr)
    if n == eski:
        return "aynı (" + ", ".join(notlar) + ")", None
    yk, ek = YENI_KIRPMA.search(n), ESKI_KIRPMA.search(eski)
    if not yk or not ek:
        return "FARK", "komutlar farklı (kırpma ifadesi yok)"
    eski_kirpma = ek.group(1) or ""
    if n.replace(yk.group(0), eski_kirpma, 1) != eski:
        return "FARK", "komutlar kırpma dışında da farklı"
    yeni_suzgec = "fps=30000/1001," + yk.group(0)[:-1]
    eski_suzgec = "fps=30000/1001" + ("," + eski_kirpma[:-1] if eski_kirpma else "")
    if kareler(ffmpeg, kaynak, yeni_suzgec) != kareler(ffmpeg, kaynak, eski_suzgec):
        return "FARK", "kırpma ifadesi eski kırpmadan farklı kareler veriyor"
    notlar.append("kırpma ifadesi eski kırpmayla aynı kareleri veriyor" if eski_kirpma
                  else "kırpma ifadesi kareleri değiştirmiyor (0.3.0'da kırpma yok)")
    return "aynı (" + ", ".join(notlar) + ")", None


def main():
    if len(sys.argv) < 5:
        sys.exit(__doc__)
    ffmpeg, kaynak = sys.argv[1], sys.argv[2]
    yeni = Path(sys.argv[3]).read_text("utf-8").strip()
    eski = Path(sys.argv[4]).read_text("utf-8").strip()
    sonuc, neden = karsilastir(ffmpeg, kaynak, yeni, eski, "--hdr" in sys.argv[5:])
    if neden:
        print("Neden: " + neden)
        print("0.3.0 komutu: " + eski)
        print("Yeni komut  : " + yeni)
    print("SONUC=" + sonuc)
    return 0 if neden is None else 1


if __name__ == "__main__":
    raise SystemExit(main())
