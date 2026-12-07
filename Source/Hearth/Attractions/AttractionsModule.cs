// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Hearth.Attractions
{
    /// <summary>
    /// Module Attractions (1.4.0, PLAN §1.4/§6.4): sights that fit the map. Data-driven: <see cref="AttractionDef"/> (what), <see cref="MapTraitDef"/>
    /// (where), <see cref="TerrainRulesDef"/> (how terrain counts). The module wires every def to the generic engine: a comp and a place worker on its
    /// buildings, research prerequisites by tier, one guest activity + day draw, colonist recreation, the main-tab page and the map hint.
    /// </summary>
    public sealed class AttractionsModule : HearthModuleBase
    {
        public override ModuleId Id => ModuleId.Attractions;

        public static readonly string[] TierProjects = { null, "HH_Attractions_1", "HH_Attractions_2", "HH_Attractions_3" };
        public const string CategoryName = "HH_Attractions";
        public static readonly List<string> WiringProblems = new List<string>();

        public override void RegisterSettings() => AttrSettings.Register();

        public override void OnDefsLoaded()
        {
            TerrainClassifier.Build();
            MapTraits.Clear();
            AttractionCatalog.Build();
            AttractionBeds.Init();
            Wire();
            HearthTabs.Register(new HearthTabPage
            {
                Id = "attractions", LabelKey = "HH.Tab.Attractions", LabelEn = "Attractions", Module = ModuleId.Attractions, Order = 75,
                Draw = AttractionsPage.Draw, Visible = AttractionsPage.Visible, Icon = AttrIcons.Tab,
            });
            UnlockLadder.RegisterCounter("attractionVisits", "HH.Unlock.Counter.AttractionVisits", "attraction visits");
            Caretaker.Register(ModuleId.Attractions, "attr.swimmers", CheckSwimmers);
            HLog.Info("Attractions", $"Attractions ready: {AttractionCatalog.All.Count} attractions, {MapTraits.All.Count} map traits"
                + (WiringProblems.Count > 0 ? $", {WiringProblems.Count} wiring problems (see diagnosis)" : ""));
        }

        /// <summary>Comp, place worker, tier research and the guest activity for every AttractionDef. Problems are logged once and listed in the diagnosis.</summary>
        static void Wire()
        {
            WiringProblems.Clear();
            AttractionActivities.ByDef.Clear();
            var pwCache = AccessTools.Field(typeof(BuildableDef), "placeWorkersInstantiatedInt");
            var cat = DefDatabase<DesignationCategoryDef>.GetNamedSilentFail(CategoryName);
            var lowestTier = new Dictionary<ThingDef, int>();
            foreach (var d in AttractionCatalog.All)
            {
                if (d.Core == null) { WiringProblems.Add(d.defName + ": no core building"); continue; }
                foreach (var b in d.buildings) { int t = d.TierIndex; if (!lowestTier.TryGetValue(b, out int o) || t < o) lowestTier[b] = t; }
                if (!d.IsBed)
                {
                    if (d.Core.comps == null) d.Core.comps = new List<CompProperties>();
                    if (!d.Core.comps.Exists(c => c is CompProperties_Attraction)) d.Core.comps.Add(new CompProperties_Attraction());
                    var act = new AttractionActivity(d);
                    AttractionActivities.ByDef[d] = act;
                    GuestActivities.Register(act);
                    DayDraws.Register(act);
                }
                foreach (var b in d.buildings)
                {
                    if (b.placeWorkers == null) b.placeWorkers = new List<Type>();
                    if (!b.placeWorkers.Contains(typeof(PlaceWorker_AttractionSite))) { b.placeWorkers.Add(typeof(PlaceWorker_AttractionSite)); pwCache?.SetValue(b, null); }
                    if (cat != null && b.designationCategory != cat) WiringProblems.Add(b.defName + ": designationCategory should be " + CategoryName);
                    if (b.designatorDropdown == null || !b.designatorDropdown.defName.StartsWith("HH_AttrGroup_")) WiringProblems.Add(b.defName + ": designatorDropdown should be HH_AttrGroup_" + d.theme);
                }
            }
            // tiers B-D: the research project of the tier (Research mode) / its ladder step (Guests mode) / its tech level (Off mode)
            foreach (var kv in lowestTier)
            {
                if (kv.Value <= 0) continue;
                var proj = DefDatabase<ResearchProjectDef>.GetNamedSilentFail(TierProjects[kv.Value]);
                if (proj == null) { WiringProblems.Add("research " + TierProjects[kv.Value] + " missing"); continue; }
                var b = kv.Key;
                if (b.researchPrerequisites == null) b.researchPrerequisites = new List<ResearchProjectDef>();
                if (!b.researchPrerequisites.Any(p => p != null && p.defName.StartsWith("HH_Attractions_"))) b.researchPrerequisites.Add(proj);
            }
            foreach (var p in WiringProblems) HLog.Warn("Attractions", "Wiring: " + p);
        }

        public override void OnGameStarted() { Reset(); }
        public override void OnGameLoaded() { Reset(); }

        internal static void Reset()
        {
            MapTraits.Clear();
            AttractionCatalog.ClearCache();
            AttrPatches.Clear();
            CompAttraction.RebuildLive();
            CompAttractionBed.RebuildSpawned();   // beds of the game before are dropped, beds already spawned on the loaded map are kept (the load order must not matter)
            AttractionsPage.Invalidate();
            AttrPatches.InvalidateTab();
        }

        public override void GameTick(int t)
        {
            AttrPatches.Tick();
            if (t % 10 == 3) Guard.Run(ModuleId.Attractions, "MapTraits.Tick", MapTraits.Tick);
            if (t % 250 == 141) Guard.Run(ModuleId.Attractions, "AttractionBeds.Refresh", RefreshBeds);
            if (t % 2500 == 1777) Guard.Run(ModuleId.Attractions, "AttractionHints.Tick", () => { AttractionHints.Tick(); });
        }

        static void RefreshBeds()
        {
            if (CompAttractionBed.Spawned.Count == 0) return;
            foreach (var c in CompAttractionBed.Spawned.ToList())
            {
                if (c.parent == null || !c.parent.Spawned || c.parent.Destroyed || c.parent.Map == null || !Find.Maps.Contains(c.parent.Map)) { CompAttractionBed.Spawned.Remove(c); continue; }
                c.Refresh();
            }
        }

        static int CheckSwimmers()
        {
            int n = 0;
            foreach (var p in AttrPatches.SwimmingNow.ToList())
                if (p == null || !p.Spawned || !(p.jobs?.curDriver is JobDriver_AttractionVisit)) { AttrPatches.SwimmingNow.Remove(p); n++; Caretaker.Fixed("attr.swimmers", "swim flag of a pawn no longer swimming"); }
            return n;
        }

        public override void PrepareRemoval(List<string> report)
        {
            int n = 0; var def = Hediff_AttractionBed.Def;
            if (def != null)
                foreach (var map in Find.Maps)
                    foreach (var p in map.mapPawns.AllPawnsSpawned)
                    {
                        var h = p.health?.hediffSet?.GetFirstHediffOfDef(def);
                        if (h != null) { p.health.RemoveHediff(h); n++; }
                    }
            AttrPatches.Clear();
            report.Add("HH.Attr.Removal".TranslateOr("Attractions: {0} comfort effects removed; the buildings stay where they are.", n));
        }

        public override IEnumerable<string> Diagnosis()
        {
            var data = AttractionsData.Instance;
            yield return $"Attractions: {AttractionCatalog.All.Count} defs, {MapTraits.All.Count} traits, classifier {TerrainClassifier.Built} terrains, {MapTraits.ScansDone} scans, unlock mode {Unlocks.EffectiveMode}";
            foreach (var p in WiringProblems) yield return "  wiring: " + p;
            var map = Find.CurrentMap;
            if (map != null)
            {
                yield return "  map: " + MapTraits.Diagnosis(map);
                yield return "  traits: " + string.Join(", ", MapTraits.Holding(map).Select(t => t.defName + " (" + MapTraits.Result(map, t).Evidence + ")"));
                yield return "  offered: " + string.Join(", ", AttractionCatalog.All.Where(d => AttractionCatalog.IsOffered(d, map)).Select(d => d.defName + (AttractionCatalog.Unlocked(d, map) ? "" : " [locked]")));
                foreach (var s in AttractionCatalog.Sites(map)) yield return $"  built: {s.Def.defName} at {s.Core.Position}, {(AttractionCatalog.OpenNow(s, out string why) ? "open" : "closed: " + why)}, visitors {s.Comp.VisitorCount}";
            }
            if (data != null) yield return $"  visits {data.TotalVisits}, revenue {data.TotalRevenue.ToStringShort()} silver";
        }
    }
}
