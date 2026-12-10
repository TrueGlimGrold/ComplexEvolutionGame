using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Evolution.World
{
    /// <summary>A named set of world settings. The seed is not part of it: one biome can generate endless worlds.</summary>
    [Serializable]
    public class Biome
    {
        public string name = "New Biome";
        [TextArea(1, 4)] public string description = "";
        public WorldSettings settings = new WorldSettings();
        /// <summary>Designer tools: what the design this biome was saved from is made of (null for an ordinary biome).</summary>
        public BiomeMakeup makeup;
        /// <summary>Designer tools: cell types made in the World Editor that it uses.</summary>
        public List<CellTypeDef> cellTypes = new List<CellTypeDef>();
        /// <summary>The design it was saved from (Biomes/Designs), for reopening in the World Editor.</summary>
        public string design = "";

        public bool Designed => makeup != null && makeup.kinds != null && makeup.kinds.Count > 0;

        public Biome Clone()
        {
            var b = new Biome { name = name, description = description, settings = settings.Clone(), makeup = makeup, cellTypes = new List<CellTypeDef>(cellTypes ?? new List<CellTypeDef>()), design = design };
            b.Attach();
            return b;
        }

        /// <summary>Hands the makeup and cell types to the settings, which is what the generator reads.</summary>
        public void Attach()
        {
            settings.makeup = Designed ? makeup : null;
            settings.customTypes = cellTypes;
        }
    }

    /// <summary>
    /// Saves and loads biomes as JSON files, one per biome, named after the biome.
    /// In the editor they live in the project folder "Biomes/" (next to Assets); in a built game, in the player's
    /// persistent data folder. A few starter presets are written the first time the folder is empty.
    /// </summary>
    public static class BiomeLibrary
    {
        public static string Folder =>
            Application.isEditor ? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Biomes"))
                                 : Path.Combine(Application.persistentDataPath, "Biomes");

        static string PathFor(string name) => Path.Combine(Folder, SafeFileName(name) + ".json");

        public static string SafeFileName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) name = "Unnamed";
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name.Trim();
        }

        /// <summary>Names of all saved biomes, alphabetical. Creates the starter presets if there are none.</summary>
        public static List<string> List()
        {
            Directory.CreateDirectory(Folder);
            if (Directory.GetFiles(Folder, "*.json").Length == 0)
                foreach (var b in Presets()) Save(b);
            // Phase 23: the evolving biomes, as they start (each a paradise; a world run as tiles moves them on from there).
            foreach (var e in EvolvingBiomes.All)
                if (!Exists(e)) Save(new Biome { name = e, description = EvolvingBiomes.Blurb(e), settings = EvolvingBiomes.SettingsAt(new BiomeLevel { biome = e }, new EvolvingBiomes.Climate()) });
            var names = new List<string>();
            foreach (var f in Directory.GetFiles(Folder, "*.json")) names.Add(Path.GetFileNameWithoutExtension(f));
            names.Sort(StringComparer.OrdinalIgnoreCase);
            return names;
        }

        public static bool Exists(string name) => File.Exists(PathFor(name));

        public static string Save(Biome biome)
        {
            Directory.CreateDirectory(Folder);
            biome.name = SafeFileName(biome.name);
            string path = PathFor(biome.name);
            File.WriteAllText(path, JsonUtility.ToJson(biome, true));
            return path;
        }

        /// <summary>Loads a saved biome. Settings added to the game after the file was saved keep their normal defaults.</summary>
        public static Biome Load(string name)
        {
            string path = PathFor(name);
            if (!File.Exists(path)) return null;
            var b = new Biome();
            JsonUtility.FromJsonOverwrite(File.ReadAllText(path), b);
            if (b.settings == null) b.settings = new WorldSettings();
            b.name = name;
            b.Attach();
            return b;
        }

        public static bool Delete(string name)
        {
            string path = PathFor(name);
            if (!File.Exists(path)) return false;
            File.Delete(path);
            return true;
        }

        /// <summary>
        /// The starter biomes (Phase 21, step 201): biome files made in the World Editor and shipped with the game
        /// (Assets/Resources/StarterBiomes). One is ordinary, the rest are pushed toward different extremes of ground, water,
        /// temperature, rain and sunlight. There are no biome rules in code.
        /// </summary>
        public static List<Biome> Presets()
        {
            var list = new List<Biome>();
            var files = new List<TextAsset>(Resources.LoadAll<TextAsset>("StarterBiomes"));
            files.Sort((a, b) => a.name == StarterFirst ? -1 : b.name == StarterFirst ? 1 : string.CompareOrdinal(a.name, b.name));
            foreach (var f in files)
            {
                var b = new Biome();
                JsonUtility.FromJsonOverwrite(f.text, b);
                if (b.settings == null) b.settings = new WorldSettings();
                if (string.IsNullOrEmpty(b.name)) b.name = f.name;
                b.Attach();
                list.Add(b);
            }
            return list;
        }

        /// <summary>The ordinary starter biome, listed first.</summary>
        public const string StarterFirst = "Temperate Coast";
    }
}
