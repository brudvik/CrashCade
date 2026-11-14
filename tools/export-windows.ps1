# Builds a Windows version of CrashCade that friends can unzip and play.
# Output: export/CrashCade-windows.zip (the game plus Valve's steam_api64.dll).
# Usage: powershell -ExecutionPolicy Bypass -File tools/export-windows.ps1 [-Godot <path to Godot console exe>]
param(
    [string]$Godot = "D:\Development\Tools\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root "export\windows"

if (Test-Path $out) { Remove-Item -Recurse -Force $out }
New-Item -ItemType Directory -Force $out | Out-Null

& $Godot --headless --path (Join-Path $root "game") --export-release "Windows Desktop" (Join-Path $out "CrashCade.exe")
if ($LASTEXITCODE -ne 0) { throw "Godot-eksporten feilet (kode $LASTEXITCODE)." }

# Steam looks for steam_api64.dll next to the game.
Copy-Item (Join-Path $root "third_party\steamworks\Windows-x64\steam_api64.dll") $out

$zip = Join-Path $root "export\CrashCade-windows.zip"
if (Test-Path $zip) { Remove-Item -Force $zip }
Compress-Archive -Path (Join-Path $out "*") -DestinationPath $zip
Write-Host "Ferdig: $zip"
