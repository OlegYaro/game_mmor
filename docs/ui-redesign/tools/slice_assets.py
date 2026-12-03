#!/usr/bin/env python3
"""Slice game atlases into single PNGs for HTML mockups (needs Pillow).

Usage: python slice_assets.py <repo-root>
Writes docs/ui-redesign/assets/{icons,buildings,creatures}/ and INDEX.md.
"""
import json
import re
import sys
from pathlib import Path

from PIL import Image

root = Path(sys.argv[1])
out = root / "docs/ui-redesign/assets"
art = root / "src/Game/art"

# ---- icons -------------------------------------------------------------
src = (root / "src/Game/Ui/IconAtlasLayout.cs").read_text()
block = src[src.index("Ids { get; }"):src.index("];", src.index("Ids { get; }"))]
ids = re.findall(r'"([a-z_0-9]+)"', block)
atlas = Image.open(art / "atlas_icons.png").convert("RGBA")
(out / "icons").mkdir(parents=True, exist_ok=True)
for i, name in enumerate(ids):
    x, y = (i % 16) * 64, (i // 16) * 64
    atlas.crop((x, y, x + 64, y + 64)).save(out / "icons" / f"{name}.png")

# ---- atlas cells -------------------------------------------------------
cells = json.loads((root / "data/art/atlas.json").read_text())["cells"]
buildings = Image.open(art / "atlas_buildings.png").convert("RGBA")
creatures = Image.open(art / "atlas_creatures.png").convert("RGBA")
(out / "buildings").mkdir(exist_ok=True)
(out / "creatures").mkdir(exist_ok=True)

bnames = []
for c in cells:
    m = re.fullmatch(r"(.+_l\d)_s3", c["id"])
    if c["atlas"] == "buildings" and c["kind"] == "building" and m:
        box = (c["x"], c["y"], c["x"] + c["w"], c["y"] + c["h"])
        buildings.crop(box).save(out / "buildings" / f"{m.group(1)}.png")
        bnames.append(m.group(1))

cr = [c for c in cells if c["atlas"] == "creatures"]
print("creature ids sample:", [c["id"] for c in cr][:60])
prefixes = {}
for c in cr:
    prefixes.setdefault(re.sub(r"_(n|ne|e|se|s|sw|w|nw)(_\d+)?$", "", c["id"]), []).append(c)
print("creature groups:", sorted(prefixes))
json.dump({"icons": ids, "buildings": bnames, "creature_groups": sorted(prefixes)},
          open(out / ".slice_report.json", "w"), indent=1)
print(len(ids), "icons,", len(bnames), "buildings")
