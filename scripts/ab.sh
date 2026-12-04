#!/bin/bash
here="$(cd "$(dirname "$0")/.." && pwd)"
G="$here/tools/gatsby/bin/Release/net10.0/gatsby.exe"
levels="${LEVELS:-Clown Devil Robot SallyStagePlay}"
reset() { "$G" tune < /dev/null > /dev/null; "$G" off < /dev/null > /dev/null; }
for cfg in "$@"; do
  reset
  case "$cfg" in
    base) ;;
    off:*) "$G" off ${cfg#off:} < /dev/null > /dev/null ;;
    *) "$G" tune ${cfg//,/ } < /dev/null > /dev/null ;;
  esac
  for lv in $levels; do
    line="$(bash "$here/scripts/fight.sh" level=$lv fights="${FIGHTS:-3}" practice=3 render=0 steps=4 seed="${SEED:-1}" 2>&1 | grep -E '"wins"')"
    echo "[$cfg] $lv $line"
  done
done
reset
