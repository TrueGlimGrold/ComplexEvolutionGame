using System;
using UnityEngine;

namespace Evolution.World
{
    /// <summary>
    /// Everything that shapes a generated world. The defaults are ordinary, Earth-like values; the slider ranges go far
    /// past them so extreme biomes (boiling deserts, frozen oceans, volcano fields, mineral-starved plains) can be made.
    /// Saved per biome (see <see cref="Biome"/>). Fields with a [Range] automatically get a slider in the in-game editor.
    /// </summary>
    [Serializable]
    public class WorldSettings
    {
        [Header("Size")]
        [Tooltip("Side length of the square world, in cells.")]
        [Range(32, 512)] public int size = 128;
        [Tooltip("Width of one cell in metres.")]
        [Range(0.25f, 10f)] public float cellSize = 1f;
        [Tooltip("Height of the highest peak above the deepest sea floor, in metres.")]
        [Range(0.5f, 200f)] public float reliefMetres = 16f;
        /// <summary>Designer 2026-12-16: the side (m) of the biome's own map, that its relief is the hills of (not saved; set when it is
        /// sized to a simulation's grid). Ground of another size has hills in proportion.</summary>
        [System.NonSerialized] public float reliefSide;
        /// <summary>Designer 2026-12-14: the ground is built bottom-up from 1 mm blocks of the biome's substances (<see cref="BlockBiome"/>), and
        /// its climate (temperature, rain) is the same everywhere. Off: the landscape generator's ground and climate.</summary>
        public bool blockGround;
        /// <summary>Designer 2026-12-15: a chunk of the scale ladder stands on one variety of one scale of the blocks (level 0: 1 mm, by twos);
        /// -1: the biome's whole ground, read down from its biggest block.</summary>
        public int blockLevel = -1, blockVariety;
        /// <summary>Designer 2026-12-15: how far the air swings between day and night, and between summer and winter (C); -1: the
        /// simulation's own. Paradise starts very mild; a biome changing (shifting) is what makes them harsher.</summary>
        public float daySwing = -1f, seasonSwing = -1f;

        [Header("Terrain")]
        [Tooltip("Typical width of hills and valleys, in cells.")]
        [Range(4, 400)] public float featureSize = 48f;
        [Range(1, 8)] public int octaves = 5;
        [Tooltip("How much detail the small octaves add.")]
        [Range(0.1f, 0.9f)] public float roughness = 0.5f;
        [Tooltip("Twists the terrain so it looks less like plain noise.")]
        [Range(0f, 2f)] public float warp = 0.35f;
        [Tooltip("Share of sharp mountain ridges in the terrain.")]
        [Range(0f, 3f)] public float ridges = 0.35f;
        [Tooltip("Fraction of the cells that lie under the sea.")]
        [Range(0f, 0.95f)] public float oceanFraction = 0.22f;
        [Tooltip("Lowers the map edges so the land is surrounded by sea (0 = no effect).")]
        [Range(0f, 2f)] public float edgeFalloff = 0.6f;

        [Header("Cliffs and mountains (roadmap step 166)")]
        [Tooltip("Share of the land cut into terraces: flat ledges with faces steeper than 60° between them (0 = none).")]
        [Range(0f, 1f)] public float cliffs = 0.2f;
        [Tooltip("Height of each terrace step, metres. Over one cell this is the cliff face.")]
        [Range(0.5f, 40f)] public float cliffHeight = 4f;
        [Tooltip("How many canyons cut the land (0 = none): winding, flat-floored, with steep walls.")]
        [Range(0f, 1f)] public float canyons = 0.3f;
        [Tooltip("Depth of the canyons, metres.")]
        [Range(0f, 80f)] public float canyonDepth = 6f;
        [Tooltip("How much the highest ground rises into sharp peaks (0 = rounded tops).")]
        [Range(0f, 2f)] public float peaks = 0.4f;

        [Header("Caves (roadmap step 167; kinds of cave 2026-12-07)")]
        [Tooltip("Cave chance: how likely each place where a cave system could be is to have one, 0 (never) to 1 (always). The kind of each cave is picked at random from the cave kinds, whatever the biome.")]
        [Range(0f, 1f)] public float caves = 0.4f;
        [Tooltip("Designed biomes: the cave chance of worlds made from it, 0 (never) to 1 (always). Below 0 = worked out from the caves carved in the design.")]
        [Range(-1f, 1f)] public float caveLikelihood = -1f;

        [Header("Geology")]
        [Tooltip("Number of rock provinces (regions with one kind of bedrock).")]
        [Range(1, 60)] public int provinces = 9;
        [Tooltip("How common each bedrock is, relative to the others (0 = never).")]
        [Range(0f, 10f)] public float graniteShare = 2.8f;
        [Range(0f, 10f)] public float basaltShare = 1.8f;
        [Range(0f, 10f)] public float sandstoneShare = 2f;
        [Range(0f, 10f)] public float shaleShare = 1.7f;
        [Range(0f, 10f)] public float limestoneShare = 1.7f;
        [Tooltip("Chance that a shale or limestone province holds phosphate-rich phosphorite pockets.")]
        [Range(0f, 1f)] public float phosphoriteChance = 0.4f;
        [Tooltip("Fewest and most volcanoes. They pile up basalt and cover their surroundings in ash.")]
        [Range(0, 40)] public int minVolcanoes = 0;
        [Range(0, 40)] public int maxVolcanoes = 3;
        [Tooltip("Volcano radius in cells.")]
        [Range(1f, 60f)] public float volcanoRadius = 7f;
        [Tooltip("Multiplies the element content of every rock and sediment (0.1 = mineral-starved, 5 = very rich).")]
        [Range(0.05f, 10f)] public float mineralRichness = 1f;

        [Header("Climate")]
        [Tooltip("Mean yearly temperature at sea level along the cold edge (z = 0) of the map, C.")]
        [Range(-80f, 80f)] public float coldEdgeTemperature = -2f;
        [Tooltip("Mean yearly temperature at sea level along the warm edge (z = max) of the map, C.")]
        [Range(-80f, 80f)] public float warmEdgeTemperature = 26f;
        [Tooltip("How much colder the highest peak is than the coast, C.")]
        [Range(0f, 80f)] public float altitudeCooling = 16f;
        [Tooltip("Random warm and cold patches, +- C.")]
        [Range(0f, 30f)] public float temperatureVariation = 3f;
        [Tooltip("Rainfall in the driest places, mm per year.")]
        [Range(0f, 12000f)] public float minRainfall = 150f;
        [Tooltip("Rainfall in the wettest places, mm per year.")]
        [Range(0f, 12000f)] public float maxRainfall = 2400f;
        [Tooltip("How strongly mountains catch the rain on the windward side and leave a dry shadow behind them.")]
        [Range(0f, 5f)] public float rainShadow = 1f;

        [Header("Water")]
        [Tooltip("Fraction of the land cells that become river channels (the ones collecting the most water).")]
        [Range(0f, 0.3f)] public float riverFraction = 0.025f;
        [Tooltip("Hollows deeper than this (fraction of the relief) fill with a lake, or a salt flat when it's dry.")]
        [Range(0.0005f, 0.1f)] public float lakeMinDepth = 0.004f;
        [Tooltip("Metres between low and high tide on the sea shore (roadmap step 168).")]
        [Range(0f, 10f)] public float tideRange = 1.5f;
        [Tooltip("Below this rainfall (mm/year) hollows dry out into salt flats instead of lakes.")]
        [Range(0f, 3000f)] public float aridRainfall = 450f;
        [Tooltip("Below this rainfall (mm/year), warm flat ground collects nitrate crusts (like the Atacama desert).")]
        [Range(0f, 2000f)] public float hyperaridRainfall = 260f;
        [Tooltip("Ground colder than this (mean yearly C) is covered in ice.")]
        [Range(-60f, 20f)] public float iceTemperature = -3f;

        [Header("Surface")]
        [Tooltip("Slopes steeper than this (degrees) are bare rock: nothing loose stays on them.")]
        [Range(5f, 89f)] public float bareRockSlope = 38f;
        [Tooltip("Width of the river flood plains, in cells.")]
        [Range(0, 20)] public int floodplainWidth = 2;

        [Header("Nutrients")]
        [Tooltip("How deep roots reach, metres. Nutrients are counted over this depth.")]
        [Range(0.05f, 10f)] public float rootZoneDepth = 1f;
        [Tooltip("Nitrogen fixed from the air by lightning and brought down by rain, kg per m^2 per year at 1000 mm of rain. " +
                 "With no life to fix nitrogen, this and rare nitrate deposits are the only nitrogen sources.")]
        [Range(0f, 0.01f)] public float nitrogenDeposition = 0.0002f;
        [Tooltip("Weathering of loose rubble compared to solid rock (broken rock has far more surface).")]
        [Range(1f, 50f)] public float rubbleWeatheringBoost = 5f;
        [Tooltip("Multiplies how fast all rock weathers (releases nutrients).")]
        [Range(0.01f, 20f)] public float weatheringSpeed = 1f;

        [Header("Sky and air (designer tools)")]
        [Tooltip("Sunlight reaching the biome, times ordinary (1).")]
        [Range(0f, 3f)] public float sunlight = 1f;
        [Tooltip("Oxygen in the air, times ordinary (1). Below about 0.5 plain skin can't breathe enough.")]
        [Range(0f, 3f)] public float oxygen = 1f;
        [Tooltip("Carbon dioxide in the air, times ordinary (1). More lets light-catching tissue make more; less, less.")]
        [Range(0f, 5f)] public float carbonDioxide = 1f;
        [Tooltip("Degrees added at midnight, on top of the day/night swing.")]
        [Range(-30f, 30f)] public float nightTemperature = 0f;
        [Tooltip("Degrees added at dawn (about 6:30).")]
        [Range(-30f, 30f)] public float morningTemperature = 0f;
        [Tooltip("Degrees added in the afternoon (about 14:30).")]
        [Range(-30f, 30f)] public float afternoonTemperature = 0f;
        [Tooltip("Degrees added in the evening (about 20:00).")]
        [Range(-30f, 30f)] public float eveningTemperature = 0f;

        /// <summary>A designed biome's makeup (set when it is loaded; not part of these settings' own JSON).</summary>
        [NonSerialized] public BiomeMakeup makeup;
        /// <summary>Cell types made in the World Editor that this biome uses (set when it is loaded).</summary>
        [NonSerialized] public System.Collections.Generic.List<CellTypeDef> customTypes;

        /// <summary>Degrees added at this time of day (0..1 from midnight), between the four designed times.</summary>
        public float DayOffset(float t)
        {
            if (nightTemperature == 0f && morningTemperature == 0f && afternoonTemperature == 0f && eveningTemperature == 0f) return 0f;
            float[] at = { 0f, 0.27f, 0.6f, 0.83f, 1f };
            float[] v = { nightTemperature, morningTemperature, afternoonTemperature, eveningTemperature, nightTemperature };
            t = Mathf.Repeat(t, 1f);
            for (int i = 0; i < 4; i++)
                if (t <= at[i + 1]) return Mathf.Lerp(v[i], v[i + 1], (t - at[i]) / (at[i + 1] - at[i]));
            return nightTemperature;
        }

        /// <summary>Fixes contradictory slider pairs (min above max) without changing anything else.</summary>
        public void Sanitize()
        {
            if (maxVolcanoes < minVolcanoes) maxVolcanoes = minVolcanoes;
            if (maxRainfall < minRainfall) maxRainfall = minRainfall;
            if (hyperaridRainfall > aridRainfall) hyperaridRainfall = aridRainfall;
        }

        public WorldSettings Clone() => (WorldSettings)MemberwiseClone();
    }
}
