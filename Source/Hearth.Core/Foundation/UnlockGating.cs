// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Hearth
{
    /// <summary>
    /// Applies <see cref="Unlocks"/> to the game (1.4.0 PLAN §1.2/§6.2): in Tech level and Guests mode our buildings answer
    /// <c>IsResearchFinished</c> through the resolver (architect, room requirements, auto-rebuild), a place worker refuses new ones that are not
    /// open (reinstalling stays possible), our recipes with research prerequisites follow the resolver, and the architect refreshes on
    /// <see cref="Unlocks.Changed"/>. In Research mode vanilla answers alone. Only defs of ours are touched (by reference).
    /// </summary>
    public static class UnlockGating
    {
        sealed class ByRef<T> : IEqualityComparer<T> where T : class
        {
            public static readonly ByRef<T> Instance = new ByRef<T>();
            public bool Equals(T a, T b) => ReferenceEquals(a, b);
            public int GetHashCode(T d) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(d);
        }

        static readonly HashSet<BuildableDef> ours = new HashSet<BuildableDef>(ByRef<BuildableDef>.Instance);
        static readonly HashSet<RecipeDef> ourRecipes = new HashSet<RecipeDef>(ByRef<RecipeDef>.Instance);
        static readonly Dictionary<ResearchProjectDef, List<BuildableDef>> byProject = new Dictionary<ResearchProjectDef, List<BuildableDef>>(ByRef<ResearchProjectDef>.Instance);
        static readonly Dictionary<Def, (int ver, bool open)> cache = new Dictionary<Def, (int, bool)>(ByRef<Def>.Instance);
        static bool initDone;

        public static bool Ready => initDone;
        public static int GatedCount => ours.Count;
        public static bool IsOurs(BuildableDef d) => d != null && ours.Contains(d);
        public static bool IsOurs(RecipeDef r) => r != null && ourRecipes.Contains(r);

        /// <summary>Buildings and floors that name this project as a research prerequisite (any mod).</summary>
        public static IReadOnlyList<BuildableDef> BuildablesOf(ResearchProjectDef p) =>
            p != null && byProject.TryGetValue(p, out var l) ? l : (IReadOnlyList<BuildableDef>)Array.Empty<BuildableDef>();

        /// <summary>Builds the tables once after all defs are loaded (after <see cref="ModuleGate.Init"/>: the kitchen devices got their prerequisites then).</summary>
        public static void Init()
        {
            if (initDone) return;
            initDone = true;
            var pack = HearthMod.Instance?.Content;
            void Take(BuildableDef d)
            {
                var pre = d.researchPrerequisites;
                if (pre == null || pre.Count == 0) return;
                bool any = false;
                for (int i = 0; i < pre.Count; i++)
                {
                    var p = pre[i]; if (p == null) continue;
                    if (!byProject.TryGetValue(p, out var l)) byProject[p] = l = new List<BuildableDef>();
                    if (!l.Contains(d)) l.Add(d);
                    if (ResearchGate.IsOurs(p)) any = true;
                }
                if (any || (pack != null && d.modContentPack == pack)) ours.Add(d);
            }
            foreach (var d in DefDatabase<ThingDef>.AllDefsListForReading) { if (!d.IsBlueprint && !d.IsFrame) Take(d); }
            foreach (var d in DefDatabase<TerrainDef>.AllDefsListForReading) Take(d);
            foreach (var r in DefDatabase<RecipeDef>.AllDefsListForReading)
            {
                bool hasPre = r.researchPrerequisite != null || (r.researchPrerequisites != null && r.researchPrerequisites.Count > 0);
                if (!hasPre) continue;
                bool any = ResearchGate.IsOurs(r.researchPrerequisite);
                if (r.researchPrerequisites != null) for (int i = 0; i < r.researchPrerequisites.Count && !any; i++) any = ResearchGate.IsOurs(r.researchPrerequisites[i]);
                if (any || (pack != null && r.modContentPack == pack) || ModuleGate.Owner(r) != ModuleId.Core) ourRecipes.Add(r);
            }
            // a place worker refuses new buildings that are not open; reinstalling stays allowed
            var pwCache = AccessTools.Field(typeof(BuildableDef), "placeWorkersInstantiatedInt");
            int pw = 0;
            foreach (var d in ours)
            {
                if (!(d is ThingDef td)) continue;
                if (td.placeWorkers == null) td.placeWorkers = new List<Type>();
                if (td.placeWorkers.Contains(typeof(PlaceWorker_Unlock))) continue;
                td.placeWorkers.Add(typeof(PlaceWorker_Unlock));
                pwCache?.SetValue(td, null);
                pw++;
            }
            Unlocks.Changed += OnChanged;
            HLog.Info("Core", $"Unlock gating: {ours.Count} buildings/floors and {ourRecipes.Count} recipes with research prerequisites follow the unlock mode ({pw} place workers)");
        }

        /// <summary>The resolver's answer for one of our buildables, cached until <see cref="Unlocks.Version"/> or the mode moves. Map-free.</summary>
        public static bool OpenCached(BuildableDef d, CoreResearchMode mode)
        {
            int ver = Unlocks.Version * 4 + (int)mode;
            if (cache.TryGetValue(d, out var c) && c.ver == ver) return c.open;
            bool open = Unlocks.IsOpen(d);
            cache[d] = (ver, open);
            return open;
        }

        static void OnChanged()
        {
            cache.Clear();
            if (Current.ProgramState != ProgramState.Playing || Current.Game == null) return;
            Guard.Run(ModuleId.Core, "UnlockGating.Architect", RefreshArchitect);
        }

        /// <summary>Architect mods cache the designators of a category; a selected designator that is no longer visible is dropped.</summary>
        public static void RefreshArchitect()
        {
            foreach (var cat in DefDatabase<DesignationCategoryDef>.AllDefsListForReading) cat.DirtyCache();
            var sel = Find.DesignatorManager?.SelectedDesignator;
            if (sel is Designator_Build b && IsOurs(b.PlacingDef) && !b.Visible) Find.DesignatorManager.Deselect();
        }

        /// <summary>Every buildable that stands somewhere (player buildings, blueprints, frames, minified in storage), for seeding old saves.</summary>
        public static HashSet<BuildableDef> StandingBuildables()
        {
            var set = new HashSet<BuildableDef>(ByRef<BuildableDef>.Instance);
            var maps = Find.Maps;
            if (maps == null) return set;
            foreach (var map in maps)
            {
                try
                {
                    foreach (var b in map.listerBuildings.allBuildingsColonist) if (b?.def != null) set.Add(b.def);
                    foreach (var t in map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint)) if (t.Faction == Faction.OfPlayer && t.def.entityDefToBuild != null) set.Add(t.def.entityDefToBuild);
                    foreach (var t in map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingFrame)) if (t.Faction == Faction.OfPlayer && t.def.entityDefToBuild != null) set.Add(t.def.entityDefToBuild);
                    foreach (var t in map.listerThings.ThingsInGroup(ThingRequestGroup.MinifiedThing)) if (t is MinifiedThing m && m.InnerThing?.def != null) set.Add(m.InnerThing.def);
                    foreach (var d in ours)
                        if (d is TerrainDef td)
                        {
                            var grid = map.terrainGrid;
                            for (int i = 0; i < map.cellIndices.NumGridCells; i++) if (grid.TerrainAt(i) == td) { set.Add(td); break; }
                        }
                }
                catch (Exception e) { HLog.Warn("Core", "Unlock seeding: could not scan map " + map.uniqueID + ": " + e.Message); }
            }
            return set;
        }
    }

    /// <summary>In Tech level and Guests mode our buildings are "researched" when the resolver opens them (finished research still always counts).</summary>
    [HarmonyPatch(typeof(BuildableDef), nameof(BuildableDef.IsResearchFinished), MethodType.Getter)]
    static class Patch_UnlockResearchFinished
    {
        static void Postfix(BuildableDef __instance, ref bool __result)
        {
            if (__result || !UnlockGating.IsOurs(__instance)) return;
            var mode = Unlocks.EffectiveMode;
            if (mode == CoreResearchMode.Full) return;
            __result = UnlockGating.OpenCached(__instance, mode);
        }
    }

    /// <summary>Our recipes with research prerequisites: in Tech level and Guests mode the research part follows the resolver.</summary>
    [HarmonyPatch(typeof(RecipeDef), nameof(RecipeDef.AvailableNow), MethodType.Getter)]
    static class Patch_UnlockRecipeAvailable
    {
        // first: the other postfixes on AvailableNow (module gate, dish knowledge) only act on a true result and must see this one's answer
        [HarmonyPriority(Priority.First)]
        static void Postfix(RecipeDef __instance, ref bool __result)
        {
            if (__result || !UnlockGating.IsOurs(__instance)) return;
            if (Unlocks.EffectiveMode == CoreResearchMode.Full) return;
            var r = __instance;
            // only when research is the sole reason: other conditions (memes, faction tags, ideo buildings) stay vanilla's
            if (r.memePrerequisitesAny != null || r.factionPrerequisiteTags != null || r.fromIdeoBuildingPreceptOnly) return;
            if (ModuleGate.IsOff(r)) return;
            if (r.researchPrerequisite != null && !Unlocks.IsOpen(r.researchPrerequisite)) return;
            var list = r.researchPrerequisites;
            if (list != null) for (int i = 0; i < list.Count; i++) if (list[i] != null && !Unlocks.IsOpen(list[i])) return;
            __result = true;
        }
    }

    /// <summary>Refuses new buildings of ours that the unlock mode keeps closed (other mods and copy commands can place blueprints without the designator).</summary>
    public class PlaceWorker_Unlock : PlaceWorker
    {
        public override AcceptanceReport AllowsPlacing(BuildableDef checkingDef, IntVec3 loc, Rot4 rot, Map map, Thing thingToIgnore = null, Thing thing = null)
        {
            // reinstalling or moving a building that already exists stays possible
            if (thing != null || thingToIgnore != null) return true;
            if (DebugSettings.godMode) return true;
            if (Unlocks.EffectiveMode == CoreResearchMode.Full) return true;   // vanilla's own research check applies
            var why = Unlocks.Why(checkingDef, map);
            return why == null ? AcceptanceReport.WasAccepted : new AcceptanceReport(why);
        }
    }
}
