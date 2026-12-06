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
        int digestSentDay = -1;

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

        /// <summary>Rolls the digest over at midnight and sends the daily message at 22:00.</summary>
        void DigestTick()
        {
            int day = GenDate.DaysPassed;
            if (DigestToday == null) DigestToday = new DayDigest();
            if (DigestToday.Day != day)
            {
                if (DigestToday.Groups > 0 || DigestToday.Skipped > 0) DigestYesterday = DigestToday;
                DigestToday = new DayDigest { Day = day };
            }
            var map = Find.AnyPlayerHomeMap; if (map == null) return;
            if (digestSentDay != day && GenLocalDate.HourOfDay(map) >= 22)
            {
                digestSentDay = day;
                if (HSettings.GetEnum<DayReportMode>(DaySettings.ReportMode) == DayReportMode.Digest) DayTours.DailyMessage(this, map);
            }
        }

        public void NoteDaySkipped(string kind) { if (DigestToday == null) DigestToday = new DayDigest(); DigestToday.NoteSkipped(kind); }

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
            // never got to do what they came for: nothing open, nothing free, nothing they can pay (digest: closed / full / too expensive)
            if (done == 0 && now - g.ArrivedTick > 2500 * 3)
            {
                NoteDaySkipped(WhySkipped(g, live, map));
                return "nothing";
            }
            return null;
        }

        string WhySkipped(GuestGroup g, List<GuestRecord> live, Map map)
        {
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
}
