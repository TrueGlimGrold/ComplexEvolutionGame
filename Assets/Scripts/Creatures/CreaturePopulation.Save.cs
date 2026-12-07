using System;
using System.Collections.Generic;
using System.IO;
using Evolution.Creatures.Trials;
using Evolution.Organism;
using Evolution.Sim;
using UnityEngine;

namespace Evolution.Creatures
{
    [Serializable]
    public class GaitSave
    {
        public GaitGenome genome;
        public float raceDistance, raceSeconds, cycleDistance, workPerMetre;
        public int segments, races, improvements;
        public float[] variantDistances;
        public Vector3[] pos;
        public Quaternion[] rot;

        public static GaitSave From(Gait g) => g == null ? null : new GaitSave
        {
            genome = g.genome, raceDistance = g.raceDistance, raceSeconds = g.raceSeconds, cycleDistance = g.cycleDistance,
            workPerMetre = g.workPerMetre, segments = g.segments, races = g.races, improvements = g.improvements,
            variantDistances = g.variantDistances, pos = g.pos, rot = g.rot,
        };

        public Gait ToGait() => new Gait
        {
            genome = genome, raceDistance = raceDistance, raceSeconds = raceSeconds, cycleDistance = cycleDistance,
            workPerMetre = workPerMetre, segments = segments, races = races, improvements = improvements,
            variantDistances = variantDistances ?? new float[0], pos = pos, rot = rot,
        };
    }

    [Serializable]
    public class FormSave
    {
        public int id, parentId = -1, totalBorn, parent2Id = -1, speciesId = -1;
        public string name, mutation, genome;
        /// <summary>Designer tool 3: the exact body (an EVO-B1 string with its brain), for forms that run on one.</summary>
        public string body;
        public float bornYear;
        public bool hasGait, gaitPending;
        public GaitSave gait;
        public List<string> gaitHistory = new List<string>();
        public float[] dietKg;
    }

    [Serializable]
    public class CreatureSave
    {
        public int id, formId, children, shortage = -1, mode;
        public Vector2 pos;
        public float heading, energy, health, age, gaitPhase, distance, eatenKg, shortageDays;
        public float[] stores;
        public float[] wounds;
        public float growth = 1f;
        public int motherId = -1;
        public float bornDay = float.NaN;
        /// <summary>Other lines it remembers (2026-12-07): the forms and how strongly. Older saves have none.</summary>
        public List<LineMemory> memories;
        /// <summary>Step 172: on a cave floor at caveY.</summary>
        public bool inCave;
        public float caveY;
    }

    [Serializable]
    public class SpeciesSave
    {
        public int id, typeFormId, parentId = -1, peak, forms, totalBorn;
        public string name;
        public float bornYear, extinctYear = -1f;
    }

    [Serializable]
    public class CreaturePopulationSave
    {
        public int founderId, nextId, nextFormId, born, starved, oldAge, malnourished, gaitImprovements, froze, overheated;
        public float meatKgEaten, waterKgDrunk, returnYear = -1f;
        public int arrivals;
        public bool arrived;
        public float treeKgEaten;
        public int[] malnutritionDeaths;
        public List<int> popHistory = new List<int>();
        public List<FormSave> forms = new List<FormSave>();
        public List<CreatureSave> creatures = new List<CreatureSave>();
        public List<SpeciesSave> species = new List<SpeciesSave>();
        public int nextSpeciesId = 1, speciations, extinctions, births, swallowed, passedThrough;
        public List<int> speciesHistory = new List<int>();
    }

    public partial class CreaturePopulation
    {
        /// <summary>Everything needed to rebuild this population; bases its genomes use are added to <paramref name="bases"/>.</summary>
        public CreaturePopulationSave ToSave(List<GenomeBaseSave> bases)
        {
            var d = new CreaturePopulationSave
            {
                founderId = founder.id, nextId = _nextId, nextFormId = _nextFormId, born = born, starved = starved, oldAge = oldAge,
                malnourished = malnourished, gaitImprovements = gaitImprovements, froze = froze, overheated = overheated, arrived = arrived, treeKgEaten = treeKgEaten, waterKgDrunk = waterKgDrunk, meatKgEaten = meatKgEaten, returnYear = returnYear, arrivals = arrivals,
                malnutritionDeaths = (int[])malnutritionDeaths.Clone(), popHistory = new List<int>(popHistory),
                nextSpeciesId = _nextSpeciesId, speciations = speciations, extinctions = extinctions, births = births, swallowed = swallowed, passedThrough = passedThrough,
                speciesHistory = new List<int>(speciesHistory),
            };
            var used = new HashSet<int>();
            foreach (var f in forms)
            {
                used.Add(f.genome.baseSeed);
                // Walks are kept for forms that can still be seen (alive, or the founder); extinct ones only keep their genome.
                bool keepGait = f.gait != null && (f.alive > 0 || f == founder);
                d.forms.Add(new FormSave
                {
                    id = f.id, parentId = f.parent?.id ?? -1, parent2Id = f.parent2?.id ?? -1, speciesId = SpeciesOf(f)?.id ?? -1,
                    totalBorn = f.totalBorn, name = f.name, mutation = f.mutation,
                    body = f.Exact ? Evolution.Body.BodyGenome.Of(f.graph, CreatureGenome.Flatten(f)).ExportExact(f.name) : null,
                    genome = f.genome.ToString(), bornYear = f.bornYear, hasGait = keepGait, gaitPending = f.gaitPending && f.alive > 0,
                    gait = keepGait ? GaitSave.From(f.gait) : null, gaitHistory = new List<string>(f.gaitHistory), dietKg = (float[])f.dietKg.Clone(),
                });
            }
            foreach (var c in creatures)
                d.creatures.Add(new CreatureSave
                {
                    id = c.id, formId = c.form.id, children = c.children, shortage = c.shortage, mode = (int)c.activity, pos = c.pos,
                    heading = c.heading, energy = c.energy, health = c.health, age = c.age, gaitPhase = c.gaitPhase, distance = c.distance,
                    eatenKg = c.eatenKg, shortageDays = c.shortageDays, stores = c.stores != null ? (float[])c.stores.Clone() : null,
                    wounds = c.wounds != null ? (float[])c.wounds.Clone() : null, growth = c.growth,
                    motherId = c.motherId, bornDay = c.bornDay, inCave = InCave(c), caveY = InCave(c) ? c.caveY : 0f,
                    memories = c.memories != null && c.memories.Count > 0 ? new List<LineMemory>(c.memories) : null,
                });
            foreach (var s in species)
                d.species.Add(new SpeciesSave
                {
                    id = s.id, name = s.name, typeFormId = s.type.id, parentId = s.parent?.id ?? -1, peak = s.peak, forms = s.forms,
                    totalBorn = s.totalBorn, bornYear = s.bornYear, extinctYear = s.extinctYear,
                });
            foreach (int id in used)
                if (id != 0 && !bases.Exists(b => b.kind == "creature" && b.id == id))
                {
                    var b = CreatureGenome.Base(id);
                    bases.Add(PopulationFile.BaseSave("creature", id, b.genes, new[] { b.gutName, b.muscleName, b.skinName }));
                }
            return d;
        }

        /// <summary>Rebuilds a saved population: every form from its genome, every creature from its saved state.</summary>
        public CreaturePopulation(EvolutionSim sim, CreaturePopulationSave d, int seed)
        {
            _sim = sim;
            _rng = new System.Random(seed ^ 0x5eed);
            _attackSeed = seed ^ 0x47ac;
            var byId = new Dictionary<int, CreatureForm>();
            foreach (var fs in d.forms)
            {
                CreatureForm f;
                if (!string.IsNullOrEmpty(fs.body))
                {
                    if (!Evolution.Body.BodyGenome.TryImport(fs.body, out var bg, out string err)) throw new InvalidDataException($"Bad body for creature form {fs.name}: {err}");
                    var bgenes = bg.Brain();
                    f = CreatureForm.FromGraph(bg.ToGraph(), bgenes != null ? CreatureGenome.GetBrain(bgenes) : null);
                }
                else
                {
                    if (!CreatureGenome.TryParse(fs.genome, out var g)) throw new InvalidDataException($"Bad genome for creature form {fs.name}.");
                    f = g.ToForm();
                }
                f.id = fs.id; f.name = fs.name; f.mutation = fs.mutation ?? ""; f.bornYear = fs.bornYear; f.totalBorn = fs.totalBorn;
                if (fs.parentId >= 0 && byId.TryGetValue(fs.parentId, out var parent)) f.parent = parent;
                if (fs.hasGait && fs.gait != null) f.gait = fs.gait.ToGait();
                if (fs.gaitHistory != null) f.gaitHistory.AddRange(fs.gaitHistory);
                if (fs.dietKg != null) { if (fs.dietKg.Length == 4) { f.dietKg[0] = fs.dietKg[0]; f.dietKg[1] = fs.dietKg[1]; f.dietKg[2] = fs.dietKg[3]; } else Array.Copy(fs.dietKg, f.dietKg, Mathf.Min(fs.dietKg.Length, f.dietKg.Length)); }   // saves before step 175 had a fruit entry
                forms.Add(f);
                byId[f.id] = f;
            }
            founder = byId.TryGetValue(d.founderId, out var fo) ? fo : forms[0];
            _nextId = d.nextId; _nextFormId = d.nextFormId;
            born = d.born; starved = d.starved; oldAge = d.oldAge; malnourished = d.malnourished; gaitImprovements = d.gaitImprovements;
            arrived = d.arrived; treeKgEaten = d.treeKgEaten; froze = d.froze; overheated = d.overheated; waterKgDrunk = d.waterKgDrunk; meatKgEaten = d.meatKgEaten; returnYear = d.returnYear; arrivals = d.arrivals;
            if (d.malnutritionDeaths != null) Array.Copy(d.malnutritionDeaths, malnutritionDeaths, Mathf.Min(d.malnutritionDeaths.Length, malnutritionDeaths.Length));
            popHistory.AddRange(d.popHistory);

            foreach (var cs in d.creatures)
            {
                if (!byId.TryGetValue(cs.formId, out var f)) continue;
                EnsureReserves(f);
                var c = new Creature
                {
                    id = cs.id, form = f, pos = cs.pos, heading = cs.heading, energy = cs.energy, health = cs.health, age = cs.age,
                    gaitPhase = cs.gaitPhase, distance = cs.distance, eatenKg = cs.eatenKg, children = cs.children,
                    shortage = cs.shortage, shortageDays = cs.shortageDays, activity = (CreatureActivity)Mathf.Clamp(cs.mode, 0, CreatureBrain.Outputs - 1), state = CreatureState.Idle,
                    stores = new float[CreatureNutrition.Count],
                };
                if (cs.stores != null) Array.Copy(cs.stores, c.stores, Mathf.Min(cs.stores.Length, c.stores.Length));
                if (cs.wounds != null && cs.wounds.Length == f.damage.parts.Length && Wounds.Any(cs.wounds)) { c.wounds = (float[])cs.wounds.Clone(); AfterWounds(c); }
                c.growth = Mathf.Clamp(cs.growth, 0.01f, 1f);
                c.motherId = cs.motherId;
                if (cs.memories != null && cs.memories.Count > 0) c.memories = new List<LineMemory>(cs.memories);
                if (cs.inCave) c.caveY = cs.caveY;
                c.bornDay = float.IsNaN(cs.bornDay) ? sim.Day - cs.age : cs.bornDay;
                creatures.Add(c);
                f.alive++;
            }

            // Species: as saved, or (older saves) worked out again from the genomes, oldest form first.
            births = d.births; swallowed = d.swallowed; passedThrough = d.passedThrough; speciations = d.speciations; extinctions = d.extinctions;
            if (d.speciesHistory != null) speciesHistory.AddRange(d.speciesHistory);
            foreach (var fs in d.forms)
                if (fs.parent2Id >= 0 && byId.TryGetValue(fs.parent2Id, out var p2)) byId[fs.id].parent2 = p2;
            if (d.species != null && d.species.Count > 0)
            {
                var spById = new Dictionary<int, Species>();
                foreach (var ss in d.species)
                {
                    if (!byId.TryGetValue(ss.typeFormId, out var type)) continue;
                    var s = new Species { id = ss.id, name = ss.name, type = type, bornYear = ss.bornYear, extinctYear = ss.extinctYear, peak = ss.peak, totalBorn = ss.totalBorn };
                    species.Add(s);
                    spById[s.id] = s;
                }
                foreach (var ss in d.species)
                    if (spById.TryGetValue(ss.id, out var s) && ss.parentId >= 0 && spById.TryGetValue(ss.parentId, out var ps)) s.parent = ps;
                _nextSpeciesId = Mathf.Max(d.nextSpeciesId, species.Count + 1);
                foreach (var fs in d.forms)
                {
                    var f = byId[fs.id];
                    if (fs.speciesId >= 0 && spById.TryGetValue(fs.speciesId, out var s)) Join(f, s);
                    else AssignSpecies(f, f.parent2);
                    if (f.alive > 0 || f == founder) _formByGenes[GenesOf(f).Hash()] = f;
                }
            }
            else
                foreach (var f in forms) AssignSpecies(f, f.parent2);
            foreach (var s in species) s.alive = 0;
            foreach (var c in creatures) { var s = SpeciesOf(c.form); if (s != null) s.alive++; }

            // Walks: identical bodies share results again, and anything still missing races (founder now, others in the background).
            foreach (var f in forms)
                if (f.gait != null) trials.Store(GaitTrial.KindName, GaitTrial.BodyKey(f.body), new RaceResult { winner = f.gait, distances = f.gait.variantDistances });
            if (founder.gait == null && !founder.Exact)
                trials.RunNow(new GaitTrial(founder, GaitLab.FreshVariants(founder.GaitJoints, _rng), "founder", true, (res, cached) => Apply(founder, res, false, "founder")));
            // Attacks aren't saved: every living form gets its attack trial again (identical bodies share one result).
            foreach (var f in forms)
                if (f == founder || f.alive > 0) { QueueAttackTrial(f, f == founder); QueueAbilityCard(f, f == founder); }
            foreach (var fs in d.forms)
            {
                var f = byId[fs.id];
                if (f == founder || f.alive <= 0 || f.Exact || (f.gait != null && !fs.gaitPending)) continue;
                var form = f;
                form.gait ??= form.parent?.gait ?? founder.gait;
                form.gaitPending = true;
                trials.Enqueue(new GaitTrial(form, GaitLab.Challengers(form.gait?.genome, form.GaitJoints, _rng), "new body", true, (res, cached) =>
                {
                    form.gaitPending = false;
                    Apply(form, res, !cached, cached ? "same body as before" : "new body");
                }));
            }
        }
    }
}
