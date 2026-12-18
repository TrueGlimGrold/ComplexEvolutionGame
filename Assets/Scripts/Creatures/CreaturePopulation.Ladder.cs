using System.Collections.Generic;
using Evolution.Sim;
using UnityEngine;

namespace Evolution.Creatures
{
    /// <summary>Phase 31 (step 255): the room one species needs, measured over a year.</summary>
    public class SpeciesRoom
    {
        public Species species;
        /// <summary>Its living bodies when measured, and the most it has had.</summary>
        public int bodies, peak;
        /// <summary>The ground its bodies used over the year (m²): every cell inside each body's own range (where it went, or the
        /// ground it covers if it stays put), counted once however many bodies share it.</summary>
        public float used;
        /// <summary>The ground 20 of its bodies need (m²): what its bodies used, for 20 of them.</summary>
        public float room;
        /// <summary>Its bodies used all the ground there was: it may need more than this world (or tile) has.</summary>
        public bool fillsWorld;
    }

    /// <summary>Phase 31 (step 255): one rung of the scale ladder: species needing about the same room (within <see cref="CreaturePopulation.RungSpan"/> times).</summary>
    public class Rung
    {
        public readonly List<SpeciesRoom> members = new List<SpeciesRoom>();
        /// <summary>The side (m) of the square chunk its species need: the largest room on the rung.</summary>
        public float side;
        /// <summary>The top rung: species that have never had 20 bodies (it still gets its turn, on the biggest chunk).</summary>
        public bool top;
        public float MaxRoom { get { float m = 0f; foreach (var s in members) m = Mathf.Max(m, s.room); return m; } }
    }

    /// <summary>
    /// Phase 31 (step 255), the scale ladder. Each year every species' room is measured: the land 20 of its bodies use, travel
    /// included (a small body that ranges far needs much land; a big one that never moves, little). Species are sorted by room, and
    /// those within <see cref="RungSpan"/> times of the smallest on a rung share it, so the ladder has a few rungs. Species that never
    /// had <see cref="RungBodies"/> bodies make up the top rung.
    /// </summary>
    public partial class CreaturePopulation
    {
        public const int RungBodies = 20;
        public const float RungSpan = 10f;
        /// <summary>Designer 2026-12-11: the ladder's scales go up by tens from 1 mm (1 mm, 1 cm, 10 cm, 1 m, 10 m, 100 m, ...), with no top.</summary>
        public const float SmallestSide = 0.001f;
        /// <summary>Each scale is this many times the side of the one below (8 × 8 grids).</summary>
        public const float ScaleStep = 2f;   // (designer 2026-12-14: by twos from 1 mm, 2 × 2 grids)

        /// <summary>The scale (side of a square chunk, m) whose ground holds a room: the smallest power of ten from 1 mm that is at least
        /// as wide. (Room is the ground its bodies used, for 20 of them: a few bodies spread over all the ground already ask for more.)</summary>
        public static float ScaleFor(float room, bool fillsWorld)
        {
            float side = Mathf.Sqrt(Mathf.Max(room, SmallestSide * SmallestSide));
            // Designer 2026-12-14: scales by twos from 1 mm (2 × 2 grids of the scale below).
            int k = Mathf.CeilToInt(Mathf.Log(side / SmallestSide, ScaleStep) - 1e-4f);
            // (No step up for filling the ground: a crowd fills any ground it has; few bodies spread over it ask for more by their room.)
            return SmallestSide * Mathf.Pow(ScaleStep, Mathf.Max(0, k));
        }

        /// <summary>The rooms measured at the end of the last year, smallest first.</summary>
        public readonly List<SpeciesRoom> rooms = new List<SpeciesRoom>();
        /// <summary>The ladder made from them, smallest rung first.</summary>
        public readonly List<Rung> ladder = new List<Rung>();

        int[] _roomStamp = new int[0];
        int _roomMark;

        /// <summary>The ground a body has used this year (m²): the box of where it went, or the ground it covers, whichever is bigger.</summary>
        public static float RangeArea(Creature c)
        {
            Vector2 d = c.rangeMax - c.rangeMin;
            float reach = Reach(c);
            return Mathf.Max(d.x * d.y, Mathf.PI * reach * reach * 0.25f);
        }

        /// <summary>Measures every species' room from the year just ended, makes the ladder, and starts every body's range afresh.</summary>
        public void MeasureRooms()
        {
            rooms.Clear(); ladder.Clear();
            var w = _sim.world;
            int n = w.CellCount;
            if (_roomStamp.Length != n) { _roomStamp = new int[n]; _roomMark = 0; }
            int liveCells = 0;
            for (int i = 0; i < n; i++) if ((!w.wraps || (i % w.size < w.activeW && i / w.size < w.activeH)) && !w.blocked[i]) liveCells++;   // (a tile: its live part)
            float cellArea = w.CellArea, worldArea = Mathf.Max(cellArea, liveCells * cellArea);
            var bySpecies = new Dictionary<Species, List<Creature>>();
            foreach (var c in creatures)
            {
                if (c.dead || c.Visitor) continue;
                var s = SpeciesOf(c.form);
                if (s == null) continue;
                if (!bySpecies.TryGetValue(s, out var l)) bySpecies[s] = l = new List<Creature>();
                l.Add(c);
            }
            foreach (var kv in bySpecies)
            {
                _roomMark++;
                if (_roomMark == int.MaxValue) { System.Array.Clear(_roomStamp, 0, n); _roomMark = 1; }
                int cells = 0;
                float ranges = 0f;   // (the ranges added up: finer than a cell, for life smaller than one)
                foreach (var c in kv.Value) ranges += RangeArea(c);
                foreach (var c in kv.Value)
                {
                    // The cells of its range, laid round where it is now (its own trail does not wrap; the ground does).
                    Vector2 d = c.rangeMax - c.rangeMin;
                    float reach = Reach(c) * 0.5f;
                    float hx = Mathf.Max(d.x * 0.5f, reach), hz = Mathf.Max(d.y * 0.5f, reach);
                    float step = w.cellSize;
                    int nx = Mathf.Min(w.size, Mathf.CeilToInt(2f * hx / step) + 1), nz = Mathf.Min(w.size, Mathf.CeilToInt(2f * hz / step) + 1);
                    for (int iz = 0; iz < nz; iz++)
                    for (int ix = 0; ix < nx; ix++)
                    {
                        var p = c.pos + new Vector2(-hx + ix * step, -hz + iz * step);
                        if (w.wraps) p = w.Wrap(p); else if (!w.InBounds(p)) continue;
                        int cell = w.CellOf(p);
                        if (cell < 0 || _roomStamp[cell] == _roomMark) continue;
                        _roomStamp[cell] = _roomMark;
                        cells++;
                    }
                }
                // Designer 2026-12-14: bodies that range past the edges of their ground (followed across its wrapping edge) show the room
                // they really need; otherwise the ground they covered (finer than a cell, for life smaller than one).
                bool beyond = cells * cellArea >= worldArea * 0.95f && ranges > worldArea;
                float used = beyond ? ranges : Mathf.Min(cells * cellArea, ranges);
                int count = kv.Value.Count;
                rooms.Add(new SpeciesRoom
                {
                    species = kv.Key, bodies = count, peak = Mathf.Max(kv.Key.peak, count), used = used,
                    room = used * RungBodies / Mathf.Max(1, count), fillsWorld = used >= worldArea * 0.95f,
                });
            }
            rooms.Sort((a, b) => a.room.CompareTo(b.room));
            ladder.AddRange(BuildLadder(rooms));
            foreach (var c in creatures) { c.trail = Vector2.zero; c.rangeMin = c.rangeMax = Vector2.zero; }
        }

        /// <summary>Rungs from rooms: sorted by room, those within <see cref="RungSpan"/> times of a rung's smallest share it; species
        /// that never had 20 bodies make the top rung, on the biggest chunk.</summary>
        public static List<Rung> BuildLadder(List<SpeciesRoom> rooms)
        {
            var sorted = new List<SpeciesRoom>(rooms);
            sorted.Sort((a, b) => a.room.CompareTo(b.room));
            // Designer 2026-12-11: one rung per scale (1 mm, 1 cm, ... by tens) that has 20 bodies of some species living on it;
            // scales without one are skipped. Species that never had 20 bodies make the top rung, on the biggest scale.
            var ladder = new List<Rung>();
            Rung top = null;
            foreach (var r in sorted)
            {
                if (r.peak < RungBodies) { top ??= new Rung { top = true }; top.members.Add(r); continue; }
                float side = ScaleFor(r.room, r.fillsWorld);
                var rung = ladder.Find(g => Mathf.Approximately(g.side, side));
                if (rung == null) { rung = new Rung { side = side }; ladder.Add(rung); }
                rung.members.Add(r);
            }
            ladder.Sort((a, b) => a.side.CompareTo(b.side));
            if (top != null)
            {
                float own = 0f;
                foreach (var r in top.members) own = Mathf.Max(own, ScaleFor(r.room, r.fillsWorld));
                top.side = Mathf.Max(own, ladder.Count > 0 ? ladder[ladder.Count - 1].side : SmallestSide);
                ladder.Add(top);
            }
            return ladder;
        }

        /// <summary>A second body like one of another chunk (laid on more ground when its species moves up a rung).</summary>
        public Creature CloneIn(Creature from, CreaturePopulation fromPop, Vector2 pos)
        {
            var f = MirrorForm(from.form, fromPop);
            var c = Spawn(pos, from.energy, f);
            SettleWhereItBreathes(c, from);
            born--; f.totalBorn--; var sp = SpeciesOf(f); if (sp != null) sp.totalBorn--;
            if (from.stores != null) System.Array.Copy(from.stores, c.stores, Mathf.Min(from.stores.Length, c.stores.Length));
            c.growth = from.growth; c.age = from.age; c.health = from.health; c.heading = from.heading; c.bornDay = from.bornDay;
            return c;
        }

        /// <summary>The ladder in a line: each rung's chunk side and its species.</summary>
        public string LadderText()
        {
            if (ladder.Count == 0) return "no rungs yet";
            var parts = new List<string>();
            foreach (var g in ladder)
            {
                var names = new List<string>();
                foreach (var m in g.members) names.Add($"{m.species.name} {m.bodies}{(m.fillsWorld ? "+" : "")}");
                parts.Add($"{(g.top ? "top" : $"{g.side:0} m")}: {string.Join(", ", names)}");
            }
            return string.Join(" | ", parts);
        }
    }

    /// <summary>
    /// Phase 31 (steps 256, 257, 262, 263): the population's side of the saved chunks. A chunk of a lower rung is simulated on its
    /// own; in the tile above, its bodies stand as copies: real bodies to see, eat, trample and fight, but not simulated (no
    /// thinking, growing old or breeding). Bitten copies grow back at the rate their chunk's bodies regrow; what the bigger bodies
    /// did to them is handed down to the chunk. Forms moving between the chunks of a ladder keep one form (and species) on each side.
    /// </summary>
    public partial class CreaturePopulation
    {
        /// <summary>Copies of a lower chunk's bodies here (not simulated).</summary>
        public int copyCount;
        /// <summary>Bodies here that live (not copies): what the caps count.</summary>
        public int Bodies => creatures.Count - copyCount;
        /// <summary>No room for another body. Step 264: with the caps gone (<see cref="SimSettings.populationCaps"/> off) never; crowding comes only from food, room and upkeep.</summary>
        public bool Full => _sim.settings.populationCaps && Bodies >= _sim.settings.maxCreatures;
        /// <summary>Step 263: how many copies of this chunk the world holds (its kind of ground over the land it stands for). Each birth
        /// here stands for that many births, so mutants come at the whole population's rate.</summary>
        public float standsFor = 1f;
        /// <summary>The living bodies of this piece's whole ladder (a tile and its chunks; set by the tiled world each day): what the
        /// movers' arrival counts, since crowds live on the smaller scales.</summary>
        public int ladderBodies;
        /// <summary>Designer 2026-12-16: a species on this ladder has filled its piece (past 20 bodies where it could go no smaller, the rest
        /// stood for): life has spread, whatever the bodies simulated number.</summary>
        public bool filledUp;
        /// <summary>Designer 2026-12-14: light the smaller scales' leaves take (0 to 1), up to the height they stand (m).</summary>
        public float groundShade, groundShadeHeight;
        /// <summary>Designer 2026-12-15: how much slower (and smaller-bited) the bodies that move are here, after this biome was rewound
        /// for being grazed bare (0 to 0.95): its grazers made more like its rooted bodies, run after run, until both last.</summary>
        public float grazerSlow;
        /// <summary>A birth's chance of being a mutant: the chance that any of the births it stands for is one.</summary>
        public float MutationChance => 1f - Mathf.Pow(1f - Mathf.Clamp01(_sim.settings.creatureMutationChance), _sim.settings.wholePopulationMutants ? Mathf.Max(1f, standsFor) : 1f);
        /// <summary>Step 257: kg bitten off copies, and copies killed, per form, since the tile last handed them down.</summary>
        public readonly Dictionary<CreatureForm, float> copyKgEaten = new Dictionary<CreatureForm, float>(), copyKilled = new Dictionary<CreatureForm, float>();
        readonly Dictionary<CreatureForm, CreatureForm> _mirror = new Dictionary<CreatureForm, CreatureForm>();

        /// <summary>This population's form for a form of another chunk of the same ladder: made once, joining its parent's species
        /// here (or the closest one), and known both ways, so a body going back and forth keeps its form.</summary>
        public CreatureForm MirrorForm(CreatureForm src, CreaturePopulation from)
        {
            if (src == null) return null;
            if (forms.Contains(src)) return src;
            if (_mirror.TryGetValue(src, out var f)) { if (!forms.Contains(f)) { forms.Add(f); AssignSpecies(f); } return f; }
            f = CreatureForm.FromGraph(src.graph, src.brain);
            f.id = _nextFormId++;
            f.name = "C" + f.id;
            f.bornYear = src.bornYear;
            f.mutation = src.mutation;
            f.ability = src.ability; f.attacks = src.attacks; f.senses = src.senses;
            if (src.parent != null && _mirror.TryGetValue(src.parent, out var p)) f.parent = p;
            else if (src.parent != null && forms.Contains(src.parent)) f.parent = src.parent;
            forms.Add(f);
            AssignSpecies(f);
            _mirror[src] = f;
            if (from != null) from._mirror[f] = src;
            return f;
        }

        /// <summary>The form of another chunk this form mirrors (null if none).</summary>
        public CreatureForm MirrorOf(CreatureForm local) { foreach (var kv in _mirror) if (kv.Value == local) return kv.Key; return null; }

        /// <summary>A body moves here from another chunk of the ladder as it is (no room is asked: it was living already).</summary>
        /// <summary>A body coming from another piece of the ladder lands where it was on its own ground, laid onto this one; if it could
        /// breathe there and cannot here (open water under a land body, dry ground under a water body), it is set at the nearest
        /// cell where it can breathe (searched outwards up to 16 cells). The same for every body.</summary>
        void SettleWhereItBreathes(Creature c, Creature from)
        {
            var w = _sim.world;
            const float need = 1f;   // (enough to breathe)
            if (Breathing.Supply(c, w) >= need) return;
            var start = c.pos;
            int c0 = w.CellOf(start);
            if (c0 < 0) return;
            for (int ring = 1; ring <= 16; ring++)
                for (int dy = -ring; dy <= ring; dy++)
                    for (int dx = -ring; dx <= ring; dx++)
                    {
                        if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != ring) continue;
                        var p = start + new Vector2(dx, dy) * w.cellSize;
                        int cell = w.CellOf(p);
                        if (cell < 0) continue;
                        c.pos = p;
                        if (Breathing.Supply(c, w) >= need) return;
                    }
            c.pos = start;   // (nowhere near to breathe: it stays where it landed)
        }

        public Creature MoveIn(Creature from, CreaturePopulation fromPop, Vector2 pos)
        {
            var f = MirrorForm(from.form, fromPop);
            var c = Spawn(pos, from.energy, f);
            SettleWhereItBreathes(c, from);
            born--; f.totalBorn--; var sp = SpeciesOf(f); if (sp != null) sp.totalBorn--;   // not a birth
            if (from.stores != null) System.Array.Copy(from.stores, c.stores, Mathf.Min(from.stores.Length, c.stores.Length));
            c.wounds = from.wounds != null ? (float[])from.wounds.Clone() : null;
            c.growth = from.growth; c.age = from.age; c.health = from.health; c.children = from.children; c.heading = from.heading;
            c.bornDay = from.bornDay; c.motherId = from.motherId;
            from.dead = true; from.deathCause = LeftCause;
            return c;
        }

        /// <summary>A copy of a lower chunk's body, at a place here.</summary>
        public Creature AddCopy(Creature src, CreaturePopulation srcPop, Vector2 pos, float regrowPerDay, long block = 0)
        {
            var f = MirrorForm(src.form, srcPop);
            EnsureReserves(f);
            var c = new Creature { id = _nextId++, form = f, pos = _sim.world.Wrap(pos), heading = src.heading, energy = f.body.cost, state = CreatureState.Idle };
            c.stores = new float[CreatureNutrition.Count];
            for (int i = 0; i < c.stores.Length; i++) c.stores[i] = f.storeCapacity[i];
            c.growth = c.copyGrowth = src.growth; c.age = src.age; c.health = src.health;
            c.copy = true; c.copyRegrow = regrowPerDay; c.copyBlock = block;
            creatures.Add(c);
            c.slot = creatures.Count - 1;
            f.alive++;
            var sp = SpeciesOf(f);
            if (sp != null) { sp.alive++; if (sp.Extinct) sp.extinctYear = -1f; }
            copyCount++;
            return c;
        }

        /// <summary>Designer 2026-12-15: stand-ins for bigger scales' bodies here now, and what they gained (energy digested) and lost
        /// (kg bitten off, and a dead one's standing mass) per form they stand for, since the tiled world last collected it.</summary>
        public int standInCount;

        // ---- Designer 2026-12-16: a piece run by turns ran less time than the world; what its bites did is handed up scaled by the
        // time it did not run, and so are its own births and deaths (its population answers its food in the same time) ----

        /// <summary>How a body dies when its piece's deaths are carried over the time the piece did not run.</summary>
        public const string ProjectedCause = "Died (in the time its piece did not run)";
        /// <summary>Births (x) and deaths (y) of this piece's own bodies per species since they were last carried over (moves between
        /// pieces and visitors are not counted).</summary>
        public readonly Dictionary<Species, Vector2Int> tally = new Dictionary<Species, Vector2Int>();
        /// <summary>Bodies born and died so far by carrying a piece's births and deaths over the time it did not run.</summary>
        public int projectedBorn, projectedDied;

        void Tally(CreatureForm f, bool born)
        {
            var sp = SpeciesOf(f);
            if (sp == null) return;
            tally.TryGetValue(sp, out var v);
            if (born) v.x++; else v.y++;
            tally[sp] = v;
        }

        /// <summary>Births and deaths counted since the last carry-over.</summary>
        public int TallyEvents { get { int n = 0; foreach (var v in tally.Values) n += v.x + v.y; return n; } }

        /// <summary>A species' births (change above 0: offspring of its bodies, as any birth) or deaths (below 0: bodies taken at random)
        /// in the time its piece did not run.</summary>
        public void Project(Species sp, int change)
        {
            if (change == 0) return;
            var alive = new List<Creature>();
            foreach (var c in creatures) if (!c.dead && !c.Visitor && SpeciesOf(c.form) == sp) alive.Add(c);
            if (alive.Count == 0) return;
            if (change < 0)
            {
                for (int k = 0; k < -change && alive.Count > 0; k++)
                {
                    int i = _rng.Next(alive.Count);
                    var c = alive[i]; alive[i] = alive[alive.Count - 1]; alive.RemoveAt(alive.Count - 1);
                    c.health = 0f; c.dead = true; c.deathCause = ProjectedCause;
                }
                return;
            }
            float birth = _sim.settings.creatureLifeStages ? CreatureBody.BirthSize : 1f;
            for (int k = 0; k < change; k++)
            {
                var m = alive[_rng.Next(alive.Count)];
                float spread = m.form.Length;   // (designer 2026-12-16: no size floor)
                var baby = Spawn(m.pos + new Vector2(Rand(-spread, spread), Rand(-spread, spread)), m.form.body.cost * 2f * birth, m.form, _sim.settings.creatureNutrition ? 0.75f : 1f);
                baby.growth = birth;
                baby.age = 0f;
                baby.motherId = m.id;
                babiesBorn++;
                projectedBorn++;
            }
        }
        public readonly Dictionary<CreatureForm, float> standInGain = new Dictionary<CreatureForm, float>(), standInLost = new Dictionary<CreatureForm, float>();

        /// <summary>A stand-in here for a bigger scale's body, at a place where its form can live (null if none was found). It keeps
        /// that body's size, wounds, stores and energy; it takes turns, but never ages, grows or breeds.</summary>
        public Creature AddStandIn(Creature src, CreaturePopulation srcPop)
        {
            var w = _sim.world;
            var f = MirrorForm(src.form, srcPop);
            Vector2 pos = default; bool found = false;
            for (int k = 0; k < 12 && !found; k++)
            {
                int cell = (_rng.Next(Mathf.Max(1, w.activeH))) * w.size + _rng.Next(Mathf.Max(1, w.activeW));
                if (cell < 0 || cell >= w.CellCount || w.blocked[cell] || !CanLiveAt(f, cell)) continue;
                pos = w.CellCenter(cell) + new Vector2((float)_rng.NextDouble() - 0.5f, (float)_rng.NextDouble() - 0.5f) * w.cellSize;
                found = true;
            }
            if (!found) return null;
            var c = Spawn(pos, src.energy, f);
            born--; f.totalBorn--; var sp = SpeciesOf(f); if (sp != null) sp.totalBorn--;   // not a birth
            if (src.stores != null) System.Array.Copy(src.stores, c.stores, Mathf.Min(src.stores.Length, c.stores.Length));
            c.wounds = src.wounds != null ? (float[])src.wounds.Clone() : null;
            c.growth = src.growth; c.age = src.age; c.health = src.health; c.heading = src.heading;
            c.standIn = true; c.standInOf = src.form;
            standInCount++;
            return c;
        }

        /// <summary>The longest lifespan of this piece's own living bodies (days; 0 if none): how long it runs per pass, by turns.</summary>
        public float LongestLife()
        {
            float m = 0f;
            foreach (var c in creatures) if (!c.dead && !c.Visitor) m = Mathf.Max(m, c.form.Lifespan);
            return m;
        }

        /// <summary>Takes every stand-in out; what they gained and lost stays in <see cref="standInGain"/> and <see cref="standInLost"/>.</summary>
        public void DropStandIns()
        {
            if (standInCount == 0) return;
            foreach (var c in creatures) if (c.standIn && !c.dead) { c.dead = true; c.deathCause = LeftCause; }
            RemoveDead();
        }

        /// <summary>Takes out the copies laid on patches that are no longer wanted.</summary>
        public void DropCopies(System.Func<long, bool> gone)
        {
            if (copyCount == 0) return;
            foreach (var c in creatures) if (c.copy && !c.dead && gone(c.copyBlock)) { c.dead = true; c.deathCause = LeftCause; }
        }

        /// <summary>Takes every copy out (they are laid again from the chunk's newest state).</summary>
        public void ClearCopies()
        {
            if (copyCount == 0) return;
            foreach (var c in creatures) if (c.copy && !c.dead) { c.dead = true; c.deathCause = LeftCause; }
            RemoveDead();
        }

        void RegrowCopy(Creature c, float days)
        {
            if (c.growth < c.copyGrowth) c.growth = Mathf.Min(c.copyGrowth, c.growth + c.copyRegrow * days);
        }

        /// <summary>Step 262: a body walked off the tile's edge onto "new" ground: the copies around where it came in are as their chunk
        /// left them (the ground there has about the same numbers, and it has not been grazed by this body).</summary>
        public void RenewAround(Vector2 p, float radius)
        {
            float r2 = radius * radius;
            foreach (var c in creatures)
                if (c.copy && !c.dead && (_sim.world.Delta(c.pos, p)).sqrMagnitude <= r2) c.growth = c.copyGrowth;
        }

        static void AddTo(Dictionary<CreatureForm, float> d, CreatureForm f, float v) => d[f] = (d.TryGetValue(f, out var o) ? o : 0f) + v;

        /// <summary>Step 263: a sleeping chunk's mutant becomes a real body: an offspring of one of its bodies, a new form.</summary>
        public Creature SpawnMutant()
        {
            var alive = new List<Creature>();
            foreach (var c in creatures) if (!c.dead && !c.Visitor) alive.Add(c);
            if (alive.Count == 0) return null;
            var m = alive[_rng.Next(alive.Count)];
            var f = NewForm(m.form);
            if (f == null) return null;
            float birth = _sim.settings.creatureLifeStages ? CreatureBody.BirthSize : 1f;
            var baby = Spawn(m.pos + new Vector2(Rand(-1f, 1f), Rand(-1f, 1f)), f.body.cost * 2f * birth, f, _sim.settings.creatureNutrition ? 0.75f : 1f);
            baby.growth = birth;
            baby.age = 0f;
            baby.motherId = m.id;
            CreatureHistory.Add(baby, LifeEvent.Born, _sim.Day, m);
            babiesBorn++;
            return baby;
        }
    }

    /// <summary>
    /// Phase 32 (step 266): a day of every body with deciding on all cores. First each body due a tick starts its day (on this
    /// thread, in order); then every body that thinks again decides at once, on all cores (deciding only reads the world and
    /// writes to the body itself; each body has its own random numbers); then, in order again, each starts what it decided and
    /// acts. Every change to shared things is made in that fixed order, so a run gives the same results on any number of cores.
    /// </summary>
    public partial class CreaturePopulation
    {
        /// <summary>Fewer bodies than this are not worth spreading over the cores.</summary>
        public const int DecideParallelMin = 48;
        /// <summary>How many cores deciding may use (0: all). For tests.</summary>
        public static int DecideCores = 0;
        /// <summary>Test only: checks every decision made on all cores against the same decision made alone.</summary>
        public static bool DecideCheck;
        public static int DecideMismatches;
        public static string DecideMismatch;
        readonly Dictionary<Creature, int> _decBefore = new Dictionary<Creature, int>();
        float[] _due = new float[0];
        bool[] _thinks = new bool[0];
        readonly List<Creature> _deciders = new List<Creature>();

        void TickAll(float days)
        {
            int n = creatures.Count;
            if (_due.Length < n) { _due = new float[n * 2]; _thinks = new bool[n * 2]; }
            for (int i = 0; i < n; i++)
            {
                var c = creatures[i];
                _due[i] = -1f; _thinks[i] = false;
                if (c.copy) { if (!c.dead) RegrowCopy(c, days); continue; }   // Phase 31: a copy is not simulated
                int every = TickEvery(c);
                if (every <= 1 && c.tickOwed <= 0f) _due[i] = days;
                else
                {
                    c.tickOwed += days;
                    if (c.tickOwed >= every - 1e-3f || c.dead || c.woken) { _due[i] = c.tickOwed; c.tickOwed = 0f; }
                }
            }
            _deciders.Clear();
            for (int i = 0; i < n; i++)
                if (_due[i] >= 0f && (_thinks[i] = TickStart(creatures[i], _due[i])) && !creatures[i].dead) _deciders.Add(creatures[i]);
            if (DecideCheck) { _decBefore.Clear(); foreach (var c in _deciders) _decBefore[c] = c.decisions; }
            _sim.PrepareCarcassGrid();   // (built once here, read from every core)
            SimThread.MarkMainIfUnset();
            _ = _sim.world.ChunkOfCell;   // (the chunk table is built on first use: build it here, before every core reads it)
            long t0 = SimProfiler.Start();
            if (_deciders.Count >= DecideParallelMin)
                System.Threading.Tasks.Parallel.For(0, _deciders.Count, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = DecideCores > 0 ? DecideCores : -1 }, k => DecideInner(_deciders[k]));
            else foreach (var c in _deciders) DecideInner(c);
            if (DecideCheck && _deciders.Count >= DecideParallelMin)
            {
                // (Test only: decides again one by one and counts the bodies whose choice came out otherwise.)
                foreach (var c in _deciders)
                {
                    var act = c.pendAct; var aim = c.pendAim; float sc = c.pendScore; int dec = c.decisions; float tm = c.decisionTimer;
                    c.decisions = _decBefore[c]; DecideInner(c);
                    if (c.pendAct != act || !c.pendAim.Same(aim) || c.pendScore != sc || c.decisions != dec || c.decisionTimer != tm)
                    {
                        DecideMismatches++;
                        DecideMismatch ??= $"body {c.id}: {act} score {sc:R} vs {c.pendAct} score {c.pendScore:R}, aim {aim.Pos} vs {c.pendAim.Pos}";
                    }
                }
            }
            SimProfiler.Stop(SimProfiler.Section.Decide, t0);
            for (int i = 0; i < n; i++)
            {
                if (_due[i] < 0f) continue;
                var c = creatures[i];
                if (_thinks[i]) ApplyDecision(c);
                TickEnd(c, _due[i]);
            }
            // Bodies born during the day take theirs as before.
            for (int i = n; i < creatures.Count; i++)
            {
                var c = creatures[i];
                if (c.copy) continue;
                int every = TickEvery(c);
                if (every <= 1 && c.tickOwed <= 0f) { Tick(c, days); continue; }
                c.tickOwed += days;
                if (c.tickOwed >= every - 1e-3f || c.dead || c.woken) { float owed = c.tickOwed; c.tickOwed = 0f; Tick(c, owed); }
            }
        }
    }
}
