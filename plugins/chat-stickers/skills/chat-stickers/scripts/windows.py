"""Codex launcher. Only --open may access the network. Uses Python 3.9+."""
import hashlib
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
from urllib.request import urlopen
from zipfile import ZipFile, BadZipFile

VERSION = "v1.2.0"
NAME = f"ChatStickers-{VERSION}-win-x64"
URL = f"https://github.com/SHIN09-git/chat-stickers/releases/download/{VERSION}/{NAME}.zip"
SUMS = Path(__file__).with_name("SHA256SUMS.txt")
EXPECTED = next(line.split()[0] for line in SUMS.read_text("ascii").splitlines()
                if line.endswith("  " + NAME + ".zip"))


def runtime():
    home = os.environ.get("CODEX_HOME")
    if not home and os.name == "nt":
        import winreg
        try:
            with winreg.OpenKey(winreg.HKEY_CURRENT_USER, "Environment") as key:
                home = os.path.expandvars(winreg.QueryValueEx(key, "CODEX_HOME")[0])
        except OSError:
            pass
    root = Path(home) if home else Path.home() / ".codex"
    if not root.is_absolute():
        raise ValueError("请使用绝对路径设置 CODEX_HOME")
    return root / "chat-stickers" / VERSION


def ready(root):
    return ((root / "panel/ChatStickers.exe").is_file() and
            (root / "scripts/pick.py").is_file() and
            (root / ".verified").is_file() and
            (root / ".verified").read_text("ascii").strip() == EXPECTED)


def install(root, local=None):
    root.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=root.parent) as temp:
        archive = Path(temp) / "download.zip"
        digest = hashlib.sha256()
        with (Path(local).open("rb") if local else urlopen(URL, timeout=75)) as src:
            if not local and not src.geturl().startswith("https://"):
                raise ValueError("下载来源不安全")
            with archive.open("wb") as out:
                while chunk := src.read(1024 * 1024):
                    digest.update(chunk)
                    out.write(chunk)
        if digest.hexdigest() != EXPECTED:
            raise ValueError("安装包 SHA-256 不匹配，已停止")
        if ready(root):
            return
        if root.exists():
            raise ValueError("程序目录不完整，请先备份并移走当前版本目录")
        stage = Path(temp) / "app"
        files = {"bin/" + name: "panel/" + name for name in (
            "ChatStickers.exe", "tag-prompt.txt", "tag-schema.json", "LICENSE",
            "SkiaSharp-LICENSE.txt", "SkiaSharp-NOTICES.txt", "WindowsDesktop-LICENSE.txt",
            "dotnet-LICENSE.txt", "dotnet-NOTICES.txt")}
        for name in ("scripts/pick.py", "assets/sticker.png", "assets/synonyms.txt"):
            files["skill/chat-stickers/" + name] = name
        with ZipFile(archive) as package:
            for source, dest in files.items():
                path = stage / dest
                path.parent.mkdir(exist_ok=True, parents=True)
                with package.open(NAME + "/" + source) as src, path.open("xb") as out:
                    shutil.copyfileobj(src, out)
        (stage / ".verified").write_text(EXPECTED, encoding="ascii")
        stage.rename(root)


def other_version(exe):
    # Do not stop a previous instance or silently activate its older UI.
    command = (r"$old=Get-Process -Name ChatStickers -ErrorAction SilentlyContinue | "
               r"Where-Object { $_.Path -and $_.Path -ne $env:STICKER_EXE }; if($old){exit 2}; exit 0")
    ps = Path(os.environ["SystemRoot"]) / "System32/WindowsPowerShell/v1.0/powershell.exe"
    return subprocess.run([str(ps), "-NoProfile", "-NonInteractive", "-Command", command],
                          creationflags=subprocess.CREATE_NO_WINDOW,
                          env=dict(os.environ, STICKER_EXE=str(exe))).returncode == 2


def main(args):
    root = runtime()
    exe = root / "panel/ChatStickers.exe"
    if len(args) == 2 and args[0] == "--install-zip":
        install(root, args[1])
        print("已校验并安装", VERSION)
    elif args == ["--open"]:
        if other_version(exe):
            raise ValueError("请先从托盘退出旧版表情库，再打开插件")
        if not ready(root):
            install(root)
        subprocess.Popen([str(exe)], cwd=exe.parent, stdin=subprocess.DEVNULL,
                         stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
                         creationflags=subprocess.DETACHED_PROCESS | subprocess.CREATE_NEW_PROCESS_GROUP)
    elif not ready(root):
        if args == ["--status"]:
            print("off")
    else:
        if args[:1] == ["--suggest"]:
            args.append("--brief")
        return subprocess.call([sys.executable, "-I", "-B", str(root / "scripts/pick.py"), *args])
    return 0


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    try:
        sys.exit(main(sys.argv[1:]))
    except (OSError, ValueError, BadZipFile, KeyError) as exc:
        print("表情库未完成操作。", exc)
        sys.exit(1)
