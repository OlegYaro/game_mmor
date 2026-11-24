#!/usr/bin/env python3
"""Economy calculator (design audit stage 1B, brought up to wave 3).

Reads data/*.json and, when present, the bot runs of docs/audit/sim/runs, and writes docs/audit/economy_tables.md.
Read-only for the game: it never touches data/ or src/. Numbers taken from the C# code (not from data) are listed in
CODE_CONSTANTS with the file they live in, so the tables stay honest.

Wave 3 (V2 = A, К8, К11, К13, К15, R11): the trade prices follow from the work an item takes (section 4: LABOR_* below are the
model's inputs; the data's prices are checked against it), the market remembers (section 11), the soldiers' upkeep, the
luxury buildings, the era limits and the winter are tabled, and the gold of the bots' runs is put against its sinks.

Run: python3 tools/analysis/economy_calc.py
"""
import csv
import glob
import json
import math
import os

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUT = os.path.join(ROOT, "docs", "audit", "economy_tables.md")


def load(rel):
    with open(os.path.join(ROOT, rel), encoding="utf-8") as f:
        return json.load(f)["items"]


def one(rel):
    return load(rel)[0]


# ---------------------------------------------------------------- data
ECO = one("data/balance/economy.json")
TRADE = one("data/balance/trade.json")
HERO = one("data/balance/hero.json")
LOOT = one("data/balance/loot.json")
RAIDS = one("data/balance/raids.json")
REGROW = one("data/balance/regrowth.json")
TIME = one("data/balance/time.json")
FACT = one("data/balance/factions.json")
LABOR = one("data/balance/labor.json")
ITEMS = {i["id"]: i for i in load("data/items/basic.json")}
RECIPES = load("data/recipes/recipes.json")
BUILDINGS = load("data/buildings/buildings.json")
ERAS = load("data/eras/eras.json")
RACES = {r["id"]: r for r in load("data/races/races.json")}
UNITS = {u["id"]: u for u in load("data/combat/units.json")}
WORLD = one("data/worldgen/world.json")
TEMPLATES = load("data/settlements/templates.json")
ARMY = ECO.get("army", {"extraFoodPerDay": 0, "wageBase": 0, "wagePerCenterLevel": 0, "paysTax": True})
MARKET = TRADE.get("market")
SEASONS = TIME.get("seasons", [])
WINTER = next((s for s in SEASONS if s.get("winter")), None)

# ---------------------------------------------------------------- the labor model of the prices (wave 3, V2 = A)
# A worker-day is worth LABOR_GOLD_PER_DAY gold; a gatherer or farmer loses LABOR_WALK of the day to walking; ore pays
# LABOR_ORE_LOGISTICS for the vein far away (outpost, convoy). Buying costs LABOR_BUY × the work, selling brings LABOR_SELL ×.
LABOR_GOLD_PER_DAY = 80
LABOR_WALK = 1.5
LABOR_FIELD_WALK = 1.2
LABOR_ORE_LOGISTICS = 2.0
LABOR_BUY = 2.5
LABOR_SELL = 0.35

# ---------------------------------------------------------------- code constants (not in data)
CODE_CONSTANTS = [
    ("Часов в игровом дне", 24, "src/Core/Simulation/Calendar.cs (HoursPerDay)"),
    ("Базовая скорость работы, ‰", 1000, "src/Core/Jobs/JobBoard.cs (BaseSpeedPermille)"),
    ("Слава героя для прихода жителей", 0, "src/Core/Residents/Arrivals.cs (HeroFame = 0, волна 5)"),
    ("‰ шанса прихода за очко", 10, "src/Core/Residents/Arrivals.cs (PermillePerPoint)"),
    ("Броски прихода в день", "06:00 и, при шансе ≥ 600 ‰ и < 20 жителях, 15:00; пир открывает второй бросок со своим шансом", "src/Core/Residents/ResidentRules.cs (TryArrive)"),
    ("Ворота прихода (волна 3)", "с 4 жителей: урожай полей и пекарен ≥ еды всех с новичком; зимой — запас до конца зимы; без дров — никого", "src/Core/Residents/Arrivals.cs (GateOf)"),
    ("Налог", "налог × (жители − солдаты) × уровень центра", "src/Core/Economy/FoodSupply.cs (TaxPerDay)"),
    ("Жалованье (волна 3)", "(база + за уровень центра × уровень) × солдаты; без золота уходит один солдат в день", "src/Core/Economy/EconomyRules.cs (PayWages)"),
    ("Казна", "золото не лежит на складе; налог, продажи, жалованье, золото в стоимости зданий — через казну", "src/Core/Economy/Treasury.cs"),
    ("Выход жителя за действие", "max(1, ⌊выход героя × ‰⌋); время действия растянуто, чтобы темп был точно выход героя × ‰", "src/Core/Jobs/JobBoard.cs (ResidentGatherTicks)"),
    ("Торговля: что продаётся", "рюкзак героя и главные склады (склад аванпоста — нет, ECO-010)", "src/Core/Trade/TradeRules.cs (CountTradable)"),
    ("Рынок и караван (волна 3)", "одна память на город: проданное остаётся на рынке, запас и кошелёк возвращаются к норме на долю в день", "src/Core/Trade/MarketMemory.cs"),
    ("Цена сделки", "каждая единица по запасу до неё; ‰ в сумме, покупка вверх, продажа вниз", "src/Core/Trade/MarketMemory.cs (BuyMilli, SellMilli)"),
    ("Стрелы (волна 3)", "выстрел лучника игрока тратит доску с шансом 1/shotsPerAmmo (хэш стрелка и тика)", "src/Core/Combat/Ammo.cs"),
    ("Сезоны (волна 3)", "день → сезон по календарю; ничего не хранится", "src/Core/Economy/Seasons.cs"),
    ("Регенерация ягод и камня", "нет (только деревья: пень → саженец)", "src/Core/Tiles/TileChanges.cs"),
]

TPD = 9000  # ticks per day
assert TIME["ticksPerSecond"] * 60 * TIME["realMinutesPerGameDay"] == TPD
TPS = TIME["ticksPerSecond"]
TPH = TPD // 24
CARRY = ECO["carryCapacity"]
GOODS = {g["item"]: g for g in TRADE["goods"]}
LEVELS = TRADE["levels"]
YEAR = TIME["daysPerSeason"] * TIME["seasonsPerYear"]
GROW_SHARE = sum(1 for s in SEASONS if s.get("fieldsGrow", True)) / max(1, len(SEASONS)) if SEASONS else 1.0


def fmt(x, nd=1):
    if x is None:
        return "—"
    if isinstance(x, float):
        if math.isinf(x):
            return "∞"
        if abs(x - round(x)) < 1e-9:
            return str(int(round(x)))
        return f"{x:.{nd}f}"
    return str(x)


def unit_buy(item):
    g = GOODS.get(item)
    return g["buy"] / g.get("lot", 1) if g else None


def unit_sell(item):
    g = GOODS.get(item)
    return g["sell"] / g.get("lot", 1) if g else None


def value(amounts, price):
    total = 0
    for item, count in amounts:
        if item == "gold":
            total += count
            continue
        p = price(item)
        if p is None:
            return None
        total += p * count
    return total


def table(header, rows):
    out = ["| " + " | ".join(header) + " |", "| " + " | ".join("---" for _ in header) + " |"]
    for r in rows:
        out.append("| " + " | ".join(fmt(c) for c in r) + " |")
    return "\n".join(out)


md = []


def h(text):
    md.append("\n" + text + "\n")


def p(text):
    md.append(text + "\n")


bdef = {b["id"]: b for b in BUILDINGS}


def cost_of(bid, lvl):
    return [(c["item"], c["count"]) for c in bdef[bid]["levels"][lvl - 1].get("cost", [])]


def resident_rate(g):
    permille = ECO["residentGatherYieldPermille"]
    return TPD / g["ticksPerAction"] * g["yieldPerAction"] * permille / 1000


GATHER = {g["source"]: g for g in HERO["gathering"]}
wood_day = resident_rate(GATHER["tree"])
stone_day = resident_rate(GATHER["rock"])
berry_day = resident_rate(GATHER["berry_bush"])
veg = bdef["field"]["levels"][0]["work"]
veg_day = TPD / veg["cycleTicks"] * veg["yield"]
wheat = bdef["wheat_field"]["levels"][0]["work"]
wheat_day = TPD / wheat["cycleTicks"] * wheat["yield"]
mine = bdef["mine"]["levels"][0]["work"]
ore_day = TPD / mine["cycleTicks"] * mine["yield"]
recipe_by_id = {r["id"]: r for r in RECIPES}


def recipe_rate(rid, level=1):
    r = recipe_by_id[rid]
    speed = bdef[r["building"]]["levels"][level - 1]["work"]["craftSpeedPercent"]
    return TPD / (r["cycleTicks"] * 100 / speed)


# ---------------------------------------------------------------- header
p("# Экономика: таблицы расчётов (аудит 1B, обновлено в волне 3)")
p("Сгенерировано `tools/analysis/economy_calc.py` из `data/*.json` и прогонов ботов `docs/audit/sim/runs`. Не править руками: перезапустить скрипт. "
  f"Единицы: тик = 0,1 с; игровой день = {TPD} тиков = {TIME['realMinutesPerGameDay']} реальных минут; час = {TPH} тиков; год = {YEAR} дней. "
  "«Продажа» — что караван или рынок платит игроку, «покупка» — что платит игрок; цены сыпучих товаров заданы за лот (10 шт.), в таблицах — и за лот, и за штуку. "
  "Выход жителя — при скорости 1000 ‰ (навык 0) без ходьбы, если не сказано иное.")

h("## 0. Числа из кода (не из data)")
md.append(table(["Что", "Значение", "Где"], CODE_CONSTANTS))

# ---------------------------------------------------------------- items and prices
h("## 1. Предметы, цены и склад")
st_l1 = bdef["storage"]["levels"][0]["storage"]
rows = []
for iid, it in ITEMS.items():
    g = GOODS.get(iid)
    stock = [int(g["stock"] * L["stockPermille"] / 1000) if g and g["minLevel"] <= li else 0 for li, L in enumerate(LEVELS)] if g else None
    rows.append([iid, it["category"], it.get("foodValue", 0), "да" if it.get("perishable") else "нет", it["stackSize"],
                 f"{g['buy']}/{g['sell']} за {g.get('lot', 1)}" if g else None,
                 fmt(unit_buy(iid), 2) if g else None, fmt(unit_sell(iid), 2) if g else None,
                 f"{g['sell'] * 100 // g['buy']}%" if g else None,
                 "/".join(str(s) for s in stock) if stock else None,
                 (f"с ур. {g['minLevel']}" + (f", эпоха {g['minEra']}" if g.get("minEra") else "")) if g else None])
md.append(table(["Предмет", "Категория", "Еда", "Портится зимой", "Стек", "Покупка/продажа", "Купить за 1", "Продать за 1", "Продажа/покупка",
                 "Норма запаса ур.0/1/2", "Продают"], rows))
p("\nКошелёк города (и его каравана) по уровням: " + ", ".join(f"ур.{i}: {L['purse']}" for i, L in enumerate(LEVELS))
  + ". Специалисты: " + ", ".join(f"{s['profession']} {s['price']} (у каравана +{TRADE['specialistMarkupPercent']}%)" for s in TRADE["specialists"]) + ".")
if MARKET:
    lo, hi = MARKET["minPricePermille"], MARKET["maxPricePermille"]
    bad = [g["item"] for g in TRADE["goods"] if g["sell"] * hi >= g["buy"] * lo]
    p(f"\nИнвариант «нет выгодного круга» (К11): продажа × {hi} ‰ < покупка × {lo} ‰ для каждого товара — "
      + ("выполнен для всех." if not bad else "НАРУШЕН: " + ", ".join(bad) + "."))

# ---------------------------------------------------------------- gathering
h("## 2. Добыча: герой и жители")
rows = []
for g in HERO["gathering"]:
    permille = ECO["residentGatherYieldPermille"]
    res_yield = max(1, g["yieldPerAction"] * permille // 1000)
    res_ticks = g["ticksPerAction"] * res_yield * 1000 / (g["yieldPerAction"] * permille)
    hero_day = TPD / g["ticksPerAction"] * g["yieldPerAction"]
    rows.append([g["source"], g["item"], g["ticksPerAction"], g["yieldPerAction"], res_yield, fmt(res_ticks, 0), fmt(hero_day), fmt(resident_rate(g)),
                 fmt(resident_rate(g) * (unit_sell(g["item"]) or 0))])
md.append(table(["Узел", "Предмет", "Тиков у героя", "Герой за действие", "Житель за действие", "Тиков у жителя", "Герой в день", "Житель в день",
                 "Житель: золото/день по продаже"], rows))
p(f"\nВолна 3 (ECO-018): житель — ровно {ECO['residentGatherYieldPermille']} ‰ героя: дерево и камень 1 за действие героя, ягода — 1 за пять действий "
  f"({fmt(berry_day)} в день против {fmt(veg_day)} у фермера на поле); кусты не отрастают, зимой ягод нет.")

rows = []
for b in BUILDINGS:
    w = b["levels"][0].get("work")
    if w and w.get("cycleTicks"):
        per_day = TPD / w["cycleTicks"] * w["yield"]
        item = w.get("item", "ore")
        rows.append([b["id"], w["job"], w.get("item", "ore (жила)"), w["slots"], w["cycleTicks"], w["yield"], fmt(per_day), fmt(per_day * GROW_SHARE) if w["job"] == "farm" else fmt(per_day),
                     fmt(per_day * ITEMS[item].get("foodValue", 0)), fmt(per_day * (unit_sell(item) or 0))])
h("### Поля и рудник (на работника)")
md.append(table(["Здание", "Работа", "Предмет", "Мест", "Цикл, тиков", "Выход", "В день", "В среднем за год (зимой поля спят)", "Еды в день", "Золото/день по продаже"], rows))

# ---------------------------------------------------------------- labor prices
h("## 3. Цены из труда (волна 3, V2 = A)")
p(f"Модель: рабочий день стоит {LABOR_GOLD_PER_DAY} зол.; добытчик теряет на ходьбу ×{LABOR_WALK}, фермер ×{LABOR_FIELD_WALK}, руда — ×{LABOR_ORE_LOGISTICS} "
  f"(жила далеко: аванпост и конвой); переработка = входы + день мастерской I / её выход. Покупка у каравана = ×{LABOR_BUY} цены труда, продажа ×{LABOR_SELL}. "
  "Данные (`trade.json`) округлены от модели и проверены ботом; столбец «данные/модель» показывает расхождение.")
labor = {
    "wood": LABOR_GOLD_PER_DAY * LABOR_WALK / wood_day,
    "stone": LABOR_GOLD_PER_DAY * LABOR_WALK / stone_day,
    "berries": LABOR_GOLD_PER_DAY * LABOR_WALK / berry_day,
    "vegetable": LABOR_GOLD_PER_DAY * LABOR_FIELD_WALK / veg_day,
    "wheat": LABOR_GOLD_PER_DAY * LABOR_FIELD_WALK / wheat_day,
    "ore": LABOR_GOLD_PER_DAY * LABOR_ORE_LOGISTICS / ore_day,
}
for _ in range(3):
    for r in RECIPES:
        out = r["outputs"][0]
        ins = sum(i["count"] * labor.get(i["item"], 0) for i in r["inputs"])
        work = LABOR_GOLD_PER_DAY / recipe_rate(r["id"])
        labor[out["item"]] = (ins + work) / out["count"]
rows = []
for iid in GOODS:
    c = labor.get(iid)
    if c is None:
        continue
    rows.append([iid, fmt(c, 2), fmt(c * LABOR_BUY, 2), fmt(unit_buy(iid), 2), fmt(unit_buy(iid) / (c * LABOR_BUY), 2),
                 fmt(c * LABOR_SELL, 2), fmt(unit_sell(iid), 2), fmt(unit_sell(iid) / (c * LABOR_SELL), 2) if c else None])
md.append(table(["Товар", "Труд, зол.", "Покупка по модели", "Покупка в данных", "Данные/модель", "Продажа по модели", "Продажа в данных", "Данные/модель"], rows))

# ---------------------------------------------------------------- recipes
h("## 4. Мастерские: добавленная стоимость и окупаемость")
rows = []
for r in RECIPES:
    b = bdef[r["building"]]
    ins = [(i["item"], i["count"]) for i in r["inputs"]]
    outs = [(o["item"], o["count"]) for o in r["outputs"]]
    vin, vout = value(ins, unit_sell), value(outs, unit_sell)
    add = vout - vin
    cpd = recipe_rate(r["id"])
    build = value(cost_of(r["building"], 1), unit_sell)
    rows.append([r["id"], r["building"], " + ".join(f"{c} {i}" for i, c in ins), " + ".join(f"{c} {i}" for i, c in outs), fmt(cpd, 2),
                 fmt(vin, 2), fmt(vout, 2), fmt(vout / vin, 2) if vin else "—", fmt(add * cpd, 1), fmt(build / (add * cpd), 1) if add > 0 else "∞"])
md.append(table(["Рецепт", "Мастерская", "Вход", "Выход", "Циклов/день (I)", "Вход по продаже", "Выход по продаже", "Выход/вход", "Добавка/день",
                 "Окупаемость I, дней (стройка по продаже)"], rows))
p("\nК11 и ECO-004: переработка продаётся дороже входа — доска, блок, мука, слиток не «ворота», а заработок; окупаемость лесопилки, мельницы и "
  "плавильни ниже 10 дней (цель волны 3). Окупаемость улучшений II–III считает их золото вместе с сырьём:")
rows = []
for bid in ["sawmill", "stonecutter", "smelter", "forge", "mill", "bakery"]:
    rid = next(r for r in RECIPES if r["building"] == bid and not r.get("alternative"))
    outs = [(o["item"], o["count"]) for o in rid["outputs"]]
    ins = [(i["item"], i["count"]) for i in rid["inputs"]]
    add = (value(outs, unit_sell) - value(ins, unit_sell)) * TPD / rid["cycleTicks"]
    c2, c3 = value(cost_of(bid, 2), unit_sell), value(cost_of(bid, 3), unit_sell)
    rows.append([bid, fmt(c2, 0), fmt(c2 / (add * 0.5), 1) if add > 0 else "∞", fmt(c3, 0), fmt(c3 / (add * 0.5), 1) if add > 0 else "∞"])
md.append(table(["Мастерская", "Цена I→II (зол., с золотом)", "Окупаемость II, дней", "Цена II→III", "Окупаемость III, дней"], rows))

# ---------------------------------------------------------------- worker value
h("## 5. Работник в день: что выгоднее делать (по продаже)")
rows = []
for g in HERO["gathering"]:
    d = resident_rate(g)
    rows.append([f"житель: {g['source']}", g["item"], fmt(d), fmt(d * (unit_sell(g["item"]) or 0), 1), fmt(d * ITEMS[g["item"]].get("foodValue", 0))])
for b in BUILDINGS:
    w = b["levels"][0].get("work")
    if w and w.get("cycleTicks"):
        it = w.get("item", "ore")
        d = TPD / w["cycleTicks"] * w["yield"]
        rows.append([f"житель: {b['id']}", it, fmt(d), fmt(d * unit_sell(it), 1), fmt(d * ITEMS[it].get("foodValue", 0))])
for r in RECIPES:
    cpd = recipe_rate(r["id"])
    outs = [(o["item"], o["count"]) for o in r["outputs"]]
    ins = [(i["item"], i["count"]) for i in r["inputs"]]
    rows.append([f"ремесленник: {r['id']} (I)", outs[0][0], fmt(cpd * outs[0][1], 1), fmt((value(outs, unit_sell) - value(ins, unit_sell)) * cpd, 1),
                 fmt(cpd * outs[0][1] * ITEMS[outs[0][0]].get("foodValue", 0), 1)])
md.append(table(["Кто и что", "Предмет", "Штук в день", "Золото/день (добавка для мастерских)", "Еды/день"], rows))
p("\nНалог с одного мирного жителя в день: " + ", ".join(f"центр ур.{l}: {ECO['taxPerResidentPerDay'] * l} зол." for l in (1, 2, 3))
  + ". Продажа ограничена кошельком города (раздел 11), налог — нет.")

# ---------------------------------------------------------------- buildings
h("## 6. Здания: стоимость, золото, пределы эпох")
era_names = [e["id"] for e in ERAS]
rows = []
for b in BUILDINGS:
    if b.get("playerBuildable") is False:
        continue
    lim = b.get("eraLimits")
    for lvl, L in enumerate(b["levels"], 1):
        cost = [(c["item"], c["count"]) for c in L.get("cost", [])]
        req = ",".join(f"{q['kind']}={q['value']}" for q in L.get("requirements", []))
        extra = []
        if "capacity" in L:
            extra.append(f"жильё {L['capacity']}")
        if "storage" in L:
            extra.append(f"склад {L['storage']}")
        if "work" in L:
            w = L["work"]
            extra.append(f"{w['job']} ×{w['slots']}" + (f" {w['craftSpeedPercent']}%" if "craftSpeedPercent" in w else ""))
        if "luxury" in L:
            x = L["luxury"]
            extra.append(f"странники +{x['arrivalPoints']}, пир {x['feastGoldPerResident']} зол./жит. в день {x['feastDayOfWeek'] + 1}")
        rows.append([b["id"], lvl, ", ".join(f"{c} {i}" for i, c in cost), fmt(value(cost, unit_sell), 0), next((c for i, c in cost if i == "gold"), 0),
                     req, "; ".join(extra), "/".join(str(x) for x in lim) if (lim and lvl == 1) else ""])
md.append(table(["Здание", "Ур.", "Стоимость", "Стоимость по продаже", "Из них золото", "Требования", "Что даёт",
                 "Предел по эпохам (" + "/".join(era_names) + ")"], rows))
h("### Цена места в доме: улучшение против нового дома")
rows = []
house = bdef["house"]["levels"]
rows.append(["новый дом I", house[0]["capacity"], fmt(value(cost_of("house", 1), unit_sell), 1), fmt(value(cost_of("house", 1), unit_sell) / house[0]["capacity"], 1)])
for lvl in range(2, len(house) + 1):
    gain = house[lvl - 1]["capacity"] - house[lvl - 2]["capacity"]
    c = value(cost_of("house", lvl), unit_sell)
    rows.append([f"улучшение {lvl - 1}→{lvl}", gain, fmt(c, 1), fmt(c / gain, 1)])
md.append(table(["Вариант", "Мест", "Цена по продаже", "За место"], rows))
lim = bdef["house"]["eraLimits"]
p("\nПредел домов по эпохам " + "/".join(str(x) for x in lim) + " (" + "/".join(era_names) + "): мест на уровне I "
  + "/".join(str(x * house[0]["capacity"]) for x in lim) + ", на уровне III " + "/".join(str(x * house[-1]["capacity"]) for x in lim)
  + ". У предела дом растёт только улучшением (SIM-024: улучшение снова нужно), дальше — следующая эпоха.")

# ---------------------------------------------------------------- food and winter
h("## 7. Еда и зима (V3 = A, К15)")
need = ECO["foodPerResidentPerDay"]
extra = ARMY["extraFoodPerDay"]
p(f"Житель ест {need} в день, солдат — {need + extra}. Год {YEAR} дней; поля растут {fmt(GROW_SHARE * 100, 0)} % года, "
  + (f"зима {TIME['daysPerSeason']} дн. (дни {', '.join(str(d) for d in range(YEAR) if SEASONS[d // TIME['daysPerSeason']].get('winter'))} каждого года): "
     f"дрова {WINTER['firewoodPerResidentPermille'] / 1000} на жителя в день, порча {WINTER['spoilPermille'] / 10} % в день у овощей и ягод, работа без дров ×{WINTER['coldSlowdownPermille'] / 1000}, "
     f"походы ×{WINTER['travelPermille'] / 1000} скорости, набегов нет." if WINTER else "зимы нет."))
rows = []
for n, soldiers in [(4, 0), (8, 2), (16, 4), (25, 6), (40, 10), (60, 16), (100, 25)]:
    day_need = n * need + soldiers * extra
    farmers_now = math.ceil(day_need / veg_day)
    farmers_year = math.ceil(day_need / (veg_day * GROW_SHARE * 0.85))
    winter_food = day_need * TIME["daysPerSeason"]
    firewood = math.ceil(n * (WINTER["firewoodPerResidentPermille"] if WINTER else 0) / 1000) * TIME["daysPerSeason"]
    rows.append([n, soldiers, day_need, farmers_now, farmers_year, f"{farmers_year * 100 // n}%", winter_food, math.ceil(winter_food / 100), math.ceil(winter_food / 200), firewood])
md.append(table(["Жителей", "Из них солдат", "Еды в день", "Фермеров без зимы", "Фермеров с зимой и ходьбой (×0,85)", "Доля", "Еды на зиму",
                 "Стеков овощей", "Стеков хлеба (×2)", "Дров на зиму"], rows))
bread = ITEMS["bread"].get("foodValue", 1)
flour = recipe_rate("recipe_flour")
bakes = recipe_rate("recipe_bread")
bread_food = min(wheat_day / 2, flour, bakes) * 2 * bread
workers = wheat_day / 2 / max(1, min(wheat_day / 2, flour, bakes)) and (min(wheat_day / 2, flour, bakes) * 2 / wheat_day + min(wheat_day / 2, flour, bakes) / flour + min(wheat_day / 2, flour, bakes) / bakes)
h("### Хлеб против овощей")
rows = [
    ["фермер на овощах", fmt(veg_day), 1, fmt(veg_day), "портятся зимой", fmt(100 * ITEMS["vegetable"].get("foodValue", 1))],
    ["пшеница + мельница I + пекарня I", fmt(bread_food), fmt(workers, 2), fmt(bread_food / workers, 1), "не портится", fmt(100 * bread)],
    ["то же, мельница и пекарня II", fmt(min(wheat_day / 2 * 2, recipe_rate('recipe_flour', 2), recipe_rate('recipe_bread', 2)) * 2 * bread), "", "", "", ""],
]
md.append(table(["Схема", "Еды в день", "Работников", "Еды на работника", "Зимой", "Еды в стеке склада"], rows))
p(f"\nХлеб кормит ×{bread} и не портится: зимний запас хлеба вдвое меньше места на складе и не теряет {WINTER['spoilPermille'] / 10 if WINTER else 0} % в день; "
  "на работника цепочка теперь не хуже поля (ECO-006, CON-003).")

# ---------------------------------------------------------------- iron
h("## 8. Руда, слитки, оружие: произвести или купить")
ore_offer = GOODS["ore"]
rows = []
for item, labor_days in [("ore", 1 / ore_day), ("ingot", 2 / ore_day + 1 / wood_day + 1 / recipe_rate("recipe_ingot")),
                         ("sword", 4 / ore_day + 2 / wood_day + 2 / recipe_rate("recipe_ingot") + 1 / recipe_rate("recipe_sword")),
                         ("bow", 6 / wood_day + 3 / recipe_rate("recipe_lumber") + 1 / recipe_rate("recipe_bow"))]:
    g = GOODS[item]
    rows.append([item, fmt(labor_days, 3), fmt(unit_buy(item), 1), fmt(unit_buy(item) / (labor_days * LABOR_GOLD_PER_DAY), 1),
                 f"ур. {g['minLevel']}" + (f", эпоха {g['minEra']}" if g.get("minEra") else "")])
md.append(table(["Товар", "Труд, рабочих дней", "Купить за 1", "Покупка/труд", "Продают с"], rows))
if MARKET:
    step = MARKET["stepPermille"] / 1000
    rows = []
    for item, counts in [("ore", [4, 8, 12]), ("sword", [1, 2, 3])]:
        g = GOODS[item]
        normal = int(g["stock"] * LEVELS[1]["stockPermille"] / 1000)
        for n in counts:
            total = sum(g["buy"] / g.get("lot", 1) * min(MARKET["maxPricePermille"] / 1000, 1 + step * i / g.get("lot", 1)) for i in range(n))
            rows.append([item, normal, n, fmt(math.ceil(total), 0), fmt(total / n, 1)])
    md.append(table(["Товар", "Норма у города ур.1", "Купить подряд", "Итого, зол.", "За штуку"], rows))
p("\nК11: каждая купленная единица дорожает на десятую лота; 12 руды подряд стоят ≈ в полтора раза дороже первой. Руду возят только города (ур. ≥ 1, "
  "с 10-го дня), мечи, луки и слитки — когда поселение игрока стало городом: свой рудник и аванпост — главный путь к железу (SIM-008).")

# ---------------------------------------------------------------- gold
h("## 9. Золото: доход и стоки")
tax = ECO["taxPerResidentPerDay"]
wage = lambda lvl: ARMY["wageBase"] + ARMY["wagePerCenterLevel"] * lvl
rows = []
for lvl in (1, 2, 3):
    rows.append([lvl, tax * lvl, wage(lvl), wage(lvl) + (0 if ARMY.get("paysTax") else tax * lvl), need + extra])
md.append(table(["Уровень центра", "Налог мирного жителя/день", "Жалованье солдата/день", "Солдат дороже мирного на (золото/день)", "Солдат ест/день"], rows))
p("\nК8: солдат налог не платит и получает жалованье, поэтому ни на одном уровне центра не приносит дохода. Без золота в казне в день уходит один солдат.")
lux = [(b["id"], b["levels"][0]["luxury"]) for b in BUILDINGS if b["levels"][0].get("luxury")]
p("Роскошь (К13): " + "; ".join(f"{bid} — пир {x['feastGoldPerResident']} зол. на жителя раз в неделю (при 40 жителях {40 * x['feastGoldPerResident']} в неделю), "
                              f"странники +{x['arrivalPoints'] * 10} ‰, пир открывает второй бросок с шансом {x['feastArrivalPoints'] * 10} ‰" for bid, x in lux) + ".")
gold_levels = [(b["id"], lvl, c["count"]) for b in BUILDINGS for lvl, L in enumerate(b["levels"], 1) for c in L.get("cost", []) if c["item"] == "gold"]
p("Золото в стройке: " + ", ".join(f"{bid} {lvl} — {n}" for bid, lvl, n in gold_levels) + f"; всего {sum(n for _, _, n in gold_levels)} за одну постройку каждого.")
runs = sorted(f for f in glob.glob(os.path.join(ROOT, "docs", "audit", "sim", "runs", "design_normal_s*.csv")) if not f.endswith(".meta.csv"))
if runs:
    h("### Бот «design»: золото по дням (normal, все seed)")
    rows = []
    for day in (10, 30, 60):
        vals = []
        for f in runs:
            data = list(csv.DictReader(open(f, encoding="utf-8-sig")))
            row = next((r for r in data if int(r["day"]) == day), None)
            if row:
                vals.append(row)
        if not vals:
            continue
        avg = lambda k: sum(float(v[k]) for v in vals) / len(vals)
        rows.append([day, fmt(avg("population"), 0), fmt(avg("taxed_gold"), 0), fmt(avg("sold_gold"), 0), fmt(avg("bought_gold"), 0), fmt(avg("gold"), 0)])
    md.append(table(["День", "Жителей", "Налог всего", "Продано всего", "Куплено всего", "В казне"], rows))
    p("\nРазница «налог + продажи − покупки − казна» — это жалованье, праздники, золото в зданиях и найм.")

# ---------------------------------------------------------------- market memory
if MARKET:
    h("## 10. Рынок с памятью (К11)")
    restore = MARKET["restorePermillePerDay"] / 1000
    p(f"Запас и кошелёк возвращаются к норме на {fmt(restore * 100, 0)} % нормы в день; каждый лот ниже нормы — +{MARKET['stepPermille'] / 10} % к цене, выше — −; "
      f"цена в пределах ×{MARKET['minPricePermille'] / 1000}…×{MARKET['maxPricePermille'] / 1000}. Дешёвые товары города ×{MARKET['cheapPermille'] / 1000} "
      f"({MARKET['cheapCount']} из {', '.join(MARKET['cheapGoods'])}), нужные ×{MARKET['wantedPermille'] / 1000} ({MARKET['wantedCount']} из {', '.join(MARKET['wantedGoods'])}).")
    g = GOODS["wood"]
    normal = g["stock"]
    rows = []
    for stock in [0, normal // 4, normal // 2, normal, normal * 2, normal * 4]:
        pm = min(MARKET["maxPricePermille"], max(MARKET["minPricePermille"], 1000 + MARKET["stepPermille"] * (normal - stock) // g.get("lot", 1)))
        rows.append([stock, pm, fmt(g["buy"] * pm / 1000, 1), fmt(g["sell"] * pm / 1000, 1)])
    md.append(table(["Дерево на рынке (норма 60)", "Цена, ‰", "Купить лот", "Продать лот"], rows))
    rows = []
    for li, L in enumerate(LEVELS):
        rows.append([li, L["purse"], fmt(L["purse"] * restore, 0), fmt(L["purse"] * restore * 60, 0)])
    md.append(table(["Уровень города", "Кошелёк", "Возвращается в день", "За 60 дней (предел продаж одному городу без покупок)"], rows))

# ---------------------------------------------------------------- arrivals
h("## 11. Рост населения")
pts = ECO["arrivalFreeSlotPoints"] * ECO["arrivalMaxSlots"] + ECO["arrivalFoodPoints"] + ECO["arrivalNoRaidPoints"]
rows = []
for era_i, era in enumerate(ERAS):
    ep = ECO["arrivalEraPoints"][era_i]
    ch = min((pts + ep) * 10, ECO["arrivalChanceCapPermille"])
    rows.append([era["id"], f"{era['minPopulation']}–{era['maxPopulation']}", ep, pts + ep, ch])
md.append(table(["Эпоха", "Население", "Очки эпохи", "Очки максимум", "Шанс ‰ (06:00)"], rows))
p(f"\nВолна 3 (AL9): с {ECO.get('arrivalHarvestFromPopulation', 0)} жителей странник приходит, только если урожай полей и пекарен кормит всех с ним "
  "(запас не зовёт); зимой — если запаса хватит до конца зимы; в холодную деревню (нет дров) — никто. Без полей деревня не растёт, а не голодает (spam_house, no_farms).")

# ---------------------------------------------------------------- raids
h("## 12. Набеги против возможностей экономики")
p("V1-C (волна 2): размер — от лагеря (очки уровня × сложность × адаптация, ≤ 600 ‰ гарнизона, ≤ потолка по населению), частота — от готовых товаров и "
  "четверти казны; зимой набегов нет (волна 3).")
caps = RAIDS["populationCaps"]
orc = RACES["orc"]["settlementLevels"]
rows = []
for n in [5, 16, 25, 40, 60]:
    cap = max(c["points"] for c in caps if c["residents"] <= n)
    for lvl in orc:
        pts_lvl = min(lvl["raidPoints"], lvl["garrison"] * RAIDS["maxGarrisonSharePermille"] // 1000, cap)
        rows.append([n, lvl["id"], lvl["fromDay"], cap, pts_lvl, fmt(pts_lvl / UNITS["orc_warrior"]["power"], 1),
                     fmt(pts_lvl / UNITS["orc_warrior"]["power"] / 1.4, 1)])
md.append(table(["Жителей", "Лагерь", "С дня", "Потолок по населению", "Набег, очков", "≈ орков-воинов", "Солдат с башнями на равный бой (≈ орки / 1,4)"], rows))
p("\nСолдат стоит еды за двоих и жалованья (раздел 9): 10 солдат при 40 жителях — ещё ≈2 фермера и ≈40 зол. в день при центре III.")

# ---------------------------------------------------------------- sources and sinks
h("## 13. Источники и стоки каждого предмета")
rows = []
for iid, it in ITEMS.items():
    src, snk = [], []
    for g in HERO["gathering"]:
        if g["item"] == iid:
            src.append(f"сбор ({g['source']})")
    for b in BUILDINGS:
        w = b["levels"][0].get("work")
        if w and w.get("item") == iid:
            src.append(f"поле {b['id']}")
    if iid == "ore":
        src.append("рудник на жиле")
    for r in RECIPES:
        if any(o["item"] == iid for o in r["outputs"]):
            src.append(f"рецепт {r['id']}")
        if any(i["item"] == iid for i in r["inputs"]):
            snk.append(f"рецепт {r['id']}")
    for t in LOOT["tables"]:
        if any(e["item"] == iid for e in t["items"]) or iid == "gold":
            src.append(t["poi"])
    if any(any(l["item"] == iid for l in t["plunderLoot"]) for t in TEMPLATES):
        src.append("грабёж")
    if iid in GOODS:
        src.append("покупка")
        snk.append("продажа")
    if iid == "gold":
        src.append("налог, продажа")
        snk.append("покупка, найм, жалованье, пиры, улучшения II–III")
    users = sorted({b["id"] for b in BUILDINGS for L in b["levels"] for c in L.get("cost", []) if c["item"] == iid})
    if users:
        snk.append(f"стройка ({len(users)} зданий)")
    if it.get("foodValue", 0) > 0:
        snk.append("еда")
    if it.get("perishable"):
        snk.append("порча зимой")
    if WINTER and iid == TIME.get("firewoodItem", "wood"):
        snk.append("дрова зимой")
    if any(u.get("ammoItem") == iid for u in UNITS.values()):
        snk.append("стрелы лучников")
    if iid in ("sword", "bow"):
        snk.append("найм солдата")
    snk.append("набег (самый ценный стек)")
    recurring = "да" if (it.get("foodValue", 0) > 0 or iid in ("wheat", "flour", "ore", "ingot", "sword", "bow", "gold")) else (
        "дрова зимой и топливо плавильни" if iid == "wood" else "стрелы и луки" if iid == "lumber" else "нет")
    rows.append([iid, "; ".join(dict.fromkeys(src)), "; ".join(snk), recurring])
md.append(table(["Предмет", "Источники", "Стоки", "Постоянный сток"], rows))

# ---------------------------------------------------------------- iteration 2: sinks of the ladder (wave 0, stream 0-5)
# Everything below is computed from data/*.json; where a number would have to be invented (units and buildings of
# waves 3a/4a: mantlet, ballista, catapult, rider, siege workshop, stable, lodge) the cell stays "—" until the step 0 of
# that wave fills the data and the script is run again.
ERA_IDS = [e["id"] for e in ERAS]


def priced(amounts, price=unit_buy):
    """(gold value at the given unit price, the items that have no price) of [(item, count)]."""
    total, missing = 0.0, []
    for item, count in amounts:
        if item == "gold":
            total += count
        elif price(item) is not None:
            total += price(item) * count
        else:
            missing.append(f"{item} {count}")
    return total, missing


def level_cost(b, lvl):
    return [(c["item"], c["count"]) for c in b["levels"][lvl - 1].get("cost", [])]


def level_era(b, lvl):
    L = b["levels"][lvl - 1]
    if L.get("era"):
        return L["era"]
    for r in L.get("requirements", []):
        if r["kind"] == "era":
            return r["value"]
    return None


h("## 14. Стоки лестницы (итерация 2, волна 0)")
p("Что поселение обязано построить и улучшить, чтобы пройти лестницу эпох. «Новые места» — прирост лимита `eraLimits` здания в этой эпохе против прошлой; "
  "цена — уровень I каждого здания × прирост; стоимость в золоте — по цене покупки товара (раздел 1), товары без цены перечислены отдельно. "
  "Улучшения II–III и центры считаются по требованию эпохи в данных.")
rows = []
detail = {}
for ei, eid in enumerate(ERA_IDS):
    tot = {}
    cnt = 0
    for b in BUILDINGS:
        lim = b.get("eraLimits")
        if not lim or len(lim) <= ei:
            continue
        delta = lim[ei] - (lim[ei - 1] if ei else 0)
        if delta <= 0:
            continue
        cnt += delta
        for item, n in level_cost(b, 1):
            tot[item] = tot.get(item, 0) + n * delta
        detail.setdefault(eid, []).append((b["id"], delta))
    gold, missing = priced(list(tot.items()))
    rows.append([eid, cnt, ", ".join(f"{k} {v}" for k, v in sorted(tot.items())), fmt(gold, 0), ", ".join(missing) or "—"])
md.append(table(["Эпоха", "Новых мест зданий", "Материалы уровня I", "В золоте (покупка)", "Без цены"], rows))
p("\nНовые места по эпохам: " + "; ".join(f"{eid}: " + ", ".join(f"{b} +{d}" for b, d in v) for eid, v in detail.items()) + ".")
rows = []
for b in BUILDINGS:
    for lvl in range(2, len(b["levels"]) + 1):
        gold, missing = priced(level_cost(b, lvl))
        rows.append([b["id"], lvl, level_era(b, lvl), ", ".join(f"{i} {n}" for i, n in level_cost(b, lvl)), fmt(gold, 0)])
md.append(table(["Здание", "Уровень", "Эпоха", "Цена", "В золоте"], rows))
by_era = {}
for b in BUILDINGS:
    for lvl in range(2, len(b["levels"]) + 1):
        by_era[level_era(b, lvl)] = by_era.get(level_era(b, lvl), 0) + priced(level_cost(b, lvl))[0]
NOERA = "без требования эпохи"
p("\nУлучшения II–III по эпохам (золото-эквивалент по цене покупки): " + ", ".join(f"{k or NOERA}: {fmt(v, 0)}" for k, v in by_era.items()) + ".")
gold_sinks = {}
for b in BUILDINGS:
    for lvl in range(1, len(b["levels"]) + 1):
        for item, n in level_cost(b, lvl):
            if item == "gold":
                gold_sinks.setdefault(level_era(b, lvl), []).append((b["id"], lvl, n))
p("Золото прямо в стройке по эпохам: " + "; ".join(f"{k or NOERA}: " + ", ".join(f"{bid} {lvl} — {n}" for bid, lvl, n in v) for k, v in gold_sinks.items()) + ".")
rows = []
SIEGE = one("data/balance/siege.json")
for e in SIEGE.get("engines", []):
    gold, missing = priced([(c["item"], c["count"]) for c in e["cost"]])
    rows.append([e["unit"], e["building"], ", ".join(f"{c['item']} {c['count']}" for c in e["cost"]), fmt(gold, 0), e["buildTicks"], e["maxCount"]])
p("\nОсадные машины и снаряжение из данных:")
md.append(table(["Машина", "Где строится", "Цена", "В золоте", "Тиков", "Не более"], rows))
p("\nЛестница штурма " + ", ".join(f"{c['item']} {c['count']}" for c in SIEGE["ladderCost"]) + " за штуку; котёл: установка "
  + ", ".join(f"{c['item']} {c['count']}" for c in SIEGE["oil"]["fitCost"]) + ", залп "
  + ", ".join(f"{c['item']} {c['count']}" for c in SIEGE["oil"]["pourCost"]) + ".")
p("\nНовые стоки лестницы (волна 4b: числа из данных, золото-эквивалент по цене покупки, «золотом» — только строка `gold`):")


def costs(items):
    return ", ".join(f"{c['item']} {c['count']}" for c in items)


def gold_only(items):
    return sum(c["count"] for c in items if c["item"] == "gold")


def engine_row(unit):
    e = next(x for x in SIEGE["engines"] if x["unit"] == unit)
    return costs(e["cost"]), fmt(priced([(c["item"], c["count"]) for c in e["cost"]])[0], 0)


def building_row(bid):
    cost = level_cost(bdef[bid], 1)
    return ", ".join(f"{i} {n}" for i, n in cost), fmt(priced(cost)[0], 0)


CHARTERS = one("data/balance/charters.json")
CAMPAIGN = one("data/balance/campaign.json")
COMBAT_ROWS = load("data/balance/combat.json")
RIDERS = next(c["riders"] for c in COMBAT_ROWS if "riders" in c)
TAVERN = bdef["tavern"]["levels"][0]["tavern"]
SCOUTING = CAMPAIGN["scouting"]
sink_rows = []
for name, bid in [("Осадная мастерская", "siege_workshop"), ("Хижина следопытов", "scout_lodge"), ("Конюшня", "stable")]:
    cost, gold = building_row(bid)
    sink_rows.append([name, level_era(bdef[bid], 1), cost, gold, "один раз; предел эпох " + "/".join(str(x) for x in bdef[bid]["eraLimits"])])
for name, unit, era in [("Мантелет", "siege_mantlet", "город"), ("Баллиста", "siege_ballista", "город"), ("Катапульта (по чертежу)", "siege_catapult", "крепость")]:
    cost, gold = engine_row(unit)
    sink_rows.append([name, era, cost, gold, "за штуку; чертёж катапульты — руины, трофей лагеря или покупка у друга (loot.json engineBlueprints)"])
sink_rows.append(["Всадник", "город", f"{RIDERS['goldCost']} зол. + {RIDERS['upkeepGoldPerDay']} в день", RIDERS["goldCost"], f"не более {RIDERS['places']} в конюшне"])
sink_rows.append(["Слух таверны", "деревня", f"{TAVERN['rumourGold']} зол.", TAVERN["rumourGold"], f"раз в {TAVERN['rumourCooldownDays']} дн.; открывает ближайшие руины"])
sink_rows.append(["Ветеран таверны", "город / крепость", " / ".join(str(x) for x in TAVERN["veteranGoldByEra"][2:]) + " зол.", TAVERN["veteranGoldByEra"][2],
                  f"раз в {TAVERN['veteranCooldownDays']} дн.; нужно место в казарме"])
sink_rows.append(["Смена грамоты", "город", f"{CHARTERS['switchGold']} зол. (первая бесплатно)", CHARTERS["switchGold"], f"эффекты новой через {CHARTERS['delayDays']} дн."])
sink_rows.append(["Следопыт", "деревня", "труд жителя на время похода (" + str(SCOUTING["ticksPerTile"]) + " тиков на клетку, взгляд " + str(SCOUTING["lookTicks"]) + ")",
                  0, f"потеря {SCOUTING['lossPermille']} ‰, при сборе набега {SCOUTING['gatheringLossPermille']} ‰"])
md.append(table(["Сток", "Эпоха", "Цена", "В золоте", "Ограничение"], sink_rows))

h("## 15. Золото по эпохам (итерация 2, волна 0)")
p("Доход и расход казны по уровню центра (центр уровня N открывает эпоху: деревня — I, город — II, крепость — III). Население — потолок эпохи из `eras.json`; "
  "солдат платит жалованье и не платит налог. Казарм столько, сколько разрешает эпоха, мест в казарме — `garrison.slots`.")
barr = bdef["barracks"]
slots = barr["levels"][0]["garrison"]["slots"]
rows = []
for i, lvl_era in enumerate(["village", "town", "fortress"], 1):
    era = next(e for e in ERAS if e["id"] == lvl_era)
    ei = ERA_IDS.index(lvl_era)
    pop = era.get("populationCap") or ECO["maxResidents"]
    seats = barr["eraLimits"][ei] * slots
    soldiers = min(seats, pop)
    civilians = pop - soldiers
    income = tax * i * civilians
    pay = wage(i) * soldiers
    rows.append([i, lvl_era, pop, seats, civilians, tax * i, fmt(income, 0), wage(i), fmt(pay, 0), fmt(income - pay, 0)])
md.append(table(["Центр", "Эпоха", "Предел жителей (populationCap)", "Мест в казармах", "Мирных", "Налог с жителя", "Налог в день",
                 "Жалованье солдата", "Жалованье в день", "Налог − жалованье"], rows))
p(f"\nНаселение берётся из `populationCap` эпохи; у крепости предела нет, взят общий потолок `maxResidents` {ECO['maxResidents']}. Все цифры за один игровой день.")
src_rows = []
tabs = {t["poi"]: t for t in LOOT["tables"]}
for poi, t in tabs.items():
    src_rows.append([f"Находка: {poi}", f"{t['goldMin']}–{t['goldMax']} зол. + {t['goldPerHundredTiles']} за 100 клеток от старта", "разово, один раз на точку"])
for t in TEMPLATES:
    g = next((l for l in t.get("plunderLoot", []) if l["item"] == "gold"), None)
    if g:
        src_rows.append([f"Грабёж: {t['id']}", f"{g['min']}–{g['max']} зол.", "разово; лагерь восстанавливается за plunderRecoveryDays " + str(FACT["plunderRecoveryDays"])])
sub = FACT["subjugation"]
src_rows.append(["Дань подчинённого лагеря", "по уровню: " + "/".join(str(x) for x in sub["tributeGoldPerDayByLevel"]) + " зол. в день", "пока лагерь подчинён"])
ORD = one("data/balance/orders.json")
src_rows.append(["Заказы людей", f"{ORD['rewards']['goldPerItem']} зол. за товар, зачистка логова {ORD['rewards']['clearLairGold']}", f"раз в {ORD['intervalDaysMin']}–{ORD['intervalDaysMax']} дней"])
CAP = one("data/balance/captives.json")
src_rows.append(["Выкуп пленных", f"{CAP['ransomGoldPerUnit']} зол. за бойца", f"не более {CAP['maxCaptives']} пленных"])
src_rows.append(["Орки: казна лагеря", " / ".join(str(l["treasuryPerDay"]) for l in RACES["orc"]["settlementLevels"]) + " зол. в день по уровню", "то, что лагерь копит и теряет при грабеже"])
md.append(table(["Источник", "Сколько", "Ограничение"], src_rows))
p("\nСтоки золота: жалованье (раздел 9), золото в стройке и улучшениях (раздел 14), покупки на рынке (раздел 10), новые стоки итерации 2 — "
  "в разделе 14. Контрольные точки плана: казна ≤ 1500 на 60-й день и ≤ 2500 на 90-й (P6), не менее 400 ‰ дохода уходит в новые стоки (P7).")

# Wave 4b (Г10, Г11): the gold of the ladder bot's runs — LADDER_RUNS is the output folder of tools/analysis/design-audit.sh (its `runs/` holds one
# CSV per run; the default folder docs/audit/sim). Skipped without runs of design_ladder.
RUNS_DIR = os.environ.get("LADDER_RUNS") or os.path.join(ROOT, "docs", "audit", "sim")
ladder_files = sorted(f for f in glob.glob(os.path.join(RUNS_DIR, "runs", "design_ladder_normal_s*.csv")) if not f.endswith(".meta.csv"))
if ladder_files:
    p("\nЗолото бота `design_ladder` (замер волны 4b: карта 1024, 90 дней, normal; казна по дням и доход за весь прогон — налог, находки, дань, выкупы, заказы, "
      "продажи; «в новых стоках» — слухи, ветераны, всадники и три здания лестницы по ценам таблицы выше). Орда, объявленная с 45-го дня, разоряет город "
      "(мягкое поражение, `chief.json defeat`), поэтому казна и жители к 90-му дню малы; в P6 это даёт запас, а не успех (см. PROGRESS-4b-notes, поток 4b-5).")
    income_cols = ["taxed_gold", "found_gold", "tribute_gold", "ransom_gold", "order_gold", "sold_gold"]
    rows = []
    for path in ladder_files:
        with open(path, encoding="utf-8") as f:
            days = list(csv.DictReader(f))
        seed = os.path.basename(path).split("_s")[-1].split(".")[0]
        income = sum(int(float(d[c])) for d in days for c in income_cols if c in d)
        veteran = TAVERN["veteranGoldByEra"][2]
        sinks = (int(days[-1].get("rumours_bought", 0)) * TAVERN["rumourGold"] + int(days[-1].get("veterans_hired", 0)) * veteran
                 + max(int(d.get("riders", 0)) for d in days) * RIDERS["goldCost"])
        for bid in ("scout_lodge", "siege_workshop", "stable"):
            if any(bid in d.get("buildings", "") for d in days):
                sinks += sum(n for i, n in level_cost(bdef[bid], 1) if i == "gold")
        at = lambda n, col: days[min(n, len(days)) - 1][col]  # noqa: E731
        rows.append([seed, at(30, "gold"), at(60, "gold"), at(90, "gold"), income, sinks, fmt(sinks * 1000 / max(1, income), 0),
                     at(60, "population"), at(len(days), "era")])
    md.append(table(["seed", "Казна, день 30", "день 60", "день 90", "Доход за прогон", "В новых стоках", "‰ дохода", "Жителей на 60-й день", "Эпоха в конце"], rows))

h("## 16. Армия: сила, содержание, ROI, машины и контры (итерация 2, волна 0)")
p("Сила и содержание войск из `units.json`, `weapons.json`, `economy.json` и `campaign.json`. «Урон в секунду» — средний урон оружия за выстрел, делённый на "
  f"перезарядку ({TPS} тиков в секунде), без защиты цели; «hp × урон/с» — грубый индекс боевой мощи для сравнения с `power` из данных "
  "(единая функция `Power` появится в Core в ядре 3a, 03 §11.1).")
WEAPONS = {w["id"]: w for w in load("data/combat/weapons.json")}
CB = one("data/balance/combat.json")
COUNTERS = CB["counters"]


def counter(attack_tag, target_tag):
    # combat.json counters: a pair not in the table is 1000 (no change), 06_plan Б19
    return next((c["permille"] for c in COUNTERS["table"] if c["attack"] == attack_tag and c["target"] == target_tag), 1000)


rows = []
for uid, u in UNITS.items():
    tier = 0
    wp = WEAPONS.get(u.get("weapon", ""))
    dmin, dmax = u["damageMin"], u["damageMax"]
    if wp:
        tier = u.get("weaponTier", 0)
        dmin, dmax = wp["tiers"][tier]["damageMin"], wp["tiers"][tier]["damageMax"]
    dps = (dmin + dmax) / 2 * TPS / max(1, u["cooldownTicks"])
    rows.append([uid, u["hp"], u["attack"], u["defense"], f"{dmin}–{dmax}", u["cooldownTicks"], u["range"], u["stepTicks"], fmt(dps, 2),
                 fmt(u["hp"] * dps, 0), u["power"], u.get("engine") or "—", counter(u["attackTag"], COUNTERS["structureTag"]), u.get("arrowCoverPermille", "—")])
md.append(table(["Юнит", "hp", "Атака", "Защита", "Урон", "Перезарядка, тиков", "Дальность", "Шаг, тиков", "Урон/с", "hp × урон/с", "power (данные)", "Машина",
                 "Урон по постройкам, ‰ (counters)", "Укрытие от стрел, ‰"], rows))
p(f"\nМножитель боя зажат в диапазон {CB['minMultiplierPermille']}–{CB['maxMultiplierPermille']} ‰ ([GDD] 0,3–3,0). Все множители контр итерации 2 "
  "живут в одной таблице `combat.json counters` (06_plan Б19): итог = clamp(mult(A, D) × counter / 1000, min, max), counter 0 — «не ранит вовсе». "
  "Урон по постройкам берётся оттуда (тег атаки юнита × `structureTag`); `arrowCoverPermille` действует только на стрелы.")
CAMPAIGN = one("data/balance/campaign.json")
food_day = ECO["foodPerResidentPerDay"] + ARMY["extraFoodPerDay"]
FOOD_ITEMS = [i for i, it in ITEMS.items() if it.get("foodValue", 0) > 0 and i in GOODS]
# gold per food point: what the settlement forgoes by eating an item instead of selling it (sell price), and what buying it costs (buy price)
food_sell = min(unit_sell(i) / ITEMS[i]["foodValue"] for i in FOOD_ITEMS)
food_buy = min(unit_buy(i) / ITEMS[i]["foodValue"] for i in FOOD_ITEMS)
food_price = food_sell
rows = []
for uid, weapon_item in (("unit_guard", "sword"), ("unit_archer", "bow")):
    u = UNITS[uid]
    # the player's units have power 0 in units.json; the campaign estimate carries their power (campaign.json estimate.powers)
    power = u["power"] or next((e["power"] for e in CAMPAIGN["estimate"]["powers"] if e["unit"] == uid), 0)
    for lvl in (1, 2, 3):
        daily = wage(lvl) + food_day * food_price
        rows.append([uid, lvl, wage(lvl), food_day, fmt(food_day * food_price, 1), fmt(daily, 1), fmt(daily * 30, 0), fmt(unit_buy(weapon_item), 0), power,
                     fmt(daily * 30 / power, 2) if power else None])
md.append(table(["Солдат", "Центр", "Жалованье/день", "Еды/день", "Еда в золоте/день (по цене продажи)", "Содержание/день", "За 30 дней", "Оружие (покупка)",
                 "power", "Золота за 30 дней на единицу power"], rows))
p(f"\nСолдат ест на {ARMY['extraFoodPerDay']} больше мирного ({ECO['foodPerResidentPerDay']} + {ARMY['extraFoodPerDay']} = {food_day} еды в день). "
  f"Цена очка еды: по продаже {fmt(food_sell, 2)} зол. (упущенная выгода при съедении), по покупке {fmt(food_buy, 2)} (верхняя граница, если еду покупать); "
  f"в таблице взята первая. Оружие покупается один раз (оценка по цене покупки; на деле меч куют из слитков). В поход берут "
  f"не более {FACT['playerRaidFighters']} бойцов (`playerRaidFighters`), припасов {CAMPAIGN['supplyDays']} дня по "
  f"{CAMPAIGN['foodPerFighterPerDay']} еды на бойца.")
rows = []
for t in TEMPLATES:
    if not t.get("plunderLoot"):
        continue
    lo, _ = priced([(l["item"], l["min"]) for l in t["plunderLoot"]], unit_sell)
    hi, _ = priced([(l["item"], l["max"]) for l in t["plunderLoot"]], unit_sell)
    rows.append([t["id"], fmt(lo, 0), fmt(hi, 0), fmt((lo + hi) / 2, 0)])
md.append(table(["Добыча лагеря", "Минимум, зол.-экв.", "Максимум", "Середина"], rows))
p("\nДобыча оценена по цене продажи товара (золото считается как есть): это то, что можно выручить; товары без цены продажи (нет в `trade.json`) не учтены.")
rows = []
mid = {t["id"]: (priced([(l["item"], l["min"]) for l in t["plunderLoot"]], unit_sell)[0] + priced([(l["item"], l["max"]) for l in t["plunderLoot"]], unit_sell)[0]) / 2
       for t in TEMPLATES if t.get("plunderLoot")}
for camp_id in ("template_orc_camp", "template_orc_warcamp", "template_orc_stronghold"):
    for fighters in (8, 16, 24):
        for days in (3,):
            daily = wage(2) + food_day * food_price
            upkeep = daily * fighters * days
            for lost in (0, 250, 500):
                # a lost soldier is paid for in power: the cost of a recruit is its weapon and the days of its training (the weapon price only here)
                replace = fighters * lost / 1000 * (unit_buy("sword") or 0)
                roi = mid[camp_id] / (upkeep + replace) if upkeep + replace else None
                rows.append([camp_id, fighters, days, lost, fmt(upkeep, 0), fmt(replace, 0), fmt(mid[camp_id], 0), fmt(roi, 2)])
md.append(table(["Лагерь", "Бойцов", "Дней в походе", "Потери, ‰ (сценарий)", "Содержание", "Замена потерь (оружие)", "Добыча (середина)", "ROI = добыча / затраты"], rows))
p("\nСтолбец «Потери» — сценарий для расчёта, а не измерение: измеренные потери стендов лежат в `docs/iteration2/baseline.md` (Storm по лагерю в 240 очков теряет 458 ‰ бойцов). "
  "Затраты не включают упущенный труд мирных и время героя; ROI ниже 1 в таблице не означает убыток игры, а показывает, где поход нужен ради трофеев и территории (06_plan Б20).")
p("\nЦели плана по ROI (06_plan Б20, ещё не измерены ботами): грабёж ≥ 1,1, подчинение ≥ 1,5, среднее по партии `design` 1,5–2,5, безрассудный < 0,8. "
  "Дань подчинённого лагеря по уровню: " + "/".join(str(x) for x in sub["tributeGoldPerDayByLevel"]) + " зол. в день (за 30 дней "
  + "/".join(str(30 * x) for x in sub["tributeGoldPerDayByLevel"]) + ").")
p("\nКаркас под новых юнитов и контры (числа появятся в шаге 0 волн 3a/4a):")
md.append(table(["Юнит", "hp", "Атака", "Защита", "Урон", "Дальность", "Цена", "Содержание/день", "Против (контра, ‰)", "Источник"],
                [["Мантелет", None, None, None, None, None, None, None, None, "06_plan Б14"],
                 ["Баллиста", None, None, None, None, None, None, None, None, "06_plan Б14"],
                 ["Катапульта", None, None, None, None, None, None, None, None, "06_plan Б14"],
                 ["Всадник (`unit_rider`)", None, None, None, None, None, None, None, None, "06_plan Г5"],
                 ["Ополченец-отряд (Militia)", None, None, None, None, None, None, None, None, "06_plan Б11"],
                 ["Ветеран таверны", None, None, None, None, None, None, None, None, "06_plan Г4"]]))
p("\nТаблица контр (атакующий тег × тег цели, ‰) из `combat.json counters`; пары, которых нет в таблице, — 1000. Остальные числа 03 §11.4 "
  "входят со стендом составов (3b) и машинами (4a).")
md.append(table(["Атака \\ цель"] + COUNTERS["targetTags"],
                [[a] + [counter(a, t) for t in COUNTERS["targetTags"]] for a in COUNTERS["attackTags"]]))

with open(OUT, "w", encoding="utf-8") as f:
    f.write("\n".join(md).replace("\n\n\n", "\n\n"))
print("written", OUT)
