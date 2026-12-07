// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace Hearth.Attractions
{
    public class CompProperties_Attraction : CompProperties
    {
        public CompProperties_Attraction() { compClass = typeof(CompAttraction); }
    }

    /// <summary>
    /// On the core building of an attraction (injected by the module, never written in XML): opening hours, price factor, who may use it,
    /// the site cells within the radius, visitors right now, staff on duty, the inspect line and the gizmos. Saves only plain values.
    /// </summary>
    public class CompAttraction : ThingComp
    {
        public int openHour = -1, closeHour = -1;
        public float priceFactor = 1f;
        public bool guestsMayUse = true, colonistsMayUse = true;

        // runtime
        readonly HashSet<Pawn> visitors = new HashSet<Pawn>();
        int lastStaffTick = -99999;
        public Pawn StaffPawn;
        int siteTick = -99999;
        bool siteOk = true; string siteProblem;
        readonly List<IntVec3> landCells = new List<IntVec3>(), needCells = new List<IntVec3>(), swimCells = new List<IntVec3>();
        readonly List<Thing> seats = new List<Thing>();

        AttractionDef def;
        public AttractionDef Def => def ?? (def = AttractionCatalog.OfCore(parent?.def));
        public AttractionSiteRef Site => new AttractionSiteRef { Core = parent, Comp = this, Def = Def };

        public int VisitorCount { get { visitors.RemoveWhere(p => p == null || p.Destroyed || !p.Spawned || p.Map != parent.Map); return visitors.Count; } }
        public IEnumerable<Pawn> VisitorsNow { get { var _ = VisitorCount; return visitors; } }
        public void AddVisitor(Pawn p) { if (p != null) visitors.Add(p); }
        public void RemoveVisitor(Pawn p) { if (p != null) visitors.Remove(p); }

        public bool StaffOnDuty => Find.TickManager.TicksGame - lastStaffTick < 400 && StaffPawn != null && StaffPawn.Spawned;
        public void StaffTick(Pawn p) { lastStaffTick = Find.TickManager.TicksGame; StaffPawn = p; }

        /// <summary>The cores that stand on a map right now (a building that spawns or despawns nearby marks them stale, see <see cref="Patch_AttrSiteWatch"/>).</summary>
        internal static readonly List<CompAttraction> Live = new List<CompAttraction>();

        /// <summary>As <see cref="CompAttractionBed.RebuildSpawned"/>: the load order must not matter.</summary>
        internal static void RebuildLive()
        {
            Live.Clear();
            if (Current.ProgramState != ProgramState.Playing || Find.Maps == null) return;
            foreach (var map in Find.Maps)
                foreach (var th in map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial))
                {
                    var c = (th as ThingWithComps)?.GetComp<CompAttraction>();
                    if (c != null && th.Spawned) Live.Add(c);
                }
        }

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            if (!Live.Contains(this)) Live.Add(this);
            if (openHour < 0 && Def != null) { openHour = Def.openWhen.hours.min; closeHour = Def.openWhen.hours.max; }
            AttractionCatalog.ClearCache();
            siteTick = -99999;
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
            AttractionCatalog.ClearCache();
            visitors.Clear();
            Live.Remove(this);
        }

        public bool IsOpenHour(int hour)
        {
            int a = openHour < 0 ? 0 : openHour, b = closeHour < 0 ? 24 : closeHour;
            if (a == b || (a == 0 && b >= 24)) return true;
            return a < b ? hour >= a && hour < b : hour >= a || hour < b;
        }

        public string HoursText => (openHour <= 0 && (closeHour < 0 || closeHour >= 24)) ? "HH.Attr.AlwaysOpen".TranslateOr("always") : $"{openHour:00}:00–{closeHour % 24:00}:00";

        // ---- the site ---------------------------------------------------------------------------------------------------------------

        public bool SiteOk { get { RefreshSite(); return siteOk; } }
        public string SiteProblem { get { RefreshSite(); return siteProblem; } }
        public List<IntVec3> LandCells { get { RefreshSite(); return landCells; } }
        public List<IntVec3> SwimCells { get { RefreshSite(); return swimCells; } }
        public List<IntVec3> NeedCells { get { RefreshSite(); return needCells; } }
        public List<Thing> Seats { get { RefreshSite(); return seats; } }

        public void MarkSiteDirty() => siteTick = -99999;

        /// <summary>A building spawned or went away within the site: look again within two seconds instead of up to 2500 ticks (cheap: the next read does the scan, at most once per 120 ticks).</summary>
        public void MarkSiteStale()
        {
            int now = Find.TickManager?.TicksGame ?? 0;
            int earliest = now - SiteTtl + 120;
            if (siteTick > earliest) siteTick = earliest;
        }

        /// <summary>A site that is closed is looked at again every 250 ticks (it may just have been completed); an open one every 2500.</summary>
        int SiteTtl => siteOk ? 2500 : 250;

        /// <summary>The site radius plus a little, for the "did something change near it" test.</summary>
        internal int WatchRadius => (Def?.site != null ? Mathf.Clamp(Def.site.radius, 1, 15) : 15) + 2;
        void RefreshSite()
        {
            int now = Find.TickManager?.TicksGame ?? 0;
            if (now - siteTick < SiteTtl && now >= siteTick) return;
            siteTick = now;
            landCells.Clear(); needCells.Clear(); swimCells.Clear(); seats.Clear();
            var d = Def; var map = parent.Map;
            if (d == null || map == null) { siteOk = false; siteProblem = "-"; return; }
            var s = d.site; int r = Mathf.Clamp(s.radius, 1, 15);
            var counts = new int[s.need.Count];
            // roofed cells belong to somebody's room (a bedroom, the kitchen): guests may stand there only when it is the core's own room, or, for attractions that
            // are meant to stand under a roof (caves, the underground), under a natural roof
            var coreRoom = parent.Position.Roofed(map) ? RegionAndRoomQuery.RoomAt(parent.Position, map) : null;
            foreach (var c in GenRadial.RadialCellsAround(parent.Position, r, true))
            {
                if (!c.InBounds(map)) continue;
                var k = TerrainClassifier.Of(c.GetTerrain(map));
                for (int i = 0; i < s.need.Count; i++) if ((s.need[i].Mask & k) != 0) { counts[i]++; if (needCells.Count < 400) needCells.Add(c); }
                if (!c.Standable(map) || c.Fogged(map)) continue;
                if ((k & (TerrainKind.SwimSafe | TerrainKind.HotSpring)) != 0) { if (swimCells.Count < 200) swimCells.Add(c); continue; }
                if ((k & (TerrainKind.Water | TerrainKind.Lava)) != 0) continue;
                if (c.GetEdifice(map) != null) continue;
                if (c.Roofed(map) && !RoofedCellOk(c, map, coreRoom, s)) continue;
                if (landCells.Count < 200) landCells.Add(c);
            }
            siteOk = true; siteProblem = null;
            if (PlaceWorker_AttractionSite.NearThing(map, parent.Position, s)) for (int i = 0; i < s.need.Count; i++) counts[i] = Math.Max(counts[i], s.need[i].min);
            for (int i = 0; i < s.need.Count; i++)
                if (counts[i] < s.need[i].min)
                {
                    siteOk = false;
                    siteProblem = "HH.Attr.Closed.Site".TranslateOr("the site lost its {0} ({1}/{2} cells)", string.Join("/", TerrainKinds.Split(s.need[i].kinds).Select(TerrainKinds.Label)), counts[i], s.need[i].min);
                    break;
                }
            if (siteOk && s.unroofed && parent.Position.Roofed(map)) { siteOk = false; siteProblem = "HH.Attr.Closed.Roof".TranslateOr("needs open sky"); }
            // seats: sittable buildings of this attraction (core or add-ons) within the radius
            foreach (var c in GenRadial.RadialCellsAround(parent.Position, r + 1, true))
            {
                if (!c.InBounds(map)) continue;
                var e = c.GetEdifice(map);
                if (e == null || e.Faction != Faction.OfPlayer || e.def.building == null || !e.def.building.isSittable) continue;
                if (!d.buildings.Contains(e.def) || seats.Contains(e)) continue;
                seats.Add(e);
            }
            if (siteOk && d.visit.mode == VisitMode.Sit && seats.Count == 0) { siteOk = false; siteProblem = "HH.Attr.Closed.NoSeat".TranslateOr("no seat built yet"); }
            if (siteOk && d.visit.mode == VisitMode.Swim && swimCells.Count == 0) { siteOk = false; siteProblem = "HH.Attr.Closed.NoSwim".TranslateOr("no safe water in reach"); }
            if (siteOk && (d.visit.mode == VisitMode.Watch || d.visit.mode == VisitMode.Wander || d.visit.mode == VisitMode.Interact) && landCells.Count == 0)
            { siteOk = false; siteProblem = "HH.Attr.Closed.NoRoom".TranslateOr("no free ground around it"); }
        }

        /// <summary>A roofed cell is a land cell for guests only in the core's own room, or under a natural roof when the attraction is meant to stand under one (site.unroofed false).</summary>
        bool RoofedCellOk(IntVec3 c, Map map, Room coreRoom, AttractionSite s)
        {
            if (coreRoom != null && RegionAndRoomQuery.RoomAt(c, map) == coreRoom) return true;
            if (s.unroofed) return false;
            var roof = c.GetRoof(map);
            return roof != null && roof.isNatural;
        }

        // ---- inspect, gizmos, overlay ----------------------------------------------------------------------------------------------------

        public override string CompInspectStringExtra()
        {
            var d = Def; if (d == null || parent.Map == null) return null;
            var site = Site; var data = AttractionsData.Instance;
            string state = AttractionCatalog.OpenNow(site, out string why) ? "HH.Attr.Open".TranslateOr("Open") : "HH.Attr.ClosedBecause".TranslateOr("Closed: {0}", why);
            string price = d.price.per == PricePer.Free ? "HH.Attr.Free".TranslateOr("free") : AttractionCatalog.Price(site).ToStringShort() + (d.price.per == PricePer.Hour ? "HH.Attr.PerHour".TranslateOr(" per hour") : "");
            string line = state + " · " + "HH.Attr.Inspect".TranslateOr("{0} visits, {1} silver · price {2}", data?.Visits(d.ActivityId) ?? 0, (data?.Revenue(d.ActivityId) ?? Money.Zero).ToStringShort(), price);
            if (d.staff != null) line += "\n" + (StaffOnDuty ? "HH.Attr.StaffOn".TranslateOr("{0} on duty: {1}", d.staff.label.CapitalizeFirst(), StaffPawn.LabelShort) : "HH.Attr.StaffOff".TranslateOr("No {0} on duty", d.staff.label));
            if (!AttractionCatalog.IsOffered(d, parent.Map)) line += "\n" + "HH.Attr.NoFit".TranslateOr("This map does not suit it any more.");
            return line;
        }

        static readonly float[] Factors = { 0.5f, 0.75f, 1f, 1.25f, 1.5f, 2f };
        static readonly (int a, int b)[] Hours = { (0, 24), (6, 22), (8, 20), (18, 6) };

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            foreach (var g in base.CompGetGizmosExtra()) yield return g;
            if (parent.Faction != Faction.OfPlayer || Def == null) yield break;
            yield return new Command_Toggle
            {
                defaultLabel = "HH.Attr.GuestsMayUse".TranslateOr("Open to guests"),
                defaultDesc = "HH.Attr.GuestsMayUseDesc".TranslateOr("Guests may visit this attraction and pay for it."),
                icon = TexCommand.ForbidOff,
                isActive = () => guestsMayUse, toggleAction = () => guestsMayUse = !guestsMayUse,
            };
            yield return new Command_Toggle
            {
                defaultLabel = "HH.Attr.ColonistsMayUse".TranslateOr("Colonists may use"),
                defaultDesc = "HH.Attr.ColonistsMayUseDesc".TranslateOr("Colonists may use it for recreation (free)."),
                icon = TexCommand.ForbidOff,
                isActive = () => colonistsMayUse, toggleAction = () => colonistsMayUse = !colonistsMayUse,
            };
            if (Def.price.per != PricePer.Free)
                yield return new Command_Action
                {
                    defaultLabel = "HH.Attr.PriceGizmo".TranslateOr("Price ×{0}", priceFactor.ToString("0.##")),
                    defaultDesc = "HH.Attr.PriceGizmoDesc".TranslateOr("Cycle the price factor of this attraction ({0} now).", AttractionCatalog.Price(Site).ToStringShort()),
                    icon = TexButton.Plus,
                    action = () => { int i = Array.FindIndex(Factors, f => Mathf.Approximately(f, priceFactor)); priceFactor = Factors[(i + 1) % Factors.Length]; },
                };
            yield return new Command_Action
            {
                defaultLabel = "HH.Attr.HoursGizmo".TranslateOr("Hours: {0}", HoursText),
                defaultDesc = "HH.Attr.HoursGizmoDesc".TranslateOr("Cycle the opening hours: always, 6–22, 8–20, 18–6."),
                icon = TexButton.Plus,
                action = () =>
                {
                    int i = Array.FindIndex(Hours, h => h.a == (openHour < 0 ? 0 : openHour) && h.b == (closeHour < 0 ? 24 : closeHour));
                    var n = Hours[(i + 1) % Hours.Length]; openHour = n.a; closeHour = n.b;
                },
            };
        }

        public override void PostDrawExtraSelectionOverlays()
        {
            base.PostDrawExtraSelectionOverlays();
            var d = Def; if (d == null || parent.Map == null) return;
            GenDraw.DrawRadiusRing(parent.Position, d.site.radius);
            if (NeedCells.Count > 0) GenDraw.DrawFieldEdges(NeedCells, new Color(0.45f, 0.8f, 1f, 0.6f));
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref openHour, "openHour", -1);
            Scribe_Values.Look(ref closeHour, "closeHour", -1);
            Scribe_Values.Look(ref priceFactor, "priceFactor", 1f);
            Scribe_Values.Look(ref guestsMayUse, "guestsMayUse", true);
            Scribe_Values.Look(ref colonistsMayUse, "colonistsMayUse", true);
        }
    }

    /// <summary>
    /// On every building of an attraction (injected): hides it in the architect menu when the map does not offer the attraction (unless
    /// "show all" is on) or it is locked; the core needs its site (radius + cells), an add-on needs a core of its attraction nearby.
    /// The ghost shows the radius and the qualifying cells.
    /// </summary>
    public class PlaceWorker_AttractionSite : PlaceWorker
    {
        public override bool IsBuildDesignatorVisible(BuildableDef def)
        {
            var a = AttractionCatalog.OfBuilding(def as ThingDef);
            if (a == null) return true;
            var map = Find.CurrentMap; if (map == null) return true;
            return Guard.Run(ModuleId.Attractions, "PlaceWorker.Visible", () => AttractionCatalog.ShowInArchitect(a, map), true);
        }

        /// <summary>The site's <c>orNear</c> thing (steam geyser) stands within its radius: the terrain needs count as met.</summary>
        public static bool NearThing(Map map, IntVec3 center, AttractionSite s)
        {
            if (s?.orNear == null) return false;
            foreach (var t in map.listerThings.ThingsOfDef(s.orNear)) if (t.Position.InHorDistOf(center, s.nearRadius)) return true;
            return false;
        }

        public static int CountNeed(Map map, IntVec3 center, AttractionDef a, int needIndex)
        {
            var n = a.site.need[needIndex]; int cnt = 0;
            if (NearThing(map, center, a.site)) return n.min;
            foreach (var c in GenRadial.RadialCellsAround(center, Mathf.Clamp(a.site.radius, 1, 15), true))
                if (c.InBounds(map) && (TerrainClassifier.Of(c.GetTerrain(map)) & n.Mask) != 0) cnt++;
            return cnt;
        }

        public static AcceptanceReport Check(ThingDef def, IntVec3 loc, Map map)
        {
            var a = AttractionCatalog.OfBuilding(def);
            if (a == null) return true;
            string why = AttractionCatalog.Why(a, map);
            if (why != null) return why;
            if (def == a.Core)
            {
                for (int i = 0; i < a.site.need.Count; i++)
                {
                    int have = CountNeed(map, loc, a, i);
                    if (have < a.site.need[i].min)
                        return "HH.Attr.Place.Need".TranslateOr("Needs {0} cells of {1} within {2} cells ({3} here)", a.site.need[i].min, string.Join("/", TerrainKinds.Split(a.site.need[i].kinds).Select(TerrainKinds.Label)), a.site.radius, have);
                }
                if (a.site.unroofed && loc.Roofed(map)) return "HH.Attr.Place.Roof".TranslateOr("Needs open sky");
                return true;
            }
            // add-on: near a core (built, blueprint or frame) of its attraction
            int r = a.site.radius + 2;
            foreach (var c in GenRadial.RadialCellsAround(loc, r, true))
            {
                if (!c.InBounds(map)) continue;
                foreach (var t in c.GetThingList(map))
                {
                    if (t.def == a.Core) return true;
                    var bd = t.def.entityDefToBuild as ThingDef;
                    if (bd == a.Core) return true;
                }
            }
            return "HH.Attr.Place.NearCore".TranslateOr("Must stand within {0} cells of a {1}", r, a.Core.label);
        }

        public override AcceptanceReport AllowsPlacing(BuildableDef checkingDef, IntVec3 loc, Rot4 rot, Map map, Thing thingToIgnore = null, Thing thing = null)
        {
            if (map == null || !(checkingDef is ThingDef td)) return true;
            if (thing != null && thing.def == checkingDef) return true;   // reinstalling a minified one stays allowed
            return Guard.Run(ModuleId.Attractions, "PlaceWorker.Allows", () => Check(td, loc, map), AcceptanceReport.WasAccepted);
        }

        public override void DrawGhost(ThingDef def, IntVec3 center, Rot4 rot, Color ghostCol, Thing thing = null)
        {
            var a = AttractionCatalog.OfBuilding(def); var map = Find.CurrentMap;
            if (a == null || map == null) return;
            if (def != a.Core) { GenDraw.DrawRadiusRing(center, a.site.radius + 2, new Color(1f, 1f, 1f, 0.25f)); return; }
            GenDraw.DrawRadiusRing(center, a.site.radius);
            var cells = new List<IntVec3>();
            var mask = TerrainKind.None; foreach (var n in a.site.need) mask |= n.Mask;
            if (mask == TerrainKind.None) return;
            foreach (var c in GenRadial.RadialCellsAround(center, Mathf.Clamp(a.site.radius, 1, 15), true))
                if (c.InBounds(map) && (TerrainClassifier.Of(c.GetTerrain(map)) & mask) != 0) cells.Add(c);
            if (cells.Count > 0) GenDraw.DrawFieldEdges(cells, new Color(0.45f, 0.8f, 1f, 0.7f));
        }
    }
}
