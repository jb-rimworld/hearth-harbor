// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Hearth.Attractions
{
    /// <summary>Small runtime helpers and the one patch of the module: the architect tab hides while it has nothing to show.</summary>
    public static class AttrPatches
    {
        /// <summary>Pawns in a swim visit right now (SoakingWet is not gained, PLAN §6.4).</summary>
        public static readonly HashSet<Pawn> SwimmingNow = new HashSet<Pawn>();
        static ThoughtDef soaking; static bool soakingLooked;
        public static ThoughtDef SoakingWet { get { if (!soakingLooked) { soakingLooked = true; soaking = DefDatabase<ThoughtDef>.GetNamedSilentFail("SoakingWet"); } return soaking; } }

        struct Puff { public int Tick; public Pawn Target; public Map Map; }
        static readonly List<Puff> puffs = new List<Puff>();
        public static int Throws { get; private set; }

        /// <summary>A snowball (or any thrown fleck) from one pawn to another; a puff where it lands a moment later.</summary>
        public static void Throw(Pawn from, Pawn to, FleckDef fleck)
        {
            var map = from?.Map; if (map == null || to == null || fleck == null) return;
            var a = from.DrawPos; var b = to.DrawPos;
            float dist = (b - a).MagnitudeHorizontal();
            var data = FleckMaker.GetDataStatic(a + new Vector3(0f, 0f, 0.3f), map, fleck, 0.55f);
            data.velocityAngle = (b - a).AngleFlat();
            data.velocitySpeed = Mathf.Max(2f, dist / 0.5f);
            data.solidTimeOverride = 0.45f;
            data.rotationRate = Rand.Range(-200f, 200f);
            map.flecks.CreateFleck(data);
            from.rotationTracker.FaceCell(to.Position);
            puffs.Add(new Puff { Tick = Find.TickManager.TicksGame + 28, Target = to, Map = map });
            Throws++;
        }

        public static void Tick()
        {
            if (puffs.Count == 0) return;
            int now = Find.TickManager.TicksGame;
            for (int i = puffs.Count - 1; i >= 0; i--)
            {
                var p = puffs[i];
                if (now < p.Tick) continue;
                puffs.RemoveAt(i);
                if (p.Target == null || !p.Target.Spawned || p.Target.Map != p.Map) continue;
                FleckMaker.ThrowDustPuffThick(p.Target.DrawPos + new Vector3(0f, 0f, 0.4f), p.Map, 1.1f, Color.white);
            }
        }

        public static void Clear() { puffs.Clear(); SwimmingNow.Clear(); }

        // ---- tab visibility (cached for a second) ----
        static float lastCheck = -99f; static bool lastAny = true; static int lastMap = -1;
        static DesignationCategoryDef cat; static bool catLooked;
        public static DesignationCategoryDef Category { get { if (!catLooked) { catLooked = true; cat = DefDatabase<DesignationCategoryDef>.GetNamedSilentFail("HH_Attractions"); } return cat; } }

        public static void InvalidateTab() { lastCheck = -99f; }

        public static bool AnyVisible(DesignationCategoryDef c)
        {
            var map = Find.CurrentMap; int id = map?.uniqueID ?? -1;
            if (Time.realtimeSinceStartup - lastCheck < 1f && lastMap == id) return lastAny;
            lastCheck = Time.realtimeSinceStartup; lastMap = id;
            bool any = false;
            var list = c.AllResolvedDesignators;
            if (list != null) for (int i = 0; i < list.Count && !any; i++) { var d = list[i]; if (d != null && !(d is Designator_Cancel) && !(d is Designator_Deconstruct) && d.Visible) any = true; }
            lastAny = any;
            return any;
        }
    }

    /// <summary>PLAN §1.4: the Attractions tab hides while no attraction fits the map (or all are locked). Postfix on our def only.</summary>
    [HarmonyPatch(typeof(DesignationCategoryDef), nameof(DesignationCategoryDef.Visible), MethodType.Getter)]
    static class Patch_AttrCategoryVisible
    {
        static void Postfix(DesignationCategoryDef __instance, ref bool __result)
        {
            if (!__result || __instance != AttrPatches.Category) return;
            if (!Modules.On(ModuleId.Attractions)) { __result = false; return; }   // our own tab: hidden with the module
            try { __result = AttrPatches.AnyVisible(__instance); }
            catch (Exception e) { HLog.Once("attr.tabVisible", LogLevel.Warn, "Attractions", "Attractions tab check failed: " + e.Message); }
        }
    }
}

namespace Hearth.Attractions
{
    /// <summary>
    /// A building that spawns or despawns within the site of an attraction (a seat, an add-on, a wall) makes its cached site stale, so a freshly built
    /// log bench opens the fire ring within a couple of seconds. Early out while no attraction stands (the usual case); otherwise one loop over the
    /// few cores and a distance test.
    /// </summary>
    static class SiteWatch
    {
        public static void Changed(Building b, Map map)
        {
            var live = CompAttraction.Live;
            if (live.Count == 0 || map == null || b == null || !Modules.On(ModuleId.Attractions)) return;
            var pos = b.Position;
            for (int i = 0; i < live.Count; i++)
            {
                var c = live[i];
                var p = c.parent;
                if (p == null || p == b || p.Map != map) continue;
                int r = c.WatchRadius;
                if (Math.Abs(p.Position.x - pos.x) <= r && Math.Abs(p.Position.z - pos.z) <= r) c.MarkSiteStale();
            }
        }
    }

    [HarmonyPatch(typeof(Building), nameof(Building.SpawnSetup))]
    static class Patch_AttrSiteWatch_Spawn
    {
        static void Postfix(Building __instance, Map map) => SiteWatch.Changed(__instance, map);
    }

    [HarmonyPatch(typeof(Building), nameof(Building.DeSpawn))]
    static class Patch_AttrSiteWatch_DeSpawn
    {
        static void Prefix(Building __instance, out Map __state) { __state = __instance.Map; }
        static void Postfix(Building __instance, Map __state) => SiteWatch.Changed(__instance, __state);
    }

    /// <summary>
    /// Removal safety: the bed comfort hediff is transient (renewed every 250 ticks while someone lies in an attraction bed, gone 400 ticks
    /// later), so it is never written into a save. A save loaded without the mod therefore meets no class of ours in a pawn's health.
    /// Deliberately not gated by the module switch: a switched-off module may still have a comfort hediff running out on someone.
    /// </summary>
    [HarmonyPatch(typeof(HediffSet), nameof(HediffSet.ExposeData))]
    static class Patch_HediffSet_SkipBedComfort
    {
        static void Prefix(HediffSet __instance, out List<Hediff> __state)
        {
            __state = null;
            if (Scribe.mode != LoadSaveMode.Saving || __instance?.hediffs == null) return;
            for (int i = __instance.hediffs.Count - 1; i >= 0; i--)
                if (__instance.hediffs[i] is Hediff_AttractionBed h)
                {
                    (__state ?? (__state = new List<Hediff>())).Add(h);
                    __instance.hediffs.RemoveAt(i);
                }
        }

        static Exception Finalizer(HediffSet __instance, List<Hediff> __state, Exception __exception)
        {
            if (__state != null) __instance.hediffs.AddRange(__state);   // back in place even if the save threw
            return __exception;
        }
    }
}
