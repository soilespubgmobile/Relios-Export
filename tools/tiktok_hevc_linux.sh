#!/usr/bin/env bash
# TikTok x265 çalışması için (programın parçası değil): programın HEVC motorunun (tools/build-hevc.sh) Linux karşılığı.
# Aynı resmî kaynaklar ve sürümler (FFmpeg n9.0.3, x265 4.3; commit'ler denetlenir), aynı x265 yapılandırması (8 bit +
# 10 bit birleşik) ve aynı FFmpeg bileşenleri (NVENC hariç: Linux makinesinde kart yok). Çıktı: <çıktı klasörü>/hevc.
# Gerekenler: git, gcc, g++, cmake, ninja, nasm, pkg-config, make.
set -euo pipefail
base="$(mkdir -p "$1" && cd "$1" && pwd)"
out="$(mkdir -p "$2" && cd "$2" && pwd)"
jobs=$(nproc)
prefix="$base/prefix"
mkdir -p "$prefix/lib/pkgconfig" "$prefix/include" "$base/obj" "$base/x265-8" "$base/x265-10"
cd "$base"
source_repo() {
    local dir="$1" url="$2" tag="$3" sha="$4"
    if [[ ! -e "$dir/.git" ]]; then git clone -q --depth 1 --branch "$tag" "$url" "$dir"; fi
    [[ "$(git -C "$dir" rev-parse HEAD)" == "$sha" ]] || { echo "$dir: sürüm uyuşmadı" >&2; exit 1; }
}
source_repo ffmpeg-src https://github.com/FFmpeg/FFmpeg.git n9.0.3 76c070aa057b590b75343e848f8b98b03c496572
source_repo x265-src https://github.com/Multicorewareinc/x265.git 4.3 e9b88125dc21393b3fd8d68e98083bdfb89778a8
opts=(-G Ninja -DCMAKE_BUILD_TYPE=Release -DENABLE_SHARED=OFF -DENABLE_CLI=OFF -DENABLE_ASSEMBLY=ON -DENABLE_LIBVMAF=OFF -DCMAKE_POLICY_VERSION_MINIMUM=3.5)
cmake -S x265-src/source -B x265-10 "${opts[@]}" -DHIGH_BIT_DEPTH=ON -DEXPORT_C_API=OFF
cmake --build x265-10 -j "$jobs"
cp x265-10/libx265.a x265-8/libx265_main10.a
cmake -S x265-src/source -B x265-8 "${opts[@]}" -DLINKED_10BIT=ON -DEXTRA_LIB=x265_main10.a -DEXTRA_LINK_FLAGS=-L.
cmake --build x265-8 -j "$jobs"
(cd x265-8 && printf 'CREATE merged.a\nADDLIB libx265.a\nADDLIB libx265_main10.a\nSAVE\nEND\n' | ar -M)
cp x265-8/merged.a "$prefix/lib/libx265.a"
cp x265-src/source/x265.h x265-8/x265_config.h "$prefix/include/"
cat > "$prefix/lib/pkgconfig/x265.pc" <<EOF
prefix=$prefix
libdir=\${prefix}/lib
includedir=\${prefix}/include
Name: x265
Description: HEVC encoder
Version: 4.3
Libs: -L\${libdir} -lx265
Libs.private: -lstdc++ -lpthread -lm -ldl
Cflags: -I\${includedir}
EOF
export PKG_CONFIG_PATH="$prefix/lib/pkgconfig"
cd "$base/obj"
"$base/ffmpeg-src/configure" --disable-everything --disable-autodetect --disable-network --disable-doc --disable-debug \
    --disable-ffplay --disable-ffprobe --disable-avdevice --enable-gpl --enable-libx265 --enable-encoder=libx265 \
    --enable-decoder=rawvideo --enable-demuxer=nut --enable-muxer=mp4 --enable-filter=scale,format \
    --enable-protocol=file,pipe --enable-bsf=hevc_mp4toannexb --pkg-config-flags=--static \
    --extra-libs="-lstdc++ -lpthread -lm -ldl"
make -j"$jobs" ffmpeg
strip ffmpeg
cp ffmpeg "$out/hevc"
"$out/hevc" -hide_banner -h encoder=libx265 | head -3
