using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Evolution.Creatures;
using Evolution.Organism;
using UnityEngine;

namespace Evolution.Sim
{
    // ------------------------------------------------------------------------------------------
    // Save file layout (JSON). Every organism is stored as its compact genome ("base:key=value;..."): the full genes
    // of each starting organism (base) are written once, and every variant / form only lists what differs from it.

    [Serializable]
    public class GenomeBaseSave
    {
        public string kind;          // "tree" or "creature"
        public int id;
        public string[] names;       // tissue IDs (roots/bark/leaves or gut/muscle/skin)
        public string genes;         // every gene, in the same "id:key=value;..." text form
        /// <summary>Save v3: the same organism in the unified body model (an EVO-B1 seed string). Filled in for older saves when they load.</summary>
        public string body;
    }

    [Serializable]
    public class LineSave
    {
        public int id, founderId = -1, alive, peakAlive, totalBorn, variantCount, maxGeneration;
        public string name;
        public Color color;
        public float extinctDay = -1f;
        public List<int> popHistory = new List<int>();
    }

    [Serializable]
    public class VariantSave
    {
        public int id, lineId, parentId = -1, generation, peakAlive, totalBorn, reachedAdult, reproductions, offspring;
        public string name, mutation, genome;
        public float bornDay, extinctDay = -1f;
        public int[] deaths;
        public bool announcedSpread;
    }

    [Serializable]
    public class TreeSave
    {
        public int id, variantId, stage;
        public Vector2 pos;
        public float yaw, age, stageAge, energy, health, vigor;
    }

    [Serializable]
    public class CarcassSave
    {
        public int formId;
        public Vector2 pos;
        public float kg, startKg, age;
        public float[] soilKg;
    }

    /// <summary>A biome a game's world was built from, kept in the save (designer tool 3) so the world is the same even if the biome file changes or goes.</summary>
    [Serializable]
    public class EmbeddedBiome { public string name; public string settings; }

    [Serializable]
    public class PopulationSave
    {
        /// <summary>1 = before the unified body model; 3 = each genome base also carries its body (Phase 14); 4 = the soil, trees
        /// and carcasses are kept per chunk in <see cref="chunks"/> (Phase 17); 5 = the biomes used are kept in <see cref="biomes"/> (designer tool 3). All load.</summary>
        public int version = CurrentVersion;
        public const int CurrentVersion = 5;
        public List<EmbeddedBiome> biomes = new List<EmbeddedBiome>();
        public string savedAt;
        public int seed;
        public string settings;      // SimSettings as JSON
        public float day, tickClock;
        public int births, deaths, seedsFailed, nextTreeId, nextVariantId;
        public int[] deathTotals;
        public List<GenomeBaseSave> bases = new List<GenomeBaseSave>();
        public List<LineSave> lines = new List<LineSave>();
        public List<VariantSave> variants = new List<VariantSave>();
        public List<TreeSave> trees = new List<TreeSave>();
        public bool hasCreatures;
        /// <summary>Nutrient pools of the ground (they change as trees take and rot), or empty for the old flat world.</summary>
        public float[] soil;
        public List<CarcassSave> carcasses = new List<CarcassSave>();
        /// <summary>Version 4: one record per chunk (its soil, trees and carcasses). Older saves use soil, trees and carcasses above.</summary>
        public List<ChunkSave> chunks = new List<ChunkSave>();
        public CreaturePopulationSave creatures;
        // Phase 11: graphs and the view.
        public SimHistory history;
        public bool hasView;
        public Vector3 viewTarget;
        public float viewDistance, viewYaw, viewPitch, yearsPerSecond = 1f;
    }

    /// <summary>What the load list shows about a save, written next to it as &lt;name&gt;.info.</summary>
    [Serializable]
    public class SaveInfo
    {
        public string savedAt, biome;
        public float year;
        public int trees, creatures, species, seed, worldCells;
    }

    /// <summary>
    /// Saves a whole simulation (trees and creatures) to a file, from their genomes, and loads it back.
    /// Bodies, stats and walks are rebuilt from the genomes; positions, ages, energy and stores come from the file.
    /// What it doesn't keep: half-eaten targets (creatures start their next decision fresh) and the random number
    /// stream (a loaded run continues with a new one, so it won't repeat the original run exactly).
    /// </summary>
    public static class PopulationFile
    {
        /// <summary>Default folder: "Saves" next to the Assets folder.</summary>
        public static string Folder => Application.isEditor ? Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Saves")
                                                            : Path.Combine(Application.persistentDataPath, "Saves");   // a build may sit in a read-only folder

        public static string PathFor(string name) => Path.Combine(Folder, name.EndsWith(".json") ? name : name + ".json");

        /// <param name="extra">Fills in anything the simulation doesn't know about (the camera view, the speed).</param>
        public static void Save(EvolutionSim sim, string path, Action<PopulationSave> extra = null)
        {
            var data = sim.ToSave();
            extra?.Invoke(data);
            Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
            // Write to a temporary file first, so a crash mid-save never destroys the previous save.
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonUtility.ToJson(data, true));
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
            var info = new SaveInfo
            {
                savedAt = data.savedAt, year = (data.day + data.tickClock) / EvolutionSim.DaysPerYear, trees = data.trees.Count + (data.chunks?.Sum(k => k.trees?.Count ?? 0) ?? 0),
                creatures = data.creatures?.creatures?.Count ?? 0, species = sim.creatures?.SpeciesAlive ?? 0, seed = data.seed,
                worldCells = sim.settings.worldCells, biome = sim.settings.biome,
            };
            File.WriteAllText(InfoPath(path), JsonUtility.ToJson(info, true));
        }

        /// <summary>Reads the whole save (the simulation plus the extras: view, speed).</summary>
        public static PopulationSave Read(string path)
        {
            var data = JsonUtility.FromJson<PopulationSave>(File.ReadAllText(path));
            if (data == null || (data.version != 1 && data.version != 3 && data.version != 4 && data.version != 5)) throw new InvalidDataException($"{path} is not a population save (version 1, 3, 4 or 5).");
            return data;
        }

        /// <param name="settingsInto">If given, the saved settings are copied into this object, and the loaded simulation uses it.</param>
        public static EvolutionSim Load(string path, SimSettings settingsInto = null) => EvolutionSim.FromSave(Read(path), settingsInto);

        // ---------------- Save v3: unified bodies (Phase 14) ----------------

        /// <summary>Fills in the unified body (an EVO-B1 seed string) of every genome base that has none yet.</summary>
        public static void AddBodies(PopulationSave d)
        {
            foreach (var b in d.bases)
            {
                if (!string.IsNullOrEmpty(b.body)) continue;
                try
                {
                    var body = b.kind == "creature"
                        ? Evolution.Body.BodyGenome.FromCreature(new CreatureGenome(b.id, null).ToForm())
                        : Evolution.Body.BodyGenome.FromTree(new TreeSeedGenome(b.id, null).ToDNA());
                    b.body = body.ExportExact(b.names != null && b.names.Length > 0 ? b.names[0] : null);
                }
                catch (Exception e) { Debug.LogWarning($"[PopulationFile] {b.kind} base {b.id} couldn't be converted to a body: {e.Message}"); }
            }
            d.version = PopulationSave.CurrentVersion;
        }

        /// <summary>The converter from a version 1 save (its bases must already be registered).</summary>
        public static void Upgrade(PopulationSave d) => AddBodies(d);

        /// <summary>Saved worlds by name, newest first (by file time).</summary>
        public static string[] List()
        {
            if (!Directory.Exists(Folder)) return new string[0];
            var files = Directory.GetFiles(Folder, "*.json");
            Array.Sort(files, (a, b) => File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a)));
            for (int i = 0; i < files.Length; i++) files[i] = Path.GetFileNameWithoutExtension(files[i]);
            return files;
        }

        static string InfoPath(string savePath) => Path.ChangeExtension(savePath, ".info");

        /// <summary>The short description written next to a save (null for saves made before Phase 11).</summary>
        public static SaveInfo Info(string name)
        {
            try
            {
                string p = InfoPath(PathFor(name));
                return File.Exists(p) ? JsonUtility.FromJson<SaveInfo>(File.ReadAllText(p)) : null;
            }
            catch (Exception) { return null; }
        }

        public static void Delete(string name)
        {
            string p = PathFor(name);
            if (File.Exists(p)) File.Delete(p);
            if (File.Exists(InfoPath(p))) File.Delete(InfoPath(p));
        }

        internal static GenomeBaseSave BaseSave(string kind, int id, Genes genes, string[] names)
        {
            var deltas = new GeneDelta[genes.Count];
            for (int i = 0; i < deltas.Length; i++) deltas[i] = new GeneDelta(genes.Keys[i], genes[genes.Keys[i]]);
            return new GenomeBaseSave { kind = kind, id = id, names = names, genes = CompactGenes.Encode(id, deltas) };
        }

        internal static Genes BaseGenes(GenomeBaseSave b)
        {
            if (!CompactGenes.TryDecode(b.genes, out _, out var deltas)) throw new InvalidDataException($"Bad genome base {b.id}.");
            return CompactGenes.Expand(new Genes(), deltas);
        }
    }

    public partial class EvolutionSim
    {
        /// <summary>The seed the world was generated from (a loaded run keeps its original world seed).</summary>
        public int WorldSeed { get; private set; }

        /// <summary>The named biomes a world is built from: its biome, and every painted region's.</summary>
        public static List<string> BiomesUsed(SimSettings s)
        {
            var list = new List<string>();
            if (!string.IsNullOrEmpty(s.biome)) list.Add(s.biome);
            if (s.regions != null && s.regions.Painted) foreach (var b in s.regions.biomes) if (!string.IsNullOrEmpty(b) && !list.Contains(b)) list.Add(b);
            return list;
        }

        public PopulationSave ToSave()
        {
            world.CatchUpAll();   // idle soil chunks: bring their pools up to date first
            var d = new PopulationSave
            {
                savedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                seed = WorldSeed,
                settings = JsonUtility.ToJson(settings),
                day = day, tickClock = _tickClock,
                births = births, deaths = deaths, seedsFailed = seedsFailed,
                nextTreeId = _nextTreeId, nextVariantId = _nextVariantId,
                deathTotals = (int[])deathTotals.Clone(),
                soil = new float[0],
            };
            foreach (var name in BiomesUsed(settings))
            {
                var ws = SimWorld.WorldSettingsFor(settings, name);
                if (ws != null) d.biomes.Add(new EmbeddedBiome { name = name, settings = JsonUtility.ToJson(ws) });
            }
            var treeBases = new HashSet<int>();
            foreach (var l in lines)
                d.lines.Add(new LineSave
                {
                    id = l.id, name = l.name, color = l.color, founderId = l.founder?.id ?? -1, alive = l.alive, peakAlive = l.peakAlive,
                    totalBorn = l.totalBorn, variantCount = l.variantCount, maxGeneration = l.maxGeneration, extinctDay = l.extinctDay,
                    popHistory = new List<int>(l.popHistory),
                });
            foreach (var v in variants)
            {
                treeBases.Add(v.code.baseSeed);
                d.variants.Add(new VariantSave
                {
                    id = v.id, name = v.name, lineId = v.line.id, parentId = v.parent?.id ?? -1, generation = v.generation,
                    mutation = v.mutation, genome = v.code.ToString(), bornDay = v.bornDay, extinctDay = v.extinctDay,
                    peakAlive = v.peakAlive, totalBorn = v.totalBorn, reachedAdult = v.reachedAdult, reproductions = v.reproductions,
                    offspring = v.offspring, deaths = (int[])v.deaths.Clone(), announcedSpread = v.announcedSpread,
                });
            }
            for (int ch = 0; ch < world.Chunks.Length; ch++) d.chunks.Add(new ChunkSave { cx = world.Chunks[ch].cx, cz = world.Chunks[ch].cz, soil = world.SoilOf(ch) });
            foreach (var t in trees) d.chunks[world.ChunkOfCell[t.cell]].trees.Add(TreeRecord(t));
            foreach (int id in treeBases)
                if (id != 0)
                {
                    var b = TreeSeedGenome.Base(id);
                    d.bases.Add(PopulationFile.BaseSave("tree", id, b.genes, b.names));
                }
            foreach (var m in carcasses) d.chunks[world.ChunkIndexClamped(m.pos)].carcasses.Add(CarcassRecord(m));
            d.history = history;
            if (creatures != null)
            {
                d.hasCreatures = true;
                d.creatures = creatures.ToSave(d.bases);
            }
            PopulationFile.AddBodies(d);
            return d;
        }

        public static EvolutionSim FromSave(PopulationSave d, SimSettings settingsInto = null)
        {
            var s = settingsInto ?? new SimSettings();
            s.regions = null;   // a save from before painted worlds must not keep the painting on screen
            JsonUtility.FromJsonOverwrite(d.settings, s);
            // The biomes the world was built from, as they were when it was saved.
            s.embeddedBiomes = new Dictionary<string, Evolution.World.WorldSettings>();
            if (d.biomes != null) foreach (var b in d.biomes) if (b != null && b.name != null && !string.IsNullOrEmpty(b.settings)) s.embeddedBiomes[b.name] = JsonUtility.FromJson<Evolution.World.WorldSettings>(b.settings);
            foreach (var b in d.bases)
            {
                var genes = PopulationFile.BaseGenes(b);
                int id = b.kind == "creature"
                    ? CreatureGenome.RegisterBase(genes, b.names[0], b.names[1], b.names[2])
                    : TreeSeedGenome.RegisterBase(genes, b.names[0], b.names[1], b.names[2]);
                if (id != b.id) Debug.LogWarning($"[PopulationFile] {b.kind} base {b.id} came back as {id}; genomes that use it may not load.");
            }
            if (d.version < PopulationSave.CurrentVersion) PopulationFile.Upgrade(d);   // the converter: older saves get their bodies

            // The same world (it is generated from the seed); a new random stream from here on.
            var sim = new EvolutionSim(s, d.seed, d.seed ^ Mathf.RoundToInt(d.day * 7919f));
            sim.day = d.day; sim._tickClock = d.tickClock;
            sim.births = d.births; sim.deaths = d.deaths; sim.seedsFailed = d.seedsFailed;
            sim._nextTreeId = d.nextTreeId; sim._nextVariantId = d.nextVariantId;
            if (d.deathTotals != null) Array.Copy(d.deathTotals, sim.deathTotals, Mathf.Min(d.deathTotals.Length, sim.deathTotals.Length));
            if (sim.world.map != null && d.soil != null && d.soil.Length == sim.world.map.available.Length)
                Array.Copy(d.soil, sim.world.map.available, d.soil.Length);
            // Version 4: everything that lives in the ground comes back chunk by chunk.
            var savedTrees = new List<TreeSave>(d.trees);
            var savedCarcasses = new List<CarcassSave>(d.carcasses ?? new List<CarcassSave>());
            int side = sim.world.ChunkSide;
            foreach (var r in d.chunks ?? new List<ChunkSave>())
            {
                if (r.cx >= 0 && r.cz >= 0 && r.cx < side && r.cz < side) sim.world.SetSoil(r.cz * side + r.cx, r.soil);
                if (r.trees != null) savedTrees.AddRange(r.trees);
                if (r.carcasses != null) savedCarcasses.AddRange(r.carcasses);
            }

            var lineById = new Dictionary<int, Line>();
            foreach (var ls in d.lines)
            {
                var l = new Line
                {
                    id = ls.id, name = ls.name, color = ls.color, alive = 0, peakAlive = ls.peakAlive, totalBorn = ls.totalBorn,
                    variantCount = ls.variantCount, maxGeneration = ls.maxGeneration, extinctDay = ls.extinctDay,
                };
                l.popHistory.AddRange(ls.popHistory);
                sim.lines.Add(l);
                lineById[l.id] = l;
            }

            var alive = new HashSet<int>();
            foreach (var ts in savedTrees) alive.Add(ts.variantId);
            var varById = new Dictionary<int, Variant>();
            foreach (var vs in d.variants)
            {
                if (!TreeSeedGenome.TryParse(vs.genome, out var code)) throw new InvalidDataException($"Bad genome for variant {vs.name}.");
                var v = new Variant
                {
                    id = vs.id, name = vs.name, line = lineById[vs.lineId], generation = vs.generation, mutation = vs.mutation,
                    bornDay = vs.bornDay, extinctDay = vs.extinctDay, peakAlive = vs.peakAlive, totalBorn = vs.totalBorn,
                    reachedAdult = vs.reachedAdult, reproductions = vs.reproductions, offspring = vs.offspring,
                    announcedSpread = vs.announcedSpread,
                };
                if (vs.deaths != null) Array.Copy(vs.deaths, v.deaths, Mathf.Min(vs.deaths.Length, v.deaths.Length));
                if (vs.parentId >= 0 && varById.TryGetValue(vs.parentId, out var parent)) { v.parent = parent; parent.children.Add(v); }
                var dna = code.ToDNA();
                if (alive.Contains(v.id))
                {
                    v.extinctDay = -1f;
                    v.dna = dna;
                    v.Build(s);
                }
                else
                {
                    // Extinct: keep its record and genome, but not its bodies.
                    v.traits = Traits.Snapshot(dna);
                    v.code = code;
                    if (v.extinctDay < 0f) v.extinctDay = d.day;
                }
                sim.variants.Add(v);
                varById[v.id] = v;
            }
            foreach (var ls in d.lines)
                if (ls.founderId >= 0 && varById.TryGetValue(ls.founderId, out var f)) lineById[ls.id].founder = f;

            foreach (var ts in savedTrees)
            {
                var v = varById[ts.variantId];
                var t = sim.RestoreTree(ts, v);
                if (t == null) continue;
                v.alive++;
                v.line.alive++;
            }

            if (d.hasCreatures && d.creatures != null && d.creatures.forms != null && d.creatures.forms.Count > 0)
                sim.creatures = new CreaturePopulation(sim, d.creatures, d.seed ^ Mathf.RoundToInt(d.day * 104729f));
            if (sim.creatures != null)
                foreach (var cs in savedCarcasses)
                {
                    var form = sim.creatures.forms.Find(x => x.id == cs.formId);
                    if (form != null) sim.carcasses.Add(sim.CarcassFrom(cs, form));
                }
            sim.FoodChanged();
            if (d.history != null) sim.history = d.history;
            sim.Log($"Loaded a saved population: {sim.trees.Count} trees, {sim.creatures?.creatures.Count ?? 0} creatures.");
            return sim;
        }

        /// <summary>The world and bookkeeping for a loaded run: the world comes from <paramref name="worldSeed"/>, randomness from <paramref name="rngSeed"/>.</summary>
        EvolutionSim(SimSettings s, int worldSeed, int rngSeed)
        {
            settings = s;
            _rng = new System.Random(rngSeed);
            world = new SimWorld(s, worldSeed);
            WorldSeed = worldSeed;
            int n = world.CellCount;
            _cellCount = new int[n]; _cellStart = new int[n]; _cellFill = new int[n];
            _demand = new float[n];
        }

        SimTree RestoreTree(TreeSave ts, Variant v)
        {
            if (!world.InBounds(ts.pos)) return null;
            int c = world.CellOf(ts.pos);
            if (c < 0 || world.occupant[c] >= 0 || !TreeCanStand(c)) return null;
            var t = new SimTree { id = ts.id, variant = v, pos = ts.pos, yaw = ts.yaw, energy = ts.energy, cell = c };
            world.occupant[c] = t.id;
            SetStage(t, (LifeStage)ts.stage);
            t.age = ts.age; t.stageAge = ts.stageAge; t.health = ts.health; t.vigor = ts.vigor;
            t.stageDays[ts.stage] = day - ts.stageAge;
            trees.Add(t);
            _treeVersion++;
            return t;
        }
    }
}
