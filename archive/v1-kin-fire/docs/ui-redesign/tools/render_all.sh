#!/usr/bin/env bash
# Render every *.html in a directory to a same-named PNG next to it.
# Usage: tools/render_all.sh <dir>
set -euo pipefail
DIR="${1:?usage: render_all.sh <dir>}"
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
shopt -s nullglob
count=0
for f in "$DIR"/*.html; do
  "$HERE/render.sh" "$f" "${f%.html}.png"
  count=$((count + 1))
done
if [ "$count" -eq 0 ]; then
  echo "render_all.sh: no *.html files in $DIR" >&2
  exit 1
fi
echo "rendered $count file(s) from $DIR"
