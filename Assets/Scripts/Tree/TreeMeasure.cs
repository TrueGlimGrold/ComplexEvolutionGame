using Evolution.Organism;
using UnityEngine;

namespace Evolution.Tree
{
    /// <summary>Plain volumes and surface areas of the three layers of a skeleton.</summary>
    public struct TreeGeometry
    {
        public float rootVolume, rootArea;
        public float barkVolume, barkArea;
        public float leafVolume, leafArea;
    }

    public static class TreeMeasure
    {
        /// <summary>Sums cone-frustum segments for roots/bark; leaf clumps are spheres that are mostly air (foliageFill).</summary>
        public static TreeGeometry Measure(TreeSkeleton s, float foliageFill)
        {
            var g = new TreeGeometry();
            foreach (var chain in s.chains)
            {
                var layer = s.nodes[chain.nodes[0]].layer;
                Vector3 prevP; float prevR; int startIdx;
                if (chain.hasStartRing) { prevP = chain.start; prevR = chain.startRadius; startIdx = 0; }
                else { prevP = s.nodes[chain.nodes[0]].position; prevR = s.nodes[chain.nodes[0]].radius; startIdx = 1; }

                for (int i = startIdx; i < chain.nodes.Count; i++)
                {
                    var n = s.nodes[chain.nodes[i]];
                    LayerStats.Frustum(prevR, n.radius, Vector3.Distance(prevP, n.position), out float v, out float a);
                    if (layer == TreeLayer.Roots) { g.rootVolume += v; g.rootArea += a; }
                    else { g.barkVolume += v; g.barkArea += a; }
                    prevP = n.position; prevR = n.radius;
                }
            }

            foreach (var l in s.leaves)
            {
                g.leafVolume += 4f / 3f * Mathf.PI * l.radius * l.radius * l.radius * foliageFill;
                g.leafArea += 4f * Mathf.PI * l.radius * l.radius;
            }
            return g;
        }
    }
}
