// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Shell;
using RimWorld;
using UnityEngine;
using Verse;

namespace Hearth.Attractions
{
    /// <summary>What the page shows, computed without drawing (the tests read it): traits, top fits, built sites, the rest.</summary>
    public sealed class AttractionsPageModel
    {
        public sealed class Row
        {
            public AttractionDef Def;
            public float Fit;
            public string Reason;
            /// <summary>Null when it can be built now, else why not.</summary>
            public string Lock;
            public bool Built;
        }

        public const int TopCount = 5;
        public readonly List<(MapTraitDef trait, TraitResult r)> Traits = new List<(MapTraitDef, TraitResult)>();
        public readonly List<Row> Top = new List<Row>();
        public readonly List<Row> More = new List<Row>();
        public readonly List<AttractionSiteRef> Built = new List<AttractionSiteRef>();
        /// <summary>Only with attr.showAll: attractions this map does not offer.</summary>
        public readonly List<Row> Elsewhere = new List<Row>();

        public static AttractionsPageModel For(Map map)
        {
            var m = new AttractionsPageModel();
            if (map == null) return m;
            foreach (var t in MapTraits.All) { if (t.hidden) continue; var r = MapTraits.Result(map, t); if (r.Holds) m.Traits.Add((t, r)); }
            m.Built.AddRange(AttractionCatalog.Sites(map));
            var builtDefs = new HashSet<AttractionDef>(m.Built.Select(b => b.Def));
            var offered = new List<Row>();
            foreach (var d in AttractionCatalog.All)
            {
                if (d.Core == null) continue;
                bool off = AttractionCatalog.IsOffered(d, map);
                var row = new Row { Def = d, Lock = AttractionCatalog.Why(d, map), Built = builtDefs.Contains(d) };
                if (off)
                {
                    row.Fit = AttractionCatalog.Fit(d, map);
                    var reasons = AttractionCatalog.Reasons(d, map).Select(x => AttractionsPage.EvidenceLine(x.trait.LabelCap, x.r.Evidence)).ToList();
                    row.Reason = reasons.Count > 0 ? string.Join("; ", reasons) : "HH.Attr.Page.Anywhere".TranslateOr("fits any map");
                    if (!row.Built) offered.Add(row);
                }
                else if (AttrSettings.B(AttrSettings.ShowAll))
                {
                    var missing = d.offeredWhen.Where(t => !MapTraits.Has(map, t)).Select(t => t.label).ToList();
                    if (d.offeredWhenAny.Count > 0 && !d.offeredWhenAny.Any(t => MapTraits.Has(map, t))) missing.Add(string.Join(" / ", d.offeredWhenAny.Select(t => t.label)));
                    row.Reason = missing.Count > 0 ? "HH.Attr.Page.Needs".TranslateOr("needs {0}", string.Join(", ", missing)) : "HH.Attr.Page.NotHere".TranslateOr("not offered here");
                    m.Elsewhere.Add(row);
                }
            }
            // unlocked first, then fit; the general pool sorts below specific fits by its fit value
            var sorted = offered.OrderBy(r => r.Lock == null ? 0 : 1).ThenByDescending(r => r.Fit).ThenBy(r => r.Def.TierIndex).ThenBy(r => r.Def.order).ToList();
            m.Top.AddRange(sorted.Take(TopCount));
            m.More.AddRange(sorted.Skip(TopCount));
            return m;
        }
    }

    /// <summary>The "Attractions" page of the main tab (PLAN §1.4): your map, fits your map (top 5), built, more here (collapsed).</summary>
    public static class AttractionsPage
    {
        static Vector2 scroll; static float viewH = 800f;
        static bool moreOpen;
        static AttractionsPageModel cached; static float cachedAt = -99f; static int cachedMap = -1;
        public static int Draws { get; private set; }

        public static AttractionsPageModel Model(Map map)
        {
            int id = map?.uniqueID ?? -1;
            if (cached == null || cachedMap != id || Time.realtimeSinceStartup - cachedAt > 1f) { cached = AttractionsPageModel.For(map); cachedAt = Time.realtimeSinceStartup; cachedMap = id; }
            return cached;
        }

        public static void Invalidate() { cached = null; }

        public static bool Visible() => Find.CurrentMap != null && AttractionCatalog.All.Count > 0;

        public static void Draw(Rect rect)
        {
            var map = Find.CurrentMap; if (map == null) return;
            Draws++;
            var m = Model(map);
            var body = PageFrame.Header(rect, "HH.Attr.Page.Title".TranslateOr("Attractions"),
                "HH.Attr.Page.Sub".TranslateOr("Sights that fit this map. Guests pay to visit them, colonists enjoy them for free."));
            var hi = AttrIcons.Header;
            if (hi != null) GUI.DrawTexture(new Rect(rect.xMax - 44f, rect.y, 40f, 40f), hi);
            float vw = PageFrame.BeginScroll(body, ref scroll, viewH);
            float y = 0f;

            // ---- your map ----
            y += UiStyle.Section(0f, y, vw, "HH.Attr.Page.YourMap".TranslateOr("Your map"));
            if (m.Traits.Count == 0) { y = Line(y, vw, "HH.Attr.Page.NoTraits".TranslateOr("Nothing special here: the general attractions fit any map."), UiStyle.Grey); }
            else
            {
                float x = 0f, h = 26f;
                foreach (var (t, r) in m.Traits)
                {
                    string label = t.LabelCap;
                    float w = Mathf.Max(90f, HUI.TextW(label) + (t.Icon != null ? 34f : 20f));   // wide enough for the label at the normal size: all chips share one font size
                    if (x + w > vw) { x = 0f; y += h + 4f; }
                    var cr = new Rect(x, y, w, h);
                    UiStyle.Chip(cr, t.Icon != null ? "     " + label : label, false, EvidenceLine(t.LabelCap, r.Evidence) + (t.description.NullOrEmpty() ? "" : "\n\n" + t.description), true, false);
                    if (t.Icon != null) GUI.DrawTexture(new Rect(cr.x + 4f, cr.y + 3f, 20f, 20f), t.Icon);
                    x += w + 6f;
                }
                y += h + 8f;
            }

            // ---- fits your map ----
            y += 4f; y += UiStyle.Section(0f, y, vw, "HH.Attr.Page.Fits".TranslateOr("Fits your map"));
            if (m.Top.Count == 0) y = Line(y, vw, "HH.Attr.Page.NoFits".TranslateOr("Everything that fits is built."), UiStyle.Grey);
            foreach (var r in m.Top) y = DrawRow(y, vw, r);

            // ---- built ----
            y += 4f; y += UiStyle.Section(0f, y, vw, "HH.Attr.Page.Built".TranslateOr("Built"));
            if (m.Built.Count == 0) y = Line(y, vw, "HH.Attr.Page.NoneBuilt".TranslateOr("No attraction built yet."), UiStyle.Grey);
            var data = AttractionsData.Instance;
            foreach (var s in m.Built)
            {
                bool open = AttractionCatalog.OpenNow(s, out string why);
                string line = s.Def.LabelCap + " · " + (open ? "HH.Attr.Open".TranslateOr("Open") : "HH.Attr.ClosedBecause".TranslateOr("Closed: {0}", why))
                    + " · " + "HH.Attr.Page.Stats".TranslateOr("{0} guest visits, {1} colonist visits, {2} silver", data?.Visits(s.Def.ActivityId) ?? 0, data?.ColonistVisits(s.Def.ActivityId) ?? 0, UiStyle.SilverNice(data?.Revenue(s.Def.ActivityId) ?? Money.Zero));
                float h = Mathf.Max(26f, HUI.TextH(line, vw - 70f));
                var rr = new Rect(0f, y, vw, h);
                if (Mouse.IsOver(rr)) Widgets.DrawHighlight(rr);
                UiStyle.LabelColored(new Rect(0f, y + 3f, vw - 70f, h), line, open ? Color.white : UiStyle.Grey);
                if (Widgets.ButtonText(new Rect(vw - 64f, y + 1f, 64f, 24f), "HH.Attr.Page.Show".TranslateOr("Show"))) CameraJumper.TryJumpAndSelect(s.Core);
                y += h + 2f;
            }

            // ---- more here (collapsed) ----
            if (m.More.Count > 0)
            {
                y += 6f;
                string head = (moreOpen ? "▾ " : "▸ ") + "HH.Attr.Page.More".TranslateOr("More here ({0})", m.More.Count);
                if (Widgets.ButtonText(new Rect(0f, y, Mathf.Min(vw, 260f), 26f), head, false)) moreOpen = !moreOpen;
                y += 30f;
                if (moreOpen) foreach (var r in m.More) y = DrawRow(y, vw, r);
            }
            if (m.Elsewhere.Count > 0)
            {
                y += 4f; y += UiStyle.Section(0f, y, vw, "HH.Attr.Page.Elsewhere".TranslateOr("Not on this map (show all is on)"));
                foreach (var r in m.Elsewhere) y = DrawRow(y, vw, r, true);
            }
            viewH = PageFrame.EndScroll(y);
        }

        /// <summary>"Coast (map feature)" when the evidence only repeats the label, "Forest: temperate forest biome" otherwise, the bare label when there is no evidence.</summary>
        public static string EvidenceLine(string label, string evidence)
        {
            if (evidence.NullOrEmpty()) return label;
            string ev = evidence.Trim();
            if (ev.StartsWith(label, StringComparison.CurrentCultureIgnoreCase) && ev.Length > label.Length && ev[label.Length] == ' ')
                return label + " (" + ev.Substring(label.Length + 1) + ")";
            return label + ": " + ev;
        }

        static float Line(float y, float w, string text, Color c)
        {
            float h = HUI.TextH(text, w);
            UiStyle.LabelColored(new Rect(0f, y, w, h), text, c);
            return y + h + 4f;
        }

        static float DrawRow(float y, float vw, AttractionsPageModel.Row r, bool elsewhere = false)
        {
            var d = r.Def;
            string price = d.price.per == PricePer.Free || d.price.silver <= 0 ? "HH.Attr.Free".TranslateOr("free")
                : "HH.Attr.Page.PriceSilver".TranslateOr("{0} silver", UiStyle.SilverNice(Money.FromSilver(d.price.silver))) + (d.price.per == PricePer.Hour ? "HH.Attr.PerHour".TranslateOr(" per hour") : "");
            string title = d.LabelCap + "  ·  " + ("HH.Attr.Theme." + d.theme).TranslateOr(d.theme.ToString()) + " · " + "HH.Attr.Page.Tier".TranslateOr("tier {0}", d.TierLetter) + " · " + price;
            string sub = d.Pitch + "\n" + (elsewhere ? r.Reason : "HH.Attr.Page.Why".TranslateOr("Why here: {0}", r.Reason));
            float bw = 110f, ix = 0f;
            var ti = AttrIcons.Theme(d.theme);
            if (ti != null) ix = 28f;
            float tw = vw - bw - 8f - ix;
            float h = Mathf.Max(48f, HUI.TextH(title, tw) + HUI.TextH(sub, tw, GameFont.Tiny) + 6f);
            var rr = new Rect(0f, y, vw, h);
            if (Mouse.IsOver(rr)) Widgets.DrawHighlight(rr);
            if (ti != null) GUI.DrawTexture(new Rect(2f, y + 4f, 22f, 22f), ti);
            UiStyle.LabelColored(new Rect(ix, y + 2f, tw, HUI.TextH(title, tw)), title, elsewhere ? UiStyle.Grey : Color.white);
            UiStyle.LabelColored(new Rect(ix, y + 2f + HUI.TextH(title, tw), tw, h), sub, UiStyle.Grey, TextAnchor.UpperLeft, GameFont.Tiny);
            var br = new Rect(vw - bw, y + 4f, bw, 28f);
            if (!elsewhere)
            {
                if (r.Lock == null)
                {
                    if (Widgets.ButtonText(br, "HH.Attr.Page.Build".TranslateOr("Build"))) Build(d);
                }
                else
                {
                    UiStyle.LabelColored(new Rect(br.x, br.y, bw, h - 6f), r.Lock, UiStyle.Bad, TextAnchor.UpperRight, GameFont.Tiny);
                    TooltipHandler.TipRegion(rr, r.Lock);
                }
            }
            return y + h + 4f;
        }

        /// <summary>Jump to build the core (closes the main tab and selects the build designator).</summary>
        public static bool Build(AttractionDef d)
        {
            var des = Hearth.ShopsFood.VenueSetup.DesignatorFor(d.Core, out string why);
            if (des == null) { Messages.Message(why ?? "?", MessageTypeDefOf.RejectInput, false); return false; }
            Find.MainTabsRoot.EscapeCurrentTab(false);
            Find.DesignatorManager.Select(des);
            return true;
        }
    }

    /// <summary>One optional hint per map (PLAN §1.4): only after hosting started, only while nothing is built, only for an unlocked fit.</summary>
    public static class AttractionHints
    {
        public static bool HostingStarted(Map map) =>
            UnlockLedger.Get("overnightGuests") + UnlockLedger.Get("dayVisitors") + UnlockLedger.Get("customers") > 0f || GuestApi.GuestsOn(map).Any();

        public static AttractionDef Candidate(Map map)
        {
            if (map == null || !map.IsPlayerHome || AttractionCatalog.Sites(map).Count > 0) return null;
            var m = AttractionsPageModel.For(map);
            return m.Top.FirstOrDefault(r => r.Lock == null && r.Def.theme != AttractionTheme.Everywhere)?.Def ?? m.Top.FirstOrDefault(r => r.Lock == null)?.Def;
        }

        /// <summary>Every 2500 ticks (module tick). Returns the def it hinted, or null.</summary>
        public static AttractionDef Tick()
        {
            var data = AttractionsData.Instance;
            if (data == null || !AttrSettings.B(AttrSettings.Hints)) return null;
            foreach (var map in Find.Maps)
            {
                if (!map.IsPlayerHome || data.HintedMaps.Contains(map.uniqueID) || !HostingStarted(map)) continue;
                var d = Candidate(map); if (d == null) continue;
                data.HintedMaps.Add(map.uniqueID);
                var reason = AttractionCatalog.Reasons(d, map).Select(x => x.trait.label).FirstOrDefault();
                Messages.Message("HH.Attr.Hint".TranslateOr("{0} would fit this map{1}. Guests would love it: see the Attractions page.", d.LabelCap, reason == null ? "" : " (" + reason + ")"), MessageTypeDefOf.NeutralEvent, false);
                return d;
            }
            return null;
        }
    }
}
