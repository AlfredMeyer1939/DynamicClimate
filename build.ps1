# Builds DynamicClimate.dll and installs it into the game's local Mods folder.
# Run from PowerShell:  & .\build.ps1   (add -NoInstall while the game is running: build only)
# Set -SteamLibrary to the Steam library that has Cities: Skylines and the Harmony Workshop mod (2040656402).
param([switch]$NoInstall, [string]$SteamLibrary = 'C:\Program Files (x86)\Steam')
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$game = Join-Path $SteamLibrary 'steamapps\common\Cities_Skylines\Cities_Data\Managed'
$harmony = Join-Path $SteamLibrary 'steamapps\workshop\content\255710\2040656402\CitiesHarmony.Harmony.dll'
$csc = 'C:\Windows\Microsoft.NET\Framework64\v3.5\csc.exe'
$out = Join-Path $here 'bin'
New-Item -ItemType Directory -Force $out | Out-Null
$refs = @('mscorlib','System','System.Core','UnityEngine','ICities','ColossalManaged','Assembly-CSharp') | ForEach-Object { '/reference:' + (Join-Path $game "$_.dll") }
$refs += '/reference:' + (Join-Path $here 'lib\CitiesHarmony.API.dll')
$refs += '/reference:' + $harmony
$src = Get-ChildItem (Join-Path $here 'Source') -Filter *.cs | ForEach-Object { $_.FullName }
& $csc /nologo /nostdlib /noconfig /target:library /optimize+ /codepage:65001 ('/out:' + (Join-Path $out 'DynamicClimate.dll')) $refs $src
if ($LASTEXITCODE -ne 0) { throw 'build failed' }
Copy-Item (Join-Path $here 'lib\CitiesHarmony.API.dll') $out -Force
# shipped with the mod: the licence of CitiesHarmony.API, and the Workshop preview image used by the game's Share button
Copy-Item (Join-Path $here 'THIRD-PARTY-NOTICES.txt') $out -Force
Copy-Item (Join-Path $here 'workshop\PreviewImage.png') $out -Force
if ($NoInstall) { Write-Host "built $out (not installed)"; return }

$mods = Join-Path $env:LOCALAPPDATA 'Colossal Order\Cities_Skylines\Addons\Mods\DynamicClimate'
New-Item -ItemType Directory -Force $mods | Out-Null
# the game would also compile a Source folder: remove the old source-only install
if (Test-Path (Join-Path $mods 'Source')) { Remove-Item -Recurse -Force (Join-Path $mods 'Source') }
Copy-Item (Join-Path $out 'DynamicClimate.dll') $mods -Force
Copy-Item (Join-Path $out 'CitiesHarmony.API.dll') $mods -Force
Copy-Item (Join-Path $out 'THIRD-PARTY-NOTICES.txt') $mods -Force
Copy-Item (Join-Path $out 'PreviewImage.png') $mods -Force
Write-Host "installed to $mods"
