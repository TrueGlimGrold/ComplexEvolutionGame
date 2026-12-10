using Evolution.Creatures;
using Evolution.Organism;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Phase 33: the checks that varied an old-style worm plan now build the same creature as a body (through the same one-way
    /// conversion old saves and seed strings use). Nothing in the simulation uses old-style creatures any more.
    /// </summary>
    public static class OldBodies
    {
        /// <summary>The built-in moving founder.</summary>
        public static CreatureForm Default() => CreatureForm.FromGraph(Body.Founders.Mover());

        /// <summary>The old default creature's plan and tissues, to vary (then <see cref="Build"/>).</summary>
        public static LegacyCreature Classic() => LegacyCreature.Default();

        public static CreatureForm Build(LegacyCreature c) => CreatureForm.FromLegacy(c);

        /// <summary>The body's tissue that came from the old creature's muscle (or gut, skin) layer, to change in a check (then Rebuild).</summary>
        public static Tissue Muscle(CreatureForm f) => f.graph.tissues.Find(t => t.name == Classic().muscle.name);
        public static Tissue Gut(CreatureForm f) => CreatureBody.DigestingTissue(f.graph, f.stats);
        public static Tissue Skin(CreatureForm f) => f.body.outer;

        /// <summary>An old-style creature from a plan and tissues, as a body.</summary>
        public static CreatureForm Create(CreaturePlan plan, Tissue gut, Tissue muscle, Tissue skin, CreatureBrain brain = null, bool register = true,
                                          Tissue bone = null, Tissue cartilage = null, Tissue fat = null, Tissue chitin = null) =>
            CreatureForm.FromLegacy(new LegacyCreature { plan = plan, gut = gut, muscle = muscle, skin = skin, brain = brain, bone = bone ?? TissueDefaults.Bone(), cartilage = cartilage ?? TissueDefaults.Cartilage(), fat = fat ?? TissueDefaults.Fat(), chitin = chitin ?? TissueDefaults.Chitin() });

        public static CreatureForm Create(CreaturePlan plan, TissueMaterial gut, TissueMaterial muscle, TissueMaterial skin) =>
            Create(plan, gut.ToTissue(), muscle.ToTissue(), skin.ToTissue());
    }
}
