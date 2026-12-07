// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Hearth.Attractions
{
    /// <summary>
    /// A guest bed that is an attraction itself (1.4.0, PLAN §1.4/§6.4: Treehouse suite, Guest igloo). Put it on the bed's ThingDef (a normal
    /// <c>Building_Bed</c>; the Inn's guest-bed toggle works as for any bed). With the Attractions module on, <see cref="Hearth.Guests.GuestBedPricing"/>
    /// prices it as its own room class (default "unusual stay"), ignores "outdoors" for it and multiplies the night price by <see cref="priceFactor"/>.
    /// While a pawn sleeps in it, the memories in <see cref="blockedMemories"/> are not gained (SleptOutside, SleptInCold …).
    /// The comfort hediff and the stay satisfaction are applied by <see cref="CompAttractionBed"/> (attractions package).
    /// </summary>
    public class AttractionBedExtension : DefModExtension
    {
        /// <summary>Premium night price factor on top of the normal quote.</summary>
        public float priceFactor = 1.3f;
        /// <summary>Room class shown and priced for this bed (translation key HH.Inn.RoomClass.&lt;classKey&gt;).</summary>
        public string classKey = "Unusual";
        public string classLabel = "unusual stay";
        public float classMult = 2.5f;
        /// <summary>A bed under the open sky (treehouse platform, igloo on the ice) is not a "hallway": occupancy is priced by its own slots.</summary>
        public bool ignoreOutdoors = true;
        /// <summary>Room score used when the bed stands outdoors (an outdoor room has no score of its own).</summary>
        public float roomScore = 60f;
        /// <summary>Satisfaction a guest gains per night for the unusual stay (applied by the comp).</summary>
        public float satisfaction = 0.05f;
        /// <summary>Shift of the comfortable temperature range while asleep in it (igloo: cold side −40 °C).</summary>
        public float coldComfortOffset, heatComfortOffset;
        /// <summary>Keeps rain off the sleeper (treehouse).</summary>
        public bool rainShelter;
        /// <summary>Memories not gained while in this bed.</summary>
        public List<ThoughtDef> blockedMemories = new List<ThoughtDef>();
        /// <summary>The attraction this bed belongs to (AttractionDef defName): overnight groups count it as their Attraction focus.</summary>
        public string attraction;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (var e in base.ConfigErrors()) yield return e;
            if (priceFactor <= 0f) yield return "AttractionBedExtension: priceFactor must be > 0";
            if (classMult <= 0f) yield return "AttractionBedExtension: classMult must be > 0";
        }
    }

    /// <summary>Lookups for attraction beds. Everything returns "nothing" while the Attractions module is off.</summary>
    public static class AttractionBeds
    {
        static readonly Dictionary<ThingDef, AttractionBedExtension> byDef = new Dictionary<ThingDef, AttractionBedExtension>();
        /// <summary>True when any def carries an extension with blocked memories (the TryGainMemory prefix returns at once otherwise).</summary>
        public static bool AnyBlocking { get; private set; }

        /// <summary>Scans the defs once (AttractionsModule.OnDefsLoaded).</summary>
        public static void Init()
        {
            byDef.Clear(); AnyBlocking = false;
            foreach (var d in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                var ext = d.GetModExtension<AttractionBedExtension>();
                if (ext == null) continue;
                byDef[d] = ext;
                if (d.comps == null) d.comps = new List<CompProperties>();
                if (!d.comps.Exists(c => c is CompProperties_AttractionBed)) d.comps.Add(new CompProperties_AttractionBed());
                if (ext.blockedMemories != null && ext.blockedMemories.Count > 0) AnyBlocking = true;
            }
            if (byDef.Count > 0) HLog.Info("Attractions", "Attraction beds: " + byDef.Count);
        }

        public static int Count => byDef.Count;
        public static bool IsBedDef(ThingDef d) => d != null && byDef.ContainsKey(d);

        /// <summary>The extension of a bed def, or null (also null while the module is off).</summary>
        public static AttractionBedExtension Of(ThingDef d)
        {
            if (d == null || byDef.Count == 0 || !Modules.On(ModuleId.Attractions)) return null;
            return byDef.TryGetValue(d, out var e) ? e : null;
        }

        /// <summary>The pawn lies in some attraction bed (module on).</summary>
        public static bool InAny(Pawn p) => BedOf(p, out _) != null;

        /// <summary>The attraction bed a pawn is lying in (its current bed, or the bed under it while waking up), or null.</summary>
        public static Building_Bed BedOf(Pawn p, out AttractionBedExtension ext)
        {
            ext = null;
            if (p == null || !p.Spawned || byDef.Count == 0) return null;
            var bed = p.CurrentBed();
            if (bed == null) bed = p.Position.GetEdifice(p.Map) as Building_Bed;
            if (bed == null) return null;
            ext = Of(bed.def);
            return ext == null ? null : bed;
        }
    }

    public class CompProperties_AttractionBed : CompProperties
    {
        public CompProperties_AttractionBed() { compClass = typeof(CompAttractionBed); }
    }

    /// <summary>
    /// The attraction part of an attraction bed (PLAN §6.4): while a pawn lies in it, a comfort hediff widens the comfortable temperature
    /// range (igloo: cold side); once per day a guest sleeping in it gains the "unusual stay" satisfaction, counts as an attraction visit
    /// and, when the group came for this attraction, has its focus done. Driven by the module's tick (beds do not tick themselves).
    /// </summary>
    public class CompAttractionBed : ThingComp
    {
        public static readonly HashSet<CompAttractionBed> Spawned = new HashSet<CompAttractionBed>();
        Dictionary<int, int> lastStayDay = new Dictionary<int, int>();
        List<int> k1, v1;

        public AttractionBedExtension Ext => AttractionBeds.Of(parent?.def);

        /// <summary>
        /// Rebuilds the set from what stands on the maps. Independent of the order of load: the beds of a loaded map are spawned (and register
        /// themselves) before or after the game component's LoadedGame, and a clear alone would lose every bed that came first.
        /// </summary>
        public static void RebuildSpawned()
        {
            Spawned.Clear();
            if (Current.ProgramState != ProgramState.Playing || AttractionBeds.Count == 0) return;
            foreach (var map in Find.Maps)
            {
                var all = map.listerThings.AllThings;
                for (int i = 0; i < all.Count; i++)
                {
                    var tc = all[i] as ThingWithComps;
                    if (tc == null || !tc.Spawned || !AttractionBeds.IsBedDef(tc.def)) continue;
                    var c = tc.GetComp<CompAttractionBed>();
                    if (c != null) Spawned.Add(c);
                }
            }
        }

        public override void PostSpawnSetup(bool respawningAfterLoad) { base.PostSpawnSetup(respawningAfterLoad); Spawned.Add(this); }

        public override void PostDeSpawn(Map map
#if RW16PLUS
            , DestroyMode mode = DestroyMode.Vanish
#endif
            )
        {
            base.PostDeSpawn(map
#if RW16PLUS
                , mode
#endif
                );
            Spawned.Remove(this);
        }

        /// <summary>Every 250 ticks (AttractionsModule.GameTick).</summary>
        public void Refresh()
        {
            var ext = Ext; var bed = parent as Building_Bed;
            if (ext == null || bed == null || !bed.Spawned) return;
            foreach (var p in bed.CurOccupants)
            {
                if (p == null || p.Dead) continue;
                if (ext.coldComfortOffset != 0f || ext.heatComfortOffset != 0f) Hediff_AttractionBed.Keep(p, ext.coldComfortOffset, ext.heatComfortOffset);
                if (p.Faction == Faction.OfPlayer || !GuestApi.IsGuest(p)) continue;
                int day = GenDate.DaysPassed;
                if (lastStayDay.TryGetValue(p.thingIDNumber, out int d) && d == day) continue;
                lastStayDay[p.thingIDNumber] = day;
                GuestApi.AddSatisfaction(p, ext.satisfaction, "Unusual stay: " + parent.def.label);
                UnlockLedger.Add("attractionVisits", 1f, parent.Map);
                var gi = GuestApi.Info(p);
                if (gi != null && !ext.attraction.NullOrEmpty() && gi.Focus == "attr." + ext.attraction) GuestApi.FocusDone(p);
                AttractionsData.Instance?.Record("attr." + (ext.attraction ?? parent.def.defName), Money.Zero, true);
                (gi as Hearth.Guests.GuestRecord)?.Log("HH.Attr.Review.Bed".TranslateOr("Slept in the {0}: unforgettable.", parent.def.label), 3);
            }
            if (lastStayDay.Count > 60) foreach (var k in new List<int>(lastStayDay.Keys)) if (GenDate.DaysPassed - lastStayDay[k] > 5) lastStayDay.Remove(k);
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Collections.Look(ref lastStayDay, "lastStayDay", LookMode.Value, LookMode.Value, ref k1, ref v1);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && lastStayDay == null) lastStayDay = new Dictionary<int, int>();
        }
    }

    /// <summary>Comfort while lying in an attraction bed: the stage shifts the comfortable temperature range by the bed's offsets.
    /// Removed a moment after the pawn leaves the bed (the comp keeps it alive every 250 ticks).</summary>
    public class Hediff_AttractionBed : HediffWithComps
    {
        public float cold, heat;
        public int expireTick;
        HediffStage stage;

        public static HediffDef Def => DefDatabase<HediffDef>.GetNamedSilentFail("HH_AttractionBedComfort");

        public static void Keep(Pawn p, float cold, float heat)
        {
            var def = Def; if (def == null || p.health == null) return;
            var h = p.health.hediffSet.GetFirstHediffOfDef(def) as Hediff_AttractionBed;
            if (h == null)
            {
                h = (Hediff_AttractionBed)HediffMaker.MakeHediff(def, p);
                h.cold = cold; h.heat = heat; h.expireTick = Find.TickManager.TicksGame + 400;
                p.health.AddHediff(h);
                return;
            }
            h.expireTick = Find.TickManager.TicksGame + 400;
            if (h.cold != cold || h.heat != heat) { h.cold = cold; h.heat = heat; h.stage = null; }
        }

        public override HediffStage CurStage
        {
            get
            {
                if (stage == null)
                {
                    stage = new HediffStage { statOffsets = new List<StatModifier>() };
                    if (cold != 0f) stage.statOffsets.Add(new StatModifier { stat = StatDefOf.ComfyTemperatureMin, value = cold });
                    if (heat != 0f) stage.statOffsets.Add(new StatModifier { stat = StatDefOf.ComfyTemperatureMax, value = heat });
                }
                return stage;
            }
        }

        public override bool ShouldRemove => Find.TickManager.TicksGame > expireTick;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref cold, "cold");
            Scribe_Values.Look(ref heat, "heat");
            Scribe_Values.Look(ref expireTick, "expireTick");
        }
    }

    /// <summary>PLAN §6.4: memories like SleptOutside / SleptInCold are not gained while asleep in an attraction bed that lists them. Cheap: returns at once
    /// unless some def blocks memories, the module is on and the pawn lies in such a bed.</summary>
    [HarmonyPatch(typeof(MemoryThoughtHandler), nameof(MemoryThoughtHandler.TryGainMemory), new[] { typeof(Thought_Memory), typeof(Pawn) })]
    static class Patch_AttractionBed_BlockMemory
    {
        static bool Prefix(MemoryThoughtHandler __instance, Thought_Memory __0)
        {
            if (__0?.def == null || (!AttractionBeds.AnyBlocking && AttrPatches.SwimmingNow.Count == 0)) return true;
            try
            {
                if (AttrPatches.SwimmingNow.Count > 0 && __0.def == AttrPatches.SoakingWet && AttrPatches.SwimmingNow.Contains(__instance.pawn)) return false;
                if (!AttractionBeds.AnyBlocking) return true;
                var bed = AttractionBeds.BedOf(__instance.pawn, out var ext);
                if (bed != null && ext.blockedMemories.Contains(__0.def)) return false;
            }
            catch (Exception e) { HLog.Once("attr.blockMemory", LogLevel.Warn, "Attractions", "Attraction bed memory check failed: " + e.Message); }
            return true;
        }
    }
}
