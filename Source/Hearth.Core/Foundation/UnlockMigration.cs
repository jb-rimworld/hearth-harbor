// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Text;
using RimWorld;
using Verse;

namespace Hearth
{
    /// <summary>
    /// 1.4.0 migration of the unlock mode (PLAN §1.2, §6.1, §6.2):
    /// <list type="bullet">
    /// <item>The four older research switches (<c>core.noResearchGating</c>, <c>bank.researchMode</c>, <c>city.researchMode</c>,
    /// <c>insurance.requireResearch</c>) are no longer settings. Their stored values stay in the store (readable); a save that had one of them
    /// "off" keeps what it meant: the projects of that module are finished once (1.3.1 had already finished them), and the shared
    /// <c>core.noResearchGating</c> becomes <c>core.researchMode = Tech level</c> unless the save chose a mode itself.</item>
    /// <item>A pre-1.4 save (profile version 1) keeps a stored mode and pace exactly; unset ones take the new defaults (Guests, Relaxed).
    /// The ledger is seeded so nothing is locked again (finished research, standing buildings, guests already served), and ONE letter says
    /// what changed and where to switch back.</item>
    /// <item>A save without a seeded ledger for any other reason (the mod added later) is seeded silently.</item>
    /// </list>
    /// </summary>
    public static class UnlockMigration
    {
        public const string LegacyNoGating = "core.noResearchGating", LegacyBank = "bank.researchMode", LegacyCity = "city.researchMode", LegacyInsurance = "insurance.requireResearch";

        static readonly string[] BankProjects = { "SL_Banking", "SL_Branches", "SL_Credit" };
        static readonly string[] CityProjects = { "HH_CityLife_1", "HH_CityLife_2" };
        static readonly string[] InsuranceProjects = { "SL_Insurance", "SL_Actuarial" };

        /// <summary>What the last migration did (tests, log).</summary>
        public static string LastReport;
        /// <summary>The last migration letter (title + text), for tests.</summary>
        public static string LastLetterTitle, LastLetterText;
        static bool hooked;

        public static void Init()
        {
            if (hooked) return;
            hooked = true;
            HearthGame.ProfileUpgraded += from => Guard.Run(ModuleId.Core, "UnlockMigration.Upgrade", () => Upgrade(from, letter: true));
            Guard.Run(ModuleId.Core, "UnlockMigration.Template", () => ConsolidateMode(HearthMod.Template.Store, removeLegacy: true));
        }

        /// <summary>The shared old switch "No research gating" on and no mode chosen: the mode becomes Tech level. Returns true when it wrote.</summary>
        public static bool ConsolidateMode(HearthSettingsStore st, bool removeLegacy = false)
        {
            if (st == null) return false;
            bool legacyOn = st.TryGet(LegacyNoGating, out float v) && v >= 0.5f;
            if (st.Has(CoreSettings.ResearchModeKey) || !legacyOn)
            {
                // template: the old key must not outlive its consolidation, or resetting the mode would be undone on the next launch
                if (removeLegacy && st.Has(LegacyNoGating)) st.Remove(LegacyNoGating);
                return false;
            }
            st.Set(CoreSettings.ResearchModeKey, (float)CoreResearchMode.Off);
            if (removeLegacy) st.Remove(LegacyNoGating);
            HLog.Info("Core", "Old switch 'No research gating' found: unlock mode set to Tech level");
            return true;
        }

        /// <summary>Old per-module "research off" switches stored in this save: finishes the projects they opened (no-op when already finished).</summary>
        public static int FinishLegacyOff(HearthSettingsStore st)
        {
            if (st == null || Find.ResearchManager == null) return 0;
            int n = 0;
            if (st.TryGet(LegacyBank, out float b) && Math.Round(b) == 1) n += Finish(BankProjects);
            if (st.TryGet(LegacyCity, out float c) && Math.Round(c) == 1) n += Finish(CityProjects);
            if (st.TryGet(LegacyInsurance, out float i) && i < 0.5f) n += Finish(InsuranceProjects);
            if (st.TryGet(LegacyNoGating, out float g) && g >= 0.5f)
                foreach (var p in DefDatabase<ResearchProjectDef>.AllDefsListForReading) if (ResearchGate.IsOurs(p)) n += Finish(p);
            if (n > 0) HLog.Info("Core", "Old research-off switches: " + n + " project(s) finished, as 1.3 did");
            return n;
        }

        static int Finish(string[] names)
        {
            int n = 0;
            foreach (var name in names) n += Finish(DefDatabase<ResearchProjectDef>.GetNamedSilentFail(name));
            return n;
        }
        static int Finish(ResearchProjectDef p)
        {
            if (p == null || p.IsFinished) return 0;
            try { Find.ResearchManager.FinishProject(p, doCompletionDialog: false, researcher: null, doCompletionLetter: false); return 1; }
            catch (Exception e) { HLog.Warn("Core", "Migration: could not finish " + p.defName + ": " + e.Message); return 0; }
        }

        /// <summary>
        /// Seeds the ledger of a save that has none yet: module seeders (guests served, bank turnover), steps whose projects are finished or
        /// whose buildings stand, then a silent evaluation (no letters for what the colony already reached). Returns the steps earned.
        /// </summary>
        public static List<string> EnsureSeeded()
        {
            var got = new List<string>();
            var l = UnlockLedger.Current;
            if (l == null || l.Seeded) return got;
            l.Seeded = true;
            var before = new HashSet<string>(UnlockLedger.Earned);
            UnlockLadder.Seed();
            UnlockLadder.Evaluate(silent: true);
            // every step earned while seeding (finished research, standing buildings, module seeders such as a loan or a policy, counters)
            foreach (var s in UnlockLadder.Steps) if (s.Earned && !before.Contains(s.Id)) got.Add(s.Id);
            // every step earned while seeding counts as announced (the colony already had it)
            foreach (var id in UnlockLedger.Earned) UnlockLedger.MarkAnnounced(id);
            HLog.Info("Core", "Unlock ledger seeded: " + got.Count + " step(s) earned (" + string.Join(", ", got) + ")");
            return got;
        }

        /// <summary>The 1.4.0 upgrade of a pre-1.4 save (raised once by <see cref="HearthGame.ProfileUpgraded"/>).</summary>
        public static void Upgrade(int from, bool letter)
        {
            if (from >= 2) return;
            var profile = HearthProfile.Current; if (profile == null) return;
            var st = profile.Store;
            bool modeStored = st.Has(CoreSettings.ResearchModeKey);
            bool modeFromLegacy = ConsolidateMode(st);
            int finished = FinishLegacyOff(st);
            var paceSetting = HSettings.Find(Pace.Key);
            bool paceStored = paceSetting != null && paceSetting.IsStoredIn(st);
            ColonyTech.MarkDirty();
            var seeded = EnsureSeeded();
            Unlocks.StopHiddenProject();
            LastReport = $"from {from}: mode {(modeStored ? "kept" : modeFromLegacy ? "from old switch" : "default")} = {Unlocks.Mode}, pace {(paceStored ? "kept" : "default")}, {finished} project(s) finished by old switches, {seeded.Count} step(s) seeded";
            HLog.Info("Core", "1.4.0 migration: " + LastReport);
            if (!letter) return;
            BuildLetter(modeStored || modeFromLegacy, paceSetting, paceStored, seeded.Count, out LastLetterTitle, out LastLetterText);
            string title = LastLetterTitle, text = LastLetterText;
            LongEventHandler.ExecuteWhenFinished(() => Guard.Run(ModuleId.Core, "UnlockMigration.Letter", () =>
            {
                Find.LetterStack?.ReceiveLetter(title, text, LetterDefOf.NeutralEvent);
                Unlocks.StopHiddenProject();
            }));
        }

        static void BuildLetter(bool modeKept, HSetting paceSetting, bool paceKept, int seeded, out string title, out string text)
        {
            bool hearth = HearthMod.GuestAssemblyLoaded;
            string name = hearth ? "Hearth & Harbor" : "Silverline";
            title = "HH.Unlock.Migration.Title".TranslateOr("{0} 1.4", name);
            var sb = new StringBuilder();
            sb.AppendLine(hearth
                ? "HH.Unlock.Migration.Intro".TranslateOr("Hearth & Harbor 1.4 brings a new pace for guests and a new way to unlock buildings.")
                : "HH.Unlock.Migration.IntroBank".TranslateOr("Silverline 1.4 brings a new way to unlock the bank."));
            sb.AppendLine();
            string modeName = HSettings.Find(CoreSettings.ResearchModeKey)?.Format((float)Unlocks.Mode) ?? Unlocks.Mode.ToString();
            if (paceSetting != null)
            {
                string paceName = paceSetting.Format(HSettings.Get(paceSetting));
                sb.AppendLine(paceKept
                    ? "HH.Unlock.Migration.PaceKept".TranslateOr("Pace: {0} (your setting, kept).", paceName)
                    : "HH.Unlock.Migration.PaceNew".TranslateOr("Pace: now {0}. Fewer guests arrive at once; Busy is the pace of 1.3.", paceName));
            }
            if (modeKept) sb.AppendLine("HH.Unlock.Migration.ModeKept".TranslateOr("Unlock mode: {0} (your setting, kept).", modeName));
            else if (Unlocks.Mode == CoreResearchMode.Guests && Unlocks.EffectiveMode != CoreResearchMode.Guests)
                sb.AppendLine("HH.Unlock.Migration.ModeGuestsFallback".TranslateOr("Unlock mode: Guests. Right now it works like Tech level because {0}; whatever fits your colony's tech level is open.", Unlocks.FallbackReason() ?? "?"));
            else if (Unlocks.Mode == CoreResearchMode.Guests)
                sb.AppendLine("HH.Unlock.Migration.ModeGuests".TranslateOr("Unlock mode: now Guests. Hosting guests opens buildings step by step, within your colony's tech level; nothing of Hearth & Harbor needs research any more."));
            else
                sb.AppendLine("HH.Unlock.Migration.ModeNew".TranslateOr("Unlock mode: now {0}. Whatever fits your colony's tech level is open; nothing needs research any more.", modeName));
            sb.AppendLine();
            sb.AppendLine("HH.Unlock.Migration.Kept".TranslateOr("Nothing you built or researched was taken away: finished research stays finished, and every step your colony already reached is open ({0}).", seeded));
            sb.Append(hearth
                ? "HH.Unlock.Migration.Where".TranslateOr("Change both in the mod settings (Options, Mod settings, Hearth & Harbor). The Unlocks tab shows what comes next.")
                : "HH.Unlock.Migration.WhereBank".TranslateOr("Change it in the mod settings (Options, Mod settings, Silverline)."));
            text = sb.ToString();
        }
    }
}
