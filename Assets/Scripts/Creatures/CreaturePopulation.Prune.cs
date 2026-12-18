using System.Collections.Generic;

namespace Evolution.Creatures
{
    public partial class CreaturePopulation
    {
        /// <summary>Forms forgotten so far (for the tests and the log).</summary>
        public int formsForgotten;

        /// <summary>
        /// Designer 2026-12-17: a piece of the ladder forgets the forms it no longer needs: every form with no body here (living, waiting
        /// to be born, a seed or a carcass), that no species is typed by, and that is no ancestor of one of those. A piece took in the
        /// forms of every bigger body that stood in on it, and kept them all; this keeps what it holds to what lives on it and its line.
        /// Returns how many were forgotten.
        /// </summary>
        public int PruneForms()
        {
            var keep = new HashSet<CreatureForm>();
            void Keep(CreatureForm f) { if (f != null) keep.Add(f); }
            Keep(founder); Keep(rootedFounder);
            foreach (var c in creatures) { Keep(c.form); Keep(c.standInOf); }
            foreach (var b in waiting) Keep(b.parentForm);
            foreach (var b in dormantSeeds) Keep(b.parentForm);
            foreach (var s in species) Keep(s.type);
            foreach (var k in _sim.carcasses) Keep(k.form);
            foreach (var f in standInGain.Keys) Keep(f);
            foreach (var f in standInLost.Keys) Keep(f);
            foreach (var f in copyKgEaten.Keys) Keep(f);
            foreach (var f in copyKilled.Keys) Keep(f);
            // Their lines back to the founders.
            var todo = new Stack<CreatureForm>(keep);
            while (todo.Count > 0)
            {
                var f = todo.Pop();
                if (f.parent != null && keep.Add(f.parent)) todo.Push(f.parent);
                if (f.parent2 != null && keep.Add(f.parent2)) todo.Push(f.parent2);
            }
            int before = forms.Count;
            forms.RemoveAll(f => !keep.Contains(f));
            int gone = before - forms.Count;
            if (gone == 0) return 0;
            Forget(_mirror, keep); Forget(_imported, keep);
            foreach (var f in new List<CreatureForm>(_speciesOf.Keys)) if (!keep.Contains(f)) _speciesOf.Remove(f);
            foreach (var f in new List<CreatureForm>(_genes.Keys)) if (!keep.Contains(f)) _genes.Remove(f);
            foreach (var f in new List<CreatureForm>(_signature.Keys)) if (!keep.Contains(f)) _signature.Remove(f);
            foreach (var kv in new List<KeyValuePair<ulong, CreatureForm>>(_formByGenes)) if (!keep.Contains(kv.Value)) _formByGenes.Remove(kv.Key);
            _distance.Clear();
            formsForgotten += gone;
            return gone;
        }

        /// <summary>Drops the entries pointing at a form here that is forgotten (and those whose own form is forgotten).</summary>
        static void Forget(Dictionary<CreatureForm, CreatureForm> d, HashSet<CreatureForm> keep)
        {
            var drop = new List<CreatureForm>();
            foreach (var kv in d) if (!keep.Contains(kv.Value) && !keep.Contains(kv.Key)) drop.Add(kv.Key);
            foreach (var k in drop) d.Remove(k);
        }
    }
}
