#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
out="$(mktemp -d "${TMPDIR:-/tmp}/chat-stickers.XXXXXXXX")"
app="$out/Chat Stickers.app"
bin="$app/Contents/MacOS/ChatStickers"
res="$app/Contents/Resources"
mkdir -p "$(dirname "$bin")" "$res/Skill" "$out/AppIcon.iconset" dist
cp Mac/Info.plist "$app/Contents/"
cp Mac/Skill/{SKILL.md,pick.sh} "$res/Skill/"
cp Mac/Panel.html Mac/README.md LICENSE Panel/tag-{prompt.txt,schema.json} skill/chat-stickers/assets/synonyms.txt "$res/"
for n in 16 32 128 256 512; do
  sips -z "$n" "$n" skill/chat-stickers/assets/sticker.png --out "$out/AppIcon.iconset/icon_${n}x${n}.png" >/dev/null
  sips -z "$((2*n))" "$((2*n))" skill/chat-stickers/assets/sticker.png --out "$out/AppIcon.iconset/icon_${n}x${n}@2x.png" >/dev/null
done
iconutil -c icns "$out/AppIcon.iconset" -o "$res/AppIcon.icns"
for arch in arm64 x86_64; do
  xcrun swiftc -swift-version 5 -O -whole-module-optimization -target "$arch-apple-macos13.0" -file-prefix-map "$PWD=." Mac/*.swift -o "$out/$arch"
done
lipo -create "$out/arm64" "$out/x86_64" -output "$bin"
lipo "$bin" -verify_arch arm64 x86_64
codesign --force --sign - --timestamp=none "$app"
codesign --verify --strict --verbose=2 "$app"
ditto -c -k --norsrc --keepParent "$app" dist/ChatStickers-v1.2.0-beta.1-macOS-universal.zip
if [[ $# == 1 ]]; then
  mkdir -p "$out/verify"
  ditto -x -k dist/ChatStickers-v1.2.0-beta.1-macOS-universal.zip "$out/verify"
  codesign --verify --strict --verbose=2 "$out/verify/Chat Stickers.app"
  bin="$out/verify/Chat Stickers.app/Contents/MacOS/ChatStickers"
  "$bin" --test-render "$1" "$PWD/dist/mac-panel.png"
  test -s dist/mac-panel.png
  test "$("$bin" --pick --status)" = off
fi
printf 'App: %s\n' "$app"
