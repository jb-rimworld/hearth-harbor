// SPDX-License-Identifier: MIT
// 1.4.0 Attractions core: in-game suites attr.* (classifier, scan, page, placeworker, visit, pay, tiers, bed, saveload, coverage) and
// AttrTestKit, the helpers the theme suites in Tests_<Theme>.cs use (paint a site, build an attraction, run one visit, quiet settings).
#if HH_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;
using Hearth.City.Tests;
using Hearth.Guests;
using Hearth.Testing;

namespace Hearth.Attractions
{
    /// <summary>A painted and built test site: remembers the old terrain and roofs and the things it spawned, <see cref="Clear"/> puts it all back.</summary>
    public sealed class AttrPlot
    {
        public Map Map; public IntVec3 Center; public int PaintRadius; public CellRect Rect;
        public readonly Dictionary<IntVec3, TerrainDef> OldTerrain = new Dictionary<IntVec3, TerrainDef>();
        public readonly Dictionary<IntVec3, RoofDef> OldRoof = new Dictionary<IntVec3, RoofDef>();
        public readonly List<Thing> Things = new List<Thing>();
        /// <summary>Cells north of the core (water side) and south of it (land side, where the buildings go).</summary>
        public readonly List<IntVec3> WaterSide = new List<IntVec3>(), LandSide = new List<IntVec3>();
        public readonly HashSet<IntVec3> Taken = new HashSet<IntVec3>();
        public readonly List<string> Notes = new List<string>();

        public void Paint(IntVec3 c, TerrainDef t)
        {
            if (t == null || !c.InBounds(Map)) return;
            if (!OldTerrain.ContainsKey(c)) OldTerrain[c] = Map.terrainGrid.TerrainAt(c);
            foreach (var th in c.GetThingList(Map).ToList()) if (th is Plant || th.def.category == ThingCategory.Filth) th.Destroy();
            Map.terrainGrid.SetTerrain(c, t);
        }

        public void Clear()
        {
            foreach (var th in Things) if (th != null && !th.Destroyed) th.Destroy();
            Things.Clear();
            foreach (var kv in OldTerrain) Map.terrainGrid.SetTerrain(kv.Key, kv.Value);
            foreach (var kv in OldRoof) Map.roofGrid.SetRoof(kv.Key, kv.Value);
            OldTerrain.Clear(); OldRoof.Clear();
            MapTraits.MarkDirty(Map); AttractionCatalog.ClearCache(); AttractionsPage.Invalidate();
        }
    }

    /// <summary>One visit run by <see cref="AttrTestKit.Visit"/>.</summary>
    public sealed class AttrVisitRun
    {
        public Job Job; public bool Started, Settled; public int Ticks;
        public JobDriver_AttractionVisit.Outcome Outcome;
        public readonly List<IntVec3> Positions = new List<IntVec3>();
    }

    /// <summary>Helpers for attraction suites (core and the theme files Tests_&lt;Theme&gt;.cs).</summary>
    public static class AttrTestKit
    {
        public static AttractionDef Def(string defName) => DefDatabase<AttractionDef>.GetNamedSilentFail(defName);

        // ---- settings ---------------------------------------------------------------------------------------------------------------

        public static Dictionary<string, float> Keep(params string[] keys) => keys.ToDictionary(k => k, k => HSettings.Get(k));
        public static void Restore(Dictionary<string, float> kept) { if (kept != null) foreach (var kv in kept) HSettings.Set(kv.Key, kv.Value); }

        /// <summary>Weather/season off (the test game's weather and season are random), hints off; returns the old values for <see cref="Restore"/>.</summary>
        public static Dictionary<string, float> Quiet()
        {
            var kept = Keep(AttrSettings.WeatherMatters, AttrSettings.Hints, AttrSettings.ShowAll, AttrSettings.ColonistsUse, AttrSettings.CooldownHours, AttrSettings.PriceFactor);
            HSettings.Set(AttrSettings.WeatherMatters, 0f); HSettings.Set(AttrSettings.Hints, 0f); HSettings.Set(AttrSettings.ColonistsUse, 1f);
            return kept;
        }

        /// <summary>Finishes the three tier projects (Research mode); restored by the caller's <see cref="UnlockTestState.End"/>.</summary>
        public static void UnlockAll()
        {
            foreach (var n in AttractionsModule.TierProjects)
            {
                var p = n == null ? null : DefDatabase<ResearchProjectDef>.GetNamedSilentFail(n);
                if (p != null && !p.IsFinished) Find.ResearchManager.FinishProject(p, false, null, false);
            }
            ColonyTech.MarkDirty(); Unlocks.Poll(force: true);
        }

        // ---- terrain ----------------------------------------------------------------------------------------------------------------

        static readonly (TerrainKind kind, string name)[] Preferred =
        {
            (TerrainKind.Ocean, "WaterOceanShallow"), (TerrainKind.River, "WaterMovingShallow"), (TerrainKind.HotSpring, "HotSpring"),
            (TerrainKind.SwimSafe, "WaterShallow"), (TerrainKind.StillFresh, "WaterShallow"), (TerrainKind.Water, "WaterShallow"),
            (TerrainKind.Marsh, "Marsh"), (TerrainKind.Sand, "Sand"), (TerrainKind.Ice, "Ice"), (TerrainKind.Soil, "Soil"),
            (TerrainKind.Gravel, "Gravel"), (TerrainKind.Mud, "Mud"), (TerrainKind.Rock, "Granite_Rough"),
        };
        /// <summary>Kinds the kit does not paint on a test map (fire, poison, impassable water): a theme suite sets those up itself.</summary>
        public const TerrainKind Unsafe = TerrainKind.Lava | TerrainKind.Toxic | TerrainKind.DeepWater;

        /// <summary>A terrain to paint for any of the kinds (vanilla first, then any classified terrain that can be walked on).</summary>
        public static TerrainDef TerrainFor(TerrainKind any)
        {
            if ((any & ~Unsafe) == TerrainKind.None) return null;
            foreach (var (kind, name) in Preferred)
            {
                if ((any & kind) == 0) continue;
                var t = DefDatabase<TerrainDef>.GetNamedSilentFail(name);
                if (t != null && (TerrainClassifier.Of(t) & any) != 0 && (TerrainClassifier.Of(t) & Unsafe) == 0) return t;
            }
            return DefDatabase<TerrainDef>.AllDefsListForReading
                .Where(t => (TerrainClassifier.Of(t) & any) != 0 && (TerrainClassifier.Of(t) & Unsafe) == 0 && t.passability != Traversability.Impassable)
                .OrderByDescending(t => t.natural).ThenBy(t => t.defName).FirstOrDefault();
        }

        public static bool IsWaterTerrain(TerrainDef t) => (TerrainClassifier.Of(t) & (TerrainKind.Water | TerrainKind.HotSpring)) != 0;

        // ---- plots and sites --------------------------------------------------------------------------------------------------------

        /// <summary>A free, reachable, unroofed square around a centre near the colony; water side north, land side south. Null if the map has no room.</summary>
        /// <summary>Centres of plots that turned out unusable (wet, squeezed): <see cref="BuildSite"/> rolls again, and the search skips patches around them.</summary>
        static readonly List<IntVec3> avoid = new List<IntVec3>();

        /// <summary>Like <see cref="TestCells.TryFindFreeRect"/> (nearest free patch to the colony, 6..70 cells out), but never within 12 cells of an avoided centre.</summary>
        static bool FindRect(Map map, int w, int h, out CellRect rect)
        {
            // the test map has a lot of marsh and water: dry ground first, any ground when there is none
            if (FindRect(map, w, h, true, out rect) || FindRect(map, w, h, false, out rect)) return true;
            // a forest has no clear patch of this size: take one that only trees and bushes stand on, and clear them
            if (!FindRect(map, w, h, true, out rect, clearPlants: true)) return false;
            foreach (var cell in rect.ExpandedBy(1)) foreach (var th in cell.GetThingList(map).ToList()) if (th is Plant) th.Destroy();
            return true;
        }

        static bool OnlyPlantsBlock(IntVec3 c, Map map)
        {
            if (c.GetTerrain(map).passability == Traversability.Impassable) return false;
            foreach (var th in c.GetThingList(map)) if (!(th is Plant) && th.def.passability != Traversability.Standable && th.def.category != ThingCategory.Filth) return false;
            return true;
        }

        static bool FindRect(Map map, int w, int h, bool dryOnly, out CellRect rect, bool clearPlants = false)
        {
            rect = default; var center = TestCells.Anchor(map);
            foreach (var c in GenRadial.RadialCellsAround(center, 70f, true))
            {
                if (c.DistanceTo(center) < 6f) continue;
                if (avoid.Any(a => a.DistanceTo(c) < 12f)) continue;
                var r = CellRect.CenteredOn(c, w, h);
                if (!r.ExpandedBy(1).InBounds(map)) continue;
                bool ok = true;
                foreach (var cell in r.ExpandedBy(1))
                    if (!(cell.Standable(map) || (clearPlants && OnlyPlantsBlock(cell, map))) || cell.GetFirstBuilding(map) != null || cell.Fogged(map) || (dryOnly && TerrainClassifier.Is(cell.GetTerrain(map), TerrainKind.Water | TerrainKind.Marsh | TerrainKind.Lava))) { ok = false; break; }
                if (ok && !clearPlants && !TestCells.Reachable(map, center, r.CenterCell)) ok = false;   // with plants in the way, reachability is only known once they are gone
                if (ok) { rect = r; return true; }
            }
            return false;
        }

        public static AttrPlot Plot(TestContext t, int paintRadius = 6)
        {
            var map = t.Map;
            for (int r = paintRadius; r >= 3; r--)
            {
                if (!FindRect(map, 2 * r + 3, 2 * r + 3, out var rect)) continue;
                var p = new AttrPlot { Map = map, Center = rect.CenterCell, PaintRadius = r, Rect = rect }; p.Notes.Add($"plot radius {r} (asked {paintRadius}) at {rect.CenterCell}");
                foreach (var c in rect.Cells)
                {
                    var roof = map.roofGrid.RoofAt(c);
                    if (roof != null) { p.OldRoof[c] = roof; map.roofGrid.SetRoof(c, null); }
                }
                foreach (var c in GenRadial.RadialCellsAround(p.Center, r, true))
                {
                    if (!c.InBounds(map)) continue;
                    int dz = c.z - p.Center.z;
                    if (dz >= 3) p.WaterSide.Add(c); else if (dz <= 1) p.LandSide.Add(c);
                }
                // water rows nearest to the land first, land cells nearest to the core first
                p.WaterSide.Sort((a, b) => a.z != b.z ? a.z.CompareTo(b.z) : Math.Abs(a.x - p.Center.x).CompareTo(Math.Abs(b.x - p.Center.x)));
                p.LandSide.Sort((a, b) => a.DistanceToSquared(p.Center).CompareTo(b.DistanceToSquared(p.Center)));
                return p;
            }
            t.Note("no free square for an attraction plot on this map");
            return null;
        }

        /// <summary>
        /// A lake shore: <paramref name="waterRows"/> rows of shallow fresh water north of <paramref name="sandRows"/> rows of sand, both
        /// <paramref name="width"/> wide (18×6 water + 18×5 sand: Beach, SwimWater and Lake hold). Water side = the water, land side = the sand
        /// and the rows south of it; the centre is in the sand next to the water.
        /// </summary>
        public static AttrPlot BeachPlot(TestContext t, out int water, out int sand, int width = 18, int waterRows = 6, int sandRows = 5)
        {
            water = sand = 0;
            var map = t.Map; int h = waterRows + sandRows + 4;
            var wt = DefDatabase<TerrainDef>.GetNamedSilentFail("WaterShallow"); var st = DefDatabase<TerrainDef>.GetNamedSilentFail("Sand");
            if (wt == null || st == null || !TestCells.TryFindFreeRect(map, width, h, out var rect, 6, 70f)) { t.Note("no room for a beach plot"); return null; }
            int top = rect.maxZ, sandTop = top - waterRows;
            var p = new AttrPlot { Map = map, Rect = rect, PaintRadius = Math.Max(width, h) / 2, Center = new IntVec3(rect.CenterCell.x, 0, sandTop - 1) };
            foreach (var c in rect.Cells)
            {
                var roof = map.roofGrid.RoofAt(c);
                if (roof != null) { p.OldRoof[c] = roof; map.roofGrid.SetRoof(c, null); }
                if (c.z > sandTop) { p.Paint(c, wt); p.WaterSide.Add(c); water++; }
                else if (c.z > sandTop - sandRows) { p.Paint(c, st); p.LandSide.Add(c); sand++; }
                else p.LandSide.Add(c);
            }
            p.WaterSide.Sort((a, b) => a.z != b.z ? a.z.CompareTo(b.z) : Math.Abs(a.x - p.Center.x).CompareTo(Math.Abs(b.x - p.Center.x)));
            p.LandSide.Sort((a, b) => a.DistanceToSquared(p.Center).CompareTo(b.DistanceToSquared(p.Center)));
            MapTraits.MarkDirty(map); AttractionCatalog.ClearCache(); AttractionsPage.Invalidate();
            return p;
        }

        /// <summary>Paints <paramref name="count"/> cells of a kind on the plot (water kinds on the water side, others on the land side).</summary>
        public static int PaintKind(AttrPlot p, TerrainKind kinds, int count)
        {
            var terr = TerrainFor(kinds);
            if (terr == null) { p.Notes.Add("no safe terrain to paint for " + kinds); return 0; }
            var pool = IsWaterTerrain(terr) ? p.WaterSide : p.LandSide;
            int n = 0;
            foreach (var c in pool)
            {
                if (n >= count) break;
                if (p.Taken.Contains(c) || (p.OldTerrain.ContainsKey(c) && (TerrainClassifier.Of(p.Map.terrainGrid.TerrainAt(c)) & kinds) == 0 && c != p.Center && pool == p.LandSide && IsPaintedOther(p, c))) continue;
                p.Paint(c, terr); n++;
            }
            if (n < count) p.Notes.Add($"only {n}/{count} cells of {terr.defName} fit on the plot");
            return n;
        }

        static bool IsPaintedOther(AttrPlot p, IntVec3 c) => p.OldTerrain.ContainsKey(c);

        /// <summary>Paints what the site needs (min + margin cells each; unsafe kinds are skipped with a note).</summary>
        public static void PaintNeeds(AttrPlot p, AttractionDef d, int margin = 3)
        {
            foreach (var need in d.site.need)
            {
                var mask = need.Mask;
                if ((mask & ~Unsafe) == TerrainKind.None) { p.Notes.Add(d.defName + ": needs " + mask + " (not painted by the kit)"); continue; }
                PaintKind(p, mask & ~Unsafe, need.min + margin);
            }
        }

        public static Thing Spawn(AttrPlot p, ThingDef def, IntVec3 c, Rot4 rot)
        {
            var stuff = def.MadeFromStuff ? GenStuff.DefaultStuffFor(def) : null;
            var th = ThingMaker.MakeThing(def, stuff);
            th.SetFactionDirect(Faction.OfPlayer);
            var spawned = GenSpawn.Spawn(th, c, p.Map, rot);
            p.Things.Add(spawned);
            foreach (var oc in spawned.OccupiedRect().ExpandedBy(1)) p.Taken.Add(oc);
            return spawned;
        }

        static bool NeedsWater(ThingDef def)
        {
            var a = def.terrainAffordanceNeeded;
            return a != null && (a == TerrainAffordanceDefOf.Bridgeable || a.defName.IndexOf("Water", StringComparison.OrdinalIgnoreCase) >= 0 || a.defName == "ShallowWater" || a.defName == "MovingFluid");
        }

        /// <summary>A free spot for a building of this def on its side of the plot (at least 2 cells from the core).</summary>
        public static IntVec3 SpotFor(AttrPlot p, ThingDef def, Rot4 rot)
        {
            var pool = NeedsWater(def) ? p.WaterSide : p.LandSide;
            foreach (var c in pool)
            {
                if (c.DistanceTo(p.Center) < 2.5f) continue;
                var rect = GenAdj.OccupiedRect(c, rot, def.size);
                bool ok = true;
                foreach (var oc in rect) if (!oc.InBounds(p.Map) || p.Taken.Contains(oc) || !pool.Contains(oc) || oc.GetEdifice(p.Map) != null) { ok = false; break; }
                if (ok) return c;
            }
            return IntVec3.Invalid;
        }

        /// <summary>Paints the needs, spawns the core at the plot centre and every add-on once. The site is ready to visit (weather aside).</summary>
        public static AttractionSiteRef BuildSite(TestContext t, AttractionDef d, out AttrPlot plot, bool paint = true, bool addOns = true)
        {
            // The test map has a lot of marsh and water: a plot can land squeezed or wet (no free ground, no seat, no swim water). Roll it again, with the reason noted.
            AttractionSiteRef site = null; plot = null;
            try
            {
                for (int i = 0; i < 20; i++)
                {
                    site = BuildSiteOnce(t, d, out plot, paint, addOns);
                    if (plot == null) { if (i == 0) return null; break; }   // no free square (further out)
                    string why = Squeezed(site, d);
                    if (why == null) return site;
                    t.Note($"{d.defName}: plot {i + 1} at {plot.Center} unusable ({why}); rolled again elsewhere");
                    avoid.Add(plot.Center);
                    plot.Clear(); plot = null; site = null;
                }
                t.Note(d.defName + ": no usable plot found; building the first one anyway");
                avoid.Clear();
                return BuildSiteOnce(t, d, out plot, paint, addOns);
            }
            finally { avoid.Clear(); }
        }

        /// <summary>Why a freshly built site cannot be visited for lack of ground, or null.</summary>
        static string Squeezed(AttractionSiteRef site, AttractionDef d)
        {
            if (site == null) return "no site";
            if (d.IsBed || d.site.need.Any(n => (n.Mask & ~Unsafe) == TerrainKind.None)) return null;   // needs the kit cannot paint: re-rolling would not help
            return site.Comp.SiteOk ? null : site.Comp.SiteProblem ?? "site not usable";
        }

        internal static AttractionSiteRef BuildSiteOnce(TestContext t, AttractionDef d, out AttrPlot plot, bool paint, bool addOns)
        {
            plot = Plot(t, Mathf.Clamp(d.site.radius, 4, 7));
            if (plot == null) return null;
            if (paint) PaintNeeds(plot, d);
            var core = Spawn(plot, d.Core, plot.Center, Rot4.North);
            if (addOns)
                foreach (var a in d.AddOns)
                {
                    var c = SpotFor(plot, a, Rot4.North);
                    if (c.IsValid) Spawn(plot, a, c, Rot4.North); else plot.Notes.Add("no spot for add-on " + a.defName);
                }
            MapTraits.MarkDirty(plot.Map); AttractionCatalog.ClearCache(); AttractionsPage.Invalidate();
            var comp = core.TryGetComp<CompAttraction>();
            comp?.MarkSiteDirty();
            foreach (var n in plot.Notes) t.Note(n);
            return comp == null ? null : comp.Site;
        }

        // ---- pawns ------------------------------------------------------------------------------------------------------------------

        public static void Teleport(Pawn p, IntVec3 c)
        {
            if (p == null || !c.IsValid) return;
            p.jobs?.StopAll();
            p.pather?.StopDead();
            p.Position = c;
            p.Notify_Teleported(true, true);
        }

        public static IntVec3 LandCellNear(AttrPlot plot) => plot.LandSide.FirstOrDefault(c => c.DistanceTo(plot.Center) >= 3f && c.Standable(plot.Map) && c.GetEdifice(plot.Map) == null);

        /// <summary>A capable colonist, fed, rested, bored, standing on the land side of the plot.</summary>
        public static Pawn Colonist(TestContext t, AttrPlot plot, int skip = 0)
        {
            var p = CityTestKit.FreeColonist(t.Map, skip, null, x => !x.Drafted && !x.InMentalState);
            if (p == null) return null;
            if (p.needs?.food != null) p.needs.food.CurLevel = p.needs.food.MaxLevel;
            if (p.needs?.rest != null) p.needs.rest.CurLevel = 1f;
            if (p.needs?.joy != null) p.needs.joy.CurLevel = 0.05f;
            if (plot != null) Teleport(p, LandCellNear(plot));
            return p;
        }

        /// <summary>A vanilla visitor (a guest for every module) with 400 silver, standing near the plot.</summary>
        public static Pawn Guest(TestContext t, AttrPlot plot)
        {
            var at = plot != null ? LandCellNear(plot) : t.Center;
            var g = CityTestKit.Visitors(t.Map, 1, at).FirstOrDefault();
            if (g == null) return null;
            if (g.needs?.food != null) g.needs.food.CurLevel = g.needs.food.MaxLevel;
            if (g.needs?.rest != null) g.needs.rest.CurLevel = 1f;
            // the visitor may stand far away or behind trees (an old guest of an earlier suite): stand them next to the plot, as colonists are
            if (plot != null && g.Spawned && g.Position.DistanceTo(plot.Center) > 15f) Teleport(g, LandCellNear(plot));
            return g;
        }

        /// <summary>Starts one visit and waits until it is settled (or <paramref name="maxTicks"/>). <paramref name="each"/> runs every 50 ticks.</summary>
        public static IEnumerable<int> Visit(AttractionSiteRef s, Pawn p, AttrVisitRun r, int maxTicks = 6000, Action<AttrVisitRun> each = null)
        {
            int start = Find.TickManager.TicksGame;
            r.Job = AttractionActivity.MakeJob(s, p);
            if (r.Job == null)
            {
                Verse.Log.Message($"[HHTEST] attr visit: no job for {p.LabelShort} at {p.Position} (spawned {p.Spawned}, reach core {p.Spawned && p.CanReach(s.Core, PathEndMode.Touch, Danger.Some)}, core {s.Core.Position}, land {s.Comp.LandCells.Count}, dist {p.Position.DistanceTo(s.Core.Position):0}, mode {s.Def.visit.mode}, faction {p.Faction?.def.defName}, seats {s.Comp.Seats.Count}{(s.Comp.Seats.Count > 0 ? $" [first {s.Comp.Seats[0].Position} spawned {s.Comp.Seats[0].Spawned} allowed {s.Comp.Seats[0].Position.InAllowedArea(p)} reserve {p.CanReserveSittableOrSpot(s.Comp.Seats[0].Position)} reach {p.CanReach(s.Comp.Seats[0], PathEndMode.OnCell, Danger.Some)}]" : "")}, area {p.playerSettings?.EffectiveAreaRestrictionInPawnCurrentMap?.Label ?? "none"})");
                yield break;
            }
            p.jobs.StartJob(r.Job, JobCondition.InterruptForced);
            r.Started = p.CurJob == r.Job;
            while (r.Ticks < maxTicks)
            {
                yield return 50; r.Ticks += 50;
                if (p.Spawned) r.Positions.Add(p.Position);
                each?.Invoke(r);
                var o = JobDriver_AttractionVisit.Recent.LastOrDefault(x => x.Pawn == p && x.Tick >= start);
                if (o.Pawn == p) { r.Outcome = o; r.Settled = true; yield break; }
            }
        }

        public static Money Posted(string memoPart) { CityTestKit.Posted(memoPart, out var m); return m; }

        // ---- generated maps (classifier, screenshots) -------------------------------------------------------------------------------

#if RW16PLUS
        /// <summary>A surface tile of the first biome in <paramref name="biomes"/> the world has (free, buildable, not impassable), or invalid.</summary>
        public static PlanetTile FindTile(string[] biomes, bool coast, out string biome)
        {
            biome = null;
            var grid = Find.WorldGrid; var surface = grid.Surface;
            foreach (var want in biomes)
            {
                PlanetTile best = PlanetTile.Invalid; int bestHills = 99;
                for (int i = 0; i < grid.TilesCount; i++)
                {
                    var pt = surface.PlanetTileForID(i);
                    var tile = grid[pt];
                    var b = tile?.PrimaryBiome;
                    if (b == null || b.defName != want || !b.canBuildBase || !b.implemented || tile.hilliness == Hilliness.Impassable) continue;
                    if (Find.WorldObjects.AnyWorldObjectAt(pt)) continue;
                    if (coast && !Find.World.CoastDirectionAt(pt).IsValid) continue;
                    if ((int)tile.hilliness < bestHills) { best = pt; bestHills = (int)tile.hilliness; if (bestHills <= 1) break; }
                }
                if (best.Valid) { biome = want; return best; }
            }
            return PlanetTile.Invalid;
        }

        /// <summary>Generates a small map on a tile (encounter-style map parent, no faction). Remove it with <see cref="RemoveMap"/>.</summary>
        public static Map GenerateMap(PlanetTile tile, int size = 150)
        {
            var parent = (MapParent)WorldObjectMaker.MakeWorldObject(WorldObjectDefOf.Debug_Arena);
            parent.Tile = tile;
            parent.AllComps.RemoveAll(c => c is DebugArena);   // the arena comp logs an error every tick without fighters
            Find.WorldObjects.Add(parent);
            return GetOrGenerateMapUtility.GetOrGenerateMap(tile, new IntVec3(size, 1, size), null);
        }
#endif

        public static void RemoveMap(Map map, Map home)
        {
            if (map == null) return;
            var parent = map.Parent;
            if (Find.CurrentMap == map && home != null) Current.Game.CurrentMap = home;
            MapTraits.MarkDirty(map);
            Current.Game.DeinitAndRemoveMap(map, false);
            if (parent != null && !parent.Destroyed) parent.Destroy();
        }

        // ---- page -------------------------------------------------------------------------------------------------------------------

        public static void OpenPage()
        {
            var tabDef = DefDatabase<MainButtonDef>.GetNamedSilentFail("HH_MainTab");
            if (tabDef == null) return;
            Hearth.Shell.MainTabWindow_HH.SelectedPage = "attractions";
            if (Find.WindowStack.WindowOfType<Hearth.Shell.MainTabWindow_HH>() == null) Find.MainTabsRoot.SetCurrentTab(tabDef, false);
            AttractionsPage.Invalidate();
        }

        public static void ClosePage()
        {
            if (Find.WindowStack.WindowOfType<Hearth.Shell.MainTabWindow_HH>() != null) Find.MainTabsRoot.EscapeCurrentTab(false);
        }

        public static void Shot(string name) => Hearth.Shell.Tests.UiTestUtil.Shot(name);
        public static bool ShotsOn => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HH_UI_SHOTS"));
    }

    // =====================================================================================================================================

    /// <summary>The terrain classifier on vanilla terrain, then the scanner and the traits on the home map and on generated maps of a coast, a
    /// cold and a hot biome (where the world has them); with HH_UI_SHOTS the Attractions page of each generated map is saved.</summary>
    public sealed class AttrClassifierSuite : HearthTestSuite
    {
        public override string Name => "attr.classifier";
        public override ModuleId Module => ModuleId.Attractions;
        public override int MaxTicks => 20000;

        static void Expect(TestContext t, string terrain, TerrainKind must, TerrainKind mustNot)
        {
            var d = DefDatabase<TerrainDef>.GetNamedSilentFail(terrain);
            if (d == null) { t.Note("terrain " + terrain + " not in this game"); return; }
            var k = TerrainClassifier.Of(d);
            t.Check((k & must) == must && (k & mustNot) == 0, terrain + " is " + k + " (must " + must + ", not " + mustNot + ")");
        }

        public override IEnumerable<int> Run(TestContext t)
        {
            // ---- vanilla terrain table ----
            t.Check(TerrainClassifier.Built == DefDatabase<TerrainDef>.DefCount, "every terrain classified: " + TerrainClassifier.Built + "/" + DefDatabase<TerrainDef>.DefCount);
            Expect(t, "WaterShallow", TerrainKind.Water | TerrainKind.SwimSafe | TerrainKind.StillFresh, TerrainKind.DeepWater | TerrainKind.Lava);
            Expect(t, "WaterDeep", TerrainKind.Water | TerrainKind.DeepWater, TerrainKind.SwimSafe);
            Expect(t, "WaterOceanShallow", TerrainKind.Water | TerrainKind.Ocean | TerrainKind.SwimSafe, TerrainKind.StillFresh);
            Expect(t, "WaterOceanDeep", TerrainKind.Ocean | TerrainKind.DeepWater, TerrainKind.SwimSafe);
            Expect(t, "WaterMovingShallow", TerrainKind.Water | TerrainKind.River | TerrainKind.SwimSafe, TerrainKind.Ocean);
            Expect(t, "WaterMovingChestDeep", TerrainKind.River, TerrainKind.Lava);
            Expect(t, "Marsh", TerrainKind.Marsh, TerrainKind.SwimSafe);
            Expect(t, "Sand", TerrainKind.Sand, TerrainKind.Water);
            Expect(t, "Ice", TerrainKind.Ice, TerrainKind.Water);
            Expect(t, "Soil", TerrainKind.Soil, TerrainKind.Water);
            Expect(t, "Gravel", TerrainKind.Gravel, TerrainKind.Water);
            Expect(t, "Mud", TerrainKind.Mud, TerrainKind.SwimSafe);
            Expect(t, "HotSpring", TerrainKind.HotSpring, TerrainKind.SwimSafe | TerrainKind.Lava);
            Expect(t, "LavaShallow", TerrainKind.Lava, TerrainKind.Water | TerrainKind.SwimSafe);
            Expect(t, "LavaDeep", TerrainKind.Lava, TerrainKind.Water | TerrainKind.SwimSafe);
            Expect(t, "CooledLava", TerrainKind.Volcanic, TerrainKind.Lava);
            int bad = 0; var badNames = new List<string>();
            foreach (var d in DefDatabase<TerrainDef>.AllDefsListForReading)
            {
                var k = TerrainClassifier.Of(d);
                bool wrong = ((k & TerrainKind.Lava) != 0 && k != TerrainKind.Lava)
                    || ((k & TerrainKind.SwimSafe) != 0 && (k & (TerrainKind.Toxic | TerrainKind.DeepWater | TerrainKind.Marsh | TerrainKind.Lava)) != 0)
                    || ((k & TerrainKind.SwimSafe) != 0 && d.passability == Traversability.Impassable);
                if (wrong) { bad++; if (badNames.Count < 6) badNames.Add(d.defName + "=" + k); }
            }
            t.Check(bad == 0, "no terrain is lava plus something, or swim-safe and dangerous: " + bad + " " + string.Join(", ", badNames));
            var lavaNames = DefDatabase<TerrainDef>.AllDefsListForReading.Where(d => d.defName.IndexOf("lava", StringComparison.OrdinalIgnoreCase) >= 0 && d.defName.IndexOf("cooled", StringComparison.OrdinalIgnoreCase) < 0).ToList();
            t.Check(lavaNames.All(d => TerrainClassifier.Of(d) == TerrainKind.Lava), "every lava terrain is lava only (before water): " + string.Join(", ", lavaNames.Select(d => d.defName + "=" + TerrainClassifier.Of(d))));

            // ---- maps ----
            var home = t.Map;
            CheckMap(t, home, "home");
            int done = 1;
#if RW16PLUS
            var wanted = new (string tag, string[] biomes, bool coast)[]
            {
                ("coast", new[] { "TemperateForest", "Grasslands", "TropicalRainforest", "AridShrubland", "BorealForest", "Tundra", "Desert", "TemperateSwamp" }, true),
                ("cold", new[] { "IceSheet", "GlacialPlain", "SeaIce", "Tundra", "ColdBog", "BorealForest" }, false),
                ("hot", new[] { "ExtremeDesert", "Desert", "AridShrubland", "TropicalSwamp" }, false),
            };
            var used = new HashSet<int>();
            foreach (var (tag, biomes, coast) in wanted)
            {
                var tile = AttrTestKit.FindTile(biomes, coast, out string biome);
                if (!tile.Valid || used.Contains(tile.tileId)) { t.Note("no " + tag + " tile in this world (" + string.Join("/", biomes) + ")"); continue; }
                used.Add(tile.tileId);
                Map map = null;
                try { map = AttrTestKit.GenerateMap(tile); }
                catch (Exception e) { t.Check(false, tag + " map generation threw: " + e.Message); }
                if (map == null) { t.Note(tag + ": no map generated on " + biome); continue; }
                t.Note($"generated {tag} map on tile {tile.tileId} ({biome}, {Find.WorldGrid[tile].hilliness})");
                CheckMap(t, map, tag + "/" + biome);
                var traits = MapTraits.Holding(map).Select(x => x.defName).ToList();
                if (tag == "coast") t.Check(MapTraits.Has(map, Tr("HH_Trait_Coast")), "coast tile → Coast trait: " + string.Join(", ", traits));
                if (tag == "cold")
                {
                    bool cold = MapTraits.ScanOf(map).ColdMonths >= 3 || new[] { "IceSheet", "SeaIce", "Tundra", "GlacialPlain" }.Contains(biome);
                    if (cold) t.Check(MapTraits.Has(map, Tr("HH_Trait_WinterSnow")), "cold biome → WinterSnow: " + string.Join(", ", traits));
                    if (biome == "IceSheet" || biome == "SeaIce" || biome == "GlacialPlain") t.Check(MapTraits.Has(map, Tr("HH_Trait_Ice")) && MapTraits.Has(map, Tr("HH_Trait_ClearSky")), biome + " → Ice and ClearSky");
                    var snowball = AttrTestKit.Def("HH_Attr_SnowballField");
                    if (snowball != null && cold) t.Check(AttractionCatalog.IsOffered(snowball, map), "snowball field offered on the cold map");
                }
                if (tag == "hot")
                {
                    if (biome == "Desert" || biome == "ExtremeDesert") t.Check(MapTraits.Has(map, Tr("HH_Trait_Desert")), biome + " → Desert: " + string.Join(", ", traits));
                    if (biome == "AridShrubland") t.Check(MapTraits.Has(map, Tr("HH_Trait_Shrubland")), "AridShrubland → Shrubland");
                    var snowball = AttrTestKit.Def("HH_Attr_SnowballField");
                    if (snowball != null && MapTraits.ScanOf(map).ColdMonths == 0) t.Check(!AttractionCatalog.IsOffered(snowball, map), "no snowball field on a map without winter");
                }
                // the page of this map: model and (with HH_UI_SHOTS) a screenshot
                Current.Game.CurrentMap = map;
                CameraJumper.TryJump(map.Center, map);
                var model = AttractionsPageModel.For(map);
                t.Check(model.Top.Count <= AttractionsPageModel.TopCount && model.Top.All(r => AttractionCatalog.IsOffered(r.Def, map)), $"{tag}: page lists {model.Top.Count} fits (≤ {AttractionsPageModel.TopCount}), all offered here; traits {model.Traits.Count}");
                AttrTestKit.OpenPage();
                int draws = AttractionsPage.Draws;
                yield return 30;
                AttrTestKit.Shot("attr_page_" + tag + "_" + biome);
                yield return 20;
                Hearth.Shell.Tests.UiTestUtil.DrawCheck(t, AttractionsPage.Draws > draws, tag + ": the Attractions page draws on the generated map");
                AttrTestKit.ClosePage();
                Current.Game.CurrentMap = home;
                yield return 2;
                AttrTestKit.RemoveMap(map, home);
                done++;
                yield return 5;
            }
#endif
            t.Check(Find.CurrentMap == home && Find.Maps.Count >= 1, "back on the home map; maps checked: " + done);
        }

        static MapTraitDef Tr(string n) => DefDatabase<MapTraitDef>.GetNamedSilentFail(n);

        /// <summary>The scan counts equal a direct count of the map's terrain; the trait evidence is filled for every holding trait.</summary>
        static void CheckMap(TestContext t, Map map, string tag)
        {
            MapTraits.MarkDirty(map);
            var s = MapTraits.ScanOf(map);
            t.Check(s != null && s.Complete && s.Cells == map.cellIndices.NumGridCells, tag + ": scan complete over " + s?.Cells + " cells");
            var counts = new int[32];
            foreach (var c in map.AllCells)
            {
                var terr = map.terrainGrid.TerrainAt(c);
                if (terr != null && !terr.natural) { var u = map.terrainGrid.UnderTerrainAt(c); if (u != null) terr = u; }
                int v = (int)TerrainClassifier.Of(terr);
                for (int b = 0; v != 0 && b < 32; b++, v >>= 1) if ((v & 1) != 0) counts[b]++;
            }
            var diff = TerrainKinds.Bits.Where(k => s.Count(k) != counts[TerrainKinds.BitIndex(k)]).Select(k => k + " " + s.Count(k) + "≠" + counts[TerrainKinds.BitIndex(k)]).ToList();
            t.Check(diff.Count == 0, tag + ": scan counts match a direct count" + (diff.Count > 0 ? ": " + string.Join(", ", diff) : ""));
            t.Check(s.Count(TerrainKind.Lava) == 0 || s.Count(TerrainKind.SwimSafe) + s.Count(TerrainKind.Lava) <= s.Cells, tag + ": lava and swim-safe never overlap");
            var holding = MapTraits.Holding(map).ToList();
            t.Check(holding.All(x => !MapTraits.Result(map, x).Evidence.NullOrEmpty()), tag + ": every trait has evidence");
            t.Check(!MapTraits.Has(map, Tr("HH_Trait_Space")), tag + ": not space");
            var kinds = string.Join(", ", TerrainKinds.Bits.Where(k => s.Count(k) > 0).Select(k => k + " " + s.Count(k)));
            t.Note(tag + ": " + map.Biome?.defName + "; traits " + string.Join(", ", holding.Select(x => x.defName.Replace("HH_Trait_", "") + " (" + MapTraits.Result(map, x).Evidence + ")")) + "; terrain " + kinds);
            var beach = AttrTestKit.Def("HH_Attr_BeachStand");
            if (beach != null) t.Check(AttractionCatalog.IsOffered(beach, map) == MapTraits.Has(map, Tr("HH_Trait_Beach")), tag + ": beach stand offered exactly when the map has a beach");
            var overlook = AttrTestKit.Def("HH_Attr_Overlook");
            if (overlook != null) t.Check(AttractionCatalog.IsOffered(overlook, map), tag + ": the overlook fits any map");
        }
    }

    /// <summary>Scanner cache: one synchronous first scan, cached answers, chunked daily rescan without a stall, dynamic traits (snow) refresh.</summary>
    public sealed class AttrScanSuite : HearthTestSuite
    {
        public override string Name => "attr.scan";
        public override ModuleId Module => ModuleId.Attractions;
        public override int MaxTicks => 8000;

        public override IEnumerable<int> Run(TestContext t)
        {
            var map = t.Map;
            MapTraits.MarkDirty(map);
            int n0 = MapTraits.ScansDone;
            var s1 = MapTraits.ScanOf(map);
            var s2 = MapTraits.ScanOf(map);
            t.Check(s1 != null && ReferenceEquals(s1, s2) && MapTraits.ScansDone == n0 + 1, "first scan once, then cached (" + (MapTraits.ScansDone - n0) + " scan)");
            var coast = DefDatabase<MapTraitDef>.GetNamed("HH_Trait_Coast");
            var r1 = MapTraits.Result(map, coast); var r2 = MapTraits.Result(map, coast);
            t.Check(r1.Holds == r2.Holds && r1.Strength == r2.Strength && r1.Evidence == r2.Evidence, "trait answer cached");

            // chunked rescan: the old scan answers until the new one is complete
            s1.DoneTick = Find.TickManager.TicksGame - MapTraits.RescanTicks - 1;
            int calls = 0; bool stalled = false;
            while (calls < 1000)
            {
                MapTraits.Tick(); calls++;
                var now = MapTraits.ScanOf(map);
                if (!ReferenceEquals(now, s1)) break;
                if (!now.Complete) stalled = true;
            }
            var s3 = MapTraits.ScanOf(map);
            int expected = (map.Size.z + MapTraits.RowsPerStep - 1) / MapTraits.RowsPerStep;
            t.Check(!ReferenceEquals(s3, s1) && s3.Complete && !stalled, $"daily rescan in chunks: {calls} calls for {map.Size.z} rows (≥ {expected}), old scan answered meanwhile");
            t.Check(calls >= expected, "one chunk of " + MapTraits.RowsPerStep + " rows per call");
            t.Check(TerrainKinds.Bits.All(k => s3.Count(k) == s1.Count(k)) && s3.Beach == s1.Beach && s3.ThickRoof == s1.ThickRoof, "rescan of an unchanged map gives the same counts");

            // dynamic: snow on the ground
            var snowNow = DefDatabase<MapTraitDef>.GetNamed("HH_Trait_SnowNow");
            var cells = new List<IntVec3>(); var old = new Dictionary<IntVec3, float>();
            foreach (var c in GenRadial.RadialCellsAround(t.Center, 14f, true)) if (c.InBounds(map) && !c.Roofed(map) && c.Walkable(map)) cells.Add(c);
            foreach (var c in cells.Take(400)) { old[c] = map.snowGrid.GetDepth(c); map.snowGrid.SetDepth(c, 1f); }
            MapTraits.Refresh(map);
            bool withSnow = MapTraits.Has(map, snowNow);
            t.Check(old.Count < 200 || withSnow, $"snow on {old.Count} cells (total depth {map.snowGrid.TotalDepth:0}) → SnowNow");
            foreach (var kv in old) map.snowGrid.SetDepth(kv.Key, 0f);
            float rest = map.snowGrid.TotalDepth;
            MapTraits.Refresh(map);
            t.Check(rest >= 200f || !MapTraits.Has(map, snowNow), "snow gone → SnowNow gone after a refresh (total " + rest.ToString("0") + ")");
            foreach (var kv in old) map.snowGrid.SetDepth(kv.Key, kv.Value);
            MapTraits.Refresh(map);

            // terrain change + MarkDirty: a painted lake shows up
            var plot = AttrTestKit.Plot(t, 6);
            if (plot != null)
            {
                var lake = DefDatabase<MapTraitDef>.GetNamed("HH_Trait_Lake");
                int still0 = MapTraits.ScanOf(map).Count(TerrainKind.StillFresh);
                int painted = AttrTestKit.PaintKind(plot, TerrainKind.StillFresh, 30);
                t.Check(MapTraits.ScanOf(map).Count(TerrainKind.StillFresh) == still0, "without MarkDirty the cached scan stays");
                MapTraits.MarkDirty(map);
                t.Check(MapTraits.ScanOf(map).Count(TerrainKind.StillFresh) == still0 + painted - plot.OldTerrain.Values.Count(x => TerrainClassifier.Is(x, TerrainKind.StillFresh)), $"after MarkDirty the scan counts {painted} painted fresh-water cells");
                t.Note("lake trait now " + MapTraits.Has(map, lake) + " (" + MapTraits.Result(map, lake).Evidence + ")");
                plot.Clear();
            }
            t.Check(MapTraits.Diagnosis(map) != null, "diagnosis line: " + MapTraits.Diagnosis(map));
            yield return 1;
        }
    }

    /// <summary>Page model (your map, top 5, built, more, show all), the jump to build, the tab visibility and the one hint per map.</summary>
    public sealed class AttrPageSuite : HearthTestSuite
    {
        public override string Name => "attr.page";
        public override ModuleId Module => ModuleId.Attractions;
        public override int MaxTicks => 6000;

        public override IEnumerable<int> Run(TestContext t)
        {
            var st = UnlockTestState.Begin();
            var kept = AttrTestKit.Quiet();
            var data = AttractionsData.Instance;
            AttrPlot plot = null;
            try { foreach (var x in Body(t, data, p => plot = p)) yield return x; }
            finally
            {
                plot?.Clear();
                AttrTestKit.ClosePage();
                Find.DesignatorManager.Deselect();
                AttrTestKit.Restore(kept);
                st.End();
                AttractionsPage.Invalidate(); AttrPatches.InvalidateTab();
            }
        }

        IEnumerable<int> Body(TestContext t, AttractionsData data, Action<AttrPlot> keep)
        {
            var map = t.Map;
            var beach = AttrTestKit.Def("HH_Attr_BeachStand"); var overlook = AttrTestKit.Def("HH_Attr_Overlook"); var swim = AttrTestKit.Def("HH_Attr_SwimArea");
            t.Check(beach != null && overlook != null && swim != null, "sample attractions loaded");
            if (beach == null || overlook == null) yield break;

            // ---- hint: once per map, only after hosting started, only while nothing is built ----
            data.HintedMaps.Clear();
            foreach (var s in AttractionCatalog.Sites(map).ToList()) t.Note("already built on the map: " + s.Def.defName);
            HSettings.Set(AttrSettings.Hints, 1f);
            UnlockLedger.ResetForTests();
            bool guestsThere = GuestApi.GuestsOn(map).Any();
            if (!guestsThere) t.Check(AttractionHints.Tick() == null, "no hint before hosting started");
            UnlockLedger.Add("overnightGuests", 1f, map);
            var hinted = AttractionHints.Tick();
            bool candidate = AttractionHints.Candidate(map) != null || hinted != null;
            t.Check(!candidate || hinted != null, "a hint once hosting started: " + hinted?.defName);
            t.Check(AttractionHints.Tick() == null, "and only one hint per map");
            HSettings.Set(AttrSettings.Hints, 0f);

            // ---- a beach on the home map ----
            var plot = AttrTestKit.BeachPlot(t, out int water, out int sand); keep(plot);
            if (plot == null) yield break;
            MapTraits.MarkDirty(map); AttractionsPage.Invalidate();
            var sc = MapTraits.ScanOf(map);
            t.Note($"painted {water} fresh water and {sand} sand cells; beach cells {sc.Beach}, swim-safe {sc.Count(TerrainKind.SwimSafe)}");
            var beachTrait = DefDatabase<MapTraitDef>.GetNamed("HH_Trait_Beach");
            t.Check(MapTraits.Has(map, beachTrait), "painted beach → Beach trait (" + MapTraits.Result(map, beachTrait).Evidence + ")");

            AttrTestKit.UnlockAll();
            HSettings.Set(AttrSettings.ShowAll, 0f);
            var m = AttractionsPageModel.For(map);
            var rows = m.Top.Concat(m.More).ToList();
            t.Check(m.Top.Count <= AttractionsPageModel.TopCount, "top list holds at most " + AttractionsPageModel.TopCount + ": " + m.Top.Count);
            t.Check(m.Traits.Any(x => x.trait == beachTrait), "'your map' lists the beach");
            var br = rows.FirstOrDefault(r => r.Def == beach);
            t.Check(br != null && br.Lock == null && (br.Reason ?? "").Contains(beachTrait.LabelCap), "beach stand offered, unlocked, with its reason: " + br?.Reason);
            t.Check(rows.Any(r => r.Def == overlook), "overlook (any map) offered");
            bool lakeLike = new[] { "HH_Trait_Lake", "HH_Trait_Coast", "HH_Trait_River" }.Any(n => MapTraits.Has(map, DefDatabase<MapTraitDef>.GetNamed(n)));
            t.Check(rows.Any(r => r.Def == swim) == (lakeLike && MapTraits.Has(map, DefDatabase<MapTraitDef>.GetNamed("HH_Trait_SwimWater"))), "swim area offered only with swim water on a coast, lake or river");
            var unlockedFits = rows.Where(r => r.Lock == null).Select(r => r.Fit).ToList();
            bool sorted = true; for (int i = 1; i < unlockedFits.Count; i++) if (unlockedFits[i] > unlockedFits[i - 1] + 1e-4f) sorted = false;
            t.Check(sorted, "unlocked fits sorted by fit: " + string.Join(" ", unlockedFits.Select(f => f.ToString("0.00"))));
            t.Check(m.Elsewhere.Count == 0, "without show-all nothing from elsewhere");
            var off = AttractionCatalog.All.Where(d => !AttractionCatalog.IsOffered(d, map)).ToList();
            var pw = new PlaceWorker_AttractionSite();
            t.Check(off.All(d => !pw.IsBuildDesignatorVisible(d.Core)), "attractions that do not fit are hidden in the architect menu: " + string.Join(", ", off.Select(d => d.defName)));

            HSettings.Set(AttrSettings.ShowAll, 1f);
            var all = AttractionsPageModel.For(map);
            t.Check(all.Elsewhere.Count == off.Count && all.Elsewhere.All(r => !r.Reason.NullOrEmpty()), "show all: " + all.Elsewhere.Count + " from elsewhere, each with what it needs");
            t.Check(off.All(d => pw.IsBuildDesignatorVisible(d.Core)), "show all: every unlocked attraction visible in the architect menu");
            HSettings.Set(AttrSettings.ShowAll, 0f);
            AttrPatches.InvalidateTab();
            t.Check(AttrPatches.Category != null && AttrPatches.Category.Visible, "the Attractions tab is visible (something fits and is unlocked)");

            // ---- built ----
            var core = AttrTestKit.Spawn(plot, overlook.Core, AttrTestKit.SpotFor(plot, overlook.Core, Rot4.North), Rot4.North);
            AttractionCatalog.ClearCache();
            var mb = AttractionsPageModel.For(map);
            t.Check(mb.Built.Any(s => s.Core == core) && !mb.Top.Concat(mb.More).Any(r => r.Def == overlook), "built overlook moves to 'Built'");
            t.Check(AttractionHints.Candidate(map) == null, "no hint candidate once something is built");

            // ---- the page draws; jump to build ----
            AttrTestKit.OpenPage();
            int draws = AttractionsPage.Draws;
            yield return 30;
            AttrTestKit.Shot("attr_page_home");
            yield return 20;
            Hearth.Shell.Tests.UiTestUtil.DrawCheck(t, AttractionsPage.Draws > draws, "the Attractions page draws (" + (AttractionsPage.Draws - draws) + " frames)");
            bool jumped = AttractionsPage.Build(beach);
            var des = Find.DesignatorManager.SelectedDesignator as Designator_Build;
            t.Check(jumped && des != null && des.PlacingDef == beach.Core && Find.WindowStack.WindowOfType<Hearth.Shell.MainTabWindow_HH>() == null, "Build jumps to the core's build designator and closes the tab: jumped " + jumped + ", designator " + des?.PlacingDef?.defName);
            Find.DesignatorManager.Deselect();
            yield return 2;
        }
    }

    /// <summary>The place worker: site needs, open sky, add-ons near a core or its blueprint, locked tiers, reinstall.</summary>
    public sealed class AttrPlaceWorkerSuite : HearthTestSuite
    {
        public override string Name => "attr.placeworker";
        public override ModuleId Module => ModuleId.Attractions;
        public override int MaxTicks => 3000;

        public override IEnumerable<int> Run(TestContext t)
        {
            var st = UnlockTestState.Begin();
            AttrPlot plot = null; Thing bp = null;
            try
            {
                var map = t.Map; var beach = AttrTestKit.Def("HH_Attr_BeachStand");
                if (beach == null) { t.Check(false, "beach stand def"); yield break; }
                UnlockTestState.SetMode(CoreResearchMode.Full);
                AttrTestKit.UnlockAll();
                plot = AttrTestKit.Plot(t, 6);
                if (plot == null) yield break;
                var c = plot.Center;
                var r0 = PlaceWorker_AttractionSite.Check(beach.Core, c, map);
                int sand0 = PlaceWorker_AttractionSite.CountNeed(map, c, beach, 0), water0 = PlaceWorker_AttractionSite.CountNeed(map, c, beach, 1);
                bool already = sand0 >= beach.site.need[0].min && water0 >= beach.site.need[1].min;
                t.Check(already || (!r0.Accepted && (r0.Reason ?? "").Length > 0), "plain ground: refused (" + r0.Reason + "; sand " + sand0 + ", water " + water0 + ")");
                AttrTestKit.PaintNeeds(plot, beach);
                var r1 = PlaceWorker_AttractionSite.Check(beach.Core, c, map);
                t.Check(r1.Accepted, "sand and swim-safe water in reach: accepted " + r1.Reason);
                var oldRoof = map.roofGrid.RoofAt(c);
                map.roofGrid.SetRoof(c, RoofDefOf.RoofConstructed);
                var r2 = PlaceWorker_AttractionSite.Check(beach.Core, c, map);
                t.Check(!r2.Accepted, "under a roof: refused (" + r2.Reason + ")");
                map.roofGrid.SetRoof(c, oldRoof);
                t.Check(new PlaceWorker_AttractionSite().AllowsPlacing(beach.Core, c, Rot4.North, map).Accepted, "AllowsPlacing agrees");

                // add-ons: near a core, a blueprint or a frame only
                var chair = beach.AddOns.FirstOrDefault(a => a.building != null && a.building.isSittable) ?? beach.AddOns.FirstOrDefault();
                var near = AttrTestKit.SpotFor(plot, chair, Rot4.North);
                var rFar = PlaceWorker_AttractionSite.Check(chair, near, map);
                bool coreAround = GenRadial.RadialDistinctThingsAround(near, map, beach.site.radius + 2, true).Any(x => x.def == beach.Core || x.def.entityDefToBuild == beach.Core);
                t.Check(coreAround || !rFar.Accepted, "add-on without a core nearby: refused (" + rFar.Reason + ")");
                bp = GenConstruct.PlaceBlueprintForBuild(beach.Core, c, map, Rot4.North, Faction.OfPlayer, beach.Core.MadeFromStuff ? GenStuff.DefaultStuffFor(beach.Core) : null);
                var rNear = PlaceWorker_AttractionSite.Check(chair, near, map);
                t.Check(rNear.Accepted, "add-on next to the core's blueprint: accepted " + rNear.Reason);
                bp.Destroy(); bp = null;

                // locked
                UnlockTestState.Unfinish(DefDatabase<ResearchProjectDef>.GetNamed("HH_Attractions_1"));
                Unlocks.Poll(force: true);
                var r3 = PlaceWorker_AttractionSite.Check(beach.Core, c, map);
                t.Check(!r3.Accepted, "tier B without its research: refused (" + r3.Reason + ")");
                t.Check(!new PlaceWorker_AttractionSite().IsBuildDesignatorVisible(beach.Core), "locked tier hidden in the architect menu");
                // reinstall of a minified one stays allowed
                var thing = ThingMaker.MakeThing(beach.Core, beach.Core.MadeFromStuff ? GenStuff.DefaultStuffFor(beach.Core) : null);
                t.Check(new PlaceWorker_AttractionSite().AllowsPlacing(beach.Core, c, Rot4.North, map, null, thing).Accepted, "reinstalling one is not blocked");
                // not an attraction building: nothing to say
                t.Check(PlaceWorker_AttractionSite.Check(ThingDefOf.Wall, c, map).Accepted, "other defs untouched");
            }
            finally
            {
                if (bp != null && !bp.Destroyed) bp.Destroy();
                plot?.Clear();
                st.End();
            }
            yield return 1;
        }
    }

    /// <summary>Tier gating in all three unlock modes (PLAN §6.2): Research (projects), Off (tech level), Guests (ladder steps).</summary>
    public sealed class AttrTiersSuite : HearthTestSuite
    {
        public override string Name => "attr.tiers";
        public override ModuleId Module => ModuleId.Attractions;
        public override int MaxTicks => 2000;

        public override IEnumerable<int> Run(TestContext t)
        {
            var st = UnlockTestState.Begin();
            var swim = AttrTestKit.Def("HH_Attr_SwimArea"); var oldTech = swim?.techLevel ?? TechLevel.Undefined;
            try
            {
                var overlook = AttrTestKit.Def("HH_Attr_Overlook"); var beach = AttrTestKit.Def("HH_Attr_BeachStand");
                if (overlook == null || beach == null || swim == null) { t.Check(false, "sample defs"); yield break; }
                var p1 = UnlockTestState.P("HH_Attractions_1"); var p2 = UnlockTestState.P("HH_Attractions_2"); var p3 = UnlockTestState.P("HH_Attractions_3");
                t.Check(p1 != null && p2 != null && p3 != null, "three tier projects");
                t.Check(beach.Core.researchPrerequisites?.Contains(p1) == true && swim.Core.researchPrerequisites?.Contains(p2) == true && (overlook.Core.researchPrerequisites == null || !overlook.Core.researchPrerequisites.Any(p => p.defName.StartsWith("HH_Attractions_"))),
                    "prerequisites injected by tier: B → " + p1?.defName + ", C → " + p2?.defName + ", A none");
                t.Check(beach.AddOns.All(a => a.researchPrerequisites?.Contains(p1) == true), "add-ons carry their tier's project too");

                // Research
                UnlockTestState.SetMode(CoreResearchMode.Full);
                foreach (var p in new[] { p1, p2, p3 }) UnlockTestState.Unfinish(p);
                Unlocks.Poll(force: true);
                t.Check(AttractionCatalog.Unlocked(overlook), "Research: tier A open without research");
                t.Check(!AttractionCatalog.Unlocked(beach) && !AttractionCatalog.Unlocked(swim), "Research: tiers B and C closed: " + AttractionCatalog.Why(beach));
                Find.ResearchManager.FinishProject(p1, false, null, false); ColonyTech.MarkDirty(); Unlocks.Poll(force: true);
                t.Check(AttractionCatalog.Unlocked(beach) && !AttractionCatalog.Unlocked(swim), "Research: sightseeing opens B, not C");
                Find.ResearchManager.FinishProject(p2, false, null, false); ColonyTech.MarkDirty(); Unlocks.Poll(force: true);
                t.Check(AttractionCatalog.Unlocked(swim), "Research: guided outings opens C");

                // Off (tech level)
                foreach (var p in new[] { p1, p2, p3 }) UnlockTestState.Unfinish(p);
                UnlockTestState.SetMode(CoreResearchMode.Off);
                Unlocks.Poll(force: true);
                t.Check(AttractionCatalog.Unlocked(overlook) && AttractionCatalog.Unlocked(beach) && AttractionCatalog.Unlocked(swim), "Off: every tier open at the colony's tech level: " + AttractionCatalog.Why(swim));
                swim.techLevel = TechLevel.Archotech;
                t.Check(!AttractionCatalog.Unlocked(swim) && AttractionCatalog.Why(swim) != null, "Off: an attraction above the colony's tech level stays closed: " + AttractionCatalog.Why(swim));
                UnlockTestState.SetMode(CoreResearchMode.Full);
                t.Check(!AttractionCatalog.Unlocked(swim), "the tech level counts in Research mode too");
                swim.techLevel = oldTech;

                // Guests (ladder)
                UnlockLedger.ResetForTests();
                UnlockTestState.SetMode(CoreResearchMode.Guests);
                if (Hearth.Compat.Hospitality.HospitalityFamily.AnyReplacedActive || Unlocks.EffectiveMode != CoreResearchMode.Guests)
                { t.Note("Guests mode does not apply in this game (" + Unlocks.EffectiveMode + "); ladder checks skipped"); yield break; }
                Unlocks.Poll(force: true);
                UnlockLedger.ResetForTests();   // switching into Guests seeds from what already stands on the map; this check wants an empty ledger
                Unlocks.Poll(force: true);
                t.Check(!AttractionCatalog.Unlocked(beach) && !AttractionCatalog.Unlocked(swim), "Guests: B and C closed with nothing earned: " + AttractionCatalog.Why(beach));
                string whyA = AttractionCatalog.Why(overlook);
                UnlockLedger.Earn(InnUnlocks.M0); Unlocks.Poll(force: true);
                t.Check(AttractionCatalog.Unlocked(overlook), "Guests: tier A open from Welcome (before: " + (whyA ?? "open") + ")");
                UnlockLedger.Earn(InnUnlocks.M1); Unlocks.Poll(force: true);
                t.Check(AttractionCatalog.Unlocked(beach) && !AttractionCatalog.Unlocked(swim), "Guests: M1 opens B, not C: " + AttractionCatalog.Why(swim));
                UnlockLedger.Earn(InnUnlocks.M2); UnlockLedger.Earn(InnUnlocks.M3); Unlocks.Poll(force: true);
                t.Check(AttractionCatalog.Unlocked(swim), "Guests: M3 opens C: " + AttractionCatalog.Why(swim));
            }
            finally
            {
                if (swim != null) swim.techLevel = oldTech;
                st.End();
            }
            yield return 1;
        }
    }

    /// <summary>Visits in every mode: Watch (colonist free + thought, guest pays), Sit on a seat, Wander with snowballs, Swim with the abort
    /// when danger comes; the open rules (temperature, hours, rain, staff); the colonist joy giver.</summary>
    public sealed class AttrVisitSuite : HearthTestSuite
    {
        public override string Name => "attr.visit";
        public override ModuleId Module => ModuleId.Attractions;
        public override int MaxTicks => 45000;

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
            var map = t.Map; var data = AttractionsData.Instance;
            AttrTestKit.UnlockAll();

            // ---- Watch: colonist free, guest pays ----
            var overlook = AttrTestKit.Def("HH_Attr_Overlook");
            var site = AttrTestKit.BuildSite(t, overlook, out var plot); if (plot != null) plots.Add(plot);
            t.Check(site != null && AttractionCatalog.OpenNow(site, out string why0), "overlook built and open: " + (site == null ? "no site" : AttractionCatalog.OpenNow(site, out why0) ? "open" : why0));
            if (site == null) yield break;
            var col = AttrTestKit.Colonist(t, plot);
            int cv0 = data.ColonistVisits(overlook.ActivityId); var paid0 = AttrTestKit.Posted("Attraction: " + overlook.label);
            var run = new AttrVisitRun();
            foreach (var x in AttrTestKit.Visit(site, col, run, 5000)) yield return x;
            t.Check(run.Started && run.Settled && run.Outcome.Full, $"colonist watched the view: started {run.Started}, settled {run.Settled}, full {run.Outcome.Full} {run.Outcome.Reason} after {run.Ticks} ticks");
            var thought = AttrDefs.ThoughtOf(overlook);
            t.Check(thought != null && col.needs.mood.thoughts.memories.GetFirstMemoryOfDef(thought) != null, "colonist got the thought " + thought?.defName);
            t.Check(data.ColonistVisits(overlook.ActivityId) == cv0 + 1 && AttrTestKit.Posted("Attraction: " + overlook.label) == paid0, "colonist visit counted, nothing charged");

            var guest = AttrTestKit.Guest(t, plot);
            t.Check(guest != null && GuestApi.IsGuest(guest), "a guest is there");
            if (guest == null) yield break;
            var gi = GuestApi.Info(guest);
            int gv0 = data.Visits(overlook.ActivityId); float sat0 = gi.Satisfaction; float cnt0 = UnlockLedger.Get("attractionVisits");
            var price = AttractionCatalog.VisitPrice(site);
            var act = AttractionActivities.Of(overlook);
            t.Check(act != null && act.Desire(guest, gi) > 0f, "the guest wants to go: desire " + act?.Desire(guest, gi).ToString("0.00"));
            run = new AttrVisitRun();
            foreach (var x in AttrTestKit.Visit(site, guest, run, 5000)) yield return x;
            t.Check(run.Settled && run.Outcome.Full && run.Outcome.Guest, "guest watched the view: " + run.Outcome.Reason);
            t.Check(AttrTestKit.Posted("Attraction: " + overlook.label) == paid0 + price && data.Visits(overlook.ActivityId) == gv0 + 1, "guest paid " + price.ToStringShort() + " and was counted");
            t.Check(gi.Satisfaction > sat0, $"satisfaction {sat0:0.000} → {gi.Satisfaction:0.000}");
            t.Check(UnlockLedger.Get("attractionVisits") == cnt0 + 1f, "unlock counter attractionVisits +1");
            t.Check(data.OnCooldown(guest, overlook.ActivityId, AttrSettings.CooldownTicks) && act.Desire(guest, gi) == 0f, "cooldown: no second visit right away");

            // ---- Sit: on a seat ----
            var beachDef = AttrTestKit.Def("HH_Attr_BeachStand");
            var bs = AttrTestKit.BuildSite(t, beachDef, out var bplot); if (bplot != null) plots.Add(bplot);
            if (bs != null)
            {
                t.Check(bs.Comp.Seats.Count > 0 && AttractionCatalog.OpenNow(bs, out string bwhy), "beach stand open with " + bs.Comp.Seats.Count + " seat(s) " + (AttractionCatalog.OpenNow(bs, out bwhy) ? "" : bwhy));
                var g2 = AttrTestKit.Guest(t, bplot);
                bool seated = false;
                run = new AttrVisitRun();
                if (g2 != null) foreach (var x in AttrTestKit.Visit(bs, g2, run, 5000, r => { if (bs.Comp.Seats.Any(s => s.OccupiedRect().Contains(g2.Position))) seated = true; })) yield return x;
                t.Check(run.Settled && run.Outcome.Full && seated, $"guest sat on a seat of the beach stand: settled {run.Settled}, full {run.Outcome.Full}, seated {seated}");
            }

            // ---- Wander: snowball fight of two colonists ----
            var snow = AttrTestKit.Def("HH_Attr_SnowballField");
            var ss = AttrTestKit.BuildSite(t, snow, out var splot); if (splot != null) plots.Add(splot);
            if (ss != null)
            {
                var a = AttrTestKit.Colonist(t, splot, 0); var b = AttrTestKit.Colonist(t, splot, 1);
                int throws0 = AttrPatches.Throws;
                var ra = new AttrVisitRun(); var rb = new AttrVisitRun();
                if (a != null && b != null && a != b)
                {
                    var ja = AttractionActivity.MakeJob(ss, b);   // b first so both are out at the same time
                    int waypoints = ja?.targetQueueB?.Count ?? 0;
                    if (ja != null) b.jobs.StartJob(ja, JobCondition.InterruptForced);
                    int st0 = Find.TickManager.TicksGame;
                    foreach (var x in AttrTestKit.Visit(ss, a, ra, 5000)) yield return x;
                    for (int w = 0; w < 3000 && !JobDriver_AttractionVisit.Recent.Any(o => o.Pawn == b && o.Tick >= st0); w += 100) yield return 100;
                    var ob = JobDriver_AttractionVisit.Recent.LastOrDefault(o => o.Pawn == b && o.Tick >= st0);
                    t.Check(ra.Settled && ra.Outcome.Full && ob.Pawn == b && ob.Full, "two colonists had a snowball fight (wander loop core → add-ons)");
                    t.Check(waypoints >= 1, "the walk has waypoints: " + waypoints);
                    t.Check(AttrPatches.Throws > throws0, "snowballs thrown: " + (AttrPatches.Throws - throws0));
                }
                else t.Note("fewer than two free colonists for the snowball fight");
            }

            // ---- Swim with lifeguard; abort when danger comes ----
            var swim = AttrTestKit.Def("HH_Attr_SwimArea");
            var sw = AttrTestKit.BuildSite(t, swim, out var wplot); if (wplot != null) plots.Add(wplot);
            if (sw != null)
            {
                t.Check(sw.Comp.SwimCells.Count > 0 && AttractionCatalog.OpenNow(sw), "swim area open with " + sw.Comp.SwimCells.Count + " swim cells");
                var g3 = AttrTestKit.Guest(t, wplot);
                if (g3 != null)
                {
                    var soaking = AttrPatches.SoakingWet;
                    bool inWater = false, blocked = false; Pawn hostile = null;
                    run = new AttrVisitRun();
                    float hunger0 = g3.needs?.food?.CurLevel ?? 0f;
                    foreach (var x in AttrTestKit.Visit(sw, g3, run, 6000, r =>
                    {
                        if (!inWater && AttrPatches.SwimmingNow.Contains(g3) && TerrainClassifier.Is(g3.Position.GetTerrain(map), TerrainKind.SwimSafe))
                        {
                            inWater = true;
                            if (soaking != null && g3.needs?.mood != null)
                            {
                                g3.needs.mood.thoughts.memories.RemoveMemoriesOfDef(soaking);   // may come from wading to the site
                                g3.needs.mood.thoughts.memories.TryGainMemory(soaking);
                                blocked = g3.needs.mood.thoughts.memories.GetFirstMemoryOfDef(soaking) == null;
                            }
                            else blocked = true;
                            hostile = SpawnDanger(map, g3.Position);
                            if (hostile != null) extra.Add(hostile);
                        }
                    })) yield return x;
                    t.Check(inWater, "the guest went into the water");
                    t.Check(blocked, "no 'soaking wet' while swimming");
                    t.Check(hostile != null, "danger spawned: " + hostile?.LabelShort);
                    t.Check(run.Settled && !run.Outcome.Full && run.Outcome.Refunded && !run.Outcome.Reason.NullOrEmpty(), $"swim aborted with half the money back: full {run.Outcome.Full}, refunded {run.Outcome.Refunded}, reason '{run.Outcome.Reason}'");
                    t.Check(!AttrPatches.SwimmingNow.Contains(g3), "swim flag cleared");
                    t.Check(JobDriver_AttractionVisit.SwimDanger(g3, out string dz) || hostile == null || hostile.Destroyed, "SwimDanger names it: " + dz);
                    if (hostile != null && !hostile.Destroyed) hostile.Destroy();
                    yield return 5;
                    t.Check(!JobDriver_AttractionVisit.SwimDanger(g3, out _), "danger gone");
                    // a full swim: hunger nudge
                    var g4 = AttrTestKit.Guest(t, wplot);
                    if (g4 != null)
                    {
                        run = new AttrVisitRun();
                        foreach (var x in AttrTestKit.Visit(sw, g4, run, 6000)) yield return x;
                        t.Check(run.Settled && run.Outcome.Full, "a full swim settles: " + run.Outcome.Reason);
                        t.Note("hunger after the swim " + (g4.needs?.food?.CurLevel ?? 0f).ToString("0.00") + " (nudge " + swim.visit.hungerNudge + ")");
                    }
                }
            }

            // ---- open rules ----
            HSettings.Set(AttrSettings.WeatherMatters, 1f);
            var o = overlook.openWhen; float min0 = o.minOutdoorTemp, max0 = o.maxOutdoorTemp; bool rain0 = o.noRain;
            float temp = map.mapTemperature.OutdoorTemp;
            try
            {
                o.noRain = false;
                o.minOutdoorTemp = temp + 5f;
                t.Check(!AttractionCatalog.OpenNow(site, out string w1) && w1.Contains(o.minOutdoorTemp.ToStringTemperature("F0")), "too cold: " + w1);
                o.minOutdoorTemp = min0; o.maxOutdoorTemp = temp - 5f;
                t.Check(!AttractionCatalog.OpenNow(site, out string w2), "too hot: " + w2);
                o.maxOutdoorTemp = max0;
                HSettings.Set(AttrSettings.WeatherMatters, 0f);
                o.minOutdoorTemp = temp + 5f;
                t.Check(AttractionCatalog.OpenNow(site), "weather and season off: open anyway");
                o.minOutdoorTemp = min0;
                HSettings.Set(AttrSettings.WeatherMatters, 1f);
                o.noRain = true;
                var wm = map.weatherManager; var cur = wm.curWeather; var last = wm.lastWeather;
                var rain = DefDatabase<WeatherDef>.GetNamedSilentFail("Rain");
                if (rain != null)
                {
                    wm.curWeather = rain; wm.lastWeather = rain;
                    bool enjoy = JoyUtility.EnjoyableOutsideNow(map);
                    t.Check(enjoy || !AttractionCatalog.OpenNow(site, out string w3), "rain closes an attraction with noRain: " + (enjoy ? "(vanilla calls this rain enjoyable)" : ""));
                    wm.curWeather = cur; wm.lastWeather = last;
                }
            }
            finally { o.minOutdoorTemp = min0; o.maxOutdoorTemp = max0; o.noRain = rain0; HSettings.Set(AttrSettings.WeatherMatters, 0f); }
            int h = GenLocalDate.HourOfDay(map);
            site.Comp.openHour = (h + 2) % 24; site.Comp.closeHour = (h + 3) % 24;
            t.Check(!AttractionCatalog.OpenNow(site, out string w4), "outside the opening hours: " + w4);
            site.Comp.openHour = 0; site.Comp.closeHour = 24;
            t.Check(AttractionCatalog.OpenNow(site), "always open again");
            if (sw != null)
            {
                bool req = swim.staff.required;
                swim.staff.required = true;
                sw.Comp.StaffTick(null);   // a colonist with Hosting work may have staffed it during the swims
                t.Check(!AttractionCatalog.OpenNow(sw, out string w5), "staff required, nobody on duty: " + w5);
                var guard = AttrTestKit.Colonist(t, wplot, 0);
                sw.Comp.StaffTick(guard);
                t.Check(AttractionCatalog.OpenNow(sw) && sw.Comp.StaffOnDuty, "lifeguard on duty: open");
                swim.staff.required = req;
            }

            // ---- colonist recreation ----
            var giver = DefDatabase<JoyGiverDef>.GetNamed("HH_AttractionJoy").Worker;
            var c2 = AttrTestKit.Colonist(t, plot, 0);
            t.Check(giver.TryGiveJob(c2)?.def == AttrDefs.Visit, "colonists are offered attractions as recreation");
            foreach (var s in AttractionCatalog.Sites(map)) s.Comp.colonistsMayUse = false;
            t.Check(giver.TryGiveJob(c2) == null, "not when 'colonists may use' is off");
            foreach (var s in AttractionCatalog.Sites(map)) s.Comp.colonistsMayUse = true;
            HSettings.Set(AttrSettings.ColonistsUse, 0f);
            t.Check(giver.TryGiveJob(c2) == null, "not when the setting is off");
            yield return 1;
        }

        /// <summary>Something a swimmer must flee: an unarmed hostile human about 8 cells away (else a wild predator).</summary>
        internal static Pawn SpawnDanger(Map map, IntVec3 near)
        {
            if (!CellFinder.TryFindRandomCellNear(near, map, 9, c => c.Standable(map) && c.DistanceTo(near) >= 5f && c.GetFirstPawn(map) == null, out var cell)) return null;
            Pawn p = null;
            var fac = Find.FactionManager.RandomEnemyFaction(false, false, false);
            if (fac != null)
            {
                var kind = fac.def.basicMemberKind ?? PawnKindDefOf.Villager;
                p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, fac, PawnGenerationContext.NonPlayer, -1, forceGenerateNewPawn: true));
                p.equipment?.DestroyAllEquipment();
            }
            else
            {
                var kind = DefDatabase<PawnKindDef>.GetNamedSilentFail("Cougar") ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("Wolf_Timber");
                if (kind != null) p = PawnGenerator.GeneratePawn(kind);
            }
            if (p == null) return null;
            GenSpawn.Spawn(p, cell, map);
            p.jobs?.StartJob(JobMaker.MakeJob(JobDefOf.Wait, 2000), JobCondition.InterruptForced);
            return p;
        }
    }

    /// <summary>Prices (setting, building factor, staff bonus, free), the budget gate, the refund when it closes early, the day draw.</summary>
    public sealed class AttrPaySuite : HearthTestSuite
    {
        public override string Name => "attr.pay";
        public override ModuleId Module => ModuleId.Attractions;
        public override int MaxTicks => 12000;

        public override IEnumerable<int> Run(TestContext t) => GuestTestKit.WithoutGuestBrain(Wrapped(t));

        IEnumerable<int> Wrapped(TestContext t)
        {
            var kept = AttrTestKit.Quiet();
            var overlook = AttrTestKit.Def("HH_Attr_Overlook"); var swim = AttrTestKit.Def("HH_Attr_SwimArea");
            var per0 = overlook?.price.per ?? PricePer.Visit;
            AttrPlot plot = null, wplot = null;
            try
            {
                var map = t.Map; long sum0 = Ledger.Current.SumAll();
                var site = AttrTestKit.BuildSite(t, overlook, out plot);
                if (site == null) { t.Check(false, "overlook site"); yield break; }
                HSettings.Set(AttrSettings.PriceFactor, 1f);
                t.Check(AttractionCatalog.VisitPrice(site) == Money.FromSilver(overlook.price.silver), "price = the def's silver: " + AttractionCatalog.VisitPrice(site).ToStringShort());
                HSettings.Set(AttrSettings.PriceFactor, 2f);
                t.Check(AttractionCatalog.VisitPrice(site) == Money.FromSilver(overlook.price.silver * 2), "setting ×2");
                HSettings.Set(AttrSettings.PriceFactor, 1f);
                site.Comp.priceFactor = 1.5f;
                t.Check(AttractionCatalog.VisitPrice(site) == Money.FromSilver(overlook.price.silver * 1.5), "building factor ×1.5");
                site.Comp.priceFactor = 1f;
                overlook.price.per = PricePer.Free;
                t.Check(AttractionCatalog.VisitPrice(site).Micro == 0, "free attraction costs nothing");
                overlook.price.per = PricePer.Hour;
                t.Check(AttractionCatalog.VisitPrice(site) == AttractionCatalog.Price(site) * Mathf.Max(0.25f, overlook.visit.ticks.Average / 2500f), "hourly price × the visit's hours");
                overlook.price.per = per0;
                if (swim != null)
                {
                    var sw = AttrTestKit.BuildSite(t, swim, out wplot);
                    if (sw != null)
                    {
                        var p0 = AttractionCatalog.Price(sw);
                        sw.Comp.StaffTick(AttrTestKit.Colonist(t, wplot));
                        t.Check(AttractionCatalog.Price(sw) == p0 * (1f + swim.staff.priceBonus), $"staff on duty: price {p0.ToStringShort()} → {AttractionCatalog.Price(sw).ToStringShort()}");
                    }
                }

                // budget gate
                var act = AttractionActivities.Of(overlook);
                var g = AttrTestKit.Guest(t, plot); var gi = g == null ? null : GuestApi.Info(g);
                if (g == null || gi == null) { t.Check(false, "a guest"); yield break; }
                var budget = gi.Budget;
                gi.Budget = Money.Zero;
                t.Check(act.Desire(g, gi) == 0f && act.TryGiveJob(g, gi) == null, "no money: no desire, no job");
                gi.Budget = budget;
                t.Check(act.TryGiveJob(g, gi) != null, "with money: a job");
                site.Comp.guestsMayUse = false;
                t.Check(act.Desire(g, gi) == 0f, "'open to guests' off: no desire");
                site.Comp.guestsMayUse = true;

                // closes early → half back
                var paid0 = AttrTestKit.Posted("Attraction: " + overlook.label); var back0 = AttrTestKit.Posted("Attraction refund: " + overlook.label);
                var run = new AttrVisitRun(); bool closed = false;
                foreach (var x in AttrTestKit.Visit(site, g, run, 4000, r =>
                {
                    if (!closed && site.Comp.VisitorsNow.Contains(g)) { int h = GenLocalDate.HourOfDay(map); site.Comp.openHour = (h + 2) % 24; site.Comp.closeHour = (h + 3) % 24; closed = true; }
                })) yield return x;
                site.Comp.openHour = 0; site.Comp.closeHour = 24;
                var paid = AttrTestKit.Posted("Attraction: " + overlook.label) - paid0; var back = AttrTestKit.Posted("Attraction refund: " + overlook.label) - back0;
                t.Check(closed && run.Settled && !run.Outcome.Full && run.Outcome.Refunded, $"closed during the visit: full {run.Outcome.Full}, refunded {run.Outcome.Refunded}, reason {run.Outcome.Reason}");
                t.Check(paid.Micro > 0 && Math.Abs(back.Micro) == Money.FromSilver(Math.Floor(paid.Silver * 0.5)).Micro, $"paid {paid.ToStringShort()}, half back in whole silver {back.ToStringShort()}");
                t.Check(Ledger.Current.SumAll() == sum0, "ledger still balanced");

                // day draw
                float str = act.Strength(map);
                t.Check(act.Quality(map) > 0f && act.Capacity(map) > 0f && act.Capacity(map) <= 0.6f && str >= 0.6f * overlook.dayTripWeight - 1e-4f && str <= overlook.dayTripWeight + 1e-4f && act.Weight(map) == str,
                    $"day draw: quality {act.Quality(map):0.00}, capacity {act.Capacity(map):0.00}, strength {str:0.00} (one site × weight {overlook.dayTripWeight}), weight {act.Weight(map):0.00}");
                t.Check(Hearth.Guests.DayModel.StrengthOf(act, map) == str, "the day-tour model reads the strength: " + Hearth.Guests.DayModel.StrengthOf(act, map).ToString("0.00"));
                t.Check(act.Hours(map, out float hlo, out float hhi) && hlo == 0f && hhi == 24f, $"always open: hours {hlo}..{hhi}");
                site.Comp.openHour = 22; site.Comp.closeHour = 4;
                t.Check(act.Hours(map, out hlo, out hhi) && hlo == 22f && hhi == 28f, $"night hours wrap: {hlo}..{hhi}");
                site.Comp.openHour = 0; site.Comp.closeHour = 24;
                t.Check(act.Spot(map, out var spot) && spot.IsValid && spot.Standable(map) && spot.DistanceTo(site.Core.Position) <= 3f, "arrival spot next to the core: " + spot);
                Hearth.Guests.DayModel.Invalidate(map);
                t.Check(Hearth.Guests.DayModel.Serves(AttrDefs.Outdoors, map) && Hearth.Guests.DayModel.Eligible(map, AttrDefs.Outdoors, 1f).Any(c => c.Draw == act), "day tourists for the outdoors can come for it");
                site.Comp.guestsMayUse = false;
                Hearth.Guests.DayModel.Invalidate(map);
                t.Check(act.Strength(map) == 0f && !act.Hours(map, out _, out _) && !act.Spot(map, out _), "closed to guests: no strength, no hours, no spot");
                site.Comp.guestsMayUse = true;
                t.Check(act.OpenSoon(map), "open soon (always open)");
                t.Check(act.Purpose == AttrDefs.Outdoors && act.Id == overlook.ActivityId, "purpose Outdoors, id " + act.Id);
            }
            finally
            {
                if (overlook != null) overlook.price.per = per0;
                plot?.Clear(); wplot?.Clear();
                AttrTestKit.Restore(kept);
            }
            yield return 1;
        }
    }

    /// <summary>A bed attraction (a runtime clone of the vanilla bed with the extension): comfort hediff, blocked memories, the stay counted
    /// once a day for a guest, the hediff never written into a save, and gone once the pawn is up.</summary>
    public sealed class AttrBedSuite : HearthTestSuite
    {
        public override string Name => "attr.bed";
        public override ModuleId Module => ModuleId.Attractions;
        public override int MaxTicks => 6000;

        public override IEnumerable<int> Run(TestContext t) => GuestTestKit.WithoutGuestBrain(Wrapped(t));

        static ThingDef MakeBedDef(ThoughtDef blocked)
        {
            var bed = ThingDefOf.Bed;
            var clone = (ThingDef)typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(bed, null);
            clone.defName = "HH_TestAttrBed";
            clone.shortHash = (ushort)(bed.shortHash ^ 0x6b1d);
            clone.comps = new List<CompProperties>(bed.comps ?? new List<CompProperties>());
            clone.modExtensions = new List<DefModExtension>
            {
                new AttractionBedExtension { coldComfortOffset = -20f, satisfaction = 0.05f, blockedMemories = blocked != null ? new List<ThoughtDef> { blocked } : new List<ThoughtDef>(), attraction = "HH_TestIgloo" },
            };
            DefDatabase<ThingDef>.Add(clone);
            AttractionBeds.Init();
            return clone;
        }

        IEnumerable<int> Wrapped(TestContext t)
        {
            var st = UnlockTestState.Begin();
            var map = t.Map; ThingDef def = null; Thing bed = null; AttrPlot plot = null;
            var sleptOutside = DefDatabase<ThoughtDef>.GetNamedSilentFail("SleptOutside");
            try
            {
                def = MakeBedDef(sleptOutside);
                t.Check(def.comps.Any(c => c is CompProperties_AttractionBed) && !ThingDefOf.Bed.comps.Any(c => c is CompProperties_AttractionBed), "the comp goes on the attraction bed only");
                plot = AttrTestKit.Plot(t, 4);
                if (plot == null) yield break;
                bed = AttrTestKit.Spawn(plot, def, plot.Center, Rot4.North);
                var comp = bed.TryGetComp<CompAttractionBed>();
                t.Check(comp != null && CompAttractionBed.Spawned.Contains(comp), "bed spawned with its comp");
                // a load runs Reset() after the beds of the loaded map are spawned: they must stay in the set and stay priced (review final: attrengine-1)
                AttractionsModule.Reset();
                t.Check(comp != null && CompAttractionBed.Spawned.Contains(comp), "after Reset (OnGameLoaded after the beds respawned) the bed is still in the set");
                t.Check(AttractionBeds.Of(bed.def) != null && Math.Abs(AttractionBeds.Of(bed.def).priceFactor - 1.3f) < 1e-4f && AttractionBeds.Of(bed.def).coldComfortOffset < 0f, "and still carries its price factor and comfort");
                CompAttractionBed.Spawned.Clear();
                AttractionsModule.Reset();
                t.Check(comp != null && CompAttractionBed.Spawned.Contains(comp), "a set emptied before the load is rebuilt from the map");

                var col = AttrTestKit.Colonist(t, plot);
                float comfy0 = col.GetStatValue(StatDefOf.ComfyTemperatureMin);
                col.jobs.StartJob(JobMaker.MakeJob(JobDefOf.LayDown, bed), JobCondition.InterruptForced);
                for (int w = 0; w < 1500 && col.CurrentBed() != bed; w += 25) yield return 25;
                t.Check(col.CurrentBed() == bed && AttractionBeds.InAny(col), "colonist lies in the attraction bed");
                comp.Refresh();
                var h = col.health.hediffSet.GetFirstHediffOfDef(Hediff_AttractionBed.Def) as Hediff_AttractionBed;
                yield return 1;
                float comfy1 = col.GetStatValue(StatDefOf.ComfyTemperatureMin);
                t.Check(h != null && comfy1 < comfy0 - 10f, $"comfort hediff: comfortable from {comfy0:0} °C down to {comfy1:0} °C");
                if (sleptOutside != null)
                {
                    col.needs.mood.thoughts.memories.RemoveMemoriesOfDef(sleptOutside);
                    col.needs.mood.thoughts.memories.TryGainMemory(sleptOutside);
                    t.Check(col.needs.mood.thoughts.memories.GetFirstMemoryOfDef(sleptOutside) == null, "'slept outside' blocked in this bed");
                }

                // never in a save (removal safety)
                string path = Path.Combine(Path.GetTempPath(), "hh_attr_hediffs.xml");
                Scribe.saver.InitSaving(path, "hh");
                col.health.hediffSet.ExposeData();
                Scribe.saver.FinalizeSaving();
                string xml = File.ReadAllText(path);
                t.Check(!xml.Contains("Hediff_AttractionBed") && !xml.Contains("HH_AttractionBedComfort"), "the comfort hediff is not written into a save");
                t.Check(col.health.hediffSet.GetFirstHediffOfDef(Hediff_AttractionBed.Def) != null, "and stays on the pawn after saving");
                try { File.Delete(path); } catch (Exception) { }

                // guest: counted once a day
                var g = AttrTestKit.Guest(t, plot);
                if (g != null)
                {
                    AttrTestKit.Teleport(col, AttrTestKit.LandCellNear(plot));
                    yield return 2;
                    g.jobs.StartJob(JobMaker.MakeJob(JobDefOf.LayDown, bed), JobCondition.InterruptForced);
                    for (int w = 0; w < 1500 && g.CurrentBed() != bed; w += 25) yield return 25;
                    var gi = GuestApi.Info(g); float sat0 = gi?.Satisfaction ?? 0f; float n0 = UnlockLedger.Get("attractionVisits");
                    comp.Refresh(); comp.Refresh();
                    t.Check(g.CurrentBed() == bed && UnlockLedger.Get("attractionVisits") == n0 + 1f && (gi?.Satisfaction ?? 0f) > sat0, $"guest's unusual stay counted once a day: counter {n0} → {UnlockLedger.Get("attractionVisits")}, satisfaction {sat0:0.000} → {gi?.Satisfaction:0.000}");
                    g.jobs.EndCurrentJob(JobCondition.InterruptForced);
                }

                // up again: the hediff runs out
                col.jobs.EndCurrentJob(JobCondition.InterruptForced);
                AttrTestKit.Teleport(col, AttrTestKit.LandCellNear(plot));
                for (int w = 0; w < 1200 && col.health.hediffSet.GetFirstHediffOfDef(Hediff_AttractionBed.Def) != null; w += 100) yield return 100;
                t.Check(col.health.hediffSet.GetFirstHediffOfDef(Hediff_AttractionBed.Def) == null, "comfort gone a moment after getting up");
            }
            finally
            {
                if (bed != null && !bed.Destroyed) bed.Destroy();
                plot?.Clear();
                if (def != null)
                {
                    typeof(DefDatabase<ThingDef>).GetMethod("Remove", BindingFlags.Static | BindingFlags.NonPublic)?.Invoke(null, new object[] { def });
                    AttractionBeds.Init();
                }
                st.End();
            }
        }
    }

    /// <summary>Save/load of the comps and the module data through Scribe (plain values only), plus the job driver's own fields.</summary>
    public sealed class AttrSaveLoadSuite : HearthTestSuite
    {
        public override string Name => "attr.saveload";
        public override ModuleId Module => ModuleId.Attractions;
        public override int MaxTicks => 2000;

        static void RoundTrip(Action expose, Action load)
        {
            string path = Path.Combine(Path.GetTempPath(), "hh_attr_saveload.xml");
            Scribe.saver.InitSaving(path, "hh");
            expose();
            Scribe.saver.FinalizeSaving();
            Scribe.loader.InitLoading(path);
            load();
            Scribe.loader.FinalizeLoading();
            try { File.Delete(path); } catch (Exception) { }
        }

        public override IEnumerable<int> Run(TestContext t)
        {
            var overlook = AttrTestKit.Def("HH_Attr_Overlook");
            if (overlook == null) { t.Check(false, "overlook def"); yield break; }
            var stuff = overlook.Core.MadeFromStuff ? GenStuff.DefaultStuffFor(overlook.Core) : null;
            var a = (ThingWithComps)ThingMaker.MakeThing(overlook.Core, stuff); var b = (ThingWithComps)ThingMaker.MakeThing(overlook.Core, stuff);
            var ca = a.GetComp<CompAttraction>(); var cb = b.GetComp<CompAttraction>();
            t.Check(ca != null && cb != null, "the comp is on the core (injected)");
            if (ca == null || cb == null) yield break;
            ca.openHour = 7; ca.closeHour = 21; ca.priceFactor = 1.75f; ca.guestsMayUse = false; ca.colonistsMayUse = false;
            RoundTrip(() => ca.PostExposeData(), () => cb.PostExposeData());
            t.Check(cb.openHour == 7 && cb.closeHour == 21 && Math.Abs(cb.priceFactor - 1.75f) < 1e-4f && !cb.guestsMayUse && !cb.colonistsMayUse, "CompAttraction: hours, price factor, who may use it");

            // module data
            var data = AttractionsData.Instance;
            t.Check(data != null, "AttractionsData game component exists");
            if (data == null) yield break;
            var copy = new AttractionsData(Current.Game);
            data.Record("attr.HH_Test_Save", Money.FromSilver(12), true);
            data.Record("attr.HH_Test_Save", Money.Zero, false);
            data.HintedMaps.Add(4242);
            RoundTrip(() => data.ExposeData(), () => copy.ExposeData());
            t.Check(copy.Visits("attr.HH_Test_Save") == data.Visits("attr.HH_Test_Save") && copy.ColonistVisits("attr.HH_Test_Save") == data.ColonistVisits("attr.HH_Test_Save")
                && copy.Revenue("attr.HH_Test_Save") == data.Revenue("attr.HH_Test_Save") && copy.HintedMaps.Contains(4242), "AttractionsData: visits, revenue, hinted maps");
            data.HintedMaps.Remove(4242);
            yield return 1;
        }
    }

    /// <summary>
    /// Every AttractionDef: texts, art, buildings in the right tab and dropdown, the comp and the place worker; one generic visit on a painted
    /// site (shortened). Lists the themes whose suites (attr.&lt;theme&gt;.*) are still missing; wave 3 fills them in Tests_&lt;Theme&gt;.cs.
    /// </summary>
    public sealed class AttrCoverageSuite : HearthTestSuite
    {
        public override string Name => "attr.coverage";
        public override ModuleId Module => ModuleId.Attractions;
        public override int MaxTicks => 120000;

        public override IEnumerable<int> Run(TestContext t) => GuestTestKit.WithoutGuestBrain(Wrapped(t));

        IEnumerable<int> Wrapped(TestContext t)
        {
            var st = UnlockTestState.Begin();
            var kept = AttrTestKit.Quiet();
            try
            {
                AttrTestKit.UnlockAll();
                t.Check(AttractionsModule.WiringProblems.Count == 0, "no wiring problems: " + string.Join("; ", AttractionsModule.WiringProblems));
                var cat = DefDatabase<DesignationCategoryDef>.GetNamedSilentFail(AttractionsModule.CategoryName);
                t.Check(cat != null, "architect tab " + AttractionsModule.CategoryName);
                var suites = typeof(HearthTestSuite).Assembly.GetTypes().Where(x => typeof(HearthTestSuite).IsAssignableFrom(x) && !x.IsAbstract)
                    .Select(x => { try { return ((HearthTestSuite)Activator.CreateInstance(x)).Name; } catch (Exception) { return null; } }).Where(n => n != null).ToList();
                foreach (var theme in AttractionCatalog.All.Select(d => d.theme).Distinct())
                {
                    string prefix = "attr." + theme.ToString().ToLowerInvariant() + ".";
                    int n = suites.Count(s => s.StartsWith(prefix));
                    t.Note($"theme {theme}: {AttractionCatalog.All.Count(d => d.theme == theme)} attractions, {n} suite(s) {prefix}*" + (n == 0 ? " (wave 3)" : ""));
                }
                foreach (var d in AttractionCatalog.All.OrderBy(x => x.theme).ThenBy(x => x.order))
                {
                    var problems = new List<string>();
                    if (d.label.NullOrEmpty() || d.description.NullOrEmpty()) problems.Add("label/description");
                    if (d.Pitch.NullOrEmpty()) problems.Add("pitch");
                    if (d.Core == null) { t.Check(false, d.defName + ": no core"); continue; }
                    foreach (var b in d.buildings)
                    {
                        if (b.label.NullOrEmpty() || b.description.NullOrEmpty()) problems.Add(b.defName + " texts");
                        if (b.designationCategory != cat) problems.Add(b.defName + " not in the Attractions tab");
                        if (b.designatorDropdown == null || b.designatorDropdown.defName != "HH_AttrGroup_" + d.theme) problems.Add(b.defName + " dropdown " + b.designatorDropdown?.defName);
                        if (b.placeWorkers == null || !b.placeWorkers.Contains(typeof(PlaceWorker_AttractionSite))) problems.Add(b.defName + " place worker");
                        if (b.graphic == null || b.graphic == BaseContent.BadGraphic || b.graphicData?.texPath == null) problems.Add(b.defName + " graphic");
                        else if (!b.graphicData.texPath.StartsWith("Things/HH/Attractions/")) problems.Add(b.defName + " texture outside Things/HH/Attractions");
                    }
                    if (d.site.need.Any(n => n.Mask == TerrainKind.None)) problems.Add("a site need without terrain kinds");
                    if (!d.IsBed && !d.Core.comps.Any(c => c is CompProperties_Attraction)) problems.Add("comp missing on the core");
                    if (!d.IsBed && AttractionActivities.Of(d) == null) problems.Add("no guest activity");
                    if (d.offeredWhen.Count == 0 && d.offeredWhenAny.Count == 0 && d.theme != AttractionTheme.Everywhere) problems.Add("no trait offers it outside 'everywhere'");
                    t.Check(problems.Count == 0, d.defName + " (" + d.theme + ", tier " + d.TierLetter + ", " + d.visit.mode + ")" + (problems.Count > 0 ? ": " + string.Join(", ", problems) : ""));
                }

                var emptyConds = DefDatabase<MapTraitDef>.AllDefsListForReading.Where(tr => tr.any.Concat(tr.all).Any(c => c.counter == TraitCounter.Terrain && c.Mask == TerrainKind.None)).Select(tr => tr.defName).ToList();
                t.Check(emptyConds.Count == 0, "every terrain condition of the traits names its kinds: " + string.Join(", ", emptyConds));
                var emptyForce = DefDatabase<TerrainRulesDef>.AllDefsListForReading.SelectMany(r => r.force.Concat(r.keywords)).Where(f => f.kinds == TerrainKind.None).Select(f => f.terrain).ToList();
                t.Check(emptyForce.Count == 0, "every terrain rule names its kinds: " + string.Join(", ", emptyForce));

                // one shortened visit of every attraction a colonist can visit
                foreach (var d in AttractionCatalog.All.Where(x => !x.IsBed && x.visit.colonistsToo).OrderBy(x => x.theme).ThenBy(x => x.order))
                {
                    if (d.site.need.Any(n => (n.Mask & ~AttrTestKit.Unsafe) == TerrainKind.None)) { t.Note(d.defName + ": needs terrain the kit does not paint; its theme suite covers it"); continue; }
                    var ticks0 = d.visit.ticks; bool req0 = d.staff?.required ?? false;
                    AttrPlot plot = null;
                    var site = AttrTestKit.BuildSite(t, d, out plot);
                    try
                    {
                        if (site == null) { t.Check(false, d.defName + ": no site could be built"); continue; }
                        d.visit.ticks = new IntRange(400, 400);
                        if (d.staff != null) d.staff.required = false;
                        site.Comp.openHour = 0; site.Comp.closeHour = 24;   // themes with opening hours (Snow, Heat, Shore) must not make this suite depend on the time of day
                        bool open = AttractionCatalog.OpenNow(site, out string why);
                        var c = AttrTestKit.Colonist(t, plot);
                        var run = new AttrVisitRun();
                        if (open && c != null) foreach (var x in AttrTestKit.Visit(site, c, run, 4000)) yield return x;
                        t.Check(open && run.Settled && run.Outcome.Full, $"{d.defName}: a {d.visit.mode} visit on a painted site " + (open ? (run.Settled ? (run.Outcome.Full ? "done" : "ended early: " + run.Outcome.Reason) : "never settled (job " + (run.Job == null ? "not made" : "started " + run.Started) + ")") : "closed: " + why));
                    }
                    finally
                    {
                        d.visit.ticks = ticks0; if (d.staff != null) d.staff.required = req0;
                        plot?.Clear();
                    }
                    yield return 5;
                }
            }
            finally { AttrTestKit.Restore(kept); st.End(); }
        }
    }


    /// <summary>Review fixes, terrain side: sandstone is rock and no beach, natural caves only (not mined rooms), a condition on several kinds
    /// counts the union of the cells and a not-kind subtracts exactly.</summary>
    public sealed class AttrFixTerrainSuite : HearthTestSuite
    {
        public override string Name => "attr.fixterrain";
        public override ModuleId Module => ModuleId.Attractions;
        public override int MaxTicks => 6000;

        public override IEnumerable<int> Run(TestContext t)
        {
            var map = t.Map; AttrPlot plot = null;
            try
            {
                // ---- 1. sandstone is rock ----
                foreach (var n in new[] { "Sandstone_Rough", "Sandstone_RoughHewn", "Sandstone_Smooth", "TileSandstone", "FlagstoneSandstone" })
                {
                    var d = DefDatabase<TerrainDef>.GetNamedSilentFail(n);
                    if (d == null) { t.Note(n + " not in this game"); continue; }
                    t.Check((TerrainClassifier.Of(d) & TerrainKind.Sand) == 0, n + " is not sand: " + TerrainClassifier.Of(d));
                }
                var sr = DefDatabase<TerrainDef>.GetNamedSilentFail("Sandstone_Rough");
                if (sr != null) t.Check((TerrainClassifier.Of(sr) & TerrainKind.Rock) != 0, "Sandstone_Rough is rock");
                t.Check((TerrainClassifier.Classify(new TerrainDef { defName = "RedSand_Test" }, null, null, null) & TerrainKind.Sand) != 0, "a modded 'RedSand' is sand");
                t.Check((TerrainClassifier.Classify(new TerrainDef { defName = "Sandstone_Test" }, null, null, null) & TerrainKind.Sand) == 0, "a modded 'Sandstone_' is not sand");

                plot = AttrTestKit.Plot(t, 6);
                var water = DefDatabase<TerrainDef>.GetNamedSilentFail("WaterShallow"); var sandstone = sr ?? DefDatabase<TerrainDef>.GetNamedSilentFail("Sandstone_Smooth");
                var sand = DefDatabase<TerrainDef>.GetNamedSilentFail("Sand");
                if (plot != null && water != null && sandstone != null)
                {
                    var soil = DefDatabase<TerrainDef>.GetNamedSilentFail("Soil");
                    foreach (var c in plot.WaterSide.Take(30)) plot.Paint(c, water);
                    foreach (var c in plot.LandSide.Take(30)) plot.Paint(c, soil ?? sandstone);   // neutral ground first: the map's own sand there must not count
                    MapTraits.MarkDirty(map); int b0 = MapTraits.ScanOf(map).Beach;
                    foreach (var c in plot.LandSide.Take(30)) plot.Paint(c, sandstone);
                    MapTraits.MarkDirty(map); int b1 = MapTraits.ScanOf(map).Beach;
                    t.Check(b1 == b0, $"sandstone next to a pond is no beach: {b0} → {b1}");
                    if (sand != null)
                    {
                        foreach (var c in plot.LandSide.Take(30)) plot.Paint(c, sand);
                        MapTraits.MarkDirty(map); int b2 = MapTraits.ScanOf(map).Beach;
                        t.Check(b2 > b1, $"control: real sand next to it is a beach: {b1} → {b2}");
                    }
                }
                plot?.Clear(); plot = null;
                yield return 1;

                // ---- 2. natural caves only ----
                plot = AttrTestKit.Plot(t, 6);
                if (plot != null)
                {
                    var thick = RoofDefOf.RoofRockThick;
                    MapTraits.MarkDirty(map); int c0 = MapTraits.ScanOf(map).CaveCells;
                    foreach (var c in plot.Rect.Cells) { if (!plot.OldRoof.ContainsKey(c)) plot.OldRoof[c] = map.roofGrid.RoofAt(c); map.roofGrid.SetRoof(c, thick); }
                    MapTraits.MarkDirty(map); int c1 = MapTraits.ScanOf(map).CaveCells;
                    int open = ExpectedCaves(map, plot.Rect);
                    t.Check(c1 - c0 == open && open > 0, $"walkable cells under a thick roof count: {c1 - c0} (expected {open})");
                    var wall = AttrTestKit.Spawn(plot, ThingDefOf.Wall, plot.Center, Rot4.North);
                    MapTraits.MarkDirty(map); int c2 = MapTraits.ScanOf(map).CaveCells;
                    int open2 = ExpectedCaves(map, plot.Rect);
                    t.Check(wall != null && c2 - c0 == open2 && open2 < open, $"cells around the colony's wall do not count (mined rooms are no caves): {c2 - c0} (expected {open2}, was {open})");
                    plot.Clear(); plot = null;
                }
                yield return 1;

                // ---- 3. several kinds count the union ----
                var cond = new TraitCondition { counter = TraitCounter.Terrain, kinds = TerrainKind.Marsh | TerrainKind.Mud };
                var fake = new MapScan();
                fake.Combos[(int)TerrainKind.Marsh] = 150; fake.Combos[(int)TerrainKind.Mud] = 150;
                t.Check(MapTraits.Value(null, fake, cond) == 300f, "150 marsh + 150 mud = 300 cells, not the larger kind: " + MapTraits.Value(null, fake, cond));
                fake.Combos[(int)(TerrainKind.Marsh | TerrainKind.Mud)] = 50;
                t.Check(MapTraits.Value(null, fake, cond) == 350f, "a cell with both kinds counts once: " + MapTraits.Value(null, fake, cond));
                var sandIce = new MapScan();
                sandIce.Combos[(int)TerrainKind.Sand] = 100; sandIce.Combos[(int)(TerrainKind.Sand | TerrainKind.Ice)] = 40;
                t.Check(MapTraits.Value(null, sandIce, new TraitCondition { counter = TraitCounter.Terrain, kinds = TerrainKind.Sand, notKinds = TerrainKind.Ice }) == 100f, "sand but not ice: exactly the sand cells without ice");
                t.Check(MapTraits.Value(null, sandIce, new TraitCondition { counter = TraitCounter.Terrain, kinds = TerrainKind.Sand | TerrainKind.Ice }) == 140f, "sand or ice: 140");
                var real = MapTraits.ScanOf(map);
                foreach (var mask in new[] { TerrainKind.Water | TerrainKind.Sand, TerrainKind.Marsh | TerrainKind.Mud | TerrainKind.Soil, TerrainKind.Rock | TerrainKind.Gravel })
                {
                    int direct = DirectUnion(map, mask, TerrainKind.None);
                    float v = MapTraits.Value(map, real, new TraitCondition { counter = TraitCounter.Terrain, kinds = mask });
                    t.Check(Math.Abs(v - direct) < 0.5f, $"{mask}: scan says {v}, a direct count of the map {direct}");
                }
                int dn = DirectUnion(map, TerrainKind.Soil | TerrainKind.Rock, TerrainKind.Water);
                t.Check(Math.Abs(MapTraits.Value(map, real, new TraitCondition { counter = TraitCounter.Terrain, kinds = TerrainKind.Soil | TerrainKind.Rock, notKinds = TerrainKind.Water }) - dn) < 0.5f, "soil or rock but not water, exact: " + dn);
            }
            finally { plot?.Clear(); }
            yield return 1;
        }

        /// <summary>The scan's own rule for caves: walkable, thick roof, further than <see cref="MapTraits.ClaimRadius"/> from a colony building. Inside <paramref name="rect"/> only.</summary>
        static int ExpectedCaves(Map map, CellRect rect)
        {
            var near = new HashSet<IntVec3>();
            foreach (var b in map.listerBuildings.allBuildingsColonist)
                foreach (var c in GenAdj.OccupiedRect(b.Position, b.Rotation, b.def.size).ExpandedBy(MapTraits.ClaimRadius).ClipInsideMap(map)) near.Add(c);
            int n = 0;
            foreach (var c in rect.Cells) { var r = map.roofGrid.RoofAt(c); if (r != null && r.isThickRoof && c.Walkable(map) && !near.Contains(c)) n++; }
            return n;
        }

        static int DirectUnion(Map map, TerrainKind any, TerrainKind none)
        {
            int n = 0; var tg = map.terrainGrid;
            for (int i = 0; i < map.cellIndices.NumGridCells; i++)
            {
                var tr = tg.TerrainAt(i);
                if (tr != null && !tr.natural) { var u = tg.UnderTerrainAt(i); if (u != null) tr = u; }
                var k = TerrainClassifier.Of(tr);
                if ((k & any) != 0 && (k & none) == 0) n++;
            }
            return n;
        }
    }

    /// <summary>Review fixes, visit side: the refund follows the end of the visit (a destroyed core, not only flags the driver set; a guest who
    /// leaves or flees is owed nothing), a swim cut short by danger after the half still counts, no swim is offered or charged with danger
    /// about, visits are counted when settled (not at arrival), the def's joy kind is used.</summary>
    public sealed class AttrFixVisitSuite : HearthTestSuite
    {
        public override string Name => "attr.fixvisit";
        public override ModuleId Module => ModuleId.Attractions;
        public override int MaxTicks => 60000;

        public override IEnumerable<int> Run(TestContext t) => GuestTestKit.WithoutGuestBrain(Wrapped(t));

        IEnumerable<int> Wrapped(TestContext t)
        {
            var st = UnlockTestState.Begin();
            var kept = AttrTestKit.Quiet();
            var plots = new List<AttrPlot>(); var extra = new List<Thing>(); var restore = new List<Action>();
            try { foreach (var x in Body(t, plots, extra, restore)) yield return x; }
            finally
            {
                foreach (var th in extra) if (th != null && !th.Destroyed) th.Destroy();
                foreach (var r in restore) r();
                foreach (var p in plots) p.Clear();
                AttrTestKit.Restore(kept);
                st.End();
            }
        }

        /// <summary>A price of at least 12 silver, so that half of it in whole silver is something.</summary>
        static void Pricey(AttractionSiteRef s) { var p = AttractionCatalog.VisitPrice(s); if (p.Silver > 0 && p.Silver < 12) s.Comp.priceFactor = (float)Math.Ceiling(12.0 / p.Silver); }

        IEnumerable<int> Body(TestContext t, List<AttrPlot> plots, List<Thing> extra, List<Action> restore)
        {
            var map = t.Map; var data = AttractionsData.Instance;
            AttrTestKit.UnlockAll();
            var overlook = AttrTestKit.Def("HH_Attr_Overlook"); var swim = AttrTestKit.Def("HH_Attr_SwimArea");
            string id = overlook.ActivityId; string memo = "Attraction: " + overlook.label, back = "Attraction refund: " + overlook.label;
            long sum0 = Ledger.Current.SumAll();

            // ---- 4 + 9. the core is destroyed during a paid visit: half back, not counted ----
            var site = AttrTestKit.BuildSite(t, overlook, out var plot); if (plot != null) plots.Add(plot);
            if (site == null) { t.Check(false, "overlook site"); yield break; }
            Pricey(site);
            var g = AttrTestKit.Guest(t, plot); var gi = g == null ? null : GuestApi.Info(g);
            if (g == null || gi == null) { t.Check(false, "a guest"); yield break; }
            var price = AttractionCatalog.VisitPrice(site);
            var paid0 = AttrTestKit.Posted(memo); var back0 = AttrTestKit.Posted(back);
            int v0 = data.Visits(id); var rev0 = data.Revenue(id); float cnt0 = UnlockLedger.Get("attractionVisits"); float sat0 = gi.Satisfaction;
            bool killed = false; bool notCountedYet = false; var revAtArrival = Money.Zero;
            var run = new AttrVisitRun();
            foreach (var x in AttrTestKit.Visit(site, g, run, 4000, r =>
            {
                if (killed || !site.Comp.VisitorsNow.Contains(g)) return;
                killed = true;
                notCountedYet = data.Visits(id) == v0; revAtArrival = data.Revenue(id) - rev0;
                site.Core.Destroy();
            })) yield return x;
            var paid = AttrTestKit.Posted(memo) - paid0; var refund = AttrTestKit.Posted(back) - back0;
            t.Check(killed && notCountedYet, "the visit is not counted on arrival (only the takings are): visits " + data.Visits(id) + ", takings " + revAtArrival.ToStringShort());
            t.Check(run.Settled && !run.Outcome.Full && run.Outcome.Refunded && run.Outcome.End != JobCondition.Succeeded, $"core destroyed during the visit: settled {run.Settled}, full {run.Outcome.Full}, refunded {run.Outcome.Refunded}, end {run.Outcome.End}, reason {run.Outcome.Reason}");
            t.Check(paid.Micro > 0 && Math.Abs(refund.Micro) == Money.FromSilver(Math.Floor(paid.Silver * 0.5)).Micro && Math.Abs(refund.Micro) > 0, $"paid {paid.ToStringShort()}, half back in whole silver {refund.ToStringShort()}");
            t.Check(data.Visits(id) == v0 && data.Revenue(id) == rev0 + price - new Money(Math.Abs(refund.Micro)), $"a refunded visit is no visit: visits {v0} → {data.Visits(id)}, takings {rev0.ToStringShort()} → {data.Revenue(id).ToStringShort()}");
            t.Check(UnlockLedger.Get("attractionVisits") == cnt0 && gi.Satisfaction <= sat0 + 1e-6f && !data.OnCooldown(g, id, AttrSettings.CooldownTicks), "no unlock counter, no satisfaction, no cooldown for it");
            t.Check(Ledger.Current.SumAll() == sum0, "ledger still balanced");

            // ---- 4. a guest who leaves or flees of their own will is owed nothing ----
            var site2 = AttrTestKit.BuildSite(t, overlook, out var plot2); if (plot2 != null) plots.Add(plot2);
            if (site2 != null)
            {
                Pricey(site2);
                var g2 = AttrTestKit.Guest(t, plot2);
                t.Check(g2 != null && !JobDriver_AttractionVisit.LeftByChoice(g2), "a guest standing about has not left by choice");
                if (g2 != null)
                {
                    var paid2 = AttrTestKit.Posted(memo); var back2 = AttrTestKit.Posted(back); int v2 = data.Visits(id);
                    bool broke = false, tried = false;
                    run = new AttrVisitRun();
                    foreach (var x in AttrTestKit.Visit(site2, g2, run, 3000, r =>
                    {
                        if (tried || !site2.Comp.VisitorsNow.Contains(g2)) return;
                        tried = true;
                        foreach (var ms in new[] { MentalStateDefOf.PanicFlee, MentalStateDefOf.Wander_Sad, MentalStateDefOf.Wander_Psychotic })
                            if (ms != null && g2.mindState.mentalStateHandler.TryStartMentalState(ms)) { broke = true; break; }
                        if (broke && g2.CurJob != null && g2.CurJob.def == AttrDefs.Visit) g2.jobs.EndCurrentJob(JobCondition.InterruptForced);
                    })) yield return x;
                    if (!broke) t.Note("could not start a mental state on the guest; the flee case is covered by LeftByChoice only");
                    else
                    {
                        t.Check(run.Settled && !run.Outcome.Full && !run.Outcome.Refunded, $"a guest in a mental break: settled {run.Settled}, full {run.Outcome.Full}, refunded {run.Outcome.Refunded}");
                        t.Check((AttrTestKit.Posted(back) - back2).Micro == 0 && (AttrTestKit.Posted(memo) - paid2).Micro != 0 && data.Visits(id) == v2, "the money stays, nothing came back, no visit counted");
                    }
                    g2.mindState.mentalStateHandler.Reset();
                }
            }

            // ---- 10. the def's joy kind ----
            var kind = DefDatabase<JoyKindDef>.AllDefsListForReading.FirstOrDefault(k => k != AttrDefs.Joy);
            var site3 = AttrTestKit.BuildSite(t, overlook, out var plot3); if (plot3 != null) plots.Add(plot3);
            if (site3 != null && kind != null)
            {
                var jk0 = overlook.visit.joyKind; restore.Add(() => overlook.visit.joyKind = jk0);
                overlook.visit.joyKind = kind;
                var col = AttrTestKit.Colonist(t, plot3);
                if (col?.needs?.joy != null)
                {
                    float j0 = col.needs.joy.CurLevel;
                    run = new AttrVisitRun();
                    foreach (var x in AttrTestKit.Visit(site3, col, run, 5000)) yield return x;
                    t.Check(run.Settled && col.needs.joy.CurLevel > j0 + 0.01f, $"a colonist gains joy of the def's kind {kind.defName}: {j0:0.00} → {col.needs.joy.CurLevel:0.00}, settled {run.Settled}, full {run.Outcome.Full}");
                }
                overlook.visit.joyKind = jk0;
            }

            if (swim == null) { t.Note("no swim area def"); yield break; }
            var sw = AttrTestKit.BuildSite(t, swim, out var wplot); if (wplot != null) plots.Add(wplot);
            if (sw == null || sw.Comp.SwimCells.Count == 0) { t.Note("no swim site could be built"); yield break; }
            var tk0 = swim.visit.ticks; bool req0 = swim.staff?.required ?? false;
            restore.Add(() => { swim.visit.ticks = tk0; if (swim.staff != null) swim.staff.required = req0; });
            swim.visit.ticks = new IntRange(1500, 1500); if (swim.staff != null) swim.staff.required = false;
            Pricey(sw);
            string smemo = "Attraction: " + swim.label, sback = "Attraction refund: " + swim.label; string sid = swim.ActivityId;

            // ---- 5. a swim cut short by danger after the half is a partial success ----
            var g3 = AttrTestKit.Guest(t, wplot); var gi3 = g3 == null ? null : GuestApi.Info(g3);
            if (g3 != null && gi3 != null)
            {
                var sp0 = AttrTestKit.Posted(smemo); var sb0 = AttrTestKit.Posted(sback); int sv0 = data.Visits(sid); float sc0 = UnlockLedger.Get("attractionVisits"); float ss0 = gi3.Satisfaction;
                Pawn hostile = null; float atDanger = 0f;
                run = new AttrVisitRun();
                foreach (var x in AttrTestKit.Visit(sw, g3, run, 9000, r =>
                {
                    var drv = g3.jobs?.curDriver as JobDriver_AttractionVisit;
                    if (hostile == null && drv != null && drv.Progress >= 0.7f && AttrPatches.SwimmingNow.Contains(g3)) { atDanger = drv.Progress; hostile = AttrVisitSuite.SpawnDanger(map, g3.Position); if (hostile != null) extra.Add(hostile); }
                })) yield return x;
                if (hostile == null) t.Note("no danger could be spawned for the late-abort swim");
                else
                {
                    t.Check(run.Settled && run.Outcome.Full && !run.Outcome.Refunded && !run.Outcome.Reason.NullOrEmpty(), $"swim cut short by danger at {atDanger:0.00}: counts as done: full {run.Outcome.Full}, refunded {run.Outcome.Refunded}, reason '{run.Outcome.Reason}'");
                    t.Check((AttrTestKit.Posted(smemo) - sp0).Micro != 0 && (AttrTestKit.Posted(sback) - sb0).Micro == 0, "the money stays, no refund");
                    t.Check(data.Visits(sid) == sv0 + 1 && UnlockLedger.Get("attractionVisits") == sc0 + 1f && gi3.Satisfaction > ss0 && data.OnCooldown(g3, sid, AttrSettings.CooldownTicks), $"visit counted once, unlock counter +1, satisfaction {ss0:0.000} → {gi3.Satisfaction:0.000}, cooldown set");
                    t.Check(!AttrPatches.SwimmingNow.Contains(g3), "swim flag cleared");
                    if (!hostile.Destroyed) hostile.Destroy();
                    yield return 5;
                }
            }

            // ---- 6. with danger about: not offered, not charged ----
            var g4 = AttrTestKit.Guest(t, wplot); var gi4 = g4 == null ? null : GuestApi.Info(g4);
            var sact = AttractionActivities.Of(swim);
            HSettings.Set(AttrSettings.CooldownHours, 0f);   // the same visitor may be the one who just swam (restored with the quiet settings)
            if (g4 != null && gi4 != null && sact != null)
            {
                float d0 = sact.Desire(g4, gi4);
                var h2 = AttrVisitSuite.SpawnDanger(map, g4.Position); if (h2 != null) extra.Add(h2);
                if (d0 <= 0f || h2 == null)
                {
                    bool open = AttractionCatalog.OpenNow(sw, out string ow);
                    t.Note($"swim desire {d0:0.00} / danger {h2?.LabelShort}: the offer check needs both (open {open} {ow}, room {AttractionCatalog.HasRoom(sw, g4)}, budget {GuestApi.Budget(g4).ToStringShort()} vs {AttractionCatalog.VisitPrice(sw).ToStringShort()}, cooldown {data.OnCooldown(g4, sid, AttrSettings.CooldownTicks)}, may use {sw.Comp.guestsMayUse}, danger {JobDriver_AttractionVisit.SwimDanger(g4, out string dw)} {dw})");
                }
                else
                {
                    t.Check(JobDriver_AttractionVisit.SwimDanger(g4, out string dwhy), "danger is there: " + dwhy);
                    t.Check(sact.Desire(g4, gi4) == 0f && sact.TryGiveJob(g4, gi4) == null, "no swim is offered with danger about");
                    var sp1 = AttrTestKit.Posted(smemo); var sr1 = data.Revenue(sid); int sv1 = data.Visits(sid);
                    run = new AttrVisitRun();   // sent anyway (a colonist's order, an old job): refused on arrival, nothing charged
                    foreach (var x in AttrTestKit.Visit(sw, g4, run, 4000)) yield return x;
                    t.Check(run.Settled && !run.Outcome.Full && !run.Outcome.Refunded && !run.Outcome.Reason.NullOrEmpty(), $"sent to swim anyway: turned back on arrival: full {run.Outcome.Full}, reason '{run.Outcome.Reason}'");
                    t.Check((AttrTestKit.Posted(smemo) - sp1).Micro == 0 && data.Revenue(sid) == sr1 && data.Visits(sid) == sv1, "nothing charged, nothing counted");
                    if (!h2.Destroyed) h2.Destroy();
                    yield return 5;
                    t.Check(sact.Desire(g4, gi4) > 0f, "danger gone: the swim is offered again");
                }
            }
            yield return 1;
        }
    }

    /// <summary>For the save/load scenario (saveload.build): an overlook with changed settings on the map, so the roundtrip and the raw removal
    /// meet a core with CompAttraction and the module's game component.</summary>
    public static class AttrSaveKit
    {
        public static void Build(TestContext t)
        {
            var map = t.Map; var d = AttrTestKit.Def("HH_Attr_Overlook");
            if (d?.Core == null) { t.Note("no overlook def"); return; }
            if (!TestCells.TryFindFreeRect(map, 4, 4, out var rect)) { t.Note("no free 4x4 patch for the overlook"); return; }
            var th = ThingMaker.MakeThing(d.Core, d.Core.MadeFromStuff ? GenStuff.DefaultStuffFor(d.Core) : null);
            th.SetFactionDirect(Faction.OfPlayer);
            GenSpawn.Spawn(th, rect.CenterCell, map, Rot4.North);
            var comp = th.TryGetComp<CompAttraction>();
            if (comp != null) { comp.priceFactor = 1.25f; comp.openHour = 6; comp.closeHour = 22; }
            AttractionsData.Instance?.Record(d.ActivityId, Money.FromSilver(3), true);
            t.Check(comp != null, "an overlook with its comp stands in the saved game");
        }
    }

    /// <summary>The verified defects of the final 1.4.0 review for the attraction engine: stale site (2), roofed room cells and the allowed area (3), the chunked scan (4).</summary>
    public sealed class AttrFinalSuite : HearthTestSuite
    {
        public override string Name => "attr.final";
        public override ModuleId Module => ModuleId.Attractions;
        public override int MaxTicks => 4000;

        public override IEnumerable<int> Run(TestContext t) => Body(t);

        IEnumerable<int> Body(TestContext t)
        {
            var kept = AttrTestKit.Quiet(); var st = UnlockTestState.Begin();
            var map = t.Map; AttrPlot plot = null; var extra = new List<Thing>(); Area_Allowed area = null; Pawn col = null; IntVec3 oldPos = IntVec3.Invalid;
            try
            {
                AttrTestKit.UnlockAll();

                // ---- page polish: the trait label is shown once, an empty evidence leaves no dangling colon, silver without .00
                t.Check(AttractionsPage.EvidenceLine("Coast", "coast map feature") == "Coast (map feature)", "label repeated by the evidence: " + AttractionsPage.EvidenceLine("Coast", "coast map feature"));
                t.Check(AttractionsPage.EvidenceLine("Forest", "temperate forest biome") == "Forest: temperate forest biome", "evidence with its own words: " + AttractionsPage.EvidenceLine("Forest", "temperate forest biome"));
                t.Check(AttractionsPage.EvidenceLine("Cold-water swimming", "") == "Cold-water swimming" && AttractionsPage.EvidenceLine("X", null) == "X", "no evidence: the bare label, no colon");
                t.Check(Hearth.Shell.UiStyle.SilverNice(Money.FromSilver(10)) == "10" && Hearth.Shell.UiStyle.SilverNice(Money.FromSilver(0)) == "0" && Hearth.Shell.UiStyle.SilverNice(Money.FromSilver(10.5)) == "10.50", "whole silver has no .00");

                // ---- attrengine-2: a seat built next to a Sit attraction opens it within a couple of seconds, not after 2500 ticks
                var fire = AttrTestKit.Def("HH_Attr_FireRing");
                var site = fire == null ? null : AttrTestKit.BuildSiteOnce(t, fire, out plot, true, false);
                if (site == null) t.Note("no fire ring site");
                else
                {
                    bool closed = !site.Comp.SiteOk;
                    t.Check(closed && (site.Comp.SiteProblem ?? "").Length > 0, "a fire ring without a seat is closed: " + site.Comp.SiteProblem);
                    var bench = fire.AddOns.FirstOrDefault(a => a.building != null && a.building.isSittable);
                    var cell = bench == null ? IntVec3.Invalid : AttrTestKit.SpotFor(plot, bench, Rot4.North);
                    if (closed && cell.IsValid)
                    {
                        AttrTestKit.Spawn(plot, bench, cell, Rot4.North);
                        yield return 150;   // stale marker: looked at again after at most 120 ticks (the old cache: 2500)
                        t.Check(site.Comp.SiteOk && site.Comp.Seats.Count >= 1, "the seat built nearby opened the site within 150 ticks (seats " + site.Comp.Seats.Count + ", " + site.Comp.SiteProblem + ")");
                        extra.Add(null);
                        // and when it goes away it closes again
                        var th = plot.Things.LastOrDefault(x => x != null && x.def == bench);
                        if (th != null && !th.Destroyed) { th.Destroy(); yield return 150; t.Check(!site.Comp.SiteOk, "the seat removed: closed again within 150 ticks"); }
                    }
                    else t.Note("fire ring: site was already open or no bench spot (" + closed + ", " + cell + ")");
                }
                plot?.Clear(); plot = null;

                // ---- attrengine-3: land cells inside a roofed room that is not the core's are no spots; the allowed area is respected
                var look = AttrTestKit.Def("HH_Attr_Overlook");
                var osite = look == null ? null : AttrTestKit.BuildSiteOnce(t, look, out plot, true, true);
                if (osite == null) t.Note("no overlook site");
                else
                {
                    var c0 = osite.Core.Position;
                    var ring = new CellRect(c0.x + 2, c0.z - 2, 5, 5);
                    var inner = ring.ContractedBy(1);
                    bool free = ring.Cells.All(c => c.InBounds(map) && c.Standable(map) && c.GetEdifice(map) == null);
                    if (!free) t.Note("overlook: no free ring for the test room");
                    else
                    {
                        foreach (var c in ring.EdgeCells) { var w = GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.WoodLog), c, map); extra.Add(w); }
                        foreach (var c in ring) map.roofGrid.SetRoof(c, RoofDefOf.RoofConstructed);
                        map.regionAndRoomUpdater.RebuildAllRegionsAndRooms();
                        osite.Comp.MarkSiteDirty();
                        int inside = osite.Comp.LandCells.Count(c => inner.Contains(c)), roofedAny = osite.Comp.LandCells.Count(c => c.Roofed(map));
                        t.Check(inside == 0 && roofedAny == 0, $"no land cell inside the roofed room next to the overlook ({inside} inside, {roofedAny} roofed of {osite.Comp.LandCells.Count})");
                        t.Check(osite.Comp.LandCells.Count > 0, "the overlook still has open ground");
                        foreach (var c in ring) map.roofGrid.SetRoof(c, null);
                    }
                    // the allowed area: a restricted colonist is never sent to a cell outside it
                    osite.Comp.MarkSiteDirty();
                    col = AttrTestKit.Colonist(t, plot);
                    var cells = osite.Comp.LandCells;
                    if (col != null && cells.Count > 3 && map.areaManager.TryMakeNewAllowed(out area))
                    {
                        var only = cells.First(c => c.DistanceTo(osite.Core.Position) > 2f);
                        area.Clear(); area[only] = true;
                        col.playerSettings.AreaRestrictionInPawnCurrentMap = area;
                        var job = AttractionActivity.MakeJob(osite, col);
                        t.Check(job != null && job.targetB.Cell == only, $"a restricted colonist is sent to the one cell of its area ({job?.targetB.Cell} vs {only})");
                        area.Clear(); area[osite.Core.Position + new IntVec3(0, 0, 14)] = true;   // far outside
                        var job2 = AttractionActivity.MakeJob(osite, col);
                        t.Check(job2 == null, "and to no spot when its area holds none of the site's cells");
                    }
                    else t.Note("no colonist or area for the allowed-area check");
                }

                // ---- attrengine-4: the scan in chunks gives the same numbers as the synchronous one, and the beach and plant passes are chunks of their own
                var sync = MapTraits.SyncScanForTests(map);
                var chunked = MapTraits.ChunkedScanForTests(map, out int steps);
                t.Check(sync.Beach == chunked.Beach && sync.Trees == chunked.Trees && sync.CaveCells == chunked.CaveCells && sync.ThickRoof == chunked.ThickRoof, $"chunked scan = synchronous scan (beach {chunked.Beach}, trees {chunked.Trees}, caves {chunked.CaveCells})");
                int rowSteps = (map.Size.z + MapTraits.RowsPerStep - 1) / MapTraits.RowsPerStep;
                t.Check(steps >= 2 * rowSteps, $"the beach pass takes its own chunks: {steps} steps for {rowSteps} terrain steps");
            }
            finally
            {
                foreach (var e in extra) if (e != null && !e.Destroyed) e.Destroy();
                if (col?.playerSettings != null) col.playerSettings.AreaRestrictionInPawnCurrentMap = null;   // the colonist is shared with the other suites
                area?.Delete();
                plot?.Clear();
                map.regionAndRoomUpdater.RebuildAllRegionsAndRooms();
                AttrTestKit.Restore(kept); st.End();
            }
        }
    }
}
#endif
