#!/bin/bash
set -euo pipefail
zip=dist/ChatStickers-v1.2.0-beta.1-macOS-universal.zip
mkdir -p "$2"
shasum -a 256 "$zip"
ditto -x -k "$zip" "$2"
app="$2/Chat Stickers.app"
bin="$app/Contents/MacOS/ChatStickers"
codesign --verify --strict --verbose=2 "$app"
lipo "$bin" -verify_arch arm64 x86_64
"$bin" --test-render "$1" "$PWD/dist/mac-panel.png"
test -s dist/mac-panel.png
test "$("$bin" --pick --status)" = off
helper="$2/skill"
mkdir "$helper"
cp "$app/Contents/Resources/Skill/pick.sh" "$helper"
printf '%s\n' "$app" >"$helper/app-path"
test "$(/bin/sh "$helper/pick.sh" --status)" = off
test -z "$(/bin/sh "$helper/pick.sh" --suggest '鼓掌')"
echo "PASS: packaged chat helper blocks results until opt-in"
