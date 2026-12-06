// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace Hearth.City
{
    /// <summary>Arcade settings (key prefix city.arcade).</summary>
    public static class ArcadeSettings
    {
        public const string BasePrice = "city.arcadeBasePrice";
        public const string MediaPrice = "city.arcadeMediaPrice";
        public const string CulturePrice = "city.arcadeCulturePrice";
        public const string SelfService = "city.arcadeSelfService";
        public const string MinMachines = "city.arcadeMinMachines";
        public const string CooldownHours = "city.arcadeCooldownHours";
        public const string Weight = "city.arcadeWeight";
        public const string OnlyPaid = "city.arcadeOnlyPaid";
        public const string AttendantBonus = "city.arcadeAttendantBonus";
        public const string ForeignTubs = "wellness.includeForeignTubs";

        public static void Register()
        {
            const ModuleId M = ModuleId.CityLife;
            HSettings.Silver(M, "Arcade", BasePrice, 3, 0, 30, "Arcade price per play", "What a guest pays for one play on a game machine (before the machine's quality and power factor and the venue's price factor). The automatic price stays between 2 and 30 silver.");
            HSettings.Silver(M, "Arcade", MediaPrice, 2, 0, 30, "Arcade price: screens and socials", "Base price for televisions, karaoke and other social or screen machines.");
            HSettings.Silver(M, "Arcade", CulturePrice, 4, 0, 30, "Arcade price: music and calm", "Base price for pianos, orreries and other calm or cultured pastimes.");
            HSettings.Percent(M, "Arcade", SelfService, 0.10f, 0f, 0.5f, "Arcade self-service discount", "Price reduction when no colonist with the Serving work type is in the arcade room.", hardMin: 0f, hardMax: 0.9f);
            HSettings.Int(M, "Arcade", MinMachines, 2, 1, 12, "Machines needed", "A room counts as an arcade when it holds at least this many play buildings.", hardMin: 1, hardMax: 60);
            HSettings.Int(M, "Arcade", CooldownHours, 3, 0, 24, "Hours between arcade visits per guest", "A guest starts at most one arcade session in this time.", hardMin: 0, hardMax: 240);
            HSettings.Float(M, "Arcade", Weight, 1f, 0f, 4f, "Guest interest in the arcade", "How strongly guests want the arcade compared to other activities. 0 = never.", hardMin: 0f, hardMax: 20f);
            HSettings.Bool(M, "Arcade", OnlyPaid, true, "Unpaid guests keep off paid machines", "A guest who cannot pay for a machine in a paid room does not use it for free.");
            HSettings.Percent(M, "Arcade", AttendantBonus, 0.5f, 0f, 1f, "Attendant bonus", "A colonist with the Serving work type in the arcade room (the attendant) removes the self-service discount and adds this share to a guest's satisfaction gain.", hardMin: 0f, hardMax: 2f);
            HSettings.Bool(ModuleId.Wellness, "Prices", ForeignTubs, true, "Foreign tubs, pools and saunas count in a Spa", "Hot tubs, pools and saunas from other mods (Dubs Bad Hygiene, Entertaining Ideas ...) inside a Spa venue are offered to guests and priced like the spa's own facilities.");
        }
    }

    /// <summary>Lazy, null-tolerant references to the arcade defs.</summary>
    public static class ArcadeDefs
    {
        static VenueTypeDef venue; static VisitPurposeDef purpose; static ThoughtDef thought; static ThingDef cabinet, pinball;
        public static VenueTypeDef VenueArcade => venue ?? (venue = DefDatabase<VenueTypeDef>.GetNamedSilentFail("HH_Venue_Arcade"));
        public static VisitPurposeDef Purpose => purpose ?? (purpose = DefDatabase<VisitPurposeDef>.GetNamedSilentFail("HH_Purpose_Arcade"));
        public static ThoughtDef EnjoyedArcade => thought ?? (thought = DefDatabase<ThoughtDef>.GetNamedSilentFail("HH_EnjoyedArcade"));
        public static ThingDef Cabinet => cabinet ?? (cabinet = DefDatabase<ThingDef>.GetNamedSilentFail("HH_ArcadeCabinet"));
        public static ThingDef Pinball => pinball ?? (pinball = DefDatabase<ThingDef>.GetNamedSilentFail("HH_PinballTable"));
        public static bool IsArcadeType(VenueTypeDef t) => t != null && t == VenueArcade;
    }

    /// <summary>Price of one play (S5 3.2): base by joy kind x quality/power tier x venue factors x (self-service discount), clamped to 2..30 silver (archotech 45).</summary>
    public static class ArcadePricing
    {
        public static Money Reference => Money.FromSilver(3);

        public static double BaseSilver(PlayInfo info)
        {
            if (info.Class == PlayClass.Tub) return Hearth.Wellness.WellnessSettings.PriceOf(Hearth.Wellness.WellnessKind.HotTub).Silver;
            switch (info.Kind)
            {
                case "Television": case "Social": return HSettings.Get(ArcadeSettings.MediaPrice);
                case "HighCulture": case "Meditative": return HSettings.Get(ArcadeSettings.CulturePrice);
                default: return HSettings.Get(ArcadeSettings.BasePrice);
            }
        }

        /// <summary>The automatic price of a machine for the given venue (null venue = no venue factors). Zero when the building is not a play building.</summary>
        public static Money Price(Thing machine, Venue v)
        {
            var info = ArcadeRules.Info(machine?.def);
            if (info == null) return Money.Zero;
            double silver;
            if (info.FixedPrice > 0f) silver = info.FixedPrice;
            else
            {
                if (BaseSilver(info) <= 0.0) return Money.Zero;   // the owner set this class free
                double tier = Mathf.Clamp(machine.def.GetStatValueAbstract(StatDefOf.JoyGainFactor), 0.5f, 2f) * (info.Electronic ? 1.5 : 1.0);
                silver = BaseSilver(info) * tier;
            }
            silver = Math.Round(silver * 2.0) / 2.0;
            if (v != null)
            {
                silver *= v.Type != null ? Math.Max(0f, v.Type.priceFactor) : 1f;
                silver *= v.Comp != null ? Math.Max(0f, v.Comp.priceFactor) : 1f;
            }
            if (Attendant(machine) == null) silver *= 1.0 - HSettings.Get(ArcadeSettings.SelfService);
            double max = machine.def.techLevel == TechLevel.Archotech || machine.def.defName.IndexOf("Archotech", StringComparison.OrdinalIgnoreCase) >= 0 ? 45.0 : 30.0;
            silver = Math.Max(2.0, Math.Min(max, silver));
            return Money.FromSilver(silver);
        }

        /// <summary>The colonist with the Serving work type standing in the machine's room (the attendant), or null.</summary>
        public static Pawn Attendant(Thing machine) => Hearth.Wellness.WellnessBilling.AttendantIn(machine);

        /// <summary>The price a paid room asks for this machine (any venue type), false when the machine is free or not a play building.</summary>
        public static bool TryPrice(Thing machine, Venue v, out Money price, out string category, Pawn guest = null)
        {
            price = Money.Zero; category = "arcade";
            var room = PaidRooms.For(v, machine);
            return room != null && room.TryQuote(guest, machine, v, out price, out category, out _) && price.Micro > 0;
        }

        public static bool CanAfford(Pawn guest, Thing machine)
        {
            var v = Venues.At(machine.Position, machine.Map);
            if (!PaidState.Effective(machine, v)) return true;
            if (!TryPrice(machine, v, out var price, out _)) return true;
            return GuestApi.Budget(guest) >= price;
        }
    }

    public sealed class ArcadeSpot { public Venue Venue; public List<Thing> Machines = new List<Thing>(); }

    /// <summary>Finds the arcades of a map (venue type + the play buildings in the room). Cached per map for 250 ticks.</summary>
    public static class ArcadeScan
    {
        sealed class Entry { public int Tick = -99999; public List<Venue> Source; public List<ArcadeSpot> Spots = new List<ArcadeSpot>(); }
        static readonly Dictionary<int, Entry> cache = new Dictionary<int, Entry>();
        public static void MarkDirty(Map map) { if (map != null) cache.Remove(map.uniqueID); }
        public static void Clear() => cache.Clear();

        public static List<ArcadeSpot> Spots(Map map)
        {
            if (map == null || ArcadeDefs.VenueArcade == null) return new List<ArcadeSpot>();
            int now = Find.TickManager.TicksGame;
            var venues = Venues.All(map);
            if (cache.TryGetValue(map.uniqueID, out var e) && now - e.Tick < 250 && now >= e.Tick && ReferenceEquals(e.Source, venues)) return e.Spots;
            e = new Entry { Tick = now, Source = venues };
            for (int i = 0; i < venues.Count; i++)
            {
                var v = venues[i];
                if (v.Type != ArcadeDefs.VenueArcade || v.Room == null) continue;
                var s = new ArcadeSpot { Venue = v };
                MachinesIn(map, v.Room, s.Machines);
                e.Spots.Add(s);
            }
            cache[map.uniqueID] = e;
            return e.Spots;
        }

        /// <summary>Play buildings (machines only, no tubs) of the player in a room.</summary>
        public static void MachinesIn(Map map, Room room, List<Thing> into)
        {
            var seen = new HashSet<int>();
            foreach (var c in room.Cells)
            {
                var list = map.thingGrid.ThingsListAtFast(c);
                for (int i = 0; i < list.Count; i++)
                {
                    var t = list[i];
                    if (t.def.category != ThingCategory.Building || t.Faction != Faction.OfPlayer || !seen.Add(t.thingIDNumber)) continue;
                    if (ArcadeRules.IsMachine(t.def)) into.Add(t);
                }
            }
        }

        public static bool Usable(Thing m, Pawn guest)
        {
            if (m == null || !m.Spawned || m.IsBurning()) return false;
            var power = m.TryGetComp<CompPowerTrader>(); if (power != null && !power.PowerOn) return false;
            var fl = m.TryGetComp<CompFlickable>(); if (fl != null && !fl.SwitchIsOn) return false;
            if (guest != null && (m.IsForbidden(guest) || !guest.CanReach(m, PathEndMode.Touch, Danger.None))) return false;
            return true;
        }

        public static List<Thing> UsableMachines(ArcadeSpot s, Pawn guest) => s.Machines.Where(m => Usable(m, guest)).ToList();

        public static bool IsOpen(ArcadeSpot s) => CityScan.IsOpenForBusiness(s.Venue);
        public static bool Ready(ArcadeSpot s) => s.Machines.Count(m => Usable(m, null)) >= HSettings.GetInt(ArcadeSettings.MinMachines);
        public static double Quality(ArcadeSpot s) => 0.8 + 0.4 * Math.Min(1.0, s.Machines.Count / 8.0);
    }

    /// <summary>Guests play the machines of an arcade venue (activity "city.arcade"); the payment happens through the joy hook (ArcadePay).</summary>
    public sealed class ArcadeActivity : CityActivity, IPurposeActivity
    {
        public override string Id => "city.arcade";
        protected override string Kind => "arcade";
        protected override int CooldownTicks => CitySettings.HoursToTicks(ArcadeSettings.CooldownHours);
        public VisitPurposeDef Purpose => ArcadeDefs.Purpose;

        protected override float DesireCore(Pawn guest, GuestInfo info)
        {
            float weight = HSettings.Get(ArcadeSettings.Weight);
            if (weight <= 0f || (guest.needs?.joy != null && guest.needs.joy.CurLevel > 0.85f)) return 0f;   // visitors may lack the joy need: then they play on whim
            float best = 0f;
            foreach (var s in ArcadeScan.Spots(guest.Map))
            {
                if (!ArcadeScan.IsOpen(s) || !ArcadeScan.Ready(s)) continue;
                Money cheapest = Money.Zero; bool any = false;
                foreach (var m in s.Machines)
                {
                    if (!ArcadeScan.Usable(m, null) || !ArcadeScan.Usable(m, guest)) continue;
                    if (!ArcadePricing.TryPrice(m, s.Venue, out var p, out _)) continue;
                    if (!any || p < cheapest) cheapest = p;
                    any = true;
                }
                if (!any || GuestApi.Budget(guest) < cheapest) continue;
                double buy = CityPricing.BuyChance(guest, info, cheapest, ArcadePricing.Reference, "arcade", ArcadeScan.Quality(s));
                float dist = guest.Position.DistanceTo(s.Venue.Sign.Position);
                best = Mathf.Max(best, 0.5f * (float)buy * weight / (1f + dist / 40f));
            }
            if (best > 0f && !guest.DevelopmentalStage.Adult()) best *= 1.4f;
            if (best > 0f && info.Purpose == ArcadeDefs.Purpose) best *= 2f;   // came for it
            return best;
        }

        public override Job TryGiveJob(Pawn guest, GuestInfo info)
        {
            if (!CityAccess.Level1) return null;
            foreach (var s in ArcadeScan.Spots(guest.Map).OrderBy(x => guest.Position.DistanceToSquared(x.Venue.Sign.Position)))
            {
                if (!ArcadeScan.IsOpen(s) || !ArcadeScan.Ready(s)) continue;
                var machines = ArcadeScan.UsableMachines(s, guest)
                    .Where(m => ArcadePricing.TryPrice(m, s.Venue, out var p, out _) && GuestApi.Budget(guest) >= p).ToList();
                // weighted by (joy gain / price): the good cheap machine is played more often
                while (machines.Count > 0)
                {
                    var m = machines.RandomElementByWeight(x => Math.Max(0.1f, x.def.GetStatValueAbstract(StatDefOf.JoyGainFactor)) / Math.Max(1f, (float)ArcadePricing.Price(x, s.Venue).Silver));
                    machines.Remove(m);
                    var job = JobFor(guest, m, s.Venue);
                    if (job == null) continue;
                    CityGameComponent.Instance?.MarkVisit(guest, "arcade");
                    return job;
                }
            }
            return null;
        }

        /// <summary>Asks the machine's own joy giver for a job (so every mod's own driver works) and accepts it only when it leads into the venue room.</summary>
        public static Job JobFor(Pawn guest, Thing machine, Venue v)
        {
            var info = ArcadeRules.Info(machine.def);
            var worker = info?.Giver?.Worker; if (worker == null) return null;
            try
            {
                ArcadeFilter.Room = v.Room;
                var job = worker.TryGiveJob(guest);
                if (job == null) return null;
                var b = ArcadeRules.TargetBuilding(job);
                if (b == null || !b.Spawned || b.GetRoom() != v.Room) return null;
                job.playerForced = false;
                return job;
            }
            catch (Exception e) { HLog.Once("arcade.giver." + info.Giver.defName, LogLevel.Warn, "Arcade", $"Joy giver {info.Giver.defName} failed: {e.Message}"); return null; }
            finally { ArcadeFilter.Room = null; }
        }
    }

    /// <summary>The arcade as a reason for day visitors to come (HH_Purpose_Arcade).</summary>
    public sealed class ArcadeDraw : IDayDraw
    {
        public string Id => "city.arcade";
        public ModuleId Module => ModuleId.CityLife;
        public VisitPurposeDef Purpose => ArcadeDefs.Purpose;

        ArcadeSpot Best(Map map)
        {
            ArcadeSpot best = null; int n = -1;
            foreach (var s in ArcadeScan.Spots(map))
            {
                if (!CityAccess.Level1 || !ArcadeScan.IsOpen(s) || !ArcadeScan.Ready(s)) continue;
                int c = s.Machines.Count(m => ArcadeScan.Usable(m, null));
                if (c > n) { n = c; best = s; }
            }
            return best;
        }

        public float Quality(Map map) { var s = Best(map); return s == null ? 0f : Mathf.Clamp01((float)(ArcadeScan.Quality(s) - 0.8) / 0.4f * 0.7f + 0.3f); }
        public float Capacity(Map map) { var s = Best(map); return s == null ? 0f : Mathf.Min(0.5f, 0.15f + 0.04f * s.Machines.Count); }
        public bool OpenSoon(Map map)
        {
            var s = Best(map); if (s == null) return false;
            int h = GenLocalDate.HourOfDay(map);
            return s.Venue.Comp.IsOpenAt((h + 1) % 24) || s.Venue.Comp.IsOpenAt(h);
        }
        public float Weight(Map map) => HSettings.Get(ArcadeSettings.Weight);
    }

    /// <summary>While set, the joy givers of play buildings only see buildings in this room (the arcade or spa activity asks a giver for a machine in its venue).</summary>
    public static class ArcadeFilter
    {
        public static Room Room;
    }

    /// <summary>Wiring of the arcade and the paid-room rules (shares the City Life module id; found by reflection like every module).</summary>
    public sealed class ArcadeModule : HearthModuleBase
    {
        public override ModuleId Id => ModuleId.CityLife;

        public override void RegisterSettings() => ArcadeSettings.Register();

        public override void OnDefsLoaded()
        {
            ArcadeRules.Rebuild();
            GuestActivities.Register(new ArcadeActivity());
            DayDraws.Register(new ArcadeDraw());
            PaidRooms.Register(new ArcadePaidRoom());
            PaidRooms.Register(new Hearth.Wellness.SpaPaidRoom());
            HLog.Info("Arcade", $"Arcade ready: {ArcadeRules.Count} play building(s) recognised ({string.Join(", ", ArcadeRules.FoundPerSource.OrderBy(x => x.Key).Select(x => x.Key + " " + x.Value))})");
        }

        public override void OnGameStarted() { ArcadeScan.Clear(); ArcadePay.Reset(); }
        public override void OnGameLoaded() { ArcadeScan.Clear(); ArcadePay.Reset(); }

        public override void GameTick(int t)
        {
            if (t % 600 == 311) Guard.Run(ModuleId.CityLife, "ArcadePay.Prune", () => ArcadePay.Prune());
        }

        public override IEnumerable<string> Diagnosis()
        {
            yield return $"Arcade: {ArcadeRules.Count} play building defs recognised; paid-for-guests overrides {CityGameComponent.Instance?.PaidOverrides.Count ?? 0}";
            var map = Find.CurrentMap;
            if (map == null) yield break;
            foreach (var s in ArcadeScan.Spots(map)) yield return $"  {s.Venue.Comp.DisplayName}: {s.Machines.Count} machine(s), {(ArcadeScan.IsOpen(s) ? "open" : "closed")}";
        }
    }
}
