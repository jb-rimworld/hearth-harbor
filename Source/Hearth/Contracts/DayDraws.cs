// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Hearth
{
    /// <summary>
    /// Why a day group comes (1.4.0, PLAN §1.3/§6.3): Casino, Dine, Shop, Spa, Culture (cinema, gallery, salon, chapel), City, Outdoors
    /// (attractions) and Arcade. Carried on the planned group, the arrival request, the group, the guest record and <see cref="GuestInfo.Purpose"/>.
    /// The day-tourist package reads the numbers; wave 1 only defines them.
    /// </summary>
    public class VisitPurposeDef : Def
    {
        /// <summary>The module that serves this purpose; a purpose of a switched-off module is never drawn.</summary>
        public ModuleId module = ModuleId.ShopsFood;
        /// <summary>Relative appeal when several purposes are possible on a map (S2 §3.3).</summary>
        public float baseWeight = 1f;
        /// <summary>How long a day group with this purpose stays, in hours.</summary>
        public float stayHoursMin = 3f, stayHoursMax = 6f;
        /// <summary>Purpose stake: the share of a day's budget a guest brings on top for this purpose (fixes the casino buy-in gap).</summary>
        public float budgetDays = 0.35f;
        /// <summary>Shift of the rolled wealth (+ = richer guests come for this).</summary>
        public float wealthBias;
        /// <summary>Payment categories (GuestApi.ChargeGuest) that count as "the purpose is done". A free activity (the chapel: dlc.pray) has no
        /// category: completing an activity listed in <see cref="activityIds"/> counts as done as well, so a purpose can be done by either signal.</summary>
        public List<string> doneCategories = new List<string>();
        /// <summary>Activity ids (IGuestActivity.Id, prefix match with a trailing '*') that serve the purpose.</summary>
        public List<string> activityIds = new List<string>();
        /// <summary>True when the purpose needs a venue room (Venues.ByPurpose); Outdoors needs an attraction draw instead.</summary>
        public bool needsVenue = true;
        public string iconPath;
        [Unsaved] public Texture2D icon;
        public Color color = new Color(0.85f, 0.6f, 0.3f);

        public override void ResolveReferences()
        {
            base.ResolveReferences();
            if (!iconPath.NullOrEmpty()) LongEventHandler.ExecuteWhenFinished(() => icon = ContentFinder<Texture2D>.Get(iconPath, false));
        }

        /// <summary>True when the activity id serves this purpose.</summary>
        public bool Serves(string activityId)
        {
            if (activityId.NullOrEmpty() || activityIds == null) return false;
            for (int i = 0; i < activityIds.Count; i++)
            {
                var a = activityIds[i];
                if (a.NullOrEmpty()) continue;
                if (a.EndsWith("*") ? activityId.StartsWith(a.Substring(0, a.Length - 1), StringComparison.Ordinal) : a == activityId) return true;
            }
            return false;
        }
    }

    /// <summary>Optional second interface of an <see cref="IGuestActivity"/>: the purpose it serves (focus and "done" bookkeeping of day tourists).</summary>
    public interface IPurposeActivity
    {
        VisitPurposeDef Purpose { get; }
    }

    /// <summary>
    /// A reason for day visitors to come (S6 §6.4 + PLAN §6.3): venues by purpose and attractions both register draws; the day-tourist rate
    /// formula reads them. <see cref="Id"/> is also the group's focus (for attractions it equals the IGuestActivity id).
    /// </summary>
    public interface IDayDraw
    {
        /// <summary>"attr.HH_Attr_BeachStand", "venue:HH_Venue_Casino" …</summary>
        string Id { get; }
        ModuleId Module { get; }
        VisitPurposeDef Purpose { get; }
        /// <summary>0..1: how good this draw is on the map right now (stars, decor, variety). 0 = not worth a trip.</summary>
        float Quality(Map map);
        /// <summary>0..0.6 like the old venue capacity; 0 = not a reason to come now.</summary>
        float Capacity(Map map);
        /// <summary>Open now and still in 30 minutes (for "last orders").</summary>
        bool OpenSoon(Map map);
        /// <summary>How often a day group comes for this (relative weight).</summary>
        float Weight(Map map);
    }

    /// <summary>Registry of day draws (registered in OnDefsLoaded). Draws of switched-off modules are skipped; a throwing draw counts as 0.</summary>
    public static class DayDraws
    {
        public static readonly List<IDayDraw> All = new List<IDayDraw>();

        public static void Register(IDayDraw d)
        {
            if (d == null) return;
            All.RemoveAll(x => x.Id == d.Id);
            All.Add(d);
            HLog.Debug("Core", "Day draw registered: " + d.Id);
        }

        public static IEnumerable<IDayDraw> Active => All.Where(d => d != null && Modules.On(d.Module));

        public static IEnumerable<IDayDraw> ByPurpose(VisitPurposeDef purpose) => Active.Where(d => d.Purpose == purpose);

        static float Safe(IDayDraw d, string what, Func<float> f)
        {
            float v = Guard.Run(d.Module, "DayDraw." + what + "." + d.Id, f, 0f);
            return float.IsNaN(v) || float.IsInfinity(v) || v < 0f ? 0f : v;
        }

        /// <summary>Sum of the capacities of all active draws on the map (the day-tourist package caps it).</summary>
        public static float CapacityOn(Map map)
        {
            if (map == null) return 0f;
            float s = 0f;
            foreach (var d in Active) s += Safe(d, "Capacity", () => d.Capacity(map));
            return s;
        }

        /// <summary>True when any active draw is open now and in 30 minutes.</summary>
        public static bool AnyOpenSoon(Map map)
        {
            if (map == null) return false;
            foreach (var d in Active) if (Guard.Run(d.Module, "DayDraw.OpenSoon." + d.Id, () => d.OpenSoon(map), false)) return true;
            return false;
        }

        /// <summary>Best quality among the active draws of a purpose on the map (0 when there is none).</summary>
        public static float QualityOf(Map map, VisitPurposeDef purpose)
        {
            if (map == null) return 0f;
            float best = 0f;
            foreach (var d in ByPurpose(purpose)) best = Math.Max(best, Safe(d, "Quality", () => d.Quality(map)));
            return Mathf.Clamp01(best);
        }

        /// <summary>A focus for a day group: weighted by <see cref="IDayDraw.Weight"/> among open draws with capacity (optionally of one purpose). Null when none.</summary>
        public static IDayDraw PickFocus(Map map, RngStream rng, VisitPurposeDef purpose = null)
        {
            if (map == null || rng == null) return null;
            var cands = new List<IDayDraw>(); var ws = new List<float>();
            foreach (var d in Active)
            {
                if (purpose != null && d.Purpose != purpose) continue;
                if (Safe(d, "Capacity", () => d.Capacity(map)) <= 0f) continue;
                float w = Safe(d, "Weight", () => d.Weight(map));
                if (w <= 0f) continue;
                cands.Add(d); ws.Add(w);
            }
            if (cands.Count == 0) return null;
            double roll = rng.NextDouble() * ws.Sum();
            for (int i = 0; i < cands.Count; i++) { roll -= ws[i]; if (roll <= 0) return cands[i]; }
            return cands[cands.Count - 1];
        }

        public static IDayDraw Find(string id) => id.NullOrEmpty() ? null : All.FirstOrDefault(d => d.Id == id);
    }
}
