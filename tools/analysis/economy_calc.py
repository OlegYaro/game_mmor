#!/usr/bin/env python3
"""Economy audit calculator (design audit, stage 1B).

Reads data/*.json and the golden bot CSVs, writes docs/audit/economy_tables.md.
Read-only for the game: it never touches data/ or src/. Numbers taken from the C# code
(not from data) are listed in CODE_CONSTANTS with their file:line so the tables stay honest.

Run: python3 tools/analysis/economy_calc.py
"""
import csv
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
CONSTR = one("data/balance/construction.json")
TIME = one("data/balance/time.json")
FACT = one("data/balance/factions.json")
COMBAT = one("data/balance/combat.json")
ITEMS = {i["id"]: i for i in load("data/items/basic.json")}
RECIPES = load("data/recipes/recipes.json")
BUILDINGS = load("data/buildings/buildings.json")
PROFS = load("data/professions/professions.json")
ERAS = load("data/eras/eras.json")
RACES = {r["id"]: r for r in load("data/races/races.json")}
UNITS = {u["id"]: u for u in load("data/combat/units.json")}
WORLD = one("data/worldgen/world.json")
TEMPLATES = load("data/settlements/templates.json")
RELATIONS = {r["id"]: r for r in load("data/balance/relations.json")}

# ---------------------------------------------------------------- code constants (not in data)
CODE_CONSTANTS = [
    ("Часов в игровом дне", 24, "src/Core/Simulation/Calendar.cs:65 (HoursPerDay)"),
    ("Базовая скорость работы, ‰", 1000, "src/Core/Jobs/JobBoard.cs:28 (BaseSpeedPermille)"),
    ("Слава героя для прихода жителей", 0, "src/Core/Residents/Arrivals.cs (const HeroFame = 0): очки славы всегда 0"),
    ("‰ шанса прихода за очко", 10, "src/Core/Residents/Arrivals.cs (PermillePerPoint)"),
    ("Приходов в день, не больше", 1, "src/Core/Residents/ResidentRules.cs:46-48, 258 (один бросок в arrivalHour)"),
    ("Кто уходит при голоде", "житель с наименьшим id", "src/Core/Economy/EconomyRules.cs:261 (FirstStaying)"),
    ("Порядок поедания", "по id предмета: ягоды, овощи, хлеб", "src/Core/Economy/EconomyRules.cs:188"),
    ("Налог", "2 × едоки × уровень центра (костёр = 1, ратуша I = 1)", "src/Core/Economy/FoodSupply.cs:95-99"),
    ("Налог без места на складе", "теряется", "src/Core/Economy/EconomyRules.cs:254-257"),
    ("Выход жителя за действие", "max(1, floor(выход героя × 250‰))", "src/Core/Jobs/JobBoard.cs:83-87"),
    ("Время действия жителя", "ticksPerAction героя (hero.json)", "src/Core/Jobs/JobRules.cs:1185"),
    ("Поле/рудник: груз до выхода", "пока груз + выход ≤ carryCapacity", "src/Core/Jobs/JobRules.cs:455, 482"),
    ("Торговля: покупка/продажа берёт и кладёт", "рюкзак героя + все склады, без перевозки", "src/Core/Trade/TradeRules.cs:236-294"),
    ("Проданное каравану", "исчезает (не пополняет его товар)", "src/Core/Trade/TradeRules.cs:186"),
    ("Рынок города", "полный товар и кошелёк каждый игровой день", "src/Core/Trade/TownMarkets.cs:142-187"),
    ("Бонус торговли к отношению", "+1 за сделку ≥ minBonusGold, 2 в день, не затухает", "src/Core/Trade/TradeRules.cs:297-318; relations.json trade decayKind none"),
    ("Эффект отношения выше -10", "нет (только подпись Друг/Союз)", "src/Core/Factions/FactionsView.cs:81"),
    ("Найм у каравана/рынка", "без проверки жилья (у переманивания проверка есть)", "src/Core/Trade/TradeRules.cs:144 vs PoachRules.cs:103"),
    ("Профессии без работы", "builder, hunter, healer, blacksmith, armorer: jobTypes []", "data/professions/professions.json; Construction без строителей"),
    ("Регенерация ягод и камня", "нет (только деревья: пень→саженец)", "src/Core/Tiles/TileChanges.cs:175-209"),
    ("Добыча набегом", "1 стек на бойца: первый занятый слот склада", "src/Core/Raids/RaidTactics.cs:493-512"),
    ("Вес предмета (weight)", "нигде не используется", "grep по src/Core"),
]

TPD = 9000  # ticks per day
assert TIME["ticksPerSecond"] * 60 * TIME["realMinutesPerGameDay"] == TPD
TPS = TIME["ticksPerSecond"]
TPH = TPD // 24
CARRY = ECO["carryCapacity"]
GOODS = {g["item"]: g for g in TRADE["goods"]}
LEVELS = TRADE["levels"]


def days(ticks):
    return ticks / TPD


def realmin(ticks):
    return ticks / TPS / 60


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


def buy(item):
    return GOODS[item]["buy"] if item in GOODS else None


def sell(item):
    return GOODS[item]["sell"] if item in GOODS else None


def value(amounts, price):
    total = 0
    for item, count in amounts:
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


# ---------------------------------------------------------------- header
p("# Экономика: таблицы расчётов (аудит 1B)")
p("Сгенерировано `tools/analysis/economy_calc.py` из `data/*.json` и `tests/Core.Tests/Golden/bot_*.csv`. Не править руками: перезапустить скрипт. "
  f"Единицы: тик = 0,1 с; игровой день = {TPD} тиков = {TIME['realMinutesPerGameDay']} реальных минут; час = {TPH} тиков. "
  "«Золото по продаже» = цена, за которую караван/рынок покупает у игрока (sell); «по покупке» = цена, за которую игрок покупает (buy). "
  "Выход жителя считается при скорости 1000‰ (навык 0) без ходьбы, если не сказано иное; навык даёт +25‰ за очко (до +150‰ при навыке 6), голод −50%.")

h("## 0. Числа из кода (не из data)")
md.append(table(["Что", "Значение", "Где"], CODE_CONSTANTS))

# ---------------------------------------------------------------- items
h("## 1. Предметы, цены и склад")
st_l1 = next(b for b in BUILDINGS if b["id"] == "storage")["levels"][0]["storage"]
rows = []
for iid, it in ITEMS.items():
    g = GOODS.get(iid)
    stock = [int(g["stock"] * L["stockPermille"] / 1000) if g and g["minLevel"] <= li else 0 for li, L in enumerate(LEVELS)] if g else [0, 0, 0]
    rows.append([iid, it["category"], it.get("foodValue", 0), it["stackSize"], it["stackSize"] * st_l1,
                 g["buy"] if g else None, g["sell"] if g else None,
                 f"{g['sell'] * 100 // g['buy']}%" if g else None,
                 "/".join(str(s) for s in stock) if g else None,
                 (g["sell"] * it["stackSize"]) if g else None])
md.append(table(["Предмет", "Категория", "Еда", "Стек", f"В складе I ({st_l1} стеков)", "Купить", "Продать", "Продажа/покупка",
                 "Запас каравана ур.0/1/2", "Золото в одном стеке (по продаже)"], rows))
p("\nКошелёк каравана/рынка по уровням: " + ", ".join(f"ур.{i}: {L['purse']}" for i, L in enumerate(LEVELS))
  + f". Покупка игрока добавляет в кошелёк, продажа отнимает; проданное у каравана не перепродаётся. Специалисты: "
  + ", ".join(f"{s['profession']} {s['price']} (караван +{TRADE['specialistMarkupPercent']}% = {s['price'] * (100 + TRADE['specialistMarkupPercent']) // 100})" for s in TRADE["specialists"]) + ".")

# ---------------------------------------------------------------- gathering
h("## 2. Добыча: герой и жители")
rows = []
for g in HERO["gathering"]:
    res_yield = max(1, g["yieldPerAction"] * ECO["residentGatherYieldPermille"] // 1000)
    intended = g["yieldPerAction"] * ECO["residentGatherYieldPermille"] / 1000
    hero_day = TPD / g["ticksPerAction"] * g["yieldPerAction"]
    res_day = TPD / g["ticksPerAction"] * res_yield
    trip_ticks = math.ceil(CARRY / res_yield) * g["ticksPerAction"]
    rows.append([g["source"], g["item"], g["ticksPerAction"], g["yieldPerAction"], fmt(intended, 2), res_yield,
                 f"{res_yield / intended * 100:.0f}%", fmt(hero_day), fmt(res_day), trip_ticks, fmt(realmin(trip_ticks), 1),
                 fmt(res_day * (sell(g["item"]) or 0))])
md.append(table(["Узел", "Предмет", "Тиков/действие", "Герой за действие", "Житель (замысел 250‰)", "Житель (по коду)",
                 "Факт/замысел", "Герой в день", "Житель в день", "Тиков на груз 10", "Мин. на груз", "Житель: золото/день по продаже"], rows))

fields = []
for b in BUILDINGS:
    w = b["levels"][0].get("work")
    if w and w.get("cycleTicks"):
        loads = CARRY // w["yield"]
        per_day = TPD / w["cycleTicks"] * w["yield"]
        fields.append([b["id"], w["job"], w.get("item", "ore (жила)"), w["slots"], w["cycleTicks"], w["yield"], fmt(per_day),
                       fmt(per_day * w["slots"]), loads * w["yield"], loads * w["cycleTicks"], fmt(realmin(loads * w["cycleTicks"]), 1),
                       fmt(per_day * (sell(w.get("item", "ore")) or 0))])
h("### Поля и рудник (на работника)")
md.append(table(["Здание", "Работа", "Предмет", "Мест", "Цикл, тиков", "Выход", "В день на работника", "В день на здание", "Груз до сдачи",
                 "Тиков до сдачи", "Мин. до сдачи", "Золото/день по продаже"], fields))

# ---------------------------------------------------------------- recipes
h("## 3. Рецепты: выпуск, добавленная стоимость, окупаемость")
bdef = {b["id"]: b for b in BUILDINGS}
rows = []
recipe_day = {}
for r in RECIPES:
    b = bdef[r["building"]]
    ins = [(i["item"], i["count"]) for i in r["inputs"]]
    outs = [(o["item"], o["count"]) for o in r["outputs"]]
    vin_s, vout_s = value(ins, sell), value(outs, sell)
    vin_b, vout_b = value(ins, buy), value(outs, buy)
    for lvl, L in enumerate(b["levels"], 1):
        speed = L["work"]["craftSpeedPercent"]
        cyc = r["cycleTicks"] * 100 / speed
        cpd = TPD / cyc
        recipe_day[(r["id"], lvl)] = cpd
        rows.append([r["id"], f"{r['building']} {lvl}", " + ".join(f"{c} {i}" for i, c in ins), " + ".join(f"{c} {i}" for i, c in outs),
                     fmt(cyc, 0), fmt(cpd, 2), fmt(cpd * outs[0][1], 1),
                     vin_s, vout_s, vout_s - vin_s, fmt((vout_s - vin_s) * cpd, 1), vin_b, vout_s - vin_b])
md.append(table(["Рецепт", "Здание ур.", "Вход", "Выход", "Цикл, тиков", "Циклов/день", "Выход/день",
                 "Вход по продаже", "Выход по продаже", "Добавка за цикл", "Добавка/день (продажа)", "Вход по покупке", "Выход(продажа) − вход(покупка)"], rows))
p("\n«Добавка» = сколько золота мастерская создаёт сверх продажи сырья как есть. Ноль значит: мастерская экономически бесполезна, сырьё выгоднее продать напрямую "
  "(а работник мог бы добывать). Отрицательное в последнем столбце: «купить вход у каравана, переработать, продать» убыточно.")

# ---------------------------------------------------------------- worker value per day
h("## 4. Работник в день: что выгоднее делать (золото по продаже)")
rows = []
for g in HERO["gathering"]:
    y = max(1, g["yieldPerAction"] * ECO["residentGatherYieldPermille"] // 1000)
    d = TPD / g["ticksPerAction"] * y
    rows.append([f"житель: {g['source']}", g["item"], fmt(d), fmt(d * (sell(g["item"]) or 0)), fmt(d * ITEMS[g["item"]].get("foodValue", 0))])
for b in BUILDINGS:
    w = b["levels"][0].get("work")
    if w and w.get("cycleTicks"):
        it = w.get("item", "ore")
        d = TPD / w["cycleTicks"] * w["yield"]
        rows.append([f"житель: {b['id']}", it, fmt(d), fmt(d * sell(it)), fmt(d * ITEMS[it].get("foodValue", 0))])
for r in RECIPES:
    cpd = recipe_day[(r["id"], 1)]
    outs = [(o["item"], o["count"]) for o in r["outputs"]]
    ins = [(i["item"], i["count"]) for i in r["inputs"]]
    rows.append([f"ремесленник: {r['id']} (I)", outs[0][0], fmt(cpd * outs[0][1], 1), fmt((value(outs, sell) - value(ins, sell)) * cpd, 1),
                 fmt(cpd * outs[0][1] * ITEMS[outs[0][0]].get("foodValue", 0), 1)])
for g in HERO["gathering"]:
    d = TPD / g["ticksPerAction"] * g["yieldPerAction"]
    rows.append([f"ГЕРОЙ: {g['source']}", g["item"], fmt(d), fmt(d * (sell(g["item"]) or 0)), fmt(d * ITEMS[g["item"]].get("foodValue", 0))])
md.append(table(["Кто и что", "Предмет", "Штук в день", "Золото/день (добавка для мастерских)", "Еды/день"], rows))
tax_rows = []
for lvl in (1, 2, 3):
    tax_rows.append([lvl, ECO["taxPerResidentPerDay"] * lvl])
p("\nДля сравнения налог с одного жителя в день: " + ", ".join(f"центр ур.{l}: {t} зол." for l, t in tax_rows) + ".")

# ---------------------------------------------------------------- buildings cost
h("## 5. Здания: стоимость, время стройки, цена места")
rows = []
for b in BUILDINGS:
    if b.get("playerBuildable") is False:
        continue
    for lvl, L in enumerate(b["levels"], 1):
        cost = [(c["item"], c["count"]) for c in L.get("cost", [])]
        extra = []
        if "capacity" in L:
            extra.append(f"жильё {L['capacity']}")
        if "storage" in L:
            extra.append(f"склад {L['storage']} стеков")
        if "work" in L:
            w = L["work"]
            extra.append(f"{w['job']} ×{w['slots']}" + (f" {w['craftSpeedPercent']}%" if "craftSpeedPercent" in w else ""))
        if "defense" in L:
            d = L["defense"]
            extra.append(f"{d['kind']} hp {d['hp']} def {d['defense']}")
        if "garrison" in L:
            extra.append(f"гарнизон {L['garrison']['slots']}")
        req = ",".join(f"{q['kind']}={q['value']}" for q in L.get("requirements", []))
        rows.append([b["id"], lvl, ", ".join(f"{c} {i}" for i, c in cost), value(cost, sell), value(cost, buy),
                     L["buildTicks"], fmt(L["buildTicks"] / TPS, 0), "; ".join(extra), req])
md.append(table(["Здание", "Ур.", "Стоимость", "Золото по продаже", "Золото по покупке", "Стройка, тиков", "Стройка, с", "Что даёт", "Требования"], rows))

h("### Цена прироста: улучшение против второго здания уровня I")
rows = []


def cost_of(bid, lvl):
    return [(c["item"], c["count"]) for c in bdef[bid]["levels"][lvl - 1].get("cost", [])]


def raw_value(cost):
    # in raw resources at sell price (lumber = 2 wood, block = 2 stone, ingot = 2 ore + 1 wood)
    return value(cost, sell)


for bid, key, unit in [("house", "capacity", "место"), ("storage", "storage", "стек")]:
    levels = bdef[bid]["levels"]
    base = levels[0][key]
    rows.append([bid, "новое здание I", base, raw_value(cost_of(bid, 1)), fmt(raw_value(cost_of(bid, 1)) / base, 2)])
    for lvl in range(2, len(levels) + 1):
        gain = levels[lvl - 1][key] - levels[lvl - 2][key]
        c = raw_value(cost_of(bid, lvl))
        rows.append([bid, f"улучшение {lvl - 1}→{lvl}", gain, c, fmt(c / gain, 2)])
md.append(table(["Здание", "Вариант", "Прирост", "Цена (зол. по продаже)", "Цена за единицу"], rows))
p("\nМастерские: улучшение даёт +50% (I→II) и ещё +50 п.п. (II→III) скорости при одном работнике; вторая мастерская I даёт +100%, но требует второго работника.")
rows = []
for bid in ["sawmill", "stonecutter", "smelter", "forge", "mill", "bakery"]:
    c1 = raw_value(cost_of(bid, 1))
    c2 = raw_value(cost_of(bid, 2))
    c3 = raw_value(cost_of(bid, 3))
    rid = next(r for r in RECIPES if r["building"] == bid and not r.get("alternative"))
    ins = [(i["item"], i["count"]) for i in rid["inputs"]]
    outs = [(o["item"], o["count"]) for o in rid["outputs"]]
    add = value(outs, sell) - value(ins, sell)
    base_cpd = TPD / rid["cycleTicks"]
    gain2 = add * base_cpd * 0.5
    gain3 = add * base_cpd * 0.5
    rows.append([bid, rid["id"], c1, fmt(c1 / (add * base_cpd), 1) if add > 0 else "∞",
                 c2, fmt(c2 / gain2, 1) if gain2 > 0 else "∞", c3, fmt(c3 / gain3, 1) if gain3 > 0 else "∞"])
md.append(table(["Мастерская", "Рецепт", "Цена I", "Окупаемость I, дней", "Цена I→II", "Окупаемость II, дней", "Цена II→III", "Окупаемость III, дней"], rows))
p("\nОкупаемость = цена (в сырье по продаже) / добавленная стоимость в день (раздел 3), без учёта работника. ∞ — не окупается никогда.")

# ---------------------------------------------------------------- food
h("## 6. Еда: сколько фермеров и полей на N жителей")
need = ECO["foodPerResidentPerDay"]
veg = next(b for b in BUILDINGS if b["id"] == "field")["levels"][0]["work"]
veg_day = TPD / veg["cycleTicks"] * veg["yield"]
wheat = next(b for b in BUILDINGS if b["id"] == "wheat_field")["levels"][0]["work"]
wheat_day = TPD / wheat["cycleTicks"] * wheat["yield"]
flour_day = recipe_day[("recipe_flour", 1)]
bread_cycles = recipe_day[("recipe_bread", 1)]
p(f"Потребность: {need} еды на жителя в день. Фермер на овощах: {fmt(veg_day)} в день → кормит {fmt(veg_day / need, 2)} жителя (включая себя). "
  f"Ягоды (житель, по коду 1 за {HERO['gathering'][2]['ticksPerAction']} тиков): {fmt(TPD / HERO['gathering'][2]['ticksPerAction'])} в день → кормит {fmt(TPD / HERO['gathering'][2]['ticksPerAction'] / need, 1)}, пока есть кусты (кусты не отрастают).")
rows = []
for n in [3, 6, 12, 16, 25, 40, 60, 100]:
    farmers = math.ceil(n * need / veg_day)
    flds = math.ceil(farmers / veg["slots"])
    tax1 = ECO["taxPerResidentPerDay"] * n
    rows.append([n, n * need, farmers, f"{farmers * 100 // n}%", flds, flds * 15, math.ceil(n * need / 100), tax1, tax1 * 3])
md.append(table(["Жителей", "Еды в день", "Фермеров (овощи)", "Доля фермеров", "Полей", "Дерева на поля", "Стеков овощей в день", "Налог/день ур.1", "Налог/день ур.3"], rows))
h("### Хлеб против овощей (на 3 работника)")
w_per_flour = 2
bread_per_day = bread_cycles * 2
mill_flour = flour_day
rows = [
    ["3 фермера на овощах", "3 поля-места", fmt(3 * veg_day), fmt(3 * veg_day / need, 1), fmt(3 * veg_day * sell("vegetable")), "поле 15 дерева"],
    ["фермер пшеницы + мельница I + пекарня I", "поле + 2 мастерские", fmt(min(wheat_day / 2 * 2, mill_flour * 2, bread_per_day)),
     fmt(min(wheat_day, mill_flour * 2, bread_per_day) / need, 1), fmt(min(wheat_day, mill_flour * 2, bread_per_day) * sell("bread")),
     f"{value(cost_of('wheat_field', 1), sell) + value(cost_of('mill', 1), sell) + value(cost_of('bakery', 1), sell)} зол. сырьём"],
    ["то же, мельница и пекарня III", "", fmt(min(wheat_day, recipe_day[('recipe_flour', 3)] * 2 * 2, recipe_day[('recipe_bread', 3)] * 2)), "", "", "+ улучшения"],
]
md.append(table(["Схема", "Здания", "Еды в день", "Кормит жителей", "Золото по продаже", "Цена"], rows))
p(f"\nЦепочка пшеницы: фермер даёт {fmt(wheat_day)} пшеницы, мельница I перерабатывает {fmt(mill_flour * 2)} пшеницы в {fmt(mill_flour)} муки, пекарня I делает {fmt(bread_per_day)} хлеба из {fmt(bread_cycles)} муки. "
  "Узкое место — пекарня; хлеб по питательности равен овощу (foodValue 1).")

# ---------------------------------------------------------------- sword / ore
h("## 7. Руда, слитки, оружие: произвести или купить")
ore_mine = next(b for b in BUILDINGS if b["id"] == "mine")["levels"][0]["work"]
ore_day = TPD / ore_mine["cycleTicks"] * ore_mine["yield"]
smelt = recipe_day[("recipe_ingot", 1)]
forge_sw = recipe_day[("recipe_sword", 1)]
forge_bow = recipe_day[("recipe_bow", 1)]
saw = recipe_day[("recipe_lumber", 1)]
wood_day = TPD / HERO["gathering"][0]["ticksPerAction"] * max(1, HERO["gathering"][0]["yieldPerAction"] * ECO["residentGatherYieldPermille"] // 1000)
stone_day = TPD / HERO["gathering"][1]["ticksPerAction"] * max(1, HERO["gathering"][1]["yieldPerAction"] * ECO["residentGatherYieldPermille"] // 1000)
sword_labor = 4 / ore_day + 2 / wood_day + 2 / smelt + 1 / forge_sw
bow_labor = 6 / wood_day + 3 / saw + 1 / forge_bow
rows = [
    ["1 руда", f"{fmt(1 / ore_day, 3)} шахтёро-дня", buy("ore"), fmt(buy("ore") / wood_day, 3), fmt(buy("ore") / stone_day, 3), buy("ore") / sell("wood"), buy("ore") / sell("stone")],
    ["1 слиток", f"{fmt(2 / ore_day + 1 / wood_day + 1 / smelt, 3)} раб.-дня", buy("ingot"), fmt(buy("ingot") / wood_day, 3), fmt(buy("ingot") / stone_day, 3), buy("ingot"), buy("ingot")],
    ["1 меч", f"{fmt(sword_labor, 3)} раб.-дня", buy("sword"), fmt(buy("sword") / wood_day, 3), fmt(buy("sword") / stone_day, 3), buy("sword"), buy("sword")],
    ["1 лук", f"{fmt(bow_labor, 3)} раб.-дня", buy("bow"), fmt(buy("bow") / wood_day, 3), fmt(buy("bow") / stone_day, 3), buy("bow"), buy("bow")],
]
md.append(table(["Товар", "Произвести (труд)", "Купить, зол.", "Купить: лесорубо-дней (дерево по 1)", "Купить: каменщико-дней", "Дерева на 1 шт.", "Камня на 1 шт."], rows))
p(f"\nПроизводство меча требует: жилу (только горы, высота ≥2), рудник (20 дерева, 10 камня), часто аванпост (30 дерева, 15 камня, эпоха «деревня») с гарнизоном (≥1 солдат = меч или лук, иначе конвоя нет), плавильню (20 дерева, 20 камня), кузницу (20 дерева, 25 камня), 3 работника (шахтёр, 2 ремесленника). Поток на одного шахтёра: {fmt(ore_day)} руды → {fmt(ore_day / 2)} слитков (нужно {fmt(ore_day / 2 / smelt, 1)} плавильни I) → {fmt(ore_day / 4)} мечей (нужно {fmt(ore_day / 4 / forge_sw, 1)} кузницы I).")
rows = []
for li, L in enumerate(LEVELS):
    stock = {g["item"]: (int(g["stock"] * L["stockPermille"] / 1000) if g["minLevel"] <= li else 0) for g in TRADE["goods"]}
    rows.append([li, L["purse"], stock["ore"], stock["ingot"], stock["sword"], stock["bow"],
                 stock["ore"] // 4 + stock["ingot"] // 2 + stock["sword"], stock["bow"],
                 stock["ore"] * buy("ore") + stock["ingot"] * buy("ingot") + stock["sword"] * buy("sword") + stock["bow"] * buy("bow")])
md.append(table(["Уровень источника", "Кошелёк", "Руда", "Слитки", "Мечи", "Луки", "Мечей всего (руда/4 + слитки/2 + мечи)", "Луков", "Стоимость всего военного товара"], rows))
human = RACES["human"]
p("\nУровень каравана = уровень ближайшего поселения людей: " + ", ".join(f"{l['id']} с дня {l['fromDay']}" for l in human["settlementLevels"])
  + f". Караван: первый на день {TRADE['firstCaravanDay']}, далее раз в {TRADE['intervalMinDays']}–{TRADE['intervalMaxDays']} дней, стоит {fmt(days(TRADE['standTicks']))} дня. "
  f"Рынок города (герой у рынка, город материализован) отдаёт тот же набор КАЖДЫЙ день; поселений людей до {human['maxSettlements']}.")
rows = []
for day in [1, 5, 10, 15, 22, 30, 50]:
    lvl = max(i for i, l in enumerate(human["settlementLevels"]) if l["fromDay"] <= day)
    L = LEVELS[lvl]
    stock = {g["item"]: (int(g["stock"] * L["stockPermille"] / 1000) if g["minLevel"] <= lvl else 0) for g in TRADE["goods"]}
    caravans = 1 + max(0, (day - TRADE["firstCaravanDay"])) // 4 if day >= TRADE["firstCaravanDay"] else 0
    rows.append([day, lvl, L["purse"], stock["ore"], stock["sword"] + stock["ore"] // 4 + stock["ingot"] // 2, stock["bow"],
                 caravans, (stock["sword"] + stock["ore"] // 4 + stock["ingot"] // 2) * 3])
md.append(table(["День", "Уровень людей", "Кошелёк", "Руды за визит", "Мечей за визит (всё в мечи)", "Луков за визит", "Караванов к дню (≈, раз в 4 дня)", "Мечей в день с 3 рынков"], rows))

# ---------------------------------------------------------------- gold flows
h("## 8. Золото: источники и стоки")
rows = []
for n, lvl in [(4, 1), (12, 1), (20, 2), (40, 3), (100, 3)]:
    tax = ECO["taxPerResidentPerDay"] * n * lvl
    rows.append([n, lvl, tax, fmt(tax / 1000, 2), fmt(250 / tax, 1), fmt(60 / tax, 2), fmt(tax / (wood_day * sell('wood')), 2)])
md.append(table(["Жителей", "Уровень центра", "Налог/день", "Стеков золота/день", "Дней налога на оружейника (250)", "Дней налога на меч (60)", "Налог = лесорубов, продающих дерево"], rows))
chest = next(t for t in LOOT["tables"] if t["poi"] == "chest")
ruins = next(t for t in LOOT["tables"] if t["poi"] == "ruins")
poi = WORLD["pointsOfInterest"]
wsum = sum(k["weight"] for k in poi["kinds"])
for size in (512, 1024, 2048):
    n_poi = size * size // poi["tilesPerPoi"]
    n_chest = n_poi * next(k["weight"] for k in poi["kinds"] if k["kind"] == "chest") // wsum
    n_ruin = n_poi * next(k["weight"] for k in poi["kinds"] if k["kind"] == "ruins") // wsum
    gold = n_chest * (chest["goldMin"] + chest["goldMax"]) / 2 + n_ruin * (ruins["goldMin"] + ruins["goldMax"]) / 2
    p(f"- Карта {size}²: ≈{n_poi} точек интереса (верхняя оценка, minSpacing {poi['minSpacing']} режет), из них сундуков ≈{n_chest}, руин ≈{n_ruin}; золото ≈{fmt(gold, 0)}; "
      f"мечей из сундуков ≈{fmt(n_chest * chest['itemChancePermille'] / 1000 / 3, 0)}, слитков ≈{fmt(n_chest * chest['itemChancePermille'] / 1000 * 2 / 3 * 3 + n_ruin * ruins['itemChancePermille'] / 1000 / 6 * 2, 0)}.")
p(f"\nСундук: {chest['goldMin']}–{chest['goldMax']} золота (среднее {(chest['goldMin'] + chest['goldMax']) // 2} = {(chest['goldMin'] + chest['goldMax']) // 2 // ECO['taxPerResidentPerDay']} жителе-дней налога ур.1), предмет с шансом {chest['itemChancePermille'] / 10}%.")
p("\nСтоки золота: покупка у каравана/рынка, найм специалистов (без функции, см. находки), переманивание. Здания золота не стоят, содержания нет. "
  "Налог кладётся в склад: стек золота 1000; когда стек полон и свободного стека нет, налог теряется (бот-гонки: золото застывает на 1000/2000).")
rows = []
for t in TEMPLATES:
    race = t["race"]
    lvl = t["level"] if isinstance(t.get("level"), int) else None
    loot = ", ".join(f"{l['item']} {l['min']}–{l['max']}" for l in t["plunderLoot"])
    rows.append([t["id"], loot])
md.append(table(["Шаблон поселения", "Добыча грабежа (плюс казна)"], rows))
rows = []
for race in RACES.values():
    for l in race["settlementLevels"]:
        rows.append([race["id"], l["id"], l["fromDay"], l["population"], l["garrison"], l["treasuryPerDay"], l["treasuryPerDay"] * FACT["treasuryCapDays"],
                     int(l["garrison"] * RAIDS["maxGarrisonSharePermille"] / 1000)])
md.append(table(["Раса", "Уровень", "С дня", "Население", "Гарнизон (очки)", "Казна/день", f"Казна макс ({FACT['treasuryCapDays']} дн.)", "Набег из него не больше, очков"], rows))

# ---------------------------------------------------------------- storage
h("## 9. Склад: за сколько забивается")
rows = []
for lj, sm, fa in [(1, 1, 1), (4, 4, 4), (8, 8, 6), (20, 10, 10)]:
    wood = lj * wood_day
    stone = sm * stone_day
    vegd = fa * veg_day - (lj + sm + fa) * need
    stacks = wood / ITEMS["wood"]["stackSize"] + stone / ITEMS["stone"]["stackSize"] + max(0, vegd) / ITEMS["vegetable"]["stackSize"]
    rows.append([f"{lj} лес., {sm} кам., {fa} ферм.", fmt(wood), fmt(stone), fmt(max(0, vegd)), fmt(stacks, 1), fmt(st_l1 / stacks, 1), fmt(60 / stacks, 1)])
md.append(table(["Состав", "Дерева/день", "Камня/день", "Излишек еды/день", "Стеков/день", "Дней до заполнения склада I (20)", "…склада III (60)"], rows))
p("\nСтоки дерева и камня постоянные: только топливо плавильни (1 дерево на слиток) и мастерские. Всё остальное — разовые стройки (раздел 10).")

# ---------------------------------------------------------------- build-out
h("## 10. Сколько дерева и камня нужно за всю игру")
plan = [("house", 3, 25), ("storage", 3, 4), ("field", 1, 8), ("wheat_field", 1, 2), ("sawmill", 3, 1), ("stonecutter", 3, 1), ("smelter", 3, 1),
        ("forge", 3, 1), ("mill", 3, 1), ("bakery", 3, 1), ("mine", 1, 2), ("barracks", 2, 3), ("tower", 2, 8), ("gate", 2, 2), ("wall", 2, 160),
        ("wall_stairs", 1, 8), ("outpost", 1, 2), ("campfire", 1, 1), ("town_hall", 3, 1)]
tot = {}
rows = []
for bid, upto, count in plan:
    c = {}
    for lvl in range(1, upto + 1):
        for i, n in cost_of(bid, lvl):
            c[i] = c.get(i, 0) + n * count
    for i, n in c.items():
        tot[i] = tot.get(i, 0) + n
    rows.append([bid, upto, count, ", ".join(f"{n} {i}" for i, n in c.items())])
md.append(table(["Здание", "До уровня", "Штук", "Итого"], rows))
raw_wood = tot.get("wood", 0) + 2 * tot.get("lumber", 0) + tot.get("ingot", 0)
raw_stone = tot.get("stone", 0) + 2 * tot.get("stone_block", 0)
p(f"\nИтого по плану «город на 100 жителей, всё до максимума, кольцо стен 160 клеток»: " + ", ".join(f"{n} {i}" for i, n in tot.items())
  + f". В сырье: ≈{raw_wood} дерева, ≈{raw_stone} камня, {2 * tot.get('ingot', 0)} руды. "
  f"Это {fmt(raw_wood / wood_day, 0)} лесорубо-дней и {fmt(raw_stone / stone_day, 0)} каменщико-дней (без ходьбы). "
  f"Для сравнения: autoAssignPattern {ECO['autoAssignPattern']} делает лесорубом и каменщиком 2/3 новичков; 30 таких жителей за 100 дней = 3000 человеко-дней, "
  f"то есть потребность всей игры закрывается за ≈{fmt((raw_wood / wood_day + raw_stone / stone_day) / 30, 0)} дней.")

# ---------------------------------------------------------------- world stocks
h("## 11. Запасы мира")
tr = WORLD["resources"]["trees"]
stn = WORLD["resources"]["stone"]
br = WORLD["resources"]["berries"]
vn = WORLD["resources"]["veins"]
start = WORLD["start"]
rows = [
    ["Дерево (узел)", f"{tr['stockMin']}–{tr['stockMax']}", f"{fmt((tr['stockMin'] + tr['stockMax']) / 2 / max(1, HERO['gathering'][0]['yieldPerAction'] * ECO['residentGatherYieldPermille'] // 1000) * HERO['gathering'][0]['ticksPerAction'] / TPD, 2)} дня жителя",
     f"пень {REGROW['stumpDays']} дн., саженец {REGROW['saplingGrowDays']} дн.", f"старт ≥{start['minTreeTiles']} тайлов → ≥{start['minTreeTiles'] * tr['stockMin']} дерева"],
    ["Камень (узел)", f"{stn['stockMin']}–{stn['stockMax']}", f"{fmt((stn['stockMin'] + stn['stockMax']) / 2 * HERO['gathering'][1]['ticksPerAction'] / TPD, 1)} дня жителя", "нет",
     f"старт ≥{start['minStoneTiles']} тайлов → ≥{start['minStoneTiles'] * stn['stockMin']} камня"],
    ["Ягоды (куст)", f"{br['stockMin']}–{br['stockMax']}", f"{fmt((br['stockMin'] + br['stockMax']) / 2 * HERO['gathering'][2]['ticksPerAction'] / TPD, 2)} дня жителя", "нет (MVP: 3 дня)", "—"],
]
r_min, r_max = vn["radiusMin"], vn["radiusMax"]
t_min, t_max = max(vn["minTiles"], round(math.pi * r_min * r_min)), round(math.pi * r_max * r_max)
k = vn["kinds"][0]
rows.append(["Руда (жила)", f"{k['stockMin']}–{k['stockMax']} на жилу ({t_min}–{t_max} тайлов)", f"{fmt(k['stockMin'] / t_max, 0)}–{fmt(k['stockMax'] / t_min, 0)} на тайл",
             "нет", f"рудник 2×2 накрывает ≤4 тайлов: {fmt(4 * k['stockMin'] / t_max, 0)}–{fmt(4 * k['stockMax'] / t_min, 0)} руды на постановку = {fmt(4 * k['stockMin'] / t_max / (2 * ore_day), 1)}–{fmt(4 * k['stockMax'] / t_min / (2 * ore_day), 1)} дня двух шахтёров"])
md.append(table(["Ресурс", "Запас", "Выработка одного узла", "Восстановление", "Масштаб"], rows))
p(f"\nОдна жила ({k['stockMin']}–{k['stockMax']} руды) = {k['stockMin'] // 4}–{k['stockMax'] // 4} мечей.")

# ---------------------------------------------------------------- arrivals
h("## 12. Рост населения")
pts_max = ECO["arrivalFreeSlotPoints"] * ECO["arrivalMaxSlots"] + ECO["arrivalFoodPoints"] + ECO["arrivalNoRaidPoints"]
rows = []
for era_i, era in enumerate(ERAS):
    ep = ECO["arrivalEraPoints"][era_i]
    ch = min((pts_max + ep) * 10, ECO["arrivalChanceCapPermille"])
    rows.append([era["id"], f"{era['minPopulation']}–{era['maxPopulation']}", ep, pts_max + ep, ch, fmt(1000 / ch, 2)])
md.append(table(["Эпоха", "Население", "Очки эпохи", "Очки максимум", "Шанс ‰", "Дней на жителя (в среднем)"], rows))
day = 0.0
pop = 1
marks = {}
while pop < ECO["maxResidents"]:
    era_i = max(i for i, e in enumerate(ERAS) if e["minPopulation"] <= pop)
    ch = min((pts_max + ECO["arrivalEraPoints"][era_i]) * 10, ECO["arrivalChanceCapPermille"]) / 1000
    day += 1 / ch
    pop += 1
    for m in (4, 16, 40, 100):
        if pop == m:
            marks[m] = day
p("\nЛучший случай (всегда 2+ свободных места, еда, без набегов): " + ", ".join(f"{m} жителей ≈ день {fmt(d, 0)} ({fmt(d * 15 / 60, 1)} ч реального времени)" for m, d in marks.items())
  + f". Потолок {ECO['maxResidents']}. Набеги отнимают {ECO['arrivalNoRaidPoints']} очков на {ECO['arrivalNoRaidDays']} дня; слава героя всегда 0.")

# ---------------------------------------------------------------- raids
h("## 13. Набеги: когда и какой силы")
hostile = FACT["hostileRelation"]
orc_rel = RACES["orc"]["startRelation"]
below = hostile - orc_rel
rows = []
for wealth in [1000, 3000, 6000, 10000, 20000, 40000]:
    gain = RAIDS["baseAngerPerHour"] + below * RAIDS["relationAngerPermille"] / 1000 + wealth / RAIDS["wealthPerAnger"]
    hours = RAIDS["angerThreshold"] / gain
    rows.append([wealth, fmt(gain, 1), fmt(hours, 0), fmt(hours / 24, 1), fmt(hours / 24 + RAIDS["cooldownTicks"] / TPD, 1)])
md.append(table(["Богатство", "Злость/час", "Часов до порога 1000", "Дней до порога", "Интервал между набегами, дней (+откат)"], rows))
p(f"\nОрки стартуют с {orc_rel}, враждебность с {hostile}: {below} пунктов ниже порога. Злость не растёт в откате ({fmt(RAIDS['cooldownTicks'] / TPD)} дн.) и в льготный период "
  f"({FACT['graceDays']} дн. и пока жителей < {FACT['graceResidents']}). Богатство = жители × {RAIDS['wealthPerResident']} + стоимость построек + содержимое складов "
  f"(сырьё ×{RAIDS['wealthWeights']['resource']}, еда ×{RAIDS['wealthWeights']['food']}, материалы ×{RAIDS['wealthWeights']['material']}, золото ×{RAIDS['wealthWeights']['currency']}).")
sc = RAIDS["scaling"]
rows = []
for d in [10, 15, 22, 30, 45, 60, 100]:
    cap = min(RAIDS["capBase"] + RAIDS["capPerDay"] * d, RAIDS["capMax"])
    empty = min(cap * RAIDS["garrison"]["emptyPermille"] // 1000, max(cap, RAIDS["capMax"]))
    lvl = max(i for i, l in enumerate(RACES["orc"]["settlementLevels"]) if l["fromDay"] <= d)
    src = RACES["orc"]["settlementLevels"][lvl]["garrison"] * RAIDS["maxGarrisonSharePermille"] // 1000
    rows.append([d, cap, empty, src, min(empty, src), fmt(min(empty, src) / UNITS["orc_warrior"]["power"], 1), RACES["orc"]["settlementLevels"][lvl]["id"]])
md.append(table(["День", "Потолок дня", "Без солдат (×1,3)", "Макс. из лагеря (60% гарнизона)", "Набег, очков", "≈ орков-воинов (30)", "Уровень лагеря"], rows))
p("\nРост набега от силы игрока (P «враги растут»): очки ≥ 0,8 × сила игрока. Сила = солдаты (20 × (1 + 0,07×навык + 0,15×уровень кузницы)) + укрепления (стена 1, ворота 10, башня 30 за уровень) + богатство/500 + 2×жители, × эпоха (+10% за ступень).")
rows = []
for name, pts in [("1 стражник (навык 0, кузница I)", sc["pointsPerSoldier"] * (1 + sc["weaponTierPermille"] / 1000)),
                  ("1 башня I (30 дерева)", sc["towerPoints"]), ("1 башня II", 2 * sc["towerPoints"]), ("1 ворота I", sc["gatePoints"]),
                  ("10 клеток стены I (40 дерева)", 10 * sc["wallPoints"]), ("1000 дерева на складе", 1000 / sc["wealthPerPoint"]),
                  ("1 житель", sc["pointsPerResident"] + RAIDS["wealthPerResident"] / sc["wealthPerPoint"])]:
    raid = pts * sc["raidPermille"] / 1000
    rows.append([name, fmt(pts, 1), fmt(raid, 1), fmt(raid / UNITS["orc_warrior"]["power"], 2)])
md.append(table(["Вложение игрока", "Очков силы", "+очков набега (×0,8)", "+орков-воинов"], rows))
gw = RAIDS["garrison"]
p(f"\nОдновременно солдат снижает множитель гарнизона на {gw['soldierPermille']}‰ (до минимума {gw['minPermille']}‰), но итог — максимум из «потолок × гарнизон» и «0,8 × сила», поэтому после ~10 солдат действует второе.")

# ---------------------------------------------------------------- golden
h("## 14. Бот-гонки (эталоны tests/Core.Tests/Golden)")
gd = os.path.join(ROOT, "tests", "Core.Tests", "Golden")
rows = []
for f in sorted(os.listdir(gd)):
    if not (f.startswith("bot_") and f.endswith(".csv")):
        continue
    data = list(csv.DictReader(open(os.path.join(gd, f))))
    first_full = next((r["day"] for r in data if int(r["idle_permille"]) >= 500), "—")
    gold_flat = next((r["day"] for i, r in enumerate(data[1:], 1) if r["gold"] == data[i - 1]["gold"] and int(r["gold"]) > 0), "—")
    last = data[-1]
    rows.append([f, data[0]["population"], last["population"], first_full, f"{int(data[-1]['idle_permille']) // 10}%", gold_flat, last["gold"],
                 last["wood"], last["stone"], last["food"], sum(int(r["departures"]) for r in data), sum(int(r["lost"]) for r in data)])
md.append(table(["Файл", "Жителей d1", "d100", "День, когда простой ≥50%", "Простой d100", "День, когда золото застыло", "Золото d100", "Дерево d100",
                 "Камень d100", "Еда d100", "Ушло", "Потеряно"], rows))
p("\nПростой ≈84% = все, кроме фермеров, стоят: склад полон, потребителей нет. Золото застывает ровно на кратном 1000 (стек), налог дальше теряется.")

# ---------------------------------------------------------------- sources and sinks
h("## 15. Источники и стоки каждого предмета")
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
            src.append(f"{t['poi']}")
    if any(any(l["item"] == iid for l in t["plunderLoot"]) for t in TEMPLATES):
        src.append("грабёж")
    if iid in GOODS:
        src.append("покупка")
        snk.append("продажа")
    if iid == "gold":
        src.append("налог, продажа")
        snk.append("покупка, найм, переманивание")
    users = sorted({b["id"] for b in BUILDINGS for L in b["levels"] for c in L.get("cost", []) if c["item"] == iid})
    if users:
        snk.append(f"стройка ({len(users)} зданий)")
    if it.get("foodValue", 0) > 0:
        snk.append("еда")
    if iid in ("sword", "bow"):
        snk.append("найм солдата")
    snk.append("набег (стек)")
    recurring = "да" if (it.get("foodValue", 0) > 0 or iid in ("wheat", "flour", "ore", "ingot", "sword", "bow")) else (
        "только топливо плавильни" if iid == "wood" else "только луки (3 на лук)" if iid == "lumber" else "только торговля" if iid == "gold" else "нет")
    rows.append([iid, "; ".join(dict.fromkeys(src)), "; ".join(snk), recurring])
md.append(table(["Предмет", "Источники", "Стоки", "Постоянный сток (кроме продажи)"], rows))
p("\n«Постоянный сток» — тратится по ходу игры, а не один раз на стройку. У дерева это только 1 штука на слиток (7,5 в день на плавильню I), у камня нет вовсе.")

with open(OUT, "w", encoding="utf-8") as f:
    f.write("\n".join(md).replace("\n\n\n", "\n\n"))
print("written", OUT)
