#!/usr/bin/env bash
# Render an HTML mockup to a 1920x1080 PNG (wrapper over docs/ui-redesign/tools/render.sh).
# Usage: bash tools/render-mockup.sh <file.html> <out.png>
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
exec bash "$ROOT/docs/ui-redesign/tools/render.sh" "$@"
