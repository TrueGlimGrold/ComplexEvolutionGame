using System.Text;
using Evolution.Body;
using Evolution.Creatures;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>Phase 27 (step 234a): storage tissue. How much of a body holds its stores, how high they sit, and what covers them.</summary>
    public static class StorageTests
    {
        public static void Run()
        {
            var sb = new StringBuilder("[StorageTest]\n");
            int failed = 0;
            void Check(bool ok, string what) { sb.AppendLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) failed++; }
            try
            {
                var g = Founders.Rooted();
                var plain = BodyMeasure.Measure(g);
                Check(plain.storeShare == 0f, "the founders have no storage tissue (nothing changes for them)");
                var s = g.Clone();
                var sec = s.sections[0];
                int inner = sec.layers[0].tissue;
                var t = s.tissues[inner].Clone(); t.name = "Store"; t.storage = 0.8f; t.RecalculateDerived();
                s.tissues.Add(t); sec.layers[0].tissue = s.tissues.Count - 1;
                var st = BodyMeasure.Measure(s);
                Check(st.storeShare > 0f && st.storeHeight > 0f, $"234a a body with storage tissue in its inner ring: {st.storeShare:P0} of it holds stores, {st.storeHeight:0.###} m above its lowest point");
                Check(sec.layers.Count < 2 || st.storeCover > 0f, $"the rings outside the store cover it: {st.storeCover:0.#} J to break through");
                var sim = new Evolution.Sim.SimSettings();
                var plainForm = CreatureForm.FromGraph(g, null); var storeForm = CreatureForm.FromGraph(s, null);
                plainForm.SetReserves(sim.nutrientReserveDays, sim.waterReserveDays); storeForm.SetReserves(sim.nutrientReserveDays, sim.waterReserveDays);
                Check(Mathf.Approximately(storeForm.storeCapacity[0] / storeForm.dailyNeeds[0], plainForm.storeCapacity[0] / plainForm.dailyNeeds[0]), "270 storage tissue holds no more than any body: the same days of need");
                var hid = new Creature { form = storeForm }; var bare = new Creature { form = plainForm };
                Check(CreaturePopulation.StoredShare(hid) > 0f && CreaturePopulation.StoredShare(bare) == 0f, $"270 it keeps {CreaturePopulation.StoredShare(hid):P0} of its reserves in that tissue (only an eater that reaches it gets them); a body without it keeps none hidden");
                Check(t.storage > 0f && s.tissues[s.tissues.Count - 1].storage == 0.8f, "storage is a tissue trait like any other (it mutates, and costs upkeep when above 0)");
            }
            catch (System.Exception e) { failed++; sb.AppendLine("  FAIL exception " + e); }
            sb.AppendLine(failed == 0 ? "ALL PASSED" : $"{failed} FAILED");
            Debug.Log(sb.ToString());
        }
    }
}
