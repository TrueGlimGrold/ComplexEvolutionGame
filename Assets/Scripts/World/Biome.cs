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
    /// persistent data folder. The evolving biomes are written the first time they are listed.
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

        /// <summary>
        /// The biomes on offer (designer, 2026-12-10): only the evolving biomes, the two Paradises among them. Their files are
        /// written as they start the first time; a file of another name in the folder is not offered.
        /// </summary>
        public static List<string> List()
        {
            Directory.CreateDirectory(Folder);
            foreach (var e in EvolvingBiomes.All)
                if (!Exists(e)) Save(Starting(e));
            return new List<string>(EvolvingBiomes.All);
        }

        /// <summary>An evolving biome as it starts (each a paradise; a world run as tiles moves them on from there).</summary>
        public static Biome Starting(string e) =>
            new Biome { name = e, description = EvolvingBiomes.Blurb(e), settings = EvolvingBiomes.SettingsAt(new BiomeLevel { biome = e }, new EvolvingBiomes.Climate()) };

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

        /// <summary>The biome listed first and opened first: the Paradise with water.</summary>
        public const string StarterFirst = EvolvingBiomes.ParadiseWater;
    }
}
