using System.Collections.Generic;
using UnityEngine;

namespace Evolution.Creatures
{
    public enum FxKind { Fight, Death, Birth }

    /// <summary>Something worth showing or hearing (roadmap steps 123-125): a fight, a death, a birth.</summary>
    public struct FxEvent
    {
        public int serial;
        public FxKind kind;
        public Vector2 pos;
        public float heading, day;
        public int id;
        public CreatureForm form;
        /// <summary>Fight: seconds the fight lasted. Birth: litter size.</summary>
        public float amount;
        /// <summary>Death: the cause ("Killed (…)", "Starved", "OldAge"…).</summary>
        public string cause;
    }

    /// <summary>
    /// The last few thousand visual events, numbered, for the views and sounds to pick up (each reader remembers the last
    /// serial it saw). Pure bookkeeping: it uses no random numbers and never feeds back into the simulation.
    /// </summary>
    public class FxLog
    {
        public const int Cap = 4096;
        readonly List<FxEvent> _events = new List<FxEvent>();
        int _serial;

        public int Count => _events.Count;
        public int LastSerial => _serial;
        public IReadOnlyList<FxEvent> All => _events;

        public void Add(FxKind kind, Creature c, float day, float amount = 0f, string cause = null)
        {
            if (_events.Count >= Cap) _events.RemoveRange(0, Cap / 2);
            _events.Add(new FxEvent { serial = ++_serial, kind = kind, pos = c.pos, heading = c.heading, day = day, id = c.id, form = c.form, amount = amount, cause = cause });
        }

        /// <summary>Calls <paramref name="each"/> for every event after <paramref name="since"/>; returns the newest serial.</summary>
        public int Since(int since, System.Action<FxEvent> each)
        {
            int i = _events.Count;
            while (i > 0 && _events[i - 1].serial > since) i--;
            for (; i < _events.Count; i++) each(_events[i]);
            return _serial;
        }

        public void Clear() => _events.Clear();
    }
}
