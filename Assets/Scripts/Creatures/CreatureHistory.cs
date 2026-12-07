using System.Collections.Generic;
using Evolution.Sim;

namespace Evolution.Creatures
{
    /// <summary>Things that happen in a creature's life, for its history in the inspector (roadmap step 112).</summary>
    public enum LifeEvent { Born, Arrived, Placed, Mated, GaveBirth, Fought, WonFight, StoodGround, Fled, Hunted, ChasedOff, GaveWay, Wounded, Died, Swallowed, PassedThrough }

    /// <summary>One line of a creature's history. Repeats of the same event with the same other creature are merged (count).</summary>
    public struct LifeEntry
    {
        public float day;
        public LifeEvent what;
        public int otherId;
        public CreatureForm otherForm;
        public int count;
        public float value;
        public string note;
    }

    /// <summary>
    /// A short, capped diary per creature. Pure bookkeeping: it never feeds back into the simulation, so recording it
    /// doesn't change any result.
    /// </summary>
    public static class CreatureHistory
    {
        /// <summary>Entries kept per creature (oldest dropped first; birth is always kept).</summary>
        public const int Cap = 40;

        public static void Add(Creature c, LifeEvent what, float day, Creature other = null, float value = 0f, string note = null)
        {
            if (c == null) return;
            var h = c.history ??= new List<LifeEntry>(4);
            int otherId = other?.id ?? -1;
            if (h.Count > 0)
            {
                var last = h[h.Count - 1];
                if (last.what == what && last.otherId == otherId && note == null && what != LifeEvent.GaveBirth)
                {
                    last.count++;
                    last.value += value;
                    h[h.Count - 1] = last;
                    return;
                }
            }
            if (h.Count >= Cap) h.RemoveAt(h.Count > 1 && h[0].what == LifeEvent.Born ? 1 : 0);
            h.Add(new LifeEntry { day = day, what = what, otherId = otherId, otherForm = other?.form, count = 1, value = value, note = note });
        }

        /// <summary>"Year 12.3: fled from #45 (C7) ×3".</summary>
        public static string Describe(LifeEntry e)
        {
            string who = e.otherId >= 0 ? $"#{e.otherId}{(e.otherForm != null ? $" ({e.otherForm.name})" : "")}" : "";
            string what = e.what switch
            {
                LifeEvent.Born => e.otherId >= 0 ? $"born to {who}" : "born",
                LifeEvent.Arrived => "arrived from outside the map",
                LifeEvent.Placed => "placed in the world by the player",
                LifeEvent.Mated => $"mated with {who}",   // (before Phase 16: reproduction is asexual now)
                LifeEvent.GaveBirth => $"gave birth to {e.value:0} {(e.value == 1 ? "baby" : "babies")}",
                LifeEvent.Fought => $"fought {who}",
                LifeEvent.WonFight => $"won a fight against {who}",
                LifeEvent.StoodGround => $"stood its ground against {who}",
                LifeEvent.Fled => $"fled from {who}",
                LifeEvent.Hunted => $"hunted {who}",
                LifeEvent.ChasedOff => $"chased {who} off a tree",
                LifeEvent.GaveWay => $"gave way to {who} at a tree",
                LifeEvent.Wounded => $"was wounded{(string.IsNullOrEmpty(e.note) ? "" : ": " + e.note)}",
                LifeEvent.Died => $"died: {e.note}",
                LifeEvent.Swallowed => $"swallowed {who} whole",
                LifeEvent.PassedThrough => "came out alive after being swallowed",
                _ => e.what.ToString(),
            };
            return $"Year {e.day / EvolutionSim.DaysPerYear:0.0}: {what}{(e.count > 1 ? $" ×{e.count}" : "")}";
        }
    }
}
