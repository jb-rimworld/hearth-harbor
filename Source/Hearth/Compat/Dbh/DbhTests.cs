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

            // VenueRoomsOnly: a small room that opens into a venue counts only as a bathroom, never as a bedroom with an ensuite
            var closet = new CellRect(inner.maxX + 2, inner.minZ + 1, 3, 3);
            var cOuter = closet.ExpandedBy(1);
            CityTestKit.Clear(map, new CellRect(inner.maxX + 2, cOuter.minZ, 4, 5));
            foreach (var c in cOuter.EdgeCells.Where(c => c.x > inner.maxX + 1)) { var w = ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.WoodLog); w.SetFactionDirect(Faction.OfPlayer); GenSpawn.Spawn(w, c, map); }
            var doorCell = new IntVec3(inner.maxX + 1, 0, inner.minZ + 2);
            foreach (var old in doorCell.GetThingList(map).ToList()) if (old.def.category == ThingCategory.Building) old.Destroy();
            var dr = ThingMaker.MakeThing(ThingDefOf.Door, ThingDefOf.WoodLog); dr.SetFactionDirect(Faction.OfPlayer); GenSpawn.Spawn(dr, doorCell, map);
            foreach (var c in cOuter.Cells.Where(c => c.x > inner.maxX + 1)) map.roofGrid.SetRoof(c, RoofDefOf.RoofConstructed);
            var cLat = CityTestKit.Spawn(map, "PitLatrine", new IntVec3(closet.maxX, 0, closet.maxZ), Rot4.West);
            var cBed = CityTestKit.Spawn(map, "Bed", new IntVec3(closet.minX, 0, closet.minZ + 1), Rot4.North);
            map.regionAndRoomUpdater.RebuildAllRegionsAndRooms(); Venues.MarkDirty(map); CityScan.MarkDirty(map); DbhFees.Clear();
            t.Check(cBed.Spawned && cLat.Spawned && cLat.GetRoom() != inLat.GetRoom(), "the small side room is a room of its own with a bed and a latrine");
            t.Check(!DbhFees.DefaultPaid(cLat) && DbhFees.VenueOf(cLat) == null, "a small bedroom with an ensuite that opens into a venue stays free");
            cBed.Destroy(); map.regionAndRoomUpdater.RebuildAllRegionsAndRooms(); Venues.MarkDirty(map); DbhFees.Clear();
            t.Check(DbhFees.VenueOf(cLat) != null && DbhFees.DefaultPaid(cLat), "without the bed it is a bathroom behind a venue door and is paid");
            DbhFees.Clear();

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
            // load: our in-memory state is cleared, the paid job is in the saved component: the same job's use toil does not charge again
            var drv = g.jobs?.curDriver;
            if (drv != null && drv.job != null)
            {
                t.Check(CityGameComponent.Instance.IsJobPaid(drv.job.loadID), "the paid restroom job is remembered in the saved state");
                DbhFees.Clear();
                DbhFees.Pay(drv);
                t.Check(DbhFees.Charges == ch0 + 1 && info.Spent - spent0 == Money.FromSilver(2), "after a load the same job is not charged twice");
            }
            else t.Note("the toilet job had already ended: second-charge check not exercised");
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
            if (g.CurJob != null) g.jobs.EndCurrentJob(JobCondition.InterruptForced);

            // 6) "Guests who cannot pay look elsewhere" off: a broke guest without urgency is let in, uses it free with a small malus, no end-job loop
            HSettings.Set(DbhSettings.RefuseWhenBroke, 0f);
            SetBladder(g, 0.6f); info.Budget = Money.Zero; sat0 = info.Satisfaction; free0 = DbhFees.FreeUses; spent0 = info.Spent; int ref0 = DbhFees.Refusals;
            var ok3 = (AcceptanceReport)DbhTypes.PawnAllowedMethod.Invoke(inLat, new object[] { g });
            t.Check(ok3.Accepted, "setting off: a broke guest is let in");
            var broke = JobMaker.MakeJob(toiletJob, inLat);
            g.jobs.StartJob(broke, JobCondition.InterruptForced);
            for (int i = 0; i < 40 && DbhFees.FreeUses == free0; i++) yield return 20;
            yield return 5;
            t.Check(DbhFees.FreeUses == free0 + 1 && DbhFees.Refusals == ref0 && info.Spent == spent0, $"used free, no refusal: free {DbhFees.FreeUses - free0}, refused {DbhFees.Refusals - ref0}");
            t.Check(info.Satisfaction < sat0, "with a small malus");
            t.Check(g.CurJob == broke, "the job is not ended");
            if (g.CurJob != null) g.jobs.EndCurrentJob(JobCondition.InterruptForced);
            HSettings.Set(DbhSettings.RefuseWhenBroke, 1f);

            // 7) the gate let the guest through but the payment failed (setting on): the refusal is remembered, the gate keeps them from picking this fixture again
            DbhFees.Clear(); SetBladder(g, 0.6f); info.Budget = Money.FromSilver(100); ref0 = DbhFees.Refusals; free0 = DbhFees.FreeUses;
            t.Check(((AcceptanceReport)DbhTypes.PawnAllowedMethod.Invoke(inLat, new object[] { g })).Accepted, "with money the gate lets the guest in");
            bool goesOn = DbhFees.ResolveFailedCharge(g, inLat, DbhFixture.Toilet, Money.FromSilver(2));
            t.Check(!goesOn && DbhFees.Refusals == ref0 + 1 && DbhFees.FreeUses == free0, "a failed payment although the gate passed: the job ends and counts as a refusal");
            t.Check(DbhFees.Remembered(g, inLat), "the refusal is remembered for this guest and fixture");
            var ok4 = (AcceptanceReport)DbhTypes.PawnAllowedMethod.Invoke(inLat, new object[] { g });
            t.Check(!ok4.Accepted, "the gate now refuses that fixture for the guest, so it is not picked again at once: " + ok4.Reason);
            SetBladder(g, 0.05f);
            t.Check(((AcceptanceReport)DbhTypes.PawnAllowedMethod.Invoke(inLat, new object[] { g })).Accepted, "an urgent guest is still let in");
            SetBladder(g, 0.6f);
            t.Check(DbhFees.ResolveFailedCharge(g, inLat, DbhFixture.Toilet, Money.FromSilver(2)) == false && DbhFees.Refusals == ref0 + 2, "repeated, still no loop of free uses");
            DbhFees.Clear();
            t.Check(((AcceptanceReport)DbhTypes.PawnAllowedMethod.Invoke(inLat, new object[] { g })).Accepted, "the memory is gone after a clear");
            HSettings.Set(DbhSettings.RefuseWhenBroke, 0f);
            t.Check(DbhFees.ResolveFailedCharge(g, inLat, DbhFixture.Toilet, Money.FromSilver(2)), "with the gate setting off a failed payment lets the use go ahead free");
            HSettings.Set(DbhSettings.RefuseWhenBroke, 1f); DbhFees.Clear();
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
