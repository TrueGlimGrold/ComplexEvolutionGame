using System.Text;
using Evolution.Body;
using Evolution.Body.Trials;
using Evolution.BodyEditing;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>How holding parts together changes the trials' speeds (tuning experiment).</summary>
    public static class SkeletonExperiment
    {
        public static void Run()
        {
            var sb = new StringBuilder("[SkeletonExperiment]\n");
            void Try(string label, bool on, float tol, float share, bool vel)
            {
                RigInstance.HoldOn = on; RigInstance.HoldTolerance = tol; RigInstance.HoldSizeShare = share; RigInstance.HoldVelocity = vel;
                foreach (var (name, g) in new[] { ("worm", BodyConvert.DefaultCreature()), ("four legs", BodyEditSession.FourLegs()), ("glider", BodyEditSession.Glider()) })
                {
                    RigInstance.WorstGapEver = 0f; RigInstance.GapsEver = 0;
                    var c = AbilityTrial.RunNow(g, out _);
                    sb.AppendLine($"  {label,-28} {name,-10} walk {c.walk:0.0000} run {c.run:0.0000} swim {c.swimSurface:0.0000} m/s; holds {RigInstance.GapsEver}, worst {RigInstance.WorstGapEver * 1000f:0} mm");
                }
            }
            Try("off (as before)", false, 0f, 0f, false);
            Try("position+velocity 0.5mm", true, 0.0005f, 0f, true);
            Try("position only 0.5mm", true, 0.0005f, 0f, false);
            Try("position only 5mm", true, 0.005f, 0f, false);
            Try("position+velocity 2%size", true, 0.002f, 0.02f, true);
            Try("position only 2%size", true, 0.002f, 0.02f, false);
            RigInstance.HoldOn = true; RigInstance.HoldTolerance = 0.002f; RigInstance.HoldSizeShare = 0.02f; RigInstance.HoldVelocity = true;
            Debug.Log(sb.ToString());
        }
    }
}
