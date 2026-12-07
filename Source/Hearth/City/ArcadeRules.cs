// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Hearth.City
{
    /// <summary>
    /// Opt-out / opt-in per building def for the arcade rules (own and compat defs):
    /// <c>&lt;li Class="Hearth.City.ArcadeExtension"&gt;&lt;exclude&gt;true&lt;/exclude&gt;&lt;price&gt;4&lt;/price&gt;&lt;/li&gt;</c>.
    /// </summary>
    public class ArcadeExtension : DefModExtension
    {
        /// <summary>Never a play building (no charge, not counted as a machine).</summary>
        public bool exclude;
        /// <summary>Fixed price in silver per play (before the venue factors); 0 or less = formula.</summary>
        public float price;
    }

    public enum PlayClass { Machine, Tub }

    /// <summary>What the arcade rules know about one building def: the joy giver that makes guests use it and how it is priced.</summary>
    public sealed class PlayInfo
    {
        public ThingDef Def;
        public JoyGiverDef Giver;
        public PlayClass Class;
        public string Kind;          // joy kind defName, "" if none
        public string Source;        // "vanilla", "VFE", "Entertaining Ideas", the mod's name, "Hearth & Harbor"
        public bool Known;           // listed in the known-mod table (vs. the generic rule)
        public bool Electronic;
        public float FixedPrice;     // silver, 0 = formula
    }

    /// <summary>
    /// The generic rule for "paid recreation" (S5 3.1) and the known-mod table (VFE, VFE Spacer, Entertaining Ideas). A building counts as a play
    /// building when a joy giver names it and its job drives the building; chemical, gluttonous and reading joy, ingest/meditate/sky/art/grave
    /// givers, beds, our own facilities and anything with <see cref="ArcadeExtension.exclude"/> never do. Built once when the defs are loaded.
    /// </summary>
    public static class ArcadeRules
    {
        static readonly Dictionary<ThingDef, PlayInfo> play = new Dictionary<ThingDef, PlayInfo>();
        static bool built;
        public static readonly Dictionary<string, int> FoundPerSource = new Dictionary<string, int>();

        static readonly HashSet<string> excludedKinds = new HashSet<string> { "Chemical", "Gluttonous", "Reading", "HH_Gambling" };
        static readonly string[] excludedGiverClasses = { "Ingest", "SocialRelax", "Meditate", "Skygaze", "ViewArt", "VisitGrave", "ListenToMusic", "Reading", "Ritual" };
        static readonly string[] excludedCompNames = { "CompWellnessFacility", "CompCasinoGame", "CompProjectorScreen" };

        /// <summary>Known-mod table: defName -> (source label, packageId, class, fixed price in silver or 0). Everything else falls out of the generic rule.</summary>
        sealed class KnownMod
        {
            public string Label, PackageId;
            public PlayClass Class = PlayClass.Machine;
            public float Price;
            public string[] Defs;
        }

        static readonly KnownMod[] known =
        {
            new KnownMod { Label = "VFE", PackageId = "VanillaExpanded.VFECore", Defs = new[] { "Joy_Arcade", "Joy_RouletteTable", "Joy_DartsBoard", "Joy_PunchingBag", "Joy_ModernComputer", "Joy_InudstrialComputer", "Joy_Piano" } },
            new KnownMod { Label = "VFE Spacer", PackageId = "VanillaExpanded.VFESpacer", Price = 2f, Defs = new[] { "UltrascreenTV", "VFES_WallMountedTelevision" } },
            new KnownMod { Label = "VFE Spacer", PackageId = "VanillaExpanded.VFESpacer", Defs = new[] { "Table_interactive_1x1c", "Table_interactive_2x2c" } },
            new KnownMod { Label = "Entertaining Ideas", PackageId = "kanid99.entertainingideas", Defs = new[]
            {
                "EI_PinballMachine", "EI_PinballMachineBoomalope", "EI_PinballMachineMechRampage", "EI_PinballMachineArchotech", "EI_CocktailArcadeTable", "EI_CocktailClimbTable",
                "EI_CocktailInfestTable", "EI_HologamePod", "EI_SkittlesLane", "EI_BowlingLane", "EI_GravballCourt", "EI_KaraokeMachine", "EI_TableTennisTable", "EI_AirHockeyTable",
                "EI_FourInARow", "EI_BoardGameTable", "EI_JigsawTable", "EI_Trampoline", "EI_PunchingBag", "EI_WeightBench", "EI_ExerciseBike", "EI_BoulderingWall",
                "EI_KnuckleboneMat", "EI_SeedPitBoard", "EI_TangleMat" } },
            // spa class: these belong in a Spa (priced like its facilities); the soaking tubs also work as hot tubs there
            new KnownMod { Label = "Entertaining Ideas", PackageId = "kanid99.entertainingideas", Class = PlayClass.Tub, Defs = new[] { "EI_SoakingTub", "EI_SoakingTubElectric", "EI_PoolFilter", "EI_MassageChair", "EI_Hammock", "EI_Aquarium" } },
            new KnownMod { Label = "Dubs Bad Hygiene", PackageId = "Dubwise.DubsBadHygiene", Class = PlayClass.Tub, Defs = new[] { "HotTub", "DBHSwimmingPool", "DBHPoolTile", "DBHSaunaHeaterLog", "DBHSaunaHeaterElec" } },
        };

        public static IEnumerable<PlayInfo> All { get { EnsureBuilt(); return play.Values; } }
        public static int Count { get { EnsureBuilt(); return play.Count; } }

        public static void Rebuild() { built = false; EnsureBuilt(); }

        public static void EnsureBuilt()
        {
            if (built) return;
            built = true;
            play.Clear(); FoundPerSource.Clear();
            try
            {
                var tableOf = new Dictionary<string, KnownMod>();
                foreach (var k in known) foreach (var n in k.Defs) tableOf[n] = k;
                foreach (var g in DefDatabase<JoyGiverDef>.AllDefs)
                {
                    if (g?.jobDef == null || g.thingDefs == null) continue;
                    foreach (var td in g.thingDefs)
                    {
                        if (td == null || play.ContainsKey(td)) continue;
                        tableOf.TryGetValue(td.defName, out var km);
                        var info = Classify(td, g, km);
                        if (info == null) continue;
                        play[td] = info;
                        FoundPerSource[info.Source] = (FoundPerSource.TryGetValue(info.Source, out int c) ? c : 0) + 1;
                    }
                }
                // a building with its own joy kind but no giver we can ask is not usable: nothing to add here
                foreach (var kv in FoundPerSource.OrderBy(x => x.Key))
                    if (kv.Key != "vanilla" && kv.Key != "Hearth & Harbor") HLog.Info("Arcade", $"{kv.Key} found: {kv.Value} play building(s) recognised");
            }
            catch (Exception e) { HLog.Error("Arcade", "Could not build the list of play buildings", e); }
        }

        static PlayInfo Classify(ThingDef td, JoyGiverDef g, KnownMod km)
        {
            if (td.category != ThingCategory.Building || td.building == null) return null;
            if (td.GetModExtension<ArcadeExtension>()?.exclude == true) return null;
            if (td.thingClass != null && typeof(Building_Bed).IsAssignableFrom(td.thingClass)) return null;
            if (td.thingClass != null && td.thingClass.Name == "Building_SalonChair") return null;
            if (td.comps != null) foreach (var c in td.comps) if (c?.compClass != null && excludedCompNames.Contains(c.compClass.Name)) return null;
            string kind = g.joyKind?.defName ?? td.building.joyKind?.defName ?? "";
            if (excludedKinds.Contains(kind)) return null;
            string gname = g.giverClass?.Name ?? "";
            foreach (var bad in excludedGiverClasses) if (gname.Contains(bad)) return null;
            // our own other buildings keep their own billing; only the arcade cabinets are play buildings of ours
            bool ours = td.modContentPack != null && HearthMod.Instance != null && td.modContentPack == HearthMod.Instance.Content;
            if (ours && !td.defName.StartsWith("HH_Arcade") && td.defName != "HH_PinballTable") return null;
            var info = new PlayInfo
            {
                Def = td, Giver = g, Kind = kind, Known = km != null,
                Class = km != null ? km.Class : (kind == "Hydrotherapy" || td.defName.IndexOf("Sauna", StringComparison.OrdinalIgnoreCase) >= 0 ? PlayClass.Tub : PlayClass.Machine),
                Source = ours ? "Hearth & Harbor" : km != null ? km.Label : SourceOf(td),
                Electronic = td.GetCompProperties<CompProperties_Power>() != null,
                FixedPrice = td.GetModExtension<ArcadeExtension>()?.price ?? (km != null ? km.Price : 0f),
            };
            return info;
        }

        static string SourceOf(ThingDef td)
        {
            var pack = td.modContentPack;
            if (pack == null || pack.IsOfficialMod) return "vanilla";
            return pack.Name.NullOrEmpty() ? pack.PackageId : pack.Name;
        }

        public static PlayInfo Info(ThingDef def)
        {
            if (def == null) return null;
            EnsureBuilt();
            return play.TryGetValue(def, out var i) ? i : null;
        }

        public static bool IsPlayBuilding(ThingDef def) => Info(def) != null;
        public static bool IsMachine(ThingDef def) => Info(def)?.Class == PlayClass.Machine;
        public static bool IsTub(ThingDef def) => Info(def)?.Class == PlayClass.Tub;

        /// <summary>Does this joy giver make guests use a play building? (any class name; used to broaden the guest joy gate.)</summary>
        public static bool IsPlayGiver(JoyGiverDef g)
        {
            if (g?.jobDef == null || g.thingDefs == null || g.giverClass == null) return false;
            string kind = g.joyKind?.defName ?? "";
            if (excludedKinds.Contains(kind)) return false;
            string gname = g.giverClass.Name;
            foreach (var bad in excludedGiverClasses) if (gname.Contains(bad)) return false;
            EnsureBuilt();
            foreach (var td in g.thingDefs) if (td != null && play.ContainsKey(td)) return true;
            return false;
        }

        /// <summary>The target building of a joy job (the first Building among its targets), or null.</summary>
        public static Building TargetBuilding(Verse.AI.Job job)
        {
            if (job == null) return null;
            if (job.targetA.Thing is Building a) return a;
            if (job.targetB.Thing is Building b) return b;
            if (job.targetC.Thing is Building c) return c;
            return null;
        }

        /// <summary>
        /// Guest joy gate (S5 3.3, PLAN 6.5): a job from a broadened giver (not one of the old class names) must lead to a building in an open venue room
        /// or a guest room; a machine in an arcade room is only used when the guest can pay. Old givers keep their old, free behaviour elsewhere.
        /// </summary>
        public static bool GuestJoyJobOk(Pawn guest, Verse.AI.Job job, bool broadened)
        {
            if (job == null) return true;
            var b = TargetBuilding(job);
            if (b == null || !b.Spawned) return !broadened;
            var v = Venues.At(b.Position, b.Map);
            if (broadened)
            {
                if (!IsPlayBuilding(b.def)) return false;
                bool guestRoom = v != null && v.IsOpenNow;
                if (!guestRoom) guestRoom = GuestRoomHasGuestBed(b);
                if (!guestRoom) return false;
            }
            if (v != null && PaidState.Effective(b, v))
            {
                if (!ArcadePricing.TryPrice(b, v, out var price, out _)) return true;
                if (HSettings.Find(ArcadeSettings.OnlyPaid) != null && !HSettings.GetBool(ArcadeSettings.OnlyPaid)) return true;
                return GuestApi.Budget(guest) >= price;
            }
            return true;
        }

        static bool GuestRoomHasGuestBed(Building b)
        {
            var room = b.GetRoom(); if (room == null || room.PsychologicallyOutdoors) return false;
            foreach (var t in room.ContainedAndAdjacentThings)
                if (t is Building_Bed && Hearth.Guests.GuestBeds.IsGuestBed(t)) return true;
            return false;
        }

        /// <summary>Is any play building of this kind of source present in the loaded defs (for logs and tests)?</summary>
        public static int CountFrom(string source) { EnsureBuilt(); return FoundPerSource.TryGetValue(source, out int n) ? n : 0; }
    }

    /// <summary>"Paid for guests" switch of a building (PLAN 6.5): on inside an arcade (and, for tubs, inside a spa), off elsewhere; the player may flip it per building.</summary>
    public static class PaidState
    {
        public static bool TryOverride(Thing t, out bool on)
        {
            on = false; var d = CityGameComponent.Instance;
            return t != null && d != null && d.PaidOverrides.TryGetValue(t.thingIDNumber, out on);
        }

        public static void SetOverride(Thing t, bool on)
        {
            var d = CityGameComponent.Instance; if (t == null || d == null) return;
            d.PaidOverrides[t.thingIDNumber] = on;
        }

        public static void ClearOverride(Thing t) { CityGameComponent.Instance?.PaidOverrides.Remove(t.thingIDNumber); }

        public static bool ForeignTubsOn => HSettings.Find(ArcadeSettings.ForeignTubs) != null && HSettings.GetBool(ArcadeSettings.ForeignTubs);

        /// <summary>The default without an override.</summary>
        public static bool Default(Thing machine, Venue v)
        {
            if (Hearth.Compat.Dbh.DbhFees.IsFeeFixture(machine)) return Hearth.Compat.Dbh.DbhFees.DefaultPaid(machine);
            if (v?.Type == null) return false;
            if (ArcadeDefs.IsArcadeType(v.Type)) return true;
            var info = ArcadeRules.Info(machine.def);
            // a foreign tub in a spa is the spa's to bill (SpaPaidRoom) and only while "Foreign tubs count in a Spa" is on; with it off the arcade formula must not touch it
            return info != null && info.Class == PlayClass.Tub && ForeignTubsOn && Hearth.Wellness.WellnessBilling.IsSpaVenueType(v.Type);
        }

        public static bool Effective(Thing machine, Venue v)
        {
            if (TryOverride(machine, out bool on)) return on;
            return Default(machine, v);
        }
    }
}
