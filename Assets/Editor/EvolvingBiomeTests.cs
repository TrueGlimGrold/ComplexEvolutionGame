using System;
using System.IO;
using System.Linq;
using System.Text;
using Evolution.Creatures;
using Evolution.Sim;
using Evolution.World;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Phase 23 (step 214): the evolving biomes. The nine biomes and their conditions, hardening without caps, Shifting's changes,
    /// dormancy in the brain, and on a small world of biomes run as tiles: life starting in a Paradise, a biome hardening (its tiles
    /// made again, every body kept), the level kept as a save, and the levels surviving a save and load.
    /// </summary>
    public static class EvolvingBiomeTests
    {
        public static void Run()
        {
            var sb = new StringBuilder("[EvolvingBiomeTest]\n");
            int failed = 0;
            void Check(bool ok, string what) { sb.AppendLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) failed++; }
            string tmp = Path.Combine(Path.GetTempPath(), "evo-levels-test");
            try
            {
                // ---- 209: nine biomes; six harden, each with its conditions; two Paradises; Shifting ----
                Check(EvolvingBiomes.All.Length == 9 && EvolvingBiomes.Hardening.Length == 6 && EvolvingBiomes.Hardening.All(b => EvolvingBiomes.Conditions[b].Length >= 2),
                      "nine biomes, six hardening with conditions: " + string.Join("; ", EvolvingBiomes.Hardening.Select(b => b + ": " + string.Join(", ", EvolvingBiomes.Conditions[b].Select(c => c.name)))));
                var wet = EvolvingBiomes.Paradise(true); var dry = EvolvingBiomes.Paradise(false);
                Check(wet.oceanFraction > 0f && dry.oceanFraction == 0f && dry.riverFraction == 0f && wet.coldEdgeTemperature >= 15f && wet.minRainfall >= 500f,
                      $"Paradise: warm ({wet.coldEdgeTemperature}-{wet.warmEdgeTemperature} °C), wet ({wet.minRainfall}+ mm); the dry one has no open water");
                foreach (var b in EvolvingBiomes.Hardening)
                {
                    var p = EvolvingBiomes.SettingsAt(new BiomeLevel { biome = b }, new EvolvingBiomes.Climate());
                    if (JsonUtility.ToJson(p) != JsonUtility.ToJson(wet)) { Check(false, b + " starts as a paradise"); break; }
                }
                Check(true, "every hardening biome starts as a paradise");

                // ---- 210/211: harder without a cap; rising values climb by steps, falling ones lose a tenth of what is left ----
                var heat = new BiomeLevel { biome = EvolvingBiomes.Heat, steps = new[] { 100, 0 }, level = 100 };
                var hot = EvolvingBiomes.SettingsAt(heat, new EvolvingBiomes.Climate());
                Check(Mathf.Approximately(hot.coldEdgeTemperature, wet.coldEdgeTemperature + 240f), $"Heat at 100 steps of hotter: {hot.coldEdgeTemperature:0} °C (no cap)");
                var cold = new BiomeLevel { biome = EvolvingBiomes.Cold, steps = new[] { 0, 30, 30 }, level = 60 };
                var cc = new EvolvingBiomes.Climate();
                var dark = EvolvingBiomes.SettingsAt(cold, cc);
                Check(dark.sunlight > 0f && Mathf.Abs(dark.sunlight - wet.sunlight * Mathf.Pow(0.9f, 30)) < 1e-4f && cc.latitude > 80f && cc.latitude < 90f,
                      $"Cold at 30 steps darker and 30 longer nights: sunlight {dark.sunlight:0.000}, latitude {cc.latitude:0.0}° (closing on, never reaching, the limit)");
                var rng = new System.Random(5);
                var lv = new BiomeLevel { biome = EvolvingBiomes.Crags };
                for (int i = 0; i < 40; i++) EvolvingBiomes.Harden(lv, rng);
                Check(lv.level == 40 && lv.steps.Sum() == 40 && lv.steps.All(s => s > 0) && lv.Name == "Crags 40", $"40 hardenings pick conditions at random: {EvolvingBiomes.Describe(lv)} ({lv.Name})");
                var back = JsonUtility.FromJson<BiomeLevel>(JsonUtility.ToJson(lv));
                Check(back.level == 40 && back.steps.SequenceEqual(lv.steps), "a level saves and loads");

                // ---- 213c: Shifting changes itself; a change can be undone by going back to its last version ----
                var sh = new BiomeLevel { biome = EvolvingBiomes.Shifting };
                var kept = sh.Clone();
                string change = EvolvingBiomes.RandomShift(sh, rng);
                var shc = new EvolvingBiomes.Climate();
                var shs = EvolvingBiomes.SettingsAt(sh, shc);
                Check(sh.level == 1 && sh.shifts.Count == 1 && (JsonUtility.ToJson(shs) != JsonUtility.ToJson(wet) || Math.Abs(shc.latitude - 40f) > 1e-3f),
                      $"Shifting changed {change}");
                Check(JsonUtility.ToJson(EvolvingBiomes.SettingsAt(kept, new EvolvingBiomes.Climate())) == JsonUtility.ToJson(wet), "its last version is still the paradise (what it goes back to if the change doesn't pay)");

                // ---- 213b: dormancy is an activity; older brains get it as a rare option ----
                var brain = CreatureBrain.Founder(new System.Random(1));
                Check(Enum.GetNames(typeof(CreatureActivity)).Contains("Dormant") && CreatureBrain.Version >= 4
                      && brain.direct[(int)CreatureActivity.Dormant * CreatureBrain.Inputs + CreatureBrain.Bias] <= -3f,
                      "Dormant is the ninth activity; a founder brain starts out rarely taking it");
                Check(new SimSettings().dormantUpkeep <= 0.1f + 1e-6f, "a dormant body spends a tenth of its upkeep");

                // ---- 213: the world of biomes, run as tiles; life starts in a Paradise ----
                var s = new SimSettings { worldCells = 64, maxCreatures = 300, initialCreatures = 10, keepBiomeLevels = true };
                BiomeLibrary.List();
                s.regions = TiledWorld.BiomesWorld();
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
                TiledWorld.levelFolderOverride = tmp;
                var tw = new TiledWorld(s, s.regions, 3);
                Check(EvolvingBiomes.IsParadise(tw.founderTile.biome), $"founders start in {tw.founderTile.Name}; tiles: {string.Join(", ", tw.tiles.Select(t => t.Name))}");
                for (int d = 0; d < 60; d++) tw.Advance(1f);
                int bodies = tw.LivingBodies.Count();   // (chunks too: crowds live on the smaller scales)
                Check(bodies > 0, $"after 60 days: {bodies} bodies");

                // ---- 210/212: a biome hardens: its tiles made again, bodies kept, the level kept as a save ----
                string target = tw.founderTile.biome == EvolvingBiomes.ParadiseWater ? EvolvingBiomes.Cold : EvolvingBiomes.Heat;
                var tile = tw.tiles.First(t => t.biome == target);
                float before = tile.sim.settings.embeddedBiomes != null && tile.sim.settings.embeddedBiomes.TryGetValue(target, out var w0) ? w0.coldEdgeTemperature : float.NaN;
                int onTile = tile.Pop.creatures.Count(c => !c.dead);
                string what = null;
                for (int i = 0; i < 3; i++) what = tw.HardenNow(target);
                var tile2 = tw.tiles.First(t => t.biome == target);
                float after = tile2.sim.settings.embeddedBiomes[target].coldEdgeTemperature;
                Check(tw.LevelOf(target).level == 3 && tw.hardenings == 3 && tile2 != tile && tile2.Pop.creatures.Count(c => !c.dead) == onTile,
                      $"{target} hardened 3 times ({EvolvingBiomes.Describe(tw.LevelOf(target))}): its tile made again with {onTile} bodies kept; cold edge {before:0.0} -> {after:0.0} °C");
                var files = Directory.Exists(tmp) ? Directory.GetFiles(tmp, "*.json") : new string[0];
                Check(files.Any(f => Path.GetFileNameWithoutExtension(f) == target + " 3") && files.Length == 3, "every level is kept as a save: " + string.Join(", ", files.Select(Path.GetFileNameWithoutExtension)));
                for (int d = 0; d < 10; d++) tw.Advance(1f);

                // ---- levels survive a save and load ----
                var save = tw.ToSave(3);
                var json = JsonUtility.ToJson(save);
                var loaded = TiledWorld.FromSave(JsonUtility.FromJson<TiledSave>(json), s);
                Check(loaded.LevelOf(target).level == 3 && loaded.tiles.First(t => t.biome == target).sim.settings.embeddedBiomes[target].coldEdgeTemperature == after,
                      "the levels come back with a saved world (a loaded tile is made at its level)");
                Check(float.IsFinite(tw.Uniqueness(tw.founderTile.biome)), $"uniqueness of {tw.founderTile.biome}: {tw.Uniqueness(tw.founderTile.biome):0.0}");
            }
            catch (Exception e) { Check(false, "exception: " + e); }
            finally
            {
                TiledWorld.levelFolderOverride = null;
                try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { }
            }
            sb.AppendLine(failed == 0 ? "ALL PASSED" : $"{failed} FAILED");
            Debug.Log(sb.ToString());
        }
    }
}
