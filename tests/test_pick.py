import os
from pathlib import Path
import sys
import subprocess
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch
import json

root = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(root/"skill"/"chat-stickers"/"scripts"))
import pick


class TestPicker(unittest.TestCase):
    def test_cli_consent(self):
        with TemporaryDirectory() as raw:
            home = Path(raw) / "ChatStickers"
            (home / "library").mkdir(parents=True)
            (home / "tags").mkdir()
            prefs = home / "picker.json"
            key = "u-0123456789abcdef"
            (home / "library" / "tagged--0123456789abcdef.png").touch()
            (home / "library" / "skipped--fedcba9876543210.png").touch()
            tag = dict(text="加油", meaning="鼓励", emotions=["开心"], scenes=["鼓励朋友"], tags=["加油"])
            (home / "tags" / (key + ".json")).write_text(json.dumps(tag), encoding="utf-8")

            def run(*args):
                result = subprocess.run([sys.executable, "-B", pick.__file__, *args], check=True,
                                        env=dict(os.environ, LOCALAPPDATA=raw), capture_output=True)
                return result.stdout.decode("utf-8").strip()

            self.assertEqual(run("--status"), "off")
            self.assertEqual(run("--list"), "")
            for state in ("{", "null", '{"Items":[],"AllowReplies":1}', '{"Items":[],"AllowReplies":"true"}',
                          '{"AllowReplies":true}', '{"Items":[],"Automatic":true}'):
                prefs.write_text(state, encoding="utf-8")
                self.assertEqual(run(key), "")
            for args in ((), ("--preview", key), ("--suggest", "加油", "--brief"), ("--find", "加油")):
                self.assertEqual(run(*args), "")
            self.assertFalse((home / "reactions.json").exists())
            prefs.write_text('{"Items":[],"Paste":true,"AllowReplies":true}', encoding="utf-8")
            self.assertEqual(run("--status"), "on")
            self.assertIn(key, run("--suggest", "加油", "--brief"))
            self.assertNotIn("skipped", run("--list"))
            self.assertIn("tagged--", run(key))
            history = (home / "reactions.json").read_bytes()
            import shutil
            custom = Path(raw) / "新图库 (1)" / "ChatStickers-Windows"
            shutil.copytree(home, custom)
            pointer = home / "location.json"
            pointer.write_text(json.dumps(str(custom)), encoding="utf-8")
            self.assertEqual(run("--status"), "off")
            self.assertEqual(run(key), "")
            (custom / ".chat-stickers-windows-v1").write_text("1", encoding="utf-8")
            self.assertIn("ChatStickers-Windows", run(key))
            (custom / "picker.json").write_text('{"Items":[],"AllowReplies":false}', encoding="utf-8")
            self.assertEqual(run("--status"), "off")
            self.assertEqual(run(key), "")
            custom.rename(custom.with_name("offline"))
            self.assertEqual(run(key), "")
            pointer.unlink()
            self.assertEqual(run("--status"), "on")
            prefs.write_text('{"Items":[],"AllowReplies":false}', encoding="utf-8")
            self.assertEqual(run(key), "")
            self.assertEqual(run("--list"), "")
            self.assertEqual(history, (home / "reactions.json").read_bytes())

    def test_catalog(self):
        with TemporaryDirectory() as raw:
            home = Path(raw)
            with patch.object(pick, "PACK", home / "absent"):
                self.assertEqual(pick.catalog(home), {})
            users = home/"library"
            users.mkdir()
            for f in ["猫猫--1234567890abcdef.png", "unrelated.jpg", "x--1234567890abcdef.exe"]:
                (users/f).touch()
            custom = pick.catalog(home)
            self.assertEqual(len(custom), 1)
            self.assertEqual(custom["u-1234567890abcdef"][0], "猫猫")

    def test_optional_local_catalog(self):
        with TemporaryDirectory() as raw, patch.object(pick, "PACK", Path(raw)):
            home = Path(raw)
            (home / "pack").mkdir()
            (home / "pack" / "sample.png").touch()
            (home / "catalog.json").write_text(json.dumps([
                dict(id="sample", title="sample", group="test", tags="")
            ]), encoding="utf-8")
            self.assertIn("sample", pick.catalog(home))
            (home / "hidden.json").write_text('["sample"]', encoding="utf-8")
            self.assertEqual(pick.catalog(home), {})

    def test_motion(self):
        with TemporaryDirectory() as raw:
            h = Path(raw)
            (h/"library").mkdir()
            (h/"media").mkdir()
            for n,ext in enumerate(["gif","webp","webp"]):
                uid = f"{n:016x}"
                path = h/"library"/f"图 #({n})--{uid}.{ext}"
                path.touch()
                if n<2:
                    (h/"media"/f"u-{uid}.anim.png").touch()
            entries = pick.catalog(h)
            matches = pick.search(entries, {}, "我的 动图", [])
            self.assertEqual(sorted(row["format"] for row in matches),["gif","webp"])
            self.assertEqual(len(pick.search(entries, {}, "我的 webp",[])),2)
            self.assertEqual(len(pick.search(entries, {}, "动图",[])),2)
            for entry in matches:
                title, _, file = entries[entry["id"]]
                result = pick.markdown(title,file)
                self.assertTrue(result.endswith(file.suffix+")"))
                self.assertIn("%23%28",result)
                self.assertNotIn(".png",result)

    def test_tagged_search(self):
        with TemporaryDirectory() as raw:
            home = Path(raw)
            (home/"library").mkdir()
            (home/"tags").mkdir()
            key = "u-0123456789abcdef"
            (home/"library"/"123--0123456789abcdef.png").touch()
            data = dict(text="兔兔", meaning="接住你的委屈", emotions=["温柔","心疼"],
                        scenes=["朋友加班喊累"], tags=["安慰","抱抱"])
            path = home/"tags"/(key+".json")
            path.write_text(json.dumps(data),encoding="utf-8")
            details = {}
            entries = pick.catalog(home, details)
            for phrase in ("兔兔", "委屈", "温柔", "加班", "安慰", "我的 温柔 加班"):
                self.assertIn(key, [r["id"] for r in pick.search(entries, details, phrase, [])])
            top = pick.search(entries, details, "安慰 温柔 心疼 加班", [], True)[0]
            self.assertEqual(top["id"], key)
            self.assertEqual(top["scenes"], ["朋友加班喊累"])
            self.assertNotIn(key,[r["id"] for r in pick.search(entries, details, "加班 胜利", [])])
            self.assertFalse((home/"reactions.json").exists())
            path.write_text("invalid")
            self.assertIn(key, pick.catalog(home))

    def test_brief(self):
        with TemporaryDirectory() as raw:
            h = Path(raw)
            details = {}
            (h/"library").mkdir()
            for i in range(4):
                (h/"library"/f"开心{i}--{i:016x}.webp").touch()
            entries = pick.catalog(h, details)
            rows = pick.search(entries, details, "斗图 动图 开心", [], True)
            lines = list(pick.brief(rows))
            self.assertEqual(len(lines), 3)
            self.assertEqual([line.split()[0] for line in lines], [r["id"] for r in rows[:3]])
            self.assertFalse(any("path" in line or "/" in line for line in lines))
            key = "u-0000000000000001"
            self.assertEqual(list(pick.catalog(h, {}, {key})), [key])
            title, _, path = entries[key]
            self.assertTrue(pick.markdown(title, path).endswith(".webp)"))

    def test_synonyms(self):
        entries = {
            "alias": ("拍手", "赞赏 爆笑 进攻", Path("a.png")),
            "exact": ("鼓掌", "欢呼 笑出眼泪", Path("b.png")),
            "other": ("回击", "挑战", Path("c.png")),
        }
        def ids(query, suggest=False):
            return [r["id"] for r in pick.search(entries, {}, query, [], suggest)]
        self.assertEqual(ids("鼓掌"), ["exact", "alias"])
        self.assertEqual(ids("拍手"), ["alias", "exact"])
        self.assertEqual(ids("鼓掌 笑哭"), ["exact"])
        self.assertEqual(ids("拍掌　夸奖"), ["alias"])
        self.assertEqual(ids("鼓掌", True), ["exact", "alias"])
        self.assertEqual(ids("反击"), ["other"])
        self.assertEqual(ids("拍"), ["alias"])
        self.assertEqual(ids("大力鼓掌"), [])
        self.assertEqual(ids("鼓掌 反击"), [])
        self.assertEqual(ids("非同义词"), [])

    def test_motion_words(self):
        entries = {
            "look": ("狗狗", "扭头 睁大眼", Path("a.png")),
            "dance": ("小兔", "起舞 闪光", Path("b.png")),
            "turn": ("玩具", "旋转", Path("c.png")),
        }
        def ids(phrase):
            return [r["id"] for r in pick.search(entries, {}, phrase, [])]
        self.assertEqual(ids("回头 瞪眼"), ["look"])
        self.assertEqual(ids("兔子 跳舞 闪烁"), ["dance"])
        self.assertEqual(ids("转圈"), ["turn"])
        self.assertEqual(ids("回头 转圈"), [])
        self.assertEqual(ids("眨眼"), [])

    def test_unique_symmetric_groups(self):
        groups = (pick.PACK / "synonyms.txt").read_text(encoding="utf-8-sig").casefold().splitlines()
        words = [word for group in groups for word in group.split()]
        self.assertEqual(len(words),len(set(words)))
        for word in words:
            aliases = pick.synonyms()[word]
            self.assertTrue(aliases)
            self.assertNotIn(word, aliases)
            for alias in aliases:
                self.assertIn(word, pick.synonyms()[alias])

    def test_rotate(self):
        with TemporaryDirectory() as raw:
            home = Path(raw)
            options = ["ready","punch","shield"]
            self.assertEqual(pick.pick(options,home,True),"ready")
            self.assertEqual(list(home.iterdir()),[])
            self.assertEqual([pick.pick(options,home) for _ in range(9)], options*3)
            for name in list("abcdefg"):pick.pick([name],home)
            self.assertEqual(pick.recent_items(home),list("gfedcb"))
            self.assertEqual(pick.pick(["b","c","d"],home),"b")
            self.assertEqual(pick.pick(["b","a","x"],home),"a")
            (home/"reactions.json").write_text("invalid")
            self.assertEqual(pick.pick(options,home),"ready")


if __name__=="__main__":
    unittest.main()
