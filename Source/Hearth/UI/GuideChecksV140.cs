// SPDX-License-Identifier: MIT
using RimWorld;
using Verse;
using Hearth.Attractions;
using Hearth.Compat.Dbh;

namespace Hearth.Shell
{
    /// <summary>
    /// Guide checks of the 1.4.0 topics (Common/Defs/UI/GuideTopics.xml): pace and unlocks, day tourists, attractions, arcade, paid amenities.
    /// Read-only lookups on existing state; each runs inside <see cref="GuideChecks.Eval"/>'s guard. Registered from <see cref="UiModule.OnDefsLoaded"/>.
    /// </summary>
    public static class GuideChecksV140
    {
        public static void Register()
        {
            // the first step of the Guests ladder; in Tech level and Research mode (or when Guests falls back) there is no ladder, so it counts as done
            GuideChecks.Register("unlockFirstRegulars", () => Unlocks.EffectiveMode != CoreResearchMode.Guests || UnlockLedger.IsEarned("inn.m1"));
            GuideChecks.Register("attractionBuilt", () => AnyHome(m => AttractionCatalog.Sites(m).Count > 0));
            GuideChecks.Register("attractionVisited", () => UnlockLedger.Get("attractionVisits") > 0f);
            GuideChecks.Register("dayTouristReason", () => GuideChecks.Eval("venueReady") || GuideChecks.Eval("attractionBuilt"));
            GuideChecks.Register("dayTouristSeen", () => UnlockLedger.Get("dayVisitors") > 0f);
            GuideChecks.Register("arcadeOpen", () =>
            {
                var p = DefDatabase<ResearchProjectDef>.GetNamedSilentFail("HH_CityLife_1");
                return p != null && GuideChecks.Eval("hosting") && Unlocks.IsOpen(p);
            });
            GuideChecks.Register("dbhHosting", () => DbhTypes.Active && GuideChecks.Eval("hosting"));
        }

        static bool AnyHome(System.Func<Map, bool> f)
        {
            if (Current.ProgramState != ProgramState.Playing) return false;
            foreach (var m in Find.Maps) if (m.IsPlayerHome && f(m)) return true;
            return false;
        }
    }
}
