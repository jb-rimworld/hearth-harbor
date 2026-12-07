// SPDX-License-Identifier: MIT
// In-game test suites of the arcade (1.4.0). Compiled only with HH_TESTS (Source/build.sh --tests).
#if HH_TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;
using Hearth.Testing;

namespace Hearth.City.Tests
{
    /// <summary>Defs, the generic rule for play buildings and the price formula.</summary>
    public sealed class CityArcadeRulesSuite : HearthTestSuite
    {
        public override string Name => "city.arcaderules";
        public override ModuleId Module => ModuleId.CityLife;
        public override int MaxTicks => 3000;

        public override IEnumerable<int> Run(TestContext t)
        {
            t.Check(ArcadeDefs.VenueArcade != null && ArcadeDefs.Purpose != null && ArcadeDefs.EnjoyedArcade != null, "arcade venue type, purpose and thought exist");
            t.Check(ArcadeDefs.Cabinet != null && ArcadeDefs.Pinball != null, "own cabinet and pinball table exist");
            t.Check(DefDatabase<JobDef>.GetNamedSilentFail("HH_ArcadePlay")?.driverClass != null, "play job with a driver");
            t.Check(GuestActivities.All.Any(a => a.Id == "city.arcade"), "activity city.arcade registered");
            var draws = DayDraws.All.Where(d => d.Purpose == ArcadeDefs.Purpose).ToList();
            t.Check(draws.Count == 1 && draws[0].Id == "venue:HH_Venue_Arcade", "exactly one day draw for the arcade purpose, the venue draw of the day-tour package: " + string.Join(",", draws.Select(d => d.Id)));
            t.Check(ArcadeRules.IsMachine(ArcadeDefs.Cabinet) && ArcadeRules.IsMachine(ArcadeDefs.Pinball), "own machines are recognised");
            var bill = DefDatabase<ThingDef>.GetNamedSilentFail("BilliardsTable");
            t.Check(bill != null && ArcadeRules.IsMachine(bill), "vanilla billiards table is recognised by the generic rule");
            var tv = DefDatabase<ThingDef>.GetNamedSilentFail("TubeTelevision");
            t.Check(tv != null && ArcadeRules.IsMachine(tv), "vanilla television is recognised");

            // exclusions: no drugs, no reading, no gambling kinds, no beds, none of our own non-arcade buildings
            var bad = ArcadeRules.All.Where(i => i.Giver != null && (i.Giver.joyKind?.defName == "Chemical" || i.Giver.joyKind?.defName == "Gluttonous" || i.Giver.joyKind?.defName == "Reading")).Select(i => i.Def.defName).ToList();
            t.Check(bad.Count == 0, "no chemical/gluttonous/reading building counted: " + string.Join(",", bad));
            var ingest = ArcadeRules.All.Where(i => i.Giver != null && i.Giver.giverClass != null && i.Giver.giverClass.Name.Contains("Ingest")).Select(i => i.Def.defName).ToList();
            t.Check(ingest.Count == 0, "no ingest giver counted: " + string.Join(",", ingest));
            t.Check(!ArcadeRules.All.Any(i => i.Def.IsBed), "no bed counted");
            t.Check(!ArcadeRules.All.Any(i => i.Def.defName.StartsWith("HH_") && i.Def != ArcadeDefs.Cabinet && i.Def != ArcadeDefs.Pinball), "none of our other buildings (cinema, casino, spa) counted");
            t.Check(ArcadeRules.Count >= 4, "play buildings recognised: " + ArcadeRules.Count);
            t.Note("sources: " + string.Join(", ", ArcadeRules.FoundPerSource.Select(x => x.Key + " " + x.Value)));

            // the dev action report lists them
            var rep = ArcadeDebug.Report();
            t.Check(rep.Contains("HH_ArcadeCabinet") && rep.Contains("BilliardsTable"), "debug report lists the machines");

            // pricing: auto price within 2..30, a free class stays free, self-service discount
            var map = t.Map; CityTestKit.ResearchOff();
            var area = CityTestKit.FindArea(map, 9, 7, 1);
            CityTestKit.Clear(map, area);
            var cab = CityTestKit.Spawn(map, "HH_ArcadeCabinet", area.CenterCell, Rot4.South);
            CityTestKit.Power(cab);
            Money p; string cat;
            t.Check(ArcadePricing.TryPrice(cab, null, out p, out cat), "a price for a machine outside any venue");
            t.Check(p >= Money.FromSilver(2) && p <= Money.FromSilver(30), "automatic price within 2..30 silver: " + p.Silver);
            float old = HSettings.Get(ArcadeSettings.BasePrice);
            HSettings.Set(ArcadeSettings.BasePrice, 1000); ArcadeScan.Clear();
            ArcadePricing.TryPrice(cab, null, out p, out cat);
            t.Check(p <= Money.FromSilver(30), "price clamped at the top: " + p.Silver);
            HSettings.Set(ArcadeSettings.BasePrice, 0); ArcadeScan.Clear();
            t.Check(!ArcadePricing.TryPrice(cab, null, out p, out cat) || p.Micro == 0 || p >= Money.FromSilver(2), "a class priced 0 is free (or clamps up to 2)");
            HSettings.Set(ArcadeSettings.BasePrice, old);
            cab.Destroy();

            // a foreign tub in a spa: paid by default only while "Foreign tubs count in a Spa" is on (the spa bills it), never at the arcade formula with it off
            var spaType = DefDatabase<VenueTypeDef>.GetNamedSilentFail("HH_Venue_Spa");
            if (spaType == null) t.Note("HH_Venue_Spa missing: foreign tub check skipped");
            else
            {
                var sInner = CityTestKit.FindArea(map, 9, 7, 3);
                CityTestKit.BuildRoom(map, sInner);
                var tub = CityTestKit.Spawn(map, "HH_ArcadeCabinet", new IntVec3(sInner.minX + 2, 0, sInner.maxZ), Rot4.South);   // stands in for a foreign tub
                CityTestKit.Power(tub);
                CityTestKit.Sign(map, new IntVec3(sInner.minX, 0, sInner.minZ), spaType);
                map.regionAndRoomUpdater.RebuildAllRegionsAndRooms(); Venues.MarkDirty(map); CityScan.MarkDirty(map); ArcadeScan.Clear();
                var sv = Venues.At(tub.Position, map);
                t.Check(sv != null && Hearth.Wellness.WellnessBilling.IsSpaVenueType(sv.Type), "the test tub stands in a spa venue");
                var pi = ArcadeRules.Info(tub.def); var oldClass = pi.Class; pi.Class = PlayClass.Tub;
                bool oldForeign = PaidState.ForeignTubsOn;
                try
                {
                    HSettings.Set(ArcadeSettings.ForeignTubs, 0f);
                    t.Check(!PaidState.Default(tub, sv) && !PaidState.Effective(tub, sv), "foreign tubs off: a tub in a spa is not paid by default (no arcade formula)");
                    HSettings.Set(ArcadeSettings.ForeignTubs, 1f);
                    t.Check(PaidState.Default(tub, sv) && PaidState.Effective(tub, sv), "foreign tubs on: a tub in a spa is paid by default (the spa bills it)");
                    t.Check(PaidRooms.For(sv, tub)?.Id == "spa", "and the spa's paid room handles it");
                    HSettings.Set(ArcadeSettings.ForeignTubs, 0f);
                    t.Check(PaidRooms.For(sv, tub)?.Id != "spa", "with the setting off the spa's paid room does not apply");
                }
                finally { pi.Class = oldClass; HSettings.Set(ArcadeSettings.ForeignTubs, oldForeign ? 1f : 0f); }
            }
            yield return 1;
        }
    }

    /// <summary>The arcade end to end: venue, activity, one charge after 180 ticks, broke guests, colonists, the paid switch.</summary>
    public sealed class CityArcadeSuite : HearthTestSuite
    {
        public override string Name => "city.arcade";
        public override ModuleId Module => ModuleId.CityLife;
        public override int MaxTicks => 12000;

        public override IEnumerable<int> Run(TestContext t) => GuestTestKit.WithoutGuestBrain(Body(t));

        IEnumerable<int> Body(TestContext t)
        {
            var map = t.Map;
            CityTestKit.ResearchOff();
            HSettings.Set(ArcadeSettings.MinMachines, 2);
            var inner = CityTestKit.FindArea(map, 9, 7, 2);
            CityTestKit.BuildRoom(map, inner);
            var c1 = CityTestKit.Spawn(map, "HH_ArcadeCabinet", new IntVec3(inner.minX + 1, 0, inner.maxZ), Rot4.South);
            var c2 = CityTestKit.Spawn(map, "HH_ArcadeCabinet", new IntVec3(inner.minX + 3, 0, inner.maxZ), Rot4.South);
            var pin = CityTestKit.Spawn(map, "HH_PinballTable", new IntVec3(inner.minX + 5, 0, inner.maxZ - 1), Rot4.South);
            foreach (var m in new[] { c1, c2, pin }) CityTestKit.Power(m);
            var sign = CityTestKit.Sign(map, new IntVec3(inner.minX, 0, inner.minZ), ArcadeDefs.VenueArcade);
            map.regionAndRoomUpdater.RebuildAllRegionsAndRooms(); Venues.MarkDirty(map); CityScan.MarkDirty(map); ArcadeScan.Clear();
            foreach (var m in new[] { c1, c2, pin }) CityTestKit.Power(m);

            var spots = ArcadeScan.Spots(map);
            t.Check(spots.Count == 1 && spots[0].Machines.Count == 3, "the arcade is found with 3 machines: " + spots.Count + "/" + (spots.FirstOrDefault()?.Machines.Count ?? 0));
            var venue = Venues.At(c1.Position, map);
            t.Check(venue != null && venue.Type == ArcadeDefs.VenueArcade, "machines stand inside an arcade venue");
            t.Check(PaidState.Default(c1, venue) && PaidState.Effective(c1, venue), "paid for guests is on by default inside an arcade");
            t.Check(!PaidState.Default(c1, null), "and off outside any venue");
            PaidState.SetOverride(c1, false); t.Check(!PaidState.Effective(c1, venue), "owner override: off");
            PaidState.ClearOverride(c1); t.Check(PaidState.Effective(c1, venue), "override cleared: default again");

            ArcadePricing.TryPrice(c1, venue, out var price, out _);
            t.Check(price.Micro > 0, "machine price: " + price.Silver.ToString("0.0"));
            ArcadePricing.TryPrice(pin, venue, out var pinPrice, out _);
            t.Check(pinPrice.Micro > 0, "pinball price: " + pinPrice.Silver.ToString("0.0"));

            var guests = CityTestKit.Visitors(map, 2, inner.CenterCell + new IntVec3(0, 0, -2));
            t.Check(guests.Count >= 1, "visitors available: " + guests.Count);
            if (guests.Count == 0) yield break;
            var g = guests[0]; var info = GuestApi.Info(g); var act = new ArcadeActivity();
            CityTestKit.TimetableAnything(g);
            if (g.needs?.joy != null) g.needs.joy.CurLevel = 0.2f;
            float d = act.Desire(g, info);
            t.Check(d > 0.05f, "the guest wants the arcade: " + d.ToString("0.00"));
            if (d <= 0.05f)
            {
                var sp = ArcadeScan.Spots(map).FirstOrDefault();
                t.Note($"diag: open {(sp != null && ArcadeScan.IsOpen(sp))} ready {(sp != null && ArcadeScan.Ready(sp))} level1 {CityAccess.Level1} joy {g.needs?.joy?.CurLevel:0.00} budget {GuestApi.Budget(g).Silver} cooldown {CityGameComponent.Instance?.OnCooldown(g, "arcade", 100000)}");
                if (sp != null) foreach (var m in sp.Machines) t.Note($"diag: {m.def.defName} usable {ArcadeScan.Usable(m, null)}/{ArcadeScan.Usable(m, g)} power {m.TryGetComp<CompPowerTrader>()?.PowerOn} price {(ArcadePricing.TryPrice(m, sp.Venue, out var pp, out _) ? pp.Silver.ToString("0.0") : "none")}");
                t.Note($"diag: buy {CityPricing.BuyChance(g, info, Money.FromSilver(5), ArcadePricing.Reference, "arcade", 1.0):0.00} guest at {g.Position} sign {sp?.Venue.Sign.Position}");
            }

            // a guest without silver does not go and does not take the job
            var budget = info.Budget; info.Budget = Money.Zero;
            t.Check(act.Desire(g, info) == 0f, "no desire for a guest who cannot pay");
            info.Budget = budget;

            // one charge per play, after at least 180 ticks of play
            var spent0 = info.Spent; int charges0 = ArcadePay.Charges;
            var job = act.TryGiveJob(g, info);
            t.Check(job != null && job.def.defName == "HH_ArcadePlay", "activity gives a play job" + (job == null ? "" : " on " + ArcadeRules.TargetBuilding(job)?.def.defName));
            if (job == null)
            {
                var m0 = ArcadeScan.UsableMachines(ArcadeScan.Spots(map)[0], g).FirstOrDefault();
                var gv = ArcadeRules.Info(m0.def)?.Giver;
                ArcadeFilter.Room = null;
                var raw = gv?.Worker.TryGiveJob(g);
                t.Note($"diag: giver {gv?.defName} class {gv?.giverClass?.Name} unfiltered job {raw?.def.defName} target {raw?.targetA} room same {(raw != null && ArcadeRules.TargetBuilding(raw)?.GetRoom() == venue.Room)} venueRoom {venue.Room?.ID} machineRoom {m0.GetRoom()?.ID} reserve {g.CanReserve(m0, 1)} reach {g.CanReach(m0, PathEndMode.OnCell, Danger.None)} forb {m0.IsForbidden(g)} soc {m0.IsSociallyProper(g)} pol {m0.IsPoliticallyProper(g)} fog {m0.Fogged()} power {m0.TryGetComp<CompPowerTrader>()?.PowerOn} closest {GenClosest.ClosestThing_Global_Reachable(g.Position, map, ArcadeScan.Spots(map)[0].Machines, PathEndMode.OnCell, TraverseParms.For(g), 9999f, null)} chk {gv?.Worker.CanBeGivenTo(g)} cap {gv?.Worker.MissingRequiredCapacity(g)} stand {JoyGiver_HHArcade.StandCell(m0, g)}");
                yield break;
            }
            var target = ArcadeRules.TargetBuilding(job);
            ArcadePricing.TryPrice(target, venue, out var due, out _);
            g.jobs.StartJob(job, JobCondition.InterruptForced);
            yield return 5;
            t.Check(g.CurJob?.def.defName == "HH_ArcadePlay" || info.Spent > spent0, "the guest is on the machine");
            t.Check(info.Spent == spent0 && ArcadePay.Charges == charges0, "nothing charged in the first ticks (not on tick 0)");
            for (int i = 0; i < 60 && ArcadePay.Charges == charges0; i++) yield return 20;   // the walk to the machine takes as long as it takes
            t.Check(ArcadePay.Charges == charges0 + 1, "charged once after the engagement time: " + (ArcadePay.Charges - charges0));
            t.Check(info.Spent - spent0 == due, $"charged the machine's price: {(info.Spent - spent0).Silver:0.0} of {due.Silver:0.0}");
            // save and load: the in-memory latch is wiped (what OnGameLoaded does), the paid job is remembered in the saved component
            int paidId = g.CurJob?.loadID ?? job.loadID;
            t.Check(CityGameComponent.Instance != null && CityGameComponent.Instance.IsJobPaid(paidId), "the paid job is remembered in the saved state");
            var spentBeforeLoad = info.Spent;
            ArcadePay.Reset();
            bool stillPlaying = g.CurJob?.loadID == paidId;
            yield return 300;
            t.Check(!stillPlaying || (ArcadePay.Charges == 0 && info.Spent == spentBeforeLoad), "after a load the same job is not charged a second time: " + ArcadePay.Charges + " charges, spent " + (info.Spent - spentBeforeLoad).Silver);
            if (!stillPlaying) t.Note("the play job had already ended before the simulated load: second-charge check not exercised");
            t.Check(ArcadePay.Charges <= 1 || g.CurJob?.def.defName != "HH_ArcadePlay", "no second charge for the same play");
            if (g.CurJob != null) g.jobs.EndCurrentJob(JobCondition.InterruptForced);

            // a guest who cannot pay mid-way is sent off and unhappy
            var g2 = guests.Count > 1 ? guests[1] : null;
            if (g2 != null)
            {
                var info2 = GuestApi.Info(g2); CityTestKit.TimetableAnything(g2);
                info2.Budget = Money.FromSilver(0.5); float sat0 = info2.Satisfaction; int ref0 = ArcadePay.Refusals;
                var j2 = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("HH_ArcadePlay"), c2, JoyGiver_HHArcade.StandCell(c2, g2));
                g2.jobs.StartJob(j2, JobCondition.InterruptForced);
                for (int i = 0; i < 60 && ArcadePay.Refusals == ref0; i++) yield return 20;
                yield return 5;
                t.Check(ArcadePay.Refusals == ref0 + 1, "a guest who cannot pay is refused after the engagement time");
                t.Check(info2.Satisfaction < sat0, "and leaves a little unhappier");
                t.Check(g2.CurJob?.def.defName != "HH_ArcadePlay", "the play ends");
            }

            // "Unpaid guests keep off paid machines" off: the broke guest plays for free, no malus, no end of the play
            if (g2 != null)
            {
                var info3 = GuestApi.Info(g2);
                HSettings.Set(ArcadeSettings.OnlyPaid, 0f);
                info3.Budget = Money.FromSilver(0.5); float sat1 = info3.Satisfaction; int ref1 = ArcadePay.Refusals, free1 = ArcadePay.FreeUses, ch1 = ArcadePay.Charges;
                map.reservationManager.ReleaseAllForTarget(c2);
                var j3 = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("HH_ArcadePlay"), c2, JoyGiver_HHArcade.StandCell(c2, g2));
                g2.jobs.StartJob(j3, JobCondition.InterruptForced);
                for (int i = 0; i < 60 && ArcadePay.FreeUses == free1; i++) yield return 20;
                yield return 5;
                t.Check(ArcadePay.FreeUses == free1 + 1, "OnlyPaid off: the broke guest's play is recorded as a free use: " + (ArcadePay.FreeUses - free1));
                t.Check(ArcadePay.Refusals == ref1 && ArcadePay.Charges == ch1, "no refusal and no charge");
                t.Check(info3.Satisfaction >= sat1 - 0.0001f, $"no malus: {sat1:0.000} to {info3.Satisfaction:0.000}");
                t.Check(g2.CurJob == j3, "the play goes on");
                if (g2.CurJob != null) g2.jobs.EndCurrentJob(JobCondition.InterruptForced);
                HSettings.Set(ArcadeSettings.OnlyPaid, 1f);

                // JobFor leads to the machine that was priced, even when another one is closer
                var near = CellFinder.RandomClosewalkCellNear(pin.Position, map, 3);
                g2.DeSpawn(); GenSpawn.Spawn(g2, near, map);
                foreach (var m in new[] { c1, c2, pin }) map.reservationManager.ReleaseAllForTarget(m);
                info3.Budget = Money.FromSilver(100);
                var j7 = ArcadeActivity.JobFor(g2, c1, venue);
                t.Check(j7 != null && ArcadeRules.TargetBuilding(j7) == c1, "JobFor targets the machine that was asked for (not the closest one): " + (j7 == null ? "no job" : ArcadeRules.TargetBuilding(j7)?.def.defName + " at " + ArcadeRules.TargetBuilding(j7)?.Position + " vs " + c1.Position));
                var pw = c1.TryGetComp<CompPowerTrader>(); bool wasOn = pw != null && pw.PowerOn;
                if (pw != null) pw.PowerOn = false;
                var j8 = ArcadeActivity.JobFor(g2, c1, venue);
                if (pw != null) pw.PowerOn = wasOn;
                t.Check(j8 == null, "a machine that cannot be played gives no job (another machine is not slipped in)");
                t.Check(ArcadeFilter.Machine == null && ArcadeFilter.Room == null, "the filter is cleared afterwards");
            }

            // colonists never pay; they get the arcade thought
            var col = CityTestKit.FreeColonist(map);
            if (col != null)
            {
                col.DeSpawn(); GenSpawn.Spawn(col, inner.CenterCell + new IntVec3(0, 0, -1), map);
                CityTestKit.TimetableAnything(col);
                if (col.needs?.joy != null) col.needs.joy.CurLevel = 0.05f;
                map.reservationManager.ReleaseAllForTarget(pin);
                var jc = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("HH_ArcadePlay"), pin, JoyGiver_HHArcade.StandCell(pin, col));
                col.jobs.StartJob(jc, JobCondition.InterruptForced);
                for (int i = 0; i < 60 && !(col.needs?.mood?.thoughts?.memories?.Memories?.Any(m => m.def == ArcadeDefs.EnjoyedArcade) ?? false); i++) yield return 20;
                var mem = col.needs?.mood?.thoughts?.memories?.Memories?.Any(m => m.def == ArcadeDefs.EnjoyedArcade) ?? false;
                t.Check(mem, "a colonist who played in the arcade has the thought");
                if (col.CurJob?.def.defName == "HH_ArcadePlay") col.jobs.EndCurrentJob(JobCondition.InterruptForced);
            }
            t.Check(Guard.Paused.Count() == 0, "no module paused");
        }
    }

    /// <summary>Final review (crosscut-2): the "Paid for guests" switch shows only where it matters (N08).</summary>
    public sealed class CityPaidGizmoSuite : HearthTestSuite
    {
        public override string Name => "city.arcade.gizmo";
        public override ModuleId Module => ModuleId.CityLife;
        public override int MaxTicks => 600;

        public override IEnumerable<int> Run(TestContext t)
        {
            var map = t.Map;
            var probe = Hearth.Shell.HearthUI.GuestBedProbe;
            Thing table = null, sign = null;
            try
            {
                var inner = CityTestKit.FindArea(map, 9, 7, 2);
                CityTestKit.BuildRoom(map, inner);   // a venue needs an indoor room around its sign (BuildRoom clears the area, so it comes first)
                table = CityTestKit.Spawn(map, "BilliardsTable", inner.CenterCell, Rot4.North);
                if (table == null) { t.Note("no billiards table def"); yield break; }
                Hearth.Shell.HearthUI.GuestBedProbe = null;
                PaidGizmo.ForgetHosting();
                if (Venues.All(map).Count > 0 || (Hearth.Shell.HearthUI.GuestsViaInn && GuestApi.GuestsOn(map).Any())) { t.Note("the test map already hosts something; the 'nothing hosted' case is skipped"); }
                else
                {
                    t.Check(PaidGizmo.Applies(table) && !PaidGizmo.Relevant(table), "no venue, no guest bed, no guests: a pool table gets no paid-for-guests switch");
                    PaidState.SetOverride(table, true);
                    t.Check(PaidGizmo.Relevant(table), "an owner override keeps the switch (it must stay reachable)");
                    PaidState.ClearOverride(table);
                    t.Check(!PaidGizmo.Relevant(table), "override cleared: hidden again");
                    Hearth.Shell.HearthUI.GuestBedProbe = m => true; PaidGizmo.ForgetHosting();
                    t.Check(PaidGizmo.Relevant(table), "a colony with a guest bed: the switch shows");
                    Hearth.Shell.HearthUI.GuestBedProbe = null; PaidGizmo.ForgetHosting();
                    sign = CityTestKit.Sign(map, new IntVec3(inner.minX, 0, inner.minZ), ArcadeDefs.VenueArcade);
                    map.regionAndRoomUpdater.RebuildAllRegionsAndRooms(); Venues.MarkDirty(map); PaidGizmo.ForgetHosting();
                    t.Check(PaidGizmo.Relevant(table), "a colony with a venue sign: the switch shows");
                }
            }
            finally
            {
                Hearth.Shell.HearthUI.GuestBedProbe = probe;
                if (sign != null && !sign.Destroyed) sign.Destroy();
                if (table != null && !table.Destroyed) table.Destroy();
                Venues.MarkDirty(map); PaidGizmo.ForgetHosting();
            }
            yield return 1;
        }
    }
}
#endif
