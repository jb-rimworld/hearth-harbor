// SPDX-License-Identifier: MIT
// 1.4.0 Attractions, theme Snow (wave 3): additive extensions on the engine's extension points. Nothing in the engine files is touched:
//  - snowball fight: the target of a thrown snowball turns to the thrower and throws back a moment later (pawns face each other),
//  - trail puffs: DefModExtension on a core building makes moving visitors kick up snow (ski slope) or sand (dune boarding),
//  - theme reviews: per-attraction review lines (keys HH.Attr.Review.<defName>.<n>) replace the three generic ones when they exist.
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
    /// <summary>On the core ThingDef of an attraction: visitors who are walking leave small dust puffs of this colour (every few ticks).</summary>
    public class AttrTrailExtension : DefModExtension
    {
        public Color color = Color.white;
        public int everyTicks = 8;
        public float scale = 0.9f;
    }

    public static class AttrSnowFight
    {
        struct Return { public int Tick; public Pawn From, To; public FleckDef Fleck; }
        static readonly List<Return> returns = new List<Return>();
        static bool inReturn;
        /// <summary>Snowballs thrown back by the target of a throw (for tests).</summary>
        public static int ReturnThrows { get; private set; }

        public static void OnThrow(Pawn from, Pawn to, FleckDef fleck)
        {
            if (inReturn || from == null || to == null || fleck == null || !to.Spawned || to.Dead || to.Downed) return;
            if (fleck.defName != "HH_Snowball") return;
            to.rotationTracker?.FaceCell(from.Position);                                   // they face each other
            returns.Add(new Return { Tick = Find.TickManager.TicksGame + Rand.Range(35, 70), From = to, To = from, Fleck = fleck });
        }

        public static void Tick()
        {
            if (returns.Count == 0) return;
            int now = Find.TickManager.TicksGame;
            for (int i = returns.Count - 1; i >= 0; i--)
            {
                var r = returns[i];
                if (now < r.Tick) continue;
                returns.RemoveAt(i);
                if (r.From == null || r.To == null || !r.From.Spawned || !r.To.Spawned || r.From.Map != r.To.Map || r.From.Downed) continue;
                if (!(r.From.jobs?.curDriver is JobDriver_AttractionVisit)) continue;      // only while still in the fight
                inReturn = true;
                try { AttrPatches.Throw(r.From, r.To, r.Fleck); ReturnThrows++; } finally { inReturn = false; }
            }
        }

        public static void Clear() { returns.Clear(); }
    }

    public static class AttrTrails
    {
        public static int Puffs { get; private set; }

        public static void Tick()
        {
            int now = Find.TickManager.TicksGame;
            if (now % 4 != 0) return;
            foreach (var map in Find.Maps)
            {
                foreach (var s in AttractionCatalog.Sites(map))
                {
                    var ext = s.Core.def.GetModExtension<AttrTrailExtension>();
                    if (ext == null || now % Math.Max(4, ext.everyTicks) >= 4) continue;
                    foreach (var p in s.Comp.VisitorsNow)
                        if (p != null && p.Spawned && p.pather != null && p.pather.Moving)
                        { FleckMaker.ThrowDustPuffThick(p.DrawPos + new Vector3(0f, 0f, -0.15f), map, ext.scale, ext.color); Puffs++; }
                }
            }
        }
    }

    [HarmonyPatch(typeof(AttrPatches), nameof(AttrPatches.Tick))]
    static class Patch_Snow_Tick
    {
        static void Postfix()
        {
            if (!Modules.On(ModuleId.Attractions)) return;
            Guard.Run(ModuleId.Attractions, "AttrSnowFight.Tick", AttrSnowFight.Tick);
            Guard.Run(ModuleId.Attractions, "AttrTrails.Tick", AttrTrails.Tick);
        }
    }

    [HarmonyPatch(typeof(AttrPatches), nameof(AttrPatches.Throw))]
    static class Patch_Snow_Throw
    {
        static void Postfix(Pawn from, Pawn to, FleckDef fleck)
        {
            try { AttrSnowFight.OnThrow(from, to, fleck); } catch (Exception e) { HLog.Once("attr.snow.throw", LogLevel.Warn, "Attractions", "Snowball return failed: " + e.Message); }
        }
    }

    /// <summary>Per-attraction review lines. Patches the engine's private Review only when it is there (the core may rename it).</summary>
    [HarmonyPatch]
    static class Patch_Theme_Review
    {
        static MethodBase TargetMethod() => AccessTools.Method(typeof(JobDriver_AttractionVisit), "Review");
        static bool Prepare() => TargetMethod() != null;

        /// <summary>The theme line for one attraction, or null (no keys). Public for the tests.</summary>
        public static string Line(AttractionDef d)
        {
            if (d == null) return null;
            var keys = new List<string>();
            for (int i = 1; i <= 4; i++) { string k = "HH.Attr.Review." + d.defName + "." + i; if (k.CanTranslate()) keys.Add(k); }
            if (keys.Count == 0) return null;
            return keys.RandomElement().Translate(d.label).Resolve();
        }

        static void Postfix(AttractionDef d, ref string __result)
        {
            try { var s = Line(d); if (s != null) __result = s; } catch (Exception) { }
        }
    }
}
