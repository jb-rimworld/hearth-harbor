// SPDX-License-Identifier: MIT
using System;
using System.Linq;
using RimWorld;
using Verse;

namespace Hearth
{
    /// <summary>
    /// Our research tabs (HH_Hospitality, HH_Banking) and the cost factor of their projects. Until 1.3 the research mode Off finished every
    /// project quietly here; since 1.4.0 the unlock modes work through <see cref="Unlocks"/> and nothing is finished for the player.
    /// </summary>
    public static class ResearchGate
    {
        public static bool IsOurs(ResearchProjectDef p) =>
            p?.tab != null && (p.tab.defName == "HH_Hospitality" || p.tab.defName == "HH_Banking");

        /// <summary>The project carries a gate extension of the underworld (content intensity). Since 1.2.0 the research mode applies to them as well.</summary>
        public static bool IsGated(ResearchProjectDef p)
        {
            var ext = p.modExtensions;
            if (ext == null) return false;
            for (int i = 0; i < ext.Count; i++) if (ext[i] != null && ext[i].GetType().Name == "UwGateExtension") return true;
            return false;
        }

        public const string CostKey = "core.researchCost";
        static readonly System.Collections.Generic.Dictionary<ResearchProjectDef, float> baseCosts = new System.Collections.Generic.Dictionary<ResearchProjectDef, float>();

        /// <summary>The cost factor of core.researchCost (1 when the setting does not exist).</summary>
        public static float CostFactor
        {
            get { try { return HSettings.Find(CostKey) != null ? UnityEngine.Mathf.Max(0.01f, HSettings.Get(CostKey)) : 1f; } catch { return 1f; } }
        }

        /// <summary>Sets the cost of every project of our tabs to its printed cost times core.researchCost. Idempotent; remembers the printed cost of each project.</summary>
        public static int ApplyCostFactor()
        {
            float f = CostFactor; int n = 0;
            var all = DefDatabase<ResearchProjectDef>.AllDefsListForReading;
            for (int i = 0; i < all.Count; i++)
            {
                var p = all[i];
                if (!IsOurs(p)) continue;
                if (!baseCosts.TryGetValue(p, out float b)) { b = p.baseCost; baseCosts[p] = b; }
                float want = Math.Max(1f, (float)Math.Round(b * f));
                if (Math.Abs(p.baseCost - want) > 0.01f) { p.baseCost = want; n++; }
            }
            return n;
        }

        /// <summary>Printed (unscaled) cost of one of our projects.</summary>
        public static float PrintedCost(ResearchProjectDef p) => baseCosts.TryGetValue(p, out float b) ? b : p.baseCost;

        /// <summary>
        /// Housekeeping at game start, after loading and now and then: the cost factor of core.researchCost. Since 1.4.0 nothing is finished
        /// quietly any more (Tech level and Guests open things through <see cref="Unlocks"/>; finished projects stay finished). Returns 0.
        /// </summary>
        public static int Apply()
        {
            if (Current.Game != null) ApplyCostFactor();
            return 0;
        }
    }
}
