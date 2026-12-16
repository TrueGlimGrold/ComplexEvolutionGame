using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace Evolution.World
{
    /// <summary>
    /// Phase 23: where a biome stands. A hardening biome's level and how many times each of its conditions got harsher; the
    /// Shifting biome's version and the changes it has made to itself. Saved with the world and with every level kept.
    /// </summary>
    [Serializable]
    public class BiomeLevel
    {
        public string biome;
        public int level;
        /// <summary>Hardening: how many times each condition (in <see cref="EvolvingBiomes.Conditions"/> order) got harsher.</summary>
        public int[] steps = new int[0];
        /// <summary>Shifting: its changes so far, each "field=value" (a temperature or other amount set outright).</summary>
        public List<string> shifts = new List<string>();
        /// <summary>Shifting: how biologically unique it was when this version was kept.</summary>
        public float score;

        /// <summary>Designer 2026-12-16, a biome of the player's own (the evolution scene): the biome it started as (the paradise with water),
        /// its lineage (the N of N:V) and version (the V: one more each time the ground kept a change), and the name the player saved it
        /// under (empty: none). Null base: one of the built-in evolving biomes.</summary>
        public string baseBiome, ownName;
        public int lineage, version = 1;

        public bool Own => !string.IsNullOrEmpty(baseBiome);

        public BiomeLevel Clone() => new BiomeLevel { biome = biome, level = level, steps = (int[])steps.Clone(), shifts = new List<string>(shifts), score = score,
                                                      baseBiome = baseBiome, ownName = ownName, lineage = lineage, version = version };

        /// <summary>Its version as the player sees it: N:V for a biome of their own.</summary>
        public string Version => $"{lineage}:{version}";

        public string Name => Own ? (string.IsNullOrEmpty(ownName) ? Version : $"{ownName} ({Version})") : level > 0 ? $"{biome} {level}" : biome;
    }

    /// <summary>
    /// Phase 23, evolving biomes (designer, 2026-12-09). Eight biomes that all start as a paradise for life. Six harden: when life in
    /// one has been steady for a while, one of its conditions gets 10% harsher and its level goes up. A rising value climbs by a step
    /// each time; a value falling toward zero loses a tenth of what is left; nothing has a cap. Two Paradises never change. A ninth,
    /// Shifting, changes itself at random and keeps a change only if it leaves it the most biologically unique biome (step 213c).
    /// A biome here is the World Editor's numbers (<see cref="WorldSettings"/>) plus the latitude, which sets the length of the nights.
    /// </summary>
    public static class EvolvingBiomes
    {
        public const string Heat = "Heat", Cold = "Cold", Barren = "Barren", Depths = "Depths", Crags = "Crags", Salt = "Salt";
        public const string ParadiseWater = "Paradise (water)", ParadiseDry = "Paradise (dry)", Shifting = "Shifting";
        public static readonly string[] Hardening = { Heat, Cold, Barren, Depths, Crags, Salt };
        public static readonly string[] All = { Heat, Cold, Barren, Depths, Crags, Salt, ParadiseWater, ParadiseDry, Shifting };

        public static bool Is(string biome) => Array.IndexOf(All, biome) >= 0;
        public static bool Hardens(string biome) => Array.IndexOf(Hardening, biome) >= 0;
        public static bool IsParadise(string biome) => biome == ParadiseWater || biome == ParadiseDry;

        /// <summary>A world condition that gets harsher: what it is called and what one more step does to the numbers.</summary>
        public class Condition
        {
            public string name;
            public Action<WorldSettings, Climate, int> apply;   // the numbers after n steps (applied to the paradise once)
        }

        /// <summary>What a biome sets besides the World Editor's numbers.</summary>
        public class Climate { public float latitude = 40f; /** Step 227b: wind (m/s) across the biome. */ public float wind; }

        /// <summary>Step 227b: each biome's wind before it hardens: Cold, Barren, Crags and Salt strong, Heat, Depths and Shifting light, the Paradises calm.</summary>
        public static float BaseWind(string biome) => biome switch { Cold or Barren or Crags or Salt => 8f, Heat or Depths or Shifting => 3f, _ => 0f };
        static Condition Windier() => new Condition { name = "windier", apply = (w, c, n) => c.wind = Rise(c.wind, 1.5f, n) };

        static float Rise(float v, float step, int n) => v + step * n;
        static float Fall(float v, int n) => v * Mathf.Pow(0.9f, n);
        static float Toward(float v, float limit, int n) => limit - (limit - v) * Mathf.Pow(0.9f, n);   // closes a tenth of the gap each step

        /// <summary>The conditions of each hardening biome (designer's list, 2026-12-09; wind comes with step 227b).</summary>
        public static readonly Dictionary<string, Condition[]> Conditions = new Dictionary<string, Condition[]>
        {
            [Heat] = new[]
            {
                new Condition { name = "hotter", apply = (w, c, n) => { w.coldEdgeTemperature = Rise(w.coldEdgeTemperature, 2.4f, n); w.warmEdgeTemperature = Rise(w.warmEdgeTemperature, 2.4f, n); } },
                new Condition { name = "rockier", apply = (w, c, n) => { w.bareRockSlope = Fall(w.bareRockSlope, n); w.rootZoneDepth = Fall(w.rootZoneDepth, n); } },
            },
            [Cold] = new[]
            {
                new Condition { name = "colder", apply = (w, c, n) => { w.coldEdgeTemperature = Rise(w.coldEdgeTemperature, -2.4f, n); w.warmEdgeTemperature = Rise(w.warmEdgeTemperature, -2.4f, n); } },
                new Condition { name = "darker", apply = (w, c, n) => w.sunlight = Fall(w.sunlight, n) },
                new Condition { name = "longer winter nights", apply = (w, c, n) => c.latitude = Toward(c.latitude, 90f, n) },
                Windier(),
            },
            [Barren] = new[]
            {
                new Condition { name = "fewer nutrients", apply = (w, c, n) => { w.mineralRichness = Fall(w.mineralRichness, n); w.nitrogenDeposition = Fall(w.nitrogenDeposition, n); } },
                new Condition { name = "less rain", apply = (w, c, n) => { w.minRainfall = Fall(w.minRainfall, n); w.maxRainfall = Fall(w.maxRainfall, n); } },
                Windier(),
            },
            [Depths] = new[]
            {
                new Condition { name = "deeper water", apply = (w, c, n) => { w.oceanFraction = Toward(w.oceanFraction, 1f, n); w.reliefMetres = Rise(w.reliefMetres, 0.6f, n); } },
                new Condition { name = "more flooding", apply = (w, c, n) => { w.tideRange = Rise(w.tideRange, 0.3f, n); w.floodplainWidth += n; } },
                new Condition { name = "more rain", apply = (w, c, n) => { w.minRainfall = Rise(w.minRainfall, 80f, n); w.maxRainfall = Rise(w.maxRainfall, 200f, n); } },
            },
            [Crags] = new[]
            {
                new Condition { name = "steeper", apply = (w, c, n) => { w.reliefMetres = Rise(w.reliefMetres, 0.6f, n); w.cliffs = Rise(w.cliffs, 0.05f, n); w.peaks = Rise(w.peaks, 0.05f, n); } },
                new Condition { name = "more caves", apply = (w, c, n) => w.caves = Rise(w.caves, 0.05f, n) },
                new Condition { name = "fewer nutrients", apply = (w, c, n) => w.mineralRichness = Fall(w.mineralRichness, n) },
                new Condition { name = "colder", apply = (w, c, n) => { w.coldEdgeTemperature = Rise(w.coldEdgeTemperature, -2.4f, n); w.warmEdgeTemperature = Rise(w.warmEdgeTemperature, -2.4f, n); } },
                Windier(),
            },
            [Salt] = new[]
            {
                // Salt flats form where hollows dry out: drier thresholds make more of them (salt feeds only sensing tissue).
                new Condition { name = "more sodium", apply = (w, c, n) => { w.aridRainfall = Rise(w.aridRainfall, 45f, n); w.hyperaridRainfall = Rise(w.hyperaridRainfall, 26f, n); } },
                new Condition { name = "fewer of every other nutrient", apply = (w, c, n) => { w.mineralRichness = Fall(w.mineralRichness, n); w.nitrogenDeposition = Fall(w.nitrogenDeposition, n); } },
                new Condition { name = "less rain", apply = (w, c, n) => { w.minRainfall = Fall(w.minRainfall, n); w.maxRainfall = Fall(w.maxRainfall, n); } },
                new Condition { name = "hotter", apply = (w, c, n) => { w.coldEdgeTemperature = Rise(w.coldEdgeTemperature, 2.4f, n); w.warmEdgeTemperature = Rise(w.warmEdgeTemperature, 2.4f, n); } },
                Windier(),
            },
        };

        /// <summary>A paradise for life: warm all over, wet, rich ground, gentle land. With water: sea, lakes and rivers; dry: no open water.</summary>
        public static WorldSettings Paradise(bool water)
        {
            var w = new WorldSettings
            {
                size = 128, cellSize = 1f, reliefMetres = 6f, featureSize = 40f,
                oceanFraction = water ? 0.2f : 0f, edgeFalloff = water ? 0.4f : 0f,
                cliffs = 0.05f, cliffHeight = 2f, canyons = 0.1f, canyonDepth = 2f, peaks = 0.1f, caves = 0.3f,
                mineralRichness = 1.5f, coldEdgeTemperature = 37f, warmEdgeTemperature = 37f, altitudeCooling = 0f, temperatureVariation = 0f, daySwing = 1f, seasonSwing = 1f,   /* designer 2026-12-14/15: paradise is 37 C, the core every body aims for, with very mild days and winters */
                minRainfall = 900f, maxRainfall = 2000f,
                riverFraction = water ? 0.03f : 0f, lakeMinDepth = water ? 0.004f : 100f, tideRange = water ? 1f : 0f,
                bareRockSlope = 45f, rootZoneDepth = 1.2f, nitrogenDeposition = 0.0003f, weatheringSpeed = 1.2f, sunlight = 1f,
            };
            return w;
        }

        /// <summary>The numbers of a biome where it stands now (a Paradise or level 0: the paradise it started as).</summary>
        public static WorldSettings SettingsAt(BiomeLevel lv, Climate climate)
        {
            string b = lv == null ? ParadiseWater : lv.Own ? lv.baseBiome : lv.biome;   // (a biome of the player's own: the paradise it started as)
            var w = Paradise(b != ParadiseDry);
            if (climate != null) climate.wind = BaseWind(b);
            if (Hardens(b) && Conditions.TryGetValue(b, out var conds))
                for (int i = 0; i < conds.Length && i < lv.steps.Length; i++)
                    if (lv.steps[i] > 0) conds[i].apply(w, climate, lv.steps[i]);
            if (lv != null)   // (designer 2026-12-14: every biome shifts, so every biome's kept changes apply)
                foreach (var s in lv.shifts) ApplyShift(w, climate, s);
            return w;
        }

        /// <summary>Step 210: one of the biome's conditions, at random, gets 10% harsher; returns its name.</summary>
        public static string Harden(BiomeLevel lv, System.Random rng)
        {
            var conds = Conditions[lv.biome];
            if (lv.steps.Length != conds.Length) Array.Resize(ref lv.steps, conds.Length);
            int i = rng.Next(conds.Length);
            lv.steps[i]++;
            lv.level++;
            return conds[i].name;
        }

        /// <summary>What each evolving biome is, for the biome list.</summary>
        public static string Blurb(string biome) => biome switch
        {
            Heat => "Starts as a paradise; when life there is steady it gets hotter and rockier, without end.",
            Cold => "Starts as a paradise with strong wind; when life there is steady it gets colder, darker, windier and its winter nights longer, without end.",
            Barren => "Starts as a paradise with strong wind; when life there is steady it gets fewer nutrients, less rain and more wind, without end.",
            Depths => "Starts as a paradise; when life there is steady its water gets deeper, it floods more and gets more rain, without end.",
            Crags => "Starts as a paradise with strong wind; when life there is steady it gets steeper, with more caves, fewer nutrients, colder and windier, without end.",
            Salt => "Starts as a paradise with strong wind; when life there is steady it gets saltier, poorer in every other nutrient, drier, hotter and windier, without end.",
            ParadiseWater => "A paradise for life with sea, lakes and rivers. It never changes.",
            ParadiseDry => "A paradise for life with no open water. It never changes.",
            Shifting => "Changes itself at random and keeps a change only if it leaves it the most biologically unique biome.",
            _ => "",
        };

        public static string Describe(BiomeLevel lv)
        {
            if (lv == null) return "";
            if (Hardens(lv.biome) && Conditions.TryGetValue(lv.biome, out var conds))
                return string.Join(", ", conds.Select((c, i) => i < lv.steps.Length && lv.steps[i] > 0 ? $"{c.name} ×{lv.steps[i]}" : null).Where(x => x != null));
            if (lv.biome == Shifting) return string.Join(", ", lv.shifts);
            return "";
        }

        // ---------------- Shifting (step 213c) ----------------

        /// <summary>The numbers Shifting may change, any of them by any amount.</summary>
        static readonly string[] ShiftFields =
        {
            "coldEdgeTemperature", "warmEdgeTemperature", "daySwing", "seasonSwing", "sunlight", "minRainfall", "maxRainfall", "mineralRichness", "nitrogenDeposition",
            "oceanFraction", "reliefMetres", "cliffs", "peaks", "caves", "riverFraction", "bareRockSlope", "rootZoneDepth", "aridRainfall",
            "tideRange", "weatheringSpeed", "oxygen", "carbonDioxide", "latitude",
        };

        /// <summary>A random change to the Shifting biome: one of its numbers set to a new value (temperatures moved by degrees, the rest scaled).</summary>
        /// <summary>Changes that shape nothing on ground built from blocks (no sea, rivers, cliffs or peaks there): not tried.</summary>
        static readonly string[] NotOnBlocks = { "riverFraction", "cliffs", "peaks" };   // (designer 2026-12-16: block ground has a sea by its ocean share)

        public static string RandomShift(BiomeLevel lv, System.Random rng, bool blocks = false)
        {
            var climate = new Climate();
            var now = SettingsAt(lv, climate);
            var fields = blocks ? Array.FindAll(ShiftFields, f => Array.IndexOf(NotOnBlocks, f) < 0) : ShiftFields;
            string field = fields[rng.Next(fields.Length)];
            float g = (float)(Math.Sqrt(-2.0 * Math.Log(1.0 - rng.NextDouble())) * Math.Cos(2.0 * Math.PI * rng.NextDouble()));
            float v;
            if (field == "latitude") v = Mathf.Clamp(climate.latitude + g * 15f, 0f, 89f);
            else
            {
                var fi = typeof(WorldSettings).GetField(field);
                float old = Convert.ToSingle(fi.GetValue(now));
                v = field.EndsWith("Temperature") ? old + g * 5f : Mathf.Max(0f, old * Mathf.Exp(g * 0.6f));
                if (field == "oceanFraction") v = Mathf.Clamp01(v);
            }
            string s = $"{field}={v.ToString("0.#####", CultureInfo.InvariantCulture)}";
            lv.shifts.Add(s);
            lv.level++;
            return s;
        }

        static void ApplyShift(WorldSettings w, Climate c, string s)
        {
            int eq = s.IndexOf('=');
            if (eq <= 0 || !float.TryParse(s.Substring(eq + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out float v)) return;
            string field = s.Substring(0, eq);
            if (field == "latitude") { c.latitude = v; return; }
            var fi = typeof(WorldSettings).GetField(field);
            if (fi == null) return;
            if (fi.FieldType == typeof(float)) fi.SetValue(w, v);
            else if (fi.FieldType == typeof(int)) fi.SetValue(w, Mathf.RoundToInt(v));
        }
    }
}
