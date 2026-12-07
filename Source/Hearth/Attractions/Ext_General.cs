// SPDX-License-Identifier: MIT
// 1.4.0 Attractions, themes Everywhere and Shore: the few things the generic engine does not do (animal exhibit rules, telescope coin, night
// hours for day tourists, photo renown, theme review lines). Everything is additive: Harmony postfixes/prefixes on the engine's public or
// private members, nothing in the shared engine files.
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace Hearth.Attractions
{
    /// <summary>Rules of the General/Shore attractions that live outside the generic def fields.</summary>
    public static class GeneralAttr
    {
        public const string ExhibitDef = "HH_Attr_AnimalExhibit", PhotoDef = "HH_Attr_PhotoSpot";
        public const int MaxExhibitRoomCells = 2500, MaxSpecies = 6, ViewRadius = 4;
        /// <summary>Silver per species (PLAN §6.4: +2, capped at 6 species).</summary>
        public const float SilverPerSpecies = 2f;
        /// <summary>Evening/night window (open, close with close &gt; 24 = past midnight) offered to day tourists for night-only attractions on default hours.</summary>
        public static readonly Dictionary<string, (float open, float close)> NightWindow = new Dictionary<string, (float, float)>
        {
            { "HH_Attr_FireRing", (18f, 30f) }, { "HH_Attr_Stargazing", (20f, 29f) },
        };

        /// <summary>
        /// The closed area around a cell: a flood over the cells pawns can walk (fences, walls and doors close it), at most 2500 cells and never
        /// the map edge. Fences are no room walls, so this is a flood fill and not <c>GetRoom</c>. Null when the area is open or huge.
        /// </summary>
        public static HashSet<IntVec3> Enclosure(Map map, IntVec3 start)
        {
            try
            {
                if (map == null || !start.InBounds(map)) return null;
                var seen = new HashSet<IntVec3> { start }; var queue = new Queue<IntVec3>(); queue.Enqueue(start); bool closed = true;
                while (queue.Count > 0 && closed)
                {
                    var c = queue.Dequeue();
                    for (int i = 0; i < 4; i++)
                    {
                        var n = c + GenAdj.CardinalDirections[i];
                        if (!n.InBounds(map)) { closed = false; break; }
                        if (seen.Contains(n) || !n.Walkable(map) || n.GetDoor(map) != null) continue;
                        seen.Add(n);
                        if (seen.Count > MaxExhibitRoomCells) { closed = false; break; }
                        queue.Enqueue(n);
                    }
                }
                return closed ? seen : null;
            }
            catch (Exception) { return null; }
        }

        public static HashSet<IntVec3> ExhibitRoom(Map map, IntVec3 c) => Enclosure(map, c);

        /// <summary>Every colony-tamed animal standing inside the sign's closed area (not only the animals of the vanilla pen).</summary>
        public static List<Pawn> ExhibitAnimals(Thing sign)
        {
            var list = new List<Pawn>();
            var map = sign?.Map; if (map == null) return list;
            var area = ExhibitRoom(map, sign.Position); if (area == null) return list;
            foreach (var p in map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer))
                if (p.RaceProps != null && p.RaceProps.Animal && !p.Dead && area.Contains(p.Position)) list.Add(p);
            return list;
        }

        public static int Species(Thing sign) => ExhibitAnimals(sign).Select(p => p.def).Distinct().Count();

        /// <summary>Silver on top of the def's price for this site (species of an exhibit).</summary>
        public static float ExtraSilver(AttractionSiteRef s)
        {
            var d = s?.Def; var map = s?.Map; if (d == null || map == null) return 0f;
            if (d.defName == ExhibitDef) return SilverPerSpecies * Math.Min(MaxSpecies, Species(s.Core));
            return 0f;
        }

        /// <summary>Cells a guest watches the exhibit from: within 4 cells of the sign, outside its room, reachable, with line of sight (fences are see-through).</summary>
        public static IntVec3 ExhibitSpot(AttractionSiteRef s, Pawn p)
        {
            var map = s.Map; var core = s.Core; var room = ExhibitRoom(map, core.Position); if (room == null) return IntVec3.Invalid;
            var cells = GenRadial.RadialCellsAround(core.Position, ViewRadius, true).Where(c => c.InBounds(map)).InRandomOrder().ToList();
            foreach (var c in cells)
            {
                if (!c.Standable(map) || c.GetEdifice(map) != null || room.Contains(c)) continue;
                if (!GenSight.LineOfSight(c, core.Position, map, true)) continue;
                if (!p.CanReserveSittableOrSpot(c) || !p.CanReach(c, PathEndMode.OnCell, Danger.Some)) continue;
                return c;
            }
            return IntVec3.Invalid;
        }
    }

    /// <summary>Placement of the exhibit sign: inside a closed room or pen.</summary>
    public class PlaceWorker_ExhibitSign : PlaceWorker
    {
        public override AcceptanceReport AllowsPlacing(BuildableDef checkingDef, IntVec3 loc, Rot4 rot, Map map, Thing thingToIgnore = null, Thing thing = null)
        {
            if (map == null || (thing != null && thing.def == checkingDef)) return true;
            if (GeneralAttr.ExhibitRoom(map, loc) == null) return "HH.Attr.Exhibit.Place".TranslateOr("Needs a closed pen or room (fenced in, not open to the map edge).");
            return true;
        }
    }

    [HarmonyPatch(typeof(AttractionCatalog), nameof(AttractionCatalog.Price))]
    static class Patch_General_Price
    {
        static void Postfix(AttractionSiteRef s, ref Money __result)
        {
            try
            {
                if (__result.Micro <= 0 || s?.Def == null || s.Def.price.silver <= 0) return;
                float extra = GeneralAttr.ExtraSilver(s); if (extra <= 0f) return;
                __result = __result * ((s.Def.price.silver + extra) / s.Def.price.silver);
            }
            catch (Exception e) { HLog.Once("attr.general.price", LogLevel.Warn, "Attractions", "General price rule failed: " + e.Message); }
        }
    }

    /// <summary>An exhibit is only open with a closed room around the sign and tame animals in it.</summary>
    [HarmonyPatch(typeof(AttractionCatalog), nameof(AttractionCatalog.OpenNow), new[] { typeof(AttractionSiteRef), typeof(string), typeof(bool) }, new[] { ArgumentType.Normal, ArgumentType.Out, ArgumentType.Normal })]
    static class Patch_General_ExhibitOpen
    {
        static void Postfix(AttractionSiteRef s, ref bool __result, ref string reason)
        {
            try
            {
                if (!__result || s?.Def == null || s.Def.defName != GeneralAttr.ExhibitDef || s.Core?.Map == null) return;
                if (GeneralAttr.ExhibitRoom(s.Map, s.Core.Position) == null) { __result = false; reason = "HH.Attr.Exhibit.NoPen".TranslateOr("no closed pen around the sign"); return; }
                if (GeneralAttr.Species(s.Core) == 0) { __result = false; reason = "HH.Attr.Exhibit.NoAnimals".TranslateOr("no tame animals inside"); }
            }
            catch (Exception e) { HLog.Once("attr.general.exhibit", LogLevel.Warn, "Attractions", "Exhibit rule failed: " + e.Message); }
        }
    }

    /// <summary>The sign stands inside the pen, so the visit job must not need to reach the core: guests watch from a free cell nearby with a view.</summary>
    [HarmonyPatch(typeof(AttractionActivity), nameof(AttractionActivity.MakeJob))]
    static class Patch_General_ExhibitJob
    {
        static bool Prefix(AttractionSiteRef s, Pawn p, JobDef jobDef, ref Job __result)
        {
            if (s?.Def == null || s.Def.defName != GeneralAttr.ExhibitDef) return true;
            __result = null;
            try
            {
                if (AttrDefs.Visit == null) return false;
                var spot = GeneralAttr.ExhibitSpot(s, p);
                if (!spot.IsValid) return false;
                var job = JobMaker.MakeJob(jobDef ?? AttrDefs.Visit, s.Core, spot);
                job.locomotionUrgency = LocomotionUrgency.Walk;
                job.expiryInterval = -1;
                __result = job;
            }
            catch (Exception e) { HLog.Once("attr.general.exhibitJob", LogLevel.Warn, "Attractions", "Exhibit visit failed: " + e.Message); }
            return false;
        }
    }

    /// <summary>Night-only attractions on default hours offer day tourists their evening window (the weather rule itself closes them by day).</summary>
    [HarmonyPatch(typeof(AttractionActivity), nameof(AttractionActivity.Hours))]
    static class Patch_General_NightHours
    {
        static void Postfix(AttractionActivity __instance, ref bool __result, ref float open, ref float close)
        {
            if (!__result || __instance?.Def == null || !GeneralAttr.NightWindow.TryGetValue(__instance.Def.defName, out var w)) return;
            if (open == 0f && close >= 24f) { open = w.open; close = w.close; }
        }
    }

    /// <summary>PhotoSpot: a finished guest visit adds a little renown (the photos travel).</summary>
    [HarmonyPatch(typeof(JobDriver_AttractionVisit), "Settle")]
    static class Patch_General_PhotoRenown
    {
        public const float Renown = 0.1f;
        static void Postfix(JobDriver_AttractionVisit __instance, AttractionDef d)
        {
            try
            {
                if (d == null || d.defName != GeneralAttr.PhotoDef) return;
                var o = JobDriver_AttractionVisit.Last;
                if (o.Pawn == __instance.pawn && o.Def == d.defName && o.Full && o.Guest) GuestApi.AddRenown(__instance.pawn.MapHeld, Renown, "photo spot");
            }
            catch (Exception e) { HLog.Once("attr.general.photo", LogLevel.Warn, "Attractions", "Photo renown failed: " + e.Message); }
        }
    }

    /// <summary>Review lines per theme (Everywhere, Shore) instead of the generic ones.</summary>
    [HarmonyPatch(typeof(JobDriver_AttractionVisit), "Review")]
    static class Patch_General_Review
    {
        public static readonly string[] Everywhere =
        {
            "The {0}: simple, honest, worth a stop.", "Stood at the {0} for a good while and did not want to leave.", "Nobody told me the {0} would be this good.",
        };
        public static readonly string[] Shore =
        {
            "Sand, sun and a proper {0}. Would return.", "The {0} made me forget the road for an afternoon.", "Smelled of salt and sunscreen. Loved the {0}.",
        };

        public static string Line(AttractionTheme theme, string label, int i)
        {
            var set = theme == AttractionTheme.Shore ? Shore : Everywhere;
            return ("HH.Attr.Review." + theme + "." + (i + 1)).TranslateOr(set[i], label);
        }

        static void Postfix(AttractionDef d, ref string __result)
        {
            if (d == null || (d.theme != AttractionTheme.Shore && d.theme != AttractionTheme.Everywhere)) return;
            __result = Line(d.theme, d.label, Rand.Range(0, 3));
        }
    }
}
