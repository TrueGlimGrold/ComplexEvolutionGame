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
        /// <summary>1 = before the unified body model; 3 = each genome base also carries its body (Phase 14); 4 = the soil and
        /// carcasses are kept per chunk in <see cref="chunks"/> (Phase 17); 5 = the biomes used are kept in <see cref="biomes"/>
        /// (designer tool 3); 6 = one population of bodies, no separate trees (Phase 19). All load: the trees of older saves are
        /// left out, and the rooted founders are planted again instead.</summary>
        public int version = CurrentVersion;
        public const int CurrentVersion = 6;
        public List<EmbeddedBiome> biomes = new List<EmbeddedBiome>();
        public string savedAt;
        public int seed;
        public string settings;      // SimSettings as JSON
        public float day, tickClock;
        public List<GenomeBaseSave> bases = new List<GenomeBaseSave>();
        public bool hasCreatures;
        /// <summary>Nutrient pools of the ground in saves before version 4 (later ones keep them per chunk).</summary>
        public float[] soil;
        public List<CarcassSave> carcasses = new List<CarcassSave>();
        /// <summary>Version 4: one record per chunk (its soil and carcasses). Older saves use soil and carcasses above.</summary>
        public List<ChunkSave> chunks = new List<ChunkSave>();
        public CreaturePopulationSave creatures;
        // Phase 11: graphs and the view.
        public SimHistory history;
        public bool hasView;
        public Vector3 viewTarget;
        public float viewDistance, viewYaw, viewPitch, yearsPerSecond = 1f;
        /// <summary>Phase 22: a world run as biome tiles keeps its tiles here (empty otherwise; the world above is then only its ground).</summary>
        public TiledSave tiles;
    }

    /// <summary>What the load list shows about a save, written next to it as &lt;name&gt;.info.</summary>
    [Serializable]
    public class SaveInfo
    {
        public string savedAt, biome;
        public float year;
        /// <summary>Bodies alive (saves before Phase 19 counted trees and creatures apart: <see cref="trees"/> + <see cref="creatures"/>).</summary>
        public int bodies, trees, creatures, species, seed, worldCells;
    }

    /// <summary>
    /// Saves a whole simulation (every body) to a file, from their genomes, and loads it back.
    /// Bodies, stats and abilities are rebuilt from the genomes; positions, ages, energy and stores come from the file.
    /// What it doesn't keep: half-eaten targets (bodies start their next decision fresh) and the random number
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
                savedAt = data.savedAt, year = (data.day + data.tickClock) / EvolutionSim.DaysPerYear,
                bodies = data.creatures?.creatures?.Count ?? 0, species = sim.creatures?.SpeciesAlive ?? 0, seed = data.seed,
                worldCells = sim.settings.worldCells, biome = sim.settings.biome,
            };
            File.WriteAllText(InfoPath(path), JsonUtility.ToJson(info, true));
        }

        /// <summary>Reads the whole save (the simulation plus the extras: view, speed).</summary>
        public static PopulationSave Read(string path)
        {
            var data = JsonUtility.FromJson<PopulationSave>(File.ReadAllText(path));
            if (data == null || data.version < 1 || data.version == 2 || data.version > PopulationSave.CurrentVersion)
                throw new InvalidDataException($"{path} is not a population save (version 1 or 3 to {PopulationSave.CurrentVersion}).");
            return data;
        }

        /// <param name="settingsInto">If given, the saved settings are copied into this object, and the loaded simulation uses it.</param>
        public static EvolutionSim Load(string path, SimSettings settingsInto = null) => EvolutionSim.FromSave(Read(path), settingsInto);

        /// <summary>Fills in the unified body (an EVO-B1 seed string) of every creature genome base that has none yet (saves before v3).</summary>
        public static void AddBodies(PopulationSave d)
        {
            foreach (var b in d.bases)
            {
                if (!string.IsNullOrEmpty(b.body) || b.kind != "creature") continue;
                try { b.body = Evolution.Body.BodyGenome.FromCreature(new LegacyGenome(b.id, null).ToLegacy()).ExportExact(b.names != null && b.names.Length > 0 ? b.names[0] : null); }
                catch (Exception e) { Debug.LogWarning($"[PopulationFile] creature base {b.id} couldn't be converted to a body: {e.Message}"); }
            }
        }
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
                soil = new float[0],
            };
            foreach (var name in BiomesUsed(settings))
            {
                var ws = SimWorld.WorldSettingsFor(settings, name);
                if (ws != null) d.biomes.Add(new EmbeddedBiome { name = name, settings = JsonUtility.ToJson(ws) });
            }
            for (int ch = 0; ch < world.Chunks.Length; ch++) d.chunks.Add(new ChunkSave { cx = world.Chunks[ch].cx, cz = world.Chunks[ch].cz, soil = world.SoilOf(ch) });
            foreach (var m in carcasses) d.chunks[world.ChunkIndexClamped(m.pos)].carcasses.Add(CarcassRecord(m));
            d.history = history;
            if (creatures != null)
            {
                d.hasCreatures = true;
                d.creatures = creatures.ToSave(d.bases);
            }
            return d;
        }

        public static EvolutionSim FromSave(PopulationSave d, SimSettings settingsInto = null, Creatures.CreaturePopulation shareTrials = null)
        {
            var s = settingsInto ?? new SimSettings();
            s.regions = null;   // a save from before painted worlds must not keep the painting on screen
            JsonUtility.FromJsonOverwrite(d.settings, s);
            // The biomes the world was built from, as they were when it was saved.
            s.embeddedBiomes = new Dictionary<string, Evolution.World.WorldSettings>();
            if (d.biomes != null) foreach (var b in d.biomes) if (b != null && b.name != null && !string.IsNullOrEmpty(b.settings)) s.embeddedBiomes[b.name] = JsonUtility.FromJson<Evolution.World.WorldSettings>(b.settings);
            foreach (var b in d.bases)
            {
                if (b.kind != "creature") continue;   // tree genome bases (saves before Phase 19): there are no trees any more
                var genes = PopulationFile.BaseGenes(b);
                int id = LegacyGenome.RegisterBase(genes, b.names[0], b.names[1], b.names[2]);
                if (id != b.id) Debug.LogWarning($"[PopulationFile] creature base {b.id} came back as {id}; genomes that use it may not load.");
            }
            if (d.version < 3) PopulationFile.AddBodies(d);

            // The same world (it is generated from the seed); a new random stream from here on.
            var sim = new EvolutionSim(s, d.seed, d.seed ^ Mathf.RoundToInt(d.day * 7919f));
            sim.day = d.day; sim._tickClock = d.tickClock;
            if (sim.world.map != null && d.soil != null && d.soil.Length == sim.world.map.available.Length)
                Array.Copy(d.soil, sim.world.map.available, d.soil.Length);
            // Version 4: the soil and carcasses come back chunk by chunk.
            var savedCarcasses = new List<CarcassSave>(d.carcasses ?? new List<CarcassSave>());
            int side = sim.world.ChunkSide;
            foreach (var r in d.chunks ?? new List<ChunkSave>())
            {
                if (r.cx >= 0 && r.cz >= 0 && r.cx < side && r.cz < side) sim.world.SetSoil(r.cz * side + r.cx, r.soil);
                if (r.carcasses != null) savedCarcasses.AddRange(r.carcasses);
            }
            if (d.hasCreatures && d.creatures != null && d.creatures.forms != null && d.creatures.forms.Count > 0)
                sim.creatures = new CreaturePopulation(sim, d.creatures, d.seed ^ Mathf.RoundToInt(d.day * 104729f), shareTrials);
            else sim.creatures = new CreaturePopulation(sim, d.seed ^ Mathf.RoundToInt(d.day * 104729f), shareTrials);
            // Before Phase 19 the light-catching life was a separate tree engine, which is gone: such a save gets the rooted founders.
            if (d.version < 6) sim.creatures.PlantRootedFounders("The trees of this old save are gone (Phase 19); in their place,");
            foreach (var cs in savedCarcasses)
            {
                var form = sim.creatures.forms.Find(x => x.id == cs.formId);
                if (form != null) sim.carcasses.Add(sim.CarcassFrom(cs, form));
            }
            sim.FoodChanged();
            if (d.history != null) sim.history = d.history;
            sim.Log($"Loaded a saved population: {sim.creatures.creatures.Count} bodies.");
            return sim;
        }
    }
}
