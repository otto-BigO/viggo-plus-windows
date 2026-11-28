#!/bin/bash
# Builds Viggo+ for x64 and ARM64 and makes the Velopack installers and update packages in releases/.
# With --upload it also makes the GitHub release v<version> with the notes from CHANGELOG.md.
set -euo pipefail
cd "$(dirname "$0")/.."
export DOTNET_ROOT="$HOME/.dotnet" PATH="$HOME/.dotnet:$HOME/.dotnet/tools:$PATH" DOTNET_CLI_TELEMETRY_OPTOUT=1

repo="https://github.com/otto-BigO/viggo-plus-windows"
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' src/ViggoPlus.Windows/ViggoPlus.Windows.csproj)
notes="releases/notes-$version.md"
mkdir -p releases
# This version's section of the changelog, without its heading.
awk -v v="$version" '$0 ~ "^## "v" " {on=1; next} /^## / {on=0} on' CHANGELOG.md | sed '/./,$!d' > "$notes"
[ -s "$notes" ] || { echo "No CHANGELOG.md section for $version"; exit 1; }

dotnet test tests/ViggoPlus.Tests
for rid in win-x64 win-arm64; do
  out="publish/$rid"
  dotnet publish src/ViggoPlus.Windows -c Release -r "$rid" -o "$out"
  # The last release, so vpk can make a small delta package next to the full one.
  vpk download github --repoUrl "$repo" --channel "$rid" -o releases || true
  vpk "[win]" pack -u ViggoPlusApp -v "$version" -p "$out" -e ViggoPlus.exe -r "$rid" --channel "$rid" \
    --packTitle "Viggo+" --packAuthors otto-BigO -i src/ViggoPlus.Windows/ViggoPlus.ico \
    --releaseNotes "$notes" --shortcuts StartMenuRoot -o releases
done

if [ "${1:-}" = "--upload" ]; then
  files=()
  for rid in win-x64 win-arm64; do
    files+=("releases/ViggoPlusApp-$rid-Setup.exe" "releases/ViggoPlusApp-$rid-Portable.zip" "releases/releases.$rid.json" "releases/RELEASES-$rid")
    files+=(releases/ViggoPlusApp-"$version"-"$rid"-*.nupkg)
  done
  gh release create "v$version" --repo otto-BigO/viggo-plus-windows --target main --title "v$version" --notes-file "$notes" "${files[@]}"
fi
