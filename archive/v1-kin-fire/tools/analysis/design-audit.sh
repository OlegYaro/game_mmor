#!/usr/bin/env bash
# Design audit, stage 1A: bot playtests of the strategies (tests/Core.Tests/Simulation/Strategies, docs/audit/sim_report.md).
# The night run since step 2 wave 2.8: the checked bots keep the invariants of the earlier waves, the journal's bots (exploits,
# with/without comparisons) only write their rows (a bug still fails); the quick check of the plain run is tools/analysis/gauge.sh.
# Builds the tests in Release and runs the DesignAudit category with DESIGN_AUDIT=1; the CSVs go to docs/audit/sim/.
# Usage: tools/analysis/design-audit.sh [strategies] [days] [seeds]
#   strategies  comma separated names (default: all), e.g. design,idle
#   days        game days per run (default 60)
#   seeds       comma separated seeds (default 1001,2002,3003,4004)
# Further settings through the environment: DESIGN_AUDIT_SIZE (512), DESIGN_AUDIT_DIFFICULTY (all|normal|hard|peaceful),
# DESIGN_AUDIT_PARALLEL (4), DESIGN_AUDIT_OUT (docs/audit/sim), DESIGN_AUDIT_SAVECHECK=n (save/load check every n days),
# DESIGN_AUDIT_STRICT=1 (the MVP goals fail the test). Only the summaries: DESIGN_AUDIT_ONLY_SUMMARY=1.
set -euo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/../env.sh"
cd "$ROOT"
export DESIGN_AUDIT=1
[ -n "${1:-}" ] && export DESIGN_AUDIT_STRATEGIES="$1"
[ -n "${2:-}" ] && export DESIGN_AUDIT_DAYS="$2"
[ -n "${3:-}" ] && export DESIGN_AUDIT_SEEDS="$3"
if pgrep -f "Core.Tests" >/dev/null 2>&1; then
    echo "design-audit: a Core.Tests run is already going; wait for it to finish." >&2
    exit 1
fi
dotnet build tests/Core.Tests/Core.Tests.csproj -c Release --nologo -v q
test_name="TheStrategiesPlayNewGamesAndKeepTheDesignInvariants"
[ "${DESIGN_AUDIT_ONLY_SUMMARY:-0}" = "1" ] && test_name="TheSummariesAreRebuiltFromTheRunFiles"
dotnet test tests/Core.Tests/Core.Tests.csproj -c Release --no-build --nologo \
    --filter "Category=DesignAudit&FullyQualifiedName~$test_name" --logger "console;verbosity=detailed"
