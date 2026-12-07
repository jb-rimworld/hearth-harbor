// SPDX-License-Identifier: MIT
// 1.4.0 Attractions, theme Snow: in-game suites attr.snow.* (the wave 3 content agent for Snow owns this file).
// AttrThemeKit (below) is shared with Tests_Heat.cs: one colonist visit (free, thought) and one guest visit (pays the price) of a built site.
#if HH_TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;
using Hearth.Guests;
using Hearth.Testing;

namespace Hearth.Attractions
{
    public static class AttrThemeKit
    {
        /// <summary>Paints and builds the site, then runs one colonist visit (free, gets the theme thought) and one guest visit (pays the exact price, counted).</summary>
        public static IEnumerable<int> PayAndFree(TestContext t, AttractionDef d, List<AttrPlot> plots, AttrVisitRun guestRun = null, Action<AttractionSiteRef> onSite = null, bool keep = false)
        {
            var site = BuildOnSoil(t, d, out var plot); if (plot != null) plots.Add(plot);
            if (site != null) { site.Comp.openHour = 0; site.Comp.closeHour = 24; }
            if (site == null && NoRoom) { Skipped++; t.Note(d.defName + ": SKIPPED: no free square and no room could be made on this test map"); yield break; }
            if (site != null) Tested++;
            bool open = site != null && AttractionCatalog.OpenNow(site, out string why);
            t.Check(open, d.defName + " built and open" + (site == null ? " (no site)" : open ? "" : ": " + AttractionCatalog.OpenNow(site, out why) + why));
            if (!open) yield break;
            onSite?.Invoke(site);
            var data = AttractionsData.Instance; string memo = "Attraction: " + d.label;

            var paid0 = AttrTestKit.Posted(memo); int cv0 = data.ColonistVisits(d.ActivityId);
            Pawn col = null; var run = new AttrVisitRun();
            for (int attempt = 0; attempt < 3 && !(run.Settled && run.Outcome.Full); attempt++)   // a colonist's need or mood can end a visit early: try another one
            {
                col = AttrTestKit.Colonist(t, plot, attempt); if (col == null) break;
                paid0 = AttrTestKit.Posted(memo); cv0 = data.ColonistVisits(d.ActivityId); run = new AttrVisitRun();
                if (col.needs?.joy != null) col.needs.joy.CurLevel = 0.1f;   // a colonist with full joy ends the visit at once (JoyTickFullJoyAction.EndJob)
                var cwhy = new Why();
                foreach (var x in VisitPeek(site, col, run, 7000, cwhy)) yield return x;
                if (!(run.Settled && run.Outcome.Full)) t.Note(d.defName + ": colonist visit attempt " + (attempt + 1) + " did not complete (" + (run.Outcome.Reason ?? "no abort reason") + "): " + (cwhy.Lost ?? "the visit job ended itself") + "; last seen: " + (cwhy.Peek ?? "never in the visit driver") + ", ticks " + run.Ticks);
            }
            t.Check(col != null && run.Started && run.Settled && run.Outcome.Full, d.defName + ": a colonist visits for free: started " + run.Started + ", settled " + run.Settled + ", full " + run.Outcome.Full + " " + run.Outcome.Reason);
            var th = AttrDefs.ThoughtOf(d);
            t.Check(col != null && th != null && col.needs.mood.thoughts.memories.GetFirstMemoryOfDef(th) != null, d.defName + ": the colonist gets " + th?.defName);
            int dv = data.ColonistVisits(d.ActivityId) - cv0;
            if (dv > 1) t.Note(d.defName + ": " + dv + " colonist visits counted: other colonists use the new site on their own through the joy giver while the test runs");
            t.Check(AttrTestKit.Posted(memo) == paid0 && dv >= 1, d.defName + ": nothing charged, colonist visit counted (" + dv + ")");

            var guest = AttrTestKit.Guest(t, plot);
            if (guest == null) { t.Note(d.defName + ": no guest could be spawned"); plot?.Clear(); yield break; }
            var gi = GuestApi.Info(guest); float sat0 = gi.Satisfaction; int gv0 = data.Visits(d.ActivityId);
            var price = AttractionCatalog.VisitPrice(site);
            guestRun = guestRun ?? new AttrVisitRun();
            var gwhy = new Why();
            foreach (var x in AttrTestKit.Visit(site, guest, guestRun, 9000, gwhy.Watch(guest))) yield return x;
            if (!(guestRun.Settled && guestRun.Outcome.Full)) t.Note(d.defName + ": guest visit did not complete (" + (guestRun.Outcome.Reason ?? "no abort reason") + "), settled " + guestRun.Settled + ": " + (gwhy.Lost ?? "no job change seen") + ", ticks " + guestRun.Ticks);
            t.Check(guestRun.Settled && guestRun.Outcome.Full && guestRun.Outcome.Guest, d.defName + ": a guest visit settles: " + guestRun.Outcome.Reason);
            t.Check(AttrTestKit.Posted(memo) == paid0 + price && data.Visits(d.ActivityId) == gv0 + 1, d.defName + ": the guest paid " + price.ToStringShort() + " through the ledger and was counted");
            t.Check(price == Money.FromSilver(d.price.silver) * (d.price.per == PricePer.Hour ? Mathf.Max(0.25f, d.visit.ticks.Average / 2500f) : 1f) * AttrSettings.F(AttrSettings.PriceFactor),
                d.defName + ": the price is the def's price (" + d.price.silver + " " + d.price.per + ") × setting");
            t.Check(gi.Satisfaction > sat0, d.defName + $": satisfaction {sat0:0.000} → {gi.Satisfaction:0.000}");
            if (!keep) { AttrTestKit.Teleport(col, AttrTestKit.LandCellNear(plot)); plot.Clear(); }
        }

        /// <summary>Like AttrTestKit.BuildSite, but the plot is levelled to plain soil first (the free square may lie on marsh, water or ice).</summary>
        /// <summary>AttrTestKit.Visit in 10-tick steps that also peeks at the visit driver, so that an early end can be explained.</summary>
        public static IEnumerable<int> VisitPeek(AttractionSiteRef site, Pawn p, AttrVisitRun r, int maxTicks, Why why)
        {
            int start = Find.TickManager.TicksGame;
            r.Job = AttractionActivity.MakeJob(site, p);
            if (r.Job == null) { why.Lost = "no visit job could be made for this pawn"; yield break; }
            p.jobs.StartJob(r.Job, JobCondition.InterruptForced);
            r.Started = p.CurJob == r.Job;
            // Starting the job ends whatever the pawn was doing. A colonist with low joy has often begun a visit of its own by now, and that
            // visit settles right here, at 0 ticks: it must not be taken for the outcome of the visit under test.
            int settledBefore = JobDriver_AttractionVisit.Settled;
            while (r.Ticks < maxTicks)
            {
                yield return 10; r.Ticks += 10;
                if (p.jobs.curDriver is JobDriver_AttractionVisit drv)
                {
                    var f = typeof(JobDriver_AttractionVisit);
                    object G(string n) => f.GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.GetValue(drv);
                    why.Peek = "elapsed " + G("elapsed") + " of " + G("wanted") + ", aborted " + G("aborted") + ", joy " + (p.needs?.joy?.CurLevel.ToString("0.00") ?? "-") + ", at " + p.Position + ", ticks " + r.Ticks;
                }
                if (JobDriver_AttractionVisit.Settled == settledBefore) continue;
                var o = JobDriver_AttractionVisit.Recent.LastOrDefault(x => x.Pawn == p && x.Tick >= start);
                if (o.Pawn == p && p.CurJob != r.Job) { r.Outcome = o; r.Settled = true; yield break; }
            }
        }

        public static bool NoRoom;
        public static int Tested, Skipped;

        /// <summary>
        /// Makes room when the free-square search came up short: a square of walkable, uncovered ground near the map centre without anything of the
        /// colony on it. Natural buildings (ruins) in the way are removed; the map is a throw-away test map. Null if even that finds nothing.
        /// </summary>
        public static AttrPlot MakeRoom(TestContext t, int r)
        {
            var map = t.Map; var center = TestCells.Anchor(map); int size = 2 * r + 3;
            foreach (var c in GenRadial.RadialCellsAround(center, 60f, true))
            {
                if (c.DistanceTo(center) < 4f) continue;
                var rect = CellRect.CenteredOn(c, size, size);
                if (!rect.ExpandedBy(1).InBounds(map)) continue;
                bool ok = true;
                foreach (var cell in rect.ExpandedBy(1))
                {
                    var terr = cell.GetTerrain(map);
                    if (cell.Fogged(map) || terr.passability == Traversability.Impassable || (TerrainClassifier.Of(terr) & TerrainKind.DeepWater) != 0) { ok = false; break; }
                    foreach (var th in cell.GetThingList(map))
                        if (th.Faction == Faction.OfPlayer || th is Pawn || th is Blueprint || th is Frame || (th.def.passability == Traversability.Impassable && th.def.building != null && th.def.building.isNaturalRock)) { ok = false; break; }
                    if (!ok) break;
                }
                if (!ok) continue;
                int removed = 0;
                foreach (var cell in rect.ExpandedBy(1))
                    foreach (var th in cell.GetThingList(map).ToList())
                        if (th is Building b && b.def.destroyable) { b.Destroy(); removed++; }
                if (!TestCells.Reachable(map, center, rect.CenterCell)) continue;
                var p = new AttrPlot { Map = map, Center = rect.CenterCell, PaintRadius = r, Rect = rect };
                foreach (var cell in rect)
                {
                    var roof = map.roofGrid.RoofAt(cell);
                    if (roof != null) { p.OldRoof[cell] = roof; map.roofGrid.SetRoof(cell, null); }
                }
                foreach (var cell in GenRadial.RadialCellsAround(p.Center, r, true))
                {
                    if (!cell.InBounds(map)) continue;
                    int dz = cell.z - p.Center.z;
                    if (dz >= 3) p.WaterSide.Add(cell); else if (dz <= 1) p.LandSide.Add(cell);
                }
                p.WaterSide.Sort((a, b) => a.z != b.z ? a.z.CompareTo(b.z) : Math.Abs(a.x - p.Center.x).CompareTo(Math.Abs(b.x - p.Center.x)));
                p.LandSide.Sort((a, b) => a.DistanceToSquared(p.Center).CompareTo(b.DistanceToSquared(p.Center)));
                t.Note("made room: a radius-" + r + " square at " + p.Center + (removed > 0 ? " (" + removed + " natural buildings removed)" : ""));
                return p;
            }
            return null;
        }

        public static AttractionSiteRef BuildOnSoil(TestContext t, AttractionDef d, out AttrPlot plot)
        {
            int want = Mathf.Clamp(d.site.radius, 4, 7);
            plot = null; NoRoom = false;
            for (int tries = 0; tries < 4; tries++)   // the free-square search shrinks the plot when the colony map is cramped; a plot below the wanted radius cannot hold the painted need cells and add-ons
            {
                plot = AttrTestKit.Plot(t, want);
                if (plot == null || plot.PaintRadius >= want) break;
                t.Note(d.defName + ": plot squeezed to radius " + plot.PaintRadius + " (wanted " + want + "), looking for another square");
                plot.Clear(); plot = null;
            }
            if (plot == null) plot = MakeRoom(t, want);
            if (plot == null) { NoRoom = true; return null; }
            AttrTestKit.PaintNeeds(plot, d);
            // level what the free square happens to lie on (marsh, water, ice, mud) to soil, except what the site itself needs;
            // done after painting, because the kit skips cells that were already painted
            var soil = DefDatabase<TerrainDef>.GetNamedSilentFail("Soil"); var keep = TerrainKind.None;
            foreach (var n in d.site.need) keep |= n.Mask;
            if (soil != null)
                foreach (var c in plot.Rect.Cells)
                {
                    if (!c.InBounds(plot.Map)) continue;
                    var k = TerrainClassifier.Of(c.GetTerrain(plot.Map));
                    if ((k & (TerrainKind.Water | TerrainKind.Lava | TerrainKind.HotSpring | TerrainKind.Ice | TerrainKind.Mud)) != 0 && (k & keep) == 0) plot.Paint(c, soil);
                }
            var core = AttrTestKit.Spawn(plot, d.Core, plot.Center, Rot4.North);
            foreach (var a in d.AddOns)
            {
                var c = AttrTestKit.SpotFor(plot, a, Rot4.North);
                if (c.IsValid) AttrTestKit.Spawn(plot, a, c, Rot4.North); else plot.Notes.Add("no spot for add-on " + a.defName);
            }
            MapTraits.MarkDirty(plot.Map); AttractionCatalog.ClearCache(); AttractionsPage.Invalidate();
            var comp = core.TryGetComp<CompAttraction>(); comp?.MarkSiteDirty();
            foreach (var n in plot.Notes) t.Note(n);
            return comp?.Site;
        }

        /// <summary>Records why a visit ended early: the first moment the pawn left the visit job, what it did instead, and its state then.</summary>
        public sealed class Why
        {
            public string Lost, Peek; public int At;
            public Action<AttrVisitRun> Watch(Pawn p) => r =>
            {
                if (Lost != null || r.Job == null || p.CurJob == r.Job) return;
                At = r.Ticks;
                var ms = p.mindState?.mentalStateHandler?.CurStateDef;
                Lost = "left the visit after " + r.Ticks + " ticks for " + (p.CurJob?.def.defName ?? "no job") + (p.Downed ? ", downed" : "") + (ms != null ? ", mental state " + ms.defName : "")
                    + (p.Drafted ? ", drafted" : "") + $", joy {p.needs?.joy?.CurLevel:0.00}, food {p.needs?.food?.CurLevelPercentage:0.00} rest {p.needs?.rest?.CurLevelPercentage:0.00}, outdoors {p.Map?.mapTemperature.OutdoorTemp:0} °C";
            };
        }

        public static IEnumerable<int> Guarded(TestContext t, Func<List<AttrPlot>, List<Thing>, IEnumerable<int>> body)
        {
            var st = UnlockTestState.Begin();
            var kept = AttrTestKit.Quiet();
            var plots = new List<AttrPlot>(); var extra = new List<Thing>();
            Tested = Skipped = 0;
            try { AttrTestKit.UnlockAll(); foreach (var x in body(plots, extra)) yield return x; t.Note("sites tested " + Tested + ", skipped " + Skipped); t.Check(Tested > 0, "something was tested: " + Tested + " sites tested, " + Skipped + " skipped (all skipped counts as a failure)"); }
            finally
            {
                foreach (var th in extra) if (th != null && !th.Destroyed) th.Destroy();
                foreach (var p in plots) p.Clear();
                AttrTestKit.Restore(kept);
                st.End();
            }
        }

        public static MapTraitDef Tr(string n) => DefDatabase<MapTraitDef>.GetNamedSilentFail(n);
    }

    /// <summary>The Snow defs as data: tiers, tech, prices, offer rules, the bed extension, the review lines and the trail puffs.</summary>
    public sealed class AttrSnowDefsSuite : HearthTestSuite
    {
        public override string Name => "attr.snow.defs";
        public override ModuleId Module => ModuleId.Attractions;
        public override int MaxTicks => 600;

        public override IEnumerable<int> Run(TestContext t)
        {
            var ball = AttrTestKit.Def("HH_Attr_SnowballField"); var plunge = AttrTestKit.Def("HH_Attr_PolarPlunge");
            var igloo = AttrTestKit.Def("HH_Attr_GuestIgloo"); var ski = AttrTestKit.Def("HH_Attr_SkiSlope");
            t.Check(ball != null && plunge != null && igloo != null && ski != null, "the four Snow attractions are loaded");
            if (ball == null || plunge == null || igloo == null || ski == null) yield break;
            t.Check(ball.theme == AttractionTheme.Snow && plunge.theme == AttractionTheme.Snow && igloo.theme == AttractionTheme.Snow && ski.theme == AttractionTheme.Snow, "all in the Snow theme");
            t.Check(ball.TierLetter == "B" && plunge.TierLetter == "C" && igloo.TierLetter == "C" && ski.TierLetter == "D", "tiers B / C / C / D (igloo is tier C since PLAN §6.4)");
            t.Check(ball.techLevel == TechLevel.Neolithic && plunge.techLevel == TechLevel.Medieval && igloo.techLevel == TechLevel.Neolithic && ski.techLevel == TechLevel.Industrial, "tech levels Neolithic / Medieval / Neolithic / Industrial");
            t.Check(ball.price.silver == 5 && plunge.price.silver == 10 && ski.price.silver == 20 && ski.price.per == PricePer.Hour, "prices 5, 10 and 20 per hour");
            t.Check(ball.visit.mode == VisitMode.Wander && plunge.visit.mode == VisitMode.Interact && igloo.visit.mode == VisitMode.Bed && ski.visit.mode == VisitMode.Wander, "visit modes Wander / Interact / Bed / Wander");
            t.Check(ball.openWhen.needsTrait.Contains(AttrThemeKit.Tr("HH_Trait_SnowNow")), "the snowball field is open only while snow lies (SnowNow)");
            t.Check(ball.visit.throwFleck != null && ball.visit.throwFleck.defName == "HH_Snowball", "snowballs are thrown (fleck HH_Snowball)");
            t.Check(ball.buildings.Count == 2 && plunge.buildings.Count == 2 && igloo.buildings.Count == 1 && ski.buildings.Count == 2, "a core and at most two add-ons each");

            // offer rules
            var cs = AttrThemeKit.Tr("HH_Trait_ColdSwim");
            t.Check(cs != null && cs.requires.Contains(AttrThemeKit.Tr("HH_Trait_WinterSnow")) && cs.requires.Contains(AttrThemeKit.Tr("HH_Trait_SwimWater")), "ColdSwim = WinterSnow and SwimWater");
            t.Check(plunge.offeredWhenAny.Contains(AttrThemeKit.Tr("HH_Trait_Ice")) && plunge.offeredWhenAny.Contains(cs), "polar plunge: Ice, or WinterSnow with swimming water");
            t.Check(plunge.site.need.All(n => n.Has(TerrainKind.Ice)), "polar plunge accepts ice (no open water needed)");
            t.Check(igloo.offeredWhenAny.Contains(AttrThemeKit.Tr("HH_Trait_Ice")) && igloo.offeredWhenAny.Contains(AttrThemeKit.Tr("HH_Trait_WinterSnow")), "guest igloo: Ice or WinterSnow");
            t.Check(ski.offeredWhen.Contains(AttrThemeKit.Tr("HH_Trait_WinterSnow")) && ski.offeredWhenAny.Contains(AttrThemeKit.Tr("HH_Trait_Mountain")) && ski.offeredWhenAny.Contains(AttrThemeKit.Tr("HH_Trait_Hills")), "ski slope: WinterSnow and (Mountain or Hills)");
            t.Check(ski.openWhen.needsTrait.Contains(AttrThemeKit.Tr("HH_Trait_SnowNow")), "the ski slope needs snow on the ground");

            // the bed
            var bed = igloo.Core; var ext = AttractionBeds.Of(bed);
            t.Check(bed.thingClass == typeof(Building_Bed) && typeof(Building_Bed).IsAssignableFrom(bed.thingClass) && bed.size == new IntVec2(2, 2), "the igloo is a 2x2 Building_Bed");
            t.Check(ext != null && ext.attraction == igloo.defName, "AttractionBedExtension names the attraction");
            t.Check(ext != null && Mathf.Approximately(ext.priceFactor, 1.4f), "premium night factor ×1.4");
            t.Check(ext != null && Mathf.Approximately(ext.coldComfortOffset, -40f), "cold comfort −40 °C");
            var outside = DefDatabase<ThoughtDef>.GetNamedSilentFail("SleptOutside"); var cold = DefDatabase<ThoughtDef>.GetNamedSilentFail("SleptInCold");
            t.Check(ext != null && ext.blockedMemories.Contains(outside) && ext.blockedMemories.Contains(cold), "no SleptOutside / SleptInCold in the igloo");
            t.Check(bed.comps.Any(c => c is CompProperties_AttractionBed), "the module added CompAttractionBed");

            // trail puffs and review lines
            var skiExt = ski.Core.GetModExtension<AttrTrailExtension>();
            t.Check(skiExt != null && skiExt.color.r > 0.8f, "the ski hut leaves snow puffs");
            foreach (var d in new[] { ball, plunge, ski, igloo })
                t.Check(Patch_Theme_Review_Line(d) != null, d.defName + ": has theme review lines");
            yield break;
        }

        static string Patch_Theme_Review_Line(AttractionDef d)
        {
            var m = typeof(JobDriver_AttractionVisit).Assembly.GetType("Hearth.Attractions.Patch_Theme_Review")?.GetMethod("Line", BindingFlags.Public | BindingFlags.Static);
            return m?.Invoke(null, new object[] { d }) as string;
        }
    }

    /// <summary>Generated maps: an ice sheet offers the Snow attractions, a desert none of them.</summary>
    public sealed class AttrSnowMapsSuite : HearthTestSuite
    {
        public override string Name => "attr.snow.maps";
        public override ModuleId Module => ModuleId.Attractions;
        public override int MaxTicks => 20000;

        public override IEnumerable<int> Run(TestContext t)
        {
#if RW16PLUS
            var home = t.Map; var names = new[] { "HH_Attr_SnowballField", "HH_Attr_PolarPlunge", "HH_Attr_GuestIgloo", "HH_Attr_SkiSlope" };
            foreach (var (tag, biomes) in new[] { ("cold", new[] { "IceSheet", "GlacialPlain", "SeaIce" }), ("hot", new[] { "ExtremeDesert", "Desert" }) })
            {
                var tile = AttrTestKit.FindTile(biomes, false, out string biome);
                if (!tile.Valid) { t.Note("no " + tag + " tile in this world"); continue; }
                Map map = null;
                try { map = AttrTestKit.GenerateMap(tile); } catch (Exception e) { t.Check(false, tag + " map generation threw: " + e.Message); }
                if (map == null) continue;
                try
                {
                    var traits = string.Join(", ", MapTraits.Holding(map).Select(x => x.defName.Replace("HH_Trait_", "")));
                    t.Note(tag + " map (" + biome + "): " + traits);
                    if (tag == "cold")
                    {
                        t.Check(AttractionCatalog.IsOffered(AttrTestKit.Def(names[0]), map), biome + ": snowball field offered");
                        t.Check(AttractionCatalog.IsOffered(AttrTestKit.Def(names[1]), map), biome + ": polar plunge offered (Ice)");
                        t.Check(AttractionCatalog.IsOffered(AttrTestKit.Def(names[2]), map), biome + ": guest igloo offered");
                        bool hills = MapTraits.Has(map, AttrThemeKit.Tr("HH_Trait_Mountain")) || MapTraits.Has(map, AttrThemeKit.Tr("HH_Trait_Hills"));
                        t.Check(AttractionCatalog.IsOffered(AttrTestKit.Def(names[3]), map) == hills, biome + ": ski slope offered exactly with mountains or hills (" + hills + ")");
                    }
                    else
                    {
                        bool ice = MapTraits.Has(map, AttrThemeKit.Tr("HH_Trait_Ice")), snow = MapTraits.Has(map, AttrThemeKit.Tr("HH_Trait_WinterSnow")), swim = MapTraits.Has(map, AttrThemeKit.Tr("HH_Trait_SwimWater"));
                        t.Check(AttractionCatalog.IsOffered(AttrTestKit.Def(names[0]), map) == (ice || snow), biome + ": snowball field follows the snow traits");
                        t.Check(AttractionCatalog.IsOffered(AttrTestKit.Def(names[1]), map) == (ice || (snow && swim)), biome + ": polar plunge follows Ice or snow with water");
                        t.Check(AttractionCatalog.IsOffered(AttrTestKit.Def(names[2]), map) == (ice || snow), biome + ": guest igloo follows the snow traits");
                    }
                }
                finally { AttrTestKit.RemoveMap(map, home); }
                yield return 5;
            }
#else
            t.Note("generated maps need RimWorld 1.6+");
#endif
            yield break;
        }
    }

    /// <summary>Visits: snowball fight (faces, throws, throws back), plunge, ski slope (hourly price, puffs), igloo bed.</summary>
    public sealed class AttrSnowVisitsSuite : HearthTestSuite
    {
        public override string Name => "attr.snow.visits";
        public override ModuleId Module => ModuleId.Attractions;
        public override int MaxTicks => 60000;

        public override IEnumerable<int> Run(TestContext t) => GuestTestKit.WithoutGuestBrain(AttrThemeKit.Guarded(t, (plots, extra) => Body(t, plots, extra)));

        IEnumerable<int> Body(TestContext t, List<AttrPlot> plots, List<Thing> extra)
        {
            var map = t.Map;

            // ---- snowball field: price, thought, flecks, they turn to each other ----
            var ball = AttrTestKit.Def("HH_Attr_SnowballField");
            int throws0 = AttrPatches.Throws, back0 = AttrSnowFight.ReturnThrows;
            foreach (var x in AttrThemeKit.PayAndFree(t, ball, plots)) yield return x;
            var ss = AttrThemeKit.BuildOnSoil(t, ball, out var splot); if (splot != null) plots.Add(splot);
            if (ss != null)
            {
                var a = AttrTestKit.Colonist(t, splot, 0); var b = AttrTestKit.Colonist(t, splot, 1);
                if (a?.needs?.joy != null) a.needs.joy.CurLevel = 0.1f; if (b?.needs?.joy != null) b.needs.joy.CurLevel = 0.1f;
                if (a != null && b != null && a != b)
                {
                    var ja = AttractionActivity.MakeJob(ss, b);
                    t.Check((ja?.targetQueueB?.Count ?? 0) >= 1, "the walk is a loop over the add-ons (waypoints " + (ja?.targetQueueB?.Count ?? 0) + ")");
                    if (ja != null) b.jobs.StartJob(ja, JobCondition.InterruptForced);
                    int st0 = Find.TickManager.TicksGame; bool faced = false;
                    var ra = new AttrVisitRun();
                    foreach (var x in AttrTestKit.Visit(ss, a, ra, 7000, r => { if (!faced && AttrPatches.Throws > throws0 + 1 && AttrSnowFight.ReturnThrows > back0) faced = true; })) yield return x;
                    for (int w = 0; w < 2500 && !JobDriver_AttractionVisit.Recent.Any(o => o.Pawn == b && o.Tick >= st0); w += 100) yield return 100;
                    t.Check(ra.Settled && ra.Outcome.Full, "two colonists had a snowball fight");
                    t.Check(AttrPatches.Throws > throws0, "snowballs flew: " + (AttrPatches.Throws - throws0));
                    t.Check(AttrSnowFight.ReturnThrows > back0, "the target threw back (they face each other): " + (AttrSnowFight.ReturnThrows - back0) + " return throws");
                }
                else t.Note("fewer than two free colonists for the snowball fight");
                // open only while snow lies
                HSettings.Set(AttrSettings.WeatherMatters, 1f);
                MapTraits.Refresh(map);
                var snowNow = AttrThemeKit.Tr("HH_Trait_SnowNow");
                bool snow = MapTraits.Has(map, snowNow);
                bool open = AttractionCatalog.OpenNow(ss, out string why);
                var o = ball.openWhen; float min0 = o.minOutdoorTemp; o.minOutdoorTemp = -999f; bool noRain0 = o.noRain; o.noRain = false;
                bool open2 = AttractionCatalog.OpenNow(ss, out string why2);
                o.minOutdoorTemp = min0; o.noRain = noRain0;
                HSettings.Set(AttrSettings.WeatherMatters, 0f);
                t.Check(snow == open2 || (!snow && !open2 && why2.Contains(snowNow.label)) || (snow && !open2), $"open only with snow: snow lies {snow}, open (weather aside) {open2} {why2}");
                if (!snow) t.Check(!open2 && why2 != null && why2.Contains(snowNow.label), "no snow on the ground: closed with its reason: " + why2);
            }

            // ---- polar plunge: interact, price, cold rule ----
            var plunge = AttrTestKit.Def("HH_Attr_PolarPlunge");
            foreach (var x in AttrThemeKit.PayAndFree(t, plunge, plots)) yield return x;
            var ps = AttrThemeKit.BuildOnSoil(t, plunge, out var pplot); if (pplot != null) plots.Add(pplot);
            if (ps != null)
            {
                float temp = map.mapTemperature.OutdoorTemp;
                HSettings.Set(AttrSettings.WeatherMatters, 1f);
                var o = plunge.openWhen; bool rain0 = o.noRain; o.noRain = false; float max0 = o.maxOutdoorTemp;
                o.maxOutdoorTemp = temp - 3f;
                t.Check(!AttractionCatalog.OpenNow(ps, out string w1) && w1 != null, "too warm for a plunge: closed (" + w1 + ")");
                o.maxOutdoorTemp = max0; o.noRain = rain0;
                HSettings.Set(AttrSettings.WeatherMatters, 0f);
                t.Check(plunge.site.need.Count > 0 && ps.Comp.NeedCells.Count > 0, "the site stands on ice, no open water needed (" + ps.Comp.NeedCells.Count + " cells)");
            }

            // ---- ski slope: hourly price, loop, snow puffs ----
            var ski = AttrTestKit.Def("HH_Attr_SkiSlope");
            int puffs0 = AttrTrails.Puffs; var guestRun = new AttrVisitRun();
            foreach (var x in AttrThemeKit.PayAndFree(t, ski, plots, guestRun)) yield return x;
            t.Check(AttrTrails.Puffs > puffs0, "the downhill leg raised snow puffs: " + (AttrTrails.Puffs - puffs0));

            // ---- igloo bed ----
            var igloo = AttrTestKit.Def("HH_Attr_GuestIgloo");
            AttrPlot plot = null; Building_Bed bed = null;
            for (int tries = 0; tries < 4; tries++)
            {
                plot = AttrTestKit.Plot(t, 4);
                if (plot == null) yield break;
                plots.Add(plot);
                bed = AttrTestKit.Spawn(plot, igloo.Core, plot.Center, Rot4.North) as Building_Bed;
                var probe = AttrTestKit.Colonist(t, plot, 0);
                bool reach = probe != null && bed != null && probe.CanReach(bed, PathEndMode.OnCell, Danger.Deadly);
                if (plot.PaintRadius >= 4 && reach) break;
                t.Note("igloo: plot unsuitable (radius " + plot.PaintRadius + ", reachable from a colonist " + reach + ", bed terrain " + (bed?.Position.GetTerrain(plot.Map).defName ?? "-") + "), looking for another square");
                bed?.Destroy(); plot.Clear(); plots.Remove(plot); plot = null; bed = null;
                if (tries == 3) yield break;
            }
            t.Check(bed != null, "igloo bed spawned");
            if (bed == null) yield break;
            var comp = bed.TryGetComp<CompAttractionBed>();
            t.Check(comp != null && CompAttractionBed.Spawned.Contains(comp), "bed has its CompAttractionBed");
            var ext = AttractionBeds.Of(igloo.Core);
            var q = GuestBedPricing.Quote(bed);
            t.Check(q != null && q.ClassKey == ext.classKey && Mathf.Abs(q.ExtraMult - 1.4f) < 0.01f, "priced as its own room class with ×1.4: " + q?.ClassKey + " ×" + q?.ExtraMult.ToString("0.00") + " " + q?.Price.ToStringShort());
            var outside = DefDatabase<ThoughtDef>.GetNamedSilentFail("SleptOutside"); var cold = DefDatabase<ThoughtDef>.GetNamedSilentFail("SleptInCold");
            Pawn col = null; float comfy0 = 0f;
            for (int attempt = 0; attempt < 3 && (col == null || col.CurrentBed() != bed); attempt++)   // some colonists' ideology refuses a shared bed: try the next
            {
                if (col != null) col.jobs.EndCurrentJob(JobCondition.InterruptForced);
                col = AttrTestKit.Colonist(t, plot, attempt); if (col == null) break;
                comfy0 = col.GetStatValue(StatDefOf.ComfyTemperatureMin);
                if (col.needs?.rest != null) col.needs.rest.CurLevel = 0.2f;   // a rested pawn gets up again at once
                col.jobs.StartJob(JobMaker.MakeJob(JobDefOf.LayDown, bed), JobCondition.InterruptForced);
                for (int w = 0; w < 1500 && col.CurrentBed() != bed; w += 25) yield return 25;
                if (col.CurrentBed() != bed) { bed.CompAssignableToPawn?.TryUnassignPawn(col); t.Note("igloo: colonist attempt " + (attempt + 1) + " did not get into the bed: job " + (col.CurJob?.def.defName ?? "none") + ", downed " + col.Downed + ", can use bed " + RestUtility.CanUseBedNow(bed, col, false) + ", reachable " + col.CanReach(bed, PathEndMode.OnCell, Danger.Deadly) + ", owners " + bed.OwnersForReading.Count + ", reserved by " + (bed.Map.reservationManager.FirstRespectedReserver(bed, col)?.LabelShort ?? "nobody")); }
            }
            t.Check(col.CurrentBed() == bed, "colonist lies in the igloo");
            comp.Refresh(); yield return 1;
            float comfy1 = col.GetStatValue(StatDefOf.ComfyTemperatureMin);
            t.Check(comfy1 <= comfy0 - 35f, $"cold comfort: comfortable from {comfy0:0} °C down to {comfy1:0} °C");
            foreach (var th in new[] { outside, cold })
            {
                if (th == null) continue;
                col.needs.mood.thoughts.memories.RemoveMemoriesOfDef(th);
                col.needs.mood.thoughts.memories.TryGainMemory(th);
                t.Check(col.needs.mood.thoughts.memories.GetFirstMemoryOfDef(th) == null, th.defName + " is not gained in the igloo");
            }
            col.jobs.EndCurrentJob(JobCondition.InterruptForced);
            AttrTestKit.Teleport(col, AttrTestKit.LandCellNear(plot));
            if (col != null) { col.jobs.EndCurrentJob(JobCondition.InterruptForced); bed.CompAssignableToPawn?.TryUnassignPawn(col); AttrTestKit.Teleport(col, AttrTestKit.LandCellNear(plot)); }   // the colonist's claim must not keep the guests out
            bool stayed = false; float satA = 0f, satB = 0f;
            for (int attempt = 0; attempt < 3 && !stayed; attempt++)   // a guest's ideology can refuse a shared bed: try another guest
            {
                var g = AttrTestKit.Guest(t, plot); if (g == null) break;
                if (g.needs?.rest != null) g.needs.rest.CurLevel = 0.2f;
                var gi = GuestApi.Info(g); satA = gi?.Satisfaction ?? 0f; float n0 = UnlockLedger.Get("attractionVisits");
                g.jobs.StartJob(JobMaker.MakeJob(JobDefOf.LayDown, bed), JobCondition.InterruptForced);
                for (int w = 0; w < 1500 && g.CurrentBed() != bed; w += 25) yield return 25;
                comp.Refresh(); comp.Refresh();
                satB = gi?.Satisfaction ?? 0f;
                stayed = g.CurrentBed() == bed && satB > satA && UnlockLedger.Get("attractionVisits") == n0 + 1f;
                if (!stayed) t.Note("igloo: guest attempt " + (attempt + 1) + " did not count as a stay: in bed " + (g.CurrentBed() == bed) + ", job " + (g.CurJob?.def.defName ?? "none") + ", satisfaction " + satA.ToString("0.000") + "→" + satB.ToString("0.000") + ", visits counter " + n0 + "→" + UnlockLedger.Get("attractionVisits") + ", can use bed " + RestUtility.CanUseBedNow(bed, g, false) + ", reachable " + g.CanReach(bed, PathEndMode.OnCell, Danger.Deadly) + ", owners " + bed.OwnersForReading.Count + ", reserved by " + (bed.Map.reservationManager.FirstRespectedReserver(bed, g)?.LabelShort ?? "nobody"));
                g.jobs.EndCurrentJob(JobCondition.InterruptForced);
            }
            t.Check(stayed, "a guest's unusual stay counts: satisfaction " + satA.ToString("0.000") + " → " + satB.ToString("0.000"));
            col.jobs.EndCurrentJob(JobCondition.InterruptForced);
            var gb = GuestBeds.Comp(bed);
            t.Check(gb != null, "the Inn guest-bed comp is on the igloo");
            if (gb != null)
            {
                gb.SetGuestBed(true, false);
                t.Check(GuestBeds.IsGuestBed(bed), "the Inn guest-bed toggle works: it is a guest bed now");
                gb.SetGuestBed(false, false);
                t.Check(!GuestBeds.IsGuestBed(bed), "and can be switched off again");
            }
            yield return 1;
        }
    }
}
#endif
