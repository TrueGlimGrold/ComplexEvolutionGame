using System.IO;
using System.Linq;
using System.Text;
using Evolution.Body;
using Evolution.Creatures;
using Evolution.Organism;
using Evolution.World;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Phase 20 (step 196): everything is tissue. No organs or extras; sight and eating come from tissue traits; colour comes from
    /// properties by one rule, for ground cells and tissues alike; and every founder still sees, eats and pays for itself.
    /// </summary>
    public static class TissueTests
    {
        public static void Run()
        {
            var sb = new StringBuilder("[TissueTest]\n");
            int failures = 0;
            void Check(bool ok, string what) { if (!ok) failures++; sb.AppendLine((ok ? "  PASS " : "  FAIL ") + what); }

            // ---- No colour controls in the editors ----
            string Src(string rel) { var p = Path.Combine(Application.dataPath, rel); return File.Exists(p) ? File.ReadAllText(p) : ""; }
            string we = Src("Scripts/WorldEditor/WorldEditor.UI.cs"), be = Src("Scripts/BodyEditor/BodyEditor.UI.cs");
            bool NoColour(string s) => s.Length > 0 && !s.Contains("\"Colour R\"") && !s.Contains("\"Colour\"") && !s.Contains("ColorPicker") && !s.Contains("\"Hue\"") && !s.Contains("Skin hue");
            Check(NoColour(we) && NoColour(be), "the World Editor and the Body Editor have no colour controls");
            Check(typeof(CellTypeDef).GetField("color") == null, "a cell type has no colour of its own (it comes from its properties)");

            // ---- The same properties look the same; harder looks darker ----
            var a = TissueDefaults.Skin(); var b = TissueDefaults.Skin().Clone(); b.name = "Another name";
            Check(PropertyColour.OfTissue(a) == PropertyColour.OfTissue(b), "two tissues with the same properties look the same (whatever they are called)");
            var hard = a.Clone(); hard.hardness = a.hardness * 4f + 2f; hard.RecalculateDerived();
            float Bright(Color c) => Mathf.Max(c.r, Mathf.Max(c.g, c.b));
            Check(Bright(PropertyColour.OfTissue(hard)) < Bright(PropertyColour.OfTissue(a)), $"a harder tissue looks darker ({Fmt(PropertyColour.OfTissue(a))} -> {Fmt(PropertyColour.OfTissue(hard))})");
            var g1 = CellTypeDef.From(GroundMaterialLibrary.Create(GroundType.Granite), "One");
            var g2 = CellTypeDef.From(GroundMaterialLibrary.Create(GroundType.Granite), "Two");
            Check(g1.Colour == g2.Colour && g1.Colour == GroundMaterialLibrary.Create(GroundType.Granite).color, "two ground cells with the same properties look the same");
            var g3 = g1.Clone(); g3.hardness = g1.hardness * 5f;
            Check(Bright(g3.Colour) < Bright(g1.Colour), $"harder ground looks darker ({Fmt(g1.Colour)} -> {Fmt(g3.Colour)})");
            // The tints, each one way.
            // (A tint is a channel's share of the colour: the brightest channel is always scaled to the brightness hardness allows.)
            Color Base = PropertyColour.Of(1f, 50f, 0.3f, 1500f);
            float Share(Color c, int k) => c[k] / Mathf.Max(1e-6f, c.r + c.g + c.b);
            Check(Share(PropertyColour.Of(1f, 400f, 0.3f, 1500f), 1) > Share(Base, 1), "more nutrients tint it green");
            Check(Share(PropertyColour.Of(1f, 50f, 0.9f, 1500f), 2) > Share(Base, 2), "more water tints it blue");
            Check(Share(PropertyColour.Of(1f, 50f, 0.3f, 2800f), 0) > Share(Base, 0), "more density tints it red");
            Check(Mathf.Approximately(Bright(PropertyColour.Of(1f, 400f, 0.9f, 2800f)), Bright(Base)), "the tints don't change how dark it is (only hardness does)");
            var water = GroundMaterialLibrary.Create(GroundType.FreshWater).color;
            Check(water.b > water.r && water.b > water.g, $"water looks blue by the rule ({Fmt(water)})");
            var outer = a.Clone(); outer.hue = 0.33f; outer.shade = 0.5f;
            Check(PropertyColour.OfTissue(outer) == PropertyColour.OfTissue(a), "an outer tissue's evolved colour doesn't change the colour its properties give (only the outer layer shows it)");

            // ---- No organs or extras ----
            Check(System.Enum.GetValues(typeof(FeatureKind)).Length == 1 && System.Enum.IsDefined(typeof(FeatureKind), 8), "the only section feature left is how far offspring are put down (Offspring = 8)");
            var old = Founders.Mover();
            BodyGenome.ConvertOldFeature(old, OldFeature.Nose, 0);
            BodyGenome.ConvertOldFeature(old, OldFeature.Thorns, 0);
            int before = old.tissues.Count;
            BodyGenome.ConvertOldFeature(old, OldFeature.Mouth, 0);
            Check(old.tissues.Count == before + 1 && old.Outer(old.sections[0]).intake > 0f, "an old save's mouth becomes intake on that section's outer tissue; a nose or thorns are dropped");

            // ---- Every founder sees, eats and lives without features ----
            var mover = Founders.Mover(); var ms = BodyMeasure.Measure(mover);
            Check(mover.features.All(f => f.kind == FeatureKind.Offspring), "the moving founder has no features");
            Check(ms.sightArea > 0f && ms.canEat && ms.Viable, $"the moving founder sees (tissue that senses light: {ms.sightArea * 1e4f:0.0} cm²), eats (tissue that takes things in) and pays for itself (balance {ms.Balance:0.00})");
            var mf = CreatureForm.FromGraph(mover);
            Check(mf.body.sight > 0.5f && mf.body.biteRate > 0f, $"as a living body it sees (×{mf.body.sight:0.00}) and eats ({mf.body.biteRate:0.0} kg/day)");
            var rooted = Founders.Rooted(); var rs = BodyMeasure.Measure(rooted);
            Check(rooted.features.All(f => f.kind == FeatureKind.Offspring), "the rooted founder has no features");
            Check(rs.rooted && rs.soilUptake > 0f && rs.lightCapture > 0f && !rs.canEat && rs.Viable,
                  $"the rooted founder takes from the soil with tissue that takes things in, catches light, eats nothing and pays for itself (balance {rs.Balance:0.00})");

            // A rooted body that grows a part above the ground made of its intake tissue still can't bite: nothing in it pulls.
            var stalk = Founders.Rooted();
            { var b0 = stalk.sections[0]; var top = new Vector3(0f, Mathf.Max(b0.a.y, b0.b.y) + b0.MaxRadius, 0f);
              var up = new Section { parent = 0, attach = 1f, shape = SectionShape.Tube, a = top, b = top + Vector3.up * 0.3f, r0 = 0.05f, r1 = 0.04f, label = "body" };
              up.layers.Add(new SectionLayer { tissue = 0, outer = 1f, fill = 1f, cover = 1f }); stalk.Add(up); }
            var ss = BodyMeasure.Measure(stalk);
            Check(ss.intakeArea > 0f && !ss.canEat, $"a rooted body with intake tissue above the ground but nothing that pulls doesn't bite (intake surface {ss.intakeArea * 1e4f:0} cm²)");

            sb.AppendLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
            if (failures == 0) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
        }

        static string Fmt(Color c) => $"#{ColorUtility.ToHtmlStringRGB(c)}";
    }
}
