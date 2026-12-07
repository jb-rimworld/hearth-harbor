// SPDX-License-Identifier: MIT
// 1.4.0 wave 1b: shared helpers of the unlock.* suites (Hearth and Silverline). Built only with HH_TESTS.
#if HH_TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Hearth.Testing
{
    /// <summary>Takes everything an unlock suite changes (mode, ledger, research progress, the Guests hooks) and puts it back.</summary>
    public sealed class UnlockTestState
    {
        float mode;
        object ledger;
        Func<bool> avail;
        Func<string> reason;
        Dictionary<ResearchProjectDef, float> progress;
        int letters;

        public static Dictionary<ResearchProjectDef, float> Progress =>
            Traverse.Create(Find.ResearchManager).Field("progress").GetValue<Dictionary<ResearchProjectDef, float>>();

        public static UnlockTestState Begin()
        {
            var s = new UnlockTestState
            {
                mode = HSettings.Get(CoreSettings.ResearchModeKey),
                ledger = UnlockLedger.Snapshot(),
                avail = Unlocks.GuestsAvailable,
                reason = Unlocks.GuestsFallbackReason,
                progress = new Dictionary<ResearchProjectDef, float>(Progress),
                letters = Find.LetterStack?.LettersListForReading.Count ?? 0,
            };
            return s;
        }

        /// <summary>Mode, ledger, research progress (projects finished by the suite are open again) and the Guests hooks as before; letters the suite caused are removed.</summary>
        public void End()
        {
            Unlocks.GuestsAvailable = avail;
            Unlocks.GuestsFallbackReason = reason;
            var p = Progress;
            if (p != null)
            {
                foreach (var k in p.Keys.ToList()) if (!progress.ContainsKey(k)) p.Remove(k);
                foreach (var kv in progress) p[kv.Key] = kv.Value;
            }
            UnlockLedger.Restore(ledger);
            HSettings.Set(CoreSettings.ResearchModeKey, mode);
            ColonyTech.MarkDirty();
            Unlocks.Poll(force: true);
            var ls = Find.LetterStack;
            if (ls != null) foreach (var l in ls.LettersListForReading.Skip(letters).ToList()) ls.RemoveLetter(l);
        }

        /// <summary>Makes a finished project unfinished again (progress removed); restored by <see cref="End"/>.</summary>
        public static void Unfinish(ResearchProjectDef p)
        {
            if (p == null) return;
            Progress?.Remove(p);
            ColonyTech.MarkDirty();
        }

        /// <summary>Sets the mode and polls. By default without the seed a real switch into Guests does (tests start from a ledger of their own and the map may hold leftovers of earlier suites); pass seed: true to test the switch itself.</summary>
        public static void SetMode(CoreResearchMode m, bool seed = false)
        {
            HSettings.Set(CoreSettings.ResearchModeKey, (float)m);
            bool was = Unlocks.SkipSeedOnSwitch;
            Unlocks.SkipSeedOnSwitch = was || !seed;
            try { Unlocks.Poll(); } finally { Unlocks.SkipSeedOnSwitch = was; }
        }

        public static int Letters(Func<Letter, bool> which = null) => Find.LetterStack?.LettersListForReading.Count(l => which == null || which(l)) ?? 0;
        public static List<string> LetterTitles(int skip) => Find.LetterStack?.LettersListForReading.Skip(skip).Select(l => l.Label.ToString()).ToList() ?? new List<string>();

        public static ResearchProjectDef P(string defName) => DefDatabase<ResearchProjectDef>.GetNamedSilentFail(defName);
    }
}
#endif
