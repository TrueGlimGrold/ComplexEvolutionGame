using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Evolution.Creatures
{
    /// <summary>
    /// The eight universal activities (roadmap step 159). None of them names a kind of target: each is aimed at any body,
    /// carcass, water or place, and what it does depends only on the target's numbers (see <see cref="TargetView"/>).
    /// </summary>
    public enum CreatureActivity { Approach, Avoid, Eat, Attack, Reproduce, Rest, WarmUp, CoolDown, Dormant }   // Dormant: step 213b (designer, 2026-12-09)

    /// <summary>
    /// A small evolvable neural network, part of a creature form's DNA (roadmap step 161). For every candidate target the
    /// senses picked up, it reads the creature's own state (energy, each nutrient store, oxygen, warmth, health, age,
    /// readiness to reproduce) plus the target's numbers (distance, closing, size, relatedness, food value, danger, alive,
    /// moving, anchored, temperature, light, shelter, oxygen) and gives a score to each activity aimed at that target: one
    /// pass per target scores every (activity, target) pair with it. The best pair the body can do wins.
    /// Structure: every input connects straight to every activity, plus an optional hidden layer (tanh) for combinations
    /// ("avoid it only if it is dangerous AND coming closer"). Every neuron and connection costs energy each day.
    /// </summary>
    public class CreatureBrain
    {
        /// <summary>Layout version of the brain genes (2 = Phase 16 activity brain; 1 was the old mode brain).</summary>
        public const int Version = 5;   // 5 (2026-12-15): adds "time since it last ate" at the end (older brains start it unconnected); 3 (2026-12-07): adds "target's line remembered" after the bias; version 2 genes are converted; 4 (2026-12-09): adds the Dormant activity (older brains get a low bias for it)

        public static readonly string[] InputNames =
        {
            "energy", "water store", "protein store", "nitrogen store", "phosphorus store", "potassium store", "calcium store",
            "iron store", "sodium store", "sulfur store", "oxygen", "warmth", "health", "age", "ready to reproduce",
            "target distance", "target coming closer", "target size", "target same species", "target kin", "target food value",
            "target danger", "target attack reaches me", "target alive", "target moving", "target anchored",
            "target warmer", "target light", "target shelter", "target oxygen", "bias",
            "target's line remembered", "time since it last ate"
        };
        public const int Inputs = 33;            // including the constant bias input
        /// <summary>Inputs in the version 3-4 layout (before "time since it last ate"), for reading old genes.</summary>
        public const int InputsV4 = 32;
        /// <summary>Inputs in the version 2 layout (everything up to and including the bias), for reading old genes.</summary>
        public const int InputsV2 = 31;
        public static readonly int Outputs = System.Enum.GetValues(typeof(CreatureActivity)).Length;

        // Own state
        public const int Energy = 0, StoreFirst = 1, Oxygen = 10, Warmth = 11, Health = 12, Age = 13, Ready = 14;
        // The target's numbers (step 160)
        public const int Distance = 15, Closing = 16, Size = 17, SameSpecies = 18, Kin = 19, Food = 20, Danger = 21, Reaches = 22,
                         Alive = 23, Moving = 24, Anchored = 25, Warmer = 26, Light = 27, Shelter = 28, TargetOxygen = 29, Bias = 30,
                         /// <summary>How strongly its line remembers the target's line (2026-12-07; see CreaturePopulation.Memory).</summary>
                         Remembered = 31,
                         /// <summary>Designer 2026-12-15: how long since it last ate (0: just now, 1: ten days or more). Free, like the memory input; evolution decides what to do with it.</summary>
                         SinceAte = 32;
        public const int SelfInputs = 15;

        public float[] direct;                   // Outputs x Inputs
        public List<float[]> hiddenIn = new List<float[]>();    // per hidden neuron: Inputs weights
        public List<float[]> hiddenOut = new List<float[]>();   // per hidden neuron: Outputs weights

        public int Hidden => hiddenIn.Count;
        /// <summary>Connections that cost energy. The "target's line remembered" input (2026-12-07) is free: reading a memory costs nothing extra,
        /// so adding it didn't make every brain dearer. Likewise the Dormant output (step 213b) is free.</summary>
        public int Connections => PaidOutputs * InputsV2 + Hidden * (InputsV2 + PaidOutputs);
        /// <summary>Outputs that cost energy: the eight activities before dormancy (when it cost energy, every brain was dearer and the bodies that eat fell far on five of six quick checks).</summary>
        public const int PaidOutputs = 8;

        /// <summary>Energy per day to keep this brain alive.</summary>
        public float EnergyPerDay(float perNeuron, float perConnection) => (Hidden + PaidOutputs) * perNeuron + Connections * perConnection;

        public float W(CreatureActivity o, int i) => direct[(int)o * Inputs + i];
        void SetW(CreatureActivity o, int i, float v) => direct[(int)o * Inputs + i] = v;

        /// <summary>
        /// The founders' instincts, written only in terms of the target's numbers: eat what has food value for me, is close and
        /// not dangerous (things that move away, or are alive and not rooted, are harder to eat; not my own kind); move away from what is dangerous and coming closer; rest when
        /// hurt and fed; reproduce when ready; warm up or cool down near the limits; otherwise wander to a place. Attacking is a
        /// rare idea. Further hidden neurons come by mutation.
        /// </summary>
        public static CreatureBrain Founder(System.Random rng)
        {
            var b = new CreatureBrain { direct = new float[Outputs * Inputs] };
            b.SetW(CreatureActivity.Approach, Bias, -1f);   // wandering is what it does when nothing else is worth doing
            // Step 171: out of breath, it heads for somewhere it can breathe (net 0 when breathing freely in the open air).
            b.SetW(CreatureActivity.Approach, Oxygen, -3f);
            b.SetW(CreatureActivity.Approach, TargetOxygen, 2f);
            b.SetW(CreatureActivity.Approach, Alive, -0.6f);

            b.SetW(CreatureActivity.Avoid, Danger, 2f);
            b.SetW(CreatureActivity.Avoid, Closing, 1f);
            b.SetW(CreatureActivity.Avoid, Bias, -1.5f);

            b.SetW(CreatureActivity.Eat, Food, 4f);
            b.SetW(CreatureActivity.Eat, Distance, -4f);     // (distance is travel time: 1 day 0.15, 10 days 0.52)
            b.SetW(CreatureActivity.Eat, Danger, -4f);
            b.SetW(CreatureActivity.Eat, Moving, -1.5f);
            b.SetW(CreatureActivity.Eat, Alive, -1.5f);      // biting something alive is a fight it may lose...
            b.SetW(CreatureActivity.Eat, Anchored, 1.5f);    // ...unless it is rooted and can't bite back or run
            b.SetW(CreatureActivity.Eat, Kin, -3f);          // and not its own kind
            b.SetW(CreatureActivity.Eat, Energy, -4f);       // the hungrier, the more it wants to eat
            b.SetW(CreatureActivity.Eat, StoreFirst, -2.5f);  // and the thirstier (water store)
            b.SetW(CreatureActivity.Eat, Bias, 4.5f);

            b.SetW(CreatureActivity.Attack, Food, 1f);
            b.SetW(CreatureActivity.Attack, Danger, -3f);
            b.SetW(CreatureActivity.Attack, StoreFirst + 1, -1f);   // protein store
            b.SetW(CreatureActivity.Attack, Energy, -0.5f);
            b.SetW(CreatureActivity.Attack, Kin, -3f);
            b.SetW(CreatureActivity.Attack, Bias, -1.5f);

            b.SetW(CreatureActivity.Reproduce, Ready, 8f);
            b.SetW(CreatureActivity.Reproduce, Bias, -2f);

            b.SetW(CreatureActivity.Rest, Health, -2.5f);
            b.SetW(CreatureActivity.Rest, Energy, 3f);
            b.SetW(CreatureActivity.Rest, StoreFirst, 2f);           // water store
            b.SetW(CreatureActivity.Rest, Bias, -2f);        // full and unhurt: rest rather than wander
            b.SetW(CreatureActivity.Dormant, Bias, -4f);     // step 213b: an option it starts out rarely taking (evolution may change that)

            b.SetW(CreatureActivity.WarmUp, Warmth, -6f);
            b.SetW(CreatureActivity.WarmUp, Warmer, 3f);
            b.SetW(CreatureActivity.WarmUp, Bias, 0.5f);
            b.SetW(CreatureActivity.CoolDown, Warmth, 12f);
            b.SetW(CreatureActivity.CoolDown, Warmer, -3f);
            b.SetW(CreatureActivity.CoolDown, Bias, -11f);

            // "Dangerous AND coming closer": run.
            var wi = new float[Inputs]; wi[Danger] = 3f; wi[Closing] = 3f; wi[Bias] = -4f;
            var wo = new float[Outputs]; wo[(int)CreatureActivity.Avoid] = 4f;
            b.hiddenIn.Add(wi); b.hiddenOut.Add(wo);

            // (No random neurons at the start: with 31 inputs each would cost 39 connections a day. Mutation adds them.)
            return b;
        }

        public CreatureBrain Clone()
        {
            var c = new CreatureBrain { direct = (float[])direct.Clone() };
            foreach (var w in hiddenIn) c.hiddenIn.Add((float[])w.Clone());
            foreach (var w in hiddenOut) c.hiddenOut.Add((float[])w.Clone());
            return c;
        }

        /// <summary>Scores every activity aimed at the target described in <paramref name="input"/> (higher = more wanted).</summary>
        public void Think(float[] input, float[] output)
        {
            for (int o = 0; o < Outputs; o++)
            {
                float s = 0f;
                int row = o * Inputs;
                for (int i = 0; i < Inputs; i++) s += direct[row + i] * input[i];
                output[o] = s;
            }
            for (int h = 0; h < hiddenIn.Count; h++)
            {
                var wi = hiddenIn[h];
                float a = 0f;
                for (int i = 0; i < Inputs; i++) a += wi[i] * input[i];
                a = (float)System.Math.Tanh(a);
                var wo = hiddenOut[h];
                for (int o = 0; o < Outputs; o++) output[o] += wo[o] * a;
            }
        }

        /// <summary>A new hidden neuron with random inputs but (almost) silent outputs, so it doesn't break behaviour at once.</summary>
        void AddNeuron(System.Random rng, float outScale)
        {
            var wi = new float[Inputs];
            for (int i = 0; i < Inputs; i++) wi[i] = Gauss(rng) * 0.7f;
            var wo = new float[Outputs];
            for (int o = 0; o < Outputs; o++) wo[o] = Gauss(rng) * outScale;
            hiddenIn.Add(wi);
            hiddenOut.Add(wo);
        }

        /// <summary>Nudges ~20% of the weights; with <paramref name="neuronChance"/> also adds or removes a hidden neuron. Returns what changed.</summary>
        public string Mutate(System.Random rng, float strength, float neuronChance, int maxHidden)
        {
            int changed = 0;
            void Nudge(float[] w)
            {
                for (int i = 0; i < w.Length; i++)
                    if (rng.NextDouble() < 0.2) { w[i] += Gauss(rng) * strength; changed++; }
            }
            Nudge(direct);
            foreach (var w in hiddenIn) Nudge(w);
            foreach (var w in hiddenOut) Nudge(w);

            string structure = "";
            if (rng.NextDouble() < neuronChance)
            {
                bool add = Hidden == 0 || (Hidden < maxHidden && rng.NextDouble() < 0.6);
                if (add) { AddNeuron(rng, 0.05f); structure = $", +1 neuron ({Hidden})"; }
                else
                {
                    int h = rng.Next(Hidden);
                    hiddenIn.RemoveAt(h); hiddenOut.RemoveAt(h);
                    structure = $", -1 neuron ({Hidden})";
                }
            }
            return $"brain: {changed} weights changed{structure}";
        }

        /// <summary>The two strongest positive direct inputs per activity, for the HUD ("Eat <- target food value, ...").</summary>
        public string Describe()
        {
            var sb = new StringBuilder();
            var names = System.Enum.GetNames(typeof(CreatureActivity));
            for (int o = 0; o < Outputs; o++)
            {
                var a = (CreatureActivity)o;
                int best = -1, second = -1;
                for (int i = 0; i < Inputs; i++)
                {
                    if (i == Bias) continue;
                    float w = W(a, i);
                    if (best < 0 || w > W(a, best)) { second = best; best = i; }
                    else if (second < 0 || w > W(a, second)) second = i;
                }
                if (sb.Length > 0) sb.Append("; ");
                sb.Append(names[o]).Append(" <- ");
                if (best >= 0 && W(a, best) > 0.05f) sb.Append(InputNames[best]);
                if (second >= 0 && W(a, second) > 0.05f) sb.Append(", ").Append(InputNames[second]);
            }
            return sb.ToString();
        }

        public static float Gauss(System.Random rng)
        {
            double u1 = 1.0 - rng.NextDouble(), u2 = rng.NextDouble();
            return (float)(System.Math.Sqrt(-2.0 * System.Math.Log(u1)) * System.Math.Cos(2.0 * System.Math.PI * u2));
        }
    }

    /// <summary>A brain as genes ("brain.*"), shared by the body genome and the old creature genome.</summary>
    public static class BrainGenes
    {
        /// <summary>The founders' brain seed: every founder starts from the same instincts.</summary>
        public const int FounderSeed = 1234;

        public static void Put(Organism.Genes g, CreatureBrain brain)
        {
            if (brain != null)
            {
                g.Put("brain.v", CreatureBrain.Version);
                g.Put("brain.hidden", brain.Hidden);
                for (int k = 0; k < brain.direct.Length; k++) g.Put($"brain.d.{k}", brain.direct[k]);
                for (int h = 0; h < brain.Hidden; h++)
                {
                    var wi = brain.hiddenIn[h];
                    for (int i = 0; i < wi.Length; i++) g.Put($"brain.h.{h}.in.{i}", wi[i]);
                    var wo = brain.hiddenOut[h];
                    for (int o = 0; o < wo.Length; o++) g.Put($"brain.h.{h}.out.{o}", wo[o]);
                }
            }
        }

        public static CreatureBrain Get(Organism.Genes g)
        {
            // No brain genes, or genes of the old mode brain (before Phase 16): the founders' instincts.
            int v = g.I("brain.v", 1);
            if (!g.Has("brain.hidden") || v < 2 || v > CreatureBrain.Version) return CreatureBrain.Founder(new System.Random(FounderSeed));
            // Version 2 (before 2026-12-07) had one input fewer: its rows are read with the old width, and the new input starts at 0.
            int stride = v == 2 ? CreatureBrain.InputsV2 : v <= 4 ? CreatureBrain.InputsV4 : CreatureBrain.Inputs;
            var b = new CreatureBrain { direct = new float[CreatureBrain.Outputs * CreatureBrain.Inputs] };
            for (int o = 0; o < CreatureBrain.Outputs; o++)
                for (int i = 0; i < stride; i++) b.direct[o * CreatureBrain.Inputs + i] = g.F($"brain.d.{o * stride + i}", 0f);
            if (v < 4) b.direct[(int)CreatureActivity.Dormant * CreatureBrain.Inputs + CreatureBrain.Bias] = -4f;   // before step 213b: dormancy starts as a rare option
            int hidden = g.I("brain.hidden", 0);
            for (int h = 0; h < hidden; h++)
            {
                var wi = new float[CreatureBrain.Inputs];
                for (int i = 0; i < stride; i++) wi[i] = g.F($"brain.h.{h}.in.{i}", 0f);
                var wo = new float[CreatureBrain.Outputs];
                for (int o = 0; o < wo.Length; o++) wo[o] = g.F($"brain.h.{h}.out.{o}", 0f);
                b.hiddenIn.Add(wi);
                b.hiddenOut.Add(wo);
            }
            return b;
        }
    }
}
