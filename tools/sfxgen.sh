#!/usr/bin/env bash
# Regenerates the synthesized sounds: src/Game/audio/*.ogg (ADR 0017), then checks them.
# Subcommands: check, sheet [dir], preview <id> [variant] (see tools/SfxGen/Program.cs).
set -euo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/env.sh"
cd "$ROOT"
dotnet run --project tools/SfxGen/SfxGen.csproj -c "${CONFIGURATION:-Release}" "$@"
