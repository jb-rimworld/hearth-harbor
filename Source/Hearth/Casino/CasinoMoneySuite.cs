// SPDX-License-Identifier: MIT
#if HH_TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Hearth.CasinoMath;
using Hearth.Testing;

namespace Hearth.Casino.Tests
{
    /// <summary>
    /// 1.2.2: where the casino money goes, played as Julius' colony (inn income in the till, several machines, default reserve).
    /// The house takes no float from the till, guests bet more than the minimum, the night's result is settled with the till right
    /// before the nightly deposit (takings in, a loss paid out, a debt the till cannot pay waits), and an old float comes back once.
    /// </summary>
    public sealed class CasinoMoneySuite : HearthTestSuite
    {
        public override string Name => "casino.money";
        public override ModuleId Module => ModuleId.Casino;
        public override int MaxTicks => 30000;

        public override IEnumerable<int> Run(TestContext t)
        {
            var map = t.Map; var ledger = Ledger.Current; var cc = CasinoComponent.Get();
            HSettings.Reset(HSettings.Find(CS.HouseFloat));
            HSettings.Set(CS.RoundsSlot, 120);
            foreach (var old in CasinoBank.AllDevices(map).ToList()) if (old.parent != null && !old.parent.Destroyed) old.parent.Destroy();
            foreach (var s0 in cc.Sessions.ToList()) CasinoEngine.EndSession(s0, "test reset");
            var col = Kit.Colonist(t);
            var machines = new List<CompCasinoGame>();
            for (int i = 0; i < 3; i++)
            {
                var m = Kit.Spawn(t, CasinoDefOf.HH_SlotMachine, Rot4.South, col.Position + new IntVec3(i * 3, 0, 0));
                if (m == null) continue;
                Kit.Power(m);
                var comp = m.TryGetComp<CompCasinoGame>(); comp.Volatility = SlotVolatility.Low; machines.Add(comp);
            }
            t.Check(machines.Count == 3, "three slot machines spawned");
            if (machines.Count < 3) yield break;
            string account = CasinoBank.HouseAccountFor(machines[0].parent, out _, out string label);
            t.Check(machines.All(m => CasinoBank.HouseAccountFor(m.parent, out _, out _) == account), "the machines share one house");
            var house = cc.HouseOf(account, map, label);
            string till = Payments.ColonyTill(map);

            // a clean house: settle whatever earlier suites left, then pay any debt
            Payments.CreditColony(map, Money.FromSilver(5000), "test: inn income");
            CasinoBank.Sweep(house);
            t.Check(CasinoBank.Result(account).Micro == 0, "house starts settled: " + CasinoBank.Result(account).ToStringShort());

            // 1) an old save: a float of 300 taken from the till before 1.2.2 comes back once
            ledger.Post(till, account, Money.FromSilver(300), "Casino float from the till", false, "casino");
            cc.FloatReturned = false;
            Money tillA = ledger.Balance(till);
            CasinoBank.ReturnOldFloat();
            t.Check((ledger.Balance(till) - tillA) == Money.FromSilver(300), "old float went back to the till: " + (ledger.Balance(till) - tillA).ToStringShort());
            t.Check(cc.FloatReturned, "the float is returned only once (flag set)");
            CasinoBank.ReturnOldFloat();
            t.Check(ledger.Balance(till) - tillA == Money.FromSilver(300), "a second call moves nothing");

            // 2) the bet limit at the default pace: three machines, reserve 300, low volatility
            HSettings.Reset(HSettings.Find(CS.RoundsSlot));
            double cap = CasinoBank.MaxStake(machines[0], SessionKind.Guest);
            double oldCap = HouseRisk.MaxBet(0, machines[0].SigmaPerStake, CS.RoundsPerHour(CasinoGame.Slots) * 4.0, 3);   // 1.2.1: no float in the drawer yet
            t.Note($"guest bet cap at 40 spins/h: {cap:0.00} silver (1.2.1 with an empty drawer: {Math.Max(oldCap, CS.F(CS.MinBet)):0.00}, with a full float {HouseRisk.MaxBet(300, machines[0].SigmaPerStake, 160, 3):0.00})");
            t.Check(cap >= 4 * CS.F(CS.MinBet), "guests may bet well above the minimum bet: " + cap.ToString("0.00"));
            t.Check(cap <= CS.F(CS.MaxBet) + 1e-9, "the table maximum still applies");
            HSettings.Set(CS.RoundsSlot, 120);

            // 3) guests gamble: the till is never touched while they play
            Money tillBefore = ledger.Balance(till);
            int tillEntries0 = ledger.Journal.Count(e => e.From == till || e.To == till);
            var guests = Kit.Visitors(t, 3, 400, machines[0].parent.Position);
            t.Check(guests.Count == 3, "three visitors");
            if (guests.Count < 3) yield break;
            foreach (var g in guests) { var info = GuestApi.Info(g); if (info != null) info.Budget = Money.FromSilver(400); }
            yield return 10;
            int silverBefore = guests.Sum(Kit.Silver);
            long staked0 = machines.Sum(m => m.StakedMicro); long rounds0 = machines.Sum(m => (long)m.Rounds);
            int started = 0;
            for (int step = 0; step < 140 && machines.Sum(m => (long)m.Rounds) - rounds0 < 300; step++)
            {
                foreach (var g in guests)
                    if (g.Spawned && !g.Dead && g.CurJob?.def != CasinoDefOf.HH_PlayCasino && cc.SessionOf(g) == null && Kit.StartGuestJob(g)) started++;
                yield return 60;
            }
            foreach (var m in machines) m.GuestsAllowed = false;
            for (int i = 0; i < 80 && cc.Sessions.Count > 0; i++) yield return 60;
            foreach (var m in machines) m.GuestsAllowed = true;
            long rounds = machines.Sum(m => (long)m.Rounds) - rounds0; double staked = (machines.Sum(m => m.StakedMicro) - staked0) / (double)Money.PerSilver;
            t.Check(started >= 1 && rounds >= 50, $"guests played: {started} sessions, {rounds} spins");
            double avg = rounds > 0 ? staked / rounds : 0;
            t.Note($"average guest stake {avg:0.00} silver over {rounds} spins, {staked:0.0} staked");
            t.Check(avg >= 2.0 * CS.F(CS.MinBet), "average stake is above twice the minimum bet: " + avg.ToString("0.00"));
            t.Check(cc.Sessions.Count == 0, "all sessions settled");
            t.Check(ledger.Balance(till) == tillBefore, "the till did not pay anything while guests played: " + (ledger.Balance(till) - tillBefore).ToStringShort());
            t.Check(ledger.Journal.Count(e => e.From == till || e.To == till) == tillEntries0, "no till booking during play (no float, no cover)");
            double guestLoss = silverBefore - guests.Sum(Kit.Silver);
            Money result = CasinoBank.Result(account);
            t.Check(Math.Abs(guestLoss - result.Silver) < 0.01, $"what guests lost ({guestLoss:0.##}) is the house result ({result.ToStringShort()})");

            // 4) midnight: the result is settled with the till right before it is emptied
            Money tillPre = ledger.Balance(till);
            CasinoBank.SettleBeforeFlush(map);
            t.Check(CasinoBank.Result(account).Micro == 0 || ledger.Balance(till).Micro == 0, "house settled at midnight: " + CasinoBank.Result(account).ToStringShort());
            t.Check(ledger.Balance(till) - tillPre == result, $"the till changed by exactly the house result: {(ledger.Balance(till) - tillPre).ToStringShort()} vs {result.ToStringShort()}");
            t.Check(ledger.SumAll() == 0, "ledger sums to zero");

            // 5) the nightly flush settles the casino first, so its takings go with the same deposit
            ledger.Post("world", account, Money.FromSilver(40), "test: a winning night");
            house.Dirty = true;
            Tills.FlushAll();
            t.Check(CasinoBank.Result(account).Micro == 0, "the flush settled the house first");
            t.Check(ledger.Balance(till).Micro < Money.PerSilver, "the takings left with the nightly deposit (till emptied): " + ledger.Balance(till).ToStringShort());

            // 6) a losing night bigger than the till: the till pays what it has, the rest waits for the next settlement
            Payments.CreditColony(map, Money.FromSilver(100), "test: inn income");
            Money tillNow = ledger.Balance(till);
            ledger.Post(account, "world", Money.FromSilver(250), "test: a losing night", allowNegative: true);
            house.Dirty = true;
            CasinoBank.SettleBeforeFlush(map);
            t.Check(ledger.Balance(till).Micro == 0, "the till paid what it had: " + tillNow.ToStringShort());
            t.Check(CasinoBank.Result(account) == -(Money.FromSilver(250) - tillNow), "the rest is house debt: " + CasinoBank.Result(account).ToStringShort());
            t.Check(house.Dirty, "the debt waits for the next settlement");
            double backing = CasinoBank.Backing(account);
            t.Check(Math.Abs(backing - (CS.F(CS.HouseFloat) + CasinoBank.Result(account).Silver)) < 0.01, "bets are backed by the reserve minus the debt: " + backing.ToString("0.##"));
            Payments.CreditColony(map, Money.FromSilver(1000), "test: next day's income");
            CasinoBank.SettleBeforeFlush(map);
            t.Check(CasinoBank.Result(account).Micro == 0 && !house.Dirty, "the debt was paid at the next settlement");
            t.Check(ledger.SumAll() == 0, "ledger sums to zero at the end");

            foreach (var g in guests) if (g.Spawned) g.Destroy();
            foreach (var m in machines) if (!m.parent.Destroyed) m.parent.Destroy();
            HSettings.Reset(HSettings.Find(CS.RoundsSlot));
        }
    }
    /// <summary>1.2.2 on a loaded save from 1.2.1 or older (LOAD=…): the old float went back to the till once at load.</summary>
    public sealed class CasinoLoadedFloatSuite : HearthTestSuite
    {
        public override string Name => "casino.money.loaded";
        public override ModuleId Module => ModuleId.Casino;
        public override int MaxTicks => 3000;

        public override IEnumerable<int> Run(TestContext t)
        {
            yield return 30;
            var cc = CasinoComponent.Get(); var ledger = Ledger.Current;
            t.Check(cc != null && ledger != null, "casino and ledger loaded");
            if (cc == null || ledger == null) yield break;
            t.Note("loaded save: " + (Environment.GetEnvironmentVariable("HH_TEST_LOAD") ?? "(none)") + ", houses: " + string.Join(", ", cc.Houses.Select(h => h.Account + " result " + CasinoBank.Result(h.Account).ToStringShort())));
            t.Check(cc.FloatReturned, "the old float was handled at load");
            foreach (var m in Find.Maps)
                foreach (var d in CasinoBank.AllDevices(m))
                {
                    bool ok = d.GuestUsable(out string why);
                    t.Note($"{d.parent.LabelCap} at {d.parent.Position}: guests {(ok ? "welcome" : "refused: " + why)}, bet cap {CasinoBank.MaxStake(d, SessionKind.Guest):0.00}, rounds so far {d.Rounds}");
                }
            foreach (var h in cc.Houses)
                if (Find.Maps.Any(m => m.uniqueID == h.MapId))
                    t.Check(!CasinoBank.Result(h.Account).IsPositive, h.Account + ": nothing of the old float is left in the drawer (" + CasinoBank.Result(h.Account).ToStringShort() + ")");
            var back = ledger.Journal.Where(e => e.Memo != null && e.Memo.StartsWith("Casino: drawer cash returned")).ToList();
            foreach (var e in back) t.Note($"returned {e.Amount.ToStringShort()} from {e.From} to {e.To}");
            t.Check(ledger.SumAll() == 0, "ledger sums to zero");
            for (int i = 0; i < 10; i++) yield return 250;
            t.Check(ledger.Journal.All(e => e.Memo == null || !e.Memo.StartsWith("Casino float")) || ledger.Journal.Last(e => e.Memo != null && e.Memo.StartsWith("Casino float")).Tick < Find.TickManager.TicksGame - 2500, "no new float taken from the till after load");
        }
    }
}
#endif
