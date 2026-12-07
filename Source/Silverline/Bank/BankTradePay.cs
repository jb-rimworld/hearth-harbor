// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using HarmonyLib;
using Hearth;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace Silverline
{
    public sealed partial class BankGameComp
    {
        /// <summary>Fee rate on silver that a trade takes from the account (bank.tradePayFee times the bank fee level).</summary>
        public double TradeFeeRate => HSettings.Get("bank.tradePayFee") * BankSettings.FeeFactor;
        /// <summary>Money that a trade never takes out of the account (bank.tradeReserve).</summary>
        public Money TradeReserve => HSettings.GetSilver("bank.tradeReserve");
        /// <summary>Whole coins the account can pay into a trade right now, the fee on top and the reserve left over. Zero without an account.</summary>
        public int TradeSpendable() => hasAccount ? TransferMath.SpendableCoins(Balance, TradeReserve, TradeFeeRate) : 0;

        /// <summary>
        /// Takes <paramref name="coins"/> silver (plus the trade fee) out of the account: one post for the coins, one for the fee. Nothing is booked
        /// when the account cannot cover coins and fee above the reserve. The silver itself is handed over by the caller (a short-lived Thing or nothing at all).
        /// </summary>
        public bool TryPayTradeCoins(int coins, string memo, string feeMemo, out Money fee)
        {
            fee = Money.Zero;
            var led = Ledger.Current;
            if (!hasAccount || led == null || coins <= 0) return false;
            var f = TransferMath.TradeFee(coins, TradeFeeRate);
            var amount = Money.FromSilver(coins);
            if (Balance - TradeReserve < amount + f) return false;
            if (!led.Post(Colony, "world", amount, memo)) return false;
            if (f.Micro > 0 && BankUnlocks.PostQuiet(led, Colony, "world", f, feeMemo)) totalFeesMicro += f.Micro; else f = Money.Zero;
            fee = f;
            InvalidateCache();
            return true;
        }

        /// <summary>Gives back coins and their share of the fee (a trade that did not use everything it took).</summary>
        public void RefundTradeCoins(int coins, Money fee, string memo)
        {
            var led = Ledger.Current;
            if (led == null || (coins <= 0 && fee.Micro <= 0)) return;
            if (coins > 0) BankUnlocks.PostQuiet(led, "world", Colony, Money.FromSilver(coins), memo, true);
            if (fee.Micro > 0) { BankUnlocks.PostQuiet(led, "world", Colony, fee, memo, true); totalFeesMicro = Math.Max(0, totalFeesMicro - fee.Micro); }
            InvalidateCache();
        }
    }

    /// <summary>
    /// 1.3.0: trades pay from the account. When a deal costs more silver than the colony holds on the table (beacon, storage, caravan), the missing silver is taken
    /// from the bank account at Accept: it is booked off the account and handed to the vanilla deal as a few short-lived silver Things, so every other mod
    /// sees a perfectly normal trade. Whatever the deal does not use (vanilla refused, an error, the count changed) is booked back. Physical silver is always used first.
    /// Also covers ransom demands and the AI core request (they only need silver launched from the beacon).
    /// </summary>
    public static class BankTradePay
    {
        public static BankTradePayMode Mode => BankApi.Ready ? (BankTradePayMode)Mathf.Clamp(HSettings.GetInt("bank.tradePay"), 0, 2) : BankTradePayMode.Off;
        public static bool RansomOn => BankApi.Ready && HSettings.GetBool("bank.tradePayRansom");

        /// <summary>What a deal took from the account: the Things now sitting in the silver row and what they cost.</summary>
        public sealed class TopUp
        {
            public Tradeable Cur;
            public readonly List<Thing> Things = new List<Thing>();
            public int Coins;
            public Money Fee;
        }

        /// <summary>Set while the confirmation of Ask mode re-runs the deal (single use).</summary>
        static bool confirmed;
        static bool IsCaravanSide(Pawn p) => p != null && (p.GetCaravan() != null || p.IsWorldPawn());

        /// <summary>The silver row of the running deal when the account may take part in it (silver trade, not a gift, caravans allowed by the setting).</summary>
        public static bool Eligible(TradeDeal deal, out Tradeable cur)
        {
            cur = null;
            if (deal == null || !TradeSession.Active || TradeSession.giftMode) return false;
            if (TradeSession.TradeCurrency != TradeCurrency.Silver) return false;
            cur = deal.CurrencyTradeable;
            if (cur == null || cur.IsFavor || cur.ThingDef != ThingDefOf.Silver) { cur = null; return false; }
            if (IsCaravanSide(TradeSession.playerNegotiator) && !HSettings.GetBool("bank.tradePayCaravans")) { cur = null; return false; }
            return true;
        }

        /// <summary>Silver the colony pays beyond what it holds (read only: the deal's counts are not touched).</summary>
        public static int ShortfallNow(Tradeable cur)
        {
            if (cur == null || cur.ActionToDo != TradeAction.PlayerSells) return 0;
            return Math.Max(0, cur.CountToTransferToDestination - cur.CountHeldBy(Transactor.Colony));
        }

        /// <summary>Same as <see cref="ShortfallNow"/> after bringing the currency row up to date (what vanilla does first on Accept).</summary>
        public static int Shortfall(TradeDeal deal, Tradeable cur)
        {
            deal.UpdateCurrencyCount();
            return ShortfallNow(cur);
        }

#if HH_TESTS
        /// <summary>Tests: 0 = really ask, 1 = answer the question with yes at once, 2 = answer with no.</summary>
        public static int TestAsk;
        public static int TestAskShown;
        /// <summary>Tests: runs after the top-up and before vanilla (change the deal to see the refund of unused coins).</summary>
        public static Action<TradeDeal> TestAfterTopUp;
        /// <summary>Tests: the last top-up that was taken (to see that nothing is left alive).</summary>
        public static TopUp TestLastTopUp;
#endif

        /// <summary>
        /// Run before vanilla's TryExecute. Returns the top-up (null when nothing was taken). <paramref name="block"/> is true when the original must not run now
        /// (Ask mode: the question is open and the deal is re-run when the player says yes).
        /// </summary>
        public static TopUp Before(TradeDeal deal, out bool block)
        {
            block = false;
            var mode = Mode;
            if (mode == BankTradePayMode.Off || !Eligible(deal, out var cur)) return null;
            int shortfall = Shortfall(deal, cur);
            if (shortfall <= 0) return null;
            var c = BankGameComp.Current;
            if (c == null || c.TradeSpendable() < shortfall) return null;   // the account cannot cover it: vanilla refuses as usual
            if (mode == BankTradePayMode.Ask && !confirmed) { Ask(deal, shortfall, c); block = true; return null; }
            var tu = Begin(deal, cur, shortfall, c);
#if HH_TESTS
            TestLastTopUp = tu;
            if (tu != null) TestAfterTopUp?.Invoke(deal);
#endif
            return tu;
        }

        static TopUp Begin(TradeDeal deal, Tradeable cur, int coins, BankGameComp c)
        {
            if (!c.TryPayTradeCoins(coins, L.T("Memo.TradePay", "Trade: silver paid from the account"), L.T("Memo.TradePayFee", "Fee: trade payment"), out var fee)) return null;
            var tu = new TopUp { Cur = cur, Coins = coins, Fee = fee };
            int limit = Math.Max(1, ThingDefOf.Silver.stackLimit), left = coins;
            while (left > 0)
            {
                int n = Math.Min(left, limit);
                var th = ThingMaker.MakeThing(ThingDefOf.Silver); th.stackCount = n;
                cur.thingsColony.Add(th); tu.Things.Add(th); left -= n;
            }
            HLog.Debug("Bank", $"Trade pays {coins} silver from the account (fee {fee})");
            return tu;
        }

        /// <summary>Run after vanilla's TryExecute, whatever it did: coins the deal did not use go back to the account, and a message says what was paid.</summary>
        public static void End(TopUp tu)
        {
            if (tu == null) return;
            int left = 0;
            foreach (var th in tu.Things)
            {
                tu.Cur?.thingsColony.Remove(th);
                if (th.Destroyed || th.stackCount <= 0 || th.Spawned || th.holdingOwner != null) continue;   // spent: with the trader now (or merged into its stock)
                left += th.stackCount; th.Destroy();
            }
            var c = BankGameComp.Current;
            Money refundFee = Money.Zero;
            if (left > 0)
            {
                refundFee = left >= tu.Coins ? tu.Fee : new Money((long)Math.Round((double)tu.Fee.Micro * left / tu.Coins));
                c?.RefundTradeCoins(left, refundFee, L.T("Memo.TradeRefund", "Trade: unused silver returned"));
            }
            int paid = tu.Coins - left;
            if (paid > 0 && c != null)
                Messages.Message(L.T("Msg.TradePaid", "Paid {0} silver for the deal from your account at {1} (fee {2}).", paid, c.BankName, (tu.Fee - refundFee).ToStringShort()), MessageTypeDefOf.PositiveEvent, false);
        }

        static void Ask(TradeDeal deal, int shortfall, BankGameComp c)
        {
            var fee = TransferMath.TradeFee(shortfall, c.TradeFeeRate);
            string text = L.T("Trade.Ask", "This deal needs {0} silver more than you hold. Pay it from your account at {1}? Fee {2}, balance afterwards {3}.",
                shortfall, c.BankName, fee.ToStringShort(), (c.Balance - Money.FromSilver(shortfall) - fee).ToStringShort());
            Action yes = () =>
            {
                if (!TradeSession.Active || TradeSession.deal != deal) return;
                var win = Find.WindowStack.WindowOfType<Dialog_Trade>();
                confirmed = true;
                try
                {
                    if (deal.TryExecute(out bool traded))
                    {
                        if (traded)
                        {
                            SoundDefOf.ExecuteTrade.PlayOneShotOnCamera();
#if !RW15
                            TradeSession.playerNegotiator?.GetCaravan()?.RecacheInventory();
#endif
                            win?.Close(false);
                        }
                        else win?.Close();
                    }
                }
                finally { confirmed = false; }
            };
#if HH_TESTS
            TestAskShown++;
            if (TestAsk == 1) { yes(); return; }
            if (TestAsk == 2) return;
#endif
            SoundDefOf.ClickReject.PlayOneShotOnCamera();
            Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(text, yes));
        }

        // ---------------------------------------------------------------------------------------------------------------------
        // The hint in the silver row
        // ---------------------------------------------------------------------------------------------------------------------
        static int hintFrame = -999, hintCoins;
        /// <summary>For the trade window: read at most once per frame.</summary>
        public static int SpendableCached()
        {
            if (Time.frameCount != hintFrame) { hintFrame = Time.frameCount; hintCoins = BankGameComp.Current?.TradeSpendable() ?? 0; }
            return hintCoins;
        }

        public static void DrawHint(Rect rect, Tradeable trad)
        {
            if (trad == null || !trad.IsCurrency || trad.IsFavor || TradeSession.giftMode || !TradeSession.Active) return;
            if (Mode == BankTradePayMode.Off || TradeSession.TradeCurrency != TradeCurrency.Silver) return;
            if (IsCaravanSide(TradeSession.playerNegotiator) && !HSettings.GetBool("bank.tradePayCaravans")) return;
            var c = BankGameComp.Current; if (c == null) return;
            int coins = SpendableCached();
            if (coins <= 0) return;
            var r = new Rect(rect.x + rect.width - 175f - 240f - 100f, rect.y, 100f, rect.height);
            bool needed = ShortfallNow(trad) > 0;
            var oldFont = Text.Font; var oldAnchor = Text.Anchor; var oldColor = GUI.color;
            Text.Font = GameFont.Small; Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = needed ? new Color(0.55f, 0.9f, 0.6f) : new Color(1f, 1f, 1f, 0.55f);
            Widgets.Label(new Rect(r.x + 5f, r.y, r.width + 60f, r.height), "+" + coins.ToString("N0"));
            Text.Font = oldFont; Text.Anchor = oldAnchor; GUI.color = oldColor;
            if (Mouse.IsOver(r)) Widgets.DrawHighlight(r);
            TooltipHandler.TipRegion(r, L.T("Trade.HintTip", "Your account at {0} can pay up to {1} silver into this deal when you press Accept (balance {2}, fee {3} %, kept in the account: {4}). Coins on the table are always used first. Change it in the mod settings (Bank > Trade).",
                c.BankName, coins.ToString("N0"), c.Balance.ToStringShort(), (c.TradeFeeRate * 100).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture), c.TradeReserve.ToStringShort()));
        }

        // ---------------------------------------------------------------------------------------------------------------------
        // Ransom demands and the AI core request: silver launched from the beacon
        // ---------------------------------------------------------------------------------------------------------------------
        /// <summary>Silver at the powered beacons, counted the way <c>TradeUtility.LaunchThingsOfType</c> finds it.</summary>
        public static int BeaconSilver(Map map)
        {
            int n = 0; if (map == null) return 0;
            var seen = new HashSet<Thing>();
            foreach (var b in Building_OrbitalTradeBeacon.AllPowered(map))
                foreach (var cell in b.TradeableCells)
                    foreach (var t in map.thingGrid.ThingsAt(cell))
                        if (t.def == ThingDefOf.Silver && seen.Add(t)) n += t.stackCount;
            return n;
        }

        /// <summary>Called before vanilla launches <paramref name="debt"/> silver: the part the beacons cannot cover is paid from the account. Returns the debt that is left for the beacons.</summary>
        public static int PayLaunchDebt(Map map, int debt)
        {
            if (debt <= 0 || !RansomOn) return debt;
            var c = BankGameComp.Current; if (c == null) return debt;
            int missing = debt - BeaconSilver(map);
            if (missing <= 0 || c.TradeSpendable() < missing) return debt;
            if (!c.TryPayTradeCoins(missing, L.T("Memo.RansomPay", "Silver launched for a ransom or request, paid from the account"), L.T("Memo.TradePayFee", "Fee: trade payment"), out var fee)) return debt;
            Messages.Message(L.T("Msg.TradePaid", "Paid {0} silver for the deal from your account at {1} (fee {2}).", missing, c.BankName, fee.ToStringShort()), MessageTypeDefOf.PositiveEvent, false);
            return debt - missing;
        }

        /// <summary>Whether the beacons plus the account can launch <paramref name="fee"/> silver.</summary>
        public static bool CoversLaunch(Map map, int fee, int physical)
        {
            var c = BankGameComp.Current; if (c == null) return false;
            return (long)physical + c.TradeSpendable() >= fee;
        }
    }

    /// <summary>The deal itself. The prefix may open the question of Ask mode (and then skips the original once); the finalizer books back what the deal did not use, even after an error.</summary>
    [HarmonyPatch(typeof(TradeDeal), nameof(TradeDeal.TryExecute))]
    public static class Patch_TradeDeal_TryExecute_Pay
    {
        [HarmonyPriority(Priority.First)]
        static bool Prefix(TradeDeal __instance, ref bool __result, out bool actuallyTraded, out BankTradePay.TopUp __state)
        {
            actuallyTraded = false; __state = null;
            if (!Modules.On(ModuleId.Bank)) return true;
            try
            {
                __state = BankTradePay.Before(__instance, out bool block);
                if (block) { __result = false; return false; }
            }
            catch (Exception e) { HLog.Error("Bank", "Paying the trade from the account failed, the deal goes on as in vanilla: " + e); }
            return true;
        }

        [HarmonyPriority(Priority.Last)]
        static Exception Finalizer(Exception __exception, BankTradePay.TopUp __state)
        {
            if (__state == null) return __exception;
            try { BankTradePay.End(__state); }
            catch (Exception e) { HLog.Error("Bank", "Booking back the unused trade silver failed: " + e); }
            return __exception;
        }
    }

    /// <summary>The "+N" in the silver row of the trade window.</summary>
    [HarmonyPatch(typeof(TradeUI), nameof(TradeUI.DrawTradeableRow))]
    public static class Patch_TradeUI_DrawTradeableRow_Pay
    {
        static void Postfix(Rect rect, Tradeable trad)
        {
            if (!Modules.On(ModuleId.Bank) || trad == null || !trad.IsCurrency) return;
            try { BankTradePay.DrawHint(rect, trad); }
            catch (Exception e) { HLog.Once("bank.tradeHint", LogLevel.Warn, "Bank", "Trade window hint failed: " + e.Message); }
        }
    }

    /// <summary>Ransom demand: "can we pay" counts the account as well.</summary>
    [HarmonyPatch(typeof(TradeUtility), nameof(TradeUtility.ColonyHasEnoughSilver))]
    public static class Patch_TradeUtility_ColonyHasEnoughSilver_Pay
    {
        static void Postfix(Map map, int fee, ref bool __result)
        {
            if (__result || !Modules.On(ModuleId.Bank) || !BankTradePay.RansomOn) return;
            try
            {
                int physical = 0;
                foreach (var t in TradeUtility.AllLaunchableThingsForTrade(map)) if (t.def == ThingDefOf.Silver) physical += t.stackCount;
                __result = BankTradePay.CoversLaunch(map, fee, physical);
            }
            catch (Exception e) { HLog.Once("bank.ransomCheck", LogLevel.Warn, "Bank", "Ransom check with the account failed: " + e.Message); }
        }
    }

    /// <summary>Ransom demand and AI core request launch silver from the beacon: what the beacon lacks is paid from the account first, vanilla then launches the rest.</summary>
    [HarmonyPatch(typeof(TradeUtility), nameof(TradeUtility.LaunchThingsOfType))]
    public static class Patch_TradeUtility_LaunchThingsOfType_Pay
    {
        static void Prefix(ThingDef resDef, ref int debt, Map map, TradeShip trader)
        {
            if (trader != null || resDef != ThingDefOf.Silver || debt <= 0 || !Modules.On(ModuleId.Bank) || !BankTradePay.RansomOn) return;
            try { debt = BankTradePay.PayLaunchDebt(map, debt); }
            catch (Exception e) { HLog.Error("Bank", "Paying a ransom from the account failed, vanilla goes on: " + e); }
        }
    }

    /// <summary>The AI core request checks "enough silver to send" with a private helper; the account counts there too.</summary>
    [HarmonyPatch]
    public static class Patch_FactionDialogMaker_AmountSendableSilver_Pay
    {
        static System.Reflection.MethodBase TargetMethod() => AccessTools.Method(typeof(FactionDialogMaker), "AmountSendableSilver");
        static bool Prepare()
        {
            if (TargetMethod() != null) return true;
            HLog.Warn("Bank", "FactionDialogMaker.AmountSendableSilver not found: the AI core request does not count the account.");
            return false;
        }

        static void Postfix(ref int __result)
        {
            if (!Modules.On(ModuleId.Bank) || !BankTradePay.RansomOn) return;
            try { __result = (int)Math.Min((long)int.MaxValue, (long)__result + BankGameComp.Current.TradeSpendable()); }
            catch (Exception e) { HLog.Once("bank.aiCoreCheck", LogLevel.Warn, "Bank", "AI core check with the account failed: " + e.Message); }
        }
    }
}
