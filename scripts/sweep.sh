#!/bin/bash
here="$(cd "$(dirname "$0")/.." && pwd)"
G="$here/tools/gatsby/bin/Release/net10.0/gatsby.exe"
levels="${LEVELS:-Veggies Slime Frogs Flower Baroness Clown Dragon Bee Pirate Mouse SallyStagePlay Train DicePalaceMain Devil FlyingBlimp FlyingBird FlyingGenie FlyingMermaid Robot}"
for lv in $levels; do
  out="$(mktemp)"
  timeout 600 "$G" run level=$lv fights="${FIGHTS:-1}" practice=3 render=0 steps=4 seconds=300 "$@" < /dev/null > "$out" 2>&1
  flat="$(tr -d ' \n' < "$out")"
  res="$(echo "$flat" | grep -oE '\{"fight":[^}]*\}' | sed -E 's/"fight":[0-9]+,//' | tr '\n' ' ')"
  causes="$(echo "$flat" | grep -oE '"causes":\{([^{}]|\{[^}]*\})*\}' | head -1 | sed -E 's/"causes"://; s/"n"://g; s/"foreseen"://g')"
  worst="$(echo "$flat" | grep -oE '\{"cls":"[^"]*","n":[0-9]+,"e16":[0-9.]+,"e32":[0-9.]+' | head -3 | sed -E 's/\{"cls":"([^"]*)","n":([0-9]+),"e16":([0-9.]+),"e32":([0-9.]+)/\1(n\2 \3\/\4)/' | tr '\n' ' ')"
  err="$(echo "$flat" | grep -oE '"error":"[^"]*"' | head -1)"
  echo "$lv | $res| $causes | $worst $err"
  rm -f "$out"
done
