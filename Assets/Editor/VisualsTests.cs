using System;
using System.Globalization;
using System.Linq;
using System.Text;
using Evolution.Creatures;
using Evolution.Sim;
using UnityEditor;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Phase 12 checks: ground colours (soil, grass, dry ground, snow), water and ice, seasonal leaves, skin colour as a gene
    /// and its camouflage, the visual event log, death animations. (Particles, sound and screenshots were removed on 2026-12-03.)
    /// Command line: -executeMethod Evolution.EditorTools.VisualsTests.Run
    /// </summary>
    public static class VisualsTests
    {
        internal static (EvolutionSim sim, TreeSceneSetup.Assets assets) World(int seed, int years, Action<SimSettings> configure = null)
        {
            var assets = TreeSceneSetup.EnsureAssets();
            foreach (var t in new[] { assets.gut, assets.muscle, assets.skin }) Organism.TissueLook.Register(t);
            var s = new SimSettings { creatureArrivalYear = 1f, creatureArrivalMinBodies = 0, initialCreatures = 30 };
            configure?.Invoke(s);
            var sim = new EvolutionSim(s, seed);
            sim.creatures = new CreaturePopulation(sim, OldBodies.Default(), seed);
            for (int d = 0; d < years * 360; d++) sim.Advance(1f);
            return (sim, assets);
        }

        static float Brightness(Color c) => (c.r + c.g + c.b) / 3f;

        public static void Run()
        {
            var sb = new StringBuilder("[VisualsTest]\n");
            int failures = 0;
            void Check(bool ok, string what) { if (!ok) failures++; sb.AppendLine((ok ? "  PASS " : "  FAIL ") + what); }

            var (sim, assets) = World(5, 8);
            var w = sim.world; var s = sim.settings; var pop = sim.creatures;
            int survivors = pop.creatures.Count;
            // The views need a few bodies to look at, not a thriving population: whether a small 8-year world keeps its creatures
            // depends on the seed (Phase 16 rules), so a few founders are let in again if they all died.
            if (survivors < 3) { for (int k = 0; k < 4; k++) { var c = pop.Introduce(pop.founder, w.CellCenter(Enumerable.Range(0, w.CellCount).Where(i => !w.openWater[i]).OrderBy(i => w.CellCenter(i).sqrMagnitude).Skip(k * 3).First())); } sim.Advance(1f); }
            Check(pop.arrived && pop.creatures.Count > 0, $"an 8-year world: {survivors} bodies (bodies to look at: {pop.creatures.Count})");

            // ---- 119/121: ground colours ----
            var soil = w.SoilColours;
            int land = -1, wettest = -1;
            for (int c = 0; c < w.CellCount; c++)
            {
                if (w.blocked[c] || w.openWater[c] || w.toxicity[c] > 0.05f) continue;
                if (land < 0 || Mathf.Abs(w.temperature[c] - 14f) < Mathf.Abs(w.temperature[land] - 14f)) land = c;
                if (wettest < 0 || w.water[c] > w.water[wettest]) wettest = c;
            }
            float summer = 180f + 0.5f, winter = 0.5f;
            var cs = GroundLook.Natural(w, s, soil[wettest], wettest, summer, out float snowSummer);
            Check(snowSummer == 0f && cs.g > cs.r && cs.g > cs.b, $"wet ground in summer is green ({Fmt(cs)})");
            s.temperatureOffset = -25f;
            var cw = GroundLook.Natural(w, s, soil[land], land, winter, out float snowCold);
            var tone = GroundLook.Tone(w, s, soil[land], land, winter);
            Check(snowCold > 0.9f && Brightness(tone) > 0.85f, $"25 C colder in midwinter the ground is under snow ({snowCold:0.00}, seen as {Fmt(tone)})");
            s.temperatureOffset = 15f;
            s.rainfallFactor = 0.15f; w.ApplyRain();
            var hot = GroundLook.Natural(w, s, soil[land], land, summer, out float snowHot);
            Check(snowHot == 0f && hot.g <= Mathf.Max(hot.r, hot.b) * 1.05f && hot.g / hot.r < cs.g / cs.r, $"hot and dry, the green goes: gold grass or bare soil ({Fmt(hot)} on soil {Fmt(soil[land])})");
            s.temperatureOffset = 0f; s.rainfallFactor = 1f; w.ApplyRain();
            var back = GroundLook.Natural(w, s, soil[wettest], wettest, summer, out _);
            Check(back == cs, "back to the normal climate, the same colour as before");
            Check(w.GroundTone(land, 12f) == w.GroundTone(land, 14.9f) && w.GroundTone(land, 12f) == GroundLook.Tone(w, s, soil[land], land, 10f),
                  $"the camouflage background is worked out once every {SimWorld.ToneDays:0} days, from the day alone");

            // ---- 120: water and ice ----
            var root = new GameObject("Visuals test root");
            var gv = new GroundViews(root.transform, sim);
            int water = 0; for (int c = 0; c < w.CellCount; c++) if (w.openWater[c]) water++;
            Check(gv.WaterCells == water && gv.Texture.width == w.size, $"the water mesh covers every open-water cell ({water})");
            Check(Shader.Find("Evolution/Ground") != null && Shader.Find("Evolution/Water") != null, "the ground and water shaders are there");
            gv.Paint(EvolutionSimulation.GroundView.Natural, s);
            Check(gv.FrozenCells == 0 || w.Temperature(0, sim.Day) < 0f, $"in a mild season the water is open ({gv.FrozenCells} frozen cells)");
            s.temperatureOffset = -30f;
            gv.Paint(EvolutionSimulation.GroundView.Natural, s);
            float snowPx = gv.Texture.GetPixel(land % w.size, land / w.size).a;
            Check(water == 0 || gv.FrozenCells == water, $"30 C colder, every pond and river freezes ({gv.FrozenCells} of {water})");
            Check(snowPx > 0.8f, $"and the snow is in the ground texture's alpha ({snowPx:0.00})");
            s.temperatureOffset = 0f;
            gv.Paint(EvolutionSimulation.GroundView.Soil, s);
            Check(gv.Texture.GetPixel(land % w.size, land / w.size).a == 0f, "the data views show no snow");
            gv.Clear();

            // ---- 122 / Phase 20: a body's colour comes from its outer tissue's properties (no colour genes) ----
            var form = pop.founder;
            Check(!Evolution.Body.BodyGenome.Of(form.graph).genes.Keys.Any(k => k.Contains("skin.hue") || k.Contains("skin.shade")), "there are no colour genes: its colour comes from its outer tissue");

            // Camouflage: the same pattern hides a coat like the ground better than a clashing one (its outer tissue's evolved hue and shade).
            var spot = pop.creatures[0].pos;
            int cell = w.CellOf(spot);
            var ground = w.GroundTone(cell, sim.Day);
            Color.RGBToHSV(ground, out float gh, out float gsat, out float gval);
            CreatureForm Coat(float hue, float shade) { var f = pop.founder.Copy(); var t = OldBodies.Skin(f); t.hue = hue; t.shade = shade; f.Rebuild(); return f; }
            var cm = pop.Place(Coat(gh, Mathf.InverseLerp(0.08f, 0.97f, gval)), spot, 1, true)[0];
            var cc = pop.Place(Coat(Mathf.Repeat(gh + 0.5f, 1f), gval > 0.5f ? 0.02f : 1f), spot, 1, true)[0];
            cm.pos = spot; cc.pos = spot;
            float hm = pop.Hidden(cm), hc = pop.Hidden(cc);
            Check(pop.SkinMatch(cm) > pop.SkinMatch(cc) && hm < hc,
                  $"a coat like the ground ({Fmt(cm.form.OuterColour)} on {Fmt(ground)}) is seen at ×{hm:0.00} the distance, a clashing one at ×{hc:0.00}");
            var near = Detection.Notices(pop.SensesOf(pop.founder), spot + new Vector2(0f, -20f), 0f, pop.founder.Length, cm.form.body, cm.form.Length, spot, hm);
            var far = Detection.Notices(pop.SensesOf(pop.founder), spot + new Vector2(0f, -20f), 0f, pop.founder.Length, cc.form.body, cc.form.Length, spot, hc);
            sb.AppendLine($"  (at 20 m a founder notices the matching coat by {near}, the clashing one by {far})");
            s.skinColour = false;
            Check(pop.Hidden(cm) == 1f && pop.Hidden(cc) == 1f, "with skin colour off, nothing blends in");
            s.skinColour = true;

            // ---- 123-125: the event log ----
            int births = pop.fx.All.Count(e => e.kind == FxKind.Birth), deaths = pop.fx.All.Count(e => e.kind == FxKind.Death), fights = pop.fx.All.Count(e => e.kind == FxKind.Fight);
            Check(births > 0 && deaths > 0 && pop.fx.Count <= FxLog.Cap, $"the event log has births ({births}), deaths ({deaths}) and fights ({fights}), at most {FxLog.Cap} kept");
            int last = pop.fx.LastSerial, got = 0;
            for (int d = 0; d < 60; d++) sim.Advance(1f);
            int now = pop.fx.Since(last, e => { if (e.serial > last) got++; });
            Check(now == pop.fx.LastSerial && got == now - last, $"readers pick up exactly the new events ({got} in 60 days)");

            // Death animation: a rigged creature that dies falls over for 2 s, then its rig goes back to the pool.
            var views = new CreatureViews(root.transform);
            views.Build(pop, null);
            var victim = pop.creatures.LastOrDefault(c => !c.form.rooted) ?? pop.creatures[pop.creatures.Count - 1];   // a moving body has a rig that falls over
            victim.dead = true; victim.deathCause = "Starved";
            pop.RemoveDead();
            views.Build(pop, null);
            int dying = views.DyingCount;
            Check(dying > 0, $"a creature that dies is shown falling over ({dying} at once; victim {(victim.form.rooted ? "rooted" : "moving")}{(victim.form.Exact ? ", exact" : "")}, {pop.creatures.Count(c => !c.form.rooted)} moving bodies alive of {pop.creatures.Count})");
            for (int f = 0; f < Mathf.CeilToInt(CreatureViews.DeathSeconds * 30f) + 2; f++) views.Build(pop, null);
            Check(views.DyingCount == 0, "after two seconds it has sunk away");
            var bite = CreatureViews.Bite(pop.founder);
            Check(bite == null || bite.source == AttackSource.Intake, "the founder eats with the plain eating pose (its attacks come from its ability card)");
            views.Clear();

            UnityEngine.Object.DestroyImmediate(root);

            sb.AppendLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
            if (failures == 0) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
        }

        static string Fmt(Color c) => $"rgb {c.r.ToString("0.00", CultureInfo.InvariantCulture)} {c.g.ToString("0.00", CultureInfo.InvariantCulture)} {c.b.ToString("0.00", CultureInfo.InvariantCulture)}";
    }
}
