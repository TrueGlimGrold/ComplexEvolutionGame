using System.Collections.Generic;
using UnityEngine;

namespace Evolution.Creatures
{
    /// <summary>
    /// Builds a creature as one skinned mesh with one submesh per layer, inside out (0 = gut ... last = skin).
    /// The body lies along +Z (tail at z = 0) with its axis at height = radius. There is one bone per segment;
    /// vertex weights blend between neighbouring bones across each joint, so every layer bends together.
    /// The mouth is open: you can see the skin, muscle and gut as rings.
    /// </summary>
    public static class CreatureMeshBuilder
    {
        const int Rings = 30, Sides = 10;

        public static Mesh Build(CreatureBody body, out Matrix4x4[] bindposes)
        {
            var p = body.plan;
            float L = p.length, R = p.radius;
            var jz = p.JointZ();
            int layerCount = body.layers.Length;
            var outer = new float[CreaturePlan.KindCount];
            // Outer radius of a layer at z, in metres before the tail/mouth profile: segment thickness times the layer.s share.
            float Frac(int layer, float z) { p.Bounds(z, jz, outer); return outer[(int)body.layers[layer].kind] * p.RadiusScale(z, jz); }

            var verts = new List<Vector3>();
            var colors = new List<Color>();
            var weights = new List<BoneWeight>();
            var tris = new List<int>[layerCount];
            for (int i = 0; i < layerCount; i++) tris[i] = new List<int>();

            BoneWeight Weight(float z)
            {
                if (jz.Count == 0) return new BoneWeight { boneIndex0 = 0, weight0 = 1f };
                int nearest = 0;
                for (int i = 1; i < jz.Count; i++) if (Mathf.Abs(z - jz[i]) < Mathf.Abs(z - jz[nearest])) nearest = i;
                float half = 0.5f * p.joints[0].bendLength * R;
                float t = Mathf.InverseLerp(jz[nearest] - half, jz[nearest] + half, z);
                t = t * t * (3f - 2f * t);
                return new BoneWeight { boneIndex0 = nearest, weight0 = 1f - t, boneIndex1 = nearest + 1, weight1 = t };
            }

            Color SkinColor(float z, float angle)
            {
                float belly = 0.5f - 0.5f * Mathf.Sin(angle);             // 1 underneath
                float c = Mathf.Lerp(0.82f, 1.12f, belly);
                foreach (float j in jz) if (Mathf.Abs(z - j) < 0.05f) c *= 0.72f; // crease at the joint
                if (Mathf.Repeat(z, 0.24f) < 0.12f) c *= 0.94f;           // faint segment stripes
                return new Color(c, c, c, 1f);
            }

            // One layer: tail apex, rings along the body, then an inner lip ring (or a closed front for the gut).
            void Layer(int sub, float zEnd, int lipLayer, float lipZ, System.Func<float, float, Color> color)
            {
                int start = verts.Count;
                verts.Add(new Vector3(0f, R, 0f));
                colors.Add(color(0f, -Mathf.PI / 2f));
                weights.Add(Weight(0f));

                int ringCount = Rings;
                for (int i = 1; i <= ringCount; i++)
                {
                    float z = zEnd * i / ringCount;
                    float r = R * Frac(sub, z) * p.Profile(z / L);
                    for (int s = 0; s < Sides; s++)
                    {
                        float a = s / (float)Sides * Mathf.PI * 2f;
                        verts.Add(new Vector3(Mathf.Cos(a) * r, R + Mathf.Sin(a) * r, z));
                        colors.Add(color(z, a));
                        weights.Add(Weight(z));
                    }
                }
                bool lip = lipLayer >= 0;
                if (lip)
                {
                    float r = R * Frac(lipLayer, lipZ) * p.Profile(lipZ / L);
                    for (int s = 0; s < Sides; s++)
                    {
                        float a = s / (float)Sides * Mathf.PI * 2f;
                        verts.Add(new Vector3(Mathf.Cos(a) * r, R + Mathf.Sin(a) * r, lipZ));
                        colors.Add(color(zEnd, a) * 1.08f);
                        weights.Add(Weight(lipZ));
                    }
                    ringCount++;
                }

                var t = tris[sub];
                int Ring(int i, int s) => start + 1 + (i - 1) * Sides + (s % Sides);
                for (int s = 0; s < Sides; s++) { t.Add(start); t.Add(Ring(1, s + 1)); t.Add(Ring(1, s)); }
                for (int i = 1; i < ringCount; i++)
                    for (int s = 0; s < Sides; s++)
                    {
                        int a = Ring(i, s), b = Ring(i, s + 1), c = Ring(i + 1, s), d = Ring(i + 1, s + 1);
                        t.Add(a); t.Add(b); t.Add(c);
                        t.Add(b); t.Add(d); t.Add(c);
                    }
                if (!lip)
                {
                    // Closed, slightly domed front.
                    int center = verts.Count;
                    float rr = R * Frac(sub, zEnd) * p.Profile(zEnd / L);
                    verts.Add(new Vector3(0f, R, zEnd + rr * 0.3f));
                    colors.Add(color(zEnd, 0f) * 0.8f);
                    weights.Add(Weight(zEnd));
                    for (int s = 0; s < Sides; s++) { t.Add(Ring(ringCount, s)); t.Add(Ring(ringCount, s + 1)); t.Add(center); }
                }
            }

            // Every layer but the gut stops at the mouth and folds inward to the next layer; the gut is closed at the front.
            // Outermost first; each layer inside ends a little further back so the rings show at the mouth.
            for (int i = layerCount - 1; i >= 0; i--)
            {
                int depth = layerCount - 1 - i;
                float zEnd = L - 0.008f * depth;
                System.Func<float, float, Color> col = i == layerCount - 1 ? SkinColor
                    : (z, a) => new Color(1f, 1f, 1f, 1f) * Mathf.Lerp(0.85f, 1.05f, 0.5f + 0.5f * Mathf.Cos(a * 3f));
                if (i == 0) Layer(0, zEnd, -1, 0f, (z, a) => new Color(1f, 1f, 1f, 1f));
                else Layer(i, zEnd, i - 1, zEnd - 0.006f, col);
            }

            // Limbs, claws, weapons and eyes: drawn with the skin (outer surface), each limb part following its own bone.
            var skinTris = tris[layerCount - 1];
            int segs = body.boneZ.Length;
            Color hornColor = new Color(0.32f, 0.3f, 0.27f, 1f);
            for (int i = 0; i < body.limbParts.Length; i++)
            {
                var lp = body.limbParts[i];
                var w = new BoneWeight { boneIndex0 = segs + i, weight0 = 1f };
                Vector3 dir = lp.rotation * Vector3.forward;
                Color c = new Color(0.92f, 0.92f, 0.92f, 1f);
                Frustum(verts, colors, weights, skinTris, lp.pivot, dir, lp.radiusBase, lp.radiusTip, lp.length, c, w, !lp.tip || lp.claw <= 0f);
                if (lp.tip && lp.claw > 0f)
                {
                    Vector3 clawDir = (dir * 0.75f + Vector3.down * 0.25f).normalized;
                    Frustum(verts, colors, weights, skinTris, lp.TipPoint, clawDir, lp.radiusTip * 0.55f, 0f, lp.claw, hornColor, w, true);
                }
            }
            foreach (var wpn in body.weapons)
                Frustum(verts, colors, weights, skinTris, wpn.pivot, wpn.direction, wpn.baseRadius, 0f, wpn.length, hornColor, Weight(wpn.pivot.z), true);
            float er = p.eyeSize * R;
            if (er > 0.001f)
            {
                float ez = L * 0.88f;
                float hr = R * p.Profile(ez / L) * p.RadiusScale(ez, jz);
                for (int side = -1; side <= 1; side += 2)
                {
                    // Side eyes sit on the flanks; forward eyes turn towards the front, closer together.
                    float sideness = 0.35f + 0.65f * Mathf.Clamp01(p.eyeAngle);
                    Vector3 radial = new Vector3(side * Mathf.Cos(0.6f) * sideness, Mathf.Sin(0.6f), (1f - sideness) * 0.9f).normalized;
                    Vector3 centre = new Vector3(0f, R, ez) + radial * (hr * 0.92f);
                    Frustum(verts, colors, weights, skinTris, centre - radial * er, radial, er, er * 0.6f, er * 1.4f, new Color(0.06f, 0.06f, 0.07f, 1f), Weight(ez), true);
                }
            }

            var mesh = new Mesh { name = "Creature", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(verts);
            mesh.SetColors(colors);
            mesh.boneWeights = weights.ToArray();
            mesh.subMeshCount = layerCount;
            for (int i = 0; i < layerCount; i++) mesh.SetTriangles(tris[i], i);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            // One bone per body segment, then one per limb part. Every bone starts unrotated (as in the gait race).
            bindposes = new Matrix4x4[body.PartCount];
            for (int i = 0; i < bindposes.Length; i++)
            {
                body.RestPose(i, out Vector3 pos, out _);
                bindposes[i] = Matrix4x4.Translate(-pos);
            }
            mesh.bindposes = bindposes;
            return mesh;
        }

        /// <summary>A tapered tube from <paramref name="start"/> along <paramref name="dir"/> (r1 = 0 makes a cone), optionally closed at the far end.</summary>
        static void Frustum(List<Vector3> verts, List<Color> colors, List<BoneWeight> weights, List<int> t,
                            Vector3 start, Vector3 dir, float r0, float r1, float length, Color color, BoneWeight w, bool capEnd)
        {
            const int sides = 8, rings = 3;
            dir = dir.sqrMagnitude > 1e-8f ? dir.normalized : Vector3.forward;
            Vector3 u = Vector3.Cross(dir, Vector3.up);
            if (u.sqrMagnitude < 1e-4f) u = Vector3.Cross(dir, Vector3.right);
            u.Normalize();
            Vector3 v = Vector3.Cross(dir, u);   // u x v = dir, like the body's rings (x, y around +z)
            int start0 = verts.Count;
            for (int i = 0; i <= rings; i++)
            {
                float f = i / (float)rings;
                float r = Mathf.Lerp(r0, Mathf.Max(r1, 0f), f);
                Vector3 c = start + dir * (length * f);
                for (int s = 0; s < sides; s++)
                {
                    float a = s / (float)sides * Mathf.PI * 2f;
                    verts.Add(c + (u * Mathf.Cos(a) + v * Mathf.Sin(a)) * r);
                    colors.Add(color * Mathf.Lerp(0.85f, 1.05f, 0.5f + 0.5f * Mathf.Sin(a)));
                    weights.Add(w);
                }
            }
            int Ring(int i, int s) => start0 + i * sides + (s % sides);
            for (int i = 0; i < rings; i++)
                for (int s = 0; s < sides; s++)
                {
                    int a = Ring(i, s), b = Ring(i, s + 1), c = Ring(i + 1, s), d = Ring(i + 1, s + 1);
                    t.Add(a); t.Add(b); t.Add(c);
                    t.Add(b); t.Add(d); t.Add(c);
                }
            if (capEnd && r1 > 0f)
            {
                int centre = verts.Count;
                verts.Add(start + dir * (length + r1 * 0.5f));
                colors.Add(color * 0.9f);
                weights.Add(w);
                for (int s = 0; s < sides; s++) { t.Add(Ring(rings, s)); t.Add(Ring(rings, s + 1)); t.Add(centre); }
            }
        }
    }
}
