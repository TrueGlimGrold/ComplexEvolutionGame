using System;
using System.Collections.Generic;
using Evolution.Organism;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Evolution.Creatures
{
    /// <summary>
    /// A gait race you can watch: the physics race plus a drawn creature in every lane (each variant in its own colour),
    /// a start line and metre marks. Used for the "gait trials" shown before the evolution simulation starts.
    /// </summary>
    public class GaitTrialsView : IDisposable
    {
        public readonly CreatureForm form;
        public readonly GaitRace race;
        readonly GameObject _root;
        readonly CreatureRig[] _rigs;
        readonly Mesh _mesh;
        readonly Material _lineMat;
        readonly MaterialPropertyBlock _mpb = new MaterialPropertyBlock();
        float _debt;

        public static Color LaneColor(int i) => Color.HSVToRGB(Mathf.Repeat(i * 0.1f + 0.02f, 1f), 0.6f, 0.95f);

        public GaitTrialsView(CreatureForm form, IList<GaitGenome> variants, Vector3 origin, Transform parent)
        {
            this.form = form;
            race = new GaitRace(form.body, variants, origin, GaitLab.RaceSeconds);
            _root = new GameObject("Gait trials") { hideFlags = HideFlags.DontSave };
            _root.transform.SetParent(parent, false);

            var b = form.body;
            _mesh = CreatureMeshBuilder.Build(b, out _);
            _rigs = new CreatureRig[race.Variants];
            for (int i = 0; i < _rigs.Length; i++)
            {
                _rigs[i] = new CreatureRig(_root.transform, b, _mesh, TissueLook.For(b.gut), TissueLook.For(b.muscle), TissueLook.For(b.skin));
                _rigs[i].root.name = $"Variant {i + 1}";
                _rigs[i].SetSkinTint(_mpb, LaneColor(i));
            }

            // Track markings: lane dividers, the start line (body middles start here) and a mark every metre.
            _lineMat = new Material(Shader.Find("Sprites/Default")) { hideFlags = HideFlags.DontSave };
            float w = race.laneSpacing, n = race.Variants, half = w * 0.5f, L = b.plan.length;
            float x0 = origin.x - half, x1 = origin.x + w * (n - 1) + half, y = origin.y + 0.012f;
            float zStart = origin.z + L * 0.5f;
            Line("Start", new Vector3(x0, y, zStart), new Vector3(x1, y, zStart), new Color(1f, 1f, 1f, 0.9f), 0.06f);
            for (int m = 1; m <= 6; m++)
                Line($"{m} m", new Vector3(x0, y, zStart + m), new Vector3(x1, y, zStart + m), new Color(1f, 1f, 1f, 0.25f), 0.025f);
            for (int i = 0; i <= n; i++)
            {
                float x = x0 + i * w;
                Line("Lane", new Vector3(x, y, zStart - 1.5f), new Vector3(x, y, zStart + 6.5f), new Color(1f, 1f, 1f, 0.15f), 0.02f);
            }
            Sync();
        }

        void Line(string name, Vector3 a, Vector3 b, Color c, float width)
        {
            var go = new GameObject(name) { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(_root.transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 2;
            lr.SetPosition(0, a);
            lr.SetPosition(1, b);
            lr.widthMultiplier = width;
            lr.alignment = LineAlignment.TransformZ;
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.sharedMaterial = _lineMat;
            lr.startColor = lr.endColor = c;
        }

        /// <summary>Middle of the track, a little ahead of the start line.</summary>
        public Vector3 Center => race.origin + new Vector3(race.laneSpacing * (race.Variants - 1) * 0.5f, 0.3f, form.body.plan.length * 0.5f + 1.5f);

        /// <summary>Runs the physics in real time (scaled), at most a few hundred steps per call.</summary>
        public void Advance(float realSeconds)
        {
            _debt = Mathf.Min(_debt + realSeconds, 0.25f);
            while (_debt >= GaitRace.StepSeconds && !race.Done)
            {
                race.StepOnce();
                _debt -= GaitRace.StepSeconds;
            }
            Sync();
        }

        public void Sync()
        {
            for (int i = 0; i < _rigs.Length; i++)
            {
                int v = i;
                _rigs[i].PoseFromSegments(s => race.Segment(v, s));
            }
        }

        /// <summary>Order of the lanes from first to last place right now.</summary>
        public int[] Standings()
        {
            var idx = new int[race.Variants];
            for (int i = 0; i < idx.Length; i++) idx[i] = i;
            Array.Sort(idx, (a, b) => race.Distance(b).CompareTo(race.Distance(a)));
            return idx;
        }

        public RaceResult Finish()
        {
            var res = race.Finish();
            Sync();
            return res;
        }

        public void Dispose()
        {
            race.Dispose();
            foreach (var r in _rigs) r.Destroy();
            Kill(_root);
            Kill(_mesh);
            Kill(_lineMat);
        }

        static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o);
        }
    }
}
