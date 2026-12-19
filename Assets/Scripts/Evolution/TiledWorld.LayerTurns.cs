using System.Collections.Generic;
using System.Linq;
using Evolution.Creatures;
using Evolution.Sim;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// Designer 2026-12-17: the evolution scene's ladder runs one layer at a time. A round goes up the ladder: each layer (its 4 chunks
    /// side by side) runs a turn as long as <see cref="SimSettings.layerTurnLives"/> of its longest-lived body's lives, up to
    /// <see cref="SimSettings.layerTurnYears"/>, smallest first, then the top. The round stands for as much time as its longest turn;
    /// a layer that ran less carries its births and deaths over the rest (<see cref="CarryOver"/>). While a layer waits for its turn it is
    /// kept as seeds: its ground from its map seed, its bodies and forms as a compact record (<see cref="TileSave"/>), with a summary of
    /// what the other layers need from it. Between turns the layers hand each other what they did: the top's grazing comes down as a
    /// pressure (capped by the layer's standing food and its regrowth), what a layer's stand-ins met goes up to the bodies they stood for,
    /// its roots and leaves hand up as before. The ladder's moves (crowding down, climbing, the ladder itself) are worked out at the end
    /// of each round.
    /// </summary>
    public partial class TiledWorld
    {
        public partial class Tile
        {
            /// <summary>What the rest of the ladder needs from a layer kept as seeds (null while it runs).</summary>
            public Held held;
            /// <summary>Its side and live area when it was kept, and how many copies of it its ground holds.</summary>
            public float heldSide, heldArea, heldStandsFor = 1f;
            /// <summary>Per day, by the id of a form of this piece: kg the stand-ins of its bodies lost on the smaller layers, and the
            /// energy they gained (applied through its turn).</summary>
            public readonly Dictionary<int, Vector2> upPerDay = new Dictionary<int, Vector2>();
            /// <summary>The top's day when what it grazed of this layer was last handed down.</summary>
            public float lastHandDay = -1f;
            /// <summary>Kg each form may still lose to the grazing from above this turn (its standing food plus its regrowth).</summary>
            public readonly Dictionary<CreatureForm, float> pressureBudget = new Dictionary<CreatureForm, float>();
            /// <summary>How fast each form grows back, by form id, while kept as seeds.</summary>
            public readonly Dictionary<int, float> regrowById = new Dictionary<int, float>();
            /// <summary>Species that passed 20 bodies here this turn: they move down a scale when the turn ends.</summary>
            public readonly HashSet<Species> crowdedNow = new HashSet<Species>();
        }

        /// <summary>A layer kept as seeds, as the others see it.</summary>
        public class Held
        {
            public int bodies;
            public float longestLife;
            public bool bare;
            public List<SpeciesRoom> rooms = new List<SpeciesRoom>();
            /// <summary>Its living bodies by species name.</summary>
            public Dictionary<string, int> species = new Dictionary<string, int>();
            /// <summary>Its living forms and how many bodies of each.</summary>
            public List<(CreatureForm form, int bodies)> forms = new List<(CreatureForm, int)>();
            /// <summary>A few of its bodies, to stand in on the smaller layers.</summary>
            public List<Creature> sample = new List<Creature>();
            /// <summary>Each species' commonest form (what the biome's diversity is measured by).</summary>
            public List<CreatureForm> speciesTypes = new List<CreatureForm>();
            public EvolutionSim.SquareLayer square;
        }

        /// <summary>The evolution scene's ladder runs by layer turns.</summary>
        bool LayerTurns => settings.layerTurns && ToTop;

        /// <summary>Bodies kept on a held layer as stand-in samples for the smaller layers.</summary>
        const int SampleBodies = 32;

        class LayerTurn { public Tile top; public List<Tile> pieces; public bool isTop; public float turn; public bool pending; }

        class LayerRound
        {
            public readonly List<LayerTurn> turns = new List<LayerTurn>();
            public int index;
            public float span, work, workDone, turnDone, startDay;
            public float lastRelay;
        }

        LayerRound _round;
        float _owedLayers;
        /// <summary>Layers loaded and kept as seeds so far, and rounds run (for the tests and the log).</summary>
        public int layerLoads, layerHolds, layerRounds;

        /// <summary>The pieces of a ladder that are loaded now.</summary>
        static IEnumerable<Tile> LivePieces(Tile top) => top.rungs.Where(r => r.sim != null).Prepend(top);

        // ---------------------------------------------------------------- the round

        void AdvanceLayers(float days)
        {
            _owedLayers += days;
            int guard = 0;
            while (_owedLayers > 1e-5f && guard++ < 100000)
            {
                if (_round != null && _round.turns.Any(t => !tiles.Contains(t.top))) _round = null;   // (a tile made again, by its biome's yearly change or new ground: the round starts again on it)
                if (_round == null) StartRound();
                if (_round.turns.Count == 0) { _round = null; break; }
                var e = _round.turns[_round.index];
                if (e.pending && _round.turnDone <= 0f)
                {
                    // (a layer bare when the round began: bodies may have come down to it since; its length is set now, or it is passed by)
                    e.pending = false;
                    if (e.pieces.All(BareOf)) { _round.index++; if (_round.index >= _round.turns.Count) { EndRound(); _round = null; } continue; }
                    e.turn = TurnOf(e.pieces.Max(LifeOf));
                    _round.work += e.turn; _round.span = Mathf.Max(_round.span, e.turn);
                }
                if (_round.turnDone <= 0f) BeginTurn(e);
                float left = e.turn - _round.turnDone;
                float d = Mathf.Min(1f, Mathf.Min(left, _owedLayers * _round.work / _round.span));
                if (d > 1e-6f) StepTurn(e, d);
                _round.turnDone += d; _round.workDone += d;
                float before = Day;
                _owedLayers -= d * _round.span / _round.work;
                Day = Mathf.Max(Day, _round.startDay + _round.span * Mathf.Min(1f, _round.workDone / _round.work));   // (a turn added to the round never turns the clock back)
                if (Mathf.FloorToInt(Day / EvolutionSim.DaysPerYear) != Mathf.FloorToInt(before / EvolutionSim.DaysPerYear)) BiomeYear();
                bool emptied = !e.isTop && _round.turnDone > 0f && e.pieces.All(r => r.sim == null || Bare(r));   // (its bodies all went down: nothing left to run)
                if (emptied) { _round.work -= e.turn - _round.turnDone; e.turn = _round.turnDone; }
                if (_round.turnDone >= e.turn - 1e-4f)
                {
                    EndLayerTurn(e);
                    _round.index++; _round.turnDone = 0f;
                    if (_round.index >= _round.turns.Count) { EndRound(); _round = null; }
                }
                if (d <= 1e-6f && _round != null && _round.turnDone > 0f) break;
            }
        }

        /// <summary>The turns of a round: every ladder's top, then its layers biggest first; each as long as its bodies' lives say.</summary>
        float TurnOf(float life) => Mathf.Clamp(life * settings.layerTurnLives, 1f, settings.layerTurnYears * EvolutionSim.DaysPerYear);

        void StartRound()
        {
            _round = new LayerRound { startDay = Day };
            foreach (var t in tiles.Where(t => t.rung < 0 && t.sim != null).ToList()) if (SideOf(t) < TopSide * 0.999f) ResizeTile(t, TopSide);
            RegrowGrounds();   // (a ground made again replaces its tile: the list is read after)
            foreach (var top in tiles.Where(t => t.rung < 0 && t.sim != null))
            {
                EnsureAllScales(top, SideOf(top));
                foreach (var r in top.rungs.ToList()) HoldChunk(r);   // (every layer waits as seeds until its turn)
                foreach (var layer in Enumerable.Reverse(Scales(top)))   // (biggest first: a species crowding down lands on a layer still to run this round)
                {
                    bool isTop = layer.Count == 1 && layer[0] == top;
                    if (!isTop && layer.All(BareOf)) { _round.turns.Add(new LayerTurn { top = top, pieces = layer, pending = true }); continue; }
                    float life = isTop ? top.Pop.LongestLife() : layer.Max(LifeOf);
                    _round.turns.Add(new LayerTurn { top = top, pieces = layer, isTop = isTop, turn = TurnOf(life) });
                }
            }
            _round.span = _round.turns.Count > 0 ? _round.turns.Max(t => t.turn) : 1f;
            _round.work = Mathf.Max(1e-3f, _round.turns.Sum(t => t.turn));
            layerRounds++;
        }

        void BeginTurn(LayerTurn e)
        {
            var top = e.top;
            if (e.isTop)
            {
                top.sim.SkipDays(_round.startDay - top.sim.Day);
                top.lastCopyDay = -999f;
                MaybeRelay(top);   // (the square states from every layer as it ended its turn)
                return;
            }
            foreach (var r in e.pieces)
            {
                UnholdChunk(r);
                r.sim.SkipDays(_round.startDay - r.sim.Day);   // (every layer starts its turn on the round's first day)
                r.runDays = 0f;
                HandDownTo(r, e.turn);
            }
            _round.lastRelay = 0f;
            RelayStandIns(e);
        }

        void StepTurn(LayerTurn e, float d)
        {
            var top = e.top;
            if (e.isTop)
            {
                HandUp(top, d);
                MaybeRelay(top);
                AdvanceAtPace(top, d);
                top.pressureDays += d;
                CrowdDownFrom(top, new List<Tile> { top }, false);   // (each day: a species past 20 goes down a scale at once; it runs there on that layer's next turn)
                top.Pop.ladderBodies = StoodForBodies(top);
                return;
            }
            float worldPerRun = _round.span / Mathf.Max(1e-3f, e.turn);
            // (the chunks run side by side; what touches their shared tile, its soil, is done one chunk at a time, in order, before and after)
            var ran = new List<(Tile r, bool soil, int m0)>();
            foreach (var r in e.pieces) ran.Add(BeforeChunkDay(r, d));
            RunAll(ran.Where(x => x.r != null).Select(x => x.r).ToList(), r => AdvanceAtPace(r, d), d);
            foreach (var x in ran) if (x.r != null) AfterChunkDay(x.r, d, worldPerRun, x.soil, x.m0);
            CrowdDownFrom(top, e.pieces, false);
            if (_round.turnDone + d - _round.lastRelay >= CopyRelayDays)
            {
                _round.lastRelay = _round.turnDone + d;
                RelayStandIns(e);
            }
        }

        /// <summary>One day of a chunk in its layer's turn (as a chunk's day by the old passes, without its turn share): what comes before its
        /// bodies' day (a bare chunk only keeps time: no tile to run, null).</summary>
        (Tile r, bool soil, int m0) BeforeChunkDay(Tile r, float d)
        {
            if (Bare(r)) { r.sim.SkipDays(d); r.runDays += d; MeasureUp(r, d); return (null, false, 0); }
            r.runDays += d;
            ApplyPressure(r, d);
            ApplyUp(r, d);
            r.Pop.RemoveDead();
            int m0 = Mathf.FloorToInt(r.sim.Day / (EvolutionSim.DaysPerYear / 12f));
            bool oneSoil = settings.oneSoil && r.top != null && r.top.sim.world.HasNutrients && r.sim.world.HasNutrients;
            if (oneSoil) SoilFromTop(r);
            return (r, oneSoil, m0);
        }

        /// <summary>What comes after a chunk's bodies' day in its layer's turn.</summary>
        void AfterChunkDay(Tile r, float d, float worldPerRun, bool oneSoil, int m0)
        {
            if (oneSoil) SoilToTop(r, d * worldPerRun, d);
            MeasureUp(r, d);
            if (Mathf.FloorToInt(r.sim.Day / (EvolutionSim.DaysPerYear / 12f)) != m0 || r.saved.Newest == null) RecordFrame(r);
            RecordClip(r);
        }

        void EndLayerTurn(LayerTurn e)
        {
            CrowdDownFrom(e.top, e.isTop ? new List<Tile> { e.top } : e.pieces, true);   // (the species that crowded this turn go down a scale now)
            if (e.isTop)
            {
                CarryOver(e.top, _round.span, e.turn);
                e.top.Pop.RemoveDead();
                HoldIdle(e.top);
                return;
            }
            foreach (var r in e.pieces)
            {
                CollectLayerStandIns(r, e.turn);
                CarryOver(r, _round.span, e.turn);
                r.Pop.RemoveDead();
            }
            foreach (var r in e.pieces) HoldChunk(r);
            HoldIdle(e.top);
        }

        /// <summary>Every chunk of a ladder that is loaded but not running (one a crowd went down to) goes back to seeds, except the next turn's.</summary>
        void HoldIdle(Tile top)
        {
            var next = _round != null && _round.index + 1 < _round.turns.Count ? _round.turns[_round.index + 1].pieces : null;
            foreach (var r in top.rungs) if (r.sim != null && (next == null || !next.Contains(r))) HoldChunk(r);
        }

        /// <summary>
        /// The end of a round: the ladder's moves, with its layers loaded one scale at a time where a move needs them: species past 20
        /// crowd down, the ladder is measured again, and species under 20 for 20 years climb. Then every layer is kept as seeds again.
        /// </summary>
        void EndRound()
        {
            foreach (var top in tiles.Where(t => t.rung < 0 && t.sim != null).ToList())
            {
                // (the ladder's own rules read every piece: its layers are loaded for them, and kept as seeds again right after)
                foreach (var r in top.rungs) UnholdChunk(r);
                foreach (var r in top.rungs) r.sim.SkipDays(top.sim.Day - r.sim.Day);
                top.Pop.MeasureRooms();
                foreach (var r in top.rungs) r.Pop.MeasureRooms();
                CrowdDown(top);
                YearEnd(top);
                top.asleep = false;   // (by layer turns a ladder never sleeps: each layer's turn is already as long as it needs)
                UpdateLadder(top);
                ClimbStable(top);
                SetStandsFor(top);
                foreach (var r in top.rungs.ToList()) HoldChunk(r);
                SetSquares(top);
                top.checkedBodies = Mathf.Max(10, LadderBodies(top));
            }
        }

        // ---------------------------------------------------------------- kept as seeds

        /// <summary>A chunk kept as seeds: its record as text, a summary for the others, and nothing else in memory.</summary>
        void HoldChunk(Tile r)
        {
            if (r.sim == null || r.heldText != null || r.top == null) return;
            if (shown.Contains(r)) return;   // (the layer on screen stays loaded: it runs only in its turn)
            var p = r.Pop;
            p.DropStandIns();
            p.RemoveDead();
            var h = new Held { longestLife = p.LongestLife(), bare = Bare(r) };
            foreach (var c in p.creatures)
            {
                if (c.dead || c.Visitor || c.standIn) continue;
                h.bodies++;
                var sp = p.SpeciesOf(c.form);
                if (sp != null) h.species[sp.name] = (h.species.TryGetValue(sp.name, out var n) ? n : 0) + 1;
            }
            foreach (var g in p.creatures.Where(c => !c.dead && !c.Visitor && !c.standIn).GroupBy(c => c.form)) h.forms.Add((g.Key, g.Count()));
            foreach (var g in p.creatures.Where(c => !c.dead && !c.Visitor && !c.standIn).GroupBy(c => (object)p.SpeciesOf(c.form) ?? c.form))   // (a body not yet given a species: its form stands for one)
                h.speciesTypes.Add(g.GroupBy(c => c.form).OrderByDescending(x => x.Count()).First().Key);
            var alive = p.creatures.Where(c => !c.dead && !c.Visitor && !c.standIn).ToList();
            for (int i = 0; i < alive.Count && h.sample.Count < SampleBodies; i++) h.sample.Add(alive[(i * 7919) % alive.Count]);
            h.rooms.AddRange(p.rooms);
            h.square = SquareLayerOf(r);
            // (what is grazing it now keeps its kg in each cell, so it is the same layer object from here on)
            var old = r.top.sim.squareLayers.FirstOrDefault(x => x.source == r);
            if (h.square != null && old != null) { h.square.kg = old.kg; h.square.eaten = old.eaten; h.square.crushed = old.crushed; }
            r.regrowById.Clear();
            foreach (var kv in r.saved.regrow) r.regrowById[kv.Key.id] = kv.Value;
            p.PruneForms();
            r.heldSide = SideOf(r); r.heldArea = ActiveArea(r); r.heldStandsFor = p.standsFor;
            r.heldText = JsonUtility.ToJson(SaveTile(r));
            r.held = h;
            r.sim = null;
            r.saved.regrow.Clear();
            for (int i = 0; i < r.saved.frames.Length; i++) r.saved.frames[i] = null;
            r.saved.lastFrame = -1;
            r.saved.kgPerM2Day.Clear(); r.saved.killsPerM2Day.Clear();
            r.pressureBudget.Clear();
            layerHolds++;
        }

        /// <summary>A chunk made again from its seeds for its turn.</summary>
        void UnholdChunk(Tile r)
        {
            if (r.heldText == null) return;
            var n = LoadTile(JsonUtility.FromJson<TileSave>(r.heldText), tiles[0].Pop);
            r.heldText = null;
            r.sim = n.sim;
            SizeChunk(r, Mathf.Max(1, r.sim.world.activeW));
            r.Pop.ShareTrials(tiles[0].Pop);
            r.Pop.standsFor = r.heldStandsFor;
            foreach (var f in r.Pop.forms) if (r.regrowById.TryGetValue(f.id, out var g)) r.saved.regrow[f] = g;
            r.regrowById.Clear();
            // (the top's square states keep standing for it: the same object stays the source of what is grazed)
            r.held = null;
            layerLoads++;
        }

        static float LifeOf(Tile r) => r.sim != null ? r.Pop.LongestLife() : r.held?.longestLife ?? 0f;
        static bool BareOf(Tile r) => r.sim != null ? Bare(r) : r.held == null || r.held.bare;

        /// <summary>Designer 2026-12-16/17: the chunks on screen stay loaded (so they can be watched); the others go back to seeds.</summary>
        public readonly HashSet<Tile> shown = new HashSet<Tile>();

        public void ShowLayer(IEnumerable<Tile> chunks)
        {
            if (!LayerTurns) return;
            var want = new HashSet<Tile>(chunks?.Where(c => c != null && c.rung >= 0) ?? Enumerable.Empty<Tile>());
            foreach (var c in shown.Where(c => !want.Contains(c)).ToList()) { shown.Remove(c); if (!Running(c)) HoldChunk(c); }
            foreach (var c in want)
            {
                if (!shown.Add(c) || c.sim != null) continue;
                UnholdChunk(c);
                if (c.top?.sim != null) c.sim.SkipDays(c.top.sim.Day - c.sim.Day);
            }
        }

        bool Running(Tile c) => _round != null && _round.index < _round.turns.Count && _round.turns[_round.index].pieces.Contains(c);

        /// <summary>Every living form of a ladder with its bodies, by layer (0: smallest), loaded or kept as seeds (for tests and counts).</summary>
        public static List<(CreatureForm form, int bodies, int layer)> FormCounts(Tile top)
        {
            var list = new List<(CreatureForm, int, int)>();
            var scales = Scales(top);
            for (int li = 0; li < scales.Count; li++)
                foreach (var p in scales[li])
                {
                    if (p.sim != null) { foreach (var g in p.Pop.creatures.Where(c => !c.dead && !c.Visitor && !c.standIn).GroupBy(c => c.form)) list.Add((g.Key, g.Count(), li)); }
                    else if (p.held != null) foreach (var (f, n) in p.held.forms) list.Add((f, n, li));
                }
            return list;
        }

        /// <summary>A layer that bodies came to in the middle of a round gets a turn in it (unless one is still to come or running).</summary>
        void QueueTurn(Tile top, List<Tile> layer)
        {
            if (_round == null) return;
            if (_round.index < _round.turns.Count && _round.turns[_round.index].pieces.Any(layer.Contains)) return;   // (running now)
            int coming = _round.turns.FindIndex(_round.index + 1, t => t.pieces.Any(layer.Contains));
            if (coming == _round.index + 1) return;
            if (coming > 0) { var t0 = _round.turns[coming]; _round.turns.RemoveAt(coming); _round.turns.Insert(_round.index + 1, t0); return; }   // (its turn moves up to next)
            float turn = Mathf.Clamp(layer.Max(LifeOf) * settings.layerTurnLives, 1f, settings.layerTurnYears * EvolutionSim.DaysPerYear);
            _round.turns.Insert(Mathf.Min(_round.index + 1, _round.turns.Count), new LayerTurn { top = top, pieces = layer, turn = turn });   // (next: the bodies that just came run before anything waits on them)
            _round.work += turn;
            _round.span = Mathf.Max(_round.span, turn);
            turnsAdded++;
        }
        public int turnsAdded;
        /// <summary>The round now, for the log: its turn, which layer, its length and how far through; the top's day.</summary>
        public string RoundState => _round == null ? "between rounds" : $"turn {_round.index + 1}/{_round.turns.Count} ({(_round.index < _round.turns.Count ? (_round.turns[_round.index].isTop ? "top" : "layer " + (BlockLevelOf(SideOf(_round.turns[_round.index].pieces[0])) + 1)) : "-")}, {(_round.index < _round.turns.Count ? _round.turns[_round.index].turn : 0f):0} days, {_round.turnDone:0} done), span {_round.span:0}, work {_round.workDone:0}/{_round.work:0}; top day {founderTile?.sim?.Day:0}, world day {Day:0}";

        /// <summary>For the tests: keeps every chunk of every ladder as seeds now.</summary>
        public void HoldAllLayers() { foreach (var t in tiles) foreach (var r in t.rungs.ToList()) HoldChunk(r); }

        // ---------------------------------------------------------------- between the layers

        /// <summary>
        /// What the top grazed of a layer since it was last handed down, as a pressure through the layer's turn (per m² a day, by its
        /// forms' mass); each form may lose at most its standing food plus what it grows back over the turn (designer 2026-12-17).
        /// </summary>
        void HandDownTo(Tile r, float turn)
        {
            var top = r.top;
            r.saved.kgPerM2Day.Clear(); r.saved.killsPerM2Day.Clear();
            r.pressureBudget.Clear();
            float days = r.lastHandDay >= 0f ? Mathf.Max(1f, top.sim.Day - r.lastHandDay) : 0f;
            r.lastHandDay = top.sim.Day;
            var mass = new Dictionary<CreatureForm, (float kg, int n)>();
            float total = 0f;
            foreach (var c in r.Pop.creatures)
            {
                if (c.dead) continue;
                float m = c.form.body.mass * Mathf.Max(0f, c.growth - (c.form.stats?.buriedShare ?? 0f));
                if (m <= 0f) continue;
                (float kg, int n) v = mass.TryGetValue(c.form, out var o) ? o : (0f, 0);
                mass[c.form] = (v.kg + m, v.n + 1);
                total += m;
            }
            foreach (var kv in mass)
            {
                float regrow = r.saved.regrow.TryGetValue(kv.Key, out var g) ? g : DefaultRegrow;
                r.pressureBudget[kv.Key] = kv.Value.kg * (1f + regrow * turn);
            }
            var l = top.sim.squareLayers.FirstOrDefault(x => x.source == r);
            if (l == null || days <= 0f || total <= 0f || (l.eaten <= 0f && l.crushed <= 0f)) { if (l != null) l.eaten = l.crushed = 0f; return; }
            float own = ActiveArea(top) / SharersOf(r);
            foreach (var kv in mass)
            {
                float share = kv.Value.kg / total, each = kv.Value.kg / kv.Value.n;
                if (l.eaten > 0f) r.saved.kgPerM2Day[kv.Key] = l.eaten * share / own / days;
                if (l.crushed > 0f) r.saved.killsPerM2Day[kv.Key] = l.crushed * share / Mathf.Max(1e-6f, each) / own / days;
            }
            l.eaten = l.crushed = 0f;
        }

        /// <summary>The kg a form may still lose to the grazing from above this turn (no budget set: no cap, as by the old passes).</summary>
        float PressureLeft(Tile r, CreatureForm f) => r.pressureBudget.Count == 0 ? float.MaxValue : r.pressureBudget.TryGetValue(f, out var b) ? b : 0f;

        void SpendPressure(Tile r, CreatureForm f, float kg) { if (r.pressureBudget.TryGetValue(f, out var b)) r.pressureBudget[f] = Mathf.Max(0f, b - kg); }

        /// <summary>What the stand-ins of this piece's bodies met on the smaller layers, a day's worth, applied as the old pass did.</summary>
        void ApplyUp(Tile p, float d)
        {
            if (p.upPerDay.Count == 0) return;
            var byId = new Dictionary<int, List<Creature>>();
            foreach (var c in p.Pop.creatures)
            {
                if (c.dead || c.Visitor || c.standIn) continue;
                if (!p.upPerDay.ContainsKey(c.form.id)) continue;
                if (!byId.TryGetValue(c.form.id, out var l)) byId[c.form.id] = l = new List<Creature>();
                l.Add(c);
            }
            foreach (var kv in byId)
            {
                var v = p.upPerDay[kv.Key];
                float lost = v.x * d, gain = v.y * d, standing = 0f;
                foreach (var c in kv.Value) standing += c.form.body.mass * Mathf.Max(0f, c.growth - (c.form.stats?.buriedShare ?? 0f));
                foreach (var c in kv.Value)
                {
                    float buried = c.form.stats?.buriedShare ?? 0f, m = c.form.body.mass * Mathf.Max(0f, c.growth - buried);
                    if (lost > 0f && standing > 0f)
                    {
                        c.growth = Mathf.Max(buried, c.growth - lost * (m / standing) / Mathf.Max(1e-3f, c.form.body.mass));
                        if (c.growth <= buried + 0.02f && !c.form.rooted) { c.dead = true; c.deathCause = "Eaten (smaller scale)"; }
                    }
                    if (gain > 0f) c.energy += gain / kv.Value.Count;
                }
            }
        }

        /// <summary>
        /// The stand-ins on a layer's chunks: what they met since they were placed goes up to the pieces they came from (as a rate a day,
        /// for those pieces' next turns), then new ones are drawn from the bigger layers as they are now (kept as seeds: their samples).
        /// </summary>
        void RelayStandIns(LayerTurn e)
        {
            var top = e.top;
            float since = Mathf.Max(1f, Mathf.Min(CopyRelayDays, _round.turnDone));
            foreach (var r in e.pieces) CollectLayerStandIns(r, since);
            if (!settings.standIns) return;
            float mySide = SideOf(e.pieces[0]);
            foreach (var r in e.pieces)
            {
                if (Bare(r)) continue;
                float area = ActiveArea(r);
                foreach (var p in top.rungs.Append(top))
                {
                    if (p != top && SideOf(p) <= mySide * 1.01f) continue;   // (its own scale's chunks are not bigger)
                    float chance = area / Mathf.Max(1e-9f, GroundOf(p));
                    if (chance <= 0f) continue;
                    if (p.sim != null)
                    {
                        foreach (var c in p.Pop.creatures.Where(c => !c.dead && !c.Visitor && !c.standIn).ToList())
                            if (_rng.NextDouble() < chance) r.Pop.AddStandIn(c, p.Pop);
                    }
                    else if (p.held != null && p.held.sample.Count > 0)
                    {
                        // (kept as seeds: its sample stands for all its bodies, each drawn as often as its share of them)
                        float each = chance * p.held.bodies / p.held.sample.Count;
                        foreach (var c in p.held.sample)
                        {
                            int k = (int)each; if (_rng.NextDouble() < each - k) k++;
                            for (int j = 0; j < k; j++) r.Pop.AddStandIn(c, null);
                        }
                    }
                }
            }
        }

        /// <summary>What a chunk's stand-ins met over <paramref name="days"/> days goes up as a rate a day to the pieces whose bodies they stood
        /// for (scaled from this chunk's ground to theirs); the stand-ins are taken out.</summary>
        void CollectLayerStandIns(Tile r, float days)
        {
            var rp = r.Pop;
            if (rp == null) return;
            rp.DropStandIns();
            if (rp.standInLost.Count == 0 && rp.standInGain.Count == 0) return;
            var top = r.top;
            float area = Mathf.Max(1e-9f, ActiveArea(r));
            foreach (var f in rp.standInLost.Keys.Union(rp.standInGain.Keys).ToList())
            {
                Tile p = null;
                foreach (var q in top.rungs.Append(top))
                {
                    if (q == r || (q != top && SideOf(q) <= SideOf(r) * 1.01f)) continue;
                    if (q.sim != null ? q.Pop.forms.Contains(f) : q.held != null && q.held.forms.Any(x => x.form == f)) { p = q; break; }
                }
                if (p == null) continue;
                var group = p == top ? new List<Tile> { top } : ScaleChunks(top, SideOf(p));
                float scale = GroundOf(p) / (area * SharersOf(r)) / Mathf.Max(1f, days) / group.Count;
                float lost = (rp.standInLost.TryGetValue(f, out var l) ? l : 0f) * scale, gain = (rp.standInGain.TryGetValue(f, out var g) ? g : 0f) * scale;
                foreach (var q in group)
                {
                    q.upPerDay.TryGetValue(f.id, out var v);
                    q.upPerDay[f.id] = new Vector2(lost, gain);   // (the newest rate: what its next turn feels)
                }
                standInsHanded++;
            }
            rp.standInLost.Clear(); rp.standInGain.Clear();
        }

        /// <summary>A species past 20 bodies on these pieces moves down a scale; the chunks it goes to are made again from their seeds for
        /// the move, and kept as seeds again after it (they run on their next turn).</summary>
        void CrowdDownFrom(Tile top, List<Tile> pieces, bool atEnd)
        {
            if (!settings.scaleLadder || !settings.crowdDown) return;
            foreach (var piece in pieces)
            {
                if (piece.sim == null) continue;
                var crowds = piece.Pop.creatures.Where(c => !c.dead && !c.Visitor && !c.standIn).GroupBy(c => piece.Pop.SpeciesOf(c.form))
                                  .Where(g => g.Key != null && (g.Count() > CreaturePopulation.RungBodies || (atEnd && piece.crowdedNow.Contains(g.Key)))).ToList();
                if (atEnd) piece.crowdedNow.Clear();
                if (crowds.Count == 0) continue;
                float small = SideOf(piece) / CreaturePopulation.ScaleStep;
                bool smallest = small < CreaturePopulation.SmallestSide * 0.999f;
                foreach (var g in crowds)
                {
                    float len = g.Max(c => c.form.Length * CreaturePopulation.LengthScale(c));
                    if (smallest || small < 2f * len) { piece.crowdedDay[g.Key] = piece.sim.Day; StandFor(piece, g.ToList()); top.Pop.filledUp = true; continue; }
                    var chunks = EnsureScale(top, small);
                    var loadedHere = chunks.Where(c => c.sim == null).ToList();
                    foreach (var c in loadedHere) UnholdChunk(c);
                    foreach (var c in chunks) c.sim.SkipDays(piece.sim.Day - c.sim.Day);
                    top.climbed.Remove(g.Key);
                    piece.crowdedDay[g.Key] = piece.sim.Day;
                    foreach (var chunk in chunks) chunk.crowdedDay[g.Key] = chunk.sim.Day;
                    MoveSpecies(new SpeciesRoom { species = g.Key, room = small * small }, piece, chunks, top, true);   // (designer 2026-12-18: the whole population leaves, divided between the chunks below, none copied)
                    crowdMoves++;
                    SortRungs(top);
                    SetStandsFor(top);
                    // (the chunks it went to stay loaded until this turn ends: the next crowd from here goes to them too)
                }
                piece.Pop.RemoveDead();
            }
        }
    }
}
