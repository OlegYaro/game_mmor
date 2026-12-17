#!/usr/bin/env bash
# Renders one look-test frame to shots/. Usage: prototypes/look-test/render.sh d [paint|ink|glow]
# The playable test: render.sh play  (add --auto for the scripted check that saves shots/play_*.png)
# Sets up the project toolchain first: without DOTNET_ROOT the .NET build of Godot shows a "failed to load .NET" error.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
T="$here/../../.tools"
# after the move into archive/v1-kin-fire/ the toolchain sits four levels up
[ -d "$T" ] || T="$here/../../../../.tools"
T="$(cd "$T" && pwd)"
export DOTNET_ROOT="$T/dotnet" DOTNET_CLI_HOME="$T/dotnet-home" NUGET_PACKAGES="$T/nuget"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
export PATH="$T/dotnet:$PATH"
export HOME="$(cygpath -w "$T/godot-home")" APPDATA="$(cygpath -w "$T/godot-home/appdata")"
args=(--frame="${1:-d}")
shift || true
for a in "$@"; do case "$a" in --*) args+=("$a");; *) args+=(--style="$a");; esac; done
"$T/godot/Godot_v4.7.2-stable_mono_win64/Godot_v4.7.2-stable_mono_win64_console.exe" --path "$here" -- "${args[@]}"
