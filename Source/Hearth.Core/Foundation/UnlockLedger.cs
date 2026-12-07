// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using Verse;

namespace Hearth
{
    /// <summary>
    /// The milestone ledger of one game (1.4.0 PLAN §1.2/§6.2): counters fed by the modules (overnight guests, day visitors, day visits per
    /// purpose, customers, attraction visits, bank turnover …), colony-wide and per map (the per-map numbers are statistics only), plus the
    /// steps of the unlock ladder that were earned (an earned step is knowledge of the colony and never taken back) and which of them were
    /// announced by letter. Saved with the game; a save without it (pre-1.4, or the mod added later) starts empty and is seeded by
    /// <see cref="UnlockMigration"/>.
    /// </summary>
    public sealed class UnlockLedger : GameComponent
    {
        public static UnlockLedger Current { get; private set; }

        Dictionary<string, float> counters = new Dictionary<string, float>();
        List<MapCounters> perMap = new List<MapCounters>();
        Dictionary<string, int> earned = new Dictionary<string, int>();
        HashSet<string> announced = new HashSet<string>();
        /// <summary>True once the ledger was seeded from an older save (or started in a new game, where nothing needs seeding).</summary>
        public bool Seeded;
        bool dirty = true;

        /// <summary>Moves whenever the earned steps change (earn, restore, load, new ledger): caches of unlock answers key on it.</summary>
        public static int Stamp { get; private set; }

        public UnlockLedger(Game game) { Current = this; Stamp++; }

        /// <summary>Counters every source of ours knows, so a counter that is still zero answers 0 instead of "nobody counts this".</summary>
        public static readonly HashSet<string> Known = new HashSet<string>
        {
            "overnightGuests", "dayVisitors", "customers", "attractionVisits", "bank.turnover",
        };

        // ---- counters ------------------------------------------------------------------------------------------------------------------------
        /// <summary>Adds to a counter (colony-wide and, with a map, on that map). Safe without a game (does nothing).</summary>
        public static void Add(string counter, float amount, Map map = null)
        {
            var l = Current; if (l == null || string.IsNullOrEmpty(counter) || amount == 0f) return;
            l.counters.TryGetValue(counter, out float v);
            l.counters[counter] = v + amount;
            if (map != null) l.MapOf(map.uniqueID, true).Add(counter, amount);
            l.dirty = true;
        }

        /// <summary>Raises a counter to at least <paramref name="value"/> (peaks such as the highest renown stars). Returns true when it rose.</summary>
        public static bool SetMax(string counter, float value)
        {
            var l = Current; if (l == null || string.IsNullOrEmpty(counter)) return false;
            if (l.counters.TryGetValue(counter, out float v) && v >= value) return false;
            l.counters[counter] = value; l.dirty = true;
            return true;
        }

        public static float Get(string counter) => Current != null && Current.counters.TryGetValue(counter, out float v) ? v : 0f;
        public static bool Has(string counter) => Current != null && Current.counters.ContainsKey(counter);
        public static float GetOnMap(string counter, Map map)
        {
            var mc = map == null ? null : Current?.MapOf(map.uniqueID, false);
            return mc != null && mc.values.TryGetValue(counter, out float v) ? v : 0f;
        }
        public static IEnumerable<KeyValuePair<string, float>> All => Current?.counters ?? new Dictionary<string, float>();

        MapCounters MapOf(int id, bool create)
        {
            for (int i = 0; i < perMap.Count; i++) if (perMap[i].mapId == id) return perMap[i];
            if (!create) return null;
            var m = new MapCounters { mapId = id };
            perMap.Add(m);
            return m;
        }

        // ---- earned steps ---------------------------------------------------------------------------------------------------------------------
        public static bool IsEarned(string step) => Current != null && step != null && Current.earned.ContainsKey(step);
        public static int EarnedTick(string step) => Current != null && step != null && Current.earned.TryGetValue(step, out int t) ? t : -1;
        public static IEnumerable<string> Earned => Current?.earned.Keys ?? (IEnumerable<string>)new string[0];

        /// <summary>Marks a step as earned. Returns true when it was not earned before.</summary>
        public static bool Earn(string step)
        {
            var l = Current; if (l == null || step == null || l.earned.ContainsKey(step)) return false;
            l.earned[step] = Find.TickManager?.TicksGame ?? 0;
            Stamp++;
            return true;
        }

        public static bool IsAnnounced(string step) => Current != null && step != null && Current.announced.Contains(step);
        public static void MarkAnnounced(string step) { if (step != null) Current?.announced.Add(step); }

        /// <summary>Tests: forget everything (counters, steps, letters).</summary>
        public static void ResetForTests()
        {
            var l = Current; if (l == null) return;
            l.counters.Clear(); l.perMap.Clear(); l.earned.Clear(); l.announced.Clear(); l.dirty = true; Stamp++;
        }

        /// <summary>Tests: a copy of the saved state, and putting it back.</summary>
        public static object Snapshot()
        {
            var l = Current; if (l == null) return null;
            return (new Dictionary<string, float>(l.counters), new Dictionary<string, int>(l.earned), new HashSet<string>(l.announced), l.Seeded);
        }
        public static void Restore(object snap)
        {
            var l = Current; if (l == null || !(snap is ValueTuple<Dictionary<string, float>, Dictionary<string, int>, HashSet<string>, bool> s)) return;
            l.counters = new Dictionary<string, float>(s.Item1); l.earned = new Dictionary<string, int>(s.Item2); l.announced = new HashSet<string>(s.Item3); l.Seeded = s.Item4; l.dirty = true; Stamp++;
        }

        // ---- ticking --------------------------------------------------------------------------------------------------------------------------
        static bool changedHooked;
        static void HookChanged()
        {
            if (changedHooked) return;
            changedHooked = true;
            Unlocks.Changed += () => { if (Current != null) Current.dirty = true; };   // mode switched, tech level rose: look again soon
        }

        public override void StartedNewGame() { Current = this; Seeded = true; HookChanged(); }
        public override void LoadedGame()
        {
            Current = this; HookChanged();
            // a save the 1.4.0 migration did not seed (the mod or this component added later): seed silently once everything is loaded
            if (!Seeded) LongEventHandler.ExecuteWhenFinished(() => Guard.Run(ModuleId.Core, "UnlockLedger.Seed", () => { if (Current == this) UnlockMigration.EnsureSeeded(); }));
        }
        public override void FinalizeInit() { Current = this; }

        public override void GameComponentTick()
        {
            int t = Find.TickManager.TicksGame;
            // counters such as renown stars or days with an account change without an Add: a slow look as well
            if (t % 250 != 113) return;
            UnlockLadder.Sample();
            if (!dirty && t % 2500 != 113) return;
            dirty = false;
            Guard.Run(ModuleId.Core, "UnlockLadder.Evaluate", () => UnlockLadder.Evaluate());
        }

        List<string> ck; List<float> cv; List<string> ek; List<int> ev; List<string> an;
        public override void ExposeData()
        {
            Scribe_Values.Look(ref Seeded, "seeded");
            Scribe_Collections.Look(ref counters, "counters", LookMode.Value, LookMode.Value, ref ck, ref cv);
            Scribe_Collections.Look(ref perMap, "perMap", LookMode.Deep);
            Scribe_Collections.Look(ref earned, "earned", LookMode.Value, LookMode.Value, ref ek, ref ev);
            if (Scribe.mode == LoadSaveMode.Saving) an = new List<string>(announced);
            Scribe_Collections.Look(ref an, "announced", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                counters = counters ?? new Dictionary<string, float>();
                perMap = perMap ?? new List<MapCounters>(); perMap.RemoveAll(x => x == null);
                earned = earned ?? new Dictionary<string, int>();
                announced = new HashSet<string>(an ?? new List<string>());
                Current = this; dirty = true; Stamp++;
            }
        }

        public sealed class MapCounters : IExposable
        {
            public int mapId;
            public Dictionary<string, float> values = new Dictionary<string, float>();
            List<string> k; List<float> v;
            public void Add(string c, float a) { values.TryGetValue(c, out float x); values[c] = x + a; }
            public void ExposeData()
            {
                Scribe_Values.Look(ref mapId, "map");
                Scribe_Collections.Look(ref values, "values", LookMode.Value, LookMode.Value, ref k, ref v);
                if (Scribe.mode == LoadSaveMode.PostLoadInit && values == null) values = new Dictionary<string, float>();
            }
        }
    }

    /// <summary>The ledger as a counter source: every counter it holds, and the known ones as 0.</summary>
    public sealed class UnlockLedgerSource : IUnlockSource
    {
        public string Id => "ledger";
        public float? Count(string counter, Map map)
        {
            if (UnlockLedger.Current == null) return null;
            if (UnlockLedger.Has(counter)) return map != null ? UnlockLedger.GetOnMap(counter, map) : UnlockLedger.Get(counter);
            if (UnlockLedger.Known.Contains(counter) || counter.StartsWith("dayVisits.", StringComparison.Ordinal)) return 0f;
            return null;
        }
    }
}
