using System.Collections.Generic;
using Evolution.Organism;
using UnityEngine;

namespace Evolution.World
{
    /// <summary>
    /// Default ground materials with typical real chemistry (g of element per kg of material). Used when a world has no
    /// material asset for a type, and by the editor to create the editable assets in Assets/Materials/Ground.
    /// </summary>
    public static class GroundMaterialLibrary
    {
        /// <summary>The 7 nutrients found in the ground (protein only exists in creatures; sunlight and water come separately).</summary>
        public static readonly Nutrient[] Elements = Nutrients.Ground;

        /// <summary>How easily rain washes each element away once released (nitrate and sodium very easily, phosphate
        /// and iron hardly at all), per 1000 mm of rain through fully draining ground.</summary>
        public static float Mobility(Nutrient n) => n switch
        {
            Nutrient.Nitrogen => 0.8f,
            Nutrient.Sodium => 0.9f,
            Nutrient.Sulfur => 0.6f,
            Nutrient.Calcium => 0.35f,
            Nutrient.Potassium => 0.3f,
            Nutrient.Phosphorus => 0.02f,
            Nutrient.Iron => 0.01f,
            _ => 0.3f,
        };

        public static int SlotOf(Nutrient n)
        {
            var t = _slotOf;
            if (t == null)
            {
                // (a table by the element's number: Array.IndexOf on an enum array was most of the time roots took)
                int max = 0;
                foreach (Nutrient v in System.Enum.GetValues(typeof(Nutrient))) max = System.Math.Max(max, (int)v);
                t = new int[max + 1];
                for (int i = 0; i < t.Length; i++) t[i] = System.Array.IndexOf(Elements, (Nutrient)i);
                _slotOf = t;
            }
            int k = (int)n;
            return k >= 0 && k < t.Length ? t[k] : System.Array.IndexOf(Elements, n);
        }
        static int[] _slotOf;

        public static GroundKind KindOf(GroundType t) => t switch
        {
            GroundType.Granite or GroundType.Basalt or GroundType.Limestone or GroundType.Sandstone or GroundType.Shale
                or GroundType.Phosphorite => GroundKind.Bedrock,
            GroundType.Seawater or GroundType.FreshWater => GroundKind.Water,
            GroundType.Ice => GroundKind.Ice,
            _ => GroundKind.Sediment,
        };

        public static List<GroundMaterial> CreateAll()
        {
            var list = new List<GroundMaterial>();
            foreach (GroundType t in System.Enum.GetValues(typeof(GroundType))) list.Add(Create(t));
            return list;
        }

        public static GroundMaterial Create(GroundType t)
        {
            var m = ScriptableObject.CreateInstance<GroundMaterial>();
            m.name = t.ToString();
            m.type = t;
            m.kind = KindOf(t);
            //                 density hard  poros perm  weathering retention  colour
            //          chemistry:     N       P      K      Ca     Fe     Na     S   (g per kg)
            switch (t)
            {
                case GroundType.Granite:
                    Phys(m, 2650, 6.5f, 0.01f, 0.02f, 5e-5f, 0.10f, "B59A94");
                    Chem(m, 0.03f, 0.7f, 35f, 14f, 20f, 28f, 0.3f); break;
                case GroundType.Basalt:
                    Phys(m, 2950, 6f, 0.03f, 0.05f, 1.5e-4f, 0.15f, "4A4A50");
                    Chem(m, 0.02f, 1.5f, 7f, 72f, 85f, 20f, 0.5f); break;
                case GroundType.Limestone:
                    Phys(m, 2600, 3.5f, 0.10f, 0.20f, 4e-4f, 0.10f, "D8D2BC");
                    Chem(m, 0.05f, 0.4f, 3f, 370f, 4f, 0.5f, 1f); break;
                case GroundType.Sandstone:
                    Phys(m, 2300, 5f, 0.20f, 0.40f, 6e-5f, 0.05f, "C2A074");
                    Chem(m, 0.05f, 0.2f, 11f, 4f, 10f, 3f, 0.2f); break;
                case GroundType.Shale:
                    Phys(m, 2500, 3f, 0.10f, 0.02f, 2e-4f, 0.40f, "6B7480");
                    Chem(m, 0.6f, 0.7f, 27f, 22f, 47f, 10f, 2.4f); break;
                case GroundType.Phosphorite:
                    Phys(m, 2900, 5f, 0.05f, 0.05f, 2e-4f, 0.10f, "8C6A4A");
                    Chem(m, 0.1f, 130f, 4f, 330f, 5f, 4f, 8f); break;
                case GroundType.Sand:
                    Phys(m, 1600, 1f, 0.38f, 0.90f, 1e-4f, 0.03f, "E3CF92");
                    Chem(m, 0.01f, 0.1f, 6f, 3f, 4f, 2f, 0.1f); break;
                case GroundType.Gravel:
                    Phys(m, 1800, 2f, 0.30f, 1.00f, 3e-4f, 0.02f, "8F8578");
                    Chem(m, 0.02f, 0.5f, 20f, 20f, 30f, 15f, 0.4f); break;
                case GroundType.Clay:
                    Phys(m, 1700, 1f, 0.50f, 0.02f, 3e-4f, 0.85f, "A0603F");
                    Chem(m, 0.1f, 0.6f, 28f, 10f, 48f, 8f, 0.5f); break;
                case GroundType.VolcanicAsh:
                    Phys(m, 1000, 0.5f, 0.55f, 0.50f, 2e-3f, 0.30f, "34302E");
                    Chem(m, 0.02f, 1.6f, 22f, 45f, 55f, 28f, 6f); break;
                case GroundType.SaltFlat:
                    Phys(m, 2100, 2f, 0.10f, 0.10f, 0.05f, 0.00f, "F2F0EA");
                    Chem(m, 0.05f, 0.05f, 4f, 30f, 0.5f, 380f, 25f); break;
                case GroundType.NitrateCrust:
                    Phys(m, 1900, 2f, 0.10f, 0.20f, 0.03f, 0.02f, "E6DDB0");
                    Chem(m, 40f, 0.1f, 6f, 25f, 2f, 100f, 15f); break;
                case GroundType.Seawater:
                    Phys(m, 1025, 0f, 1f, 1f, 1f, 0f, "1F4E79");
                    Chem(m, 0.0005f, 0.00007f, 0.39f, 0.41f, 0.000002f, 10.8f, 0.9f); break;
                case GroundType.FreshWater:
                    Phys(m, 1000, 0f, 1f, 1f, 1f, 0f, "3C8DBC");
                    Chem(m, 0.0005f, 0.00002f, 0.002f, 0.015f, 0.0001f, 0.006f, 0.004f); break;
                case GroundType.Ice:
                    Phys(m, 917, 1.5f, 0f, 0f, 1e-5f, 0f, "E8F2FA");
                    Chem(m, 0.0005f, 0.00002f, 0.002f, 0.015f, 0.0001f, 0.006f, 0.004f); break;
            }
            return m;
        }

        static void Phys(GroundMaterial m, float density, float hardness, float porosity, float permeability,
                         float weathering, float retention, string hex)   // (hex: the old hand-picked colour, no longer used)
        {
            m.density = density; m.hardness = hardness; m.porosity = porosity; m.permeability = permeability;
            m.weatheringRate = weathering; m.retention = retention;
        }

        static void Chem(GroundMaterial m, params float[] gPerKg)
        {
            m.content.Clear();
            for (int i = 0; i < Elements.Length && i < gPerKg.Length; i++)
                if (gPerKg[i] > 0f) m.content.Add(new NutrientContent(Elements[i], gPerKg[i]));
        }
    }
}
