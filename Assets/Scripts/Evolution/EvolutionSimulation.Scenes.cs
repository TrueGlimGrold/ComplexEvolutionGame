using System.Collections.Generic;
using System.IO;
using System.Linq;
using Evolution.Creatures;
using Evolution.World;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Evolution.Sim
{
    /// <summary>
    /// Designer 2026-12-16, two scenes:
    /// - The evolution scene runs one biome of the player's own on the scale ladder: new from the paradise with water (version N:1) or
    ///   from a kept biome. While "the environment evolves" is on, the ground tries a change now and then and keeps it only if the
    ///   biome's diversity rose; each kept change is a new version (N:2, N:3, ...), kept as a save of its own. The player can save it
    ///   under a name of their own at any time.
    /// - The world scene paints kept biomes over a grid; each starts from its save and runs on, bodies crossing between them. Its saves
    ///   are never written by it.
    /// </summary>
    public partial class EvolutionSimulation
    {
        public const string EvolutionSceneName = "EvolutionScene", WorldSceneName = "WorldScene";

        /// <summary>This is the world scene (painting kept biomes), not the evolution scene.</summary>
        public static bool InWorldScene => SceneManager.GetActiveScene().name == WorldSceneName;

        [Tooltip("Designer 2026-12-16: the ground and climate may change with the creatures (a change is kept only if diversity rose).")]
        public bool environmentEvolves = true;

        /// <summary>The world scene's biomes: each painted biome's save (its key: the kept biome's name).</summary>
        Dictionary<string, TiledSave> _worldSaves;
        System.Action _afterLoad;

        /// <summary>Opens the other scene (the evolution scene from the world scene and back).</summary>
        public void OpenOtherScene() => SceneManager.LoadScene(InWorldScene ? EvolutionSceneName : WorldSceneName);

        /// <summary>The biomes kept so far (versions N:V and those saved under a name), newest first: file name and name shown.</summary>
        public static List<(string file, string shown)> KeptBiomes() => TiledWorld.KeptLevels().Select(f => (f, TiledWorld.ShownName(f))).ToList();

        /// <summary>The biome being worked on (the evolution scene's one biome).</summary>
        public BiomeLevel OwnLevel => Tiles?.founderTile != null ? Tiles.LevelOf(Tiles.founderTile.biome) : null;

        void ApplySceneSettings()
        {
            settings.evolvingBiomes = environmentEvolves;
            settings.allShifting = true;                 // (a change is kept only if diversity rose)
            settings.keepBiomeLevels = !InWorldScene;     // (the world scene never writes the saves)
            settings.judgeAcrossBiomes = InWorldScene;    // (designer 2026-12-18: the current world's favourites judged together; kept changes are new versions)
            settings.biomeTiles = true;
            settings.scaleLadder = true;
        }

        /// <summary>The evolution scene: a new biome of the player's own from the paradise with water (version N:1), with the founders.</summary>
        public void StartNewOwnBiome()
        {
            int lineage = TiledWorld.NextLineage();
            string key = "Biome " + lineage;
            var lv = TiledWorld.NewOwnBiome(key, lineage);
            ApplySceneSettings();
            settings.ownBiomes = new List<BiomeLevel> { lv };
            settings.biome = key;
            settings.regions = new RegionMap(1, key);
            seed = 0;
            StartNewWorld();
            // The first version is kept at once, so it can be painted or gone back to.
            if (settings.keepBiomeLevels) Tiles?.SaveVersion(key);
        }

        /// <summary>The evolution scene: a kept biome, its bodies and ground as saved; <paramref name="insert"/> (if any) is let in too.</summary>
        public void StartKeptBiome(string file, CreatureForm insert)
        {
            string path = Path.Combine(TiledWorld.LevelFolder, file + ".json");
            RequestLoad(path);
            saveName = file;
            _afterLoad = () =>
            {
                ApplySceneSettings();
                if (insert != null) InsertSpecies(insert);
            };
        }

        /// <summary>Lets a new species into the biome being worked on: a group of founders of that body in the middle of its ground.</summary>
        public void InsertSpecies(CreatureForm form)
        {
            var t = Tiles?.founderTile;
            if (t?.sim == null || form == null) return;
            var w = t.sim.world;
            float x0 = -w.extent * 0.5f;
            var centre = new Vector2(x0 + w.activeW * w.cellSize * 0.5f, x0 + w.activeH * w.cellSize * 0.5f);
            t.Pop.Place(form.Copy(), centre, Mathf.Max(1, settings.initialCreatures), false, true);
            Sim?.Log($"Let in {Mathf.Max(1, settings.initialCreatures)} bodies of a new species.");
        }

        /// <summary>Turns the environment's evolving on or off in the running biome.</summary>
        public void SetEnvironmentEvolves(bool on)
        {
            environmentEvolves = on;
            settings.evolvingBiomes = on;
            if (Tiles != null) Tiles.settings.evolvingBiomes = on;
        }

        /// <summary>Saves the biome being worked on under the player's own name (any time). Returns a line for the HUD.</summary>
        public string SaveOwnBiomeAs(string name)
        {
            if (Tiles?.founderTile == null) return "Nothing to save.";
            if (string.IsNullOrWhiteSpace(name)) return "Type a name first.";
            string path = Tiles.SaveBiomeAs(Tiles.founderTile.biome, name);
            return path != null ? $"Saved as {name.Trim()} ({OwnLevel?.Version})." : "Could not save it.";
        }

        /// <summary>
        /// The world scene: a world painted from kept biomes (each square's key is a kept biome's file name). Each biome starts from its
        /// save; the ground between them is blended.
        /// </summary>
        public string StartWorldFromKept(RegionMap map)
        {
            if (map == null || !map.Valid) return "Paint the world first.";
            var saves = new Dictionary<string, TiledSave>();
            var own = new List<BiomeLevel>();
            foreach (var key in map.cells.Select(c => map.biomes[c]).Distinct())
            {
                string path = Path.Combine(TiledWorld.LevelFolder, key + ".json");
                if (!File.Exists(path)) return $"{TiledWorld.ShownName(key)} is not kept any more.";
                var data = PopulationFile.Read(path);
                if (data?.tiles == null || data.tiles.tiles.Count == 0 || data.tiles.levels.Count == 0) return $"{TiledWorld.ShownName(key)} has no biome in it.";
                saves[key] = data.tiles;
                var lv = data.tiles.levels[0].Clone();
                if (!lv.Own) lv.baseBiome = lv.biome;   // (an older kept level of a built-in biome: it starts from that biome, its changes kept)
                lv.biome = key;
                own.Add(lv);
            }
            ApplySceneSettings();
            settings.ownBiomes = own;
            settings.regions = map.Clone();
            settings.biome = own[0].biome;
            _worldSaves = saves;
            StartNewWorld();
            return null;
        }
    }
}
