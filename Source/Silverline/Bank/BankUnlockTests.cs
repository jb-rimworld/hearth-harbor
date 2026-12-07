// SPDX-License-Identifier: MIT
// 1.4.0 wave 1b: the bank's steps of the Guests unlock mode (turnover, days with an account). Group "unlock". Built only with HH_TESTS.
#if HH_TESTS
using System.Collections.Generic;
using System.Linq;
using Hearth;
using Hearth.Insurance;
using Hearth.Testing;
using RimWorld;
using Verse;
using P = Hearth.Testing.UnlockTestState;

namespace Silverline
{
    public sealed class BankUnlockSuite : HearthTestSuite
    {
        public override string Name => "unlock.bank";
        public override ModuleId Module => ModuleId.Bank;

        public override IEnumerable<int> Run(TestContext t)
        {
            var st = P.Begin();
            var c = BankGameComp.Current;
            try
            {
                // ---- the table ----
                var rows = new (string id, string parent, string opens, string need)[]
                {
                    (BankUnlocks.B1, BankUnlocks.InnFirstStep, "SL_Banking", ""), (BankUnlocks.B2, BankUnlocks.B1, "SL_Branches", "bank.turnover:1000"),
                    (BankUnlocks.B3, BankUnlocks.B1, "SL_Credit", "bank.turnover:2000|bank.days:7"), (BankUnlocks.B4, BankUnlocks.B1, "SL_Insurance", "bank.days:10"),
                    (BankUnlocks.B5, BankUnlocks.B4, "SL_Actuarial", "bank.turnover:5000"),
                };
                foreach (var r in rows)
                {
                    var s = UnlockLadder.Get(r.id);
                    t.Check(s != null && s.Group == "bank" && s.Parent == r.parent && s.Opens.Contains(r.opens), r.id + " registered: after " + s?.Parent + ", opens " + r.opens);
                    if (s == null) continue;
                    string ways = string.Join("|", s.Ways.Select(w => string.Join("+", w.Select(n => n.Counter + ":" + n.Need))));
                    t.Check(ways == r.need, r.id + " needs " + r.need + " (is " + ways + ")");
                }
                foreach (var n in new[] { "SL_Banking", "SL_Branches", "SL_Credit", "SL_Insurance", "SL_Actuarial" }) { var p = P.P(n); if (p != null && p.IsFinished) P.Unfinish(p); }

                UnlockLedger.ResetForTests();
                P.SetMode(CoreResearchMode.Guests);
                if (Unlocks.EffectiveMode != CoreResearchMode.Guests)
                {
                    // standalone Silverline or Inn off: the bank follows the tech level and is never locked
                    t.Check(P.P("SL_Banking") == null || Unlocks.IsOpen(P.P("SL_Banking")), "without the Guests mode in effect the bank follows the tech level (" + Unlocks.FallbackReason() + ")");
                    yield break;
                }
                c.TestReset(false);
                var banking = P.P("SL_Banking"); var branches = P.P("SL_Branches"); var credit = P.P("SL_Credit"); var ins = P.P("SL_Insurance"); var act = P.P("SL_Actuarial");
                t.Check(!Unlocks.IsOpen(banking) && !c.LoansUnlocked, "nothing earned: Banking closed, no loans");
                t.Check(Unlocks.Count(BankUnlocks.Days) == 0f && Unlocks.Count(BankUnlocks.Turnover) == 0f, "no account: 0 days, 0 turnover");

                // review 1b: lock reasons name the unlock step, not a hidden research project
                c.OpenAccount(SL_BankDef.Default, true);
                t.Check(!c.CanBorrow(out string loanWhy) && !loanWhy.Contains("research project") && loanWhy == Unlocks.Why(credit), "review 1b: loan lock reason is the unlock reason: " + loanWhy);
                var pol = InsurancePricing.AllPolicies.FirstOrDefault();
                if (pol != null) t.Check(!InsurancePricing.TierUnlocked(pol, CoverTier.Premium, out string insWhy) && !insWhy.Contains("research project") && insWhy == Unlocks.Why(act), "review 1b: insurance lock reason is the unlock reason: " + insWhy);

                // B1 comes with the inn's First regulars
                UnlockLadder.EarnChain(BankUnlocks.InnFirstStep);
                var got = UnlockLadder.Evaluate().Select(s => s.Id).ToList();
                t.Check(got.Contains(BankUnlocks.B1) && Unlocks.IsOpen(banking) && !Unlocks.IsOpen(branches), "B1 with First regulars: Banking open, Branches not yet");

                // turnover: posts into or out of the colony's account
                BT.Fund(Money.FromSilver(600));
                Ledger.Current.Post(BankGameComp.Colony, "world", Money.FromSilver(450), "unlock test");
                t.Check(UnlockKitS.Near(UnlockLedger.Get(BankUnlocks.Turnover), 1050f), "turnover counts deposits and withdrawals: " + UnlockLedger.Get(BankUnlocks.Turnover));
                Ledger.Current.Post("world", "test:elsewhere", Money.FromSilver(5000), "unlock test");
                Ledger.Current.Post("test:elsewhere", "world", Money.FromSilver(5000), "unlock test");
                t.Check(UnlockKitS.Near(UnlockLedger.Get(BankUnlocks.Turnover), 1050f), "posts that do not touch the account are no turnover");
                got = UnlockLadder.Evaluate().Select(s => s.Id).ToList();
                t.Check(got.Contains(BankUnlocks.B2) && !got.Contains(BankUnlocks.B3) && Unlocks.IsOpen(branches) && !Unlocks.IsOpen(credit), "1,050 turnover: B2 (Branches), not B3");

                // days with an account: B3 by its second way, B4
                BT.Jump(60000 * 7 + 100);
                t.Check(Unlocks.Count(BankUnlocks.Days) >= 7f, "days with an account: " + Unlocks.Count(BankUnlocks.Days));
                got = UnlockLadder.Evaluate().Select(s => s.Id).ToList();
                t.Check(got.Contains(BankUnlocks.B3) && Unlocks.IsOpen(credit) && c.LoansUnlocked && !Unlocks.IsOpen(ins), "7 days: B3 (Credit, loans), Insurance not yet");
                BT.Jump(60000 * 3);
                got = UnlockLadder.Evaluate().Select(s => s.Id).ToList();
                t.Check(got.Contains(BankUnlocks.B4) && Unlocks.IsOpen(ins) && !Unlocks.IsOpen(act), "10 days: B4 (Insurance), Actuarial waits for 5,000 turnover");
                t.Check((UnlockLadder.NextLine("bank") ?? "").Contains("/5000"), "next bank unlock: " + UnlockLadder.NextLine("bank"));
                BT.Fund(Money.FromSilver(4000));
                got = UnlockLadder.Evaluate().Select(s => s.Id).ToList();
                t.Check(got.Contains(BankUnlocks.B5) && Unlocks.IsOpen(act), "5,050 turnover: B5 (Actuarial)");

                // seeding an old save: journal turnover, a loan → Credit, policies → Insurance
                UnlockLedger.ResetForTests();
                BankUnlocks.Seed();
                t.Check(UnlockLedger.Get(BankUnlocks.Turnover) > 0f, "seeding reads the turnover the journal remembers: " + UnlockLedger.Get(BankUnlocks.Turnover));

                // review final (unlocks-05): turnover is customer activity only - not the opening balance, loan principal, interest or fees
                UnlockLedger.ResetForTests();
                var led = Ledger.Current;
                BankUnlocks.PostQuiet(led, "world", BankGameComp.Colony, Money.FromSilver(5000), L.T("Memo.ScenBalance", "Opening balance"));
                BankUnlocks.PostQuiet(led, BankGameComp.LoansAccount, BankGameComp.Colony, Money.FromSilver(2000), L.T("Memo.Loan", "Loan {0}", 1), true);
                BankUnlocks.PostQuiet(led, "world", BankGameComp.Colony, Money.FromSilver(50), L.T("Memo.Interest", "Interest"));
                BankUnlocks.PostQuiet(led, BankGameComp.Colony, "world", Money.FromSilver(10), L.T("Memo.AccountFee", "Account fee"));
                led.Post(BankGameComp.LoansAccount, BankGameComp.Colony, Money.FromSilver(300), "loan principal posted directly", true);
                t.Check(UnlockKitS.Near(UnlockLedger.Get(BankUnlocks.Turnover), 0f), "opening balance, loan principal, interest and fees are no turnover: " + UnlockLedger.Get(BankUnlocks.Turnover));
                led.Post("world", BankGameComp.Colony, Money.FromSilver(40), L.T("Memo.Deposit", "Deposit (silver)"));
                t.Check(UnlockKitS.Near(UnlockLedger.Get(BankUnlocks.Turnover), 40f), "a deposit is: " + UnlockLedger.Get(BankUnlocks.Turnover));
                // the same when seeding an old save from the journal (memos only)
                double expect = 0, all = 0; foreach (var e in led.Journal) if (e != null && e.From != e.To && (e.From == BankGameComp.Colony || e.To == BankGameComp.Colony) && e.Amount.Micro > 0) { all += e.Amount.Silver; if (BankUnlocks.IsCustomerActivity(e)) expect += e.Amount.Silver; }
                UnlockLedger.ResetForTests();
                BankUnlocks.Seed();
                float seeded = UnlockLedger.Get(BankUnlocks.Turnover);
                t.Check(UnlockKitS.Near(seeded, (float)expect) && seeded <= (float)all - 7000f, "seeding leaves out the opening balance, loans, interest and fees: " + seeded + " (customer activity " + expect + ")");
            }
            finally
            {
                c?.TestReset(false);
                st.End();
            }
        }
    }

    static class UnlockKitS
    {
        public static bool Near(float a, float b) => System.Math.Abs(a - b) < 0.01f;
    }
}
#endif
