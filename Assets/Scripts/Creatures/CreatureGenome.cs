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
    public struct CreatureGenome
    {
        public int baseSeed;
        public GeneDelta[] deltas;

        public CreatureGenome(int baseSeed, GeneDelta[] deltas) { this.baseSeed = baseSeed; this.deltas = deltas ?? new GeneDelta[0]; }

        public int DeltaCount => deltas?.Length ?? 0;

        /// <summary>All genes: the base with this genome's deltas applied.</summary>
        public Genes Expand() => CompactGenes.Expand(Base(baseSeed).genes, deltas);

        /// <summary>Builds the full creature (plan, tissues, brain, body) from this genome.</summary>
        public CreatureForm ToForm()
        {
            var b = Base(baseSeed);
            var g = Expand();
            var f = CreatureForm.Create(GetPlan(g), g.GetTissue("gut", b.gutName), g.GetTissue("muscle", b.muscleName),
                                        g.GetTissue("skin", b.skinName), GetBrain(g), false,
                                        g.GetTissue("bone", "Bone", TissueDefaults.Bone()), g.GetTissue("cartilage", "Cartilage", TissueDefaults.Cartilage()),
                                        g.GetTissue("fat", "Fat", TissueDefaults.Fat()), g.GetTissue("chitin", "Chitin", TissueDefaults.Chitin()));
            f.genome = new CreatureGenome(baseSeed, (GeneDelta[])deltas?.Clone());
            return f;
        }

        /// <summary>The genome of a form, against the base it descends from.</summary>
        public static CreatureGenome Of(CreatureForm f, int baseSeed) =>
            new CreatureGenome(baseSeed, CompactGenes.Diff(Base(baseSeed).genes, Flatten(f)));

        /// <summary>The genome of a full gene set (e.g. a child's mixed genes), against a base.</summary>
        public static CreatureGenome FromGenes(Genes g, int baseSeed) => new CreatureGenome(baseSeed, CompactGenes.Diff(Base(baseSeed).genes, g));

        /// <summary>Shareable text: "base:key=value;..." (exact).</summary>
        public override string ToString() => CompactGenes.Encode(baseSeed, deltas);

        public static bool TryParse(string text, out CreatureGenome g)
        {
            g = default;
            if (!CompactGenes.TryDecode(text, out int b, out var d)) return false;
            g = new CreatureGenome(b, d);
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
        public const int FounderBrainSeed = 1234;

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

        /// <summary>Registers a starting creature and returns its base seed (0 if it is identical to the built-in default).</summary>
        public static int RegisterBase(CreatureForm f) => RegisterBase(Flatten(f), f.gut.name, f.muscle.name, f.skin.name);

        public static Genes Flatten(CreatureForm f) => Flatten(f.plan, f.gut, f.muscle, f.skin, f.brain, f.bone, f.cartilage, f.fat, f.chitin);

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
            // Organs, mouth shape, limbs and weapons.
            g.Put("plan.eyes", plan.eyeSize);
            g.Put("plan.nose", plan.noseSize);
            g.Put("plan.heart", plan.heartSize);
            g.Put("plan.mouth.sharp", plan.mouthSharpness);
            g.Put("plan.eyes.side", plan.eyeAngle);
            g.Put("plan.camouflage", plan.camouflage);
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
                g.Put(k + "thickness", l.thickness); g.Put(k + "taper", l.taper); g.Put(k + "bend", l.maxBend); g.Put(k + "claw", l.claw);
            }
            int nw = plan.weapons?.Count ?? 0;
            g.Put("plan.weapons.n", nw);
            for (int i = 0; i < nw; i++)
            {
                var w = plan.weapons[i];
                string k = $"plan.weapon.{i}.";
                g.Put(k + "kind", (int)w.kind); g.Put(k + "position", w.position); g.Put(k + "angle", w.angle);
                g.Put(k + "paired", w.paired ? 1 : 0); g.Put(k + "length", w.length); g.Put(k + "sharp", w.sharpness);
            }
            g.PutTissue("gut", gut);
            g.PutTissue("muscle", muscle);
            g.PutTissue("skin", skin);
            g.PutTissue("bone", bone);
            g.PutTissue("cartilage", cartilage);
            g.PutTissue("fat", fat);
            g.PutTissue("chitin", chitin);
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
            p.noseSize = g.F("plan.nose", d.noseSize);
            p.heartSize = g.F("plan.heart", d.heartSize);
            p.mouthSharpness = g.F("plan.mouth.sharp", d.mouthSharpness);
            p.eyeAngle = g.F("plan.eyes.side", d.eyeAngle);
            p.camouflage = g.F("plan.camouflage", d.camouflage);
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
                l.claw = g.F(k + "claw", 0f);
                p.limbs.Add(l);
            }
            int nw = g.I("plan.weapons.n", 0);
            for (int i = 0; i < nw; i++)
            {
                var w = new WeaponDef();
                string k = $"plan.weapon.{i}.";
                w.kind = (WeaponKind)g.I(k + "kind", 0); w.position = g.F(k + "position", w.position); w.angle = g.F(k + "angle", w.angle);
                w.paired = g.I(k + "paired", 1) != 0; w.length = g.F(k + "length", w.length); w.sharpness = g.F(k + "sharp", w.sharpness);
                p.weapons.Add(w);
            }
            return p;
        }

        public static CreatureBrain GetBrain(Genes g)
        {
            // No brain genes, or genes of the old mode brain (before Phase 16): the founders' instincts.
            int v = g.I("brain.v", 1);
            if (!g.Has("brain.hidden") || (v != CreatureBrain.Version && v != 2)) return CreatureBrain.Founder(new Random(FounderBrainSeed));
            // Version 2 (before 2026-12-07) had one input fewer: its rows are read with the old width, and the new input starts at 0.
            int stride = v == 2 ? CreatureBrain.InputsV2 : CreatureBrain.Inputs;
            var b = new CreatureBrain { direct = new float[CreatureBrain.Outputs * CreatureBrain.Inputs] };
            for (int o = 0; o < CreatureBrain.Outputs; o++)
                for (int i = 0; i < stride; i++) b.direct[o * CreatureBrain.Inputs + i] = g.F($"brain.d.{o * stride + i}", 0f);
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
