using System;
using System.Collections.Generic;
using Evolution.Organism;

namespace Evolution.Creatures
{
    /// <summary>
    /// A creature's complete heritable description as plain numbers: body plan, its three tissues and its brain.
    /// Stored as a base seed (one int: which starting creature it descends from) plus the few genes that differ from
    /// that base. <see cref="ToForm"/> rebuilds the full creature from it with no Unity objects or asset files.
    /// Seed 0 is the built-in default creature; other bases (from edited tissue assets) are registered when a
    /// population starts and written into save files.
    /// </summary>
    [Serializable]
    public struct LegacyGenome
    {
        public int baseSeed;
        public GeneDelta[] deltas;

        public LegacyGenome(int baseSeed, GeneDelta[] deltas) { this.baseSeed = baseSeed; this.deltas = deltas ?? new GeneDelta[0]; }

        public int DeltaCount => deltas?.Length ?? 0;

        /// <summary>All genes: the base with this genome's deltas applied.</summary>
        public Genes Expand() => CompactGenes.Expand(Base(baseSeed).genes, deltas);

        /// <summary>The old creature (plan, tissues, brain) this genome describes, for the one-time converter (<see cref="Body.BodyConvert.FromCreature(LegacyCreature)"/>).</summary>
        public LegacyCreature ToLegacy()
        {
            var b = Base(baseSeed);
            var g = Expand();
            return new LegacyCreature
            {
                plan = GetPlan(g), gut = g.GetTissue("gut", b.gutName), muscle = g.GetTissue("muscle", b.muscleName), skin = g.GetTissue("skin", b.skinName),
                bone = g.GetTissue("bone", "Bone", TissueDefaults.Bone()), cartilage = g.GetTissue("cartilage", "Cartilage", TissueDefaults.Cartilage()),
                fat = g.GetTissue("fat", "Fat", TissueDefaults.Fat()), chitin = g.GetTissue("chitin", "Chitin", TissueDefaults.Chitin()),
                brain = BrainGenes.Get(g),
            };
        }

        /// <summary>The genome of a full gene set (e.g. a child's mixed genes), against a base.</summary>
        public static LegacyGenome FromGenes(Genes g, int baseSeed) => new LegacyGenome(baseSeed, CompactGenes.Diff(Base(baseSeed).genes, g));

        /// <summary>Shareable text: "base:key=value;..." (exact).</summary>
        public override string ToString() => CompactGenes.Encode(baseSeed, deltas);

        public static bool TryParse(string text, out LegacyGenome g)
        {
            g = default;
            if (!CompactGenes.TryDecode(text, out int b, out var d)) return false;
            g = new LegacyGenome(b, d);
            return true;
        }

        // ---------------- Bases ----------------

        public sealed class BaseInfo
        {
            public int id;
            public Genes genes;
            public string gutName = "Gut", muscleName = "Muscle", skinName = "Skin";
        }

        static readonly Dictionary<int, BaseInfo> Bases = new Dictionary<int, BaseInfo>();

        /// <summary>The founders' brain seed: every base starts from the same instincts unless it says otherwise.</summary>
        public const int FounderBrainSeed = BrainGenes.FounderSeed;

        public static BaseInfo Base(int id)
        {
            if (Bases.TryGetValue(id, out var b)) return b;
            if (id == 0) return RegisterDefault();
            throw new KeyNotFoundException($"Creature genome base {id} is not known (load the save file that defines it).");
        }

        public static bool HasBase(int id) => id == 0 || Bases.ContainsKey(id);

        static BaseInfo RegisterDefault()
        {
            var b = new BaseInfo
            {
                id = 0,
                genes = Flatten(new CreaturePlan(), TissueDefaults.Gut(), TissueDefaults.Muscle(), TissueDefaults.Skin(),
                                CreatureBrain.Founder(new Random(FounderBrainSeed)), TissueDefaults.Bone(), TissueDefaults.Cartilage(),
                                TissueDefaults.Fat(), TissueDefaults.Chitin()),
            };
            Bases[0] = b;
            return b;
        }

        public static Genes Flatten(LegacyCreature f) => Flatten(f.plan, f.gut, f.muscle, f.skin, f.brain, f.bone, f.cartilage, f.fat, f.chitin);

        public static int RegisterBase(Genes genes, string gutName, string muscleName, string skinName)
        {
            ulong h = genes.Hash();
            if (h == Base(0).genes.Hash()) return 0;
            int id = (int)((h ^ (h >> 32)) & 0x7fffffff);
            if (id == 0) id = 1;
            Bases[id] = new BaseInfo
            {
                id = id, genes = genes.Clone(),
                gutName = string.IsNullOrEmpty(gutName) ? "Gut" : gutName,
                muscleName = string.IsNullOrEmpty(muscleName) ? "Muscle" : muscleName,
                skinName = string.IsNullOrEmpty(skinName) ? "Skin" : skinName,
            };
            return id;
        }

        // ---------------- Flatten / rebuild ----------------

        public static Genes Flatten(CreaturePlan plan, Tissue gut, Tissue muscle, Tissue skin, CreatureBrain brain,
                                    Tissue bone, Tissue cartilage, Tissue fat, Tissue chitin)
        {
            var g = new Genes();
            g.Put("plan.length", plan.length);
            g.Put("plan.radius", plan.radius);
            g.Put("plan.gut", plan.gutFraction);
            g.Put("plan.muscle", plan.muscleFraction);
            g.Put("plan.mouth", plan.mouthOpening);
            g.Put("plan.joints.n", plan.joints.Count);
            for (int i = 0; i < plan.joints.Count; i++)
            {
                var j = plan.joints[i];
                g.Put($"plan.joint.{i}.position", j.position);
                g.Put($"plan.joint.{i}.maxBend", j.maxBend);
                g.Put($"plan.joint.{i}.bendLength", j.bendLength);
            }
            // Optional layers (0 = absent) and one shape per segment (missing entries count as plain).
            g.Put("plan.bone", plan.boneThickness);
            g.Put("plan.cartilage", plan.cartilageThickness);
            g.Put("plan.fat", plan.fatThickness);
            g.Put("plan.chitin", plan.chitinThickness);
            for (int s = 0; s < plan.SegmentCount; s++)
            {
                var sh = plan.Segment(s);
                g.Put($"plan.seg.{s}.radius", sh.radius);
                g.Put($"plan.seg.{s}.muscle", sh.muscle);
                g.Put($"plan.seg.{s}.fat", sh.fat);
                g.Put($"plan.seg.{s}.armour", sh.armour);
            }
            // Organs, mouth shape and limbs (old saves' claws and weapons are ignored: Phase 20 step 194).
            g.Put("plan.eyes", plan.eyeSize);
            g.Put("plan.heart", plan.heartSize);
            g.Put("plan.mouth.sharp", plan.mouthSharpness);
            g.Put("plan.eyes.side", plan.eyeAngle);
            g.Put("plan.toxin", plan.toxin);
            g.Put("plan.skin.hue", plan.skinHue);
            g.Put("plan.skin.shade", plan.skinShade);
            g.Put("plan.birth", plan.birthSize);
            int nl = plan.limbs?.Count ?? 0;
            g.Put("plan.limbs.n", nl);
            for (int i = 0; i < nl; i++)
            {
                var l = plan.limbs[i];
                string k = $"plan.limb.{i}.";
                g.Put(k + "position", l.position); g.Put(k + "angle", l.angle); g.Put(k + "sweep", l.sweep);
                g.Put(k + "paired", l.paired ? 1 : 0); g.Put(k + "parts", l.parts); g.Put(k + "length", l.length);
                g.Put(k + "thickness", l.thickness); g.Put(k + "taper", l.taper); g.Put(k + "bend", l.maxBend);
            }
            g.PutTissue("gut", gut);
            g.PutTissue("muscle", muscle);
            g.PutTissue("skin", skin);
            g.PutTissue("bone", bone);
            g.PutTissue("cartilage", cartilage);
            g.PutTissue("fat", fat);
            g.PutTissue("chitin", chitin);
            BrainGenes.Put(g, brain);
            return g;
        }

        public static CreaturePlan GetPlan(Genes g)
        {
            var d = new CreaturePlan();
            var p = new CreaturePlan
            {
                length = g.F("plan.length", d.length),
                radius = g.F("plan.radius", d.radius),
                gutFraction = g.F("plan.gut", d.gutFraction),
                muscleFraction = g.F("plan.muscle", d.muscleFraction),
                mouthOpening = g.F("plan.mouth", d.mouthOpening),
                joints = new List<JointDef>(),
            };
            int n = g.I("plan.joints.n", 1);
            for (int i = 0; i < n; i++)
            {
                var j = new JointDef();
                j.position = g.F($"plan.joint.{i}.position", j.position);
                j.maxBend = g.F($"plan.joint.{i}.maxBend", j.maxBend);
                j.bendLength = g.F($"plan.joint.{i}.bendLength", j.bendLength);
                p.joints.Add(j);
            }
            p.boneThickness = g.F("plan.bone", 0f);
            p.cartilageThickness = g.F("plan.cartilage", 0f);
            p.fatThickness = g.F("plan.fat", 0f);
            p.chitinThickness = g.F("plan.chitin", 0f);
            for (int s = 0; s < p.SegmentCount; s++)
                p.segments.Add(new SegmentShape
                {
                    radius = g.F($"plan.seg.{s}.radius", 1f), muscle = g.F($"plan.seg.{s}.muscle", 1f),
                    fat = g.F($"plan.seg.{s}.fat", 1f), armour = g.F($"plan.seg.{s}.armour", 1f),
                });
            p.eyeSize = g.F("plan.eyes", d.eyeSize);
            p.heartSize = g.F("plan.heart", d.heartSize);
            p.mouthSharpness = g.F("plan.mouth.sharp", d.mouthSharpness);
            p.eyeAngle = g.F("plan.eyes.side", d.eyeAngle);
            p.toxin = g.F("plan.toxin", d.toxin);
            p.skinHue = g.F("plan.skin.hue", d.skinHue);
            p.skinShade = g.F("plan.skin.shade", d.skinShade);
            p.birthSize = g.F("plan.birth", d.birthSize);
            int nl = g.I("plan.limbs.n", 0);
            for (int i = 0; i < nl; i++)
            {
                var l = new LimbDef();
                string k = $"plan.limb.{i}.";
                l.position = g.F(k + "position", l.position); l.angle = g.F(k + "angle", l.angle); l.sweep = g.F(k + "sweep", l.sweep);
                l.paired = g.I(k + "paired", 1) != 0; l.parts = g.I(k + "parts", l.parts); l.length = g.F(k + "length", l.length);
                l.thickness = g.F(k + "thickness", l.thickness); l.taper = g.F(k + "taper", l.taper); l.maxBend = g.F(k + "bend", l.maxBend);
                p.limbs.Add(l);
            }
            return p;
        }

        public static CreatureBrain GetBrain(Genes g) => BrainGenes.Get(g);
    }

    /// <summary>
    /// Phase 33 (step 219): an old-style creature (worm plan, layer tissues, brain), only ever read from an old save or seed
    /// string and turned once into a body graph (<see cref="Body.BodyConvert.FromCreature(LegacyCreature)"/>). Nothing in the
    /// simulation runs on it.
    /// </summary>
    public class LegacyCreature
    {
        public CreaturePlan plan;
        public Organism.Tissue gut, muscle, skin, bone, cartilage, fat, chitin;
        public CreatureBrain brain;
        public LegacyBody Build() => LegacyBody.Build(plan, gut, muscle, skin, bone, cartilage, fat, chitin);
        /// <summary>The old built-in default creature (genome base 0).</summary>
        public static LegacyCreature Default() => new LegacyGenome(0, null).ToLegacy();
    }
}
