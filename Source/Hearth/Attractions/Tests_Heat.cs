// SPDX-License-Identifier: MIT
// 1.4.0 Attractions, theme Heat: in-game suites attr.heat.* (the wave 3 content agent for Heat owns this file).
// Uses AttrThemeKit from Tests_Snow.cs.
#if HH_TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Hearth.Guests;
using Hearth.Testing;

namespace Hearth.Attractions
{
    /// <summary>The Heat defs as data: tiers, tech, prices, offer rules, bath pool, trails.</summary>
    public sealed class AttrHeatDefsSuite : HearthTestSuite
    {
        public override string Name => "attr.heat.defs";
        public override ModuleId Module => ModuleId.Attractions;
        public override int MaxTicks => 600;

        public override IEnumerable<int> Run(TestContext t)
        {
            var dune = AttrTestKit.Def("HH_Attr_DuneBoarding"); var oasis = AttrTestKit.Def("HH_Attr_OasisShade"); var mud = AttrTestKit.Def("HH_Attr_MudBath");
            var spring = AttrTestKit.Def("HH_Attr_HotSpringBath"); var lava = AttrTestKit.Def("HH_Attr_LavaDeck");
            t.Check(dune != null && oasis != null && mud != null && spring != null && lava != null, "the five Heat attractions are loaded");
            if (dune == null || oasis == null || mud == null || spring == null || lava == null) yield break;
            foreach (var d in new[] { dune, oasis, mud, spring, lava }) t.Check(d.theme == AttractionTheme.Heat, d.defName + " is in the Heat theme");
            t.Check(dune.TierLetter == "B" && oasis.TierLetter == "C" && mud.TierLetter == "C" && spring.TierLetter == "C" && lava.TierLetter == "D", "tiers B / C / C / C / D");
            t.Check(lava.techLevel == TechLevel.Industrial && lava.price.silver == 25, "lava deck: Industrial, 25 silver");
            t.Check(spring.visit.mode == VisitMode.Swim && mud.visit.mode == VisitMode.Interact && oasis.visit.mode == VisitMode.Sit && lava.visit.mode == VisitMode.Watch && dune.visit.mode == VisitMode.Wander, "visit modes Swim / Interact / Sit / Watch / Wander");
            t.Check(dune.visit.hungerNudge > 0f, "dune boarding nudges hunger");
            t.Check(mud.visit.hygieneNudge > 0f, "the mud bath nudges hygiene");
            t.Check(spring.openWhen.minOutdoorTemp < 0f, "the hot spring bath has no 18 °C rule (opens in the cold)");
            t.Check(dune.offeredWhen.Contains(AttrThemeKit.Tr("HH_Trait_Desert")), "dune boarding: Desert");
            t.Check(oasis.offeredWhenAny.Contains(AttrThemeKit.Tr("HH_Trait_Desert")) && oasis.offeredWhenAny.Contains(AttrThemeKit.Tr("HH_Trait_Hot")), "oasis shade: Desert, Arid Shrubland or hot climate");
            t.Check(mud.offeredWhenAny.Contains(AttrThemeKit.Tr("HH_Trait_Wetland")) && mud.offeredWhenAny.Contains(AttrThemeKit.Tr("HH_Trait_Volcanic")) && mud.offeredWhenAny.Contains(AttrThemeKit.Tr("HH_Trait_HotSpring")), "mud bath: Wetland, Volcanic or hot spring");
            t.Check(spring.offeredWhen.Contains(AttrThemeKit.Tr("HH_Trait_HotSpring")), "hot spring bath: HotSpring (terrain, or a steam geyser)");
            t.Check(lava.offeredWhenAny.Contains(AttrThemeKit.Tr("HH_Trait_Lava")) && lava.offeredWhenAny.Contains(AttrThemeKit.Tr("HH_Trait_Volcanic")), "lava deck: Lava or Volcanic");
            t.Check(spring.site.orNear != null && spring.site.orNear.defName == "SteamGeyser", "the bath house may stand within " + spring.site.nearRadius + " cells of a steam geyser");
            t.Check(spring.Core.comps.Any(c => c is CompProperties_BathPool), "the bath house carries its pool comp");
            t.Check(dune.Core.GetModExtension<AttrTrailExtension>() != null, "the board rack leaves a sand trail");
            t.Check(oasis.Core.size == new IntVec2(3, 3) && spring.Core.size == new IntVec2(3, 3) && lava.Core.size == new IntVec2(3, 2), "sizes: pavilion 3x3, bath house 3x3, lava bunker 3x2");
            var tr = DefDatabase<TerrainDef>.GetNamedSilentFail("HH_HotSpringPool");
            t.Check(tr != null && (TerrainClassifier.Of(tr) & TerrainKind.HotSpring) != 0, "the pool terrain classifies as HotSpring");
            yield break;
        }
    }

    /// <summary>Generated maps: offers per biome, and the "Hot climate" probe.</summary>
    public sealed class AttrHeatMapsSuite : HearthTestSuite
    {
        public override string Name => "attr.heat.maps";
        public override ModuleId Module => ModuleId.Attractions;
        public override int MaxTicks => 30000;

        public override IEnumerable<int> Run(TestContext t)
        {
#if RW16PLUS
            var home = t.Map;
            var hot = AttrThemeKit.Tr("HH_Trait_Hot");
            foreach (var (tag, biomes, coast) in new[] { ("desert", new[] { "Desert", "ExtremeDesert" }, false), ("temperate coast", new[] { "TemperateForest", "TemperateSwamp" }, true) })
            {
                var tile = AttrTestKit.FindTile(biomes, coast, out string biome);
                if (!tile.Valid) { t.Note("no " + tag + " tile in this world"); continue; }
                var temps = new List<string>(); int over = 0;
                for (int i = 0; i < 12; i++) { float v = GenTemperature.AverageTemperatureAtTileForTwelfth(tile, (Twelfth)i); temps.Add(v.ToString("0")); if (v > 25f) over++; }
                t.Note("HOTPROBE " + tag + " (" + biome + ", tile " + tile + "): monthly " + string.Join(" ", temps) + " -> months above 25: " + over);
                Map map = null;
                try { map = AttrTestKit.GenerateMap(tile); } catch (Exception e) { t.Check(false, tag + " map generation threw: " + e.Message); }
                if (map == null) continue;
                try
                {
                    MapTraits.Refresh(map);
                    bool holds = MapTraits.Has(map, hot);
                    t.Note("HOTPROBE " + tag + ": trait Hot holds " + holds + "; traits: " + string.Join(", ", MapTraits.Holding(map).Select(x => x.defName.Replace("HH_Trait_", ""))));
                    t.Check(holds == (over >= 4), tag + ": the Hot climate trait follows the real months above 25 °C (" + over + " months, trait " + holds + ")");
                    if (tag == "desert")
                    {
                        t.Check(AttractionCatalog.IsOffered(AttrTestKit.Def("HH_Attr_DuneBoarding"), map), biome + ": dune boarding offered");
                        t.Check(AttractionCatalog.IsOffered(AttrTestKit.Def("HH_Attr_OasisShade"), map), biome + ": oasis shade offered");
                    }
                    else
                        t.Check(!AttractionCatalog.IsOffered(AttrTestKit.Def("HH_Attr_DuneBoarding"), map), biome + ": no dune boarding on a temperate map");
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

    /// <summary>Visits for the five Heat attractions plus the bath house pool.</summary>
    public sealed class AttrHeatVisitsSuite : HearthTestSuite
    {
        public override string Name => "attr.heat.visits";
        public override ModuleId Module => ModuleId.Attractions;
        public override int MaxTicks => 80000;

        public override IEnumerable<int> Run(TestContext t) => GuestTestKit.WithoutGuestBrain(AttrThemeKit.Guarded(t, (plots, extra) => Body(t, plots, extra)));

        IEnumerable<int> Body(TestContext t, List<AttrPlot> plots, List<Thing> extra)
        {
            foreach (var n in new[] { "HH_Attr_DuneBoarding", "HH_Attr_OasisShade", "HH_Attr_MudBath", "HH_Attr_HotSpringBath", "HH_Attr_LavaDeck" })
            {
                var d = AttrTestKit.Def(n);
                if (d == null) { t.Check(false, n + " missing"); continue; }
                int puffs0 = AttrTrails.Puffs;
                foreach (var x in AttrThemeKit.PayAndFree(t, d, plots)) yield return x;
                if (n == "HH_Attr_DuneBoarding") t.Check(AttrTrails.Puffs > puffs0, "the board run raised dust: " + (AttrTrails.Puffs - puffs0));
            }

            // ---- bath house on bare soil next to a steam geyser: the pool is laid, and removed again ----
            var spring = AttrTestKit.Def("HH_Attr_HotSpringBath");
            var geyserDef = DefDatabase<ThingDef>.GetNamedSilentFail("SteamGeyser");
            var plot = AttrTestKit.Plot(t, 6); if (plot != null) plots.Add(plot);
            if (plot != null && geyserDef != null)
            {
                var map = plot.Map;
                var soil = DefDatabase<TerrainDef>.GetNamedSilentFail("Soil");
                foreach (var c in plot.Rect.Cells) if (c.InBounds(map) && soil != null && (TerrainClassifier.Of(c.GetTerrain(map)) & (TerrainKind.Water | TerrainKind.Lava | TerrainKind.HotSpring | TerrainKind.Ice | TerrainKind.Mud)) != 0) plot.Paint(c, soil);
                var gc = plot.Center + new IntVec3(4, 0, 0);
                var geyser = ThingMaker.MakeThing(geyserDef); GenSpawn.Spawn(geyser, gc, map);
                var core = AttrTestKit.Spawn(plot, spring.Core, plot.Center, Rot4.North);
                var pool = core?.TryGetComp<CompBathPool>();
                t.Check(pool != null, "bath house has its pool comp");
                if (pool != null)
                {
                    MapTraits.MarkDirty(map); AttractionCatalog.ClearCache();
                    t.Check(pool.PoolCells > 0, "the pool was laid next to the geyser: " + pool.PoolCells + " cells");
                    var comp = core.TryGetComp<CompAttraction>(); comp.MarkSiteDirty();
                    var site = comp.Site;
                    t.Check(comp.SiteOk, "the site passes with the geyser and the laid pool: " + comp.SiteProblem + ", swim cells " + comp.SwimCells.Count);
                    var cell = plot.Map.AllCells.FirstOrDefault(c => (TerrainClassifier.Of(c.GetTerrain(map)) & TerrainKind.HotSpring) != 0 && c.DistanceTo(core.Position) < 8f);
                    t.Check(cell.IsValid, "pool cells read as hot spring terrain");
                    core.Destroy();
                    t.Check(pool.PoolCells == 0 || !plot.Map.AllCells.Any(c => c.GetTerrain(map).defName == "HH_HotSpringPool" && c.DistanceTo(plot.Center) < 8f), "removing the bath house takes the pool away again");
                }
                if (geyser.Spawned) geyser.DeSpawn();
            }
            else t.Note("no plot or no steam geyser def for the pool test");
            yield return 1;
        }
    }
}
#endif
