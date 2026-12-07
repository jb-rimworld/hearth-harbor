// SPDX-License-Identifier: MIT
// 1.4.0 Attractions, theme Shore: in-game suites attr.shore.* (the wave 3 content agent for Shore + Everywhere owns this file).
#if HH_TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Hearth.City.Tests;
using Hearth.Guests;
using Hearth.Testing;

namespace Hearth.Attractions
{
    /// <summary>Shore: beach stand, swim area (PLAN §6.4 rules) and fishing pier: offer by traits, site check, visits and prices.</summary>
    public sealed class AttrShoreSuite : HearthTestSuite
    {
        public override string Name => "attr.shore.visits";
        public override ModuleId Module => ModuleId.Attractions;
        public override int MaxTicks => 60000;

        public override IEnumerable<int> Run(TestContext t) => GuestTestKit.WithoutGuestBrain(Wrapped(t));

        IEnumerable<int> Wrapped(TestContext t)
        {
            var st = UnlockTestState.Begin(); var kept = AttrTestKit.Quiet(); var plots = new List<AttrPlot>(); var extra = new List<Thing>();
            try { AttrTestKit.UnlockAll(); foreach (var x in Body(t, plots, extra)) yield return x; }
            finally { foreach (var e in extra) if (e != null && !e.Destroyed) e.Destroy(); foreach (var p in plots) p.Clear(); AttrTestKit.Restore(kept); st.End(); }
        }

        IEnumerable<int> Body(TestContext t, List<AttrPlot> plots, List<Thing> extra)
        {
            var map = t.Map;
            var beach = AttrTestKit.Def("HH_Attr_BeachStand"); var swim = AttrTestKit.Def("HH_Attr_SwimArea"); var pier = AttrTestKit.Def("HH_Attr_FishingPier");
            t.Check(beach != null && swim != null && pier != null, "the three shore attractions exist");
            if (beach == null || swim == null || pier == null) yield break;
            t.Check(beach.TierLetter == "B" && beach.techLevel == TechLevel.Neolithic && beach.price.silver == 8 && beach.visit.mode == VisitMode.Sit && beach.AddOns.Count() == 2, "beach stand: tier B, Neolithic, 8 silver, Sit, deck chair + parasol");
            t.Check(swim.TierLetter == "C" && swim.visit.mode == VisitMode.Swim && swim.price.silver == 12 && Mathf.Approximately(swim.staff.priceBonus, 0.3f), "swim area: tier C, 12 silver, lifeguard +30 %");
            t.Check(pier.TierLetter == "B" && pier.techLevel == TechLevel.Neolithic && pier.price.silver == 6 && pier.visit.mode == VisitMode.Interact && pier.AddOns.Count() == 1 && pier.theme == AttractionTheme.Shore, "fishing pier: Shore, tier B, Neolithic, 6 silver, Interact");
            t.Check(pier.offeredWhenAny.Select(x => x.defName).OrderBy(x => x).SequenceEqual(new[] { "HH_Trait_Coast", "HH_Trait_Lake", "HH_Trait_River" }), "fishing pier: Coast or Lake or River");

            // offered by traits: without water exactly as the traits say, with a painted lake shore all three
            foreach (var d in new[] { beach, swim, pier }) t.Check(AttractionCatalog.IsOffered(d, map) == ThemeKit.ExpectedOffer(d, map), d.defName + ": offered " + AttractionCatalog.IsOffered(d, map) + " as its traits say");
            var shore = AttrTestKit.BeachPlot(t, out int water, out int sand);
            if (shore == null) yield break;
            plots.Add(shore);
            t.Check(AttractionCatalog.IsOffered(beach, map) && AttractionCatalog.IsOffered(swim, map) && AttractionCatalog.IsOffered(pier, map), $"a lake shore ({water} water, {sand} sand cells): beach stand, swim area and fishing pier are offered");

            // fishing pier: placement and site
            var c = shore.Center;
            t.Check(PlaceWorker_AttractionSite.Check(pier.Core, c, map).Accepted, "pier accepted at the shore: " + PlaceWorker_AttractionSite.Check(pier.Core, c, map).Reason);
            var dry = c + new IntVec3(0, 0, -(sand + 3));
            if (dry.InBounds(map) && PlaceWorker_AttractionSite.CountNeed(map, dry, pier, 0) < pier.site.need[0].min)
                t.Check(!PlaceWorker_AttractionSite.Check(pier.Core, dry, map).Accepted, "pier refused far from open water");
            shore.Clear(); plots.Remove(shore);

            var site = ThemeKit.Build(t, pier, plots, out var pplot);
            if (site != null)
            {
                t.Check(AttractionCatalog.OpenNow(site, out string why), "fishing pier open: " + why);
                foreach (var x in ThemeKit.ColonistFree(t, site, pplot, new AttrVisitRun())) yield return x;
                var run = new AttrVisitRun(); bool nearCore = false;
                var g = AttrTestKit.Guest(t, pplot); var paid0 = AttrTestKit.Posted("Attraction: " + pier.label);
                foreach (var x in AttrTestKit.Visit(site, g, run, 7000, r => { if (g.Spawned && g.Position.DistanceTo(site.Core.Position) <= 3.5f) nearCore = true; })) yield return x;
                t.Check(run.Settled && run.Outcome.Full && AttrTestKit.Posted("Attraction: " + pier.label) - paid0 == Money.FromSilver(6), "a guest fished for 6 silver");
                t.Check(nearCore, "the guest stood at the pier");
                t.Check(AttrDefs.ThoughtOf(pier)?.defName == "HH_Attr_EnjoyedShore", "thought: enjoyed our beach");
            }

            // beach stand: deck chair seat, price 8, thought
            var bs = ThemeKit.Build(t, beach, plots, out var bplot);
            if (bs != null)
            {
                t.Check(bs.Comp.Seats.Any(s => s.def.defName == "HH_Attr_DeckChair") && bplot.Things.Any(x => x.def.defName == "HH_Attr_Parasol"), "beach stand with a deck chair seat and a parasol");
                foreach (var x in ThemeKit.ColonistFree(t, bs, bplot, new AttrVisitRun())) yield return x;
                foreach (var x in ThemeKit.GuestPays(t, bs, bplot, new AttrVisitRun(), Money.FromSilver(8))) yield return x;
            }

            // swim area: PLAN §6.4
            var sw = AttrTestKit.BuildSite(t, swim, out var wplot); if (wplot != null) plots.Add(wplot);
            if (sw == null) yield break;
            t.Check(swim.openWhen.minOutdoorTemp >= 18f, "swims from 18 °C: " + swim.openWhen.minOutdoorTemp);
            t.Check(sw.Comp.SwimCells.Count > 0 && sw.Comp.SwimCells.All(cc => cc.Standable(map) && cc.DistanceTo(sw.Core.Position) <= 8.5f), "all " + sw.Comp.SwimCells.Count + " swim cells are wadeable (standable) and within 8 cells of the core");
            var g1 = AttrTestKit.Guest(t, wplot);
            if (g1 != null)
            {
                var gi = GuestApi.Info(g1); if (g1.needs?.food != null) g1.needs.food.CurLevel = 0.7f; float food0 = g1.needs?.food?.CurLevel ?? 0f;
                var run = new AttrVisitRun(); bool far = false, soakBlocked = true;
                var soak = AttrPatches.SoakingWet;
                foreach (var x in AttrTestKit.Visit(sw, g1, run, 9000, r =>
                {
                    if (g1.Spawned && g1.Position.DistanceTo(sw.Core.Position) > 8.5f && AttrPatches.SwimmingNow.Contains(g1)) far = true;
                    if (soak != null && AttrPatches.SwimmingNow.Contains(g1) && g1.needs?.mood != null)
                    {
                        g1.needs.mood.thoughts.memories.RemoveMemoriesOfDef(soak);
                        g1.needs.mood.thoughts.memories.TryGainMemory(soak);
                        if (g1.needs.mood.thoughts.memories.GetFirstMemoryOfDef(soak) != null) soakBlocked = false;
                    }
                })) yield return x;
                t.Check(run.Settled && run.Outcome.Full, "a full swim: " + run.Outcome.Reason);
                t.Check(!far, "the swimmer stayed within 8 cells of the core");
                t.Check(soakBlocked, "no 'soaking wet' while swimming");
                t.Check((g1.needs?.food?.CurLevel ?? 0f) < food0, $"swimming made hungry: food {food0:0.000} → {(g1.needs?.food?.CurLevel ?? 0f):0.000} (nudge {swim.visit.hungerNudge})");
                t.Check(swim.visit.hygieneNudge > 0f && swim.visit.hungerNudge > 0f && swim.visit.hungerNudge <= 0.15f, "small hunger and hygiene nudge in the def");
            }

            // danger: a hostile within 25 cells ends the swim, farther away does not
            var swimmer = AttrTestKit.Colonist(t, wplot, 0);
            var foe = SpawnFoe(map, wplot);
            if (swimmer != null && foe != null)
            {
                extra.Add(foe);
                var all = GenRadial.RadialCellsAround(foe.Position, 40f, true).Where(cc => cc.InBounds(map) && cc.Standable(map)).ToList();
                var at20 = all.FirstOrDefault(cc => cc.DistanceTo(foe.Position) >= 18f && cc.DistanceTo(foe.Position) <= 22f);
                var at30 = all.FirstOrDefault(cc => cc.DistanceTo(foe.Position) >= 28f && cc.DistanceTo(foe.Position) <= 33f);
                if (at20.IsValid) { AttrTestKit.Teleport(swimmer, at20); t.Check(JobDriver_AttractionVisit.SwimDanger(swimmer, out string dz), "hostile 20 cells away: out of the water (" + dz + ")"); }
                if (at30.IsValid) { AttrTestKit.Teleport(swimmer, at30); t.Check(!JobDriver_AttractionVisit.SwimDanger(swimmer, out _), "hostile 30 cells away: stays in"); }
            }
            else t.Note("no foe or swimmer for the danger distance check");
            yield return 1;
        }

        static Pawn SpawnFoe(Map map, AttrPlot plot)
        {
            var fac = Find.FactionManager.RandomEnemyFaction(false, false, false); if (fac == null) return null;
            var p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(fac.def.basicMemberKind ?? PawnKindDefOf.Villager, fac, PawnGenerationContext.NonPlayer, -1, forceGenerateNewPawn: true));
            p.equipment?.DestroyAllEquipment();
            var at = plot.Center + new IntVec3(0, 0, 0);
            if (!CellFinder.TryFindRandomCellNear(at, map, 6, cc => cc.Standable(map) && cc.GetFirstPawn(map) == null, out var cell)) { p.Destroy(); return null; }
            GenSpawn.Spawn(p, cell, map);
            p.jobs?.StartJob(JobMaker.MakeJob(JobDefOf.Wait, 2000), JobCondition.InterruptForced);
            return p;
        }
    }
}
#endif
