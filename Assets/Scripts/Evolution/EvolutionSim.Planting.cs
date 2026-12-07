using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>Planting trees the designer made (roadmap step 115).</summary>
    public partial class EvolutionSim
    {
        System.Random _plantRng;
        System.Random PlantRng => _plantRng ??= new System.Random(WorldSeed ^ 0x60d);

        /// <summary>Starts a new tree line from <paramref name="dna"/> and plants <paramref name="count"/> young trees around a point. Returns the trees planted.</summary>
        public int PlantDesigned(TreeDNA dna, Vector2 pos, int count, string name = null)
        {
            int id = lines.Count;
            var line = new Line { id = id, name = name ?? ((char)('A' + id % 26)).ToString() + (id >= 26 ? (id / 26).ToString() : ""), color = LineColors[id % LineColors.Length] };
            lines.Add(line);
            var v = NewVariant(line, null, dna.Clone(), "designed by the player");
            line.founder = v;
            float startEnergy = 0.3f * v.Body(LifeStage.Adult).cost;
            float r = 2f + Mathf.Sqrt(count) * 1.5f;
            int n = 0;
            for (int k = 0; k < count; k++)
                for (int attempt = 0; attempt < 12; attempt++)
                {
                    float a = (float)PlantRng.NextDouble() * Mathf.PI * 2f, d = Mathf.Sqrt((float)PlantRng.NextDouble()) * r;
                    if (Spawn(v, pos + new Vector2(Mathf.Cos(a) * d, Mathf.Sin(a) * d), LifeStage.Adolescent, startEnergy) != null) { n++; break; }
                }
            Log($"Planted {n} trees of a designed line {line.name} at ({pos.x:0}, {pos.y:0}).");
            return n;
        }
    }
}
