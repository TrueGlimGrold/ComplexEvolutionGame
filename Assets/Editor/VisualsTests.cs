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
            foreach (var t in new[] { assets.roots, assets.bark, assets.leaves, assets.gut, assets.muscle, assets.skin }) Organism.TissueLook.Register(t);
            var s = new SimSettings { creatureArrivalYear = 1f, creatureArrivalMinTrees = 0, initialCreatures = 30 };
            configure?.Invoke(s);
            var sim = new EvolutionSim(s, new Evolution.Tree.TreeGenome(), assets.roots, assets.bark, assets.leaves, seed);
            sim.creatures = new CreaturePopulation(sim, CreatureForm.CreateDefault(), seed);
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
            Check(sim.trees.Count > 0 && pop.arrived && pop.creatures.Count > 0, $"an 8-year world: {sim.trees.Count} trees, {survivors} creatures (bodies to look at: {pop.creatures.Count})");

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

            // ---- 121: seasonal leaves ----
            var green = new Color(0.3f, 0.5f, 0.2f);
            var autumn = TreeViews.SeasonLeaf(green, 7, 280f, 10f, 0f);
            var summerLeaf = TreeViews.SeasonLeaf(green, 7, 180f, 10f, 0f);
            var tropics = TreeViews.SeasonLeaf(green, 7, 280f, 27f, 0f);
            var snowy = TreeViews.SeasonLeaf(green, 7, 10f, 0f, 1f);
            Check(autumn.r > autumn.g * 0.9f && summerLeaf == green, $"leaves turn in autumn in a cool place ({Fmt(autumn)}) and are plain green in summer");
            Check(tropics == green, "in the tropics they stay green");
            Check(Brightness(snowy) > 0.6f, $"snow whitens the crowns ({Fmt(snowy)})");

            // ---- 122: skin colour genes ----
            var form = pop.founder;
            var g = CreatureGenome.Flatten(form);
            Check(g.Has("plan.skin.hue") && g.Has("plan.skin.shade") && Mathf.Approximately(form.plan.skinHue, CreaturePlan.DefaultSkinHue),
                  $"the skin colour is two genes ({CreatureViewsName(form)})");
            var plan = form.plan.Clone();
            plan.skinHue = 0.4f; plan.skinShade = 0.8f; plan.camouflage = 1f;
            var src = form;
            var pale = CreatureForm.Create(plan, src.gut, src.muscle, src.skin, src.brain, false, src.bone, src.cartilage, src.fat, src.chitin);
            pale.genome = CreatureGenome.Of(pale, src.genome.baseSeed);
            string seed = SeedString.Export(pale);
            bool ok = SeedString.TryImport(seed, out CreatureForm imported, out string err);
            Check(ok && Mathf.Abs(imported.plan.skinHue - 0.4f) < 0.4f * 0.016f && Mathf.Abs(imported.plan.skinShade - 0.8f) < 0.8f * 0.016f, $"it travels in seed strings, within the 1.5% rounding ({imported.plan.skinHue:0.000}, {imported.plan.skinShade:0.000})");
            var rng = new System.Random(3);
            bool changedOff = false, changedOn = false;
            for (int i = 0; i < 400; i++)
            {
                var a = form.CloneDNA(); CreatureTraits.Mutate(a, rng, 0.25f, false);
                if (a.plan.skinHue != form.plan.skinHue || a.plan.skinShade != form.plan.skinShade) changedOff = true;
                var b = form.CloneDNA(); CreatureTraits.Mutate(b, rng, 0.25f, true);
                if (b.plan.skinHue != form.plan.skinHue || b.plan.skinShade != form.plan.skinShade) changedOn = true;
                if (b.plan.skinHue < 0f || b.plan.skinHue >= 1f || b.plan.skinShade < 0f || b.plan.skinShade > 1f) changedOn = false;
            }
            Check(!changedOff && changedOn, "with the setting off the colour never mutates; on, it does (and stays in range)");

            // Camouflage: the same pattern hides a matching coat better than a clashing one.
            var spot = pop.creatures[0].pos;
            int cell = w.CellOf(spot);
            var ground = w.GroundTone(cell, sim.Day);
            Color.RGBToHSV(ground, out float gh, out float gsat, out float gval);
            var matchPlan = plan.Clone(); matchPlan.skinHue = gh; matchPlan.skinShade = Mathf.InverseLerp(0.08f, 0.97f, gval);
            var clashPlan = plan.Clone(); clashPlan.skinHue = Mathf.Repeat(gh + 0.5f, 1f); clashPlan.skinShade = gval > 0.5f ? 0.02f : 1f;
            CreatureForm Make(CreaturePlan p) { var f = CreatureForm.Create(p, src.gut, src.muscle, src.skin, src.brain, false, src.bone, src.cartilage, src.fat, src.chitin); f.genome = CreatureGenome.Of(f, src.genome.baseSeed); return f; }
            var cm = pop.Place(Make(matchPlan), spot, 1, true)[0];
            var cc = pop.Place(Make(clashPlan), spot, 1, true)[0];
            cm.pos = spot; cc.pos = spot;
            float hm = pop.Hidden(cm), hc = pop.Hidden(cc);
            Check(pop.SkinMatch(cm) > 0.6f && pop.SkinMatch(cc) < 0.2f && hm < hc,
                  $"a coat like the ground ({Fmt(cm.form.plan.SkinColor)} on {Fmt(ground)}) is seen at ×{hm:0.00} the distance, a clashing one at ×{hc:0.00}");
            var near = Detection.Notices(pop.SensesOf(pop.founder), spot + new Vector2(0f, -20f), 0f, cm.form.body, spot, 0.3f, hm);
            var far = Detection.Notices(pop.SensesOf(pop.founder), spot + new Vector2(0f, -20f), 0f, cc.form.body, spot, 0.3f, hc);
            sb.AppendLine($"  (at 20 m a founder notices the matching coat by {near}, the clashing one by {far})");
            s.skinColour = false;
            Check(pop.Hidden(cm) == 1f - 0.7f * cm.form.plan.camouflage && pop.Hidden(cc) == pop.Hidden(cm), "with skin colour off, camouflage ignores colour exactly as before");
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
            var victim = pop.creatures[pop.creatures.Count - 1];
            victim.dead = true; victim.deathCause = "Starved";
            pop.RemoveDead();
            views.Build(pop, null);
            int dying = views.DyingCount;
            Check(dying > 0, $"a creature that dies is shown falling over ({dying} at once)");
            for (int f = 0; f < Mathf.CeilToInt(CreatureViews.DeathSeconds * 30f) + 2; f++) views.Build(pop, null);
            Check(views.DyingCount == 0, "after two seconds it has sunk away");
            var bite = CreatureViews.Bite(pop.founder);
            Check(bite != null && bite.animation != null && bite.animation.segments == pop.founder.body.PartCount, "eating plays the founder's bite from its attack trial");
            views.Clear();

            UnityEngine.Object.DestroyImmediate(root);

            sb.AppendLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
            if (failures == 0) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
        }

        static string CreatureViewsName(CreatureForm f) => EvolutionHUD.ColourName(f.plan.skinHue, f.plan.skinShade) + " by default";
        static string Fmt(Color c) => $"rgb {c.r.ToString("0.00", CultureInfo.InvariantCulture)} {c.g.ToString("0.00", CultureInfo.InvariantCulture)} {c.b.ToString("0.00", CultureInfo.InvariantCulture)}";
    }
}
