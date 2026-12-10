using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Evolution.Organism
{
    /// <summary>
    /// Every heritable number of an organism, flattened to named values ("gut.hardness", "plan.joint.0.position",
    /// "brain.d.2.5", ...). Numbers are doubles so whole-number genes like a tree's random seed stay exact.
    /// Keys keep the order they were added in, so rebuilding always walks them the same way.
    /// </summary>
    public sealed class Genes
    {
        readonly Dictionary<string, double> _values = new Dictionary<string, double>();
        readonly List<string> _order = new List<string>();

        public int Count => _order.Count;
        public IReadOnlyList<string> Keys => _order;

        public void Put(string key, double value)
        {
            if (!_values.ContainsKey(key)) _order.Add(key);
            _values[key] = value;
        }

        public bool Has(string key) => _values.ContainsKey(key);
        public double this[string key] => _values[key];
        public double Get(string key, double fallback) => _values.TryGetValue(key, out var v) ? v : fallback;
        public float F(string key, float fallback) => _values.TryGetValue(key, out var v) ? (float)v : fallback;
        public int I(string key, int fallback) => _values.TryGetValue(key, out var v) ? (int)Math.Round(v) : fallback;

        public Genes Clone()
        {
            var g = new Genes();
            foreach (var k in _order) g.Put(k, _values[k]);
            return g;
        }

        /// <summary>A stable hash of every key and value (the same genes always give the same number).</summary>
        public ulong Hash()
        {
            ulong h = 1469598103934665603UL;
            void Mix(ulong x) { h ^= x; h *= 1099511628211UL; }
            foreach (var k in _order)
            {
                foreach (char c in k) Mix(c);
                Mix((ulong)BitConverter.DoubleToInt64Bits(_values[k]));
            }
            return h;
        }

        /// <summary>
        /// Step 250: a hash that is the same for nearly the same genes. Small values (below 0.4) are rounded to steps of 0.02, larger
        /// ones to steps of <paramref name="step"/> (5%: 1.05 times) of their size, so a mutation smaller than that changes nothing.
        /// </summary>
        public ulong NearHash(double step = 0.05)
        {
            ulong h = 1469598103934665603UL;
            void Mix(ulong x) { h ^= x; h *= 1099511628211UL; }
            double logStep = Math.Log(1.0 + step);
            foreach (var k in _order)
            {
                foreach (char c in k) Mix(c);
                double v = _values[k];
                long q = Math.Abs(v) < 0.4 ? (long)Math.Round(v / 0.02) : Math.Sign(v) * (100000L + (long)Math.Round(Math.Log(Math.Abs(v)) / logStep));
                Mix((ulong)q);
            }
            return h;
        }

        // ---------------- Tissues ----------------

        /// <summary>All of a tissue's stats under a prefix. Its name is an ID, not a gene, so it isn't included.</summary>
        public void PutTissue(string p, Tissue t)
        {
            Put(p + ".type", (int)t.type);
            Put(p + ".density", t.density);
            Put(p + ".hardness", t.hardness);
            Put(p + ".toughness", t.toughness);
            Put(p + ".surface", t.surfaceAreaMultiplier);
            Put(p + ".neutralization", t.neutralization);
            Put(p + ".resist.acid", t.chemicalResistance.acid);
            Put(p + ".resist.alkali", t.chemicalResistance.alkali);
            Put(p + ".resist.poison", t.chemicalResistance.poison);
            Put(p + ".resist.salt", t.chemicalResistance.salt);
            Put(p + ".resist.oxidizer", t.chemicalResistance.oxidizer);
            Put(p + ".elasticity", t.elasticity);
            Put(p + ".tensile", t.tensileStrength);
            Put(p + ".grip", t.grip);
            Put(p + ".lifespan", t.lifespanDays);
            Put(p + ".regen", t.regenerationRate);
            Put(p + ".conductivity", t.thermalConductivity);
            // Lists keep their order (the order changes nothing in the biology, but keeps rebuilt sums bit-identical).
            Put(p + ".absorb.n", t.absorption.Count);
            for (int i = 0; i < t.absorption.Count; i++)
            {
                Put($"{p}.absorb.{i}.nutrient", (int)t.absorption[i].nutrient);
                Put($"{p}.absorb.{i}.rate", t.absorption[i].rate);
            }
            Put(p + ".sense.n", t.sensory.Count);
            for (int i = 0; i < t.sensory.Count; i++)
            {
                Put($"{p}.sense.{i}.kind", (int)t.sensory[i].sense);
                Put($"{p}.sense.{i}.strength", t.sensory[i].strength);
            }
            // Phase 14 traits are only written when used, so older genomes (and their hashes) stay exactly the same.
            if (t.insulation != 0f) Put(p + ".insulation", t.insulation);
            if (t.buoyancy != 0f) Put(p + ".buoyancy", t.buoyancy);
            if (t.slickness != 0f) Put(p + ".slickness", t.slickness);
            if (t.elasticStorage != 0f) Put(p + ".elasticStorage", t.elasticStorage);
            if (t.storage != 0f) Put(p + ".storage", t.storage);
            if (t.contractility != 0f) Put(p + ".contractility", t.contractility);
            if (t.waterBreathing != 0f) Put(p + ".waterBreathing", t.waterBreathing);
            if (t.intake != 0f) Put(p + ".intake", t.intake);
            if (t.hue >= 0f) { Put(p + ".hue", t.hue); Put(p + ".shade", t.shade); }
        }

        /// <summary>Builds a tissue from the genes under a prefix (missing genes fall back to <paramref name="like"/>), derived values included.</summary>
        public Tissue GetTissue(string p, string name, Tissue like = null)
        {
            like ??= new Tissue();
            var t = new Tissue
            {
                name = name,
                type = (TissueType)I(p + ".type", (int)like.type),
                density = F(p + ".density", like.density),
                hardness = F(p + ".hardness", like.hardness),
                toughness = F(p + ".toughness", like.toughness),
                surfaceAreaMultiplier = F(p + ".surface", like.surfaceAreaMultiplier),
                neutralization = F(p + ".neutralization", like.neutralization),
                chemicalResistance = new ChemicalResistance
                {
                    acid = F(p + ".resist.acid", like.chemicalResistance.acid),
                    alkali = F(p + ".resist.alkali", like.chemicalResistance.alkali),
                    poison = F(p + ".resist.poison", like.chemicalResistance.poison),
                    salt = F(p + ".resist.salt", like.chemicalResistance.salt),
                    oxidizer = F(p + ".resist.oxidizer", like.chemicalResistance.oxidizer),
                },
                elasticity = F(p + ".elasticity", like.elasticity),
                tensileStrength = F(p + ".tensile", like.tensileStrength),
                grip = F(p + ".grip", like.grip),
                lifespanDays = F(p + ".lifespan", like.lifespanDays),
                regenerationRate = F(p + ".regen", like.regenerationRate),
                thermalConductivity = F(p + ".conductivity", like.thermalConductivity),
                absorption = new List<NutrientRate>(),
                sensory = new List<SenseStrength>(),
            };
            int na = I(p + ".absorb.n", 0);
            for (int i = 0; i < na; i++)
                t.absorption.Add(new NutrientRate((Nutrient)I($"{p}.absorb.{i}.nutrient", 0), F($"{p}.absorb.{i}.rate", 0f)));
            int ns = I(p + ".sense.n", 0);
            for (int i = 0; i < ns; i++)
                if (I($"{p}.sense.{i}.kind", 0) == (int)Sense.Light)   // Phase 20: other senses from old saves are dropped
                    t.sensory.Add(new SenseStrength(Sense.Light, F($"{p}.sense.{i}.strength", 0f)));
            t.insulation = F(p + ".insulation", like.insulation);
            t.buoyancy = F(p + ".buoyancy", like.buoyancy);
            t.slickness = F(p + ".slickness", like.slickness);
            t.elasticStorage = F(p + ".elasticStorage", like.elasticStorage);
            t.storage = F(p + ".storage", like.storage);
            t.contractility = F(p + ".contractility", like.contractility);
            t.waterBreathing = F(p + ".waterBreathing", like.waterBreathing);
            t.intake = F(p + ".intake", like.intake);
            t.hue = F(p + ".hue", -1f); t.shade = F(p + ".shade", -1f);
            t.RecalculateDerived();
            return t;
        }
    }

    /// <summary>One gene that differs from the base: its name and its value.</summary>
    [Serializable]
    public struct GeneDelta
    {
        public string key;
        public double value;
        public GeneDelta(string key, double value) { this.key = key; this.value = value; }
    }

    /// <summary>
    /// A genome stored compactly: which base it starts from (one int) plus only the genes that differ from that base.
    /// A freshly arrived founder is just its base number; each mutation adds a few deltas.
    /// Text form: "base:key=value;key=value" (values round-trip exactly).
    /// </summary>
    public static class CompactGenes
    {
        /// <summary>The genes of <paramref name="full"/> that differ from <paramref name="bas"/>.</summary>
        public static GeneDelta[] Diff(Genes bas, Genes full)
        {
            var list = new List<GeneDelta>();
            foreach (var k in full.Keys)
            {
                double v = full[k];
                if (!bas.Has(k) || BitConverter.DoubleToInt64Bits(bas[k]) != BitConverter.DoubleToInt64Bits(v)) list.Add(new GeneDelta(k, v));
            }
            return list.ToArray();
        }

        /// <summary>The base with the deltas applied on top.</summary>
        public static Genes Expand(Genes bas, GeneDelta[] deltas)
        {
            var g = bas.Clone();
            if (deltas != null) foreach (var d in deltas) g.Put(d.key, d.value);
            return g;
        }

        public static string Encode(int baseSeed, GeneDelta[] deltas)
        {
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder(baseSeed.ToString(inv));
            sb.Append(':');
            if (deltas != null)
                for (int i = 0; i < deltas.Length; i++)
                {
                    if (i > 0) sb.Append(';');
                    sb.Append(deltas[i].key).Append('=').Append(Number(deltas[i].value));
                }
            return sb.ToString();
        }

        /// <summary>Shortest exact text: a value that is really a float (almost every gene) is written with float precision.</summary>
        public static string Number(double v)
        {
            var inv = CultureInfo.InvariantCulture;
            float f = (float)v;
            return (double)f == v ? f.ToString("R", inv) : v.ToString("R", inv);
        }

        public static bool TryNumber(string s, out double v)
        {
            var inv = CultureInfo.InvariantCulture;
            if (!double.TryParse(s, NumberStyles.Float, inv, out v)) return false;
            float f = (float)v;
            if (f.ToString("R", inv) == s.Trim()) v = f;   // it was written as a float: restore exactly that float
            return true;
        }

        public static bool TryDecode(string text, out int baseSeed, out GeneDelta[] deltas)
        {
            baseSeed = 0; deltas = null;
            if (string.IsNullOrEmpty(text)) return false;
            var inv = CultureInfo.InvariantCulture;
            int colon = text.IndexOf(':');
            string head = colon < 0 ? text : text.Substring(0, colon);
            if (!int.TryParse(head.Trim(), NumberStyles.Integer, inv, out baseSeed)) return false;
            var list = new List<GeneDelta>();
            if (colon >= 0)
                foreach (var part in text.Substring(colon + 1).Split(';'))
                {
                    if (part.Length == 0) continue;
                    int eq = part.IndexOf('=');
                    if (eq <= 0 || !TryNumber(part.Substring(eq + 1), out double v)) return false;
                    list.Add(new GeneDelta(part.Substring(0, eq).Trim(), v));
                }
            deltas = list.ToArray();
            return true;
        }
    }
}
