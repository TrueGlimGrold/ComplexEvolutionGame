using System.Collections.Generic;
using UnityEngine;

namespace Evolution.Creatures
{
    /// <summary>One line a creature remembers: a body form (and so every form descended from it), and how strongly.</summary>
    [System.Serializable]
    public struct LineMemory
    {
        public int form;
        public float strength;
    }

    /// <summary>
    /// Remembering other lines (2026-12-07). A creature hurt by another remembers the attacker's line: the attacker's body form
    /// and every form descended from it. Relatives of a creature that is killed remember the killer's line too, if they are
    /// near enough to see it. Children are born with their parent's memories, so a whole line "knows" another whole line.
    /// The brain sees how strongly a target's line is remembered (<see cref="CreatureBrain.Remembered"/>); the founder's
    /// weight on it is 0, so what a line does about a remembered line (avoid it, attack it, ignore it) is left to evolution.
    /// </summary>
    public partial class CreaturePopulation
    {
        /// <summary>Most lines one creature remembers (the weakest is forgotten for a stronger new one).</summary>
        public const int MaxMemories = 8;
        /// <summary>How much a memory grows when the creature is hurt, and when it sees a relative killed (1 = the most).</summary>
        public const float MemoryPerHurt = 0.5f, MemoryPerWitness = 0.3f;
        /// <summary>How many forms back a target's line is followed when checking whether it descends from a remembered form.</summary>
        public const int MemoryDepth = 64;

        readonly Dictionary<long, bool> _descends = new Dictionary<long, bool>();
        readonly List<int> _witnesses = new List<int>();
        /// <summary>Memories formed this run (for the tests and the logs).</summary>
        public int memoriesFormed;

        /// <summary>Makes <paramref name="who"/> remember the line of <paramref name="of"/> (more strongly if it already did).</summary>
        public void Remember(Creature who, CreatureForm of, float amount)
        {
            if (who == null || who.dead || of == null || amount <= 0f || Related(who.form, of)) return;   // its own kin aren't "another line"
            who.memories ??= new List<LineMemory>();
            var list = who.memories;
            for (int i = 0; i < list.Count; i++)
                if (list[i].form == of.id) { list[i] = new LineMemory { form = of.id, strength = Mathf.Min(1f, list[i].strength + amount) }; return; }
            var m = new LineMemory { form = of.id, strength = Mathf.Min(1f, amount) };
            memoriesFormed++;
            if (list.Count < MaxMemories) { list.Add(m); return; }
            int weakest = 0;
            for (int i = 1; i < list.Count; i++) if (list[i].strength < list[weakest].strength) weakest = i;
            if (list[weakest].strength < m.strength) list[weakest] = m;
        }

        /// <summary>Does <paramref name="f"/> descend from (or is it) the form with id <paramref name="ancestor"/>, within <see cref="MemoryDepth"/> forms?</summary>
        public bool Descends(CreatureForm f, int ancestor)
        {
            if (f == null) return false;
            if (f.id == ancestor) return true;
            long key = ((long)f.id << 32) | (uint)ancestor;
            bool yes;
            lock (_descends) if (_descends.TryGetValue(key, out yes)) return yes;   // (Phase 32: asked from every core)
            yes = false;
            int d = 0;
            for (var x = f.parent; x != null && d < MemoryDepth; x = x.parent, d++)
                if (x.id == ancestor) { yes = true; break; }
            lock (_descends)
            {
                if (_descends.Count > 200000) _descends.Clear();
                _descends[key] = yes;
            }
            return yes;
        }

        /// <summary>0..1: how strongly <paramref name="c"/> remembers the line <paramref name="target"/> belongs to.</summary>
        public float Remembered(Creature c, CreatureForm target)
        {
            var list = c.memories;
            if (list == null || target == null) return 0f;
            float best = 0f;
            for (int i = 0; i < list.Count; i++)
                if (list[i].strength > best && Descends(target, list[i].form)) best = list[i].strength;
            return best;
        }

        /// <summary>A creature was killed by another: the victim's relatives that can see the spot remember the killer's line.</summary>
        void WitnessKill(Creature victim, Creature killer)
        {
            if (victim == null || killer == null || killer.form == null) return;
            CreaturesNear(victim.pos, WitnessRange, _witnesses);
            foreach (int i in _witnesses)
            {
                if (i < 0 || i >= creatures.Count) continue;
                var w = creatures[i];
                if (w == victim || w == killer || w.dead) continue;
                float range = w.form.senses != null ? Mathf.Max(1f, w.form.senses.sightRange) : 10f;
                if ((w.pos - victim.pos).sqrMagnitude > range * range || !Related(w.form, victim.form)) continue;
                Remember(w, killer.form, MemoryPerWitness);
            }
        }

        /// <summary>Farthest a kill can be seen from, metres (each witness also needs it within its own sight range).</summary>
        const float WitnessRange = 40f;

        /// <summary>A newborn starts with its parent's memories.</summary>
        static void InheritMemories(Creature baby, Creature parent)
        {
            if (parent.memories == null || parent.memories.Count == 0) return;
            baby.memories = new List<LineMemory>(parent.memories);
        }

        /// <summary>A short line for the inspector: the lines it remembers, strongest first.</summary>
        public string DescribeMemories(Creature c)
        {
            if (c.memories == null || c.memories.Count == 0) return "Remembers no other lines.";
            var list = new List<LineMemory>(c.memories);
            list.Sort((a, b) => b.strength.CompareTo(a.strength));
            var parts = new List<string>();
            foreach (var m in list) parts.Add($"C{m.form} and its descendants ({m.strength * 100f:0}%)");
            return "Remembers: " + string.Join(", ", parts) + ".";
        }
    }
}
