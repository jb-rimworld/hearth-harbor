// SPDX-License-Identifier: MIT
using System;
using Verse;

namespace Hearth
{
    /// <summary>
    /// How busy the inn is (1.4.0, PLAN §1.1/§6.1). Relaxed is the default of new games and of old saves that never set it; Busy is the
    /// 1.3.1 overnight pace exactly; Custom keeps every factor at 1 and the new rules off (only the sliders count).
    /// </summary>
    public enum CorePace { Relaxed = 0, Standard = 1, Busy = 2, Custom = 3 }

    /// <summary>
    /// Read-time factors of <c>core.pace</c>. Nothing is ever written into other keys: every consumer multiplies its own value by the
    /// factor it needs. The key is registered by the Inn module (Inn settings page); when it is not registered (standalone Silverline)
    /// every factor is neutral (Busy).
    /// </summary>
    public static class Pace
    {
        public const string Key = "core.pace";
        /// <summary>Custom pace only: the most day visitors present at once (Relaxed 6, Standard 9, Busy 12).</summary>
        public const string DayMaxPresentKey = "inn.dayMaxPresent";

        static HSetting setting, dayMaxSetting;

        /// <summary>The pace of the running game (or of the template with no game). Busy when the key is not registered.</summary>
        public static CorePace Current
        {
            get
            {
                try
                {
                    var s = setting ?? (setting = HSettings.Find(Key));
                    if (s == null) return CorePace.Busy;
                    int v = (int)Math.Round(HSettings.Get(s));
                    return v < 0 || v > 3 ? CorePace.Relaxed : (CorePace)v;
                }
                catch (Exception e) { HLog.Once("pace.read", LogLevel.Warn, "Core", "Could not read the pace: " + e.Message); return CorePace.Busy; }
            }
        }

        /// <summary>The pace stored in a profile (the template or a save), its default when it never set one. Busy when the key is not registered.</summary>
        public static CorePace Of(HearthProfile p)
        {
            var s = setting ?? (setting = HSettings.Find(Key));
            if (s == null || p == null) return Current;
            var v = s.StoredIn(p.Store);
            int i = (int)Math.Round(v ?? s.Default);
            return i < 0 || i > 3 ? CorePace.Relaxed : (CorePace)i;
        }

        // ---- the factor table (PLAN §6.1). Every getter has an overload for a given pace (UI previews, tests). ----

        /// <summary>Factor on the overnight arrival rate (and on planned return visits): 0.35 / 0.6 / 1 / 1.</summary>
        public static float NightRate => NightRateOf(Current);
        public static float NightRateOf(CorePace p) => p == CorePace.Relaxed ? 0.35f : p == CorePace.Standard ? 0.6f : 1f;

        /// <summary>Factor on the day-visitor arrival rate (its own stream): 0.35 / 0.65 / 1 / 1.</summary>
        public static float DayRate => DayRateOf(Current);
        public static float DayRateOf(CorePace p) => p == CorePace.Relaxed ? 0.35f : p == CorePace.Standard ? 0.65f : 1f;

        /// <summary>Factor on the days until the first guest of a colony: ×2 / ×1.5 / ×1 / ×1.</summary>
        public static float FirstGuest => FirstGuestOf(Current);
        public static float FirstGuestOf(CorePace p) => p == CorePace.Relaxed ? 2f : p == CorePace.Standard ? 1.5f : 1f;

        /// <summary>Least time between two planned groups of the same kind on a map, in ticks: 8 h / 4 h / off / off.</summary>
        public static int SpacingTicks => SpacingTicksOf(Current);
        public static int SpacingTicksOf(CorePace p) => p == CorePace.Relaxed ? 8 * 2500 : p == CorePace.Standard ? 4 * 2500 : 0;

        /// <summary>Largest group size by pace (on top of inn.maxGroupSize): 3 / 4 / none / none. 0 = no cap.</summary>
        public static int SizeCap => SizeCapOf(Current);
        public static int SizeCapOf(CorePace p) => p == CorePace.Relaxed ? 3 : p == CorePace.Standard ? 4 : 0;

        /// <summary>Arrival hours are spread over the opening window instead of one fixed point: on / on / off / off.</summary>
        public static bool SpreadArrivals => SpreadArrivalsOf(Current);
        public static bool SpreadArrivalsOf(CorePace p) => p == CorePace.Relaxed || p == CorePace.Standard;

        /// <summary>Factor on the mean days between underworld events (gang, smugglers, hunts): ×2 / ×1.4 / ×1 / ×1.</summary>
        public static float EventDays => EventDaysOf(Current);
        public static float EventDaysOf(CorePace p) => p == CorePace.Relaxed ? 2f : p == CorePace.Standard ? 1.4f : 1f;

        /// <summary>Factor on the days between market days: ×1.5 / ×1.25 / ×1 / ×1.</summary>
        public static float MarketDays => MarketDaysOf(Current);
        public static float MarketDaysOf(CorePace p) => p == CorePace.Relaxed ? 1.5f : p == CorePace.Standard ? 1.25f : 1f;

        /// <summary>Chance that a storyteller offer of a noble stay/billeting goes ahead: 0.5 / 0.75 / 1 / 1 (forced incidents always do).</summary>
        public static float OfferChance => OfferChanceOf(Current);
        public static float OfferChanceOf(CorePace p) => p == CorePace.Relaxed ? 0.5f : p == CorePace.Standard ? 0.75f : 1f;

        /// <summary>Smart letters: departure letters only for the first stays and great/bad outcomes, the arrival letter only for the first group: on / on / off / off.</summary>
        public static bool SmartLetters => SmartLettersOf(Current);
        public static bool SmartLettersOf(CorePace p) => p == CorePace.Relaxed || p == CorePace.Standard;

        /// <summary>The most day visitors present on a map at once: 6 / 9 / 12; Custom reads inn.dayMaxPresent (12 when it is not registered).</summary>
        public static int DayMaxPresent => DayMaxPresentOf(Current);
        public static int DayMaxPresentOf(CorePace p)
        {
            if (p == CorePace.Relaxed) return 6;
            if (p == CorePace.Standard) return 9;
            if (p == CorePace.Busy) return 12;
            try
            {
                var s = dayMaxSetting ?? (dayMaxSetting = HSettings.Find(DayMaxPresentKey));
                return s == null ? 12 : Math.Max(1, (int)Math.Round(HSettings.Get(s)));
            }
            catch { return 12; }
        }

        /// <summary>Registers core.pace (and inn.dayMaxPresent) with the Inn module. Called first in the Inn settings so the row stands at the top of its page.</summary>
        public static void Register()
        {
            setting = HSettings.Enum(ModuleId.Inn, "Pace", Key, CorePace.Relaxed, "Pace",
                "How busy your inn gets. Relaxed: fewer and smaller overnight groups, spaced out, quieter letters, calmer day trade and underworld. " +
                "Standard: in between. Busy: the 1.3.1 overnight pace. Custom: only the sliders below count. " +
                "Visitors and traders sent by the storyteller are not affected.");
            dayMaxSetting = HSettings.Int(ModuleId.Inn, "Pace", DayMaxPresentKey, 12, 1, 30, "Most day visitors at once (Custom pace)",
                "Only with the Custom pace: the most day visitors on a map at the same time. Relaxed uses 6, Standard 9, Busy 12.", nerd: true, hardMin: 1, hardMax: 60);
        }
    }
}
