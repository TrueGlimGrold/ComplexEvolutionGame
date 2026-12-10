using System.Collections.Generic;
using UnityEngine;

namespace Evolution.Creatures
{
    /// <summary>
    /// Step 213a, being different pays (designer, 2026-12-09). A body's upkeep rises with how similar it is to the bodies around
    /// it: one among many like it pays more, one unlike everything near it pays less (one small mover among many tall still bodies
    /// gets a large boost). Similarity is measured from the body alone (its size, sections, height, whether it moves, catches
    /// light or eats), never from named kinds.
    /// </summary>
    public partial class CreaturePopulation
    {
        readonly Dictionary<CreatureForm, float[]> _signature = new Dictionary<CreatureForm, float[]>();
        readonly List<int> _nearSimilar = new List<int>();

        /// <summary>What a body is, as a few numbers on similar scales (a difference of 1 in one of them is a clear difference).</summary>
        float[] Signature(CreatureForm f)
        {
            if (_signature.TryGetValue(f, out var v)) return v;
            v = SignatureOf(f, _sim.settings.crawlSecondsPerDay);
            _signature[f] = v;
            return v;
        }

        /// <summary>How alike two forms are, from their bodies alone (step 213c compares the forms of different biomes with it).</summary>
        public static float Likeness(CreatureForm a, CreatureForm b, float crawlSecondsPerDay)
        {
            if (a == b) return 1f;
            var x = SignatureOf(a, crawlSecondsPerDay); var y = SignatureOf(b, crawlSecondsPerDay);
            float d2 = 0f;
            for (int i = 0; i < x.Length; i++) { float d = x[i] - y[i]; d2 += d * d; }
            return Mathf.Exp(-d2);
        }

        static float[] SignatureOf(CreatureForm f, float crawlSecondsPerDay) => new[]
        {
            Mathf.Log10(Mathf.Max(1e-4f, f.body.mass)),                     // size: ten times heavier is 1 apart
            (f.graph?.sections.Count ?? 1) / 4f,                            // sections: four more is 1 apart
            Mathf.Log10(1f + 4f * Mathf.Max(0f, f.height)),                 // height
            f.SpeedPerDay(crawlSecondsPerDay) > 1e-4f ? 1.5f : 0f,          // moves or doesn't
            f.lightCapture > 0f ? 1.5f : 0f,                                // catches light
            f.body.biteRate > 0f ? 1.5f : 0f,                               // eats
        };

        /// <summary>How alike two forms are: 1 for the same form, near 0 for bodies different in a few ways.</summary>
        float Similarity(CreatureForm a, CreatureForm b)
        {
            if (a == b) return 1f;
            var x = Signature(a); var y = Signature(b);
            float d2 = 0f;
            for (int i = 0; i < x.Length; i++) { float d = x[i] - y[i]; d2 += d * d; }
            return Mathf.Exp(-d2);
        }

        /// <summary>
        /// Step 213a for room: when a place frees up, which waiting birth takes it. Each is weighted by how unlike the bodies
        /// around its spot it is (1 / its crowding factor cubed), so a young body of a kind its place lacks gets in first.
        /// </summary>
        int PickWaiting()
        {
            var s = _sim.settings;
            if (!s.differencePays || waiting.Count <= 1) return _rng.Next(waiting.Count);
            float r2 = s.similarRadius * s.similarRadius, total = 0f;
            if (_waitWeight.Length < waiting.Count) _waitWeight = new float[waiting.Count * 2];
            for (int k = 0; k < waiting.Count; k++)
            {
                var b = waiting[k];
                float sum = 0f;
                foreach (var o in creatures)
                    if (!o.dead && (o.pos - b.pos).sqrMagnitude <= r2) sum += Similarity(b.parentForm, o.form);
                float crowd = Mathf.Clamp(s.upkeepAlone + s.upkeepPerSimilar * sum, s.upkeepAlone, s.upkeepCrowdedMax);
                total += _waitWeight[k] = 1f / (crowd * crowd * crowd);
            }
            float pick = (float)_rng.NextDouble() * total;
            for (int k = 0; k < waiting.Count; k++) { pick -= _waitWeight[k]; if (pick <= 0f) return k; }
            return waiting.Count - 1;
        }
        float[] _waitWeight = new float[0];

        /// <summary>
        /// The upkeep factor from the bodies around it, worked out again every few days (the grid must be live): alone among
        /// different bodies it is <see cref="Sim.SimSettings.upkeepAlone"/>, and each body like it within reach adds
        /// <see cref="Sim.SimSettings.upkeepPerSimilar"/> (half alike adds half), up to <see cref="Sim.SimSettings.upkeepCrowdedMax"/>.
        /// </summary>
        float Crowding(Creature c)
        {
            var s = _sim.settings;
            if (!s.differencePays) return 1f;
            if (c.crowdingDay >= 0f && _sim.Day - c.crowdingDay < s.crowdingRecheckDays) return c.crowding;
            c.crowdingDay = _sim.Day;
            float r = s.similarRadius, r2 = r * r, sum = 0f;
            CreaturesNear(c.pos, r, _nearSimilar);
            var w = _sim.world;
            foreach (int i in _nearSimilar)
            {
                var o = creatures[i];
                if (o == c || o.dead) continue;
                var d = o.pos - c.pos;
                if (w.wraps) { float wx = w.activeW * w.cellSize, wz = w.activeH * w.cellSize; d.x -= wx * Mathf.Round(d.x / wx); d.y -= wz * Mathf.Round(d.y / wz); }
                if (d.sqrMagnitude > r2) continue;
                sum += Similarity(c.form, o.form);
            }
            c.crowding = Mathf.Clamp(s.upkeepAlone + s.upkeepPerSimilar * sum, s.upkeepAlone, s.upkeepCrowdedMax);
            return c.crowding;
        }
    }
}
