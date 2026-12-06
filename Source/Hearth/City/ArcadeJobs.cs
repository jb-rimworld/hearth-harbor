// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Hearth.Compat.Dbh;
using LudeonTK;

namespace Hearth.City
{
    /// <summary>Colonists and guests walk up to an arcade machine and play standing at its interaction cell.</summary>
    public class JoyGiver_HHArcade : JoyGiver_InteractBuilding
    {
        protected override Job TryGivePlayJob(Pawn pawn, Thing t)
        {
            var cell = StandCell(t, pawn);
            if (!cell.IsValid) return null;
            return JobMaker.MakeJob(def.jobDef, t, cell);
        }

        public static IntVec3 StandCell(Thing t, Pawn pawn)
        {
            var map = t.Map;
            var c = t.InteractionCell;
            if (c.IsValid && c.InBounds(map) && c.Standable(map) && pawn.CanReserve(c)) return c;
            foreach (var n in GenAdj.CellsAdjacent8Way(t).OrderBy(x => x.DistanceToSquared(pawn.Position)))
                if (n.InBounds(map) && n.Standable(map) && n.GetEdifice(map) == null && pawn.CanReserveAndReach(n, PathEndMode.OnCell, Danger.None)) return n;
            return IntVec3.Invalid;
        }
    }

    public class JobDriver_HHArcadePlay : JobDriver
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            if (!pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed)) return false;
            return pawn.Reserve(job.targetB, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.EndOnDespawnedOrNull(TargetIndex.A);
            yield return Toils_Goto.GotoCell(TargetIndex.B, PathEndMode.OnCell);
            var play = Toils.Make("Play");
            play.defaultCompleteMode = ToilCompleteMode.Delay;
            play.defaultDuration = Math.Max(600, job.def.joyDuration);
            play.handlingFacing = true;
            play.initAction = () => { pawn.rotationTracker?.FaceTarget(TargetA); };
            Toils.OnTick(play, delta =>
            {
                pawn.rotationTracker?.FaceTarget(TargetA);
                Toils.Comfort(pawn, delta);
                var b = TargetThingA as Building;
                if (b == null) return;
                var power = b.TryGetComp<CompPowerTrader>();
                if (power != null && !power.PowerOn) { EndJobWith(JobCondition.Incompletable); return; }
                // visitors without the joy need: the vanilla check would end the job at once, so tick the payment hook directly (same entry the joy postfix uses)
                if (pawn.needs?.joy == null) ArcadePay.OnJoyTick(pawn, delta, b);
                else Toils.JoyTick(pawn, delta, JoyTickFullJoyAction.EndJob, b);
            });
            play.FailOn(() => TargetThingA is Building b && b.TryGetComp<CompPowerTrader>() is CompPowerTrader p && !p.PowerOn);
            yield return play;
        }
    }

    /// <summary>Setup checklist row of the arcade: play buildings in the room against the "Machines needed" setting.</summary>
    public class ArcadeMachinesCheck : IVenueSetupCheck
    {
        public bool Evaluate(Venue v, VenueRequirement r, out int have, out int need, out string note)
        {
            have = 0; note = null; need = Math.Max(1, HSettings.GetInt(ArcadeSettings.MinMachines));
            if (v?.Room == null) return false;
            var list = new List<Thing>();
            ArcadeScan.MachinesIn(v.Map, v.Room, list);
            have = list.Count(m => ArcadeScan.Usable(m, null));
            int off = list.Count - have;
            if (off > 0) note = "HH.Arcade.NotWorking".TranslateOr("{0} not working (power or switched off)").Replace("{0}", off.ToString());
            return true;
        }
    }

    /// <summary>Developer tooling: what the arcade and the DBH adapter recognise in the loaded mods.</summary>
    public static class ArcadeDebug
    {
        [DebugAction("Hearth & Harbor", "Compat: list play buildings and fixtures", actionType = DebugActionType.Action, allowedGameStates = AllowedGameStates.Playing)]
        internal static void ListPlay() { Log.Message(Report()); }

        public static string Report()
        {
            var sb = new StringBuilder();
            sb.AppendLine("[Hearth & Harbor] Play buildings recognised for arcades and spas");
            var all = ArcadeRules.All.OrderBy(i => i.Source).ThenBy(i => i.Class).ThenBy(i => i.Def.defName).ToList();
            foreach (var g in all.GroupBy(i => i.Source))
            {
                sb.AppendLine($"  {g.Key}: {g.Count()}");
                foreach (var i in g)
                    sb.AppendLine($"    {i.Def.defName,-34} {i.Class,-8} {(i.Known ? "table" : "generic"),-8} joy {(string.IsNullOrEmpty(i.Kind) ? "-" : i.Kind)}{(i.FixedPrice > 0 ? ", fixed " + i.FixedPrice + " silver" : "")}");
            }
            sb.AppendLine("  Without a match are all recreation buildings with a vanilla-style joy giver; the rest (drugs, reading, art) is excluded by rule.");
            if (DbhTypes.Active)
            {
                sb.AppendLine("Dubs Bad Hygiene fixtures (fee kinds)");
                foreach (var d in DefDatabase<ThingDef>.AllDefs.Where(d => d.category == ThingCategory.Building && d.thingClass != null && DbhTypes.Fixture != null && DbhTypes.Fixture.IsAssignableFrom(d.thingClass)).OrderBy(d => d.defName))
                {
                    var k = DbhFixtureOf(d);
                    sb.AppendLine($"    {d.defName,-34} {k}");
                }
            }
            else sb.AppendLine("Dubs Bad Hygiene is not loaded: no restroom fees.");
            return sb.ToString();
        }

        static DbhFixture DbhFixtureOf(ThingDef d)
        {
            try
            {
                var t = ThingMaker.MakeThing(d, GenStuff.DefaultStuffFor(d));
                return DbhTypes.KindOf(t);
            }
            catch (Exception) { return DbhFixture.None; }
        }
    }

}
