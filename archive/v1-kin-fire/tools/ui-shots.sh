#!/usr/bin/env bash
# UI review screenshots (not headless: headless does not render). Opens a window, starts a small map, builds a settlement
# through Core commands and saves PNGs of every panel (HUD, build menu tabs, inspector, windows, command mode, map).
# Usage: tools/ui-shots.sh /abs/out/dir [WIDTHxHEIGHT]   (default 1920x1080; 1280x720 checks the smallest window)
# Env: UI_SHOTS_SCENE (ui, the default, forts: walls, gates, towers, garrisons; rotation: rotated buildings, build preview, menu; ADR 0010; atmo: a town of 100 residents in every atmosphere look with FPS samples; ADR 0016; life: residents, animals, a fight, the caravan; ADR 0018; or cinema: the scenes, letters, herald, chronicle, settings and menu, best with UI_SHOTS_SIZE=512; ADR 0019; or war: squads in line and column under banners, the raid panel with the sentinel, the militia's price and muster, the horde scene with its force; wave 2b, best with UI_SHOTS_SIZE=512; or winter: the town in the first winter, the era's house limit, the luxury tab, the tavern, the caravan before and after a deal, cold houses; wave 3; or lairs: a place of power's guard and card, the letter «Найдено…», the taken place, the map's places, the forge without a smith, the outpost's stock and cart, a resident hired into a post, the healer and the smith in the residents window; wave 4, best with UI_SHOTS_SIZE=512; or chief: the castle and the barracks III, the letter «Вождь возвысился», the hero window with its talent cards, gear and armory, the chief's button; wave 5a; or party: the hero window's arc and decrees, decrees in force, the advisor, the letters of a milestone and of the setback, the outcome cards of a victory and a defeat, the new game form; wave 5b; or siege: the ladder and breach hints at an orc camp, the ladder carried and climbed, the ram at the gate and the sortie, the barracks' ram and the gate's cauldron, the oil and the stones at the town's gate; wave 5b-1, best with UI_SHOTS_SIZE=512; or campaign: the campaign panel's strength in words, the war banner at the muster, the march, the column, the field camp and the captain's letter, the storm, the report; wave 5b-2, best with UI_SHOTS_SIZE=512; or pacify: the campaign panel's third button and its tooltip, the hold, the letter «Лагерь покорён», the banner of tribute, the factions window with the subjugated camp and the captives; wave 6, best with UI_SHOTS_SIZE=512; or menus: the hero window's four tabs, the settings' four tabs and the colour preset, the new game cards, the pause menu, the outcome cards, the main menu; wave 5-C; or cityera: a block of houses in the village, town and fortress look, the recolouring wave half way, the yards poor, middling and rich; step 3a wave 3а.4; or ladder: the scout lodge, the target card with «Разведать», the Horde's strip and the letters «Что открылось»; wave 4b-4; or steward: the steward's course on «Люди», the locks of «держать» and of a workshop; step 3a wave 3а.6; or citystreets: a built town with paved and dirt streets, a square with the well and the market, houses with yards, workshops, fields and a ring of walls with gates, in the three looks from afar and up close and in winter light; step 3a acceptance; or trail: the dust of an announced raid over the fog, its column and torches at dusk, the survivors walking out, the trail in the town with its sign pressed twice, the worn war path on the big map and on the ground; step 3b wave 3б.3, best with UI_SHOTS_SIZE=512 and an absolute out dir; or search: the circle of the search in the window «Мир» at a raid's warning and after its trail, the place cards of a crossed-out and of a left place, the abandoned camps once everything is seen; step 3b wave 3б.4, best with UI_SHOTS_SIZE=2048 UI_SHOTS_SEED=1001; or captives: the captive's row with «Допросить ▾» and «Отпустить и проследить», the three ways and the bribe's tooltip, the answer awaited, the letter of an answer, the board with the captive's words and «Допросить пленного», the scout's card with «Вернуть» before and after; step 3b wave 3б.6, best with UI_SHOTS_SIZE=512 and an absolute out dir; or threats: the ladder of threats in a village, the letter of the step a fresh camp sends (the thieves) naming it, the raid block's head with the step and its band, the guards at the storage the band goes for, pictures named by the step; step 3b wave 3б.7, best with UI_SHOTS_SIZE=512 and an absolute out dir), UI_SHOTS_SEED (default 12345), UI_SHOTS_SIZE (map size, default 256), UI_SHOTS_TIMEOUT (seconds, default 180).
# Log: .tools/logs/ui-shots.log
set -euo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/env.sh"
cd "$ROOT"

OUT="${1:?usage: tools/ui-shots.sh /abs/out/dir [WIDTHxHEIGHT]}"
RES="${2:-1920x1080}"
LIMIT="${UI_SHOTS_TIMEOUT:-180}"
LOG_DIR="$ROOT/.tools/logs"
[ -d "$ROOT/.tools" ] || LOG_DIR="$ROOT/TestResults"
LOG="$LOG_DIR/ui-shots.log"
mkdir -p "$LOG_DIR" "$OUT"
rm -f "$LOG"

run_limited() {
    if command -v timeout >/dev/null 2>&1; then
        timeout "$LIMIT" "$@"
    else
        perl -e 'alarm shift; exec @ARGV' "$LIMIT" "$@"
    fi
}

"$ROOT/tools/sync-data.sh"
echo "ui-shots: dotnet build"
dotnet build "$ROOT/src/Game/Game.csproj" -c "${CONFIGURATION:-Debug}" --nologo -v q
run_limited env HOME="$GODOT_HOME" "$GODOT" --headless --path src/Game --import >"$LOG_DIR/import.out" 2>&1 || true

echo "ui-shots: run (window $RES, limit ${LIMIT}s)"
set +e
run_limited env HOME="$GODOT_HOME" "$GODOT" --path src/Game --resolution "$RES" --log-file "$LOG" -- \
    --autostart --seed="${UI_SHOTS_SEED:-12345}" --size="${UI_SHOTS_SIZE:-256}" --ui-shots="$OUT" --ui-shots-scene="${UI_SHOTS_SCENE:-ui}" >"$LOG_DIR/ui-shots.out" 2>&1
code=$?
set -e

grep -E "^UI_SHOTS" "$LOG_DIR/ui-shots.out" || true
if grep -n -E "ERROR:|UNHANDLED_EXCEPTION" "$LOG" "$LOG_DIR/ui-shots.out" 2>/dev/null; then
    echo "ui-shots: error markers in log" >&2
    [ "$code" -eq 0 ] && code=1
fi
if [ "$code" -ne 0 ]; then
    echo "ui-shots: FAIL (exit code $code), log: $LOG" >&2
    exit "$code"
fi
echo "ui-shots: OK -> $OUT"
