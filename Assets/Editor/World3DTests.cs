using System.Collections.Generic;
using System.Linq;
using System.Text;
using Evolution.Creatures;
using Evolution.Sim;
using Evolution.World;
using UnityEditor;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Phase 17 (roadmap steps 165-172): surface patches, cliffs and mountains, caves, oceans, 3D water, air layers, oxygen
    /// and pathfinding. Chunks (step 164) are in <see cref="ChunkTests"/>.
    /// </summary>
    public static class World3DTests
    {
        public static void Run()
        {
            var sb = new StringBuilder("[World3DTest]\n");
            int failures = 0;
            void Check(bool ok, string what) { if (!ok) failures++; sb.AppendLine((ok ? "  PASS " : "  FAIL ") + what); }

            // ---- 166: cliffs, canyons and peaks ----
            {
                WorldSettings Highland(float cliffs, float canyons, float peaks)
                {
                    var ws = new WorldSettings { size = 128, reliefMetres = 40f, ridges = 1.2f, oceanFraction = 0.15f };
                    ws.cliffs = cliffs; ws.cliffHeight = 6f; ws.canyons = canyons; ws.canyonDepth = 12f; ws.peaks = peaks;
                    return ws;
                }
                int Steep(WorldMap m, float deg) => m.slope.Count(a => a > deg);
                int Sea(WorldMap m) { int k = 0; for (int i = 0; i < m.CellCount; i++) if (m.IsWater(i) && m.Water(i).type == GroundType.Seawater) k++; return k; }
                var smooth = WorldGenerator.Generate(Highland(0f, 0f, 0f), 11);
                var cliffy = WorldGenerator.Generate(Highland(0.45f, 0f, 0f), 11);
                var canyon = WorldGenerator.Generate(Highland(0.45f, 0.6f, 0f), 11);
                var peaky = WorldGenerator.Generate(Highland(0.45f, 0.6f, 1.2f), 11);
                Check(Steep(cliffy, 60f) > Steep(smooth, 60f) + 50,
                      $"terraces make cliff faces steeper than 60° ({Steep(smooth, 60f)} cells without, {Steep(cliffy, 60f)} with)");
                int Flat(WorldMap m) { int k = 0; for (int i = 0; i < m.CellCount; i++) if (!m.IsWater(i) && m.slope[i] < 10f) k++; return k; }
                Check(Flat(cliffy) > Flat(smooth) * 1.1f, $"with flat ledges between them ({Flat(smooth)} land cells under 10° without terraces, {Flat(cliffy)} with)");
                Check(Sea(cliffy) == Sea(smooth) && Sea(peaky) == Sea(smooth), $"the coast stays where it was (sea cells {Sea(smooth)} / {Sea(cliffy)} / {Sea(peaky)})");
                int carved = 0;
                for (int i = 0; i < canyon.CellCount; i++) if (cliffy.height[i] - canyon.height[i] > 3f) carved++;
                Check(carved > 30, $"canyons cut more than 3 m deep into {carved} cells");
                Check(peaky.height.Max() > canyon.height.Max() + 3f, $"peaks rise higher ({canyon.height.Max():0} m -> {peaky.height.Max():0} m)");
            }

            // ---- 165: surface patches ----
            var assets = TreeSceneSetup.EnsureAssets();
            var s = new SimSettings();
            var sim = new EvolutionSim(s, new Evolution.Tree.TreeGenome(), assets.roots, assets.bark, assets.leaves, 3);
            var w = sim.world;
            {
                var counts = w.PatchCounts();
                string summary = string.Join(", ", System.Enum.GetNames(typeof(PatchKind)).Select((nm, i) => $"{nm} {counts[i]}").Where(t => !t.EndsWith(" 0")));
                int wet = Enumerable.Range(0, w.CellCount).Count(c => w.openWater[c]);
                Check(counts[(int)PatchKind.Ground] + counts[(int)PatchKind.Cliff] + counts[(int)PatchKind.SeaFloor] >= w.CellCount,
                      $"every cell has a bottom patch ({w.CellCount} cells; {summary})");
                Check(counts[(int)PatchKind.WaterSurface] == wet, $"every open-water cell has a water-surface patch ({wet})");
                Check(counts[(int)PatchKind.Cliff] > 0, $"the default world has cliff faces ({counts[(int)PatchKind.Cliff]} patches; steepest cell {Enumerable.Range(0, w.CellCount).Max(c => w.map.slope[c]):0}°)");
                bool facesOk = true; int walls = 0;
                for (int ch = 0; ch < w.Chunks.Length; ch++)
                    foreach (var p in w.Patches(ch))
                    {
                        if (p.kind != PatchKind.Cliff || Mathf.Abs(p.normal.y) > 1e-3f) continue;
                        walls++;
                        // A vertical face looks out over the lower side.
                        int ahead = w.CellOf(new Vector2(p.pos.x + p.normal.x * 0.5f, p.pos.z + p.normal.z * 0.5f));
                        int behind = w.CellOf(new Vector2(p.pos.x - p.normal.x * 0.5f, p.pos.z - p.normal.z * 0.5f));
                        if (ahead >= 0 && behind >= 0 && w.height[ahead] > w.height[behind]) facesOk = false;
                    }
                Check(facesOk, $"vertical faces look out over the low side ({walls} wall patches)");
                bool facing = SurfacePatch.FacingOf(Vector3.up) == PatchFacing.Floor && SurfacePatch.FacingOf(Vector3.right) == PatchFacing.Wall
                           && SurfacePatch.FacingOf(Vector3.down) == PatchFacing.Ceiling && SurfacePatch.FacingOf(new Vector3(1f, 1f, 0f).normalized) == PatchFacing.Floor;
                Check(facing, "floors face up (under 60°), walls sideways, ceilings down");
                var cliff = w.Patches(0).Concat(w.Patches(1)).Concat(w.Patches(2)).Concat(w.Patches(3)).FirstOrDefault(p => p.kind == PatchKind.Cliff);
                Check(cliff.kind == PatchKind.Cliff && w.NearestPatch(cliff.pos + cliff.normal * 0.3f, out var near, 2f, PatchFacing.Wall) && near.kind == PatchKind.Cliff,
                      $"the nearest wall to a point beside a cliff is that cliff ({cliff})");
                bool lit = true;
                for (int ch = 0; ch < w.Chunks.Length; ch++)
                    foreach (var p in w.Patches(ch)) if (p.light < 0f || p.light > 3f) lit = false;
                Check(lit, "every patch has a light (0..3 of flat ground)");
            }

            // Trunks and branches are patches too.
            for (int d = 0; d < 6 * 360 && sim.trees.Count(t => !t.dead && t.stage >= LifeStage.Adult) < 5; d++) sim.Advance(1f);
            {
                var list = new System.Collections.Generic.List<SurfacePatch>();
                int trunks = 0, branches = 0; bool owned = true;
                var ids = new System.Collections.Generic.HashSet<int>(sim.trees.Select(t => t.id));
                for (int ch = 0; ch < w.Chunks.Length; ch++)
                {
                    sim.TreePatches(ch, list);
                    foreach (var p in list)
                    {
                        if (p.kind == PatchKind.Trunk) trunks++; else if (p.kind == PatchKind.Branch) branches++;
                        if (!ids.Contains(p.owner) || p.cell < 0 || w.ChunkOfCell[p.cell] != ch) owned = false;
                    }
                }
                Check(trunks > 0 && branches > 0 && owned, $"trees carry trunk ({trunks}) and branch ({branches}) patches, each owned by its tree, in its chunk ({sim.trees.Count} trees)");
            }

            // A body knows which kind of patch it is on.
            Check(CreaturePopulation.SurfaceFor(MoveMode.Climbing, w, 0, PatchKind.Ground) == PatchKind.Cliff
                  && CreaturePopulation.SurfaceFor(MoveMode.Swimming, w, 0, PatchKind.Ground) == PatchKind.WaterSurface
                  && CreaturePopulation.SurfaceFor(MoveMode.Flying, w, 0, PatchKind.Branch) == PatchKind.Branch,
                  "climbers are on cliff faces, swimmers on the water surface, flyers keep the last patch they touched");

            // ---- 167: caves ----
            {
                var cw = new SimWorld(new SimSettings { worldCells = 128 }, 21);
                int withCaves = cw.BuildAllCaves();
                var vols = cw.Chunks.Select(k => cw.Cave(k.index)).Where(v => v != null).ToList();
                int voxels = vols.Sum(v => v.caveVoxels), mouths = vols.Sum(v => v.mouths);
                Check(withCaves > 0 && withCaves < cw.Chunks.Length, $"some chunks have caves, some don't ({withCaves} of {cw.Chunks.Length}; {voxels} m³ of cave)");
                Check(vols.All(v => v.mouths > 0), $"every cave opens somewhere ({mouths} mouth cells)");
                float mouthSlope = vols.SelectMany(v => v.mouthCells).Average(c => cw.map.slope[c]);
                float meanSlope = Enumerable.Range(0, cw.CellCount).Where(c => !cw.openWater[c]).Average(c => cw.map.slope[c]);
                Check(mouthSlope > meanSlope, $"mouths are on hillsides (mean slope {mouthSlope:0}° at mouths, {meanSlope:0}° over the land)");
                bool dryOnly = true;
                foreach (var v in vols)
                    for (int z = 0; z < v.nz; z++) for (int x = 0; x < v.nx; x++)
                    {
                        int c = (v.z0 + z) * cw.size + v.x0 + x;
                        if (!cw.openWater[c]) continue;
                        for (int y = 0; y < v.ny; y++) if (v.open[v.Index(x, y, z)] && v.Y(y) < cw.height[c]) dryOnly = false;
                    }
                Check(dryOnly, "nothing is carved under open water");
                int dark = 0, lit = 0, cave = 0;
                foreach (var v in vols)
                    for (int z = 0; z < v.nz; z++) for (int x = 0; x < v.nx; x++) for (int y = 0; y < v.ny; y++)
                    {
                        int i = v.Index(x, y, z);
                        if (!v.open[i] || v.Y(y) >= cw.height[(v.z0 + z) * cw.size + v.x0 + x]) continue;
                        cave++;
                        if (v.light[i] < 0.05f) dark++;
                        if (v.light[i] > 0.5f) lit++;
                    }
                Check(lit > 0 && dark > cave * 0.3f, $"light falls to nothing a few metres in ({lit} m³ bright by the mouths, {dark} of {cave} m³ dark)");
                // A point deep in a cave.
                Vector3 deep = default; bool found = false;
                foreach (var v in vols)
                {
                    for (int i = 0; i < v.open.Length && !found; i++)
                    {
                        int x = i % v.nx, z = (i / v.nx) % v.nz, y = i / (v.nx * v.nz);
                        int c = (v.z0 + z) * cw.size + v.x0 + x;
                        if (!v.open[i] || v.light[i] > 0.01f || v.Y(y) >= cw.height[c]) continue;
                        Vector2 cc = cw.CellCenter(c);
                        deep = new Vector3(cc.x, v.Y(y), cc.y); found = true;
                    }
                    if (found) break;
                }
                Check(found && cw.InCave(deep) && cw.CaveLight(deep) < 0.01f && !cw.InCave(deep + Vector3.up * 50f),
                      $"a point deep in a cave is in the cave and dark; high above it is not ({deep})");
                float winter = cw.TemperatureAt(deep, 0f), summer = cw.TemperatureAt(deep, 180.5f);
                int dc = cw.CellOf(new Vector2(deep.x, deep.z));
                float outW = cw.TemperatureNow(dc, 0f), outS = cw.TemperatureNow(dc, 180.5f);
                Check(Mathf.Abs(winter - summer) < 0.01f && Mathf.Abs(outW - outS) > 3f,
                      $"inside, the temperature stays at the yearly mean ({winter:0.0} C winter and summer; outside {outW:0.0} / {outS:0.0} C)");
                var counts = cw.PatchCounts();
                Check(counts[(int)PatchKind.CaveFloor] > 0 && counts[(int)PatchKind.CaveWall] > 0 && counts[(int)PatchKind.CaveCeiling] > 0 && counts[(int)PatchKind.Overhang] > 0,
                      $"caves have floor ({counts[(int)PatchKind.CaveFloor]}), wall ({counts[(int)PatchKind.CaveWall]}), ceiling ({counts[(int)PatchKind.CaveCeiling]}) and overhang ({counts[(int)PatchKind.Overhang]}) patches");
                bool floorsUp = true;
                for (int ch = 0; ch < cw.Chunks.Length; ch++)
                    foreach (var p in cw.Patches(ch))
                    {
                        if (p.kind < PatchKind.Overhang || p.kind > PatchKind.CaveCeiling) continue;
                        if (p.kind == PatchKind.CaveFloor && p.Facing != PatchFacing.Floor) floorsUp = false;
                        if (p.kind == PatchKind.CaveCeiling && p.Facing != PatchFacing.Ceiling) floorsUp = false;
                    }
                Check(floorsUp, "cave floors face up and ceilings down");
                // Each chunk's caves are its own: built alone they come out the same.
                var alone = new SimWorld(new SimSettings { worldCells = 128 }, 21);
                var first = vols[vols.Count / 2];
                var again = alone.Cave(first.chunk);
                Check(again != null && again.open.SequenceEqual(first.open), $"a chunk's caves come out the same when it is built on its own (chunk {first.chunk})");
                // The mesh faces into the cave.
                var mesh = CaveMesh.Build(cw, first);
                int good = 0, tris = 0;
                if (mesh != null)
                {
                    var vs = mesh.vertices; var ts = mesh.triangles;
                    for (int i = 0; i < ts.Length; i += 3)
                    {
                        Vector3 a = vs[ts[i]], b = vs[ts[i + 1]], c = vs[ts[i + 2]];
                        Vector3 nrm = Vector3.Cross(b - a, c - a);
                        if (nrm.sqrMagnitude < 1e-10f) continue;
                        tris++;
                        Vector3 probe = (a + b + c) / 3f + nrm.normalized * 0.35f;
                        Vector3 back = (a + b + c) / 3f - nrm.normalized * 0.35f;
                        if (cw.InCave(probe) && !cw.InCave(back)) good++;
                    }
                }
                Check(mesh != null && tris > 0 && good > tris * 0.6f, $"the cave mesh faces into the cave ({good} of {tris} triangles have cave air in front and rock behind)");
                Check(cw.IsCaveMouth(first.mouthCells[0]), "the ground has a hole where a mouth opens");
                // Kinds of cave (2026-12-07): systems at random places, each of a kind, each meeting the surface.
                var sites = cw.CaveSites();
                int reach = 0;
                foreach (var st in sites)
                {
                    int mc = cw.CellOf(new Vector2(st.mouth.x - cw.extent * 0.5f, st.mouth.z - cw.extent * 0.5f));
                    var mv = cw.Cave(cw.ChunkOfCell[mc]);
                    if (mv != null && mv.mouthCells.Contains(mc)) reach++;
                }
                Check(sites.Count > 0 && reach >= sites.Count * 0.9f, $"each cave system has an entrance where it meets the surface ({reach} of {sites.Count})");
                var kindNames = new HashSet<string>(sites.Select(st => st.kind.name));
                for (int sd2 = 1; sd2 <= 8; sd2++) foreach (var st in new SimWorld(new SimSettings { worldCells = 128 }, sd2).CaveSites()) kindNames.Add(st.kind.name);
                Check(kindNames.Count >= 2, $"the systems are of different kinds, picked at random (over 9 worlds: ({string.Join(", ", kindNames)})");
                float DeepestCave(SimWorld sw)
                {
                    sw.BuildAllCaves(); float most = 0f;
                    foreach (var k in sw.Chunks)
                    {
                        var v = sw.Cave(k.index); if (v == null) continue;
                        for (int z = 0; z < v.nz; z++) for (int x = 0; x < v.nx; x++) for (int y = 0; y < v.ny; y++)
                        {
                            float h = sw.height[(v.z0 + z) * sw.size + v.x0 + x];
                            if (v.open[v.Index(x, y, z)] && v.Y(y) < h) most = Mathf.Max(most, h - v.Y(y));
                        }
                    }
                    return most;
                }
                var shallowKind = new Evolution.World.CaveKind { name = "Shallow", depth = 5f };
                var deepKind = new Evolution.World.CaveKind { name = "Deep", depth = 35f, height = 2f };
                float shallow = DeepestCave(new SimWorld(new SimSettings { worldCells = 128, caveKinds = new List<Evolution.World.CaveKind> { shallowKind } }, 21));
                float deepest = DeepestCave(new SimWorld(new SimSettings { worldCells = 128, caveKinds = new List<Evolution.World.CaveKind> { deepKind } }, 21));
                Check(shallow > 0f && shallow < 12f && deepest > shallow + 10f, $"a cave kind sets how deep its caves go ({shallow:0.0} m for a 5 m kind, {deepest:0.0} m for a 35 m kind)");
                var noneWs = SimWorld.WorldSettingsFor(new SimSettings { worldCells = 128 }); noneWs.caves = 0f;
                var none = new SimWorld(new SimSettings { worldCells = 128, worldOverride = noneWs }, 21);
                Check(none.BuildAllCaves() == 0, "a biome with cave chance 0 has no caves");
            }

            // ---- 168: oceans ----
            {
                var ws = new WorldSettings { oceanFraction = 0.45f, reliefMetres = 60f, edgeFalloff = 1f, coldEdgeTemperature = 22f, warmEdgeTemperature = 30f, tideRange = 2f };
                var ow = new SimWorld(new SimSettings { worldCells = 128, worldOverride = ws }, 8);
                var sea = Enumerable.Range(0, ow.CellCount).Where(ow.IsSea).ToList();
                var zones = sea.GroupBy(c => ow.FloorZone(c)).ToDictionary(g => g.Key, g => g.Count());
                string zs = string.Join(", ", zones.Select(kv => $"{kv.Key} {kv.Value}"));
                Check(sea.Count > 1000 && zones.ContainsKey(WaterZone.Shallows) && zones.ContainsKey(WaterZone.Twilight),
                      $"the sea has a depth for each column, from bright shallows to the twilight zone and below ({sea.Count} sea cells: {zs}; deepest {sea.Max(ow.WaterDepth):0} m)");
                Check(Mathf.Approximately(SimWorld.WaterLight(0f), 1f) && Mathf.Abs(SimWorld.WaterLight(SimWorld.LightDepth) - 1f / Mathf.Exp(1f)) < 1e-3f && SimWorld.WaterLight(50f) < 0.01f,
                      $"light fades with depth (1 at the surface, {SimWorld.WaterLight(8f):0.00} at 8 m, {SimWorld.WaterLight(50f):0.000} at 50 m)");
                int c0 = sea[sea.Count / 2];
                float sW = ow.WaterTemperature(c0, 0f, 0f), sS = ow.WaterTemperature(c0, 0f, 180.5f), dW = ow.WaterTemperature(c0, 150f, 0f), dS = ow.WaterTemperature(c0, 150f, 180.5f);
                Check(Mathf.Abs(dW - SimWorld.DeepWaterTemperature) < 0.5f && Mathf.Abs(dS - dW) < Mathf.Abs(sS - sW) * 0.2f,
                      $"temperature changes with depth: surface {sW:0.0}/{sS:0.0} C (winter/summer), 150 m down {dW:0.0}/{dS:0.0} C");
                var lakes = Enumerable.Range(0, ow.CellCount).Where(c => ow.openWater[c] && !ow.IsSea(c)).ToList();
                float seaSalt = sea.Average(ow.Salinity);
                Check(seaSalt > 0.5f && (lakes.Count == 0 || lakes.Average(ow.Salinity) < seaSalt),
                      $"the sea is salty ({seaSalt:0.00}; fresh water {(lakes.Count > 0 ? lakes.Average(ow.Salinity).ToString("0.00") : "none")})");
                var floors = sea.GroupBy(ow.FloorOf).ToDictionary(g => g.Key, g => g.Count());
                Check(floors.ContainsKey(WaterFloor.Sand) && floors.ContainsKey(WaterFloor.Mud),
                      $"sandy, muddy and rocky sea floor ({string.Join(", ", floors.Select(kv => $"{kv.Key} {kv.Value}"))})");
                // Currents: they move, neither pile up nor drain, and run along the coast.
                float speed = sea.Average(c => ow.Current(c).magnitude);
                double div = 0, along = 0, into = 0; int interior = 0, coast = 0;
                foreach (int c in sea)
                {
                    int x = c % ow.size, z = c / ow.size;
                    if (x < 1 || z < 1 || x >= ow.size - 1 || z >= ow.size - 1) continue;
                    bool allSea = ow.IsSea(c + 1) && ow.IsSea(c - 1) && ow.IsSea(c + ow.size) && ow.IsSea(c - ow.size);
                    if (allSea)
                    {
                        div += Mathf.Abs((ow.Current(c + 1).x - ow.Current(c - 1).x + ow.Current(c + ow.size).y - ow.Current(c - ow.size).y) * 0.5f);
                        interior++;
                    }
                    else
                    {
                        Vector2 toLand = Vector2.zero;
                        if (!ow.openWater[c + 1]) toLand += Vector2.right; if (!ow.openWater[c - 1]) toLand += Vector2.left;
                        if (!ow.openWater[c + ow.size]) toLand += Vector2.up; if (!ow.openWater[c - ow.size]) toLand += Vector2.down;
                        if (toLand.sqrMagnitude < 0.5f) continue;
                        var u = ow.Current(c);
                        into += Mathf.Abs(Vector2.Dot(u, toLand.normalized)); along += u.magnitude; coast++;
                    }
                }
                Check(speed > 5f && div / Mathf.Max(1, interior) < 0.25f * speed,
                      $"currents flow without piling up (mean {speed:0} m/day; mean divergence {div / Mathf.Max(1, interior):0.0} m/day per metre)");
                Check(coast == 0 || into < 0.5f * along + 1e-3, $"at the shore they run along the coast more than into it ({into / Mathf.Max(1, coast):0.0} into vs {along / Mathf.Max(1, coast):0.0} m/day overall)");
                ow.CatchUpAll();
                double before = ow.map.available.Sum(a => (double)a);
                var snapshot = (float[])ow.map.available.Clone();
                ow.CarryNutrients(10f);
                double after = ow.map.available.Sum(a => (double)a);
                int moved = 0; for (int i = 0; i < snapshot.Length; i++) if (Mathf.Abs(snapshot[i] - ow.map.available[i]) > 1e-7f) moved++;
                Check(moved > 0 && System.Math.Abs(after - before) < 1e-4 * before, $"currents carry nutrients ({moved} pools changed) and keep the totals ({before:0.000} -> {after:0.000})");
                // Tides and shores.
                float hi = Enumerable.Range(0, 100).Max(i => ow.Tide(i * 0.01f)), lo = Enumerable.Range(0, 100).Min(i => ow.Tide(i * 0.01f));
                Check(Mathf.Abs(hi - 1f) < 0.05f && Mathf.Abs(lo + 1f) < 0.05f, $"two tides a day, {ws.tideRange} m from low to high ({lo:0.00} .. {hi:0.00} m)");
                int tidal = Enumerable.Range(0, ow.CellCount).FirstOrDefault(c => ow.IsIntertidal(c) && !ow.openWater[c] && ow.map.height[c] > ow.map.seaLevel);
                float tHigh = Enumerable.Range(0, 100).Select(i => i * 0.01f).OrderByDescending(ow.Tide).First();
                float tLow = Enumerable.Range(0, 100).Select(i => i * 0.01f).OrderBy(ow.Tide).First();
                Check(tidal > 0 && ow.Submerged(tidal, tHigh) && !ow.Submerged(tidal, tLow), "a shore cell between the tides is under the sea at high tide and dry at low tide");
                var shores = Enumerable.Range(0, ow.CellCount).GroupBy(ow.Shore).ToDictionary(g => g.Key, g => g.Count());
                Check(shores.ContainsKey(ShoreKind.Beach) && shores.ContainsKey(ShoreKind.Reef),
                      $"shores have beaches, rocky shores, tide pools and reefs ({string.Join(", ", shores.Where(kv => kv.Key != ShoreKind.None).Select(kv => $"{kv.Key} {kv.Value}"))})");
            }

            // ---- 169: lakes and rivers have depth ----
            {
                var ws = new WorldSettings { oceanFraction = 0.05f, reliefMetres = 20f, riverFraction = 0.05f, lakeMinDepth = 0.002f, minRainfall = 900f, maxRainfall = 3000f };
                var rw = new SimWorld(new SimSettings { worldCells = 128, worldOverride = ws }, 4);
                var fresh = Enumerable.Range(0, rw.CellCount).Where(c => rw.openWater[c] && !rw.IsSea(c)).ToList();
                var rivers = fresh.Where(c => rw.map.feature[c] == CellFeature.River).ToList();
                var lakes = fresh.Where(c => rw.map.feature[c] == CellFeature.Lake).ToList();
                Check(fresh.Count > 0 && fresh.All(c => rw.WaterDepth(c) > 0f), $"lakes ({lakes.Count} cells, deepest {(lakes.Count > 0 ? lakes.Max(rw.WaterDepth) : 0f):0.0} m) and rivers ({rivers.Count} cells) have a depth");
                bool bedsBelow = true;
                for (int ch = 0; ch < rw.Chunks.Length; ch++)
                {
                    var ps = rw.Patches(ch);
                    var tops = ps.Where(p => p.kind == PatchKind.WaterSurface).ToDictionary(p => p.cell, p => p.pos.y);
                    foreach (var p in ps) if (p.kind == PatchKind.Ground && tops.TryGetValue(p.cell, out float top) && rw.WaterDepth(p.cell) > 0.01f && p.pos.y >= top) bedsBelow = false;
                }
                Check(bedsBelow, "their beds lie under their surface: water is a layer with a top and a bottom, not a flat cell");
                int down = 0, flowing = 0;
                foreach (int c in rivers)
                {
                    var u = rw.Current(c);
                    if (u.sqrMagnitude < 1f) continue;
                    flowing++;
                    int t = rw.CellOf(rw.CellCenter(c) + u.normalized * rw.cellSize * 1.2f);
                    if (t >= 0 && rw.height[t] <= rw.height[c]) down++;
                }
                Check(rivers.Count == 0 || flowing > rivers.Count / 2 && down > flowing * 0.8f, $"rivers flow downhill ({down} of {flowing} flowing river cells)");
                Check(lakes.Count == 0 || lakes.All(c => rw.Current(c).magnitude <= SimWorld.LakeCurrent + 1e-3f), "lakes stir slowly");
            }

            // ---- 170: the air gets colder with height (no wind: removed in step 174) ----
            {
                int c0 = w.CellOf(Vector2.zero);
                Check(w.AirTemperature(c0, 100f, 10f) < w.AirTemperature(c0, 0f, 10f) - 0.9f, $"air gets colder with height ({w.AirTemperature(c0, 0f, 10f):0.0} C at the ground, {w.AirTemperature(c0, 100f, 10f):0.0} C 100 m up)");
            }

            // ---- 171: oxygen and breathing ----
            {
                Check(Evolution.Organism.Nutrients.Count == 11 && System.Array.IndexOf(Evolution.Organism.Nutrients.All, Evolution.Organism.Nutrient.Oxygen) >= 0
                      && CreatureNutrition.OxygenIndex == CreatureNutrition.Count - 1,
                      "oxygen is the 11th nutrient, and creatures keep a store of it");
                var ws = new WorldSettings { oceanFraction = 0.4f, reliefMetres = 30f, edgeFalloff = 1f };
                var ow = new SimWorld(new SimSettings { worldCells = 128, worldOverride = ws }, 8);
                int deepCell = Enumerable.Range(0, ow.CellCount).Where(ow.IsSea).OrderByDescending(ow.WaterDepth).First();
                int stillLake = Enumerable.Range(0, ow.CellCount).FirstOrDefault(c => ow.openWater[c] && !ow.IsSea(c) && ow.Current(c).magnitude < 5f);
                float air = ow.AirOxygen(new Vector3(0f, 100f, 0f)), top = ow.WaterOxygen(deepCell, 0f), bottom = ow.WaterOxygen(deepCell, ow.WaterDepth(deepCell));
                Check(air == 1f && top < 0.4f && bottom < top, $"water holds much less oxygen than air, deep water less again (air 1, sea surface {top:0.00}, {ow.WaterDepth(deepCell):0} m down {bottom:0.00})");
                var cw = new SimWorld(new SimSettings { worldCells = 128 }, 21);
                cw.BuildAllCaves();
                Vector3 deep = default; bool found = false;
                foreach (var k in cw.Chunks)
                {
                    var v = cw.Cave(k.index);
                    if (v == null) continue;
                    for (int i = 0; i < v.open.Length && !found; i++)
                    {
                        int x = i % v.nx, z = (i / v.nx) % v.nz, y = i / (v.nx * v.nz);
                        int c = (v.z0 + z) * cw.size + v.x0 + x;
                        if (!v.open[i] || v.light[i] > 0.001f || v.Y(y) >= cw.height[c]) continue;
                        Vector2 cc = cw.CellCenter(c); deep = new Vector3(cc.x, v.Y(y), cc.y); found = true;
                    }
                    if (found) break;
                }
                Check(found && cw.AirOxygen(deep) < 0.8f && cw.AirOxygen(deep) >= SimWorld.DeepCaveOxygen - 1e-4f, $"deep in a cave the air holds less ({cw.AirOxygen(deep):0.00})");

                // Breathing: a plain body breathes air through its skin; gills breathe water.
                var plain = CreatureForm.Create(new CreaturePlan(), assets.gut, assets.muscle, assets.skin);
                var gilled = plain.CloneDNA(); gilled.skin.SetAbsorption(Evolution.Organism.Nutrient.Oxygen, 0.2f); gilled.skin.waterBreathing = 1f; gilled.Rebuild(); gilled.UpdateGenome();
                var lunged = plain.CloneDNA(); lunged.skin.SetAbsorption(Evolution.Organism.Nutrient.Oxygen, 0.2f); lunged.Rebuild(); lunged.UpdateGenome();
                Check(plain.breatheAir >= 1.2f && plain.breatheWater < 0.5f && gilled.breatheWater > 3f && gilled.breatheAir == 0f && lunged.breatheAir > plain.breatheAir,
                      $"plain skin breathes air ({plain.breatheAir:0.0}x its need), gills breathe water ({gilled.breatheWater:0.0}x, none from air), lungs breathe air better ({lunged.breatheAir:0.0}x)");
                Check(plain.dailyNeeds[CreatureNutrition.OxygenIndex] > 0f && Mathf.Abs(plain.dailyNeeds[CreatureNutrition.OxygenIndex] - plain.body.energyUpkeep * SimWorld.OxygenPerEnergy) < 1e-4f,
                      $"every tissue uses oxygen in proportion to its upkeep ({plain.dailyNeeds[CreatureNutrition.OxygenIndex]:0.00} kg a day for {plain.body.energyUpkeep:0.00} upkeep)");
                var small = plain.CloneDNA(); small.plan.length *= 0.5f; small.plan.radius *= 0.5f; small.Rebuild(); small.UpdateGenome();
                small.SetReserves(30f, 3f); plain.SetReserves(30f, 3f);
                float holdBig = plain.storeCapacity[CreatureNutrition.OxygenIndex] / plain.dailyNeeds[CreatureNutrition.OxygenIndex] * 1440f;
                float holdSmall = small.storeCapacity[CreatureNutrition.OxygenIndex] / small.dailyNeeds[CreatureNutrition.OxygenIndex] * 1440f;
                Check(holdBig > holdSmall && holdBig < 240f, $"a breath lasts longer for a bigger body ({holdSmall:0} min at {small.body.mass:0} kg, {holdBig:0} min at {plain.body.mass:0} kg)");
                var gilledGenes = new Evolution.Organism.Genes(); gilledGenes.PutTissue("t", gilled.skin);
                var back = gilledGenes.GetTissue("t", "t");
                var plainGenes = new Evolution.Organism.Genes(); plainGenes.PutTissue("t", plain.skin);
                Check(Mathf.Approximately(back.waterBreathing, 1f) && !plainGenes.Has("t.waterBreathing"),
                      "water breathing is a gene of the tissue (written only when used, so older genomes stay the same)");
            }

            // ---- 172: finding the way over 3D surfaces ----
            {
                var nav = w.Nav;
                int[] need = nav.NeedCounts();
                int gN = nav.nodes.Count(n => n.layer == NavLayer.Ground), cN = nav.nodes.Count(n => n.layer == NavLayer.Cave), wN = nav.nodes.Count(n => n.layer == NavLayer.Water);
                Check(gN > 0 && cN > 0 && wN > 0, $"the navigation graph covers the ground ({gN} nodes), the caves ({cN}) and the water ({wN})");
                Check(need[(int)NavNeed.Walk] > 0 && need[(int)NavNeed.Climb] > 0 && need[(int)NavNeed.Swim] > 0,
                      $"its links say what they need: walk {need[0]}, climb {need[1]}, swim {need[2]}");
                int a = -1, b = -1;
                for (int i = 0; i < nav.nodes.Count; i++) if (nav.nodes[i].layer == NavLayer.Ground) { if (a < 0) a = i; b = i; }
                float Cost(List<int> p, NavGraph.LinkCost cost)
                {
                    float sum = 0f;
                    for (int i = 0; i + 1 < p.Count; i++)
                    {
                        var n = nav.nodes[p[i]]; float best = float.PositiveInfinity;
                        for (int l = n.firstLink; l < n.firstLink + n.linkCount; l++) if (nav.links[l].to == p[i + 1]) best = Mathf.Min(best, cost(nav.links[l], n));
                        sum += best;
                    }
                    return sum;
                }
                NavGraph.LinkCost any = (in NavLink l, in NavNode f) => l.length;
                NavGraph.LinkCost walker = (in NavLink l, in NavNode f) => l.need == NavNeed.Walk ? l.length : float.PositiveInfinity;
                var pAny = new List<int>(); var pWalk = new List<int>();
                bool okAny = nav.FindPath(a, b, any, pAny, 100000), okWalk = nav.FindPath(a, b, walker, pWalk, 100000);
                Check(okAny && pAny[0] == a && pAny[pAny.Count - 1] == b, $"a path joins opposite corners of the world ({pAny.Count} nodes, {Cost(pAny, any):0} m)");
                Check(!okWalk || float.IsPositiveInfinity(Cost(pWalk, walker)) == false && Cost(pWalk, any) >= Cost(pAny, any) - 1e-3f,
                      okWalk ? $"a body that can only walk goes round the cliffs and water ({Cost(pWalk, any):0} m against {Cost(pAny, any):0} m)" : "a body that can only walk finds no way where cliffs or water cut it off");
                // Some cave pockets are sealed in rock; every cave system has an entrance, so some cave node is reachable.
                var pCave = new List<int>();
                bool inside = false;
                foreach (int cave in Enumerable.Range(0, nav.nodes.Count).Where(i => nav.nodes[i].layer == NavLayer.Cave).Take(60))
                    if (inside = nav.FindPath(a, cave, (in NavLink l, in NavNode f) => l.need == NavNeed.Swim ? float.PositiveInfinity : l.length, pCave, 100000)) break;
                Check(inside && pCave.Any(i => nav.nodes[i].layer == NavLayer.Cave), $"there is a way from the ground into a cave ({pCave.Count} nodes)");

                // A creature walks into a cave through its mouth, along the floor, and back out.
                var csim = new EvolutionSim(new SimSettings { creatureArrivalYear = 1f, creatureArrivalMinTrees = 0, initialCreatures = 2 }, new Evolution.Tree.TreeGenome(), assets.roots, assets.bark, assets.leaves, 3);
                csim.creatures = new CreaturePopulation(csim, CreatureForm.Create(new CreaturePlan(), assets.gut, assets.muscle, assets.skin), 2);
                for (int d = 0; d < 400 && csim.creatures.creatures.Count == 0; d++) csim.Advance(1f);
                var pop = csim.creatures;
                foreach (var old in pop.creatures) old.dead = true;
                csim.Advance(0.01f);
                sim = csim; w = csim.world;
                Vector2 mouth = default; float floor = 0f; bool okMouth = false;
                foreach (var k in w.Chunks)
                {
                    var v = w.Cave(k.index);
                    if (v == null) continue;
                    foreach (int cell in v.mouthCells)
                        if (!w.openWater[cell] && pop.MouthNear(w.CellCenter(cell), 0.5f, out mouth, out floor)) { okMouth = true; break; }
                    if (okMouth) break;
                }
                Check(okMouth, $"a cave mouth has a floor just inside ({floor:0.0} m, ground {w.GroundHeight(mouth):0.0} m)");
                if (okMouth)
                {
                    var c = pop.Introduce(pop.founder, mouth + new Vector2(0.6f, 0f));
                    c.pos = mouth + new Vector2(0.6f, 0f);
                    void Keep() { c.health = 1f; c.energy = pop.founder.body.cost * 2f; c.decisionTimer = 10f; }
                    pop.Order(c, CreatureActivity.Approach, Target.PlaceBelow(mouth, floor));
                    for (int k = 0; k < 300 && !CreaturePopulation.InCave(c); k++) { Keep(); sim.Advance(0.005f); }
                    Check(CreaturePopulation.InCave(c) && pop.caveEntries > 0 && pop.Pos3(c).y < w.GroundHeight(c.pos) - 0.2f,
                          $"it goes in through the mouth and stands on the cave floor ({pop.Pos3(c).y:0.0} m, under ground at {w.GroundHeight(c.pos):0.0} m)");
                    float t0 = sim.world.TemperatureAt(pop.Pos3(c) + Vector3.up * 0.3f, 0f), t1 = sim.world.TemperatureAt(pop.Pos3(c) + Vector3.up * 0.3f, 182f);
                    Check(!CreaturePopulation.InCave(c) || Mathf.Abs(t0 - t1) < 0.01f, $"in there the air keeps one temperature all year ({t0:0.0} °C)");
                    Vector2 outside = mouth;
                    for (int r = 6; r < 30; r++)
                    {
                        var q = mouth + new Vector2(r, 0f);
                        int qc = w.CellOf(q);
                        if (qc >= 0 && !w.openWater[qc] && !w.InCave(w.At(q, 0.3f))) { outside = q; break; }
                    }
                    pop.Order(c, CreatureActivity.Approach, Target.Place(outside));
                    for (int k = 0; k < 400 && CreaturePopulation.InCave(c); k++) { Keep(); sim.Advance(0.005f); }
                    Check(!CreaturePopulation.InCave(c) && pop.caveExits > 0, $"and it finds its way back out ({pop.caveEntries} in, {pop.caveExits} out)");
                }
            }

            sb.AppendLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
            if (failures == 0) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
        }
    }
}
