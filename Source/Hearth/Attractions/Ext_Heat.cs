// SPDX-License-Identifier: MIT
// 1.4.0 Attractions, theme Heat (wave 3): the hot spring bath next to a steam geyser. Vanilla has no hot spring terrain, so the bath house
// lays a small pool of its own (HH_HotSpringPool, classified HotSpring by its name) beside itself when it is built near a steam geyser and
// takes it away again when it goes. The engine's site rule "orNear" (AttractionSite) lets the needs count as met next to the geyser.
using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Hearth.Attractions
{
    public class CompProperties_BathPool : CompProperties
    {
        public TerrainDef terrain;
        public int cells = 8;
        public CompProperties_BathPool() { compClass = typeof(CompBathPool); }
    }

    public class CompBathPool : ThingComp
    {
        List<IntVec3> laid = new List<IntVec3>();
        List<TerrainDef> old = new List<TerrainDef>();
        CompProperties_BathPool P => (CompProperties_BathPool)props;
        public int PoolCells => laid.Count;

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            if (respawningAfterLoad || !Modules.On(ModuleId.Attractions)) return;
            Guard.Run(ModuleId.Attractions, "BathPool.Lay", Lay);
        }

        /// <summary>Lays the pool when the site has too little hot spring water of its own and a geyser stands near.</summary>
        public void Lay()
        {
            var map = parent.Map; var terr = P?.terrain; if (map == null || terr == null) return;
            var a = AttractionCatalog.OfCore(parent.def); if (a == null) return;
            int need = a.site.need.Count > 0 ? a.site.need[0].min : 4, have = 0;
            foreach (var c in GenRadial.RadialCellsAround(parent.Position, a.site.radius, true))
                if (c.InBounds(map) && (TerrainClassifier.Of(c.GetTerrain(map)) & TerrainKind.HotSpring) != 0) have++;
            if (have >= need || !PlaceWorker_AttractionSite.NearThing(map, parent.Position, a.site)) return;
            var rect = parent.OccupiedRect();
            var pick = new List<IntVec3>();
            foreach (var c in GenRadial.RadialCellsAround(parent.Position, 5f, true).OrderBy(x => x.DistanceToSquared(parent.Position)))
            {
                if (!c.InBounds(map) || rect.Contains(c) || !c.Standable(map) || c.GetEdifice(map) != null || c.Roofed(map)) continue;
                var k = TerrainClassifier.Of(c.GetTerrain(map));
                if ((k & (TerrainKind.Water | TerrainKind.Lava | TerrainKind.HotSpring)) != 0) continue;
                bool blocked = false;
                foreach (var t in c.GetThingList(map)) if (t is Building || t is Blueprint || t is Frame) { blocked = true; break; }
                if (blocked) continue;
                pick.Add(c);
                if (pick.Count >= P.cells) break;
            }
            foreach (var c in pick)
            {
                foreach (var t in c.GetThingList(map).ToList()) if (t is Plant || t.def.category == ThingCategory.Filth) t.Destroy();
                laid.Add(c); old.Add(map.terrainGrid.TerrainAt(c));
                map.terrainGrid.SetTerrain(c, terr);
            }
            MapTraits.MarkDirty(map); AttractionCatalog.ClearCache();
            parent.TryGetComp<CompAttraction>()?.MarkSiteDirty();
        }

#if RW16PLUS
        public override void PostDeSpawn(Map map, DestroyMode mode = DestroyMode.Vanish)
        {
            base.PostDeSpawn(map, mode);
#else
        public override void PostDeSpawn(Map map)
        {
            base.PostDeSpawn(map);
#endif
            Restore(map);
        }

        void Restore(Map map)
        {
            if (map == null || laid.Count == 0) return;
            var terr = P?.terrain;
            for (int i = 0; i < laid.Count; i++)
                if (laid[i].InBounds(map) && map.terrainGrid.TerrainAt(laid[i]) == terr && old[i] != null) map.terrainGrid.SetTerrain(laid[i], old[i]);
            laid.Clear(); old.Clear();
            MapTraits.MarkDirty(map); AttractionCatalog.ClearCache();
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Collections.Look(ref laid, "laid", LookMode.Value);
            Scribe_Collections.Look(ref old, "old", LookMode.Def);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (laid == null) laid = new List<IntVec3>();
                if (old == null) old = new List<TerrainDef>();
                while (old.Count < laid.Count) old.Add(null);
            }
        }
    }
}
