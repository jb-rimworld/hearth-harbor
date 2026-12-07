// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;
using Toils = Hearth.City.Toils;

namespace Hearth.Attractions
{
    /// <summary>
    /// One visit to an attraction (guests and colonists). TargetA = the core, TargetB = the spot (seat, cell, first waypoint), queue B = more
    /// waypoints (Wander, Swim). Guests pay on arrival; every 250 ticks the site must still be open (and, swimming, safe), else the visit ends
    /// early with half the money back when less than half of it was done (whatever the reason the visit ended, unless the guest left or fled
    /// by their own choice). A visit that got at least half through counts as done even when it ends early (danger, closing, a vanished core). A finished visit gives satisfaction, a thought, the unlock counter,
    /// the focus, a review line, nudges (food, hygiene) and, for study attractions, research.
    /// </summary>
    public class JobDriver_AttractionVisit : JobDriver
    {
        bool guest, paid, aborted, closedEarly;
        /// <summary>Runtime only: the pawn is on the site's visitor list (and the swimmers); false again after a load, set by the next tick.</summary>
        bool registered;
        long paidMicro;
        int elapsed, wanted;
        string abortReason;

        CompAttraction Comp => TargetThingA?.TryGetComp<CompAttraction>();
        AttractionDef Def => Comp?.Def;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref guest, "guest");
            Scribe_Values.Look(ref paid, "paid");
            Scribe_Values.Look(ref paidMicro, "paidMicro");
            Scribe_Values.Look(ref elapsed, "elapsed");
            Scribe_Values.Look(ref wanted, "wanted");
            Scribe_Values.Look(ref aborted, "aborted");
            Scribe_Values.Look(ref closedEarly, "closedEarly");
            Scribe_Values.Look(ref abortReason, "abortReason");
        }

        /// <summary>The last settled visit (for tests and the diagnosis): who, whether it counted, whether money went back, why it ended early.</summary>
        public struct Outcome { public Pawn Pawn; public string Def; public bool Full, Refunded, Guest; public string Reason; public int Tick; public JobCondition End; }

        /// <summary>How far the visit has come (0..1 of its wanted time).</summary>
        public float Progress => wanted <= 0 ? 0f : Mathf.Clamp01(elapsed / (float)wanted);
        public static Outcome Last;
        public static int Settled { get; private set; }
        /// <summary>The last 32 settled visits, oldest first.</summary>
        public static readonly List<Outcome> Recent = new List<Outcome>();

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            var d = Def; if (d == null) return false;
            if (!pawn.Reserve(job.targetA, job, AttractionCatalog.Capacity(d), 0, null, errorOnFailed)) return false;
            if (d.visit.mode == VisitMode.Sit || d.visit.mode == VisitMode.Watch || d.visit.mode == VisitMode.Interact)
                return pawn.ReserveSittableOrSpot(job.targetB.Cell, job, errorOnFailed);
            return true;
        }

        public override string GetReport()
        {
            var d = Def;
            if (d == null) return base.GetReport();
            string verb;
            switch (d.visit.mode)
            {
                case VisitMode.Swim: verb = "HH.Attr.Report.Swim".TranslateOr("swimming at the {0}."); break;
                case VisitMode.Sit: verb = "HH.Attr.Report.Sit".TranslateOr("relaxing at the {0}."); break;
                case VisitMode.Wander: verb = "HH.Attr.Report.Wander".TranslateOr("having fun at the {0}."); break;
                default: verb = "HH.Attr.Report.Watch".TranslateOr("enjoying the {0}."); break;
            }
            return string.Format(verb, d.label);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.EndOnDespawnedOrNull(TargetIndex.A);
            var d = Def;
            this.FailOn(() => Def == null);
            AddFinishAction(c => Finish(c));
            if (d == null) yield break;
            guest = pawn.Faction != Faction.OfPlayer && GuestApi.IsGuest(pawn);
            if (wanted <= 0) wanted = Math.Max(250, d.visit.ticks.RandomInRange);

            yield return Toils_Goto.GotoCell(TargetIndex.B, PathEndMode.OnCell);   // before the arrival: not on the site yet

            var arrive = Toils.Make("AttrArrive");
            arrive.defaultCompleteMode = ToilCompleteMode.Instant;
            arrive.initAction = () => Arrive();
            yield return arrive;

            if (d.visit.mode == VisitMode.Wander || d.visit.mode == VisitMode.Swim)
            {
                var stay = Stay(d, true);
                yield return stay;
                var extract = Toils_JobTransforms.ExtractNextTargetFromQueue(TargetIndex.B);
                yield return extract;
                var walk = Toils_Goto.GotoCell(TargetIndex.B, PathEndMode.OnCell);
                Toils.AddPreTick(walk, delta => EnsureRegistered());   // a game loaded between two stops: back on the visitor list
                yield return walk;
                yield return Stay(d, true);
                yield return Toils_Jump.JumpIfHaveTargetInQueue(TargetIndex.B, extract);
                // time left after the last stop: one more round at the last spot
                var rest = Stay(d, false);
                yield return rest;
            }
            else yield return Stay(d, false);
        }

        void Arrive()
        {
            var d = Def; var comp = Comp; if (d == null || comp == null) return;
            // PLAN 6.4: no swimming (and no paying for it) with a hostile or a predator about; checked again every 250 ticks in Check
            if (d.visit.mode == VisitMode.Swim && SwimDanger(pawn, out string danger)) { aborted = true; abortReason = danger; EndJobWith(JobCondition.Incompletable); return; }
            EnsureRegistered();
            if (!guest || paid) return;
            var site = comp.Site;
            if (!AttractionCatalog.OpenNow(site, out string why)) { aborted = true; abortReason = why; EndJobWith(JobCondition.Incompletable); return; }
            var price = AttractionCatalog.VisitPrice(site);
            paid = true;
            if (price.Micro <= 0) return;
            if (!GuestApi.ChargeGuest(pawn, price, "attraction", "Attraction: " + d.label))
            {
                aborted = true; abortReason = "could not pay"; paid = false;
                EndJobWith(JobCondition.Incompletable); return;
            }
            paidMicro = price.Micro;
            AttractionsData.Instance?.AddRevenue(d.ActivityId, price);   // the visit itself is counted when it is settled
            var gi = GuestApi.Info(pawn);
            if (gi != null) PriceSense.ApplyPriceThought(pawn, gi, price, d.ReferencePrice, d.label, 1.0, AttrSettings.F(AttrSettings.PriceTolerance));
        }

        /// <summary>On the site's visitor list and (swimming) the swimmers. Runtime state: after a load the next tick of the visit puts the pawn back.</summary>
        void EnsureRegistered()
        {
            if (registered) return;
            var d = Def; var comp = Comp; if (d == null || comp == null) return;
            registered = true;
            comp.AddVisitor(pawn);
            if (d.visit.mode == VisitMode.Swim) AttrPatches.SwimmingNow.Add(pawn);
        }

        /// <summary>One stay: the whole visit (Sit/Watch/Interact) or one stop of a walk (Wander/Swim, stop = true).</summary>
        Toil Stay(AttractionDef d, bool stop)
        {
            var t = Toils.Make(stop ? "AttrStop" : "AttrStay");
            t.defaultCompleteMode = ToilCompleteMode.Delay;
            int dur = 0;
            t.initAction = () =>
            {
                dur = stop ? d.visit.stopTicks.RandomInRange : Math.Max(60, wanted - elapsed);
                t.actor.jobs.curDriver.ticksLeftThisToil = dur;
                if (d.visit.faceCore && (d.visit.mode == VisitMode.Watch || d.visit.mode == VisitMode.Interact || d.visit.mode == VisitMode.Sit)) pawn.rotationTracker.FaceCell(TargetThingA.Position);
                if (stop && d.visit.throwFleck != null) ThrowAtSomeone(d);
            };
            t.handlingFacing = d.visit.faceCore;
            Toils.OnTick(t, delta =>
            {
                EnsureRegistered();
                elapsed += delta;
                if (d.visit.mode == VisitMode.Sit) Toils.Comfort(pawn, delta);
                if (d.visit.faceCore && d.visit.mode != VisitMode.Wander && d.visit.mode != VisitMode.Swim) pawn.rotationTracker.FaceCell(TargetThingA.Position);
                if (!guest && pawn.needs?.joy != null) ColonistJoy(d, delta);
                if (Toils.HashTick(pawn, 250, delta)) Check(d);
                if (!stop && elapsed >= wanted) ReadyForNextToil();
            });
            return t;
        }

        /// <summary>Colonist joy. The def's <c>joyKind</c> (when it names another kind than the visit job's) is what the colonist gains, so tolerance and variety count per kind.</summary>
        void ColonistJoy(AttractionDef d, int delta)
        {
            var kind = d.visit.joyKind;
            if (kind == null || kind == job.def.joyKind) { Toils.JoyTick(pawn, delta, JoyTickFullJoyAction.EndJob, d.visit.joyGainRate, TargetThingA as Building); return; }
            var joy = pawn.needs.joy;
            joy.GainJoy(d.visit.joyGainRate * job.def.joyGainRate * 0.36f / 2500f * delta, kind);   // as vanilla's JoyTickCheckEnd, but with the def's kind
            if (joy.CurLevel > 0.9999f) EndJobWith(JobCondition.Succeeded);
        }

        /// <summary>A guest who left the map or fled in a mental break went by their own choice: no refund for that.</summary>
        public static bool LeftByChoice(Pawn p)
        {
            if (p == null || p.Dead || p.Destroyed || !p.Spawned) return true;
            if (p.InMentalState) return true;
            return p.GetLord()?.CurLordToil is LordToil_ExitMap;
        }

        void Check(AttractionDef d)
        {
            var comp = Comp; if (comp == null) return;
            if (!AttractionCatalog.OpenNow(comp.Site, out string why)) { closedEarly = true; abortReason = why; EndJobWith(JobCondition.InterruptForced); return; }
            if (d.visit.mode == VisitMode.Swim && SwimDanger(pawn, out string danger)) { aborted = true; abortReason = danger; EndJobWith(JobCondition.InterruptForced); }
        }

        /// <summary>PLAN §6.4 swim safety: out of the water when a hostile or a predator is within 25 cells, or when the pawn is hurt or cold.</summary>
        public static bool SwimDanger(Pawn p, out string why)
        {
            why = null; var map = p.Map; if (map == null) return false;
            foreach (var o in map.mapPawns.AllPawnsSpawned)
            {
                if (o == p || o.Dead || o.Downed) continue;
                if (o.Position.DistanceToSquared(p.Position) > 625) continue;
                if (o.HostileTo(p) || (o.RaceProps.predator && o.Faction == null && o.RaceProps.baseBodySize >= 0.7f) || o.InAggroMentalState)
                { why = "HH.Attr.Swim.Danger".TranslateOr("{0} nearby", o.LabelShort); return true; }
            }
            if (p.health.hediffSet.BleedRateTotal > 0.01f) { why = "HH.Attr.Swim.Hurt".TranslateOr("bleeding"); return true; }
            return false;
        }

        void ThrowAtSomeone(AttractionDef d)
        {
            var comp = Comp; var map = pawn.Map; if (comp == null || map == null) return;
            Pawn target = null; float best = 999f;
            foreach (var o in comp.VisitorsNow)
            {
                if (o == pawn) continue;
                float dist = o.Position.DistanceTo(pawn.Position);
                if (dist > 1.5f && dist < 12f && dist < best) { best = dist; target = o; }
            }
            if (target == null) return;
            AttrPatches.Throw(pawn, target, d.visit.throwFleck);
        }

        void Finish(JobCondition end)
        {
            var comp = Comp; var d = Def;
            AttrPatches.SwimmingNow.Remove(pawn);
            if (comp != null) comp.RemoveVisitor(pawn);
            registered = false;
            if (d == null) return;
            Guard.Run(ModuleId.Attractions, "AttractionVisit.Finish", () => Settle(d, comp, end));
        }

        void Settle(AttractionDef d, CompAttraction comp, JobCondition end)
        {
            float frac = Progress;
            // how far it got decides, not why it ended: danger, closing time or a vanished core after the half still was a visit
            bool full = frac >= (guest ? 0.5f : 0.25f);
            var map = pawn.MapHeld;
            bool refunded = false;
            // half back for a paid visit that ended early, whatever the end (the core destroyed, a waypoint unreachable, closing time, danger),
            // unless the guest left or fled of their own will
            if (guest && paid && paidMicro > 0 && !full && !LeftByChoice(pawn))
            {
                // half back in whole silver (payouts hand over physical silver, so the ledger and the takings stay equal)
                var back = Money.FromSilver(Math.Floor(new Money(paidMicro).Silver * 0.5));
                if (back.Micro > 0 && GuestApi.CreditGuest(pawn, back, "attraction", "Attraction refund: " + d.label)) { AttractionsData.Instance?.Refund(d.ActivityId, back); refunded = true; }
                paidMicro = 0;
            }
            Settled++;
            Last = new Outcome { Pawn = pawn, Def = d.defName, Full = full, Guest = guest, Refunded = refunded, Reason = abortReason ?? (closedEarly ? "closed" : end != JobCondition.Succeeded ? end.ToString() : null), Tick = Find.TickManager.TicksGame, End = end };
            Recent.Add(Last); if (Recent.Count > 32) Recent.RemoveAt(0);
            if (!full) return;
            var data = AttractionsData.Instance;
            if (guest)
            {
                float scenery = AttractionActivity.Beauty01(comp?.parent);
                GuestApi.AddSatisfaction(pawn, d.visit.satisfaction * frac + d.visit.scenery * scenery, "Attraction: " + d.label);
                data?.MarkVisit(pawn, d.ActivityId);
                data?.Record(d.ActivityId, Money.Zero, true);   // the visit is counted here, only when it counts (the money was booked on arrival)
                UnlockLedger.Add("attractionVisits", 1f, map);
                var gi = GuestApi.Info(pawn);
                if (gi != null && (gi.Focus == d.ActivityId || (gi.Focus == null && gi.Purpose != null && gi.Purpose == AttrDefs.Outdoors))) GuestApi.FocusDone(pawn);
                (gi as Hearth.Guests.GuestRecord)?.Log(Review(d), 3);
                if (d.visit.study) Study(d);
            }
            else
            {
                data?.Record(d.ActivityId, Money.Zero, false);
            }
            var th = AttrDefs.ThoughtOf(d);
            if (th != null && pawn.needs?.mood != null) pawn.needs.mood.thoughts.memories.TryGainMemory(th);
            Nudge(pawn, d);
            if (d.visit.finishFleck != null && comp?.parent?.Map != null) FleckMaker.Static(comp.parent.DrawPos, comp.parent.Map, d.visit.finishFleck, 1.4f);
        }

        static readonly string[] reviewKeys = { "HH.Attr.Review.1", "HH.Attr.Review.2", "HH.Attr.Review.3" };
        static readonly string[] reviewEn = { "Loved the {0}.", "The {0} was the best part of the day.", "Would come back just for the {0}." };

        static string Review(AttractionDef d)
        {
            int i = Rand.Range(0, reviewKeys.Length);
            return reviewKeys[i].TranslateOr(reviewEn[i], d.label);
        }

        static void Nudge(Pawn p, AttractionDef d)
        {
            if (d.visit.hungerNudge > 0f && p.needs?.food != null) p.needs.food.CurLevel = Mathf.Max(0f, p.needs.food.CurLevel - d.visit.hungerNudge * p.needs.food.MaxLevel);
            if (d.visit.hygieneNudge != 0f && p.needs != null)
            {
                // Dubs Bad Hygiene: its need is called Hygiene; no reference, just the def name
                foreach (var n in p.needs.AllNeeds)
                    if (n?.def != null && n.def.defName == "Hygiene") { n.CurLevel = Mathf.Clamp(n.CurLevel + d.visit.hygieneNudge * n.MaxLevel, 0f, n.MaxLevel); break; }
            }
        }

        void Study(AttractionDef d)
        {
            var data = AttractionsData.Instance; if (data == null) return;
            float per = AttrSettings.F(AttrSettings.ResearchPerVisit);
            if (per <= 0f) return;
            var rm = Find.ResearchManager;
            var proj = rm.GetProject();
            if (proj == null || proj.IsFinished) return;   // nothing to receive the points: the daily cap stays untouched
            float give = data.TakeResearch(per, per * 4f);
            if (give > 0f) rm.AddProgress(proj, give);
        }
    }
}
