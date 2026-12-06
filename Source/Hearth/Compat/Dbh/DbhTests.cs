// SPDX-License-Identifier: MIT
// Compat suites (1.4.0). They need Dubs Bad Hygiene / Vanilla Factions Expanded in the load order (tools/compat_mods.sh) and skip themselves otherwise.
#if HH_TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;
using Hearth.City;
using Hearth.City.Tests;
using Hearth.Testing;

namespace Hearth.Compat.Dbh.Tests
{
    public sealed class CompatDbhSuite : HearthTestSuite
    {
        public override string Name => "compat.dbh";
        public override ModuleId Module => ModuleId.Inn;
        public override int MaxTicks => 14000;

        public override IEnumerable<int> Run(TestContext t) => GuestTestKit.WithoutGuestBrain(Body(t));

        static void SetBladder(Pawn p, float v)
        {
            foreach (var n in p.needs.AllNeeds) if (n.GetType() == DbhTypes.BladderNeed) n.CurLevel = v;
        }

        IEnumerable<int> Body(TestContext t)
        {
            if (!DbhTypes.Active) { t.Note("Dubs Bad Hygiene is not loaded: skipped"); yield break; }
            var map = t.Map; CityTestKit.ResearchOff();
            t.Check(DbhTypes.Resolved, "DBH types resolved by name");
            t.Check(HSettings.Find(DbhSettings.FeeToilet) != null && HSettings.Find(DbhSettings.Scope) != null, "fee settings registered while DBH is active");
            t.Check(DbhFees.Fee(DbhFixture.Toilet) == Money.FromSilver(2) && DbhFees.Fee(DbhFixture.Shower) == Money.FromSilver(4) && DbhFees.Fee(DbhFixture.Bath) == Money.FromSilver(8), "fees 2 / 4 / 8 silver");

            // spike: patches and think nodes are in
            var patched = HearthMod.Harmony.GetPatchedMethods().ToList();
            t.Check(patched.Any(m => m == DbhTypes.PawnAllowedMethod), "gate patched on Building_AssignableFixture.PawnAllowed");
            t.Check(patched.Any(m => m.DeclaringType == DbhTypes.ToiletDriver && m.Name == "MakeNewToils"), "pay toil patched into JobDriver_UseToilet");
            var duty = DefDatabase<DutyDef>.GetNamed("HH_GuestStay");
            var root = duty.thinkNode as ThinkNode_Priority;
            bool hasToilet = root != null && root.subNodes.Any(n => n is ThinkNode_Tagger tg && tg.subNodes.Any(s => s.GetType() == DbhTypes.UseToiletGiver));
            bool hasWash = root != null && root.subNodes.Any(n => n is ThinkNode_Tagger tg && tg.subNodes.Any(s => s.GetType() == DbhTypes.HaveWashGiver));
            t.Check(hasToilet && hasWash, "toilet and wash givers are in the guest duty think tree");
            t.Check(DbhCompatModule.InsertThinkNodes() == 0, "inserting twice adds nothing");

            // layout: a venue room with a latrine, one latrine in the open
            var inner = CityTestKit.FindArea(map, 9, 7, 4);
            CityTestKit.BuildRoom(map, inner);
            var cab = CityTestKit.Spawn(map, "HH_ArcadeCabinet", new IntVec3(inner.minX + 1, 0, inner.maxZ), Rot4.South);
            var cab2 = CityTestKit.Spawn(map, "HH_ArcadeCabinet", new IntVec3(inner.minX + 3, 0, inner.maxZ), Rot4.South);
            CityTestKit.Power(cab); CityTestKit.Power(cab2);
            var inLat = CityTestKit.Spawn(map, "PitLatrine", new IntVec3(inner.maxX, 0, inner.maxZ - 2), Rot4.West);
            CityTestKit.Sign(map, new IntVec3(inner.minX, 0, inner.minZ), ArcadeDefs.VenueArcade);
            var open = CityTestKit.FindArea(map, 5, 5, 9);
            CityTestKit.Clear(map, open);
            var outLat = CityTestKit.Spawn(map, "PitLatrine", open.CenterCell, Rot4.South);
            map.regionAndRoomUpdater.RebuildAllRegionsAndRooms(); Venues.MarkDirty(map); CityScan.MarkDirty(map);

            t.Check(DbhFees.IsFeeFixture(inLat) && DbhTypes.KindOf(inLat) == DbhFixture.Toilet, "latrine is a toilet fixture");
            t.Check(DbhFees.DefaultPaid(inLat), "scope venue rooms: a latrine in an arcade is paid");
            t.Check(!DbhFees.DefaultPaid(outLat), "a latrine outside any venue is free");
            HSettings.Set(DbhSettings.Scope, (float)(int)DbhFeeScope.Off); DbhFees.Clear();
            t.Check(!DbhFees.DefaultPaid(inLat), "scope off: nothing paid");
            HSettings.Set(DbhSettings.Scope, (float)(int)DbhFeeScope.AllPublic); DbhFees.Clear();
            t.Check(DbhFees.DefaultPaid(outLat), "scope all public: the latrine in the open is paid");
            HSettings.Set(DbhSettings.Scope, (float)(int)DbhFeeScope.VenueRoomsOnly); DbhFees.Clear();
            PaidState.SetOverride(outLat, true); t.Check(DbhFees.Effective(outLat), "per-fixture switch overrides the scope");
            PaidState.ClearOverride(outLat);

            var guests = CityTestKit.Visitors(map, 2, inner.CenterCell + new IntVec3(0, 0, -2));
            t.Check(guests.Count >= 1, "visitors available: " + guests.Count);
            if (guests.Count == 0) yield break;
            var g = guests[0]; var info = GuestApi.Info(g);
            CityTestKit.TimetableAnything(g);
            t.Note("SPIKE: before top-up the visiting guest has the DBH bladder need: " + DbhTypes.HasBladder(g));
            g.needs.AddOrRemoveNeedsAsAppropriate();
            t.Check(DbhTypes.HasBladder(g), "with 'Guests use toilets and showers' the guest gets the bladder need");
            t.Note("needs of the guest: " + string.Join(",", g.needs.AllNeeds.Select(n => n.GetType().Name)) + $" · race {g.def.defName} body {g.def.race.body.defName} stage {g.DevelopmentalStage} faction {g.Faction?.def.defName} colonist-like {g.IsColonist}");
            var colx = CityTestKit.FreeColonist(map);
            if (colx != null) t.Note("colonist needs: " + string.Join(",", colx.needs.AllNeeds.Select(n => n.GetType().Name)));
            var toiletJob = DefDatabase<JobDef>.GetNamedSilentFail("UseToilet");
            t.Check(toiletJob != null, "job UseToilet found");
            if (toiletJob == null || !DbhTypes.HasBladder(g)) yield break;

            // 1) a paying guest pays once for a working toilet
            SetBladder(g, 0.3f); info.Budget = Money.FromSilver(100); var spent0 = info.Spent; int ch0 = DbhFees.Charges;
            g.jobs.StartJob(JobMaker.MakeJob(toiletJob, inLat), JobCondition.InterruptForced);
            for (int i = 0; i < 40 && DbhFees.Charges == ch0; i++) yield return 20;
            yield return 20;
            t.Check(DbhFees.Charges == ch0 + 1, "the toilet fee was charged once: " + (DbhFees.Charges - ch0));
            t.Check(info.Spent - spent0 == Money.FromSilver(2), "2 silver: " + (info.Spent - spent0).Silver);
            if (g.CurJob != null) g.jobs.EndCurrentJob(JobCondition.InterruptForced);

            // 2) the free latrine charges nothing
            SetBladder(g, 0.3f); spent0 = info.Spent; ch0 = DbhFees.Charges;
            g.jobs.StartJob(JobMaker.MakeJob(toiletJob, outLat), JobCondition.InterruptForced);
            yield return 300;
            t.Check(DbhFees.Charges == ch0 && info.Spent == spent0, "no fee at the free latrine");
            if (g.CurJob != null) g.jobs.EndCurrentJob(JobCondition.InterruptForced);

            // 3) a broke guest with no urgency is not let in
            SetBladder(g, 0.6f); info.Budget = Money.Zero;
            var ok = (AcceptanceReport)DbhTypes.PawnAllowedMethod.Invoke(inLat, new object[] { g });
            t.Check(!ok.Accepted, "a broke guest may not use the paid toilet: " + ok.Reason);
            // 4) colonists are never gated
            var col = CityTestKit.FreeColonist(map);
            if (col != null) { var okc = (AcceptanceReport)DbhTypes.PawnAllowedMethod.Invoke(inLat, new object[] { col }); t.Check(okc.Accepted || !string.IsNullOrEmpty(okc.Reason) && !okc.Reason.Contains("silver"), "colonists are not charged by the gate"); }

            // 5) broke and urgent: uses it free, a little unhappier, a log line for the report
            SetBladder(g, 0.05f); float sat0 = info.Satisfaction; int free0 = DbhFees.FreeUses; spent0 = info.Spent;
            var ok2 = (AcceptanceReport)DbhTypes.PawnAllowedMethod.Invoke(inLat, new object[] { g });
            t.Check(ok2.Accepted, "an urgent guest is let in even when broke");
            g.jobs.StartJob(JobMaker.MakeJob(toiletJob, inLat), JobCondition.InterruptForced);
            for (int i = 0; i < 40 && DbhFees.FreeUses == free0; i++) yield return 20;
            yield return 20;
            t.Check(DbhFees.FreeUses == free0 + 1 && info.Spent == spent0, "used free: " + (DbhFees.FreeUses - free0));
            t.Check(info.Satisfaction < sat0, $"and unhappier: {sat0:0.000} to {info.Satisfaction:0.000}");
            t.Check(Guard.Paused.Count() == 0, "no module paused");
        }
    }

    /// <summary>Vanilla Factions Expanded: its machines are found (table) and priced like our own.</summary>
    public sealed class CompatVfeSuite : HearthTestSuite
    {
        public override string Name => "compat.vfe";
        public override ModuleId Module => ModuleId.CityLife;
        public override int MaxTicks => 4000;

        public override IEnumerable<int> Run(TestContext t)
        {
            bool vfe = ModsConfig.IsActive("OskarPotocki.VanillaFactionsExpanded.Core") || ModsConfig.IsActive("VanillaExpanded.VFECore");
            if (!vfe) { t.Note("Vanilla Factions Expanded is not loaded: skipped"); yield break; }
            var map = t.Map; CityTestKit.ResearchOff();
            int fromVfe = ArcadeRules.CountFrom("Vanilla Factions Expanded - Core") + ArcadeRules.CountFrom("VFE") + ArcadeRules.CountFrom("Vanilla Factions Expanded");
            t.Note("sources: " + string.Join(", ", ArcadeRules.FoundPerSource.Select(x => x.Key + " " + x.Value)));
            var known = ArcadeRules.All.Where(i => i.Known).Select(i => i.Def.defName).ToList();
            t.Check(known.Count >= 1, "play buildings from the mod table found: " + string.Join(",", known));
            var any = ArcadeRules.All.FirstOrDefault(i => i.Known && i.Source != "vanilla" && i.Source != "Hearth & Harbor");
            t.Check(any != null, "a building from a foreign mod is counted");
            if (any != null)
            {
                var area = CityTestKit.FindArea(map, 7, 7, 5); CityTestKit.Clear(map, area);
                var th = ThingMaker.MakeThing(any.Def, any.Def.MadeFromStuff ? GenStuff.DefaultStuffFor(any.Def) : null);
                th.SetFactionDirect(Faction.OfPlayer);
                GenSpawn.Spawn(th, area.CenterCell, map);
                bool priced = ArcadePricing.TryPrice(th, null, out var p, out _);
                t.Check(priced && p >= Money.FromSilver(2) && p <= Money.FromSilver(30), $"{any.Def.defName} priced {(priced ? p.Silver.ToString("0.0") : "-")} silver (2..30)");
                th.Destroy();
            }
            var report = ArcadeDebug.Report();
            t.Check(report.Contains("Vanilla") || report.Contains("VFE"), "debug action lists the foreign buildings");
            t.Note(report);
            t.Check(Guard.Paused.Count() == 0, "no module paused");
        }
    }
}
#endif
