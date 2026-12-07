using System;
using System.Collections.Generic;
using UnityEngine;

namespace Evolution.Tree
{
    public enum TreeLayer { Roots = 0, Bark = 1, Leaves = 2 }

    /// <summary>
    /// The heritable shape parameters of a tree. All of the geometry comes from these,
    /// so mutation/evolution later only has to change these numbers.
    /// </summary>
    [Serializable]
    public class TreeGenome
    {
        public int seed = 12345;

        [Header("Trunk")]
        [Min(0.5f)] public float height = 6f;
        [Min(0.02f)] public float trunkRadius = 0.28f;
        [Range(2, 10)] public int trunkSegments = 5;
        [Range(0, 1)] public float trunkWobble = 0.25f;

        [Header("Branches")]
        [Range(0, 16)] public int branchCount = 7;
        [Tooltip("Fraction of the height where branching starts.")]
        [Range(0.1f, 0.9f)] public float branchStart = 0.36f;
        [Tooltip("Angle from vertical, degrees.")]
        [Range(10, 90)] public float branchAngle = 52f;
        [Range(0.1f, 1f)] public float branchLength = 0.5f;
        [Range(1, 6)] public int branchSegments = 3;
        [Range(0, 4)] public int twigsPerBranch = 2;
        [Range(0.1f, 1f)] public float twigLength = 0.5f;

        [Header("Leaves")]
        [Min(0.1f)] public float leafClumpRadius = 1f;
        [Tooltip("Fraction of a leaf clump's volume that is actually leaf tissue (the rest is air).")]
        [Range(0.001f, 0.2f)] public float foliageFill = 0.002f;

        [Header("Roots")]
        [Range(0, 12)] public int rootCount = 6;
        [Min(0.1f)] public float rootLength = 2.6f;
        [Min(0.05f)] public float rootDepth = 1.1f;
        [Range(2, 6)] public int rootSegments = 4;

        [Header("Reproduction")]
        [Tooltip("How far offspring land, in metres.")]
        [Min(0.5f)] public float seedDispersal = 7f;
        [Tooltip("Thorns on the bark (0 = none): they wound a creature that bites the bark. Cost bark upkeep.")]
        [Range(0f, 1f)] public float thorns = 0f;
        [Tooltip("Poison in the leaves (0 = none): it sickens a creature that eats them. Costs leaf upkeep.")]
        [Range(0f, 1f)] public float leafToxin = 0f;

        public TreeGenome Clone() => (TreeGenome)MemberwiseClone();
    }

    [Serializable]
    public struct TreeNode
    {
        public Vector3 position;   // local space, metres
        public float radius;       // metres
        public int parent;         // -1 for the trunk base
        public TreeLayer layer;
        public int depth;          // 0 trunk/roots, 1 branch, 2 twig
    }

    [Serializable]
    public struct LeafClump
    {
        public Vector3 center;
        public float radius;
        public int node;           // the branch tip it hangs from
    }

    /// <summary>A run of nodes drawn as one tube.</summary>
    public class TreeChain
    {
        public int attach = -1;        // node this chain grows from (-1 = none)
        public bool hasStartRing;      // true: tube starts at start/startRadius on the parent before reaching nodes[0]
        public Vector3 start;
        public float startRadius;
        public List<int> nodes = new List<int>();
    }

    /// <summary>
    /// A small node graph that the simulation works on. The default tree has ~60 nodes and ~22 leaf clumps.
    /// The meshes are only a picture of this graph.
    /// </summary>
    [Serializable]
    public class TreeSkeleton
    {
        public List<TreeNode> nodes = new List<TreeNode>();
        public List<LeafClump> leaves = new List<LeafClump>();
        [NonSerialized] public List<TreeChain> chains = new List<TreeChain>();

        const float GoldenAngle = 137.508f;

        public static TreeSkeleton Generate(TreeGenome g)
        {
            var s = new TreeSkeleton();
            var rng = new System.Random(g.seed);
            float Rand(float a, float b) => a + (float)rng.NextDouble() * (b - a);

            // --- Trunk ---------------------------------------------------------------
            var trunk = new List<int>();
            Vector3 lean = new Vector3(Rand(-1, 1), 0, Rand(-1, 1)) * g.trunkWobble * 0.08f;
            for (int i = 0; i <= g.trunkSegments; i++)
            {
                float t = i / (float)g.trunkSegments;
                Vector3 wobble = new Vector3(Rand(-1, 1), 0, Rand(-1, 1)) * g.trunkWobble * 0.12f * t;
                Vector3 p = new Vector3(0, t * g.height, 0) + lean * (t * t * g.height) + wobble;
                float r = g.trunkRadius * Mathf.Lerp(1f, 0.22f, Mathf.Pow(t, 0.8f));
                if (i == 0) r *= 1.2f; // base flare
                trunk.Add(s.Add(p, r, i == 0 ? -1 : trunk[i - 1], TreeLayer.Bark, 0));
            }
            s.chains.Add(new TreeChain { nodes = trunk });
            int top = trunk[trunk.Count - 1];
            s.AddClump(top, s.nodes[top].position + Vector3.up * g.leafClumpRadius * 0.45f, g.leafClumpRadius * 1.1f);

            // --- Branches --------------------------------------------------------------
            float azimuth0 = Rand(0, 360);
            for (int b = 0; b < g.branchCount; b++)
            {
                float t = g.branchCount == 1 ? 0.5f : b / (float)(g.branchCount - 1);
                float h = Mathf.Lerp(g.branchStart, 0.9f, t) * g.height;
                int attach = s.NodeAtHeight(trunk, h, out Vector3 attachPos, out float attachR);

                float az = (azimuth0 + b * GoldenAngle + Rand(-15, 15)) * Mathf.Deg2Rad;
                float tilt = (g.branchAngle + Mathf.Lerp(12f, -14f, t) + Rand(-6, 6)) * Mathf.Deg2Rad;
                Vector3 dir = new Vector3(Mathf.Sin(tilt) * Mathf.Cos(az), Mathf.Cos(tilt), Mathf.Sin(tilt) * Mathf.Sin(az));
                float length = g.height * g.branchLength * Mathf.Lerp(1f, 0.45f, t) * Rand(0.85f, 1.1f);
                float r0 = Mathf.Min(attachR * 0.6f, g.trunkRadius * 0.45f);

                var branch = s.GrowChain(attach, attachPos, dir, length, r0, r0 * 0.25f, g.branchSegments, 1, 0.18f, Rand);
                s.AddClump(branch[branch.Count - 1], s.Tip(branch, g.leafClumpRadius * 0.35f), g.leafClumpRadius * Rand(0.9f, 1.15f));

                // Twigs grow sideways off the branch, alternating sides.
                for (int k = 0; k < g.twigsPerBranch; k++)
                {
                    int idx = Mathf.Clamp((k + 1) * branch.Count / (g.twigsPerBranch + 1), 0, branch.Count - 1);
                    var from = s.nodes[branch[idx]];
                    Vector3 along = (from.position - s.nodes[from.parent].position).normalized;
                    Vector3 side = Vector3.Cross(along, Vector3.up).normalized * (k % 2 == 0 ? 1 : -1);
                    Vector3 tdir = (along * 0.6f + side * 0.8f + Vector3.up * 0.5f).normalized;
                    float tl = length * g.twigLength * Rand(0.8f, 1.1f);
                    float tr = from.radius * 0.6f;
                    var twig = s.GrowChain(branch[idx], from.position, tdir, tl, tr, tr * 0.4f, 2, 2, 0.25f, Rand);
                    s.AddClump(twig[twig.Count - 1], s.Tip(twig, g.leafClumpRadius * 0.3f), g.leafClumpRadius * Rand(0.75f, 0.95f));
                }
            }

            // --- Roots -----------------------------------------------------------------
            float rootAz0 = Rand(0, 360);
            for (int r = 0; r < g.rootCount; r++)
            {
                float az = (rootAz0 + r * 360f / g.rootCount + Rand(-18, 18)) * Mathf.Deg2Rad;
                Vector3 outDir = new Vector3(Mathf.Cos(az), 0, Mathf.Sin(az));
                float len = g.rootLength * Rand(0.8f, 1.15f);
                float rr = g.trunkRadius * 0.55f;

                // A collar inside the trunk, a buttress that breaks the surface, then down into the soil.
                var chain = new List<int>();
                int prev = s.Add(outDir * g.trunkRadius * 0.25f + Vector3.up * g.trunkRadius * 2.2f, rr, trunk[0], TreeLayer.Roots, 0);
                chain.Add(prev);
                prev = s.Add(outDir * (g.trunkRadius + len * 0.18f) + Vector3.up * 0.04f, rr * 0.7f, prev, TreeLayer.Roots, 0);
                chain.Add(prev);
                for (int i = 1; i <= g.rootSegments; i++)
                {
                    float t = i / (float)g.rootSegments;
                    Vector3 wander = Vector3.Cross(outDir, Vector3.up) * Rand(-1, 1) * len * 0.04f * t;
                    Vector3 p = outDir * (g.trunkRadius + len * Mathf.Lerp(0.18f, 1f, t)) + wander
                              + Vector3.down * g.rootDepth * Mathf.Pow(t, 1.4f);
                    prev = s.Add(p, Mathf.Lerp(rr * 0.7f, 0.015f, Mathf.Pow(t, 0.7f)), prev, TreeLayer.Roots, 0);
                    chain.Add(prev);
                }
                s.chains.Add(new TreeChain { attach = trunk[0], nodes = chain });
            }
            return s;
        }

        /// <summary>Uniformly scales the whole tree (volumes scale by k^3, areas by k^2).</summary>
        public void Scale(float k)
        {
            for (int i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                n.position *= k; n.radius *= k;
                nodes[i] = n;
            }
            for (int i = 0; i < leaves.Count; i++)
            {
                var l = leaves[i];
                l.center *= k; l.radius *= k;
                leaves[i] = l;
            }
            foreach (var c in chains) { c.start *= k; c.startRadius *= k; }
        }

        List<int> GrowChain(int attach, Vector3 start, Vector3 dir, float length, float r0, float r1,
                            int segments, int depth, float upwardBias, Func<float, float, float> rand)
        {
            var chain = new List<int>();
            Vector3 p = start;
            int prev = attach;
            float step = length / segments;
            for (int i = 1; i <= segments; i++)
            {
                dir = (dir + Vector3.up * upwardBias + new Vector3(rand(-1, 1), rand(-0.5f, 0.5f), rand(-1, 1)) * 0.12f).normalized;
                p += dir * step;
                prev = Add(p, Mathf.Lerp(r0, r1, i / (float)segments), prev, TreeLayer.Bark, depth);
                chain.Add(prev);
            }
            chains.Add(new TreeChain { attach = attach, hasStartRing = true, start = start, startRadius = r0, nodes = chain });
            return chain;
        }

        int Add(Vector3 p, float r, int parent, TreeLayer layer, int depth)
        {
            nodes.Add(new TreeNode { position = p, radius = r, parent = parent, layer = layer, depth = depth });
            return nodes.Count - 1;
        }

        void AddClump(int node, Vector3 center, float radius)
        {
            leaves.Add(new LeafClump { node = node, center = center, radius = radius });
        }

        Vector3 Tip(List<int> chain, float push)
        {
            var tip = nodes[chain[chain.Count - 1]];
            Vector3 dir = (tip.position - nodes[tip.parent].position).normalized;
            return tip.position + dir * push;
        }

        int NodeAtHeight(List<int> chain, float h, out Vector3 pos, out float radius)
        {
            for (int i = 1; i < chain.Count; i++)
            {
                var a = nodes[chain[i - 1]];
                var b = nodes[chain[i]];
                if (b.position.y >= h || i == chain.Count - 1)
                {
                    float t = Mathf.InverseLerp(a.position.y, b.position.y, h);
                    pos = Vector3.Lerp(a.position, b.position, t);
                    radius = Mathf.Lerp(a.radius, b.radius, t);
                    return t < 0.5f ? chain[i - 1] : chain[i];
                }
            }
            pos = nodes[chain[0]].position;
            radius = nodes[chain[0]].radius;
            return chain[0];
        }
    }
}
