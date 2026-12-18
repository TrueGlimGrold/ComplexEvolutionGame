using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Evolution.Body;
using Evolution.Creatures;
using Evolution.Sim;
using Evolution.World;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Designer 2026-12-16, the two scenes: a biome of the player's own evolves on the ladder in the evolution scene (versions N:V kept
    /// as its ground keeps changes that raise diversity; saved under a name at any time), and kept biomes are painted side by side in
    /// the world scene, starting from their saves, their borders blending.
    /// </summary>
    public static class TwoScenesTests
    {
        public static void Run()
        {
            var sb = new StringBuilder("[TwoScenesTest]\n");
            int failed = 0;
            void Check(bool ok, string what) { sb.AppendLine((ok ? "  PASS " : "  FAIL ") + what); if (!ok) failed++; }
            string folder = Path.Combine(Path.GetTempPath(), "evo-two-scenes-" + System.Guid.NewGuid().ToString("N").Substring(0, 8));
            TiledWorld.levelFolderOverride = folder;
            try
            {
                // ---- The evolution scene: a new biome, 99:1, from the paradise with water ----
                var s = new SimSettings { worldCells = 64, initialCreatures = 10, keepBiomeLevels = true, evolvingBiomes = true, allShifting = true, biomeTiles = true };
                var lv = TiledWorld.NewOwnBiome("Biome 99", 99);
                s.ownBiomes = new List<BiomeLevel> { lv };
                s.biome = "Biome 99";
                s.regions = new RegionMap(1, "Biome 99");
                var tw = new TiledWorld(s, s.regions, 7);
                var t = tw.founderTile;
                var w = t.sim.world;
                int water = 0, land = 0;
                for (int z = 0; z < w.activeH; z++) for (int x = 0; x < w.activeW; x++) { if (w.openWater[z * w.size + x]) water++; else land++; }
                Check(tw.tiles.Count == 1 && t.biome == "Biome 99" && tw.LevelOf("Biome 99").Own, "the evolution scene runs one biome of the player's own");
                Check(water > 0 && land > water, $"the starting paradise has some water ({water} of {water + land} cells)");
                Check(t.Pop.creatures.Count(c => !c.dead) > 0, $"its first life is planted ({t.Pop.creatures.Count(c => !c.dead)} bodies)");
                tw.SaveVersion("Biome 99");
                Check(TiledWorld.KeptLevels().Contains("99-1") && TiledWorld.ShownName("99-1") == "99:1", "its first version is kept at once, shown as 99:1");

                // ---- The ground tries a change; kept (a new version) only if diversity rose ----
                tw.BiomeYear();   // (the first try starts)
                var tried = tw.LevelOf("Biome 99");
                Check(tried.shifts.Count == 1 && tw.biomeLog.Any(l => l.Contains("tries")), $"the environment tries a change ({tried.shifts.LastOrDefault()})");
                t = tw.founderTile;
                var wt = t.sim.world;
                float x0 = -wt.extent * 0.5f;
                t.Pop.Place(OldBodies.Default(), new Vector2(x0 + 4f, x0 + 4f), 12, true, true);   // (a new species: more diversity)
                for (int y = 0; y < TiledWorld.ShiftCycleYears; y++) tw.BiomeYear();
                var now = tw.LevelOf("Biome 99");
                Check(now.version == 2 && now.shifts.Count >= 1 && TiledWorld.KeptLevels().Contains("99-2"), $"diversity rose: the change is kept as version {now.Version}, saved as its own entry");
                Check(TiledWorld.NextVersion(99) == 3 && TiledWorld.NextLineage() == 100, "the next version is 99:3, the next new biome 100:1");
                // Turned off, nothing changes.
                s.evolvingBiomes = false;
                int shifts = now.shifts.Count;
                for (int y = 0; y < TiledWorld.ShiftCycleYears + 2; y++) tw.BiomeYear();
                Check(tw.LevelOf("Biome 99").shifts.Count == shifts, "with the environment's evolving off, the ground stays as it is");
                s.evolvingBiomes = true;
                // Saved under the player's own name, any time.
                string path = tw.SaveBiomeAs("Biome 99", "Test marsh");
                Check(path != null && File.Exists(path) && tw.LevelOf("Biome 99").Name == "Test marsh (99:2)", $"saved under a name of the player's own: {tw.LevelOf("Biome 99").Name}");
                var back = PopulationFile.Read(path);
                Check(back.tiles != null && back.tiles.tiles.Count == 1 && back.tiles.levels[0].ownName == "Test marsh" && back.tiles.levels[0].version == 2,
                      "the save holds the biome (its tile, ladder and bodies) and where its ground stands");

                // ---- The world scene: kept biomes painted side by side ----
                var map = new RegionMap(2, "99-1");
                map.Paint(1, 0, "Test marsh"); map.Paint(1, 1, "Test marsh");
                var saves = new Dictionary<string, TiledSave>();
                var own = new List<BiomeLevel>();
                foreach (var key in new[] { "99-1", "Test marsh" })
                {
                    var d = PopulationFile.Read(Path.Combine(folder, key + ".json"));
                    saves[key] = d.tiles;
                    var l = d.tiles.levels[0].Clone(); l.biome = key; own.Add(l);
                }
                var stamp = File.GetLastWriteTimeUtc(path);
                var ws = new SimSettings { worldCells = 64, keepBiomeLevels = false, evolvingBiomes = true, allShifting = true, biomeTiles = true, regions = map.Clone(), ownBiomes = own, biome = "99-1" };
                var ground = new EvolutionSim(JsonUtility.FromJson<SimSettings>(JsonUtility.ToJson(ws)), 3);
                var weights = ground.world.map.regionWeights;
                int mixed = 0;
                if (weights != null) for (int c = 0; c < ground.world.CellCount; c++) if (weights.Count(a => a[c] > 0.2f) >= 2) mixed++;
                Check(weights != null && weights.Length == 2 && mixed > 0, $"the painted ground blends the two biomes along their border ({mixed} cells of both)");
                var world = TiledWorld.FromBiomeSaves(ws, ws.regions, 3, saves);
                Check(world.tiles.Count == 2 && world.tiles.All(x => x.Pop.creatures.Any(c => !c.dead)) && world.tiles.Select(x => x.biome).OrderBy(x => x).SequenceEqual(new[] { "99-1", "Test marsh" }),
                      $"each painted biome starts from its save, bodies and all ({string.Join(", ", world.tiles.Select(x => $"{TiledWorld.ShownName(x.biome)}: {x.Pop.creatures.Count(c => !c.dead)}"))})");
                Check(world.tiles.All(x => world.LevelOf(x.biome) != null && world.LevelOf(x.biome).Own), "and stands at the version it was kept at");
                for (int d = 0; d < 5; d++) world.Advance(1f);
                Check(world.LivingBodies.Any() && File.GetLastWriteTimeUtc(path) == stamp, "the world runs on, and its saves are never written by it");
                // ---- Designer 2026-12-18: the current world, favourites judged together ----
                var lay3 = EvolutionHUD.LaidOut(new List<string> { "a", "b", "c" }, 4); var lay5 = EvolutionHUD.LaidOut(new List<string> { "a", "b", "c", "d", "e" }, 4);
                Check(lay3.size == 2 && new[] { "a", "b", "c" }.All(k => lay3.cells.Any(c => lay3.biomes[c] == k)) && lay5.size == 4 && new[] { "a", "b", "c", "d", "e" }.All(k => lay5.cells.Any(c => lay5.biomes[c] == k)),
                      "the current world lays its biomes out side by side, each with squares of its own (3 on 2 × 2, 5 on 4 × 4)");
                var bs = new[] { "99-1", "Test marsh" };
                sb.AppendLine("       bodies per biome: " + string.Join(", ", bs.Select(b => $"{b} {world.tiles.Where(t => t.biome == b && t.sim != null).Sum(t => TiledWorld.FormCounts(t).Sum(x => x.bodies))}")));
                float ownSum = bs.Sum(world.Diversity), setSum = bs.Sum(world.SetDiversity);
                Check(bs.All(b => world.SetDiversity(b) <= world.Diversity(b) + 1e-4f) && setSum < ownSum,
                      $"a biome's part of the world's diversity counts its species against every biome's: the two share their species, so they score less together ({setSum:0.00}) than alone ({ownSum:0.00}); {string.Join(", ", bs.Select(b => $"{b}: alone {world.Diversity(b):0.00}, together {world.SetDiversity(b):0.00}, tiles {world.tiles.Count(t => t.biome == b)} loaded {world.tiles.Count(t => t.biome == b && t.sim != null)}"))}");
                ws.judgeAcrossBiomes = true; world.settings.judgeAcrossBiomes = true;
                var first = File.GetLastWriteTimeUtc(Path.Combine(folder, "99-1.json"));
                int filesBefore = Directory.GetFiles(folder, "*.json").Length;
                for (int y = 0; y < TiledWorld.ShiftCycleYears + 2; y++) world.BiomeYear();
                Check(File.GetLastWriteTimeUtc(path) == stamp && File.GetLastWriteTimeUtc(Path.Combine(folder, "99-1.json")) == first && Directory.GetFiles(folder, "*.json").Length >= filesBefore,
                      $"judged together, a kept change is a new version and no save is written over ({world.shiftsKept} kept, {world.shiftsUndone} undone; {Directory.GetFiles(folder, "*.json").Length - filesBefore} new versions)");
                // Its views: life drawn by the same blend as the ground.
                var go = new GameObject("two scenes test");
                var views = new TileViews(go.transform, world, ground.world, 3);
                views.Sync(null, 50f, 800f);
                int drawn = views.RigCount + views.ImpostorCount;
                views.Clear(); Object.DestroyImmediate(go);
                Check(drawn > 0, $"the world's views draw the biomes' life across the blended borders ({drawn} bodies drawn)");
            }
            catch (System.Exception e) { Check(false, "threw: " + e); }
            finally
            {
                TiledWorld.levelFolderOverride = null;
                try { Directory.Delete(folder, true); } catch { }
            }
            sb.AppendLine(failed == 0 ? "[TwoScenesTest] ALL PASSED" : $"[TwoScenesTest] {failed} FAILED");
            Debug.Log(sb.ToString());
        }
    }
}
