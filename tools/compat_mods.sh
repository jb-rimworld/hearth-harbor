#!/bin/bash
# Other mods for the compat test group (Workshop copies in the local cache; nothing is downloaded, nothing installed).
# Usage: eval "$(tools/compat_mods.sh [dbh] [vfe] [ei])"   sets EXTRA_MOD_DIRS (folders) and COMPAT_MODS (packageIds in load order).
# Default: dbh vfe (and ei = SloppyMods Entertaining Ideas when a copy exists in the cache). Mods missing from the cache are left out;
# the compat suites skip themselves when their mod is not loaded.
C="${RH_MOD_CACHE:-$HOME/Library/Caches/RimlingModCompat/dl/steamapps/workshop/content/294100}"
want=${*:-dbh ei}
dirs=""; ids=""
add() { [ -f "$C/$1/About/About.xml" ] && { dirs="$dirs $C/$1"; ids="$ids $2"; }; }
for w in $want; do
  case $w in
    dbh) add 836308268 dubwise.dubsbadhygiene ;;
    vfe) add 2023507013 oskarpotocki.vanillafactionsexpanded.core; add 1718190143 vanillaexpanded.vfecore; add 2028381079 vanillaexpanded.vfespacer ;;
    ei)  # SloppyMods Entertaining Ideas has no fixed folder id in this script: look it up by packageId
         d=$(grep -l "<packageId>kanid99.entertainingideas</packageId>" "$C"/*/About/About.xml 2>/dev/null | head -1)
         [ -n "$d" ] && { dirs="$dirs $(dirname $(dirname $d))"; ids="$ids kanid99.entertainingideas"; } ;;
  esac
done
echo "export EXTRA_MOD_DIRS='${dirs# }' COMPAT_MODS='${ids# }'"
