#!/usr/bin/env bash
# MSYS2 UCRT64: make, diffutils, git, gcc, cmake, ninja, nasm, pkgconf.
set -euo pipefail
export PATH="/ucrt64/bin:/usr/bin:$PATH"
base="$(cd "$1" && pwd)"
out="$(cd "$2" && pwd)"
jobs=$(nproc)
(( jobs > 12 )) && jobs=12
prefix="$base/hevc-stable-prefix"
mkdir -p "$prefix/lib/pkgconfig" "$base/hevc-stable-obj" "$base/x265-8" "$base/x265-10"
cd "$base"
source_repo() {
    local dir="$1" url="$2" tag="$3" sha="$4"
    if [[ ! -e "$dir/.git" ]]; then git clone -q --depth 1 --branch "$tag" "$url" "$dir"; fi
    [[ "$(git -C "$dir" rev-parse HEAD)" == "$sha" ]] || { echo "$dir: sürüm uyuşmadı" >&2; exit 1; }
}
source_repo hevc-src https://github.com/FFmpeg/FFmpeg.git n9.0.3 76c070aa057b590b75343e848f8b98b03c496572
source_repo hevc-headers https://github.com/FFmpeg/nv-codec-headers.git n13.1.15.0 0a6fba9a2820628b8103464f4c8753ee05838baa
source_repo x265-src https://github.com/Multicorewareinc/x265.git 4.3 e9b88125dc21393b3fd8d68e98083bdfb89778a8
opts=(-G Ninja -DCMAKE_BUILD_TYPE=Release -DENABLE_SHARED=OFF -DENABLE_CLI=OFF -DENABLE_ASSEMBLY=ON -DENABLE_LIBVMAF=OFF -DCMAKE_POLICY_VERSION_MINIMUM=3.5)
cmake -S x265-src/source -B x265-10 "${opts[@]}" -DHIGH_BIT_DEPTH=ON -DEXPORT_C_API=OFF
cmake --build x265-10 -j "$jobs"
cp x265-10/libx265.a x265-8/libx265_main10.a
cmake -S x265-src/source -B x265-8 "${opts[@]}" -DLINKED_10BIT=ON -DEXTRA_LIB=x265_main10.a -DEXTRA_LINK_FLAGS=-L.
cmake --build x265-8 -j "$jobs"
(cd x265-8 && printf 'CREATE merged.a\nADDLIB libx265.a\nADDLIB libx265_main10.a\nSAVE\nEND\n' | ar -M)
make -C hevc-headers PREFIX="$prefix" install
cp x265-8/merged.a "$prefix/lib/libx265.a"
cp x265-src/source/x265.h x265-8/x265_config.h "$prefix/include/"
cat > "$prefix/lib/pkgconfig/x265.pc" <<EOF
prefix=$(cygpath -m "$prefix")
libdir=\${prefix}/lib
includedir=\${prefix}/include
Name: x265
Description: HEVC encoder
Version: 4.3
Libs: -L\${libdir} -lx265
Libs.private: -lstdc++ -lwinpthread
Cflags: -I\${includedir}
EOF
export PKG_CONFIG_PATH="$prefix/lib/pkgconfig"
cd "$base/hevc-stable-obj"
"$base/hevc-src/configure" --disable-everything --disable-autodetect --disable-network --disable-doc --disable-debug --disable-ffplay --disable-ffprobe --disable-avdevice --enable-gpl --enable-libx265 --enable-ffnvcodec --enable-nvenc --enable-encoder=libx265,hevc_nvenc --enable-decoder=rawvideo --enable-demuxer=nut --enable-muxer=mp4 --enable-filter=scale,format --enable-protocol=file,pipe --enable-bsf=hevc_mp4toannexb --pkg-config-flags=--static --extra-ldflags="-static -static-libgcc -static-libstdc++" --extra-libs="-lstdc++ -lwinpthread"
make -j"$jobs" ffmpeg.exe
strip ffmpeg.exe
cp ffmpeg.exe "$out/hevc.exe"
