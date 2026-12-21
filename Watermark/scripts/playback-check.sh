#!/usr/bin/env bash
# Mark sample videos, confirm decode, copy survival, and unmarked files.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
export PATH="${HOME}/.dotnet:${PATH}"
WORK="${1:-/tmp/shwm-playback}"
rm -rf "$WORK"
mkdir -p "$WORK"
cd "$ROOT"

dotnet build src/Watermark.Cli/Watermark.Cli.csproj -c Release >/dev/null
CLI=(dotnet src/Watermark.Cli/bin/Release/net8.0/WatermarkCli.dll)
"${CLI[@]}" genkey --out "$WORK/key.bin" >/dev/null

make_sample() {
  local ext="$1" out="$2"
  case "$ext" in
    mp4) ffmpeg -y -f lavfi -i testsrc=duration=2:size=640x360:rate=25 -f lavfi -i sine=duration=2 -c:v libx264 -pix_fmt yuv420p -c:a aac -shortest "$out" >/dev/null 2>&1 ;;
    mp4fs) ffmpeg -y -f lavfi -i testsrc=duration=2:size=640x360:rate=25 -f lavfi -i sine=duration=2 -c:v libx264 -pix_fmt yuv420p -c:a aac -movflags +faststart -shortest "$out" >/dev/null 2>&1 ;;
    mkv) ffmpeg -y -f lavfi -i testsrc=duration=2:size=640x360:rate=25 -f lavfi -i sine=duration=2 -c:v libx264 -pix_fmt yuv420p -c:a aac -shortest "$out" >/dev/null 2>&1 ;;
    avi) ffmpeg -y -f lavfi -i testsrc=duration=2:size=640x360:rate=25 -f lavfi -i sine=duration=2 -c:v mpeg4 -c:a mp3 -shortest "$out" >/dev/null 2>&1 ;;
  esac
}

probe() {
  ffprobe -v error -show_entries format=duration,format_name -show_entries stream=codec_type,codec_name,width,height -of json "$1"
}

decode() {
  ffmpeg -v error -i "$1" -f null - 
}

framemd5() {
  ffmpeg -v error -i "$1" -map 0 -f framemd5 - 
}

echo "=== unmarked ==="
make_sample mp4 "$WORK/plain.mp4"
"${CLI[@]}" read --key "$WORK/key.bin" --in "$WORK/plain.mp4" || true

for kind in mp4 mp4fs mkv avi; do
  src="$WORK/src-$kind.${kind/mp4fs/mp4}"
  marked="$WORK/marked-$kind.${kind/mp4fs/mp4}"
  copy="$WORK/usb-copy-$kind.${kind/mp4fs/mp4}"
  echo
  echo "=== $kind ==="
  make_sample "$kind" "$src"
  "${CLI[@]}" mark --key "$WORK/key.bin" --shop "Merkato Films" --in "$src" --out "$marked"
  cp "$marked" "$copy"
  echo "-- read after byte copy --"
  "${CLI[@]}" read --key "$WORK/key.bin" --in "$copy"
  echo "-- decode marked --"
  decode "$marked"
  echo "decode_ok"
  echo "-- duration/streams source vs marked --"
  probe "$src" > "$WORK/probe-src-$kind.json"
  probe "$marked" > "$WORK/probe-marked-$kind.json"
  python3 - "$WORK/probe-src-$kind.json" "$WORK/probe-marked-$kind.json" <<'PY'
import json,sys
a=json.load(open(sys.argv[1])); b=json.load(open(sys.argv[2]))
da=float(a["format"]["duration"]); db=float(b["format"]["duration"])
print(f"duration {da} vs {db}")
assert abs(da-db)<0.05, (da,db)
sa=[(s.get("codec_type"),s.get("codec_name"),s.get("width"),s.get("height")) for s in a["streams"]]
sb=[(s.get("codec_type"),s.get("codec_name"),s.get("width"),s.get("height")) for s in b["streams"]]
assert sa==sb, (sa,sb)
print("streams_match")
PY
  framemd5 "$src" > "$WORK/md5-src-$kind.txt"
  framemd5 "$marked" > "$WORK/md5-marked-$kind.txt"
  if cmp -s "$WORK/md5-src-$kind.txt" "$WORK/md5-marked-$kind.txt"; then
    echo "framemd5_identical"
  else
    echo "framemd5_DIFF"
    diff -u "$WORK/md5-src-$kind.txt" "$WORK/md5-marked-$kind.txt" | head || true
    exit 1
  fi
done

echo
echo "=== remux removes mark (mp4) ==="
ffmpeg -y -i "$WORK/marked-mp4.mp4" -c copy "$WORK/remux.mp4" >/dev/null 2>&1
"${CLI[@]}" read --key "$WORK/key.bin" --in "$WORK/remux.mp4" || true

echo
echo "=== re-encode removes mark (mp4) ==="
ffmpeg -y -i "$WORK/marked-mp4.mp4" -c:v libx264 -c:a aac "$WORK/reenc.mp4" >/dev/null 2>&1
"${CLI[@]}" read --key "$WORK/key.bin" --in "$WORK/reenc.mp4" || true

echo
echo "ALL_CHECKS_DONE"
