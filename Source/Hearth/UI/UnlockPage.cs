// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Hearth.Shell
{
    /// <summary>
    /// The unlock panel (1.4.0 PLAN §6.2): the ladder of the Guests mode with every step's state, dual progress (counters and tech level) and
    /// what it opens; the "next unlock" line for the overview, the Guests page and the settings row of the unlock mode. Shown as a page of the
    /// main tab while the chosen mode is Guests, and as a window from the settings.
    /// </summary>
    public static class UnlockPage
    {
        static Vector2 scroll; static float viewH = 400f;

        public static void Register()
        {
            HearthTabs.Register(new HearthTabPage
            {
                Id = "unlocks", LabelKey = "HH.UI.Page.Unlocks", LabelEn = "Unlocks", Module = ModuleId.Core, Order = 5,
                Draw = r => Guard.Run(ModuleId.Core, "UI.UnlockPage", () => Draw(r)),
                Visible = () => Unlocks.Mode == CoreResearchMode.Guests && UnlockLadder.Steps.Count > 0,
            });
            HearthUI.AddOverviewSection("unlock.next", 5, ls =>
            {
                string line = UnlockLadder.NextLine();
                if (line == null) return;
                GUI.color = UiStyle.Grey; ls.Label(line); GUI.color = Color.white;
            });
        }

        public static void Draw(Rect r)
        {
            var body = PageFrame.Header(r, "HH.UI.Page.Unlocks".TranslateOr("Unlocks"),
                "HH.Unlock.Page.Sub".TranslateOr("In the Guests mode hosting guests opens Hearth & Harbor step by step, within your colony's tech level. Nothing here needs research."));
            float w = PageFrame.BeginScroll(body, ref scroll, viewH);
            float y = DrawPanel(0f, w);
            viewH = PageFrame.EndScroll(y);
        }

        /// <summary>Draws the whole panel at (0, y) with width w; returns the y below it.</summary>
        public static float DrawPanel(float y, float w)
        {
            // mode and fallback
            string mode = HSettings.Find(CoreSettings.ResearchModeKey)?.Format((float)Unlocks.Mode) ?? Unlocks.Mode.ToString();
            y += Line(y, w, "HH.Unlock.Page.Mode".TranslateOr("Unlock mode: {0} (change it in the mod settings).", mode), Color.white);
            string fb = Unlocks.FallbackReason();
            if (fb != null)
            {
                string t = "HH.Unlock.Page.Fallback".TranslateOr("Right now the Guests mode works like Tech level: {0}.", fb);
                float h = Mathf.Max(30f, HUI.TextH(t, w - 20f) + 8f);
                Widgets.DrawBoxSolid(new Rect(0f, y, w, h), UiStyle.AmberSoft);
                UiStyle.LabelColored(new Rect(10f, y + 4f, w - 20f, h - 8f), t, UiStyle.Amber);
                y += h + 6f;
            }
            if (Current.Game == null) return y;
            // counters
            var parts = new List<string>();
            float gp = Unlocks.Count("guestPoints") ?? -1f;
            if (gp >= 0f) parts.Add(UnlockLadder.CounterLabel("guestPoints").CapitalizeFirst() + ": " + gp.ToString("0.#")
                + " (" + UnlockLedger.Get("overnightGuests").ToString("0") + " " + UnlockLadder.CounterLabel("overnightGuests") + ", "
                + UnlockLedger.Get("dayVisitors").ToString("0") + " " + UnlockLadder.CounterLabel("dayVisitors") + ")");
            float stars = Unlocks.Count("renownStars") ?? -1f;
            if (stars >= 0f) parts.Add(UnlockLadder.CounterLabel("renownStars") + ": " + stars.ToString("0"));
            parts.Add("HH.Unlock.Page.Tech".TranslateOr("colony tech level: {0}", ColonyTech.Label(ColonyTech.Level)));
            y += Line(y, w, string.Join("  ·  ", parts), UiStyle.Grey);
            string next = UnlockLadder.NextLine();
            if (next != null) y += Line(y, w, next, UiStyle.Amber);
            y += 6f;

            foreach (var group in new[] { "inn", "bank" })
            {
                var list = UnlockLadder.Steps.Where(s => s.Group == group).ToList();
                if (list.Count == 0) continue;
                y += UiStyle.Section(0f, y, w, group == "inn" ? "HH.Unlock.Group.Inn".TranslateOr("Guests") : "HH.Unlock.Group.Bank".TranslateOr("Bank (Silverline)"));
                foreach (var s in list) y += DrawStep(y, w, s);
            }
            return y;
        }

        static float DrawStep(float y, float w, UnlockStep s)
        {
            float y0 = y;
            bool earned = s.Earned;
            bool ready = !earned && UnlockLadder.ParentEarned(s);
            string mark = earned ? "✓" : ready ? "●" : "○";
            var c = earned ? UiStyle.Good : ready ? Color.white : UiStyle.DimGrey;
            UiStyle.LabelColored(new Rect(0f, y, 24f, 26f), mark, c);
            UiStyle.LabelColored(new Rect(24f, y, w - 24f, 26f), s.Label + (s.AttractionTier != null ? "  " + "HH.Unlock.Page.Tier".TranslateOr("(attractions tier {0})", s.AttractionTier) : ""), c);
            y += 24f;
            if (!earned)
                foreach (var l in UnlockLadder.ProgressLines(s)) y += Line(y, w, l, UiStyle.Grey, 24f, GameFont.Tiny);
            // what it opens: open now in normal colour, still waiting for the tech level dim
            foreach (var p in s.Projects)
            {
                bool hidden = ResearchVisibleFilter.HiddenByGates(p);
                if (hidden && !p.IsFinished) continue;
                bool open = Unlocks.IsOpen(p);
                string tech = !open && earned ? "  (" + Unlocks.Why(p) + ")" : "";
                y += Line(y, w, "– " + UnlockLadder.OpensLine(p) + tech, open ? Color.white : UiStyle.DimGrey, 24f, GameFont.Tiny);
            }
            if (s.ExtraOpens != null)
            {
                IEnumerable<string> extra = null;
                try { extra = s.ExtraOpens(); } catch (Exception e) { HLog.Once("unlock.page.extra." + s.Id, LogLevel.Warn, "UI", "Unlock panel: extra texts of " + s.Id + " failed: " + e.Message); }
                if (extra != null) foreach (var l in extra) y += Line(y, w, "– " + l, earned ? Color.white : UiStyle.DimGrey, 24f, GameFont.Tiny);
            }
            y += 6f;
            Widgets.DrawBoxSolid(new Rect(24f, y - 3f, w - 24f, 1f), UiStyle.Line);
            return y - y0;
        }

        static float Line(float y, float w, string text, Color c, float indent = 0f, GameFont font = GameFont.Small)
        {
            float h = HUI.TextH(text, w - indent, font);
            UiStyle.LabelColored(new Rect(indent, y, w - indent, h), text, c, TextAnchor.UpperLeft, font);
            return h + 2f;
        }
    }

    /// <summary>The unlock panel as a window (from the settings row of the unlock mode).</summary>
    public sealed class Dialog_Unlocks : Window
    {
        Vector2 scroll; float viewH = 400f;
        public override Vector2 InitialSize => new Vector2(680f, 720f);
        public Dialog_Unlocks() { doCloseX = true; closeOnClickedOutside = true; absorbInputAroundWindow = true; }

        public override void DoWindowContents(Rect inRect)
        {
            var body = PageFrame.Header(inRect, "HH.UI.Page.Unlocks".TranslateOr("Unlocks"));
            float w = PageFrame.BeginScroll(body, ref scroll, viewH);
            float y = Guard.Run(ModuleId.Core, "UI.UnlockDialog", () => UnlockPage.DrawPanel(0f, w), 0f);
            viewH = PageFrame.EndScroll(y);
        }
    }
}
