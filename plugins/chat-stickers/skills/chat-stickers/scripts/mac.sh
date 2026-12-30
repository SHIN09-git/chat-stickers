#!/bin/bash
set -euo pipefail
version=v1.2.0
name="ChatStickers-$version-macOS-universal.zip"
base="$HOME/Library/Application Support/ChatStickers-runtime"
dir="$base/$version"
app="$dir/Chat Stickers.app"
bin="$app/Contents/MacOS/ChatStickers"
here="$(cd "$(dirname "$0")" && pwd)"
expected="$(/usr/bin/awk -v name="$name" '$2 == name { print $1 }' "$here/SHA256SUMS.txt")"

ready() {
    [[ -x "$bin" && -f "$dir/.verified" && "$(< "$dir/.verified")" = "$expected" ]]
}

install_runtime() {
    mkdir -p "$base"
    stage="$(mktemp -d "$base/.install.XXXXXXXX")"
    trap 'rm -rf -- "$stage"' EXIT
    if [[ $# == 1 ]]; then
        /bin/cp "$1" "$stage/package.zip"
    else
        /usr/bin/curl --proto '=https' --proto-redir '=https' -fsSL --retry 2 --max-time 120 \
            -o "$stage/package.zip" "https://github.com/SHIN09-git/chat-stickers/releases/download/$version/$name"
    fi
    (cd "$stage" && printf '%s  package.zip\n' "$expected" | /usr/bin/shasum -a 256 -c -) || {
        echo "安装包 SHA-256 不匹配，已停止" >&2; exit 1;
    }
    if ready; then return; fi
    [[ ! -e "$dir" ]] || { echo "程序目录不完整，请先备份并移走当前版本目录" >&2; exit 1; }
    /usr/bin/ditto -x -k "$stage/package.zip" "$stage/app"
    /usr/bin/codesign --verify --strict "$stage/app/Chat Stickers.app"
    printf '%s\n' "$expected" > "$stage/app/.verified"
    /bin/mv -n "$stage/app" "$dir"
    ready
}

if [[ $# == 2 && "$1" == --install-zip ]]; then
    install_runtime "$2"
    echo "已校验并安装 $version"
elif [[ $# == 1 && "$1" == --open ]]; then
    if /bin/ps -axo comm= | /usr/bin/grep '/Chat Stickers.app/Contents/MacOS/ChatStickers$' | /usr/bin/grep -Fvx "$bin" >/dev/null; then
        echo "请先退出旧版表情库，再打开插件" >&2; exit 1
    fi
    if ! ready; then install_runtime; fi
    /usr/bin/open "$app" --args --plugin
elif ready; then
    exec "$bin" --pick "$@"
elif [[ $# == 1 && "$1" == --status ]]; then
    echo off
fi
