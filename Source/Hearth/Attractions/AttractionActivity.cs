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
    /// <summary>Lazy def lookups (a missing def is never a red error).</summary>
    public static class AttrDefs
    {
        static JobDef visit, staff; static VisitPurposeDef outdoors; static JoyKindDef joy;
        public static JobDef Visit => visit ?? (visit = DefDatabase<JobDef>.GetNamedSilentFail("HH_AttractionVisit"));
        public static JobDef Staff => staff ?? (staff = DefDatabase<JobDef>.GetNamedSilentFail("HH_AttractionStaff"));
        public static VisitPurposeDef Outdoors => outdoors ?? (outdoors = DefDatabase<VisitPurposeDef>.GetNamedSilentFail("HH_Purpose_Outdoors"));
        public static JoyKindDef Joy => joy ?? (joy = DefDatabase<JoyKindDef>.GetNamedSilentFail("HH_Attraction"));
        public static ThoughtDef ThemeThought(AttractionTheme t) => DefDatabase<ThoughtDef>.GetNamedSilentFail("HH_Attr_Enjoyed" + t);
        public static ThoughtDef ThoughtOf(AttractionDef d) => d.visit.thought ?? ThemeThought(d.theme);
    }

    /// <summary>
    /// One instance per <see cref="AttractionDef"/>: the guest activity (desire, job), the purpose it serves (Outdoors) and the day draw
    /// that brings day trips for it. Id = "attr." + defName (also the group's focus).
    /// </summary>
    public sealed class AttractionActivity : IGuestActivity, IPurposeActivity, IDayDraw, Hearth.Guests.IDayDrawStrength, Hearth.Guests.IDayDrawHours, Hearth.Guests.IDayDrawSpot
    {
        public readonly AttractionDef Def;
        public AttractionActivity(AttractionDef d) { Def = d; }

        public string Id => Def.ActivityId;
        public ModuleId Module => ModuleId.Attractions;
        public VisitPurposeDef Purpose => AttrDefs.Outdoors;

        public static float Beauty01(Thing core)
        {
            if (core?.Map == null) return 0f;
            float b = BeautyUtility.AverageBeautyPerceptible(core.Position, core.Map);
            return Mathf.Clamp01((b + 2f) / 12f);
        }

        // ---- guest activity -------------------------------------------------------------------------------------------------------

        public float Desire(Pawn guest, GuestInfo info)
        {
            var map = guest?.Map; if (map == null || info == null || Def.IsBed) return 0f;
            var sites = AttractionCatalog.Sites(map); if (sites.Count == 0) return 0f;
            float scale = AttrSettings.F(AttrSettings.DesireScale); if (scale <= 0f) return 0f;
            var data = AttractionsData.Instance;
            if (data != null && data.OnCooldown(guest, Id, AttrSettings.CooldownTicks)) return 0f;
            float best = 0f;
            if (Def.visit.mode == VisitMode.Swim && JobDriver_AttractionVisit.SwimDanger(guest, out _)) return 0f;   // no swimming with a hostile or a predator about (PLAN 6.4)
            for (int i = 0; i < sites.Count; i++)
            {
                var s = sites[i];
                if (s.Def != Def || !s.Comp.guestsMayUse || !AttractionCatalog.OpenNow(s) || !AttractionCatalog.HasRoom(s, guest)) continue;
                var price = AttractionCatalog.VisitPrice(s);
                if (price.Micro > 0 && GuestApi.Budget(guest) < price) continue;
                double buy = price.Micro <= 0 ? 1.0 : PriceSense.BuyChance(guest, info, price, Def.ReferencePrice, Id, 1.0 + 0.3 * Beauty01(s.Core), AttrSettings.F(AttrSettings.PriceTolerance));
                float dist = guest.Position.DistanceTo(s.Core.Position);
                best = Mathf.Max(best, Def.desire * (float)buy / (1f + dist / 40f));
            }
            if (best <= 0f) return 0f;
            if (info.Focus == Id && !info.FocusIsDone) best *= 3f;   // what the group came for
            else if (info.Purpose != null && info.Purpose == AttrDefs.Outdoors && !info.FocusIsDone) best *= 1.8f;
            return best * scale;
        }

        public Job TryGiveJob(Pawn guest, GuestInfo info)
        {
            var map = guest?.Map; if (map == null) return null;
            if (Def.visit.mode == VisitMode.Swim && JobDriver_AttractionVisit.SwimDanger(guest, out _)) return null;
            foreach (var s in AttractionCatalog.SitesOf(Def, map).OrderBy(x => guest.Position.DistanceToSquared(x.Core.Position)))
            {
                if (!s.Comp.guestsMayUse || !AttractionCatalog.OpenNow(s) || !AttractionCatalog.HasRoom(s, guest)) continue;
                var price = AttractionCatalog.VisitPrice(s);
                if (price.Micro > 0 && GuestApi.Budget(guest) < price) continue;
                var job = MakeJob(s, guest);
                if (job != null) return job;
            }
            return null;
        }

        /// <summary>The visit job for one pawn (guest or colonist): a spot fitting the mode, waypoints for Wander/Swim. Null when no spot is free.</summary>
        public static Job MakeJob(AttractionSiteRef s, Pawn p, JobDef jobDef = null)
        {
            var d = s.Def; var comp = s.Comp; var map = s.Map;
            if (AttrDefs.Visit == null || d.IsBed) return null;
            if (!p.CanReach(s.Core, PathEndMode.Touch, Danger.Some)) return null;
            LocalTargetInfo spot = LocalTargetInfo.Invalid;
            List<LocalTargetInfo> queue = null;
            switch (d.visit.mode)
            {
                case VisitMode.Sit:
                    foreach (var seat in comp.Seats.OrderBy(x => x.Position.DistanceToSquared(p.Position)))
                        if (seat.Spawned && seat.Position.InAllowedArea(p) && p.CanReserveSittableOrSpot(seat.Position) && p.CanReach(seat, PathEndMode.OnCell, Danger.Some)) { spot = seat.Position; break; }
                    break;
                case VisitMode.Watch:
                case VisitMode.Interact:
                {
                    var cells = comp.LandCells;
                    int start = Rand.Range(0, Math.Max(1, cells.Count));
                    for (int i = 0; i < cells.Count; i++)
                    {
                        var c = cells[(start + i) % cells.Count];
                        if (d.visit.mode == VisitMode.Interact && c.DistanceTo(s.Core.Position) > 2.9f) continue;
                        if (c.InAllowedArea(p) && p.CanReserveSittableOrSpot(c) && p.CanReach(c, PathEndMode.OnCell, Danger.Some)) { spot = c; break; }
                    }
                    break;
                }
                case VisitMode.Wander:
                case VisitMode.Swim:
                {
                    var pool = d.visit.mode == VisitMode.Swim ? comp.SwimCells : comp.LandCells;
                    if (pool.Count == 0) break;
                    List<IntVec3> picks = null;
                    // PLAN §6.4: with add-ons the walk is a loop core → add-ons → core
                    if (d.visit.mode == VisitMode.Wander && d.buildings.Count > 1)
                    {
                        var loop = new List<IntVec3>();
                        Func<Thing, IntVec3> near = th => pool.Where(c => c.DistanceTo(th.Position) <= 3.5f && c.InAllowedArea(p) && p.CanReach(c, PathEndMode.OnCell, Danger.Some)).RandomElementWithFallback(IntVec3.Invalid);
                        var start = near(s.Core); if (start.IsValid) loop.Add(start);
                        foreach (var th in GenRadial.RadialDistinctThingsAround(s.Core.Position, map, d.site.radius + 2, true))
                            if (th != s.Core && th.Faction == Faction.OfPlayer && d.buildings.Contains(th.def)) { var c = near(th); if (c.IsValid) loop.Add(c); }
                        if (loop.Count >= 2) { var back = near(s.Core); if (back.IsValid) loop.Add(back); picks = loop; }
                    }
                    if (picks == null) picks = pool.InRandomOrder().Where(c => c.InAllowedArea(p) && p.CanReach(c, PathEndMode.OnCell, Danger.Some)).Take(Math.Max(1, d.visit.stops)).ToList();
                    if (picks.Count == 0) break;
                    spot = picks[0];
                    queue = picks.Skip(1).Select(c => new LocalTargetInfo(c)).ToList();
                    break;
                }
            }
            if (!spot.IsValid) return null;
            var job = JobMaker.MakeJob(jobDef ?? AttrDefs.Visit, s.Core, spot);
            if (queue != null && queue.Count > 0) job.targetQueueB = queue;
            job.locomotionUrgency = LocomotionUrgency.Walk;
            job.expiryInterval = -1;
            return job;
        }

        // ---- day draw ---------------------------------------------------------------------------------------------------------------

        public float Quality(Map map)
        {
            if (map == null || Def.IsBed) return 0f;
            float q = 0f; int n = 0;
            foreach (var s in AttractionCatalog.SitesOf(Def, map)) { if (!s.Comp.guestsMayUse || !s.Comp.SiteOk) continue; q = Mathf.Max(q, 0.45f + 0.4f * Beauty01(s.Core)); n++; }
            if (n == 0) return 0f;
            return Mathf.Clamp01(q + 0.05f * (n - 1));
        }

        public float Capacity(Map map)
        {
            if (map == null || Def.IsBed || !AttrSettings.B(AttrSettings.DayTrips)) return 0f;
            int n = 0;
            foreach (var s in AttractionCatalog.SitesOf(Def, map)) if (s.Comp.guestsMayUse && AttractionCatalog.OpenNow(s)) n++;
            return Mathf.Min(0.6f, n * 0.12f * Mathf.Max(0.25f, Def.dayTripWeight));
        }

        public bool OpenSoon(Map map)
        {
            if (map == null || Def.IsBed) return false;
            foreach (var s in AttractionCatalog.SitesOf(Def, map)) if (s.Comp.guestsMayUse && AttractionCatalog.OpenSoon(s)) return true;
            return false;
        }

        public float Weight(Map map) => Strength(map);

        /// <summary>Sites day tourists can use today: open to guests, site intact, open now apart from the hours (weather, season, staff).</summary>
        IEnumerable<AttractionSiteRef> Usable(Map map)
        {
            if (map == null || Def.IsBed || !AttrSettings.B(AttrSettings.DayTrips)) yield break;
            foreach (var s in AttractionCatalog.SitesOf(Def, map))
                if (s.Comp != null && s.Comp.guestsMayUse && s.Comp.SiteOk && AttractionCatalog.OpenNow(s, out _, true)) yield return s;
        }

        /// <summary>IDayDrawStrength: per usable site 0.6 .. 1 by the beauty around it, × the def's day-trip weight (an overlook draws half as much as a beach).</summary>
        public float Strength(Map map)
        {
            float sum = 0f;
            foreach (var s in Usable(map)) sum += 0.6f + 0.4f * Beauty01(s.Core);
            return sum * Mathf.Max(0f, Def.dayTripWeight);
        }

        /// <summary>IDayDrawHours: the widest opening run of the usable sites (close may pass 24 when the hours wrap past midnight).</summary>
        public bool Hours(Map map, out float open, out float close)
        {
            open = 0f; close = 0f; bool any = false;
            foreach (var s in Usable(map))
            {
                int a = s.Comp.openHour < 0 ? 0 : s.Comp.openHour, b = s.Comp.closeHour < 0 ? 24 : s.Comp.closeHour;
                if (a == b || (a == 0 && b >= 24)) { open = 0f; close = 24f; return true; }
                float lo = a, hi = b > a ? b : b + 24f;
                if (!any || hi - lo > close - open) { open = lo; close = hi; }
                any = true;
            }
            return any;
        }

        /// <summary>IDayDrawSpot: a free cell next to the core of the prettiest usable site.</summary>
        public bool Spot(Map map, out IntVec3 cell)
        {
            cell = IntVec3.Invalid; float best = -1f;
            foreach (var s in Usable(map))
            {
                float b = Beauty01(s.Core); if (b <= best) continue;
                var core = s.Core;
                var c = core.def.hasInteractionCell && core.InteractionCell.Standable(map) ? core.InteractionCell
                    : GenAdj.CellsAdjacent8Way(core).FirstOrDefault(x => x.InBounds(map) && x.Standable(map));
                if (c.IsValid && (c != IntVec3.Zero || core.Position == IntVec3.Zero)) { cell = c; best = b; }
            }
            return cell.IsValid;
        }
    }

    /// <summary>All registered activities by def (the module fills it in OnDefsLoaded).</summary>
    public static class AttractionActivities
    {
        public static readonly Dictionary<AttractionDef, AttractionActivity> ByDef = new Dictionary<AttractionDef, AttractionActivity>();
        public static AttractionActivity Of(AttractionDef d) => d != null && ByDef.TryGetValue(d, out var a) ? a : null;
    }
}
