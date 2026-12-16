using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>Simulating ahead (started from the command line; the buttons were removed, designer 2026-12-16): its progress and a stop button.</summary>
    public partial class EvolutionHUD
    {

        void AheadControls()
        {
            if (_run.SimulatingAhead)
            {
                var r = GUILayoutUtility.GetRect(300f, 16f, GUILayout.ExpandWidth(true));
                GUI.Box(r, GUIContent.none);
                var old = GUI.color;
                GUI.color = new Color(0.45f, 0.8f, 1f);
                GUI.DrawTexture(new Rect(r.x + 1, r.y + 1, (r.width - 2) * _run.AheadProgress, r.height - 2), Texture2D.whiteTexture);
                GUI.color = old;
                GUI.Label(r, $"  Simulating to year {_run.AheadTarget:0}: now {_run.Sim.Years:0.0}", _small);
                if (GUILayout.Button("Stop here", _button)) _run.StopSimulatingAhead();
                return;
            }
        }
    }
}
