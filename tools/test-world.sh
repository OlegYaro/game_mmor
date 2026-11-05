#!/usr/bin/env bash
# Writes a developed town (the design bot after N days) into a manual save slot of the game, to try the latest changes.
# Usage: tools/test-world.sh [slot=5] [days=26]   Env: TEST_WORLD_SEED, TEST_WORLD_SIZE, TEST_WORLD_STRATEGY.
set -euo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/env.sh"
cd "$ROOT"
slot="${1:-5}"
days="${2:-26}"
max_slots="$(grep -o '"manualSlots": *[0-9]*' data/balance/saves.json | grep -o '[0-9]*$')"
if ! [[ "$slot" =~ ^[0-9]+$ ]] || [ "$slot" -lt 1 ] || [ "$slot" -gt "$max_slots" ]; then
    echo "test-world: slot must be 1..$max_slots (data/balance/saves.json manualSlots), got '$slot'" >&2
    exit 2
fi
if ! [[ "$days" =~ ^[0-9]+$ ]] || [ "$days" -lt 1 ]; then
    echo "test-world: days must be a positive number, got '$days'" >&2
    exit 2
fi
case "$(uname -s)" in
    Darwin) userdir="$GODOT_HOME/Library/Application Support/Godot/app_userdata/Game" ;;
    *) userdir="$GODOT_HOME/.local/share/godot/app_userdata/Game" ;;
esac
mkdir -p "$userdir/saves"
export TEST_WORLD_DAYS="$days"
export TEST_WORLD_OUT="$userdir/saves/slot_${slot}.sav"
rm -f "$TEST_WORLD_OUT"
log="$T/logs/test-world.log"
if ! dotnet test tests/Core.Tests/Core.Tests.csproj -c "${CONFIGURATION:-Debug}" --nologo --filter "FullyQualifiedName~TestWorldExport" \
    --logger "console;verbosity=detailed" >"$log" 2>&1; then
    tail -30 "$log" >&2
    echo "test-world: failed, no slot written (full log: $log)" >&2
    exit 1
fi
if [ ! -f "$TEST_WORLD_OUT" ]; then
    echo "test-world: the test did not write the save (is it skipped? log: $log)" >&2
    exit 1
fi
grep -E "Residents|Camps|Test world" "$log" || true
ls -l "$TEST_WORLD_OUT"
