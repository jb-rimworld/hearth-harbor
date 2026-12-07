// SPDX-License-Identifier: MIT
// 1.4.0 Workshop gallery: the Attractions page on a coast, an ice-sheet and a lava-field map (desert when the world has no lava), each with a few attractions
// built so that "Fits your map" and "Built" are filled, plus the architect category. Explicit only: HH_TEST=showcase.attrgallery with HH_UI_SHOTS=<dir>.
#if HH_TESTS && RW16PLUS
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Hearth.Testing;

namespace Hearth.Attractions
{
    public sealed class AttractionGallerySuite : HearthTestSuite
    {
        public override string Name => "showcase.attrgallery";
        public override bool ExplicitOnly => true;
        public override int MaxTicks => 600000;

        static void Tidy()
        {
            try { Prefs.DevMode = false; } catch { }
            try { Messages.Clear(); } catch { }
            try { foreach (var l in Find.LetterStack.LettersListForReading.ToList()) Find.LetterStack.RemoveLetter(l); } catch { }
            try { foreach (var w in Find.WindowStack.Windows.Where(w => w.GetType().Name.StartsWith("EditWindow")).ToList()) Find.WindowStack.TryRemove(w, false); } catch { }
        }

        public override IEnumerable<int> Run(TestContext t)
        {
            HSettings.Set("core.guide", 0f); HSettings.Set("core.helpHint", 0f);
            HSettings.Set(CoreSettings.ResearchModeKey, (int)CoreResearchMode.Full);
            AttrTestKit.UnlockAll();
            var kept = AttrTestKit.Quiet();
            var home = t.Map;
            var wanted = new (string tag, string[] biomes, bool coast)[]
            {
                ("coast", new[] { "TemperateForest", "Grasslands", "TropicalRainforest", "BorealForest", "AridShrubland", "Desert" }, true),
                ("ice", new[] { "IceSheet", "SeaIce", "GlacialPlain", "Tundra", "BorealForest" }, false),
                ("lava", new[] { "LavaField", "ExtremeDesert", "Desert", "AridShrubland" }, false),
            };
            var used = new HashSet<int>();
            bool architectDone = false;
            foreach (var (tag, biomes, coast) in wanted)
            {
                var tile = AttrTestKit.FindTile(biomes, coast, out string biome);
                if (!tile.Valid || used.Contains(tile.tileId)) { t.Note("no " + tag + " tile in this world"); continue; }
                used.Add(tile.tileId);
                Map map = null;
                try { map = AttrTestKit.GenerateMap(tile); } catch (Exception e) { t.Check(false, tag + " map generation threw: " + e.Message); }
                if (map == null) continue;
                t.Note($"{tag}: map on {biome} (tile {tile.tileId})");
                Current.Game.CurrentMap = map;
                yield return 10;
                try
                {
                    // late morning, clear sky: attractions are open and the picture is bright
                    float h = GenLocalDate.HourFloat(map);
                    Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + (int)(((11f - h + 24f) % 24f) * 2500f));
                    map.weatherManager.TransitionTo(WeatherDefOf.Clear); map.weatherManager.curWeatherAge = 0;
                }
                catch (Exception e) { t.Note("time/weather: " + e.Message); }
                yield return 10;
                var m0 = AttractionsPageModel.For(map);
                var defs = m0.Top.Where(r => r.Lock == null && !r.Def.IsBed).Select(r => r.Def).Take(3).ToList();
                int built = 0;
                foreach (var d in defs)
                {
                    AttrPlot plot;
                    var site = AttrTestKit.BuildSite(t, d, out plot);
                    if (site != null) built++;
                    yield return 2;
                }
                AttractionCatalog.ClearCache(); AttractionsPage.Invalidate();
                var model = AttractionsPageModel.For(map);
                t.Check(built > 0 && model.Built.Count > 0, $"{tag}/{biome}: {model.Built.Count} built ({string.Join(", ", model.Built.Select(b => b.Def.defName))}), {model.Top.Count + model.More.Count} still fit ({string.Join(", ", model.Top.Select(r => r.Def.defName))}), traits {string.Join(", ", model.Traits.Select(x => x.trait.defName))}");
                var first = model.Built.FirstOrDefault();
                if (first != null) CameraJumper.TryJump(first.Core.Position, map); else CameraJumper.TryJump(map.Center, map);
                Find.CameraDriver.SetRootPosAndSize(first != null ? first.Core.Position.ToVector3Shifted() : map.Center.ToVector3Shifted(), 16f);
                yield return 20;
                Tidy();
                AttrTestKit.OpenPage();
                yield return 40; Tidy();
                AttrTestKit.Shot("gallery_attr_page_" + tag + "_" + biome);
                yield return 40;
                AttrTestKit.ClosePage();
                yield return 5;
                if (true)
                {
                    try
                    {
                        Find.MainTabsRoot.SetCurrentTab(MainButtonDefOf.Architect, false);
                        var arch = MainButtonDefOf.Architect.TabWindow as MainTabWindow_Architect;
                        var panels = Traverse.Create(arch).Field("desPanelsCached").GetValue() as System.Collections.IEnumerable;
                        object hit = null;
                        if (panels != null) foreach (var p in panels) if (Traverse.Create(p).Field("def").GetValue() == AttrPatches.Category) hit = p;
                        if (hit != null) Traverse.Create(arch).Field("selectedDesPanel").SetValue(hit);
                        else t.Note("architect panel for HH_Attractions not found");
                    }
                    catch (Exception e) { t.Note("architect tab: " + e.Message); }
                    yield return 40; Tidy();
                    AttrTestKit.Shot("gallery_attr_architect_" + tag + "_" + biome);
                    yield return 40;
                    try { Find.MainTabsRoot.EscapeCurrentTab(false); } catch { }
                    yield return 5;
                }
                Current.Game.CurrentMap = home;
                yield return 2;
                AttrTestKit.RemoveMap(map, home);
                yield return 5;
            }
            AttrTestKit.Restore(kept);
        }
    }
}
#endif
