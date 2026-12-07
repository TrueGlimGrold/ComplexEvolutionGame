using System;
using System.Collections.Generic;
using UnityEngine;

namespace Evolution.Viewing
{
    /// <summary>
    /// Shared pieces for the game's and the editors' on-screen panels (2026-12-07), so everything stays reachable at any
    /// interface size up to 300%:
    /// - one interface size for the game, the World Editor and the Body Editor;
    /// - rectangles that are kept inside the screen;
    /// - sections that fold open and shut;
    /// - menus: a button that opens a row of choices (wrapping onto more rows when it doesn't fit) and closes again.
    /// </summary>
    public static class UiKit
    {
        public const float MinScale = 0.6f, MaxScale = 3f;
        const string ScaleKey = "EvolutionHUD.uiScale";   // the game's key, so the size is shared with older settings

        /// <summary>The interface size (1 = 100%). Kept between sessions.</summary>
        public static float Scale
        {
            get => Mathf.Clamp(PlayerPrefs.GetFloat(ScaleKey, 1f), MinScale, MaxScale);
            set { PlayerPrefs.SetFloat(ScaleKey, Mathf.Clamp(Mathf.Round(value * 20f) / 20f, MinScale, MaxScale)); }
        }

        /// <summary>Whether a size has been chosen (the editors otherwise size themselves to the screen).</summary>
        public static bool ScaleChosen => PlayerPrefs.HasKey(ScaleKey);

        /// <summary>Keeps <paramref name="r"/> inside a <paramref name="w"/> × <paramref name="h"/> screen (in UI units), shrinking it if needed.</summary>
        public static Rect Fit(Rect r, float w, float h, float margin = 6f)
        {
            r.width = Mathf.Min(r.width, Mathf.Max(40f, w - 2f * margin));
            r.height = Mathf.Min(r.height, Mathf.Max(30f, h - 2f * margin));
            r.x = Mathf.Clamp(r.x, margin, Mathf.Max(margin, w - margin - r.width));
            r.y = Mathf.Clamp(r.y, margin, Mathf.Max(margin, h - margin - r.height));
            return r;
        }

        /// <summary>A section header that folds the section open (▾) or shut (▸). Returns whether it is open.</summary>
        public static bool Fold(ref bool open, string title, GUIStyle style = null)
        {
            if (GUILayout.Button((open ? "▾ " : "▸ ") + title, style ?? GUI.skin.label)) open = !open;
            return open;
        }

        /// <summary>One choice in a menu.</summary>
        public struct Item
        {
            public string label;
            public Action act;
            public bool enabled, on;
            public Item(string label, Action act, bool enabled = true, bool on = false) { this.label = label; this.act = act; this.enabled = enabled; this.on = on; }
        }

        /// <summary>
        /// A menu button: pressing it opens (or closes) the menu called <paramref name="id"/>. Only one menu is open at a time
        /// per <paramref name="open"/> field. Draw the open menu's choices with <see cref="Flow"/>.
        /// </summary>
        public static void MenuButton(ref string open, string id, GUIStyle style, GUIStyle onStyle, params GUILayoutOption[] options)
        {
            bool isOpen = open == id;
            if (GUILayout.Button(id + (isOpen ? " ▴" : " ▾"), isOpen && onStyle != null ? onStyle : style, options)) open = isOpen ? null : id;
        }

        /// <summary>
        /// Lays buttons out in rows <paramref name="width"/> wide, starting a new row when the next one doesn't fit.
        /// Returns true if one was pressed (its action has run).
        /// </summary>
        public static bool Flow(float width, IList<Item> items, GUIStyle style, GUIStyle onStyle = null)
        {
            bool pressed = false;
            float x = 0f;
            GUILayout.BeginHorizontal();
            foreach (var it in items)
            {
                var st = it.on && onStyle != null ? onStyle : style;
                float bw = st.CalcSize(new GUIContent(it.label)).x + st.margin.horizontal;
                if (x > 0f && x + bw > width) { GUILayout.FlexibleSpace(); GUILayout.EndHorizontal(); GUILayout.BeginHorizontal(); x = 0f; }
                bool was = GUI.enabled;
                GUI.enabled = was && it.enabled;
                if (GUILayout.Button(it.label, st)) { it.act?.Invoke(); pressed = true; }
                GUI.enabled = was;
                x += bw;
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            return pressed;
        }

        /// <summary>The height <see cref="Flow"/> will take for these items.</summary>
        public static float FlowHeight(float width, IList<Item> items, GUIStyle style)
        {
            int rows = 1; float x = 0f, rowH = style.CalcSize(new GUIContent("Ag")).y + style.margin.vertical;
            foreach (var it in items)
            {
                float bw = style.CalcSize(new GUIContent(it.label)).x + style.margin.horizontal;
                if (x > 0f && x + bw > width) { rows++; x = 0f; }
                x += bw;
            }
            return rows * rowH;
        }
    }
}
