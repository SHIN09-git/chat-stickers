#!/bin/sh
set -eu
here="$(cd "$(dirname "$0")" && pwd)"
IFS= read -r app < "$here/app-path"
if [ ! -x "$app/Contents/MacOS/ChatStickers" ]; then
  echo '请重新打开表情库以更新应用位置。' >&2
  exit 1
fi
exec "$app/Contents/MacOS/ChatStickers" --pick "$@"
