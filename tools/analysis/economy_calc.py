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

with open(OUT, "w", encoding="utf-8") as f:
    f.write("\n".join(md).replace("\n\n\n", "\n\n"))
print("written", OUT)
