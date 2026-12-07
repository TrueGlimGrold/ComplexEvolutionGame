using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>Designer tool 3: simulate the whole game ahead by a number of years (nothing drawn meanwhile), then pause.</summary>
    public partial class EvolutionHUD
    {
        static readonly int[] AheadYears = { 10, 50, 100, 500 };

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
            GUILayout.BeginHorizontal();
            GUILayout.Label("Simulate ahead", _small, GUILayout.Width(92));
            GUI.enabled = _run.MaxAllowed;
            foreach (int y in AheadYears)
                if (GUILayout.Button($"{y} y", _button, GUILayout.Width(48))) _run.SimulateAhead(y);
            GUI.enabled = true;
            GUILayout.EndHorizontal();
        }
    }
}
