// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;
using Toils = Hearth.City.Toils;

namespace Hearth.Attractions
{
    /// <summary>Colonists use built attractions as free recreation (one JoyGiverDef for all of them; the folder gate hides it with the module).</summary>
    public class JoyGiver_Attraction : JoyGiver
    {
        public override Job TryGiveJob(Pawn pawn)
        {
            var map = pawn?.Map; if (map == null || !AttrSettings.B(AttrSettings.ColonistsUse)) return null;
            var sites = AttractionCatalog.Sites(map); if (sites.Count == 0) return null;
            var options = new List<AttractionSiteRef>();
            foreach (var s in sites)
            {
                if (s.Def.IsBed || !s.Def.visit.colonistsToo || !s.Comp.colonistsMayUse) continue;
                if (s.Core.IsForbidden(pawn) || !AttractionCatalog.OpenNow(s) || !AttractionCatalog.HasRoom(s, pawn)) continue;
                if (s.Def.visit.mode == VisitMode.Swim && JobDriver_AttractionVisit.SwimDanger(pawn, out _)) continue;
                options.Add(s);
            }
            foreach (var s in options.InRandomOrder().OrderBy(x => x.Core.Position.DistanceToSquared(pawn.Position) / 400))
            {
                var job = AttractionActivity.MakeJob(s, pawn, def.jobDef);
                if (job != null) return job;
            }
            return null;
        }
    }

    /// <summary>A colonist on duty at an attraction with staff (lifeguard, guide) while visitors are there: the price rises by the staff bonus.</summary>
    public class WorkGiver_AttractionStaff : WorkGiver_Scanner
    {
        public override PathEndMode PathEndMode => PathEndMode.Touch;

        public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn)
        {
            foreach (var s in AttractionCatalog.Sites(pawn.Map)) if (s.Def.staff != null) yield return s.Core;
        }

        public override bool ShouldSkip(Pawn pawn, bool forced = false)
        {
            foreach (var s in AttractionCatalog.Sites(pawn.Map)) if (s.Def.staff != null && s.Comp.VisitorCount > 0) return false;
            return true;
        }

        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            var comp = t.TryGetComp<CompAttraction>(); var d = comp?.Def;
            if (d?.staff == null || t.Faction != Faction.OfPlayer || t.IsForbidden(pawn)) return false;
            if (d.staff.workType != null && pawn.WorkTypeIsDisabled(d.staff.workType)) return false;
            if (comp.VisitorCount == 0 && !forced) return false;
            if (comp.StaffOnDuty && comp.StaffPawn != pawn) return false;
            if (!AttractionCatalog.OpenNow(comp.Site)) return false;
            return Spot(pawn, comp).IsValid;
        }

        public static IntVec3 Spot(Pawn pawn, CompAttraction comp)
        {
            foreach (var c in GenAdj.CellsAdjacent8Way(comp.parent))
                if (c.InBounds(pawn.Map) && c.Standable(pawn.Map) && pawn.CanReserveSittableOrSpot(c) && pawn.CanReach(c, PathEndMode.OnCell, Danger.Some)) return c;
            return IntVec3.Invalid;
        }

        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            var comp = t.TryGetComp<CompAttraction>(); if (comp == null || AttrDefs.Staff == null) return null;
            var spot = Spot(pawn, comp); if (!spot.IsValid) return null;
            var job = JobMaker.MakeJob(AttrDefs.Staff, t, spot);
            job.expiryInterval = 3000;
            return job;
        }
    }

    public class JobDriver_AttractionStaff : JobDriver
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed) => pawn.ReserveSittableOrSpot(job.targetB.Cell, job, errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.EndOnDespawnedOrNull(TargetIndex.A);
            yield return Toils_Goto.GotoCell(TargetIndex.B, PathEndMode.OnCell);
            var duty = Toils.Make("AttrDuty");
            duty.defaultCompleteMode = ToilCompleteMode.Delay;
            duty.defaultDuration = 2500;
            duty.handlingFacing = true;
            int empty = 0;
            Toils.OnTick(duty, delta =>
            {
                var comp = TargetThingA.TryGetComp<CompAttraction>(); if (comp == null) { EndJobWith(JobCondition.Incompletable); return; }
                comp.StaffTick(pawn);
                if (Toils.HashTick(pawn, 60, delta))
                {
                    var v = comp.VisitorsNow.FirstOrDefault();
                    if (v != null) pawn.rotationTracker.FaceCell(v.Position);
                    empty = comp.VisitorCount == 0 ? empty + 60 : 0;
                    if (empty > 600) ReadyForNextToil();
                }
            });
            yield return duty;
        }
    }
}
