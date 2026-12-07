// SPDX-License-Identifier: MIT
// 1.4.0 Attractions, themes Everywhere (and Shore through ThemeKit): in-game suites attr.everywhere.* (the wave 3 content agent for Shore + Everywhere owns this file).
#if HH_TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Hearth.City.Tests;
using Hearth.Guests;
using Hearth.Testing;

namespace Hearth.Attractions
{
    /// <summary>Checks the theme suites share: a colonist visit (free, thought, counted) and a guest visit (pays the price, satisfaction, counter).</summary>
    public static class ThemeKit
    {
        public static IEnumerable<int> ColonistFree(TestContext t, AttractionSiteRef site, AttrPlot plot, AttrVisitRun run)
        {
            var d = site.Def; var data = AttractionsData.Instance;
            Pawn col = null;
            int cv0 = data.ColonistVisits(d.ActivityId); var paid0 = AttrTestKit.Posted("Attraction: " + d.label);
            for (int attempt = 0; attempt < 2; attempt++)   // a colonist can be pulled away by something unrelated (a need, a mental break): one more try
            {
                col = AttrTestKit.Colonist(t, plot, attempt);
                if (col == null) break;
                var tt = col.timetable; var oldTt = tt == null ? null : new List<TimeAssignmentDef>(tt.times);   // the night's sleep must not interrupt the visit
                if (tt != null) for (int h = 0; h < 24; h++) tt.SetAssignment(h, TimeAssignmentDefOf.Anything);
                var r = new AttrVisitRun();
                foreach (var x in AttrTestKit.Visit(site, col, r, 7000)) yield return x;
                if (tt != null) for (int h = 0; h < 24; h++) tt.SetAssignment(h, oldTt[h]);
                for (int w = 0; w < 24 && col.CurJob == r.Job; w++) yield return 50;   // the visit job finishes on its own (it counts then and lets go of the seat)
                if (col.CurJob == r.Job) col.jobs.EndCurrentJob(JobCondition.InterruptForced, false);
                run.Job = r.Job; run.Started = r.Started; run.Settled = r.Settled; run.Ticks = r.Ticks; run.Outcome = r.Outcome;
                if (r.Settled && r.Outcome.Full) break;
            }
            if (col == null) { t.Check(false, d.defName + ": a free colonist"); yield break; }
            var th = AttrDefs.ThoughtOf(d);
            t.Check(run.Started && run.Settled && run.Outcome.Full, $"{d.defName}: a colonist visit is done (job {(run.Job == null ? "not made" : "made")}, started {run.Started}, settled {run.Settled}, full {run.Outcome.Full} {run.Outcome.Reason})");
            t.Check(th != null && col.needs.mood.thoughts.memories.GetFirstMemoryOfDef(th) != null, d.defName + ": the colonist got the thought " + th?.defName);
            t.Check(data.ColonistVisits(d.ActivityId) >= cv0 + 1 && AttrTestKit.Posted("Attraction: " + d.label) == paid0, $"{d.defName}: counted as a colonist visit, nothing charged (visits {cv0} → {data.ColonistVisits(d.ActivityId)}, posted {paid0.ToStringShort()} → {AttrTestKit.Posted("Attraction: " + d.label).ToStringShort()})");
        }

        public static IEnumerable<int> GuestPays(TestContext t, AttractionSiteRef site, AttrPlot plot, AttrVisitRun run, Money expected)
        {
            var d = site.Def; var data = AttractionsData.Instance;
            var g = AttrTestKit.Guest(t, plot); var gi = g == null ? null : GuestApi.Info(g);
            if (g == null || gi == null) { t.Check(false, d.defName + ": a guest"); yield break; }
            var price = AttractionCatalog.VisitPrice(site);
            t.Check(price == expected, $"{d.defName}: the price is {expected.ToStringShort()} (is {price.ToStringShort()})");
            int gv0 = data.Visits(d.ActivityId); float sat0 = gi.Satisfaction; var paid0 = AttrTestKit.Posted("Attraction: " + d.label);
            foreach (var x in AttrTestKit.Visit(site, g, run, 7000)) yield return x;
            for (int again = 0; again < 3 && run.Job == null; again++)   // the guest landed where the spot was out of reach (random placement): another guest
            {
                var g2 = AttrTestKit.Guest(t, plot);
                if (g2 == null || GuestApi.Info(g2) == null) continue;
                g = g2; gi = GuestApi.Info(g2); sat0 = gi.Satisfaction; run.Ticks = 0;
                foreach (var x in AttrTestKit.Visit(site, g, run, 7000)) yield return x;
            }
            t.Check(run.Settled && run.Outcome.Full && run.Outcome.Guest, $"{d.defName}: the guest visit is done (job {(run.Job == null ? "not made" : "made")}, started {run.Started}: {run.Outcome.Reason})");
            for (int w = 0; w < 24 && g.CurJob == run.Job; w++) yield return 50;
            if (g.CurJob == run.Job) g.jobs.EndCurrentJob(JobCondition.InterruptForced, false);
            t.Check(AttrTestKit.Posted("Attraction: " + d.label) - paid0 == price && data.Visits(d.ActivityId) == gv0 + 1, $"{d.defName}: the guest paid {price.ToStringShort()} through ChargeGuest and was counted");
            t.Check(gi.Satisfaction > sat0, $"{d.defName}: satisfaction {sat0:0.000} → {gi.Satisfaction:0.000}");
        }

        /// <summary>Builds a site, rolling the plot again while it landed on marsh or water (no free land cells): the test map's wetland made this flaky.</summary>
        public static AttractionSiteRef Build(TestContext t, AttractionDef d, List<AttrPlot> plots, out AttrPlot plot)
        {
            AttractionSiteRef site = null; plot = null;
            for (int i = 0; i < 14; i++)
            {
                site = AttrTestKit.BuildSite(t, d, out plot);
                if (site != null && site.Comp.LandCells.Count + site.Comp.Seats.Count > 0 && (d.visit.mode != VisitMode.Sit || site.Comp.Seats.Count > 0)) break;
                plot?.Clear(); plot = null; site = null;
            }
            if (plot != null) plots.Add(plot);
            return site;
        }

        /// <summary>The offer follows the map's traits: all of offeredWhen, any of offeredWhenAny, none of notWhen.</summary>
        public static bool ExpectedOffer(AttractionDef d, Map map) =>
            d.notWhen.All(x => !MapTraits.Has(map, x)) && d.offeredWhen.All(x => MapTraits.Has(map, x)) && (d.offeredWhenAny.Count == 0 || d.offeredWhenAny.Any(x => MapTraits.Has(map, x)));
    }

    /// <summary>Everywhere pool: defs, offer by traits, visits, pricing, night hours, photo renown, telescope coin.</summary>
    public sealed class AttrEverywhereSuite : HearthTestSuite
    {
        public override string Name => "attr.everywhere.visits";
        public override ModuleId Module => ModuleId.Attractions;
        public override int MaxTicks => 60000;

        public override IEnumerable<int> Run(TestContext t) => GuestTestKit.WithoutGuestBrain(Wrapped(t));

        IEnumerable<int> Wrapped(TestContext t)
        {
            var st = UnlockTestState.Begin(); var kept = AttrTestKit.Quiet(); var plots = new List<AttrPlot>();
            try { AttrTestKit.UnlockAll(); foreach (var x in Body(t, plots)) yield return x; }
            finally { foreach (var p in plots) p.Clear(); AttrTestKit.Restore(kept); st.End(); }
        }

        static void DefFacts(TestContext t, string name, string tier, TechLevel tech, int silver, VisitMode mode, int addOns)
        {
            var d = AttrTestKit.Def(name);
            t.Check(d != null, name + " exists");
            if (d == null) return;
            t.Check(d.TierLetter == tier && d.techLevel == tech && d.price.silver == silver && d.visit.mode == mode && d.theme == AttractionTheme.Everywhere && d.AddOns.Count() == addOns,
                $"{name}: tier {d.TierLetter}, {d.techLevel}, {d.price.silver} silver, {d.visit.mode}, {d.AddOns.Count()} add-on(s)");
        }

        IEnumerable<int> Body(TestContext t, List<AttrPlot> plots)
        {
            var map = t.Map; var data = AttractionsData.Instance;
            DefFacts(t, "HH_Attr_Overlook", "A", TechLevel.Neolithic, 3, VisitMode.Watch, 1);
            DefFacts(t, "HH_Attr_PicnicGrounds", "A", TechLevel.Neolithic, 5, VisitMode.Sit, 1);
            DefFacts(t, "HH_Attr_FireRing", "A", TechLevel.Neolithic, 4, VisitMode.Sit, 1);
            DefFacts(t, "HH_Attr_PhotoSpot", "A", TechLevel.Neolithic, 0, VisitMode.Watch, 0);
            DefFacts(t, "HH_Attr_AnimalExhibit", "B", TechLevel.Neolithic, 4, VisitMode.Watch, 1);
            DefFacts(t, "HH_Attr_Stargazing", "C", TechLevel.Medieval, 6, VisitMode.Watch, 1);

            // offered by traits: always for the general pool, a pen for the exhibit, clear sky / desert / ice for stargazing
            foreach (var n in new[] { "HH_Attr_Overlook", "HH_Attr_PicnicGrounds", "HH_Attr_FireRing", "HH_Attr_PhotoSpot" })
                t.Check(AttractionCatalog.IsOffered(AttrTestKit.Def(n), map), n + " is offered on any map");
            foreach (var n in new[] { "HH_Attr_AnimalExhibit", "HH_Attr_Stargazing" })
            {
                var d = AttrTestKit.Def(n);
                t.Check(AttractionCatalog.IsOffered(d, map) == ThemeKit.ExpectedOffer(d, map), $"{n}: offered {AttractionCatalog.IsOffered(d, map)} exactly when its traits hold ({string.Join(", ", d.offeredWhen.Concat(d.offeredWhenAny).Select(x => x.defName + "=" + MapTraits.Has(map, x)))})");
            }
            var star = AttrTestKit.Def("HH_Attr_Stargazing");
            t.Check(star.offeredWhenAny.Select(x => x.defName).OrderBy(x => x).SequenceEqual(new[] { "HH_Trait_ClearSky", "HH_Trait_Desert", "HH_Trait_Ice" }), "stargazing: ClearSky or Desert or Ice");

            // overlook with its coin telescope
            var overlook = AttrTestKit.Def("HH_Attr_Overlook");
            var site = ThemeKit.Build(t, overlook, plots, out var plot);
            if (site != null)
            {
                var scope = plot.Things.FirstOrDefault(x => x.def.defName == "HH_Attr_CoinTelescope");
                t.Check(scope != null && AttractionCatalog.VisitPrice(site) == Money.FromSilver(3), "overlook with its coin telescope: 3 silver (" + AttractionCatalog.VisitPrice(site).ToStringShort() + ")");
                var run = new AttrVisitRun(); var run2 = new AttrVisitRun();
                foreach (var x in ThemeKit.ColonistFree(t, site, plot, run)) yield return x;
                foreach (var x in ThemeKit.GuestPays(t, site, plot, run2, Money.FromSilver(3))) yield return x;
            }

            // picnic grounds: sits on the table or the blanket
            var picnic = AttrTestKit.Def("HH_Attr_PicnicGrounds");
            var ps = ThemeKit.Build(t, picnic, plots, out var pplot);
            if (ps != null)
            {
                t.Check(ps.Comp.Seats.Count >= 2 && AttractionCatalog.OpenNow(ps), "picnic grounds open with " + ps.Comp.Seats.Count + " seats");
                foreach (var x in ThemeKit.ColonistFree(t, ps, pplot, new AttrVisitRun())) yield return x;
                foreach (var x in ThemeKit.GuestPays(t, ps, pplot, new AttrVisitRun(), Money.FromSilver(5))) yield return x;
            }

            // fire ring: evening and night only
            var fire = AttrTestKit.Def("HH_Attr_FireRing");
            var fs = ThemeKit.Build(t, fire, plots, out var fplot);
            if (fs != null)
            {
                t.Check(fire.openWhen.nightOnly && fs.Comp.Seats.Count >= 1, "fire ring: night only, with a log bench");
                HSettings.Set(AttrSettings.WeatherMatters, 1f);
                bool dark = map.skyManager.CurSkyGlow <= 0.4f;
                bool open = AttractionCatalog.OpenNow(fs, out string why);
                HSettings.Set(AttrSettings.WeatherMatters, 0f);
                t.Check(open == dark || (!open && !why.NullOrEmpty()), $"night rule: sky glow {map.skyManager.CurSkyGlow:0.00} → {(open ? "open" : "closed: " + why)}");
                var act = AttractionActivities.Of(fire);
                t.Check(act.Hours(map, out float lo, out float hi) && lo == 18f && hi == 30f, $"day tourists get the evening window: {lo}..{hi}");
                var glow = fs.Core.TryGetComp<CompGlower>();
                t.Check(glow != null, "the fire ring gives light");
                foreach (var x in ThemeKit.ColonistFree(t, fs, fplot, new AttrVisitRun())) yield return x;
                foreach (var x in ThemeKit.GuestPays(t, fs, fplot, new AttrVisitRun(), Money.FromSilver(4))) yield return x;
            }

            // photo spot: free, flash, vacation photo, renown
            var photo = AttrTestKit.Def("HH_Attr_PhotoSpot");
            var phs = ThemeKit.Build(t, photo, plots, out var phplot);
            if (phs != null)
            {
                t.Check(photo.visit.finishFleck != null && photo.visit.finishFleck.defName == "HH_PhotoFlash" && photo.visit.thought?.defName == "HH_Attr_VacationPhoto" && photo.price.per == PricePer.Free, "photo spot: free, flash fleck, vacation photo thought");
                var col = AttrTestKit.Colonist(t, phplot); var r1 = new AttrVisitRun();
                foreach (var x in AttrTestKit.Visit(phs, col, r1, 5000)) yield return x;
                t.Check(r1.Settled && r1.Outcome.Full && col.needs.mood.thoughts.memories.GetFirstMemoryOfDef(photo.visit.thought) != null, "a colonist took a photo and got 'vacation photo'");
                for (int w = 0; w < 24 && col.CurJob == r1.Job; w++) yield return 50;
                if (col.CurJob == r1.Job) col.jobs.EndCurrentJob(JobCondition.InterruptForced, false);
                var g = AttrTestKit.Guest(t, phplot); var r2 = new AttrVisitRun();
                float ren0 = GuestApi.Renown(map); var paid0 = AttrTestKit.Posted("Attraction: " + photo.label);
                foreach (var x in AttrTestKit.Visit(phs, g, r2, 5000)) yield return x;
                t.Check(r2.Settled && r2.Outcome.Full && r2.Outcome.Guest && AttrTestKit.Posted("Attraction: " + photo.label) == paid0, $"a guest used it for free (job {(r2.Job == null ? "not made" : "made")}, settled {r2.Settled}, {r2.Outcome.Reason})");
                float ren1 = GuestApi.Renown(map);
                t.Check(!GuestApi.HasRenown || ren1 > ren0 || ren0 >= 99.9f, $"renown {ren0:0.00} → {ren1:0.00} (has renown: {GuestApi.HasRenown})");
            }

            // stargazing
            var ss = ThemeKit.Build(t, star, plots, out var splot);
            if (ss != null)
            {
                bool sOpen = AttractionCatalog.OpenNow(ss, out string w0);
                t.Check(star.openWhen.nightOnly && sOpen, "stargazing open (weather rules off): " + w0);
                HSettings.Set(AttrSettings.WeatherMatters, 1f);
                bool dark = map.skyManager.CurSkyGlow <= 0.4f; bool open = AttractionCatalog.OpenNow(ss, out string why);
                HSettings.Set(AttrSettings.WeatherMatters, 0f);
                t.Check(!dark ? (!open && why != null) : true, $"by day (glow {map.skyManager.CurSkyGlow:0.00}) it is closed: {(open ? "open" : why)}");
                t.Check(AttractionActivities.Of(star).Hours(map, out float lo, out float hi) && lo == 20f && hi == 29f, $"night window for day tourists {lo}..{hi}");
                foreach (var x in ThemeKit.ColonistFree(t, ss, splot, new AttrVisitRun())) yield return x;
                foreach (var x in ThemeKit.GuestPays(t, ss, splot, new AttrVisitRun(), Money.FromSilver(6))) yield return x;
            }
            yield return 1;
        }
    }

    /// <summary>Animal exhibit: the sign inside a fenced room, all tame animals counted, +2 silver per species up to 6, watching from 4 cells with a view.</summary>
    public sealed class AttrExhibitSuite : HearthTestSuite
    {
        public override string Name => "attr.everywhere.exhibit";
        public override ModuleId Module => ModuleId.Attractions;
        public override int MaxTicks => 30000;

        public override IEnumerable<int> Run(TestContext t) => GuestTestKit.WithoutGuestBrain(Wrapped(t));

        IEnumerable<int> Wrapped(TestContext t)
        {
            var st = UnlockTestState.Begin(); var kept = AttrTestKit.Quiet(); var plots = new List<AttrPlot>();
            try { AttrTestKit.UnlockAll(); foreach (var x in Body(t, plots)) yield return x; }
            finally { foreach (var p in plots) p.Clear(); AttrTestKit.Restore(kept); st.End(); }
        }

        static Pawn Animal(AttrPlot plot, PawnKindDef kind, IntVec3 at, Faction fac)
        {
            var p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, fac, PawnGenerationContext.NonPlayer, -1, forceGenerateNewPawn: true));
            GenSpawn.Spawn(p, at, plot.Map);
            p.jobs?.StartJob(JobMaker.MakeJob(JobDefOf.Wait, 20000), JobCondition.InterruptForced);
            plot.Things.Add(p);
            return p;
        }

        IEnumerable<int> Body(TestContext t, List<AttrPlot> plots)
        {
            var map = t.Map; var d = AttrTestKit.Def("HH_Attr_AnimalExhibit");
            var fence = DefDatabase<ThingDef>.GetNamedSilentFail("Fence");
            AttrPlot plot = null;
            for (int i = 0; i < 25; i++)
            {
                plot = AttrTestKit.Plot(t, 6);
                if (plot == null || GenRadial.RadialCellsAround(plot.Center, 4.5f, true).All(cc => !cc.InBounds(map) || !TerrainClassifier.Is(cc.GetTerrain(map), TerrainKind.Water | TerrainKind.Marsh))) break;
                plot.Clear(); plot = null;
            }
            if (d == null || fence == null || plot == null) { t.Note("no exhibit def, fence or plot: " + (d == null) + (fence == null) + (plot == null)); yield break; }
            plots.Add(plot);
            var c = plot.Center;

            // without a pen: refused to place and closed
            var sign0 = AttrTestKit.Spawn(plot, d.Core, c, Rot4.North);
            var comp0 = sign0.TryGetComp<CompAttraction>();
            t.Check(!new PlaceWorker_ExhibitSign().AllowsPlacing(d.Core, c + new IntVec3(5, 0, 0), Rot4.North, map).Accepted || GeneralAttr.ExhibitRoom(map, c + new IntVec3(5, 0, 0)) != null, "the sign is refused outside a closed room");
            t.Check(!AttractionCatalog.OpenNow(comp0.Site, out string w0) && !w0.NullOrEmpty(), "in the open: closed (" + w0 + ")");
            sign0.Destroy(); plot.Things.Remove(sign0);

            // the pen: a 5x5 ring of fence around the sign
            for (int x = -2; x <= 2; x++)
                for (int z = -2; z <= 2; z++)
                    if (Math.Abs(x) == 2 || Math.Abs(z) == 2) AttrTestKit.Spawn(plot, fence, c + new IntVec3(x, 0, z), Rot4.North);
            var sign = AttrTestKit.Spawn(plot, d.Core, c, Rot4.North);
            var rail = d.AddOns.FirstOrDefault();
            var rc = AttrTestKit.SpotFor(plot, rail, Rot4.North); if (rc.IsValid) AttrTestKit.Spawn(plot, rail, rc, Rot4.North);
            AttractionCatalog.ClearCache(); AttractionsPage.Invalidate();
            var comp = sign.TryGetComp<CompAttraction>(); comp.MarkSiteDirty();
            var site = comp.Site;
            var room = GeneralAttr.ExhibitRoom(map, c);
            t.Check(room != null && room.Count <= 10, "the fence ring closes an area of " + (room?.Count ?? -1) + " cells");
            t.Check(new PlaceWorker_ExhibitSign().AllowsPlacing(d.Core, c, Rot4.North, map).Accepted, "the sign is accepted inside the pen");
            t.Check(!AttractionCatalog.OpenNow(site, out string w1) && w1.Contains("animals"), "an empty pen is not an exhibit: " + w1);

            // animals: tame ones count by species, a wild one does not
            var kinds = DefDatabase<PawnKindDef>.AllDefsListForReading.Where(k => k.RaceProps != null && k.RaceProps.Animal && k.race.race.baseBodySize <= 0.5f && k.race.race.FleshType == FleshTypeDefOf.Normal)
                .GroupBy(k => k.race).Select(g => g.First()).Take(8).ToList();
            var inside = new List<IntVec3> { c + new IntVec3(1, 0, 1), c + new IntVec3(-1, 0, 1), c + new IntVec3(1, 0, -1), c + new IntVec3(-1, 0, -1), c + new IntVec3(1, 0, 0), c + new IntVec3(-1, 0, 0), c + new IntVec3(0, 0, 1), c + new IntVec3(0, 0, -1) };
            if (kinds.Count < 7) { t.Note("only " + kinds.Count + " small animal kinds"); }
            var born = new List<Pawn>();
            born.Add(Animal(plot, kinds[0], inside[0], Faction.OfPlayer));
            yield return 5;
            bool open1 = AttractionCatalog.OpenNow(site, out string w2);
            t.Check(GeneralAttr.Species(sign) == 1 && open1, "one tame animal inside: open (" + w2 + ")");
            var price1 = AttractionCatalog.VisitPrice(site);
            t.Check(price1 == Money.FromSilver(6), "one species: 4 + 2 = 6 silver (" + price1.ToStringShort() + ")");
            born.Add(Animal(plot, kinds[0], inside[1], Faction.OfPlayer));
            yield return 5;
            t.Check(GeneralAttr.Species(sign) == 1 && GeneralAttr.ExhibitAnimals(sign).Count == 2, "two animals of one species still count as one species");
            born.Add(Animal(plot, kinds[1], inside[2], Faction.OfPlayer));
            yield return 5;
            t.Check(GeneralAttr.Species(sign) == 2 && AttractionCatalog.VisitPrice(site) == Money.FromSilver(8), "two species: 8 silver (" + AttractionCatalog.VisitPrice(site).ToStringShort() + ")");
            if (kinds.Count >= 3)
            {
                var wild = Animal(plot, kinds[2], inside[3], null);
                yield return 5;
                t.Check(GeneralAttr.Species(sign) == 2, "a wild animal inside does not count");
                wild.Destroy(); plot.Things.Remove(wild);
            }

            // guests and colonists watch from outside with a view
            var run = new AttrVisitRun(); var col = AttrTestKit.Colonist(t, plot); var paidCol0 = AttrTestKit.Posted("Attraction: " + d.label);
            bool outside = true, near = true;
            if (col != null)
                foreach (var x in AttrTestKit.Visit(site, col, run, 7000, r => { if (col.Spawned) { if (room.Contains(col.Position)) outside = false; if (col.Position.DistanceTo(c) > GeneralAttr.ViewRadius + 0.5f) near = false; } })) yield return x;
            t.Check(run.Started && run.Settled && run.Outcome.Full, "a colonist watched the pen (started " + run.Started + ", " + run.Outcome.Reason + ")");
            t.Check(outside && near, "from outside the pen and within 4 cells (outside " + outside + ", near " + near + ")");
            t.Check(AttrTestKit.Posted("Attraction: " + d.label) == paidCol0, "colonists pay nothing");
            foreach (var x in ThemeKit.GuestPays(t, site, plot, new AttrVisitRun(), Money.FromSilver(8))) yield return x;
            foreach (var x in ThemeKit.ColonistFree(t, site, plot, new AttrVisitRun())) yield return x;

            // the cap: seven species pay for six
            for (int i = 2; i < Math.Min(kinds.Count, 8); i++) { if (i == 2 && GeneralAttr.Species(sign) >= 3) continue; born.Add(Animal(plot, kinds[i], inside[i % inside.Count], Faction.OfPlayer)); }
            yield return 5;
            int sp = GeneralAttr.Species(sign);
            if (sp >= 7) t.Check(AttractionCatalog.VisitPrice(site) == Money.FromSilver(16), $"{sp} species: capped at 6 → 16 silver ({AttractionCatalog.VisitPrice(site).ToStringShort()})");
            else t.Note("only " + sp + " species could be placed; cap not reached");
            yield return 1;
        }
    }
}
#endif
