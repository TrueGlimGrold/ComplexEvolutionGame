using Evolution.Creatures;
using Evolution.Sim;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Evolution.BodyEditing
{
    /// <summary>Designer tool 3: the banner shown while editing a creature from a running world.</summary>
    public partial class BodyEditor
    {
        void BranchBanner(Rect r)
        {
            var e = BranchEdit.Pending;
            if (e == null || e.done) return;
            Area(r);
            if (e.auto && Event.current.type == EventType.Repaint && Time.timeSinceLevelLoad > 2f)
            {
                foreach (var s in _s.body.sections) { s.a *= 1.2f; s.b *= 1.2f; }   // an edit, as a designer would make
                Finish(true);
                return;
            }
            GUILayout.BeginArea(new Rect(r.x + 8, r.y + 4, r.width - 16, r.height - 8));
            if (e.watch)
            {
                // Step 242: the ability viewer: its trials, watched as they run; nothing goes back to the world.
                GUILayout.BeginHorizontal();
                GUILayout.Label($"<b>Watching {e.formName}'s trials.</b> Pick a trial on the right; Train more runs another round.", _rich);
                if (GUILayout.Button("Back to the world", GUILayout.Width(160))) Finish(false);
                GUILayout.EndHorizontal();
                GUILayout.EndArea();
                return;
            }
            GUILayout.Label($"<b>Editing {e.formName} from your world.</b> Release puts the edited body back where it was, as a new branch of its family.", _rich);
            GUILayout.BeginHorizontal();
            GUILayout.Label($"Release {e.count}", GUILayout.Width(80));
            if (GUILayout.Button("−", GUILayout.Width(24))) e.count = Mathf.Max(1, e.count - 1);
            if (GUILayout.Button("+", GUILayout.Width(24))) e.count = Mathf.Min(30, e.count + 1);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Back without changes", GUILayout.Width(160))) Finish(false);
            if (GUILayout.Button("Release as a new branch", GUILayout.Width(180))) Finish(true);
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        void Finish(bool release)
        {
            var e = BranchEdit.Pending;
            if (release)
            {
                // Only a body that makes a creature can be released.
                try { CreatureForm.FromGraph(_s.body.Clone()); }
                catch (System.Exception ex) { Say("This body can't live yet: " + ex.Message); return; }
                e.body = _s.body.Clone();
            }
            e.release = release;
            e.done = true;
            SceneManager.LoadScene(BranchEdit.GameScene);
        }
    }
}
