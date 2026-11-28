# Draws the README pictures in docs/screens with made-up demo data (no real account or names).
# Run on Windows after a build: .\scripts\screens.ps1 publish\win-x64\ViggoPlus.exe
param([string]$Exe = "publish\win-x64\ViggoPlus.exe")
$out = Join-Path $PSScriptRoot "..\docs\screens"
New-Item -ItemType Directory -Force $out | Out-Null
$demo = "--demo", "--day", "2026-11-26", "--at", "13:40"
function Shot($name, [string[]]$extra) {
    & $Exe --shot (Join-Path $out "$name.png") @extra | Out-Null
    Remove-Item (Join-Path $out "$name-icon-*.png") -ErrorAction SilentlyContinue
}
Shot "panel" $demo
Shot "panel-friend" ($demo + "--friend", "0")
Shot "week" ("--demo", "--day", "2026-11-26", "--at", "09:20", "--week")
Shot "lesson" ($demo + "--week", "--lesson", "4")
foreach ($p in "Generelt", "Panel", "Ikonet", "Timer", "Egne", "Venner", "Notifikationer") {
    Shot "settings-$($p.ToLower())" ($demo + "--settings", "--page", $p)
}
