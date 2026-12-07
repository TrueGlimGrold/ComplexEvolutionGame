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

        /// <summary>Starter biomes: one ordinary, the rest pushed toward different extremes.</summary>
        public static List<Biome> Presets()
        {
            var list = new List<Biome>();
            Biome Make(string name, string desc, Action<WorldSettings> edit)
            {
                var b = new Biome { name = name, description = desc };
                edit(b.settings);
                list.Add(b);
                return b;
            }

            Make("Temperate Coast", "Ordinary Earth-like land: hills, rivers, mixed rock, a cold north and a warm south.", s => { });

            Make("Arid Basin", "Hot, dry interior with salt flats, nitrate crusts and few rivers.", s =>
            {
                s.oceanFraction = 0.05f; s.edgeFalloff = 0.1f;
                s.canyons = 0.7f; s.canyonDepth = 10f; s.cliffs = 0.3f; s.cliffHeight = 5f;   // mesas and dry canyons
                s.coldEdgeTemperature = 22f; s.warmEdgeTemperature = 34f;
                s.minRainfall = 10f; s.maxRainfall = 450f; s.rainShadow = 2f;
                s.riverFraction = 0.008f; s.lakeMinDepth = 0.002f;
                s.sandstoneShare = 5f; s.limestoneShare = 3f; s.graniteShare = 1.5f; s.basaltShare = 0.5f;
            });

            Make("Volcanic Island", "A young island of basalt and ash; ash weathers fast and is mineral rich.", s =>
            {
                s.oceanFraction = 0.55f; s.edgeFalloff = 1.2f;
                s.minVolcanoes = 3; s.maxVolcanoes = 6; s.volcanoRadius = 10f;
                s.basaltShare = 8f; s.graniteShare = 0.3f; s.sandstoneShare = 0.3f; s.shaleShare = 0.3f; s.limestoneShare = 0.5f;
                s.coldEdgeTemperature = 20f; s.warmEdgeTemperature = 28f;
                s.minRainfall = 800f; s.maxRainfall = 4500f; s.reliefMetres = 30f;
            });

            Make("Frozen Highlands", "High, cold, mostly ice and bare rock; weathering almost stops.", s =>
            {
                s.oceanFraction = 0.08f; s.reliefMetres = 40f; s.ridges = 1.2f;
                s.cliffs = 0.45f; s.cliffHeight = 6f; s.peaks = 1.2f; s.canyons = 0.4f; s.canyonDepth = 12f;
                // Step 129: the warm edge used to be 2 C: nowhere had winters trees survive, so the forest froze in its first year.
                s.coldEdgeTemperature = -24f; s.warmEdgeTemperature = 14f; s.altitudeCooling = 25f;
                s.minRainfall = 100f; s.maxRainfall = 900f;
                s.graniteShare = 5f;
            });

            Make("Tropical Delta", "Hot, very wet lowland: wide rivers, flood plains and clay, nutrients washed out fast.", s =>
            {
                s.reliefMetres = 6f; s.oceanFraction = 0.3f;
                s.cliffs = 0f; s.canyons = 0f; s.peaks = 0f;   // flat delta
                s.coldEdgeTemperature = 25f; s.warmEdgeTemperature = 30f;
                s.minRainfall = 1800f; s.maxRainfall = 7000f;
                s.riverFraction = 0.08f; s.floodplainWidth = 5;
                s.shaleShare = 4f; s.limestoneShare = 2.5f;
            });

            Make("Phosphate Plateau", "Sedimentary plateau full of phosphorite and limestone: a nutrient hotspot.", s =>
            {
                s.oceanFraction = 0.12f; s.featureSize = 80f;
                s.cliffs = 0.5f; s.cliffHeight = 5f; s.canyons = 0.5f; s.canyonDepth = 8f;   // plateaus with escarpments
                s.shaleShare = 4f; s.limestoneShare = 5f; s.graniteShare = 0.5f; s.basaltShare = 0.5f; s.sandstoneShare = 1f;
                s.phosphoriteChance = 1f; s.mineralRichness = 1.5f;
            });

            Make("Barren Waste", "Extreme: mineral-starved quartz sand and granite, almost no rain, no nitrogen from the sky.", s =>
            {
                s.oceanFraction = 0f; s.edgeFalloff = 0f;
                s.minRainfall = 0f; s.maxRainfall = 60f; s.coldEdgeTemperature = 35f; s.warmEdgeTemperature = 55f;
                s.sandstoneShare = 6f; s.graniteShare = 3f; s.basaltShare = 0f; s.shaleShare = 0f; s.limestoneShare = 0f;
                s.mineralRichness = 0.15f; s.nitrogenDeposition = 0f;
            });
            return list;
        }
    }
}
