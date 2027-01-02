#!/usr/bin/env bash
# Builds an LGPL FFmpeg (no GPL, no nonfree, no version3) for the two ARM ABIs
# and installs the shared libraries where the app packages them.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")" && pwd)"
NDK="${ANDROID_NDK_HOME:-${ANDROID_NDK_ROOT:-}}"
if [ -z "$NDK" ]; then
  echo "ANDROID_NDK_HOME is required" >&2
  exit 1
fi
TOOLCHAIN="$NDK/toolchains/llvm/prebuilt/linux-x86_64"
API=24
SRC="${FFMPEG_SRC:-/tmp/ffmpeg-src/ffmpeg-6.1.2}"
if [ ! -x "$SRC/configure" ]; then
  mkdir -p /tmp/ffmpeg-src
  curl -fsSL https://ffmpeg.org/releases/ffmpeg-6.1.2.tar.xz -o /tmp/ffmpeg-src/ffmpeg.tar.xz
  tar -xf /tmp/ffmpeg-src/ffmpeg.tar.xz -C /tmp/ffmpeg-src
fi
DECODERS="ac3,eac3,dca,truehd,mlp,mp2,mp3,opus,vorbis,flac,alac,amrnb,amrwb,wmav1,wmav2,wmapro,pcm_s16le,pcm_s24le,pcm_s32le,pcm_f32le,pcm_mulaw,pcm_alaw,aac,h264,hevc,vp8,vp9,av1,mpeg2video,mpeg4,msmpeg4v2,msmpeg4v3,h263,vc1,wmv1,wmv2,wmv3,theora"
build_one() {
  local ABI="$1" HOST CPU EXTRA=""
  case "$ABI" in
    arm64-v8a) HOST=aarch64-linux-android; CPU=armv8-a ;;
    armeabi-v7a) HOST=armv7a-linux-androideabi; CPU=armv7-a; EXTRA="--enable-neon" ;;
    *) echo "unsupported ABI $ABI" >&2; exit 1 ;;
  esac
  local PREFIX="/tmp/ffmpeg-out/$ABI"
  local BUILD="/tmp/ffmpeg-build/$ABI"
  rm -rf "$BUILD" "$PREFIX"
  mkdir -p "$BUILD" "$PREFIX"
  (
    cd "$BUILD"
    "$SRC/configure" \
      --prefix="$PREFIX" --target-os=android --arch="${ABI%%-*}" --cpu="$CPU" \
      --enable-cross-compile \
      --cc="$TOOLCHAIN/bin/${HOST}${API}-clang" \
      --cxx="$TOOLCHAIN/bin/${HOST}${API}-clang++" \
      --ar="$TOOLCHAIN/bin/llvm-ar" --ranlib="$TOOLCHAIN/bin/llvm-ranlib" \
      --strip="$TOOLCHAIN/bin/llvm-strip" --nm="$TOOLCHAIN/bin/llvm-nm" \
      --disable-everything --disable-programs --disable-doc --disable-avdevice \
      --disable-postproc --disable-network --disable-encoders --disable-muxers \
      --disable-filters --disable-devices --disable-hwaccels --disable-debug \
      --enable-small --disable-static --enable-shared --enable-pic \
      --disable-gpl --disable-nonfree --disable-version3 \
      --enable-decoder="$DECODERS" $EXTRA
    make -j"$(nproc)"
    make install
  )
  local DEST="$ROOT/app/src/main/cpp/ffmpeg/$ABI"
  rm -rf "$DEST"
  mkdir -p "$DEST/lib" "$DEST/include" "$ROOT/app/src/main/jniLibs/$ABI"
  cp -a "$PREFIX/include/." "$DEST/include/"
  for lib in libavcodec.so libavutil.so libswresample.so libswscale.so; do
    cp "$PREFIX/lib/$lib" "$DEST/lib/$lib"
    cp "$PREFIX/lib/$lib" "$ROOT/app/src/main/jniLibs/$ABI/$lib"
  done
}
build_one arm64-v8a
build_one armeabi-v7a
