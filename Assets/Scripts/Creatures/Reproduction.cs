using System;
using System.Collections.Generic;
using System.Text;
using Evolution.Organism;
using UnityEngine;

namespace Evolution.Creatures
{
    /// <summary>A creature's life stage (roadmap step 94), like the trees': it grows from a baby to an adult, then ages.</summary>
    public enum CreatureStage { Baby, Juvenile, Adult, Elder }

    /// <summary>
    /// How different two genomes are (roadmap step 92), for species. Genes that only make sense together (a limb's numbers
    /// and the limb count, a hidden neuron's weights, a tissue's absorption list) form one block, which counts as one change.
    /// (Mixing two parents' genes was removed in Phase 16: reproduction is asexual.)
    /// </summary>
    public static class Genetics
    {
        /// <summary>The block a gene belongs to: genes in one block always come from the same parent.</summary>
        public static string Block(string key)
        {
            // Exact bodies: a section, a tissue or a feature is one block (a body mutation moves several of its numbers at once).
            if (key.Length > 2 && (key[0] == 's' || key[0] == 't' || key[0] == 'f') && key[1] == '.') { int d = key.IndexOf('.', 2); return d > 0 ? key.Substring(0, d) : key; }
            if (key.StartsWith("plan.joint", StringComparison.Ordinal) || key.StartsWith("plan.seg.", StringComparison.Ordinal)) return "joints";
            if (key.StartsWith("plan.limb", StringComparison.Ordinal)) return "limbs";
            if (key.StartsWith("plan.weapon", StringComparison.Ordinal)) return "weapons";
            // The brain is inherited whole from one parent: mixing hundreds of weights one by one would make a new form at nearly every birth.
            if (key.StartsWith("brain.", StringComparison.Ordinal)) return "brain";
            int a = key.IndexOf(".absorb.", StringComparison.Ordinal);
            if (a > 0) return key.Substring(0, a) + ".absorb";
            int s = key.IndexOf(".sense.", StringComparison.Ordinal);
            if (s > 0) return key.Substring(0, s) + ".sense";
            return key;
        }

        /// <summary>How much one gene counts towards the distance (the brain has hundreds of weights, so each counts little).</summary>
        static float Weight(string key)
        {
            // (Phase 16's activity brain has about 1.5x the direct weights and 2x the hidden weights of the old mode brain:
            // each counts that much less, so one mutation still moves a genome about as far as before.)
            if (key.StartsWith("brain.d.", StringComparison.Ordinal)) return 1f / 45f;
            if (key.StartsWith("brain.h.", StringComparison.Ordinal)) return 1f / 20f;
            return 1f;
        }

        /// <summary>The most a whole block can add (a new limb changes ten genes but is one mutation).</summary>
        static float Cap(string block) =>
            block == "joints" || block == "limbs" || block == "weapons" || block == "brain.hidden" || block.EndsWith(".absorb") || block.EndsWith(".sense") ? 2f : 1f;

        /// <summary>
        /// Genome distance (roadmap step 92): roughly the number of mutations between two genomes. Each gene adds up to 1
        /// (a change of 10% or more counts fully, smaller changes in proportion), brain weights much less; a block adds at most 1-2.
        /// The brain's weights together add at most 4.
        /// </summary>
        public static float Distance(Genes a, Genes b)
        {
            var perBlock = new Dictionary<string, float>();
            void Add(string k, double va, double vb)
            {
                double diff = Math.Abs(va - vb);
                if (diff <= 0.0) return;
                double scale = 0.1 * Math.Max(Math.Abs(va), Math.Abs(vb)) + 1e-3;
                float d = (float)Math.Min(1.0, diff / scale) * Weight(k);
                // (Distance groups the brain finer than inheritance: weights, hidden neurons, each disposition.)
                string blk = k.StartsWith("brain.d.", StringComparison.Ordinal) ? "brain.d"
                           : k == "brain.hidden" || k.StartsWith("brain.h.", StringComparison.Ordinal) ? "brain.hidden"
                           : k.StartsWith("brain.", StringComparison.Ordinal) ? k : Block(k);
                perBlock.TryGetValue(blk, out float v);
                perBlock[blk] = v + d;
            }
            foreach (var k in a.Keys) Add(k, a[k], b.Get(k, 0.0));
            foreach (var k in b.Keys) if (!a.Has(k)) Add(k, 0.0, b[k]);
            float total = 0f;
            foreach (var kv in perBlock) total += Mathf.Min(kv.Value, kv.Key == "brain.d" ? 4f : Cap(kv.Key));
            return total;
        }
    }

    /// <summary>
    /// A species (roadmap steps 92 and 96): forms whose genomes stay within the species distance of its type form (at first its
    /// founding form, then each year its most common living form). A form that drifts further away founds a new species, which split off from its parent's.
    /// </summary>
    public class Species
    {
        public int id;
        public string name;
        /// <summary>The form it was founded by: newcomers are compared with it.</summary>
        public CreatureForm type;
        public Species parent;
        public float bornYear, extinctYear = -1f;
        public int alive, peak, forms, totalBorn;
        public bool Extinct => extinctYear >= 0f;
        /// <summary>kg eaten by its living forms, by <see cref="FoodKind"/> (filled when the metrics are worked out).</summary>
        public readonly float[] dietKg = new float[FoodKinds.Count];
    }

    /// <summary>Biodiversity metrics (roadmap step 98).</summary>
    public static class Biodiversity
    {
        /// <summary>Shannon diversity H = -sum p ln p over the species' shares of the creatures (0 = one species; ln N = N equal species).</summary>
        public static float Shannon(IEnumerable<int> counts)
        {
            float total = 0f;
            foreach (int n in counts) total += n;
            if (total <= 0f) return 0f;
            float h = 0f;
            foreach (int n in counts) if (n > 0) { float p = n / total; h -= p * Mathf.Log(p); }
            return h;
        }

        /// <summary>The share of each food kind in a diet (all 0 if it ate nothing).</summary>
        public static float[] Fractions(float[] dietKg)
        {
            float sum = 0f;
            foreach (var v in dietKg) sum += v;
            var f = new float[dietKg.Length];
            if (sum > 0f) for (int i = 0; i < f.Length; i++) f[i] = dietKg[i] / sum;
            return f;
        }

        /// <summary>
        /// Niche spread (Rao's quadratic entropy over diets): the expected difference in diet between two creatures picked at
        /// random, 0 (everyone eats the same) .. 1 (two random creatures never eat the same food). Difference = half the summed gaps in diet shares.
        /// </summary>
        public static float NicheSpread(IList<int> counts, IList<float[]> diets)
        {
            float total = 0f;
            foreach (int n in counts) total += n;
            if (total <= 0f) return 0f;
            float q = 0f;
            for (int i = 0; i < counts.Count; i++)
                for (int j = i + 1; j < counts.Count; j++)
                {
                    float d = 0f;
                    for (int k = 0; k < diets[i].Length; k++) d += Mathf.Abs(diets[i][k] - diets[j][k]);
                    q += 2f * (counts[i] / total) * (counts[j] / total) * 0.5f * d;
                }
            return q;
        }
    }

    public partial class CreaturePopulation
    {
        // ---------------- Species (roadmap steps 92, 96) ----------------

        public readonly List<Species> species = new List<Species>();
        readonly Dictionary<CreatureForm, Species> _speciesOf = new Dictionary<CreatureForm, Species>();
        int _nextSpeciesId = 1;
        public int speciations, extinctions;

        public Species SpeciesOf(CreatureForm f) => f != null && _speciesOf.TryGetValue(f, out var s) ? s : null;

        public int SpeciesAlive { get { int n = 0; foreach (var s in species) if (s.alive > 0) n++; return n; } }

        // Flattened genes of living forms and species type specimens (dropped when a form dies out), and distances between forms.
        readonly Dictionary<CreatureForm, Genes> _genes = new Dictionary<CreatureForm, Genes>();
        readonly Dictionary<(int, int), float> _distance = new Dictionary<(int, int), float>();
        readonly Dictionary<ulong, CreatureForm> _formByGenes = new Dictionary<ulong, CreatureForm>();

        public Genes GenesOf(CreatureForm f)
        {
            if (_genes.TryGetValue(f, out var g)) return g;
            g = f.Exact ? Body.BodyGenome.Of(f.graph, CreatureGenome.Flatten(f)).genes : CreatureGenome.Flatten(f);
            _genes[f] = g;
            return g;
        }

        /// <summary>Genome distance between two forms (cached).</summary>
        public float Distance(CreatureForm a, CreatureForm b)
        {
            if (a == b) return 0f;
            // Only registered forms (with their own ids) are cached: unregistered ones (id 0) would share a key.
            if (a.id <= 0 || b.id <= 0 || a.id == b.id) return Genetics.Distance(GenesOf(a), GenesOf(b));
            var key = a.id < b.id ? (a.id, b.id) : (b.id, a.id);
            if (_distance.TryGetValue(key, out float d)) return d;
            d = Genetics.Distance(GenesOf(a), GenesOf(b));
            _distance[key] = d;
            return d;
        }

        /// <summary>Two forms can breed if their genomes are closer than the species distance (roadmap step 92).</summary>
        public bool Compatible(CreatureForm a, CreatureForm b) => a == b || Distance(a, b) < _sim.settings.speciesDistance;

        /// <summary>Puts a newly registered form into a species: its parent's (or other parent's) if close enough to the type specimen, else a new one.</summary>
        void AssignSpecies(CreatureForm f, CreatureForm parent2 = null, bool ownSpecies = false)
        {
            _formByGenes[GenesOf(f).Hash()] = f;
            float limit = _sim.settings.speciesDistance;
            if (!ownSpecies)
            foreach (var p in new[] { f.parent, parent2 })
            {
                var sp = SpeciesOf(p);
                if (sp == null || Distance(f, sp.type) >= limit) continue;
                Join(f, sp);
                return;
            }
            if (f.parent == null && parent2 == null && !ownSpecies)
            {
                // No family (a founder, or a creature brought in): it joins the closest species it could breed with, if any.
                Species best = null;
                float bestD = limit;
                foreach (var sp in species)
                {
                    float d = Distance(f, sp.type);
                    if (d < bestD) { bestD = d; best = sp; }
                }
                if (best != null) { Join(f, best); return; }
            }
            var parentSp = SpeciesOf(f.parent) ?? SpeciesOf(parent2);
            var s = new Species { id = _nextSpeciesId++, type = f, parent = parentSp, bornYear = f.bornYear };
            s.name = "S" + s.id;
            species.Add(s);
            Join(f, s);
            if (parentSp != null)
            {
                if (!ownSpecies) speciations++;   // (an edit is the player's doing, not a natural split)
                if (ownSpecies) _sim.Log($"New species {s.name}: form {f.name}, edited in the Body Editor, branches off {parentSp.name}.");
                else _sim.Log($"New species {s.name}: form {f.name} has drifted {Distance(f, parentSp.type):0.0} genome units from {parentSp.name}'s main form {parentSp.type.name} " +
                         $"(limit {limit:0.#}), so it can no longer breed with that species' main form. {parentSp.name} -> {s.name}.");
            }
        }

        void Join(CreatureForm f, Species s)
        {
            _speciesOf[f] = s;
            s.forms++;
        }

        /// <summary>Once a year: species counts, peaks and extinctions; genes of dead forms are forgotten (type specimens are kept).</summary>
        void RecordSpeciesYear()
        {
            foreach (var s in species) s.alive = 0;
            foreach (var c in creatures) { var s = SpeciesOf(c.form); if (s != null) s.alive++; }
            foreach (var s in species)
            {
                if (s.alive > s.peak) s.peak = s.alive;
                if (s.alive == 0 && !s.Extinct && s.totalBorn > 0)
                {
                    s.extinctYear = _sim.Years;
                    extinctions++;
                    _sim.Log($"Species {s.name} went extinct after {_sim.Years - s.bornYear:0} years (at most {s.peak} creatures).");
                }
                else if (s.alive > 0 && s.Extinct) s.extinctYear = -1f;   // re-founded (founders returning)
            }
            // The species' yardstick follows the population: its most common living form. A whole interbreeding population that
            // drifts together stays one species; only a group that moves away from the rest splits off.
            var best = new Dictionary<Species, CreatureForm>();
            foreach (var f in forms)
            {
                if (f.alive <= 0) continue;
                var s = SpeciesOf(f);
                if (s != null && (!best.TryGetValue(s, out var b) || f.alive > b.alive)) best[s] = f;
            }
            foreach (var kv in best) kv.Key.type = kv.Value;
            var keep = new HashSet<CreatureForm>();
            foreach (var s in species) keep.Add(s.type);
            var drop = new List<CreatureForm>();
            foreach (var f in _genes.Keys) if (f.alive <= 0 && !keep.Contains(f)) drop.Add(f);
            foreach (var f in drop) _genes.Remove(f);
            _distance.Clear();
        }

        /// <summary>Species counts of the living creatures, Shannon diversity and niche spread (roadmap step 98).</summary>
        public (int count, float shannon, float niche) Diversity()
        {
            var counts = new List<int>();
            var diets = new List<float[]>();
            foreach (var s in species) { s.alive = 0; Array.Clear(s.dietKg, 0, s.dietKg.Length); }
            foreach (var c in creatures) { var s = SpeciesOf(c.form); if (s != null) s.alive++; }
            foreach (var f in forms)
            {
                if (f.alive <= 0) continue;
                var s = SpeciesOf(f);
                if (s != null) for (int k = 0; k < s.dietKg.Length; k++) s.dietKg[k] += f.dietKg[k];
            }
            foreach (var s in species)
            {
                if (s.alive <= 0) continue;
                counts.Add(s.alive);
                diets.Add(Biodiversity.Fractions(s.dietKg));
            }
            return (counts.Count, Biodiversity.Shannon(counts), Biodiversity.NicheSpread(counts, diets));
        }

        /// <summary>The family tree of species as indented text (roadmap step 97): each species under the one it split from.</summary>
        public string PhyloText(int maxLines = 60)
        {
            var sb = new StringBuilder();
            int lines = 0;
            void Walk(Species s, int depth)
            {
                if (lines >= maxLines) return;
                sb.Append(' ', depth * 2).Append(depth > 0 ? "└ " : "").Append(s.name)
                  .Append($" (from year {s.bornYear:0}").Append(s.Extinct ? $", extinct {s.extinctYear:0}" : $", {s.alive} alive")
                  .Append($", peak {s.peak}, {s.forms} forms)").Append('\n');
                lines++;
                foreach (var c in species) if (c.parent == s) Walk(c, depth + 1);
            }
            foreach (var s in species) if (s.parent == null) Walk(s, 0);
            if (lines >= maxLines) sb.Append("...\n");
            return sb.ToString();
        }
    }
}
