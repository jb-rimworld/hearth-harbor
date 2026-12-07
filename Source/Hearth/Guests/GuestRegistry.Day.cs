// SPDX-License-Identifier: MIT
// 1.4.0 day tourists: the daily digest, the renown damping of day groups, the leave rules and the done bookkeeping (PLAN §6.3).
using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Hearth.Guests
{
    public sealed partial class GuestRegistry
    {
        /// <summary>Day-tourist numbers of today and yesterday (saved).</summary>
        public DayDigest DigestToday = new DayDigest(), DigestYesterday = new DayDigest();
        /// <summary>The one letter for the very first day tourist was sent (saved).</summary>
        public bool DayTourLetterSent;
        /// <summary>Renown raised by day groups on <see cref="DayRenownDay"/> (the per-day cap).</summary>
        public float DayRenownToday;
        public int DayRenownDay = -1;
        internal int digestSentDay = -1;

        void ExposeDay()
        {
            Scribe_Deep.Look(ref DigestToday, "digestToday");
            Scribe_Deep.Look(ref DigestYesterday, "digestYesterday");
            Scribe_Values.Look(ref DayTourLetterSent, "dayTourLetterSent");
            Scribe_Values.Look(ref DayRenownToday, "dayRenownToday");
            Scribe_Values.Look(ref DayRenownDay, "dayRenownDay", -1);
            Scribe_Values.Look(ref digestSentDay, "digestSentDay", -1);
            if (Scribe.mode == LoadSaveMode.PostLoadInit) { DigestToday = DigestToday ?? new DayDigest(); DigestYesterday = DigestYesterday ?? new DayDigest(); }
        }

        /// <summary>The local calendar day (consecutive across years: 60 days a year) the digest is keyed on; rolls over at local midnight, not at the tick-day boundary.</summary>
        internal static int DigestDayKey(Map map) => GenLocalDate.Year(map) * 60 + GenLocalDate.DayOfYear(map);

        /// <summary>Rolls the digest over at local midnight: yesterday is always replaced (an empty day shows as empty) and the message for the day that ended goes out then,
        /// so groups that left between 22:00 and midnight are in it.</summary>
        internal void RollDigest(Map map)
        {
            if (DigestToday == null) DigestToday = new DayDigest();
            if (map == null) return;
            int day = DigestDayKey(map);
            if (DigestToday.Day < 0) { DigestToday.Day = day; return; }
            if (DigestToday.Day == day) return;
            var ended = DigestToday;
            DigestYesterday = ended;
            DigestToday = new DayDigest { Day = day };
            if ((ended.Groups > 0 || ended.Skipped > 0) && day - ended.Day <= 1 && digestSentDay != ended.Day)
            {
                digestSentDay = ended.Day;
                if (HSettings.GetEnum<DayReportMode>(DaySettings.ReportMode) == DayReportMode.Digest) DayTours.DailyMessage(this, map, ended);
            }
        }

        void DigestTick() => RollDigest(Find.AnyPlayerHomeMap);

        public void NoteDaySkipped(string kind) { RollDigest(Find.AnyPlayerHomeMap); DigestToday.NoteSkipped(kind); }

        /// <summary>Day groups change renown by a share of an overnight group's (setting, 35 %) and together by at most +2 a day (setting); losses are damped by the share only.</summary>
        internal float DampDayRenown(float dR)
        {
            dR *= HSettings.Get(DaySettings.RenownShare);
            if (dR > 0f)
            {
                int day = GenDate.DaysPassed;
                if (DayRenownDay != day) { DayRenownDay = day; DayRenownToday = 0f; }
                float room = Math.Max(0f, HSettings.Get(DaySettings.RenownPerDayCap) - DayRenownToday);
                dR = Math.Min(dR, room);
                DayRenownToday += dR;
            }
            return dR;
        }

        /// <summary>A day tourist counts its purpose as done when it pays for something the purpose is about (category list of the purpose).</summary>
        void NoteSpentForPurpose(GuestRecord r, string category)
        {
            if (r.Purpose == null || r.Kind != StayKind.DayVisitor || r.FocusIsDone || category.NullOrEmpty()) return;
            var cats = r.Purpose.doneCategories;
            if (cats != null && cats.Contains(category) && r.Pawn != null) GuestApi.FocusDone(r.Pawn);
        }

        /// <summary>The documented contract of <see cref="VisitPurposeDef.activityIds"/>: when the activity job a day tourist took for its purpose has ended and cost nothing, it was a free
        /// activity and the focus is done. A job that is still running, or that ended at once (it did not start), counts for nothing; one that charged is handled by <see cref="NoteSpentForPurpose"/>.</summary>
        internal void CheckFreeActivity(GuestRecord r, int now)
        {
            if (r.FreeJob == null) return;
            var p = r.Pawn;
            if (r.Settled || r.FocusIsDone || r.Purpose == null || p == null || p.Dead || p.Destroyed) { DisarmFreeJob(r); return; }
            if (p.CurJob == r.FreeJob) return;
            bool free = r.Spent.Micro == r.FreeJobSpentMicro && now - r.FreeJobStart >= 60 && r.FreeJobEnd == Verse.AI.JobCondition.Succeeded;
            DisarmFreeJob(r);
            if (free) GuestApi.FocusDone(p);
        }

        // jobs being watched (job → record): the end condition is noted by Patch_FreeJobEnd, so a job that failed or was interrupted is told from one that ran to the end
        internal static readonly Dictionary<Verse.AI.Job, GuestRecord> FreeJobWatch = new Dictionary<Verse.AI.Job, GuestRecord>();

        /// <summary>Activities that cost nothing: the chapel and the park, and attractions without a price. Everything else is done by paying (<see cref="NoteSpentForPurpose"/>).</summary>
        internal static bool IsFreeActivity(IGuestActivity a)
        {
            if (a == null) return false;
            if (a.Id == "city.park" || a.Id == "dlc.pray") return true;
            return a is Hearth.Attractions.AttractionActivity aa && (aa.Def.price.per == Hearth.Attractions.PricePer.Free || aa.Def.price.silver <= 0f);
        }

        internal static void ArmFreeJob(GuestRecord r, Verse.AI.Job job, string activityId, int now)
        {
            DisarmFreeJob(r);
            r.FreeJob = job; r.FreeJobActivity = activityId; r.FreeJobStart = now; r.FreeJobSpentMicro = r.Spent.Micro; r.FreeJobEnd = Verse.AI.JobCondition.None;
            if (job != null) FreeJobWatch[job] = r;
        }

        internal static void DisarmFreeJob(GuestRecord r)
        {
            if (r.FreeJob != null) FreeJobWatch.Remove(r.FreeJob);
            r.FreeJob = null;
        }

        static bool IsPurposeDay(GuestRecord r) => r.Kind == StayKind.DayVisitor && r.Purpose != null;

        /// <summary>Hours a group stays after its members did what they came for: 2 to 4, fixed per group.</summary>
        static int GraceTicks(GuestGroup g) => (int)((2f + (g.Id * 7 % 5) * 0.5f) * 2500f);

        /// <summary>The leave rules of a day group with a purpose (S2 §3.7). Returns the reason, or null to stay.</summary>
        internal string DayLeaveReason(GuestGroup g, List<GuestRecord> members, Map map, int now)
        {
            var live = members.Where(r => !r.Settled && r.Pawn != null && r.Pawn.Spawned).ToList();
            if (live.Count == 0) return null;
            int firstDone = int.MaxValue, lastDone = -1; int done = 0;
            foreach (var r in live) if (r.FocusIsDone) { done++; firstDone = Math.Min(firstDone, r.FocusDoneTick); lastDone = Math.Max(lastDone, r.FocusDoneTick); }
            bool broke = live.All(r => r.Budget < Money.FromSilver(3));
            if (HSettings.GetBool(DaySettings.LeaveWhenDone))
            {
                if (done == live.Count)
                {
                    int grace = broke ? Math.Min(GraceTicks(g), 1250) : GraceTicks(g);
                    if (now >= lastDone + grace) return "done";
                }
                else if (done > 0 && now >= firstDone + 2500 * 4) return "done";
                if (done == 0 && broke && now - g.ArrivedTick > 1250) { NoteDaySkipped("expensive"); return "spent"; }
            }
            // never got to do what they came for: nothing open, nothing free, nothing they can pay (digest: closed / full / too expensive);
            // a group that leaves earlier (a short stay, closing time) is looked at when it departs (FinishGroupNumbers)
            if (done == 0 && now - g.ArrivedTick > 2500 * 3)
            {
                NoteDaySkipped(WhySkipped(g, live, map));
                return "nothing";
            }
            return null;
        }

        internal string WhySkipped(GuestGroup g, List<GuestRecord> live, Map map)
        {
            if (map == null) return "closed";
            var d = DayModel.FocusOf(map, g.Purpose, g.Focus);
            if (d == null || DayModel.HoursLeft(d, map) <= 0f || !d.OpenSoon(map)) return "closed";
            if (live.All(r => r.Budget < Money.FromSilver(Math.Max(6, DayStake.FloorSilver(g.Purpose) * 0.25f)))) return "expensive";
            return "full";
        }

        /// <summary>True when a venue or attraction of the purpose is open now and in 30 minutes (a spa group does not stay because the casino opens later).</summary>
        public static bool AnyPurposeOpenSoon(Map map, VisitPurposeDef purpose)
        {
            if (purpose == null) return AnyVenueOpenSoon(map);
            foreach (var d in DayDraws.ByPurpose(purpose))
                if (Guard.Run(d.Module, "DayDraw.OpenSoon." + d.Id, () => d.OpenSoon(map), false)) return true;
            return false;
        }
    }

    /// <summary>Notes how the job of a watched free activity ended (see GuestRegistry.CheckFreeActivity). Cheap: nothing happens while no job is watched.</summary>
    [HarmonyLib.HarmonyPatch(typeof(Verse.AI.Pawn_JobTracker), "CleanupCurrentJob")]
    static class Patch_FreeJobEnd
    {
        static void Prefix(Verse.AI.Pawn_JobTracker __instance, Verse.AI.JobCondition condition)
        {
            if (GuestRegistry.FreeJobWatch.Count == 0) return;
            var job = __instance.curJob;
            if (job != null && GuestRegistry.FreeJobWatch.TryGetValue(job, out var r) && r != null) r.FreeJobEnd = condition;
        }
    }
}
