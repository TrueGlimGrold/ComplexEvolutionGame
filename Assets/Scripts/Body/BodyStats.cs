using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Evolution.Organism;
using UnityEngine;

namespace Evolution.Body
{
    /// <summary>
    /// Everything measured from a <see cref="BodyGraph"/>: per tissue volumes, areas and masses, totals (cost, upkeep,
    /// turnover, nutrients) and what the body can do (catch light, take from soil, eat, move, float). One routine for
    /// every body, so a tree and a worm are measured the same way (roadmap steps 133–138).
    /// </summary>
    public class BodyStats
    {
        /// <summary>Per tissue (indexed like <see cref="BodyGraph.tissues"/>).</summary>
        public float[] volume, area;
        public LayerStats[] layers;

        public float mass, cost, energyUpkeep, waterUpkeep, turnover;
        public float lifespanDays, regen;

        // ---- Energy sources (step 138) ----
        /// <summary>0..1: share of the body's volume that is in the ground. An eater above the ground can't bite it (Phase 20).</summary>
        public float buriedShare;
        /// <summary>Step 234a: share of the body (by volume) that holds its stores, the stores' height above its lowest point (m), and the
        /// energy (J) to break through the tissue covering them (measured once per design, as a cut through those rings).</summary>
        public float storeShare, storeHeight, storeCover;
        /// <summary>m² × light absorption of every outer surface above the ground that absorbs sunlight (not inside a gut).</summary>
        public float lightCapture;
        /// <summary>2026-12-10: the light-catching surface that faces the sun (m² × absorption, as seen from the sun) for sun heights
        /// 0, 15 ... 90 degrees (rows) and directions round the body every 30 degrees from its front (columns): its own shape and how its
        /// light-catching sections lie decide how much of them the sun shines on. See <see cref="SunFacing"/>.</summary>
        public float[] sunFacing;
        /// <summary>2026-12-10: how high its light-catching tissue sits (capture-weighted, m above its base), and the lowest of it.</summary>
        public float lightHeight, lightLow;
        public const int SunRows = 7, SunCols = 12;

        /// <summary>Light-catching surface facing a sun at <paramref name="elevationDeg"/> above the horizon and <paramref name="bearingDeg"/>
        /// clockwise from the body's front (m² × absorption, at full size).</summary>
        public float SunFacing(float elevationDeg, float bearingDeg)
        {
            if (sunFacing == null || sunFacing.Length != SunRows * SunCols) return lightCapture * 0.25f;
            float r = Mathf.Clamp(elevationDeg, 0f, 90f) / 15f, cpos = Mathf.Repeat(bearingDeg, 360f) / 30f;
            int r0 = Mathf.Min(SunRows - 2, (int)r), c0 = (int)cpos % SunCols, c1 = (c0 + 1) % SunCols;
            float fr = r - r0, fc = cpos - Mathf.Floor(cpos);
            float lo = Mathf.Lerp(sunFacing[r0 * SunCols + c0], sunFacing[r0 * SunCols + c1], fc);
            float hi = Mathf.Lerp(sunFacing[(r0 + 1) * SunCols + c0], sunFacing[(r0 + 1) * SunCols + c1], fc);
            return Mathf.Lerp(lo, hi, fr);
        }
        /// <summary>m² × intake of every outer surface below the ground with tissue that takes things in (roots); the same measure as <see cref="intakeArea"/> above it.</summary>
        public float soilUptake;
        /// <summary>m² × water absorption of outer surfaces above ground (skin drinking dew, leaves taking rain).</summary>
        public float surfaceWater;
        /// <summary>Phase 20 (step 193): tissue that takes things in on its surface above the ground. The body can eat.</summary>
        public bool canEat;
        /// <summary>m² × intake of the surfaces above the ground that take things in, and the section with the most of it (-1 = none).</summary>
        public float intakeArea; public int intakeSection = -1;
        /// <summary>m³ of tissue that digests: its gut tissue, or with no gut, the tissue that takes things in.</summary>
        public float gutVolume;
        /// <summary>The intake surface as a share of its section's radius (0..1), standing in for a mouth's opening.</summary>
        public float mouthOpening;
        /// <summary>Phase 20 (step 192): m² × light sense of the outer surfaces above the ground (tissue that sees), the section with the
        /// most of it, and the height it sits at.</summary>
        public float sightArea, sightHeight; public int sightSection = -1;
        /// <summary>m³ of gut-type tissue anywhere in the body (with or without a mouth).</summary>
        public float gutAnywhere;

        // ---- Movement and rooting ----
        /// <summary>Rooted (step 184): it has soil-taking tissue in the ground. It takes water and minerals from the soil there and
        /// stays where it is (there is no anchor gene: where its tissue grows is what roots it).</summary>
        public bool rooted;
        public int jointCount, poweredJoints;
        /// <summary>N m of the strongest and weakest powered joint.</summary>
        public float maxJointTorque, minJointTorque;
        /// <summary>Max bend of each section's base joint (radians, 0 if fused), and which layer limits it.</summary>
        public float[] jointBend;
        /// <summary>N m each section's base joint can pull with (0 if fused or nothing pulls).</summary>
        public float[] jointTorque;
        public string[] bendLimitedBy;
        public bool Mobile => !rooted && poweredJoints > 0;

        // ---- Surface ----
        /// <summary>Area-weighted grip and slickness of the outer surfaces.</summary>
        public float grip, slickness;
        /// <summary>W per K lost through the outer layers (insulation and thick layers lower it).</summary>
        public float heatConductance;
        /// <summary>kg/m³ of the whole body in water (after buoyancy). Below 1000 it floats.</summary>
        public float densityInWater;
        public bool Floats => densityInWater < Tissue.WaterDensity;

        // ---- Shape ----
        public float height, lowest, crownRadius, footprintRadius;
        /// <summary>Step 216: its length along its spine (the root and the sections that carry the body on) and the thickest radius there (m).</summary>
        public float length, radius;
        /// <summary>Phase 19: how far from its centre it spreads above the ground (its shade on the cells around it) and below it
        /// (the cells its soil tissue reaches), metres.</summary>
        public float spread, rootSpread;

        /// <summary>What it can do, in plain words (step 183: a list of abilities, never a kind of life).</summary>
        public string Abilities()
        {
            var a = new List<string>();
            if (lightCapture > 1e-6f) a.Add("catches light");
            if (soilUptake > 0f) a.Add("takes from the soil");
            if (canEat) a.Add("eats");
            a.Add(Mobile ? "moves" : "stays put");
            if (!(lightCapture > 1e-6f) && !canEat) a.Add("can't feed itself");
            return string.Join(", ", a);
        }

        // ---------------- Viability (step 142) ----------------

        /// <summary>
        /// A rough daily energy income from light, scaled so the default adult tree earns about twice its upkeep. (The real
        /// income depends on shade, season and soil: this is only for "could this body pay for itself at all?")
        /// </summary>
        public float LightIncome => lightCapture * BodyCalibration.LightPerCapture;
        /// <summary>A rough daily income from eating, scaled so the default worm earns about twice its upkeep.</summary>
        public float FoodIncome => canEat ? Mathf.Pow(gutVolume, 2f / 3f) * BodyCalibration.FoodPerGut * Mobility : 0f;
        /// <summary>Food is easier to reach for a body that moves (anything else only eats what comes to it).</summary>
        float Mobility => Mobile ? 1f : 0.35f;
        public bool HasWater => soilUptake > 0f || canEat || surfaceWater > 0f;
        public float Income => Mathf.Max(LightIncome, FoodIncome);
        /// <summary>Income over upkeep (incl. turnover). Above 1 the body can plausibly pay for itself.</summary>
        public float Balance => Income / Mathf.Max(1e-6f, energyUpkeep + turnover);
        public bool Viable => HasWater && Balance >= 1f;

        public string Summary()
        {
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.Append(Abilities()).Append(": ").Append(mass.ToString("0.#", inv)).Append(" kg, upkeep ").Append((energyUpkeep + turnover).ToString("0.##", inv)).Append("/day");
            if (jointCount > 0) sb.Append(", ").Append(jointCount).Append(jointCount == 1 ? " joint" : " joints").Append(poweredJoints > 0 ? $" ({poweredJoints} powered)" : " (none powered)");
            if (rooted) sb.Append(", rooted");
            if (Floats) sb.Append(", floats");
            return sb.ToString();
        }
    }

    /// <summary>Scales for the rough income estimates (from the two built-in founders: each earns twice its upkeep).</summary>
    public static class BodyCalibration
    {
        static float _light = -1f, _food = -1f;

        public static float LightPerCapture { get { if (_light < 0f) Calibrate(); return _light; } }
        public static float FoodPerGut { get { if (_food < 0f) Calibrate(); return _food; } }

        static void Calibrate()
        {
            _light = 1f; _food = 1f;   // used while measuring the references below
            var tree = BodyMeasure.Measure(Founders.Rooted());
            var worm = BodyMeasure.Measure(Founders.Mover());
            _light = 2f * (tree.energyUpkeep + tree.turnover) / Mathf.Max(1e-6f, tree.lightCapture);
            _food = 2f * (worm.energyUpkeep + worm.turnover) / Mathf.Max(1e-9f, Mathf.Pow(worm.gutVolume, 2f / 3f));
        }
    }

    public static class BodyMeasure
    {
        public const float MuscleLever = 0.25f;

        /// <summary>Measures a body. Tissues must have their derived values (<see cref="Tissue.RecalculateDerived"/>).</summary>
        [System.ThreadStatic] static float _bestTake, _bestSee;
        /// <summary>The direction towards a sun at row r (0, 15 ... 90 degrees up) and column c (every 30 degrees clockwise from the front), in the body's frame (+z its front, +y up).</summary>
        public static Vector3 SunDir(int r, int c)
        {
            float e = r * 15f * Mathf.Deg2Rad, b = c * 30f * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(b) * Mathf.Cos(e), Mathf.Sin(e), Mathf.Cos(b) * Mathf.Cos(e));
        }

        /// <summary>
        /// 2026-12-10: adds one section's light-catching surface (<paramref name="capture"/>, m² × absorption) to the sun table: for each
        /// sun direction, the share of the section's surface the sun shines on square-on (its shadow area over its whole surface). A ball
        /// shows a quarter of itself from anywhere; a tube shows its side across the sun and nothing along it; a flattened tube shows its
        /// broad face to a sun square to it and its edge to one beside it.
        /// </summary>
        static void AddSunFacing(BodyStats st, Section s, float L, float capture, float buried)
        {
            st.sunFacing ??= new float[BodyStats.SunRows * BodyStats.SunCols];
            Vector3 mid = s.shape == SectionShape.Blob ? s.b : 0.5f * (s.a + s.b);
            if (st.lightCapture <= capture) st.lightLow = float.MaxValue;   // (the first light-catching section)
            st.lightHeight += capture * mid.y;
            st.lightLow = Mathf.Min(st.lightLow, s.shape == SectionShape.Blob ? s.b.y - s.r0 : Mathf.Min(s.a.y, s.b.y));
            for (int r = 0; r < BodyStats.SunRows; r++)
            for (int c = 0; c < BodyStats.SunCols; c++)
                st.sunFacing[r * BodyStats.SunCols + c] += capture * SunShare(s, L, SunDir(r, c));
        }

        /// <summary>The share of a section's surface the sun (direction <paramref name="sun"/>) shines on square-on: its shadow area over its surface area.</summary>
        public static float SunShare(Section s, float L, Vector3 sun)
        {
            if (s.shape == SectionShape.Blob || L < 1e-5f) return 0.25f;
            Vector3 axis = s.Direction;
            float rm = s.shape == SectionShape.Cone ? 0.5f * s.r0 : 0.5f * (s.r0 + s.r1);
            float k = s.shape == SectionShape.Cone ? 1f : Mathf.Max(0.01f, s.aspect);
            float cos = Vector3.Dot(sun, axis), sin = Mathf.Sqrt(Mathf.Max(0f, 1f - cos * cos));
            if (sin < 1e-4f || rm < 1e-6f) return 0f;
            Vector3 d = (sun - cos * axis) / sin;                       // the sun's direction across the tube
            Vector3 n = s.flatNormal - Vector3.Dot(s.flatNormal, axis) * axis;   // the broad face's normal, across the tube
            if (n.sqrMagnitude < 1e-8f) n = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right);
            n.Normalize();
            Vector3 u = Vector3.Cross(axis, n);
            float A = rm * Mathf.Sqrt(k), B = rm / Mathf.Sqrt(k);     // the cross-section's half widths (broad, thin)
            float dn = Vector3.Dot(d, n), du = Vector3.Dot(d, u);
            float width = 2f * Mathf.Sqrt(A * A * dn * dn + B * B * du * du);
            float side = 2f * Mathf.PI * rm * L * 0.5f * (k + 1f / k);
            return Mathf.Clamp01(L * sin * width / side);
        }


        public static BodyStats Measure(BodyGraph g)
        {
            int nt = g.tissues.Count, ns = g.sections.Count;
            var st = new BodyStats { volume = new float[nt], area = new float[nt], jointBend = new float[ns], jointTorque = new float[ns], bendLimitedBy = new string[ns] };
            float gripSum = 0f, slickSum = 0f, outerArea = 0f, waterVolumeMass = 0f, totalVolume = 0f, buriedVolume = 0f;
            st.lowest = float.MaxValue; st.height = 0f;
            var crown = new List<(Vector2 c, float r, float w)>();
            _bestTake = 0f; _bestSee = 0f;

            for (int i = 0; i < ns; i++)
            {
                var s = g.sections[i];
                float L = s.Length;
                float inner = 0f;
                float buried = BuriedShare(s);
                if (buried < MinBuried) buried = 0f;   // a foot or a tip that just touches the ground doesn't root a body
                for (int k = 0; k < s.layers.Count; k++)
                {
                    var l = s.layers[k];
                    var t = g.tissues[l.tissue];
                    Shell(s, L, inner, l.outer, out float v, out float a);
                    v = v * l.fill * l.cover;
                    a = a * l.cover;
                    st.volume[l.tissue] += v;
                    st.area[l.tissue] += a;
                    totalVolume += v;
                    buriedVolume += v * buried;
                    waterVolumeMass += v * t.EffectiveDensity;
                    bool outer = k == s.layers.Count - 1;
                    // The surface that touches the world: the outer layer, or a porous layer the air gets into (leaves).
                    if (outer || l.fill < 0.5f)
                    {
                        float ea = a * t.surfaceAreaMultiplier;
                        if (t.type != TissueType.Gut)
                        {
                            float lc = ea * (1f - buried) * t.GetAbsorption(Nutrient.Sunlight);
                            st.lightCapture += lc;
                            if (lc > 0f) AddSunFacing(st, s, L, lc, buried);
                            if (TakesSoil(t)) st.soilUptake += ea * buried * t.intake;   // only tissue that takes things in (roots), not skin that soaks up rain; by its intake, as a mouth (designer 2026-12-16)
                            st.surfaceWater += ea * (1f - buried) * t.GetAbsorption(Nutrient.Water);
                        }
                        if (outer)
                        {
                            // Phase 20: a surface above the ground that takes things in eats; one that senses light sees.
                            float up = a * (1f - buried);
                            float take = buried > 0f ? 0f : up * t.intake, see = up * t.GetSense(Sense.Light);   // a section in the ground takes from the soil, not food
                            if (take > 0f) { st.intakeArea += take; if (take > _bestTake) { _bestTake = take; st.intakeSection = i; } }
                            if (see > 0f) { st.sightArea += see; st.sightHeight += see * Mathf.Max(s.a.y, s.b.y); if (see > _bestSee) { _bestSee = see; st.sightSection = i; } }
                        }
                        if (outer)
                        {
                            gripSum += a * t.grip; slickSum += a * t.slickness; outerArea += a;
                        }
                    }
                    inner = l.outer;
                }
                // Shape extents.
                float top = s.shape == SectionShape.Blob ? s.b.y + s.r0 : Mathf.Max(s.a.y, s.b.y);
                float low = s.shape == SectionShape.Blob ? s.b.y - s.r0 : Mathf.Min(s.a.y - s.r0, s.b.y - s.RadiusAt(1f));
                st.height = Mathf.Max(st.height, top);
                st.lowest = Mathf.Min(st.lowest, low);
                st.footprintRadius = Mathf.Max(st.footprintRadius, new Vector2(s.b.x, s.b.z).magnitude, new Vector2(s.a.x, s.a.z).magnitude);
                // Phase 19: how far it reaches out above and below the ground (its edge, not only its centre line).
                float reach = Mathf.Max(new Vector2(s.b.x, s.b.z).magnitude, new Vector2(s.a.x, s.a.z).magnitude) + s.MaxRadius;
                if (buried < 1f) st.spread = Mathf.Max(st.spread, reach);
                if (buried > 0f) st.rootSpread = Mathf.Max(st.rootSpread, reach);
                if (s.shape == SectionShape.Blob && s.b.y > 0f) crown.Add((new Vector2(s.b.x, s.b.z), s.r0, s.r0 * s.r0));
            }
            if (ns == 0) st.lowest = 0f;
            if (st.lightCapture > 0f) st.lightHeight /= st.lightCapture; else st.lightLow = 0f;
            st.lightHeight = Mathf.Max(0f, st.lightHeight); st.lightLow = Mathf.Clamp(st.lightLow, 0f, st.lightHeight);   // (heights above the ground, as its height)

            // Crown: blobs above ground, weighted by size (as a tree's leaf clumps).
            if (crown.Count > 0)
            {
                Vector2 c = Vector2.zero; float w = 0f;
                foreach (var x in crown) { c += x.c * x.w; w += x.w; }
                c /= w;
                st.crownRadius = 0.3f;
                foreach (var x in crown) st.crownRadius = Mathf.Max(st.crownRadius, Vector2.Distance(x.c, c) + x.r * 0.9f);
            }

            // Per tissue layer stats and totals (summed in tissue order).
            st.layers = new LayerStats[nt];
            float life = 0f, regen = 0f;
            for (int t = 0; t < nt; t++)
            {
                var tis = g.tissues[t];
                var ls = LayerStats.Compute(tis, st.volume[t], st.area[t]);
                st.layers[t] = ls;
                if (tis.type == TissueType.Gut) st.gutAnywhere += st.volume[t];
                st.mass += ls.mass;
                st.cost += ls.mass * tis.buildCostPerKg;
                st.energyUpkeep += ls.mass * tis.energyUpkeepPerKg;
                st.waterUpkeep += ls.mass * tis.waterUpkeepPerKg;
                st.turnover += ls.mass * tis.buildCostPerKg / Mathf.Max(1f, tis.lifespanDays);
                life += ls.mass * tis.lifespanDays;
                regen += ls.mass * tis.regenerationRate;
            }
            float tissueMass = st.mass;
            Spine(g, out st.length, out st.radius);
            Stores(g, st);
            Intake(g, st);
            float mt = Mathf.Max(1e-6f, st.mass);
            st.lifespanDays = life / Mathf.Max(1e-6f, tissueMass);
            st.regen = regen / Mathf.Max(1e-6f, tissueMass);
            st.grip = outerArea > 0f ? gripSum / outerArea : 0f;
            st.slickness = outerArea > 0f ? slickSum / outerArea : 0f;
            st.densityInWater = totalVolume > 0f ? waterVolumeMass / totalVolume : 0f;
            st.buriedShare = totalVolume > 0f ? Mathf.Clamp01(buriedVolume / totalVolume) : 0f;

            Joints(g, st);
            Heat(g, st);
            st.rooted = st.soilUptake > 0f;
            return st;
        }

        /// <summary>
        /// Step 216: the spine: from the root, the first child that continues the body (a tube with the root's label, else the
        /// thickest, attached at its parent's end). Its length and the thickest radius along it are the body's length and radius.
        /// </summary>
        /// <summary>Designer 2026-12-17: a ball's length along the spine is its width (else the distance between its two ends, about nothing).</summary>
        public static bool BallLengthIsWidth = false;

        public static List<int> Spine(BodyGraph g, out float length, out float radius)
        {
            var spine = new List<int>();
            length = 0f; radius = 0f;
            if (g.sections.Count == 0) return spine;
            spine.Add(0);
            var seen = new HashSet<int> { 0 };
            while (true)
            {
                int cur = spine[spine.Count - 1], next = -1; float best = 0f;
                foreach (int c in g.Children(cur))
                {
                    var s = g.sections[c];
                    if (s.shape != SectionShape.Tube || seen.Contains(c)) continue;
                    float score = s.MaxRadius * (s.label == g.sections[0].label ? 10f : 1f) * (s.attach > 0.9f ? 1f : 0.1f);
                    if (score > best) { best = score; next = c; }
                }
                if (next < 0) break;
                spine.Add(next); seen.Add(next);
            }
            foreach (int i in spine)
            {
                var sec = g.sections[i];
                length += BallLengthIsWidth && sec.shape == SectionShape.Blob ? 2f * sec.MaxRadius : sec.Length;   // (designer 2026-12-17: a ball is as long as it is wide)
                radius = Mathf.Max(radius, sec.MaxRadius);
            }
            return spine;
        }

        /// <summary>Volume and outer area of the shell between fractions fi and fo of a section's radius.</summary>
        public static void Shell(Section s, float length, float fi, float fo, out float volume, out float area)
        {
            switch (s.shape)
            {
                case SectionShape.Blob:
                {
                    float r = s.r0;
                    volume = 4f / 3f * Mathf.PI * r * r * r * (fo * fo * fo - fi * fi * fi);
                    area = 4f * Mathf.PI * r * r * (fo * fo);
                    return;
                }
                case SectionShape.Cone:
                {
                    float r = s.r0 * fo, ri = s.r0 * fi;
                    volume = Mathf.PI * length / 3f * (r * r - ri * ri);
                    area = Mathf.PI * r * Mathf.Sqrt(r * r + length * length);
                    return;
                }
                default:
                {
                    LayerStats.Frustum(s.r0 * fo, s.r1 * fo, length, out float vo, out float ao);
                    if (fi > 0f)
                    {
                        LayerStats.Frustum(s.r0 * fi, s.r1 * fi, length, out float vi, out _);
                        volume = vo - vi;
                    }
                    else volume = vo;
                    area = s.aspect > 1f ? ao * 0.5f * (s.aspect + 1f / s.aspect) : ao;   // an ellipse has a longer rim than a circle of the same area
                    return;
                }
            }
        }

        /// <summary>Share of a section below the ground (y &lt; 0).</summary>
        /// <summary>Tissue that takes things in (Phase 20: the intake trait): in the ground it takes from the soil and roots a body.</summary>
        public static bool TakesSoil(Organism.Tissue t) => t.intake > 0f;

        /// <summary>The least share of a section in the ground that counts as buried (roots it if its tissue takes from the soil).</summary>
        public const float MinBuried = 0.1f;

        /// <summary>
        /// Step 234a: where a body keeps its stores. Each layer of tissue with a storage trait holds that share of its volume; the
        /// stores sit at the volume-weighted height of those layers; and what covers them is every ring outside them, cut through.
        /// </summary>
        static void Stores(BodyGraph g, BodyStats st)
        {
            float total = 0f, store = 0f, hSum = 0f, cover = 0f, low = float.MaxValue;
            foreach (var s in g.sections) low = Mathf.Min(low, Mathf.Min(s.a.y, s.b.y) - s.MaxRadius);
            for (int si = 0; si < g.sections.Count; si++)
            {
                var s = g.sections[si];
                float inner = 0f; int outermostStore = -1;
                for (int k = 0; k < s.layers.Count; k++)
                {
                    var l = s.layers[k];
                    Shell(s, s.Length, inner, l.outer, out float v, out _);
                    v *= l.fill * l.cover;
                    total += v;
                    float sv = v * Mathf.Clamp01(g.tissues[l.tissue].storage);
                    if (sv > 0f) { store += sv; hSum += sv * (0.5f * (s.a.y + s.b.y) - low); outermostStore = k; }
                    inner = l.outer;
                }
                if (outermostStore < 0) continue;
                float r = s.MaxRadius, inn = s.layers[outermostStore].outer;
                for (int k = outermostStore + 1; k < s.layers.Count; k++)
                {
                    var l = s.layers[k]; var t = g.tissues[l.tissue];
                    cover += Mathf.PI * r * r * (l.outer * l.outer - inn * inn) * l.fill * l.cover * (t.hardness + 1f) * (1f + t.toughness) * t.tensileStrength * 1e3f * Trials.Tolerance.CutScale;
                    inn = l.outer;
                }
            }
            st.storeShare = total > 0f ? store / total : 0f;
            st.storeHeight = store > 0f ? hSum / store : 0f;
            st.storeCover = cover;
        }

        public static float BuriedShare(Section s)
        {
            if (s.shape == SectionShape.Blob) return Mathf.Clamp01((s.r0 - s.b.y) / (2f * Mathf.Max(1e-6f, s.r0)));
            float ya = s.a.y, yb = s.b.y;
            if (ya >= 0f && yb >= 0f) return 0f;
            if (ya <= 0f && yb <= 0f) return 1f;
            return ya < 0f ? -ya / (yb - ya) : -yb / (ya - yb);
        }

        /// <summary>Phase 20 (steps 192-193): eating and seeing come from tissues. A body eats with tissue that takes things in on
        /// its surface, driven against a body by tissue that pulls (step 193: "a bite when the brain drives it against a body";
        /// a body with nothing that pulls can't bite); how much it processes is the volume of that tissue and of any gut tissue.</summary>
        static void Intake(BodyGraph g, BodyStats st)
        {
            bool pulls = false;
            for (int t = 0; t < g.tissues.Count && !pulls; t++) pulls = g.tissues[t].Pull > 0f && st.volume[t] > 0f;
            st.canEat = st.intakeArea > 0f && pulls;
            if (st.sightArea > 0f) st.sightHeight /= st.sightArea;
            if (!st.canEat) return;
            // What it can process: its gut tissue, or (with no gut) the tissue that takes things in.
            for (int t = 0; t < g.tissues.Count; t++) if (g.tissues[t].type == TissueType.Gut) st.gutVolume = Mathf.Max(st.gutVolume, st.volume[t]);
            if (st.gutVolume <= 0f) for (int t = 0; t < g.tissues.Count; t++) if (g.tissues[t].intake > 0f) st.gutVolume += st.volume[t];
            var s = g.sections[st.intakeSection];
            float r = Mathf.Max(1e-4f, s.MaxRadius);
            st.mouthOpening = Mathf.Clamp(Mathf.Sqrt(st.intakeArea / Mathf.PI) / r, 0.2f, 1f);
        }

        /// <summary>Bend limits and pulling strength of every joint (as creatures had them, for any layers).</summary>
        static void Joints(BodyGraph g, BodyStats st)
        {
            st.minJointTorque = float.MaxValue;
            for (int i = 0; i < g.sections.Count; i++)
            {
                var s = g.sections[i];
                if (!s.joint.IsJoint) continue;
                st.jointCount++;
                float R = s.r0;
                float limit = s.joint.maxBend * Mathf.Deg2Rad;
                string by = "joint";
                float inner = 0f, torque = 0f, lever = 1f;
                foreach (var l in s.layers)
                {
                    var t = g.tissues[l.tissue];
                    if (t.type == TissueType.Bone) lever += 0.4f * Mathf.Clamp(t.hardness / 5f, 0f, 2f);
                    else if (t.type == TissueType.Cartilage) lever += 0.15f;
                }
                foreach (var l in s.layers)
                {
                    var t = g.tissues[l.tissue];
                    float ro = R * l.outer, ri = R * inner;
                    // Rigid layers (bone) don't bend: the joint between them does. Hard plates have soft membranes between them (4x stretch).
                    bool rigid = t.hardness >= 5f && t.elasticity < 0.03f;
                    if (!rigid)
                    {
                        float e = t.hardness >= 4f && t.elasticity < 0.1f ? t.elasticity * 4f : t.elasticity;
                        float lim = s.joint.LayerLimit(e, ro, R);
                        if (lim < limit) { limit = lim; by = t.name; }
                    }
                    if (t.Pull > 0f)
                        torque += t.Pull * t.tensileStrength * 1e6f * Mathf.PI * (ro * ro - ri * ri) * ro * MuscleLever * lever;
                    inner = l.outer;
                }
                st.jointBend[i] = limit;
                st.jointTorque[i] = torque;
                st.bendLimitedBy[i] = by;
                if (torque > 0f)
                {
                    st.poweredJoints++;
                    st.maxJointTorque = Mathf.Max(st.maxJointTorque, torque);
                    st.minJointTorque = Mathf.Min(st.minJointTorque, torque);
                }
            }
            if (st.poweredJoints == 0) st.minJointTorque = 0f;
        }
        /// <summary>Heat made in the core leaves through the layers outside the outermost pulling layer (as a creature: fat,
        /// chitin, skin outside the muscle), or outside the innermost layer if nothing pulls, then into still air.</summary>
        /// <summary>Phase 25 (step 223): heat each section loses per m² of its surface per degree (for colouring a body by its heat).</summary>
        public static float[] SectionHeatLoss(BodyGraph g)
        {
            var per = new float[g.sections.Count];
            Heat(g, new BodyStats(), per);
            return per;
        }

        static void Heat(BodyGraph g, BodyStats st, float[] perSection = null)
        {
            // Designer 2026-12-15: every tissue makes heat, by how much of it there is; the heat made in a layer crosses half of that layer
            // and every layer outside it (each by its thickness, how solid it is and how well it insulates). A section's heat flow goes
            // by the mean of those paths, weighted by where the heat is made: an inner core under insulating layers holds its heat.
            for (int si = 0; si < g.sections.Count; si++)
            {
                var s = g.sections[si];
                if (s.layers.Count == 0) continue;
                Shell(s, s.Length, 0f, 1f, out _, out float area);
                float R = s.MaxRadius;
                int n = s.layers.Count;
                var own = new float[n];
                for (int k = 0; k < n; k++)
                {
                    var l = s.layers[k];
                    float inner = k > 0 ? s.layers[k - 1].outer : 0f;
                    own[k] = Mathf.Max(0.002f, R * l.fill * (l.outer - inner)) / Mathf.Max(0.01f, g.tissues[l.tissue].EffectiveConductivity);
                }
                float weighted = 0f, made = 0f, outside = 0f;
                for (int k = n - 1; k >= 0; k--)
                {
                    var l = s.layers[k];
                    float inner = k > 0 ? s.layers[k - 1].outer : 0f;
                    float w = Mathf.Max(1e-9f, l.fill * (l.outer * l.outer - inner * inner));   // how much tissue (by cross-section)
                    float path = 1f / LayerStats.ConvectionCoefficient + outside + 0.5f * own[k];
                    weighted += w * path; made += w;
                    outside += own[k];
                }
                float resistance = weighted / Mathf.Max(1e-9f, made);
                var outer = s.layers[n - 1];
                // A porous layer (fill below 1) is thin sheets with air between: heat crosses only its sheets' thickness, from the whole surface.
                st.heatConductance += area * outer.cover * g.tissues[outer.tissue].surfaceAreaMultiplier / resistance;
                if (perSection != null) perSection[si] = outer.cover * g.tissues[outer.tissue].surfaceAreaMultiplier / resistance;
            }
        }
    }
}
