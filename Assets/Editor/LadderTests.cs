using System.Collections.Generic;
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
                var ws = new SimSettings { worldCells = 64, maxCreatures = 300, initialCreatures = 10, keepBiomeLevels = false, tilesByGround = true, allShifting = false, crowdDown = false };   // (hardening and the room ladder are checked here; crowds moving down below)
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
                foreach (var c in trees) { c.pos = new Vector2(x0 + 1f + (float)r2.NextDouble() * 2f, x0 + 1f + (float)r2.NextDouble() * 2f); c.growth = Mathf.Max(0.12f, (c.form.stats?.buriedShare ?? 0f) + 0.05f); }   // (small and packed: the 4.1 m scale; just above its buried share, so some of it stands above the ground)
                foreach (var c in walkers) { c.pos = new Vector2(x0 + 30f, x0 + 30f); c.rangeMin = Vector2.zero; c.rangeMax = new Vector2(200f, 200f); }
                foreach (var sp in fp.species) sp.peak = Mathf.Max(sp.peak, 24);
                fp.MeasureRooms();
                foreach (var c in walkers) { c.rangeMin = Vector2.zero; c.rangeMax = new Vector2(200f, 200f); }
                fp.MeasureRooms();
                sb.AppendLine($"       founder tile ladder: {fp.LadderText()} (cells of {fw.cellSize} m)");
                int treesIn = trees.Count;
                tw.UpdateLadder(ft);
                var chunk = Held(ft);   // (designer 2026-12-16: every layer exists; the species' chunk is the one with bodies)
                Check(chunk != null && chunk.sim.world.activeW * chunk.sim.world.cellSize < side * ft.sim.world.cellSize, $"255 the small-room species gets a chunk of its own ({ft.rungs.Count} chunks in all, {chunk?.sim.world.activeW} cells a side, the tile {side})");
                if (chunk != null)
                {
                    // Designer 2026-12-15: a scale below the top is 4 chunks side by side, each on its own variety of the blocks.
                    var scale = TiledWorld.ScaleChunks(ft, chunk.sim.world.activeW * chunk.sim.world.cellSize);
                    Check(scale.Count == TiledWorld.Varieties && scale.Select(x => x.variety).Distinct().Count() == TiledWorld.Varieties,
                          $"the scale is {scale.Count} chunks side by side, varieties {string.Join(", ", scale.Select(x => x.variety))}");
                    // (above 1 mm every variety holds the same average of the 4 below, laid out its own way: where its materials lie differs)
                    var grounds = scale.Select(x => { var w0 = x.sim.world; double s = 0; for (int z = 0; z < w0.activeH; z++) for (int xx = 0; xx < w0.activeW; xx++) { int i = z * w0.size + xx; s += w0.map.available[i] * (i % 7 + 1) + w0.map.height[i] * (i % 5 + 1); } return s; }).ToList();
                    Check(scale.All(x => x.blockLevel == TiledWorld.BlockLevelOf(x.sim.world.activeW * x.sim.world.cellSize)) && grounds.Distinct().Count() > 1,
                          $"each stands on its scale's own variety of the blocks (level {chunk.blockLevel}; ground signatures {string.Join(", ", grounds.Select(g => g.ToString("0.###")))})");
                    Check(scale.All(x => x.Pop.creatures.Any(c => !c.dead && !c.Visitor)), $"and each holds the species, run apart ({string.Join(", ", scale.Select(x => x.Pop.creatures.Count(c => !c.dead && !c.Visitor)))} bodies)");
                    {
                        // The ladder view: every step from the bottom to the top builds and says what it shows.
                        tw.StartFilming();   // (designer 2026-12-16: pictures only while watched)
                        var go = new GameObject("ladder view test");
                        var view = new LadderView(go.transform);
                        var steps = LadderView.Steps(ft);
                        var lines = new List<string>();
                        for (int s = 0; s < steps.Count; s++) { view.Show(ft, s); view.Sync(null, 50f, 800f); lines.Add(view.Describe()); }
                        // Designer 2026-12-16: the top draws only its own bodies; its ground is the layer below's clips (no body below is drawn).
                        view.Show(ft, steps.Count - 1); view.Sync(null, 50f, 800f);
                        int topOwn = ft.Pop.creatures.Count(c => !c.dead && !c.Visitor), lowOwn = steps[0].Sum(t => t.Pop.creatures.Count(c => !c.dead && !c.Visitor));
                        string topLine = view.Describe();
                        Check(topLine.Contains("pictures") && steps[steps.Count - 2].All(r => r.clip?.under != null && r.clip.picture != null),
                              $"the top shows the layer below as its ground: its pictures, its bodies from their films ({view.Drawn} drawn, {topOwn} its own, {lowOwn} at the bottom; {ft.rungs.Count(r => r.clip?.picture != null)} of {ft.rungs.Count} chunks have pictures): {topLine}");
                        // Designer 2026-12-16: the 4 chunks of a step flow into each other: across the seams the ground is continuous.
                        int cs = steps.FindIndex(l => l.Contains(chunk));
                        view.Show(ft, cs);
                        float half = LadderView.ShownSide * 0.5f, eps = 0.05f, worst = 0f, rough = 0f;
                        for (int k = 1; k < 20; k++)
                        {
                            float along = -half + k * LadderView.ShownSide / 20f;
                            worst = Mathf.Max(worst, Mathf.Abs(view.GroundAt(new Vector2(-eps, along)) - view.GroundAt(new Vector2(eps, along))));
                            worst = Mathf.Max(worst, Mathf.Abs(view.GroundAt(new Vector2(along, -eps)) - view.GroundAt(new Vector2(along, eps))));
                            rough = Mathf.Max(rough, Mathf.Abs(view.GroundAt(new Vector2(-half * 0.5f - eps, along)) - view.GroundAt(new Vector2(-half * 0.5f + eps, along))));
                        }
                        Check(worst <= Mathf.Max(0.05f, 2f * rough), $"the 4 chunks blend into one ground: the largest step across a seam {worst:0.###} m on screen (inside a chunk {rough:0.###})");
                        view.Clear(); Object.DestroyImmediate(go);
                        Check(steps.Take(steps.Count - 1).Select((l, k) => l.Count == TiledWorld.Varieties && l.All(x => x.blockLevel == k)).All(b => b) && steps[steps.Count - 1].Count == 1 && lines.All(l => l.Length > 0),
                              $"the ladder view shows every step, bottom to top: {string.Join(" | ", lines)}");
                    }
                    int fi = tw.tiles.IndexOf(ft);
                    void Again() { ft = tw.tiles[fi]; fp = ft.Pop; chunk = Held(ft); }   // (a tile that outgrew its ground is made again)
                    var cp = chunk.Pop;
                    int real = cp.creatures.Count(c => !c.dead && !c.copy);
                    var treeSp = cp.SpeciesOf(cp.creatures.First(c => !c.dead).form);
                    Check(real > 0 && real <= treesIn && fp.creatures.Count(c => !c.dead && !c.copy && c.form.rooted) == 0,
                          $"its bodies on the chunk's part of the tile went into the chunk ({real} of {treesIn}); none of them live on the tile any more");
                    var layer = ft.sim.squareLayers.FirstOrDefault(l => l.source == chunk);
                    float standing = cp.creatures.Where(c => !c.dead).Sum(c => c.form.body.mass * Mathf.Max(0f, c.growth - (c.form.stats?.buriedShare ?? 0f))) / (chunk.sim.world.activeW * chunk.sim.world.activeH * chunk.sim.world.CellArea);
                    Check(treeSp != null && treeSp.alive > 0 && !treeSp.Extinct, "its species lives on in the chunk");
                    float realAge0 = cp.creatures.First(c => !c.dead).age;
                    for (int d = 0; d < 3; d++) { tw.Advance(1f); Again(); }
                    cp = chunk.Pop; layer = ft.sim.squareLayers.FirstOrDefault(l => l.source == chunk);
                    standing = cp.creatures.Where(c => !c.dead).Sum(c => c.form.body.mass * Mathf.Max(0f, c.growth - (c.form.stats?.buriedShare ?? 0f))) / (chunk.sim.world.activeW * chunk.sim.world.activeH * chunk.sim.world.CellArea);
                    if (ft.sim.world.cellSize > 0f) { tw.Advance(31f); Again(); cp = chunk.Pop; layer = ft.sim.squareLayers.FirstOrDefault(l => l.source == chunk); standing = cp.creatures.Where(c => !c.dead).Sum(c => c.form.body.mass * Mathf.Max(0f, c.growth - (c.form.stats?.buriedShare ?? 0f))) / (chunk.sim.world.activeW * chunk.sim.world.activeH * chunk.sim.world.CellArea); }
                    Check(layer != null && fp.copyCount == 0 && Mathf.Abs(layer.capPerM2 * TiledWorld.Varieties - standing) <= 0.3f * standing + 1e-3f,
                          $"256 one rung up the chunk is the state of its squares, not bodies: {layer?.capPerM2:0.###} kg per m² standing (the chunk holds {standing:0.###}), {fp.copyCount} copies");
                    var aReal = cp.creatures.FirstOrDefault(c => !c.dead);
                    Check(layer != null && aReal != null && aReal.age > realAge0, $"the chunk's bodies are simulated on their own scale (the tile now {ft.sim.world.activeW * ft.sim.world.cellSize:0} m, cells of {ft.sim.world.cellSize} m)");
                    // 257/258: what the bodies above did to the squares is done to the chunk, on average.
                    float g0 = cp.creatures.Where(c => !c.dead).Sum(c => c.growth * c.form.body.mass);
                    var tw0 = ft.sim.world;
                    int cell0 = tw0.CellOf(new Vector2(-tw0.extent * 0.5f + 0.5f * tw0.cellSize, -tw0.extent * 0.5f + 0.5f * tw0.cellSize));
                    float crushed0 = layer.crushed;
                    for (int i = 0; i < 40; i++) ft.sim.TrampleSquares((tw0.activeH - 1 - i % tw0.activeH) * tw0.size + (tw0.activeW - 1 - (i / tw0.activeH) % tw0.activeW), 1e5f, 2f);
                    Check(layer.crushed > crushed0, $"a heavy body walking over the squares crushes what can't take its weight ({layer.crushed:0.00} kg)");
                    {
                        // Designer 2026-12-15: stand-ins of the bigger scale's bodies are drawn into the chunk each pass (by how many stand
                        // on that much ground above); they take turns but never age or breed; a chunk runs for turns, not time.
                        var cw = chunk.sim.world; var tw1 = ft.sim.world;
                        float share = cw.activeW * cw.activeH * cw.CellArea / Mathf.Max(1e-9f, tw1.activeW * tw1.activeH * tw1.CellArea);
                        int above = ft.Pop.creatures.Count(c => !c.dead && !c.Visitor);
                        var ins = cp.creatures.Where(c => !c.dead && c.standIn).ToList();
                        sb.AppendLine($"       stand-ins in the chunk: {ins.Count} (expected about {above * share:0.00}: {above} bodies above, the chunk {share:0.0000} of their ground)");
                        Check(ins.All(c => c.standInOf != null && ft.Pop.forms.Contains(c.standInOf)) && ins.Count <= above * share * 3f + 3f, "stand-ins stand for bodies of the scale above, about as many as stand on that much ground there");
                        if (ins.Count == 0) { var src = ft.Pop.creatures.FirstOrDefault(c => !c.dead && !c.Visitor); var si = src != null ? cp.AddStandIn(src, ft.Pop) : null; if (si != null) ins.Add(si); }   // (this tile is far bigger than its chunk: one is placed by hand)
                        if (ins.Count > 0)
                        {
                            var one = ins[0]; float age0 = one.age; int born0 = cp.born;
                            for (int d = 0; d < 5; d++) chunk.sim.Advance(1f);
                            Check(one.age == age0 && cp.creatures.Count(c => c.standIn && c.motherId == one.id) == 0, "a stand-in takes turns but never ages or breeds");
                        }
                        float turnShare = tw.TurnShare(chunk);
                        Check(turnShare > 0f && turnShare <= 1f, $"the chunk runs for turns: {turnShare:0.000} of each day (its longest life over its ladder's longest)");
                    }
                    float before = ft.sim.SquareKgAt(cell0);
                    var food = new float[CreatureNutrition.Count];
                    float ate = 0f;
                    for (int i = 0; i < tw0.activeW * tw0.activeH && ate < 0.3f * g0; i++) { int cc = (i / tw0.activeW) * tw0.size + i % tw0.activeW; ate += ft.sim.TakeSquareKg(cc, 0.3f * g0, food, out _); }
                    Check(before > 0f && ate > 0f && food.Sum() > 0f, $"a bigger body grazes the squares: {ate:0.00} kg taken, of what the chunk's bodies are made");
                    tw.Advance(1f); Again(); cp = chunk.Pop;
                    float g1 = cp.creatures.Where(c => !c.dead).Sum(c => c.growth * c.form.body.mass);
                    Check(chunk.saved.bittenKg > 0f, $"257 back at the bottom of the ladder the kg grazed above is taken off the chunk's bodies ({chunk.saved.bittenKg:0.0} kg; their mass {g0:0.0} -> {g1:0.0} kg)");
                    Check(chunk.saved.killed > 0f || chunk.saved.killsPerM2Day.Values.Any(v => v > 0f), $"258 and the bodies crushed above are killed in the chunk, on average ({chunk.saved.killed} so far)");
                    // Regrowth and step 262.
                    layer = ft.sim.squareLayers.First(l => l.source == chunk);
                    int cell1 = cell0;
                    for (int i = 0; i < tw0.activeW * tw0.activeH; i++) { int cc = (i / tw0.activeW) * tw0.size + i % tw0.activeW; if (!ft.sim.world.blocked[cc]) { cell1 = cc; break; } }   // (on ground, not under water)
                    layer.kg[cell1] = 0f;
                    tw.Advance(15f); Again(); layer = ft.sim.squareLayers.First(l => l.source == chunk);   // (the ground grows on its world tick)
                    Check(layer.kg[cell1] > 0f, $"grazed squares grow back at the chunk's rate ({layer.regrowPerDay:0.###} of the gap a day)");
                    layer.kg[cell1] = 0f;
                    ft.sim.RefillSquares(ft.sim.world.CellCenter(cell1), 0.1f);
                    Check(Mathf.Approximately(layer.kg[cell1], layer.capPerM2 * ft.sim.world.CellArea), "262 a traveller crossing the edge comes onto squares as their chunk left them");
                    // 263: whole-population mutants.
                    cp = chunk.Pop;
                    Check(cp.standsFor > 1.5f && cp.MutationChance > ws.creatureMutationChance, $"263 the chunk stands for {cp.standsFor:0.0} copies of itself; a birth there is a mutant {cp.MutationChance:P1} of the time (one body: {ws.creatureMutationChance:P1})");
                    int forms0 = cp.forms.Count;
                    var mutant = cp.SpawnMutant();
                    Check(mutant != null && cp.forms.Count == forms0 + 1 && !mutant.copy, "a sleeping chunk's mutant becomes a real body, of a new form");
                    // The squares are set again each month from the chunk's frames (its animation).
                    float relay0 = ft.lastCopyDay;
                    for (int d = 0; d < 31; d++) { tw.Advance(1f); Again(); }
                    Check(ft.lastCopyDay > relay0 && chunk.saved.lastFrame >= 0 && chunk.saved.Newest.Count > 0, $"256 the squares are set again each month from the chunk, whose bodies are kept as monthly frames to show (last on day {ft.lastCopyDay:0})");
                    {
                        // Designer 2026-12-16: the ladder on screen shows its bodies living: a watched ladder never sleeps, its lowest
                        // step's bodies are drawn, and between looks they move, eat and age.
                        var go = new GameObject("ladder watch test");
                        var view = new LadderView(go.transform);
                        tw.watched = ft;
                        ft.asleep = true;   // (as a steady tile would be)
                        int ws0 = LadderView.Steps(ft).FindIndex(l => l.Contains(chunk));   // (the step its bodies live on)
                        view.Show(ft, ws0); view.Sync(null, 50f, 800f);
                        int drawn = view.Drawn;
                        var low = LadderView.Steps(ft)[ws0];
                        var seenAt = low.SelectMany(x => x.Pop.creatures.Where(c => !c.dead)).ToDictionary(c => c, c => (c.pos, c.age, c.eatenKg, c.energy));
                        float day0 = low[0].sim.Day;
                        for (int i = 0; i < 5; i++) { tw.Advance(0.2f); view.Show(ft, ws0); view.Sync(null, 50f, 800f); }
                        int changed = seenAt.Count(kv => !kv.Key.dead && ((kv.Key.pos - kv.Value.pos).sqrMagnitude > 1e-10f || kv.Key.eatenKg != kv.Value.eatenKg || kv.Key.energy != kv.Value.energy));
                        string line = view.Describe();
                        view.Clear(); Object.DestroyImmediate(go);
                        tw.watched = null;
                        Check(!ft.asleep && low[0].sim.Day > day0 && drawn > 0 && changed > 0,
                              $"the ladder on screen runs as it is watched (awake {!ft.asleep}; its lowest step a day on: {low[0].sim.Day - day0:0.##} days; {drawn} bodies drawn, {changed} of {seenAt.Count} moved, ate or spent energy): {line}");
                        Again();
                    }
                    // Saves keep the chunk.
                    cp = chunk.Pop;
                    string json = JsonUtility.ToJson(tw.ToSave(5));
                    var back = TiledWorld.FromSave(JsonUtility.FromJson<TiledSave>(json), new SimSettings());
                    var bft = back.tiles[fi];
                    int ci = ft.rungs.IndexOf(chunk);
                    Check(bft.rungs.Count == ft.rungs.Count && bft.rungs.Select((x, i) => x.variety == ft.rungs[i].variety).All(b => b) && ci >= 0 && bft.rungs[ci].Pop.creatures.Count(c => !c.dead) == cp.creatures.Count(c => !c.dead && !c.copy) && Mathf.Approximately(bft.sim.world.cellSize, ft.sim.world.cellSize),
                          $"a save keeps the tile's chunks ({bft.rungs.Count}, each its variety) and their bodies, and the tile's own size of cells");
                    // Designer 2026-12-16: with no roamers left, the layers stay (each still 4 chunks, from 1 mm up); nothing is thrown away.
                    foreach (var c in fp.creatures) if (!c.copy) c.dead = true;
                    fp.RemoveDead();
                    int inChunk = cp.creatures.Count(c => !c.dead);
                    cp.MeasureRooms(); fp.MeasureRooms();
                    tw.UpdateLadder(ft);
                    tw.Advance(1f); Again();
                    int living = fp.creatures.Count(c => !c.dead && !c.copy && !c.Visitor) + ft.rungs.Sum(r => r.Pop.creatures.Count(c => !c.dead && !c.Visitor));
                    var kept = TiledWorld.Scales(ft);
                    bool layersKept = kept.Take(kept.Count - 1).Select((l, k) => l.Count == TiledWorld.Varieties && l.All(x => x.blockLevel == k)).All(b => b) && kept.Count > 1;
                    Check(layersKept && (inChunk == 0 || living > 0), $"with the roamers gone the layers stay ({kept.Count - 1} below the {ft.sim.world.activeW * ft.sim.world.cellSize:0.#} m tile, 4 chunks each) and the chunk's species lives on ({inChunk} in its chunk before, {living} living on the ladder)");
                }


                // ---- Designer 2026-12-15: the blocks under the ladder: 1 mm pieces each of their own hardness and nutrient; each 2 mm piece the
                // average of the 1 mm pieces it is laid out from; and so on up ----
                {
                    var bb = new Evolution.World.BlockBiome(7, Evolution.World.GroundMaterialLibrary.Elements.Length);
                    bb.BuildUpTo(0.004f);
                    var mm1 = bb.levels[0];
                    Check(mm1.Length == 4 && mm1.Select(v => v.hardness).Distinct().Count() == 4 && mm1.Select(v => string.Join(",", v.conc)).Distinct().Count() == 4,
                          $"four 1 mm pieces, each its own hardness ({string.Join(", ", mm1.Select(v => v.hardness.ToString("0.00")))}) and mix of nutrients");
                    bool averaged = true;
                    for (int lv = 1; lv < bb.levels.Count; lv++)
                        foreach (var v in bb.levels[lv])
                            for (int s = 0; s < v.conc.Length; s++)
                            {
                                float mean = v.layout.Average(i => bb.levels[lv - 1][i].conc[s]);
                                if (Mathf.Abs(mean - v.conc[s]) > 1e-4f) averaged = false;
                            }
                    Check(averaged && bb.levels.Count >= 3, $"every 2 mm piece is the average of the 1 mm pieces in its 2 × 2, every 4 mm one of its 2 mm pieces ({bb.levels.Count} scales up to 4 mm)");
                }

                // ---- Designer 2026-12-14: a species past 20 bodies on a piece moves down a scale at once ----
                {
                    var cs = new SimSettings { worldCells = 64, maxCreatures = 300, initialCreatures = 10, keepBiomeLevels = false, allShifting = false };
                    cs.regions = TiledWorld.BiomesWorld();
                    var cw = new TiledWorld(cs, cs.regions, 11);
                    var ct = cw.founderTile;
                    foreach (var c in ct.Pop.creatures) c.dead = true;
                    ct.Pop.RemoveDead();
                    ct.sim.settings.maxCreatures = 2000;
                    var cww = ct.sim.world;
                    float cx0 = -cww.extent * 0.5f;
                    var small = ct.Pop.Place(Founders.RootedForm(), new Vector2(cx0 + 2f, cx0 + 2f), 40, true, true);
                    var cr = new System.Random(3);
                    foreach (var c in small) { c.pos = new Vector2(cx0 + 0.5f + (float)cr.NextDouble() * (cww.activeW * cww.cellSize - 1f), cx0 + 0.5f + (float)cr.NextDouble() * (cww.activeH * cww.cellSize - 1f)); c.growth = 0.05f; }
                    var csp = ct.Pop.SpeciesOf(small[0].form);
                    int before = ct.Pop.creatures.Count(c => !c.dead && ct.Pop.SpeciesOf(c.form) == csp);
                    cw.Advance(1f);
                    ct = cw.founderTile;
                    int onTile = ct.Pop.creatures.Count(c => !c.dead && !c.copy && ct.Pop.SpeciesOf(c.form) == csp);
                    var down = Held(ct);
                    int inDown = down?.Pop.creatures.Count(c => !c.dead) ?? 0;
                    var downScale = down != null ? TiledWorld.ScaleChunks(ct, down.sim.world.activeW * down.sim.world.cellSize) : new List<TiledWorld.Tile>();
                    int inScale = downScale.Sum(x => x.Pop.creatures.Count(c => !c.dead && !c.Visitor));
                    Check(before > CreaturePopulation.RungBodies && onTile == 0 && down != null && downScale.Count == TiledWorld.Varieties && inScale == before && downScale.All(x => x.Pop.creatures.Count(c => !c.dead && !c.Visitor) >= before / TiledWorld.Varieties - 1) && cw.crowdMoves > 0,
                          $"a species past 20 bodies on the tile ({before}) moves down a scale at once, all of it, divided between its 4 chunks ({inScale} in all, none copied): {inDown} on a {(down != null ? down.sim.world.activeW * down.sim.world.cellSize : 0f):0.##} m chunk, {onTile} left on the {ct.sim.world.activeW * ct.sim.world.cellSize:0.#} m tile");
                }
                // ---- Designer 2026-12-16: every layer from 1 mm up exists; a species under 20 on its layer for 20 years moves up as it is ----
                {
                    var us = new SimSettings { worldCells = 64, maxCreatures = 300, initialCreatures = 10, keepBiomeLevels = false, allShifting = false };
                    us.regions = TiledWorld.BiomesWorld();
                    var uw = new TiledWorld(us, us.regions, 13);
                    var ut = uw.founderTile;
                    uw.Advance(1f);
                    ut = uw.founderTile;
                    var layers = TiledWorld.Scales(ut);
                    int topLevel = TiledWorld.BlockLevelOf(ut.sim.world.activeW * ut.sim.world.cellSize);
                    bool every = layers.Count - 1 == topLevel && layers.Take(layers.Count - 1).Select((l, k) => l.Count == TiledWorld.Varieties && l.All(x => x.blockLevel == k)).All(b => b);
                    Check(every, $"every layer from 1 mm up exists, 4 chunks each, bodies or none ({layers.Count - 1} layers below the {ut.sim.world.activeW * ut.sim.world.cellSize:0.#} m tile)");
                    var form = Founders.RootedForm();
                    int L = Enumerable.Range(0, layers.Count - 1).FirstOrDefault(k => layers[k][0].sim.world.activeW * layers[k][0].sim.world.cellSize >= 3f * form.Length);
                    if (L == 0 && layers.Count > 1 && layers[0][0].sim.world.activeW * layers[0][0].sim.world.cellSize < 3f * form.Length) L = layers.Count - 2;   // (none so big: the biggest chunk layer)
                    var from = layers[L][1];
                    var fw2 = from.sim.world;
                    var five = from.Pop.Place(form, new Vector2(-fw2.extent * 0.5f + fw2.activeW * fw2.cellSize * 0.5f, -fw2.extent * 0.5f + fw2.activeW * fw2.cellSize * 0.5f), 5, true, true);
                    string name = from.Pop.SpeciesOf(five[0].form).name;
                    ut.underSince[name + "@" + L] = ut.sim.Day - (TiledWorld.StayYears - 1f) * EvolutionSim.DaysPerYear;
                    uw.ClimbStable(ut);
                    bool stayed = five.All(c => !c.dead) && uw.stableClimbs == 0;
                    ut.underSince[name + "@" + L] = ut.sim.Day - (TiledWorld.StayYears + 1f) * EvolutionSim.DaysPerYear;
                    uw.ClimbStable(ut);
                    layers = TiledWorld.Scales(ut);
                    int left = layers[L].Sum(x => x.Pop.creatures.Count(c => !c.dead && !c.Visitor && x.Pop.SpeciesOf(c.form)?.name == name));
                    var pf = five[0].form;
                    var above = layers[L + 1].Select(x => x.Pop.creatures.Count(c => !c.dead && !c.Visitor && (c.form == pf || x.Pop.MirrorOf(c.form) == pf))).ToList();   // (each piece keeps its own record of a species: followed by its form)
                    Check(stayed && five.Count == 5 && left == 0 && above.All(n => n == 5) && uw.stableClimbs == 1 && ut.climbed.Count >= TiledWorld.Varieties,
                          $"5 bodies of a species on one chunk of layer {L + 1}: still there after 19 years; after 20+ they move up, each chunk of the layer above gets all 5 ({string.Join(", ", above)}; {left} left)");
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
        /// <summary>The first chunk of a ladder with bodies of its own on it.</summary>
        static TiledWorld.Tile Held(TiledWorld.Tile t) => t.rungs.FirstOrDefault(r => r.Pop.creatures.Any(c => !c.dead && !c.Visitor));
    }
}
