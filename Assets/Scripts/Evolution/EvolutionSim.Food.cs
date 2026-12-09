using System.Collections.Generic;
using Evolution.Creatures;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>A dead creature lying where it died: meat for whoever finds it, until it rots into the ground.</summary>
    public class Carcass
    {
        public int id;
        public Vector2 pos;
        public float kg, startKg, age;
        public CreatureForm form;
        /// <summary>Who killed it (null: it died of something else). Eating someone else's kill, or a natural death, is scavenging.</summary>
        public Creature killer;
        /// <summary>Real kg of each <see cref="TreeSoil.Nutrients"/> it returns to the ground when fully rotted.</summary>
        public float[] soilKg;
        /// <summary>Rotted away (no longer in the list).</summary>
        public bool gone;
        /// <summary>Step 172: lying on a cave floor at this height (NaN: on the open ground).</summary>
        public float caveY = float.NaN;
        public bool inCave => !float.IsNaN(caveY);
    }

    public partial class EvolutionSim
    {
        public readonly List<Carcass> carcasses = new List<Carcass>();
        int _nextFoodId;

        /// <summary>A creature died: it stays as a carcass (or rots straight away with carcasses off).</summary>
        public Carcass CreatureDied(Creature c, float[] soilKg)
        {
            if (!settings.carcasses)
            {
                DecomposeAt(c.pos, soilKg, c.form.plan.length);
                return null;
            }
            // A baby leaves a small carcass. What was in the ground stays there and rots into it: only the part above it can be eaten,
            // dead or alive (killing a body gives no more to eat than grazing it would).
            float buried = Mathf.Min(c.growth, c.form.stats?.buriedShare ?? 0f);
            float mass = c.form.body.mass * (c.growth - buried);
            if (buried > 0f && soilKg != null)
            {
                float share = buried / Mathf.Max(1e-6f, c.growth);
                var under = new float[soilKg.Length];
                for (int k = 0; k < soilKg.Length; k++) { under[k] = soilKg[k] * share; soilKg[k] -= under[k]; }
                DecomposeAt(c.pos, under, Mathf.Max(0.5f, c.form.rootSpread));
            }
            if (mass <= 1e-4f) { if (soilKg != null) DecomposeAt(c.pos, soilKg, c.form.plan.length); return null; }
            var carcass = new Carcass { id = _nextFoodId++, pos = c.pos, kg = mass, startKg = mass, form = c.form, soilKg = soilKg, killer = c.killedBy, caveY = c.caveY };
            carcasses.Add(carcass);
            FoodChanged();
            return carcass;
        }

        /// <summary>Carcasses shrink as they rot into the ground.</summary>
        void AgeFood(float dt)
        {
            for (int i = carcasses.Count - 1; i >= 0; i--)
            {
                var c = carcasses[i];
                c.age += dt;
                // It rots steadily: each day another slice of the original body goes into the ground.
                float rot = Mathf.Min(c.kg, c.startKg * dt / Mathf.Max(1f, settings.carcassDays));
                if (c.age >= settings.carcassDays) rot = c.kg;
                if (rot > 0f && c.soilKg != null)
                {
                    float frac = rot / Mathf.Max(1e-4f, c.startKg);
                    var part = new float[c.soilKg.Length];
                    for (int k = 0; k < part.Length; k++) part[k] = c.soilKg[k] * frac;
                    DecomposeAt(c.pos, part, c.form.plan.length);
                }
                c.kg -= rot;
                if (c.kg <= 1e-4f) { c.gone = true; carcasses.RemoveAt(i); FoodChanged(); }
            }
        }
    }
}
