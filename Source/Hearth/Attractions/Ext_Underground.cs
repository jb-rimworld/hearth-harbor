// SPDX-License-Identifier: MIT
// 1.4.0 Attractions, theme Underground: additive hooks (owned by the Wild/Underground content agent). The review lines of both themes
// live in Ext_Wild.cs (WildKit.ThemeReview) so there is a single postfix.
using RimWorld;
using Verse;

namespace Hearth.Attractions
{
    /// <summary>The core must stand under a natural mountain roof (cave tour: the lantern rack is inside the cave).</summary>
    public class PlaceWorker_UnderRock : PlaceWorker
    {
        public override AcceptanceReport AllowsPlacing(BuildableDef checkingDef, IntVec3 loc, Rot4 rot, Map map, Thing thingToIgnore = null, Thing thing = null)
        {
            if (!Modules.On(ModuleId.Attractions)) return true;
            var roof = loc.GetRoof(map);
            if (roof == null || !roof.isNatural) return "HH.Attr.Place.UnderRock".TranslateOr("Needs the natural roof of a cave");
            return true;
        }
    }
}
