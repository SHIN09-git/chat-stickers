"""Create disposable geometric inputs for Debug tests. Requires Pillow, never used by the app."""
import json
from pathlib import Path
import shutil
import sys
from PIL import Image, ImageDraw

root = Path(__file__).resolve().parents[1]
out = Path(sys.argv[1]).resolve()
pack = out / "pack"
out.mkdir(parents=True, exist_ok=False)
pack.mkdir()
shutil.copyfile(root / "skill/chat-stickers/assets/synonyms.txt", out / "synonyms.txt")
keys = "ready hop kiss shield hug fix heart clap watch oops tired melon side fire what".split()
keys += [f"test{i}" for i in range(26 - len(keys))]
tags = {"oops": "心虚", "clap": "鼓掌"}
catalog = []
for n, key in enumerate(keys):
    ext = {"hop": "gif", "kiss": "webp"}.get(key, "png")
    catalog.append(dict(id=key, title=f"Test {n}", group="斗图" if n < 8 else "日常",
                        tags=tags.get(key, "几何"), ext=ext))
    frames = []
    for step in range(1 if ext == "png" else 36):
        frame = Image.new("RGBA", (240, 212))
        draw = ImageDraw.Draw(frame)
        x = 18 + 4 * step
        draw.rectangle((x, 12 + n, x + 66, 160), fill=(35 + n * 7, 120, 175))
        draw.ellipse((106, 95, 204, 193), fill=(236, 128 + n * 4, 44))
        frames.append(frame)
    file = pack / f"{key}.{ext}"
    if ext == "png":
        frames[0].save(file)
    else:
        frames[0].save(file, save_all=True, append_images=frames[1:], duration=50, loop=0)
frames[0].save(out / "static.webp", lossless=True)
(out / "catalog.json").write_text(json.dumps(catalog), encoding="utf-8")
