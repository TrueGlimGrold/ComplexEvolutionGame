using System.Collections.Generic;
using UnityEngine;

namespace Evolution.Creatures
{
    /// <summary>
    /// Phase 22, biome tiles: bodies coming in from another biome's tile, as immigrants (a young copy of a body there) or as
    /// visitors (the body itself, for a while). A body that leaves is taken out without dying: no carcass, no death counted.
    /// </summary>
    public partial class CreaturePopulation
    {
        /// <summary>The cause given to a body that left for another tile (it is taken out of this one, not killed).</summary>
        public const string LeftCause = "Left";

        readonly Dictionary<CreatureForm, CreatureForm> _imported = new Dictionary<CreatureForm, CreatureForm>();
        public int immigrants, visitorsIn, visitorsOut;

        /// <summary>
        /// This tile's copy of a form from another tile: the same body, brain and measured abilities (its trials are not run
        /// again), registered here as a form of its own. The same source form always gives the same copy while it lives.
        /// </summary>
        public CreatureForm ImportForm(CreatureForm src)
        {
            if (_imported.TryGetValue(src, out var f) && forms.Contains(f)) return f;
            if (_imported.TryGetValue(src, out f)) { forms.Add(f); return f; }
            if (_formByGenes.TryGetValue(GenesOf(src).Hash(), out var same) && same != null && forms.Contains(same)) { _imported[src] = same; return same; }   // (the same body: one form here)
            f = CreatureForm.FromGraph(src.graph, src.brain);
            f.id = _nextFormId++;
            f.name = "C" + f.id;
            f.bornYear = _sim.Years;
            f.mutation = "came from another biome";
            f.ability = src.ability; f.attacks = src.attacks; f.senses = src.senses;
            forms.Add(f);
            AssignSpecies(f, null, true);
            _imported[src] = f;
            return f;
        }

        /// <summary>Step 207g: this tile already has living bodies of (its copy of) this form, so another one arriving changes nothing new.</summary>
        public bool HasLiving(CreatureForm src) => (_imported.TryGetValue(src, out var f) && f.alive > 0) || (src.alive > 0 && forms.Contains(src));

        /// <summary>A spot where a body of this form can live, tried at random over the tile; false if none was found.</summary>
        bool SpotFor(CreatureForm f, out Vector2 pos)
        {
            var w = _sim.world;
            float half = w.extent * 0.5f;
            for (int t = 0; t < 30; t++)
            {
                pos = w.Wrap(new Vector2(Rand(-half, half), Rand(-half, half)));
                if (CanLiveAt(f, w.CellOf(pos))) return true;
            }
            pos = default;
            return false;
        }

        /// <summary>
        /// An immigrant: a young copy of a body from another tile arrives (a seed blown in, a young body wandering in), if there is
        /// room and somewhere it can live. Returns it, or null.
        /// </summary>
        public Creature Immigrate(Creature from, bool gone = false)
        {
            if (from == null || (from.dead && !gone) || Full) return null;
            var f = ImportForm(from.form);
            if (!SpotFor(f, out var pos)) return null;
            float birth = _sim.settings.creatureLifeStages ? CreatureBody.BirthSize : 1f;
            var c = Spawn(pos, f.body.cost * 2f * birth, f, _sim.settings.creatureNutrition ? 0.75f : 1f);
            c.growth = birth; c.age = 0f;   // (an immigrant arrives as a young one)
            CreatureHistory.Add(c, LifeEvent.Arrived, _sim.Day);
            immigrants++;
            return c;
        }

        /// <summary>
        /// An immigrant (step 206). A full tile takes it as a birth waiting for room, like its own: when a place frees up the fair pick
        /// lets in a body unlike those around its spot first, so a kind the tile lacks can still get in. Returns whether it came or waits.
        /// </summary>
        public bool ImmigrateOrWait(Creature from, bool gone = false)
        {
            if (Immigrate(from, gone) != null) return true;
            var s = _sim.settings;
            if (from == null || (from.dead && !gone) || !Full || s.birthWaitingList <= 0) return false;
            var f = ImportForm(from.form);
            if (!SpotFor(f, out var pos)) return false;
            float birth = s.creatureLifeStages ? CreatureBody.BirthSize : 1f;
            var b = new WaitingBirth { parentForm = f, pos = pos, motherId = -1, energy = f.body.cost * 2f * birth, fill = s.creatureNutrition ? 0.75f : 1f,
                                       growth = birth, heading = Rand(0f, 360f), day = _sim.Day };
            if (waiting.Count < s.birthWaitingList) waiting.Add(b);
            else { int k = _rng.Next(waiting.Count); LoseBirth(waiting[k]); waiting[k] = b; }
            return true;
        }

        /// <summary>A visitor: the body itself moves here from another tile, as it is (size, energy, stores, wounds, age). Returns its new self, or null.</summary>
        public Creature Visit(Creature from, bool gone = false)
        {
            if (from == null || (from.dead && !gone) || Full) return null;
            var f = ImportForm(from.form);
            if (!SpotFor(f, out var pos)) return null;
            var c = Spawn(pos, from.energy, f);
            if (from.stores != null) System.Array.Copy(from.stores, c.stores, Mathf.Min(from.stores.Length, c.stores.Length));
            c.wounds = from.wounds != null ? (float[])from.wounds.Clone() : null;
            c.growth = from.growth; c.age = from.age; c.health = from.health; c.children = from.children;
            CreatureHistory.Add(c, LifeEvent.Arrived, _sim.Day);
            visitorsIn++;
            return c;
        }

        /// <summary>Takes a body out of this tile without killing it (it left for another tile).</summary>
        public void Leave(Creature c)
        {
            if (c == null || c.dead) return;
            c.dead = true;
            c.deathCause = LeftCause;
            visitorsOut++;
        }
    }
}
