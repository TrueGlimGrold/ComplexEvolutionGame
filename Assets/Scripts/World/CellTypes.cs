using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Evolution.Organism;
using UnityEngine;

namespace Evolution.World
{
    /// <summary>
    /// A cell type the designer made (World Editor): a named ground material with its own hardness, density, water
    /// behaviour and chemistry. It behaves like its base type where the code needs a kind (rock, loose deposit, water or
    /// ice), and everything else comes from its values. Saved as JSON in Biomes/CellTypes/, and inside every biome and
    /// design that uses it, so a biome still works on a machine without the library file.
    /// </summary>
    [Serializable]
    public class CellTypeDef
    {
        public string name = "New cell type";
        public GroundType baseType = GroundType.Sand;
        /// <summary>Its colour, from its properties (Phase 20: no colour picker).</summary>
        public Color Colour => GroundMaterial.ColourOf(hardness, content, Kind, porosity, retention, density);
        public float density = 1600f;
        [Tooltip("How hard the ground is, in clay = 1.")]
        public float hardness = 1f;
        public float porosity = 0.38f;
        public float permeability = 0.9f;
        public float weatheringRate = 1e-4f;
        public float retention = 0.03f;
        public List<NutrientContent> content = new List<NutrientContent>();

        public GroundKind Kind => GroundMaterialLibrary.KindOf(baseType);

        public GroundMaterial ToMaterial()
        {
            var m = ScriptableObject.CreateInstance<GroundMaterial>();
            m.hideFlags = HideFlags.DontSave;
            m.name = name;
            m.displayName = name;
            m.type = baseType;
            m.kind = Kind;
            m.density = density; m.hardness = hardness; m.porosity = porosity; m.permeability = permeability;
            m.weatheringRate = weatheringRate; m.retention = retention;
            m.content = new List<NutrientContent>(content);
            return m;
        }

        public static CellTypeDef From(GroundMaterial m, string newName = null) => new CellTypeDef
        {
            name = newName ?? m.Name, baseType = m.type, density = m.density, hardness = m.hardness,
            porosity = m.porosity, permeability = m.permeability, weatheringRate = m.weatheringRate, retention = m.retention,
            content = new List<NutrientContent>(m.content),
        };

        public CellTypeDef Clone() { var c = (CellTypeDef)MemberwiseClone(); c.content = new List<NutrientContent>(content); return c; }

        public float Get(Nutrient n) { float s = 0f; foreach (var c in content) if (c.nutrient == n) s += c.gramsPerKg; return s; }
        public void Set(Nutrient n, float g) { content.RemoveAll(c => c.nutrient == n); if (g > 0f) content.Add(new NutrientContent(n, g)); }
    }

    /// <summary>The library of designed cell types (Biomes/CellTypes/*.json), and names made from a type's values.</summary>
    public static class CellTypeLibrary
    {
        public static string Folder => Path.Combine(BiomeLibrary.Folder, "CellTypes");
        static string PathFor(string name) => Path.Combine(Folder, BiomeLibrary.SafeFileName(name) + ".json");

        public static List<string> List()
        {
            if (!Directory.Exists(Folder)) return new List<string>();
            var names = Directory.GetFiles(Folder, "*.json").Select(Path.GetFileNameWithoutExtension).ToList();
            names.Sort(StringComparer.OrdinalIgnoreCase);
            return names;
        }

        public static string Save(CellTypeDef t)
        {
            Directory.CreateDirectory(Folder);
            t.name = BiomeLibrary.SafeFileName(t.name);
            File.WriteAllText(PathFor(t.name), JsonUtility.ToJson(t, true));
            return PathFor(t.name);
        }

        public static CellTypeDef Load(string name)
        {
            string p = PathFor(name);
            if (!File.Exists(p)) return null;
            var t = new CellTypeDef();
            JsonUtility.FromJsonOverwrite(File.ReadAllText(p), t);
            t.name = name;
            return t;
        }

        public static bool Delete(string name) { string p = PathFor(name); if (!File.Exists(p)) return false; File.Delete(p); return true; }

        /// <summary>
        /// A name made from the values that set cell types apart: how hard it is, how much water it holds and lets through,
        /// its richest element compared with ordinary ground, and what kind of thing it is. For example "Hard porous
        /// phosphorus-rich rock" or "Soft sealed salty clay-like deposit".
        /// </summary>
        /// <summary>Hardness in clay = 1: granite is 6.5, the hardest designed ground 1000 (diamond is about that much harder than clay).</summary>
        public const float MaxHardness = 1000f;

        public static string HardnessWord(float h) =>
            h < 0.5f ? "Crumbly" : h < 2f ? "Soft" : h < 4.5f ? "Firm" : h < 8f ? "Hard" : h < 30f ? "Very hard" : h < 200f ? "Extremely hard" : "Diamond-hard";

        public static string SuggestName(CellTypeDef t)
        {
            var words = new List<string>();
            var kind = t.Kind;
            if (kind != GroundKind.Water)
                words.Add(HardnessWord(t.hardness));
            if (kind == GroundKind.Bedrock || kind == GroundKind.Sediment)
            {
                if (t.porosity > 0.35f) words.Add("porous");
                else if (t.porosity < 0.03f) words.Add("dense");
                if (t.permeability < 0.05f) words.Add("sealed");
                else if (t.permeability > 0.7f) words.Add("free-draining");
            }
            // Richest element against an ordinary reference (granite for rock and deposits, fresh water for water and ice).
            var reference = GroundMaterialLibrary.Create(kind == GroundKind.Water || kind == GroundKind.Ice ? GroundType.FreshWater : GroundType.Granite);
            Nutrient best = Nutrient.Nitrogen; float bestRatio = 0f;
            foreach (var n in GroundMaterialLibrary.Elements)
            {
                float r = (t.Get(n) + 1e-6f) / (reference.Get(n) + 1e-6f);
                if (r > bestRatio) { bestRatio = r; best = n; }
            }
            UnityEngine.Object.DestroyImmediate(reference);
            if (bestRatio >= 3f) words.Add(best == Nutrient.Sodium ? "salty" : best.ToString().ToLowerInvariant() + "-rich");
            else if (t.content.Sum(c => c.gramsPerKg) < 5f && kind != GroundKind.Water && kind != GroundKind.Ice) words.Add("barren");
            words.Add(kind switch
            {
                GroundKind.Bedrock => "rock",
                GroundKind.Sediment => t.baseType switch { GroundType.Sand => "sand", GroundType.Gravel => "gravel", GroundType.Clay => "clay", _ => "deposit" },
                GroundKind.Water => t.baseType == GroundType.Seawater ? "sea water" : "water",
                _ => "ice",
            });
            string s = string.Join(" ", words);
            return char.ToUpperInvariant(s[0]) + s.Substring(1);
        }
    }
}
