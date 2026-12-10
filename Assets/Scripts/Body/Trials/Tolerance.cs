using System;
using System.Collections.Generic;
using UnityEngine;

namespace Evolution.Body.Trials
{
    /// <summary>
    /// Phase 26, steps 228-231: how much a body takes before it dies. A heavy ball is dropped on it in the trial physics (one lane
    /// per main section); each drop's energy lands on the sections it touched, measured. The same drop is repeated, section by
    /// section, until 50% or more of the body (by mass) is no longer joined to its main part (step 229a). A section is crushed
    /// (blunt, step 228) once the energy it has taken passes what its tissues hold together against, and cut through (sharp, step
    /// 229) once it passes what its tissues resist a blade with; a crushed or cut section, and everything beyond it, is no longer
    /// joined. The energy taken until death is the body's blunt or sharp health; the body as it is halfway there is its wounded body.
    /// </summary>
    [Serializable]
    public class ToleranceResult
    {
        /// <summary>Drops (blunt) or stabs (sharp) until dead, and the energy (J) taken until then. -1 = never dies (capped).</summary>
        public int bluntHits = -1, sharpHits = -1;
        public float bluntHealth, sharpHealth;
        /// <summary>Step 229b: the wounded body (halfway to dead by blows): sections crushed, and sections cut off.</summary>
        public List<int> woundedCrushed = new List<int>(), woundedCut = new List<int>();
        /// <summary>Step 231: the heaviest object resting on it that it survives (kg).</summary>
        public float crushMass;
        /// <summary>Energy (J) one drop puts into each section, per drop lane (measured in the trial physics).</summary>
        public List<float[]> dropShares = new List<float[]>();

        public ToleranceResult MemberwiseCloneShallow() => (ToleranceResult)MemberwiseClone();

        public string Describe()
        {
            string H(int n, float e) => n < 0 ? "never dies" : $"{n} hits, {e:0.#} J";
            return $"blunt: {H(bluntHits, bluntHealth)}; sharp: {H(sharpHits, sharpHealth)}; crush mass {crushMass:0.#} kg";
        }
    }

    public static class Tolerance
    {
        /// <summary>The dropped ball: its mass (kg), radius (m) and drop height (m above the body's top). The same for every body.</summary>
        public const float DropMass = 1f, DropRadius = 0.05f, DropHeight = 1f;
        public const int MaxHits = 5000;
        /// <summary>Calibration of tissue strength to energy (fixed by the default body; see ToleranceTests).</summary>
        /// Moving bodies are fitted to the old default body, bodies in the ground to the rooted founder: each stands, on average over
        /// blunt and sharp blows (the harmonic mean), what its old many-part profile stood (615 and 2730), blunt and sharp in the old ratio.
        public static float CrushScale = 9.37f, CutScale = 0.0248f, CrushScaleRooted = 116f, CutScaleRooted = 12.96f;
        [ThreadStatic] static bool _rooted;

        /// <summary>Energy (J) a section's tissues hold together against before it is crushed: each layer's volume times its strength.</summary>
        public static float CrushCapacity(BodyGraph g, int si)
        {
            var s = g.sections[si];
            float e = 0f, inner = 0f;
            foreach (var l in s.layers)
            {
                BodyMeasure.Shell(s, s.Length, inner, l.outer, out float v, out _);
                var t = g.tissues[l.tissue];
                e += v * l.fill * l.cover * (t.tensileStrength * 1e6f * 0.001f) * (0.5f + 0.1f * t.toughness);
                inner = l.outer;
            }
            return Mathf.Max(1e-4f, e * (_rooted ? CrushScaleRooted : CrushScale));
        }

        /// <summary>Energy (J) to cut right through a section: across its width, each layer's thickness times how hard and tough it is.</summary>
        public static float CutCapacity(BodyGraph g, int si)
        {
            var s = g.sections[si];
            float r = s.MaxRadius, e = 0f, inner = 0f;
            foreach (var l in s.layers)
            {
                var t = g.tissues[l.tissue];
                float ring = Mathf.PI * r * r * (l.outer * l.outer - inner * inner) * l.fill * l.cover;   // m² of the cut
                e += ring * (t.hardness + 1f) * (1f + t.toughness) * t.tensileStrength * 1e3f;
                inner = l.outer;
            }
            return Mathf.Max(1e-4f, e * (_rooted ? CutScaleRooted : CutScale));
        }

        static float SectionMass(BodyGraph g, int si)
        {
            var s = g.sections[si];
            float m = 0f, inner = 0f;
            foreach (var l in s.layers)
            {
                BodyMeasure.Shell(s, s.Length, inner, l.outer, out float v, out _);
                m += v * l.fill * l.cover * g.tissues[l.tissue].density;
                inner = l.outer;
            }
            return m;
        }

        /// <summary>
        /// Share of the body (by mass) still joined to its main part, the largest piece joined together. A broken section is no
        /// longer a joint between its parent and its children; a cut one loses its far half too.
        /// </summary>
        public static float JoinedShare(BodyGraph g, bool[] broken, bool[] cut, float[] mass)
        {
            int n = g.sections.Count;
            var piece = new int[n];
            for (int i = 0; i < n; i++) piece[i] = -1;
            var pieceMass = new List<float>();
            float total = 0f;
            for (int i = 0; i < n; i++) total += mass[i];
            for (int i = 0; i < n; i++)
            {
                // Sections are listed parents first; a section joins its parent's piece unless it or its parent is broken.
                int p = g.sections[i].parent;
                bool joined = p >= 0 && p < i && !broken[i] && !broken[p];
                if (joined) piece[i] = piece[p];
                else { piece[i] = pieceMass.Count; pieceMass.Add(0f); }
                if (!broken[i]) pieceMass[piece[i]] += cut[i] ? 0.5f * mass[i] : mass[i];
            }
            float best = 0f;
            foreach (var m in pieceMass) best = Mathf.Max(best, m);
            return total > 0f ? best / total : 0f;
        }

        /// <summary>Repeats the measured drops (or stabs, <paramref name="sharp"/>) until the body is dead; returns hits and energy.</summary>
        public static int Until(BodyGraph g, List<float[]> shares, bool sharp, out float energy, out bool[] brokenAtHalf, out bool[] cutAtHalf)
        {
            int n = g.sections.Count;
            var mass = new float[n]; var cap = new float[n]; var took = new float[n];
            for (int i = 0; i < n; i++) { mass[i] = SectionMass(g, i); cap[i] = sharp ? CutCapacity(g, i) : CrushCapacity(g, i); }
            var broken = new bool[n]; var cut = new bool[n];
            energy = 0f; brokenAtHalf = new bool[n]; cutAtHalf = new bool[n];
            if (shares == null || shares.Count == 0) return -1;
            var history = new List<(bool[] b, bool[] c)>();
            int hits = 0;
            while (hits < MaxHits)
            {
                var sh = shares[hits % shares.Count];
                hits++;
                for (int i = 0; i < n && i < sh.Length; i++)
                {
                    if (broken[i] || cut[i] || sh[i] <= 0f) continue;
                    took[i] += sh[i];
                    energy += sh[i];
                    if (took[i] >= cap[i]) { if (sharp) cut[i] = true; else broken[i] = true; }
                }
                history.Add(((bool[])broken.Clone(), (bool[])cut.Clone()));
                // A cut section no longer joins what is beyond it.
                var brokenNow = (bool[])broken.Clone();
                if (sharp) for (int i = 0; i < n; i++) if (cut[i]) foreach (int c in g.Children(i)) brokenNow[c] = true;
                if (JoinedShare(g, brokenNow, cut, mass) <= 0.5f + 1e-6f)
                {
                    var half = history[Mathf.Max(0, hits / 2 - 1)];
                    brokenAtHalf = half.b; cutAtHalf = half.c;
                    return hits;
                }
            }
            return -1;
        }

        /// <summary>Fills in the result from the measured drop shares.</summary>
        public static ToleranceResult From(BodyGraph g, List<float[]> shares, float bodyHeight, bool rooted = false)
        {
            _rooted = rooted;
            var r = new ToleranceResult { dropShares = shares };
            r.bluntHits = Until(g, shares, false, out r.bluntHealth, out var bh, out var ch);
            r.sharpHits = Until(g, shares, true, out r.sharpHealth, out _, out _);
            if (r.bluntHits < 0) r.bluntHealth = float.PositiveInfinity;
            if (r.sharpHits < 0) r.sharpHealth = float.PositiveInfinity;
            for (int i = 0; i < bh.Length; i++) { if (bh[i]) r.woundedCrushed.Add(i); if (ch[i]) r.woundedCut.Add(i); }
            // 231: a load resting on it settles a tenth of its height; it survives while that work stays under its weakest
            // load-bearing section's crush capacity (only sections the drops reached carry a load from above).
            float weakest = float.MaxValue;
            for (int i = 0; i < g.sections.Count; i++)
            {
                bool loaded = false;
                foreach (var sh in shares) if (i < sh.Length && sh[i] > 0f) loaded = true;
                if (loaded) weakest = Mathf.Min(weakest, CrushCapacity(g, i));
            }
            r.crushMass = weakest < float.MaxValue ? weakest / (9.81f * Mathf.Max(0.005f, 0.1f * bodyHeight)) : 0f;
            _rooted = false;
            return r;
        }
    }
}
