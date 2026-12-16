using System;
using System.Collections.Generic;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// The evolution simulation, independent of rendering. One world and one population of bodies (roadmap Phase 19: there is
    /// no separate tree engine). Every body lives by its own tissues, shape and brain; the world steps its soil, rots what
    /// has died and keeps the calendar. Call <see cref="Advance"/> with about a day at a time.
    /// </summary>
    public partial class EvolutionSim
    {
        public const float DaysPerYear = 360f;

        public readonly SimSettings settings;
        public readonly SimWorld world;
        public readonly List<string> recentEvents = new List<string>();
        /// <summary>Yearly records for the graphs (species populations, average traits).</summary>
        public SimHistory history = new SimHistory();

        public float day;
        public float Years => (day + _tickClock) / DaysPerYear;
        /// <summary>Days since the start, including the part of a world tick already run (bodies live in continuous time).</summary>
        public float Day => day + _tickClock;

        /// <summary>Every living body (null until a population is set up).</summary>
        public Creatures.CreaturePopulation creatures;
        /// <summary>Whether life goes on: some body is alive, or founders will come back (<see cref="SimSettings.creatureReturnYears"/>).</summary>
        public bool Alive => creatures != null && (creatures.creatures.Count > 0 || settings.creatureReturnYears > 0f);
        float _tickClock;

        public event Action<float, string> OnEvent;
        public event Action OnYear;

        readonly System.Random _rng;

        /// <summary>A new world from <paramref name="seed"/>, with no bodies yet (set <see cref="creatures"/> to start life).</summary>
        public EvolutionSim(SimSettings s, int seed) : this(s, seed, seed) { }

        /// <summary>A new world with the built-in founders (step 187): rooted founders now, moving founders when they arrive.</summary>
        public static EvolutionSim NewWorld(SimSettings s, int seed, Creatures.CreaturePopulation shareTrials = null)
        {
            var sim = new EvolutionSim(s, seed);
            sim.creatures = new Creatures.CreaturePopulation(sim, seed, shareTrials);
            return sim;
        }

        /// <summary>The world for a run: the world comes from <paramref name="worldSeed"/>, randomness from <paramref name="rngSeed"/>.</summary>
        EvolutionSim(SimSettings s, int worldSeed, int rngSeed)
        {
            settings = s;
            _rng = new System.Random(rngSeed);
            world = new SimWorld(s, worldSeed);
            WorldSeed = worldSeed;
        }

        /// <summary>
        /// A good spot for founders (roadmap step 129): in a frozen or flooded world a random spot is often ice or water. If
        /// the drawn spot is poor, other spots are tried with their own random numbers and the best is used.
        /// </summary>
        public Vector2 FounderSpot(Vector2 first, float r, int seed, int group)
        {
            float firstScore = SpotScore(first);
            if (firstScore >= 0.5f) return first;
            var rng = new System.Random(unchecked(seed * 7919 + group * 104729 + 17));
            Vector2 best = first; float bestScore = firstScore;
            for (int k = 0; k < 300 && bestScore < 0.5f; k++)
            {
                float rr = k < 150 ? r : world.extent * 0.45f;   // near the middle first, then anywhere
                var p = new Vector2((float)(rng.NextDouble() * 2 - 1) * rr, (float)(rng.NextDouble() * 2 - 1) * rr);
                float sc = SpotScore(p);
                if (sc > bestScore) { best = p; bestScore = sc; }
            }
            return best;
        }

        readonly List<int> _spotCells = new List<int>();

        /// <summary>
        /// How livable a cell's temperature is for a body all year, 0..1: 1 when its winter mean is at least the
        /// bodies' cold limit and its summer mean is under their heat limit, falling to 0 over eight degrees past either (Phase 21: a
        /// cell with a mild yearly mean can still have winters that kill founders; life starts where it can best live).
        /// </summary>
        float WarmEnough(int c)
        {
            if (!settings.temperatureEffects) return 1f;
            float winter = world.temperature[c] - settings.seasonTemperatureSwing, summer = world.temperature[c] + settings.seasonTemperatureSwing;
            return Mathf.Clamp01((winter - (settings.creatureColdLimit - 8f)) / 8f) * Mathf.Clamp01((settings.creatureHeatLimit + 8f - summer) / 8f);
        }

        /// <summary>How good one cell is for a founder: warm enough (<see cref="WarmEnough"/>) times soil enough (<see cref="SoilEnough"/>).</summary>
        public float FounderCellScore(int c) => Land(c) ? WarmEnough(c) * SoilEnough(c) : 0f;

        /// <summary>Open land (not water, ice or the map's edge). Water holds only bodies that can swim (decided per body).</summary>
        public bool Land(int c) => c >= 0 && !world.blocked[c];

        /// <summary>How good a 7 m patch is for founders: the mean of its cells' <see cref="FounderCellScore"/> (warm and
        /// with soil enough for a body), plus a little for
        /// warmth so that, in a world with nowhere good, the warmest land still wins.</summary>
        float SpotScore(Vector2 p)
        {
            if (!world.InBounds(p)) return -1f;
            world.Disk(p, 7f, _spotCells);
            if (_spotCells.Count == 0) return -1f;
            float good = 0f; int land = 0; float warm = 0f;
            foreach (int c in _spotCells)
            {
                if (!Land(c)) continue;
                land++;
                warm += world.temperature[c];
                good += FounderCellScore(c);
            }
            if (land == 0) return -1f;
            float share = good / _spotCells.Count;
            return share > 0f ? share : -0.5f + 0.001f * Mathf.Clamp(warm / land, -100f, 100f);   // nowhere warm: the warmest land
        }

        /// <summary>
        /// 1 if a cell's soil holds enough of every mineral for a body to take in what it needs (a third of rich soil: the
        /// rooted founder takes up to three times its need from rich soil), less in proportion to the scarcest one.
        /// </summary>
        float SoilEnough(int c)
        {
            if (!settings.soilNutrients || !world.HasNutrients) return 1f;
            float worst = 1f;
            foreach (var n in Organism.Nutrients.Ground)
                worst = Mathf.Min(worst, 3f * world.Available(c, n) / Mathf.Max(1e-9f, World.WorldMap.RichSoilLevel(n)));
            return Mathf.Clamp01(worst);
        }

        public void Log(string msg)
        {
            string line = $"Year {Years:0.0}: {msg}";
            recentEvents.Add(line);
            if (recentEvents.Count > 60) recentEvents.RemoveAt(0);
            OnEvent?.Invoke(day, msg);
        }

        /// <summary>
        /// Advance by any number of days (keep it to about a day per call). Bodies live continuously; the world (soil, rot,
        /// the calendar) takes a tick every settings.dt days.
        /// </summary>
        public void Advance(float days)
        {
            long tc = SimProfiler.Start();
            creatures?.Update(days);
            SimProfiler.Stop(SimProfiler.Section.CreatureUpdate, tc);
            world.StepRain(Day);   // Phase 21: rain per day
            _tickClock += days;
            if (_tickClock >= settings.dt)
            {
                _tickClock -= settings.dt;
                long ts = SimProfiler.Start();
                Step();
                SimProfiler.Stop(SimProfiler.Section.WorldStep, ts);
            }
        }

        /// <summary>Phase 22 (step 207g): the calendar moves on without anything happening (a sleeping tile skipping ahead).</summary>
        public void SkipDays(float days) { if (days > 0f) day += days; }

        public void Step()
        {
            float dt = settings.dt;
            long tp = SimProfiler.Start();
            // Soil chunks with soil-taking bodies in them step every tick; idle ones catch up when they are next read.
            MarkActiveChunks();
            world.StepSoilChunked(dt);
            world.CarryNutrients(dt);   // step 168: currents carry what is dissolved in the water
            SimProfiler.Stop(SimProfiler.Section.Soil, tp); tp = SimProfiler.Start();

            GrowSquareLayers(dt);   // (the lower rungs' life on this ground)
            if (settings.creatureCaves && creatures != null) { EnsureCaveFilm(); GrowCaveFilm(dt); }   // food on cave floors
            AgeFood(dt);
            SimProfiler.Stop(SimProfiler.Section.FoodAge, tp);

            int prevYear = (int)Years;
            day += dt;
            if ((int)Years != prevYear)
            {
                creatures?.RecordYear();
                history.Record(this);
                OnYear?.Invoke();
            }
        }

        /// <summary>Marks the soil chunks under bodies that take from the soil as active for this tick's soil step.</summary>
        void MarkActiveChunks()
        {
            if (world.map == null) return;
            world.ClearActiveChunks();
            if (creatures == null) return;
            foreach (var c in creatures.creatures)
                if (!c.dead && c.form.rooted) world.MarkActive(c.pos, c.form.rootSpread * Creatures.CreaturePopulation.LengthScale(c));
        }
    }
}
