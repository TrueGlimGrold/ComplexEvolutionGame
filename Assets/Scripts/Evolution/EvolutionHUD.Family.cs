using System.Collections.Generic;
using Evolution.Creatures;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// The family tree browser (designer tool 3). Every species of a family comes from one ancestor; creatures brought into
    /// the world start families of their own. Living species are drawn bold and thick, with their ancestors back to the
    /// root; dead side branches are hidden until "Everything" is chosen. Clicking a species shows it and offers to go to
    /// one of its creatures, copy it, or edit it into a new branch.
    /// </summary>
    public partial class EvolutionHUD
    {
        bool _phyloAll;
        Species _phyloPick;
        Vector2 _phyloScroll;
        string _phyloNote;

        /// <summary>The species shown, in family order (each under its parent), and the families' roots.</summary>
        List<Species> FamilyRows(CreaturePopulation cp, out int hidden)
        {
            var living = new HashSet<Species>();
            foreach (var s in cp.species)
                if (!s.Extinct)
                    for (var a = s; a != null && living.Add(a); a = a.parent) { }
            var rows = new List<Species>();
            int skip = 0;
            void Walk(Species s)
            {
                if (!_phyloAll && !living.Contains(s)) { skip++; return; }
                rows.Add(s);
                // Living children first, the biggest at the top.
                var kids = cp.species.FindAll(c => c.parent == s);
                kids.Sort((a, b) => a.Extinct != b.Extinct ? (a.Extinct ? 1 : -1) : b.alive != a.alive ? b.alive.CompareTo(a.alive) : a.bornYear.CompareTo(b.bornYear));
                foreach (var c in kids) Walk(c);
            }
            foreach (var s in cp.species) if (s.parent == null) Walk(s);
            hidden = skip;
            return rows;
        }

        static Species RootOf(Species s) { while (s.parent != null) s = s.parent; return s; }

        void PhyloPanel(EvolutionSim sim)
        {
            var cp = sim.creatures;
            if (_white == null) _white = Texture2D.whiteTexture;
            var rows = FamilyRows(cp, out int hidden);
            if (_phyloPick != null && !cp.species.Contains(_phyloPick)) _phyloPick = null;

            var room = CenterRect(680f, 4000f);
            float w = room.width, rowH = 18f;
            float details = _phyloPick != null ? Mathf.Min(112f, room.height * 0.4f) : 0f;
            float listH = Mathf.Max(30f, Mathf.Min(rows.Count * rowH + 6f, room.height - 70f - details));
            var area = new Rect(room.x, room.y, w, 70f + listH + details);
            _center = area;
            GUI.Box(area, GUIContent.none, _box);
            GUI.Label(new Rect(area.x + 8, area.y + 4, w - 120, 18), $"<b>Family tree</b>: {cp.species.Count} species in all, years 0–{sim.Years:0}", _small);
            if (GUI.Button(new Rect(area.xMax - 28, area.y + 4, 22, 18), "×", _button)) { panel = Panel.None; return; }
            if (GUI.Button(new Rect(area.x + 8, area.y + 24, 110, 18), "Living lines", _phyloAll ? _button : _buttonOn)) _phyloAll = false;
            if (GUI.Button(new Rect(area.x + 122, area.y + 24, 90, 18), "Everything", _phyloAll ? _buttonOn : _button)) _phyloAll = true;
            if (!_phyloAll && hidden > 0) GUI.Label(new Rect(area.x + 220, area.y + 24, w - 230, 18), $"{hidden} dead side branches hidden", _small);

            float x0 = area.x + 96f, x1 = area.xMax - 22f, top = area.y + 48f;
            float t1 = Mathf.Max(1f, sim.Years);
            float X(float year) => Mathf.Lerp(x0, x1, Mathf.Clamp01(year / t1));
            var rowOf = new Dictionary<Species, int>();
            for (int i = 0; i < rows.Count; i++) rowOf[rows[i]] = i;

            var view = new Rect(area.x + 4, top, w - 8, listH);
            _phyloScroll = GUI.BeginScrollView(view, _phyloScroll, new Rect(0, 0, w - 26, rows.Count * rowH + 4f));
            float ox = area.x + 4;   // the scroll view's own coordinates start at its corner
            var old = GUI.color;
            Species lastRoot = null;
            for (int i = 0; i < rows.Count; i++)
            {
                var s = rows[i];
                float y = i * rowH + rowH * 0.5f;
                var root = RootOf(s);
                if (root != lastRoot && i > 0)
                {
                    GUI.color = new Color(1f, 1f, 1f, 0.15f);
                    GUI.DrawTexture(new Rect(0, i * rowH, w - 26, 1f), _white);   // a line between families
                }
                lastRoot = root;
                float end = s.Extinct ? s.extinctYear : sim.Years;
                Color col = s.Extinct ? new Color(0.5f, 0.5f, 0.5f) : CreatureViews.FormColor(s.type);
                float thick = s.Extinct ? 1.5f : 3f + Mathf.Min(6f, s.alive / 10f);
                if (s == _phyloPick) { GUI.color = new Color(1f, 1f, 1f, 0.12f); GUI.DrawTexture(new Rect(0, i * rowH, w - 26, rowH), _white); }
                GUI.color = col;
                GUI.DrawTexture(new Rect(X(s.bornYear) - ox, y - thick * 0.5f, Mathf.Max(2f, X(end) - X(s.bornYear)), thick), _white);
                if (s.parent != null && rowOf.TryGetValue(s.parent, out int pr))
                {
                    float py = pr * rowH + rowH * 0.5f;
                    GUI.color = new Color(col.r, col.g, col.b, 0.6f);
                    GUI.DrawTexture(new Rect(X(s.bornYear) - ox - 0.5f, Mathf.Min(py, y), 1f, Mathf.Abs(y - py)), _white);
                }
                GUI.color = Color.white;
                string label = s.Extinct ? $"<color=#8a8a8a>{s.name}</color>" : $"<b>{s.name}</b> {s.alive}";
                if (s.parent == null) label = (s.Extinct ? "<color=#8a8a8a>◆</color> " : "◆ ") + label;   // the family's ancestor
                GUI.Label(new Rect(2, y - 9, 92, 18), label, _small);
                if (GUI.Button(new Rect(0, i * rowH, w - 26, rowH), GUIContent.none, GUIStyle.none)) { _phyloPick = s == _phyloPick ? null : s; _phyloNote = null; }
            }
            GUI.color = old;
            GUI.EndScrollView();

            float by = top + listH + 4f;
            var (count, shannon, niche) = cp.Diversity();
            int families = 0; foreach (var s in cp.species) if (s.parent == null) families++;
            GUI.Label(new Rect(area.x + 8, by, w - 16, 16), $"{count} species alive in {families} famil{(families == 1 ? "y" : "ies")} · Shannon {shannon:0.00} · niche spread {niche:0.00} · ◆ = a family's first ancestor", _small);
            if (_phyloPick != null) SpeciesDetails(sim, _phyloPick, new Rect(area.x + 8, by + 20f, w - 16, details - 8f));
        }

        void SpeciesDetails(EvolutionSim sim, Species s, Rect r)
        {
            var cp = sim.creatures;
            var f = s.type;
            GUILayout.BeginArea(r);
            var root = RootOf(s);
            string family = root == s ? (s.parent == null && s.bornYear <= 0.01f ? "the first ancestor" : "the first of its own family") : $"of the family of {root.name}";
            GUILayout.Label($"<b>Species {s.name}</b>, {family}. " + (s.parent != null ? $"Split from {s.parent.name} in year {s.bornYear:0}. " : $"Began in year {s.bornYear:0}. ") +
                            (s.Extinct ? $"Died out in year {s.extinctYear:0}." : $"<b>{s.alive}</b> alive now."), _small);
            GUILayout.Label($"{s.totalBorn} born in all, at most {s.peak} at once, {s.forms} forms. Its type: {f.body.mass:0.##} kg, {f.plan.length:0.##} m long" +
                            (f.Exact ? $", {f.graph.sections.Count} sections (exact body)." : $", {f.Joints} joints."), _small);
            GUILayout.BeginHorizontal();
            var member = s.Extinct ? null : cp.creatures.Find(c => !c.dead && cp.SpeciesOf(c.form) == s);
            GUI.enabled = member != null;
            if (GUILayout.Button("Show me one", _button))
            {
                _run.SelectedCreature = member; _run.Selected = null; _run.follow = true;
                var orbit = Camera.main != null ? Camera.main.GetComponent<Viewing.OrbitCamera>() : null;
                if (orbit != null) orbit.SetFlying(false);
            }
            GUI.enabled = true;
            if (GUILayout.Button("Copy seed string", _button)) { GUIUtility.systemCopyBuffer = SeedString.Export(f); _phyloNote = "Copied: paste it in the designer, or start a world with it."; }
            GUI.enabled = member != null;
            if (GUILayout.Button("Edit as a new branch…", _button)) _run.EditAsBranch(member);
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            if (!string.IsNullOrEmpty(_phyloNote)) GUILayout.Label("<color=#ffd060>" + _phyloNote + "</color>", _small);
            GUILayout.EndArea();
        }
    }
}
