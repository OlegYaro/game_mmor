#!/usr/bin/env python3
"""Compose bg_early.png (empty early settlement, no UI) from atlas tiles and export a few creature/object sprites.

Usage: python make_early_bg_and_creatures.py <repo-root>
"""
import json
import random
import sys
from pathlib import Path

from PIL import Image, ImageEnhance

root = Path(sys.argv[1])
out = root / "docs/ui-redesign/assets"
art = root / "src/Game/art"
cells = {c["id"]: c for c in json.loads((root / "data/art/atlas.json").read_text())["cells"]}
atlases = {
    "tiles": Image.open(art / "atlas_tiles.png").convert("RGBA"),
    "objects": Image.open(art / "atlas_objects.png").convert("RGBA"),
    "buildings": Image.open(art / "atlas_buildings.png").convert("RGBA"),
    "creatures": Image.open(art / "atlas_creatures.png").convert("RGBA"),
}


def sprite(cid):
    c = cells[cid]
    return atlases[c["atlas"]].crop((c["x"], c["y"], c["x"] + c["w"], c["y"] + c["h"])), c


# ---- creatures / props exported as single PNGs ---------------------------
(out / "creatures").mkdir(parents=True, exist_ok=True)
exports = [
    "hero_idle_se", "resident_unemployed_idle_se", "resident_farmer_idle_se", "resident_lumberjack_idle_se",
    "resident_miner_idle_se", "resident_stonemason_idle_se", "resident_builder_idle_se", "resident_hunter_idle_se",
    "resident_guard_idle_se", "resident_archer_idle_se", "resident_craftsman_idle_se",
    "enemy_orc_warrior_idle_se", "enemy_orc_archer_idle_se", "enemy_orc_peon_idle_se", "enemy_orc_rider_idle_se",
    "enemy_wolf_idle_se", "enemy_human_militia_idle_se", "own_ram_idle_se", "own_catapult_idle_se",
    "animal_deer", "animal_hen_v0", "caravan_stand_se", "tree", "rock", "camp_fire", "camp_tent", "war_banner",
    "berry_bush", "poi_chest", "poi_lair", "poi_ruins",
]
saved = []
for cid in exports:
    if cid not in cells:
        cand = [k for k in cells if k.startswith(cid)]
        if not cand:
            print("missing", cid)
            continue
        cid_src = sorted(cand)[0]
    else:
        cid_src = cid
    img, _ = sprite(cid_src)
    img.save(out / "creatures" / f"{cid}.png")
    saved.append((cid, cid_src, img.size))
print("creatures saved:", len(saved))
json.dump(saved, open(out / ".creatures_report.json", "w"))

# ---- early settlement background (z2 look: 64x32 px tiles) ----------------
S = 2
W, H = 1920, 1080
bg = Image.new("RGBA", (W, H), (30, 50, 25, 255))
rng = random.Random(7)
cx, cy = W // 2, H // 2 - 20


def to_screen(i, j):
    return cx + (i - j) * 16 * S, cy + (i + j) * 8 * S


meadow = [sprite(f"meadow_h0_v{v}")[0].crop((0, 0, 32, 16)) for v in range(5) if f"meadow_h0_v{v}" in cells]
N = 40
tiles = []
for i in range(-N, N):
    for j in range(-N, N):
        x, y = to_screen(i, j)
        if -40 < x < W + 40 and -20 < y < H + 20:
            tiles.append((i, j, x, y))
for i, j, x, y in sorted(tiles, key=lambda t: t[0] + t[1]):
    t = rng.choice(meadow).resize((32 * S, 16 * S), Image.NEAREST)
    bg.alpha_composite(t, (x - 16 * S, y - 8 * S))

decor_ids = [k for k in cells if k.startswith(("decor_tuft", "decor_flower", "decor_pebbles", "decor_dirt", "decor_bush"))]
tree_ids = [k for k in cells if k.split("_v")[0] in ("tree", "tree_sway")]
rock_ids = [k for k in cells if k.split("_v")[0] == "rock"]
props = []
for i, j, x, y in tiles:
    d2 = ((x - cx) / (32 * S)) ** 2 + ((y - cy) / (16 * S)) ** 2
    r = rng.random()
    if d2 < 6:
        if r < 0.05:
            props.append((i + j, "decor", rng.choice(decor_ids), x, y))
        continue
    if r < 0.03 and tree_ids:
        props.append((i + j, "tree", rng.choice(tree_ids), x, y))
    elif r < 0.04 and rock_ids:
        props.append((i + j, "rock", rng.choice(rock_ids), x, y))
    elif r < 0.30:
        props.append((i + j, "decor", rng.choice(decor_ids), x, y))
cx_tile = (0, 0)
fx, fy = to_screen(0, 0)
props.append((0, "fire", "camp_fire" if "camp_fire" in cells else sorted(k for k in cells if "fire" in k)[0], fx, fy))
for k, (di, dj, rid) in enumerate([(2, 1, "resident_unemployed_idle_se"), (1, 2, "resident_farmer_idle_se"),
                                     (-2, 1, "resident_lumberjack_idle_se"), (-1, -2, "resident_builder_idle_se"),
                                     (2, -2, "hero_idle_se")]):
    x, y = to_screen(di, dj)
    props.append((di + dj, "res", rid, x, y))
for _, kind, cid, x, y in sorted(props, key=lambda p: p[0]):
    img, c = sprite(cid)
    img = img.resize((img.width * S, img.height * S), Image.NEAREST)
    bg.alpha_composite(img, (x - c["originX"] * S, y - c["originY"] * S))

# soft vignette like the game's
vig = Image.new("L", (W, H), 0)
px = vig.load()
for yy in range(0, H, 4):
    for xx in range(0, W, 4):
        dx, dy = (xx - W / 2) / (W / 2), (yy - H / 2) / (H / 2)
        v = min(255, int(max(0.0, (dx * dx + dy * dy) - 0.6) * 110))
        for a in range(4):
            for b in range(4):
                if xx + a < W and yy + b < H:
                    px[xx + a, yy + b] = v
dark = Image.new("RGBA", (W, H), (0, 0, 0, 255))
bg = Image.composite(dark, bg, vig)
bg.convert("RGB").save(out / "bg_early.png")
print("bg_early ok")
