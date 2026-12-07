#!/bin/bash
# Long run: 15 in-game days at maximum speed, CSV + markdown report copied to docs/longrun/.
#   suite "longrun"        the showcase hotel;   suite "longrun.fresh"  a fresh small inn (4 guest beds, front desk, one tavern sign), nothing else
# Runs on the game's DEFAULT pace and unlock mode (Relaxed, Guests) unless HH_LONGRUN_PACE / HH_LONGRUN_UNLOCK say otherwise.
# Usage: tools/longrun/run_longrun.sh [label] [longrun|longrun.fresh]   (env MODDIR, TIMEOUT default 3000, HH_LONGRUN_DAYS default 15,
#        HH_LONGRUN_NOFORCE=1, HH_LONGRUN_KEEP_RESEARCH=1, HH_LONGRUN_COUNTER=1; see the header of Source/Hearth/Showcase/LongRunSuite.cs)
set -u
REPO="$(cd "$(dirname "$0")/../.." && pwd)"; MODDIR=${MODDIR:-$REPO}
LABEL=${1:-longrun1}
SUITE=${2:-longrun}
MODDIR=$MODDIR TIMEOUT=${TIMEOUT:-3000} "$REPO/tools/run_test.sh" $SUITE $LABEL
code=$?
S=/private/tmp/claude-501/hh_tests
mkdir -p "$REPO/docs/longrun"
N=longrun; [ "$SUITE" = "longrun.fresh" ] && N=longrun_fresh
for e in csv md; do [ -f "$S/longrun_$LABEL.$e" ] && cp "$S/longrun_$LABEL.$e" "$REPO/docs/longrun/$N.$e"; done
[ -f "$S/longrun_${LABEL}_sched.txt" ] && cp "$S/longrun_${LABEL}_sched.txt" "$REPO/docs/longrun/${N}_sched.txt"
[ -f "$S/longrun_${LABEL}_letters.txt" ] && cp "$S/longrun_${LABEL}_letters.txt" "$REPO/docs/longrun/${N}_letters.txt"
ls -la "$REPO/docs/longrun"
exit $code
