// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using Hearth.Compat.Hospitality;
using RimWorld;
using Verse;

namespace Hearth.Guests
{
    /// <summary>
    /// The guest side of the Guests unlock mode (1.4.0 PLAN §6.2): the ladder M0–M6 plus the underworld step, the counters (guest points =
    /// settled overnight guests + 0.5 × settled day visitors, colony-wide; renown stars; "a guest bed or venue sign exists"), the counting at
    /// settlement, the fallbacks (Inn module off, Hospitality alongside → Guests works like Tech level) and the seeding of old saves.
    /// </summary>
    public static class InnUnlocks
    {
        public const string M0 = "inn.m0", M1 = "inn.m1", M2 = "inn.m2", M3 = "inn.m3", M4 = "inn.m4", M5 = "inn.m5", M6 = "inn.m6", Underworld = "inn.underworld";
        public const string GuestPoints = "guestPoints", Overnight = "overnightGuests", DayVisitors = "dayVisitors", Stars = "renownStars",
            PeakStars = "peak.renownStars", HostingReady = "hostingReady", Customers = "customers", DayVisitsPrefix = "dayVisits.";

        static bool registered;

        /// <summary>Registers the steps, counters, source and fallbacks. Called once from the Inn module's OnDefsLoaded.</summary>
        public static void Register()
        {
            if (registered) return;
            registered = true;
            Unlocks.GuestsAvailable = Available;
            Unlocks.GuestsFallbackReason = FallbackReason;
            Unlocks.AddSource(new InnSource());
            UnlockLadder.RegisterCounter(GuestPoints, "HH.Unlock.Counter.GuestPoints", "guest points");
            UnlockLadder.RegisterCounter(Stars, "HH.Unlock.Counter.Stars", "★ renown");
            UnlockLadder.RegisterCounter(HostingReady, "HH.Unlock.Counter.HostingReady", "a guest bed or venue sign", flag: true);
            UnlockLadder.RegisterCounter(Overnight, "HH.Unlock.Counter.Overnight", "overnight guests");
            UnlockLadder.RegisterCounter(DayVisitors, "HH.Unlock.Counter.DayVisitors", "day visitors");

            Step(M0, "HH.Unlock.Step.M0", "Welcome", 0, null, null).Way(new UnlockNeed(HostingReady, 1)).AttractionTier = "A";
            var m1 = Step(M1, "HH.Unlock.Step.M1", "First regulars", 10, M0, "HH_Innkeeping", "HH_Attractions_1"); m1.Way(GP(3)); m1.AttractionTier = "B";
            Step(M2, "HH.Unlock.Step.M2", "Word gets around", 20, M1, "HH_Bathhouse", "HH_Casino_Tables").Way(GP(6));
            var m3 = Step(M3, "HH.Unlock.Step.M3", "Local buzz", 30, M2, "HH_Gastronomy", "HH_HotelManagement", "HH_Attractions_2"); m3.Way(GP(10)); m3.AttractionTier = "C";
            var m4 = Step(M4, "HH.Unlock.Step.M4", "Known house", 40, M3, "HH_CityLife_1", "HH_Wellness", "HH_Casino_Slots", "HH_Attractions_3"); m4.Way(GP(15), new UnlockNeed(Stars, 2)); m4.AttractionTier = "D";
            Step(M5, "HH.Unlock.Step.M5", "Destination", 50, M4, "HH_FineDining").Way(GP(22), new UnlockNeed(Stars, 2));
            Step(M6, "HH.Unlock.Step.M6", "Famous", 60, M5, "HH_CityLife_2").Way(GP(30), new UnlockNeed(Stars, 3));
            var uw = Step(Underworld, "HH.Unlock.Step.Underworld", "Shady connections", 45, M1, "HH_TheHunt", "HH_BlackClinic");
            uw.Way(GP(15));
            uw.Gate = () => Hearth.Underworld.Underworld.Visible;
            uw.GateWhy = () => "HH.Unlock.Gate.Underworld".TranslateOr("the underworld is switched off or hidden by the content level");

            UnlockLadder.Seeders.Add(Seed);
            if (!UnlockLadder.Samplers.Contains(SamplePeak)) UnlockLadder.Samplers.Add(SamplePeak);
            HLog.Info("Inn", "Guests unlock mode ready: " + UnlockLadder.Steps.Count + " steps");
        }

        static UnlockNeed GP(float n) => new UnlockNeed(GuestPoints, n);

        static UnlockStep Step(string id, string key, string en, int order, string parent, params string[] opens)
        {
            var s = new UnlockStep { Id = id, LabelKey = key, LabelEn = en, Order = order, Parent = parent, Group = "inn" };
            if (opens != null) foreach (var o in opens) if (o != null) s.Opens.Add(o);
            return UnlockLadder.Register(s);
        }

        // ---- fallbacks ----------------------------------------------------------------------------------------------------------------
        /// <summary>Guests works only with the Inn module on and without Hospitality alongside (its guests are not ours to count).</summary>
        public static bool Available() => ModuleGate.Shown(ModuleId.Inn) && !HospitalityTakeover.Active && !HospitalityFamily.AnyReplacedActive;

        public static string FallbackReason()
        {
            if (!ModuleGate.Shown(ModuleId.Inn)) return "HH.Unlock.Fallback.InnOff".TranslateOr("the Inn module is switched off in this game");
            if (HospitalityTakeover.Active || HospitalityFamily.AnyReplacedActive) return "HH.Unlock.Fallback.Hospitality".TranslateOr("Hospitality runs alongside Hearth & Harbor");
            return null;
        }

        // ---- counting -----------------------------------------------------------------------------------------------------------------
        /// <summary>
        /// Called by <see cref="GuestRegistry"/> when a guest's stay is settled. Counts guests who leave in peace: overnight guests that checked
        /// in, day visitors (and their purpose), card customers. Never those sent away, hostile, arrested, removed or dead.
        /// </summary>
        public static void NoteSettled(GuestRecord r, string reason, bool alive, bool hostile)
        {
            if (r == null || !alive || hostile || r.SentAway || reason == "hostile" || reason == "removal" || reason == "sentAway") return;
            if (r.Pawn != null && (r.Pawn.IsPrisoner || r.Pawn.Faction == Faction.OfPlayer)) return;
            Map map = null;
            if (r.MapId >= 0 && Find.Maps != null) foreach (var m in Find.Maps) if (m.uniqueID == r.MapId) { map = m; break; }
            if (r.Overnight)
            {
                if (!r.CheckedIn) return;
                UnlockLedger.Add(Overnight, 1f, map);
            }
            else if (r.Kind == StayKind.DayVisitor)
            {
                UnlockLedger.Add(DayVisitors, 1f, map);
                if (r.Purpose != null) UnlockLedger.Add(DayVisitsPrefix + r.Purpose.defName, 1f, map);
            }
            else return;
            if (r.PaysDigital) UnlockLedger.Add(Customers, 1f, map);
        }

        /// <summary>Guest points: overnight guests + 0.5 × day visitors (colony-wide, or on one map for the statistics).</summary>
        public static float Points(Map map = null)
        {
            if (map == null) return UnlockLedger.Get(Overnight) + 0.5f * UnlockLedger.Get(DayVisitors);
            return UnlockLedger.GetOnMap(Overnight, map) + 0.5f * UnlockLedger.GetOnMap(DayVisitors, map);
        }

        /// <summary>Records the renown-star peak (called from the ledger's slow tick in every mode).</summary>
        public static void SamplePeak() { StarsPeak(); }

        /// <summary>The highest renown stars this colony reached (falling renown does not take a step back).</summary>
        public static float StarsPeak()
        {
            float now = GuestRegistry.Instance != null ? GuestRegistry.Stars : 0f;
            if (now > 0f) UnlockLedger.SetMax(PeakStars, now);
            return Math.Max(now, UnlockLedger.Get(PeakStars));
        }

        /// <summary>A guest bed or a venue sign exists on any player home map.</summary>
        public static bool Ready()
        {
            if (GuestBeds.TotalCount > 0) return true;
            var maps = Find.Maps; if (maps == null) return false;
            foreach (var m in maps) if (m.IsPlayerHome && Venues.All(m).Count > 0) return true;
            return false;
        }

        sealed class InnSource : IUnlockSource
        {
            public string Id => "inn";
            public float? Count(string counter, Map map)
            {
                switch (counter)
                {
                    case GuestPoints: return Points(map);
                    case Stars: return StarsPeak();
                    case HostingReady: return Ready() ? 1f : 0f;
                    default: return null;
                }
            }
        }

        // ---- seeding old saves ---------------------------------------------------------------------------------------------------------
        /// <summary>
        /// Credits the guests an old save already served (1.4.0 migration): settled records by kind (overnight only when checked in), and the
        /// rest of <see cref="GuestRegistry.GuestsHosted"/> (records are pruned over time) as day visitors, never as overnight guests (PLAN §6.2).
        /// Also the renown peak.
        /// </summary>
        public static void Seed()
        {
            var reg = GuestRegistry.Instance; if (reg == null) return;
            if (UnlockLedger.Has(Overnight) || UnlockLedger.Has(DayVisitors)) return;   // counted already (seeded or played with 1.4)
            int night = 0, day = 0, known = 0;
            foreach (var r in reg.Records)
            {
                if (r == null) continue;
                known++;
                if (!r.Settled || r.SentAway) continue;
                if (r.Overnight && r.CheckedIn) night++;
                else if (r.Kind == StayKind.DayVisitor) day++;
            }
            int rest = Math.Max(0, reg.GuestsHosted - known);
            if (night > 0) UnlockLedger.Add(Overnight, night);
            if (day + rest > 0) UnlockLedger.Add(DayVisitors, day + rest);
            StarsPeak();
            HLog.Info("Inn", $"Unlock ledger seeded from the guest register: {night} overnight, {day} day visitors, {rest} earlier guests counted as day visitors");
        }
    }
}
