using System.Collections.Generic;
using System.Linq;
using Evolution.Creatures;
using UnityEngine;

namespace Evolution.Sim
{
    public partial class TiledWorld
    {
        /// <summary>
        /// Designer 2026-12-16: what a chunk looks like, for the layer above. A picture of its ground (a 1 mm chunk's own base materials;
        /// a bigger chunk's, the pictures of the 4 chunks of the layer below laid 2 × 2, each chunk of a layer in its own order), the same
        /// with its bodies on it as dots (what the layers above it are made of), and, when it has bodies, a film of them: where each was,
        /// facing which way, after each of its last steps, played back at <see cref="FilmFps"/> by the view of the layer above. A chunk
        /// with nothing on it is not filmed: its picture is enough. Nothing below the layer just under the one on screen is read or drawn.
        /// </summary>
        public sealed class Clip
        {
            /// <summary>Pixels along a side of a picture; frames in a film (designer 2026-12-16: one minute of the bodies' own time at 30 a second); frames played a second; the creature time a film covers (s).</summary>
            public const int Res = 128, Moments = 1800;
            public const float FilmFps = 30f, FilmSeconds = 60f;
            /// <summary>Its ground, and its ground with its own bodies as dots (made after each of its days).</summary>
            public Color32[] under, picture;
            /// <summary>Goes up each time the pictures are made again.</summary>
            public int version;

            readonly List<CreatureViews.FilmSpot>[] _film = new List<CreatureViews.FilmSpot>[Moments];
            public int filmed, head = -1;
            internal Color32[] own;
            internal float ownDay = -1e9f;
            internal readonly Dictionary<CreatureForm, Color32> colours = new Dictionary<CreatureForm, Color32>();

            /// <summary>The <paramref name="i"/>th step of the film, oldest first (looping; null before the first).</summary>
            public List<CreatureViews.FilmSpot> Moment(int i)
            {
                if (filmed == 0) return null;
                int oldest = (head - filmed + 1 + Moments) % Moments;
                return _film[(oldest + (int)Mod(i, filmed)) % Moments];
            }

            internal List<CreatureViews.FilmSpot> NextMoment()
            {
                head = (head + 1) % Moments;
                filmed = Mathf.Min(filmed + 1, Moments);
                var m = _film[head] ??= new List<CreatureViews.FilmSpot>();
                m.Clear();
                return m;
            }

            internal void StopFilm() { filmed = 0; head = -1; foreach (var m in _film) m?.Clear(); }
        }

        /// <summary>Designer 2026-12-16: pictures and films are taken only while the run is watched (Watch mode); Simulate drops them.</summary>
        public bool filming;

        /// <summary>The sim days one film covers: a minute of the bodies' own time (a sim day holds settings.crawlSecondsPerDay seconds of their moving).</summary>
        public float FilmDays => Clip.FilmSeconds / Mathf.Max(1e-6f, settings.crawlSecondsPerDay);

        /// <summary>Starts watching: every chunk's pictures taken now, smallest layer first (its films start with its next steps).</summary>
        public void StartFilming()
        {
            filming = true;
            foreach (var t in tiles)
            {
                if (t.rung >= 0 || t.sim == null) continue;
                foreach (var r in t.rungs.OrderBy(x => BlockLevelOf(SideOf(x))).ToList()) if (r.sim != null) RecordClip(r);
            }
        }

        /// <summary>Stops watching: every picture and film let go (taken anew the next time the run is watched).</summary>
        public void StopFilming()
        {
            filming = false;
            foreach (var t in tiles) foreach (var r in t.rungs) r.clip = null;
        }

        /// <summary>Which chunk of the layer below lies in a quarter (0-3: x then z) of a chunk of a variety: each variety its own order.</summary>
        public static int BelowIn(int quarter, int variety, int count) => count <= 0 ? 0 : (quarter + variety) % count;

        /// <summary>The chunks of the layer just below a chunk that have pictures, by variety.</summary>
        static List<Tile> BelowWithPictures(Tile r)
        {
            var below = new List<Tile>(4);
            int level = BlockLevelOf(SideOf(r));
            if (level > 0 && r.top != null)
                foreach (var b in r.top.rungs) if (BlockLevelOf(SideOf(b)) == level - 1 && b.clip?.picture != null) below.Add(b);
            below.Sort((a, b) => a.variety.CompareTo(b.variety));
            return below;
        }

        /// <summary>Films a frame of a chunk with bodies on it (after each of its steps while filmed; only its last <see cref="Clip.Moments"/> are kept: its last minute).</summary>
        static void FilmStep(Tile r)
        {
            var m = (r.clip ??= new Clip()).NextMoment();
            foreach (var c in r.Pop.creatures)
                if (!c.dead && !c.Visitor) m.Add(CreatureViews.FilmSpot.Of(c));
        }

        /// <summary>A chunk's pictures after its day (its layer ran after the one below, whose pictures are today's).</summary>
        void RecordClip(Tile r)
        {
            if (!filming || r.top == null || r.sim == null) return;
            var clip = r.clip ??= new Clip();
            int n = Clip.Res, half = n / 2;
            clip.under ??= new Color32[n * n];
            clip.picture ??= new Color32[n * n];
            var under = clip.under;
            var below = BelowWithPictures(r);
            if (below.Count > 0)
            {
                for (int q = 0; q < 4; q++)
                {
                    var src = below[BelowIn(q, r.variety, below.Count)].clip.picture;
                    int ox = (q % 2) * half, oz = (q / 2) * half;
                    for (int z = 0; z < half; z++)
                    for (int x = 0; x < half; x++)
                    {
                        int i = 2 * z * n + 2 * x;
                        Color32 a = src[i], b = src[i + 1], c = src[i + n], d = src[i + n + 1];
                        under[(oz + z) * n + ox + x] = new Color32((byte)((a.r + b.r + c.r + d.r) >> 2), (byte)((a.g + b.g + c.g + d.g) >> 2), (byte)((a.b + b.b + c.b + d.b) >> 2), 255);
                    }
                }
            }
            else
            {
                OwnGround(r, clip);
                System.Array.Copy(clip.own, under, n * n);
            }
            var px = clip.picture;
            System.Array.Copy(under, px, n * n);
            // (designer 2026-12-16: no body is put in a picture: a layer's pictures are its tiles' ground only; its bodies are filmed)
            bool any = false;
            foreach (var c in r.Pop.creatures) if (!c.dead && !c.Visitor) { any = true; break; }
            if (!any && clip.filmed > 0) clip.StopFilm();   // (nothing on it: a picture is enough)
            if (clip.colours.Count > 4096) clip.colours.Clear();
            clip.version++;
        }

        /// <summary>A bottom chunk's own ground (its base materials as they look), made again every few days.</summary>
        static void OwnGround(Tile r, Clip clip)
        {
            if (clip.own != null && r.sim.Day - clip.ownDay < 5f) return;
            int n = Clip.Res;
            clip.own ??= new Color32[n * n];
            clip.ownDay = r.sim.Day;
            var w = r.sim.world;
            var soil = w.SoilColours;
            int cells = Mathf.Max(1, w.activeW);
            for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                int cell = Mathf.Min(cells - 1, z * cells / n) * w.size + Mathf.Min(cells - 1, x * cells / n);
                var c = GroundLook.Natural(w, r.sim.settings, soil[cell], cell, r.sim.Day, out _);
                if (w.openWater[cell]) c = new Color(0.25f, 0.45f, 0.65f);
                c.a = 1f;
                clip.own[z * n + x] = c;
            }
        }
    }
}
