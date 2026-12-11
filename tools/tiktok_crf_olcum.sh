#!/bin/bash
# 0.24.0 TikTok CRF / üst sınır ölçümü (yerel; önceki oturumun L0–L11 varyantları, hepsi x265 slow, tampon 12000, keyint 600,
# kapalı GOP; L0 dışında SAO açık + limit-sao = kullanıcının seçtiği SAO kipi). Kaynak: kullanıcının gerçek hareketli OBS
# kaydının (1080p60) ilk 20 sn'si. B0 = 0.23.9'un TikTok x264 komutu (programın kendi komutundan).
# Kaldığı yerden sürer: çıktısı ve ölçümü tamam olan varyant atlanır.
set -u
cd "${1:-.}"  # ölçüm klasörü; içinde kesit20.mov: gerçek hareketli OBS kaydının ilk 20 sn'si (ffmpeg -i OBS-1080p60.mov -t 20 -map 0:v:0 -c copy kesit20.mov)
SRC=kesit20.mov
VF="scale=1920:1080:flags=lanczos:in_color_matrix=auto:out_range=tv:out_color_matrix=bt709,setsar=1,format=yuv420p"
log() { echo "$(date +%H:%M:%S) $*" >> durum.txt; }

olc() {
  local ad=$1
  [ -s "$ad.ssim" ] && return 0
  nice -n 19 ffmpeg -hide_banner -loglevel error -y -i "$ad.mov" -i "$SRC" -lavfi \
    "[0:v]setpts=PTS-STARTPTS[a];[1:v]$VF,setpts=PTS-STARTPTS[b];[a][b]psnr=stats_file=$ad.psnr.tmp" -f null - &&
  nice -n 19 ffmpeg -hide_banner -loglevel error -y -i "$ad.mov" -i "$SRC" -lavfi \
    "[0:v]setpts=PTS-STARTPTS[a];[1:v]$VF,setpts=PTS-STARTPTS[b];[a][b]ssim=stats_file=$ad.ssim.tmp" -f null - &&
  mv "$ad.psnr.tmp" "$ad.psnr" && mv "$ad.ssim.tmp" "$ad.ssim"
}

x264_b0() {
  [ -s B0.mov ] && [ -s B0.sure ] || {
    log "B0 başladı"
    local t0=$(date +%s.%N)
    nice -n 19 ffmpeg -hide_banner -loglevel error -y -i "$SRC" -map 0:v:0 -vf "$VF" \
      -fps_mode:v vfr -c:v libx264 -preset veryslow -profile:v high -level:v 5.1 \
      -x264-params threads=8:ref=16:interlaced=0:bluray-compat=0:constrained-intra=0:keyint=600:intra-refresh=0:rc-lookahead=250:crf=24:vbv-maxrate=8000:vbv-bufsize=12000:filler=0 \
      B0.tmp.mov && mv B0.tmp.mov B0.mov && python3 -c "import sys; print(round(float(sys.argv[2])-float(sys.argv[1]),1))" "$t0" "$(date +%s.%N)" > B0.sure
  }
  olc B0 && log "B0 bitti"
}

x265_l() {
  local ad=$1 crf=$2 mr=$3 ek=$4
  [ -s "$ad.mov" ] && [ -s "$ad.sure" ] || {
    log "$ad başladı (crf $crf, en yüksek $mr, $ek)"
    local t0=$(date +%s.%N)
    nice -n 19 ffmpeg -hide_banner -loglevel error -y -i "$SRC" -map 0:v:0 -vf "$VF" \
      -fps_mode:v vfr -c:v libx265 -preset slow -profile:v main -pix_fmt yuv420p -crf "$crf" -maxrate "${mr}k" -bufsize 12000k -g 600 \
      -x265-params "${ek}open-gop=0:log-level=error" -tag:v hvc1 "$ad.tmp.mov" && mv "$ad.tmp.mov" "$ad.mov" && python3 -c "import sys; print(round(float(sys.argv[2])-float(sys.argv[1]),1))" "$t0" "$(date +%s.%N)" > "$ad.sure"
  }
  olc "$ad" && log "$ad bitti"
}

x264_b0
x265_l L1 24 6000 "limit-sao=1:"
x265_l L2 24 8000 "limit-sao=1:"
x265_l L4 25 8000 "limit-sao=1:"
x265_l L3 26 8000 "limit-sao=1:"
x265_l L6 24 6000 "limit-sao=1:rc-lookahead=250:"
x265_l L11 25 8000 "limit-sao=1:rc-lookahead=250:"
x265_l L8 26 8000 "limit-sao=1:rc-lookahead=250:"
x265_l L9 27 8000 "limit-sao=1:"
x265_l L10 27 8000 "limit-sao=1:rc-lookahead=250:"
x265_l L5 24 6000 "limit-sao=1:rc-lookahead=120:"
x265_l L7 26 6000 "limit-sao=1:rc-lookahead=250:"
x265_l L0 24 6000 "sao=0:"
log "HEPSI_BITTI"
