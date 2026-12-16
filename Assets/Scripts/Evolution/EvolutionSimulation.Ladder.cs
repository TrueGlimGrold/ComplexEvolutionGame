using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Evolution.Viewing;

namespace Evolution.Sim
{
    /// <summary>
    /// Designer 2026-12-15, the ladder view: in an evolving-biomes world, one biome's scale ladder shown in place of the painted world,
    /// a step at a time, from its 1 mm chunks (4 side by side) up to its tile. K turns it on and off; Page Up / Page Down step up and
    /// down the ladder; the HUD has the same, and picks the biome.
    /// </summary>
    public partial class EvolutionSimulation
    {
        LadderView _ladderView;
        int _ladderTile = -1, _ladderStep = int.MaxValue, _ladderSection = -1;

        /// <summary>The ladder view is on (only in a world of biome tiles).</summary>
        public bool LadderOn { get; private set; }

        /// <summary>The biome tiles whose ladders can be shown (those simulated now).</summary>
        List<TiledWorld.Tile> LadderTiles => Tiles == null ? new List<TiledWorld.Tile>() : Tiles.tiles.Where(t => t.sim != null).ToList();

        public TiledWorld.Tile LadderTop
        {
            get
            {
                var l = LadderTiles;
                if (l.Count == 0) return null;
                if (_ladderTile < 0 || _ladderTile >= l.Count) _ladderTile = Mathf.Max(0, l.IndexOf(Tiles.founderTile));
                return l[_ladderTile];
            }
        }

        /// <summary>The steps of the shown biome's ladder, and the one shown (0: the smallest).</summary>
        public int LadderSteps => LadderTop != null ? LadderView.Steps(LadderTop).Count : 0;
        public int LadderStepShown => Mathf.Clamp(_ladderStep, 0, Mathf.Max(0, LadderSteps - 1));

        /// <summary>Designer 2026-12-16: which of a layer's 4 chunks is on screen (−1: all 4 together; the top layer is one piece).</summary>
        public int LadderSection => _ladderSection;
        /// <summary>The chunks of a layer on screen: the one picked, or all of them.</summary>
        public static List<TiledWorld.Tile> SectionOf(List<TiledWorld.Tile> layer, int section) =>
            section >= 0 && layer.Count > 1 ? new List<TiledWorld.Tile> { layer[Mathf.Min(section, layer.Count - 1)] } : layer;
        public void SetLadderSection(int section) => _ladderSection = Mathf.Clamp(section, -1, TiledWorld.Varieties - 1);
        /// <summary>The next section: all 4, then each in turn.</summary>
        public void LadderSectionBy(int d) => _ladderSection = (_ladderSection + 1 + d + TiledWorld.Varieties + 1) % (TiledWorld.Varieties + 1) - 1;
        /// <summary>The chunks on screen now.</summary>
        public List<TiledWorld.Tile> ShownChunks
        {
            get
            {
                if (!LadderOn || LadderTop == null) return new List<TiledWorld.Tile>();
                var steps = LadderView.Steps(LadderTop);
                return SectionOf(steps[Mathf.Clamp(LadderStepShown, 0, steps.Count - 1)], _ladderSection);
            }
        }

        public void SetLadder(bool on)
        {
            if (on && LadderTop == null) on = false;
            if (on == LadderOn) return;
            LadderOn = on;
            if (on)
            {
                _ladderStep = int.MaxValue;   // (starts at the top: the tile)
                SelectedCreature = null;
                var orbit = Camera.main != null ? Camera.main.GetComponent<OrbitCamera>() : null;
                if (orbit != null) { orbit.target = new Vector3(0f, 0f, 0f); orbit.distance = LadderView.ShownSide * 0.9f; }
            }
            else { _ladderView?.Clear(); _groundViews?.SetVisible(true); }
        }

        /// <summary>Designer 2026-12-16: the populations of what is on screen: the ladder step shown (its chunks), else every population.</summary>
        public List<Creatures.CreaturePopulation> ShownPopulations
        {
            get
            {
                if (LadderOn && LadderTop != null) return ShownChunks.Where(t => t.sim != null && t.Pop != null).Select(t => t.Pop).ToList();
                return Populations.ToList();
            }
        }

        /// <summary>Designer 2026-12-16: shows a step of a biome's ladder (from the species list: where a species lives).</summary>
        public void LadderGoTo(TiledWorld.Tile top, int step)
        {
            SetLadder(true);
            var l = LadderTiles;
            if (top != null && l.Contains(top)) _ladderTile = l.IndexOf(top);
            _ladderStep = Mathf.Clamp(step, 0, Mathf.Max(0, LadderSteps - 1));
        }

        /// <summary>One step down (−1, a smaller scale) or up (+1) the ladder.</summary>
        public void LadderStepBy(int d) => _ladderStep = Mathf.Clamp(LadderStepShown + d, 0, Mathf.Max(0, LadderSteps - 1));

        /// <summary>The next or previous biome's ladder (shown from its top).</summary>
        public void LadderTileBy(int d)
        {
            var l = LadderTiles;
            if (l.Count == 0) return;
            _ladderTile = ((LadderTop != null ? l.IndexOf(LadderTop) : 0) + d + l.Count) % l.Count;
            _ladderStep = int.MaxValue;
        }

        /// <summary>A line for the HUD: the biome and the step shown.</summary>
        public string LadderInfo()
        {
            var top = LadderTop;
            if (!LadderOn || top == null || _ladderView == null) return "";
            string section = LadderStepShown < LadderSteps - 1 ? (_ladderSection >= 0 ? $", section {_ladderSection + 1} of {TiledWorld.Varieties}" : $", all {TiledWorld.Varieties} sections") : "";
            return $"{top.Name}: step {LadderStepShown + 1} of {LadderSteps}{section} — {_ladderView.Describe()}";
        }

        void LadderShortcuts()
        {
            if (Tiles == null) return;
            if (InWorldScene && Input.GetKeyDown(KeyCode.K)) SetLadder(!LadderOn);   // (designer 2026-12-16: the evolution scene is always the ladder)
            if (!LadderOn) return;
            if (Input.GetKeyDown(KeyCode.PageUp)) LadderStepBy(1);
            if (Input.GetKeyDown(KeyCode.PageDown)) LadderStepBy(-1);
            if (Input.GetKeyDown(KeyCode.Tab)) LadderSectionBy(1);
        }

        /// <summary>Draws the ladder view (instead of the painted world) when it is on. True if it drew.</summary>
        bool SyncLadder(Camera cam)
        {
            if (LadderOn && (Tiles == null || LadderTop == null)) SetLadder(false);
            if (!LadderOn && !InWorldScene && Tiles != null && LadderTop != null) SetLadder(true);   // (designer 2026-12-16: the evolution scene starts in the ladder, and stays there)
            if (Tiles != null) Tiles.watched = LadderOn ? LadderTop : null;   // (designer 2026-12-16: a ladder on screen never sleeps)
            if (!LadderOn) return false;
            _ladderView ??= new LadderView(transform);
            _ladderView.Show(LadderTop, LadderStepShown, _ladderSection);
            _groundViews?.SetVisible(false);
            _ladderView.Sync(cam, creatureDetailDistance, drawDistance);
            return true;
        }

        /// <summary>
        /// Designer 2026-12-16: where a body (or a point of its ground) is drawn, <paramref name="lift"/> of its own metres above it, and
        /// how much it is magnified there. In the ladder view: on its chunk as shown (false if it is not on the step and section on screen);
        /// else in the world.
        /// </summary>
        bool ShownAt(Creatures.Creature c, Vector2 p, float lift, out Vector3 at, out float magnify)
        {
            if (LadderOn)
            {
                magnify = 1f; at = default;
                if (_ladderView == null) return false;
                var w = _ladderView.Where(c, out magnify, p);
                if (!w.HasValue) return false;
                at = w.Value + Vector3.up * lift * magnify;
                return true;
            }
            magnify = 1f;
            at = Sim.world.At(ShownPos(c, p), lift);
            return true;
        }

        /// <summary>The height of what is shown under a point (the ladder view's ground when it is on).</summary>
        float ShownGround(Vector2 p) => LadderOn && _ladderView != null ? _ladderView.GroundAt(p) : Sim.world.GroundHeight(p);

        void ClearLadder()
        {
            _ladderView?.Clear();
            LadderOn = false;
            _ladderTile = -1;
            _ladderStep = int.MaxValue;
        }
    }
}
