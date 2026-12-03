#!/usr/bin/env bash
# Download the mockup fonts (Google Fonts, OFL) into docs/ui-redesign/fonts/. Re-runnable.
set -u
D="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
ROOT="$(cd "$D/../.." && pwd)"
F="$D/fonts"
mkdir -p "$F"
B=https://raw.githubusercontent.com/google/fonts/main/ofl

# project fonts (already in the repo)
for f in AlegreyaSans-Regular AlegreyaSans-Bold AlegreyaSC-Regular AlegreyaSC-Bold Kurale-Regular; do
  cp "$ROOT/src/Game/art/fonts/$f.ttf" "$F/"
done
cp "$ROOT/licenses/font-AlegreyaSans-OFL.txt" "$F/OFL-AlegreyaSans.txt"
cp "$ROOT/licenses/font-AlegreyaSC-OFL.txt" "$F/OFL-AlegreyaSC.txt"
cp "$ROOT/licenses/font-Kurale-OFL.txt" "$F/OFL-Kurale.txt"

# dir|remote file|local file|license name
while IFS='|' read -r dir remote local lic; do
  [ -z "$dir" ] && continue
  curl -g -fsSL -o "$F/$local" "$B/$dir/$remote" || echo "FAIL font $dir/$remote"
  for l in OFL.txt LICENSE.txt; do
    curl -fsSL -o "$F/OFL-$lic.txt" "$B/$dir/$l" && break
  done
done <<'EOF'
inter|Inter[opsz,wght].ttf|Inter-Variable.ttf|Inter
ibmplexsans|IBMPlexSans[wdth,wght].ttf|IBMPlexSans-Variable.ttf|IBMPlexSans
rubik|Rubik[wght].ttf|Rubik-Variable.ttf|Rubik
ptsans|PT_Sans-Web-Regular.ttf|PTSans-Regular.ttf|PTSans
ptsans|PT_Sans-Web-Bold.ttf|PTSans-Bold.ttf|PTSans
marckscript|MarckScript-Regular.ttf|MarckScript-Regular.ttf|MarckScript
ruslandisplay|RuslanDisplay-Regular.ttf|RuslanDisplay-Regular.ttf|RuslanDisplay
pressstart2p|PressStart2P-Regular.ttf|PressStart2P-Regular.ttf|PressStart2P
vt323|VT323-Regular.ttf|VT323-Regular.ttf|VT323
silkscreen|Silkscreen-Regular.ttf|Silkscreen-Regular.ttf|Silkscreen
silkscreen|Silkscreen-Bold.ttf|Silkscreen-Bold.ttf|Silkscreen
jersey10|Jersey10-Regular.ttf|Jersey10-Regular.ttf|Jersey10
tiny5|Tiny5[BLED,JITT,ROND,wdth,wght].ttf|Tiny5-Regular.ttf|Tiny5
monomakh|Monomakh-Regular.ttf|Monomakh-Regular.ttf|Monomakh
cormorant|Cormorant[wght].ttf|Cormorant-Variable.ttf|Cormorant
ebgaramond|EBGaramond[wght].ttf|EBGaramond-Variable.ttf|EBGaramond
EOF
ls -la "$F"
