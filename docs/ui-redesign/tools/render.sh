#!/usr/bin/env bash
# Render an HTML mockup to a 1920x1080 PNG with headless Chrome.
# Usage: tools/render.sh <file.html> <out.png>
set -euo pipefail
HTML="${1:?usage: render.sh <file.html> <out.png>}"
OUT="${2:?usage: render.sh <file.html> <out.png>}"
CHROME="${CHROME:-/Applications/Google Chrome.app/Contents/MacOS/Google Chrome}"
HTML="$(cd "$(dirname "$HTML")" && pwd)/$(basename "$HTML")"
mkdir -p "$(cd "$(dirname "$OUT")" && pwd)"
OUT="$(cd "$(dirname "$OUT")" && pwd)/$(basename "$OUT")"
PROFILE="$(mktemp -d "${TMPDIR:-/tmp}/ui-render-XXXXXX")"
trap 'rm -rf "$PROFILE"' EXIT
rm -f "$OUT"
"$CHROME" --headless=new --disable-gpu --hide-scrollbars --force-device-scale-factor=1 \
  --window-size=1920,1080 --allow-file-access-from-files --user-data-dir="$PROFILE" \
  --virtual-time-budget=5000 --screenshot="$OUT" "file://$HTML" >/dev/null 2>&1 || true
[ -s "$OUT" ] || { echo "render failed: $HTML" >&2; exit 1; }
echo "rendered $OUT"
