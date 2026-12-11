#!/bin/bash
# 6000 kb/s turu (12 Aralık 01:20): kullanıcının gerçek OBS kaydının ilk 20 sn'si; programın komutunun eşi
# (tools/tiktok_crf_olcum.sh'teki gibi: VF zinciri, -fps_mode vfr, -crf / -maxrate / -bufsize / -g 600, open-gop=0, hvc1).
# Yerel libx265 3.5 (PC'deki 4.3'le göreli olarak tutarlı); B0 = 0.23.9'un x264 TikTok'u. Kaldığı yerden sürer.
set -u
cd "$1"
SRC=kesit20.mov
VF="scale=1920:1080:flags=lanczos:in_color_matrix=auto:out_range=tv:out_color_matrix=bt709,setsar=1,format=yuv420p"
log() { echo "$(date +%H:%M:%S) $*" >> durum.txt; }
olc() {
  local ad=$1
  [ -s "$ad.ssim" ] && return 0
  nice -n 19 ffmpeg -hide_banner -loglevel error -y -i "$ad.mov" -i "$SRC" -lavfi \
    "[0:v]setpts=PTS-STARTPTS[a];[1:v]$VF,setpts=PTS-STARTPTS[b];[a][b]psnr=stats_file=$ad.psnr.tmp" -an -f null - &&
  nice -n 19 ffmpeg -hide_banner -loglevel error -y -i "$ad.mov" -i "$SRC" -lavfi \
    "[0:v]setpts=PTS-STARTPTS[a];[1:v]$VF,setpts=PTS-STARTPTS[b];[a][b]ssim=stats_file=$ad.ssim.tmp" -an -f null - &&
  mv "$ad.psnr.tmp" "$ad.psnr" && mv "$ad.ssim.tmp" "$ad.ssim"
}
sure_yaz() { python3 -c "import sys; print(round(float(sys.argv[2])-float(sys.argv[1]),1))" "$1" "$(date +%s.%N)" > "$2"; }
x264_b0() {
  [ -s B0.mov ] && [ -s B0.sure ] || {
    log "B0 başladı"; local t0=$(date +%s.%N)
    nice -n 19 ffmpeg -hide_banner -loglevel error -y -i "$SRC" -map 0:v:0 -vf "$VF" \
      -fps_mode:v vfr -c:v libx264 -preset veryslow -profile:v high -level:v 5.1 \
      -x264-params threads=8:ref=16:interlaced=0:bluray-compat=0:constrained-intra=0:keyint=600:intra-refresh=0:rc-lookahead=250:crf=24:vbv-maxrate=8000:vbv-bufsize=12000:filler=0 \
      B0.tmp.mov && mv B0.tmp.mov B0.mov && sure_yaz "$t0" B0.sure
  }
  olc B0 && log "B0 bitti"
}
x265_v() { # ad hız crf tampon ek
  local ad=$1 hiz=$2 crf=$3 tampon=$4 ek=$5
  [ -s "$ad.mov" ] && [ -s "$ad.sure" ] || {
    log "$ad başladı ($hiz, crf $crf, 6000 / $tampon, $ek)"; local t0=$(date +%s.%N)
    nice -n 19 ffmpeg -hide_banner -loglevel error -y -i "$SRC" -map 0:v:0 -vf "$VF" \
      -fps_mode:v vfr -c:v libx265 -preset "$hiz" -profile:v main -pix_fmt yuv420p -crf "$crf" -maxrate 6000k -bufsize "${tampon}k" -g 600 \
      -x265-params "limit-sao=1:${ek}open-gop=0:log-level=error" -tag:v hvc1 "$ad.tmp.mov" && mv "$ad.tmp.mov" "$ad.mov" && sure_yaz "$t0" "$ad.sure"
  }
  olc "$ad" && log "$ad bitti"
}
x264_b0
x265_v L1 slow 24 12000 ""
x265_v T2 slow 24 20000 ""
x265_v T4 slow 24 20000 "rc-lookahead=250:"
x265_v L6 slow 24 12000 "rc-lookahead=250:"
x265_v T1 slow 24 16000 ""
x265_v T3 slow 25 20000 ""
x265_v T5 slow 25 20000 "rc-lookahead=250:"
x265_v A1 slow 24 12000 "rc-lookahead=60:"
x265_v L5 slow 24 12000 "rc-lookahead=120:"
x265_v S1 slower 24 12000 ""
log "HEPSI_BITTI"
