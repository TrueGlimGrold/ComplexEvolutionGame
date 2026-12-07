using System;
using UnityEngine;

namespace Evolution.Organism
{
    /// <summary>
    /// A joint: a place along a body where every layer is allowed to bend, which is what makes movement possible.
    /// How far it actually bends is limited by the layers themselves: on the outside of the bend each layer has to
    /// stretch, so the least elastic layer (relative to how far out it sits) sets the limit.
    /// </summary>
    [Serializable]
    public class JointDef
    {
        [Tooltip("Where the joint sits along the body, 0 = tail, 1 = head.")]
        [Range(0.1f, 0.9f)] public float position = 0.5f;

        [Tooltip("The most the joint itself allows, in degrees. The layers may allow less.")]
        [Range(5f, 170f)] public float maxBend = 70f;

        [Tooltip("Length of body the bend is spread over, in body radii. Longer = gentler stretch on the layers.")]
        [Range(0.5f, 4f)] public float bendLength = 1.6f;

        public JointDef Clone() => (JointDef)MemberwiseClone();

        /// <summary>
        /// Largest bend (radians) the layers allow: a layer at radius r stretches by bend * r / bendSpan,
        /// so bend &lt;= elasticity * bendSpan / r.
        /// </summary>
        public float LayerLimit(float elasticity, float layerOuterRadius, float bodyRadius)
        {
            float span = bendLength * bodyRadius;
            return elasticity * span / Mathf.Max(1e-4f, layerOuterRadius);
        }
    }
}
