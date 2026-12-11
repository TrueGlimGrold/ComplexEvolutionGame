using System.Linq;
using System.Text;
using Evolution.Body;
using Evolution.Creatures;
using Evolution.Sim;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>Phase 31: the scale ladder (room each species needs, rungs), ground classes and saved chunks.</summary>
    public static class LadderTests
    {
        public static void Run()
        {
            var sb = new StringBuilder("[LadderTests]\n");
            int failed = 0;
            void Check(bool ok, string what) { sb.AppendLine((ok ? "  PASS " : "  FAIL ") + what); if (!ok) failed++; }
            try
            {
                // ---- 255: room and rungs ----
                var (sim, _) = VisualsTests.World(4, 0, x => { x.worldCells = 128; x.creatureArrivalYear = 1000f; x.maxCreatures = 400; });
                var pop = sim.creatures;
                sim.Advance(0.05f);
                var spot = pop.creatures.First(c => c.form.rooted).pos;
                foreach (var c in pop.creatures) c.dead = true;
                pop.RemoveDead();
                var still = Founders.RootedForm();
                var mover = OldBodies.Default();
                var rare = still.Copy();
                var stills = pop.Place(still, spot, 20, true, true);
                var movers = pop.Place(mover, spot, 20, true, true);
                var rares = pop.Place(rare, spot, 3, true, true);
                var rng = new System.Random(3);
                foreach (var c in stills.Concat(movers).Concat(rares))
                    c.pos = spot + new Vector2((float)rng.NextDouble() * 12f - 6f, (float)rng.NextDouble() * 12f - 6f);
                // A year of travel: the movers each roam a 30 m box, the still bodies none.
                foreach (var c in movers) { c.trail = Vector2.zero; c.rangeMin = Vector2.zero; c.rangeMax = new Vector2(30f, 30f); }
                foreach (var c in stills.Concat(rares)) { c.trail = c.rangeMin = c.rangeMax = Vector2.zero; }
                foreach (var s in pop.species) s.peak = Mathf.Max(s.peak, pop.creatures.Count(c => !c.dead && pop.SpeciesOf(c.form) == s));
                pop.MeasureRooms();
                var rStill = pop.rooms.FirstOrDefault(r => r.species == pop.SpeciesOf(stills[0].form));
                var rMove = pop.rooms.FirstOrDefault(r => r.species == pop.SpeciesOf(movers[0].form));
                var rRare = pop.rooms.FirstOrDefault(r => r.species == pop.SpeciesOf(rares[0].form));
                sb.AppendLine($"       ladder: {pop.LadderText()}");
                Check(rStill != null && rMove != null && rRare != null, "every species gets its room measured");
                if (rStill != null && rMove != null)
                {
                    Check(rMove.room > RungSpanTimes(rStill.room), $"255 a body that ranges far needs far more room than one that stays put ({rMove.room:0} m² vs {rStill.room:0} m² for 20)");
                    var gStill = pop.ladder.FindIndex(g => g.members.Contains(rStill)); var gMove = pop.ladder.FindIndex(g => g.members.Contains(rMove));
                    Check(gStill >= 0 && gMove > gStill, $"so they sit on different rungs, the roamer higher (rungs {gStill} and {gMove} of {pop.ladder.Count})");
                    Check(pop.ladder[gStill].side > 0f && pop.ladder[gMove].side > pop.ladder[gStill].side, $"each rung's chunk is as big as its species need ({pop.ladder[gStill].side:0.0} m and {pop.ladder[gMove].side:0.0} m a side)");
                }
                if (rRare != null)
                {
                    var g = pop.ladder.Find(x => x.members.Contains(rRare));
                    Check(g != null && g.top && g == pop.ladder[pop.ladder.Count - 1] && g.side >= pop.ladder.Max(x => x.side) - 1e-3f,
                          "a species that never had 20 bodies is on the top rung, on the biggest chunk");
                }
                Check(movers.All(c => c.rangeMax == Vector2.zero && c.trail == Vector2.zero), "every body's range starts afresh for the next year");
                // Travel is followed across a tile's wrapping edge (its trail does not wrap).
                var t = movers[0]; t.Travel(new Vector2(5f, 0f)); t.Travel(new Vector2(5f, 2f));
                Check(Mathf.Approximately(t.rangeMax.x, 10f) && Mathf.Approximately(t.rangeMax.y, 2f), "a body's range follows where it went, not where the ground wraps");

                // ---- 259: a tile for each kind of ground of a biome ----
                var ws = new SimSettings { worldCells = 64, maxCreatures = 300, initialCreatures = 10, keepBiomeLevels = false, tilesByGround = true };
                Evolution.World.BiomeLibrary.List();
                ws.regions = TiledWorld.BiomesWorld();
                var tw = new TiledWorld(ws, ws.regions, 5);
                sb.AppendLine("       tiles: " + string.Join(", ", tw.tiles.Select(x => x.Name)));
                bool distinct = tw.tiles.GroupBy(x => x.biome).All(g => g.Select(x => x.groundClass).Distinct().Count() == g.Count());
                Check(distinct && tw.tiles.All(x => x.groundClass >= 0), "each tile stands for one kind of ground of its biome, no two the same");
                var shares = tw.tiles.Select(x => GroundClasses.Shares(x.sim.world, 0, 0, TiledWorld.SquareCells, TiledWorld.SquareCells)[x.groundClass]).ToList();
                Check(shares.Average() >= 0.5f, $"a tile's ground is mostly its own kind (on average {shares.Average():P0} of its first square)");

                // ---- 255-258, 262, 263: a tile's smaller rung on a chunk of its own, standing on the tile as copies ----
                var ft = tw.founderTile;
                var fp = ft.Pop;
                for (int d = 0; d < 5; d++) tw.Advance(1f);
                int side = 4 * TiledWorld.SquareCells;
                ft.sim.world.SetTile(side, side);
                ft.sim.settings.maxCreatures = 2000;
                foreach (var c in fp.creatures) c.dead = true;
                fp.RemoveDead();
                var fw = ft.sim.world;
                float x0 = -fw.extent * 0.5f;
                var corner = new Vector2(x0 + 6f, x0 + 6f);
                var trees = fp.Place(Founders.RootedForm(), corner, 24, true, true);
                var walkers = fp.Place(OldBodies.Default(), corner, 24, true, true);
                var r2 = new System.Random(5);
                foreach (var c in trees) { c.pos = new Vector2(x0 + 1f + (float)r2.NextDouble() * 8f, x0 + 1f + (float)r2.NextDouble() * 8f); c.growth = 0.3f; }
                foreach (var c in walkers) { c.pos = new Vector2(x0 + 30f, x0 + 30f); c.rangeMin = Vector2.zero; c.rangeMax = new Vector2(200f, 200f); }
                foreach (var sp in fp.species) sp.peak = Mathf.Max(sp.peak, 24);
                fp.MeasureRooms();
                foreach (var c in walkers) { c.rangeMin = Vector2.zero; c.rangeMax = new Vector2(200f, 200f); }
                fp.MeasureRooms();
                sb.AppendLine($"       founder tile ladder: {fp.LadderText()} (cells of {fw.cellSize} m)");
                int treesIn = trees.Count;
                tw.UpdateLadder(ft);
                var chunk = ft.rungs.FirstOrDefault();
                Check(chunk != null && ft.rungs.Count == 1 && chunk.sim.world.activeW < side, $"255 the small-room species gets a chunk of its own ({ft.rungs.Count} chunk, {chunk?.sim.world.activeW} cells a side, the tile {side})");
                if (chunk != null)
                {
                    var cp = chunk.Pop;
                    int real = cp.creatures.Count(c => !c.dead && !c.copy), copies = fp.creatures.Count(c => !c.dead && c.copy);
                    var treeSp = fp.SpeciesOf(trees[0].form);
                    Check(real > 0 && real <= treesIn && fp.creatures.Count(c => !c.dead && !c.copy && c.form.rooted) == 0,
                          $"its bodies on the chunk's part of the tile went into the chunk ({real} of {treesIn}); none of them live on the tile any more");
                    Check(copies >= real * 4 && fp.copyCount == copies && fp.Bodies == fp.creatures.Count - copies,
                          $"256 on the tile they stand as copies over all its ground ({copies}), not counted as living bodies");
                    Check(treeSp != null && treeSp.alive > 0 && !treeSp.Extinct, "its species is still alive on the tile (as copies), not extinct");
                    var aCopy = fp.creatures.First(c => c.copy && !c.dead);
                    float age0 = aCopy.age, realAge0 = cp.creatures.First(c => !c.dead).age;
                    for (int d = 0; d < 3; d++) tw.Advance(1f);
                    var aReal = cp.creatures.FirstOrDefault(c => !c.dead);
                    Check(aCopy.age == age0 && aReal != null && aReal.age > realAge0, "copies are not simulated (no ageing); the chunk's bodies are");
                    // 257/258: what the bodies above did to the copies is done to the chunk.
                    float g0 = cp.creatures.Where(c => !c.dead).Sum(c => c.growth * c.form.body.mass);
                    var cf = fp.creatures.First(c => c.copy && !c.dead).form;
                    fp.copyKgEaten[cf] = 0.3f * g0 * (fp.creatures.Count(c => c.copy) / (float)Mathf.Max(1, real));
                    int killedN = 0;
                    foreach (var c in fp.creatures.Where(c => c.copy && !c.dead).Take(10)) { c.dead = true; c.deathCause = "Killed"; killedN++; }
                    fp.RemoveDead();
                    tw.Advance(1f);
                    float g1 = cp.creatures.Where(c => !c.dead).Sum(c => c.growth * c.form.body.mass);
                    Check(chunk.saved.bittenKg > 0f && g1 < g0, $"257 kg bitten off the copies are bitten off the chunk's bodies ({chunk.saved.bittenKg:0.0} kg; their mass {g0:0.0} -> {g1:0.0} kg)");
                    Check(chunk.saved.killsPerM2Day.Values.Any(v => v > 0f), $"258 copies killed ({killedN}) are handed down as kills per m² for the chunk's next pass");
                    // 262: a body coming in over the tile's edge finds the copies as their chunk left them.
                    var bitten = fp.creatures.First(c => c.copy && !c.dead);
                    bitten.growth = bitten.copyGrowth * 0.2f;
                    fp.RenewAround(bitten.pos, 1f);
                    Check(Mathf.Approximately(bitten.growth, bitten.copyGrowth), "262 a traveller crossing the edge comes onto ground with the chunk's numbers (the copies there renewed)");
                    // 263: whole-population mutants.
                    Check(cp.standsFor > 1.5f && cp.MutationChance > ws.creatureMutationChance, $"263 the chunk stands for {cp.standsFor:0.0} copies of itself; a birth there is a mutant {cp.MutationChance:P1} of the time (one body: {ws.creatureMutationChance:P1})");
                    int forms0 = cp.forms.Count;
                    var mutant = cp.SpawnMutant();
                    Check(mutant != null && cp.forms.Count == forms0 + 1 && !mutant.copy, "a sleeping chunk's mutant becomes a real body, of a new form");
                    // Copies laid again each month from the chunk's newest frame.
                    float relay0 = ft.lastCopyDay;
                    for (int d = 0; d < 31; d++) tw.Advance(1f);
                    Check(ft.lastCopyDay > relay0 && chunk.saved.lastFrame >= 0, $"256 the copies are laid again each month from the chunk's frames (last on day {ft.lastCopyDay:0})");
                    // Saves keep the chunk.
                    string json = JsonUtility.ToJson(tw.ToSave(5));
                    var back = TiledWorld.FromSave(JsonUtility.FromJson<TiledSave>(json), new SimSettings());
                    var bft = back.tiles[tw.tiles.IndexOf(ft)];
                    Check(bft.rungs.Count == 1 && bft.rungs[0].Pop.creatures.Count(c => !c.dead) == cp.creatures.Count(c => !c.dead && !c.copy),
                          "a save keeps the tile's chunk and its bodies");
                    // Back up: with no roamers left, one rung: the chunk's bodies are laid over the tile again.
                    foreach (var c in fp.creatures) if (!c.copy) c.dead = true;
                    fp.RemoveDead();
                    int inChunk = cp.creatures.Count(c => !c.dead);
                    cp.MeasureRooms(); fp.MeasureRooms();
                    tw.UpdateLadder(ft);
                    int realTop = fp.creatures.Count(c => !c.dead && !c.copy);
                    Check(ft.rungs.Count == 0 && fp.copyCount == 0 && realTop >= inChunk, $"a ladder of one rung needs no chunk: its {inChunk} bodies laid over the tile again ({realTop} there)");
                }

                // ---- 261: a biome hardens once it held 20 bodies of one species for 20 years on one of its chunks ----
                var hb = tw.tiles.First(x => Evolution.World.EvolvingBiomes.Hardens(x.biome));
                foreach (var c in hb.Pop.creatures) c.dead = true;
                hb.Pop.RemoveDead();
                hb.sim.settings.maxCreatures = 200;
                var placed = hb.Pop.Place(Founders.RootedForm(), Vector2.zero, 22, true, true);
                var psp = hb.Pop.SpeciesOf(placed[0].form);
                int h0 = tw.hardenings;
                hb.heldYears[psp] = Mathf.RoundToInt(ws.hardenSteadyYears) - 2;
                tw.BiomeYear(hb.biome);
                Check(tw.hardenings == h0, $"after {Mathf.RoundToInt(ws.hardenSteadyYears) - 1} years of 20 bodies {hb.biome} has not hardened yet");
                hb = tw.tiles.First(x => x.biome == hb.biome && x.heldYears.ContainsKey(psp));
                tw.BiomeYear(hb.biome);
                Check(tw.hardenings == h0 + 1, $"after {Mathf.RoundToInt(ws.hardenSteadyYears)} years it hardens ({tw.biomeLog.LastOrDefault()})");

                // ---- 260: biomes take turns of the same length; a waiting biome is kept as text ----
                var ts = new SimSettings { worldCells = 64, maxCreatures = 300, initialCreatures = 10, keepBiomeLevels = false, biomeTurnDays = 10f, biomesAsText = true };
                ts.regions = TiledWorld.BiomesWorld();
                var tt = new TiledWorld(ts, ts.regions, 7);
                int biomes = tt.tiles.Select(x => x.biome).Distinct().Count();
                tt.Advance(20f);
                Check(tt.turnsRun == 2 * biomes && Mathf.Abs(tt.Day - 20f) < 0.01f, $"20 days in turns of 10: {tt.turnsRun} turns for {biomes} biomes, the world on day {tt.Day:0.0}");
                Check(tt.heldAsText > 0 && tt.tiles.Count(x => x.heldText != null) >= tt.tiles.Count - tt.tiles.Count(x => x.biome == tt.tiles[0].biome),
                      $"biomes waiting for their turn are kept as text ({tt.tiles.Count(x => x.heldText != null)} of {tt.tiles.Count} tiles now)");
                var tback = TiledWorld.FromSave(JsonUtility.FromJson<TiledSave>(JsonUtility.ToJson(tt.ToSave(7))), new SimSettings());
                var days = tback.tiles.Select(x => x.sim.Day).ToList();
                Check(days.All(dd => Mathf.Abs(dd - 20f) < 1.01f), $"every biome ran the same time: {string.Join(", ", days.Select(dd => dd.ToString("0.0")))} days");
                tt.Advance(10f);
                Check(tt.LivingBodies.Any() || tt.tiles.Any(x => x.heldText != null), "and it runs on from text");
            }
            catch (System.Exception e) { failed++; sb.AppendLine("  FAIL exception " + e); }
            sb.AppendLine(failed == 0 ? "ALL PASSED" : $"{failed} FAILED");
            if (failed == 0) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
        }

        static float RungSpanTimes(float room) => room * CreaturePopulation.RungSpan;
    }
}
