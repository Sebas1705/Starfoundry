# Shared helpers for the tools/agent scripts (dot-sourced). Windows PowerShell 5.1 compatible.
$script:Marker = '.sf-play-copy'

function Get-RepoRoot { (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path }

# The Godot version is read from the game's SDK reference (Godot.NET.Sdk/4.8.0), so there is one place to change it.
# Godot names its releases without a trailing zero patch: the SDK 4.8.0 belongs to the engine 4.8.
function Get-GodotVersion {
    $csproj = Get-Content -Raw -LiteralPath (Join-Path (Get-RepoRoot) 'game\Starfoundry.Game.csproj')
    if ($csproj -notmatch 'Godot\.NET\.Sdk/(\d+\.\d+(\.\d+)?)') { throw 'Could not read the Godot version from game/Starfoundry.Game.csproj' }
    $Matches[1] -replace '^(\d+\.\d+)\.0$', '$1'
}

# GODOT_PATH, else the exact version the game needs: the portable copy of the release tools, then the winget package.
function Get-GodotConsole {
    if ($env:GODOT_PATH -and (Test-Path $env:GODOT_PATH)) { return $env:GODOT_PATH }
    $ver = Get-GodotVersion
    foreach ($dir in "Starfoundry\release-tools\godot-$ver", 'Microsoft\WinGet\Packages') {
        $g = Get-ChildItem -Path (Join-Path $env:LOCALAPPDATA $dir) -Recurse -Filter "Godot_v$ver-stable_mono_win64_console.exe" -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($g) { return $g.FullName }
    }
    throw "Godot $ver Mono console exe not found; set GODOT_PATH."
}

function Get-Ffmpeg {
    $c = Get-Command ffmpeg -ErrorAction SilentlyContinue
    if ($c) { return $c.Source }
    $pk = Join-Path $env:LOCALAPPDATA 'Microsoft\WinGet\Packages'
    $f = Get-ChildItem -Path $pk -Recurse -Filter 'ffmpeg.exe' -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $f) { throw 'ffmpeg not found (winget install Gyan.FFmpeg).' }
    $f.FullName
}

# True only for a directory that new-play-copy.ps1 created (marker file with the expected header).
function Test-PlayCopy([string]$Path) {
    $m = Join-Path $Path $script:Marker
    (Test-Path -LiteralPath $m) -and ((Get-Content -LiteralPath $m -TotalCount 1) -eq 'starfoundry-play-copy v1')
}
