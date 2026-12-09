using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// Phase 21 (step 198): the rain animation. Streaks fall around the camera over the cells where it is raining today; dry cells
    /// stay clear. One line mesh, rebuilt each frame (no particles).
    /// </summary>
    public sealed class RainView
    {
        /// <summary>Streaks drawn at most.</summary>
        public const int MaxStreaks = 2500;
        /// <summary>Metres around the camera's view point that rain is drawn in.</summary>
        public const float Radius = 40f;
        const float Top = 18f, Fall = 14f, StreakLength = 0.7f;

        readonly Mesh _mesh;
        readonly Material _mat;
        readonly Vector3[] _verts = new Vector3[MaxStreaks * 2];
        readonly int[] _index = new int[MaxStreaks * 2];
        readonly Vector2[] _offset = new Vector2[MaxStreaks];
        readonly float[] _phase = new float[MaxStreaks];

        public RainView()
        {
            _mesh = new Mesh { name = "Rain (runtime)", hideFlags = HideFlags.DontSave };
            _mesh.MarkDynamic();
            _mat = new Material(Shader.Find("Sprites/Default")) { color = new Color(0.78f, 0.84f, 0.95f, 0.45f), hideFlags = HideFlags.DontSave, name = "Rain (runtime)" };
            var rng = new System.Random(11);
            for (int i = 0; i < MaxStreaks; i++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2f, r = Radius * Mathf.Sqrt((float)rng.NextDouble());
                _offset[i] = new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r);
                _phase[i] = (float)rng.NextDouble();
            }
        }

        /// <summary>Draws this frame's rain around <paramref name="centre"/> (world x, z), falling at real-time speed.</summary>
        public void Draw(SimWorld w, Vector2 centre, float day, float seconds)
        {
            int n = 0;
            for (int i = 0; i < MaxStreaks; i++)
            {
                var p = centre + _offset[i];
                int cell = w.CellOf(p);
                if (cell < 0 || !w.Raining(cell, day)) continue;
                float ground = w.GroundHeight(p);
                float y = ground + Top - Mathf.Repeat(_phase[i] * Top + seconds * Fall, Top);
                _verts[n * 2] = new Vector3(p.x, y + StreakLength, p.y);
                _verts[n * 2 + 1] = new Vector3(p.x - 0.05f, y, p.y);
                n++;
            }
            if (n == 0) return;
            for (int k = 0; k < n * 2; k++) _index[k] = k;
            _mesh.Clear();
            _mesh.SetVertices(_verts, 0, n * 2);
            _mesh.SetIndices(_index, 0, n * 2, MeshTopology.Lines, 0, false);
            _mesh.bounds = new Bounds(new Vector3(centre.x, w.GroundHeight(centre) + Top * 0.5f, centre.y), new Vector3(Radius * 2f, Top * 2f, Radius * 2f));
            Graphics.DrawMesh(_mesh, Matrix4x4.identity, _mat, 0);
        }

        public void Dispose()
        {
            if (_mesh != null) Object.Destroy(_mesh);
            if (_mat != null) Object.Destroy(_mat);
        }
    }
}
