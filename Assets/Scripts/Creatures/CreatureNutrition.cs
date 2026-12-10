using System.Collections.Generic;
using Evolution.Organism;
using UnityEngine;

namespace Evolution.Creatures
{
    /// <summary>The kind of tissue a mouth bites (how well its shape suits it): leaf-like, bark-like or flesh. (Fruit was removed in step 175.)</summary>
    public enum FoodKind { Leaves, Bark, Meat }

    public static class FoodKinds { public const int Count = 3; }

    /// <summary>
    /// A creature's nutrient needs. Energy (sunlight stored in food) works as before; oxygen comes free from the air.
    /// The other 9 nutrients are kept in body stores (a few weeks' worth; water a few days). Each day the tissues use
    /// what their traits need and food refills the stores. When a store runs dry the creature loses health every day it
    /// stays empty, and dies of malnutrition if it doesn't find that nutrient in time.
    /// Protein only exists in creatures, and only strong muscle needs it (2026-12-07): muscle stronger than plain muscle uses
    /// protein every day, more the stronger it is. It can't be built from nitrogen: the only way to get it is to eat another
    /// creature, and bodies with strong muscles hold the most. What eating a body gives is its nutrient profile
    /// (<see cref="MeatFood"/>), worked out from what its tissues are made of.
    /// </summary>
    public static class CreatureNutrition
    {
        public static readonly Nutrient[] Tracked =
        {
            Nutrient.Water, Nutrient.Protein, Nutrient.Nitrogen, Nutrient.Phosphorus, Nutrient.Potassium,
            Nutrient.Calcium, Nutrient.Iron, Nutrient.Sodium, Nutrient.Sulfur,
            Nutrient.Oxygen,   // step 171: last, so the brain's nine store inputs stay the same
        };
        public static int Count => Tracked.Length;
        /// <summary>Stores the brain sees one by one (oxygen has its own input).</summary>
        public const int StoreInputs = 9;
        public static readonly int OxygenIndex = System.Array.IndexOf(Tracked, Nutrient.Oxygen);
        public static readonly int WaterIndex = System.Array.IndexOf(Tracked, Nutrient.Water);
        public static readonly int ProteinIndex = System.Array.IndexOf(Tracked, Nutrient.Protein);
        public static readonly int NitrogenIndex = System.Array.IndexOf(Tracked, Nutrient.Nitrogen);
        static int[] _indexOf;
        /// <summary>Index of a nutrient in <see cref="Tracked"/> (-1 if not tracked), from a lookup table (no search).</summary>
        public static int IndexOf(Nutrient n)
        {
            if (_indexOf == null)
            {
                int max = 0;
                foreach (Nutrient v in System.Enum.GetValues(typeof(Nutrient))) max = System.Math.Max(max, (int)v);
                var t = new int[max + 1];
                for (int i = 0; i < t.Length; i++) t[i] = System.Array.IndexOf(Tracked, (Nutrient)i);
                _indexOf = t;
            }
            int k = (int)n;
            return k >= 0 && k < _indexOf.Length ? _indexOf[k] : -1;
        }

        /// <summary>Water released by burning 1 energy unit (~1 kg sugar gives 0.6 kg water).</summary>
        public const float MetabolicWaterPerEnergy = 0.6f;

        /// <summary>Share of a nutrient taken in with no uptake trait for it (water by osmosis, minerals slipping between cells).</summary>
        public static float Passive(Nutrient n) => n switch
        {
            Nutrient.Water => 0.5f,
            Nutrient.Potassium => 0.5f,
            Nutrient.Sodium => 0.4f,
            Nutrient.Nitrogen => 0.4f,
            Nutrient.Phosphorus => 0.3f,
            Nutrient.Sulfur => 0.3f,
            Nutrient.Calcium => 0.2f,
            Nutrient.Protein => 0.1f,
            Nutrient.Iron => 0.1f,
            _ => 0.2f,
        };

        // ---------------- Digestion (each part of the food by its own absorption) ----------------

        /// <summary>Energy in 1 kg of protein when it is burned for fuel.</summary>
        public const float ProteinEnergyPerKg = 4f;

        /// <summary>Share of a food's stored energy (sugar, starch, fibre) this gut gets out, from its energy (sunlight) absorption.
        /// A default gut (0.6) gets 0.6, as before.</summary>
        public static float CarbEfficiency(Tissue gut) => Mathf.Clamp01(0.3f + 0.5f * gut.GetAbsorption(Nutrient.Sunlight));

        /// <summary>
        /// Digests <paramref name="kg"/> of food: its stored energy by the gut's energy absorption (times how digestible the food
        /// is: bark is mostly fibre), its protein by the protein absorption (some of it burned for energy, the rest stored),
        /// and every other nutrient by its own absorption. Returns the energy gained.
        /// </summary>
        public static float Digest(Creature c, float[] food, float energyPerKg, float digestibility, float kg)
        {
            var f = c.form;
            float energy = kg * energyPerKg * digestibility * f.body.digestEfficiency;
            if (food != null)
            {
                float protein = kg * food[ProteinIndex] * f.absorption[ProteinIndex];
                // Protein beyond what the store can hold is burned for energy.
                if (c.stores != null && f.storeCapacity != null)
                {
                    float room = Mathf.Max(0f, f.storeCapacity[ProteinIndex] - c.stores[ProteinIndex]);
                    energy += Mathf.Max(0f, protein - room) * ProteinEnergyPerKg;
                }
                else energy += protein * ProteinEnergyPerKg;
            }
            return energy;
        }

        static readonly Dictionary<CreatureForm, float[]> MeatCache = new Dictionary<CreatureForm, float[]>();

        /// <summary>kg of each tracked nutrient in 1 kg of a creature's body (all three layers by mass): what eating its carcass gives.</summary>
        public static float[] MeatFood(CreatureForm form) { lock (MeatCache) return MeatFoodLocked(form); }   // tiles on several threads (step 207f)

        static float[] MeatFoodLocked(CreatureForm form)
        {
            if (MeatCache.TryGetValue(form, out var m)) return m;
            if (MeatCache.Count > 4000) MeatCache.Clear();
            var b = form.body;
            m = new float[Count];
            if (form.Exact && form.stats != null)
            {
                // Phase 19: its own tissues, by mass.
                var st = form.stats; var g = form.graph;
                float total = Mathf.Max(1e-6f, st.mass);
                for (int i = 0; i < Count; i++)
                {
                    float sum = 0f;
                    for (int t = 0; t < g.tissues.Count; t++) sum += st.layers[t].mass * g.tissues[t].GetComposition(Tracked[i]);
                    m[i] = sum / total;
                }
                MeatCache[form] = m;
                return m;
            }
            float mt = Mathf.Max(1e-4f, b.mass);
            for (int i = 0; i < Count; i++)
            {
                var n = Tracked[i];
                m[i] = b.LayerSum(l => l.stats.mass * l.tissue.GetComposition(n)) / mt;
            }
            MeatCache[form] = m;
            return m;
        }

        /// <summary>Stored energy per kg of a creature's body (what its carcass is worth as fuel).</summary>
        public static float MeatEnergyPerKg(CreatureForm form) => Mathf.Max(0.1f, form.body.cost / Mathf.Max(1e-4f, form.body.mass));

        /// <summary>
        /// 0..1: how well fed the creature is on its scarcest nutrient (water excluded). Stores below
        /// <paramref name="comfortFill"/> of capacity scale it down: a creature missing protein or calcium heals and grows slower.
        /// </summary>
        public static float DietFactor(Creature c, float comfortFill)
        {
            if (c.stores == null || c.form.storeCapacity == null || comfortFill <= 0f) return 1f;
            float worst = 1f;
            for (int i = 0; i < Count; i++)
            {
                if (i == WaterIndex || i == OxygenIndex || c.form.dailyNeeds[i] <= 0f) continue;
                worst = Mathf.Min(worst, Mathf.Clamp01(c.stores[i] / c.form.storeCapacity[i] / comfortFill));
            }
            return worst;
        }

        /// <summary>Fraction of a nutrient in food that this gut takes in.</summary>
        public static float Efficiency(Tissue gut, Nutrient n)
        {
            float p = Passive(n);
            float r = gut.GetAbsorption(n), rf = Tissue.ReferenceAbsorption(n);
            return p + (1f - p) * (r / (r + rf));
        }

        /// <summary>kg per day of each tracked nutrient the whole body uses.</summary>
        public static float[] DailyNeeds(CreatureBody b)
        {
            var d = new float[Count];
            for (int i = 0; i < Count; i++)
            {
                var n = Tracked[i];
                // Oxygen: every tissue burns it in proportion to its upkeep (step 171).
                d[i] = n == Nutrient.Oxygen ? b.energyUpkeep * Sim.SimWorld.OxygenPerEnergy : b.LayerSum(l => l.stats.mass * l.tissue.GetMaintenance(n));
            }
            return d;
        }

        public static float[] Efficiencies(Tissue gut)
        {
            var e = new float[Count];
            for (int i = 0; i < Count; i++) e[i] = Efficiency(gut, Tracked[i]);
            return e;
        }

        /// <summary>How much of each nutrient the body can hold: <paramref name="reserveDays"/> of need (water: <paramref name="waterDays"/>).</summary>
        public static float[] Capacities(float[] daily, float reserveDays, float waterDays, float breathDays = 0.01f)
        {
            var c = new float[Count];
            for (int i = 0; i < Count; i++) c[i] = Mathf.Max(1e-9f, daily[i] * (i == WaterIndex ? waterDays : i == OxygenIndex ? breathDays : reserveDays));
            return c;
        }

        static readonly Dictionary<Tissue, float[]> FoodCache = new Dictionary<Tissue, float[]>();

        /// <summary>kg of each tracked nutrient in 1 kg of this tissue (its composition; cached, tree tissues don't change once built).</summary>
        public static float[] Food(Tissue t) { lock (FoodCache) return FoodLocked(t); }

        static float[] FoodLocked(Tissue t)
        {
            if (t == null) return null;
            if (FoodCache.TryGetValue(t, out var f)) return f;
            if (FoodCache.Count > 4000) FoodCache.Clear();
            f = new float[Count];
            for (int i = 0; i < Count; i++) f[i] = t.GetComposition(Tracked[i]);
            FoodCache[t] = f;
            return f;
        }

        /// <summary>
        /// How useful 1 kg of a food is right now: days of each nutrient it supplies, weighted by how empty that store is
        /// (capped so one plentiful nutrient can't dominate), plus its energy weighted by hunger.
        /// </summary>
        public static float Value(Creature c, float[] food, float energyPerKg)
        {
            var form = c.form;
            float v = 0f;
            if (food != null && c.stores != null && form.storeCapacity != null)
                for (int i = 0; i < Count; i++)
                {
                    float daily = form.dailyNeeds[i];
                    if (daily <= 0f) continue;
                    float empty = 1f - Mathf.Clamp01(c.stores[i] / form.storeCapacity[i]);
                    float days = food[i] * form.absorption[i] / daily;
                    v += empty * empty * Mathf.Min(days, 3f);
                }
            float hunger = 1f - Mathf.Clamp01(c.energy / Mathf.Max(1f, form.body.cost * 2f));
            v += (0.3f + hunger) * Mathf.Min(3f, energyPerKg * form.body.digestEfficiency / Mathf.Max(1e-3f, form.body.energyUpkeep));
            return v;
        }
    }
}
