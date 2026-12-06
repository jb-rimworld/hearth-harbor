// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace Hearth.Attractions
{
    /// <summary>A built attraction on a map: its core building, the comp and the def.</summary>
    public sealed class AttractionSiteRef
    {
        public Thing Core;
        public CompAttraction Comp;
        public AttractionDef Def;
        public Map Map => Core?.Map;
    }

    /// <summary>
    /// The catalogue: which attractions a map offers (traits), which are unlocked (tier/tech/research/ladder), which are built and open now,
    /// and how well an offered one fits. Everything here is cheap or cached; the page, the place worker, the activity and the tests use it.
    /// </summary>
    public static class AttractionCatalog
    {
        static List<AttractionDef> all;
        static readonly Dictionary<ThingDef, AttractionDef> byCore = new Dictionary<ThingDef, AttractionDef>();
        static readonly Dictionary<ThingDef, AttractionDef> byBuilding = new Dictionary<ThingDef, AttractionDef>();

        public static List<AttractionDef> All
        {
            get
            {
                if (all == null) Build();
                return all;
            }
        }

        public static void Build()
        {
            all = DefDatabase<AttractionDef>.AllDefsListForReading.OrderBy(d => (int)d.theme).ThenBy(d => d.order).ThenBy(d => d.defName).ToList();
            byCore.Clear(); byBuilding.Clear();
            foreach (var d in all)
            {
                if (d.Core != null) byCore[d.Core] = d;
                foreach (var b in d.buildings) if (b != null && !byBuilding.ContainsKey(b)) byBuilding[b] = d;
            }
        }

        public static AttractionDef OfCore(ThingDef core) => core != null && byCore.TryGetValue(core, out var d) ? d : null;
        /// <summary>The attraction a building (core or add-on) belongs to.</summary>
        public static AttractionDef OfBuilding(ThingDef b) { if (all == null) Build(); return b != null && byBuilding.TryGetValue(b, out var d) ? d : null; }

        // ---- offered (map fit) ----------------------------------------------------------------------------------------------------------

        static bool OfferedRaw(AttractionDef d, Map map)
        {
            if (d == null || map == null) return false;
            for (int i = 0; i < d.notWhen.Count; i++) if (MapTraits.Has(map, d.notWhen[i])) return false;
            for (int i = 0; i < d.offeredWhen.Count; i++) if (!MapTraits.Has(map, d.offeredWhen[i])) return false;
            if (d.offeredWhenAny.Count > 0)
            {
                bool any = false;
                for (int i = 0; i < d.offeredWhenAny.Count && !any; i++) any = MapTraits.Has(map, d.offeredWhenAny[i]);
                if (!any) return false;
            }
            return true;
        }

        /// <summary>The map has what this attraction needs (traits) and no better variant replaces it.</summary>
        public static bool IsOffered(AttractionDef d, Map map)
        {
            if (!OfferedRaw(d, map)) return false;
            for (int i = 0; i < d.hiddenWhenOffered.Count; i++) { var o = d.hiddenWhenOffered[i]; if (o != null && o != d && OfferedRaw(o, map)) return false; }
            return true;
        }

        /// <summary>The traits that make this attraction fit, with their evidence ("Coast: 412 ocean cells").</summary>
        public static IEnumerable<(MapTraitDef trait, TraitResult r)> Reasons(AttractionDef d, Map map)
        {
            foreach (var t in d.offeredWhen) { var r = MapTraits.Result(map, t); if (r.Holds) yield return (t, r); }
            foreach (var t in d.offeredWhenAny) { var r = MapTraits.Result(map, t); if (r.Holds) { yield return (t, r); yield break; } }
        }

        /// <summary>0..~2: how well an offered attraction fits (trait strength, interest), for the "fits your map" list.</summary>
        public static float Fit(AttractionDef d, Map map)
        {
            if (!IsOffered(d, map)) return 0f;
            float s = 0f; int n = 0;
            foreach (var (t, r) in Reasons(d, map)) { s += r.Strength; n++; }
            float traits = n == 0 ? 0.3f : s / n + 0.15f * (n - 1);   // the general pool sits below specific fits
            return traits + 0.4f * d.desire + d.dayTripWeight * 0.1f;
        }

        // ---- unlocked -------------------------------------------------------------------------------------------------------------------

        /// <summary>Null when the colony may build it, else the reason (tech level, tier, research, ladder step). Same in every unlock mode
        /// except for what the tier means (PLAN §6.2).</summary>
        public static string Why(AttractionDef d, Map map = null)
        {
            if (d == null) return "?";
            if (!ColonyTech.Allows(d.techLevel)) return Unlocks.NeedsTech(d.techLevel);
            if (d.TierIndex == 0) return Unlocks.Why("attrTier:A", map);
            var core = d.Core; if (core == null) return "HH.Attr.NoBuilding".TranslateOr("no building");
            var why = Unlocks.Why(core, map);
            if (why != null) return why;
            // Guests mode without a ladder answer for the core (prerequisites removed by a patch): the tier key decides
            return Unlocks.Why("attrTier:" + d.TierLetter, map);
        }

        public static bool Unlocked(AttractionDef d, Map map = null) => Why(d, map) == null;

        /// <summary>Shown in the architect menu / on the page: fits the map (or "show all" is on) and unlocked.</summary>
        public static bool ShowInArchitect(AttractionDef d, Map map) => d != null && (AttrSettings.B(AttrSettings.ShowAll) || IsOffered(d, map)) && Unlocked(d, map);

        // ---- built sites ----------------------------------------------------------------------------------------------------------------

        static readonly Dictionary<int, (int tick, List<AttractionSiteRef> list)> sitesCache = new Dictionary<int, (int, List<AttractionSiteRef>)>();

        public static void ClearCache() { sitesCache.Clear(); }

        /// <summary>Built attraction cores on the map (cached for 250 ticks; a new or destroyed core clears it through the comp).</summary>
        public static List<AttractionSiteRef> Sites(Map map)
        {
            if (map == null) return new List<AttractionSiteRef>();
            int now = Find.TickManager.TicksGame;
            if (sitesCache.TryGetValue(map.uniqueID, out var c) && now - c.tick < 250 && now >= c.tick) return c.list;
            var list = new List<AttractionSiteRef>();
            foreach (var d in All)
            {
                if (d.Core == null) continue;
                foreach (var t in map.listerThings.ThingsOfDef(d.Core))
                {
                    if (t.Faction != Faction.OfPlayer || !t.Spawned) continue;
                    var comp = t.TryGetComp<CompAttraction>(); if (comp == null) continue;
                    list.Add(new AttractionSiteRef { Core = t, Comp = comp, Def = d });
                }
            }
            sitesCache[map.uniqueID] = (now, list);
            return list;
        }

        public static IEnumerable<AttractionSiteRef> SitesOf(AttractionDef d, Map map) { foreach (var s in Sites(map)) if (s.Def == d) yield return s; }

        // ---- open now -------------------------------------------------------------------------------------------------------------------

        static readonly StringBuilder sb = new StringBuilder();

        /// <summary>The weather/season/hour rules of the def (and the building's own hours). Reason is the player text when closed.</summary>
        public static bool OpenNow(AttractionSiteRef s, out string reason) => OpenNow(s, out reason, false);

        /// <summary>As <see cref="OpenNow(AttractionSiteRef, out string)"/>; <paramref name="ignoreHours"/> skips the opening hours (the day-trip strength: hours are its own question).</summary>
        public static bool OpenNow(AttractionSiteRef s, out string reason, bool ignoreHours)
        {
            reason = null;
            var map = s?.Map; if (map == null) { reason = "-"; return false; }
            var d = s.Def; var comp = s.Comp; var o = d.openWhen;
            if (!Modules.On(ModuleId.Attractions)) { reason = "HH.Attr.Closed.Module".TranslateOr("module off"); return false; }
            if (!ignoreHours && comp != null && !comp.IsOpenHour(GenLocalDate.HourOfDay(map))) { reason = "HH.Attr.Closed.Hours".TranslateOr("outside opening hours ({0})", comp.HoursText); return false; }
            if (comp != null && !comp.SiteOk) { reason = comp.SiteProblem; return false; }
            if (AttrSettings.B(AttrSettings.WeatherMatters))
            {
                float temp = map.mapTemperature.OutdoorTemp;
                if (temp < o.minOutdoorTemp) { reason = "HH.Attr.Closed.Cold".TranslateOr("too cold ({0} < {1})", temp.ToStringTemperature("F0"), o.minOutdoorTemp.ToStringTemperature("F0")); return false; }
                if (temp > o.maxOutdoorTemp) { reason = "HH.Attr.Closed.Hot".TranslateOr("too hot ({0} > {1})", temp.ToStringTemperature("F0"), o.maxOutdoorTemp.ToStringTemperature("F0")); return false; }
                if (o.noRain)
                {
                    sb.Length = 0;
                    if (!JoyUtility.EnjoyableOutsideNow(map, sb)) { reason = "HH.Attr.Closed.Weather".TranslateOr("bad weather ({0})", sb.ToString()); return false; }
                }
                if (o.daylightOnly && map.skyManager.CurSkyGlow < 0.45f) { reason = "HH.Attr.Closed.Dark".TranslateOr("only by daylight"); return false; }
                if (o.nightOnly && map.skyManager.CurSkyGlow > 0.4f) { reason = "HH.Attr.Closed.Night".TranslateOr("only at night"); return false; }
                if (o.needsTrait != null)
                    foreach (var t in o.needsTrait) if (t != null && !MapTraits.Has(map, t)) { reason = "HH.Attr.Closed.Trait".TranslateOr("needs {0} right now", t.label); return false; }
            }
            if (d.staff != null && d.staff.required && (comp == null || !comp.StaffOnDuty)) { reason = "HH.Attr.Closed.Staff".TranslateOr("no {0} on duty", d.staff.label); return false; }
            return true;
        }

        public static bool OpenNow(AttractionSiteRef s) => OpenNow(s, out _);

        /// <summary>Still open in about 30 minutes (the day-trip planner's "open soon").</summary>
        public static bool OpenSoon(AttractionSiteRef s)
        {
            if (!OpenNow(s)) return false;
            var map = s.Map; int h = GenLocalDate.HourOfDay(map);
            return s.Comp == null || s.Comp.IsOpenHour((h + 1) % 24);
        }

        // ---- money ----------------------------------------------------------------------------------------------------------------------

        /// <summary>The price of one visit (or one hour) at this site, with settings, the building's factor and staff on duty.</summary>
        public static Money Price(AttractionSiteRef s)
        {
            var d = s.Def;
            if (d.price.per == PricePer.Free || d.price.silver <= 0) return Money.Zero;
            float f = AttrSettings.F(AttrSettings.PriceFactor) * (s.Comp?.priceFactor ?? 1f);
            if (d.staff != null && s.Comp != null && s.Comp.StaffOnDuty) f *= 1f + d.staff.priceBonus;
            return Money.FromSilver(d.price.silver) * f;
        }

        /// <summary>The price of a whole visit (hourly prices × the visit's average length).</summary>
        public static Money VisitPrice(AttractionSiteRef s)
        {
            var p = Price(s);
            if (s.Def.price.per == PricePer.Hour) p = p * Mathf.Max(0.25f, s.Def.visit.ticks.Average / 2500f);
            return p;
        }

        // ---- capacity -------------------------------------------------------------------------------------------------------------------

        public static int Capacity(AttractionDef d) => Math.Max(1, d.visit.capacity);

        public static bool HasRoom(AttractionSiteRef s, Pawn p) => s.Core != null && s.Core.Spawned && s.Map.reservationManager.CanReserve(p, s.Core, Capacity(s.Def));

        public static int Visitors(AttractionSiteRef s) => s.Comp?.VisitorCount ?? 0;
    }
}
