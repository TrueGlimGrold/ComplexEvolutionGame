using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using Evolution.Organism;
using Evolution.Tree;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// Everything heritable about a tree: its shape genome plus its three tissues. Plain data (no Unity objects):
    /// <see cref="Code"/> turns it into a compact <see cref="TreeSeedGenome"/> and back.
    /// </summary>
    public class TreeDNA
    {
        public TreeGenome genome;
        public Tissue roots, bark, leaves;
        /// <summary>Which genome base (starting tree) this DNA descends from.</summary>
        public int baseSeed;

        public Tissue Get(TreeLayer layer) =>
            layer == TreeLayer.Roots ? roots : layer == TreeLayer.Bark ? bark : leaves;

        /// <summary>DNA from plain parts (copied). With <paramref name="register"/> the parts become a genome base.</summary>
        public static TreeDNA From(TreeGenome g, Tissue r, Tissue b, Tissue l, bool register = true)
        {
            var d = new TreeDNA { genome = g.Clone(), roots = r.Clone(), bark = b.Clone(), leaves = l.Clone() };
            d.Recalculate();
            if (register) d.baseSeed = TreeSeedGenome.RegisterBase(d);
            return d;
        }

        /// <summary>DNA from tissue assets (they are only read: the DNA keeps plain copies).</summary>
        public static TreeDNA From(TreeGenome g, TissueMaterial r, TissueMaterial b, TissueMaterial l) =>
            From(g, r.ToTissue(), b.ToTissue(), l.ToTissue());

        public TreeDNA Clone()
        {
            var d = From(genome, roots, bark, leaves, register: false);
            d.baseSeed = baseSeed;
            return d;
        }

        /// <summary>The compact genome (base seed + the genes that differ from it).</summary>
        public TreeSeedGenome Code() => TreeSeedGenome.Of(this);

        public void Recalculate()
        {
            roots.RecalculateDerived();
            bark.RecalculateDerived();
            leaves.RecalculateDerived();
        }

        /// <summary>Nothing to free any more (tissues are plain data); kept so callers don't need to change.</summary>
        public void Destroy() { }
    }

    /// <summary>
    /// A tree's genome stored compactly: base seed (which starting tree) + the genes that differ from it.
    /// Seed 0 is the built-in default tree (default shape and tissues).
    /// </summary>
    [Serializable]
    public struct TreeSeedGenome
    {
        public int baseSeed;
        public GeneDelta[] deltas;

        public TreeSeedGenome(int baseSeed, GeneDelta[] deltas) { this.baseSeed = baseSeed; this.deltas = deltas ?? new GeneDelta[0]; }

        public int DeltaCount => deltas?.Length ?? 0;
        public Genes Expand() => CompactGenes.Expand(Base(baseSeed).genes, deltas);

        public TreeDNA ToDNA()
        {
            var b = Base(baseSeed);
            var g = Expand();
            var d = new TreeDNA
            {
                genome = GetShape(g), baseSeed = baseSeed,
                roots = g.GetTissue("roots", b.names[0]), bark = g.GetTissue("bark", b.names[1]), leaves = g.GetTissue("leaves", b.names[2]),
            };
            return d;
        }

        public static TreeSeedGenome Of(TreeDNA d) => new TreeSeedGenome(d.baseSeed, CompactGenes.Diff(Base(d.baseSeed).genes, Flatten(d)));

        public override string ToString() => CompactGenes.Encode(baseSeed, deltas);

        public static bool TryParse(string text, out TreeSeedGenome g)
        {
            g = default;
            if (!CompactGenes.TryDecode(text, out int b, out var d)) return false;
            g = new TreeSeedGenome(b, d);
            return true;
        }

        // ---------------- Bases ----------------

        public sealed class BaseInfo
        {
            public int id;
            public Genes genes;
            public string[] names = { "Roots", "Bark", "Leaves" };
        }

        static readonly Dictionary<int, BaseInfo> Bases = new Dictionary<int, BaseInfo>();

        public static BaseInfo Base(int id)
        {
            if (Bases.TryGetValue(id, out var b)) return b;
            if (id == 0)
            {
                b = new BaseInfo
                {
                    genes = Flatten(new TreeDNA { genome = new TreeGenome(), roots = TissueDefaults.Roots(), bark = TissueDefaults.Bark(), leaves = TissueDefaults.Leaves() }),
                };
                Bases[0] = b;
                return b;
            }
            throw new KeyNotFoundException($"Tree genome base {id} is not known (load the save file that defines it).");
        }

        public static bool HasBase(int id) => id == 0 || Bases.ContainsKey(id);

        public static int RegisterBase(TreeDNA d) => RegisterBase(Flatten(d), d.roots.name, d.bark.name, d.leaves.name);

        public static int RegisterBase(Genes genes, string rootsName, string barkName, string leavesName)
        {
            ulong h = genes.Hash();
            if (h == Base(0).genes.Hash()) return 0;
            int id = (int)((h ^ (h >> 32)) & 0x7fffffff);
            if (id == 0) id = 1;
            Bases[id] = new BaseInfo
            {
                id = id, genes = genes.Clone(),
                names = new[] { Or(rootsName, "Roots"), Or(barkName, "Bark"), Or(leavesName, "Leaves") },
            };
            return id;
        }

        static string Or(string s, string fallback) => string.IsNullOrEmpty(s) ? fallback : s;

        // ---------------- Flatten / rebuild ----------------

        /// <summary>Every number field of the tree's shape genome, in declaration order.</summary>
        static readonly FieldInfo[] ShapeFields = Array.FindAll(typeof(TreeGenome).GetFields(BindingFlags.Public | BindingFlags.Instance),
                                                                f => f.FieldType == typeof(float) || f.FieldType == typeof(int));

        public static Genes Flatten(TreeDNA d)
        {
            var g = new Genes();
            foreach (var f in ShapeFields)
                g.Put("shape." + f.Name, f.FieldType == typeof(int) ? (int)f.GetValue(d.genome) : (double)(float)f.GetValue(d.genome));
            g.PutTissue("roots", d.roots);
            g.PutTissue("bark", d.bark);
            g.PutTissue("leaves", d.leaves);
            return g;
        }

        public static TreeGenome GetShape(Genes g)
        {
            object shape = new TreeGenome();
            foreach (var f in ShapeFields)
            {
                string k = "shape." + f.Name;
                if (!g.Has(k)) continue;
                if (f.FieldType == typeof(int)) f.SetValue(shape, (int)Math.Round(g[k]));
                else f.SetValue(shape, (float)g[k]);
            }
            return (TreeGenome)shape;
        }
    }

    /// <summary>One mutable number in the DNA, with its valid range.</summary>
    public sealed class Trait
    {
        public readonly string name;
        public readonly float min, max;
        public readonly bool integer;
        public readonly bool geometry;
        readonly Func<TreeDNA, float> _get;
        readonly Action<TreeDNA, float> _set;

        public Trait(string name, float min, float max, bool integer, bool geometry, Func<TreeDNA, float> get, Action<TreeDNA, float> set)
        {
            this.name = name; this.min = min; this.max = max; this.integer = integer; this.geometry = geometry;
            _get = get; _set = set;
        }

        public float Get(TreeDNA d) => _get(d);

        public void Set(TreeDNA d, float v)
        {
            v = Mathf.Clamp(v, min, max);
            if (integer) v = Mathf.Round(v);
            _set(d, v);
        }
    }

    public static class Traits
    {
        public static readonly List<Trait> All = Build();
        public static readonly List<Trait> Geometry = All.FindAll(t => t.geometry);
        public static readonly List<Trait> Materials = All.FindAll(t => !t.geometry);

        static List<Trait> Build()
        {
            var list = new List<Trait>();

            void G(string n, float min, float max, Func<TreeGenome, float> get, Action<TreeGenome, float> set, bool integer = false) =>
                list.Add(new Trait(n, min, max, integer, true, d => get(d.genome), (d, v) => set(d.genome, v)));

            G("Height", 1f, 30f, g => g.height, (g, v) => g.height = v);
            G("Trunk radius", 0.03f, 2f, g => g.trunkRadius, (g, v) => g.trunkRadius = v);
            G("Trunk wobble", 0f, 1f, g => g.trunkWobble, (g, v) => g.trunkWobble = v);
            G("Branch count", 0, 16, g => g.branchCount, (g, v) => g.branchCount = (int)v, true);
            G("Branch start", 0.1f, 0.9f, g => g.branchStart, (g, v) => g.branchStart = v);
            G("Branch angle", 10f, 90f, g => g.branchAngle, (g, v) => g.branchAngle = v);
            G("Branch length", 0.1f, 1f, g => g.branchLength, (g, v) => g.branchLength = v);
            G("Twigs per branch", 0, 4, g => g.twigsPerBranch, (g, v) => g.twigsPerBranch = (int)v, true);
            G("Twig length", 0.1f, 1f, g => g.twigLength, (g, v) => g.twigLength = v);
            G("Leaf clump radius", 0.2f, 4f, g => g.leafClumpRadius, (g, v) => g.leafClumpRadius = v);
            G("Foliage fill", 0.0005f, 0.05f, g => g.foliageFill, (g, v) => g.foliageFill = v);
            G("Root count", 1, 12, g => g.rootCount, (g, v) => g.rootCount = (int)v, true);
            G("Root length", 0.2f, 12f, g => g.rootLength, (g, v) => g.rootLength = v);
            G("Root depth", 0.05f, 6f, g => g.rootDepth, (g, v) => g.rootDepth = v);
            G("Seed dispersal", 0.5f, 30f, g => g.seedDispersal, (g, v) => g.seedDispersal = v);
            G("Thorns", 0f, 1f, g => g.thorns, (g, v) => g.thorns = v);
            G("Leaf toxin", 0f, 1f, g => g.leafToxin, (g, v) => g.leafToxin = v);

            var absorb = new Dictionary<TreeLayer, Nutrient[]>
            {
                { TreeLayer.Roots, new[] { Nutrient.Water, Nutrient.Nitrogen, Nutrient.Phosphorus, Nutrient.Potassium, Nutrient.Calcium } },
                { TreeLayer.Bark, new[] { Nutrient.Water } },
                { TreeLayer.Leaves, new[] { Nutrient.Sunlight, Nutrient.Nitrogen, Nutrient.Water } },
            };
            var senses = new[] { Sense.Light, Sense.Touch, Sense.Gravity, Sense.Temperature, Sense.Moisture, Sense.Chemical };

            foreach (TreeLayer layer in new[] { TreeLayer.Roots, TreeLayer.Bark, TreeLayer.Leaves })
            {
                string p = layer.ToString();
                void M(string n, float min, float max, Func<Tissue, float> get, Action<Tissue, float> set) =>
                    list.Add(new Trait($"{p} {n}", min, max, false, false, d => get(d.Get(layer)), (d, v) => set(d.Get(layer), v)));

                M("density", 100f, 2000f, m => m.density, (m, v) => m.density = v);
                M("hardness", 0f, 10f, m => m.hardness, (m, v) => m.hardness = v);
                M("toughness", 0f, 10f, m => m.toughness, (m, v) => m.toughness = v);
                M("surface area", 0.1f, 100f, m => m.surfaceAreaMultiplier, (m, v) => m.surfaceAreaMultiplier = v);
                M("neutralization", 0f, 10f, m => m.neutralization, (m, v) => m.neutralization = v);
                M("poison resistance", 0f, 1f, m => m.chemicalResistance.poison, (m, v) => m.chemicalResistance.poison = v);
                M("salt resistance", 0f, 1f, m => m.chemicalResistance.salt, (m, v) => m.chemicalResistance.salt = v);
                M("acid resistance", 0f, 1f, m => m.chemicalResistance.acid, (m, v) => m.chemicalResistance.acid = v);
                M("elasticity", 0f, 1f, m => m.elasticity, (m, v) => m.elasticity = v);
                M("tensile strength", 0f, 500f, m => m.tensileStrength, (m, v) => m.tensileStrength = v);
                M("grip", 0f, 1f, m => m.grip, (m, v) => m.grip = v);
                M("lifespan", 10f, 100000f, m => m.lifespanDays, (m, v) => m.lifespanDays = v);
                M("regeneration", 0f, 1f, m => m.regenerationRate, (m, v) => m.regenerationRate = v);
                M("thermal conductivity", 0.01f, 10f, m => m.thermalConductivity, (m, v) => m.thermalConductivity = v);
                foreach (var n in absorb[layer])
                {
                    var nut = n;
                    M($"{nut} absorption", 0f, 20f, m => m.GetAbsorption(nut), (m, v) => m.SetAbsorption(nut, v));
                }
                foreach (var s in senses)
                {
                    var sense = s;
                    M($"{sense} sense", 0f, 1f, m => m.GetSense(sense), (m, v) => m.SetSense(sense, v));
                }
            }
            return list;
        }

        public static float[] Snapshot(TreeDNA d)
        {
            var v = new float[All.Count];
            for (int i = 0; i < v.Length; i++) v[i] = All[i].Get(d);
            return v;
        }

        public static int IndexOf(string name) => All.FindIndex(t => t.name == name);
    }

    public static class Mutator
    {
        /// <summary>Mutates 1-3 traits (geometry or material, 50/50). Returns a readable description.</summary>
        public static string Mutate(TreeDNA dna, System.Random rng, float strength)
        {
            int count = 1 + (rng.NextDouble() < 0.35 ? 1 : 0) + (rng.NextDouble() < 0.1 ? 1 : 0);
            var sb = new StringBuilder();
            int done = 0, attempts = 0;
            while (done < count && attempts++ < 20)
            {
                var pool = rng.NextDouble() < 0.5 ? Traits.Geometry : Traits.Materials;
                var trait = pool[rng.Next(pool.Count)];
                float old = trait.Get(dna);
                float nv;
                if (trait.integer) nv = old + (rng.NextDouble() < 0.5 ? -1 : 1);
                else if (old <= 1e-4f) nv = Mathf.Abs(Gauss(rng)) * strength * Mathf.Min(trait.max - trait.min, 1f) * 0.5f;
                else nv = old * Mathf.Exp(Gauss(rng) * strength);
                trait.Set(dna, nv);
                float actual = trait.Get(dna);
                if (Mathf.Abs(actual - old) < 1e-6f) continue;

                if (sb.Length > 0) sb.Append("; ");
                sb.Append(trait.name).Append(' ').Append(Fmt(old)).Append(" -> ").Append(Fmt(actual));
                if (old > 1e-4f && !trait.integer)
                    sb.Append(" (").Append(actual > old ? "+" : "").Append(((actual / old - 1f) * 100f).ToString("0", CultureInfo.InvariantCulture)).Append("%)");
                done++;
            }
            dna.Recalculate();
            return sb.ToString();
        }

        public static string Fmt(float v)
        {
            float a = Mathf.Abs(v);
            string f = a >= 100 ? "0" : a >= 10 ? "0.#" : a >= 1 ? "0.##" : a >= 0.01f ? "0.###" : "0.#####";
            return v.ToString(f, CultureInfo.InvariantCulture);
        }

        static float Gauss(System.Random rng)
        {
            double u1 = 1.0 - rng.NextDouble(), u2 = rng.NextDouble();
            return (float)(Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2));
        }
    }
}
