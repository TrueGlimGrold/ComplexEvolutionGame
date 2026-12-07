using System.Collections.Generic;
using Evolution.Sim;
using UnityEngine;

namespace Evolution.Creatures
{
    /// <summary>
    /// Creatures in caves and finding their way (roadmap step 172). A creature in a cave stands on a cave floor
    /// (<see cref="Creature.caveY"/>) under the ground; it walks along the floors, goes in and out through the mouths, sees
    /// nothing where no light reaches (hearing, smell and touch still work, within the same space), and feels the cave's
    /// steady temperature and thinner air. On the open ground, when the straight way is blocked (a cliff it can't climb,
    /// water it can't swim), it follows the coarse navigation graph, costing each link with its own ability card.
    /// </summary>
    public partial class CreaturePopulation
    {
        /// <summary>How far a creature notices a cave mouth (its dark opening), metres.</summary>
        public const float MouthSenseRange = 25f;
        /// <summary>How long a path stays good before it is worked out again, days.</summary>
        public const float PathDays = 2f;

        public int caveEntries, caveExits, pathsFound, pathsFailed;

        public static bool InCave(Creature c) => !float.IsNaN(c.caveY);

        /// <summary>Where a creature is in 3D: on its cave floor, or on the top surface.</summary>
        public Vector3 Pos3(Creature c) => InCave(c) ? new Vector3(c.pos.x, c.caveY, c.pos.y) : _sim.world.At(c.pos);

        static bool InCave(Target t) => t.body != null ? InCave(t.body) : t.carcass != null ? t.carcass.inCave : t.underground;
        static float CaveYOf(Target t) => t.body != null ? t.body.caveY : t.carcass != null ? t.carcass.caveY : t.y;

        /// <summary>Could these two things be in touch at all: both on the open ground, or both in a cave within a few metres of height?</summary>
        static bool SameSpace(bool aCave, float aY, bool bCave, float bY) => aCave == bCave && (!aCave || Mathf.Abs(aY - bY) < 2.5f);
        bool SameSpace(Creature c, Target t) => SameSpace(InCave(c), c.caveY, InCave(t), CaveYOf(t));

        /// <summary>The floor of a cave in the column under <paramref name="p"/> nearest to height <paramref name="y"/> (within a step down or up).</summary>
        public bool CaveFloorNear(Vector2 p, float y, out float floorY, float down = 2.2f, float up = 1.6f)
        {
            floorY = float.NaN;
            var w = _sim.world;
            int cell = w.CellOf(p);
            if (cell < 0) return false;
            var v = w.Cave(w.ChunkOfCell[cell]);
            if (v == null) return false;
            int x = cell % w.size - v.x0, z = cell / w.size - v.z0;
            float best = float.MaxValue;
            int y0 = Mathf.Max(1, v.LayerOf(y - down)), y1 = Mathf.Min(v.ny - 1, v.LayerOf(y + up));
            for (int ly = y0; ly <= y1; ly++)
            {
                if (!v.Open(x, ly, z) || v.Open(x, ly - 1, z)) continue;     // a floor: air with rock under it
                float fy = v.y0 + ly * v.voxel;
                if (fy >= w.height[cell] - 0.25f) continue;                    // that's the open ground, not a cave
                float d = Mathf.Abs(fy - y);
                if (d < best) { best = d; floorY = fy; }
            }
            return !float.IsNaN(floorY);
        }

        /// <summary>The nearest cave mouth within <paramref name="range"/>: where to step in (on the ground) and the floor just inside.</summary>
        public bool MouthNear(Vector2 p, float range, out Vector2 mouth, out float insideY)
        {
            mouth = default; insideY = float.NaN;
            var w = _sim.world;
            float best = range * range;
            int ch0 = w.ChunkIndexClamped(p);
            var k0 = w.Chunks[ch0];
            int span = Mathf.CeilToInt(range / (w.ChunkCells * w.cellSize)) + 1;
            for (int dz = -span; dz <= span; dz++)
            for (int dx = -span; dx <= span; dx++)
            {
                int cx = k0.cx + dx, cz = k0.cz + dz;
                if (cx < 0 || cz < 0 || cx >= w.ChunkSide || cz >= w.ChunkSide) continue;
                var v = w.Cave(cz * w.ChunkSide + cx);
                if (v == null) continue;
                foreach (int cell in v.mouthCells)
                {
                    Vector2 cc = w.CellCenter(cell);
                    float d = (cc - p).sqrMagnitude;
                    if (d >= best) continue;
                    if (!CaveFloorNear(cc, w.height[cell] - 1f, out float fy, 2.5f, 0.9f)) continue;
                    best = d; mouth = cc; insideY = fy;
                }
            }
            return !float.IsNaN(insideY);
        }

        /// <summary>
        /// One step along a cave floor: the next point must have a floor within a step of this one. Where the cave opens to the
        /// sky at about the same height, it walks out onto the ground.
        /// </summary>
        bool StepUnderground(Creature c, Vector2 next, out float nextY, out bool outside)
        {
            var w = _sim.world;
            outside = false;
            nextY = c.caveY;
            int cell = w.CellOf(next);
            if (cell < 0) return false;
            // The open ground right there, within a step: out of the cave.
            float ground = w.height[cell];
            if (!w.openWater[cell] && ground - c.caveY <= 3.5f && ground - c.caveY >= -1.2f && (w.IsCaveMouth(w.CellOf(c.pos)) || w.IsCaveMouth(cell)))
            {
                outside = true;
                return true;
            }
            return CaveFloorNear(next, c.caveY, out nextY, 1.2f, 1.2f);
        }

        void EnterCave(Creature c, float floorY)
        {
            c.caveY = floorY;
            caveEntries++;
        }

        void LeaveCave(Creature c)
        {
            c.caveY = float.NaN;
            caveExits++;
        }


        /// <summary>Where its aim is in 3D (on a cave floor or the top surface).</summary>
        Vector3 AimPos3(Creature c)
        {
            var p = c.aim.Pos;
            return InCave(c.aim) ? new Vector3(p.x, CaveYOf(c.aim), p.y) : _sim.world.At(p);
        }

        /// <summary>
        /// Its aim is in the other space (in a cave while it is outside, or outside while it is in one): it heads for the cave
        /// mouth nearest the aim and goes down there, or walks the cave floors to the nearest mouth and climbs out. True once
        /// it is in the same space as its aim.
        /// </summary>
        bool CrossOver(Creature c, float days, float speed, bool fast)
        {
            if (!CanMove(c)) { c.state = CreatureState.Idle; return false; }
            bool leaving = InCave(c);
            if (!MouthNear(leaving ? c.pos : c.aim.Pos, 60f, out var mouth, out float inside))
            {
                if (leaving) LeaveCave(c);   // (no mouth it knows of: it finds its own way up)
                else { c.state = CreatureState.Idle; c.decisionTimer = 0f; return false; }
                return true;
            }
            Vector2 to = mouth - c.pos;
            float dist = to.magnitude;
            if (dist > 1e-4f) c.heading = Mathf.Atan2(to.x, to.y) * Mathf.Rad2Deg;
            if (dist <= 1f)
            {
                c.pos = mouth;
                if (leaving) LeaveCave(c); else EnterCave(c, inside);
                return true;
            }
            c.state = CreatureState.Moving;
            Move(c, to / dist, speed, days, dist, fast);
            return InCave(c) != leaving;
        }

        static readonly float[] CaveTurns = { 0f, 35f, -35f, 70f, -70f, 110f, -110f };

        /// <summary>
        /// Walks along the cave floors, a metre at a time (so it never passes through rock), feeling its way round walls.
        /// Slower in the dark. At a mouth it can walk out onto the open ground.
        /// </summary>
        void MoveUnderground(Creature c, Vector2 dir, float step, float days)
        {
            var w = _sim.world;
            if (!CaveFloorNear(c.pos, c.caveY, out float here, 1.5f, 1.5f)) { LeaveCave(c); return; }   // lost its floor (e.g. let out of a gut)
            c.caveY = here;
            if (Dark(c)) step *= 0.6f;
            float left = step, moved = 0f;
            while (left > 1e-4f)
            {
                float sub = Mathf.Min(1f, left);
                bool stepped = false;
                foreach (float turn in CaveTurns)
                {
                    Vector2 d = turn == 0f ? dir : Rotate(dir, turn);
                    Vector2 n = c.pos + d * sub;
                    if (!w.InBounds(n) || !StepUnderground(c, n, out float ny, out bool outside)) continue;
                    c.pos = n;
                    moved += sub;
                    if (turn != 0f) { dir = d; c.heading = Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg; }
                    if (outside) LeaveCave(c); else c.caveY = ny;
                    stepped = true;
                    break;
                }
                if (!stepped) { c.heading += 180f + Rand(-60f, 60f); break; }
                if (!InCave(c)) break;
                left -= sub;
            }
            if (moved <= 0f) return;
            c.moveMode = MoveMode.Ground;
            c.distance += moved;
            c.energy -= moved * c.form.MoveCostPerMetre(_sim.settings) * c.growth;
            float perCycle = (c.form.gait != null && c.form.gait.Moves ? c.form.gait.cycleDistance : c.form.body.stride * c.form.body.gripEfficiency) * LengthScale(c);
            c.gaitPhase += moved / Mathf.Max(1e-3f, perCycle);
            c.surface = InCave(c) ? PatchKind.CaveFloor : SurfaceFor(MoveMode.Ground, w, w.CellOf(c.pos), c.surface);
        }

        /// <summary>The cost for this body to take a link of the navigation graph, in walk-metres (infinity: it can't).</summary>
        float LinkCost(Creature c, in NavLink l, in NavNode from)
        {
            var card = c.form.ability;
            float len = Mathf.Max(0.1f, l.length);
            if (card == null)
            {
                if (l.need == NavNeed.Walk) return len;
                return float.PositiveInfinity;
            }
            float walk = card.walk > 0f ? card.walk : Mathf.Max(1e-4f, card.run);
            float walkCost = card.walkCostPerMetre > 0f ? card.walkCostPerMetre : Mathf.Max(1e-6f, card.runCostPerMetre);
            float best = float.PositiveInfinity;
            if (card.canTakeOff && card.flySpeed > 0f) best = len * (card.flyCostPerMetre > 0f ? card.flyCostPerMetre / walkCost : 3f);
            switch (l.need)
            {
                case NavNeed.Walk: best = Mathf.Min(best, len); break;
                case NavNeed.Climb:
                    if (l.rise < 0f && card.steepestHold < l.angle) best = Mathf.Min(best, len * 1.5f);   // a drop it can't hold: it falls (risky but fast)
                    else if (ClimbAt(card, l.angle) > 0f || l.rise > 0f && l.rise <= card.jumpHeight)
                        best = Mathf.Min(best, len * (card.climbCostPerMetre > 0f ? card.climbCostPerMetre / walkCost : 2f));
                    break;
                case NavNeed.Swim:
                    if (Mathf.Max(card.swimSurface, card.swimSubmerged) > 0f) best = Mathf.Min(best, len * (card.swimCostPerMetre > 0f ? card.swimCostPerMetre / walkCost : 1f));
                    break;
            }
            return best;
        }

        /// <summary>
        /// The next point on its own best way to <paramref name="goal"/> over the navigation graph (worked out again every
        /// <see cref="PathDays"/>, or when the goal moves to another node). False if there's no way it can take.
        /// </summary>
        bool Waypoint(Creature c, Vector3 goal, out Vector2 next)
        {
            next = default;
            var nav = _sim.world.Nav;
            int from = nav.NodeAt(Pos3(c)), to = nav.NodeAt(goal);
            if (from < 0 || to < 0 || from == to) return false;
            if (c.path == null || c.pathGoal != to || _sim.Day - c.pathDay > PathDays || c.path.Count == 0 || !c.path.Contains(from))
            {
                c.path ??= new List<int>();
                bool ok = nav.FindPath(from, to, (in NavLink l, in NavNode n) => LinkCost(c, in l, in n), c.path, 1500);
                c.pathGoal = to; c.pathDay = _sim.Day;
                if (ok) pathsFound++; else { pathsFailed++; c.path.Clear(); return false; }
            }
            int at = c.path.IndexOf(from);
            if (at < 0 || at + 1 >= c.path.Count) return false;
            var p = nav.nodes[c.path[at + 1]].pos;
            next = new Vector2(p.x, p.z);
            return true;
        }
    }
}
