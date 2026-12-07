using System.Collections.Generic;
using Evolution.Organism;
using Evolution.Tree;
using UnityEngine;

namespace Evolution.Sim
{
    public enum LifeStage { Baby = 0, Adolescent = 1, Adult = 2, Elder = 3 }

    // Storm, Disaster and Culled no longer happen (wind and the god tools were removed, steps 174 and 178). They stay so old saves load.
    public enum DeathCause { Shade, Starvation, Drought, Storm, Pests, Toxins, OldAge, Collapse, Eaten, Malnutrition, Cold, Heat, Disaster, Culled }

    public static class DeathCauses
    {
        public const int Count = 14;
    }

    /// <summary>A tree line: everything descended from one founder.</summary>
    public class Line
    {
        public int id;
        public string name;
        public Color color;
        public Variant founder;
        public int alive, peakAlive, totalBorn, variantCount, maxGeneration;
        public float extinctDay = -1f;
        public readonly List<int> popHistory = new List<int>();
        public bool Extinct => extinctDay >= 0f;
    }

    /// <summary>
    /// One genotype. Every mutation creates a new variant; all trees of a variant share identical DNA.
    /// </summary>
    public class Variant
    {
        public int id;
        public string name;
        public Line line;
        public Variant parent;
        public readonly List<Variant> children = new List<Variant>();
        public int generation;
        public string mutation;          // what changed relative to the parent
        public float bornDay, extinctDay = -1f;
        public int alive, peakAlive, totalBorn, reachedAdult, reproductions, offspring;
        public readonly int[] deaths = new int[DeathCauses.Count];
        public float[] traits;           // snapshot of all trait values (kept after extinction)
        public bool announcedSpread;

        public TreeDNA dna;              // null once extinct
        /// <summary>Compact genome (base seed + deltas); kept after extinction, so any variant can be rebuilt.</summary>
        public TreeSeedGenome code;
        public StageBody[] bodies;       // Baby, Adolescent, Adult (elder shares the adult body)
        public VariantStats stats;

        public bool Extinct => extinctDay >= 0f;
        public StageBody Body(LifeStage s) => bodies[Mathf.Min((int)s, 2)];

        public void Build(SimSettings settings)
        {
            dna.Recalculate();
            var adult = StageBody.Build(dna, LifeStage.Adult, 1f, null);
            bodies = new[]
            {
                StageBody.Build(dna, LifeStage.Baby, settings.babyCost, adult),
                StageBody.Build(dna, LifeStage.Adolescent, settings.adolescentCost, adult),
                adult,
            };
            stats = VariantStats.From(dna, adult, settings);
            traits = Traits.Snapshot(dna);
            code = dna.Code();
        }

        public void Retire(float day)
        {
            extinctDay = day;
            dna?.Destroy();
            dna = null;
            bodies = null;
        }
    }

    /// <summary>Per-variant numbers the simulation needs every tick, precomputed from DNA.</summary>
    public struct VariantStats
    {
        public float leafLightAbsorb, lightSense;
        public float rootWaterAbsorb, moistureSense;
        public float regen;                       // mass-weighted regeneration rate
        public float toxinResist, neutralization, chemicalSense;
        public float elderAge, elderDuration;     // days
        public float leafAreaFrac, rootAreaFrac, barkAreaFrac;
        public float leafHard, rootHard, barkHard; // density-adjusted hardness
        public float barkTensile, barkTough, barkElastic, barkGravity, barkDensityFactor, barkDensity;
        public float rootGrip, rootGravity, rootDensityFactor;
        public float leafTough;
        /// <summary>Root uptake of each of <see cref="TreeSoil.Nutrients"/> compared to the default root (competes for scarce nutrients).</summary>
        public float[] rootAffinity;
        /// <summary>0..1: how well leaves and bark resist frost (tough leaves, insulating low-conductivity bark).</summary>
        public float frostResist;

        public static VariantStats From(TreeDNA d, StageBody adult, SimSettings s)
        {
            var v = new VariantStats();
            var L = d.leaves; var R = d.roots; var B = d.bark;
            v.leafLightAbsorb = L.GetAbsorption(Nutrient.Sunlight);
            v.lightSense = L.GetSense(Sense.Light);
            v.rootWaterAbsorb = R.GetAbsorption(Nutrient.Water);
            v.moistureSense = R.GetSense(Sense.Moisture);

            float mr = adult.roots.mass, mb = adult.bark.mass, ml = adult.leaves.mass, mt = Mathf.Max(1e-4f, mr + mb + ml);
            v.regen = (R.regenerationRate * mr + B.regenerationRate * mb + L.regenerationRate * ml) / mt;
            float life = (R.lifespanDays * mr + B.lifespanDays * mb + L.lifespanDays * ml) / mt;
            v.elderAge = life * s.elderLifespanFactor;
            v.elderDuration = Mathf.Max(30f, v.elderAge * s.elderDurationFactor * (1f + 10f * v.regen));

            v.toxinResist = (R.chemicalResistance.poison + R.chemicalResistance.salt + R.chemicalResistance.acid) / 3f;
            v.neutralization = R.neutralization;
            v.chemicalSense = R.GetSense(Sense.Chemical);

            float ar = adult.roots.effectiveSurfaceArea, ab = adult.bark.effectiveSurfaceArea, al = adult.leaves.effectiveSurfaceArea;
            float at = Mathf.Max(1e-4f, ar + ab + al);
            v.rootAreaFrac = ar / at; v.barkAreaFrac = ab / at; v.leafAreaFrac = al / at;
            v.leafHard = L.hardness * Mathf.Sqrt(L.density / 700f);
            v.rootHard = R.hardness * Mathf.Sqrt(R.density / 950f);
            v.barkHard = B.hardness * Mathf.Sqrt(B.density / 650f);

            v.barkDensityFactor = Mathf.Sqrt(B.density / 650f);
            v.barkDensity = B.density;
            v.barkTensile = B.tensileStrength;
            v.barkTough = B.toughness;
            v.barkElastic = B.elasticity;
            v.barkGravity = B.GetSense(Sense.Gravity);
            v.rootGrip = R.grip;
            v.rootGravity = R.GetSense(Sense.Gravity);
            v.rootDensityFactor = Mathf.Sqrt(R.density / 950f);
            v.leafTough = L.toughness * Mathf.Sqrt(L.density / 700f);
            v.rootAffinity = new float[TreeSoil.Count];
            for (int k = 0; k < TreeSoil.Count; k++)
                v.rootAffinity[k] = R.GetAbsorption(TreeSoil.Nutrients[k]) / TreeSoil.ReferenceRootAbsorption(k);
            v.frostResist = 0.5f * Mathf.Clamp01(v.leafTough / 10f) + 0.5f * (1f - B.thermalConductivity / (B.thermalConductivity + 0.12f));
            return v;
        }
    }

    /// <summary>Geometry, mass, cost and footprint of a variant at one life stage.</summary>
    public class StageBody
    {
        public LifeStage stage;
        public TreeSkeleton skeleton;
        public LayerStats roots, bark, leaves;
        public float mass, cost;
        public float energyUpkeep, waterUpkeep, turnover; // per day
        public float height, canopyHeight, crownRadius, rootRadius, stemRadius;
        public Vector2 crownOffset;
        public float crownProjectedArea, rootPlateArea;
        public float lowestLeaf;   // height of the lowest leaves above the ground
        /// <summary>kg per day of each of <see cref="TreeSoil.Nutrients"/> the tissues use (real amounts; the soil sees them scaled).</summary>
        public float[] nutrientNeed;
        /// <summary>kg of each of <see cref="TreeSoil.Nutrients"/> in the whole body (what it gives back when it rots).</summary>
        public float[] nutrientContent;

        public static StageBody Build(TreeDNA dna, LifeStage stage, float costFraction, StageBody adult)
        {
            var g = StageGenome(dna.genome, stage);
            var skel = TreeSkeleton.Generate(g);
            var body = new StageBody { stage = stage, skeleton = skel };
            body.Measure(dna);

            if (adult != null && body.cost > 1e-4f)
            {
                // Scale until it costs exactly the target fraction of the adult.
                float k = Mathf.Clamp(Mathf.Pow(costFraction * adult.cost / body.cost, 1f / 3f), 0.1f, 2f);
                skel.Scale(k);
                body.Measure(dna);
            }
            return body;
        }

        /// <summary>
        /// Young trees have sapling proportions (shorter, thinner, fewer branches/twigs/roots);
        /// the result is then scaled so its cost is exactly the stage's fraction of the adult.
        /// </summary>
        static TreeGenome StageGenome(TreeGenome g, LifeStage stage)
        {
            if (stage >= LifeStage.Adult) return g;
            var s = g.Clone();
            bool baby = stage == LifeStage.Baby;
            s.height = g.height * (baby ? 0.55f : 0.78f);
            s.trunkRadius = g.trunkRadius * (baby ? 0.6f : 0.8f);
            s.leafClumpRadius = g.leafClumpRadius * (baby ? 0.7f : 0.85f);
            s.rootLength = g.rootLength * (baby ? 0.6f : 0.8f);
            s.rootDepth = g.rootDepth * (baby ? 0.6f : 0.8f);
            s.branchCount = g.branchCount == 0 ? 0 : Mathf.Max(1, Mathf.RoundToInt(g.branchCount * (baby ? 0.5f : 0.75f)));
            s.twigsPerBranch = baby ? 0 : Mathf.Max(0, g.twigsPerBranch - 1);
            s.rootCount = Mathf.Max(Mathf.Min(2, g.rootCount), Mathf.RoundToInt(g.rootCount * (baby ? 0.6f : 0.8f)));
            return s;
        }

        void Measure(TreeDNA dna)
        {
            var geo = TreeMeasure.Measure(skeleton, dna.genome.foliageFill);
            roots = LayerStats.Compute(dna.roots, geo.rootVolume, geo.rootArea);
            bark = LayerStats.Compute(dna.bark, geo.barkVolume, geo.barkArea);
            leaves = LayerStats.Compute(dna.leaves, geo.leafVolume, geo.leafArea);
            mass = roots.mass + bark.mass + leaves.mass;
            cost = roots.mass * dna.roots.buildCostPerKg + bark.mass * dna.bark.buildCostPerKg + leaves.mass * dna.leaves.buildCostPerKg;
            energyUpkeep = roots.mass * dna.roots.energyUpkeepPerKg + bark.mass * dna.bark.energyUpkeepPerKg + leaves.mass * dna.leaves.energyUpkeepPerKg;
            // Defences against creatures: thorns and leaf poison cost upkeep (squared: a little is cheap, a lot is dear).
            float th = dna.genome.thorns, tox = dna.genome.leafToxin;
            if (th > 0f || tox > 0f)
                energyUpkeep += bark.mass * dna.bark.energyUpkeepPerKg * 0.6f * th * th + leaves.mass * dna.leaves.energyUpkeepPerKg * 0.6f * tox * tox;
            waterUpkeep = roots.mass * dna.roots.waterUpkeepPerKg + bark.mass * dna.bark.waterUpkeepPerKg + leaves.mass * dna.leaves.waterUpkeepPerKg;
            // Tissue wears out and has to be rebuilt: short-lived tissue costs more over time.
            turnover = roots.mass * dna.roots.buildCostPerKg / dna.roots.lifespanDays
                     + bark.mass * dna.bark.buildCostPerKg / dna.bark.lifespanDays
                     + leaves.mass * dna.leaves.buildCostPerKg / dna.leaves.lifespanDays;

            nutrientNeed = new float[TreeSoil.Count];
            nutrientContent = new float[TreeSoil.Count];
            for (int k = 0; k < TreeSoil.Count; k++)
            {
                var nut = TreeSoil.Nutrients[k];
                nutrientNeed[k] = roots.mass * dna.roots.GetMaintenance(nut) + bark.mass * dna.bark.GetMaintenance(nut) + leaves.mass * dna.leaves.GetMaintenance(nut);
                nutrientContent[k] = roots.mass * dna.roots.GetComposition(nut) + bark.mass * dna.bark.GetComposition(nut) + leaves.mass * dna.leaves.GetComposition(nut);
            }
            height = 0f; float wsum = 0f; float cy = 0f; Vector2 cxz = Vector2.zero;
            foreach (var n in skeleton.nodes) if (n.layer == TreeLayer.Bark) height = Mathf.Max(height, n.position.y);
            foreach (var l in skeleton.leaves)
            {
                float w = l.radius * l.radius;
                wsum += w; cy += l.center.y * w; cxz += new Vector2(l.center.x, l.center.z) * w;
                height = Mathf.Max(height, l.center.y + l.radius);
            }
            if (wsum > 0f) { canopyHeight = cy / wsum; crownOffset = cxz / wsum; }
            else { canopyHeight = height; crownOffset = Vector2.zero; }

            lowestLeaf = float.MaxValue;
            foreach (var l in skeleton.leaves) lowestLeaf = Mathf.Min(lowestLeaf, l.center.y - l.radius);
            if (skeleton.leaves.Count == 0) lowestLeaf = height;

            crownRadius = 0.3f;
            foreach (var l in skeleton.leaves)
                crownRadius = Mathf.Max(crownRadius, Vector2.Distance(new Vector2(l.center.x, l.center.z), crownOffset) + l.radius * 0.9f);
            rootRadius = 0.5f;
            foreach (var n in skeleton.nodes)
                if (n.layer == TreeLayer.Roots) rootRadius = Mathf.Max(rootRadius, new Vector2(n.position.x, n.position.z).magnitude);

            stemRadius = skeleton.nodes[0].radius / 1.2f;
            crownProjectedArea = Mathf.PI * crownRadius * crownRadius;
            rootPlateArea = roots.geometricSurfaceArea;
        }
    }
}
