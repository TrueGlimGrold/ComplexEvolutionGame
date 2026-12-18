using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Evolution.Creatures;
using Evolution.World;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// Phase 23, evolving biomes on a world run as tiles. Each evolving biome has a level (<see cref="BiomeLevel"/>). A hardening
    /// biome that has held 20 bodies of one species on one of its chunks for <see cref="SimSettings.hardenSteadyYears"/> years (Phase 31, step 261) gets one condition 10% harsher (step 210);
    /// Shifting tries a random change and keeps it only if it leaves it the most biologically unique biome (step 213c). Either way
    /// the biome's tiles get their ground made again with the new numbers, their bodies staying where they are, and every new level
    /// is kept as a save (step 212).
    /// </summary>
    public partial class TiledWorld
    {
        public readonly Dictionary<string, BiomeLevel> levels = new Dictionary<string, BiomeLevel>();
        /// <summary>Shifting: its last kept version (the one it goes back to when a change doesn't pay), and years into its current try.</summary>
        BiomeLevel _shiftKept;
        int _shiftYears;
        public int hardenings, shiftsKept, shiftsUndone;
        public readonly List<string> biomeLog = new List<string>();   // this session's changes, newest last (kept to the last 200)

        public BiomeLevel LevelOf(string biome)
        {
            if (biome != null && levels.TryGetValue(biome, out var lv)) return lv;
            var own = settings.OwnBiome(biome);   // (designer 2026-12-16: a biome of the player's own, as it started in this world)
            if (own != null) return levels[biome] = own.Clone();
            if (!EvolvingBiomes.Is(biome)) return null;
            levels[biome] = lv = new BiomeLevel { biome = biome };
            return lv;
        }

        /// <summary>A tile's settings get its evolving biome's numbers where it stands now (and its latitude).</summary>
        void ApplyLevel(SimSettings ts, string biome)
        {
            var lv = LevelOf(biome);
            if (lv == null) return;
            var climate = new EvolvingBiomes.Climate { latitude = settings.latitude };
            var ws = EvolvingBiomes.SettingsAt(lv, climate);
            ts.embeddedBiomes = settings.embeddedBiomes != null
                ? new Dictionary<string, WorldSettings>(settings.embeddedBiomes) : new Dictionary<string, WorldSettings>();
            ts.embeddedBiomes[biome] = ws;
            ts.latitude = climate.latitude;
            ts.windSpeed = climate.wind;   // step 227b
            if (ws.daySwing >= 0f) ts.dailyTemperatureSwing = ws.daySwing;   // (designer 2026-12-15: each biome's own swings)
            if (ws.seasonSwing >= 0f) ts.seasonTemperatureSwing = ws.seasonSwing;
        }

        /// <summary>Once a year: each evolving biome notes its bodies, and hardens or tries a change when its time has come.</summary>
        public void BiomeYear(string only = null)
        {
            if (!settings.evolvingBiomes) return;
            if (biomeLog.Count > 200) biomeLog.RemoveRange(0, biomeLog.Count - 200);
            if (settings.rewindGrazedBare) foreach (var b in tiles.Select(t => t.biome).Distinct().Where(b => only == null || b == only).ToList()) GrazingYear(b);   // (designer 2026-12-15)
            if (settings.allShifting) { ShiftAllYear(only); return; }   // (designer 2026-12-14: every biome shifts; none hardens)
            foreach (var biome in tiles.Select(t => t.biome).Distinct().ToList())
            {
                if (only != null && biome != only) continue;   // (step 260: a biome's own year, in its turn)
                if (!EvolvingBiomes.Hardens(biome)) continue;
                // Phase 31 (step 261): it hardens once it has held 20 bodies of one species for 20 years on at least one of its chunks.
                int n = Mathf.Max(2, Mathf.RoundToInt(settings.hardenSteadyYears));
                bool held = false;
                foreach (var t in tiles.Where(t => t.biome == biome))
                {
                    var counts = new Dictionary<Species, int>();
                    foreach (var c in t.Pop.creatures) { if (c.dead) continue; var sp = t.Pop.SpeciesOf(c.form); if (sp != null) counts[sp] = counts.TryGetValue(sp, out var k) ? k + 1 : 1; }
                    var next = new Dictionary<Species, int>();
                    foreach (var kv in counts) if (kv.Value >= CreaturePopulation.RungBodies) next[kv.Key] = (t.heldYears.TryGetValue(kv.Key, out var y) ? y : 0) + 1;
                    t.heldYears = next;
                    if (next.Values.Any(y => y >= n)) held = true;
                }
                if (!held) continue;
                foreach (var t in tiles.Where(t => t.biome == biome)) t.heldYears.Clear();
                HardenNow(biome);
            }
            if ((only == null && tiles.Any(t => t.biome == EvolvingBiomes.Shifting)) || only == EvolvingBiomes.Shifting) ShiftingYear();
        }

        /// <summary>Step 210: one of the biome's conditions gets 10% harsher now; its tiles are made again and the new level kept.</summary>
        public string HardenNow(string biome)
        {
            var lv = LevelOf(biome);
            if (lv == null || !EvolvingBiomes.Hardens(biome)) return null;
            string what = EvolvingBiomes.Harden(lv, _rng);
            hardenings++;
            biomeLog.Add($"Year {Years:0}: {biome} became {what} ({lv.Name}).");
            Reground(biome);
            KeepLevel(biome);
            return what;
        }



        // ---- Designer 2026-12-15: a biome grazed bare goes back, with slower grazers ----

        /// <summary>How much slower a biome's grazers get each time it is rewound for being grazed bare.</summary>
        public const float GrazerStep = 0.2f;
        /// <summary>Per biome: its tiles as saved every 10 years while rooted bodies lived there, and how slow its grazers are now.</summary>
        readonly Dictionary<string, List<string>> _goodPoint = new Dictionary<string, List<string>>();
        readonly Dictionary<string, float> _grazerSlow = new Dictionary<string, float>();
        public int rewinds;

        /// <summary>
        /// Once a year for each biome: while rooted bodies live in it, every 10 years its tiles are saved (its last good point). If its
        /// rooted bodies are all gone while bodies that move still live there (grazed bare), it goes back to its last good point and
        /// its grazers become a step slower and smaller-bited (more like the rooted bodies), until a run where both last.
        /// </summary>
        void GrazingYear(string biome)
        {
            var mine = tiles.Where(t => t.biome == biome && t.sim != null).ToList();
            if (mine.Count == 0) return;
            var bodies = mine.SelectMany(t => t.rungs.Prepend(t)).Where(t => t.sim != null).SelectMany(t => t.Pop.creatures.Where(c => !c.dead && !c.Visitor)).ToList();
            int rooted = bodies.Count(c => c.form.rooted), movers = bodies.Count - rooted;
            if (rooted > 0)
            {
                if (Mathf.FloorToInt(Years) % 10 == 0 || !_goodPoint.ContainsKey(biome)) _goodPoint[biome] = mine.Select(t => JsonUtility.ToJson(SaveTile(t))).ToList();
                return;
            }
            if (movers == 0 || !_goodPoint.TryGetValue(biome, out var saved)) return;
            float slow = Mathf.Min(0.95f, (_grazerSlow.TryGetValue(biome, out var s0) ? s0 : 0f) + GrazerStep);
            _grazerSlow[biome] = slow;
            int k = 0;
            for (int i = 0; i < tiles.Count && k < saved.Count; i++)
            {
                if (tiles[i].biome != biome) continue;
                var old = tiles[i];
                var t = LoadTile(JsonUtility.FromJson<TileSave>(saved[k++]), old.Pop);
                t.Pop.ShareTrials(old.Pop);
                foreach (var c in t.rungs) c.Pop.ShareTrials(old.Pop);
                t.Pop.pumpTrials = old.Pop.pumpTrials;
                if (old == founderTile) { founderTile = t; t.Pop.moversArrive = old.Pop.moversArrive; }
                _visits.RemoveAll(v => v.at == old || v.home == old);
                tiles[i] = t;
                SetStandsFor(t);
            }
            // Its grazers are made that share more like the rooted founder, in body (designer 2026-12-15).
            int blended = 0;
            var rootedBody = Evolution.Body.Founders.Rooted();
            foreach (var t in tiles.Where(t => t.biome == biome && t.sim != null))
                foreach (var pc in t.rungs.Prepend(t).Where(x => x.sim != null)) blended += pc.Pop.BlendGrazers(rootedBody, slow);
            rewinds++;
            biomeLog.Add($"Year {Years:0}: {biome} was grazed bare; it goes back to its last good point, its {blended} grazers made {slow:P0} more like the rooted founder.");
            MeasureNow();
        }

        /// <summary>Every piece of a biome's ladders gets the biome's grazer slowing.</summary>
        void ApplyGrazerSlow()
        {
            foreach (var t in tiles)
            {
                if (t.sim == null) continue;
                float slow = _grazerSlow.TryGetValue(t.biome, out var v) ? v : 0f;
                t.Pop.grazerSlow = slow;
                foreach (var r in t.rungs) if (r.Pop != null) r.Pop.grazerSlow = slow;
            }
        }
        // ---- Designer 2026-12-14: every biome is a shifting biome ----

        /// <summary>How long each change is tried before it is judged (years).</summary>
        public const int ShiftCycleYears = 20;
        /// <summary>Per biome: its last kept version, the years into its current try, and its diversity when the try began.</summary>
        readonly Dictionary<string, (BiomeLevel kept, int years, float start)> _tries = new Dictionary<string, (BiomeLevel, int, float)>();

        /// <summary>
        /// Every biome tries a small change for <see cref="ShiftCycleYears"/> years, then it is judged against the other biomes running:
        /// kept if its diversity rose by more than theirs did on average over the same years, otherwise the biome goes back to its
        /// last kept version. Then the next small change.
        /// </summary>
        void ShiftAllYear(string only)
        {
            System.Func<string, float> score = settings.judgeAcrossBiomes ? (System.Func<string, float>)SetDiversity : Diversity;   // (designer 2026-12-18: favourites judged together)
            var biomes = tiles.Select(t => t.biome).Distinct().Where(b => only == null || b == only).ToList();
            var due = new List<string>();
            foreach (var b in biomes)
            {
                var lv = LevelOf(b);
                if (lv == null) continue;
                if (!_tries.TryGetValue(b, out var st)) { _tries[b] = (lv.Clone(), 0, score(b)); StartTry(b, lv); continue; }
                st.years++;
                _tries[b] = st;
                if (st.years >= ShiftCycleYears) due.Add(b);
            }
            if (due.Count == 0) return;
            var rise = new Dictionary<string, float>();
            foreach (var kv in _tries) rise[kv.Key] = score(kv.Key) - kv.Value.start;
            foreach (var b in due)
            {
                var st = _tries[b];
                var lv = LevelOf(b);
                float mine = rise[b];
                var others = rise.Where(kv => kv.Key != b).Select(kv => kv.Value).ToList();
                float typical = others.Count > 0 ? others.Average() : 0f;
                if (mine > 0f && mine >= typical)
                {
                    shiftsKept++;
                    biomeLog.Add($"Year {Years:0}: {b} kept {lv.shifts.LastOrDefault()} (diversity +{mine:0.00}; the others +{typical:0.00} on average).");
                    if (lv.Own) lv.version = NextVersion(lv.lineage);   // (designer 2026-12-16: a new version of the player's biome, N:V)
                    st.kept = lv.Clone();
                    KeepLevel(b);
                }
                else
                {
                    shiftsUndone++;
                    biomeLog.Add($"Year {Years:0}: {b} undid {lv.shifts.LastOrDefault()} (diversity {mine:+0.00;-0.00}; the others {typical:+0.00;-0.00} on average).");
                    levels[b] = lv = st.kept.Clone();
                }
                _tries[b] = (st.kept, 0, score(b));
                StartTry(b, lv);
            }
        }

        void StartTry(string biome, BiomeLevel lv)
        {
            string change = EvolvingBiomes.RandomShift(lv, _rng, true);
            biomeLog.Add($"Year {Years:0}: {biome} tries {change}.");
            Reground(biome);
        }

        /// <summary>
        /// A biome's diversity: for each of its species (by its most common form), how unlike it is to the most alike other species
        /// living in the biome (1 = unlike all of them), added up. More species count, but only as far as they differ.
        /// </summary>
        public float Diversity(string biome) => Unlikeness(SpeciesTypes(biome), null);

        /// <summary>
        /// Designer 2026-12-18, a world of favourite biomes judged together: a biome's part of the world's diversity. For each of its species,
        /// how unlike it is to the most alike other species living anywhere in the world (1 = unlike all of them), added up. A biome
        /// scores more as its species grow in number and grow apart from every other biome's.
        /// </summary>
        public float SetDiversity(string biome)
        {
            var mine = SpeciesTypes(biome);
            var others = new List<CreatureForm>();
            foreach (var b in tiles.Select(t => t.biome).Distinct()) if (b != biome) others.AddRange(SpeciesTypes(b));
            return Unlikeness(mine, others);
        }

        /// <summary>Each form's unlikeness to the most alike of the others in its list and in <paramref name="also"/>, added up.</summary>
        float Unlikeness(List<CreatureForm> forms, List<CreatureForm> also)
        {
            float crawl = settings.crawlSecondsPerDay;
            float sum = 0f;
            for (int i = 0; i < forms.Count; i++)
            {
                float closest = 0f;
                for (int j = 0; j < forms.Count && closest < 0.999f; j++) if (j != i) closest = Mathf.Max(closest, CreaturePopulation.Likeness(forms[i], forms[j], crawl));
                if (also != null) for (int j = 0; j < also.Count && closest < 0.999f; j++) closest = Mathf.Max(closest, CreaturePopulation.Likeness(forms[i], also[j], crawl));
                sum += 1f - closest;
            }
            return sum;
        }

        /// <summary>Each species living in a biome, by its most common form (a layer kept as seeds: as it ended its turn).</summary>
        readonly Dictionary<string, List<CreatureForm>> _typesSeen = new Dictionary<string, List<CreatureForm>>();

        List<CreatureForm> SpeciesTypes(string biome)
        {
            var forms = new List<CreatureForm>();
            if (!tiles.Any(t => t.biome == biome && t.sim != null)) return _typesSeen.TryGetValue(biome, out var seen) ? seen : forms;   // (a biome kept as text while another runs: its species as it last ran)
            foreach (var t in tiles.Where(t => t.biome == biome && t.sim != null))
            {
                foreach (var r in t.rungs) if (r.sim == null && r.held != null) forms.AddRange(r.held.speciesTypes);   // (a layer kept as seeds: each species' commonest form, as it ended its turn)
                foreach (var pop in new[] { t.Pop }.Concat(t.rungs.Where(r => r.sim != null).Select(r => r.Pop)))
                    foreach (var g in pop.creatures.Where(c => !c.dead && !c.Visitor && !c.standIn).GroupBy(c => (object)pop.SpeciesOf(c.form) ?? c.form))   // (a body not yet given a species: its form stands for one)
                        forms.Add(g.GroupBy(c => c.form).OrderByDescending(x => x.Count()).First().Key);
            }
            // (one species on several pieces of the ladder is one species: a form just like one already counted is left out)
            float crawl = settings.crawlSecondsPerDay;
            var distinct = new List<CreatureForm>();
            foreach (var f in forms) if (!distinct.Any(d => d == f || CreaturePopulation.Likeness(f, d, crawl) >= 0.999f)) distinct.Add(f);
            forms = distinct;
            _typesSeen[biome] = forms;
            return forms;
        }
        /// <summary>Step 213c: every so often Shifting's change is judged; it stays only if Shifting is now the most unique biome.</summary>
        void ShiftingYear()
        {
            var lv = LevelOf(EvolvingBiomes.Shifting);
            if (_shiftKept == null)
            {
                // Its first try: the paradise it started as is its last version.
                _shiftKept = lv.Clone();
                _shiftKept.score = Uniqueness(EvolvingBiomes.Shifting);
                StartShift(lv);
                return;
            }
            if (++_shiftYears < Mathf.Max(1, Mathf.RoundToInt(settings.shiftTrialYears))) return;
            var scores = tiles.Select(t => t.biome).Distinct().ToDictionary(b => b, Uniqueness);
            float mine = scores[EvolvingBiomes.Shifting];
            bool best = mine > _shiftKept.score && scores.Where(kv => kv.Key != EvolvingBiomes.Shifting).All(kv => mine > kv.Value);
            if (best)
            {
                lv.score = mine;
                _shiftKept = lv.Clone();
                shiftsKept++;
                biomeLog.Add($"Year {Years:0}: Shifting kept {lv.shifts.LastOrDefault()} (unique {mine:0.0}, the most of any biome).");
                KeepLevel(EvolvingBiomes.Shifting);
            }
            else
            {
                shiftsUndone++;
                biomeLog.Add($"Year {Years:0}: Shifting undid {lv.shifts.LastOrDefault()} (unique {mine:0.0}; its last version {_shiftKept.score:0.0}, the most of the others {scores.Where(kv => kv.Key != EvolvingBiomes.Shifting).Select(kv => kv.Value).DefaultIfEmpty(0f).Max():0.0}).");
                levels[EvolvingBiomes.Shifting] = lv = _shiftKept.Clone();
            }
            StartShift(lv);
        }

        void StartShift(BiomeLevel lv)
        {
            string change = EvolvingBiomes.RandomShift(lv, _rng);
            _shiftYears = 0;
            biomeLog.Add($"Year {Years:0}: Shifting tries {change}.");
            Reground(EvolvingBiomes.Shifting);
        }

        /// <summary>
        /// How biologically unique a biome is: for every form living in it, how unlike it is to the most alike form living in any
        /// other biome (1 = unlike all of them), added up. Many forms, each unlike the rest of the world's, score highest.
        /// </summary>
        public float Uniqueness(string biome)
        {
            float crawl = settings.crawlSecondsPerDay;
            var mine = FormsIn(tiles.Where(t => t.biome == biome));
            var others = FormsIn(tiles.Where(t => t.biome != biome));
            if (others.Count == 0) return mine.Count;
            float sum = 0f;
            foreach (var f in mine)
            {
                float closest = 0f;
                foreach (var g in others) { closest = Mathf.Max(closest, CreaturePopulation.Likeness(f, g, crawl)); if (closest >= 0.999f) break; }
                sum += 1f - closest;
            }
            return sum;
        }

        static List<CreatureForm> FormsIn(IEnumerable<Tile> ts) =>
            ts.Where(t => t.sim != null).SelectMany(t => t.Pop.creatures.Where(c => !c.dead).Select(c => c.form)).Distinct().ToList();

        /// <summary>The biome's tiles get their ground made again from their map seeds with the biome's new numbers; every body stays.</summary>
        void Reground(string biome)
        {
            for (int i = 0; i < tiles.Count; i++)
            {
                if (tiles[i].biome != biome) continue;
                RemakeTile(i);
            }
            MeasureNow();
        }

        /// <summary>A tile made again from its record (its biome at a new level, or, with <paramref name="groundCells"/>, on bigger
        /// ground: designer 2026-12-11, a tile has no largest size). Its bodies stay where they are.</summary>
        Tile RemakeTile(int i, int groundCells = 0, float cellSize = 0f)
        {
            {
                var old = tiles[i];
                var r = SaveTile(old);
                if (groundCells > 0) r.groundCells = groundCells;
                if (cellSize > 0f && !Mathf.Approximately(cellSize, old.sim.world.cellSize))
                {
                    // Other cells: bodies keep their places in metres, measured from the ground's corner.
                    r.cellSize = cellSize;
                    r.activeCells = Mathf.Max(1, Mathf.RoundToInt(old.sim.world.activeW * old.sim.world.cellSize / cellSize));
                }
                var t = LoadTile(r, old.Pop);
                // (Its ground's corner moved: bodies keep their places in metres from it.)
                float ox = -old.sim.world.extent * 0.5f, nx = -t.sim.world.extent * 0.5f, sw = t.sim.world.activeW * t.sim.world.cellSize, sh = t.sim.world.activeH * t.sim.world.cellSize;
                if (Mathf.Abs(ox - nx) > 1e-4f)
                    foreach (var c in t.Pop.creatures) c.pos = new Vector2(nx + Mod(c.pos.x - ox, sw), nx + Mod(c.pos.y - ox, sh));
                t.lastLost = t.Pop.moverBirthsLost; t.lastStarved = t.Pop.moverStarved;   // counted afresh from here
                bool pumps = old.Pop.pumpTrials;
                t.Pop.ShareTrials(old.Pop);   // the shared queue stays the same one
                foreach (var c in t.rungs) c.Pop.ShareTrials(old.Pop);
                SetStandsFor(t);
                t.Pop.pumpTrials = pumps;
                if (old == founderTile) { founderTile = t; t.Pop.moversArrive = old.Pop.moversArrive; t.sim.settings.creatureReturnYears = old.sim.settings.creatureReturnYears; }
                _visits.RemoveAll(v => v.at == old);   // a visitor on the remade tile is a new body there now: it stays
                foreach (var v in _visits) if (v.home == old) v.home = t;
                tiles[i] = t;
                return t;
            }
        }

        /// <summary>Step 212: a new level is kept as a save of its own (the biome's first tile: its seed and the bodies living on it).
        /// Designer 2026-12-16: a biome of the player's own is kept as its version, "N-V" (shown N:V).</summary>
        void KeepLevel(string biome)
        {
            var lv = LevelOf(biome);
            if (lv == null) return;
            if (settings.judgeAcrossBiomes) { if (lv.Own) WriteBiome(biome, VersionFile(lv.lineage, lv.version)); return; }   // (designer 2026-12-18: a favourite in the world gets a new version; no save is written over)
            if (!settings.keepBiomeLevels) return;
            WriteBiome(biome, lv.Own ? VersionFile(lv.lineage, lv.version) : BiomeLibrary.SafeFileName(lv.Name));
        }

        /// <summary>Designer 2026-12-16: saves the biome as it is now under the player's own name (any time); returns the path, or null.</summary>
        public string SaveBiomeAs(string biome, string name)
        {
            var lv = LevelOf(biome);
            if (lv == null || string.IsNullOrWhiteSpace(name)) return null;
            if (lv.Own) lv.ownName = name.Trim();
            return WriteBiome(biome, BiomeLibrary.SafeFileName(name));
        }

        /// <summary>One biome as a save of its own: its first tile (with its ladder and bodies) and where the biome stands.</summary>
        string WriteBiome(string biome, string file)
        {
            var t = tiles.FirstOrDefault(x => x.biome == biome && x.sim != null);
            var lv = LevelOf(biome);
            if (t == null || lv == null) return null;
            try
            {
                string folder = LevelFolder;
                Directory.CreateDirectory(folder);
                string path = Path.Combine(folder, file + ".json");
                var one = new TiledSave { settings = JsonUtility.ToJson(settings), day = Day, seed = t.seed, founderTile = 0 };
                var r = SaveTile(t);
                r.squares = new[] { 0 };
                one.tiles.Add(r);
                one.levels.Add(lv.Clone());
                PopulationFile.Save(t.sim, path, d => d.tiles = one);
                return path;
            }
            catch (Exception e) { Debug.LogWarning($"Could not keep {lv.Name}: {e.Message}"); return null; }
        }

        /// <summary>The file a version of a lineage is kept in ("1-2": shown 1:2).</summary>
        public static string VersionFile(int lineage, int version) => $"{lineage}-{version}";

        /// <summary>A kept biome's name as shown: "1-2" is version 1:2; any other name as it is.</summary>
        public static string ShownName(string file) =>
            System.Text.RegularExpressions.Regex.IsMatch(file ?? "", @"^\d+-\d+$") ? file.Replace('-', ':') : file;

        static IEnumerable<(int n, int v)> KeptVersions() =>
            KeptLevels().Select(f => System.Text.RegularExpressions.Regex.Match(f, @"^(\d+)-(\d+)$")).Where(m => m.Success)
                        .Select(m => (int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value)));

        /// <summary>The next version of a lineage not kept yet (a branch from an older version never writes over a newer one).</summary>
        public static int NextVersion(int lineage) => KeptVersions().Where(x => x.n == lineage).Select(x => x.v).DefaultIfEmpty(1).Max() + 1;

        /// <summary>The next lineage not used yet (a new biome from the paradise is N:1).</summary>
        public static int NextLineage() => KeptVersions().Select(x => x.n).DefaultIfEmpty(0).Max() + 1;

        /// <summary>A biome of the player's own, new from the paradise with water: version N:1 of a new lineage, under the key <paramref name="key"/>.</summary>
        public static BiomeLevel NewOwnBiome(string key, int lineage) =>
            new BiomeLevel { biome = key, baseBiome = EvolvingBiomes.ParadiseWater, lineage = lineage, version = 1 };

        /// <summary>Where kept levels go: "Levels" in the saves folder.</summary>
        public static string LevelFolder => levelFolderOverride ?? Path.Combine(PopulationFile.Folder, "Levels");
        public static string levelFolderOverride;   // tests

        /// <summary>The names of the levels kept so far ("Cold 40", ...), newest first.</summary>
        public static List<string> KeptLevels() =>
            Directory.Exists(LevelFolder)
                ? Directory.GetFiles(LevelFolder, "*.json").OrderByDescending(File.GetLastWriteTimeUtc).Select(Path.GetFileNameWithoutExtension).ToList()
                : new List<string>();

        /// <summary>
        /// Step 213: the world of biomes: a 4 × 4 map painted from the evolving biomes, two squares of each Paradise, the hardening
        /// biomes and Shifting on the rest. Life starts in the Paradises.
        /// </summary>
        public static RegionMap BiomesWorld()
        {
            var r = new RegionMap(4, EvolvingBiomes.ParadiseWater);
            string[] cells =
            {
                EvolvingBiomes.ParadiseWater, EvolvingBiomes.ParadiseWater, EvolvingBiomes.Heat, EvolvingBiomes.Heat,
                EvolvingBiomes.ParadiseDry, EvolvingBiomes.ParadiseDry, EvolvingBiomes.Cold, EvolvingBiomes.Cold,
                EvolvingBiomes.Barren, EvolvingBiomes.Barren, EvolvingBiomes.Depths, EvolvingBiomes.Depths,
                EvolvingBiomes.Crags, EvolvingBiomes.Salt, EvolvingBiomes.Shifting, EvolvingBiomes.Shifting,
            };
            for (int i = 0; i < cells.Length; i++) r.Paint(i % 4, i / 4, cells[i]);
            return r;
        }
    }
}
