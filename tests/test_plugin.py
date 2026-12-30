"""End-to-end test with a clean Codex home. No login or model requests."""
import json
import os
from pathlib import Path
import shutil
import subprocess
from tempfile import TemporaryDirectory

ROOT = Path(__file__).resolve().parents[1]
PLUGIN = "chat-stickers@shin09-stickers"
SOURCE = ROOT / "plugins/chat-stickers"
VERSION = json.loads((SOURCE / ".codex-plugin/plugin.json").read_text("utf-8"))["version"]
CLI = shutil.which("codex")
assert CLI


def verify(temp):
    (temp / "codex").mkdir()
    env = dict(os.environ, CODEX_HOME=str(temp / "codex"))

    def run(*args):
        raw = subprocess.check_output([CLI, "plugin", *args, "--json"], cwd=temp, env=env, timeout=150)
        return json.loads(raw)

    args = ["marketplace", "add", "SHIN09-git/chat-stickers"]
    ref = os.environ.get("GITHUB_REF_NAME")
    if ref and ref != "main":
        args.extend(["--ref", ref])
    assert run(*args)["marketplaceName"] == "shin09-stickers"
    for step in ("install", "refresh"):
        if step == "refresh":
            run("marketplace", "upgrade", "shin09-stickers")
        item = run("add", PLUGIN)
        assert item["version"] == VERSION
        dest = Path(item["installedPath"])
        for f in SOURCE.rglob("*"):
            if f.is_file() and "__pycache__" not in f.parts:
                copy = dest / f.relative_to(SOURCE)
                assert copy.read_bytes().replace(b"\r\n", b"\n") == f.read_bytes().replace(b"\r\n", b"\n"), f
        state = run("list", "--marketplace", "shin09-stickers")["installed"]
        assert any(p["pluginId"] == PLUGIN and p["enabled"] and p["version"] == VERSION for p in state)
        print("PASS", step, PLUGIN, VERSION, flush=True)


if __name__ == "__main__":
    with TemporaryDirectory(dir=ROOT.parent) as directory:
        verify(Path(directory))
