using System;
using System.Collections.Generic;
using Evolution.Creatures;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// One chunk's own record in a save (roadmap step 164): its soil's nutrient pools, the trees rooted in it and the
    /// carcasses lying in it. Creatures roam from chunk to chunk, so they stay with their population (species, forms).
    /// </summary>
    [Serializable]
    public class ChunkSave
    {
        public int cx, cz;
        public float[] soil;
        public List<TreeSave> trees = new List<TreeSave>();
        public List<CarcassSave> carcasses = new List<CarcassSave>();
    }

    public partial class EvolutionSim
    {
        /// <summary>A chunk's record: its soil, its trees and its carcasses as they are now.</summary>
        public ChunkSave SaveChunk(int ch)
        {
            var k = world.Chunks[ch];
            var r = new ChunkSave { cx = k.cx, cz = k.cz, soil = world.SoilOf(ch) };
            foreach (var t in trees)
                if (!t.dead && world.ChunkOfCell[t.cell] == ch) r.trees.Add(TreeRecord(t));
            foreach (var m in carcasses)
                if (!m.gone && world.ChunkIndexClamped(m.pos) == ch) r.carcasses.Add(CarcassRecord(m));
            return r;
        }

        /// <summary>
        /// Loads one chunk back from its record, on its own: the trees and carcasses now in that chunk are replaced by the
        /// saved ones and its soil by the saved pools. The rest of the world is untouched. Trees whose variant no longer has a
        /// living body plan (it died out since) can't come back and are skipped. Returns the number of trees restored.
        /// </summary>
        public int LoadChunk(ChunkSave r)
        {
            int side = world.ChunkSide;
            if (r == null || r.cx < 0 || r.cz < 0 || r.cx >= side || r.cz >= side) return 0;
            int ch = r.cz * side + r.cx;
            // Out with what is there now.
            var touched = new HashSet<Variant>();
            for (int i = trees.Count - 1; i >= 0; i--)
            {
                var t = trees[i];
                if (t.dead || world.ChunkOfCell[t.cell] != ch) continue;
                t.dead = true;   // anything still aiming at it lets go
                world.occupant[t.cell] = -1;
                touched.Add(t.variant);
                t.variant.alive--;
                t.variant.line.alive--;
                trees.RemoveAt(i);
            }
            _treeVersion++;
            carcasses.RemoveAll(m => world.ChunkIndexClamped(m.pos) == ch);
            // In with the saved ones.
            world.SetSoil(ch, r.soil);
            var varById = new Dictionary<int, Variant>();
            foreach (var v in variants) varById[v.id] = v;
            int restored = 0;
            foreach (var ts in r.trees)
            {
                if (!varById.TryGetValue(ts.variantId, out var v) || v.dna == null) continue;
                if (world.ChunkIndexAt(ts.pos) != ch) continue;
                var t = RestoreTree(ts, v);
                if (t == null) continue;
                v.alive++;
                v.line.alive++;
                restored++;
            }
            if (creatures != null)
                foreach (var cs in r.carcasses)
                {
                    var form = creatures.forms.Find(x => x.id == cs.formId);
                    if (form != null) carcasses.Add(CarcassFrom(cs, form));
                }
            // A variant (or line) left with no trees anywhere is retired, as when its last tree dies.
            foreach (var v in touched)
            {
                if (v.alive == 0) v.Retire(day);
                if (v.line.alive == 0 && !v.line.Extinct) v.line.extinctDay = day;
            }
            FoodChanged();
            return restored;
        }

        static TreeSave TreeRecord(SimTree t) => new TreeSave
        {
            id = t.id, variantId = t.variant.id, stage = (int)t.stage, pos = t.pos, yaw = t.yaw, age = t.age, stageAge = t.stageAge,
            energy = t.energy, health = t.health, vigor = t.vigor,
        };

        static CarcassSave CarcassRecord(Carcass m) =>
            new CarcassSave { formId = m.form.id, pos = m.pos, kg = m.kg, startKg = m.startKg, age = m.age, soilKg = m.soilKg };

        Carcass CarcassFrom(CarcassSave cs, CreatureForm form) =>
            new Carcass { id = _nextFoodId++, pos = cs.pos, kg = cs.kg, startKg = cs.startKg, age = cs.age, form = form, soilKg = cs.soilKg };
    }
}
