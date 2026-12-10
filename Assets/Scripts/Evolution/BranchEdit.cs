using Evolution.Body;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// Designer tool 3: editing a creature of a running world in the Body Editor. The game saves itself and opens the Body
    /// Editor on a copy of the creature's body; "Release" goes back, reloads the world and releases the edited body where
    /// the creature was, as a new branch of its family. This request lives across the scene change.
    /// </summary>
    public class BranchEdit
    {
        public const string SaveName = "_branch edit";
        public const string GameScene = "EvolutionScene", EditorScene = "BodyEditorScene";

        /// <summary>The edit in progress (null when none).</summary>
        public static BranchEdit Pending;

        public int formId;
        public string formName;
        public Vector2 pos;
        public BodyGraph body;        // the copy being edited
        public int count = 3;         // how many to release
        public bool done;             // the editor finished (released or cancelled)
        public bool release;          // true: release the edited body; false: back without changes
        public bool watch;            // step 242: only to watch its trials (the ability viewer): nothing is released
        public bool auto;             // the build test (-branchtest): the Body Editor stretches the body and releases it by itself
    }
}
