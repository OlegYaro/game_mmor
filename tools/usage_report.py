#!/usr/bin/env python3
"""Token usage report for Claude Code transcripts of this project.

Usage: python3 -I tools/usage_report.py "2026-11-24 03:30" "2026-11-24 08:30"
Times are local (Mac) time. Reads every *.jsonl under
~/.claude/projects/-Users-krip-Gemini-Games-1* (subagents included).
One message.id is written several times while streaming; the record with the
largest output_tokens wins (counted once, by its latest timestamp), and the time
filter is applied after this de-duplication.
Units = weight * (input + 5*output + 1.25*cache_creation + 0.1*cache_read) / 1e6,
weights: opus 1, sonnet 0.2, haiku 0.07, fable 2. Audit of 1-5 Nov 2026 = ~415 units
(measured by the earlier, non-de-duplicated script, so the ratio is approximate).
"""
import collections
import datetime
import glob
import json
import os
import sys

WEIGHTS = {"opus": 1.0, "sonnet": 0.2, "haiku": 0.07, "fable": 2.0}
AUDIT_UNITS = 415.0


def parse_local(text):
    return datetime.datetime.strptime(text, "%Y-%m-%d %H:%M").astimezone()


def main():
    if len(sys.argv) != 3:
        print(__doc__)
        return 2
    start = parse_local(sys.argv[1])
    end = parse_local(sys.argv[2])
    root = os.path.expanduser("~/.claude/projects")
    files = glob.glob(root + "/-Users-krip-Gemini-Games-1*/**/*.jsonl", recursive=True)
    best = {}
    for path in files:
        with open(path, errors="ignore") as handle:
            for line in handle:
                try:
                    record = json.loads(line)
                except ValueError:
                    continue
                message = record.get("message")
                stamp = record.get("timestamp")
                if not isinstance(message, dict) or not stamp:
                    continue
                usage = message.get("usage")
                if not usage:
                    continue
                key = message.get("id") or record.get("uuid")
                moment = datetime.datetime.fromisoformat(stamp.replace("Z", "+00:00"))
                row = (
                    usage.get("output_tokens", 0),
                    usage.get("input_tokens", 0),
                    usage.get("cache_creation_input_tokens", 0),
                    usage.get("cache_read_input_tokens", 0),
                    message.get("model", "?"),
                    moment,
                )
                old = best.get(key)
                if old is None or row[0] > old[0] or (row[0] == old[0] and row[5] > old[5]):
                    best[key] = row
    per_model = collections.defaultdict(lambda: [0, 0, 0, 0, 0])
    for out, inp, cw, cr, model, moment in best.values():
        if not start <= moment <= end:
            continue
        acc = per_model[model]
        acc[0] += inp
        acc[1] += out
        acc[2] += cw
        acc[3] += cr
        acc[4] += 1
    total = 0.0
    total_out = 0
    for model, row in sorted(per_model.items()):
        weight = next((v for k, v in WEIGHTS.items() if k in model), 0.0)
        units = weight * (row[0] + 5 * row[1] + 1.25 * row[2] + 0.1 * row[3]) / 1e6
        total += units
        total_out += row[1]
        print(f"{model}: in {row[0]/1e3:.0f}k out {row[1]/1e6:.2f}M "
              f"cache_write {row[2]/1e6:.1f}M cache_read {row[3]/1e6:.1f}M "
              f"msgs {row[4]} units {units:.1f}")
    print(f"TOTAL units {total:.1f} ({total / AUDIT_UNITS * 100:.0f}% of audit), "
          f"output {total_out/1e6:.2f}M tokens")
    return 0


if __name__ == "__main__":
    sys.exit(main())
