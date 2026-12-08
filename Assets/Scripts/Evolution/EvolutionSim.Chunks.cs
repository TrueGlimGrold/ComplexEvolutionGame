using System;
using System.Collections.Generic;
using Evolution.Creatures;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// One chunk's own record in a save (roadmap step 164): its soil's nutrient pools and the carcasses lying in it. Bodies,
    /// rooted or not, stay with their population (species, forms). Saves from before Phase 19 also listed the trees rooted in
    /// each chunk; that list is ignored now.
    /// </summary>
    [Serializable]
    public class ChunkSave
    {
        public int cx, cz;
        public float[] soil;
        public List<CarcassSave> carcasses = new List<CarcassSave>();
    }

    public partial class EvolutionSim
    {
        /// <summary>A chunk's record: its soil and its carcasses as they are now.</summary>
        public ChunkSave SaveChunk(int ch)
        {
            var k = world.Chunks[ch];
            var r = new ChunkSave { cx = k.cx, cz = k.cz, soil = world.SoilOf(ch) };
            foreach (var m in carcasses)
                if (!m.gone && world.ChunkIndexClamped(m.pos) == ch) r.carcasses.Add(CarcassRecord(m));
            return r;
        }

        /// <summary>
        /// Loads one chunk back from its record, on its own: the carcasses now in that chunk are replaced by the saved ones and
        /// its soil by the saved pools. The rest of the world is untouched. Returns the number of carcasses restored.
        /// </summary>
        public int LoadChunk(ChunkSave r)
        {
            int side = world.ChunkSide;
            if (r == null || r.cx < 0 || r.cz < 0 || r.cx >= side || r.cz >= side) return 0;
            int ch = r.cz * side + r.cx;
            carcasses.RemoveAll(m => world.ChunkIndexClamped(m.pos) == ch);
            world.SetSoil(ch, r.soil);
            int restored = 0;
            if (creatures != null && r.carcasses != null)
                foreach (var cs in r.carcasses)
                {
                    var form = creatures.forms.Find(x => x.id == cs.formId);
                    if (form != null) { carcasses.Add(CarcassFrom(cs, form)); restored++; }
                }
            FoodChanged();
            return restored;
        }

        static CarcassSave CarcassRecord(Carcass m) =>
            new CarcassSave { formId = m.form.id, pos = m.pos, kg = m.kg, startKg = m.startKg, age = m.age, soilKg = m.soilKg };

        Carcass CarcassFrom(CarcassSave cs, CreatureForm form) =>
            new Carcass { id = _nextFoodId++, pos = cs.pos, kg = cs.kg, startKg = cs.startKg, age = cs.age, form = form, soilKg = cs.soilKg };
    }
}
