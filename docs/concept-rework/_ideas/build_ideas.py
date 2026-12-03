#!/usr/bin/env python3
"""Build assets/ideas-data.js from _ideas/*.json (A1, A2, A3, UX, VIS, WLD, PAC, CUT)."""
import json
import re
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
OUT = HERE.parent / "assets" / "ideas-data.js"
FILES = ["A1", "A2", "A3", "UX", "VIS", "WLD", "PAC", "CUT"]
FIELDS = {
    "id": str, "title": str, "lens": str, "act": str, "summary": str, "how": str,
    "why": str, "touches": list, "removes": str, "deps": list, "cost": str,
    "impact": int, "risk": int, "bold": bool, "pick": bool, "tags": list,
}
ID_RE = re.compile(r"^([A-Z0-9]+)-(\d+)$")


def main():
    items, seen, errors = [], set(), []
    for name in FILES:
        path = HERE / (name + ".json")
        data = json.loads(path.read_text(encoding="utf-8"))
        if not isinstance(data, list):
            errors.append(f"{path.name}: root is not a list")
            continue
        for i, it in enumerate(data):
            where = f"{path.name}[{i}]"
            for f, t in FIELDS.items():
                if f not in it:
                    errors.append(f"{where}: missing field {f}")
                elif not isinstance(it[f], t) or (t is int and isinstance(it[f], bool)):
                    errors.append(f"{where}: field {f} has wrong type")
            iid = it.get("id", "")
            if not ID_RE.match(str(iid)):
                errors.append(f"{where}: bad id {iid!r}")
            elif not iid.startswith(name + "-"):
                errors.append(f"{where}: id {iid} does not match file {name}")
            if iid in seen:
                errors.append(f"{where}: duplicate id {iid}")
            seen.add(iid)
            items.append(it)
    # deps are free text (may contain ids plus notes); the page links ids found inside.
    if errors:
        print("\n".join(errors), file=sys.stderr)
        sys.exit(1)

    def key(it):
        m = ID_RE.match(it["id"])
        return (FILES.index(m.group(1)), int(m.group(2)))

    items.sort(key=key)
    body = json.dumps(items, ensure_ascii=False, indent=1)
    OUT.write_text("window.IDEAS = " + body + ";\n", encoding="utf-8")
    print(f"wrote {len(items)} ideas to {OUT}")


if __name__ == "__main__":
    main()
