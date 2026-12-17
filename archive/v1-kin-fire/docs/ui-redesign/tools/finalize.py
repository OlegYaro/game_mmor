#!/usr/bin/env python3
"""Copy backgrounds, check Cyrillic coverage, write fonts/FONTS.md and assets/INDEX.md.
Usage: python finalize.py <repo-root> <scratch-shots-dir>"""
import json
import re
import shutil
import sys
from pathlib import Path

from fontTools.ttLib import TTFont

root = Path(sys.argv[1])
shots = Path(sys.argv[2])
D = root / "docs/ui-redesign"
A, F = D / "assets", D / "fonts"

shutil.copy(shots / "life_town_z2.png", A / "bg_town.png")
shutil.copy(shots / "life_fight_z4.png", A / "bg_battle.png")

# ---------------------------------------------------------------- fonts
CYR = [chr(c) for c in range(0x410, 0x450)] + ["Ё", "ё"]
fonts = [
    # family, file(s), license file, role, weight desc
    ("Alegreya Sans", ["AlegreyaSans-Regular.ttf", "AlegreyaSans-Bold.ttf"], "OFL-AlegreyaSans.txt", "game body text / UI labels (current game font)"),
    ("Alegreya SC", ["AlegreyaSC-Regular.ttf", "AlegreyaSC-Bold.ttf"], "OFL-AlegreyaSC.txt", "headings, small caps (current game font)"),
    ("Kurale", ["Kurale-Regular.ttf"], "OFL-Kurale.txt", "fantasy titles, window headers (current game font)"),
    ("Inter", ["Inter-Variable.ttf"], "OFL-Inter.txt", "clean modern UI / numbers (variable 100-900)"),
    ("IBM Plex Sans", ["IBMPlexSans-Variable.ttf"], "OFL-IBMPlexSans.txt", "technical / dashboard UI (variable)"),
    ("Rubik", ["Rubik-Variable.ttf"], "OFL-Rubik.txt", "rounded friendly UI, casual (variable 300-900)"),
    ("PT Sans", ["PTSans-Regular.ttf", "PTSans-Bold.ttf"], "OFL-PTSans.txt", "neutral humanist body text"),
    ("Marck Script", ["MarckScript-Regular.ttf"], "OFL-MarckScript.txt", "handwritten: letters, chronicle, notes"),
    ("Ruslan Display", ["RuslanDisplay-Regular.ttf"], "OFL-RuslanDisplay.txt", "ornate old-Russian display titles"),
    ("Press Start 2P", ["PressStart2P-Regular.ttf"], "OFL-PressStart2P.txt", "8-bit pixel headings (wide, use small)"),
    ("VT323", ["VT323-Regular.ttf"], "OFL-VT323.txt", "terminal pixel text, numbers"),
    ("Silkscreen", ["Silkscreen-Regular.ttf", "Silkscreen-Bold.ttf"], "OFL-Silkscreen.txt", "tiny caps pixel labels"),
    ("Jersey 10", ["Jersey10-Regular.ttf"], "OFL-Jersey10.txt", "condensed pixel display / counters"),
    ("Tiny5", ["Tiny5-Regular.ttf"], "OFL-Tiny5.txt", "5px pixel text (variable axes)"),
    ("Monomakh", ["Monomakh-Regular.ttf"], "OFL-Monomakh.txt", "medieval Slavic display titles"),
    ("Cormorant", ["Cormorant-Variable.ttf"], "OFL-Cormorant.txt", "elegant serif titles (variable 300-700)"),
    ("EB Garamond", ["EBGaramond-Variable.ttf"], "OFL-EBGaramond.txt", "book serif body / quotes (variable)"),
]
rows, report = [], {}
for fam, files, lic, role in fonts:
    cov = []
    for fn in files:
        cmap = TTFont(F / fn)["cmap"].getBestCmap()
        missing = [c for c in CYR if ord(c) not in cmap]
        cov.append(missing)
    ok = all(not m for m in cov)
    report[fam] = "yes" if ok else f"NO (missing {''.join(sorted(set(sum(cov, []))))})"
    css = []
    for fn in files:
        w = "700" if "Bold" in fn else ("100 900" if "Variable" in fn else "400")
        if fam == "Cormorant":
            w = "300 700"
        css.append(
            f"@font-face {{ font-family: '{fam}'; src: url('../fonts/{fn}') format('truetype'); "
            f"font-weight: {w}; font-style: normal; }}"
        )
    rows.append((fam, lic, report[fam], role, css))
print(json.dumps(report, ensure_ascii=False, indent=1))

md = ["# Fonts for UI mockups", "",
      "All families are SIL OFL 1.1 (license text next to each font: `OFL-<Family>.txt`). Cyrillic checked with fontTools "
      "against А-Яа-яЁё (66 letters). Paths in snippets are relative to an HTML file in `docs/ui-redesign/<dir>/` "
      "(use `../fonts/` there; from `docs/ui-redesign/` itself use `fonts/`). Ready-to-include CSS with every face: "
      "`fonts/fonts.css` (include with `<link rel=\"stylesheet\" href=\"../fonts/fonts.css\">`).", "",
      "| Family | License | Cyrillic А-Яа-яЁё | Suggested role |", "|---|---|---|---|"]
for fam, lic, cyr, role, _ in rows:
    md.append(f"| {fam} | OFL ({lic}) | {cyr} | {role} |")
md += ["", "## @font-face snippets", ""]
css_all = []
for fam, lic, cyr, role, css in rows:
    md += [f"### {fam}", "```css", *css, "```", ""]
    css_all += css
(F / "FONTS.md").write_text("\n".join(md), encoding="utf-8")
(F / "fonts.css").write_text("\n".join(css_all) + "\n", encoding="utf-8")

# ---------------------------------------------------------------- INDEX
src = (root / "src/Game/Ui/IconAtlasLayout.cs").read_text()
ids = (D / "assets/.slice_report.json")
rep = json.loads(ids.read_text())
RU = {
    "item_": "ресурс", "group_": "группа ресурсов в верхней панели", "prof_": "профессия жителя", "job_": "тип работы",
    "cat_": "категория меню строительства", "win_": "окно/кнопка окна", "order_": "приказ отряду", "state_": "состояние/статус",
    "rel_": "отношение фракции", "layer_": "слой карты", "bld_": "символ здания",
}
NAMES = {
    "wheat": "пшеница", "berries": "ягоды", "vegetable": "овощи", "flour": "мука", "bread": "хлеб", "wood": "дерево (брёвна)",
    "lumber": "доски", "stone": "камень", "stone_block": "каменные блоки", "ore": "руда", "ingot": "слиток", "sword": "меч",
    "bow": "лук", "gold": "золото", "food": "еда", "metal": "металл", "weapon": "оружие", "money": "деньги", "storage": "склады",
    "residents": "жители", "builder": "строитель", "lumberjack": "лесоруб", "stonemason": "каменотёс", "miner": "шахтёр",
    "farmer": "земледелец", "hunter": "охотник", "guard": "стражник", "archer": "лучник", "craftsman": "ремесленник",
    "blacksmith": "кузнец", "healer": "лекарь", "armorer": "оружейник", "farm": "земледелие", "craft": "ремесло",
    "forage": "собирательство", "chop": "рубка леса", "quarry": "каменоломня", "mine": "шахта", "plant": "посадка",
    "train": "обучение", "housing": "жильё", "mining": "добыча", "crafts": "ремёсла", "military": "военное",
    "defense": "оборона", "other": "прочее", "build": "строительство", "stocks": "запасы", "production": "производство",
    "trade": "торговля", "map": "карта", "hero": "герой", "factions": "фракции", "chronicle": "хроника", "hold": "держать позицию",
    "follow": "следовать", "release": "распустить", "shelter": "укрыться", "alarm": "тревога", "attack": "атака",
    "retreat": "отступление", "patrol": "патруль", "rally": "сбор", "march": "поход", "lock": "замок/закрыто",
    "alert": "предупреждение", "check": "галочка", "clock": "часы/время", "worker": "работник", "home": "дом",
    "health": "здоровье", "enter": "вход", "exit": "выход", "rise": "рост", "fall": "падение", "pause": "пауза",
    "shield": "щит", "ally": "союзник", "neutral": "нейтрал", "settlement": "поселение", "camp": "лагерь", "chest": "сундук",
    "ruins": "руины", "power": "место силы", "raid": "набег", "view": "обзор", "hall": "ратуша", "mill": "мельница",
    "tower": "башня", "wall": "стена", "tavern": "таверна", "chapel": "часовня", "well": "колодец", "siege": "осада",
    "lodge": "домик разведчиков", "stable": "конюшня",
}
L = ["# Индекс ассетов макетов", "",
     "Фоны 1920x1080 без интерфейса, иконки 64x64 (пиксель-арт, масштабировать с `image-rendering: pixelated`), "
     "спрайты зданий и существ в натуральном размере атласа (рисуйте с масштабом 2-4x).", "",
     "## Фоны", "",
     "- `bg_town.png`: живой посёлок (около 20 зданий, частокол, башня, 60 жителей), общий план, 1920x1080, без HUD (снимок Godot, сцена life).",
     "- `bg_early.png`: ранний лагерь: костёр, пятеро жителей и герой на пустом лугу (собран из тайлов и объектов атласа, 1920x1080).",
     "- `bg_battle.png`: схватка орков с жителями у посёлка, крупный план x4, без HUD (снимок Godot, сцена life).", "",
     "## Иконки `icons/<id>.png` (64x64, 101 шт.)", ""]
for i in rep["icons"]:
    m = next((p for p in RU if i.startswith(p)), None)
    key = i[len(m):] if m else i
    L.append(f"- `{i}`: {RU.get(m, 'иконка')}: {NAMES.get(key, key)}")
L += ["", "## Здания `buildings/<id>_l<уровень>.png` (угол s3, уровни 1-3)", ""]
BN = {"house": "жилой дом", "storage": "склад", "campfire": "костёр", "mill": "мельница", "tower": "башня", "wall": "стена", "gate": "ворота",
      "barracks": "казарма", "castle": "замок", "tavern": "таверна", "forge": "кузница", "farm": "ферма", "sawmill": "лесопилка"}
for b in sorted(rep["buildings"]):
    bid = re.sub(r"_l\d$", "", b)
    L.append(f"- `{b}`: здание «{BN.get(bid, bid.replace('_', ' '))}», уровень {b[-1]}")
L += ["", "## Существа и объекты `creatures/<id>.png` (одно кадр, направление se)", ""]
for cid, src_id, size in json.loads((D / "assets/.creatures_report.json").read_text()):
    L.append(f"- `{cid}`: {src_id} ({size[0]}x{size[1]})")
(A / "INDEX.md").write_text("\n".join(L) + "\n", encoding="utf-8")
for p in (A / ".slice_report.json", A / ".creatures_report.json"):
    p.unlink()
print("done")
