// SPDX-License-Identifier: MIT
// 1.4.0 Attractions, theme Underground: in-game suites attr.underground.* (the wave 3 content agent for Wild + Underground owns this file).
#if HH_TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Hearth.Guests;
using Hearth.Testing;

namespace Hearth.Attractions
{
    /// <summary>Ruin tour and cave tour: definitions, the guide bonus, the rock place worker, a colonist and a guest visit each, review lines.</summary>
    public sealed class AttrUndergroundSuite : HearthTestSuite
    {
        public override string Name => "attr.underground.tours";
        public override ModuleId Module => ModuleId.Attractions;
        public override int MaxTicks => 40000;

        public override IEnumerable<int> Run(TestContext t) => GuestTestKit.WithoutGuestBrain(Wrapped(t));

        IEnumerable<int> Wrapped(TestContext t)
        {
            var st = UnlockTestState.Begin();
            var kept = AttrTestKit.Quiet();
            var plots = new List<AttrPlot>(); var extra = new List<Thing>();
            try { foreach (var x in Body(t, plots, extra)) yield return x; }
            finally
            {
                foreach (var th in extra) if (th != null && !th.Destroyed) th.Destroy();
                foreach (var p in plots) p.Clear();
                AttrTestKit.Restore(kept);
                st.End();
            }
        }

        IEnumerable<int> Body(TestContext t, List<AttrPlot> plots, List<Thing> extra)
        {
            AttrTestKit.UnlockAll();
            var ruin = AttrTestKit.Def("HH_Attr_RuinTour"); var cave = AttrTestKit.Def("HH_Attr_CaveTour");
            foreach (var d in new[] { ruin, cave })
            {
                t.Check(d != null && d.theme == AttractionTheme.Underground && d.TierLetter == "C" && d.visit.mode == VisitMode.Wander && d.staff != null && Math.Abs(d.staff.priceBonus - 0.4f) < 1e-4f && d.staff.label == "guide",
                    (d?.defName ?? "?") + ": Underground, tier C, wander, guide +40 %");
                if (d != null) t.Check(!d.site.unroofed && d.Core.comps.Any(c => c is CompProperties_Attraction), d.defName + ": the site may be roofed; comp injected");
            }
            t.Check(ruin.offeredWhen.Contains(WildTestKit.Tr("HH_Trait_Ruins")) && cave.offeredWhen.Contains(WildTestKit.Tr("HH_Trait_Cave")), "offered on ruins / caves");
            var lantern = DefDatabase<ThingDef>.GetNamedSilentFail("HH_Attr_CaveLantern");
            t.Check(lantern != null && lantern.comps.Any(c => c is CompProperties_Glower), "the cave lantern add-on glows");
            var seen = new HashSet<string>();
            for (int i = 0; i < 80; i++) seen.Add(WildTestKit.Review(cave) ?? "");
            t.Check(seen.Count == 3 && seen.All(s => s.Contains("cave tour")), "underground review lines: 3 distinct (" + seen.Count + ")");

            // the core of the cave tour must stand under a natural roof
            var plot0 = AttrTestKit.Plot(t, 5);
            if (plot0 != null)
            {
                plots.Add(plot0);
                var map = plot0.Map; var c = plot0.Center; var pw = new PlaceWorker_UnderRock();
                var rack = cave.Core;
                var oldRoof = map.roofGrid.RoofAt(c);
                map.roofGrid.SetRoof(c, null);
                t.Check(!pw.AllowsPlacing(rack, c, Rot4.North, map).Accepted, "lantern rack in the open: refused");
                map.roofGrid.SetRoof(c, RoofDefOf.RoofRockThick);
                t.Check(pw.AllowsPlacing(rack, c, Rot4.North, map).Accepted, "lantern rack under mountain roof: accepted");
                map.roofGrid.SetRoof(c, RoofDefOf.RoofConstructed);
                t.Check(!pw.AllowsPlacing(rack, c, Rot4.North, map).Accepted, "under a built roof: refused");
                map.roofGrid.SetRoof(c, oldRoof);
            }

            // guide on duty raises the price by 40 %
            AttrPlot gplot = null;
            var rsite = AttrTestKit.BuildSite(t, ruin, out gplot); if (gplot != null) plots.Add(gplot);
            if (rsite != null)
            {
                var p0 = AttractionCatalog.Price(rsite);
                rsite.Comp.StaffTick(AttrTestKit.Colonist(t, gplot));
                t.Check(AttractionCatalog.Price(rsite) == p0 * 1.4f, $"guide on duty: price {p0.ToStringShort()} -> {AttractionCatalog.Price(rsite).ToStringShort()}");
            }

            gplot?.Clear(); plots.Remove(gplot); plot0?.Clear(); plots.Remove(plot0);
            foreach (var x in WildTestKit.Cycle(t, ruin, plots)) yield return x;
            foreach (var x in WildTestKit.Cycle(t, cave, plots)) yield return x;
            yield return 1;
        }
    }
}
#endif
