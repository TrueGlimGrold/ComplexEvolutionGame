using System.Collections.Generic;
using Evolution.Sim;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace Evolution.Creatures
{
    /// <summary>
    /// The creatures' spatial grid and sense job (roadmap steps 99, 101, 102).
    ///
    /// Grid: built once per update from where everyone stands before they move. During the update a creature can move at most
    /// <see cref="_gridPad"/> metres, so a query is widened by that much; babies born during the update are always included.
    /// Callers check the exact distance on the current positions, and candidates come in list order, so the results are
    /// exactly those of the old search through every creature. Outside the update (tests calling <see cref="DecideNow"/>,
    /// tools) queries fall back to the full list.
    ///
    /// Sense job: right after the grid, a Burst job running on all cores works out, for every creature, the short list of
    /// others it could possibly notice during this update (within its senses' ranges plus both creatures' possible movement,
    /// ignoring which way it faces and how loud the other is). Looking around (<see cref="Perceive"/>) and looking for a mate
    /// then run the exact checks on that short list only. It is a filter that never drops anyone the exact check would
    /// accept, so the results stay exactly the same; it just skips the hundreds of creatures that are too far to notice.
    /// The creatures' positions and the per-form numbers go to the job as flat arrays (struct-of-arrays).
    /// </summary>
    public partial class CreaturePopulation
    {
        SpatialGrid _grid;
        int _gridCount;
        float _gridPad;
        bool _gridLive;
        Vector2[] _gridPos = new Vector2[256];
        // One scratch list per kind of query, so a search inside another search can't clobber it.
        readonly List<int> _nearCreatures = new List<int>(), _nearMates = new List<int>(), _nearContest = new List<int>();
        readonly List<int> _nearTrees = new List<int>(), _nearFood = new List<int>();
        float _maxLength;

        // Sense job output (valid while _senseLive): per creature, up to SenseCap candidate indices, ascending; count -1 = no list.
        const int SenseCap = 128;
        NativeArray<int> _senseCount, _senseList;
        bool _senseLive;
        // Flat per-creature inputs (reused).
        float[] _sTouch = new float[256], _sSight = new float[256], _sHear = new float[256], _sSmell = new float[256], _sReach = new float[256];
        float[] _bHalfLen = new float[256], _bSize = new float[256], _bCamo = new float[256];

        void BuildGrid(float days)
        {
            _gridLive = false;
            var s = _sim.settings;
            if (!s.spatialGrid) return;
            long t0 = SimProfiler.Start();
            _grid ??= new SpatialGrid(_sim.world.extent, s.spatialGridCell);
            int n = creatures.Count;
            if (_gridPos.Length < n) _gridPos = new Vector2[Mathf.NextPowerOfTwo(n)];
            float maxSpeed = 0f;
            _maxLength = 0f;
            for (int i = 0; i < n; i++)
            {
                var c = creatures[i];
                c.slot = i;
                _gridPos[i] = c.pos;
                float v = c.form.SpeedPerDay(s.crawlSecondsPerDay) * Mathf.Max(1f, c.fx.speed) * Mathf.Max(1f, SpeedScale(c));
                if (v > maxSpeed) maxSpeed = v;
                if (c.form.plan.length > _maxLength) _maxLength = c.form.plan.length;
            }
            // Fleeing is the fastest a creature moves; growing a little during the update is covered by the margin.
            _gridPad = maxSpeed * Mathf.Max(1f, s.fleeSpeedMultiplier) * days * 1.25f + 0.1f;
            _grid.Build(_gridPos, n);
            _gridCount = n;
            _gridLive = true;
            SimProfiler.Stop(SimProfiler.Section.CreatureGrid, t0);
            if (s.senseJob && s.creatureBehaviour && n > 0) RunSenseJob(n);
        }

        void RunSenseJob(int n)
        {
            long t0 = SimProfiler.Start();
            if (_sTouch.Length < n)
            {
                int m = Mathf.NextPowerOfTwo(n);
                _sTouch = new float[m]; _sSight = new float[m]; _sHear = new float[m]; _sSmell = new float[m]; _sReach = new float[m];
                _bHalfLen = new float[m]; _bSize = new float[m]; _bCamo = new float[m];
            }
            float maxHalf = 0f, maxSize = 0f;
            for (int i = 0; i < n; i++)
            {
                var c = creatures[i];
                var sn = c.form.senses;   // only forms whose senses exist already (never triggers a look trial here)
                if (sn == null) { _sReach[i] = -1f; }
                else
                {
                    _sTouch[i] = sn.touchRange; _sSight[i] = sn.sightRange; _sHear[i] = sn.hearingRange; _sSmell[i] = sn.smellRange;
                    _sReach[i] = Mathf.Max(sn.sightRange * 2f, sn.hearingRange * 2f, sn.smellRange, sn.touchRange + 3f);
                }
                var b = c.form.body;
                _bHalfLen[i] = 0.5f * b.plan.length;
                _bSize[i] = Detection.SizeFactor(b);
                _bCamo[i] = Hidden(c);
                maxHalf = Mathf.Max(maxHalf, _bHalfLen[i]);
                maxSize = Mathf.Max(maxSize, _bSize[i]);
            }
            var pos = new NativeArray<float2>(n, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            for (int i = 0; i < n; i++) pos[i] = new float2(_gridPos[i].x, _gridPos[i].y);
            int buckets = _grid.Dim * _grid.Dim;
            var starts = new NativeArray<int>(buckets + 1, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            NativeArray<int>.Copy(_grid.Starts, starts, buckets + 1);
            var items = new NativeArray<int>(Mathf.Max(1, n), Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            NativeArray<int>.Copy(_grid.Items, items, n);
            NativeArray<float> F(float[] a) { var x = new NativeArray<float>(n, Allocator.TempJob, NativeArrayOptions.UninitializedMemory); NativeArray<float>.Copy(a, x, n); return x; }
            var touch = F(_sTouch); var sight = F(_sSight); var hear = F(_sHear); var smell = F(_sSmell); var reach = F(_sReach);
            var half = F(_bHalfLen); var size = F(_bSize); var camo = F(_bCamo);
            _senseCount = new NativeArray<int>(n, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            _senseList = new NativeArray<int>(n * SenseCap, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            new SenseFilterJob
            {
                pos = pos, starts = starts, items = items, dim = _grid.Dim, cell = _grid.CellSize, halfExtent = _grid.Half,
                touch = touch, sight = sight, hearing = hear, smell = smell, reach = reach, halfLen = half, size = size, camo = camo,
                maxHalfLen = maxHalf, maxSize = maxSize, slack = 2f * _gridPad + 1e-3f, cap = SenseCap,
                count = _senseCount, list = _senseList,
            }.Schedule(n, 32).Complete();
            pos.Dispose(); starts.Dispose(); items.Dispose();
            touch.Dispose(); sight.Dispose(); hear.Dispose(); smell.Dispose(); reach.Dispose(); half.Dispose(); size.Dispose(); camo.Dispose();
            _senseLive = true;
            SimProfiler.Stop(SimProfiler.Section.SenseJob, t0);
        }

        /// <summary>Ends the update's grid and frees the sense job's lists (before the dead are removed and the indices shift).</summary>
        void EndGrid()
        {
            _gridLive = false;
            if (_senseLive) { _senseCount.Dispose(); _senseList.Dispose(); _senseLive = false; }
        }

        /// <summary>Indices into <see cref="creatures"/> of everyone who might be within <paramref name="radius"/> of <paramref name="p"/>, ascending.</summary>
        void CreaturesNear(Vector2 p, float radius, List<int> result)
        {
            if (!_gridLive)
            {
                result.Clear();
                for (int i = 0; i < creatures.Count; i++) result.Add(i);
                return;
            }
            _grid.Query(p, radius + _gridPad, result);
            for (int i = _gridCount; i < creatures.Count; i++) result.Add(i);   // born during this update
        }

        /// <summary>
        /// Everyone <paramref name="c"/> might notice with its senses right now (a superset: the caller does the exact check),
        /// ascending: the sense job's list when there is one, otherwise a grid query of <paramref name="radius"/>.
        /// </summary>
        void SensedNear(Creature c, float radius, List<int> result)
        {
            int i = c.slot;
            if (_senseLive && i >= 0 && i < _gridCount && creatures[i] == c && _senseCount[i] >= 0)
            {
                result.Clear();
                int cnt = _senseCount[i], start = i * SenseCap;
                for (int k = 0; k < cnt; k++) result.Add(_senseList[start + k]);
                for (int j = _gridCount; j < creatures.Count; j++) result.Add(j);   // born during this update
                return;
            }
            CreaturesNear(c.pos, radius, result);
        }

        [BurstCompile(CompileSynchronously = true)]
        struct SenseFilterJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<float2> pos;
            [ReadOnly] public NativeArray<int> starts, items;
            public int dim;
            public float cell, halfExtent;
            [ReadOnly] public NativeArray<float> touch, sight, hearing, smell, reach, halfLen, size, camo;
            public float maxHalfLen, maxSize, slack;
            public int cap;
            [NativeDisableParallelForRestriction] public NativeArray<int> count, list;

            int Coord(float v) => math.clamp((int)math.floor((v + halfExtent) / cell), 0, dim - 1);

            public void Execute(int i)
            {
                if (reach[i] < 0f) { count[i] = -1; return; }
                float2 p = pos[i];
                // Furthest anyone could be noticed: touch, sight (any direction), hearing (at full noise) or smell; never beyond reach.
                float far = math.max(math.max(touch[i] + maxHalfLen, sight[i] * maxSize), math.max(hearing[i] * maxSize, smell[i]));
                float r = math.min(reach[i], far) + slack;
                int x0 = Coord(p.x - r), x1 = Coord(p.x + r), z0 = Coord(p.y - r), z1 = Coord(p.y + r);
                int start = i * cap, n = 0;
                for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    int b = z * dim + x;
                    for (int k = starts[b]; k < starts[b + 1]; k++)
                    {
                        int j = items[k];
                        if (j == i) continue;
                        float d = math.distance(p, pos[j]);
                        float t = math.max(math.max(touch[i] + halfLen[j], sight[i] * size[j] * camo[j]), math.max(hearing[i] * size[j], smell[i]));
                        if (d > math.min(reach[i], t) + slack) continue;
                        if (n == cap) { count[i] = -1; return; }   // too crowded for the list: the caller falls back to the grid
                        // Insert in ascending order.
                        int q = n++;
                        while (q > 0 && list[start + q - 1] > j) { list[start + q] = list[start + q - 1]; q--; }
                        list[start + q] = j;
                    }
                }
                count[i] = n;
            }
        }
    }
}
