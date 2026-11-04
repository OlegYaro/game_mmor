#!/usr/bin/env python3
"""Design audit, stage 1A: tables and text charts for docs/audit/sim_report.md from the bot runs in docs/audit/sim/.

Usage: python3 tools/analysis/sim_tables.py [sim_dir] > /tmp/tables.md
       python3 tools/analysis/sim_tables.py docs/audit/sim --report   (the result tables of sim_report.md)
Reads runs/<strategy>_<difficulty>_s<seed>.csv (one row per game day) and prints markdown: series of the key strategies
(population, net worth, gold, soldiers by day, averaged over the seeds), text charts, and per-resource rates.
Only the standard library; no numbers are invented here, everything comes from the CSVs.
"""
import csv
import glob
import os
import statistics
import sys
from collections import defaultdict

SIM = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(__file__), "..", "..", "docs", "audit", "sim")
BARS = " ▁▂▃▄▅▆▇█"


def load():
    runs = defaultdict(list)
    for path in sorted(glob.glob(os.path.join(SIM, "runs", "*.csv"))):
        if path.endswith(".meta.csv"):
            continue
        name = os.path.basename(path)[:-4]
        strategy, difficulty, seed = name.rsplit("_", 2)
        with open(path, newline="") as f:
            rows = list(csv.DictReader(f))
        runs[(strategy, difficulty)].append(rows)
    return runs


def series(runs, key, column, days):
    out = []
    for d in days:
        values = [float(r[d - 1][column]) for r in runs[key] if len(r) >= d]
        out.append(statistics.mean(values) if values else float("nan"))
    return out


def spark(values, top):
    if top <= 0:
        return ""
    return "".join(BARS[min(len(BARS) - 1, max(0, int(round(v / top * (len(BARS) - 1)))))] for v in values)


def main():
    runs = load()
    if not runs:
        print("no runs in", SIM)
        return
    longest = max(len(r) for rs in runs.values() for r in rs)
    days = [d for d in range(5, longest + 1, 5)]
    for column, title in [("population", "Жители"), ("net_worth", "Ценность (₲ по цене продажи)"), ("gold", "Золото"),
                          ("soldiers", "Солдаты"), ("stacks_lost", "Стеков украдено (накопительно)"),
                          ("next_raid_points", "Очки следующего набега ближайшего лагеря (V1-C)")]:
        print(f"\n### {title} по дням (среднее по seed)\n")
        print("| стратегия | слож. | " + " | ".join(f"д{d}" for d in days) + " | график |")
        print("|---|---|" + "---|" * len(days) + "---|")
        keys = sorted(runs, key=lambda k: (k[0], k[1]))
        top = max((v for k in keys for v in series(runs, k, column, days) if v == v), default=0)
        for key in keys:
            values = series(runs, key, column, days)
            cells = " | ".join("—" if v != v else f"{v:.0f}" for v in values)
            print(f"| {key[0]} | {key[1]} | {cells} | `{spark([0 if v != v else v for v in values], top)}` |")

    # Rates per worker: what a resident of a profession brings a day (all days with at least one such resident).
    print("\n### Выход на работника в день (среднее по дням, где есть хотя бы один работник профессии)\n")
    print("| стратегия | слож. | дерево/лесоруб | камень/каменщик | овощи/фермер | руда/шахтёр | ягоды/фермер |")
    print("|---|---|---|---|---|---|---|")
    for key in sorted(runs):
        rates = []
        for gathered, prof in [("gathered_wood", "prof_lumberjack"), ("gathered_stone", "prof_stonemason"),
                               ("harvested_vegetable", "prof_farmer"), ("mined_ore", "prof_miner"), ("gathered_berries", "prof_farmer")]:
            values = [float(row[gathered]) / float(row[prof]) for rs in runs[key] for row in rs if float(row[prof]) > 0]
            rates.append(f"{statistics.mean(values):.0f}" if values else "—")
        print(f"| {key[0]} | {key[1]} | " + " | ".join(rates) + " |")


if __name__ == "__main__" and not (len(sys.argv) > 2 and sys.argv[2] == "--report"):
    main()


def report_tables(sim):
    """The tables of docs/audit/sim_report.md («Результаты»), from strategies.csv of the 60-day and the 100-day runs."""
    def read(path):
        with open(path, newline="") as f:
            return list(csv.DictReader(f))

    def num(row, column, digits=1):
        v = float(row[column])
        return f"{v:.0f}" if digits == 0 or v == int(v) else f"{v:.{digits}f}"

    rows = read(os.path.join(sim, "strategies.csv"))
    print("| стратегия | слож. | эпоха в конце | жителей (конец / макс) | ценность ₲ | золото | зданий | солдат | простой жителей ‰ | «нечего делать» ‰ | дней голода | ушли с голоду | набегов / отбито | стеков украдено | убито жителей (из них солдат) |")
    print("|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|")
    for r in rows:
        print(f"| {r['strategy']} | {r['difficulty']} | {r['eras'].replace(':', '×')} | {num(r, 'population')} / {num(r, 'max_population')} | {num(r, 'net_worth', 0)} | "
              f"{num(r, 'gold', 0)} | {num(r, 'buildings', 0)} | {num(r, 'soldiers')} | {num(r, 'idle_permille', 0)} | {num(r, 'no_option_permille', 0)} | "
              f"{num(r, 'starving_days')} | {num(r, 'left_hungry')} | {num(r, 'raids_arrived')} / {num(r, 'raids_beaten')} | {num(r, 'stacks_lost', 0)} | "
              f"{num(r, 'killed')} ({num(r, 'killed_soldiers')}) |")
    shown = [("d_resident1", "1-й житель"), ("d_pop5", "5 жит."), ("d_pop10", "10 жит."), ("d_pop20", "20 жит."), ("d_village", "деревня"),
             ("d_town", "город"), ("d_mine", "рудник"), ("d_made_ingot", "1-й слиток"), ("d_made_sword", "1-й меч"), ("d_guard1", "1-й мечник"),
             ("d_tower", "1-я башня"), ("d_raid_arrived", "1-й набег"), ("d_raid_beaten", "набег отбит"), ("d_camp_plundered", "лагерь разграблен")]
    print("\n| стратегия | слож. | " + " | ".join(t for _, t in shown) + " |")
    print("|---|---|" + "---|" * len(shown))
    for r in rows:
        if r["strategy"] in ("idle", "trade_only", "hero_solo", "random", "arbitrage", "poi_hunter") or r["strategy"].startswith("spam_"):
            continue
        cells = [r[c].replace(" (4/4)", "").replace("-", "—") for c, _ in shown]
        print(f"| {r['strategy']} | {r['difficulty']} | " + " | ".join(cells) + " |")
    long_path = os.path.join(sim, "long", "strategies.csv")
    if os.path.exists(long_path):
        print("\n| стратегия | эпоха | жителей | ценность ₲ | золото | зданий | солдат | ушли с голоду | набегов / отбито | стеков украдено | убито (солдат) |")
        print("|---|---|---|---|---|---|---|---|---|---|---|")
        for r in sorted(read(long_path), key=lambda r: -float(r["net_worth"])):
            print(f"| {r['strategy']} | {r['eras'].replace(':', '×')} | {num(r, 'population')} | {num(r, 'net_worth', 0)} | {num(r, 'gold', 0)} | {num(r, 'buildings', 0)} | "
                  f"{num(r, 'soldiers')} | {num(r, 'left_hungry')} | {num(r, 'raids_arrived')} / {num(r, 'raids_beaten')} | {num(r, 'stacks_lost', 0)} | "
                  f"{num(r, 'killed')} ({num(r, 'killed_soldiers')}) |")


if __name__ == "__main__" and len(sys.argv) > 2 and sys.argv[2] == "--report":
    report_tables(SIM)
