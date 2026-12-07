// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using RimWorld;
using Verse;

namespace Hearth
{
    /// <summary>One condition of a step: a counter of the ledger (or of a live source) must reach a number.</summary>
    public sealed class UnlockNeed
    {
        public string Counter;
        public float Need;
        public UnlockNeed(string counter, float need) { Counter = counter; Need = need; }
        public float Have => Unlocks.Count(Counter) ?? 0f;
        public bool Met => Have >= Need - 0.0001f;
    }

    /// <summary>
    /// One step of the unlock ladder (1.4.0 PLAN §6.2). Earned when its parent is earned, its gate is open and one of its ways is met
    /// (a way is a list of needs that must all be met). An earned step opens its projects in Guests mode (still within the colony's tech level).
    /// Registered by the modules (Hearth: the inn ladder M0–M6 and the underworld; Silverline: the bank steps); evaluated in Hearth.Core.
    /// </summary>
    public sealed class UnlockStep
    {
        public string Id;
        public string LabelKey, LabelEn;
        /// <summary>Sort order in the panel and in evaluation (parents first).</summary>
        public int Order;
        /// <summary>Step that must be earned first (null = none; a parent that is not registered counts as earned).</summary>
        public string Parent;
        /// <summary>"inn" or "bank": the panel groups by it.</summary>
        public string Group = "inn";
        /// <summary>Alternatives (OR) of needs (AND). No way at all = earned as soon as parent and gate allow.</summary>
        public readonly List<UnlockNeed[]> Ways = new List<UnlockNeed[]>();
        /// <summary>Research projects (defNames) this step opens in Guests mode. Missing defs are skipped.</summary>
        public readonly List<string> Opens = new List<string>();
        /// <summary>Attraction tier this step opens ("A".."D", read through <c>Unlocks.IsOpen("attrTier:B")</c>), or null.</summary>
        public string AttractionTier;
        /// <summary>Optional gate besides the counters (the underworld: module on and content level). Null = always open.</summary>
        public Func<bool> Gate;
        /// <summary>Player text while the gate is closed.</summary>
        public Func<string> GateWhy;
        /// <summary>Optional: more things this step opens that are not research projects (attraction tiers, features), as player texts.</summary>
        public Func<IEnumerable<string>> ExtraOpens;

        List<ResearchProjectDef> projects;
        public string Label => LabelKey.TranslateOr(LabelEn ?? Id);

        public UnlockStep Way(params UnlockNeed[] needs) { Ways.Add(needs ?? new UnlockNeed[0]); return this; }

        /// <summary>The projects of <see cref="Opens"/> that exist in this game's defs.</summary>
        public List<ResearchProjectDef> Projects
        {
            get
            {
                if (projects != null) return projects;
                var list = new List<ResearchProjectDef>();
                for (int i = 0; i < Opens.Count; i++) { var p = DefDatabase<ResearchProjectDef>.GetNamedSilentFail(Opens[i]); if (p != null) list.Add(p); }
                if (DefDatabase<ResearchProjectDef>.DefCount > 0) projects = list;
                return list;
            }
        }

        public bool GateOpen { get { try { return Gate == null || Gate(); } catch { return false; } } }
        public bool Earned => UnlockLedger.IsEarned(Id);

        /// <summary>True when one way is met (or there is none).</summary>
        public bool CountersMet
        {
            get
            {
                if (Ways.Count == 0) return true;
                for (int w = 0; w < Ways.Count; w++)
                {
                    bool all = true;
                    var needs = Ways[w];
                    for (int i = 0; i < needs.Length && all; i++) all = needs[i].Met;
                    if (all) return true;
                }
                return false;
            }
        }

        /// <summary>The way closest to being met (highest smallest fraction), for progress texts.</summary>
        public UnlockNeed[] BestWay
        {
            get
            {
                UnlockNeed[] best = null; float bestF = -1f;
                for (int w = 0; w < Ways.Count; w++)
                {
                    float f = 1f;
                    foreach (var n in Ways[w]) f = Math.Min(f, n.Need <= 0f ? 1f : Math.Min(1f, n.Have / n.Need));
                    if (f > bestF) { bestF = f; best = Ways[w]; }
                }
                return best ?? new UnlockNeed[0];
            }
        }
    }

    /// <summary>
    /// The milestone ladder of the Guests mode (1.4.0 PLAN §6.2): steps, their evaluation from the ledger, the letters and the texts of the
    /// unlock panel. The ladder only acts while <see cref="Unlocks.EffectiveMode"/> is Guests; counting goes on in every mode.
    /// </summary>
    public static class UnlockLadder
    {
        static readonly List<UnlockStep> steps = new List<UnlockStep>();
        static readonly Dictionary<string, UnlockStep> byId = new Dictionary<string, UnlockStep>();
        static readonly Dictionary<string, UnlockStep> byProject = new Dictionary<string, UnlockStep>();
        static readonly Dictionary<string, (string key, string en, bool flag)> counters = new Dictionary<string, (string, string, bool)>();
        static GuestsRule rule;

        /// <summary>Raised after steps were earned (argument: the steps, in order). Not raised by silent evaluation.</summary>
        public static event Action<List<UnlockStep>> Earned;

        /// <summary>Seeders for old saves (1.4.0 migration): each module adds what it knows (guests served, bank turnover) to the ledger.</summary>
        public static readonly List<Action> Seeders = new List<Action>();

        /// <summary>Samplers: modules record counters that only exist as a current value (renown stars peak). Run on the ledger's slow tick in EVERY mode, before any Guests check.</summary>
        public static readonly List<Action> Samplers = new List<Action>();

        /// <summary>Runs every sampler (guarded).</summary>
        public static void Sample() { foreach (var a in Samplers) Guard.Run(ModuleId.Core, "UnlockLadder.Sampler", a); }

        public static IReadOnlyList<UnlockStep> Steps => steps;
        public static UnlockStep Get(string id) => id != null && byId.TryGetValue(id, out var s) ? s : null;
        public static UnlockStep StepOf(ResearchProjectDef p) => p != null && byProject.TryGetValue(p.defName, out var s) ? s : null;
        public static UnlockStep StepOfTier(string tier)
        {
            for (int i = 0; i < steps.Count; i++) if (steps[i].AttractionTier == tier) return steps[i];
            return null;
        }

        /// <summary>Adds (or replaces) a step and makes sure the Guests rule and the ledger source are in place.</summary>
        public static UnlockStep Register(UnlockStep s)
        {
            if (s == null || string.IsNullOrEmpty(s.Id)) return s;
            EnsureRule();
            if (byId.TryGetValue(s.Id, out var old)) { steps.Remove(old); foreach (var o in old.Opens) byProject.Remove(o); }
            byId[s.Id] = s;
            steps.Add(s);
            steps.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            foreach (var o in s.Opens) byProject[o] = s;
            return s;
        }

        /// <summary>A label for a counter in progress texts ("guest points"). <paramref name="flag"/>: 0/1 counters shown as ✓/✗ only.</summary>
        public static void RegisterCounter(string counter, string labelKey, string labelEn, bool flag = false) => counters[counter] = (labelKey, labelEn, flag);

        public static string CounterLabel(string counter)
        {
            if (counters.TryGetValue(counter, out var c)) return c.key.TranslateOr(c.en);
            return counter;
        }

        static void EnsureRule()
        {
            if (rule != null) return;
            rule = new GuestsRule();
            Unlocks.AddRule(rule);
            Unlocks.AddSource(new UnlockLedgerSource());
        }

        // ---- evaluation ---------------------------------------------------------------------------------------------------------------
        public static bool ParentEarned(UnlockStep s) => s.Parent == null || !byId.ContainsKey(s.Parent) || UnlockLedger.IsEarned(s.Parent);

        /// <summary>Earned now if evaluated: parent, gate and counters.</summary>
        public static bool Ready(UnlockStep s) => ParentEarned(s) && s.GateOpen && s.CountersMet;

        /// <summary>
        /// Earns every step that is ready (parents first, so a whole chain can open at once) and sends ONE letter for the steps that open something
        /// at the current tech level now; an earned step that opens nothing yet (tech level) gets its letter later, when it does. Only in Guests
        /// mode. <paramref name="silent"/>: no letter, everything counts as announced (migration). Returns the steps earned.
        /// </summary>
        public static List<UnlockStep> Evaluate(bool silent = false)
        {
            var got = new List<UnlockStep>();
            if (UnlockLedger.Current == null || steps.Count == 0) return got;
            if (Unlocks.EffectiveMode != CoreResearchMode.Guests) return got;
            bool more = true;
            for (int pass = 0; more && pass < 10; pass++)
            {
                more = false;
                for (int i = 0; i < steps.Count; i++)
                {
                    var s = steps[i];
                    if (s.Earned || !Ready(s)) continue;
                    UnlockLedger.Earn(s.Id); got.Add(s); more = true;
                    HLog.Info("Core", "Unlock step earned: " + s.Id + " (" + ProgressPlain(s) + ")");
                }
            }
            if (got.Count > 0) Unlocks.RaiseChanged();
            Announce(silent);
            if (got.Count > 0 && !silent)
            {
                var h = Earned;
                if (h != null) foreach (var d in h.GetInvocationList()) { try { ((Action<List<UnlockStep>>)d)(got); } catch (Exception e) { HLog.Error("Core", "Subscriber of UnlockLadder.Earned threw (ignored)", e); } }
            }
            return got;
        }

        /// <summary>Letters for earned steps not yet announced: one letter for all that open something now; steps that never open anything count as announced.</summary>
        static void Announce(bool silent)
        {
            List<UnlockStep> now = null;
            for (int i = 0; i < steps.Count; i++)
            {
                var s = steps[i];
                if (!s.Earned || UnlockLedger.IsAnnounced(s.Id)) continue;
                if (silent || !HasContent(s)) { UnlockLedger.MarkAnnounced(s.Id); continue; }
                if (OpensNow(s).Count == 0) continue;   // waits for the tech level
                (now ?? (now = new List<UnlockStep>())).Add(s);
                UnlockLedger.MarkAnnounced(s.Id);
            }
            if (now != null) Guard.Run(ModuleId.Core, "UnlockLadder.Letter", () => SendLetter(now));
        }

        static bool HasContent(UnlockStep s)
        {
            if (s.Projects.Count > 0) return true;
            try { var e = s.ExtraOpens?.Invoke(); if (e != null) foreach (var _ in e) return true; } catch { }
            return false;
        }

        /// <summary>What the step opens right now (projects open at the current tech level and not hidden by a gate, plus extra texts).</summary>
        public static List<string> OpensNow(UnlockStep s)
        {
            var list = new List<string>();
            foreach (var p in s.Projects)
                if (!ResearchVisibleFilter.HiddenByGates(p) && Unlocks.IsOpen(p)) list.Add(OpensLine(p));
            try { var e = s.ExtraOpens?.Invoke(); if (e != null) list.AddRange(e); } catch (Exception ex) { HLog.Once("unlock.extra." + s.Id, LogLevel.Warn, "Core", "Unlock step " + s.Id + ": extra texts failed: " + ex.Message); }
            return list;
        }

        /// <summary>"Bathhouse: sauna, massage table".</summary>
        public static string OpensLine(ResearchProjectDef p)
        {
            var names = new List<string>();
            foreach (var d in UnlockGating.BuildablesOf(p)) { if (names.Count >= 5) { names.Add("…"); break; } names.Add(d.label); }
            return names.Count == 0 ? p.LabelCap.ToString() : p.LabelCap + ": " + string.Join(", ", names);
        }

        static void SendLetter(List<UnlockStep> list)
        {
            if (Current.ProgramState != ProgramState.Playing || Find.LetterStack == null) return;
            var sb = new StringBuilder();
            string title = list.Count == 1
                ? "HH.Unlock.Letter.Title".TranslateOr("Unlocked: {0}", list[0].Label)
                : "HH.Unlock.Letter.TitleMany".TranslateOr("{0} steps unlocked", list.Count);
            foreach (var s in list)
            {
                if (sb.Length > 0) sb.AppendLine();
                sb.AppendLine(s.Label + " (" + ProgressPlain(s) + ")");
                foreach (var line in OpensNow(s)) sb.AppendLine("  - " + line);
            }
            sb.AppendLine();
            sb.Append("HH.Unlock.Letter.Footer".TranslateOr("The unlock panel (main tab, Unlocks) shows what comes next."));
            Find.LetterStack.ReceiveLetter(title, sb.ToString().TrimEnd(), LetterDefOf.PositiveEvent);
        }

        // ---- texts ----------------------------------------------------------------------------------------------------------------------
        static string Num(float v) => v.ToString("0.#", CultureInfo.InvariantCulture);

        /// <summary>"7/10 guest points, 2/2 ★" (best way; plain, no marks).</summary>
        public static string ProgressPlain(UnlockStep s)
        {
            var way = s.BestWay;
            if (way.Length == 0) return "HH.Unlock.NoNeeds".TranslateOr("ready");
            var parts = new List<string>();
            foreach (var n in way) parts.Add(NeedText(n, false));
            return string.Join(", ", parts);
        }

        /// <summary>One need: "7/10 guest points ✓/✗" or, for flags, "a guest bed or venue sign ✓".</summary>
        public static string NeedText(UnlockNeed n, bool marks)
        {
            bool flag = counters.TryGetValue(n.Counter, out var c) && c.flag;
            string mark = marks ? (n.Met ? " ✓" : " ✗") : "";
            if (flag) return CounterLabel(n.Counter) + mark;
            return Num(Math.Min(n.Have, Math.Max(n.Need, n.Have))) + "/" + Num(n.Need) + " " + CounterLabel(n.Counter) + mark;
        }

        /// <summary>
        /// Dual progress of a step (PLAN §6.2): the counters of every way ("3/3 guest points ✓"), the parent and gate when closed, and the tech
        /// level of the projects it opens ("needs any Medieval research ✗"). One string per line.
        /// </summary>
        public static List<string> ProgressLines(UnlockStep s)
        {
            var lines = new List<string>();
            if (!ParentEarned(s)) lines.Add("HH.Unlock.AfterStep".TranslateOr("after {0}", Get(s.Parent)?.Label ?? s.Parent) + " ✗");
            for (int w = 0; w < s.Ways.Count; w++)
            {
                var parts = new List<string>();
                foreach (var n in s.Ways[w]) parts.Add(NeedText(n, true));
                lines.Add((w > 0 ? "HH.Unlock.Or".TranslateOr("or") + " " : "") + string.Join(" · ", parts));
            }
            if (!s.GateOpen) lines.Add((SafeGateWhy(s) ?? "HH.Unlock.GateClosed".TranslateOr("not available in this game")) + " ✗");
            var techMissing = new HashSet<TechLevel>();
            foreach (var p in s.Projects) { var l = ColonyTech.Of(p); if (!p.IsFinished && !ColonyTech.Allows(l)) techMissing.Add(l); }
            foreach (var l in techMissing) lines.Add(Unlocks.NeedsTech(l) + " ✗");
            return lines;
        }

        static string SafeGateWhy(UnlockStep s) { try { return s.GateWhy?.Invoke(); } catch { return null; } }

        /// <summary>Why a step is not earned: "Word gets around: 4/6 guest points" (null when earned).</summary>
        public static string WhyStep(UnlockStep s)
        {
            if (s == null || s.Earned) return null;
            if (!ParentEarned(s)) return WhyStep(Get(s.Parent)) ?? "HH.Unlock.AfterStep".TranslateOr("after {0}", s.Parent);
            if (!s.GateOpen) return s.Label + ": " + (SafeGateWhy(s) ?? "HH.Unlock.GateClosed".TranslateOr("not available in this game"));
            return "HH.Unlock.WhyStep".TranslateOr("Unlocks at {0}: {1}", s.Label, ProgressPlain(s));
        }

        /// <summary>The next step that is not earned yet, in ladder order ("inn" before "bank"); null when all are earned.</summary>
        public static UnlockStep Next(string group = null)
        {
            UnlockStep first = null;
            for (int i = 0; i < steps.Count; i++)
            {
                var s = steps[i];
                if (s.Earned || (group != null && s.Group != group) || !s.GateOpen) continue;
                if (!ParentEarned(s)) continue;
                if (first == null || (first.Group != "inn" && s.Group == "inn")) first = s;
                if (s.Group == "inn") break;
            }
            return first;
        }

        /// <summary>"Next unlock: Word gets around – 4/6 guest points (Bathhouse, Casino tables)". Null outside Guests mode or when nothing is left.</summary>
        public static string NextLine(string group = null)
        {
            if (Unlocks.EffectiveMode != CoreResearchMode.Guests) return null;
            var s = Next(group); if (s == null) return null;
            var names = new List<string>();
            foreach (var p in s.Projects) names.Add(p.LabelCap);
            string what = names.Count > 0 ? " (" + string.Join(", ", names) + ")" : "";
            return "HH.Unlock.NextLine".TranslateOr("Next unlock: {0} – {1}{2}", s.Label, ProgressPlain(s), what);
        }

        // ---- seeding (old saves) -------------------------------------------------------------------------------------------------------
        /// <summary>
        /// Marks earned every step whose projects (except the free HH_Cooking_L1) are finished or whose buildings stand on any map (player
        /// buildings, blueprints and frames), together with its ancestors. Runs the module seeders first. Returns the steps marked.
        /// </summary>
        public static List<string> Seed()
        {
            var marked = new List<string>();
            foreach (var a in Seeders) Guard.Run(ModuleId.Core, "UnlockLadder.Seeder", a);
            var standing = UnlockGating.StandingBuildables();
            foreach (var s in steps)
            {
                bool earned = false;
                foreach (var p in s.Projects)
                {
                    if (p.defName == "HH_Cooking_L1") continue;
                    if (p.IsFinished) { earned = true; break; }
                    foreach (var d in UnlockGating.BuildablesOf(p)) if (standing.Contains(d)) { earned = true; break; }
                    if (earned) break;
                }
                if (earned) EarnWithAncestors(s, marked);
            }
            if (marked.Count > 0) Unlocks.RaiseChanged();   // cached answers (architect) are stale
            return marked;
        }

        /// <summary>Marks a step and all its ancestors as earned (seeding: evidence that the colony already had it). Returns the ids newly marked.</summary>
        public static List<string> EarnChain(string id)
        {
            var marked = new List<string>();
            EarnWithAncestors(Get(id), marked);
            if (marked.Count > 0) Unlocks.RaiseChanged();
            return marked;
        }

        static void EarnWithAncestors(UnlockStep s, List<string> marked)
        {
            for (int guard = 0; s != null && guard < 20; guard++)
            {
                if (UnlockLedger.Earn(s.Id)) marked.Add(s.Id);
                s = Get(s.Parent);
            }
        }

        // ---- the Guests rule ------------------------------------------------------------------------------------------------------------
        /// <summary>
        /// Guests mode answers: a project of ours on the ladder is open when its step is earned, its own prerequisites of ours are open and the
        /// colony's tech level allows it; a building with a prerequisite of ours is open when every prerequisite is (ours through the ladder,
        /// others by tech level); "step:&lt;id&gt;" and "attrTier:&lt;X&gt;" read the earned steps. Everything else: no opinion (tech level).
        /// </summary>
        sealed class GuestsRule : IUnlockRule
        {
            public bool TryAnswer(CoreResearchMode mode, object subject, Map map, out bool open, out string why)
            {
                open = true; why = null;
                if (mode != CoreResearchMode.Guests) return false;
                switch (subject)
                {
                    case ResearchProjectDef p:
                    {
                        var s = StepOf(p);
                        if (s == null || !ResearchGate.IsOurs(p)) return false;
                        if (!s.Earned) { open = false; why = Unlocks.WantWhy ? WhyStep(s) : null; return true; }
                        var pre = p.prerequisites;
                        if (pre != null)
                            for (int i = 0; i < pre.Count; i++)
                            {
                                var q = pre[i];
                                if (q == null || q.IsFinished || q == p || !ResearchGate.IsOurs(q)) continue;
                                if (!Unlocks.WantWhy) { if (!Unlocks.IsOpen(q, map)) { open = false; return true; } continue; }
                                var w = Unlocks.Why(q, map);
                                if (w != null) { open = false; why = w; return true; }
                            }
                        var need = ColonyTech.Of(p);
                        if (!ColonyTech.Allows(need)) { open = false; why = Unlocks.WantWhy ? Unlocks.NeedsTech(need) : null; }
                        return true;
                    }
                    case BuildableDef d:
                    {
                        var pre = d.researchPrerequisites;
                        if (pre == null) return false;
                        bool ours = false;
                        for (int i = 0; i < pre.Count; i++) if (pre[i] != null && ResearchGate.IsOurs(pre[i])) { ours = true; break; }
                        if (!ours) return false;
                        for (int i = 0; i < pre.Count; i++)
                        {
                            var q = pre[i];
                            if (q == null || q.IsFinished) continue;
                            if (ResearchGate.IsOurs(q))
                            {
                                var w = Unlocks.Why(q, map);
                                if (w != null) { open = false; why = w; return true; }
                            }
                            else
                            {
                                var l = ColonyTech.Of(q);
                                if (!ColonyTech.Allows(l)) { open = false; why = Unlocks.NeedsTech(l); return true; }
                            }
                        }
                        return true;
                    }
                    case string key:
                    {
                        UnlockStep s = null;
                        if (key.StartsWith("step:", StringComparison.Ordinal)) s = Get(key.Substring(5));
                        else if (key.StartsWith("attrTier:", StringComparison.Ordinal)) s = StepOfTier(key.Substring(9));
                        else return false;
                        if (s == null) return false;
                        open = s.Earned;
                        if (!open) why = WhyStep(s);
                        return true;
                    }
                }
                return false;
            }
        }
    }
}
