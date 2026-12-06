#!/bin/bash
# Runs every module's suites in its own game instance (no cross-suite state), up to 3 in parallel.
# Usage: tools/test_matrix.sh [label-prefix] [group ...]   default groups: all modules
# Result summary: /private/tmp/claude-501/hh_tests/matrix_<prefix>.txt
# 1.4.0 groups: core = core.* (incl. core.pace), unlock = unlock.*, attr = attr.*, daytour = inn.daytour.* (also part of inn),
#   compat = compat.* with other mods loaded for the run. Default: Dubs Bad Hygiene + Vanilla Factions Expanded (+ Entertaining Ideas when cached)
#   from the local Workshop cache through tools/compat_mods.sh (linked in for the run only, nothing installed). COMPAT_MODS="<packageIds>" with
#   EXTRA_MOD_DIRS="<folders>" overrides; COMPAT_MODS="-" runs the group without extra mods (the compat suites then skip themselves).
R="$(cd "$(dirname "$0")/.." && pwd)"; P=${1:-m}; shift
G=${@:-"core inn venues kitchen casino bank insurance ui wellness city underworld hospcompat finance dlc unlock attr daytour compat"}
"$R/Source/build.sh" 1.7 --tests | grep -E "error" && exit 2
cd "$R" && uv run --with pillow python3 tools/placeholder_textures.py >/dev/null
S=/private/tmp/claude-501/hh_tests; OUT=$S/matrix_$P.txt; : > $OUT
for g in $G; do
  q="$g.*"; extra=""
  [ $g = daytour ] && q="inn.daytour.*"
  if [ $g = compat ]; then
    if [ -z "${COMPAT_MODS:-}" ]; then
      cm=$("$R/tools/compat_mods.sh")
      EXTRA_MOD_DIRS=$(echo "$cm" | sed -n "s/.*EXTRA_MOD_DIRS='\([^']*\)'.*/\1/p"); COMPAT_MODS=$(echo "$cm" | sed -n "s/.*COMPAT_MODS='\([^']*\)'.*/\1/p")
    fi
    extra="${COMPAT_MODS:-}"; [ "$extra" = "-" ] && { extra=""; EXTRA_MOD_DIRS=""; }
  fi
  ( EXTRA_MOD_DIRS="$([ $g = compat ] && echo "${EXTRA_MOD_DIRS:-}")" BUILD=0 TIMEOUT=1500 "$R/tools/run_test.sh" "smoke,$q" "${P}_$g" $extra > $S/matrix_${P}_$g.out 2>&1; echo "$g: $(grep -m1 -E '^RESULT|NO RESULT' $S/matrix_${P}_$g.out) · red errors $(grep -m1 'red errors' $S/matrix_${P}_$g.out | grep -oE '[0-9]+$')" >> $OUT ) &
  sleep 20
  while [ $(jobs -r | wc -l) -ge 3 ]; do sleep 5; done
done
wait
sort $OUT; echo "details: $S/result_${P}_<group>.txt"
