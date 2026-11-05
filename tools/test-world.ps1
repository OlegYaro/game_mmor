# Writes a developed town (the design bot after N days) into a manual save slot of the game, to try the latest changes.
# Usage: tools/test-world.ps1 [-Slot 5] [-Days 26]   Env: TEST_WORLD_SEED, TEST_WORLD_SIZE, TEST_WORLD_STRATEGY.
param([int]$Slot = 5, [int]$Days = 26)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/env.ps1"
Set-Location $Root
$max = [int](Select-String -Path (Join-Path $Root 'data/balance/saves.json') -Pattern '"manualSlots":\s*(\d+)').Matches[0].Groups[1].Value
if ($Slot -lt 1 -or $Slot -gt $max) { Write-Error "test-world: slot must be 1..$max, got $Slot"; exit 2 }
if ($Days -lt 1) { Write-Error "test-world: days must be positive, got $Days"; exit 2 }
# Godot's user:// on Windows is %APPDATA%\Godot\app_userdata\<project>; env.ps1 points APPDATA at the project-local home.
$saves = Join-Path $GodotHome 'Godot/app_userdata/Game/saves'
New-Item -ItemType Directory -Force -Path $saves | Out-Null
$out = Join-Path $saves "slot_$Slot.sav"
Remove-Item -Force -ErrorAction SilentlyContinue $out
$env:TEST_WORLD_DAYS = "$Days"
$env:TEST_WORLD_OUT = $out
$cfg = if ($env:CONFIGURATION) { $env:CONFIGURATION } else { 'Debug' }
$log = Join-Path $T 'logs/test-world.log'
dotnet test tests/Core.Tests/Core.Tests.csproj -c $cfg --nologo --filter 'FullyQualifiedName~TestWorldExport' --logger 'console;verbosity=detailed' *> $log
if ($LASTEXITCODE -ne 0) { Get-Content $log -Tail 30; Write-Error "test-world: failed, no slot written (log: $log)"; exit 1 }
if (-not (Test-Path $out)) { Write-Error "test-world: the test did not write the save (log: $log)"; exit 1 }
Select-String -Path $log -Pattern 'Residents|Camps|Test world' | ForEach-Object { $_.Line }
Get-Item $out | Format-List Name, Length
