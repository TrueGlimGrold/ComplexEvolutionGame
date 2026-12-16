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
        int _ladderTile = -1, _ladderStep = int.MaxValue;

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
                if (LadderOn && LadderTop != null)
                {
                    var steps = LadderView.Steps(LadderTop);
                    return steps[Mathf.Clamp(LadderStepShown, 0, steps.Count - 1)].Where(t => t.sim != null && t.Pop != null).Select(t => t.Pop).ToList();
                }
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
            return $"{top.Name}: step {LadderStepShown + 1} of {LadderSteps} — {_ladderView.Describe()}";
        }

        void LadderShortcuts()
        {
            if (Tiles == null) return;
            if (InWorldScene && Input.GetKeyDown(KeyCode.K)) SetLadder(!LadderOn);   // (designer 2026-12-16: the evolution scene is always the ladder)
            if (!LadderOn) return;
            if (Input.GetKeyDown(KeyCode.PageUp)) LadderStepBy(1);
            if (Input.GetKeyDown(KeyCode.PageDown)) LadderStepBy(-1);
        }

        /// <summary>Draws the ladder view (instead of the painted world) when it is on. True if it drew.</summary>
        bool SyncLadder(Camera cam)
        {
            if (LadderOn && (Tiles == null || LadderTop == null)) SetLadder(false);
            if (!LadderOn && !InWorldScene && Tiles != null && LadderTop != null) SetLadder(true);   // (designer 2026-12-16: the evolution scene starts in the ladder, and stays there)
            if (Tiles != null) Tiles.watched = LadderOn ? LadderTop : null;   // (designer 2026-12-16: a ladder on screen never sleeps)
            if (!LadderOn) return false;
            _ladderView ??= new LadderView(transform);
            _ladderView.Show(LadderTop, LadderStepShown);
            _groundViews?.SetVisible(false);
            _ladderView.Sync(cam, creatureDetailDistance, drawDistance);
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
