"""Local Codex reaction picker. All arguments are reaction IDs or search words."""
import argparse
import json
import os
from functools import lru_cache
from pathlib import Path
import re
import sys
import tempfile
from urllib.parse import quote

PACK = Path(__file__).resolve().parents[1] / "assets"
HOME = Path(os.environ["LOCALAPPDATA"]) / "ChatStickers"


def selected_home(default):
    pointer = default / "location.json"
    try:
        raw = pointer.read_text(encoding="utf-8-sig")
    except FileNotFoundError:
        return default
    except (OSError, ValueError):
        return None
    try:
        folder = Path(json.loads(raw))
        if not folder.is_absolute() or folder.name != "ChatStickers-Windows":
            return None
        marker = folder / ".chat-stickers-windows-v1"
        if marker.read_text(encoding="utf-8") != "1" or not (folder / "library").is_dir():
            return None
        for item in (folder, marker, folder / "library", folder / "tags", folder / "picker.json"):
            if item.is_symlink() or getattr(item, "is_junction", lambda: False)():
                return None
        return folder
    except (OSError, ValueError, TypeError):
        return None


def replies_enabled(home):
    # Old installations saved Automatic=True even without explicit consent.
    try:
        prefs = json.loads((home / "picker.json").read_text(encoding="utf-8-sig"))
        return (isinstance(prefs, dict) and prefs.get("AllowReplies") is True
                and isinstance(prefs.get("Items"), list)
                and all(isinstance(key, str) for key in prefs["Items"])
                and isinstance(prefs.get("Paste", False), bool))
    except (OSError, ValueError):
        return False


def load_tags(home, key):
    path = home / "tags" / (key + ".json")
    if not path.is_file() or path.is_symlink():
        return {}
    try:
        data = json.loads(path.read_text(encoding="utf-8-sig"))
        if not isinstance(data, dict):
            return {}
        if not all(isinstance(data.get(k), str) for k in ("text", "meaning")):
            return {}
        for field in ("emotions", "scenes", "tags"):
            values = data.get(field)
            if not isinstance(values, list) or not all(isinstance(t, str) for t in values):
                return {}
        return {k: data[k] for k in ("text", "meaning", "emotions", "scenes", "tags")}
    except (ValueError, OSError):
        return {}


def catalog(home=HOME, details=None, wanted=None, *, tagged_only=False):
    result = {}
    hidden = set()
    try:
        saved = json.loads((home / "hidden.json").read_text(encoding="utf-8-sig"))
        if isinstance(saved, list):
            hidden = {key for key in saved if isinstance(key, str)}
    except (ValueError, OSError):
        pass
    index = PACK / "catalog.json"
    bundled = json.loads(index.read_text(encoding="utf-8-sig")) if index.is_file() else []
    for item in bundled:
        if item["id"] in hidden:
            continue
        if wanted is not None and item["id"] not in wanted:
            continue
        ext = item.get("ext", "png")
        path = PACK / "pack" / (item["id"] + "." + ext)
        if path.is_file():
            result[item["id"]] = (item["title"], item["group"]+" "+item["tags"]+" "+ext, path)
    # Only files imported into this dedicated folder by the user, no recursive search.
    if wanted is not None and not any(key.startswith("u-") for key in wanted):
        return result
    try:
        with os.scandir(home / "library") as listing:
            files = [item for item in listing if item.is_file(follow_symlinks=False)]
    except OSError:
        return result
    for entry in files:
        m = re.fullmatch(r"(.+)--([0-9a-f]{16})\.(png|jpe?g|gif|webp)", entry.name, re.I)
        if m:
            key = "u-" + m[2].lower()
            if wanted is not None and key not in wanted:
                continue
            path = Path(entry.path)
            fields = load_tags(home, key)
            if tagged_only and not fields:
                continue
            words = "我的 " + path.suffix[1:]
            if path.suffix.lower() in (".gif", ".webp") and (home / "media" / (key+".anim.png")).is_file():
                words += " 动图 动画"
            if fields:
                words = " ".join([words, fields["text"], fields["meaning"],
                                  *fields["emotions"], *fields["scenes"], *fields["tags"]])
                if details is not None:
                    details[key] = fields
            result[key] = (m[1], words, path)
    return result


def choose(options, recent):
    """Keep semantic priority, taking the least recent if every match was used."""
    return min(options, key=lambda key: -recent.index(key) if key in recent else -999)


def recent_items(home):
    try:
        value = json.loads((home / "reactions.json").read_text(encoding="utf-8-sig"))
        if isinstance(value, list):
            return [x for x in value if isinstance(x, str)][:6]
    except (ValueError, OSError):
        pass
    return []


def pick(options, home=HOME, preview=False):
    recent = recent_items(home)
    choice = choose(options, recent)
    if not preview:
        home.mkdir(exist_ok=True, parents=True)
        with tempfile.NamedTemporaryFile(mode="w", dir=home, delete=False, encoding="utf-8") as f:
            json.dump(([choice] + [x for x in recent if x != choice])[:6], f)
        os.replace(f.name, home / "reactions.json")
    return choice


@lru_cache(maxsize=1)
def synonyms():
    """Shared with the panel. A missing dictionary degrades to literal matching."""
    try:
        groups = (PACK / "synonyms.txt").read_text(encoding="utf-8-sig").splitlines()
    except (OSError, UnicodeError):
        return {}
    aliases = {}
    for group in groups:
        words = group.casefold().split()
        for word in words:
            aliases[word] = tuple(other for other in words if other != word)
    return aliases


def search(entries, details, query, recent, suggest=False):
    # Use alternatives for conversation cues and intersections for exact panel-style queries.
    terms = list(dict.fromkeys(query.casefold().split()))
    alternatives = {t: synonyms().get(t, ()) for t in terms}
    hits = []
    related = []
    for key, (title, words, path) in entries.items():
        fields = details.get(key, {})
        haystack = f"{key} {title} {words}".casefold()
        matches = [t for t in terms if t in haystack]
        count = len(matches) + sum(
            any(a in haystack for a in alts)
            for t, alts in alternatives.items() if alts and t not in matches)
        if (suggest and not count) or (not suggest and count != len(terms)):
            continue
        direct = " ".join([fields.get("text",""), *fields.get("emotions",[]),
                           *fields.get("tags",[])]).casefold()
        score = (count, len(matches), int(bool(fields)), int(key not in recent),
                 sum(t in direct for t in matches))
        row = dict(id=key, title=title, recent=key in recent, format=path.suffix[1:].lower())
        if row["format"] in ("gif", "webp"):
            row["animated"] = "动图" in words.split()
        if fields:
            row.update(fields)
        else:
            row["tags"] = words
        if key.startswith("u-"):
            row["path"] = str(path)
        target = hits if suggest or len(matches) == count else related
        target.append((score, row))
    if suggest:
        hits.sort(key=lambda hit:hit[0], reverse=True)
    return [row for _,row in hits] + [row for _,row in related]


def brief(rows):
    """Rank on every field locally. Return just enough context to choose the reply."""
    for row in rows[:3]:
        title = row.get("text") or ("" if row.get("meaning") else row["title"])
        cue = " ".join(filter(None, [title[:14], row.get("meaning", "")[:20]]))
        if not cue:
            cue = row["title"][:20]
        cue = " ".join(cue.split())
        motion = " 动" if row.get("animated") else ""
        repeat = " 近期" if row["recent"] else ""
        yield f'{row["id"]} {cue}{motion}{repeat}'


def markdown(title, path):
    alt = re.sub(r"[\[\]\\<>\r\n]", "", title)[:44]
    return f"![{alt}]({quote(path.as_posix(), safe=':/-._')})"


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    parser = argparse.ArgumentParser(description="表情库 · 按语境挑选本地表情")
    parser.add_argument("ids", nargs="*")
    parser.add_argument("--list", action="store_true", help="列出图库，不改历史")
    parser.add_argument("--find", metavar="词", help="搜索名称或标签，不改历史")
    parser.add_argument("--suggest", metavar="关键词", help="按语境检索候选图，空格分隔近义词，不改历史")
    parser.add_argument("--preview", action="store_true", help="试选，不改历史")
    parser.add_argument("--brief", action="store_true", help="只返回前三个候选的编号和短提示")
    parser.add_argument("--status", action="store_true", help="只检查是否允许主动回图")
    args = parser.parse_args()
    home = selected_home(HOME)
    enabled = home is not None and replies_enabled(home)
    if args.status:
        print("on" if enabled else "off")
        return
    if not enabled:
        return
    details = {}
    browsing = args.list or args.find is not None or args.suggest is not None or not args.ids
    entries = catalog(home, details, None if browsing else set(args.ids), tagged_only=True)
    if browsing:
        suggested = args.suggest is not None
        rows = search(entries, details, args.suggest if suggested else (args.find or ""),
                      recent_items(home), suggested)
        if args.brief:
            for line in brief(rows):
                print(line)
            return
        for row in rows[:8] if suggested else rows:
            print(json.dumps(row, ensure_ascii=False))
        return
    options = [key for key in dict.fromkeys(args.ids) if key in entries]
    if not options:
        parser.error("没有匹配的图片，请用 --list 查看有效编号。")
    key = pick(options, home=home, preview=args.preview)
    title, _, path = entries[key]
    title = details.get(key, {}).get("text") or title
    if selected_home(HOME) == home and replies_enabled(home):
        print(markdown(title, path))


if __name__ == "__main__":
    main()
