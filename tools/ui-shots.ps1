# UI review screenshots (not headless: headless does not render). Opens a window, starts a small map, builds a settlement
# through Core commands and saves PNGs of every panel (HUD, build menu tabs, inspector, windows, command mode, map).
# Usage: tools/ui-shots.ps1 C:\abs\out\dir [WIDTHxHEIGHT]   (default 1920x1080; 1280x720 checks the smallest window)
# Env: UI_SHOTS_SCENE (ui, the default, forts: walls, gates, towers, garrisons; rotation: rotated buildings, build preview, menu; ADR 0010; atmo: a town of 100 residents in every atmosphere look with FPS samples; ADR 0016; life: residents, animals, a fight, the caravan; ADR 0018; or cinema: the scenes, letters, herald, chronicle, settings and menu, best with UI_SHOTS_SIZE=512; ADR 0019), UI_SHOTS_SEED (default 12345), UI_SHOTS_SIZE (map size, default 256), UI_SHOTS_TIMEOUT (seconds, default 180).
# Log: .tools/logs/ui-shots.log
param([Parameter(Mandatory = $true)][string]$OutDir, [string]$Resolution = '1920x1080')
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/env.ps1"
Set-Location $Root

$limit = if ($env:UI_SHOTS_TIMEOUT) { [int]$env:UI_SHOTS_TIMEOUT } else { 180 }
$seed = if ($env:UI_SHOTS_SEED) { $env:UI_SHOTS_SEED } else { '12345' }
$size = if ($env:UI_SHOTS_SIZE) { $env:UI_SHOTS_SIZE } else { '256' }
$scene = if ($env:UI_SHOTS_SCENE) { $env:UI_SHOTS_SCENE } else { 'ui' }
$theme = if ($env:UI_SHOTS_THEME) { $env:UI_SHOTS_THEME } else { 'crystal' }
$logDir = Join-Path $T 'logs'
New-Item -ItemType Directory -Force -Path $logDir, $OutDir | Out-Null
$log = Join-Path $logDir 'ui-shots.log'
$out = Join-Path $logDir 'ui-shots.out'
Remove-Item -Force -ErrorAction SilentlyContinue $log, $out

& "$PSScriptRoot/sync-data.ps1"
Write-Host 'ui-shots: dotnet build'
dotnet build src/Game/Game.csproj -c Debug --nologo -v q
if ($LASTEXITCODE -ne 0) { exit 1 }

function Start-Limited([string[]]$GodotArgs, [string]$StdOut) {
    $oldHome = $env:HOME; $oldAppData = $env:APPDATA; $oldUser = $env:USERPROFILE
    $env:HOME = $GodotHome; $env:APPDATA = $GodotHome; $env:USERPROFILE = $GodotHome
    try {
        $p = Start-Process -FilePath $Godot -ArgumentList $GodotArgs -NoNewWindow -PassThru -RedirectStandardOutput $StdOut
        $null = $p.Handle
        if (-not $p.WaitForExit($limit * 1000)) {
            $p.Kill($true)
            Write-Host "ui-shots: timeout after ${limit}s"
            return 124
        }
        $p.WaitForExit()
        return [int]$p.ExitCode
    } finally { $env:HOME = $oldHome; $env:APPDATA = $oldAppData; $env:USERPROFILE = $oldUser }
}

$null = Start-Limited @('--headless', '--path', 'src/Game', '--import') (Join-Path $logDir 'import.out')
Write-Host "ui-shots: run (window $Resolution, limit ${limit}s)"
$code = Start-Limited @('--path', 'src/Game', '--resolution', $Resolution, '--log-file', $log, '--',
    '--autostart', "--seed=$seed", "--size=$size", "--ui-shots=$OutDir", "--ui-shots-scene=$scene", "--ui-theme=$theme") $out

Get-Content $out | Where-Object { $_ -match '^UI_SHOTS' }
if (Select-String -Path $log, $out -Pattern 'ERROR:|UNHANDLED_EXCEPTION' -Quiet) {
    Write-Host 'ui-shots: error markers in log'
    if ($code -eq 0) { $code = 1 }
}
if ($code -ne 0) { Write-Host "ui-shots: FAIL (exit code $code), log: $log"; exit $code }
Write-Host "ui-shots: OK -> $OutDir"
