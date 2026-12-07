// SPDX-License-Identifier: MIT
using System;
using Hearth;
using Verse;

namespace Silverline
{
    /// <summary>
    /// The bank's own milestones in the Guests unlock mode (1.4.0 PLAN §6.2), from bank-owned data only (Silverline never references Hearth):
    /// Banking opens with the inn's first step (M1), Branches at 1,000 silver turnover through the account, Credit at 2,000 turnover or 7 days
    /// with an account, Insurance at 10 days with an account, Actuarial at 5,000 turnover. Without Hearth (standalone Silverline) the Guests
    /// mode is never in effect and everything follows the tech level.
    /// </summary>
    public static class BankUnlocks
    {
        public const string B1 = "bank.b1", B2 = "bank.b2", B3 = "bank.b3", B4 = "bank.b4", B5 = "bank.b5";
        public const string Turnover = "bank.turnover", Days = "bank.days";
        /// <summary>The inn's first step ("First regulars"); a string only, so Silverline does not need Hearth.</summary>
        public const string InnFirstStep = "inn.m1";

        static bool registered;

        public static void Register()
        {
            if (registered) return;
            registered = true;
            UnlockLadder.RegisterCounter(Turnover, "HH.Unlock.Counter.Turnover", "silver through the account");
            UnlockLadder.RegisterCounter(Days, "HH.Unlock.Counter.BankDays", "days with an account");
            Step(B1, "HH.Unlock.Step.B1", "Bank account", 100, InnFirstStep, "SL_Banking");
            Step(B2, "HH.Unlock.Step.B2", "Steady deposits", 110, B1, "SL_Branches").Way(new UnlockNeed(Turnover, 1000));
            Step(B3, "HH.Unlock.Step.B3", "Creditworthy", 120, B1, "SL_Credit").Way(new UnlockNeed(Turnover, 2000)).Way(new UnlockNeed(Days, 7));
            Step(B4, "HH.Unlock.Step.B4", "Trusted customer", 130, B1, "SL_Insurance").Way(new UnlockNeed(Days, 10));
            Step(B5, "HH.Unlock.Step.B5", "Big account", 140, B4, "SL_Actuarial").Way(new UnlockNeed(Turnover, 5000));
            Unlocks.AddSource(new BankSource());
            Ledger.Changed += OnPosted;
            UnlockLadder.Seeders.Add(Seed);
        }

        static UnlockStep Step(string id, string key, string en, int order, string parent, string opens)
        {
            var s = new UnlockStep { Id = id, LabelKey = key, LabelEn = en, Order = order, Parent = parent, Group = "bank" };
            s.Opens.Add(opens);
            return UnlockLadder.Register(s);
        }

        static int quiet;

        /// <summary>
        /// Books a post that is not customer activity (opening balance, loan principal, interest, fees, seizures, corrections): it never counts as
        /// turnover. Turnover is deposits, withdrawals, payments and transfers through the account.
        /// </summary>
        public static bool PostQuiet(Ledger led, string from, string to, Money amount, string memo, bool allowNegative = false)
        {
            quiet++;
            try { return led.Post(from, to, amount, memo, allowNegative); }
            finally { quiet--; }
        }

        /// <summary>Counts a post as turnover when it moves money through the colony's account and is customer activity (testable).</summary>
        static void OnPosted(string from, string to, Money amount, string memo)
        {
            if (quiet > 0) return;
            if (amount.Micro <= 0 || from == to) return;
            if (from != BankGameComp.Colony && to != BankGameComp.Colony) return;
            if (from == BankGameComp.LoansAccount || to == BankGameComp.LoansAccount) return;
            UnlockLedger.Add(Turnover, (float)amount.Silver);
        }

        static string Prefix(string key, string en) { var t = L.T(key, en, ""); int i = t.IndexOf('('); return (i > 0 ? t.Substring(0, i) : t).Trim(); }

        /// <summary>Journal entries (old saves) carry only a memo: leave out the loan side, the opening balance, interest, fees and corrections.</summary>
        public static bool IsCustomerActivity(Ledger.Entry e)
        {
            if (e.From == BankGameComp.LoansAccount || e.To == BankGameComp.LoansAccount) return false;
            string m = e.Memo ?? "";
            if (m.StartsWith("Fee:", StringComparison.Ordinal) || m.StartsWith("Caretaker:", StringComparison.Ordinal) || m.StartsWith("Withdrawal returned", StringComparison.Ordinal)) return false;
            if (m == L.T("Memo.ScenBalance", "Opening balance") || m == L.T("Memo.Interest", "Interest") || m == L.T("Memo.NegInterest", "Negative interest")
                || m == L.T("Memo.AccountFee", "Account fee") || m == L.T("Memo.Seized", "Seized") || m == L.T("Memo.Bailout", "Bailout loan") || m == L.T("Memo.WithdrawFee", "Fee: withdrawal")) return false;
            if (m.StartsWith(Prefix("Memo.Seizure", "Seizure proceeds (loan {0})"), StringComparison.Ordinal)) return false;
            return true;
        }

        /// <summary>Whole days since the account was opened (0 without an account).</summary>
        public static float AccountDays()
        {
            var b = BankGameComp.Current;
            if (b == null || !b.HasAccount || b.OpenedTick < 0) return 0f;
            return Math.Max(0, b.Now - b.OpenedTick) / 60000f;
        }

        sealed class BankSource : IUnlockSource
        {
            public string Id => "bank";
            public float? Count(string counter, Map map) => counter == Days ? AccountDays() : (float?)null;
        }

        /// <summary>
        /// Old saves (1.4.0 migration): the turnover the journal still remembers (it keeps the last 600 posts), and the steps the colony
        /// evidently had (a loan taken: Credit; an insurance policy: Insurance).
        /// </summary>
        public static void Seed()
        {
            var led = Ledger.Current;
            if (led != null && !UnlockLedger.Has(Turnover))
            {
                double sum = 0;
                foreach (var e in led.Journal)
                    if (e != null && e.From != e.To && (e.From == BankGameComp.Colony || e.To == BankGameComp.Colony) && e.Amount.Micro > 0 && IsCustomerActivity(e)) sum += e.Amount.Silver;
                if (sum > 0) UnlockLedger.Add(Turnover, (float)sum);
            }
            var b = BankGameComp.Current;
            if (b != null && b.Loans.Count > 0) UnlockLadder.EarnChain(B3);
            var ins = InsuranceComponent.Instance;
            if (ins != null && ins.Started) UnlockLadder.EarnChain(B4);
        }
    }
}
