using System.Collections.Generic;
using Evolution.Body;
using UnityEngine;

namespace Evolution.Creatures
{
    /// <summary>
    /// Designer tool 3: bodies from the Body Editor in a running world. A creature edited in the Body Editor comes back as a
    /// new branch of its family (a new species, split from the creature's own), released where the creature was. A body
    /// saved in the Body Editor and brought in starts a family of its own. Both live on their exact bodies.
    /// </summary>
    public partial class CreaturePopulation
    {
        /// <summary>Releases an edited copy of <paramref name="original"/> as a new branch of its family.</summary>
        public List<Creature> ReleaseBranch(CreatureForm original, BodyGraph edited, Vector2 pos, int count)
        {
            var form = CreatureForm.FromGraph(edited, original.brain?.Clone());
            form.parent = original;
            form.mutation = "edited in the Body Editor";
            form.gait = original.gait ?? founder.gait;
            form.ability = null;
            return Place(form, pos, count, false, true);
        }

        /// <summary>Brings a body from the Body Editor into the world: the first of a new family.</summary>
        public List<Creature> BringIn(BodyGraph body, string name, Vector2 pos, int count)
        {
            var form = CreatureForm.FromGraph(body);
            form.name = string.IsNullOrEmpty(name) ? null : name;
            form.mutation = "brought in from the Body Editor";
            form.gait = founder.gait;
            return Place(form, pos, count, false, true);
        }
    }
}
