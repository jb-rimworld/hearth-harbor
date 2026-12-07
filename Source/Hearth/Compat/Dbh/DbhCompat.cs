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
using Hearth.City;

namespace Hearth.Compat.Dbh
{
    public enum DbhFeeScope { Off = 0, VenueRoomsOnly = 1, AllPublic = 2 }
    public enum DbhFixture { None, Toilet, Shower, Bath }

    /// <summary>Settings of the paid DBH amenities (registered only while Dubs Bad Hygiene is active: without it nothing of this shows, N08).</summary>
    public static class DbhSettings
    {
        public const string FeeToilet = "compat.dbh.feeToilet", FeeShower = "compat.dbh.feeShower", FeeBath = "compat.dbh.feeBath";
        public const string Scope = "compat.dbh.feeScope", RefuseWhenBroke = "compat.dbh.refuseWhenBroke", GuestNodes = "compat.dbh.guestNodes";

        public static void Register()
        {
            const ModuleId M = ModuleId.Inn;
            HSettings.Silver(M, "Paid amenities (Dubs Bad Hygiene)", FeeToilet, 2, 0, 20, "Toilet fee", "What a guest pays for one toilet visit (0 = free). Needs Dubs Bad Hygiene.");
            HSettings.Silver(M, "Paid amenities (Dubs Bad Hygiene)", FeeShower, 4, 0, 30, "Shower fee", "What a guest pays for one shower (0 = free).");
            HSettings.Silver(M, "Paid amenities (Dubs Bad Hygiene)", FeeBath, 8, 0, 60, "Bath fee", "What a guest pays for one bath (0 = free).");
            HSettings.Enum(M, "Paid amenities (Dubs Bad Hygiene)", Scope, DbhFeeScope.VenueRoomsOnly, "Where the fees apply",
                "Venue rooms only: fixtures in a venue room, or in a small bathroom whose door opens into one. Bathrooms of guest rooms stay free (they are in the room price). All public: every fixture outside a bedroom. Off: no fees. A building's own 'Paid for guests' switch overrides this.");
            HSettings.Bool(M, "Paid amenities (Dubs Bad Hygiene)", RefuseWhenBroke, true, "Guests who cannot pay look elsewhere", "A guest without the money does not use a paid fixture. Someone in urgent need uses it anyway, free and unhappy.");
            HSettings.Bool(M, "Paid amenities (Dubs Bad Hygiene)", GuestNodes, true, "Guests use toilets and showers", "Adds the Dubs Bad Hygiene toilet and washing behaviour to what a staying guest does (otherwise guests ignore the plumbing).", nerd: true);
        }
    }

    /// <summary>Reflection handles on Dubs Bad Hygiene (and its Lite version, which shares the class names). Nothing here references BadHygiene.dll.</summary>
    public static class DbhTypes
    {
        public static bool Active => ModsConfig.IsActive("Dubwise.DubsBadHygiene") || ModsConfig.IsActive("Dubwise.DubsBadHygiene.Lite");

        static bool resolved;
        public static Type Fixture, ToiletDriver, ShowerDriver, BathDriver, BladderNeed, UseToiletGiver, HaveWashGiver;
        static MethodInfo working, pawnAllowed;
        static PropertyInfo fixtureProp;

        public static bool Resolved { get { Resolve(); return Fixture != null; } }

        public static void Resolve()
        {
            if (resolved || !Active) return;
            resolved = true;
            try
            {
                Fixture = AccessTools.TypeByName("DubsBadHygiene.Building_AssignableFixture");
                ToiletDriver = AccessTools.TypeByName("DubsBadHygiene.JobDriver_UseToilet");
                ShowerDriver = AccessTools.TypeByName("DubsBadHygiene.JobDriver_takeShower");
                BathDriver = AccessTools.TypeByName("DubsBadHygiene.JobDriver_takeBath");
                BladderNeed = AccessTools.TypeByName("DubsBadHygiene.Need_Bladder");
                UseToiletGiver = AccessTools.TypeByName("DubsBadHygiene.JobGiver_UseToilet");
                HaveWashGiver = AccessTools.TypeByName("DubsBadHygiene.JobGiver_HaveWash");
                if (Fixture != null)
                {
                    working = AccessTools.Method(Fixture, "Working");
                    pawnAllowed = AccessTools.Method(Fixture, "PawnAllowed", new[] { typeof(Pawn) });
                    fixtureProp = AccessTools.Property(Fixture, "fixture");
                }
                if (Fixture == null) HLog.Warn("Compat", "Dubs Bad Hygiene is active but Building_AssignableFixture was not found: paid amenities are off");
                else HLog.Info("Compat", $"DBH found: paid amenities active (fixture base {Fixture.FullName}, toilet driver {(ToiletDriver != null)}, shower {(ShowerDriver != null)}, bath {(BathDriver != null)}, bladder need {(BladderNeed != null)})");
            }
            catch (Exception e) { HLog.Error("Compat", "Could not resolve Dubs Bad Hygiene types", e); Fixture = null; }
        }

        public static MethodInfo PawnAllowedMethod { get { Resolve(); return pawnAllowed; } }

        /// <summary>Does the fixture work right now (water, sewage, power)? Unknown = yes.</summary>
        public static bool Works(Thing f)
        {
            Resolve();
            if (working == null || f == null) return true;
            try { var r = working.Invoke(f, new object[] { 0f }); return r is AcceptanceReport rep ? rep.Accepted : true; }
            catch (Exception e) { HLog.Once("dbh.working", LogLevel.Debug, "Compat", "DBH Working() could not be asked: " + e.Message); return true; }
        }

        static readonly Dictionary<ThingDef, DbhFixture> kinds = new Dictionary<ThingDef, DbhFixture>();

        public static DbhFixture KindOf(Thing f)
        {
            var d = f?.def; if (d == null || !Active) return DbhFixture.None;
            if (kinds.TryGetValue(d, out var k)) return k;
            Resolve();
            k = DbhFixture.None;
            if (Fixture != null && d.thingClass != null && Fixture.IsAssignableFrom(d.thingClass))
            {
                string fx = null;
                try { fx = fixtureProp?.GetValue(f, null)?.ToString(); } catch (Exception) { fx = null; }
                string cn = d.thingClass.Name;
                if (fx == "Toilet") k = DbhFixture.Toilet;
                else if (cn.IndexOf("shower", StringComparison.OrdinalIgnoreCase) >= 0) k = DbhFixture.Shower;
                else if (fx == "Bath") k = DbhFixture.Bath;
            }
            kinds[d] = k;
            return k;
        }

        public static float Bladder(Pawn p)
        {
            if (BladderNeed == null || p?.needs == null) return 1f;
            foreach (var n in p.needs.AllNeeds) if (n.GetType() == BladderNeed) return n.CurLevel;
            return 1f;
        }

        public static bool HasBladder(Pawn p) => BladderNeed != null && p?.needs != null && p.needs.AllNeeds.Any(n => n.GetType() == BladderNeed);

        public static void Clear() { kinds.Clear(); }
    }

    /// <summary>The fee rules of DBH toilets, showers and baths (PLAN 6.5 / S5 4.3).</summary>
    public static class DbhFees
    {
        public const float UrgentBladder = 0.1f;

        public static bool IsFeeFixture(Thing t) => t != null && DbhTypes.Active && DbhTypes.KindOf(t) != DbhFixture.None;

        public static Money Fee(DbhFixture k)
        {
            if (HSettings.Find(DbhSettings.FeeToilet) == null) return Money.Zero;
            switch (k)
            {
                case DbhFixture.Toilet: return HSettings.GetSilver(DbhSettings.FeeToilet);
                case DbhFixture.Shower: return HSettings.GetSilver(DbhSettings.FeeShower);
                case DbhFixture.Bath: return HSettings.GetSilver(DbhSettings.FeeBath);
                default: return Money.Zero;
            }
        }

        public static Money Reference(DbhFixture k) => k == DbhFixture.Toilet ? Money.FromSilver(2) : k == DbhFixture.Shower ? Money.FromSilver(4) : Money.FromSilver(8);

        // ---- where the fee applies (scope) -------------------------------------------------------------------------------
        sealed class Entry { public int Tick; public Venue Venue; public bool Private; }
        static readonly Dictionary<int, Entry> cache = new Dictionary<int, Entry>();
        public static void Clear() { cache.Clear(); DbhTypes.Clear(); refused.Clear(); }

        static Entry Look(Thing f)
        {
            int now = Find.TickManager.TicksGame;
            if (cache.TryGetValue(f.thingIDNumber, out var e) && now - e.Tick < 250 && now >= e.Tick) return e;
            if (cache.Count > 600) cache.Clear();
            e = new Entry { Tick = now };
            var map = f.Map;
            e.Venue = Venues.At(f.Position, map);
            var room = f.GetRoom();
            if (room != null && !room.PsychologicallyOutdoors)
            {
                foreach (var t in room.ContainedAndAdjacentThings)
                    if (t is Building_Bed && (Hearth.Guests.GuestBeds.IsGuestBed(t) || (t is Building_Bed b && b.OwnersForReading.Count > 0))) { e.Private = true; break; }
                // a small room that opens into a venue belongs to it only when it is a bathroom: never a bedroom with an ensuite (guest or colonist)
                if (e.Venue == null && !e.Private && room.CellCount <= 30 && IsBathroom(map, room)) e.Venue = VenueBehindDoor(map, room);
            }
            cache[f.thingIDNumber] = e;
            return e;
        }

        /// <summary>A bathroom: no bed of any kind, and a room role of DBH's bathroom/restroom kind, or nothing in it but hygiene fixtures (plus doors, lamps and pipes).</summary>
        public static bool IsBathroom(Map map, Room room)
        {
            bool anyFixture = false, other = false;
            foreach (var c in room.Cells)
            {
                var list = map.thingGrid.ThingsListAtFast(c);
                for (int i = 0; i < list.Count; i++)
                {
                    var t = list[i];
                    if (t is Building_Bed) return false;
                    if (t.def.category != ThingCategory.Building) continue;
                    if (DbhTypes.Fixture != null && DbhTypes.Fixture.IsAssignableFrom(t.GetType())) { anyFixture = true; continue; }
                    if (t is Building_Door || t.def.passability == Traversability.Standable || t.TryGetComp<CompGlower>() != null) continue;
                    other = true;
                }
            }
            string role = room.Role?.defName ?? "";
            if (role.IndexOf("Bath", StringComparison.OrdinalIgnoreCase) >= 0 || role.IndexOf("Restroom", StringComparison.OrdinalIgnoreCase) >= 0 || role.IndexOf("Toilet", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return anyFixture && !other;
        }

        /// <summary>A small bathroom whose door opens into a venue room belongs to that venue.</summary>
        static Venue VenueBehindDoor(Map map, Room room)
        {
            foreach (var c in room.Cells)
                for (int i = 0; i < 4; i++)
                {
                    var door = (c + GenAdj.CardinalDirections[i]).GetDoor(map);
                    if (door == null) continue;
                    for (int j = 0; j < 4; j++)
                    {
                        var other = door.Position + GenAdj.CardinalDirections[j];
                        if (!other.InBounds(map) || other.GetRoom(map) == room) continue;
                        var v = Venues.At(other, map);
                        if (v != null) return v;
                    }
                }
            return null;
        }

        public static Venue VenueOf(Thing f) => f?.Map == null ? null : Look(f).Venue;

        public static DbhFeeScope Scope => HSettings.Find(DbhSettings.Scope) == null ? DbhFeeScope.Off : HSettings.GetEnum<DbhFeeScope>(DbhSettings.Scope);

        /// <summary>Default of the per-fixture "Paid for guests" switch from the scope setting.</summary>
        public static bool DefaultPaid(Thing f)
        {
            if (f == null || !f.Spawned) return false;
            var scope = Scope;
            if (scope == DbhFeeScope.Off) return false;
            var e = Look(f);
            if (scope == DbhFeeScope.VenueRoomsOnly) return e.Venue != null;
            return !e.Private;
        }

        public static bool Effective(Thing f) => PaidState.Effective(f, f.Spawned ? Venues.At(f.Position, f.Map) : null);

        /// <summary>Is a fee due for this guest at this fixture? (kind, fee > 0, the fixture's switch is on).</summary>
        public static bool FeeDue(Thing f, out DbhFixture kind, out Money fee)
        {
            fee = Money.Zero; kind = DbhFixture.None;
            if (!Modules.On(ModuleId.Inn) || !IsFeeFixture(f) || !f.Spawned) return false;
            kind = DbhTypes.KindOf(f); fee = Fee(kind);
            return fee.Micro > 0 && Effective(f);
        }

        // ---- gate: who may use it -----------------------------------------------------------------------------------------
        public static bool GateRefuses(Thing f, Pawn p, out string reason)
        {
            reason = null;
            if (!Modules.On(ModuleId.Inn) || p == null || p.Faction == Faction.OfPlayer) return false;
            if (HSettings.Find(DbhSettings.RefuseWhenBroke) == null || !HSettings.GetBool(DbhSettings.RefuseWhenBroke)) return false;
            if (!GuestApi.IsGuest(p)) return false;
            if (!FeeDue(f, out var kind, out var fee)) return false;
            if (kind == DbhFixture.Toilet && DbhTypes.Bladder(p) <= UrgentBladder) return false;   // urgent: they use it free (Pay handles the rest)
            if (!Remembered(p, f) && GuestApi.Budget(p) >= fee) return false;                     // a remembered refusal: the payment failed although the budget looked fine
            reason = "HH.Dbh.CannotPay".TranslateOr("Costs {0} silver.").Replace("{0}", fee.Silver.ToString("0.#"));
            return true;
        }

        // ---- refusals: remembered so the think node does not pick the same fixture again at once ---------------------------
        public const int RefusalMemoryTicks = 2500;
        static readonly Dictionary<long, int> refused = new Dictionary<long, int>();
        static long RefKey(Pawn p, Thing f) => ((long)p.thingIDNumber << 32) | (uint)f.thingIDNumber;

        public static void Remember(Pawn p, Thing f)
        {
            if (p == null || f == null) return;
            int now = Find.TickManager.TicksGame;
            if (refused.Count > 400) foreach (var k in refused.Where(kv => now - kv.Value > RefusalMemoryTicks || kv.Value > now).Select(kv => kv.Key).ToList()) refused.Remove(k);
            refused[RefKey(p, f)] = now;
        }

        public static bool Remembered(Pawn p, Thing f)
        {
            if (p == null || f == null || !refused.TryGetValue(RefKey(p, f), out int at)) return false;
            int now = Find.TickManager.TicksGame;
            if (now - at <= RefusalMemoryTicks && now >= at) return true;
            refused.Remove(RefKey(p, f)); return false;
        }

        // ---- pay: at the start of the use toil ---------------------------------------------------------------------------
        public static int Charges, FreeUses, Refusals;

        public static void Pay(JobDriver d)
        {
            var pawn = d.pawn; var f = d.job?.targetA.Thing;
            if (pawn == null || f == null || !GuestApi.IsGuest(pawn)) return;
            if (!FeeDue(f, out var kind, out var fee)) return;
            if (!DbhTypes.Works(f)) return;                                    // no water, no power, blocked: nothing to charge for
            var data = CityGameComponent.Instance;
            if (data != null && data.IsJobPaid(d.job.loadID)) return;          // paid (or settled) before a save: never twice for one job
            data?.MarkJobPaid(d.job.loadID);
            var info = GuestApi.Info(pawn);
            string what = kind == DbhFixture.Toilet ? "toilet" : kind == DbhFixture.Shower ? "shower" : "bath";
            if (GuestApi.ChargeGuest(pawn, fee, "restroom", "Restroom: " + what))
            {
                Charges++;
                CityGameComponent.Instance?.Record("restroom", fee);
                CityPricing.ApplyPriceThought(pawn, info, fee, Reference(kind), "Restroom");
                Snippet(pawn, "Paid", fee, 1);
                return;
            }
            if (!ResolveFailedCharge(pawn, f, kind, fee)) d.EndJobWith(JobCondition.Incompletable);
        }

        /// <summary>
        /// The charge failed at the use toil. true = the use goes ahead, free and with a small malus: an urgent toilet, a setting that lets broke guests
        /// in ("Guests who cannot pay look elsewhere" off), or no gate on this DBH version (then the refusal could not keep the guest away). false = the
        /// job ends, and the refusal is remembered for this guest and fixture so the gate keeps them from picking it again right away.
        /// </summary>
        public static bool ResolveFailedCharge(Pawn pawn, Thing f, DbhFixture kind, Money fee)
        {
            bool urgent = kind == DbhFixture.Toilet && DbhTypes.Bladder(pawn) <= UrgentBladder;
            bool gateOn = HSettings.Find(DbhSettings.RefuseWhenBroke) != null && HSettings.GetBool(DbhSettings.RefuseWhenBroke);
            bool gated = DbhPatchState.Applied.Contains(typeof(Patch_DbhGate));
            if (urgent || !gateOn || !gated)
            {
                FreeUses++;
                GuestApi.AddSatisfaction(pawn, -2 * CityPricing.PointsToSatisfaction, urgent ? "Restroom: could not afford the toilet" : "Restroom: could not afford the fee");
                Snippet(pawn, "Broke", fee, 3);
                return true;
            }
            Refusals++;
            Remember(pawn, f);
            return false;
        }

        static readonly string[] paidEn =
        {
            "Paid {0} silver to use the toilet. I will mention it.",
            "A pay toilet. {0} silver. I have seen everything now.",
            "The facilities cost {0} silver. Clean, though.",
        };
        static readonly string[] brokeEn =
        {
            "Could not afford the restroom. Some things should be free.",
            "Out of coin and in urgent need. The attendant looked away. Thank you.",
        };

        /// <summary>A line for the guest's stay log (the departure report and the reviews pick up the most telling one).</summary>
        static void Snippet(Pawn pawn, string kind, Money fee, int prio)
        {
            var rec = Hearth.Guests.GuestRegistry.Instance?.Get(pawn); if (rec == null) return;
            var pool = kind == "Paid" ? paidEn : brokeEn;
            int i = JRand.Stream("dbh.snippet").Range(0, pool.Length);
            rec.Log(("HH.Dbh.Snippet." + kind + "." + i).TranslateOr(pool[i]).Replace("{0}", fee.Silver.ToString("0.#")), prio);
        }
    }

    // ===================================================================================================================
    // Harmony: the three drivers and the gate. Applied from OnDefsLoaded (all assemblies are known by then) or at startup if DBH is already loaded.
    // ===================================================================================================================
    static class DbhPatchState
    {
        public static readonly HashSet<Type> Applied = new HashSet<Type>();
        public static readonly Type[] All = { typeof(Patch_DbhGate), typeof(Patch_DbhPay), typeof(Patch_DbhGuestNeeds) };

        public static void EnsureApplied()
        {
            if (!DbhTypes.Active || !DbhTypes.Resolved) return;
            foreach (var t in All)
            {
                if (Applied.Contains(t)) continue;
                try { HearthMod.Harmony.CreateClassProcessor(t).Patch(); }
                catch (Exception e) { HLog.Error("Compat", "DBH patch " + t.Name + " skipped", e.InnerException ?? e); }
            }
        }
    }

    [HarmonyPatch]
    static class Patch_DbhGate
    {
        static bool Prepare() { if (!DbhTypes.Active || !DbhTypes.Resolved || DbhTypes.PawnAllowedMethod == null) return false; DbhPatchState.Applied.Add(typeof(Patch_DbhGate)); return true; }
        static MethodBase TargetMethod() => DbhTypes.PawnAllowedMethod;

        static void Postfix(Thing __instance, Pawn p, ref AcceptanceReport __result)
        {
            if (!__result.Accepted || p == null || p.Faction == Faction.OfPlayer) return;
            if (DbhFees.GateRefuses(__instance, p, out var why)) __result = new AcceptanceReport(why);
        }
    }

    /// <summary>
    /// SPIKE FINDING (1.4.0): Dubs Bad Hygiene gives visiting guests (HostFaction null, not prisoner, not colonist) no bladder and no hygiene need, so
    /// its toilet and washing behaviour never fires for them. With "Guests use toilets and showers" on we say yes for our guests, after DBH's own answer.
    /// </summary>
    [HarmonyPatch(typeof(Pawn_NeedsTracker), "ShouldHaveNeed")]
    static class Patch_DbhGuestNeeds
    {
        static bool Prepare() { if (!DbhTypes.Active || !DbhTypes.Resolved) return false; DbhPatchState.Applied.Add(typeof(Patch_DbhGuestNeeds)); return true; }
        static readonly FieldInfo pawnField = AccessTools.Field(typeof(Pawn_NeedsTracker), "pawn");

        [HarmonyPriority(Priority.Last)]
        static void Postfix(Pawn_NeedsTracker __instance, ref bool __result, NeedDef nd)
        {
            if (__result || nd == null || (nd.defName != "Bladder" && nd.defName != "Hygiene")) return;
            if (!Modules.On(ModuleId.Inn) || HSettings.Find(DbhSettings.GuestNodes) == null || !HSettings.GetBool(DbhSettings.GuestNodes)) return;
            var pawn = pawnField?.GetValue(__instance) as Pawn;
            if (pawn == null || pawn.Faction == null || pawn.Faction == Faction.OfPlayerSilentFail || !pawn.RaceProps.Humanlike || !pawn.RaceProps.EatsFood) return;
            if (pawn.DevelopmentalStage == DevelopmentalStage.Baby || pawn.DevelopmentalStage == DevelopmentalStage.Newborn) return;
            if (!GuestApi.IsGuest(pawn)) return;
            __result = true;
        }
    }

    [HarmonyPatch]
    static class Patch_DbhPay
    {
        static bool Prepare() { if (!DbhTypes.Active || !DbhTypes.Resolved) return false; DbhPatchState.Applied.Add(typeof(Patch_DbhPay)); return true; }

        static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (var t in new[] { DbhTypes.ToiletDriver, DbhTypes.ShowerDriver, DbhTypes.BathDriver })
            {
                var m = t == null ? null : AccessTools.Method(t, "MakeNewToils");
                if (m != null) yield return m;
            }
        }

        static void Postfix(JobDriver __instance, ref IEnumerable<Toil> __result)
        {
            if (!Modules.On(ModuleId.Inn)) return;
            __result = Wrap(__result, __instance);
        }

        /// <summary>Puts the payment in front of the fourth toil: all three drivers go (fail check, reserve, walk) and then use the fixture.</summary>
        static IEnumerable<Toil> Wrap(IEnumerable<Toil> toils, JobDriver d)
        {
            int i = 0;
            foreach (var t in toils)
            {
                if (i == 3) yield return PayToil(d);
                yield return t;
                i++;
            }
        }

        static Toil PayToil(JobDriver d)
        {
            var t = Hearth.City.Toils.Make("HH_Pay");
            t.defaultCompleteMode = ToilCompleteMode.Instant;
            t.initAction = () => Guard.Run(ModuleId.Inn, "Dbh.Pay", () => DbhFees.Pay(d));
            return t;
        }
    }

    /// <summary>Wiring: settings (only with DBH), the think nodes that make guests use the plumbing, the patches.</summary>
    public sealed class DbhCompatModule : HearthModuleBase
    {
        public override ModuleId Id => ModuleId.Inn;

        public override void RegisterSettings() { if (DbhTypes.Active) DbhSettings.Register(); }

        public override void GameTick(int t)
        {
            if (!DbhTypes.Active || t % 600 != 123 || !DbhTypes.Resolved || DbhTypes.BladderNeed == null) return;
            if (HSettings.Find(DbhSettings.GuestNodes) == null || !HSettings.GetBool(DbhSettings.GuestNodes)) return;
            Guard.Run(ModuleId.Inn, "Dbh.GuestNeeds", () =>
            {
                foreach (var map in Find.Maps)
                    foreach (var g in GuestApi.GuestsOn(map).ToList())
                        if (g.needs != null && !DbhTypes.HasBladder(g)) g.needs.AddOrRemoveNeedsAsAppropriate();
            });
        }

        public override void OnGameStarted() { DbhFees.Clear(); }
        public override void OnGameLoaded() { DbhFees.Clear(); }

        public override void OnDefsLoaded()
        {
            if (!DbhTypes.Active) return;
            DbhTypes.Resolve();
            if (!DbhTypes.Resolved) return;
            DbhPatchState.EnsureApplied();
            InsertThinkNodes();
        }

        /// <summary>Adds the DBH toilet and washing givers to the guest duty (once; a missing type or node is logged and skipped).</summary>
        public static int InsertThinkNodes()
        {
            var duty = DefDatabase<DutyDef>.GetNamedSilentFail("HH_GuestStay");
            var root = duty?.thinkNode as ThinkNode_Priority;
            if (root == null || root.subNodes == null) { HLog.Once("dbh.duty", LogLevel.Warn, "Compat", "Duty HH_GuestStay not found: guests will not use DBH fixtures"); return 0; }
            int added = 0, at = Math.Min(2, root.subNodes.Count);
            foreach (var giver in new[] { DbhTypes.UseToiletGiver, DbhTypes.HaveWashGiver })
            {
                if (giver == null) continue;
                if (root.subNodes.Any(n => n is ThinkNode_Tagger tg && tg.subNodes != null && tg.subNodes.Any(s => s != null && s.GetType() == giver))) continue;
                try
                {
                    var node = (ThinkNode)Activator.CreateInstance(giver);
                    var tagger = new ThinkNode_Tagger { subNodes = new List<ThinkNode> { node } };
                    AccessTools.Field(typeof(ThinkNode_Tagger), "tagToGive")?.SetValue(tagger, JobTag.SatisfyingNeeds);
                    AccessTools.Method(typeof(ThinkNode), "ResolveSubnodesAndRecur")?.Invoke(tagger, null);
                    root.subNodes.Insert(at++, tagger);
                    added++;
                }
                catch (Exception e) { HLog.Warn("Compat", "Could not add " + giver.Name + " to the guest duty: " + e.Message); }
            }
            if (added > 0) HLog.Info("Compat", $"DBH: {added} think node(s) added to the guest duty (toilet / washing)");
            return added;
        }

        public override IEnumerable<string> Diagnosis()
        {
            if (!DbhTypes.Active) yield break;
            yield return $"Dubs Bad Hygiene: {(DbhTypes.Resolved ? "found" : "types missing")}; fees: charged {DbhFees.Charges}, free (urgent) {DbhFees.FreeUses}, refused {DbhFees.Refusals}; scope {DbhFees.Scope}";
        }
    }
}
