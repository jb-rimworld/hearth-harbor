// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Hearth
{
    /// <summary>
    /// The colony's tech level (PLAN §1.2): the higher of the player faction's tech level and the highest tech level of any finished
    /// research project that is not ours (HH_/SL_ tabs). A thing's own level comes from its research prerequisites, with Spacer and above
    /// counted as Industrial (no player faction is ever Spacer) - the same rule as JB Framework's KitResearch.DerivedLevel.
    /// Cached; refreshed on game start/load and when any project is finished (own postfix, no module gate).
    /// </summary>
    public static class ColonyTech
    {
        static TechLevel cached = TechLevel.Industrial;
        static object cachedGame;
        static bool dirty = true;

        /// <summary>The colony's tech level (Industrial when no game is running).</summary>
        public static TechLevel Level
        {
            get
            {
                object g = null;
                try { g = Verse.Current.Game; } catch { }
                if (g == null) return TechLevel.Industrial;
                if (dirty || !ReferenceEquals(g, cachedGame)) Refresh();
                return cached;
            }
        }

        /// <summary>Forces the next read to work the level out again.</summary>
        public static void MarkDirty() => dirty = true;

        /// <summary>Works the level out now. Returns true when it changed.</summary>
        public static bool Refresh()
        {
            var before = cached;
            var level = TechLevel.Industrial;
            object g = null;
            try { g = Verse.Current.Game; } catch { }
            if (g != null)
            {
                try
                {
                    level = Faction.OfPlayerSilentFail?.def?.techLevel ?? TechLevel.Industrial;
                    var all = DefDatabase<ResearchProjectDef>.AllDefsListForReading;
                    for (int i = 0; i < all.Count; i++)
                    {
                        var p = all[i];
                        if (p.techLevel > level && !ResearchGate.IsOurs(p) && p.IsFinished) level = p.techLevel;
                    }
                }
                catch (Exception e) { HLog.Once("colonytech.refresh", LogLevel.Warn, "Core", "Could not work out the colony's tech level: " + e.Message); level = TechLevel.Industrial; }
            }
            cachedGame = g; cached = level; dirty = false;
            return before != level;
        }

        /// <summary>A project's own level, Spacer and above counted as Industrial. Undefined for null.</summary>
        public static TechLevel Of(ResearchProjectDef p)
        {
            if (p == null) return TechLevel.Undefined;
            return p.techLevel > TechLevel.Industrial ? TechLevel.Industrial : p.techLevel;
        }

        /// <summary>A buildable's level: the highest level among its research prerequisites (Spacer+ as Industrial). Undefined when it has none.</summary>
        public static TechLevel Of(BuildableDef d)
        {
            var level = TechLevel.Undefined;
            var list = d?.researchPrerequisites;
            if (list == null) return level;
            for (int i = 0; i < list.Count; i++) { var l = Of(list[i]); if (l > level) level = l; }
            return level;
        }

        /// <summary>True when the colony's level reaches <paramref name="need"/> (Undefined always does).</summary>
        public static bool Allows(TechLevel need) => need == TechLevel.Undefined || need <= Level;

        /// <summary>Player text for a level ("Medieval").</summary>
        public static string Label(TechLevel l) => l.ToStringHuman().CapitalizeFirst();
    }

    /// <summary>
    /// An optional rule that answers unlock questions before the built-in answer (1.4 wave 1b: the milestone ladder in Guests mode,
    /// attractions: map fit). Return false to have no opinion. The union rule (finished research always opens) is applied before any rule.
    /// </summary>
    public interface IUnlockRule
    {
        /// <param name="mode">The effective mode (<see cref="Unlocks.EffectiveMode"/>).</param>
        /// <param name="subject">A <see cref="ResearchProjectDef"/>, a <see cref="BuildableDef"/> or a milestone key (string).</param>
        /// <param name="map">The map asked about, or null for "anywhere/colony-wide".</param>
        /// <param name="open">The answer.</param>
        /// <param name="why">Player text when not open (null when open).</param>
        bool TryAnswer(CoreResearchMode mode, object subject, Map map, out bool open, out string why);
    }

    /// <summary>
    /// A source of milestone counters (1.4 wave 1b: the ledger of the Inn, the bank's own customers in Silverline). Keys look like
    /// <c>overnightGuests:5</c>, <c>dayVisitors:3</c>, <c>dayVisits.HH_Purpose_Casino:2</c>, <c>renownStars:2</c>, <c>attractionVisits:10</c>,
    /// <c>customers:5</c> (see <see cref="Unlocks.MilestoneKey"/>). Silverline never references Hearth: each side registers its own source.
    /// </summary>
    public interface IUnlockSource
    {
        string Id { get; }
        /// <summary>The colony-wide value of a counter (the part before the colon), or null when this source does not know it.</summary>
        float? Count(string counter, Map map);
    }

    /// <summary>
    /// The one unlock resolver (PLAN §1.2/§6.2). 1.4.0 wave 1a: the API surface with a simple implementation - Research mode asks the
    /// research projects, Tech level and Guests answer by the colony's tech level (Guests becomes the milestone ladder in wave 1b through an
    /// <see cref="IUnlockRule"/>). Finished research always opens (union rule).
    /// </summary>
    public static class Unlocks
    {
        static readonly List<IUnlockRule> rules = new List<IUnlockRule>();
        static readonly List<IUnlockSource> sources = new List<IUnlockSource>();

        /// <summary>Raised when what is open may have changed: the mode was switched, the colony's tech level went up, a project was finished,
        /// or a rule/source called <see cref="RaiseChanged"/>. Hearth refreshes the architect and its hidden vanilla buildings on it.</summary>
        public static event Action Changed;

        /// <summary>Raised after any research project was finished (own FinishProject postfix, no module gate). Argument: the project.</summary>
        public static event Action<ResearchProjectDef> ProjectFinished;

        /// <summary>Wave 1b: answers whether the Guests mode can work here (Inn module on, Hearth guests loaded, no Hospitality takeover).
        /// Null = Guests behaves like Tech level (the safe fallback; also 1a's behaviour).</summary>
        public static Func<bool> GuestsAvailable;

        /// <summary>Wave 1b: player text why the Guests mode works like Tech level right now ("the Inn module is off"), or null. Set by Hearth.</summary>
        public static Func<string> GuestsFallbackReason;

        /// <summary>Raised on every <see cref="Changed"/>: answers cached against it (the architect postfix) are stale when it moved.</summary>
        public static int Version { get; private set; }

        /// <summary>Why Guests behaves like Tech level here (null when Guests applies or another mode is chosen).</summary>
        public static string FallbackReason()
        {
            if (Mode != CoreResearchMode.Guests || EffectiveMode == CoreResearchMode.Guests) return null;
            string r = null;
            try { r = GuestsFallbackReason?.Invoke(); } catch { r = null; }
            return r ?? "HH.Unlock.Fallback.NoGuests".TranslateOr("the guests of Hearth & Harbor are not installed");
        }

        /// <summary>The colony-wide value of a counter from the first source that knows it (null when none does).</summary>
        public static float? Count(string counter, Map map = null)
        {
            for (int i = 0; i < sources.Count; i++)
            {
                float? have = null;
                try { have = sources[i].Count(counter, map); }
                catch (Exception e) { HLog.Once("unlock.source." + sources[i].Id, LogLevel.Warn, "Core", "Unlock source " + sources[i].Id + " failed: " + e.Message); }
                if (have.HasValue) return have;
            }
            return null;
        }

        /// <summary>1.4.0 wave 1b: in Tech level and Guests mode our unfinished research projects are hidden for real (research tab, current
        /// project, queue mods, research assistants): nothing needs researching there, and researching them would skip the ladder.</summary>
        public static bool HidesProject(ResearchProjectDef p)
        {
            if (p == null || !ResearchGate.IsOurs(p) || p.IsFinished) return false;
            return EffectiveMode != CoreResearchMode.Full;
        }

        public static void AddRule(IUnlockRule r) { if (r != null && !rules.Contains(r)) rules.Add(r); }
        public static void RemoveRule(IUnlockRule r) => rules.Remove(r);
        public static void AddSource(IUnlockSource s) { if (s != null && !sources.Exists(x => x.Id == s.Id)) sources.Add(s); }
        public static IReadOnlyList<IUnlockSource> Sources => sources;

        /// <summary>The stored mode (Full when the setting is not registered).</summary>
        public static CoreResearchMode Mode
        {
            get
            {
                try
                {
                    if (HSettings.Find(CoreSettings.ResearchModeKey) == null) return CoreResearchMode.Full;
                    int v = HSettings.GetInt(CoreSettings.ResearchModeKey);
                    return v == 1 ? CoreResearchMode.Off : v == 2 ? CoreResearchMode.Guests : CoreResearchMode.Full;
                }
                catch { return CoreResearchMode.Full; }
            }
        }

        /// <summary>The mode that is really applied: Guests falls back to Off (tech level) while <see cref="GuestsAvailable"/> says no or is not set.</summary>
        public static CoreResearchMode EffectiveMode
        {
            get
            {
                var m = Mode;
                if (m != CoreResearchMode.Guests) return m;
                bool ok = false;
                try { ok = GuestsAvailable != null && GuestsAvailable(); } catch { ok = false; }
                return ok ? CoreResearchMode.Guests : CoreResearchMode.Off;
            }
        }

        // ---- research projects ----
        /// <summary>True while a caller wants the player text of a closed answer. Rules read it to skip building strings on the IsOpen path.</summary>
        internal static bool WantWhy = true;
        static readonly Dictionary<ResearchProjectDef, (int ver, int mode, int stamp, int tech, bool open)> openCache = new Dictionary<ResearchProjectDef, (int, int, int, int, bool)>();

        /// <summary>
        /// Open or not, without building any text and (for map-free questions) without work on a repeated call: the answer is cached per project
        /// until <see cref="Version"/>, the effective mode, the ledger's earned steps or the colony's tech level move. This sits on the hot
        /// path of the dish recipes' AvailableNow; <see cref="Why(ResearchProjectDef, Map)"/> is for the UI.
        /// </summary>
        public static bool IsOpen(ResearchProjectDef p, Map map = null)
        {
            if (p == null || p.IsFinished) return true;
            var mode = EffectiveMode;
            int stamp = UnlockLedger.Stamp, tech = (int)ColonyTech.Level;
            if (map == null && openCache.TryGetValue(p, out var c) && c.ver == Version && c.mode == (int)mode && c.stamp == stamp && c.tech == tech) return c.open;
            bool old = WantWhy; WantWhy = false;
            bool open;
            try { open = Check(p, map, mode, out _); } finally { WantWhy = old; }
            if (map == null) openCache[p] = (Version, (int)mode, stamp, tech, open);
            return open;
        }

        /// <summary>Null when open, else the player text why not.</summary>
        public static string Why(ResearchProjectDef p, Map map = null)
        {
            if (p == null || p.IsFinished) return null;
            bool old = WantWhy; WantWhy = true;
            try { return Check(p, map, EffectiveMode, out string why) ? null : (why ?? NeedsResearch(p)); }
            finally { WantWhy = old; }
        }

        static bool Check(ResearchProjectDef p, Map map, CoreResearchMode mode, out string why)
        {
            why = null;
            if (Ask(mode, p, map, out bool open, out string rw))
            {
                if (open) return true;
                why = WantWhy ? (rw ?? NeedsResearch(p)) : null;
                return false;
            }
            if (mode == CoreResearchMode.Full) { why = WantWhy ? NeedsResearch(p) : null; return false; }
            var need = ColonyTech.Of(p);
            if (ColonyTech.Allows(need)) return true;
            why = WantWhy ? NeedsTech(need) : null;
            return false;
        }

        // ---- buildings, floors ----
        public static bool IsOpen(BuildableDef d, Map map = null) => Why(d, map) == null;

        public static string Why(BuildableDef d, Map map = null)
        {
            if (d == null) return null;
            var pre = d.researchPrerequisites;
            bool allDone = true, hasPre = false;
            ResearchProjectDef firstOpen = null;
            if (pre != null) for (int i = 0; i < pre.Count; i++) { if (pre[i] == null) continue; hasPre = true; if (!pre[i].IsFinished) { allDone = false; firstOpen = firstOpen ?? pre[i]; } }
            var mode = EffectiveMode;
            // union rule: finished research always opens - but only when there is research to finish (a rule may close a building without any)
            if (Ask(mode, d, map, out bool open, out string why)) return open || (hasPre && allDone) ? null : (why ?? (firstOpen != null ? NeedsResearch(firstOpen) : NotYet()));
            if (allDone) return null;
            if (mode == CoreResearchMode.Full)
            {
                for (int i = 0; i < pre.Count; i++) if (pre[i] != null && !pre[i].IsFinished) return NeedsResearch(pre[i]);
                return null;
            }
            var need = ColonyTech.Of(d);
            return ColonyTech.Allows(need) ? null : NeedsTech(need);
        }

        // ---- milestone keys (counter:N) ----
        public static bool IsOpen(string milestoneKey, Map map = null) => Why(milestoneKey, map) == null;

        public static string Why(string milestoneKey, Map map = null)
        {
            if (string.IsNullOrEmpty(milestoneKey)) return null;
            var mode = EffectiveMode;
            if (Ask(mode, milestoneKey, map, out bool open, out string why)) return open ? null : (why ?? NotYet());
            if (!TryParseMilestone(milestoneKey, out string counter, out float need)) return null;
            if (mode != CoreResearchMode.Guests) return null;   // milestones only gate in Guests mode
            for (int i = 0; i < sources.Count; i++)
            {
                float? have = null;
                try { have = sources[i].Count(counter, map); } catch (Exception e) { HLog.Once("unlock.source." + sources[i].Id, LogLevel.Warn, "Core", "Unlock source " + sources[i].Id + " failed: " + e.Message); }
                if (have.HasValue) return have.Value >= need ? null : counter + ": " + have.Value.ToString("0.#", CultureInfo.InvariantCulture) + "/" + need.ToString("0.#", CultureInfo.InvariantCulture);
            }
            return null;   // nobody counts it: open (1a)
        }

        /// <summary>Builds a milestone key: <c>overnightGuests:5</c>.</summary>
        public static string MilestoneKey(string counter, float n) => counter + ":" + n.ToString("0.###", CultureInfo.InvariantCulture);

        public static bool TryParseMilestone(string key, out string counter, out float n)
        {
            counter = null; n = 0f;
            if (string.IsNullOrEmpty(key)) return false;
            int c = key.LastIndexOf(':');
            if (c <= 0 || c == key.Length - 1) return false;
            counter = key.Substring(0, c);
            return float.TryParse(key.Substring(c + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out n);
        }

        static bool Ask(CoreResearchMode mode, object subject, Map map, out bool open, out string why)
        {
            open = true; why = null;
            for (int i = 0; i < rules.Count; i++)
            {
                try { if (rules[i].TryAnswer(mode, subject, map, out open, out why)) return true; }
                catch (Exception e) { HLog.Once("unlock.rule." + rules[i].GetType().Name, LogLevel.Warn, "Core", "Unlock rule " + rules[i].GetType().Name + " failed: " + e.Message); }
            }
            open = true; why = null;
            return false;
        }

        static string NeedsResearch(ResearchProjectDef p) => "HH.Unlock.NeedsResearch".TranslateOr("Needs research: {0}", p.LabelCap);
        static string NotYet() => "HH.Unlock.NotYet".TranslateOr("Not unlocked yet");
        public static string NeedsTech(TechLevel l) => "HH.Unlock.NeedsTech".TranslateOr("Needs any {0} research", ColonyTech.Label(l));

        // ---- change detection ----
        static CoreResearchMode lastMode = (CoreResearchMode)(-1);
#if HH_TESTS
        public static bool SkipSeedOnSwitch;
#endif

        /// <summary>Raises <see cref="Changed"/> (safe: one bad subscriber does not stop the others).</summary>
        public static void RaiseChanged()
        {
            Version++;
            var h = Changed; if (h == null) return;
            foreach (var d in h.GetInvocationList())
            {
                try { ((Action)d)(); }
                catch (Exception e) { HLog.Error("Core", "Subscriber of Unlocks.Changed threw (ignored)", e); }
            }
        }

        static bool pollHooked;

        /// <summary>Cheap check from the game tick: the effective mode changed (switched in the settings, or Guests fell back to Tech level because
        /// the Inn was switched off). Also called on game start/load (force) and on every module switch. Stops a hidden project of ours that is
        /// being researched (Dispatch, Rimling or a queue mod may have picked it).</summary>
        public static void Poll(bool force = false)
        {
            if (!pollHooked) { pollHooked = true; ModuleGate.Changed += _ => Poll(); }
            var m = EffectiveMode;
            StopHiddenProject();
            if (force) { lastMode = m; ColonyTech.MarkDirty(); RaiseChanged(); return; }
            if (m == lastMode) return;
            bool first = (int)lastMode < 0;
            var prev = lastMode;
            lastMode = m;
            if (!first)
            {
                HLog.Info("Core", "Unlock mode is now " + m + (Mode != m ? " (chosen: " + Mode + ")" : ""));
                // switching into Guests mid-game: what the colony already built or researched under another mode counts as earned (nothing is ever taken away)
                if (m == CoreResearchMode.Guests && prev != CoreResearchMode.Guests
#if HH_TESTS
                    && !SkipSeedOnSwitch
#endif
                    )
                    Guard.Run(ModuleId.Core, "Unlocks.SeedOnSwitch", () => { var marked = UnlockLadder.Seed(); UnlockLadder.Evaluate(silent: true); if (marked.Count > 0) HLog.Info("Core", "Switch to Guests mode: " + marked.Count + " steps credited from what already stands or is researched"); });
                RaiseChanged();
            }
        }

        /// <summary>The current research project is one of ours that the mode hides: stop it (its progress stays). Returns true when it stopped one.</summary>
        public static bool StopHiddenProject()
        {
            try
            {
                if (Current.ProgramState != ProgramState.Playing) return false;
                var rm = Find.ResearchManager;
                var cur = rm?.GetProject();
                if (cur == null || !HidesProject(cur)) return false;
                rm.StopProject(cur);
                HLog.Info("Core", "Unlock mode " + EffectiveMode + ": stopped researching " + cur.defName + " (nothing of ours needs research in this mode)");
                return true;
            }
            catch (Exception e) { HLog.Once("unlock.stopproject", LogLevel.Warn, "Core", "Could not stop a hidden research project: " + e.Message); return false; }
        }

        internal static void OnProjectFinished(ResearchProjectDef p)
        {
            var h = ProjectFinished;
            if (h != null)
                foreach (var d in h.GetInvocationList())
                {
                    try { ((Action<ResearchProjectDef>)d)(p); }
                    catch (Exception e) { HLog.Error("Core", "Subscriber of Unlocks.ProjectFinished threw (ignored)", e); }
                }
            ColonyTech.Refresh();
            RaiseChanged();
        }
    }

    /// <summary>Colony tech level and unlock listeners follow every finished project (no module gate: the core always runs).</summary>
    [HarmonyPatch(typeof(ResearchManager), nameof(ResearchManager.FinishProject))]
    static class Patch_Unlocks_ProjectFinished
    {
        static void Postfix(ResearchProjectDef __0) => Guard.Run(ModuleId.Core, "Unlocks.ProjectFinished", () => Unlocks.OnProjectFinished(__0));
    }
}
