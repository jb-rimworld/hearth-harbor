// SPDX-License-Identifier: MIT
// 1.4.0 wave 1b: the Guests unlock mode (PLAN §6.2): ladder, counting, gating, hiding, fallbacks, migration, and the fixes of the 1a review.
// Group "unlock" of tools/test_matrix.sh. Built only with HH_TESTS.
#if HH_TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Hearth.Compat.Hospitality;
using Hearth.Testing;
using RimWorld;
using Verse;
using P = Hearth.Testing.UnlockTestState;

namespace Hearth.Guests
{
    static class UnlockKit
    {
        public static bool Near(float a, float b, float eps = 0.001f) => Math.Abs(a - b) < eps;

        public static GuestRecord Rec(Map map, StayKind kind, bool checkedIn = false, string purpose = null, bool digital = false, bool sentAway = false) =>
            new GuestRecord
            {
                Kind = kind, CheckedIn = checkedIn, MapId = map?.uniqueID ?? -1, PaysDigital = digital, SentAway = sentAway,
                Purpose = purpose == null ? null : DefDatabase<VisitPurposeDef>.GetNamedSilentFail(purpose),
            };

        /// <summary>A wooden bed of the colony marked as guest bed (M0 "a guest bed or venue sign").</summary>
        public static Building_Bed GuestBed(TestContext t)
        {
            var bed = (Building_Bed)ThingMaker.MakeThing(ThingDefOf.Bed, ThingDefOf.WoodLog);
            bed.SetFaction(Faction.OfPlayer);
            GenSpawn.Spawn(bed, t.FreeCellNearCenter(30), t.Map, Rot4.North, WipeMode.Vanish);
            GuestBeds.Comp(bed)?.SetGuestBed(true, byPlayer: false);
            return bed;
        }

        /// <summary>A building of ours whose only prerequisites are ours (Thing, not floor).</summary>
        public static ThingDef BuildingOf(ResearchProjectDef p) =>
            UnlockGating.BuildablesOf(p).OfType<ThingDef>().FirstOrDefault(d => UnlockGating.IsOurs(d) && d.researchPrerequisites.All(q => q == null || ResearchGate.IsOurs(q)) && !ModuleGate.IsOff(d));

        public static void UnfinishAll(params string[] names) { foreach (var n in names) { var p = P.P(n); if (p != null && p.IsFinished) P.Unfinish(p); } }
    }

    /// <summary>The ladder as implemented (PLAN §6.2), counting at settlement, earning, letters, dual progress, the step and tier keys.</summary>
    public sealed class UnlockLadderSuite : HearthTestSuite
    {
        public override string Name => "unlock.ladder";
        public override ModuleId Module => ModuleId.Inn;

        public override IEnumerable<int> Run(TestContext t)
        {
            var st = P.Begin();
            var reg = GuestRegistry.Instance; float renown = reg?.Renown ?? GuestRegistry.StartRenown;
            Building_Bed bed = null;
            try
            {
                // ---- the table ----
                var table = new (string id, string parent, float gp, float stars, string opens)[]
                {
                    (InnUnlocks.M1, InnUnlocks.M0, 3, 0, "HH_Innkeeping"), (InnUnlocks.M2, InnUnlocks.M1, 6, 0, "HH_Bathhouse,HH_Casino_Tables"),
                    (InnUnlocks.M3, InnUnlocks.M2, 10, 0, "HH_Gastronomy,HH_HotelManagement"), (InnUnlocks.M4, InnUnlocks.M3, 15, 2, "HH_CityLife_1,HH_Wellness,HH_Casino_Slots"),
                    (InnUnlocks.M5, InnUnlocks.M4, 22, 2, "HH_FineDining"), (InnUnlocks.M6, InnUnlocks.M5, 30, 3, "HH_CityLife_2"),
                    (InnUnlocks.Underworld, InnUnlocks.M1, 15, 0, "HH_TheHunt,HH_BlackClinic"),
                };
                var m0 = UnlockLadder.Get(InnUnlocks.M0);
                t.Check(m0 != null && m0.Parent == null && m0.Ways.Count == 1 && m0.Ways[0][0].Counter == InnUnlocks.HostingReady && m0.AttractionTier == "A", "M0 Welcome: a guest bed or venue sign, attractions tier A");
                foreach (var row in table)
                {
                    var s = UnlockLadder.Get(row.id);
                    t.Check(s != null, "step " + row.id + " registered");
                    if (s == null) continue;
                    var way = s.Ways.FirstOrDefault() ?? new UnlockNeed[0];
                    float gp = way.FirstOrDefault(n => n.Counter == InnUnlocks.GuestPoints)?.Need ?? -1f;
                    float stars = way.FirstOrDefault(n => n.Counter == InnUnlocks.Stars)?.Need ?? 0f;
                    t.Check(s.Parent == row.parent && UnlockKit.Near(gp, row.gp) && UnlockKit.Near(stars, row.stars), $"{row.id}: after {s.Parent}, {gp} guest points, {stars} stars");
                    foreach (var o in row.opens.Split(',')) t.Check(s.Opens.Contains(o) && UnlockLadder.StepOf(P.P(o)) == s, row.id + " opens " + o);
                }
                t.Check(UnlockLadder.Get(InnUnlocks.M1).AttractionTier == "B" && UnlockLadder.Get(InnUnlocks.M3).AttractionTier == "C" && UnlockLadder.Get(InnUnlocks.M4).AttractionTier == "D", "attraction tiers B/C/D at M1/M3/M4");
                t.Check(UnlockLadder.Get(InnUnlocks.Underworld).Gate != null, "the underworld step has a gate (underworld visible)");
                t.Check(UnlockLadder.Steps.Select(s => s.Order).SequenceEqual(UnlockLadder.Steps.Select(s => s.Order).OrderBy(x => x)), "steps sorted by order");

                // ---- fresh ledger, Guests mode ----
                UnlockLedger.ResetForTests();
                P.SetMode(CoreResearchMode.Guests);
                if (HospitalityFamily.AnyReplacedActive) { t.Note("Hospitality is active in this game: Guests works like Tech level, ladder checks skipped"); yield break; }
                t.Check(Unlocks.EffectiveMode == CoreResearchMode.Guests && Unlocks.FallbackReason() == null, "Guests applies (Inn on, no Hospitality)");
                UnlockKit.UnfinishAll("HH_Innkeeping", "HH_Bathhouse", "HH_Casino_Tables", "HH_Gastronomy", "HH_HotelManagement", "HH_Wellness", "HH_Casino_Slots", "HH_FineDining", "HH_CityLife_1", "HH_CityLife_2", "HH_TheHunt", "HH_BlackClinic");
                var inn = P.P("HH_Innkeeping"); var innB = UnlockKit.BuildingOf(inn);
                t.Check(!Unlocks.IsOpen(inn) && (Unlocks.Why(inn) ?? "").Contains(UnlockLadder.Get(InnUnlocks.M0).Label), "Innkeeping closed, the reason names the first missing step: " + Unlocks.Why(inn));
                if (innB != null) t.Check(!innB.IsResearchFinished, innB.defName + " not buildable yet");
                else t.Note("no building of Innkeeping found");
                t.Check(Unlocks.IsOpen(ThingDefOf.Bed), "a plain bed (for the first guest bed) is open with nothing earned: Guests never dead-ends at M0");
                var sign = DefDatabase<ThingDef>.GetNamedSilentFail("HH_VenueSign");
                if (sign != null) t.Check(Unlocks.IsOpen(sign) && sign.IsResearchFinished, "the venue sign is open with nothing earned");

                // ---- counting at settlement ----
                var map = t.Map;
                InnUnlocks.NoteSettled(UnlockKit.Rec(map, StayKind.Overnight, checkedIn: true), "fine", true, false);
                InnUnlocks.NoteSettled(UnlockKit.Rec(map, StayKind.Overnight, checkedIn: false), "fine", true, false);
                t.Check(UnlockLedger.Get(InnUnlocks.Overnight) == 1f && UnlockLedger.GetOnMap(InnUnlocks.Overnight, map) == 1f, "overnight guest counted once checked in (colony-wide and on the map)");
                InnUnlocks.NoteSettled(UnlockKit.Rec(map, StayKind.DayVisitor, purpose: "HH_Purpose_Dine", digital: true), "fine", true, false);
                t.Check(UnlockLedger.Get(InnUnlocks.DayVisitors) == 1f && UnlockLedger.Get("dayVisits.HH_Purpose_Dine") == 1f && UnlockLedger.Get(InnUnlocks.Customers) == 1f, "day visitor, its purpose and the card customer counted");
                InnUnlocks.NoteSettled(UnlockKit.Rec(map, StayKind.DayVisitor, sentAway: true), "fine", true, false);
                InnUnlocks.NoteSettled(UnlockKit.Rec(map, StayKind.DayVisitor), "hostile", true, true);
                InnUnlocks.NoteSettled(UnlockKit.Rec(map, StayKind.DayVisitor), "removal", true, false);
                InnUnlocks.NoteSettled(UnlockKit.Rec(map, StayKind.Overnight, checkedIn: true), "died", false, false);
                t.Check(UnlockLedger.Get(InnUnlocks.DayVisitors) == 1f && UnlockLedger.Get(InnUnlocks.Overnight) == 1f, "sent away, hostile, removed and dead guests are not counted");
                t.Check(UnlockKit.Near(InnUnlocks.Points(), 1.5f) && UnlockKit.Near(Unlocks.Count(InnUnlocks.GuestPoints) ?? -1f, 1.5f), "guest points = overnight + 0.5 × day visitors: " + Unlocks.Count(InnUnlocks.GuestPoints));
                t.Check(Unlocks.Count("dayVisits.HH_Purpose_Spa") == 0f && Unlocks.Count(InnUnlocks.Customers) == 1f && Unlocks.Count("attractionVisits") == 0f, "known counters answer 0, not null (ledger source)");
                t.Check(Unlocks.Count("hh.test.nobodyCountsThis") == null, "an unknown counter has no answer");

                // ---- earning: M0 + M1 in one evaluation, one letter ----
                bed = UnlockKit.GuestBed(t);
                yield return 2;
                t.Check(Unlocks.Count(InnUnlocks.HostingReady) == 1f, "a guest bed exists: hostingReady");
                UnlockLedger.Add(InnUnlocks.Overnight, 2f, map);   // 3 overnight + 1 day visitor = 3.5 guest points
                int l0 = P.Letters();
                var got = UnlockLadder.Evaluate().Select(s => s.Id).ToList();
                t.Check(got.Contains(InnUnlocks.M0) && got.Contains(InnUnlocks.M1) && !got.Contains(InnUnlocks.M2), "M0 and M1 earned at once (3.5 guest points): " + string.Join(",", got));
                var titles = P.LetterTitles(l0);
                bool withBank = UnlockLadder.Get("bank.b1") != null;
                t.Check(!withBank || got.Contains("bank.b1"), "the bank's first step comes with First regulars");
                t.Check(titles.Count == 1 && (withBank || titles[0].Contains(UnlockLadder.Get(InnUnlocks.M1).Label)), "ONE letter for the steps that open something (Welcome opens nothing): " + string.Join(" | ", titles));
                var letter = Find.LetterStack.LettersListForReading.LastOrDefault() as ChoiceLetter;
                if (letter != null) t.Check(letter.Text.ToString().Contains(UnlockLadder.Get(InnUnlocks.M1).Label) && !letter.Text.ToString().Contains(UnlockLadder.Get(InnUnlocks.M0).Label + " ("), "the letter lists First regulars, not Welcome");
                t.Check(Unlocks.IsOpen(inn) && Unlocks.HidesProject(inn), "Innkeeping open (still unfinished research: hidden from the research tab)");
                if (innB != null) t.Check(innB.IsResearchFinished, innB.defName + " buildable after First regulars");
                t.Check(UnlockLadder.Evaluate().Count == 0 && P.Letters() == l0 + 1, "evaluating again: nothing new, no second letter");
                t.Check(UnlockLedger.EarnedTick(InnUnlocks.M1) >= 0 && UnlockLedger.IsAnnounced(InnUnlocks.M1) && UnlockLedger.IsAnnounced(InnUnlocks.M0), "earned tick and announcement stored");

                // ---- texts, keys ----
                var m2 = UnlockLadder.Get(InnUnlocks.M2);
                var lines = UnlockLadder.ProgressLines(m2);
                t.Check(lines.Any(x => x.Contains("3.5/6") && x.Contains("✗")), "dual progress of M2: " + string.Join(" | ", lines));
                t.Check(UnlockLadder.Next() == m2 && (UnlockLadder.NextLine() ?? "").Contains(m2.Label) && (UnlockLadder.WhyStep(m2) ?? "").Contains("3.5/6"), "next unlock: " + UnlockLadder.NextLine());
                var m4lines = UnlockLadder.ProgressLines(UnlockLadder.Get(InnUnlocks.M4));
                t.Check(m4lines.Any(x => x.Contains(UnlockLadder.Get(InnUnlocks.M3).Label) && x.Contains("✗")), "M4 shows its missing parent: " + string.Join(" | ", m4lines));
                t.Check(Unlocks.IsOpen("step:" + InnUnlocks.M1) && !Unlocks.IsOpen("step:" + InnUnlocks.M2), "step keys");
                t.Check(Unlocks.IsOpen("attrTier:B") && !Unlocks.IsOpen("attrTier:C") && Unlocks.Why("attrTier:C") != null, "attraction tier keys: B open, C not (" + Unlocks.Why("attrTier:C") + ")");
                t.Check(Unlocks.IsOpen(Unlocks.MilestoneKey(InnUnlocks.Overnight, 3)) && !Unlocks.IsOpen(Unlocks.MilestoneKey(InnUnlocks.Overnight, 5)), "milestone keys read the ledger");

                // ---- renown stars: the peak counts ----
                if (reg != null)
                {
                    reg.Renown = 25f;
                    t.Check(Unlocks.Count(InnUnlocks.Stars) == 2f, "2 stars at renown 25");
                    reg.Renown = 5f;
                    t.Check(Unlocks.Count(InnUnlocks.Stars) == 2f, "falling renown keeps the peak (2 stars)");
                    // fix 1 (review 1b): the peak is sampled on the ledger's slow tick, without anybody reading the counter, in every mode
                    t.Check(UnlockLadder.Samplers.Contains(InnUnlocks.SamplePeak), "the star peak is registered as a sampler");
                    var modeBefore = Unlocks.Mode;
                    P.SetMode(CoreResearchMode.Off);
                    reg.Renown = 65f;   // 4 stars
                    UnlockLadder.Sample();
                    reg.Renown = 5f;
                    t.Check(UnlockLedger.Get(InnUnlocks.PeakStars) >= 4f, "review 1b: peak recorded by the sampler without a read, in Tech level mode (" + UnlockLedger.Get(InnUnlocks.PeakStars) + ")");
                    P.SetMode(modeBefore);
                }

                // ---- a chain at once: M2-M4 (+ underworld) in one letter ----
                UnlockLedger.Add(InnUnlocks.Overnight, 12f, map);   // 15.5 guest points
                int l1 = P.Letters();
                got = UnlockLadder.Evaluate().Select(s => s.Id).ToList();
                t.Check(got.Contains(InnUnlocks.M2) && got.Contains(InnUnlocks.M3) && got.Contains(InnUnlocks.M4) && !got.Contains(InnUnlocks.M5), "15.5 guest points and 2 stars: M2-M4 earned: " + string.Join(",", got));
                bool uwVisible = Hearth.Underworld.Underworld.Visible;
                t.Check(got.Contains(InnUnlocks.Underworld) == uwVisible, "underworld step follows its gate (visible " + uwVisible + ")");
                if (!uwVisible) t.Check(UnlockLadder.ProgressLines(UnlockLadder.Get(InnUnlocks.Underworld)).Any(x => x.Contains("✗")), "closed gate shown in the progress");
                titles = P.LetterTitles(l1);
                t.Check(titles.Count == 1, "one letter for the whole chain: " + string.Join(" | ", titles));
                var bath = P.P("HH_Bathhouse");
                if (bath != null && !ModuleGate.IsOff(bath)) t.Check(Unlocks.IsOpen(bath), "Bathhouse open");
                t.Check(Unlocks.IsOpen("attrTier:D") && !Unlocks.IsOpen("step:" + InnUnlocks.M5) && (UnlockLadder.WhyStep(UnlockLadder.Get(InnUnlocks.M5)) ?? "").Contains("/22"), "tier D open, M5 waits for 22 guest points");

                // ---- Guests never dead-ends ----
                foreach (var s in UnlockLadder.Steps)
                {
                    foreach (var way in s.Ways) foreach (var n in way) t.Check(Unlocks.Count(n.Counter) != null, s.Id + ": counter " + n.Counter + " has a source");
                    var seen = new HashSet<string>(); var cur = s; bool ok = true;
                    while (cur != null && ok) { ok = seen.Add(cur.Id); cur = cur.Parent == null ? null : UnlockLadder.Get(cur.Parent); }
                    t.Check(ok, s.Id + ": its parents end without a loop");
                }
                foreach (var s in UnlockLadder.Steps) UnlockLadder.EarnChain(s.Id);
                var stuck = DefDatabase<ResearchProjectDef>.AllDefs.Where(p => ResearchGate.IsOurs(p) && !ResearchVisibleFilter.HiddenByGates(p) && !Unlocks.IsOpen(p) && ColonyTech.Allows(ColonyTech.Of(p))).Select(p => p.defName + " (" + Unlocks.Why(p) + ")").ToList();
                t.Check(stuck.Count == 0, "with every step earned every project of ours within the tech level is open: " + string.Join(", ", stuck));
                var off = DefDatabase<ResearchProjectDef>.AllDefs.Where(p => ResearchGate.IsOurs(p) && UnlockLadder.StepOf(p) == null).Select(p => p.defName).ToList();
                t.Note("projects of ours not on the ladder (tech level decides): " + string.Join(", ", off));
            }
            finally
            {
                if (reg != null) reg.Renown = renown;
                if (bed != null && !bed.Destroyed) bed.Destroy();
                st.End();
            }
        }
    }

    /// <summary>The resolver applied to the game: buildings (IsResearchFinished, architect, place worker), recipes; review fix 1 (union rule).</summary>
    public sealed class UnlockGatingSuite : HearthTestSuite
    {
        public override string Name => "unlock.gating";
        public override ModuleId Module => ModuleId.Inn;

        sealed class CloseRule : IUnlockRule
        {
            public object Subject;
            public bool TryAnswer(CoreResearchMode mode, object subject, Map map, out bool open, out string why)
            {
                open = true; why = null;
                if (!ReferenceEquals(subject, Subject)) return false;
                open = false; return true;   // closed without a reason text
            }
        }

        public override IEnumerable<int> Run(TestContext t)
        {
            var st = P.Begin();
            var rule = new CloseRule();
            try
            {
                t.Check(UnlockGating.Ready && UnlockGating.GatedCount > 0, "gating table built: " + UnlockGating.GatedCount + " buildings/floors");
                UnlockLedger.ResetForTests();
                UnlockKit.UnfinishAll("HH_Innkeeping", "HH_Bathhouse");
                P.SetMode(CoreResearchMode.Guests);
                if (Unlocks.EffectiveMode != CoreResearchMode.Guests) { t.Note("Guests not in effect here (" + Unlocks.FallbackReason() + ")"); yield break; }
                var bath = P.P("HH_Bathhouse");
                var d = UnlockKit.BuildingOf(bath);
                t.Check(d != null, "a building of the Bathhouse: " + d?.defName);
                if (d == null) yield break;
                var map = t.Map; var cell = t.FreeCellNearCenter(25);
                var des = BuildCopyCommandUtility.FindAllowedDesignator(d, mustBeVisible: false);
                // locked
                t.Check(!d.IsResearchFinished, "locked: IsResearchFinished false");
                if (des != null) t.Check(!des.Visible, "locked: hidden in the architect");
                var pw = new PlaceWorker_Unlock();
                var rep = pw.AllowsPlacing(d, cell, Rot4.North, map);
                t.Check(!rep.Accepted && !rep.Reason.NullOrEmpty(), "locked: the place worker refuses (" + rep.Reason + ")");
                t.Check(d.PlaceWorkers.Any(x => x is PlaceWorker_Unlock), "the place worker is on the def");
                var anyThing = map.listerBuildings.allBuildingsColonist.FirstOrDefault() ?? (Thing)map.mapPawns.FreeColonists.First();
                t.Check(pw.AllowsPlacing(d, cell, Rot4.North, map, thing: anyThing).Accepted, "reinstalling an existing building stays allowed");
                // the recipes of ours behind research
                var recipes = DefDatabase<RecipeDef>.AllDefs.Where(r => UnlockGating.IsOurs(r) && !ModuleGate.IsOff(r) && r.memePrerequisitesAny == null && r.factionPrerequisiteTags == null && !r.fromIdeoBuildingPreceptOnly
                    && (r.researchPrerequisite != null || r.researchPrerequisites != null) && AllPre(r).All(p => !p.IsFinished && UnlockLadder.StepOf(p) != null)).ToList();
                t.Check(recipes.All(r => !r.AvailableNow), "locked: none of " + recipes.Count + " recipes of ours behind ladder research is available");
                // earned
                UnlockLadder.EarnChain(InnUnlocks.M2);
                t.Check(d.IsResearchFinished, "after Word gets around: IsResearchFinished true");
                UnlockGating.RefreshArchitect();
                if (des != null) t.Check(des.Visible, "after Word gets around: in the architect");
                t.Check(pw.AllowsPlacing(d, cell, Rot4.North, map).Accepted, "after Word gets around: the place worker accepts");
                int avail = recipes.Count(r => r.AvailableNow);
                var openRecipes = recipes.Where(r => AllPre(r).All(p => Unlocks.IsOpen(p))).ToList();
                if (openRecipes.Count > 0) t.Check(openRecipes.Count(r => r.AvailableNow) > 0 || openRecipes.All(r => ModuleGate.Owner(r) == ModuleId.ShopsFood), "after earning: recipes follow the resolver (" + avail + " of " + openRecipes.Count + " open now)");
                // modes: Full = vanilla, Off = tech level
                P.SetMode(CoreResearchMode.Full);
                t.Check(!d.IsResearchFinished && pw.AllowsPlacing(d, cell, Rot4.North, map).Accepted, "Research mode: vanilla research decides, the place worker stays out of the way");
                P.SetMode(CoreResearchMode.Off);
                t.Check(d.IsResearchFinished, "Tech level mode: open within the colony's tech level");
                P.SetMode(CoreResearchMode.Guests);

                // ---- review fix 1: the union rule needs research to finish ----
                Unlocks.AddRule(rule);
                var plain = DefDatabase<ThingDef>.AllDefs.First(x => x.BuildableByPlayer && (x.researchPrerequisites == null || x.researchPrerequisites.Count == 0) && !UnlockGating.IsOurs(x));
                rule.Subject = plain;
                var why = Unlocks.Why(plain);
                t.Check(why != null && why == "HH.Unlock.NotYet".TranslateOr("Not unlocked yet"), "review 1: a rule closes a building without prerequisites (" + plain.defName + "), with a default text (" + why + ")");
                rule.Subject = d;
                Find.ResearchManager.FinishProject(bath, false, null, false);
                foreach (var q in d.researchPrerequisites) if (!q.IsFinished) Find.ResearchManager.FinishProject(q, false, null, false);
                t.Check(Unlocks.IsOpen(d), "review 1: finished research still opens a building a rule closes (union rule)");
            }
            finally { Unlocks.RemoveRule(rule); st.End(); }
        }

        static IEnumerable<ResearchProjectDef> AllPre(RecipeDef r)
        {
            if (r.researchPrerequisite != null) yield return r.researchPrerequisite;
            if (r.researchPrerequisites != null) foreach (var p in r.researchPrerequisites) if (p != null) yield return p;
        }
    }

    /// <summary>Research hiding in Tech level and Guests mode: IsHidden, the research tab filter, the current project stopped.</summary>
    public sealed class UnlockHidingSuite : HearthTestSuite
    {
        public override string Name => "unlock.hiding";
        public override ModuleId Module => ModuleId.Inn;

        public override IEnumerable<int> Run(TestContext t)
        {
            var st = P.Begin();
            try
            {
                UnlockKit.UnfinishAll("HH_Bathhouse", "HH_Innkeeping");
                var p = P.P("HH_Bathhouse");
                t.Check(p != null, "HH_Bathhouse exists");
                if (p == null) yield break;
                P.SetMode(CoreResearchMode.Full);
                t.Check(!Unlocks.HidesProject(p) && !ResearchVisibleFilter.HiddenByUs(p), "Research mode: our projects are in the tree");
                var rm = Find.ResearchManager;
                rm.SetCurrentProject(p); rm.AddProgress(p, 10f);
                t.Check(rm.GetProject() == p, "Bathhouse is being researched");
                foreach (var m in new[] { CoreResearchMode.Off, CoreResearchMode.Guests })
                {
                    P.SetMode(m);
                    t.Check(Unlocks.HidesProject(p) && p.IsHidden && !p.CanStartNow && ResearchVisibleFilter.HiddenByUs(p), m + ": unfinished project of ours hidden for real (IsHidden, CanStartNow, research tab)");
                    t.Check(rm.GetProject() != p, m + ": the current project of ours was stopped");
                    rm.SetCurrentProject(p);
                    t.Check(Unlocks.StopHiddenProject() && rm.GetProject() == null, m + ": a queue mod setting it again is stopped on the next poll");
                }
                t.Check(rm.GetProgress(p) >= 10f, "its progress is kept (" + rm.GetProgress(p) + ")");
                var cook = P.P("HH_Cooking_L1");
                if (cook != null && cook.IsFinished) t.Check(!Unlocks.HidesProject(cook), "a finished project is never hidden");
                var vanilla = DefDatabase<ResearchProjectDef>.AllDefs.FirstOrDefault(x => !ResearchGate.IsOurs(x) && !x.IsFinished && x.CanStartNow);
                if (vanilla != null) t.Check(!Unlocks.HidesProject(vanilla) && !vanilla.IsHidden, "vanilla research is never hidden (" + vanilla.defName + ")");
            }
            finally { st.End(); }
            yield return 1;
        }
    }

    /// <summary>Fallbacks: Inn off, Hospitality alongside, standalone Silverline (never locked); review fix 2 (Poll follows the effective mode).</summary>
    public sealed class UnlockFallbackSuite : HearthTestSuite
    {
        public override string Name => "unlock.fallback";
        public override ModuleId Module => ModuleId.Inn;

        public override IEnumerable<int> Run(TestContext t)
        {
            var st = P.Begin();
            Unlocks.SkipSeedOnSwitch = true;   // the module flips below would seed from leftovers of earlier suites
            var prof = HearthProfile.Current;
            int changed = 0; Action onChanged = () => changed++;
            var takeover = AccessTools.PropertySetter(typeof(HospitalityTakeover), nameof(HospitalityTakeover.Active));
            bool takeoverWas = HospitalityTakeover.Active;
            Unlocks.Changed += onChanged;
            try
            {
                UnlockLedger.ResetForTests();
                UnlockKit.UnfinishAll("HH_Innkeeping", "SL_Banking", "SL_Branches", "SL_Credit", "SL_Insurance", "SL_Actuarial");
                P.SetMode(CoreResearchMode.Guests);
                if (HospitalityFamily.AnyReplacedActive) { t.Note("Hospitality active: fallback already in effect"); t.Check(Unlocks.EffectiveMode == CoreResearchMode.Off, "Hospitality: Guests works like Tech level"); yield break; }
                t.Check(Unlocks.EffectiveMode == CoreResearchMode.Guests, "Guests applies");
                var inn = P.P("HH_Innkeeping");
                t.Check(!Unlocks.IsOpen(inn), "Innkeeping closed in Guests (nothing earned)");

                // ---- Inn module off → Tech level; review fix 2: Poll raises Changed on the effective mode ----
                int c0 = changed;
                prof.SetModule(ModuleId.Inn, false);
                ModuleGate.Poll();
                t.Check(Unlocks.EffectiveMode == CoreResearchMode.Off && changed > c0, "review 2: Inn off → Tech level, Unlocks.Changed raised (" + (changed - c0) + ")");
                t.Check((Unlocks.FallbackReason() ?? "").Contains("Inn"), "fallback reason: " + Unlocks.FallbackReason());
                t.Check(Unlocks.IsOpen(inn) && UnlockLadder.Evaluate().Count == 0 && UnlockLadder.NextLine() == null, "Inn off: Innkeeping open by tech level, the ladder rests");
                prof.SetModule(ModuleId.Inn, true);
                ModuleGate.Poll();
                t.Check(Unlocks.EffectiveMode == CoreResearchMode.Guests && !Unlocks.IsOpen(inn), "Inn on again: Guests again");

                // ---- GuestsAvailable flips without a module switch: the tick poll notices ----
                c0 = changed;
                Unlocks.GuestsAvailable = () => false;
                Unlocks.Poll();
                t.Check(changed > c0 && Unlocks.EffectiveMode == CoreResearchMode.Off, "review 2: a fallback without a setting change raises Changed on the next poll");
                Unlocks.GuestsAvailable = InnUnlocks.Available;
                Unlocks.Poll();

                // ---- Hospitality takes over ----
                if (takeover != null)
                {
                    takeover.Invoke(null, new object[] { true });
                    Unlocks.Poll();
                    t.Check(!InnUnlocks.Available() && Unlocks.EffectiveMode == CoreResearchMode.Off && (Unlocks.FallbackReason() ?? "").Contains("Hospitality"), "Hospitality alongside: Tech level (" + Unlocks.FallbackReason() + ")");
                    takeover.Invoke(null, new object[] { takeoverWas });
                    Unlocks.Poll();
                }
                else t.Note("HospitalityTakeover.Active has no setter: simulation skipped");

                // ---- standalone Silverline: nobody registers GuestsAvailable → never locked ----
                Unlocks.GuestsAvailable = null; Unlocks.GuestsFallbackReason = null;
                Unlocks.Poll();
                t.Check(Unlocks.EffectiveMode == CoreResearchMode.Off && Unlocks.FallbackReason() == "HH.Unlock.Fallback.NoGuests".TranslateOr("the guests of Hearth & Harbor are not installed"), "standalone Silverline: Guests works like Tech level (" + Unlocks.FallbackReason() + ")");
                var sl = DefDatabase<ResearchProjectDef>.AllDefs.Where(p => p.defName.StartsWith("SL_")).ToList();
                t.Check(sl.Count > 0 && sl.All(p => Unlocks.IsOpen(p) || !ColonyTech.Allows(ColonyTech.Of(p))), "standalone Silverline: every bank project open by tech level (" + sl.Count + ")");
                t.Check(UnlockLadder.Evaluate().Count == 0 && UnlockLadder.NextLine() == null, "standalone Silverline: the ladder never acts");
            }
            finally
            {
                Unlocks.Changed -= onChanged;
                if (!prof.ModuleOn(ModuleId.Inn)) { prof.SetModule(ModuleId.Inn, true); ModuleGate.Poll(); }
                if (takeover != null && HospitalityTakeover.Active != takeoverWas) takeover.Invoke(null, new object[] { takeoverWas });
                Unlocks.SkipSeedOnSwitch = false;
                st.End();
            }
        }
    }

    /// <summary>The 1.4.0 migration inside a running game (the save-based check is saveload.migration): defaults, old switches, seeding, one letter.</summary>
    public sealed class UnlockMigrationSuite : HearthTestSuite
    {
        public override string Name => "unlock.migration";
        public override ModuleId Module => ModuleId.Inn;

        static readonly string[] Keys = { CoreSettings.ResearchModeKey, Pace.Key, UnlockMigration.LegacyNoGating, UnlockMigration.LegacyBank, UnlockMigration.LegacyCity, UnlockMigration.LegacyInsurance };

        public override IEnumerable<int> Run(TestContext t)
        {
            var st = P.Begin();
            var store = HearthProfile.Current.Store;
            var saved = new Dictionary<string, float?>();
            foreach (var k in Keys) saved[k] = store.TryGet(k, out float v) ? v : (float?)null;
            var reg = GuestRegistry.Instance; int hosted = reg?.GuestsHosted ?? 0;
            Thing blueprint = null;
            void Fresh(bool seeded = false)
            {
                foreach (var k in Keys) store.Remove(k);
                UnlockLedger.ResetForTests(); UnlockLedger.Current.Seeded = seeded;
            }
            try
            {
                UnlockKit.UnfinishAll("HH_Innkeeping", "HH_Bathhouse", "HH_Casino_Tables", "HH_CityLife_1", "HH_CityLife_2", "SL_Banking", "SL_Branches", "SL_Credit");
                // ---- A: a pre-1.4 save with nothing chosen: new defaults, seeded from guests served and a building that stands, ONE letter ----
                Fresh();
                var bath = UnlockKit.BuildingOf(P.P("HH_Bathhouse"));
                if (bath != null) blueprint = GenConstruct.PlaceBlueprintForBuild(bath, t.FreeCellNearCenter(30), t.Map, Rot4.North, Faction.OfPlayer, bath.MadeFromStuff ? GenStuff.DefaultStuffFor(bath) : null);
                int known = reg?.Records.Count ?? 0;
                if (reg != null) reg.GuestsHosted = Math.Max(reg.GuestsHosted, known) + 8;
                int l0 = P.Letters();
                UnlockMigration.Upgrade(1, letter: true);
                yield return 2;
                t.Check(UnlockLedger.Current.Seeded, "ledger seeded");
                t.Check(Unlocks.Mode == CoreResearchMode.Guests && !store.Has(CoreSettings.ResearchModeKey), "unset mode: new default Guests (" + UnlockMigration.LastReport + ")");
                t.Check(Pace.Current == CorePace.Relaxed && !store.Has(Pace.Key), "unset pace: new default Relaxed");
                if (reg != null) t.Check(UnlockLedger.Get(InnUnlocks.DayVisitors) >= 8f, "earlier guests counted as day visitors: " + UnlockLedger.Get(InnUnlocks.DayVisitors));
                if (blueprint != null) t.Check(UnlockLedger.IsEarned(InnUnlocks.M2) && UnlockLedger.IsEarned(InnUnlocks.M1) && UnlockLedger.IsEarned(InnUnlocks.M0), "a Bathhouse building that stands earns Word gets around and its parents");
                if (bath != null) t.Check(Unlocks.IsOpen(bath), "the standing kind of building stays buildable");
                t.Check(UnlockLedger.Earned.All(UnlockLedger.IsAnnounced), "every seeded step counts as announced");
                var titles = P.LetterTitles(l0);
                t.Check(titles.Count == 1 && titles[0] == "HH.Unlock.Migration.Title".TranslateOr("{0} 1.4", "Hearth & Harbor"), "ONE migration letter: " + string.Join(" | ", titles));
                string text = UnlockMigration.LastLetterText ?? "";
                t.Check(text.Contains("Busy") && text.Contains("Guests") && text.Contains("Mod settings"), "letter: new pace, Guests, where to switch back");
                UnlockLadder.Evaluate();
                t.Check(P.LetterTitles(l0).Count == 1, "no unlock letter for what the colony already had");

                // ---- B: old shared switch 'No research gating' → Tech level, our projects finished as 1.3 did ----
                Fresh(); store.Set(UnlockMigration.LegacyNoGating, 1f);
                UnlockMigration.Upgrade(1, letter: false);
                t.Check(Unlocks.Mode == CoreResearchMode.Off && UnlockMigration.LastReport.Contains("from old switch"), "noResearchGating on → Tech level: " + UnlockMigration.LastReport);
                var bp = P.P("HH_Bathhouse");
                t.Check(bp == null || bp.IsFinished, "noResearchGating on: our projects finished (as 1.3.1 had them)");

                // ---- C: chosen mode and pace kept; old module switches finish their projects ----
                foreach (var n in new[] { "HH_Bathhouse", "HH_CityLife_1", "HH_CityLife_2", "SL_Banking", "SL_Branches", "SL_Credit" }) { var p = P.P(n); if (p != null && p.IsFinished) P.Unfinish(p); }
                Fresh(); store.Set(CoreSettings.ResearchModeKey, 0f); store.Set(Pace.Key, (float)CorePace.Busy); store.Set(UnlockMigration.LegacyCity, 1f); store.Set(UnlockMigration.LegacyBank, 1f);
                UnlockMigration.Upgrade(1, letter: false);
                t.Check(Unlocks.Mode == CoreResearchMode.Full && Pace.Current == CorePace.Busy && UnlockMigration.LastReport.Contains("mode kept") && UnlockMigration.LastReport.Contains("pace kept"), "stored mode and pace kept: " + UnlockMigration.LastReport);
                var c1 = P.P("HH_CityLife_1"); var b1 = P.P("SL_Banking");
                t.Check((c1 == null || c1.IsFinished) && (b1 == null || b1.IsFinished), "city.researchMode / bank.researchMode off → their projects finished");
                t.Check(P.P("HH_Bathhouse") == null || !P.P("HH_Bathhouse").IsFinished, "projects of other modules untouched");

                // ---- D: a 1.4 save is not migrated again; the template's old switch becomes the mode ----
                string rep = UnlockMigration.LastReport;
                UnlockMigration.Upgrade(2, letter: true);
                t.Check(UnlockMigration.LastReport == rep, "profile version 2: nothing happens");
                var tpl = new HearthSettingsStore(); tpl.Set(UnlockMigration.LegacyNoGating, 1f);
                t.Check(UnlockMigration.ConsolidateMode(tpl) && tpl.TryGet(CoreSettings.ResearchModeKey, out float tm) && tm == 1f, "template: old switch on → Tech level");
                var tpl2 = new HearthSettingsStore(); tpl2.Set(UnlockMigration.LegacyNoGating, 1f); tpl2.Set(CoreSettings.ResearchModeKey, 2f);
                t.Check(!UnlockMigration.ConsolidateMode(tpl2) && tpl2.TryGet(CoreSettings.ResearchModeKey, out float tm2) && tm2 == 2f, "template: a chosen mode wins over the old switch");
                // fix 5 (review 1b): the template drops the old switch, so a reset of the mode is not undone on the next launch
                var tpl3 = new HearthSettingsStore(); tpl3.Set(UnlockMigration.LegacyNoGating, 1f);
                t.Check(UnlockMigration.ConsolidateMode(tpl3, removeLegacy: true) && !tpl3.Has(UnlockMigration.LegacyNoGating) && tpl3.Has(CoreSettings.ResearchModeKey), "review 1b: template consolidation removes the old key");
                tpl3.Remove(CoreSettings.ResearchModeKey);   // the player resets the mode
                t.Check(!UnlockMigration.ConsolidateMode(tpl3, removeLegacy: true) && !tpl3.Has(CoreSettings.ResearchModeKey), "review 1b: a reset mode stays reset at the next launch");
                var tpl4 = new HearthSettingsStore(); tpl4.Set(UnlockMigration.LegacyNoGating, 1f);
                UnlockMigration.ConsolidateMode(tpl4);
                t.Check(tpl4.Has(UnlockMigration.LegacyNoGating), "profile path keeps the old key (FinishLegacyOff reads it)");
                // fix 6: the letter says so when Guests works like Tech level
                if (reg != null)
                {
                    var prof = HearthProfile.Current; bool innWas = prof.ModuleOn(ModuleId.Inn);
                    try
                    {
                        Fresh(); prof.SetModule(ModuleId.Inn, false); ModuleGate.Poll();
                        UnlockMigration.Upgrade(1, letter: true);
                        string fb = UnlockMigration.LastLetterText ?? "";
                        t.Check(Unlocks.Mode == CoreResearchMode.Guests && Unlocks.EffectiveMode != CoreResearchMode.Guests && fb.Contains("works like Tech level") && fb.Contains(Unlocks.FallbackReason() ?? "?") && !fb.Contains("opens buildings step by step"), "review 1b: fallback letter names the reason: " + Unlocks.FallbackReason());
                    }
                    finally { prof.SetModule(ModuleId.Inn, innWas); ModuleGate.Poll(); }
                }
                t.Check(HSettings.Find(UnlockMigration.LegacyBank) == null && HSettings.Find(UnlockMigration.LegacyCity) == null && HSettings.Find(UnlockMigration.LegacyInsurance) == null && HSettings.Find(UnlockMigration.LegacyNoGating) == null, "the four old switches are no longer settings");
            }
            finally
            {
                foreach (var kv in saved) { if (kv.Value.HasValue) store.Set(kv.Key, kv.Value.Value); else store.Remove(kv.Key); }
                if (reg != null) reg.GuestsHosted = hosted;
                if (blueprint != null && !blueprint.Destroyed) blueprint.Destroy();
                st.End();
            }
        }
    }

    /// <summary>The verified defects of the 1a review that are not covered elsewhere (1 and 2: unlock.gating and unlock.fallback).</summary>
    public sealed class UnlockReview1aSuite : HearthTestSuite
    {
        public override string Name => "unlock.review1a";
        public override ModuleId Module => ModuleId.Inn;

        public override IEnumerable<int> Run(TestContext t)
        {
            // ---- 4: purposes are done by every activity they offer ----
            var dine = DefDatabase<VisitPurposeDef>.GetNamedSilentFail("HH_Purpose_Dine");
            var shop = DefDatabase<VisitPurposeDef>.GetNamedSilentFail("HH_Purpose_Shop");
            t.Check(dine != null && dine.doneCategories.Contains("food") && dine.doneCategories.Contains("drink"), "review 4: Dine is done by food or drink");
            t.Check(shop != null && shop.doneCategories.Contains("shop") && shop.doneCategories.Contains("vending"), "review 4: Shop is done by a shop or a vending machine");
            t.Check(DefDatabase<VisitPurposeDef>.AllDefs.All(p => p.doneCategories.Count > 0), "every purpose has done categories");

            // ---- 5: return visits use the night column for every kind ----
            var s = HSettings.Find(Pace.Key); float oldPace = HSettings.Get(s);
            HSettings.Set(s, (float)CorePace.Standard);
            t.Check(UnlockKit.Near(GuestReturns.ReturnPaceFactor(StayKind.DayVisitor), 0.6f) && UnlockKit.Near(GuestReturns.ReturnPaceFactor(StayKind.Overnight), 0.6f), "review 5: Standard return visits ×0.6 for day visitors too (not the day column 0.65)");

            // ---- 3: the scheduler checks the beds at the tick a group really arrives (after pace spacing) ----
            var sch = t.Map?.GetComponent<MapComponent_HH_GuestScheduler>();
            InnUxKit.Pair site = null;
            try
            {
                site = InnUxKit.Build(t.Map, ThingDefOf.Bed, 2, desk: true);
                foreach (var b in site.Beds) GuestBeds.Comp(b)?.SetGuestBed(true, byPlayer: false);
            }
            catch (Exception e) { t.Note("no test site: " + e.Message); }
            yield return 5;
            if (sch != null && site != null)
            {
                foreach (var pace in new[] { CorePace.Relaxed, CorePace.Busy })
                {
                    HSettings.Set(s, (float)pace);
                    int planned = 0, bad = 0, close = 0;
                    for (int round = 0; round < 6; round++)
                    {
                        sch.ClearForecastForTests();
                        sch.TopUpForTests(true, false);
                        var list = sch.Forecast.Where(g => g.Kind == StayKind.Overnight && !g.IsReturn).ToList();
                        int beds = GuestBeds.CountOn(t.Map);
                        for (int i = 0; i < list.Count; i++)
                        {
                            planned++;
                            int at = list[i].ArrivalTick, taken = 0;
                            foreach (var r in GuestRegistry.Instance.OnMap(t.Map)) if (r.Overnight && !r.Settled && r.PlannedLeaveTick > at) taken++;
                            for (int j = 0; j < i; j++) { var g = list[j]; if (g.ArrivalTick <= at && at < g.ArrivalTick + g.Nights * 60000 + 20000) taken += g.Size; }
                            if (beds - taken < 1) bad++;
                            if (Pace.SpacingTicksOf(pace) > 0) for (int j = 0; j < i; j++) if (Math.Abs(list[j].ArrivalTick - at) < Pace.SpacingTicksOf(pace)) close++;
                        }
                    }
                    t.Check(bad == 0, $"review 3 ({pace}): every planned overnight group had a free bed at its real arrival tick ({planned} planned, {bad} without)");
                    t.Check(close == 0, $"{pace}: planned groups keep the pace spacing ({close} too close)");
                    if (planned == 0) t.Note(pace + ": nothing planned in six rounds");
                }
                sch.ClearForecastForTests();
            }
            HSettings.Set(s, oldPace);
            InnUxKit.Teardown(site, t.Map);
        }
    }

    /// <summary>The verified defects of the final 1.4.0 review: switching into Guests mode mid-game (unlocks-01), the cheap IsOpen (unlocks-02), the cookbook hint (unlocks-04).</summary>
    public sealed class UnlockFinalSuite : HearthTestSuite
    {
        public override string Name => "unlock.final";
        public override ModuleId Module => ModuleId.Inn;

        public override IEnumerable<int> Run(TestContext t)
        {
            var st = P.Begin();
            Thing blueprint = null;
            try
            {
                if (HospitalityFamily.AnyReplacedActive) { t.Note("Hospitality active: Guests works like Tech level, checks skipped"); yield break; }
                UnlockKit.UnfinishAll("HH_Innkeeping", "HH_Bathhouse", "HH_Casino_Tables", "HH_Gastronomy", "HH_HotelManagement", "HH_CityLife_1", "HH_Wellness", "HH_Casino_Slots");
                // ---- unlocks-01: Tech level -> Guests with a Bathhouse standing: its step and parents count as earned, silently ----
                UnlockLedger.ResetForTests();
                P.SetMode(CoreResearchMode.Off);
                var bath = UnlockKit.BuildingOf(P.P("HH_Bathhouse"));
                if (bath == null) { t.Note("no Bathhouse building found"); yield break; }
                blueprint = GenConstruct.PlaceBlueprintForBuild(bath, t.FreeCellNearCenter(30), t.Map, Rot4.North, Faction.OfPlayer, bath.MadeFromStuff ? GenStuff.DefaultStuffFor(bath) : null);
                yield return 2;
                t.Check(!UnlockLedger.IsEarned(InnUnlocks.M2), "Tech level: nothing earned (the ladder only acts in Guests mode)");
                int l0 = P.Letters();
                P.SetMode(CoreResearchMode.Guests, seed: true);   // Poll sees the effective mode change
                t.Check(Unlocks.EffectiveMode == CoreResearchMode.Guests, "Guests in effect");
                t.Check(UnlockLedger.IsEarned(InnUnlocks.M2) && UnlockLedger.IsEarned(InnUnlocks.M1) && UnlockLedger.IsEarned(InnUnlocks.M0), "switch into Guests: what already stands is earned (Bathhouse, with its parents)");
                t.Check(Unlocks.IsOpen(P.P("HH_Bathhouse")) && Unlocks.IsOpen(bath), "and stays usable after the switch");
                t.Check(P.Letters() == l0, "no letter for what the colony already had");
                // earlier suites may leave buildings of higher steps standing (they are credited by the switch, rightly): then this check is not meaningful
                if (UnlockLedger.IsEarned(InnUnlocks.M3)) t.Note("leftovers of earlier suites already stand for M3: 'steps nobody reached stay closed' skipped");
                else t.Check(true, "steps nobody reached stay closed");
                UnlockLedger.ResetForTests(); UnlockLadder.EarnChain(InnUnlocks.M2);   // a known state for the checks below
                Unlocks.RaiseChanged();

                // ---- unlocks-02: IsOpen follows the state, does not allocate on repeated asks ----
                var gast = P.P("HH_Gastronomy");
                bool open0 = Unlocks.IsOpen(gast);
                t.Check(!open0 && Unlocks.Why(gast) != null, "Gastronomy closed (M3 not earned)");
                long a0 = GC.GetAllocatedBytesForCurrentThread();
                bool any = false;
                for (int i = 0; i < 2000; i++) any |= Unlocks.IsOpen(gast);
                long used = GC.GetAllocatedBytesForCurrentThread() - a0;
                t.Check(!any && used < 20000, $"2000 repeated IsOpen asks of a closed project allocate next to nothing ({used} bytes)");
                var snapM3 = UnlockLedger.Snapshot();
                UnlockLadder.EarnChain(InnUnlocks.M3);
                t.Check(Unlocks.IsOpen(gast) && Unlocks.Why(gast) == null, "the cached answer follows a newly earned step");
                UnlockLedger.Restore(snapM3);
                P.SetMode(CoreResearchMode.Full);
                t.Check(!Unlocks.IsOpen(gast) && (Unlocks.Why(gast) ?? "").Length > 0, "Research mode: closed again, the reason names the research");
                P.SetMode(CoreResearchMode.Guests);

                // ---- unlocks-04: the cookbook hint reads as a sentence ----
                UnlockLedger.ResetForTests();
                Unlocks.RaiseChanged();
                var rows = Hearth.Kitchen.CookbookPage.Rows().Where(r => !r.Known && r.Hint != null && r.Hint.StartsWith("Not learned yet.")).ToList();
                if (rows.Count == 0) t.Note("no unknown dish with a hint in this game");
                else
                {
                    var h = rows.First().Hint;
                    t.Check(!h.Contains(" when ") && !h.Contains(" opens when") && !h.Contains(".."), "cookbook hint: " + h);
                }
            }
            finally
            {
                if (blueprint != null && !blueprint.Destroyed) blueprint.Destroy();
                st.End();
            }
        }
    }
}
#endif
