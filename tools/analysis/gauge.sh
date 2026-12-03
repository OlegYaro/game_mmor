#!/usr/bin/env bash
# The gauge of concept rework step 2 (wave 2.0 «Мерка», docs/concept-rework/_baseline/STEP2-GAUGE.md): the bots novice_hints and design
# play new games and the five metrics are checked against their bounds (tests/Core.Tests/Simulation/Strategies/StepTwoGauge*.cs).
# Builds the tests in Release and runs the Gauge category with GAUGE=1; the run files, gauge.md and gauge.csv go to docs/audit/gauge/<profile>/.
# Usage: tools/analysis/gauge.sh            the quick profile: map 512, 30 days, seeds 1001,2002,3003,4004, normal (a few minutes at most)
#        GAUGE_FULL=1 tools/analysis/gauge.sh  the full profile: map 2048, 90 days (for the night)
# Further settings through the environment: GAUGE_SEEDS, GAUGE_PARALLEL (4), GAUGE_OUT (relative to the repository),
# GAUGE_SIZE and GAUGE_DAYS (another map or length: reported, the bounds not checked).
set -euo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/../env.sh"
cd "$ROOT"
export GAUGE=1
if pgrep -f "Core.Tests" >/dev/null 2>&1; then
    echo "gauge: a Core.Tests run is already going; wait for it to finish." >&2
    exit 1
fi
dotnet build tests/Core.Tests/Core.Tests.csproj -c Release --nologo -v q
start=$(date +%s)
status=0
dotnet test tests/Core.Tests/Core.Tests.csproj -c Release --no-build --nologo \
    --filter "Category=Gauge&FullyQualifiedName~TheFiveMetricsStayWithinTheirBoundsOfTheMeasureBefore" --logger "console;verbosity=detailed" || status=$?
echo "gauge: the runs took $(( $(date +%s) - start )) s"
exit "$status"
