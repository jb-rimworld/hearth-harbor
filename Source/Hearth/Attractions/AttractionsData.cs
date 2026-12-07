// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Hearth.Attractions
{
    /// <summary>
    /// Saved state of the Attractions module: when each pawn last visited which attraction (cooldowns), visits and takings per attraction,
    /// the maps that got their one hint, research "studied" today. Plain data only: removing the module leaves nothing vanilla chokes on.
    /// </summary>
    public sealed class AttractionsData : GameComponent
    {
        public static AttractionsData Instance => Current.Game?.GetComponent<AttractionsData>();

        Dictionary<string, int> lastVisit = new Dictionary<string, int>();
        Dictionary<string, long> revenue = new Dictionary<string, long>();
        Dictionary<string, int> visits = new Dictionary<string, int>();
        Dictionary<string, int> colonistVisits = new Dictionary<string, int>();
        public HashSet<int> HintedMaps = new HashSet<int>();
        public int ResearchDay = -1;
        public float ResearchToday;
        List<string> k1, k2, k3, k4; List<int> v1, v3, v4; List<long> v2;

        public AttractionsData(Game game) { }

        static string Key(Pawn p, string id) => p.thingIDNumber + ":" + id;

        public bool OnCooldown(Pawn p, string id, int ticks)
        {
            if (p == null || ticks <= 0) return false;
            return lastVisit.TryGetValue(Key(p, id), out int t) && Find.TickManager.TicksGame - t < ticks;
        }

        public void MarkVisit(Pawn p, string id) { if (p != null) lastVisit[Key(p, id)] = Find.TickManager.TicksGame; }

        public void Record(string id, Money paid, bool guest)
        {
            if (guest) { visits.TryGetValue(id, out int n); visits[id] = n + 1; }
            else { colonistVisits.TryGetValue(id, out int n); colonistVisits[id] = n + 1; }
            if (paid.Micro != 0) { revenue.TryGetValue(id, out long r); revenue[id] = r + paid.Micro; }
        }

        /// <summary>Takings of a paid visit (booked on arrival); the visit itself is counted by <see cref="Record"/> once it is settled.</summary>
        public void AddRevenue(string id, Money paid) { if (paid.Micro != 0) { revenue.TryGetValue(id, out long r); revenue[id] = r + paid.Micro; } }

        public void Refund(string id, Money amount) { if (amount.Micro == 0) return; revenue.TryGetValue(id, out long r); revenue[id] = r - amount.Micro; }

        public int Visits(string id) => visits.TryGetValue(id, out int n) ? n : 0;
        public int ColonistVisits(string id) => colonistVisits.TryGetValue(id, out int n) ? n : 0;
        public Money Revenue(string id) => new Money(revenue.TryGetValue(id, out long r) ? r : 0L);
        public int TotalVisits => visits.Values.Sum();
        public Money TotalRevenue => new Money(revenue.Values.Sum());
        public IEnumerable<string> Ids => visits.Keys.Union(revenue.Keys).Union(colonistVisits.Keys);

        /// <summary>Research a guest may still add today (setting attr.researchPerVisit caps one visit, 4 visits a day).</summary>
        public float TakeResearch(float wanted, float dailyCap)
        {
            int day = GenDate.DaysPassed;
            if (day != ResearchDay) { ResearchDay = day; ResearchToday = 0f; }
            float give = Math.Max(0f, Math.Min(wanted, dailyCap - ResearchToday));
            ResearchToday += give;
            return give;
        }

        public void Prune()
        {
            int now = Find.TickManager.TicksGame;
            foreach (var k in lastVisit.Where(kv => now - kv.Value > 60000 * 5).Select(kv => kv.Key).ToList()) lastVisit.Remove(k);
        }

        public override void GameComponentTick()
        {
            if (Find.TickManager.TicksGame % 60000 == 3301) Prune();
        }

        public void ResetForTests() { lastVisit.Clear(); revenue.Clear(); visits.Clear(); colonistVisits.Clear(); HintedMaps.Clear(); ResearchDay = -1; ResearchToday = 0f; }

        public override void ExposeData()
        {
            Scribe_Collections.Look(ref lastVisit, "lastVisit", LookMode.Value, LookMode.Value, ref k1, ref v1);
            Scribe_Collections.Look(ref revenue, "revenue", LookMode.Value, LookMode.Value, ref k2, ref v2);
            Scribe_Collections.Look(ref visits, "visits", LookMode.Value, LookMode.Value, ref k3, ref v3);
            Scribe_Collections.Look(ref colonistVisits, "colonistVisits", LookMode.Value, LookMode.Value, ref k4, ref v4);
            Scribe_Collections.Look(ref HintedMaps, "hintedMaps", LookMode.Value);
            Scribe_Values.Look(ref ResearchDay, "researchDay", -1);
            Scribe_Values.Look(ref ResearchToday, "researchToday");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (lastVisit == null) lastVisit = new Dictionary<string, int>();
                if (revenue == null) revenue = new Dictionary<string, long>();
                if (visits == null) visits = new Dictionary<string, int>();
                if (colonistVisits == null) colonistVisits = new Dictionary<string, int>();
                if (HintedMaps == null) HintedMaps = new HashSet<int>();
            }
        }
    }
}
