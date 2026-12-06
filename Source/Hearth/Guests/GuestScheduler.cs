// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI.Group;

namespace Hearth.Guests
{
    /// <summary>One group in the arrival forecast (5.4).</summary>
    public sealed class PlannedGroup : IExposable
    {
        public int Id;
        public Faction Faction;
        public int Size;
        public StayKind Kind;
        public int ArrivalTick;
        public int Nights;
        public int Postponed;
        /// <summary>1.4.0: the digest already noted why this group was turned away (once per planned group).</summary>
        public bool SkipNoted;
        /// <summary>1.4.0: why a day group comes and what it came for (an IDayDraw id); chosen by the day-tourist package at planning, null = none.</summary>
        public VisitPurposeDef Purpose;
        public string Focus;
        /// <summary>Return visit (5.14): these world pawns come back instead of new ones.</summary>
        public List<Pawn> Returning = new List<Pawn>();
        public bool IsReturn => Returning != null && Returning.Count > 0;

        public string Describe(Map map)
        {
            string when = Eta();
            string kind = Kind == StayKind.Overnight
                ? "HH.Inn.Forecast.Overnight".TranslateOr("{0} night(s)").Replace("{0}", Nights.ToString())
                : Purpose != null ? "HH.Inn.Forecast.DayFor".TranslateOr("day visit: {0}").Replace("{0}", Purpose.label)
                : "HH.Inn.Forecast.Day".TranslateOr("day visit");
            string back = IsReturn ? " · " + "HH.Inn.Forecast.Return".TranslateOr("coming back") : "";
            return $"{Size}× {Faction?.Name ?? "?"} · {kind}{back} · {when}";
        }

        /// <summary>"in 5 hours" / "in 1.3 days" / "any moment" (B7: a countdown, not just days).</summary>
        public string Eta()
        {
            int ticks = ArrivalTick - Find.TickManager.TicksGame;
            if (ticks < 1250) return "HH.Inn.Forecast.Now".TranslateOr("any moment");
            return "HH.Inn.Forecast.InTime".TranslateOr("in {0}").Replace("{0}", ticks.ToStringTicksToPeriod(allowSeconds: false, shortForm: false, canUseDecimals: true));
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref Id, "id");
            Scribe_References.Look(ref Faction, "faction");
            Scribe_Values.Look(ref Size, "size");
            Scribe_Values.Look(ref Kind, "kind");
            Scribe_Values.Look(ref ArrivalTick, "arrival");
            Scribe_Values.Look(ref Nights, "nights");
            Scribe_Values.Look(ref Postponed, "postponed");
            Scribe_Values.Look(ref SkipNoted, "skipNoted");
            Scribe_Defs.Look(ref Purpose, "purpose");
            Scribe_Values.Look(ref Focus, "focus");
            Scribe_Collections.Look(ref Returning, "returning", LookMode.Reference);
            if (Scribe.mode == LoadSaveMode.PostLoadInit) { Returning = Returning ?? new List<Pawn>(); Returning.RemoveAll(p => p == null); }
        }
    }

    /// <summary>Counters of one scheduler: why groups were (not) planned and (not) arrived. Saved with the scheduler (whole game, not per session).</summary>
    public sealed class SchedulerStats : IExposable
    {
        public int Planned, ThinnedOut, NoFaction, Arrived, WaitingForBed, Postponed, Dropped, DroughtBreaks;
        public void ExposeData()
        {
            Scribe_Values.Look(ref Planned, "planned"); Scribe_Values.Look(ref ThinnedOut, "thinned"); Scribe_Values.Look(ref NoFaction, "noFaction");
            Scribe_Values.Look(ref Arrived, "arrived"); Scribe_Values.Look(ref WaitingForBed, "waitedForBed"); Scribe_Values.Look(ref Postponed, "postponed");
            Scribe_Values.Look(ref Dropped, "dropped"); Scribe_Values.Look(ref DroughtBreaks, "droughtBreaks");
        }
        public string Line() => $"planned {Planned}, thinned {ThinnedOut}, no faction {NoFaction}, arrived {Arrived}, waited for a bed {WaitingForBed}, postponed {Postponed}, dropped {Dropped}, drought breaks {DroughtBreaks}";
    }

    /// <summary>
    /// Arrival plan of one map (5.4, 5.13). Runs only while the colony has a guest bed (overnight guests) or a venue (day visitors);
    /// otherwise it is empty and does nothing at all (N08). Keeps a forecast of the next days for the guest overview.
    /// Rate = 1.0 groups/day × renown curve × capacity × arrival setting. The capacity is the one expected at the arrival time (guests that will have left
    /// by then free their beds, groups already planned take theirs), and a house that stays quiet with room to spare gets a group nudged in (drought breaker).
    /// </summary>
    public sealed class MapComponent_HH_GuestScheduler : MapComponent
    {
        List<PlannedGroup> forecast = new List<PlannedGroup>();
        int nextId = 1;
        bool everActive;
        int planHorizon = -1;
        /// <summary>Time of the next candidate group when it is drawn but still beyond the forecast window (-1 = none). Saved: redrawing it after a load
        /// would be statistically harmless (memoryless) but would take another number from the saved random stream, so a reloaded game would plan differently.</summary>
        int nextCandidate = -1;
        /// <summary>1.4.0 (PLAN §6.1): day visitors are their own Poisson stream with their own planning horizon and next candidate (saved, -1 = none;
        /// old saves start the day stream fresh). The fields above belong to the overnight stream.</summary>
        int dayPlanHorizon = -1, dayNextCandidate = -1;
        const int Never = int.MinValue;
        /// <summary>Last planned group that really arrived, when the plan woke up, and the last scheduler tick (drought breaker, 5.4). Ticks, or <see cref="Never"/>.</summary>
        int lastArrivalTick = Never, activeSince = Never, lastTickSeen = Never;
        /// <summary>What happened to the plan in this game: shown by the long run report and the dev overview.</summary>
        public SchedulerStats Counters = new SchedulerStats();
        /// <summary>Tests switch this on to collect one line per scheduler decision (long run diagnostics); null = off, no cost.</summary>
        public static List<string> DiagLog;
        /// <summary>Tests can switch the automatic scheduler off while they drive arrivals by hand.</summary>
        public static bool SuspendedForTests;

        public MapComponent_HH_GuestScheduler(Map map) : base(map) { }

        public IReadOnlyList<PlannedGroup> Forecast => forecast;
        public bool EverActive => everActive;

        /// <summary>Planned groups within the next <paramref name="days"/> days, soonest first.</summary>
        public List<PlannedGroup> GetForecast(int days = 5)
        {
            int limit = Find.TickManager.TicksGame + days * 60000;
            return forecast.Where(g => g.ArrivalTick <= limit).OrderBy(g => g.ArrivalTick).ToList();
        }

        /// <summary>Planned groups due within the next 24 hours and how many guests they bring (overview line).</summary>
        public void Next24Hours(out int groups, out int guests)
        {
            groups = guests = 0;
            int limit = Find.TickManager.TicksGame + 60000;
            foreach (var g in forecast) if (g.ArrivalTick <= limit) { groups++; guests += g.IsReturn ? g.Returning.Count : g.Size; }
        }

        public PlannedGroup NextArrival() => forecast.OrderBy(g => g.ArrivalTick).FirstOrDefault();

        /// <summary>Drops every planned return visit and releases the pinned world pawns (removal, tests).</summary>
        public void ClearAllReturns()
        {
            for (int i = forecast.Count - 1; i >= 0; i--) if (forecast[i].IsReturn) { GuestReturns.Unpin(forecast[i].Returning); forecast.RemoveAt(i); }
        }

        internal void ClearReturnsForTests() => ClearAllReturns();

#if HH_TESTS
        internal void ClearForecastForTests() { foreach (var g in forecast) GuestReturns.Unpin(g.Returning); forecast.Clear(); }
        internal PlannedGroup AddPlannedForTests(Faction f, int size, StayKind kind, int nights, int tick)
        { var g = new PlannedGroup { Id = nextId++, Faction = f, Size = size, Kind = kind, Nights = nights, ArrivalTick = tick }; forecast.Add(g); return g; }
        /// <summary>Pretends nobody has come for this many ticks (the plan woke up and the last arrival lies that far back).</summary>
        /// <summary>Tests: plans both streams afresh from now (forecast horizons and pending candidates reset).</summary>
        internal void TopUpForTests(bool night, bool day) { int now = Find.TickManager.TicksGame; planHorizon = dayPlanHorizon = now; nextCandidate = dayNextCandidate = -1; TopUp(now, night, day); }
        internal PlannedGroup PlanFirstForTests(StayKind kind) => PlanFirstGroup(Find.TickManager.TicksGame, 1f, kind, JRand.Stream("v140fx.first"));
        internal void HandleDueForTests(PlannedGroup g) => HandleDue(g, Find.TickManager.TicksGame);
        internal void MakeQuietForTests(int ticks) { int now = Find.TickManager.TicksGame; lastArrivalTick = now - ticks; activeSince = now - ticks; }
#endif

        /// <summary>Drops the planned return that brings this pawn back (pin cap). True if there was one.</summary>
        public bool DropReturnOf(Pawn p)
        {
            for (int i = forecast.Count - 1; i >= 0; i--)
                if (forecast[i].IsReturn && forecast[i].Returning.Contains(p)) { GuestReturns.Unpin(forecast[i].Returning); forecast.RemoveAt(i); return true; }
            return false;
        }

        /// <summary>An abandoned or destroyed map takes its return plans along: release the pins (A5).</summary>
        public override void MapRemoved()
        {
            base.MapRemoved();
            Guard.Run(ModuleId.Inn, "Inn.MapRemovedPins", () => { foreach (var g in forecast) GuestReturns.Unpin(g.Returning); forecast.Clear(); });
        }

        /// <summary>Adds a return visit to the plan (5.14). It arrives even if the regular plan is full.</summary>
        public PlannedGroup AddReturn(Faction f, List<Pawn> pawns, StayKind kind, int nights, int tick, VisitPurposeDef purpose = null, string focus = null)
        {
            var g = new PlannedGroup { Id = nextId++, Faction = f, Size = pawns.Count, Kind = kind, Nights = Math.Max(1, nights), Returning = new List<Pawn>(pawns) };
            // 1.4.0: a day group comes back for the same thing, in that venue's hours
            if (kind == StayKind.DayVisitor && purpose != null)
            {
                g.Purpose = purpose; g.Focus = focus;
                var d = DayModel.FocusOf(map, purpose, focus, float.MinValue);
                if (d != null && DayModel.Window(d, map, out float lo, out float hi)) { g.ArrivalTick = AlignToWindow(tick, lo, hi, null); forecast.Add(g); return g; }
            }
            g.ArrivalTick = AlignToHours(tick, kind, false);
            forecast.Add(g);
            return g;
        }

        public bool OvernightPossible => GuestBeds.CountOn(map) > 0;
        /// <summary>1.4.0: day tourists need a purpose that has something to offer (a ready venue of a purpose or an attraction); a lounge or a chapel nobody can pray in is no reason to come (N08).</summary>
        public bool DayVisitsPossible => HSettings.GetBool(InnSettings.DayVisitors) && (DayModel.AnyAvailable(map) || AnyPurposeVenue());

        bool AnyPurposeVenue()
        {
            var all = Venues.All(map);
            for (int i = 0; i < all.Count; i++) { var t = all[i].Type; if (t?.purpose != null && Modules.On(t.purpose.module) && !(t.defName.Contains("Chapel") && DayModel.States(map).Count == 0)) return true; }
            return false;
        }
        public bool Active => map.IsPlayerHome && (OvernightPossible || DayVisitsPossible);

        public override void MapComponentTick()
        {
            if (Find.TickManager.TicksGame % PerfMode.Interval(250) != 123) return;
            if (!Modules.On(ModuleId.Inn) || SuspendedForTests) return;
            Guard.Run(ModuleId.Inn, "Inn.Scheduler", Tick);
        }

        void Tick()
        {
            int now = Find.TickManager.TicksGame;
            // the plan was asleep (module off, suspended, no bed for a while): it starts a fresh quiet period instead of counting the whole sleep as a drought
            if (lastTickSeen != Never && now - lastTickSeen > 2500) { activeSince = now; nextCandidate = -1; dayNextCandidate = -1; }
            lastTickSeen = now;
            var door = GuestRegistry.Instance?.Door;
            bool night = OvernightPossible && (door == null || door.KindOk(StayKind.Overnight)), day = DayVisitsPossible && (door == null || door.KindOk(StayKind.DayVisitor));
            if (!map.IsPlayerHome || (!night && !day))
            {
                if (forecast.Count > 0) { foreach (var x in forecast) GuestReturns.Unpin(x.Returning); forecast.Clear(); HLog.Debug("Inn", "Forecast cleared: no guest bed and no venue on " + map); }
                planHorizon = -1; nextCandidate = -1; dayPlanHorizon = -1; dayNextCandidate = -1;
                return;
            }
            for (int i = forecast.Count - 1; i >= 0; i--)
            {
                var g = forecast[i];
                bool drop = g.Faction == null || g.Faction.defeated || (g.Kind == StayKind.Overnight && !night) || (g.Kind == StayKind.DayVisitor && !day);
                if (drop) { GuestReturns.Unpin(g.Returning); forecast.RemoveAt(i); }
            }
            if (!everActive)
            {
                everActive = true;
                var rng = JRand.Stream("inn.schedule");
                float d = (float)rng.Range(HSettings.Get(InnSettings.FirstGuestMinDays), Math.Max(HSettings.Get(InnSettings.FirstGuestMinDays), HSettings.Get(InnSettings.FirstGuestMaxDays)));
                d *= Pace.FirstGuest;   // 1.4.0: Relaxed ×2, Standard ×1.5, Busy/Custom ×1
                var kind = night ? StayKind.Overnight : StayKind.DayVisitor;
                var first = PlanFirstGroup(now, d, kind, rng);
                planHorizon = now + (int)(d * 60000);
                dayPlanHorizon = planHorizon;   // day visitors do not come before the first guests either
                HLog.Info("Inn", $"First guests planned for {map}: {first?.Describe(map)}");
                // B7: tell the player once when the first guests are due
                if (first != null && HSettings.GetBool(InnSettings.ArrivalNotice))
                    Messages.Message("HH.Inn.Msg.FirstGuestsEta".TranslateOr("Your first guests are on their way: {0}, expected {1}.")
                        .Replace("{0}", first.Faction?.Name ?? "?").Replace("{1}", first.Eta()), MessageTypeDefOf.PositiveEvent, false);
            }
            if (activeSince == Never) activeSince = now;
            TopUp(now, night, day);
            BreakDrought(now, night, day);
            for (int i = forecast.Count - 1; i >= 0; i--)
            {
                var g = forecast[i];
                if (g.ArrivalTick > now) continue;
                forecast.RemoveAt(i);
                HandleDue(g, now);
            }
            if (DiagLog != null && now % 2500 < 250) Diag($"state: beds {GuestBeds.CountOn(map)} free {GuestBeds.FreeOn(map).Count}, rate {RatePerDay(night, day):0.00}/day, forecast {forecast.Count}, last candidate {(planHorizon - now) / 60000f:0.0} d, candidates {CandidateFactions().Count}, {Counters.Line()}");
        }

        /// <summary>The very first group of a house: overnight in the afternoon, or (no guest bed) a day group that comes for something, like every other day group.</summary>
        PlannedGroup PlanFirstGroup(int now, float days, StayKind kind, RngStream rng)
        {
            var first = Plan(now + (int)(days * 60000), kind, rng);
            if (first != null && kind == StayKind.DayVisitor)
            {
                // 1.4.0: the first day group comes for something too (the old purposeless tourist could not gamble); nothing open long enough = no first group, the plan tops up later
                var fc = DayModel.Choose(map, rng);
                if (fc == null) { first = null; Counters.ThinnedOut++; }
                else { first.Purpose = fc.Purpose; first.Focus = fc.Focus; first.ArrivalTick = Math.Max(now + 2500, AlignToWindow(first.ArrivalTick, fc.Lo, fc.Hi, rng)); forecast.Add(first); Counters.Planned++; }
            }
            else if (first != null) { first.ArrivalTick = Math.Max(now + 2500, AlignToHours(first.ArrivalTick, kind, true)); forecast.Add(first); Counters.Planned++; }
            return first;
        }

        /// <summary>A planned group is due: it arrives, or is postponed (at most 3 times) and then dropped.</summary>
        void HandleDue(PlannedGroup g, int now)
        {
            var res = TryArrive(g, out string why);
            if (res == ArriveResult.Arrived) { Counters.Arrived++; lastArrivalTick = now; Diag($"arrived: {g.Describe(map)}"); return; }
            if (res == ArriveResult.Moot) { Diag($"moot: {g.Describe(map)} ({why})"); return; }
            if (res == ArriveResult.NoBed) Counters.WaitingForBed++;
            if (++g.Postponed <= 3)
            {
                Counters.Postponed++;
                // 1.4.0: a purpose group looks for a live draw again and waits for its hours (not for the union of all venues)
                var live = g.Kind == StayKind.DayVisitor && g.Purpose != null ? DayModel.FocusOf(map, g.Purpose, g.Focus, float.MinValue) : null;
                if (live != null && DayModel.Window(live, map, out float plo, out float phi)) { g.Focus = live.Id; g.ArrivalTick = AlignToWindow(now + 2500 * 8, plo, phi, null); }
                else g.ArrivalTick = AlignToHours(now + 2500 * 8, g.Kind, false);
                forecast.Add(g);
                Diag($"postponed ({why}): {g.Describe(map)}");
            }
            else
            {
                Counters.Dropped++; Diag($"dropped after 3 postponements ({why}): {g.Describe(map)}"); HLog.Debug("Inn", "Planned group dropped after 3 postponements: " + g.Describe(map)); GuestReturns.Unpin(g.Returning);
                // the digest hears of a turned-away group once, when it is dropped (not on every attempt)
                if (!g.SkipNoted && lastSkip != null) { g.SkipNoted = true; GuestRegistry.Instance?.NoteDaySkipped(lastSkip); }
            }
        }

        /// <summary>Renown curve: 0 → 0.9, 25 → 0.95, 50 → 1.0, 75 → 1.4, 100 → 1.8. The low end is nearly flat on purpose: a new house with a free bed
        /// must see guests at all (long run: 0.5-0.6 at renown 12-19 left days without arrivals); renown then shapes who comes, and the upper half the volume (9.3).</summary>
        public static float RenownCurve(float r)
        {
            float[] x = { 0, 25, 50, 75, 100 }, y = { 0.9f, 0.95f, 1f, 1.4f, 1.8f };
            r = Mathf.Clamp(r, 0, 100);
            for (int i = 0; i < 4; i++) if (r <= x[i + 1]) return Mathf.Lerp(y[i], y[i + 1], (r - x[i]) / (x[i + 1] - x[i]));
            return y[4];
        }

        public const float BaseRatePerDay = 1.0f;
        /// <summary>Base of the day-visitor stream (1.4.0). 1.0 keeps Busy equal to the 1.3.1 day rate; the day-tourist package (wave 2) calibrates
        /// its per-purpose formula against it (PLAN §6.1: Busy with 1-2 ready venues ≈ 1.3.1 × 1.5).</summary>
        public static float DayBaseRatePerDay = 2.2f;

        /// <summary>Night capacity share: any free guest bed gives 0.8, two or more 1.0 (the old 1/3 per bed starved single-bed houses).</summary>
        public static float NightCapacity(int freeBeds) => freeBeds <= 0 ? 0f : Mathf.Min(1f, 0.6f + 0.2f * freeBeds);

        /// <summary>Groups per day for this map right now (overnight + day visitors).</summary>
        public float RatePerDay(bool night, bool day) => RateFor(night, day, GuestBeds.FreeOn(map).Count);

        /// <summary>Overnight groups per day right now (0 when <paramref name="night"/> is false). Paced (Pace.NightRate).</summary>
        public float NightRatePerDay(bool night = true) => night ? NightRateFor(GuestBeds.FreeOn(map).Count) : 0f;

        /// <summary>Day-visitor groups per day right now (0 when <paramref name="day"/> is false). Paced (Pace.DayRate).</summary>
        public float DayRatePerDay(bool day = true) => day ? DayRateNow() : 0f;

        /// <summary>Groups per day with this many free guest beds (both streams).</summary>
        float RateFor(bool night, bool day, int freeBeds) => (night ? NightRateFor(freeBeds) : 0f) + (day ? DayRateNow() : 0f);

        /// <summary>The factor the overnight stream uses: renown curve × arrival setting × storyteller (F09: e.g. Hetty ×1.25).</summary>
        static float CommonFactor()
        {
            float renown = GuestRegistry.Instance?.Renown ?? GuestRegistry.StartRenown;
            return RenownCurve(renown) * HSettings.Get(InnSettings.ArrivalRate) * StorytellerHints.GuestArrivalFactor;
        }

        /// <summary>Overnight groups per day with this many free guest beds: base × capacity × common factor × pace (night column).</summary>
        float NightRateFor(int freeBeds) => BaseRatePerDay * NightCapacity(freeBeds) * CommonFactor() * Pace.NightRate;

        /// <summary>Day-visitor groups per day (1.4.0, PLAN §6.3): the per-purpose model (day base × reach × Σ share·appeal of the open draws × dayRate × arrival rate × storyteller) × pace (day column).</summary>
        float DayRateNow() => DayModel.Rate(map) * Pace.DayRate;

        /// <summary>
        /// Guest beds that should be free at <paramref name="tick"/>: every bed, minus overnight guests still booked then, minus planned
        /// overnight groups (return visits included) that cover that moment. A group planned for tomorrow must not be judged by tonight's full house.
        /// </summary>
        public int ProjectedFreeBeds(int tick)
        {
            int taken = 0;
            var reg = GuestRegistry.Instance;
            if (reg != null) foreach (var r in reg.OnMap(map)) if (r.Overnight && !r.Settled && r.PlannedLeaveTick > tick) taken++;
            foreach (var g in forecast)
                if (g.Kind == StayKind.Overnight && g.ArrivalTick <= tick && tick < g.ArrivalTick + g.Nights * 60000 + 20000) taken += g.IsReturn ? g.Returning.Count : g.Size;
            return Math.Max(0, GuestBeds.CountOn(map) - taken);
        }

        /// <summary>
        /// Plans groups up to the forecast horizon. 1.4.0: overnight guests and day visitors are two independent Poisson streams (PLAN §6.1).
        /// Overnight candidates fall at the full-house-empty rate and are thinned by the beds expected free at their arrival time (an inhomogeneous
        /// Poisson process): quiet beds give a steady stream, a full house nothing. On Busy this is the 1.3.1 process in distribution (it split one
        /// stream by capacity share, which is the same as two streams of those rates).
        /// </summary>
        void TopUp(int now, bool night, bool day)
        {
            int horizon = now + HSettings.GetInt(InnSettings.ForecastDays) * 60000;
            TopUpStream(now, horizon, StayKind.Overnight, night, ref planHorizon, ref nextCandidate, JRand.Stream("inn.schedule"));
            TopUpStream(now, horizon, StayKind.DayVisitor, day, ref dayPlanHorizon, ref dayNextCandidate, JRand.Stream("inn.schedule.day"));
        }

        void TopUpStream(int now, int horizon, StayKind kind, bool possible, ref int streamHorizon, ref int candidate, RngStream rng)
        {
            bool overnight = kind == StayKind.Overnight;
            float lmax = !possible ? 0f : overnight ? NightRateFor(GuestBeds.CountOn(map)) : DayRateNow();
            int guard = 0;
            while (guard++ < 80)
            {
                // nothing to plan right now (no beds, arrivals off): do NOT jump the horizon ahead, or the house stays dark for the whole forecast window
                // (long run: days 7-14 without a single arrival after a full house at planning time). It is looked at again every 250 ticks.
                if (lmax <= 0.0001f) { candidate = -1; break; }
                // The next candidate is drawn once and kept until it falls inside the forecast window. (Drawing it anew on every call and dropping it
                // when it overshot the window threw the candidate away: after the first fill the plan stalled, long run: up to 6 days without a group.)
                if (candidate >= 0 && candidate < now) candidate = -1;   // stale: the plan was asleep (module off, tests); never plan into the past
                if (candidate < 0)
                {
                    double gap = Math.Min(30.0, -Math.Log(Math.Max(1e-6, rng.NextDouble())) / lmax) * 60000.0;
                    candidate = (int)Math.Min(int.MaxValue / 2, Math.Max(streamHorizon, now) + Math.Max(2500.0, gap));
                }
                if (candidate > horizon) break;
                int raw = candidate;
                candidate = -1;
                // 1.4.0 (review of 1a): pace spacing first, then the bed check at the tick the group really arrives. Thinning at the unshifted tick
                // planned groups that spacing had moved behind a clash onto beds the plan already knew to be booked (NoBed, postponed, dropped).
                // 1.4.0: a day group first gets its purpose and focus (open long enough after the arrival), and arrives in that focus' hours
                DayChoice choice = null;
                if (!overnight)
                {
                    choice = DayModel.Choose(map, rng);
                    if (choice == null) { streamHorizon = Math.Max(streamHorizon, raw); Counters.ThinnedOut++; Diag("no purpose is open long enough"); continue; }
                }
                int at = Spaced(choice != null ? AlignToWindow(raw, choice.Lo, choice.Hi, rng) : AlignToHours(raw, kind, false, rng), kind, rng);
                if (choice != null) at = AlignToWindow(at, choice.Lo, choice.Hi, rng);
                streamHorizon = Math.Max(raw, at);
                int freeAt = overnight ? ProjectedFreeBeds(at) : 0;
                float lt = overnight ? NightRateFor(freeAt) : lmax;
                if (overnight && (freeAt <= 0 || rng.NextDouble() * lmax > lt)) { Counters.ThinnedOut++; continue; }
                var g = Plan(raw, kind, rng);
                if (g == null) { Counters.NoFaction++; Diag($"no faction can come at +{(raw - now) / 2500f:0.0} h: {WhyNobody()}"); continue; }
                g.ArrivalTick = at;
                if (choice != null) { g.Purpose = choice.Purpose; g.Focus = choice.Focus; }
                forecast.Add(g);
                Counters.Planned++;
                Diag($"planned: {g.Describe(map)} ({(overnight ? "free beds then " + freeAt + ", " : "")}rate {lt:0.00}/{lmax:0.00})");
            }
        }

        /// <summary>Pace spacing (Relaxed 8 h, Standard 4 h): a group of the same kind planned closer than that to another one is moved behind it.</summary>
        int Spaced(int tick, StayKind kind, RngStream rng)
        {
            int spacing = Pace.SpacingTicks;
            if (spacing <= 2500) return tick;
            for (int round = 0; round < 6; round++)
            {
                PlannedGroup clash = null;
                foreach (var o in forecast)
                    if (o.Kind == kind && Math.Abs(o.ArrivalTick - tick) < spacing && (clash == null || o.ArrivalTick > clash.ArrivalTick)) clash = o;
                if (clash == null) return tick;
                tick = AlignToHours(clash.ArrivalTick + spacing, kind, false, rng);
            }
            return tick;
        }

        /// <summary>
        /// Drought breaker: a house with room to spare that has seen nobody for far longer than its rate says is normal, and has nobody due within
        /// half a day, gets one group in the next hours. Pure chance (or a plan that lost its group) must not leave free beds empty for days.
        /// </summary>
        void BreakDrought(int now, bool night, bool day)
        {
            float lam = RatePerDay(night, day);
            if (lam <= 0.0001f) return;
            float tolerateDays = Mathf.Clamp(1.5f / lam, 1f, 15f);
            int quiet = now - Math.Max(lastArrivalTick, activeSince);   // activeSince is set before the first call
            if (quiet < tolerateDays * 60000f) return;
            foreach (var g in forecast) if (g.ArrivalTick <= now + 30000) return;
            var rng = JRand.Stream("inn.schedule");
            // the kind follows each stream's share of the (paced) rate right now; on Busy that is the 1.3.1 capacity share
            float lamN = NightRatePerDay(night), lamD = DayRatePerDay(day);
            var kind = night && (!day || rng.Chance(lamN / Math.Max(0.0001f, lamN + lamD))) ? StayKind.Overnight : StayKind.DayVisitor;
            int at = now + 2500 * 2;
            DayChoice choice = null;
            if (kind == StayKind.DayVisitor)
            {
                choice = DayModel.Choose(map, rng);
                if (choice == null) { Diag("drought, but no purpose is open long enough"); return; }
            }
            var rescue = Plan(at, kind, rng);
            if (rescue == null) { Counters.NoFaction++; Diag("drought, but nobody can come: " + WhyNobody()); return; }
            rescue.ArrivalTick = choice != null ? AlignToWindow(at, choice.Lo, choice.Hi, rng) : AlignToHours(at, kind, false, rng);
            if (choice != null) { rescue.Purpose = choice.Purpose; rescue.Focus = choice.Focus; }
            forecast.Add(rescue);
            Counters.Planned++; Counters.DroughtBreaks++;
            lastArrivalTick = now;   // look again after another full wait, not on the next scheduler tick
            Diag($"drought breaker after {quiet / 60000f:0.0} quiet days: {rescue.Describe(map)}");
            HLog.Info("Inn", $"Drought breaker on {map}: no arrivals for {quiet / 60000f:0.0} days with room to spare, planned {rescue.Describe(map)}");
        }

        public static void Diag(string line) { DiagLog?.Add($"tick {Find.TickManager.TicksGame} (day {Find.TickManager.TicksGame / 60000f:0.00}): {line}"); }

        /// <summary>Why no faction could be picked: one line per faction that is not allowed (diagnostics only).</summary>
        string WhyNobody()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var f in Find.FactionManager.AllFactionsListForReading)
            {
                if (f.IsPlayer || f.Hidden || f.temporary || !f.def.humanlikeFaction) continue;
                string why = WhyCannotVisit(f, map);
                if (sb.Length > 0) sb.Append("; ");
                sb.Append(f.Name).Append(": ").Append(why ?? "ok");
            }
            return sb.ToString();
        }

        /// <summary>The reason a faction cannot send guests now, or null when it can (mirrors <see cref="FactionCanVisit"/>).</summary>
        public static string WhyCannotVisit(Faction f, Map map)
        {
            if (f == null) return "none";
            if (f.IsPlayer) return "player";
            if (f.Hidden) return "hidden";
            if (f.defeated) return "defeated";
            if (f.temporary) return "temporary";
            if (!f.def.humanlikeFaction) return "not humanlike";
            if (f.HostileTo(Faction.OfPlayer)) return "hostile to us (goodwill " + f.PlayerGoodwill + ")";
            if (f.def.pawnGroupMakers == null || !f.def.pawnGroupMakers.Any(m => m.kindDef == PawnGroupKindDefOf.Peaceful || m.kindDef == PawnGroupKindDefOf.Trader)) return "no peaceful pawn group";
            if (map != null && NeutralGroupIncidentUtility.AnyBlockingHostileLord(map, f)) return "a hostile lord is on the map";
            return null;
        }

        PlannedGroup Plan(int tick, StayKind kind, RngStream rng)
        {
            int nights = 0;
            if (kind == StayKind.Overnight)
            {
                int lo = Math.Max(1, HSettings.GetInt(InnSettings.StayNightsMin)), hi = Math.Max(lo, HSettings.GetInt(InnSettings.StayNightsMax));
                nights = rng.Range(lo, hi + 1);
            }
            int stayTicks = kind == StayKind.Overnight ? nights * 60000 + 20000 : 15000;
            var f = PickFaction(tick, tick + stayTicks, rng);
            if (f == null) return null;
            float renown = GuestRegistry.Instance?.Renown ?? GuestRegistry.StartRenown;
            float years = Find.TickManager.TicksGame / 3600000f;
            int cap = Math.Min(6, HSettings.GetInt(InnSettings.MaxGroupSize));
            int paceCap = Pace.SizeCap; if (paceCap > 0) cap = Math.Min(cap, paceCap);   // 1.4.0: Relaxed 3, Standard 4
            int size = Mathf.Clamp(1 + rng.Poisson(1.0 + 0.015 * renown + 0.25 * Math.Min(years, 5)), 1, Math.Max(1, cap));
            return new PlannedGroup { Id = nextId++, Faction = f, Size = size, Kind = kind, ArrivalTick = tick, Nights = nights };
        }

        /// <summary>Overnight guests come in the afternoon (check-in hour … 19), day visitors during opening hours with time to spare. A time outside
        /// that window moves to 30 % into the next one, or (pace Relaxed/Standard, with <paramref name="rng"/>) to a random hour in it.</summary>
        int AlignToHours(int tick, StayKind kind, bool firstGroup, RngStream rng = null)
        {
            int lo, hi;
            if (kind == StayKind.Overnight) { lo = HSettings.GetInt(InnSettings.CheckInHour); hi = Math.Max(lo + 1, 19); }
            else { OpeningWindow(out lo, out hi); hi = Math.Max(lo + 1, hi - 4); }
            if (kind != StayKind.Overnight && hi > 24 && lo < 24) { /* wrap-aware window (casino 18-04 is 18..28): hours past midnight count as hour + 24 below */ }
            float hourAt = GenDate.HourFloat((long)(Find.TickManager.TicksAbs + (tick - Find.TickManager.TicksGame)), Find.WorldGrid.LongLatOf(map.Tile).x);
            float target = hourAt;
            if (hourAt < lo || hourAt >= hi)
            {
                float frac = rng != null && Pace.SpreadArrivals ? (float)rng.NextDouble() : 0.3f;
                target = (hourAt < lo ? 0f : 24f) + lo + (hi - lo) * frac;
            }
            return tick + (int)((target - hourAt) * 2500f);
        }

        /// <summary>The opening hours of the map's venues, wrap-aware (1.4.0: a casino 18-04 is 18..28 and no longer clipped to midnight): the longest run of open hours over all
        /// venues, 8..22 for an always-open one, fallback 10..20. <paramref name="close"/> may exceed 24.</summary>
        public void OpeningWindow(out int open, out int close)
        {
            if (!DayModel.UnionWindow(map, out open, out close)) { open = 10; close = 20; }
        }

        /// <summary>Moves an arrival into [lo, hi - 3.5 h] of a focus' opening run (hours of the day, wrap-aware): it stays when it is inside, else it goes to 30 % into the next such window
        /// (pace Relaxed/Standard with <paramref name="rng"/>: a random point in the first 60 %).</summary>
        int AlignToWindow(int tick, float lo, float hi, RngStream rng)
        {
            float hourAt = GenDate.HourFloat((long)(Find.TickManager.TicksAbs + (tick - Find.TickManager.TicksGame)), Find.WorldGrid.LongLatOf(map.Tile).x);
            float frac = rng != null && Pace.SpreadArrivals ? 0.6f * (float)rng.NextDouble() : 0.3f;
            if (!DayTourMath.AlignDelta(hourAt, lo, hi, DayTourMath.MinOpenHours, frac, out float delta)) return tick;
            return tick + (int)(delta * 2500f);
        }

        public static bool FactionCanVisit(Faction f, Map map)
        {
            if (f == null || f.IsPlayer || f.Hidden || f.defeated || f.temporary) return false;
            if (!f.def.humanlikeFaction || f.HostileTo(Faction.OfPlayer)) return false;
            if (f.def.pawnGroupMakers == null || !f.def.pawnGroupMakers.Any(m => m.kindDef == PawnGroupKindDefOf.Peaceful || m.kindDef == PawnGroupKindDefOf.Trader)) return false;
            if (map != null && NeutralGroupIncidentUtility.AnyBlockingHostileLord(map, f)) return false;
            return true;
        }

        /// <summary>Factions that may send guests right now (friendly enough, door policy, no hostile lord on the map).</summary>
        List<Faction> CandidateFactions()
        {
            var door = GuestRegistry.Instance?.Door;
            return Find.FactionManager.AllFactionsListForReading.Where(f => FactionCanVisit(f, map) && (door == null || door.FactionOk(f))).ToList();
        }

        /// <summary>Weighted by goodwill; never a faction hostile to one that will be (or is) here at the same time (5.8).</summary>
        Faction PickFaction(int from, int to, RngStream rng)
        {
            var cands = CandidateFactions();
            cands.RemoveAll(f => forecast.Any(g => g.Faction != null && g.Faction.HostileTo(f) && Overlaps(g, from, to)));
            if (cands.Count == 0) return null;
            float total = cands.Sum(f => FactionWeight(f, map));
            double roll = rng.NextDouble() * total;
            foreach (var f in cands) { roll -= FactionWeight(f, map); if (roll <= 0) return f; }
            return cands[cands.Count - 1];
        }

        /// <summary>Goodwill weight; when the underworld is in use on <paramref name="map"/> (N08: a facility exists), respectable factions × exp(−N/40),
        /// rough ones × (0.2 + N/50) (5.14 Whispers). Without a map the whispers do not count.</summary>
        public static float FactionWeight(Faction f, Map map = null)
        {
            float w = 1f + Mathf.Max(0, f.PlayerGoodwill) / 25f;
            if (Modules.On(ModuleId.Underworld) && Hearth.Underworld.Underworld.InUse(map))
                w *= GuestArrival.IsRoughFaction(f) ? Hearth.Underworld.Underworld.OutlawArrivalFactor : Hearth.Underworld.Underworld.RespectableArrivalFactor;
            return Mathf.Max(0.01f, w);
        }

        static bool Overlaps(PlannedGroup g, int from, int to)
        {
            int gEnd = g.ArrivalTick + (g.Kind == StayKind.Overnight ? g.Nights * 60000 + 20000 : 15000);
            return g.ArrivalTick < to && from < gEnd;
        }

        /// <summary>Enemies never together: any guest (or other lord) of a faction hostile to f on the map right now?</summary>
        public static bool EnemyPresent(Map map, Faction f)
        {
            var reg = GuestRegistry.Instance;
            if (reg != null) foreach (var r in reg.OnMap(map)) { var of = r.Pawn?.Faction; if (of != null && of != f && of.HostileTo(f) && r.Pawn.Spawned) return true; }
            foreach (var l in map.lordManager.lords) if (l.faction != null && l.faction != f && !l.faction.IsPlayer && l.faction.HostileTo(f) && !l.faction.HostileTo(Faction.OfPlayer) && l.ownedPawns.Count > 0) return true;
            return false;
        }

        enum ArriveResult { Arrived, NoBed, Closed, Refused, Moot }

        string lastSkip;   // "closed" / "full" when the last TryArrive turned a day group away (noted in the digest only if it is dropped)

        /// <summary>Fires the planned group. <paramref name="why"/> says what stopped it; Moot = nothing more to do (return visit with nobody left).</summary>
        ArriveResult TryArrive(PlannedGroup g, out string why)
        {
            why = null; lastSkip = null;
            var f = g.Faction;
            var door = GuestRegistry.Instance?.Door;
            if (door != null && !door.KindOk(g.Kind)) { why = "door policy refuses " + g.Kind; return ArriveResult.Refused; }
            if (!FactionCanVisit(f, map) || EnemyPresent(map, f) || (door != null && !door.FactionOk(f)))
            {
                var alt = Find.FactionManager.AllFactionsListForReading.Where(x => FactionCanVisit(x, map) && !EnemyPresent(map, x) && (door == null || door.FactionOk(x))).ToList();
                if (alt.Count == 0) { why = "no faction can come: " + (WhyCannotVisit(f, map) ?? (EnemyPresent(map, f) ? "an enemy is on the map" : "door policy")); return ArriveResult.Refused; }
                f = alt.RandomElement();
            }
            int size = g.Size;
            if (g.Kind == StayKind.Overnight)
            {
                int free = GuestBeds.FreeOn(map).Count;
                if (free <= 0) { why = "no free guest bed"; return ArriveResult.NoBed; }
                size = Math.Min(size, free);
            }
            else
            {
                float h = GenLocalDate.HourFloat(map);
                if (g.Purpose != null)
                {
                    // 1.4.0: it is the focus (or another draw of the purpose) that must be open, with time left
                    if (!DayModel.CanArrive(map, g.Purpose, g.Focus, out string cw)) { why = $"{g.Purpose.defName}: nothing of it is open now ({h:0.0} h)"; lastSkip = "closed"; return ArriveResult.Closed; }
                    var live = DayModel.FocusOf(map, g.Purpose, g.Focus, DayTourMath.MinOpenAtArrival); if (live != null) g.Focus = live.Id;   // a closed or removed focus: another draw of the purpose
                }
                else
                {
                    OpeningWindow(out int open, out int close);
                    float hh = h < open && h + 24f < close ? h + 24f : h;   // wrap-aware: 01:00 lies inside 18..28
                    if (hh < open || hh > close - 3) { why = $"venues closed ({h:0.0} h, open {open}-{close})"; return ArriveResult.Closed; }
                }
                // 1.4.0: the most day visitors at once by pace (Relaxed 6, Standard 9, Busy 12, Custom inn.dayMaxPresent)
                int room = Pace.DayMaxPresent - DayVisitorsPresent();
                if (room <= 0) { why = $"already {DayVisitorsPresent()} day visitors here (pace allows {Pace.DayMaxPresent})"; lastSkip = "full"; return ArriveResult.Closed; }
                size = Math.Min(size, room);
            }
            var req = new GuestArrivalRequest { Faction = f, Size = size, Kind = g.Kind, Nights = g.Nights, Purpose = g.Purpose, Focus = g.Focus };
            if (g.IsReturn)
            {
                if (f != g.Faction) { why = "a return visit is the same people or nobody"; return ArriveResult.Refused; }
                req.Returning = g.Returning.Where(p => GuestReturns.CanReturn(p, f)).Take(size).ToList();
                if (req.Returning.Count == 0) { GuestReturns.Unpin(g.Returning); why = "nobody left to come back"; return ArriveResult.Moot; } // drop quietly
                req.Size = req.Returning.Count;
            }
            bool ok = GuestArrival.TryFire(map, req) != null;
            if (ok) GuestReturns.Unpin(g.Returning);
            else why = "the arrival itself failed (see the Inn log)";
            return ok ? ArriveResult.Arrived : ArriveResult.Refused;
        }

        /// <summary>Day visitors on this map right now (not settled, spawned).</summary>
        public int DayVisitorsPresent()
        {
            int n = 0;
            var reg = GuestRegistry.Instance;
            if (reg != null) foreach (var r in reg.OnMap(map)) if (r.Kind == StayKind.DayVisitor && !r.Settled && r.Pawn != null && r.Pawn.Spawned) n++;
            return n;
        }

        public override void ExposeData()
        {
            Scribe_Collections.Look(ref forecast, "forecast", LookMode.Deep);
            Scribe_Values.Look(ref nextId, "nextId", 1);
            Scribe_Values.Look(ref everActive, "everActive");
            Scribe_Values.Look(ref planHorizon, "planHorizon", -1);
            Scribe_Values.Look(ref lastArrivalTick, "lastArrival", Never);
            Scribe_Values.Look(ref activeSince, "activeSince", Never);
            Scribe_Values.Look(ref lastTickSeen, "lastTickSeen", Never);
            Scribe_Values.Look(ref nextCandidate, "nextCandidate", -1);
            Scribe_Values.Look(ref dayPlanHorizon, "dayPlanHorizon", -1);
            Scribe_Values.Look(ref dayNextCandidate, "dayNextCandidate", -1);
            Scribe_Deep.Look(ref Counters, "stats");
            if (Scribe.mode == LoadSaveMode.PostLoadInit && Counters == null) Counters = new SchedulerStats();
            if (Scribe.mode == LoadSaveMode.PostLoadInit) { forecast = forecast ?? new List<PlannedGroup>(); forecast.RemoveAll(x => x == null || x.Faction == null); }
        }
    }
}
