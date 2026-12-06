// SPDX-License-Identifier: MIT
// 1.4.0 wave 1a: expectations of core.pace, the unlock contract and the new contracts (PLAN §6.1-§6.4). Built only with HH_TESTS.
#if HH_TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Shell;
using Hearth.Testing;
using RimWorld;
using Verse;

namespace Hearth.Guests
{
    public sealed class PaceSuite : HearthTestSuite
    {
        public override string Name => "core.pace";
        public override ModuleId Module => ModuleId.Inn;

        static bool Near(float a, float b, float eps = 0.0005f) => Math.Abs(a - b) < eps;

        public override IEnumerable<int> Run(TestContext t)
        {
            var s = HSettings.Find(Pace.Key);
            t.Check(s != null && HSettings.Find(Pace.DayMaxPresentKey) != null, "core.pace and inn.dayMaxPresent are registered");
            if (s == null) yield break;
            t.Check(Near(s.Default, (float)CorePace.Relaxed), "default pace of new games is Relaxed");
            t.Check(Pace.Of(new HearthProfile()) == CorePace.Relaxed, "a profile that never set the pace (old save) reads Relaxed");
            var prof = HearthProfile.Current;
            float? oldPace = prof?.Store != null && prof.Store.Has(Pace.Key) ? HSettings.Get(s) : (float?)null;
            float oldDayMax = HSettings.Get(Pace.DayMaxPresentKey);

            // ---- factor table (PLAN §6.1) ----
            var P = new[] { CorePace.Relaxed, CorePace.Standard, CorePace.Busy, CorePace.Custom };
            float[] night = { 0.35f, 0.6f, 1f, 1f }, day = { 0.35f, 0.65f, 1f, 1f }, first = { 2f, 1.5f, 1f, 1f };
            float[] events = { 2f, 1.4f, 1f, 1f }, market = { 1.5f, 1.25f, 1f, 1f }, offer = { 0.5f, 0.75f, 1f, 1f };
            int[] spacing = { 20000, 10000, 0, 0 }, cap = { 3, 4, 0, 0 };
            bool[] spread = { true, true, false, false }, smart = { true, true, false, false };
            bool table = true;
            for (int i = 0; i < 4; i++)
            {
                var p = P[i];
                table &= Near(Pace.NightRateOf(p), night[i]) && Near(Pace.DayRateOf(p), day[i]) && Near(Pace.FirstGuestOf(p), first[i])
                    && Near(Pace.EventDaysOf(p), events[i]) && Near(Pace.MarketDaysOf(p), market[i]) && Near(Pace.OfferChanceOf(p), offer[i])
                    && Pace.SpacingTicksOf(p) == spacing[i] && Pace.SizeCapOf(p) == cap[i] && Pace.SpreadArrivalsOf(p) == spread[i] && Pace.SmartLettersOf(p) == smart[i];
            }
            t.Check(table, "factor table Relaxed/Standard/Busy/Custom as in PLAN §6.1");
            t.Check(Pace.DayMaxPresentOf(CorePace.Relaxed) == 6 && Pace.DayMaxPresentOf(CorePace.Standard) == 9 && Pace.DayMaxPresentOf(CorePace.Busy) == 12, "dayMaxPresent 6 / 9 / 12");
            HSettings.Set(Pace.DayMaxPresentKey, 4f);
            t.Check(Pace.DayMaxPresentOf(CorePace.Custom) == 4, "Custom reads inn.dayMaxPresent");
            HSettings.Set(Pace.DayMaxPresentKey, oldDayMax);

            // ---- current pace follows the setting ----
            HSettings.Set(s, (float)CorePace.Standard);
            t.Check(Pace.Current == CorePace.Standard && Near(Pace.NightRate, 0.6f) && Pace.SizeCap == 4, "Pace.Current reads the running game");

            // ---- presets (first-start card) ----
            var tp = new HearthProfile();
            Dialog_FirstStartCard.SetPresetPace(tp, HostingPreset.Tycoon);
            t.Check(Pace.Of(tp) == CorePace.Busy, "preset Tycoon → Busy");
            Dialog_FirstStartCard.SetPresetPace(tp, HostingPreset.Nerd);
            t.Check(Pace.Of(tp) == CorePace.Custom, "preset Nerd → Custom");
            Dialog_FirstStartCard.SetPresetPace(tp, HostingPreset.CozyInn);
            t.Check(Pace.Of(tp) == CorePace.Relaxed && !tp.Store.Has(Pace.Key), "preset Cozy inn → Relaxed (override removed)");
            t.Check(!Dialog_FirstStartCard.PacePreview(CorePace.Relaxed).NullOrEmpty(), "pace preview line");

            // ---- the scheduler's two streams scale by the pace ----
            var sch = t.Map?.GetComponent<MapComponent_HH_GuestScheduler>();
            t.Check(sch != null, "scheduler on the map");
            InnUxKit.Pair site = null;
            float? reqOld = null;
            if (sch != null)
            {
                try
                {
                    site = InnUxKit.Build(t.Map, ThingDefOf.Bed, 2, desk: true);
                    foreach (var b in site.Beds) GuestBeds.Comp(b)?.SetGuestBed(true, byPlayer: false);
                    // 1.4.0 daytour: a bare sign without its setup does not draw day tourists, so the test sign is let through
                    var reqS = HSettings.Find(Hearth.ShopsFood.VenueSetup.RequireKey); if (reqS != null) { reqOld = HSettings.Get(reqS); HSettings.Set(reqS, 0f); }
                    InnUxKit.PlaceSign(t.Map, new IntVec3(site.B.maxX, 0, site.B.maxZ), "HH_Venue_Tavern", "Pace Tavern");
                }
                catch (Exception e) { t.Note("no test site: " + e.Message); }
            }
            yield return 5;
            DayModel.Invalidate(t.Map);
            if (sch != null)
            {
                t.Note("venues on the map: " + Venues.All(t.Map).Count + ", ready: " + Venues.All(t.Map).Count(v => Hearth.ShopsFood.VenueSetup.IsReady(v)) + ", day flow " + DayModel.Flow(t.Map).ToString("0.00"));
                HSettings.Set(s, (float)CorePace.Busy);
                float nB = sch.NightRatePerDay(), dB = sch.DayRatePerDay();
                t.Check(Near(sch.RatePerDay(true, true), nB + dB, 0.001f), "RatePerDay = night stream + day stream");
                HSettings.Set(s, (float)CorePace.Relaxed);
                float nR = sch.NightRatePerDay(), dR = sch.DayRatePerDay();
                if (nB > 0f) t.Check(Near(nR / nB, 0.35f, 0.002f), "night stream ×0.35 on Relaxed (" + nB.ToString("0.###") + " → " + nR.ToString("0.###") + ")");
                else t.Note("no free guest beds: night stream 0 on both paces");
                if (dB > 0f) t.Check(Near(dR / dB, 0.35f, 0.002f), "day stream ×0.35 on Relaxed");
                else t.Note("no day draw on the map: day stream 0 on both paces");
                t.Check(sch.DayVisitorsPresent() >= 0, "DayVisitorsPresent readable");
                HSettings.Set(s, (float)CorePace.Standard);
                if (dB > 0f) t.Check(Near(sch.DayRatePerDay() / dB, 0.65f, 0.002f), "day stream ×0.65 on Standard");
                if (site != null) t.Check(nB > 0f && dB > 0f, "with two guest beds and a tavern both streams run");
            }
            InnUxKit.Teardown(site, t.Map);
            if (reqOld.HasValue) { var reqS2 = HSettings.Find(Hearth.ShopsFood.VenueSetup.RequireKey); if (reqS2 != null) HSettings.Set(reqS2, reqOld.Value); }

            // ---- smart letters ----
            var reg = GuestRegistry.Instance;
            if (reg != null)
            {
                int oldHosted = reg.GroupsHosted;
                HSettings.Set(s, (float)CorePace.Relaxed);
                reg.GroupsHosted = 10;
                t.Check(!DepartureReport.LetterWorthy("fine", null, reg) && DepartureReport.LetterWorthy("great", null, reg) && DepartureReport.LetterWorthy("bad", null, reg),
                    "smart letters: ordinary stays become messages, great/bad keep the letter");
                reg.GroupsHosted = 2;
                t.Check(DepartureReport.LetterWorthy("fine", null, reg), "smart letters: the first three stays keep the letter");
                HSettings.Set(s, (float)CorePace.Busy);
                reg.GroupsHosted = 10;
                t.Check(DepartureReport.LetterWorthy("fine", null, reg), "Busy: every departure keeps the letter");
                reg.GroupsHosted = oldHosted;
            }

            // ---- unlock contract ----
            t.Check(Enum.IsDefined(typeof(CoreResearchMode), 2) && ((CoreResearchMode)2).ToString() == "Guests", "CoreResearchMode.Guests = 2");
            var rm = HSettings.Find("core.researchMode");
            t.Check(rm != null && Near(rm.Default, (float)CoreResearchMode.Guests), "default unlock mode with the guest module: Guests");
            float oldMode = HSettings.Get("core.researchMode");
            var oldAvail = Unlocks.GuestsAvailable;
            HSettings.Set("core.researchMode", 2f);
            Unlocks.GuestsAvailable = null;
            t.Check(Unlocks.Mode == CoreResearchMode.Guests && Unlocks.EffectiveMode == CoreResearchMode.Off, "Guests falls back to tech level while no ledger answers");
            Unlocks.GuestsAvailable = () => true;
            t.Check(Unlocks.EffectiveMode == CoreResearchMode.Guests, "Guests applies when GuestsAvailable says yes");
            Unlocks.GuestsAvailable = oldAvail;
            HSettings.Set("core.researchMode", oldMode);
            t.Check(Unlocks.TryParseMilestone(Unlocks.MilestoneKey("customers", 5), out string ctr, out float need) && ctr == "customers" && Near(need, 5f), "milestone keys round-trip");
            var spacer = DefDatabase<ResearchProjectDef>.AllDefs.FirstOrDefault(p => p.techLevel >= TechLevel.Spacer);
            if (spacer != null) t.Check(ColonyTech.Of(spacer) == TechLevel.Industrial, "a Spacer+ project derives Industrial (" + spacer.defName + ")");
            t.Check(ColonyTech.Level >= TechLevel.Neolithic, "ColonyTech.Level readable (" + ColonyTech.Level + ")");

            // ---- profile version ----
            t.Check(HearthProfile.CurrentVersion == 2 && new HearthProfile().CloneForNewGame().ProfileVersion == 2, "profile version 2 for new games");
            t.Check(prof == null || prof.ProfileVersion == 2, "the running game's profile is upgraded to version 2");

            // ---- contracts ----
            string[] purposes = { "Casino", "Dine", "Shop", "Spa", "Culture", "City", "Outdoors", "Arcade" };
            t.Check(purposes.All(n => DefDatabase<VisitPurposeDef>.GetNamedSilentFail("HH_Purpose_" + n) != null), "all eight VisitPurposeDefs exist");
            var outd = DefDatabase<VisitPurposeDef>.GetNamedSilentFail("HH_Purpose_Outdoors");
            t.Check(outd != null && outd.module == ModuleId.Attractions && !outd.needsVenue, "Outdoors belongs to Attractions and needs no venue");
            var arcade = DefDatabase<VisitPurposeDef>.GetNamedSilentFail("HH_Purpose_Arcade");
            t.Check(arcade != null && arcade.Serves("city.arcade.claw") && !arcade.Serves("city.gallery"), "purpose activity ids match by prefix");
            var tavern = DefDatabase<VenueTypeDef>.GetNamedSilentFail("HH_Venue_Tavern");
            if (tavern != null) t.Check(tavern.purpose?.defName == "HH_Purpose_Dine", "Tavern serves the Dine purpose");
            t.Check(Near((float)PriceSense.Tolerance(3), (float)Hearth.City.CityPricing.Tolerance(3)), "CityPricing delegates to PriceSense");
            t.Check(DayDraws.Find("nope") == null && DayDraws.CapacityOn(null) == 0f, "DayDraws is empty-safe");
            var wall = ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.WoodLog);
            t.Check(!GuestBedPricing.IsBathFixture(wall), "a wall is no bath fixture");

            // restore
            if (oldPace.HasValue) HSettings.Set(s, oldPace.Value); else HSettings.Reset(s);
            yield return 1;
        }
    }
}
#endif
