using System.Collections.Generic;
using UnityEngine;

namespace Evolution.World
{
    /// <summary>
    /// Designer 2026-12-14: a biome's ground built from the bottom up. At the bottom are 1 mm blocks, each a mix of the biome's few
    /// substances (each a hardness and one nutrient). A few varieties of block are simulated (weathering through a year, recorded as
    /// monthly frames: the block's animation and stats). One scale up, an 8 × 8 grid of those varieties is laid out (in clusters, so
    /// like ground lies together) and simulated (soft, high blocks wear down into lower ones); four varieties of it are recorded. Then an
    /// 8 × 8 grid of those, and so on: 1 mm, 8 mm, 64 mm, 51.2 cm, 4.1 m, 32.8 m, 262 m, ... Every scale keeps the spread of heights
    /// of the one below, so hills and hollows come out at every size from how the varieties are laid out. The climate (rain, wind,
    /// temperature) is the same over the whole biome. The same seed gives the same ground at every scale, so a chunk of the scale
    /// ladder and the tile above it stand on the same ground.
    /// </summary>
    public class BlockBiome
    {
        public const int Grid = 2, Varieties = 4;   // (designer 2026-12-14: 2 × 2 grids, scales by twos)
        public const float SmallestSide = 0.001f;

        public class Substance
        {
            /// <summary>0 (soft: wears away, gives up its nutrient) to 1 (hard).</summary>
            public float hardness;
            /// <summary>The one nutrient it holds (a ground element slot), and how much (a factor on the ground's own amount).</summary>
            public int slot;
            public float amount;
            /// <summary>How much ground it builds up (relative height of a block of it alone).</summary>
            public float build;
        }

        public class Variety
        {
            /// <summary>How much of each substance it holds (adds up to 1), its height (relative) and hardness.</summary>
            public float[] conc;
            public float height, hardness;
            /// <summary>Above the bottom scale: which variety of the scale below sits in each of its 8 × 8 places, and how far each
            /// place's height moved while it was simulated (worn down or built up).</summary>
            public int[] layout;
            public float[] offset;
            /// <summary>Its stats through a year (12 months): the nutrient it gave up each month, relative. Its animation, to show it.</summary>
            public float[] frames = new float[12];
        }

        public readonly List<Substance> substances = new List<Substance>();
        /// <summary>The recorded varieties of each scale, smallest first.</summary>
        public readonly List<Variety[]> levels = new List<Variety[]>();
        readonly System.Random _rng;

        public static float SideOf(int level) => SmallestSide * Mathf.Pow(Grid, level);

        public BlockBiome(int seed, int slots)
        {
            _rng = new System.Random(seed ^ 0x6b10c);
            int count = 3 + _rng.Next(4);   // 3 to 6 substances
            for (int i = 0; i < count; i++)
                substances.Add(new Substance
                {
                    hardness = (float)_rng.NextDouble(),
                    slot = slots > 0 ? _rng.Next(slots) : 0,
                    amount = 0.5f + 1.5f * (float)_rng.NextDouble(),
                    build = 0.2f + (float)_rng.NextDouble(),
                });
            levels.Add(Bottom());
        }

        /// <summary>Makes the scales up to the one whose blocks are at least <paramref name="side"/> metres.</summary>
        public void BuildUpTo(float side)
        {
            while (SideOf(levels.Count - 1) < side) levels.Add(Above(levels[levels.Count - 1]));
        }

        Variety[] Bottom()
        {
            var vs = new Variety[Varieties];
            for (int v = 0; v < Varieties; v++)
            {
                var conc = new float[substances.Count];
                float sum = 0f;
                for (int s = 0; s < conc.Length; s++) { conc[s] = -Mathf.Log(Mathf.Max(1e-6f, (float)_rng.NextDouble())); sum += conc[s]; }
                float h = 0f, hard = 0f;
                for (int s = 0; s < conc.Length; s++) { conc[s] /= sum; h += conc[s] * substances[s].build; hard += conc[s] * substances[s].hardness; }
                var vr = new Variety { conc = conc, height = h, hardness = hard };
                // The block through a year: it weathers, giving up its nutrient, the softer the faster (the climate is the same everywhere).
                for (int mo = 0; mo < 12; mo++)
                {
                    float season = 1f + 0.3f * Mathf.Sin(mo / 12f * 2f * Mathf.PI);
                    float give = 0f;
                    for (int s = 0; s < conc.Length; s++) give += conc[s] * substances[s].amount * (1f - substances[s].hardness);
                    vr.frames[mo] = give * season;
                }
                vs[v] = vr;
            }
            return vs;
        }

        Variety[] Above(Variety[] below)
        {
            var vs = new Variety[Varieties];
            float spreadBelow = Spread(below);
            for (int v = 0; v < Varieties; v++)
            {
                // Laid out in clusters: a smooth random field over the 8 × 8 places, cut into four bands, one variety each.
                var field = new float[Grid * Grid];
                for (int b = 0; b < 3; b++)
                {
                    float cx = (float)_rng.NextDouble() * Grid, cz = (float)_rng.NextDouble() * Grid, r = 1.5f + 3f * (float)_rng.NextDouble(), a = (float)_rng.NextDouble() * 2f - 1f;
                    for (int z = 0; z < Grid; z++)
                    for (int x = 0; x < Grid; x++)
                    {
                        float dx = Wrapped(x + 0.5f - cx), dz = Wrapped(z + 0.5f - cz);
                        field[z * Grid + x] += a * Mathf.Exp(-(dx * dx + dz * dz) / (r * r));
                    }
                }
                var order = new int[Grid * Grid];
                for (int i = 0; i < order.Length; i++) order[i] = i;
                System.Array.Sort(order, (p, q) => field[p].CompareTo(field[q]));
                var bandOf = new int[Varieties];
                for (int i = 0; i < Varieties; i++) bandOf[i] = i;
                for (int i = Varieties - 1; i > 0; i--) { int j = _rng.Next(i + 1); (bandOf[i], bandOf[j]) = (bandOf[j], bandOf[i]); }
                var layout = new int[Grid * Grid];
                for (int k = 0; k < order.Length; k++) layout[order[k]] = bandOf[k * Varieties / order.Length];
                // Simulated: soft ground higher than its neighbour wears down into it.
                var h = new float[Grid * Grid];
                var hard = new float[Grid * Grid];
                for (int i = 0; i < h.Length; i++) { h[i] = below[layout[i]].height; hard[i] = below[layout[i]].hardness; }
                var start = (float[])h.Clone();
                for (int it = 0; it < 12; it++)
                for (int z = 0; z < Grid; z++)
                for (int x = 0; x < Grid; x++)
                {
                    int i = z * Grid + x;
                    for (int d = 0; d < 4; d++)
                    {
                        int nx = (x + (d == 0 ? 1 : d == 1 ? -1 : 0) + Grid) % Grid, nz = (z + (d == 2 ? 1 : d == 3 ? -1 : 0) + Grid) % Grid;
                        int j = nz * Grid + nx;
                        float drop = h[i] - h[j];
                        if (drop <= 0f) continue;
                        float move = 0.05f * drop * (1f - hard[i]);
                        h[i] -= move; h[j] += move;
                    }
                }
                var vr = new Variety { layout = layout, offset = new float[h.Length], conc = new float[substances.Count] };
                float mean = 0f;
                for (int i = 0; i < h.Length; i++)
                {
                    vr.offset[i] = h[i] - start[i];
                    mean += h[i] / h.Length;
                    vr.hardness += hard[i] / h.Length;
                    var c = below[layout[i]].conc;
                    for (int s = 0; s < c.Length; s++) vr.conc[s] += c[s] / h.Length;
                    for (int mo = 0; mo < 12; mo++) vr.frames[mo] += below[layout[i]].frames[mo] / h.Length;
                }
                vr.height = mean;
                vs[v] = vr;
            }
            // Every scale keeps the spread of heights of the scale below (an average of 64 places would flatten out).
            float spread = Spread(vs), mid = 0f;
            foreach (var x in vs) mid += x.height / vs.Length;
            if (spread > 1e-6f) foreach (var x in vs) x.height = mid + (x.height - mid) * spreadBelow / spread;
            return vs;
        }

        static float Wrapped(float d) { d %= Grid; if (d > Grid * 0.5f) d -= Grid; if (d < -Grid * 0.5f) d += Grid; return d; }

        static float Spread(Variety[] vs)
        {
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (var v in vs) { lo = Mathf.Min(lo, v.height); hi = Mathf.Max(hi, v.height); }
            return hi - lo;
        }

        /// <summary>
        /// The ground at a point (metres from the ground's corner), read down the scales from the biggest block to the smallest no
        /// smaller than <paramref name="cell"/>: its height (relative) and what it is made of.
        /// </summary>
        public float Sample(float x, float z, float cell, float[] conc)
        {
            int top = levels.Count - 1;
            var v = levels[top][0];
            float h = v.height;
            for (int k = top; k > 0; k--)
            {
                float side = SideOf(k), child = side / Grid;
                if (child < cell * 0.5f) break;
                int ix = Mathf.Clamp(Mathf.FloorToInt(Mod(x, side) / child), 0, Grid - 1), iz = Mathf.Clamp(Mathf.FloorToInt(Mod(z, side) / child), 0, Grid - 1);
                int p = iz * Grid + ix;
                var next = levels[k - 1][v.layout[p]];
                h += next.height - v.height + v.offset[p];
                v = next;
            }
            if (conc != null) System.Array.Copy(v.conc, conc, Mathf.Min(conc.Length, v.conc.Length));
            return h;
        }

        static float Mod(float a, float m) { float r = a % m; return r < 0f ? r + m : r; }
    }
}
