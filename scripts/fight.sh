#!/bin/bash
here="$(cd "$(dirname "$0")/.." && pwd)"
G="$here/tools/gatsby/bin/Release/net10.0/gatsby.exe"
out="$(mktemp)"
start=$(date +%s)
"$G" run "$@" < /dev/null > "$out" 2>&1
flat="$(tr -d ' \n' < "$out")"
echo "$flat" | grep -oE '\{"fight":[^}]*\}'
echo "$flat" | grep -oE '"hit":[0-9]+,"t":[0-9.]+,"cause":"[^"]*"[^}]*"foreseen":(true|false),"blocker":"[^"]*","touch_in":[-0-9.]+' |
  sed -E 's/"owner":"[^"]*",//; s/\\u003E/>/g'
echo "$flat" | grep -oE '"(wins|boss_left|survived|hits_per_min|speed_x)":[0-9.]+' | tail -5 | tr '\n' ' '
echo "real=$(( $(date +%s) - start ))s"
echo "$flat" | grep -oE '"causes":\{[^}]*\}[^}]*\}' | head -1
echo "$flat" | grep -oE '\{"cls":"[^"]*","n":[0-9]+,"e16":[0-9.]+,"e32":[0-9.]+,"e60":[0-9.]+'
echo "$flat" | grep -oE '"log":"[^"]*"' | tail -1
rm -f "$out"
