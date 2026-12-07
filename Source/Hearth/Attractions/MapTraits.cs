// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace Hearth.Attractions
{
    /// <summary>What a terrain is for the attractions (several flags at once: shallow ocean = Water | Ocean | SwimSafe).</summary>
    [Flags]
    public enum TerrainKind
    {
        None = 0,
        Lava = 1 << 0,
        Volcanic = 1 << 1,
        HotSpring = 1 << 2,
        Water = 1 << 3,
        SwimSafe = 1 << 4,
        Ocean = 1 << 5,
        River = 1 << 6,
        StillFresh = 1 << 7,
        Marsh = 1 << 8,
        Ice = 1 << 9,
        Sand = 1 << 10,
        Rock = 1 << 11,
        Soil = 1 << 12,
        Mud = 1 << 13,
        Gravel = 1 << 14,
        Glow = 1 << 15,
        DeepWater = 1 << 16,
        Toxic = 1 << 17,
    }

    public static class TerrainKinds
    {
        public static readonly TerrainKind[] Bits = ((TerrainKind[])Enum.GetValues(typeof(TerrainKind))).Where(k => k != TerrainKind.None).ToArray();
        public static IEnumerable<TerrainKind> Split(TerrainKind k) { foreach (var b in Bits) if ((k & b) != 0) yield return b; }
        public static TerrainKind Of(IEnumerable<TerrainKind> list) { var k = TerrainKind.None; if (list != null) foreach (var x in list) k |= x; return k; }
        public static int BitIndex(TerrainKind k) { int v = (int)k, i = 0; while (v > 1) { v >>= 1; i++; } return i; }
        public static string Label(TerrainKind k) => ("HH.Attr.Kind." + k).TranslateOr(GenText.SplitCamelCase(k.ToString()).ToLowerInvariant());
    }

    /// <summary>
    /// Patchable classifier rules (PLAN §6.4): forced kinds for terrains of other mods, terrains that are never swimmable, and keyword rules
    /// for names. Several defs merge (a compatibility patch adds its own). Terrain names are strings, so rules for absent mods cost nothing.
    /// </summary>
    public class TerrainRulesDef : Def
    {
        public List<TerrainForce> force = new List<TerrainForce>();
        /// <summary>Water that is never swim-safe (tar, slime, acid …).</summary>
        public List<string> denySwim = new List<string>();
        /// <summary>Name keywords (defName, case-insensitive) that add kinds when the tags say nothing (modded biomes without tags).</summary>
        public List<TerrainForce> keywords = new List<TerrainForce>();
    }

    public class TerrainForce
    {
        /// <summary>defName (force) or keyword (keywords).</summary>
        public string terrain;
        /// <summary>Flags, written as &lt;li&gt; items in XML (a List of a [Flags] enum does not load: each item is read as a flag list).</summary>
        public TerrainKind kinds;
    }

    /// <summary>
    /// Terrain → kinds, built once from the defs (tags and properties first, rules for modded terrain, names last). Lava and "not swimmable"
    /// are decided before water: lava is never water, toxic/marsh/deep water is never swim-safe.
    /// </summary>
    public static class TerrainClassifier
    {
        static TerrainKind[] byIndex = new TerrainKind[0];
        public static int Built => byIndex.Length;

        public static void Build()
        {
            var all = DefDatabase<TerrainDef>.AllDefsListForReading;
            int max = 0; foreach (var t in all) max = Math.Max(max, t.index + 1);
            byIndex = new TerrainKind[max];
            var force = new Dictionary<string, TerrainKind>(StringComparer.OrdinalIgnoreCase);
            var deny = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var words = new List<(string w, TerrainKind k)>();
            foreach (var r in DefDatabase<TerrainRulesDef>.AllDefsListForReading)
            {
                if (r.force != null) foreach (var f in r.force) if (!f.terrain.NullOrEmpty()) force[f.terrain] = (force.TryGetValue(f.terrain, out var o) ? o : TerrainKind.None) | f.kinds;
                if (r.denySwim != null) foreach (var d in r.denySwim) if (!d.NullOrEmpty()) deny.Add(d);
                if (r.keywords != null) foreach (var f in r.keywords) if (!f.terrain.NullOrEmpty()) words.Add((f.terrain.ToLowerInvariant(), f.kinds));
            }
            int water = 0, lava = 0;
            foreach (var t in all)
            {
                var k = Classify(t, force, deny, words);
                byIndex[t.index] = k;
                if ((k & TerrainKind.Water) != 0) water++;
                if ((k & TerrainKind.Lava) != 0) lava++;
            }
            HLog.Info("Attractions", $"Terrain classifier: {all.Count} terrains, {water} water, {lava} lava");
        }

        public static TerrainKind Of(TerrainDef t)
        {
            if (t == null) return TerrainKind.None;
            if (t.index < byIndex.Length) return byIndex[t.index];
            return Classify(t, null, null, null);
        }

        public static bool Is(TerrainDef t, TerrainKind any) => (Of(t) & any) != 0;

        static bool Tag(TerrainDef t, string tag) => t.tags != null && t.tags.Contains(tag);
        static bool Name(string n, string w) => n.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>Sand by category, tag or a name with "sand" in it; never sandstone (Sandstone_Rough, TileSandstone … are rock).</summary>
        static bool IsSand(TerrainDef t, string n)
        {
            if (t.categoryType == TerrainDef.TerrainCategoryType.Sand || Tag(t, "Sand")) return true;
            if (n.Equals("Sand", StringComparison.OrdinalIgnoreCase) || n.Equals("SoftSand", StringComparison.OrdinalIgnoreCase)) return true;
            return Name(n, "sand") && !Name(n, "stone");
        }

        public static TerrainKind Classify(TerrainDef t, Dictionary<string, TerrainKind> force, HashSet<string> deny, List<(string w, TerrainKind k)> words)
        {
            string n = t.defName ?? "";
            if (force != null && force.TryGetValue(n, out var forced) && forced != TerrainKind.None) return forced;
            var k = TerrainKind.None;
            // ---- lava first: never water, never swimmable ----
            bool lava = Name(n, "lava") && !Name(n, "cooled") || Name(n, "magma");
#if RW16PLUS
            if (t.heatPerTick > 0.05f || t.igniteRadius > 0f || t.burnDamage > 0) lava = true;
#endif
            if (lava) return TerrainKind.Lava;
            if (Name(n, "cooledlava") || Name(n, "volcanic") || Name(n, "basalt") || Name(n, "obsidian")) k |= TerrainKind.Volcanic | TerrainKind.Rock;
            // ---- water ----
            bool isWater = Tag(t, "Water") || Tag(t, "Ocean") || Tag(t, "River") || Tag(t, "WaterMarshy") || Name(n, "water");
            bool hot = Name(n, "hotspring");
#if RW16PLUS
            if (t.heatPerTick > 0f && isWater) hot = true;
#endif
            if (hot) return TerrainKind.HotSpring | TerrainKind.Water;
            bool marsh = Tag(t, "WaterMarshy") || (Name(n, "marsh") && !Name(n, "marshyterrain") && isWater) || n == "Marsh";
            bool flood = Tag(t, "Flood");
            if (isWater || marsh)
            {
                k |= TerrainKind.Water;
                bool toxic = Name(n, "toxic");
#if RW16PLUS
                if (t.toxicBuildupFactor > 0f || t.dangerous || t.waterBodyType == WaterBodyType.Other) toxic = true;
#endif
                if (toxic) k |= TerrainKind.Toxic;
                bool deep = t.passability == Traversability.Impassable;
                if (deep) k |= TerrainKind.DeepWater;
                if (Tag(t, "Ocean") || Name(n, "ocean")) k |= TerrainKind.Ocean;
                else if (Tag(t, "River") || Name(n, "moving")) k |= TerrainKind.River;
                else if (!marsh && !toxic) k |= TerrainKind.StillFresh;
                if (marsh) k |= TerrainKind.Marsh;
                bool denied = deny != null && deny.Contains(n);
                if (!toxic && !marsh && !deep && !flood && !denied) k |= TerrainKind.SwimSafe;
                return k;
            }
            // ---- land ----
            if (Tag(t, "Ice") || (Name(n, "ice") && !Name(n, "price") && !Name(n, "slice"))) k |= TerrainKind.Ice;
            if (IsSand(t, n)) k |= TerrainKind.Sand;
            if (Tag(t, "Mud") || Name(n, "mud")) k |= TerrainKind.Mud;
            if (Name(n, "marshy") || Name(n, "bog")) k |= TerrainKind.Marsh;
            if (Name(n, "gravel")) k |= TerrainKind.Gravel;
            if (Tag(t, "Soil") || t.categoryType == TerrainDef.TerrainCategoryType.Soil) k |= TerrainKind.Soil;
            if (t.categoryType == TerrainDef.TerrainCategoryType.Stone || (t.natural && (Name(n, "_Rough") || Name(n, "_Smooth")))) k |= TerrainKind.Rock;
            if (Name(n, "glow")) k |= TerrainKind.Glow;
            if (words != null) foreach (var w in words) if (n.ToLowerInvariant().Contains(w.w)) k |= w.k;
            return k;
        }
    }

    /// <summary>Counters a trait condition can read (scanned per map; see <see cref="MapScan"/>).</summary>
    public enum TraitCounter
    {
        /// <summary>Cells whose terrain has any of <see cref="TraitCondition.kinds"/>.</summary>
        Terrain,
        /// <summary>Sand cells within 3 cells of swim-safe water.</summary>
        Beach,
        ThickRoof,
        /// <summary>Walkable cells under a thick roof, not next to the colony's buildings (natural caves, not mined rooms).</summary>
        CaveCells,
        Trees,
        WildAnimals,
        /// <summary>Total snow depth of the map (vanilla snowman threshold 200). Dynamic.</summary>
        Snow,
        /// <summary>Twelfths with an average temperature below 0 °C.</summary>
        ColdMonths,
        /// <summary>Twelfths above 15 °C.</summary>
        WarmMonths,
        /// <summary>Twelfths above 25 °C.</summary>
        HotMonths,
        /// <summary>The coldest twelfth's average temperature.</summary>
        MinMonthTemp,
        /// <summary>Animals of the colony standing in vanilla pens. Dynamic.</summary>
        PenAnimals,
        /// <summary>Tile hilliness (0 flat … 4 mountainous, 5 impassable).</summary>
        Hilliness,
        BiomeAnimalDensity,
        BiomePlantDensity,
        /// <summary>Things of <see cref="TraitCondition.things"/> on the map.</summary>
        Things,
    }

    public class TraitCondition
    {
        public TraitCounter counter;
        /// <summary>Flags, written as &lt;li&gt; items in XML (a List of a [Flags] enum does not load: each item is read as a flag list).</summary>
        public TerrainKind kinds;
        /// <summary>Terrain: these kinds must be absent from the counted cells (sand but not ice …).</summary>
        public TerrainKind notKinds;
        public List<string> things = new List<string>();
        public float min = 1f, max = float.MaxValue;
        public TerrainKind Mask => kinds;
        public TerrainKind NotMask => notKinds;
    }

    /// <summary>
    /// A fact about a map that attractions ask for (PLAN §6.4: "Coast", "Ice", "Lava", "Wildlife" …). Holds when one of its sources fits
    /// (biome, tile mutator, landmark, any condition) and all of <see cref="all"/> hold, its <see cref="requires"/> hold and no
    /// <see cref="excludes"/> holds. Evidence ("412 ocean cells", "biome: ice sheet") is shown on the page.
    /// </summary>
    public class MapTraitDef : Def
    {
        public List<TraitCondition> any = new List<TraitCondition>();
        public List<TraitCondition> all = new List<TraitCondition>();
        /// <summary>Holds outright on these biomes (defNames: modded biomes without a dependency).</summary>
        public List<string> biomes = new List<string>();
        /// <summary>1.6+: holds when the tile has a mutator of one of these categories ("Lake", "Caves" …) or one of these mutators.</summary>
        public List<string> mutatorCategories = new List<string>();
        public List<string> mutators = new List<string>();
        /// <summary>1.6+: holds on landmark tiles.</summary>
        public bool landmark;
        /// <summary>World hint: "coast" (CoastDirectionAt), "caves" (HasCaves).</summary>
        public string worldHint;
        public List<MapTraitDef> requires = new List<MapTraitDef>();
        public List<MapTraitDef> excludes = new List<MapTraitDef>();
        /// <summary>Changes during the game (snow on the ground, animals in pens): re-checked every in-game hour instead of daily.</summary>
        public bool dynamic;
        /// <summary>Not shown as a chip (helpers like "NotSpace").</summary>
        public bool hidden;
        public string iconPath;
        public int order = 100;
        /// <summary>Evidence wording, {0} = the number ("{0} ocean cells"). Optional: a generic wording is used without it.</summary>
        public string evidence;
        [Unsaved] Texture2D icon; [Unsaved] bool iconLoaded;

        public Texture2D Icon
        {
            get
            {
                if (!iconLoaded) { iconLoaded = true; icon = iconPath.NullOrEmpty() ? null : ContentFinder<Texture2D>.Get(iconPath, false); }
                return icon;
            }
        }

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (var e in base.ConfigErrors()) yield return e;
            if ((any == null || any.Count == 0) && (all == null || all.Count == 0) && (biomes == null || biomes.Count == 0) && (mutatorCategories == null || mutatorCategories.Count == 0)
                && (mutators == null || mutators.Count == 0) && !landmark && worldHint.NullOrEmpty() && (requires == null || requires.Count == 0))
                yield return "MapTraitDef has no condition at all";
        }
    }

    /// <summary>The scan of one map: terrain counters (chunked, daily) plus world facts. Dynamic counters are read live with a short cache.</summary>
    public sealed class MapScan
    {
        public int MapId;
        public int[] Kinds = new int[32];
        /// <summary>Cells per distinct combination of kinds (key = the flags), so a condition can count the union of kinds and subtract exactly.</summary>
        public readonly Dictionary<int, int> Combos = new Dictionary<int, int>();
        public int Beach, ThickRoof, CaveCells, Trees, Cells;
        public int ColdMonths, WarmMonths, HotMonths; public float MinMonthTemp;
        public readonly Dictionary<ThingDef, int> Things = new Dictionary<ThingDef, int>();
        public int DoneTick = -1;
        public bool Complete;
        // chunked work
        internal int nextRow; internal int[] grid; internal int startedTick;
        /// <summary>Phases after the terrain rows, each in chunks like the rows: 1 = beach rows, 2 = plant count (index into the plant list). 0 = still on the terrain rows.</summary>
        internal int phase, beachRow, plantIdx;
        /// <summary>Cells next to the colony's buildings (mined rooms and tunnels are not natural caves); null once the scan is done.</summary>
        internal bool[] claimed;
        // trait cache
        internal readonly Dictionary<MapTraitDef, TraitResult> results = new Dictionary<MapTraitDef, TraitResult>();
        internal int resultsTick = -99999;
        internal int dynTick = -99999; internal float snow; internal int pens, wild;

        public int Count(TerrainKind k) { int i = TerrainKinds.BitIndex(k); return i < 32 ? Kinds[i] : 0; }
    }

    public struct TraitResult
    {
        public bool Holds;
        /// <summary>0..1 how clearly (count / threshold, capped).</summary>
        public float Strength;
        public string Evidence;
    }

    /// <summary>
    /// Per-map trait cache: <see cref="Has"/>, <see cref="Result"/>, <see cref="Holding"/>. The terrain scan runs once synchronously when a map
    /// is first asked about, then daily in chunks of rows from <see cref="Tick"/> (<see cref="MarkDirty"/> asks for a new one, e.g. after a test changed terrain).
    /// </summary>
    public static class MapTraits
    {
        static readonly Dictionary<int, MapScan> scans = new Dictionary<int, MapScan>();
        static readonly Dictionary<int, MapScan> pending = new Dictionary<int, MapScan>();
        /// <summary>Cells around a colony building that do not count as natural caves.</summary>
        public const int ClaimRadius = 3;
        public const int RescanTicks = 60000, RowsPerStep = 24, DynamicTicks = 2500, PlantsPerStep = 6000;
        static List<MapTraitDef> traits;
        static readonly HashSet<ThingDef> watchedThings = new HashSet<ThingDef>();
        public static int ScansDone { get; private set; }

        public static List<MapTraitDef> All
        {
            get
            {
                if (traits == null)
                {
                    traits = DefDatabase<MapTraitDef>.AllDefsListForReading.OrderBy(t => t.order).ThenBy(t => t.defName).ToList();
                    watchedThings.Clear();
                    foreach (var t in traits) foreach (var c in t.any.Concat(t.all)) if (c.counter == TraitCounter.Things && c.things != null)
                                foreach (var n in c.things) { var d = DefDatabase<ThingDef>.GetNamedSilentFail(n); if (d != null) watchedThings.Add(d); }
                }
                return traits;
            }
        }

        public static void Clear() { scans.Clear(); pending.Clear(); traits = null; }

#if HH_TESTS
        /// <summary>Tests: a scan done in row chunks like the daily one; returns it and the number of steps it took.</summary>
        internal static MapScan ChunkedScanForTests(Map map, out int steps)
        {
            var s = new MapScan { MapId = map.uniqueID };
            Begin(map, s); steps = 1;
            while (!Step(map, s, RowsPerStep)) steps++;
            return s;
        }
        internal static MapScan SyncScanForTests(Map map)
        {
            var s = new MapScan { MapId = map.uniqueID };
            Begin(map, s);
            while (!Step(map, s, int.MaxValue)) { }
            return s;
        }
#endif

        public static void MarkDirty(Map map) { if (map != null) { scans.Remove(map.uniqueID); pending.Remove(map.uniqueID); } }

        /// <summary>The finished scan of a map (synchronous first scan).</summary>
        public static MapScan ScanOf(Map map)
        {
            if (map == null) return null;
            if (scans.TryGetValue(map.uniqueID, out var s)) return s;
            s = new MapScan { MapId = map.uniqueID };
            Begin(map, s);
            while (!Step(map, s, int.MaxValue)) { }
            scans[map.uniqueID] = s;
            return s;
        }

        /// <summary>Daily rescan in row chunks (GameTick, every 10 ticks).</summary>
        public static void Tick()
        {
            if (Find.Maps == null) return;
            int now = Find.TickManager.TicksGame;
            foreach (var map in Find.Maps)
            {
                if (!scans.TryGetValue(map.uniqueID, out var s)) continue;   // never asked about: nothing to refresh
                if (pending.TryGetValue(map.uniqueID, out var p))
                {
                    if (Step(map, p, RowsPerStep)) { scans[map.uniqueID] = p; pending.Remove(map.uniqueID); }
                    return;   // one chunk per call over all maps
                }
                if (now - s.DoneTick >= RescanTicks)
                {
                    p = new MapScan { MapId = map.uniqueID };
                    Begin(map, p); pending[map.uniqueID] = p;
                    return;
                }
            }
            if (scans.Count > Find.Maps.Count + 4)
                foreach (var id in scans.Keys.Where(id => !Find.Maps.Any(m => m.uniqueID == id)).ToList()) { scans.Remove(id); pending.Remove(id); }
        }

        static void Begin(Map map, MapScan s)
        {
            var _ = All;
            s.grid = new int[map.cellIndices.NumGridCells];
            s.claimed = new bool[s.grid.Length];
            try
            {
                foreach (var b in map.listerBuildings.allBuildingsColonist)
                    foreach (var c in GenAdj.OccupiedRect(b.Position, b.Rotation, b.def.size).ExpandedBy(ClaimRadius).ClipInsideMap(map))
                        s.claimed[map.cellIndices.CellToIndex(c)] = true;
            }
            catch (Exception e) { HLog.Once("attr.scan.claimed", LogLevel.Warn, "Attractions", "Could not mark the colony's cells: " + e.Message); }
            s.nextRow = 0; s.phase = 0; s.beachRow = 0; s.plantIdx = 0; s.startedTick = Find.TickManager?.TicksGame ?? 0;
            s.Cells = map.cellIndices.NumGridCells;
            // world facts (cheap)
            s.ColdMonths = s.WarmMonths = s.HotMonths = 0; s.MinMonthTemp = 99f;
            try
            {
                for (int i = 0; i < 12; i++)
                {
                    float temp = GenTemperature.AverageTemperatureAtTileForTwelfth(map.Tile, (Twelfth)i);
                    if (temp < 0f) s.ColdMonths++;
                    if (temp > 15f) s.WarmMonths++;
                    if (temp > 25f) s.HotMonths++;
                    s.MinMonthTemp = Mathf.Min(s.MinMonthTemp, temp);
                }
            }
            catch (Exception e) { HLog.Once("attr.scan.temp", LogLevel.Warn, "Attractions", "Could not read the tile's temperatures: " + e.Message); }
        }

        /// <summary>Scans up to <paramref name="rows"/> rows; true when the scan is complete.</summary>
        static bool Step(Map map, MapScan s, int rows)
        {
            var size = map.Size; var tg = map.terrainGrid; var rg = map.roofGrid; var ci = map.cellIndices;
            int end = rows == int.MaxValue ? size.z : Math.Min(size.z, s.nextRow + rows);
            for (int z = s.nextRow; z < end; z++)
                for (int x = 0; x < size.x; x++)
                {
                    var c = new IntVec3(x, 0, z); int i = ci.CellToIndex(c);
                    var t = tg.TerrainAt(i);
                    if (t != null && !t.natural) { var u = tg.UnderTerrainAt(i); if (u != null) t = u; }
                    var k = TerrainClassifier.Of(t);
                    s.grid[i] = (int)k;
                    if (k != TerrainKind.None)
                    {
                        int v = (int)k; for (int b = 0; v != 0 && b < 32; b++, v >>= 1) if ((v & 1) != 0) s.Kinds[b]++;
                        s.Combos.TryGetValue((int)k, out int cn); s.Combos[(int)k] = cn + 1;
                    }
                    var roof = rg.RoofAt(i);
                    if (roof != null && roof.isThickRoof)
                    {
                        s.ThickRoof++;
                        // natural caves only: what the colony mined out keeps its mountain roof, but its rooms and tunnels are full of its buildings
                        if (!s.claimed[i] && c.Walkable(map)) s.CaveCells++;
                    }
                }
            s.nextRow = end;
            if (s.phase == 0)
            {
                if (end < size.z) return false;
                s.phase = 1; s.Trees = 0;
                if (rows != int.MaxValue) return false;   // the beach pass is a chunk of its own
            }
            // beach: sand next to swim-safe water, a band of rows per step
            if (s.phase == 1)
            {
                int bend = rows == int.MaxValue ? size.z : Math.Min(size.z, s.beachRow + rows);
                int r = 3;
                for (int z = s.beachRow; z < bend; z++)
                    for (int x = 0; x < size.x; x++)
                    {
                        int i = ci.CellToIndex(x, z);
                        if ((s.grid[i] & (int)TerrainKind.Sand) == 0) continue;
                        bool near = false;
                        for (int dz = -r; dz <= r && !near; dz++)
                        {
                            int zz = z + dz; if (zz < 0 || zz >= size.z) continue;
                            for (int dx = -r; dx <= r && !near; dx++)
                            {
                                int xx = x + dx;
                                if (xx >= 0 && xx < size.x && (s.grid[ci.CellToIndex(xx, zz)] & (int)TerrainKind.SwimSafe) != 0) near = true;
                            }
                        }
                        if (near) s.Beach++;
                    }
                s.beachRow = bend;
                if (bend < size.z) return false;
                s.phase = 2;
                if (rows != int.MaxValue) return false;
            }
            // trees (a slice of the plant list per step) and watched things
            var plants = map.listerThings.ThingsInGroup(ThingRequestGroup.Plant);
            int pend = rows == int.MaxValue ? plants.Count : Math.Min(plants.Count, s.plantIdx + PlantsPerStep);
            for (int i = s.plantIdx; i < pend; i++) { var p = plants[i]; if (p.def.plant != null && p.def.plant.IsTree) s.Trees++; }
            s.plantIdx = pend;
            if (pend < plants.Count) return false;
            s.Things.Clear();
            foreach (var d in watchedThings) { int n = map.listerThings.ThingsOfDef(d).Count; if (n > 0) s.Things[d] = n; }
            s.grid = null; s.claimed = null; s.Complete = true; s.DoneTick = Find.TickManager?.TicksGame ?? 0;
            ScansDone++;
            return true;
        }

        static void Dynamic(Map map, MapScan s)
        {
            int now = Find.TickManager.TicksGame;
            if (now - s.dynTick < DynamicTicks && s.dynTick >= 0) return;
            s.dynTick = now;
            s.snow = map.snowGrid.TotalDepth;
            s.wild = 0; s.pens = 0;
            foreach (var p in map.mapPawns.AllPawnsSpawned)
            {
                if (!p.RaceProps.Animal) continue;
                if (p.Faction == null) s.wild++;
                else if (p.Faction == Faction.OfPlayer && InPen(p)) s.pens++;
            }
        }

        static bool InPen(Pawn p)
        {
            try { return AnimalPenUtility.GetCurrentPenOf(p, false) != null; } catch (Exception) { return false; }
        }

        /// <summary>Forget the cached trait answers (a test changed snow or temperature).</summary>
        public static void Refresh(Map map)
        {
            if (map != null && scans.TryGetValue(map.uniqueID, out var s)) { s.resultsTick = -99999; s.dynTick = -99999; }
        }

        public static float Value(Map map, MapScan s, TraitCondition c)
        {
            switch (c.counter)
            {
                case TraitCounter.Terrain:
                {
                    // cells with any of the kinds and none of the not-kinds: the union over the per-combination counts (not the largest single kind)
                    int m = (int)c.Mask, nm = (int)c.NotMask, sum = 0;
                    foreach (var kv in s.Combos) if ((kv.Key & m) != 0 && (kv.Key & nm) == 0) sum += kv.Value;
                    return sum;
                }
                case TraitCounter.Beach: return s.Beach;
                case TraitCounter.ThickRoof: return s.ThickRoof;
                case TraitCounter.CaveCells: return s.CaveCells;
                case TraitCounter.Trees: return s.Trees;
                case TraitCounter.WildAnimals: Dynamic(map, s); return s.wild;
                case TraitCounter.Snow: Dynamic(map, s); return s.snow;
                case TraitCounter.PenAnimals: Dynamic(map, s); return s.pens;
                case TraitCounter.ColdMonths: return s.ColdMonths;
                case TraitCounter.WarmMonths: return s.WarmMonths;
                case TraitCounter.HotMonths: return s.HotMonths;
                case TraitCounter.MinMonthTemp: return s.MinMonthTemp;
                case TraitCounter.Hilliness: return (float)(int)TileOf(map).hilliness;
                case TraitCounter.BiomeAnimalDensity: return map.Biome?.animalDensity ?? 0f;
                case TraitCounter.BiomePlantDensity: return map.Biome?.plantDensity ?? 0f;
                case TraitCounter.Things:
                {
                    int n = 0;
                    if (c.things != null) foreach (var name in c.things) { var d = DefDatabase<ThingDef>.GetNamedSilentFail(name); if (d != null) n += map.listerThings.ThingsOfDef(d).Count; }
                    return n;
                }
            }
            return 0f;
        }

        static Tile TileOf(Map map) => Find.WorldGrid[map.Tile];

        public static bool Has(Map map, MapTraitDef t) => t != null && Result(map, t).Holds;

        public static IEnumerable<MapTraitDef> Holding(Map map) { foreach (var t in All) if (!t.hidden && Has(map, t)) yield return t; }

        public static TraitResult Result(Map map, MapTraitDef t)
        {
            if (map == null || t == null) return default(TraitResult);
            var s = ScanOf(map);
            int now = Find.TickManager.TicksGame;
            if (now - s.resultsTick >= DynamicTicks || now < s.resultsTick) { s.results.Clear(); s.resultsTick = now; }
            if (s.results.TryGetValue(t, out var r)) return r;
            s.results[t] = default(TraitResult);   // cycles through requires/excludes answer "no"
            r = Guard.Run(ModuleId.Attractions, "MapTraits." + t.defName, () => Evaluate(map, s, t), default(TraitResult));
            s.results[t] = r;
            return r;
        }

        static string Num(float v) => v >= 100f || Math.Abs(v - Mathf.Round(v)) < 0.01f ? Mathf.RoundToInt(v).ToString("#,##0", CultureInfo.InvariantCulture) : v.ToString("0.#", CultureInfo.InvariantCulture);

        static string CondText(MapTraitDef t, TraitCondition c, float v)
        {
            if (!t.evidence.NullOrEmpty()) return t.evidence.Formatted(Num(v)).ToString();
            switch (c.counter)
            {
                case TraitCounter.Terrain: return "HH.Attr.Ev.Terrain".TranslateOr("{0} cells of {1}", Num(v), string.Join("/", TerrainKinds.Bits.Where(b => (c.Mask & b) != 0).Select(TerrainKinds.Label)));
                case TraitCounter.Beach: return "HH.Attr.Ev.Beach".TranslateOr("{0} beach cells", Num(v));
                case TraitCounter.ThickRoof: return "HH.Attr.Ev.ThickRoof".TranslateOr("{0} cells under mountain roof", Num(v));
                case TraitCounter.CaveCells: return "HH.Attr.Ev.Caves".TranslateOr("{0} cave cells", Num(v));
                case TraitCounter.Trees: return "HH.Attr.Ev.Trees".TranslateOr("{0} trees", Num(v));
                case TraitCounter.WildAnimals: return "HH.Attr.Ev.Wild".TranslateOr("{0} wild animals", Num(v));
                case TraitCounter.Snow: return "HH.Attr.Ev.Snow".TranslateOr("snow on the ground");
                case TraitCounter.ColdMonths: return "HH.Attr.Ev.ColdMonths".TranslateOr("{0} months below 0 °C", Num(v));
                case TraitCounter.WarmMonths: return "HH.Attr.Ev.WarmMonths".TranslateOr("{0} months above 15 °C", Num(v));
                case TraitCounter.HotMonths: return "HH.Attr.Ev.HotMonths".TranslateOr("{0} months above 25 °C", Num(v));
                case TraitCounter.MinMonthTemp: return "HH.Attr.Ev.MinTemp".TranslateOr("coldest month {0} °C", Num(v));
                case TraitCounter.PenAnimals: return "HH.Attr.Ev.Pens".TranslateOr("{0} animals in pens", Num(v));
                case TraitCounter.Hilliness: return "HH.Attr.Ev.Hills".TranslateOr("hilly terrain");
                case TraitCounter.BiomeAnimalDensity: return "HH.Attr.Ev.AnimalRich".TranslateOr("a biome rich in animals");
                case TraitCounter.BiomePlantDensity: return "HH.Attr.Ev.PlantRich".TranslateOr("lush plant life");
                case TraitCounter.Things: return "HH.Attr.Ev.Things".TranslateOr("{0} on the map", Num(v));
            }
            return Num(v);
        }

        static bool Holds(Map map, MapScan s, TraitCondition c, out float v, out float strength)
        {
            v = Value(map, s, c);
            bool ok = v >= c.min && v <= c.max;
            strength = c.min > 0f && c.max == float.MaxValue ? Mathf.Clamp01(v / (c.min * 3f)) : (ok ? 0.6f : 0f);
            if (ok) strength = Mathf.Max(strength, 0.34f);
            return ok;
        }

        static TraitResult Evaluate(Map map, MapScan s, MapTraitDef t)
        {
            var r = new TraitResult();
            foreach (var q in t.requires) if (q != null && !Has(map, q)) return r;
            foreach (var q in t.excludes) if (q != null && Has(map, q)) return r;
            float strength = 0f; string ev = null;
            // ---- the "all" conditions ----
            foreach (var c in t.all)
            {
                if (!Holds(map, s, c, out float v, out float st)) return r;
                if (ev == null) { ev = CondText(t, c, v); strength = st; }
                else strength = Mathf.Min(strength, st);
            }
            bool anyListed = t.any.Count > 0 || t.biomes.Count > 0 || t.mutators.Count > 0 || t.mutatorCategories.Count > 0 || t.landmark || !t.worldHint.NullOrEmpty();
            if (!anyListed) { r.Holds = true; r.Strength = ev == null ? 1f : strength; r.Evidence = ev ?? ""; return r; }
            // ---- sources: biome, mutator, landmark, world hint, any condition (first strong one is the evidence) ----
            string src = null; float best = 0f;
            var biome = map.Biome;
            if (biome != null && t.biomes.Contains(biome.defName)) { src = "HH.Attr.Ev.Biome".TranslateOr("biome: {0}", biome.label); best = 1f; }
#if RW16PLUS
            try
            {
                var tile = TileOf(map);
                if (src == null && (t.mutators.Count > 0 || t.mutatorCategories.Count > 0) && tile.Mutators != null)
                    foreach (var m in tile.Mutators)
                    {
                        if (m == null) continue;
                        if (t.mutators.Contains(m.defName) || (m.categories != null && m.categories.Any(cat => t.mutatorCategories.Contains(cat))))
                        { src = "HH.Attr.Ev.Mutator".TranslateOr("map feature: {0}", m.label); best = 1f; break; }
                    }
                if (src == null && t.landmark && tile.Landmark != null) { src = "HH.Attr.Ev.Landmark".TranslateOr("landmark: {0}", tile.Landmark.name); best = 1f; }
            }
            catch (Exception e) { HLog.Once("attr.tile", LogLevel.Warn, "Attractions", "Could not read the tile's features: " + e.Message); }
#endif
            if (src == null && !t.worldHint.NullOrEmpty())
            {
                try
                {
                    if (t.worldHint == "coast" && Find.World.CoastDirectionAt(map.Tile).IsValid) { src = "HH.Attr.Ev.Coastal".TranslateOr("a coastal tile"); best = 0.6f; }
                    else if (t.worldHint == "caves" && Find.World.HasCaves(map.Tile)) { src = "HH.Attr.Ev.CaveTile".TranslateOr("a tile with caves"); best = 0.6f; }
                }
                catch (Exception e) { HLog.Once("attr.worldhint", LogLevel.Warn, "Attractions", "World hint failed: " + e.Message); }
            }
            foreach (var c in t.any)
            {
                if (!Holds(map, s, c, out float v, out float st)) continue;
                if (src == null || st > best) { src = CondText(t, c, v); best = Mathf.Max(best, st); }
            }
            if (src == null) return r;
            r.Holds = true;
            r.Strength = ev == null ? best : Mathf.Min(best, strength);
            r.Evidence = ev == null ? src : src + ", " + ev;
            return r;
        }

        /// <summary>For the coverage test: a trait every map of this biome is sure to have (from its biome list).</summary>
        public static bool BiomeGuaranteed(BiomeDef b) => b != null && All.Any(t => !t.hidden && t.biomes.Contains(b.defName) && t.all.Count == 0 && t.requires.Count == 0 && t.excludes.Count == 0);

        public static string Diagnosis(Map map)
        {
            var s = ScanOf(map); if (s == null) return "no map";
            return $"{s.Cells} cells, water {s.Count(TerrainKind.Water)}, swim-safe {s.Count(TerrainKind.SwimSafe)}, ocean {s.Count(TerrainKind.Ocean)}, ice {s.Count(TerrainKind.Ice)}, sand {s.Count(TerrainKind.Sand)}, beach {s.Beach}, lava {s.Count(TerrainKind.Lava)}, thick roof {s.ThickRoof}, trees {s.Trees}, cold months {s.ColdMonths}";
        }
    }
}
