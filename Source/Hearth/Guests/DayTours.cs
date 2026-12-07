// SPDX-License-Identifier: MIT
// 1.4.0 day tourists (PLAN §1.3 / §6.3, scout S2): a per-purpose rate model fed by IDayDraw (venues, attractions, the arcade), wrap-aware opening windows,
// the purpose stake, focus bookkeeping and the quiet notices. The scheduler, the arrival, the registry and the report read this file.
using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Hearth.Guests
{
    public enum DayArrivalNotice { Off = 0, Special = 1, All = 2 }
    public enum DayReportMode { Digest = 0, Message = 1, Letter = 2, Off = 3 }

    /// <summary>Settings of the day tourists (key prefix "inn.day", category "Day tourists" on the Inn page).</summary>
    public static class DaySettings
    {
        public const string Rate = "inn.dayRate", StayMin = "inn.dayStayMinHours", StayMax = "inn.dayStayMaxHours", LeaveWhenDone = "inn.dayLeaveWhenDone",
            PurposeBoost = "inn.dayPurposeBoost", RenownShare = "inn.dayRenownShare", RenownPerDayCap = "inn.dayRenownPerDayCap",
            ArrivalNotice = "inn.dayArrivalNotice", ReportMode = "inn.dayReportMode", CheckIn = "inn.dayCheckIn", WeightPrefix = "inn.dayWeight.";
        /// <summary>The purposes that get their own share setting (new purposes of other mods count 1). "City" (a day in town: park, taxi) has a def but no draw yet, so nobody can come for it and it has no
        /// share slider; a stored key of an older build is ignored and <see cref="PurposeShare"/> answers 1. Add it back together with a draw.</summary>
        public static readonly string[] PurposeNames = { "Casino", "Dine", "Shop", "Spa", "Culture", "Outdoors", "Arcade" };
        const ModuleId M = ModuleId.Inn;
        const string Cat = "Day tourists";

        public static void Register()
        {
            HSettings.Float(M, Cat, Rate, 1f, 0f, 5f, "Day tourist rate",
                "Multiplier on how often day tourists come for your casinos, restaurants, shops, spas and attractions. 0 stops them. Your pace comes on top.",
                hardMin: 0f, hardMax: 20f, tiers: new[] { 3f, 1.4f, 1.2f, 1f, 0.9f, 0.8f, 0.6f });
            HSettings.Int(M, Cat, StayMin, 2, 1, 12, "Day tourists stay at least (hours)", "No day group stays shorter than this, whatever its purpose says.", nerd: true, hardMin: 1, hardMax: 24);
            HSettings.Int(M, Cat, StayMax, 6, 1, 24, "Day tourists stay at most (hours)", "No day group stays longer than this, whatever its purpose says.", nerd: true, hardMin: 1, hardMax: 48);
            HSettings.Bool(M, Cat, LeaveWhenDone, true, "Leave when done",
                "A day group goes home a few hours after it did what it came for (or when its money is spent), after at most one more stop on the way.");
            HSettings.Float(M, Cat, PurposeBoost, 4f, 1f, 10f, "Focus boost",
                "How strongly the exact attraction or venue a group came for beats the other activities of the same purpose.", nerd: true, hardMin: 1f, hardMax: 100f);
            HSettings.Percent(M, Cat, RenownShare, 0.35f, 0f, 1f, "Renown from day groups",
                "Day groups change your renown by this share of what an overnight group would. Keeps more tourists from raising renown, and with it more tourists, without end.", nerd: true);
            HSettings.Float(M, Cat, RenownPerDayCap, 2f, 0f, 20f, "Most renown per day from day groups",
                "Day groups together can raise your renown by at most this much per day.", nerd: true, hardMin: 0f, hardMax: 100f);
            HSettings.Enum(M, Cat, ArrivalNotice, DayArrivalNotice.Special, "Day tourist arrivals",
                "Whether a day group announces itself: never, only special groups (VIPs, large parties), or every group. The very first day tourist always gets one letter.");
            HSettings.Enum(M, Cat, ReportMode, DayReportMode.Digest, "Day tourist reports",
                "How day groups are reported: one summary message per day (default), a message each, a letter each, or not at all. Rich guests, scandals and critics still get a letter.");
            HSettings.Bool(M, Cat, CheckIn, false, "Day tourists use the front desk", "Day tourists go straight to their venue. Switch on to make them check in at the front desk first.", nerd: true);
            foreach (var n in PurposeNames)
                HSettings.Float(M, Cat, WeightPrefix + n, 1f, 0f, 5f, "Share of day tourists: " + n.ToLowerInvariant(),
                    "How strongly the " + n.ToLowerInvariant() + " purpose draws day tourists compared with the others. 0 = nobody comes for it.", nerd: true, hardMin: 0f, hardMax: 100f);
        }

        public static float PurposeShare(VisitPurposeDef p)
        {
            if (p == null) return 1f;
            string n = p.defName.StartsWith("HH_Purpose_") ? p.defName.Substring("HH_Purpose_".Length) : p.defName;
            var s = HSettings.Find(WeightPrefix + n);
            return s == null ? 1f : HSettings.Get(s);
        }
    }

    /// <summary>The pure numbers of the day-tourist model (no game references).</summary>
    public static class DayTourMath
    {
        /// <summary>Saturation of the appeal of one purpose: A = 1 - exp(-K * sum of the draws' strength).</summary>
        public const float K = 1.0f;
        /// <summary>A purpose group is only planned when its focus stays open this long after the expected arrival (PLAN §6.3).</summary>
        public const float MinOpenHours = 3.5f;
        /// <summary>A group that really arrives needs this much time left (the planned arrival may have moved a little).</summary>
        public const float MinOpenAtArrival = 2.5f;

        public static float Appeal(float sumStrength) => sumStrength <= 0f ? 0f : 1f - (float)Math.Exp(-K * sumStrength);

        /// <summary>How far the news travels: 0 → 0.8, 25 → 0.95, 50 → 1.2, 75 → 1.7, 100 → 2.4 (day tourists come from the neighbourhood, so it climbs steeper than the night curve).</summary>
        public static float Reach(float renown)
        {
            float[] x = { 0, 25, 50, 75, 100 }, y = { 0.8f, 0.95f, 1.2f, 1.7f, 2.4f };
            renown = Mathf.Clamp(renown, 0f, 100f);
            for (int i = 0; i < 4; i++) if (renown <= x[i + 1]) return Mathf.Lerp(y[i], y[i + 1], (renown - x[i]) / (x[i + 1] - x[i]));
            return y[4];
        }

        /// <summary>The longest run of open hours of a 24-bit mask (bit h = open during hour h), wrap-aware: hi may exceed 24 (a casino 18-04 is 18..28).
        /// A mask that is open all day gives the daytime 8..22; an empty mask gives false.</summary>
        public static bool LongestRun(int mask, out int lo, out int hi)
        {
            lo = hi = 0;
            mask &= 0xFFFFFF;
            if (mask == 0) return false;
            if (mask == 0xFFFFFF) { lo = 8; hi = 22; return true; }
            int bestLen = 0;
            for (int h = 0; h < 24; h++)
            {
                bool open = (mask >> h & 1) != 0, prev = (mask >> ((h + 23) % 24) & 1) != 0;
                if (!open || prev) continue;
                int len = 0;
                while (len < 24 && (mask >> ((h + len) % 24) & 1) != 0) len++;
                if (len > bestLen) { bestLen = len; lo = h; hi = h + len; }
            }
            return bestLen > 0;
        }

        /// <summary>Hours left until the run [lo, hi) ends at hour-of-day <paramref name="hourNow"/>; 0 when the run is not open then.</summary>
        public static float HoursLeft(float lo, float hi, float hourNow)
        {
            if (hourNow < lo && hourNow + 24f < hi) hourNow += 24f;
            return hourNow >= lo && hourNow < hi ? hi - hourNow : 0f;
        }

        /// <summary>Hours to add to <paramref name="hourAt"/> so the arrival lies inside [lo, hi - minOpen]: 0 when it already does, else the start of the next such window plus
        /// <paramref name="frac"/> of its length. False when the run is shorter than the minimum.</summary>
        public static bool AlignDelta(float hourAt, float lo, float hi, float minOpen, float frac, out float delta)
        {
            delta = 0f;
            float latest = hi - minOpen;
            if (latest < lo) return false;
            if ((hourAt >= lo && hourAt <= latest) || (hourAt + 24f >= lo && hourAt + 24f <= latest)) return true;
            float target = (hourAt < lo ? 0f : 24f) + lo + (latest - lo) * Mathf.Clamp01(frac);
            delta = target - hourAt;
            return true;
        }

        /// <summary>Stay of a group in hours: the purpose's range clamped to the settings, shortened to what the focus has left open (less a quarter hour), at least one hour.</summary>
        public static float StayHours(float purposeMin, float purposeMax, float settingMin, float settingMax, float u01, float hoursLeft)
        {
            float lo = Mathf.Clamp(purposeMin, settingMin, Math.Max(settingMin, settingMax));
            float hi = Mathf.Clamp(purposeMax, lo, Math.Max(lo, settingMax));
            float h = lo + (hi - lo) * Mathf.Clamp01(u01);
            return Math.Max(1f, Math.Min(h, hoursLeft - 0.25f));
        }
    }

    // ============================================================================================ extra optional draw interfaces (additive)

    /// <summary>Optional on an <see cref="IDayDraw"/>: how much the draw adds to its purpose's appeal (one good venue or attraction = 1, may be more). Without it the model uses
    /// <c>Quality(map)</c> when <c>Capacity(map)</c> is above 0.</summary>
    public interface IDayDrawStrength { float Strength(Map map); }

    /// <summary>Optional on an <see cref="IDayDraw"/>: the hours it is open (wrap-aware: close may exceed 24). Without it the model assumes daylight, 8 to 20.</summary>
    public interface IDayDrawHours { bool Hours(Map map, out float open, out float close); }

    /// <summary>Optional on an <see cref="IDayDraw"/>: where a group arriving for it heads first (a cell near the attraction or venue).</summary>
    public interface IDayDrawSpot { bool Spot(Map map, out IntVec3 cell); }

    /// <summary>Optional on an <see cref="IDayDraw"/>: the activities (<see cref="IGuestActivity.Id"/>) a group does there; the exact focus gets the purpose boost on those (an attraction's id is its activity id).</summary>
    public interface IDayDrawActivities { bool ServesActivity(string activityId); }

    // ============================================================================================ venue draws

    /// <summary>One draw per venue type that serves a purpose; its strength is the sum over the ready venues of that type on the map.</summary>
    public sealed class VenueDayDraw : IDayDraw, IDayDrawActivities, IDayDrawStrength, IDayDrawHours, IDayDrawSpot
    {
        public readonly VenueTypeDef Type;
        public VenueDayDraw(VenueTypeDef t) { Type = t; }

        /// <summary>The activities the guests of this venue type do there (focus boost). A type of another mod that is not listed counts for every activity of its purpose.</summary>
        public bool ServesActivity(string activityId)
        {
            string[] ids;
            switch (Type.defName)
            {
                case "HH_Venue_Casino": ids = new[] { "casino.*" }; break;
                case "HH_Venue_Spa": ids = new[] { "wellness.*" }; break;
                case "HH_Venue_Shop": ids = new[] { "venues.shop", "venues.vending" }; break;
                case "HH_Venue_Tavern": ids = new[] { "venues.drink", "kitchen.eat" }; break;
                case "HH_Venue_Restaurant": ids = new[] { "kitchen.eat" }; break;
                case "HH_Venue_Cinema": ids = new[] { "city.cinema" }; break;
                case "HH_Venue_Gallery": ids = new[] { "city.gallery" }; break;
                case "HH_Venue_Salon": ids = new[] { "city.salon" }; break;
                case "HH_Venue_Chapel": ids = new[] { "dlc.pray" }; break;
                default: return Purpose != null && Purpose.Serves(activityId);
            }
            foreach (var a in ids)
                if (a.EndsWith("*") ? activityId.StartsWith(a.Substring(0, a.Length - 1), StringComparison.Ordinal) : a == activityId) return true;
            return false;
        }
        public const string Prefix = "venue:";
        public string Id => Prefix + Type.defName;
        public ModuleId Module => Type.module;
        public VisitPurposeDef Purpose => Type.purpose;

        /// <summary>The chapel is a day-tourist draw only where somebody can pray in it (Ideology); other types do not need a check.</summary>
        bool HasActivity()
        {
            if (!Type.defName.Contains("Chapel")) return true;
            for (int i = 0; i < GuestActivities.All.Count; i++) if (GuestActivities.All[i].Id == "dlc.pray" && Modules.On(GuestActivities.All[i].Module)) return true;
            return false;
        }

        public IEnumerable<Venue> Ready(Map map)
        {
            if (map == null || !HasActivity()) yield break;
            var all = Venues.All(map);
            for (int i = 0; i < all.Count; i++) if (all[i].Type == Type && Venues.IsReady(all[i])) yield return all[i];
        }

        /// <summary>q_v = open share of the day (hours open / 8, at most 1) × 0.3 when it needs somebody on duty now and nobody is there × quality.</summary>
        public static float VenueStrength(Venue v)
        {
            var c = v.Comp; if (c == null) return 0f;
            int hours = 0;
            if (c.alwaysOpen || c.openHour == c.closeHour) hours = 24; else for (int h = 0; h < 24; h++) if (c.IsOpenAt(h)) hours++;
            float open = Mathf.Clamp01(hours / 8f);
            float staff = v.IsOpenNow && Venues.NeedsStaff(v) && !Venues.IsStaffed(v) ? 0.3f : 1f;
            return open * staff * Quality(v);
        }

        /// <summary>0.3 .. 1.4 by what the room offers: games and a croupier for a casino, facilities for a spa; 1 for the rest.</summary>
        static float Quality(Venue v)
        {
            var map = v.Map; if (map == null) return 1f;
            try
            {
                string n = v.Type.defName;
                if (n == "HH_Venue_Casino" && Modules.On(ModuleId.Casino))
                {
                    int devices = 0;
                    foreach (var d in Hearth.Casino.CasinoBank.AllDevices(map)) if (d.parent != null && v.Room != null && d.parent.GetRoom() == v.Room && d.GuestUsable(out _)) devices++;
                    return devices == 0 ? 0.3f : Mathf.Clamp(0.6f + 0.15f * Math.Min(5, devices), 0.6f, 1.4f);
                }
                if (n == "HH_Venue_Spa" && Modules.On(ModuleId.Wellness))
                {
                    int fac = 0;
                    foreach (var def in new[] { Hearth.Wellness.WellnessDefOf.HH_HotTub, Hearth.Wellness.WellnessDefOf.HH_Sauna, Hearth.Wellness.WellnessDefOf.HH_MassageTable })
                        if (def != null) foreach (var t in map.listerThings.ThingsOfDef(def)) if (v.Room != null && t.GetRoom() == v.Room) fac++;
                    return fac == 0 ? 0.3f : Mathf.Clamp(0.6f + 0.25f * Math.Min(4, fac), 0.6f, 1.4f);
                }
            }
            catch (Exception e) { HLog.Once("daytour.quality." + v.Type.defName, LogLevel.Warn, "Inn", "Venue quality failed: " + e.Message); }
            return 1f;
        }

        public float Strength(Map map) { float s = 0f; foreach (var v in Ready(map)) s += VenueStrength(v); return s; }
        public float Quality(Map map) { float b = 0f; foreach (var v in Ready(map)) b = Math.Max(b, VenueStrength(v)); return Mathf.Clamp01(b); }
        public float Capacity(Map map) { int n = 0; foreach (var v in Ready(map)) if (VenueStrength(v) > 0f) n++; return Math.Min(0.6f, 0.3f * n); }
        public float Weight(Map map) => Strength(map);

        public bool OpenSoon(Map map)
        {
            int h = GenLocalDate.HourOfDay(map), h2 = (int)(GenLocalDate.HourFloat(map) + 0.5f) % 24;
            foreach (var v in Ready(map)) { var c = v.Comp; if (c != null && (c.alwaysOpen || (c.IsOpenAt(h) && c.IsOpenAt(h2)))) return true; }
            return false;
        }

        public bool Hours(Map map, out float open, out float close)
        {
            open = close = 0f;
            int mask = 0;
            foreach (var v in Ready(map))
            {
                var c = v.Comp; if (c == null) continue;
                if (c.alwaysOpen || c.openHour == c.closeHour) mask |= 0xFFFFFF;
                else for (int h = 0; h < 24; h++) if (c.IsOpenAt(h)) mask |= 1 << h;
            }
            if (!DayTourMath.LongestRun(mask, out int lo, out int hi)) return false;
            open = lo; close = hi; return true;
        }

        public bool Spot(Map map, out IntVec3 cell)
        {
            cell = IntVec3.Invalid;
            foreach (var v in Ready(map)) if (v.Sign != null && v.Sign.Spawned) { cell = v.Sign.Position; return true; }
            return false;
        }
    }

    // ============================================================================================ the model

    /// <summary>One purpose on one map: what the draws add up to and the resulting appeal.</summary>
    public sealed class PurposeState
    {
        public VisitPurposeDef Purpose;
        public float Sum, Appeal, Score;
        public int Draws;
    }

    /// <summary>A group's reason, chosen at planning: the purpose, the focus draw and the hours it is open.</summary>
    public sealed class DayChoice
    {
        public VisitPurposeDef Purpose;
        public IDayDraw Draw;
        public float Lo, Hi;
        public string Focus => Draw?.Id;
    }

    public static class DayModel
    {
        /// <summary>Calibration (owner's order, 06.12.): at renown 10 Busy gives about 1.3 / 2.2 / 3.0 groups a day with one / two / three venues of different purposes (1.3.1: 0.28 / 0.55 / 0.55), Standard x0.7, Relaxed x0.45. Shape: K, base (DayBaseRatePerDay 2.2) and a soft saturation in Rate.</summary>
        public const float Base = 1.0f;

        static readonly Dictionary<int, (int tick, List<PurposeState> states)> cache = new Dictionary<int, (int, List<PurposeState>)>();
        const int CacheTicks = 250;

        static DayModel() { HearthGame.OnGameInit += () => cache.Clear(); }

        public static void Invalidate(Map map) { if (map != null) cache.Remove(map.uniqueID); else cache.Clear(); }

        static float Safe(IDayDraw d, string what, Func<float> f)
        {
            float v = Guard.Run(d.Module, "DayDraw." + what + "." + d.Id, f, 0f);
            return float.IsNaN(v) || float.IsInfinity(v) || v < 0f ? 0f : v;
        }

        public static float StrengthOf(IDayDraw d, Map map)
        {
            if (d is IDayDrawStrength s) return Safe(d, "Strength", () => s.Strength(map));
            return Safe(d, "Capacity", () => d.Capacity(map)) > 0f ? Safe(d, "Quality", () => d.Quality(map)) : 0f;
        }

        /// <summary>The opening run of a draw (wrap-aware); daylight 8..20 when it does not say.</summary>
        public static bool Window(IDayDraw d, Map map, out float lo, out float hi)
        {
            lo = 8f; hi = 20f;
            if (d is IDayDrawHours h)
            {
                float a = 0f, b = 0f; bool ok = Guard.Run(d.Module, "DayDraw.Hours." + d.Id, () => h.Hours(map, out a, out b), false);
                if (!ok) return false;
                lo = a; hi = b; return true;
            }
            return true;
        }

        public static float HoursLeft(IDayDraw d, Map map)
        {
            if (!Window(d, map, out float lo, out float hi)) return 0f;
            return DayTourMath.HoursLeft(lo, hi, GenLocalDate.HourFloat(map));
        }

        /// <summary>Purposes of the map with what their draws add up to (cached for 250 ticks).</summary>
        public static List<PurposeState> States(Map map)
        {
            if (map == null) return new List<PurposeState>();
            int now = Find.TickManager.TicksGame;
            if (cache.TryGetValue(map.uniqueID, out var c) && now >= c.tick && now - c.tick < CacheTicks) return c.states;
            var by = new Dictionary<VisitPurposeDef, PurposeState>();
            foreach (var d in DayDraws.Active)
            {
                var p = d.Purpose; if (p == null || !Modules.On(p.module)) continue;
                float s = StrengthOf(d, map);
                if (s <= 0f) continue;
                if (!by.TryGetValue(p, out var st)) by[p] = st = new PurposeState { Purpose = p };
                st.Sum += s; st.Draws++;
            }
            var list = new List<PurposeState>(by.Values);
            foreach (var st in list)
            {
                st.Appeal = DayTourMath.Appeal(st.Sum);
                st.Score = Math.Max(0f, st.Purpose.baseWeight) * DaySettings.PurposeShare(st.Purpose) * st.Appeal;
            }
            list.Sort((a, b) => string.CompareOrdinal(a.Purpose.defName, b.Purpose.defName));
            cache[map.uniqueID] = (now, list);
            return list;
        }

        /// <summary>Σ w_p·A_p of the map: how many purposes are worth a trip and how worth.</summary>
        public static float Flow(Map map) { float f = 0f; foreach (var s in States(map)) f += s.Score; return f; }

        /// <summary>At least one purpose has a draw that can take visitors (a venue without a purpose, such as a lounge, does not count: nothing is forced).</summary>
        public static bool AnyAvailable(Map map) { foreach (var s in States(map)) if (s.Score > 0f) return true; return false; }

        public static bool Serves(VisitPurposeDef p, Map map) { foreach (var s in States(map)) if (s.Purpose == p) return true; return false; }

        /// <summary>Day groups per day on the map at this renown: base × reach × Σ w·A × inn.dayRate × arrival rate × storyteller (the pace is applied by the scheduler).</summary>
        public static float Rate(Map map)
        {
            float renown = GuestRegistry.Instance?.Renown ?? GuestRegistry.StartRenown;
            float flow = Flow(map);
            if (flow <= 0f) return 0f;
            flow /= 1f + 0.14f * flow;   // soft saturation: the third purpose adds less than the first (flood guard besides dayMaxPresent)
            return MapComponent_HH_GuestScheduler.DayBaseRatePerDay * flow * DayTourMath.Reach(renown) * HSettings.Get(DaySettings.Rate)
                * HSettings.Get(InnSettings.ArrivalRate) * StorytellerHints.GuestArrivalFactor;
        }

        /// <summary>Day visitors of this purpose on the map right now.</summary>
        public static int Present(Map map, VisitPurposeDef p)
        {
            int n = 0; var reg = GuestRegistry.Instance;
            if (reg != null) foreach (var r in reg.OnMap(map)) if (r.Kind == StayKind.DayVisitor && r.Purpose == p && !r.Settled && r.Pawn != null && r.Pawn.Spawned) n++;
            return n;
        }

        /// <summary>The draws of a purpose that stay open long enough after an arrival at the given moment (<paramref name="minOpen"/> hours), with their opening run.</summary>
        public static List<DayChoice> Eligible(Map map, VisitPurposeDef p, float minOpen)
        {
            var res = new List<DayChoice>();
            foreach (var d in DayDraws.ByPurpose(p))
            {
                if (StrengthOf(d, map) <= 0f) continue;
                if (!Window(d, map, out float lo, out float hi)) continue;
                if (hi - minOpen < lo) continue;
                res.Add(new DayChoice { Purpose = p, Draw = d, Lo = lo, Hi = hi });
            }
            return res;
        }

        /// <summary>Picks the purpose (by share × appeal, less when many of its tourists are here) and then the focus draw (by strength) among those that are open long enough.</summary>
        public static DayChoice Choose(Map map, RngStream rng, VisitPurposeDef onlyPurpose = null)
        {
            var cands = new List<(PurposeState s, List<DayChoice> el, float w)>();
            foreach (var s in States(map))
            {
                if (s.Score <= 0f || (onlyPurpose != null && s.Purpose != onlyPurpose)) continue;
                var el = Eligible(map, s.Purpose, DayTourMath.MinOpenHours);
                if (el.Count == 0) continue;
                float crowd = Mathf.Clamp(1f - Present(map, s.Purpose) / (3f + 3f * s.Sum), 0.1f, 1f);
                cands.Add((s, el, s.Score * crowd));
            }
            if (cands.Count == 0) return null;
            double roll = rng.NextDouble() * cands.Sum(c => c.w);
            var pick = cands[cands.Count - 1];
            foreach (var c in cands) { roll -= c.w; if (roll <= 0) { pick = c; break; } }
            double r2 = rng.NextDouble() * pick.el.Sum(c => Math.Max(0.01f, StrengthOf(c.Draw, map)));
            foreach (var c in pick.el) { r2 -= Math.Max(0.01f, StrengthOf(c.Draw, map)); if (r2 <= 0) return c; }
            return pick.el[pick.el.Count - 1];
        }

        /// <summary>The draw of a group: its focus while that is alive (strength above 0 on this map and open with at least <paramref name="minLeft"/> hours left), else the best open
        /// draw of its purpose, else (nothing open now) the strongest one. <paramref name="minLeft"/> = float.MinValue ignores the hours (planning a later arrival).</summary>
        public static IDayDraw FocusOf(Map map, VisitPurposeDef p, string focus, float minLeft = 0.0001f)
        {
            if (!focus.NullOrEmpty())
            {
                var d = DayDraws.Find(focus);
                if (d != null && Modules.On(d.Module) && d.Purpose == p && StrengthOf(d, map) > 0f && (minLeft <= float.MinValue || HoursLeft(d, map) >= minLeft)) return d;
            }
            IDayDraw best = null, any = null; float bs = 0f, ba = 0f;
            foreach (var d in DayDraws.ByPurpose(p))
            {
                float s = StrengthOf(d, map); if (s <= 0f) continue;
                if (s > ba) { ba = s; any = d; }
                if (s > bs && (minLeft <= float.MinValue || HoursLeft(d, map) >= minLeft)) { bs = s; best = d; }
            }
            return best ?? any;
        }

        /// <summary>Can a group of this purpose arrive now: its focus (or another draw of the purpose) is open and has time left. <paramref name="why"/>: "closed" or "nothing".</summary>
        public static bool CanArrive(Map map, VisitPurposeDef p, string focus, out string why)
        {
            why = null;
            var d = FocusOf(map, p, focus, DayTourMath.MinOpenAtArrival);
            if (d == null || StrengthOf(d, map) <= 0f) { why = "closed"; return false; }
            if (HoursLeft(d, map) < DayTourMath.MinOpenAtArrival) { why = "closed"; return false; }
            return true;
        }

        public static IntVec3 SpotOf(Map map, VisitPurposeDef p, string focus)
        {
            var d = FocusOf(map, p, focus);
            if (d is IDayDrawSpot s)
            {
                IntVec3 c = IntVec3.Invalid;
                bool ok = Guard.Run(d.Module, "DayDraw.Spot." + d.Id, () => s.Spot(map, out c), false);
                if (ok && c.IsValid) return c;
            }
            return IntVec3.Invalid;
        }

        /// <summary>Ticks a purpose group stays, rolled from its purpose range and shortened to its focus' closing time.</summary>
        public static int StayTicks(Map map, VisitPurposeDef p, string focus, float roll)
        {
            var d = FocusOf(map, p, focus);
            float left = d == null ? 24f : HoursLeft(d, map);
            float h = DayTourMath.StayHours(p.stayHoursMin, p.stayHoursMax, HSettings.Get(DaySettings.StayMin), HSettings.Get(DaySettings.StayMax), roll, left);
            return (int)(h * 2500f);
        }

        /// <summary>The hours the map's venues are open, wrap-aware (legacy groups without a purpose): longest run over all venues, daytime 8..22 for an always-open one; false when there are none.</summary>
        public static bool UnionWindow(Map map, out int open, out int close)
        {
            int mask = 0;
            var all = Venues.All(map);
            for (int i = 0; i < all.Count; i++)
            {
                var c = all[i].Comp; if (c == null) continue;
                if (c.alwaysOpen || c.openHour == c.closeHour) mask |= 0xFFFFFF; else for (int h = 0; h < 24; h++) if (c.IsOpenAt(h)) mask |= 1 << h;
            }
            return DayTourMath.LongestRun(mask, out open, out close);
        }
    }

    // ============================================================================================ stake

    /// <summary>The purpose stake (S2 §3.6): a day group brings <c>budgetDays</c> of a day's money for its purpose, and at least what the purpose needs to be possible at all
    /// (the casino's smallest buy-in, the spa pass, a meal): the poor tourist of 1.3.1 could not gamble.</summary>
    public static class DayStake
    {
        public static float DaysFor(VisitPurposeDef p) => p?.budgetDays > 0f ? p.budgetDays : 0.35f;

        /// <summary>Silver the guest must bring at least, 0 = no floor.</summary>
        public static float FloorSilver(VisitPurposeDef p)
        {
            if (p == null) return 0f;
            try
            {
                switch (p.defName)
                {
                    case "HH_Purpose_Casino":
                        if (!Modules.On(ModuleId.Casino)) return 0f;
                        float share = Math.Max(0.05f, HSettings.Get(Hearth.Casino.CS.GuestShare));
                        return Mathf.Ceil((float)HSettings.GetSilver(Hearth.Casino.CS.GuestMinBuyIn).Silver / share * 1.15f);
                    case "HH_Purpose_Spa":
                        if (!Modules.On(ModuleId.Wellness)) return 0f;
                        return Mathf.Ceil((float)HSettings.GetSilver(Hearth.Wellness.WellnessSettings.PriceDayPass).Silver / 0.7f * 1.1f);
                    case "HH_Purpose_Dine": return 12f;
                    case "HH_Purpose_Culture": return 10f;
                    case "HH_Purpose_Shop": return 8f;
                }
            }
            catch (Exception e) { HLog.Once("daytour.floor", LogLevel.Warn, "Inn", "Stake floor failed: " + e.Message); }
            return 0f;
        }

        public static Money Apply(VisitPurposeDef p, Money rolled)
        {
            float floor = FloorSilver(p);
            return floor > 0f && rolled < Money.FromSilver(floor) ? Money.FromSilver(floor) : rolled;
        }
    }

    // ============================================================================================ digest

    /// <summary>What the day tourists did on one day (saved with the registry; shown in the guest overview and as the daily message).</summary>
    public sealed class DayDigest : IExposable
    {
        public int Day = -1;
        public int Groups, Guests, SkippedClosed, SkippedFull, SkippedExpensive;
        public Money Spent;
        public float Renown;
        public string Best; public long BestMicro;
        public Dictionary<string, int> ByPurpose = new Dictionary<string, int>();
        List<string> k; List<int> v;

        public void NoteGroup(GuestGroup g, int guests)
        {
            Groups++; Guests += guests; Spent += g.SpentTotal; Renown += g.RenownDelta;
            string key = g.Purpose?.defName ?? "";
            ByPurpose[key] = (ByPurpose.TryGetValue(key, out int n) ? n : 0) + 1;
            if (g.SpentTotal.Micro > BestMicro) { BestMicro = g.SpentTotal.Micro; Best = (g.Names.FirstOrDefault() ?? "?") + " (" + g.Faction?.Name + ", " + g.SpentTotal.WholeSilver + " silver)"; }
        }

        public void NoteSkipped(string kind)
        {
            if (kind == "full") SkippedFull++; else if (kind == "expensive") SkippedExpensive++; else SkippedClosed++;
        }

        public int Skipped => SkippedClosed + SkippedFull + SkippedExpensive;

        public string Summary()
        {
            var parts = new List<string>();
            foreach (var kv in ByPurpose.OrderByDescending(x => x.Value))
            {
                var def = kv.Key.NullOrEmpty() ? null : DefDatabase<VisitPurposeDef>.GetNamedSilentFail(kv.Key);
                parts.Add(kv.Value + " " + (def?.label ?? "other"));
            }
            string s = "HH.Inn.Day.Summary".TranslateOr("{0} groups ({1}), {2} guests, spent {3} silver, renown {4}")
                .Replace("{0}", Groups.ToString()).Replace("{1}", string.Join(", ", parts)).Replace("{2}", Guests.ToString())
                .Replace("{3}", Spent.WholeSilver.ToString()).Replace("{4}", Renown.ToString("+0.0;-0.0;0.0"));
            return s;
        }

        public string SkippedLine() => Skipped == 0 ? null
            : "HH.Inn.Day.Skipped".TranslateOr("skipped: {0} closed, {1} full, {2} too expensive").Replace("{0}", SkippedClosed.ToString()).Replace("{1}", SkippedFull.ToString()).Replace("{2}", SkippedExpensive.ToString());

        public void ExposeData()
        {
            Scribe_Values.Look(ref Day, "day", -1);
            Scribe_Values.Look(ref Groups, "groups"); Scribe_Values.Look(ref Guests, "guests");
            Scribe_Values.Look(ref SkippedClosed, "skClosed"); Scribe_Values.Look(ref SkippedFull, "skFull"); Scribe_Values.Look(ref SkippedExpensive, "skExpensive");
            GuestRecord.MoneyLook(ref Spent, "spent");
            Scribe_Values.Look(ref Renown, "renown");
            Scribe_Values.Look(ref Best, "best"); Scribe_Values.Look(ref BestMicro, "bestMicro");
            Scribe_Collections.Look(ref ByPurpose, "byPurpose", LookMode.Value, LookMode.Value, ref k, ref v);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && ByPurpose == null) ByPurpose = new Dictionary<string, int>();
        }
    }

    // ============================================================================================ glue

    public static class DayTours
    {
        public static void Register()
        {
            foreach (var t in DefDatabase<VenueTypeDef>.AllDefsListForReading)
                if (t.purpose != null) DayDraws.Register(new VenueDayDraw(t));
            GuestApi.FocusCompleted -= OnFocusDone;
            GuestApi.FocusCompleted += OnFocusDone;
        }

        static void OnFocusDone(Pawn p, GuestInfo info)
        {
            var r = info as GuestRecord; if (r == null || r.Purpose == null) return;
            r.Log("HH.Inn.Day.Done".TranslateOr("Did what they came for ({0}).").Replace("{0}", r.Purpose.label), 2);
        }

        /// <summary>The weight multiplier of an activity for a guest with a purpose (1 for everyone else): before the focus is done only the purpose's activities count (the exact focus
        /// stronger), afterwards everything once, then nothing more.</summary>
        public static float PurposeFactor(IGuestActivity a, GuestInfo info)
        {
            var p = info.Purpose;
            if (p == null || info.Kind != StayKind.DayVisitor) return 1f;
            bool serves = p.Serves(a.Id) || (a is IPurposeActivity pa && pa.Purpose == p);
            var rec = info as GuestRecord;
            if (!info.FocusIsDone)
            {
                if (serves) return IsFocusActivity(info.Focus, a) ? HSettings.Get(DaySettings.PurposeBoost) : 1f;
                return rec != null && rec.Shady ? 0.4f : 0f;
            }
            if (serves) return 0.5f;
            if (rec != null && rec.SecondaryDone) return 0f;
            return info.Budget >= Money.FromSilver(3) ? 1f : 0f;
        }

        /// <summary>True when the activity is what the focus draw offers: an attraction's id is the activity id, a venue draw says which activities its venue type serves.</summary>
        public static bool IsFocusActivity(string focus, IGuestActivity a)
        {
            if (focus.NullOrEmpty() || a == null) return false;
            if (focus == a.Id) return true;
            return DayDraws.Find(focus) is IDayDrawActivities m && m.ServesActivity(a.Id);
        }

        /// <summary>The "Day tourists" section of the guest overview: today and yesterday with the skipped counts.</summary>
        public static IEnumerable<string> OverviewLines(GuestRegistry reg)
        {
            var t = reg.DigestToday; var y = reg.DigestYesterday;
            if ((t == null || t.Groups + t.Skipped == 0) && (y == null || y.Groups + y.Skipped == 0)) yield break;
            string head = "HH.Inn.Day.Section".TranslateOr("Day tourists");
            if (t != null && t.Groups + t.Skipped > 0)
            {
                yield return head + " (" + "HH.Inn.Day.Today".TranslateOr("today") + "): " + t.Summary() + (t.SkippedLine() != null ? " · " + t.SkippedLine() : "");
                head = "HH.Inn.Day.Section".TranslateOr("Day tourists");
            }
            if (y != null && y.Groups + y.Skipped > 0)
                yield return head + " (" + "HH.Inn.Day.Yesterday".TranslateOr("yesterday") + "): " + y.Summary() + (y.SkippedLine() != null ? " · " + y.SkippedLine() : "");
        }

        // ---------------------------------------------------------------------------- notices
        /// <summary>Day groups announce themselves quietly (PLAN §6.3): one letter for the first one ever, afterwards a message only for special groups (or for all, by setting).</summary>
        public static void AnnounceDay(Map map, GuestGroup g, List<Pawn> pawns, string text)
        {
            var reg = GuestRegistry.Instance; if (reg == null) return;
            if (!reg.DayTourLetterSent)
            {
                reg.DayTourLetterSent = true;
                string focus = g.Purpose != null ? g.Purpose.label : "";
                string body = "HH.Inn.Day.FirstLetter".TranslateOr("Your first day tourists have arrived: {0} from {1}. They came only for {2} and will go home within a few hours. Day tourists come for your open venues and attractions; the more and the better they are, the more of them come. You will not be told about every group: one summary message a day tells you how it went. Close or open a venue to steer who comes.")
                    .Replace("{0}", pawns.Count == 1 ? pawns[0].LabelShort : pawns.Count + " guests").Replace("{1}", g.Faction?.Name ?? "?").Replace("{2}", focus);
                Find.LetterStack.ReceiveLetter("HH.Inn.Day.FirstLetterLabel".TranslateOr("Day tourists"), body, LetterDefOf.PositiveEvent, new LookTargets(pawns));
                return;
            }
            var mode = HSettings.GetEnum<DayArrivalNotice>(DaySettings.ArrivalNotice);
            if (mode == DayArrivalNotice.Off) return;
            if (mode == DayArrivalNotice.All || IsSpecial(reg, g)) Messages.Message(text, new LookTargets(pawns), MessageTypeDefOf.NeutralEvent, false);
        }

        /// <summary>VIPs (wealth 60+), titled guests and parties of five or more.</summary>
        public static bool IsSpecial(GuestRegistry reg, GuestGroup g)
        {
            int n = 0;
            foreach (var r in reg.Members(g))
            {
                n++;
                if (r.Vip || (r.Pawn?.royalty != null && r.Pawn.royalty.AllTitlesForReading.Count > 0)) return true;
            }
            return n >= 5;
        }

        /// <summary>A letter for a leaving day group only for the outliers: rich guests, a scandal (a bad stay), a critic (renown loss of 1 or more) or a big goodwill gain.</summary>
        public static bool LetterWorthy(GuestRegistry reg, GuestGroup g, string outcome)
            => outcome == "bad" || g.LeaveReason == "hostile" || g.RenownDelta <= -1f || g.GoodwillTotal >= 10 || reg.Members(g).Any(r => r.Vip);

        // ---------------------------------------------------------------------------- the daily message
        /// <summary>At local midnight (once per day, when day groups came or were turned away) one quiet message with the numbers of the day that just ended.</summary>
        public static void DailyMessage(GuestRegistry reg, Map map, DayDigest d = null)
        {
            d = d ?? reg.DigestToday;
            if (d == null || d.Groups == 0 && d.Skipped == 0) return;
            string text = "HH.Inn.Day.Message".TranslateOr("Day tourists yesterday: {0}")
                .Replace("{0}", d.Groups > 0 ? d.Summary() : "HH.Inn.Day.NoneCame".TranslateOr("none got what they came for"));
            if (!d.Best.NullOrEmpty() && d.Groups > 0) text += ". " + "HH.Inn.Day.Best".TranslateOr("Best spender: {0}").Replace("{0}", d.Best);
            string sk = d.SkippedLine(); if (sk != null) text += ". " + sk;
            text += ". " + "HH.Inn.Day.OpenOverview".TranslateOr("Details: Guests page, Day tourists.");
            LookTargets look = LookTargets.Invalid;
            var v = Venues.All(map).FirstOrDefault(x => x.Type?.purpose != null);
            if (v?.Sign != null && v.Sign.Spawned) look = new LookTargets(v.Sign);
            Messages.Message(text, look, MessageTypeDefOf.NeutralEvent, false);
        }
    }
}
