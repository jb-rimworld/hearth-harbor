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
                if (ext.blockedMemories != null && ext.blockedMemories.Count > 0) AnyBlocking = true;
            }
            if (byDef.Count > 0) HLog.Info("Attractions", "Attraction beds: " + byDef.Count);
        }

        /// <summary>The extension of a bed def, or null (also null while the module is off).</summary>
        public static AttractionBedExtension Of(ThingDef d)
        {
            if (d == null || byDef.Count == 0 || !Modules.On(ModuleId.Attractions)) return null;
            return byDef.TryGetValue(d, out var e) ? e : null;
        }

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

    /// <summary>Stub of the attraction bed comp (attractions package fills it: comfort hediff while asleep, "unusual stay" satisfaction, focus).</summary>
    public class CompProperties_AttractionBed : CompProperties
    {
        public CompProperties_AttractionBed() { compClass = typeof(CompAttractionBed); }
    }

    public class CompAttractionBed : ThingComp
    {
        public AttractionBedExtension Ext => AttractionBeds.Of(parent?.def);
    }

    /// <summary>PLAN §6.4: memories like SleptOutside / SleptInCold are not gained while asleep in an attraction bed that lists them. Cheap: returns at once
    /// unless some def blocks memories, the module is on and the pawn lies in such a bed.</summary>
    [HarmonyPatch(typeof(MemoryThoughtHandler), nameof(MemoryThoughtHandler.TryGainMemory), new[] { typeof(Thought_Memory), typeof(Pawn) })]
    static class Patch_AttractionBed_BlockMemory
    {
        static bool Prefix(MemoryThoughtHandler __instance, Thought_Memory __0)
        {
            if (!AttractionBeds.AnyBlocking || __0?.def == null) return true;
            try
            {
                var bed = AttractionBeds.BedOf(__instance.pawn, out var ext);
                if (bed != null && ext.blockedMemories.Contains(__0.def)) return false;
            }
            catch (Exception e) { HLog.Once("attr.blockMemory", LogLevel.Warn, "Attractions", "Attraction bed memory check failed: " + e.Message); }
            return true;
        }
    }
}
