using Evolution.World;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// Designer tool 3: painting a world from biomes in the setup screen. The biome buttons choose the brush; clicking or
    /// dragging over the map paints its squares. Borders blend over a few metres and wander, so they never look ruled.
    /// </summary>
    public partial class EvolutionHUD
    {
        string _brush = "";

        static readonly Color[] RegionColors =
        {
            new Color(0.45f, 0.62f, 0.35f), new Color(0.80f, 0.68f, 0.40f), new Color(0.85f, 0.88f, 0.95f), new Color(0.65f, 0.45f, 0.30f),
            new Color(0.35f, 0.55f, 0.70f), new Color(0.30f, 0.70f, 0.55f), new Color(0.55f, 0.35f, 0.35f), new Color(0.55f, 0.55f, 0.55f),
        };

        Color RegionColor(string biome)
        {
            if (string.IsNullOrEmpty(biome)) return RegionColors[0];
            int i = _biomes != null ? _biomes.IndexOf(biome) : -1;
            return RegionColors[(i < 0 ? biome.Length : i + 1) % RegionColors.Length];
        }

        /// <summary>The biome buttons pick the brush when painting, otherwise the one biome of the world.</summary>
        void PickBiome(SimSettings s, string b)
        {
            if (Painting(s)) _brush = b; else s.biome = b;
        }

        bool BiomeOn(SimSettings s, string b) => Painting(s) ? _brush == b : s.biome == b;

        // (Unity never leaves a serialized class null, so an unpainted map is one without squares.)
        static bool Painting(SimSettings s) => s.regions != null && s.regions.Valid;

        void RegionPainter(SimSettings s)
        {
            bool paint = ToggleRow("Paint regions", Painting(s));
            if (paint && !Painting(s)) { s.regions = new RegionMap(8, s.biome ?? ""); _brush = s.biome ?? ""; }
            else if (!paint && Painting(s)) s.regions = null;
            if (!Painting(s)) return;
            s.biomeTiles = ToggleRow("Run as biome tiles (faster: one small piece of each biome, shown on all its squares)", s.biomeTiles);
            if (GUILayout.Button("World of evolving biomes (life starts in the two Paradises; six biomes harden, Shifting changes itself)"))
            { BiomeLibrary.List(); s.regions = TiledWorld.BiomesWorld(); s.biomeTiles = true; _biomes = BiomeLibrary.List(); }
            var r = s.regions;
            GUILayout.Label("Choose a biome above, then click or drag over the map. Each region gets the same kinds of land as its biome, laid out anew; borders blend.", _small);
            float side = 216f;
            var rect = GUILayoutUtility.GetRect(side, side, GUILayout.Width(side), GUILayout.Height(side));
            float sq = side / r.size;
            var old = GUI.color;
            for (int z = 0; z < r.size; z++)
            for (int x = 0; x < r.size; x++)
            {
                // North (larger z) at the top, like the map seen from above.
                var cell = new Rect(rect.x + x * sq, rect.y + (r.size - 1 - z) * sq, sq - 1f, sq - 1f);
                GUI.color = RegionColor(r.BiomeAt(x, z));
                GUI.DrawTexture(cell, Texture2D.whiteTexture);
            }
            GUI.color = old;
            var e = Event.current;
            if ((e.type == EventType.MouseDown || e.type == EventType.MouseDrag) && e.button == 0 && rect.Contains(e.mousePosition))
            {
                int x = Mathf.Clamp((int)((e.mousePosition.x - rect.x) / sq), 0, r.size - 1);
                int z = r.size - 1 - Mathf.Clamp((int)((e.mousePosition.y - rect.y) / sq), 0, r.size - 1);
                r.Paint(x, z, _brush);
                e.Use();
            }
            // The key: which colour is which biome.
            GUILayout.BeginHorizontal();
            int shown = 0;
            foreach (var b in r.biomes)
            {
                bool used = false;
                foreach (int c in r.cells) if (r.biomes[c] == b) { used = true; break; }
                if (!used) continue;
                if (shown > 0 && shown % 3 == 0) { GUILayout.EndHorizontal(); GUILayout.BeginHorizontal(); }
                var sw = GUILayoutUtility.GetRect(12f, 12f, GUILayout.Width(12f), GUILayout.Height(12f));
                GUI.color = RegionColor(b);
                GUI.DrawTexture(new Rect(sw.x, sw.y + 2f, 11f, 11f), Texture2D.whiteTexture);   // the colour key
                GUI.color = old;
                GUILayout.Label(string.IsNullOrEmpty(b) ? "Temperate" : b, _small, GUILayout.Width(110));
                shown++;
            }
            GUILayout.EndHorizontal();
            r.blend = IntRow("Border width", r.blend, 1, 16, $"{r.blend} cells");
            if (GUILayout.Button("Fill all with the brush", _button)) for (int i = 0; i < r.cells.Length; i++) r.Paint(i % r.size, i / r.size, _brush);
        }
    }
}
