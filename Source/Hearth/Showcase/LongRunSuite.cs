// SPDX-License-Identifier: MIT
// Long run: builds the showcase hotel, then plays 15 in-game days at maximum speed with normal guest arrivals and working colonists.
// Logs one row per day (guests, nights, income, renown, ledger, errors, TPS …), checks the invariants at the end and writes a CSV + markdown
// report next to HH_TEST_OUT. Not a normal test (ExplicitOnly): HH_TEST=longrun, see tools/longrun/run_longrun.sh. Compiled only with HH_TESTS.
// Env: HH_LONGRUN_DAYS=<n> shortens the run (default 15) for quick tries.
// 1.4.0: runs on the game's DEFAULT pace and unlock mode (Relaxed, Guests; the harness's Busy/Research is undone first) and reports pace, unlock mode,
// overnight groups and day-tourist groups (by purpose) per day, unlock steps with the day they were earned, and every letter by def and origin.
//   HH_LONGRUN_FRESH=1 (or suite "longrun.fresh")  a fresh small inn (4 guest beds, front desk, one tavern sign) instead of the showcase hotel,
//                      no research finished up front, no forced guests
//   HH_LONGRUN_NOFORCE=1     no forced guests on day 0 (always on in the fresh variant)
//   HH_LONGRUN_KEEP_RESEARCH=1  do not finish the mod's research up front (always on in the fresh variant)
//   HH_LONGRUN_COUNTER=1     fresh variant: add one shop counter to the tavern
//   HH_LONGRUN_PACE=Relaxed|Standard|Busy|Custom, HH_LONGRUN_UNLOCK=Full|Off|Guests   run on another setting (default: the game's default)
#if HH_TESTS
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;
using Hearth.Casino;
using Hearth.Guests;
using Hearth.Kitchen;
using Hearth.Testing;
using Silverline;

namespace Hearth.Showcase
{
    public sealed class LongRunFreshSuite : LongRunSuite
    {
        public override string Name => "longrun.fresh";
        protected override bool Fresh => true;
    }

    public class LongRunSuite : HearthTestSuite
    {
        public override string Name => "longrun";
        protected virtual bool Fresh => Environment.GetEnvironmentVariable("HH_LONGRUN_FRESH") == "1";
        static bool EnvOn(string n) => Environment.GetEnvironmentVariable(n) == "1";
        public override bool ExplicitOnly => true;
        public override int MaxTicks => 1400000;

        const int Poll = 60;           // ticks between two samples
        const int Upkeep = 2500;       // ticks between two upkeep rounds (refuel, food)
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        sealed class Seen { public int Worst; public int First, Last, Nights, NightsPlanned, PlannedLeave; public StayKind Kind; public string Name; public bool Gone; public GuestPhase Phase; public int LeavingSince = -1; }

        sealed class Row
        {
            public int Day;               // 0 = build day (partial), 1..N = full days
            public int LedgerDay;
            public int Present, Arrived, Left, Nights, DishesCooked, DishesSold, Claims, Pawns, Colonists, Errors, Warns;
            public double Till, Bank, Income, Renown, Whispers, Satisfaction, CasinoHouse, Premiums, Benefits, SalesTakings, Ledger, Tps;
            public int SatSamples;
            // scheduler (end of day state, and what happened during the day)
            public int FreeBeds, Beds, Forecast, GroupsPlanned, GroupsArrived, GroupsPostponed, GroupsDropped, DroughtBreaks, ThinnedOut, NoFaction;
            public double Rate;
            public string IncomeByCat = "";
            // 1.4.0 pace report
            public int NightGroups, DayGroups, NightGuests, DayGuests, LettersHH, LettersOther, MessagesHH;
            public Dictionary<string, int> DayByPurpose = new Dictionary<string, int>();
            public Dictionary<string, int> LettersByDef = new Dictionary<string, int>();
            public double GP, Overnight, DayVisitors, Stars; public string StepsToday = "";
            public Dictionary<string, double> Cats = new Dictionary<string, double>();
        }

        Map map; TestContext T; ShowcaseBuilder b;
        readonly List<Row> rows = new List<Row>();
        readonly Dictionary<int, Seen> seen = new Dictionary<int, Seen>();
        readonly HashSet<int> platesSeen = new HashSet<int>();
        readonly List<string> problems = new List<string>();      // first occurrences of invariant breaks
        readonly List<string> upkeepLog = new List<string>();
        int refuels, foodAssists, rawTopUps, returns, shelfStacks;
        readonly Dictionary<int, string> stuckSeen = new Dictionary<int, string>();
        bool reportWritten;
        string firstPausedAt, firstImbalanceAt;
        int errorsAtStart;

        // per-day accumulators
        int dArrived, dLeft, dNights, dCooked, dSatN; double dSat;
        int dNightGroups, dDayGroups, dNightGuests, dDayGuests, dLettersHH, dLettersOther, dMessagesHH;
        readonly Dictionary<string, int> dPurpose = new Dictionary<string, int>(), dLetterDefs = new Dictionary<string, int>();
        readonly HashSet<int> groupsSeen = new HashSet<int>();
        readonly HashSet<long> countedPawns = new HashSet<long>();
        readonly Dictionary<string, int> stepEarnedAt = new Dictionary<string, int>();     // step id -> tick (as seen by the poll)
        readonly List<string> stepsToday = new List<string>();
        int runStart;
        string paceUsed, modeUsed, effectiveModeUsed, variantNote;
        int salesAtDayStart, claimsAtDayStart, errAtDayStart, warnAtDayStart; double takingsAtDayStart, premAtDayStart, benAtDayStart;
        long tsAtDayStart; int tickAtDayStart;
        SchedulerStats schedAtDayStart = new SchedulerStats();

        static int Days
        {
            get { int n; return int.TryParse(Environment.GetEnvironmentVariable("HH_LONGRUN_DAYS"), out n) && n > 0 && n <= 60 ? n : 15; }
        }

        static double Ins(Func<InsuranceComponent, double> f)
        {
            var c = InsuranceComponent.Instance; if (c == null) return 0; return f(c);
        }

        // ------------------------------------------------------------------------------------------------- run
        public override IEnumerable<int> Run(TestContext t)
        {
            T = t; map = t.Map; b = new ShowcaseBuilder();
            errorsAtStart = HLog.ErrorCount;
            int days = Days;
            bool fresh = Fresh;
            Harmony harmony = null;
            try
            {
                MapComponent_HH_GuestScheduler.SuspendedForTests = false;
                MapComponent_HH_GuestScheduler.DiagLog = new List<string>();
                UseDefaults();
                harmony = HookLetters();
                if (fresh)
                {
                    variantNote = "fresh small inn: 4 guest beds, a front desk and one tavern sign" + (EnvOn("HH_LONGRUN_COUNTER") ? " + a shop counter" : "") + ", no power, no bank; research NOT finished up front; no forced guests";
                    foreach (var w in b.BuildFresh(t, EnvOn("HH_LONGRUN_COUNTER"))) yield return w;
                    DisableThreats();
                    yield return 30;
                }
                else
                {
                    if (EnvOn("HH_LONGRUN_KEEP_RESEARCH")) T.Note("research of the mod NOT finished up front (HH_LONGRUN_KEEP_RESEARCH)"); else FinishResearch();
                    variantNote = "showcase hotel (3 guest rooms = 3 double beds, 5 venues)" + (EnvOn("HH_LONGRUN_KEEP_RESEARCH") ? "" : ", the mod's research finished up front") + (EnvOn("HH_LONGRUN_NOFORCE") ? ", no forced guests" : ", two guest groups forced on day 0");
                    yield return 5;
                    foreach (var w in b.Build(t, true, true)) yield return w;
                    DisableThreats();
                    ReachCheck();
                    AddBills();
                    yield return 30;
                }

                // --- day 1: the only forced guests, so the inn is not empty while the scheduler warms up (first natural guests: FirstGuestMinDays)
                var f = InnTestKit.GuestFaction(map);
                t.Check(f != null, "friendly faction for guests: " + f?.Name);
                int forced = 0;
                if (f != null && !fresh && !EnvOn("HH_LONGRUN_NOFORCE"))
                    foreach (var (size, kind, nights, silver) in new[] { (2, StayKind.Overnight, 2, 700), (3, StayKind.DayVisitor, 1, 500) })
                    {
                        var g = GuestArrival.TryFire(map, new GuestArrivalRequest { Faction = f, Size = size, Kind = kind, Nights = nights, ForcePod = true, ForceBudget = Money.FromSilver(silver), Silent = true });
                        if (g != null) forced++;
                        yield return 30;
                    }
                t.Note("forced guest groups on day 0: " + forced + " (no forced guests after this)");

                int start = runStart = Find.TickManager.TicksGame;
                int nextBoundary = (start / 60000 + 1) * 60000;
                BeginDay(start);
                t.Note($"start tick {start}, first day boundary {nextBoundary}, running {days} full days, colonists {b.Cols.Count}, map {map.Size}");
                int nextUpkeep = start + Upkeep, polls = 0;
                string lastCpu = null;
                while (rows.Count <= days)
                {
                    yield return Poll;
                    int now = Find.TickManager.TicksGame;
                    SamplePoll(now, ++polls);
                    if (now >= nextUpkeep) { nextUpkeep = now + Upkeep; DoUpkeep(now); }
                    if (now >= nextBoundary)
                    {
                        var row = CloseDay(now, nextBoundary / 60000 - 1);
                        rows.Add(row);
                        t.Note(DayLine(row));
                        WriteFiles(false);
                        nextBoundary += 60000;
                        BeginDay(now);
                    }
                    lastCpu = null;
                }
            }
            finally
            {
                // runs on completion, exception and timeout (the runner disposes the coroutine)
                try { if (harmony != null) harmony.UnpatchAll(harmony.Id); } catch { }
                lettersHook = null;
                if (!reportWritten) { try { Finish(); } catch (Exception e) { T.Log("report failed: " + e); } }
            }
        }

        // ------------------------------------------------------------------------------------------------- setup helpers
        /// <summary>The harness starts every suite on Busy + Research (the 1.3.1 behaviour); this run measures the defaults a new game gets.</summary>
        void UseDefaults()
        {
            try
            {
                string ps = Environment.GetEnvironmentVariable("HH_LONGRUN_PACE"), us = Environment.GetEnvironmentVariable("HH_LONGRUN_UNLOCK");
                var paceSetting = HSettings.Find(Pace.Key); var modeSetting = HSettings.Find(CoreSettings.ResearchModeKey);
                if (!ps.NullOrEmpty() && Enum.TryParse(ps, true, out CorePace p)) HSettings.Set(Pace.Key, (int)p); else if (paceSetting != null) HSettings.Reset(paceSetting);
                if (!us.NullOrEmpty() && Enum.TryParse(us, true, out CoreResearchMode m)) HSettings.Set(CoreSettings.ResearchModeKey, (int)m); else if (modeSetting != null) HSettings.Reset(modeSetting);
            }
            catch (Exception e) { T.Note("could not reset pace/unlock mode to the defaults: " + e.Message); }
            paceUsed = Pace.Current.ToString(); modeUsed = Unlocks.Mode.ToString(); effectiveModeUsed = Unlocks.EffectiveMode.ToString();
            T.Note($"pace {paceUsed}, unlock mode {modeUsed} (effective {effectiveModeUsed}); night factor {Pace.NightRate:0.00}, day factor {Pace.DayRate:0.00}");
            bool custom = !Environment.GetEnvironmentVariable("HH_LONGRUN_PACE").NullOrEmpty() || !Environment.GetEnvironmentVariable("HH_LONGRUN_UNLOCK").NullOrEmpty();
            if (!custom)
            {
                T.Check(Pace.Current == CorePace.Relaxed, "default pace is Relaxed: " + paceUsed);
                T.Check(Unlocks.EffectiveMode == CoreResearchMode.Guests, "default unlock mode is Guests (effective): " + effectiveModeUsed);
            }
        }

        // ---- letters: every letter any code sends, with the first frame of ours on the stack as its origin
        static LongRunSuite lettersHook;
        static readonly string[] Ours = { "Hearth", "Hearth.Core", "Silverline" };
        Harmony HookLetters()
        {
            lettersHook = this;
            var h = new Harmony("hh.longrun.letters." + Guid.NewGuid().ToString("N").Substring(0, 6));
            try
            {
                var m = typeof(LetterStack).GetMethods(BindingFlags.Public | BindingFlags.Instance).FirstOrDefault(x => x.Name == "ReceiveLetter" && x.GetParameters().Length > 0 && x.GetParameters()[0].ParameterType == typeof(Letter));
                if (m != null) h.Patch(m, prefix: new HarmonyMethod(typeof(LongRunSuite).GetMethod(nameof(LetterPrefix), BindingFlags.NonPublic | BindingFlags.Static)));
                else T.Note("could not hook LetterStack.ReceiveLetter(Letter ...): letters are counted from the letter stack instead");
                var mm = typeof(Messages).GetMethods(BindingFlags.Public | BindingFlags.Static).FirstOrDefault(x => x.Name == "Message" && x.GetParameters().Length > 0 && x.GetParameters()[0].ParameterType == typeof(Message));
                if (mm != null) h.Patch(mm, prefix: new HarmonyMethod(typeof(LongRunSuite).GetMethod(nameof(MessagePrefix), BindingFlags.NonPublic | BindingFlags.Static)));
            }
            catch (Exception e) { T.Note("letter hook failed: " + e.Message); }
            return h;
        }

        static string OriginOurs()
        {
            try
            {
                var st = new System.Diagnostics.StackTrace(2, false);
                for (int i = 0; i < st.FrameCount; i++)
                {
                    var mt = st.GetFrame(i).GetMethod(); var dt = mt?.DeclaringType; if (dt == null) continue;
                    string an = dt.Assembly.GetName().Name;
                    if (Array.IndexOf(Ours, an) >= 0) return (dt.DeclaringType ?? dt).Name + "." + mt.Name;
                }
            }
            catch { }
            return null;
        }

        static void LetterPrefix(Letter __0)
        {
            var s = lettersHook; var let = __0; if (s == null || let == null) return;
            try
            {
                string origin = OriginOurs(), def = let.def?.defName ?? "?", label = let.Label.ToString();
                if (origin != null) { s.dLettersHH++; s.dLetterDefs.TryGetValue(def, out int n); s.dLetterDefs[def] = n + 1; s.hhLetterLines.Add($"HH letter day {(Find.TickManager.TicksGame - s.runStart) / 60000f:0.0}: [{def}] {label} (from {origin})"); }
                else { s.dLettersOther++; s.otherLetters.TryGetValue(def + " " + label, out int n); s.otherLetters[def + " " + label] = n + 1; }
            }
            catch { }
        }

        static void MessagePrefix()
        {
            var s = lettersHook; if (s == null) return;
            try { if (OriginOurs() != null) s.dMessagesHH++; } catch { }
        }
        readonly Dictionary<string, int> otherLetters = new Dictionary<string, int>();
        readonly List<string> hhLetterLines = new List<string>();

        void FinishResearch()
        {
            int n = 0;
            try
            {
                foreach (var d in DefDatabase<ResearchProjectDef>.AllDefsListForReading.Where(x => x.defName.StartsWith("HH_") || x.defName.StartsWith("SL_") || x.tab != null && (x.tab.defName == "HH_Hospitality" || x.tab.defName == "HH_Banking")).ToList())
                    if (!d.IsFinished) { Find.ResearchManager.FinishProject(d, false, null, false); n++; }
            }
            catch (Exception e) { T.Note("research: " + e.Message); }
            T.Note("research of the mod finished up front (hospitality + banking tabs): " + n + " projects (the run measures the finished hotel, not the research path)");
        }

        void ReachCheck()
        {
            try
            {
                var from = b.P(20, -3);   // the plaza in front of the entrance
                var parms = TraverseParms.For(TraverseMode.PassDoors, Danger.Deadly, false);
                foreach (var (name, x, z) in new[] { ("entrance door", 20, 0), ("lobby", 20, 6), ("restaurant", 7, 5), ("restaurant stations row", 7, 9), ("casino", 34, 5), ("corridor", 20, 12), ("room 1", 3, 17), ("room 2", 9, 17), ("room 3", 15, 17), ("spa", 24, 17), ("bank", 35, 17) })
                {
                    var c = b.P(x, z);
                    bool ok = map.reachability.CanReach(from, c, PathEndMode.OnCell, parms);
                    T.Check(ok, $"{name} reachable from the plaza ({c}, standable={c.Standable(map)})");
                }
                foreach (var th in map.listerBuildings.allBuildingsColonist.Where(x => x.def.defName.StartsWith("HH_Station_") || x.def.defName == "HH_ShopCounter" || x.def.defName == "HH_FrontDesk").Take(14))
                {
                    var ic = th.InteractionCell;
                    bool ok = map.reachability.CanReach(from, ic, PathEndMode.OnCell, parms);
                    T.Check(ok, $"{th.def.defName} at {th.Position} rot {th.Rotation}: interaction cell {ic} reachable (standable={ic.Standable(map)}, blockers=[{string.Join(",", ic.GetThingList(map).Select(q => q.def.defName))}])");
                }
            }
            catch (Exception e) { T.Note("reach check: " + e.Message); }
        }

        void DisableThreats()
        {
            try { Find.Storyteller.difficulty.threatScale = 0f; } catch (Exception e) { T.Note("threatScale: " + e.Message); }
            int n = 0;
            try
            {
                // threatScale 0 alone does not stop raids or mad animals: switch every threat incident off (this process only, the test profile is isolated)
                foreach (var d in DefDatabase<IncidentDef>.AllDefsListForReading)
                    if (d.category == IncidentCategoryDefOf.ThreatBig || d.category == IncidentCategoryDefOf.ThreatSmall || d.category == IncidentCategoryDefOf.DeepDrillInfestation || d.defName.StartsWith("Infestation") || d.defName.Contains("Manhunter") || d.defName.Contains("Revenge"))
                    { if (d.baseChance > 0f || d.baseChanceWithRoyalty > 0f) n++; d.baseChance = 0f; d.baseChanceWithRoyalty = 0f; }
            }
            catch (Exception e) { T.Note("threat incidents: " + e.Message); }
            T.Note("raids, mad animals and other threat incidents switched off (threatScale 0, " + n + " incident defs zeroed) so the run measures the hotel, not defence");
        }

        static readonly string[] StockNames = { "RawPotatoes", "RawRice", "RawCorn", "RawBerries", "Meat_Muffalo", "Meat_Boomalope", "Milk", "EggChickenUnfertilized", "RawAgave" };

        void AddBills()
        {
            int added = 0;
            try
            {
                foreach (var th in map.listerBuildings.allBuildingsColonist.OfType<Building_WorkTable>().Where(x => x.def.defName.StartsWith("HH_Station_")).ToList())
                {
                    int n = 0;
                    if (!th.InteractionCell.Standable(map)) { T.Note("skipping " + th.def.defName + ": interaction cell blocked"); continue; }
                    foreach (var r in th.def.AllRecipes)
                    {
                        if (n >= 2) break;
                        if (!r.defName.StartsWith("HH_Cook_") || r.defName.EndsWith("_Fine") || r.defName.EndsWith("_Signature") || !r.AvailableNow) continue;
                        // only dishes whose every ingredient class matches something the pantry restock provides (otherwise the bill just waits)
                        if (r.ingredients.Any(ing => !ing.filter.AllowedThingDefs.Any(d => StockNames.Contains(d.defName)))) continue;
                        var bill = (Bill_Production)r.MakeNewBill();
                        bill.repeatMode = BillRepeatModeDefOf.TargetCount; bill.targetCount = 3;
                        try { bill.SetStoreMode(BillStoreModeDefOf.DropOnFloor); } catch { }
                        th.BillStack.AddBill(bill); n++; added++;
                    }
                }
            }
            catch (Exception e) { T.Note("bills: " + e.Message); }
            foreach (var p in map.mapPawns.FreeColonistsSpawned)
            {
                var cook = DefDatabase<WorkTypeDef>.GetNamedSilentFail("Cooking");
                T.Note($"cook check {p.LabelShort}: Cooking disabled={p.WorkTypeIsDisabled(cook)} priority={p.workSettings.GetPriority(cook)} skill={p.skills.GetSkill(SkillDefOf.Cooking).Level} manhunter/incapable={p.Downed}");
            }
            T.Note("kitchen bills added: " + added + " (do-until 3 plates, Everyday quality)");
            T.Check(added > 0, "at least one dish bill could be set up");
        }

        // ------------------------------------------------------------------------------------------------- upkeep
        void DoUpkeep(int now)
        {
            try
            {
                if (!Fresh) shelfStacks += b.Restock();
                foreach (var th in b.fuelled)
                    if (th.Spawned) { var rf = th.TryGetComp<CompRefuelable>(); if (rf != null && rf.FuelPercentOfMax < 0.4f) { rf.Refuel(rf.Props.fuelCapacity); refuels++; } }
                // colonists' own food: top up the pantry when it is nearly empty (the run is about the hotel, not about farming)
                float nut = 0f;
                foreach (var th in map.listerThings.ThingsInGroup(ThingRequestGroup.FoodSourceNotPlantOrTree))
                    if (th.def.IsNutritionGivingIngestible && th.TryGetComp<CompDish>() == null && !th.def.IsDrug) nut += th.stackCount * th.GetStatValue(StatDefOf.Nutrition);
                if (nut < 12f)
                {
                    var at = b.P(7, 6);
                    foreach (var (name, count) in new[] { ("MealSimple", 12), ("RawPotatoes", 75), ("RawRice", 75), ("Meat_Muffalo", 75), ("RawCorn", 75), ("RawBerries", 75), ("Milk", 50), ("EggChickenUnfertilized", 40) })
                    {
                        var d = DefDatabase<ThingDef>.GetNamedSilentFail(name); if (d == null) continue;
                        var th = ThingMaker.MakeThing(d); th.stackCount = Math.Min(count, d.stackLimit);
                        GenPlace.TryPlaceThing(th, at, map, ThingPlaceMode.Near);
                    }
                    rawTopUps++;
                    upkeepLog.Add($"tick {now}: pantry had {nut:0.0} nutrition, restocked (meals + raw food)");
                }
                foreach (var p in map.mapPawns.FreeColonistsSpawned)
                    if (p.needs?.food != null && p.needs.food.CurLevelPercentage < 0.05f)
                    {
                        p.needs.food.CurLevelPercentage = 0.6f; foodAssists++;
                        upkeepLog.Add($"tick {now}: {p.LabelShort} was starving, fed once");
                    }
            }
            catch (Exception e) { T.Note("upkeep: " + e.Message); }
            try
            {
                // the showcase hotel has no cooling or heating: keep the staff alive in summer/winter (the run is about the hotel, not climate control)
                foreach (var p in map.mapPawns.FreeColonistsSpawned)
                    foreach (var h in p.health.hediffSet.hediffs.Where(h => h.def == HediffDefOf.Heatstroke || h.def == HediffDefOf.Hypothermia).ToList())
                        if (h.Severity > 0.2f) { h.Severity = 0.05f; heatAssists++; }
            }
            catch { }
            BillDiag(now);
            DiagColonists(now);
            try
            {
                foreach (var l in Find.LetterStack.LettersListForReading.ToList())
                {
                    string lab = l.Label.ToString();
                    if (letterLog.Count < 60 && !lab.Contains("arrive")) letterLog.Add($"tick {now}: letter [{l.def.defName}] {lab}");
                    Find.LetterStack.RemoveLetter(l);
                }
                Messages.Clear();
            }
            catch { }
            ThreatWatch(now);
        }

        int threatsRemoved, heatAssists;
        readonly List<string> letterLog = new List<string>();
        readonly HashSet<string> threatKinds = new HashSet<string>();
        void ThreatWatch(int now)
        {
            try
            {
                foreach (var p in map.mapPawns.AllPawnsSpawned)
                {
                    if (p.IsColonist || GuestApi.IsGuest(p)) continue;
                    bool hostile = p.HostileTo(Faction.OfPlayer) || (p.MentalStateDef != null && p.MentalStateDef.defName.StartsWith("Manhunter"));
                    if (!hostile) continue;
                    string key = (p.Faction?.Name ?? "wild") + "/" + p.kindDef.defName + (p.MentalStateDef != null ? "/" + p.MentalStateDef.defName : "");
                    if (threatKinds.Add(key)) letterLog.Add($"tick {now}: hostile on the map (removed): {key} (e.g. {p.LabelShort})");
                    threatsRemoved++;
                    try { p.Destroy(); } catch { }
                }
            }
            catch { }
        }

        static WorkTypeDef CookWT => DefDatabase<WorkTypeDef>.GetNamed("Cooking");
        int billDiagLines, wgLines;
        void BillDiag(int now)
        {
            if (billDiagLines >= 14 || (now / Upkeep) % 6 != 0) return;
            try
            {
                var ws = map.listerBuildings.allBuildingsColonist.OfType<Building_WorkTable>().Where(x => x.def.defName.StartsWith("HH_Station_") && x.BillStack.Count > 0).ToList();
                foreach (var th in ws.Take(3))
                {
                    var bill = th.BillStack.Bills[0] as Bill_Production;
                    if (bill == null) continue;
                    int have = bill.recipe.WorkerCounter.CountProducts(bill);
                    T.Note($"bill diag @{now}: {th.def.defName} '{bill.recipe.defName}' shouldNow={bill.ShouldDoNow()} suspended={bill.suspended} products={have}/{bill.targetCount} powered={th.TryGetComp<CompPowerTrader>()?.PowerOn} usable={th.CanWorkWithoutPower}");
                    billDiagLines++;
                    var wgd = DefDatabase<WorkGiverDef>.GetNamedSilentFail("HH_DoBillsKitchen");
                    if (wgLines < 6 && wgd?.Worker is WorkGiver_Scanner wg)
                        foreach (var cookP in map.mapPawns.FreeColonistsSpawned.Take(3))
                        {
                            string why = "";
                            try { var job = wg.JobOnThing(cookP, th, false); why = job == null ? "no job" : "JOB " + job.def.defName; if (job == null) why += $" (has={wg.HasJobOnThing(cookP, th, false)}, forbidden={th.IsForbidden(cookP)}, reach={cookP.CanReach(th, PathEndMode.InteractionCell, Danger.Some)}, reserve={cookP.CanReserve(th)}, cookDisabled={cookP.WorkTypeIsDisabled(CookWT)}, prio={cookP.workSettings.GetPriority(CookWT)}, curjob={cookP.CurJob?.def.defName})"; }
                            catch (Exception e) { why = "threw " + e.Message; }
                            wgLines++;
                            T.Note($"  workgiver {th.def.defName} for {cookP.LabelShort}: {why}");
                        }
                }
            }
            catch (Exception e) { T.Note("bill diag: " + e.Message); billDiagLines += 5; }
        }

        readonly Dictionary<int, string> lastDiag = new Dictionary<int, string>();
        int diagLines, battleNotes;
        /// <summary>Logs a colonist whenever its state changes in a way that matters (dead, downed, mental break, hunger, tired, new serious hediff).</summary>
        void DiagColonists(int now)
        {
            try
            {
                foreach (var p in b.Cols)
                {
                    string st;
                    if (p.Dead) st = "DEAD: " + string.Join(", ", p.health.hediffSet.hediffs.Select(h => h.def.defName + " " + h.Severity.ToString("0.00", Inv)));
                    else
                    {
                        string hs = string.Join(",", p.health.hediffSet.hediffs.Where(h => h.Visible && (h.def.isBad || h.Severity > 0.3f)).Select(h => h.def.defName + ":" + h.Severity.ToString("0.0", Inv)).Take(6));
                        float food = p.needs?.food?.CurLevelPercentage ?? -1f, rest = p.needs?.rest?.CurLevelPercentage ?? -1f;
                        st = $"spawned={p.Spawned} downed={p.Downed} mental={p.InMentalState} starving={food < 0.05f} exhausted={rest < 0.05f} hediffs=[{hs}] hp={p.health.summaryHealth.SummaryHealthPercent:0.00}";
                    }
                    if (lastDiag.TryGetValue(p.thingIDNumber, out var old) && old == st) continue;
                    lastDiag[p.thingIDNumber] = st;
                    if (diagLines++ < 40) T.Note($"colonist {p.LabelShort} @{now}: {st}");
                    if (!p.Dead && p.health.summaryHealth.SummaryHealthPercent < 0.9f && battleNotes++ < 12)
                    {
                        try
                        {
                            var bat = Find.BattleLog.Battles.OrderByDescending(x => x.CreationTimestamp).FirstOrDefault(x => x.Concerns(p));
                            var ents = bat?.Entries.Where(e => e.Concerns(p)).Reverse().Take(3).Select(e => e.ToGameStringFromPOV(p, false)).ToList();
                            if (ents != null && ents.Count > 0) T.Note($"  damage to {p.LabelShort}: " + string.Join(" | ", ents));
                        }
                        catch (Exception e) { T.Note("battle log: " + e.Message); }
                    }
                }
            }
            catch (Exception e) { T.Note("diag: " + e.Message); }
        }

        // ------------------------------------------------------------------------------------------------- sampling
        void BeginDay(int now)
        {
            dArrived = dLeft = dNights = dCooked = dSatN = 0; dSat = 0;
            dNightGroups = dDayGroups = dNightGuests = dDayGuests = dLettersHH = dLettersOther = dMessagesHH = 0; dPurpose.Clear(); dLetterDefs.Clear(); stepsToday.Clear();
            salesAtDayStart = Restaurant.TotalSales; takingsAtDayStart = Restaurant.TotalTakings.Silver;
            claimsAtDayStart = InsuranceComponent.Instance?.claims.Count ?? 0;
            premAtDayStart = Ins(c => c.contracts.Sum(x => x.premiumPaid)); benAtDayStart = Ins(c => c.contracts.Sum(x => x.benefitPaid));
            errAtDayStart = HLog.ErrorCount; warnAtDayStart = HLog.WarnCount;
            tsAtDayStart = Stopwatch.GetTimestamp(); tickAtDayStart = now;
            var c = SchedulerOf()?.Counters;
            if (c != null) schedAtDayStart = new SchedulerStats { Planned = c.Planned, ThinnedOut = c.ThinnedOut, NoFaction = c.NoFaction, Arrived = c.Arrived, WaitingForBed = c.WaitingForBed, Postponed = c.Postponed, Dropped = c.Dropped, DroughtBreaks = c.DroughtBreaks };
        }

        MapComponent_HH_GuestScheduler SchedulerOf() => map?.GetComponent<MapComponent_HH_GuestScheduler>();

        void SamplePoll(int now, int poll)
        {
            var reg = GuestRegistry.Instance;
            if (reg != null)
            {
                var present = new HashSet<int>();
                foreach (var r in reg.OnMap(map).ToList())
                {
                    present.Add(r.PawnId);
                    if (r.Kind != StayKind.Lodger)
                    {
                        if (groupsSeen.Add(r.GroupId))
                        {
                            if (r.Kind == StayKind.Overnight) dNightGroups++;
                            else { dDayGroups++; string pn = r.Purpose?.defName.Replace("HH_Purpose_", "") ?? "none"; dPurpose.TryGetValue(pn, out int k); dPurpose[pn] = k + 1; }
                        }
                        if (!countedPawns.Contains(r.PawnId * 100000L + r.GroupId)) { countedPawns.Add(r.PawnId * 100000L + r.GroupId); if (r.Kind == StayKind.Overnight) dNightGuests++; else dDayGuests++; }
                    }
                    if (!seen.TryGetValue(r.PawnId, out var s))
                    {
                        seen[r.PawnId] = s = new Seen { First = now, Kind = r.Kind, Name = r.Pawn?.LabelShort ?? ("#" + r.PawnId) };
                        dArrived++;
                    }
                    if (s.Gone) { s.Gone = false; s.First = now; s.Nights = 0; s.LeavingSince = -1; dArrived++; returns++; }   // same pawn, new visit (return visit)
                    s.Last = now; s.Kind = r.Kind; s.NightsPlanned = r.NightsPlanned; s.PlannedLeave = r.PlannedLeaveTick; s.Phase = r.Phase;
                    if (r.Phase == GuestPhase.Leaving && s.LeavingSince < 0) s.LeavingSince = now;
                    int stayNow = now - s.First, lim = Math.Max(3, s.NightsPlanned + 1) * 60000;
                    if (s.Kind != StayKind.Lodger && stayNow > lim && stayNow > s.Worst) { s.Worst = stayNow; stuckSeen[r.PawnId] = $"{s.Name} ({s.Kind}, planned {s.NightsPlanned} nights, phase {s.Phase}, checked in {r.CheckedIn}) present for {stayNow / 60000f:0.0} days"; }
                    if (r.NightsPaid > s.Nights) { dNights += r.NightsPaid - s.Nights; s.Nights = r.NightsPaid; }
                    if (r.CheckedIn || r.Kind != StayKind.Overnight) { dSat += r.Satisfaction; dSatN++; }
                }
                foreach (var kv in seen) if (!kv.Value.Gone && !present.Contains(kv.Key)) { kv.Value.Gone = true; dLeft++; }
            }
            if (poll % 2 == 0)
            {
                try
                {
                    foreach (var d in DefDatabase<DishDef>.AllDefsListForReading.Select(x => x.plateDef).Where(x => x != null).Distinct())
                        foreach (var th in map.listerThings.ThingsOfDef(d))
                            if (th.TryGetComp<CompDish>()?.dish != null && platesSeen.Add(th.thingIDNumber)) dCooked++;
                }
                catch (Exception e) { HLog.Once("longrun.plates", LogLevel.Warn, "LongRun", "plate sampling: " + e.Message); }
            }
            try
            {
                foreach (var id in UnlockLedger.Earned.ToList())
                    if (!stepEarnedAt.ContainsKey(id)) { int et = UnlockLedger.EarnedTick(id); stepEarnedAt[id] = et; stepsToday.Add(id); T.Note($"unlock step {id} earned at tick {et} = day {(et - runStart) / 60000f:0.00} of the run (guest points {InnUnlocks.Points():0.0}, overnight {UnlockLedger.Get(InnUnlocks.Overnight):0}, day visitors {UnlockLedger.Get(InnUnlocks.DayVisitors):0})"); }
            }
            catch (Exception e) { HLog.Once("longrun.steps", LogLevel.Warn, "LongRun", "step sampling: " + e.Message); }
            var led = Ledger.Current;
            if (led != null && led.SumAll() != 0 && firstImbalanceAt == null)
            { firstImbalanceAt = "tick " + now + " sum " + new Money(led.SumAll()).ToStringFull(); problems.Add("ledger imbalance at " + firstImbalanceAt); T.Note("PROBLEM ledger imbalance at " + firstImbalanceAt); }
            if (Guard.Paused.Any() && firstPausedAt == null)
            { firstPausedAt = "tick " + now + ": " + string.Join("; ", Guard.PauseReasons); problems.Add("module paused at " + firstPausedAt); T.Note("PROBLEM module paused at " + firstPausedAt); }
        }

        Row CloseDay(int now, int ledgerDay)
        {
            var led = Ledger.Current;
            var row = new Row { Day = rows.Count, LedgerDay = ledgerDay };
            var reg = GuestRegistry.Instance;
            row.Present = reg != null ? reg.OnMap(map).Count() : 0;
            row.Arrived = dArrived; row.Left = dLeft; row.Nights = dNights; row.DishesCooked = dCooked;
            row.Till = led.Balance(Payments.ColonyTill(map)).Silver;
            row.Bank = led.Balance(BankGameComp.Colony).Silver;
            row.Income = led.DayIncomeTotal(ledgerDay).Silver;
            foreach (var cat in Categories(led, ledgerDay)) { double v = led.DayIncome(ledgerDay, cat).Silver; row.Cats[cat] = v; }
            row.IncomeByCat = string.Join("; ", row.Cats.OrderByDescending(k => k.Value).Select(k => k.Key + "=" + k.Value.ToString("0.0", Inv)));
            row.Renown = reg?.Renown ?? 0; row.Whispers = reg?.CurrentWhispers ?? 0;
            row.Satisfaction = dSatN > 0 ? dSat / dSatN : double.NaN; row.SatSamples = dSatN;
            row.CasinoHouse = CasinoComponent.Instance != null ? CasinoComponent.Instance.RowsOn(ledgerDay).Sum(r => r.HouseWin) : 0;
            row.DishesSold = Restaurant.TotalSales - salesAtDayStart; row.SalesTakings = Restaurant.TotalTakings.Silver - takingsAtDayStart;
            row.Premiums = Ins(c => c.contracts.Sum(x => x.premiumPaid)) - premAtDayStart;
            row.Benefits = Ins(c => c.contracts.Sum(x => x.benefitPaid)) - benAtDayStart;
            row.Claims = (InsuranceComponent.Instance?.claims.Count ?? 0) - claimsAtDayStart;
            row.Ledger = new Money(led.SumAll()).Silver;
            row.Errors = HLog.ErrorCount - errAtDayStart; row.Warns = HLog.WarnCount - warnAtDayStart;
            double secs = (Stopwatch.GetTimestamp() - tsAtDayStart) / (double)Stopwatch.Frequency;
            row.Tps = secs > 0.01 ? (now - tickAtDayStart) / secs : 0;
            row.Pawns = map.mapPawns.AllPawnsSpawnedCount; row.Colonists = map.mapPawns.FreeColonistsSpawnedCount;
            row.NightGroups = dNightGroups; row.DayGroups = dDayGroups; row.NightGuests = dNightGuests; row.DayGuests = dDayGuests;
            row.DayByPurpose = new Dictionary<string, int>(dPurpose); row.LettersByDef = new Dictionary<string, int>(dLetterDefs);
            row.LettersHH = dLettersHH; row.LettersOther = dLettersOther; row.MessagesHH = dMessagesHH;
            row.GP = InnUnlocks.Points(); row.Overnight = UnlockLedger.Get(InnUnlocks.Overnight); row.DayVisitors = UnlockLedger.Get(InnUnlocks.DayVisitors); row.Stars = GuestRegistry.Stars;
            row.StepsToday = string.Join(",", stepsToday.Select(x => x.Replace("inn.", "")));
            var sch = SchedulerOf();
            if (sch != null)
            {
                var c = sch.Counters;
                row.Beds = GuestBeds.CountOn(map); row.FreeBeds = GuestBeds.FreeOn(map).Count; row.Forecast = sch.Forecast.Count;
                row.Rate = sch.RatePerDay(sch.OvernightPossible, sch.DayVisitsPossible);
                row.GroupsPlanned = c.Planned - schedAtDayStart.Planned; row.GroupsArrived = c.Arrived - schedAtDayStart.Arrived; row.GroupsPostponed = c.Postponed - schedAtDayStart.Postponed;
                row.GroupsDropped = c.Dropped - schedAtDayStart.Dropped; row.DroughtBreaks = c.DroughtBreaks - schedAtDayStart.DroughtBreaks; row.ThinnedOut = c.ThinnedOut - schedAtDayStart.ThinnedOut; row.NoFaction = c.NoFaction - schedAtDayStart.NoFaction;
            }
            return row;
        }

        static IEnumerable<string> Categories(Ledger led, int day)
        {
            Dictionary<int, Dictionary<string, long>> daily = null;
            try { daily = (Dictionary<int, Dictionary<string, long>>)typeof(Ledger).GetField("daily", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(led); } catch { }
            if (daily == null || !daily.TryGetValue(day, out var d)) yield break;
            foreach (var k in d.Keys.ToList()) if (k.StartsWith("income:", StringComparison.Ordinal)) yield return k.Substring(7);
        }

        string DayLine(Row r) =>
            $"day {r.Day} (ledger day {r.LedgerDay}): guests present {r.Present} arrived {r.Arrived} left {r.Left}, nights {r.Nights}, till {r.Till:0.0} bank {r.Bank:0.0}, income {r.Income:0.0} [{r.IncomeByCat}], " +
            $"renown {r.Renown:0.0} whispers {r.Whispers:0.0}, satisfaction {(double.IsNaN(r.Satisfaction) ? "-" : r.Satisfaction.ToString("0.00", Inv))} ({r.SatSamples}), casino house {r.CasinoHouse:0.0}, " +
            $"dishes cooked {r.DishesCooked} sold {r.DishesSold} ({r.SalesTakings:0.0}), insurance premium {r.Premiums:0.0} claims {r.Claims} benefit {r.Benefits:0.0}, " +
            $"ledger {r.Ledger:0.#####}, errors {r.Errors} warns {r.Warns}, TPS {r.Tps:0}, pawns {r.Pawns} (colonists {r.Colonists})";

        // ------------------------------------------------------------------------------------------------- end
        void Finish()
        {
            reportWritten = true;
            var full = rows.Where(r => r.Day >= 1).ToList();
            T.Check(full.Count >= Days || Days != 15 || false, "all days played: " + full.Count + "/" + Days);
            var led = Ledger.Current;
            T.Check(led != null && led.SumAll() == 0 && firstImbalanceAt == null, "ledger sums to zero all the time" + (firstImbalanceAt != null ? " (broke at " + firstImbalanceAt + ")" : ""));
            int errs = HLog.ErrorCount - errorsAtStart;
            T.Check(errs == 0, "no HLog errors during the run: " + errs);
            if (errs > 0) foreach (var l in HLog.RecentSnapshot().Where(l => l.Contains("| ERROR |")).Take(10)) T.Note("logged error: " + l.Split('\n')[0]);
            int arrivalDays = full.Count(r => r.Arrived > 0);
            double total = rows.Sum(r => r.Income);
            if (Fresh || Pace.Current != CorePace.Busy)
            {
                // measuring, not asserting: on Relaxed a few quiet days are the point
                T.Note("guests arrived on " + arrivalDays + " of " + full.Count + " days; income " + total.ToString("0.0", Inv) + " silver over " + rows.Count + " ledger days (informational: Relaxed/fresh runs are measured, not asserted)");
            }
            else
            {
                T.Check(arrivalDays >= Math.Min(5, Math.Max(1, Days / 3)), "guests arrived on at least 5 days (shortened runs: a third): " + arrivalDays + " of " + full.Count);
                T.Check(total > 0, "income > 0: " + total.ToString("0.0", Inv) + " silver over " + rows.Count + " ledger days");
            }
            var stuck = stuckSeen.Values.ToList();
            int end = Find.TickManager.TicksGame;
            foreach (var s in seen.Values)
                if (s.Kind != StayKind.Lodger && !s.Gone && s.LeavingSince >= 0 && end - s.LeavingSince > 60000) stuck.Add($"{s.Name} has been 'leaving' for {(end - s.LeavingSince) / 60000f:0.0} days");
            T.Check(stuck.Count == 0, "no guest stuck for more than 3 days: " + (stuck.Count == 0 ? "ok (" + seen.Count + " guests seen)" : string.Join("; ", stuck)));
            T.Check(Guard.Paused.Count() == 0 && firstPausedAt == null, "no module paused by Guard" + (firstPausedAt != null ? " (paused at " + firstPausedAt + ")" : ""));
            int colAlive = map.mapPawns.FreeColonistsSpawnedCount;
            T.Note($"return visits of known guests: {returns}; threat pawns removed: {threatsRemoved}; heat/cold assists: {heatAssists}");
            T.Note($"colonists alive at the end: {colAlive}/{b.Cols.Count}; upkeep: {refuels} generator refuels, {rawTopUps} pantry restocks, {shelfStacks} shelf stacks (tavern drinks, boutique goods), {foodAssists} starvation feeds");
            foreach (var u in upkeepLog.Take(12)) T.Note(u);
            foreach (var u in letterLog) T.Note("incident: " + u);
            WriteFiles(true);
            try
            {
                var diag = MapComponent_HH_GuestScheduler.DiagLog;
                if (diag != null) File.WriteAllLines(OutBase() + "_sched.txt", diag);
                MapComponent_HH_GuestScheduler.DiagLog = null;
            }
            catch (Exception e) { T.Log("could not write the scheduler log: " + e.Message); }
        }

        // ------------------------------------------------------------------------------------------------- files
        static string OutBase()
        {
            string o = Environment.GetEnvironmentVariable("HH_TEST_OUT");
            string dir = string.IsNullOrEmpty(o) ? GenFilePaths.ConfigFolderPath : (Path.GetDirectoryName(o) ?? GenFilePaths.ConfigFolderPath);
            string name = string.IsNullOrEmpty(o) ? "result_longrun" : Path.GetFileNameWithoutExtension(o);
            return Path.Combine(dir, "longrun_" + (name.StartsWith("result_") ? name.Substring(7) : name));
        }

        void WriteFiles(bool final)
        {
            try
            {
                string bs = OutBase();
                var cats = rows.SelectMany(r => r.Cats.Keys).Distinct().OrderBy(x => x).ToList();
                var purposes = rows.SelectMany(r => r.DayByPurpose.Keys).Distinct().OrderBy(x => x).ToList();
                var csv = new StringBuilder();
                csv.AppendLine("day,ledger_day,guests_present,guests_arrived,guests_left,nights_sold,till_silver,bank_silver,income_silver,renown,whispers,avg_satisfaction,casino_house_result,dishes_cooked,dishes_sold,dish_takings,insurance_premiums,insurance_claims,insurance_benefit,ledger_sum,hlog_errors,hlog_warnings,tps,pawns,colonists,free_beds,rate_per_day,groups_arrived,groups_planned,drought_breaks,pace,unlock_mode,night_groups,day_groups,night_guests,day_guests,guest_points,stars,steps_earned,letters_hh,letters_other,messages_hh" + string.Concat(purposes.Select(c => ",daygroups_" + c)) + string.Concat(cats.Select(c => ",income_" + c)));
                foreach (var r in rows)
                    csv.AppendLine(string.Join(",", new[] {
                        r.Day.ToString(), r.LedgerDay.ToString(), r.Present.ToString(), r.Arrived.ToString(), r.Left.ToString(), r.Nights.ToString(), F(r.Till), F(r.Bank), F(r.Income), F(r.Renown), F(r.Whispers),
                        double.IsNaN(r.Satisfaction) ? "" : r.Satisfaction.ToString("0.000", Inv), F(r.CasinoHouse), r.DishesCooked.ToString(), r.DishesSold.ToString(), F(r.SalesTakings), F(r.Premiums), r.Claims.ToString(), F(r.Benefits),
                        r.Ledger.ToString("0.#####", Inv), r.Errors.ToString(), r.Warns.ToString(), r.Tps.ToString("0"), r.Pawns.ToString(), r.Colonists.ToString(), r.FreeBeds.ToString(), F(r.Rate), r.GroupsArrived.ToString(), r.GroupsPlanned.ToString(), r.DroughtBreaks.ToString(), paceUsed, effectiveModeUsed, r.NightGroups.ToString(), r.DayGroups.ToString(), r.NightGuests.ToString(), r.DayGuests.ToString(), F(r.GP), F(r.Stars), r.StepsToday.Replace(',', '+'), r.LettersHH.ToString(), r.LettersOther.ToString(), r.MessagesHH.ToString() }.Concat(purposes.Select(c => r.DayByPurpose.TryGetValue(c, out var pv) ? pv.ToString() : "0")).Concat(cats.Select(c => r.Cats.TryGetValue(c, out var v) ? F(v) : "0"))));
                File.WriteAllText(bs + ".csv", csv.ToString());
                File.WriteAllText(bs + ".md", Markdown(cats, final));
                File.WriteAllText(bs + "_letters.txt", string.Join("\n", hhLetterLines.Concat(otherLetters.Select(kv => "other letter x" + kv.Value + ": " + kv.Key))));
            }
            catch (Exception e) { T.Log("could not write long-run files: " + e.Message); }
        }

        void AppendPaceReport(StringBuilder sb, List<Row> full)
        {
            var purposes = rows.SelectMany(r => r.DayByPurpose.Keys).Distinct().OrderBy(x => x).ToList();
            sb.AppendLine("## Arrivals per day (groups seen in the guest registry; day 0 = partial build day)");
            sb.AppendLine();
            sb.AppendLine("| day | overnight groups | overnight guests | day-tourist groups | day guests | " + string.Concat(purposes.Select(x => x + " | ")) + "guest points | stars | steps earned today | HH letters | other letters | HH messages |");
            sb.AppendLine("|---|---|---|---|---|" + string.Concat(purposes.Select(_ => "---|")) + "---|---|---|---|---|---|");
            foreach (var r in rows)
                sb.AppendLine($"| {r.Day} | {r.NightGroups} | {r.NightGuests} | {r.DayGroups} | {r.DayGuests} | " + string.Concat(purposes.Select(c => (r.DayByPurpose.TryGetValue(c, out var v) ? v.ToString() : "0") + " | ")) + $"{r.GP:0.#} | {r.Stars:0} | {(r.StepsToday == "" ? "-" : r.StepsToday)} | {r.LettersHH} | {r.LettersOther} | {r.MessagesHH} |");
            if (full.Count > 0)
            {
                int n = full.Count;
                sb.AppendLine();
                sb.AppendLine($"* Full days: {n}. Overnight groups {full.Sum(r => r.NightGroups)} = **{full.Sum(r => r.NightGroups) / (double)n:0.00} per day**; day-tourist groups {full.Sum(r => r.DayGroups)} = **{full.Sum(r => r.DayGroups) / (double)n:0.00} per day** ({string.Join(", ", purposes.Select(c => c + " " + rows.Sum(r => r.DayByPurpose.TryGetValue(c, out var v) ? v : 0)))}).");
                sb.AppendLine($"* Overnight groups over the whole run incl. day 0: {rows.Sum(r => r.NightGroups)}; scheduler counters: groups arrived {rows.Sum(r => r.GroupsArrived)} (both kinds).");
                sb.AppendLine($"* Letters: HH {rows.Sum(r => r.LettersHH)} (max {rows.Max(r => r.LettersHH)} on one day), other {rows.Sum(r => r.LettersOther)}; HH messages {rows.Sum(r => r.MessagesHH)}.");
            }
            sb.AppendLine();
            sb.AppendLine("## Unlock steps");
            sb.AppendLine();
            sb.AppendLine("Day = days since the start of the measured run (the build day is day 0; negative = earned during the build). Guests mode earns steps from the ledger counters.");
            sb.AppendLine();
            sb.AppendLine("| step | label | needs | earned (tick) | run day | opens |");
            sb.AppendLine("|---|---|---|---|---|---|");
            foreach (var st in UnlockLadder.Steps.Where(x => x.Group == "inn" || x.Group == "bank"))
            {
                int et = UnlockLedger.IsEarned(st.Id) ? UnlockLedger.EarnedTick(st.Id) : -1;
                string need = string.Join(" + ", (st.BestWay ?? new UnlockNeed[0]).Select(nd => nd.Need.ToString("0.#") + " " + UnlockLadder.CounterLabel(nd.Counter)));
                sb.AppendLine($"| {st.Id} | {st.Label} | {need} | {(et >= 0 ? et.ToString() : "not earned")} | {(et >= 0 ? ((et - runStart) / 60000f).ToString("0.0", Inv) : "-")} | {string.Join(", ", st.Opens)} |");
            }
            sb.AppendLine();
            sb.AppendLine($"Counters at the end: overnight guests {UnlockLedger.Get(InnUnlocks.Overnight):0}, day visitors {UnlockLedger.Get(InnUnlocks.DayVisitors):0}, guest points {InnUnlocks.Points():0.#}, stars now {GuestRegistry.Stars}, peak stars {UnlockLedger.Get(InnUnlocks.PeakStars):0}.");
            sb.AppendLine();
            sb.AppendLine("## Letters by def (HH only, whole run)");
            sb.AppendLine();
            var defs = rows.SelectMany(r => r.LettersByDef.Keys).Distinct().OrderBy(x => x).ToList();
            if (defs.Count == 0) sb.AppendLine("No letter of ours was sent.");
            else
            {
                sb.AppendLine("| day | " + string.Join(" | ", defs) + " |");
                sb.AppendLine("|---|" + string.Concat(defs.Select(_ => "---|")));
                foreach (var r in rows) sb.AppendLine($"| {r.Day} | " + string.Join(" | ", defs.Select(d => r.LettersByDef.TryGetValue(d, out var v) ? v.ToString() : "0")) + " |");
                sb.AppendLine();
                foreach (var l in hhLetterLines.Take(60)) sb.AppendLine("* " + l);
            }
            if (otherLetters.Count > 0) { sb.AppendLine(); sb.AppendLine("Letters from other code (vanilla storyteller, other mods):"); foreach (var kv in otherLetters.OrderByDescending(k => k.Value).Take(15)) sb.AppendLine("* x" + kv.Value + " " + kv.Key); }
            sb.AppendLine();
        }

        static string F(double v) => v.ToString("0.0#", Inv);

        string Markdown(List<string> cats, bool final)
        {
            var sb = new StringBuilder();
            var full = rows.Where(r => r.Day >= 1).ToList();
            sb.AppendLine("# Hearth & Harbor long run" + (Fresh ? " (fresh start)" : ""));
            sb.AppendLine();
            sb.AppendLine($"**Pace {paceUsed}, unlock mode {modeUsed} (effective {effectiveModeUsed}).** Setup: {variantNote}.");
            sb.AppendLine();
            sb.AppendLine($"{(final ? "Final" : "Partial")} report. " + (Fresh
                ? $"A fresh small inn built by `ShowcaseBuilder.BuildFresh` (see setup above), then **{Days} in-game days at maximum speed**, normal guest arrivals, colonists working (hosting, serving at priority 1). Threats were switched off (threatScale 0). No guest was forced: everything came from the scheduler."
                : $"Showcase hotel (lobby inn with 3 guest rooms, restaurant with kitchen stations, casino, spa, Silverline branch, insurance) built by `ShowcaseBuilder`, then **{Days} in-game days at maximum speed**, normal guest arrivals, colonists working (hosting, serving, cooking at priority 1). Threats were switched off (threatScale 0). " + (EnvOn("HH_LONGRUN_NOFORCE") ? "No guest was forced; every guest came from the scheduler." : "Only on day 0 two guest groups were forced; every later guest came from the scheduler.")));
            sb.AppendLine();
            sb.AppendLine("Day 0 is the partial build day, days 1..N are full ledger days (60000 ticks). Money in silver.");
            sb.AppendLine();
            sb.AppendLine("| day | present | arrived | left | nights | income | till | bank | renown | whispers | satisf. | casino house | cooked | sold | premium | claims | ledger | errors | TPS | pawns |");
            sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|");
            foreach (var r in rows)
                sb.AppendLine($"| {r.Day} | {r.Present} | {r.Arrived} | {r.Left} | {r.Nights} | {r.Income:0.0} | {r.Till:0} | {r.Bank:0} | {r.Renown:0.0} | {r.Whispers:0.0} | {(double.IsNaN(r.Satisfaction) ? "-" : r.Satisfaction.ToString("0.00", Inv))} | {r.CasinoHouse:0.0} | {r.DishesCooked} | {r.DishesSold} | {r.Premiums:0.0} | {r.Claims} | {r.Ledger:0.#####} | {r.Errors} | {r.Tps:0} | {r.Pawns} |");
            sb.AppendLine();
            AppendPaceReport(sb, full);
            sb.AppendLine("## Income by category (silver per day)");
            sb.AppendLine();
            sb.AppendLine("| day | " + string.Join(" | ", cats) + " |");
            sb.AppendLine("|---|" + string.Concat(cats.Select(_ => "---|")));
            foreach (var r in rows) sb.AppendLine($"| {r.Day} | " + string.Join(" | ", cats.Select(c => r.Cats.TryGetValue(c, out var v) ? v.ToString("0.0", Inv) : "0")) + " |");
            sb.AppendLine();
            sb.AppendLine("## Arrival scheduler (per day)");
            sb.AppendLine();
            sb.AppendLine("Groups = planned groups that really came (the `arrived` column above counts guests, returners included). Free beds, rate and forecast are read at the end of the day.");
            sb.AppendLine();
            sb.AppendLine("| day | groups arrived | planned | thinned out | postponed | dropped | no faction | drought breaks | free beds | rate/day | forecast |");
            sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|");
            foreach (var r in rows) sb.AppendLine($"| {r.Day} | {r.GroupsArrived} | {r.GroupsPlanned} | {r.ThinnedOut} | {r.GroupsPostponed} | {r.GroupsDropped} | {r.NoFaction} | {r.DroughtBreaks} | {r.FreeBeds}/{r.Beds} | {r.Rate:0.00} | {r.Forecast} |");
            sb.AppendLine();
            if (full.Count > 0)
            {
                double avg = full.Average(r => r.Income), early = full.Take(5).Average(r => r.Income);
                sb.AppendLine("## Balance");
                sb.AppendLine();
                sb.AppendLine($"* Average income per full day: **{avg:0.0}** (first 5 days: {early:0.0}); target KONZEPT D20 early game: 60-150 per day.");
                sb.AppendLine($"* Guests seen: {seen.Count}, nights sold: {rows.Sum(r => r.Nights)}, plates cooked (lower bound, polled): {rows.Sum(r => r.DishesCooked)}, plates sold: {rows.Sum(r => r.DishesSold)}.");
                sb.AppendLine($"* Renown {rows.First().Renown:0.0} to {rows.Last().Renown:0.0}, whispers {rows.Last().Whispers:0.0}; TPS average {full.Average(r => r.Tps):0}.");
                sb.AppendLine();
            }
            sb.AppendLine("## Checks");
            sb.AppendLine();
            foreach (var l in T.Lines.Where(l => l.StartsWith("  ok") || l.StartsWith("  FAIL"))) sb.AppendLine("* " + l.Trim());
            if (problems.Count > 0) { sb.AppendLine(); sb.AppendLine("## Problems seen during the run"); sb.AppendLine(); foreach (var p in problems) sb.AppendLine("* " + p); }
            var errLines = HLog.RecentSnapshot().Where(l => l.Contains("| ERROR |")).Take(15).ToList();
            if (errLines.Count > 0) { sb.AppendLine(); sb.AppendLine("## HLog errors"); sb.AppendLine(); foreach (var l in errLines) sb.AppendLine("* `" + l.Split('\n')[0] + "`"); }
            sb.AppendLine();
            sb.AppendLine("## Notes");
            sb.AppendLine();
            foreach (var l in T.Lines.Where(l => l.StartsWith("  note ") && !l.StartsWith("  note day "))) sb.AppendLine("* " + l.Substring(7));
            return sb.ToString();
        }
    }
}
#endif
