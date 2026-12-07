// SPDX-License-Identifier: MIT
// 1.4.0 Attractions, themes Wild + Underground: in-game suites attr.wild.* (the wave 3 content agent for Wild + Underground owns this file).
// WildTestKit is shared with Tests_Underground.cs.
#if HH_TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Hearth.City.Tests;
using Hearth.Guests;
using Hearth.Testing;

namespace Hearth.Attractions
{
    /// <summary>One colonist visit and one guest visit on a painted site, shared by the Wild and Underground suites.</summary>
    public static class WildTestKit
    {
        public static MapTraitDef Tr(string n) => DefDatabase<MapTraitDef>.GetNamedSilentFail(n);

        public static IEnumerable<int> Cycle(TestContext t, AttractionDef d, List<AttrPlot> plots, Action<AttractionSiteRef> setup = null, Func<AttractionSiteRef, Pawn, IEnumerable<int>> afterGuest = null)
        {
            var data = AttractionsData.Instance;
            if (d == null) { t.Check(false, "attraction def missing"); yield break; }
            var ticks0 = d.visit.ticks;
            AttrPlot plot = null; Pawn guest = null;
            try
            {
                d.visit.ticks = new IntRange(500, 500);
                var site = AttrTestKit.BuildSite(t, d, out plot); if (plot != null) plots.Add(plot);
                if (site == null) { t.Check(false, d.defName + ": no site could be built"); yield break; }
                site.Comp.openHour = 0; site.Comp.closeHour = 24;   // the def's own hours (research station 6-20) must not depend on the test clock
                setup?.Invoke(site);
                string why = null;
                t.Check(AttractionCatalog.OpenNow(site, out why), d.defName + " built and open" + (why != null ? ": " + why : ""));
                int built = d.AddOns.Count(a => plot.Things.Any(x => x.def == a));
                t.Check(built == d.AddOns.Count(), d.defName + ": core and " + built + " add-on(s) built");
                string memo = "Attraction: " + d.label;

                // colonist: free, thought, counted
                var col = AttrTestKit.Colonist(t, plot);
                int cv0 = data.ColonistVisits(d.ActivityId); var paid0 = AttrTestKit.Posted(memo);
                var run = new AttrVisitRun();
                if (col != null) foreach (var x in AttrTestKit.Visit(site, col, run, 7000)) yield return x;
                t.Check(run.Started && run.Settled && run.Outcome.Full, $"{d.defName}: colonist {d.visit.mode} visit: started {run.Started}, settled {run.Settled}, full {run.Outcome.Full} {run.Outcome.Reason}");
                var th = AttrDefs.ThoughtOf(d);
                t.Check(th != null && col != null && col.needs.mood.thoughts.memories.GetFirstMemoryOfDef(th) != null, d.defName + ": colonist got " + th?.defName);
                t.Check(AttrTestKit.Posted(memo) == paid0, d.defName + ": colonist visit charged nothing");
                t.Note(d.defName + $": colonist visits counted +{data.ColonistVisits(d.ActivityId) - cv0}");
                if (d.visit.mode == VisitMode.Wander) t.Note(d.defName + ": the walk moved through " + run.Positions.Distinct().Count() + " cells");

                // guest: pays the quoted price (base, or base plus the staff bonus when a colonist happened to be on duty)
                guest = AttrTestKit.Guest(t, plot);
                if (guest == null) { t.Check(false, d.defName + ": a guest"); yield break; }
                var gi = GuestApi.Info(guest);
                int gv0 = data.Visits(d.ActivityId); float sat0 = gi.Satisfaction; var gpaid0 = AttrTestKit.Posted(memo);
                var basePrice = AttractionCatalog.VisitPrice(site);
                var staffPrice = d.staff != null ? basePrice * (1f + d.staff.priceBonus) : basePrice;
                run = new AttrVisitRun();
                foreach (var x in AttrTestKit.Visit(site, guest, run, 7000)) yield return x;
                var paid = AttrTestKit.Posted(memo) - gpaid0;
                t.Check(run.Settled && run.Outcome.Full && run.Outcome.Guest, d.defName + ": guest visit full: " + run.Outcome.Reason);
                t.Check(Near(paid, basePrice) || Near(paid, staffPrice), $"{d.defName}: guest paid {paid.ToStringShort()} (price {basePrice.ToStringShort()}, with staff {staffPrice.ToStringShort()})");
                t.Check(data.Visits(d.ActivityId) == gv0 + 1 && gi.Satisfaction > sat0, $"{d.defName}: counted, satisfaction {sat0:0.000} -> {gi.Satisfaction:0.000}");
                if (afterGuest != null) foreach (var x in afterGuest(site, guest)) yield return x;
            }
            finally
            {
                d.visit.ticks = ticks0;
                // free the square and send the guest home: later visits need room, and a leftover guest would visit other sites
                if (guest != null && !guest.Destroyed) { guest.jobs?.StopAll(); guest.Destroy(); }
                if (plot != null) { plot.Clear(); plots.Remove(plot); }
            }
        }

        /// <summary>Guests are charged whole silver (rounded up): the quote or at most one silver more.</summary>
        static bool Near(Money paid, Money quote) => paid.Silver >= quote.Silver - 0.01 && paid.Silver <= Math.Ceiling(quote.Silver) + 0.01;

        /// <summary>Generic review text of an attraction through the engine's private Review method (after our postfix).</summary>
        public static string Review(AttractionDef d)
        {
            var m = typeof(JobDriver_AttractionVisit).GetMethod("Review", BindingFlags.Static | BindingFlags.NonPublic);
            return m == null ? null : (string)m.Invoke(null, new object[] { d });
        }
    }

    /// <summary>Definitions of the eight Wild attractions: tiers, modes, traits, hide rules, the treehouse extension, the kite fleck, review lines.</summary>
    public sealed class AttrWildDefsSuite : HearthTestSuite
    {
        public override string Name => "attr.wild.defs";
        public override ModuleId Module => ModuleId.Attractions;
        public override int MaxTicks => 3000;

        public override IEnumerable<int> Run(TestContext t)
        {
            var want = new (string def, string tier, VisitMode mode)[]
            {
                ("HH_Attr_WildlifeHide", "B", VisitMode.Watch), ("HH_Attr_NatureTrail", "B", VisitMode.Wander), ("HH_Attr_ResearchStation", "C", VisitMode.Interact),
                ("HH_Attr_CanopyWalk", "C", VisitMode.Wander), ("HH_Attr_TreehouseSuite", "C", VisitMode.Bed), ("HH_Attr_KiteMeadow", "B", VisitMode.Wander),
                ("HH_Attr_BogBoardwalk", "B", VisitMode.Wander), ("HH_Attr_GlowWalk", "B", VisitMode.Wander),
            };
            foreach (var (def, tier, mode) in want)
            {
                var d = AttrTestKit.Def(def);
                t.Check(d != null && d.theme == AttractionTheme.Wild && d.TierLetter == tier && d.visit.mode == mode && d.buildings.Count >= 1 && d.buildings.Count <= 3,
                    $"{def}: Wild, tier {tier}, {mode}, core + {(d?.buildings.Count ?? 1) - 1} add-on(s)");
                if (d != null) t.Check(d.buildings.All(b => b.costList != null && !b.MadeFromStuff || b.defName == "HH_Attr_TrailMarker"), def + ": fixed cost list (the art keeps its colours)");
            }
            var trail = AttrTestKit.Def("HH_Attr_NatureTrail");
            t.Check(trail.hiddenWhenOffered.Contains(AttrTestKit.Def("HH_Attr_BogBoardwalk")) && trail.hiddenWhenOffered.Contains(AttrTestKit.Def("HH_Attr_GlowWalk")), "the nature trail steps aside for the bog boardwalk and the glow walk");
            var canopy = AttrTestKit.Def("HH_Attr_CanopyWalk");
            t.Check(canopy.offeredWhenAny.Contains(WildTestKit.Tr("HH_Trait_Jungle")) && canopy.offeredWhenAny.Contains(WildTestKit.Tr("HH_Trait_DenseForest")), "canopy walk: jungle or dense forest");
            var dense = WildTestKit.Tr("HH_Trait_DenseForest");
            t.Check(dense != null && dense.all.Any(c => c.counter == TraitCounter.Trees && c.min >= 200f) && dense.requires.Contains(WildTestKit.Tr("HH_Trait_Forest")), "dense forest = forest with at least 200 trees");
            var research = AttrTestKit.Def("HH_Attr_ResearchStation");
            t.Check(research.visit.study && research.visit.colonistsToo, "research station: guests study, colonists use it free");
            t.Check(HSettings.Get(AttrSettings.ResearchPerVisit) == 15f, "research per visit defaults to 15: " + HSettings.Get(AttrSettings.ResearchPerVisit));

            // treehouse bed definition
            var bed = DefDatabase<ThingDef>.GetNamedSilentFail("HH_Attr_TreehouseBed");
            var ext = bed?.GetModExtension<AttractionBedExtension>();
            t.Check(bed != null && ext != null && Math.Abs(ext.priceFactor - 1.5f) < 1e-4f && ext.rainShelter && ext.attraction == "HH_Attr_TreehouseSuite", "treehouse bed: attraction bed, night price x1.5, rain shelter");
            var soaking = DefDatabase<ThoughtDef>.GetNamedSilentFail("SoakingWet"); var slept = DefDatabase<ThoughtDef>.GetNamedSilentFail("SleptOutside");
            t.Check(ext != null && (soaking == null || ext.blockedMemories.Contains(soaking)) && (slept == null || ext.blockedMemories.Contains(slept)), "treehouse bed blocks 'soaking wet' and 'slept outside'");
            t.Check(bed != null && !bed.MadeFromStuff && (bed.researchPrerequisites == null || bed.researchPrerequisites.All(r => r.defName != "ComplexFurniture")) && bed.GetModExtension<AttractionNeedsTrees>() != null, $"treehouse bed: no stuff ({bed?.MadeFromStuff}), no furniture research ({string.Join("/", bed?.researchPrerequisites?.Select(r => r.defName) ?? new string[0])}), needs trees");

            // kite: a real fleck with a texture
            var kite = AttrTestKit.Def("HH_Attr_KiteMeadow");
            var kext = kite.GetModExtension<AttractionKite>();
            t.Check(kext != null && kext.fleck != null && kext.fleck.graphicData != null && kext.fleck.graphicData.Graphic != null && kext.fleck.graphicData.Graphic != BaseContent.BadGraphic, "kite meadow: fleck HH_Kite with a loaded texture");

            // review lines
            var seen = new HashSet<string>();
            for (int i = 0; i < 80; i++) seen.Add(WildTestKit.Review(AttrTestKit.Def("HH_Attr_WildlifeHide")) ?? "");
            t.Check(seen.Count == 3 && seen.All(s => s.Contains("wildlife hide")), "wild review lines: 3 distinct, naming the attraction (" + seen.Count + ")");
            var generic = WildTestKit.Review(AttrTestKit.Def("HH_Attr_Overlook"));
            t.Check(generic != null && !seen.Contains(generic), "other themes keep the engine's lines: " + generic);
            yield return 1;
        }
    }

    /// <summary>Which Wild attractions generated maps of a jungle, a swamp, a glow forest, grassland and forest offer (and hide).</summary>
    public sealed class AttrWildMapsSuite : HearthTestSuite
    {
        public override string Name => "attr.wild.maps";
        public override ModuleId Module => ModuleId.Attractions;
        public override int MaxTicks => 30000;

        public override IEnumerable<int> Run(TestContext t) => GuestTestKit.WithoutGuestBrain(Wrapped(t));

        IEnumerable<int> Wrapped(TestContext t)
        {
            var kept = AttrTestKit.Quiet();
            try { foreach (var x in Body(t)) yield return x; }
            finally { AttrTestKit.Restore(kept); }
        }

        static bool Off(string def, Map map) => AttractionCatalog.IsOffered(AttrTestKit.Def(def), map);

        IEnumerable<int> Body(TestContext t)
        {
            var home = t.Map;
#if RW16PLUS
            var wanted = new[] { "TropicalRainforest", "TemperateSwamp", "Glowforest", "Grasslands", "TemperateForest" };
            var used = new HashSet<int>();
            foreach (var biome in wanted)
            {
                var tile = AttrTestKit.FindTile(new[] { biome }, false, out string found);
                if (!tile.Valid || used.Contains(tile.tileId)) { t.Note("no " + biome + " tile in this world"); continue; }
                used.Add(tile.tileId);
                Map map = null;
                try { map = AttrTestKit.GenerateMap(tile); }
                catch (Exception e) { t.Check(false, biome + " map generation threw: " + e.Message); }
                if (map == null) { t.Note("no map generated on " + biome); continue; }
                try
                {
                    MapTraits.MarkDirty(map); var s = MapTraits.ScanOf(map);
                    t.Note($"{biome}: trees {s.Trees}; traits " + string.Join(", ", MapTraits.Holding(map).Select(x => x.defName.Replace("HH_Trait_", ""))));
                    switch (biome)
                    {
                        case "TropicalRainforest":
                            t.Check(Off("HH_Attr_CanopyWalk", map) && Off("HH_Attr_TreehouseSuite", map) && Off("HH_Attr_ResearchStation", map), "jungle: canopy walk, treehouse, research station offered");
                            t.Check(Off("HH_Attr_NatureTrail", map) == !MapTraits.Has(map, WildTestKit.Tr("HH_Trait_Wetland")), "jungle: nature trail offered unless wetland replaces it");
                            break;
                        case "TemperateSwamp":
                            t.Check(Off("HH_Attr_BogBoardwalk", map), "swamp: bog boardwalk offered");
                            t.Check(!Off("HH_Attr_NatureTrail", map), "swamp: the nature trail is replaced by the boardwalk");
                            break;
                        case "Glowforest":
                            t.Check(Off("HH_Attr_GlowWalk", map) && !Off("HH_Attr_NatureTrail", map), "glow forest: glow walk offered, nature trail replaced");
                            break;
                        case "Grasslands":
                            t.Check(Off("HH_Attr_KiteMeadow", map) && Off("HH_Attr_NatureTrail", map) && Off("HH_Attr_WildlifeHide", map), "grassland: kite meadow, nature trail, wildlife hide offered");
                            break;
                        case "TemperateForest":
                            t.Check(Off("HH_Attr_WildlifeHide", map) && Off("HH_Attr_TreehouseSuite", map), "forest: wildlife hide, treehouse offered");
                            t.Check(Off("HH_Attr_NatureTrail", map) == !MapTraits.Has(map, WildTestKit.Tr("HH_Trait_Wetland")), "forest: nature trail offered unless wetland replaces it");
                            t.Check(Off("HH_Attr_CanopyWalk", map) == (s.Trees >= 200), "forest: canopy walk exactly when 200+ trees (" + s.Trees + ")");
                            break;
                    }
                    t.Check(!Off("HH_Attr_BogBoardwalk", map) || MapTraits.Has(map, WildTestKit.Tr("HH_Trait_Wetland")), biome + ": the boardwalk only on wetland");
                }
                finally { AttrTestKit.RemoveMap(map, home); }
                yield return 5;
            }
#else
            t.Note("generated maps need RimWorld 1.6+");
#endif
            yield return 1;
        }
    }

    /// <summary>Placement, a colonist visit and a guest visit for each of the seven day attractions; the kite flecks; the research gain.</summary>
    public sealed class AttrWildVisitSuite : HearthTestSuite
    {
        public override string Name => "attr.wild.visit";
        public override ModuleId Module => ModuleId.Attractions;
        public override int MaxTicks => 60000;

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
            var data = AttractionsData.Instance;

            // placement: tower and bed need trees nearby
            var tower = DefDatabase<ThingDef>.GetNamedSilentFail("HH_Attr_BridgeTower");
            var plot0 = AttrTestKit.Plot(t, 5);
            if (plot0 != null)
            {
                plots.Add(plot0);
                var c = plot0.Center; var map = plot0.Map;
                int before = WildKit.TreesNear(map, c, 8);
                var pw = new PlaceWorker_TreesNear();
                var r0 = pw.AllowsPlacing(tower, c, Rot4.North, map);
                t.Check(before >= 5 || !r0.Accepted, $"tower without trees: refused ({r0.Reason}; {before} trees)");
                var oak = DefDatabase<ThingDef>.GetNamedSilentFail("Plant_TreeOak");
                int planted = 0;
                if (oak != null)
                    foreach (var cell in plot0.LandSide)
                    {
                        if (planted >= 6) break;
                        if (cell.DistanceTo(c) < 3f || !cell.InBounds(map) || cell.GetEdifice(map) != null || cell.GetPlant(map) != null) continue;
                        var tree = GenSpawn.Spawn(ThingMaker.MakeThing(oak), cell, map); extra.Add(tree); planted++;
                    }
                var r1 = pw.AllowsPlacing(tower, c, Rot4.North, map);
                t.Check(planted < 5 || r1.Accepted, $"tower with {WildKit.TreesNear(map, c, 8)} trees near: accepted {r1.Reason}");
                var bedDef = DefDatabase<ThingDef>.GetNamedSilentFail("HH_Attr_TreehouseBed");
                t.Check(planted < 3 || pw.AllowsPlacing(bedDef, c, Rot4.North, map).Accepted == (WildKit.TreesNear(map, c, 5) >= 3), "treehouse bed: accepted exactly with 3 trees within 5 cells");
            }

            plot0?.Clear(); plots.Remove(plot0);
            foreach (var t0 in extra) if (t0 != null && !t0.Destroyed) t0.Destroy();
            extra.Clear();

            // the day attractions
            foreach (var name in new[] { "HH_Attr_WildlifeHide", "HH_Attr_NatureTrail", "HH_Attr_CanopyWalk", "HH_Attr_BogBoardwalk", "HH_Attr_GlowWalk" })
                foreach (var x in WildTestKit.Cycle(t, AttrTestKit.Def(name), plots)) yield return x;

            // kite meadow: a kite fleck above every visitor
            int flecks0 = WildKit.KiteFlecks;
            foreach (var x in WildTestKit.Cycle(t, AttrTestKit.Def("HH_Attr_KiteMeadow"), plots)) yield return x;
            t.Check(WildKit.KiteFlecks > flecks0, "kite meadow: kite flecks spawned above the visitors: " + (WildKit.KiteFlecks - flecks0));

            // research station: a guest visit adds research, capped per day; 0 turns it off
            var rs = AttrTestKit.Def("HH_Attr_ResearchStation");
            var rm = Find.ResearchManager;
            var proj = rm.GetProject();
            ResearchProjectDef picked = null;
            if (proj == null || proj.IsFinished)
            {
                picked = DefDatabase<ResearchProjectDef>.AllDefsListForReading.FirstOrDefault(p => !p.IsFinished && p.CanStartNow);
                if (picked != null) { rm.SetCurrentProject(picked); proj = picked; }
            }
            float before0 = proj != null ? rm.GetProgress(proj) : 0f;
            data.ResearchDay = GenDate.DaysPassed; data.ResearchToday = 0f;
            float per = HSettings.Get(AttrSettings.ResearchPerVisit);
            foreach (var x in WildTestKit.Cycle(t, rs, plots)) yield return x;
            if (proj != null) t.Check(rm.GetProgress(proj) >= before0 + per - 0.01f, $"research station: a guest visit added research: {before0:0.0} -> {rm.GetProgress(proj):0.0} (setting {per})");
            else t.Note("no research project to test with");
            HSettings.Set(AttrSettings.ResearchPerVisit, 0f);
            float mid = proj != null ? rm.GetProgress(proj) : 0f;
            try { foreach (var x in WildTestKit.Cycle(t, rs, plots)) yield return x; }
            finally { HSettings.Set(AttrSettings.ResearchPerVisit, per); }
            if (proj != null) t.Check(Math.Abs(rm.GetProgress(proj) - mid) < 0.01f, "research per visit = 0: no research added");
            data.ResearchToday = 0f;
            float cap = per * 4f; data.TakeResearch(cap, cap);
            t.Check(data.TakeResearch(per, cap) <= 0f, "daily cap: nothing more once the day's share is taken");
            if (picked != null && !picked.IsFinished) { try { rm.SetCurrentProject(null); } catch (Exception) { } }
            yield return 1;
        }
    }

    /// <summary>The treehouse suite: price factor, class, comfort hediff and blocked rain memories in the real bed.</summary>
    public sealed class AttrWildBedSuite : HearthTestSuite
    {
        public override string Name => "attr.wild.bed";
        public override ModuleId Module => ModuleId.Attractions;
        public override int MaxTicks => 8000;

        public override IEnumerable<int> Run(TestContext t) => GuestTestKit.WithoutGuestBrain(Wrapped(t));

        IEnumerable<int> Wrapped(TestContext t)
        {
            var st = UnlockTestState.Begin();
            Thing bed = null; AttrPlot plot = null;
            try
            {
                var def = DefDatabase<ThingDef>.GetNamedSilentFail("HH_Attr_TreehouseBed");
                var ext = def?.GetModExtension<AttractionBedExtension>();
                if (def == null || ext == null) { t.Check(false, "treehouse bed def"); yield break; }
                AttrTestKit.UnlockAll();
                plot = AttrTestKit.Plot(t, 4);
                if (plot == null) yield break;
                bed = AttrTestKit.Spawn(plot, def, plot.Center, Rot4.North);
                var comp = bed.TryGetComp<CompAttractionBed>();
                t.Check(comp != null && CompAttractionBed.Spawned.Contains(comp), "treehouse bed spawned with the attraction comp");
                GuestBedPricing.ClearCache();
                var q = GuestBedPricing.Quote(bed as Building_Bed);
                t.Check(q != null, "the bed is priced under the open sky");
                if (q != null)
                {
                    t.Check(q.ClassKey == ext.classKey && Math.Abs(q.ExtraMult - 1.5f) < 1e-3f && q.Price.Micro > 0, $"quote: class {q.ClassKey}, attraction factor x{q.ExtraMult:0.00}, {q.Price.ToStringShort()} a night ({q.Breakdown})");
                    t.Check(q.Slots == 2, "a double bed: " + q.Slots + " sleeping slots");
                }

                var col = AttrTestKit.Colonist(t, plot);
                float comfy0 = col.GetStatValue(StatDefOf.ComfyTemperatureMin);
                AttrTestKit.Teleport(col, bed.Position + IntVec3.South); yield return 2;
                col.jobs.StartJob(JobMaker.MakeJob(JobDefOf.LayDown, bed), JobCondition.InterruptForced);
                for (int w = 0; w < 1500 && col.CurrentBed() != bed; w += 25) yield return 25;
                t.Check(col.CurrentBed() == bed && AttractionBeds.InAny(col), "colonist lies in the treehouse bed" + (col.CurrentBed() == bed ? "" : $" (job {col.CurJobDef?.defName}, at {col.Position}, bed {bed.Position}, reach {col.CanReach(bed, PathEndMode.OnCell, Danger.Deadly)}, pos {col.Spawned}, bed owner {(bed as Building_Bed)?.OwnersForReading.Count})"));
                comp.Refresh(); yield return 1;
                float comfy1 = col.GetStatValue(StatDefOf.ComfyTemperatureMin);
                t.Check(col.health.hediffSet.GetFirstHediffOfDef(Hediff_AttractionBed.Def) != null && comfy1 < comfy0 - 1f, $"comfort: comfortable down to {comfy1:0} C (was {comfy0:0})");
                foreach (var name in new[] { "SoakingWet", "SleptOutside" })
                {
                    var th = DefDatabase<ThoughtDef>.GetNamedSilentFail(name); if (th == null) continue;
                    col.needs.mood.thoughts.memories.RemoveMemoriesOfDef(th);
                    col.needs.mood.thoughts.memories.TryGainMemory(th);
                    t.Check(col.needs.mood.thoughts.memories.GetFirstMemoryOfDef(th) == null, "'" + name + "' blocked in the treehouse bed");
                }
                var g = AttrTestKit.Guest(t, plot);
                if (g != null)
                {
                    GuestBeds.Comp(bed as Building_Bed)?.SetGuestBed(true);
                    col.jobs.EndCurrentJob(JobCondition.InterruptForced); yield return 2;
                    AttrTestKit.Teleport(col, AttrTestKit.LandCellNear(plot)); yield return 2;
                    AttrTestKit.Teleport(g, bed.Position + IntVec3.South); yield return 2;
                    g.jobs.StartJob(JobMaker.MakeJob(JobDefOf.LayDown, bed), JobCondition.InterruptForced);
                    for (int w = 0; w < 1500 && g.CurrentBed() != bed; w += 25) { if (w % 300 == 0 && g.CurJobDef != JobDefOf.LayDown) g.jobs.StartJob(JobMaker.MakeJob(JobDefOf.LayDown, bed), JobCondition.InterruptForced); yield return 25; }
                    var gi = GuestApi.Info(g); float sat0 = gi?.Satisfaction ?? 0f; float n0 = UnlockLedger.Get("attractionVisits");
                    comp.Refresh(); comp.Refresh();
                    t.Check(g.CurrentBed() == bed && UnlockLedger.Get("attractionVisits") == n0 + 1f && (gi?.Satisfaction ?? 0f) > sat0, $"guest's treehouse stay counted once a day: in bed {g.CurrentBed() == bed}, counter {n0} -> {UnlockLedger.Get("attractionVisits")}, satisfaction {sat0:0.000} -> {gi?.Satisfaction:0.000}, guest {GuestApi.IsGuest(g)}, job {g.CurJobDef?.defName}, reach {g.CanReach(bed, PathEndMode.OnCell, Danger.Deadly)}");
                    g.jobs.EndCurrentJob(JobCondition.InterruptForced);
                }
                col.jobs.EndCurrentJob(JobCondition.InterruptForced);
            }
            finally
            {
                if (bed != null && !bed.Destroyed) bed.Destroy();
                plot?.Clear();
                st.End();
            }
        }
    }
}
#endif
