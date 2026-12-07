// SPDX-License-Identifier: MIT
// 1.4.0 Attractions, themes Wild + Underground: additive engine hooks (owned by the Wild/Underground content agent). Nothing in the shared
// engine files was changed: the hooks are DefModExtensions, place workers and two Harmony postfixes, all gated by the Attractions module.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Hearth.Attractions
{
    /// <summary>Put on an AttractionDef (Kite meadow): every visitor of the site flies a kite, drawn as a short-lived fleck above the pawn.</summary>
    public class AttractionKite : DefModExtension
    {
        public FleckDef fleck;
        /// <summary>Ticks between two fleck updates (a fleck lives about as long, so the kite looks continuous).</summary>
        public int interval = 6;
        public float scale = 1.5f;
        public float height = 1.9f;
    }

    /// <summary>Put on a building def: the core or bed needs at least <see cref="min"/> trees within <see cref="radius"/> cells (canopy tower, treehouse).</summary>
    public class AttractionNeedsTrees : DefModExtension
    {
        public int radius = 8, min = 5;
    }

    public static class WildKit
    {
        public static int KiteFlecks { get; private set; }
        static List<AttractionDef> kiteDefs;

        public static int TreesNear(Map map, IntVec3 c, int radius)
        {
            int n = 0;
            foreach (var cell in GenRadial.RadialCellsAround(c, radius, true))
            {
                if (!cell.InBounds(map)) continue;
                var p = cell.GetPlant(map);
                if (p != null && p.def.plant != null && p.def.plant.IsTree) n++;
            }
            return n;
        }

        /// <summary>One fleck above a visitor; the position sways with the tick so the kite bobs.</summary>
        public static void SpawnKite(Pawn pawn, AttractionKite k, int tick)
        {
            var map = pawn?.Map; if (map == null || k?.fleck == null) return;
            float ph = (pawn.thingIDNumber % 97) * 0.37f;
            var pos = pawn.DrawPos;
            pos.x += 0.6f + Mathf.Sin(tick / 47f + ph) * 0.7f;
            pos.z += k.height + Mathf.Sin(tick / 31f + ph) * 0.25f;
            var data = FleckMaker.GetDataStatic(pos, map, k.fleck, k.scale);
            data.rotation = Mathf.Sin(tick / 41f + ph) * 16f;
            map.flecks.CreateFleck(data);
            KiteFlecks++;
        }

        public static void KiteTick()
        {
            if (kiteDefs == null) kiteDefs = DefDatabase<AttractionDef>.AllDefsListForReading.Where(d => d.GetModExtension<AttractionKite>() != null).ToList();
            if (kiteDefs.Count == 0) return;
            int tick = Find.TickManager.TicksGame;
            foreach (var map in Find.Maps)
                foreach (var d in kiteDefs)
                {
                    var k = d.GetModExtension<AttractionKite>();
                    if (tick % Math.Max(1, k.interval) != 0) continue;
                    foreach (var s in AttractionCatalog.SitesOf(d, map))
                        foreach (var v in s.Comp.VisitorsNow.ToList())
                            if (v != null && v.Spawned && !v.Dead) SpawnKite(v, k, tick);
                }
        }

        /// <summary>The wild-themed review line (three per theme, keys HH.Attr.Review.Wild.1..3); null for other themes.</summary>
        public static string ThemeReview(AttractionDef d)
        {
            if (d == null) return null;
            string theme = d.theme == AttractionTheme.Wild ? "Wild" : d.theme == AttractionTheme.Underground ? "Underground" : null;
            if (theme == null) return null;
            var en = theme == "Wild" ? wildEn : undergroundEn;
            int i = Rand.Range(0, 3);
            return ("HH.Attr.Review." + theme + "." + (i + 1)).TranslateOr(en[i], d.label);
        }

        static readonly string[] wildEn =
        {
            "Held my breath in the {0} until a deer walked past. Did not breathe out for a while.",
            "Nobody asked me for anything at the {0}. Birds, leaves, silence. Five stars.",
            "The {0} is the quiet part of this colony. Will bring my own sandwiches next time.",
        };
        static readonly string[] undergroundEn =
        {
            "The guide at the {0} said 'mind your head' twice. I minded it once, too late.",
            "Lantern light on old stone at the {0}. I felt very small and very brave.",
            "Worth the dust in my boots: the {0} showed me what is under this place.",
        };
    }

    /// <summary>Kite meadow: the kite flecks. A postfix on the module's per-tick hook; only does work when a kite attraction exists.</summary>
    [HarmonyPatch(typeof(AttrPatches), nameof(AttrPatches.Tick))]
    static class Patch_Wild_KiteTick
    {
        static void Postfix()
        {
            if (!Modules.On(ModuleId.Attractions)) return;
            Guard.Run(ModuleId.Attractions, "Wild.KiteTick", WildKit.KiteTick);
        }
    }

    /// <summary>Theme review lines for Wild and Underground (the engine's generic lines stay for every other theme).</summary>
    [HarmonyPatch]
    static class Patch_Wild_Review
    {
        static MethodBase TargetMethod() => AccessTools.Method(typeof(JobDriver_AttractionVisit), "Review");
        static void Postfix(AttractionDef d, ref string __result)
        {
            if (!Modules.On(ModuleId.Attractions)) return;
            var s = WildKit.ThemeReview(d);
            if (s != null) __result = s;
        }
    }

    /// <summary>Core or bed needs trees close by (<see cref="AttractionNeedsTrees"/>).</summary>
    public class PlaceWorker_TreesNear : PlaceWorker
    {
        public override AcceptanceReport AllowsPlacing(BuildableDef checkingDef, IntVec3 loc, Rot4 rot, Map map, Thing thingToIgnore = null, Thing thing = null)
        {
            var ext = (checkingDef as ThingDef)?.GetModExtension<AttractionNeedsTrees>();
            if (ext == null || !Modules.On(ModuleId.Attractions)) return true;
            int have = WildKit.TreesNear(map, loc, ext.radius);
            if (have < ext.min) return "HH.Attr.Place.Trees".TranslateOr("Needs {0} trees within {1} cells ({2} here)", ext.min, ext.radius, have);
            return true;
        }
    }
}
