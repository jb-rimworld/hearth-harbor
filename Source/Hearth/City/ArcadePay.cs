// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace Hearth.City
{
    /// <summary>What a kind of paid room charges for a play building (the arcade, the spa for foreign tubs, ...). The joy hook asks the room of the venue.</summary>
    public interface IPaidRoom
    {
        string Id { get; }
        /// <summary>Does this room type handle this machine in that venue (null venue = a machine outside every venue)? Later registrations win.</summary>
        bool Applies(Venue v, Thing machine);
        /// <summary>The price for one play. false / zero price = free. category is the ledger and statistics category.</summary>
        bool TryQuote(Pawn guest, Thing machine, Venue v, out Money price, out string category, out string memo);
        /// <summary>After a successful charge (statistics, attendant, day-pass bookkeeping ...).</summary>
        void Charged(Pawn guest, Thing machine, Venue v, Money price);
    }

    public static class PaidRooms
    {
        static readonly List<IPaidRoom> rooms = new List<IPaidRoom>();
        public static void Register(IPaidRoom r) { if (r == null) return; rooms.RemoveAll(x => x.Id == r.Id); rooms.Add(r); }
        public static IPaidRoom For(Venue v, Thing machine)
        {
            for (int i = rooms.Count - 1; i >= 0; i--) if (rooms[i].Applies(v, machine)) return rooms[i];
            return null;
        }
    }

    /// <summary>Arcade pricing as a paid room. Also the default for a play building the owner switched to "paid" outside any venue.</summary>
    public sealed class ArcadePaidRoom : IPaidRoom
    {
        public string Id => "arcade";
        public bool Applies(Venue v, Thing machine) => true;

        public bool TryQuote(Pawn guest, Thing machine, Venue v, out Money price, out string category, out string memo)
        {
            category = "arcade"; memo = "Arcade: " + machine.def.label; price = Money.Zero;
            var info = ArcadeRules.Info(machine.def); if (info == null) return false;
            price = ArcadePricing.Price(machine, v);
            return price.Micro > 0;
        }

        public void Charged(Pawn guest, Thing machine, Venue v, Money price)
        {
            CityGameComponent.Instance?.Record("arcade", price);
            CityGameComponent.Instance?.MarkVisit(guest, "arcade");
            var info = GuestApi.Info(guest);
            CityPricing.ApplyPriceThought(guest, info, price, ArcadePricing.Reference, "Arcade", v != null && ArcadeDefs.IsArcadeType(v.Type) ? ArcadeScan.Quality(ArcadeScan.Spots(machine.Map).FirstOrDefault(s => s.Venue == v) ?? new ArcadeSpot()) : 1.0);
            var att = ArcadePricing.Attendant(machine);
            if (att != null)
            {
                Venues.NoteServed(att);
                float bonus = HSettings.Get(ArcadeSettings.AttendantBonus);
                if (bonus > 0f) GuestApi.AddSatisfaction(guest, 0.02f * bonus, "Arcade: the attendant was around");
            }
            if (info != null && ArcadeDefs.Purpose != null && info.Purpose == ArcadeDefs.Purpose) GuestApi.FocusDone(guest);
        }
    }

    /// <summary>
    /// Pays for play buildings (PLAN 6.5): ONE postfix on JoyUtility.JoyTickCheckEnd (1.6/1.7: with the tick delta; 1.5: without). A guest pays once per
    /// job, after 180 ticks of play; colonists never pay, they enjoy an arcade (thought) instead.
    /// </summary>
    public static class ArcadePay
    {
        public const int EngageTicks = 180;
        sealed class Latch { public int Ticks, Seen; public bool Done; }
        static readonly Dictionary<int, Latch> latches = new Dictionary<int, Latch>();
        public static int Charges, Refusals, FreeUses;

        /// <summary>Clears the in-memory latches (a new or loaded game). The paid jobs live in <see cref="CityGameComponent.PaidJobs"> and survive the load on purpose.</summary>
        public static void Reset() { latches.Clear(); Charges = Refusals = FreeUses = 0; }

        public static int Prune()
        {
            int now = Find.TickManager.TicksGame; int n = 0;
            List<int> dead = null;
            foreach (var kv in latches) if (now - kv.Value.Seen > 3000 || now < kv.Value.Seen) (dead ?? (dead = new List<int>())).Add(kv.Key);
            if (dead != null) foreach (var k in dead) { latches.Remove(k); n++; }
            n += CityGameComponent.Instance?.PrunePaidJobs() ?? 0;
            return n;
        }

        public static int Tracked => latches.Count;

        public static void OnJoyTick(Pawn pawn, int delta, Building machine)
        {
            if (pawn == null || machine == null || !Modules.On(ModuleId.CityLife)) return;
            var job = pawn.CurJob; if (job == null) return;
            bool colonist = pawn.Faction == Faction.OfPlayer;
            if (colonist) { if (!pawn.IsColonist || ArcadeDefs.EnjoyedArcade == null) return; }
            else if (!GuestApi.IsGuest(pawn)) return;
            int id = job.loadID;
            if (!latches.TryGetValue(id, out var l)) latches[id] = l = new Latch { Done = CityGameComponent.Instance?.IsJobPaid(id) ?? false };   // paid before a save: never again
            l.Seen = Find.TickManager.TicksGame;
            if (l.Done) return;
            l.Ticks += Math.Max(1, delta);
            if (l.Ticks < EngageTicks) return;
            l.Done = true;
            Guard.Run(ModuleId.CityLife, "ArcadePay.Settle", () => Settle(pawn, machine, colonist, id));
        }

        /// <summary>The setting "Unpaid guests keep off paid machines" (default on).</summary>
        public static bool OnlyPaid => HSettings.Find(ArcadeSettings.OnlyPaid) == null || HSettings.GetBool(ArcadeSettings.OnlyPaid);

        static void Settle(Pawn pawn, Building machine, bool colonist, int jobId)
        {
            if (!machine.Spawned) return;
            var v = Venues.At(machine.Position, machine.Map);
            if (colonist)
            {
                if (v != null && ArcadeDefs.IsArcadeType(v.Type) && ArcadeRules.IsPlayBuilding(machine.def) && pawn.needs?.mood != null)
                    pawn.needs.mood.thoughts.memories.TryGainMemory(ArcadeDefs.EnjoyedArcade);
                return;
            }
            if (!PaidState.Effective(machine, v)) return;
            var room = PaidRooms.For(v, machine); if (room == null) return;
            if (!room.TryQuote(pawn, machine, v, out var price, out var category, out var memo) || price.Micro <= 0) return;
            if (!GuestApi.ChargeGuest(pawn, price, category, memo))
            {
                if (!OnlyPaid)
                {
                    // "Unpaid guests keep off paid machines" is off: a broke guest plays for free, nothing happens to them
                    FreeUses++;
                    CityGameComponent.Instance?.MarkVisit(pawn, "arcade");
                    return;
                }
                Refusals++;
                GuestApi.AddSatisfaction(pawn, -2 * CityPricing.PointsToSatisfaction, memo + ": could not pay");
                CityGameComponent.Instance?.MarkVisit(pawn, "arcade");
                pawn.jobs?.EndCurrentJob(JobCondition.Incompletable);
                return;
            }
            Charges++;
            CityGameComponent.Instance?.MarkJobPaid(jobId);
            room.Charged(pawn, machine, v, price);
        }
    }

    [HarmonyPatch]
    static class Patch_ArcadePay
    {
        static MethodBase TargetMethod()
        {
#if RW16PLUS
            return AccessTools.Method(typeof(JoyUtility), "JoyTickCheckEnd", new[] { typeof(Pawn), typeof(int), typeof(JoyTickFullJoyAction), typeof(float), typeof(Building) });
#else
            return AccessTools.Method(typeof(JoyUtility), "JoyTickCheckEnd", new[] { typeof(Pawn), typeof(JoyTickFullJoyAction), typeof(float), typeof(Building) });
#endif
        }

#if RW16PLUS
        static void Postfix(Pawn __0, int __1, Building __4) => ArcadePay.OnJoyTick(__0, __1, __4);
#else
        static void Postfix(Pawn __0, Building __3) => ArcadePay.OnJoyTick(__0, 1, __3);
#endif
    }

    /// <summary>The joy givers of the arcade/spa activities look only at buildings of one room (the venue's).</summary>
    [HarmonyPatch(typeof(JoyGiver_InteractBuilding), "CanInteractWith")]
    static class Patch_ArcadeFilter
    {
        /// <summary>While an arcade/spa activity asks a giver for a machine of its room, the check is ours: vanilla rejects things of the player's faction for visitors of another faction (IsPoliticallyProper), which is exactly the guest we are serving.</summary>
        static bool Prefix(JoyGiver_InteractBuilding __instance, Pawn pawn, Thing t, ref bool __result)
        {
            if (ArcadeFilter.Room == null) return true;
            __result = false;
            if (t == null || pawn == null || !t.Spawned || t.GetRoom() != ArcadeFilter.Room) return false;
            if (ArcadeFilter.Machine != null && t != ArcadeFilter.Machine) return false;   // the machine that was priced and checked for affordability
            if (!pawn.CanReserve(t, Math.Max(1, __instance.def.jobDef.joyMaxParticipants)) || t.IsForbidden(pawn) || t.Fogged() || !t.IsSociallyProper(pawn)) return false;
            var power = t.TryGetComp<CompPowerTrader>(); if (power != null && !power.PowerOn) return false;
            if (__instance.def.unroofedOnly && t.Position.Roofed(t.Map)) return false;
            __result = true;
            return false;
        }

        static void Postfix(ref bool __result, Thing t)
        {
            if (!__result || ArcadeFilter.Room == null) return;
            if (t == null || t.GetRoom() != ArcadeFilter.Room || (ArcadeFilter.Machine != null && t != ArcadeFilter.Machine)) __result = false;
        }
    }

    /// <summary>"Paid for guests" on every play building (and, via the DBH adapter, on toilets, showers and baths).</summary>
    [HarmonyPatch(typeof(Building), nameof(Building.GetGizmos))]
    static class Patch_PaidGizmo
    {
        static IEnumerable<Gizmo> Postfix(IEnumerable<Gizmo> __result, Building __instance)
        {
            foreach (var g in __result) yield return g;
            if (!Modules.On(ModuleId.CityLife) || __instance.Faction != Faction.OfPlayer || !__instance.Spawned) yield break;
            Gizmo extra = null;
            try { if (PaidGizmo.Relevant(__instance)) extra = PaidGizmo.For(__instance); } catch (Exception e) { HLog.Once("arcade.gizmo", LogLevel.Warn, "Arcade", "Paid-for-guests gizmo failed: " + e.Message); }
            if (extra != null) yield return extra;
        }
    }

    public static class PaidGizmo
    {
        public static bool Applies(Thing t) => ArcadeRules.IsPlayBuilding(t.def) || Hearth.Compat.Dbh.DbhFees.IsFeeFixture(t);

        static int relFrame = -1, relMap = -1; static bool relHosting;

        /// <summary>
        /// N08: the switch shows only where it can matter: the building stands inside a venue, it already has an owner override, or the colony hosts guests
        /// (a venue sign or a guest bed exists, or guests are on the map). A pool table in a colony that never hosts anyone gets no new button.
        /// </summary>
        public static bool Relevant(Thing t)
        {
            if (t == null || !t.Spawned) return false;
            if (!Applies(t)) return false;
            if (PaidState.TryOverride(t, out _)) return true;
            var map = t.Map;
            if (Venues.At(t.Position, map) != null) return true;
            return ColonyHosts(map);
        }

        /// <summary>Venue signs, guest beds or guests on the map (looked at once per few frames: the gizmo row is drawn every frame).</summary>
        public static bool ColonyHosts(Map map)
        {
            if (map == null) return false;
            int f = UnityEngine.Time.frameCount;
            if (relMap == map.uniqueID && f - relFrame < 30 && f >= relFrame) return relHosting;
            relMap = map.uniqueID; relFrame = f;
            bool yes = Venues.All(map).Count > 0;
            if (!yes && Hearth.Shell.HearthUI.GuestBedProbe != null) yes = Guard.Run(ModuleId.Core, "Arcade.GuestBedProbe", () => Hearth.Shell.HearthUI.GuestBedProbe(map), false);
            if (!yes && Hearth.Shell.HearthUI.GuestsViaInn) yes = GuestApi.GuestsOn(map).Any();
            relHosting = yes;
            return yes;
        }

        /// <summary>Forgets the cached answer (tests).</summary>
        public static void ForgetHosting() { relMap = -1; relFrame = -1; }

        public static Gizmo For(Thing t)
        {
            if (!Applies(t)) return null;
            var thing = t;
            return new Command_Toggle
            {
                defaultLabel = "HH.Arcade.Paid".TranslateOr("Paid for guests"),
                defaultDesc = "HH.Arcade.PaidDesc".TranslateOr("Guests pay to use this. On by default inside an arcade (or a spa, for tubs); off elsewhere. Colonists never pay."),
                icon = TexCommand.ForbidOff,
                isActive = () => PaidState.Effective(thing, Venues.At(thing.Position, thing.Map)),
                toggleAction = () =>
                {
                    var v = Venues.At(thing.Position, thing.Map);
                    bool now = !PaidState.Effective(thing, v);
                    if (now == PaidState.Default(thing, v)) PaidState.ClearOverride(thing); else PaidState.SetOverride(thing, now);
                },
            };
        }
    }
}
