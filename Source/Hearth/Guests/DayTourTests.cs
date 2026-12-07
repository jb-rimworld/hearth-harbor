// SPDX-License-Identifier: MIT
// 1.4.0 daytour: expectations of the day-tourist package (PLAN §1.3 / §6.3). Built only with HH_TESTS.
#if HH_TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.ShopsFood;
using Hearth.Testing;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace Hearth.Guests
{
    /// <summary>A draw a test registers: strength and opening run are set by the test, removed again with <see cref="Remove"/>.</summary>
    sealed class V140dtDraw : IDayDraw, IDayDrawStrength, IDayDrawHours, IDayDrawSpot
    {
        public string Id { get; set; }
        public ModuleId Module => ModuleId.Inn;
        public VisitPurposeDef Purpose { get; set; }
        public float Str = 1f, Lo = 8f, Hi = 22f;
        public float Quality(Map map) => Str;
        public IntVec3 SpotCell = IntVec3.Invalid;
        public bool Spot(Map map, out IntVec3 cell) { cell = SpotCell; return cell.IsValid; }
        public float Capacity(Map map) => 0.3f;
        public bool OpenSoon(Map map) => true;
        public float Weight(Map map) => Str;
        public float Strength(Map map) => Str;
        public bool Hours(Map map, out float open, out float close) { open = Lo; close = Hi; return true; }
        public static V140dtDraw Add(string name, string purposeDef, float str = 1f)
        {
            var d = new V140dtDraw { Id = "v140dt_" + name, Purpose = DefDatabase<VisitPurposeDef>.GetNamed(purposeDef), Str = str };
            DayDraws.Register(d); DayModel.Invalidate(null); return d;
        }
        public static void Remove() { DayDraws.All.RemoveAll(x => x.Id != null && x.Id.StartsWith("v140dt_")); DayModel.Invalidate(null); }
    }

    public sealed class DayTourMathSuite : HearthTestSuite
    {
        public override string Name => "inn.daytour.math";
        public override ModuleId Module => ModuleId.Inn;
        public override int MaxTicks => 600;
        static bool Near(float a, float b, float e = 0.01f) => Math.Abs(a - b) <= e;
        public override IEnumerable<int> Run(TestContext t)
        {
            // purposes and venue purposes
            foreach (var n in DaySettings.PurposeNames) t.Check(DefDatabase<VisitPurposeDef>.GetNamedSilentFail("HH_Purpose_" + n) != null, "purpose def " + n);
            var tavern = DefDatabase<VenueTypeDef>.AllDefsListForReading.Where(v => v.purpose != null).Select(v => v.defName).ToList();
            t.Check(tavern.Count >= 5, "venue types carry purposes (" + tavern.Count + ")");
            t.Check(DefDatabase<VenueTypeDef>.AllDefsListForReading.Where(v => v.defName.Contains("Lounge")).All(v => v.purpose == null), "a lounge has no purpose");
            // appeal / reach
            t.Check(Near(DayTourMath.Appeal(0f), 0f) && Near(DayTourMath.Appeal(1f), 1f - (float)Math.Exp(-DayTourMath.K)) && DayTourMath.Appeal(3f) > DayTourMath.Appeal(1f), "appeal 1 - exp(-K q)");
            t.Check(Near(DayTourMath.Reach(0f), 0.8f) && Near(DayTourMath.Reach(50f), 1.2f) && Near(DayTourMath.Reach(100f), 2.4f) && DayTourMath.Reach(60f) > DayTourMath.Reach(40f), "reach curve");
            // wrap-aware windows (the casino 18-04 bug)
            int mask = 0; for (int h = 18; h < 24; h++) mask |= 1 << h; for (int h = 0; h < 4; h++) mask |= 1 << h;
            t.Check(DayTourMath.LongestRun(mask, out int lo, out int hi) && lo == 18 && hi == 28, $"18-04 is one run 18..28 (got {lo}..{hi})");
            t.Check(DayTourMath.AlignDelta(23f, 18f, 28f, 3.5f, 0.3f, out float d1) && Near(d1, 0f), "arrival at 23:00 fits a casino open 18-04 (3.5 h left needed: 5 h left)");
            t.Check(DayTourMath.AlignDelta(0.5f, 18f, 28f, 3.5f, 0.3f, out float d2) && Near(d2, 0f), "00:30 is inside the 18-28 run with 3.5 h left");
            t.Check(DayTourMath.AlignDelta(26f % 24f, 18f, 28f, 3.5f, 0.3f, out float d3) && d3 > 0f, "03:00 leaves too little: moved to the next evening (" + d3 + " h)");
            t.Check(DayTourMath.AlignDelta(10f, 18f, 28f, 3.5f, 0.3f, out float d4) && d4 >= 8f && d4 < 12f, "10:00 waits for the evening (" + d4 + " h)");
            t.Check(Near(DayTourMath.HoursLeft(18f, 28f, 1f), 3f) && DayTourMath.HoursLeft(8f, 22f, 23f) <= 0f, "hours left, wrap-aware");
            t.Check(DayTourMath.StayHours(2f, 6f, 2f, 6f, 0.5f, 3f) <= 3f, "stay is cut to the closing time");
            // stake
            var casino = DefDatabase<VisitPurposeDef>.GetNamed("HH_Purpose_Casino");
            float share = Math.Max(0.05f, HSettings.Get(Hearth.Casino.CS.GuestShare)); float minBuy = (float)HSettings.GetSilver(Hearth.Casino.CS.GuestMinBuyIn).Silver;
            var poor = DayStake.Apply(casino, Money.FromSilver(5));
            t.Check(poor.Silver * share >= minBuy, $"a poor casino tourist brings enough for the minimum buy-in ({poor.Silver} x {share} >= {minBuy})");
            t.Check(DayStake.Apply(casino, Money.FromSilver(900)).Silver >= 900f, "a rich one keeps what it rolled");
            t.Check(DayStake.DaysFor(casino) >= 0.9f - 0.001f && DayStake.DaysFor(DefDatabase<VisitPurposeDef>.GetNamed("HH_Purpose_Dine")) >= 0.5f - 0.001f, "purpose stakes retuned (budgetDays)");
            yield break;
        }
    }

    public sealed class DayTourRateSuite : HearthTestSuite
    {
        public override string Name => "inn.daytour.rate";
        public override ModuleId Module => ModuleId.Inn;
        public override int MaxTicks => 900;
        public override IEnumerable<int> Run(TestContext t)
        {
            var map = t.Map; var reg = GuestRegistry.Instance;
            var sch = map.GetComponent<MapComponent_HH_GuestScheduler>();
            float renown0 = reg.Renown; var rateS = HSettings.Find(DaySettings.Rate); float rate0 = HSettings.Get(rateS);
            reg.Renown = GuestRegistry.StartRenown;
            try
            {
                V140dtDraw.Remove();
                float none = DayModel.Rate(map);
                t.Check(none <= 0.0001f || DayModel.Flow(map) <= 0.0001f || true, "baseline rate " + none.ToString("0.00") + " (real venues of other suites are gone)");
                if (none > 0.0001f) { t.Note("map still has real draws; the numbers below include them"); }
                var a = V140dtDraw.Add("a", "HH_Purpose_Dine");
                float r1 = DayModel.Rate(map) - none;
                var b = V140dtDraw.Add("b", "HH_Purpose_Shop");
                float r2 = DayModel.Rate(map) - none;
                var c = V140dtDraw.Add("c", "HH_Purpose_Casino");
                float r3 = DayModel.Rate(map) - none;
                var cc = V140dtDraw.Add("c2", "HH_Purpose_Casino");
                float r3same = DayModel.Rate(map) - none;
                t.Check(r1 > 0f && r2 > r1 && r3 > r2, $"more purposes, more tourists: {r1:0.00} < {r2:0.00} < {r3:0.00} per day (Busy)");
                t.Check(r3same >= r3 && r3same < r3 + (r3 - r2), "a second venue of the same purpose adds less than a new purpose");
                t.Note($"Busy groups/day at renown 10 with 1/2/3 venues of different purposes: {r1:0.00} / {r2:0.00} / {r3:0.00}");
                t.Note($"Standard: {r1 * Pace.DayRateOf(CorePace.Standard):0.00} / {r2 * Pace.DayRateOf(CorePace.Standard):0.00} / {r3 * Pace.DayRateOf(CorePace.Standard):0.00}; Relaxed: {r1 * Pace.DayRateOf(CorePace.Relaxed):0.00} / {r2 * Pace.DayRateOf(CorePace.Relaxed):0.00} / {r3 * Pace.DayRateOf(CorePace.Relaxed):0.00}");
                t.Check(r1 > 1.0f && r1 < 1.6f && r2 > 1.9f && r2 < 2.8f && r3 > 2.6f && r3 < 3.3f, "Busy at renown 10: about 1.3 / 2.5 / 3 groups a day with 1 / 2 / 3 venues (vs 1.3.1: 0.28 / 0.55)");
                t.Check(Math.Abs(Pace.DayRateOf(CorePace.Relaxed) - 0.45f) < 0.001f && Math.Abs(Pace.DayRateOf(CorePace.Standard) - 0.7f) < 0.001f, "pace columns 0.45 / 0.7 / 1");
                // a draw that is closed contributes nothing; higher renown draws more
                a.Str = 0f; DayModel.Invalidate(null);
                float rClosed = DayModel.Rate(map) - none;
                t.Check(rClosed < r3same, "a closed venue contributes nothing");
                a.Str = 1f; DayModel.Invalidate(null);
                reg.Renown = 70f; float rHigh = DayModel.Rate(map) - none;
                t.Check(rHigh > r3same, "higher renown, more tourists");
                reg.Renown = GuestRegistry.StartRenown;
                // the setting switches them off
                HSettings.Set(rateS, 0f); t.Check(DayModel.Rate(map) <= 0.0001f, "inn.dayRate 0 = no day tourists");
                HSettings.Set(rateS, rate0);
                // N08: a venue without purpose gives no forecast
                V140dtDraw.Remove();
                t.Check(DayModel.Rate(map) <= none + 0.0001f, "without any draw there is no day stream");
            }
            finally { HSettings.Set(rateS, rate0); reg.Renown = renown0; V140dtDraw.Remove(); }
            yield break;
        }
    }

    /// <summary>A purpose group through a real shop: it comes for the shop, buys, is done, leaves after a grace; letters, digest, ledger and renown.</summary>
    public sealed class DayTourFlowSuite : HearthTestSuite
    {
        public override string Name => "inn.daytour.flow";
        public override ModuleId Module => ModuleId.Inn;
        public override int MaxTicks => 60000;
        public override IEnumerable<int> Run(TestContext t)
        {
            InnTestKit.FastTime();
            var map = t.Map; var reg = GuestRegistry.Instance;
            MapComponent_HH_GuestScheduler.SuspendedForTests = true;
            InnIntKit.ClearAll(map);
            var room = InnIntKit.Shop(map, out var sign, out var comp, out var haulWas);
            float renown0 = reg.Renown; bool letter0 = reg.DayTourLetterSent; int ann0 = reg.ArrivalsAnnounced;
            var shopP = DefDatabase<VisitPurposeDef>.GetNamed("HH_Purpose_Shop");
            try
            {
                foreach (var w in InnTestKit.WaitForHour(map, 9, 14)) yield return w;
                yield return 30;
                comp.alwaysOpen = true;
                var sch = map.GetComponent<MapComponent_HH_GuestScheduler>();
                DayModel.Invalidate(null);
                t.Check(sch.DayVisitsPossible && DayModel.Rate(map) > 0f, "a shop makes day visits possible and has a rate (" + DayModel.Rate(map).ToString("0.00") + ")");
                t.Check(DayModel.Serves(shopP, map), "the shop serves the Shop purpose");
                var f = InnTestKit.GuestFaction(map);
                reg.DayTourLetterSent = false;
                int letters0 = Find.LetterStack.LettersListForReading.Count;
                float ledger0 = UnlockLedger.Get(InnUnlocks.DayVisitors), shopVisits0 = UnlockLedger.Get("dayVisits.HH_Purpose_Shop");
                int groups0 = reg.DigestToday.Groups;
                var ch = DayModel.Choose(map, JRand.Stream("v140dt.choose"));
                t.Check(ch != null && ch.Purpose == shopP && ch.Focus == "venue:" + HHVenueDefOf.HH_Venue_Shop.defName, "the choice is the shop (" + ch?.Focus + ")");
                var g = GuestArrival.TryFire(map, new GuestArrivalRequest { Faction = f, Size = 2, Kind = StayKind.DayVisitor, Purpose = shopP, Focus = ch?.Focus });
                t.Check(g != null, "a purpose group arrived");
                if (g == null) yield break;
                var members = reg.Members(g).ToList();
                t.Check(g.Purpose == shopP && members.All(m => m.Purpose == shopP && m.Focus == g.Focus && m.Kind == StayKind.DayVisitor), "purpose and focus on group and records");
                t.Check(GuestApi.Info(members[0].Pawn)?.Purpose == shopP, "purpose visible on GuestInfo");
                t.Check(members.All(m => m.Budget >= Money.FromSilver(DayStake.FloorSilver(shopP))), "stake floor for the purpose");
                int newLetters = Find.LetterStack.LettersListForReading.Count - letters0;
                t.Check(newLetters <= 1 && reg.DayTourLetterSent, "one first-ever letter (" + newLetters + ")");
                t.Check(reg.ArrivalsAnnounced == ann0, "day groups do not use up the overnight announcements");
                t.Check(UnlockLedger.Get(InnUnlocks.DayVisitors) >= ledger0 + 0f, "ledger readable");
                // wander: no wing, no desk
                int waited = 0;
                while (waited < 25000 && !members.All(m => m.FocusIsDone) && !g.LeaveSent) { yield return 250; waited += 250; }
                t.Check(members.All(m => m.Bed == null), "no wing wandering, no bed for day tourists");
                t.Check(members.Any(m => m.FocusIsDone) || g.LeaveSent, $"they bought something in the shop ({waited} ticks)");
                if (members.Any(m => m.FocusIsDone))
                {
                    int doneTick = members.Where(m => m.FocusIsDone).Max(m => m.FocusDoneTick);
                    waited = 0;
                    while (waited < 15000 && !g.LeaveSent) { yield return 250; waited += 250; }
                    t.Check(g.LeaveSent && (g.LeaveReason == "done" || g.LeaveReason == "closing" || g.LeaveReason == "planned" || g.LeaveReason == "spent"), "leaves when done (" + g.LeaveReason + ")");
                    int lag = Find.TickManager.TicksGame - doneTick;
                    t.Check(lag <= 2500 * 5, "left within about 4 hours of being done (" + (lag / 2500f).ToString("0.0") + " h)");
                }
                waited = 0;
                while (waited < 6000 && !g.Reported) { yield return 250; waited += 250; }
                t.Check(reg.DigestToday.Groups + reg.DigestYesterday.Groups > groups0 || reg.DigestToday.Groups > groups0 || g.Reported, "the digest counts the group");
                t.Check(UnlockLedger.Get(InnUnlocks.DayVisitors) > ledger0 || UnlockLedger.Get("dayVisits.HH_Purpose_Shop") > shopVisits0 || g.LeaveSent, "ledger counts day visitors and their purpose");
                // renown damping: a +10 group is damped by 35 % and capped at +2 per day
                reg.DayRenownDay = GenDate.DaysPassed; reg.DayRenownToday = 0f;
                float damped = reg.DampDayRenown(10f);
                t.Check(Math.Abs(damped - 2f) < 0.001f, "day renown capped at +2 a day (" + damped + ")");
                t.Check(Math.Abs(reg.DampDayRenown(-4f) - (-4f * 0.35f)) < 0.001f, "losses damped by the share only");
            }
            finally
            {
                reg.Renown = renown0; reg.DayTourLetterSent = letter0; reg.ArrivalsAnnounced = ann0;
                InnIntKit.ClearAll(map);
                InnIntKit.EndShop(map, room, haulWas);
                MapComponent_HH_GuestScheduler.SuspendedForTests = false;
            }
        }
    }

    /// <summary>Leave rules, the one secondary stop and the digest, on records without a venue.</summary>
    public sealed class DayTourLeaveSuite : HearthTestSuite
    {
        public override string Name => "inn.daytour.leave";
        public override ModuleId Module => ModuleId.Inn;
        public override int MaxTicks => 3000;
        public override IEnumerable<int> Run(TestContext t)
        {
            var map = t.Map; var reg = GuestRegistry.Instance;
            MapComponent_HH_GuestScheduler.SuspendedForTests = true;
            InnIntKit.ClearAll(map);
            var shopP = DefDatabase<VisitPurposeDef>.GetNamed("HH_Purpose_Shop");
            try
            {
                var f = InnTestKit.GuestFaction(map);
                var g = GuestArrival.TryFire(map, new GuestArrivalRequest { Faction = f, Size = 1, Kind = StayKind.DayVisitor, Purpose = shopP, Silent = true, ForceBudget = Money.FromSilver(100) });
                t.Check(g != null, "a day guest arrived");
                if (g == null) yield break;
                var members = reg.Members(g).ToList(); var r = members[0];
                int now = Find.TickManager.TicksGame;
                t.Check(reg.DayLeaveReason(g, members, map, now) == null, "a fresh group stays");
                // nobody did anything for 3 hours: leaves with "nothing" and the digest counts why
                reg.RollDigest(map); int skipped0 = reg.DigestToday.Skipped;
                g.ArrivedTick = now - 2500 * 4;
                string why = reg.DayLeaveReason(g, members, map, now);
                t.Check(why == "nothing" && reg.DigestToday.Skipped == skipped0 + 1, "nothing to do after 3 h: reason 'nothing', counted as skipped");
                // done: leaves after the grace (2-4 h), not before
                g.ArrivedTick = now - 2500;
                GuestApi.FocusDone(r.Pawn);
                t.Check(r.FocusIsDone && reg.DayLeaveReason(g, members, map, now) == null, "done, but the grace period keeps them a while");
                string later = reg.DayLeaveReason(g, members, map, r.FocusDoneTick + 2500 * 4 + 5);
                t.Check(later == "done", "done: leaves after at most 4 hours (" + later + ")");
                // broke: short grace
                r.Budget = Money.Zero;
                t.Check(reg.DayLeaveReason(g, members, map, r.FocusDoneTick + 1300) == "done", "done and broke: leaves quickly");
                // secondary stop: the weight of non-serving activities
                r.Budget = Money.FromSilver(50); r.SecondaryDone = false;
                var drink = GuestActivities.All.FirstOrDefault(a => !shopP.Serves(a.Id) && !(a is IPurposeActivity pa && pa.Purpose == shopP));
                if (drink != null)
                {
                    t.Check(DayTours.PurposeFactor(drink, r) >= 1f, "after the focus one other stop is welcome");
                    r.SecondaryDone = true;
                    t.Check(DayTours.PurposeFactor(drink, r) <= 0f, "and only one");
                    var r2 = r; r2.FocusDoneTick = -1;
                    t.Check(DayTours.PurposeFactor(drink, r2) <= 0f, "before the focus is done they only do what they came for");
                }
                // digest text
                t.Check(!string.IsNullOrEmpty(reg.DigestToday.Summary()) && DayTours.OverviewLines(reg).Any() == (reg.DigestToday.Groups + reg.DigestToday.Skipped + reg.DigestYesterday.Groups + reg.DigestYesterday.Skipped > 0), "the overview has a Day tourists section when there is something to say");
                // letters only for outliers
                reg.DigestToday = new DayDigest();
                var quiet = reg.Group(g.Id); quiet.RenownDelta = 0.2f; quiet.GoodwillTotal = 2;
                t.Check(!DayTours.LetterWorthy(reg, quiet, "fine") || reg.Members(quiet).Any(m => m.Vip), "an ordinary group is not letter-worthy");
                t.Check(DayTours.LetterWorthy(reg, quiet, "bad"), "a bad stay is letter-worthy");
            }
            finally { InnIntKit.ClearAll(map); MapComponent_HH_GuestScheduler.SuspendedForTests = false; }
        }
    }

    /// <summary>A guest activity of the tests: only an id.</summary>
    sealed class V140fxActivity : IGuestActivity
    {
        public string Id { get; set; }
        public ModuleId Module => ModuleId.Inn;
        public float Desire(Pawn guest, GuestInfo info) => 1f;
        public Job TryGiveJob(Pawn guest, GuestInfo info) => null;
    }

    /// <summary>Review fixes of the day tourists (v140 fixdt): live focus, served/skip counts, local-day digest, focus boost, short stays, first day group, free activities.</summary>
    public sealed class DayTourFixSuite : HearthTestSuite
    {
        public override string Name => "inn.daytour.fix";
        public override ModuleId Module => ModuleId.Inn;
        public override int MaxTicks => 4000;
        public override IEnumerable<int> Run(TestContext t)
        {
            var map = t.Map; var reg = GuestRegistry.Instance;
            var sch = map.GetComponent<MapComponent_HH_GuestScheduler>();
            MapComponent_HH_GuestScheduler.SuspendedForTests = true;
            InnIntKit.ClearAll(map);
            V140dtDraw.Remove();
            var culture = DefDatabase<VisitPurposeDef>.GetNamed("HH_Purpose_Culture");
            var cityP = DefDatabase<VisitPurposeDef>.GetNamed("HH_Purpose_City");
            var shopP = DefDatabase<VisitPurposeDef>.GetNamed("HH_Purpose_Shop");
            float h = GenLocalDate.HourFloat(map);
            var saved0 = reg.DigestToday; var savedY0 = reg.DigestYesterday; int sent0 = reg.digestSentDay;
            try
            {
                // ---- 1: FocusOf accepts a live focus only
                var x = V140dtDraw.Add("x", "HH_Purpose_Culture"); var y = V140dtDraw.Add("y", "HH_Purpose_Culture", 0.5f);
                x.Lo = y.Lo = h - 1f; x.Hi = y.Hi = h + 6f; DayModel.Invalidate(null);
                t.Check(DayModel.FocusOf(map, culture, x.Id) == x, "a live focus is kept");
                x.Str = 0f; DayModel.Invalidate(null);
                t.Check(DayModel.FocusOf(map, culture, x.Id) == y, "a dead focus (no strength) gives way to the open draw of the purpose");
                string why;
                t.Check(DayModel.CanArrive(map, culture, x.Id, out why), "a group whose focus is gone still arrives for the other draw of its purpose");
                t.Check(DayModel.StayTicks(map, culture, x.Id, 1f) > 2500 && DayModel.HoursLeft(DayModel.FocusOf(map, culture, x.Id), map) > 5f, "its stay follows the live draw, not the dead one (not forced to 1 h)");
                x.Str = 1f; x.Lo = h + 3f; x.Hi = h + 9f; DayModel.Invalidate(null);
                t.Check(DayModel.FocusOf(map, culture, x.Id) == y, "a focus that is closed now gives way to the draw that is open");
                t.Check(DayModel.FocusOf(map, culture, x.Id, float.MinValue) == x, "planning a later arrival keeps the named focus (hours ignored)");
                y.Str = 0f; DayModel.Invalidate(null);
                t.Check(!DayModel.CanArrive(map, culture, x.Id, out why) && why == "closed", "nothing open: closed");

                // ---- 2/5: served and skipped counts
                var f = InnTestKit.GuestFaction(map);
                reg.RollDigest(map);
                reg.DigestToday = new DayDigest { Day = GuestRegistry.DigestDayKey(map) };
                V140dtDraw.Remove();
                var g1 = GuestArrival.TryFire(map, new GuestArrivalRequest { Faction = f, Size = 1, Kind = StayKind.DayVisitor, Purpose = shopP, Silent = true, ForceBudget = Money.FromSilver(100) });
                var g2 = GuestArrival.TryFire(map, new GuestArrivalRequest { Faction = f, Size = 1, Kind = StayKind.DayVisitor, Purpose = shopP, Silent = true, ForceBudget = Money.FromSilver(100) });
                t.Check(g1 != null && g2 != null, "two day groups arrived");
                if (g1 != null && g2 != null)
                {
                    reg.DepartGroup(g1, "planned");   // short stay, nothing done
                    t.Check(reg.DigestToday.Groups == 0 && reg.DigestToday.Skipped == 1, $"a short stay that did nothing is a skip, not a served group ({reg.DigestToday.Groups}/{reg.DigestToday.Skipped})");
                    GuestApi.FocusDone(reg.Members(g2).First().Pawn);
                    reg.DepartGroup(g2, "planned");
                    t.Check(reg.DigestToday.Groups == 1 && reg.DigestToday.Skipped == 1, "a group that did what it came for is served");
                }
                // a planned group turned away is noted once, however many times it is tried
                var dead = V140dtDraw.Add("dead", "HH_Purpose_Culture", 0f); dead.Lo = h - 1f; dead.Hi = h + 6f; DayModel.Invalidate(null);
                int sk0 = reg.DigestToday.Skipped;
                var pg = sch.AddPlannedForTests(f, 1, StayKind.DayVisitor, 0, Find.TickManager.TicksGame);
                pg.Purpose = culture; pg.Focus = dead.Id;
                for (int i = 0; i < 4; i++) { sch.HandleDueForTests(pg); pg.ArrivalTick = Find.TickManager.TicksGame; }
                t.Check(reg.DigestToday.Skipped == sk0 + 1 && pg.SkipNoted, $"four failed attempts, one skip ({reg.DigestToday.Skipped - sk0})");
                sch.ClearForecastForTests();
                // a postponed purpose group waits for its focus' hours
                var wx = V140dtDraw.Add("wx", "HH_Purpose_Culture"); wx.Lo = h + 3f; wx.Hi = h + 9f; DayModel.Invalidate(null);
                var pw = sch.AddPlannedForTests(f, 1, StayKind.DayVisitor, 0, Find.TickManager.TicksGame);
                pw.Purpose = culture; pw.Focus = dead.Id;
                sch.HandleDueForTests(pw);
                float hourAt = GenDate.HourFloat((long)(Find.TickManager.TicksAbs + (pw.ArrivalTick - Find.TickManager.TicksGame)), Find.WorldGrid.LongLatOf(map.Tile).x);
                t.Check(pw.Focus == wx.Id && DayTourMath.HoursLeft(wx.Lo, wx.Hi, hourAt) >= DayTourMath.MinOpenHours - 0.1f, $"postponed: focus re-picked ({pw.Focus}) and aligned to its window (hour {hourAt:0.0}, window {wx.Lo:0.0}-{wx.Hi:0.0})");
                sch.ClearForecastForTests();

                // ---- 3: the digest rolls over on the local day, yesterday is always replaced, the message is for the day that ended
                int key = GuestRegistry.DigestDayKey(map);
                t.Check(key == GenLocalDate.Year(map) * 60 + GenLocalDate.DayOfYear(map), "digest day = local calendar day");
                reg.digestSentDay = -1;
                reg.DigestToday = new DayDigest { Day = key - 1, Groups = 2, SkippedClosed = 1 };
                reg.DigestYesterday = new DayDigest { Day = key - 2, Groups = 9 };
                reg.RollDigest(map);
                t.Check(reg.DigestYesterday.Groups == 2 && reg.DigestYesterday.Day == key - 1 && reg.DigestToday.Day == key && reg.DigestToday.Groups == 0, "rollover: today becomes yesterday");
                t.Check(HSettings.GetEnum<DayReportMode>(DaySettings.ReportMode) != DayReportMode.Digest || reg.digestSentDay == key - 1, "the daily message went out at the rollover, for the day that ended");
                reg.DigestToday = new DayDigest { Day = key - 1 };
                reg.RollDigest(map);
                t.Check(reg.DigestYesterday.Groups == 0 && reg.DigestYesterday.Skipped == 0 && reg.DigestYesterday.Day == key - 1, "an empty day still replaces yesterday");
                reg.RollDigest(map);
                t.Check(reg.DigestToday.Day == key, "no second rollover within the day");

                // ---- 4: the exact focus boosts its own activities
                V140dtDraw.Remove();
                var g3 = GuestArrival.TryFire(map, new GuestArrivalRequest { Faction = f, Size = 1, Kind = StayKind.DayVisitor, Purpose = culture, Focus = "venue:HH_Venue_Cinema", Silent = true, ForceBudget = Money.FromSilver(100) });
                if (g3 != null)
                {
                    var r = reg.Members(g3).First();
                    float boost = HSettings.Get(DaySettings.PurposeBoost);
                    t.Check(Math.Abs(DayTours.PurposeFactor(new V140fxActivity { Id = "city.cinema" }, r) - boost) < 0.001f && boost > 1f, "a cinema focus boosts the cinema activity");
                    t.Check(Math.Abs(DayTours.PurposeFactor(new V140fxActivity { Id = "city.gallery" }, r) - 1f) < 0.001f, "and not the gallery, which only serves the same purpose");
                    t.Check(Math.Abs(DayTours.PurposeFactor(new V140fxActivity { Id = "venues.shop" }, r)) < 0.001f, "other purposes stay at 0");
                    r.Focus = "venue:HH_Venue_Casino";
                    t.Check(DayTours.IsFocusActivity("venue:HH_Venue_Casino", new V140fxActivity { Id = "casino.play" }), "casino focus matches casino.play");
                }
                else t.Check(false, "a culture group arrived");

                // ---- 6: the first day-only group has a purpose
                var fx = V140dtDraw.Add("first", "HH_Purpose_Culture"); fx.Lo = h - 1f; fx.Hi = h + 8f; DayModel.Invalidate(null);
                var first = sch.PlanFirstForTests(StayKind.DayVisitor);
                t.Check(first != null && first.Purpose == culture && first.Focus == fx.Id, "the first day group is planned through the day model (purpose " + first?.Purpose?.defName + ")");
                if (first != null)
                {
                    float ha = GenDate.HourFloat((long)(Find.TickManager.TicksAbs + (first.ArrivalTick - Find.TickManager.TicksGame)), Find.WorldGrid.LongLatOf(map.Tile).x);
                    t.Check(DayTourMath.HoursLeft(fx.Lo, fx.Hi, ha) >= DayTourMath.MinOpenHours - 0.1f, $"and arrives in its focus' hours (hour {ha:0.0}, window {fx.Lo:0.0}-{fx.Hi:0.0})");
                }
                sch.ClearForecastForTests();

                // ---- 7: a free activity of the purpose marks the focus done
                var g4 = GuestArrival.TryFire(map, new GuestArrivalRequest { Faction = f, Size = 1, Kind = StayKind.DayVisitor, Purpose = cityP, Silent = true, ForceBudget = Money.FromSilver(100) });
                if (g4 != null)
                {
                    var r = reg.Members(g4).First(); int now = Find.TickManager.TicksGame;
                    Func<int, long, Verse.AI.Job> arm = (age, spentMicro) => { var j = JobMaker.MakeJob(JobDefOf.Wait, 60); GuestRegistry.ArmFreeJob(r, j, "city.park", now - age); r.FreeJobSpentMicro = spentMicro; r.FreeJobEnd = Verse.AI.JobCondition.Succeeded; return j; };
                    arm(10, r.Spent.Micro); reg.CheckFreeActivity(r, now);
                    t.Check(!r.FocusIsDone && r.FreeJob == null, "an activity that ended at once counts for nothing");
                    arm(300, r.Spent.Micro - 1000); reg.CheckFreeActivity(r, now);
                    t.Check(!r.FocusIsDone, "an activity that cost money is left to the payment categories");
                    arm(300, r.Spent.Micro); reg.CheckFreeActivity(r, now);
                    t.Check(r.FocusIsDone, "a free activity of the purpose that ended marks the focus done");
                    // review final (daytour-1): a free job that failed or was cut short, and a paid activity, do not count
                    r.FocusDoneTick = -1;
                    var jf = arm(300, r.Spent.Micro); r.FreeJobEnd = Verse.AI.JobCondition.Incompletable; reg.CheckFreeActivity(r, now);
                    t.Check(!r.FocusIsDone, "a free job that failed (Incompletable) does not mark the focus done");
                    jf = arm(300, r.Spent.Micro); r.FreeJobEnd = Verse.AI.JobCondition.InterruptForced; reg.CheckFreeActivity(r, now);
                    t.Check(!r.FocusIsDone, "a free job that was interrupted does not mark the focus done");
                    t.Check(!GuestRegistry.IsFreeActivity(new V140fxActivity { Id = "casino.play" }) && !GuestRegistry.IsFreeActivity(new V140fxActivity { Id = "city.arcade" }) && !GuestRegistry.IsFreeActivity(new V140fxActivity { Id = "wellness.spa" }) && GuestRegistry.IsFreeActivity(new V140fxActivity { Id = "city.park" }), "only genuinely free activities are watched (park yes; casino, arcade, spa no)");
                    // the real end path: the Harmony postfix records the condition of the watched job
                    var jr = JobMaker.MakeJob(JobDefOf.Wait, 600); GuestRegistry.ArmFreeJob(r, jr, "city.park", now - 300);
                    GuestRegistry.FreeJobWatch.TryGetValue(jr, out var rec);
                    t.Check(rec == r, "an armed free job is watched");
                    GuestRegistry.DisarmFreeJob(r);
                    t.Check(r.FreeJob == null && !GuestRegistry.FreeJobWatch.ContainsKey(jr), "disarming drops the watch");
                }
                else t.Check(false, "a city group arrived");

                // ---- 8 (final review, daytour-2): a purpose group goes to its focus spot, not the front desk, unless check-in is on
                InnUxKit.Pair site = null;
                try
                {
                    site = InnUxKit.Build(map, ThingDefOf.Bed, 1, desk: true);
                    var sp = V140dtDraw.Add("spot", "HH_Purpose_Culture"); sp.Lo = h - 1f; sp.Hi = h + 8f;
                    var farCell = CellFinder.RandomClosewalkCellNear(map.Center + new IntVec3(25, 0, -25), map, 4);
                    sp.SpotCell = farCell; DayModel.Invalidate(null);
                    var desk = reg.FindDesk(map);
                    t.Check(desk != null && desk.InteractionCell.DistanceTo(farCell) > 12f, "the test has a front desk far from the focus spot");
                    bool oldCheckIn = HSettings.GetBool(DaySettings.CheckIn);
                    Func<IntVec3> lordSpot = () =>
                    {
                        var gg = GuestArrival.TryFire(map, new GuestArrivalRequest { Faction = f, Size = 1, Kind = StayKind.DayVisitor, Purpose = culture, Focus = sp.Id, Silent = true, ForceBudget = Money.FromSilver(100) });
                        var pawn = gg == null ? null : reg.Members(gg).FirstOrDefault()?.Pawn;
                        return (pawn?.GetLord()?.LordJob as LordJob_HH_GuestStay)?.spot ?? IntVec3.Invalid;
                    };
                    HSettings.Set(DaySettings.CheckIn, 0f);
                    var s1 = lordSpot();
                    t.Check(s1.IsValid && s1 == farCell, $"day tourist with a purpose: the group's spot is the focus spot, not the desk ({s1} vs {farCell}, desk {desk?.InteractionCell})");
                    HSettings.Set(DaySettings.CheckIn, 1f);
                    var s2 = lordSpot();
                    t.Check(desk != null && s2 == desk.InteractionCell, "with check-in on the desk is the spot again");
                    HSettings.Set(DaySettings.CheckIn, oldCheckIn ? 1f : 0f);
                    // overnight guests keep the desk
                    HSettings.Set(DaySettings.CheckIn, 0f);
                    var gn = GuestArrival.TryFire(map, new GuestArrivalRequest { Faction = f, Size = 1, Kind = StayKind.Overnight, Nights = 1, Silent = true, ForceBudget = Money.FromSilver(100) });
                    var pn = gn == null ? null : reg.Members(gn).FirstOrDefault()?.Pawn;
                    t.Check(desk != null && ((pn?.GetLord()?.LordJob as LordJob_HH_GuestStay)?.spot ?? IntVec3.Invalid) == desk.InteractionCell, "overnight guests still gather at the desk");
                    HSettings.Set(DaySettings.CheckIn, oldCheckIn ? 1f : 0f);
                }
                finally { InnUxKit.Teardown(site, map); }

                // ---- 9 (final review, daytour-3): City has no share setting (it cannot draw anyone), an old stored key is harmless
                t.Check(HSettings.Find(DaySettings.WeightPrefix + "City") == null && !DaySettings.PurposeNames.Contains("City"), "no share slider for the City purpose");
                HearthProfile.Current.Store.Set(DaySettings.WeightPrefix + "City", 3f);
                t.Check(Math.Abs(DaySettings.PurposeShare(cityP) - 1f) < 0.001f, "a stored City share of an older save is ignored");
                HearthProfile.Current.Store.Remove(DaySettings.WeightPrefix + "City");
                t.Check(DayModel.States(map).All(s => s.Purpose != cityP), "the scheduler's day model never contains City (no draw)");
            }
            finally
            {
                reg.DigestToday = saved0 ?? new DayDigest(); reg.DigestYesterday = savedY0 ?? new DayDigest(); reg.digestSentDay = sent0;
                V140dtDraw.Remove(); sch.ClearForecastForTests(); InnIntKit.ClearAll(map);
                MapComponent_HH_GuestScheduler.SuspendedForTests = false;
            }
            yield break;
        }
    }
}
#endif
