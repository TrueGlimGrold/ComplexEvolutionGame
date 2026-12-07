using UnityEngine;

namespace Evolution.Creatures
{
    /// <summary>
    /// A drawable creature: a SkinnedMeshRenderer with one bone per body segment, posed for crawling or eating.
    /// </summary>
    public class CreatureRig
    {
        public readonly GameObject root;
        public readonly SkinnedMeshRenderer renderer;
        readonly Transform[] _bones;
        readonly Vector3[] _restLocal;
        /// <summary>Raises the body by its standing height in poses that don't come from the gait race.</summary>
        Vector3 Stand => Vector3.up * _body.standHeight;
        readonly CreatureBody _body;
        readonly int _skinSubmesh = 2;
        float _s = 1f;

        /// <summary>Draws the creature at a fraction of its adult length (a growing baby or juvenile).</summary>
        public void SetScale(float s)
        {
            if (Mathf.Abs(s - _s) < 1e-4f) return;
            _s = s;
            root.transform.localScale = Vector3.one * s;
        }

        public CreatureRig(Transform parent, CreatureBody body, Mesh mesh, Material gut, Material muscle, Material skin)
        {
            _body = body;
            root = new GameObject("Creature") { hideFlags = HideFlags.DontSave };
            root.transform.SetParent(parent, false);

            // One bone per body segment (a chain), then one per limb part (hanging from its body segment or the part before it).
            int n = body.PartCount, segs = body.boneZ.Length;
            _bones = new Transform[n];
            _restLocal = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                string name = i < segs ? (i == 0 ? "Tail segment" : $"Segment {i + 1} (joint {i})") : $"Limb {body.limbParts[i - segs].limb + 1} part {i - segs + 1}";
                var b = new GameObject(name).transform;
                int up = body.ParentOf(i);
                b.SetParent(up < 0 ? root.transform : _bones[up], false);
                body.RestPose(i, out Vector3 pos, out _);
                Vector3 parentPos = Vector3.zero;
                if (up >= 0) body.RestPose(up, out parentPos, out _);
                _restLocal[i] = pos - parentPos;
                b.localPosition = _restLocal[i];
                _bones[i] = b;
            }

            renderer = root.AddComponent<SkinnedMeshRenderer>();
            renderer.sharedMesh = mesh;
            renderer.bones = _bones;
            renderer.rootBone = _bones[0];
            // One material per layer, inside out (the main three from the caller, the extra layers by tissue type).
            var mats = new Material[body.layers.Length];
            for (int i = 0; i < mats.Length; i++)
            {
                var k = body.layers[i].kind;
                mats[i] = k == LayerKind.Gut ? gut : k == LayerKind.Muscle ? muscle : k == LayerKind.Skin ? skin : Organism.TissueLook.ForOrDefault(body.layers[i].tissue);
            }
            renderer.sharedMaterials = mats;
            _skinSubmesh = mats.Length - 1;
            float L = body.plan.length;
            renderer.localBounds = new Bounds(new Vector3(0f, 0f, L * 0.5f), Vector3.one * L * 1.6f);
        }

        /// <summary>
        /// Inchworm gait. Phase 0..0.5: the joint bends, the head grips and the tail is pulled forward.
        /// Phase 0.5..1: the joint straightens, the tail grips and the head is pushed forward.
        /// <paramref name="center"/> is where the simulation says the creature is (moving smoothly);
        /// the drawn body bunches up and stretches out around it.
        /// </summary>
        public void PoseCrawl(Vector3 center, float headingDeg, float phase)
        {
            var b = _body;
            float L = b.plan.length;
            Vector3 dir = Quaternion.Euler(0f, headingDeg, 0f) * Vector3.forward;
            root.transform.rotation = Quaternion.Euler(0f, headingDeg, 0f);
            ResetBones();

            if (b.jointBend.Length == 0) { root.transform.position = center - dir * L * 0.5f * _s; return; }

            float phi = Mathf.Repeat(phase, 1f);
            if (b.jointBend.Length == 1)
            {
                float l1 = b.boneZ[1], l2 = L - l1;
                float thetaMax = b.jointBend[0];
                float theta = thetaMax * Mathf.Sin(Mathf.PI * phi);
                float d = Mathf.Sqrt(l1 * l1 + l2 * l2 + 2f * l1 * l2 * Mathf.Cos(theta));
                float delta = L - Mathf.Sqrt(l1 * l1 + l2 * l2 + 2f * l1 * l2 * Mathf.Cos(thetaMax));
                float tail = phi < 0.5f ? L - d : delta;
                float tailOffset = tail - (L * 0.5f + delta * phi);
                root.transform.position = center + dir * tailOffset * _s;

                // Triangle: tail and head on the ground, the joint arched up between them.
                float a = (l1 * l1 - l2 * l2 + d * d) / (2f * d);
                float h = Mathf.Sqrt(Mathf.Max(0f, l1 * l1 - a * a));
                float alpha = Mathf.Atan2(h, a) * Mathf.Rad2Deg;
                float beta = Mathf.Atan2(h, d - a) * Mathf.Rad2Deg;
                _bones[0].localRotation = Quaternion.Euler(-alpha, 0f, 0f);
                _bones[1].localRotation = Quaternion.Euler(alpha + beta, 0f, 0f);
                return;
            }

            // Several joints: a travelling wave.
            root.transform.position = center - dir * L * 0.5f * _s;
            for (int j = 0; j < b.jointBend.Length; j++)
            {
                float w = Mathf.Sin(2f * Mathf.PI * (phi - j / (float)b.jointBend.Length));
                _bones[j + 1].localRotation = Quaternion.Euler(-b.jointBend[j] * Mathf.Rad2Deg * 0.5f * w, 0f, 0f);
            }
        }

        /// <summary>Back to the straight rest pose (gait replay moves bones freely, the other poses only rotate them).</summary>
        void ResetBones()
        {
            for (int i = 0; i < _bones.Length; i++)
            {
                _bones[i].localPosition = _restLocal[i] + (i == 0 ? Stand : Vector3.zero);
                _bones[i].localRotation = Quaternion.identity;
            }
        }

        Vector3[] _gaitPos;
        Quaternion[] _gaitRot;

        /// <summary>
        /// Replays the walk this body learned in its gait race (no physics): the recorded cycle at this phase,
        /// placed so the body's middle is at <paramref name="center"/>.
        /// </summary>
        public void PoseGait(Vector3 center, float headingDeg, float phase, Gait gait)
        {
            if (gait == null || gait.segments != _bones.Length) { PoseCrawl(center, headingDeg, phase); return; }
            if (_gaitPos == null || _gaitPos.Length != _bones.Length) { _gaitPos = new Vector3[_bones.Length]; _gaitRot = new Quaternion[_bones.Length]; }
            gait.Sample(phase, _gaitPos, _gaitRot);
            var yaw = Quaternion.Euler(0f, headingDeg, 0f);
            float L = _body.plan.length;
            root.transform.SetPositionAndRotation(center - yaw * Vector3.forward * L * 0.5f * _s, yaw);
            var rt = root.transform;
            for (int i = 0; i < _bones.Length; i++)
                _bones[i].SetPositionAndRotation(rt.TransformPoint(_gaitPos[i]), yaw * _gaitRot[i]);
        }

        /// <summary>Copies the pose of physics segments (one per bone), e.g. while watching a gait race.</summary>
        public void PoseFromSegments(System.Func<int, Transform> segment)
        {
            Transform s0 = segment(0);
            root.transform.SetPositionAndRotation(s0.position - Vector3.up * _body.plan.radius, Quaternion.identity);
            for (int i = 0; i < _bones.Length; i++)
            {
                var s = segment(i);
                _bones[i].SetPositionAndRotation(s.position, s.rotation);
            }
        }

        /// <summary>Rear segment flat on the ground, front segment reared up at the joint and bobbing as it bites.</summary>
        public void PoseEat(Vector3 center, float headingDeg, float time, float rearFraction)
        {
            var b = _body;
            float L = b.plan.length;
            Vector3 dir = Quaternion.Euler(0f, headingDeg, 0f) * Vector3.forward;
            root.transform.SetPositionAndRotation(center - dir * L * 0.5f * _s, Quaternion.Euler(0f, headingDeg, 0f));
            ResetBones();
            if (b.jointBend.Length == 0) return;
            int last = b.jointBend.Length;
            float bend = b.jointBend[last - 1] * Mathf.Rad2Deg * rearFraction * (0.8f + 0.2f * Mathf.Sin(time * 6f));
            _bones[last].localRotation = Quaternion.Euler(-bend, 0f, 0f);
        }

        /// <summary>Whether a recorded clip was made for this body (one track per part).</summary>
        public bool Fits(Gait g) => g != null && g.segments == _bones.Length;

        /// <summary>True if a clip from the ability card has one part per bone (bodies with fused or extra parts don't map).</summary>
        public bool Fits(Body.Trials.AbilityClip clip) => clip != null && clip.frames > 0 && clip.parts == _bones.Length;

        /// <summary>
        /// Plays a clip from the ability card (Phase 16): each part's recorded position and turn at this phase of the clip, with
        /// the clip's own travel taken out (the creature's position comes from the simulation), turned to its heading.
        /// </summary>
        public void PoseClip(Vector3 center, float headingDeg, float phase, Body.Trials.AbilityClip clip, float lift = 0f)
        {
            int n = clip.parts;
            int f = Mathf.Clamp((int)(Mathf.Repeat(phase, 1f) * clip.frames), 0, clip.frames - 1);
            Vector3 mean = Vector3.zero;
            for (int p = 0; p < n; p++) mean += clip.pos[f * n + p];
            mean /= n;
            var yaw = Quaternion.Euler(0f, headingDeg, 0f);
            var up = Vector3.up * lift;
            root.transform.SetPositionAndRotation(center + up, yaw);
            for (int p = 0; p < n; p++)
            {
                var local = clip.pos[f * n + p] - new Vector3(mean.x, 0f, mean.z);
                _bones[p].SetPositionAndRotation(center + up + yaw * (local * _s), yaw * clip.rot[f * n + p]);
            }
        }

        Vector3[] _snapPos;
        Quaternion[] _snapRot;

        /// <summary>Remembers the current pose, to blend from it into the next one.</summary>
        public void Snapshot()
        {
            if (_snapPos == null) { _snapPos = new Vector3[_bones.Length]; _snapRot = new Quaternion[_bones.Length]; }
            for (int i = 0; i < _bones.Length; i++) { _snapPos[i] = _bones[i].position; _snapRot[i] = _bones[i].rotation; }
        }

        /// <summary>Blends from the remembered pose to the one just set: 0 = all the old pose, 1 = all the new one.</summary>
        public void BlendFromSnapshot(float w)
        {
            if (_snapPos == null || w >= 1f) return;
            for (int i = 0; i < _bones.Length; i++)
                _bones[i].SetPositionAndRotation(Vector3.Lerp(_snapPos[i], _bones[i].position, w), Quaternion.Slerp(_snapRot[i], _bones[i].rotation, w));
        }

        public void SetSkinTint(MaterialPropertyBlock mpb, Color c)
        {
            mpb.Clear();
            mpb.SetColor("_Color", c);
            renderer.SetPropertyBlock(mpb, _skinSubmesh);
        }

        public void Destroy()
        {
            if (root == null) return;
            if (Application.isPlaying) Object.Destroy(root); else Object.DestroyImmediate(root);
        }
    }
}
