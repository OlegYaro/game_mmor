"""Pace metrics of 05_progression.md §6.1 from the design-audit CSVs (analysis only, no game code).

Usage: python3 -I docs/iteration2/baseline_pace.py <audit_out_dir>
<audit_out_dir> holds milestones.csv and runs/<strategy>_<difficulty>_s<seed>.csv (DESIGN_AUDIT_OUT of tools/analysis/design-audit.sh).
"gap": the largest span without a milestone (all but order_given/first_sale/caravan) starting in the window.
"KEYgap": the same on era/camp/raid/lair/pop/milestoneN events only. "empty day": no change of buildings_total, campaigns,
raids_arrived, hero_level, era and no milestone that day.
"""
import csv, sys, glob, os, collections
d = sys.argv[1]
NOISE = {"order_given", "first_sale", "caravan"}
KEY = ("village", "town", "fortress", "player_raid", "camp_plundered", "camp_destroyed", "victory", "defeat", "lair_taken", "milestone", "pop", "raid_beaten", "raid_lost")
ms = collections.defaultdict(list)
with open(os.path.join(d, "milestones.csv")) as f:
    for r in csv.DictReader(f):
        if r["milestone"] not in NOISE:
            ms[r["run"]].append((float(r["day"]), r["milestone"]))


def gaps(points, n):
    pts = [0.0] + sorted(points) + [float(n)]
    return [(pts[i + 1] - pts[i], pts[i]) for i in range(len(pts) - 1)]


def gmax(g, lo, hi):
    c = [x for x, s in g if lo <= s < hi]
    return max(c) if c else 0.0


for path in sorted(glob.glob(os.path.join(d, "runs", "*.csv"))):
    if path.endswith(".meta.csv"):
        continue
    run = os.path.basename(path)[:-4]
    rows = list(csv.DictReader(open(path)))
    n = len(rows)
    days = sorted(x[0] for x in ms[run])
    named = {}
    for dd, m in sorted(ms[run]):
        named.setdefault(m, dd)
    g = gaps(days, n)
    kg = gaps([dd for dd, m in ms[run] if m.startswith(KEY)], n)
    empty = collections.Counter()
    for i in range(1, n):
        a, b = rows[i - 1], rows[i]
        changed = any(a[k] != b[k] for k in ("buildings_total", "campaigns", "raids_arrived", "hero_level", "era"))
        has_ms = any(i <= dd < i + 1 for dd in days)
        if not changed and not has_ms:
            day = i + 1
            empty["0-12" if day <= 12 else "12-30" if day <= 30 else "30-60" if day <= 60 else "60-90"] += 1
    idle = [int(r["hero_idle_permille"]) for r in rows]
    at = lambda day, col: rows[min(day, n) - 1][col]
    f = named.get
    print(run, "days", n)
    print("  village/town/fortress", f("village"), f("town"), f("fortress"), "| victory", f("victory"), "defeat", f("defeat"),
          "| camp_plundered", f("camp_plundered"), "camp_destroyed", f("camp_destroyed"), "campaign_took_camp", f("campaign_took_camp"))
    print("  gap 0-12: %.1f  12-30: %.1f  30-90: %.1f" % (gmax(g, 0, 12), gmax(g, 12, 30), gmax(g, 30, 91)))
    print("  KEYgap 0-12: %.1f  12-30: %.1f  30-90: %.1f ; goal %s milestone %s outcome %s" % (gmax(kg, 0, 12), gmax(kg, 12, 30), gmax(kg, 30, 91), rows[-1]["goal"], rows[-1]["milestone"], rows[-1]["outcome"]))
    print("  empty days 0-12/12-30/30-60/60-90:", empty["0-12"], empty["12-30"], empty["30-60"], empty["60-90"])
    print("  last milestone day %.1f; milestones %d" % (days[-1] if days else 0, len(days)))
    print("  hero_idle_permille mean(all) %d, mean(day>=30) %d" % (sum(idle) / n, sum(idle[29:]) / max(1, len(idle[29:]))))
    print("  gold d30/d60/d90:", at(30, "gold"), at(60, "gold"), at(90, "gold"), "| pop", at(30, "population"), at(60, "population"), at(90, "population"),
          "| idle_real d90", at(90, "idle_real_permille"))
    print("  raids arrived/beaten/ended/repelled:", rows[-1]["raids_arrived"], rows[-1]["raids_beaten"], rows[-1]["raids_ended"], rows[-1]["raids_repelled"],
          "| campaigns", rows[-1]["campaigns"], "taken", rows[-1]["campaign_taken"])
