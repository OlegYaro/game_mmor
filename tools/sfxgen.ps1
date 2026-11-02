# Regenerates the synthesized sounds: src/Game/audio/*.ogg (ADR 0017), then checks them.
# Subcommands: check, sheet [dir], preview <id> [variant] (see tools/SfxGen/Program.cs).
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/env.ps1"
Set-Location $Root
$cfg = if ($env:CONFIGURATION) { $env:CONFIGURATION } else { 'Release' }
dotnet run --project tools/SfxGen/SfxGen.csproj -c $cfg @args
exit $LASTEXITCODE
