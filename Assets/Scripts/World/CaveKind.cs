using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Evolution.World
{
    /// <summary>
    /// A kind of cave (2026-12-07), designed in the World Editor's "Cave kinds…" window and kept apart from biomes. Cave
    /// systems are placed at random all over a world, whatever the biome; each one is a kind picked at random (by how common
    /// each is), and the biome under it only decides how likely a cave is there (its cave chance).
    /// </summary>
    [Serializable]
    public class CaveKind
    {
        public string name = "Cave";
        [Tooltip("How wide the tunnels are, × the usual width (about 2 m).")]
        [Range(0.3f, 3f)] public float tunnelWidth = 1f;
        [Tooltip("How far a tunnel runs before it bends, metres (short = twisty, long = straight).")]
        [Range(4f, 40f)] public float bendLength = 11f;
        [Tooltip("How much of the cave opens into chambers, 0 (none: only tunnels) to 1 (mostly chambers).")]
        [Range(0f, 1f)] public float chambers = 0.5f;
        [Tooltip("How far under the ground the cave reaches, metres.")]
        [Range(2f, 60f)] public float depth = 10f;
        [Tooltip("How tall the cave is compared to its width: below 1 flat galleries, above 1 tall rifts and shafts.")]
        [Range(0.3f, 3f)] public float height = 1f;
        [Tooltip("How far one cave system spreads, metres across.")]
        [Range(10f, 120f)] public float size = 40f;
        [Tooltip("How often this kind is picked compared to the other kinds (0 = never).")]
        [Range(0f, 5f)] public float commonness = 1f;

        public CaveKind Clone() => (CaveKind)MemberwiseClone();

        public void Sanitize()
        {
            name = string.IsNullOrWhiteSpace(name) ? "Cave" : name.Trim();
            tunnelWidth = Mathf.Clamp(tunnelWidth, 0.3f, 3f);
            bendLength = Mathf.Clamp(bendLength, 4f, 40f);
            chambers = Mathf.Clamp01(chambers);
            depth = Mathf.Clamp(depth, 2f, 60f);
            height = Mathf.Clamp(height, 0.3f, 3f);
            size = Mathf.Clamp(size, 10f, 120f);
            commonness = Mathf.Clamp(commonness, 0f, 5f);
        }

        /// <summary>The kinds a new library starts with.</summary>
        public static List<CaveKind> BuiltIn() => new List<CaveKind>
        {
            new CaveKind { name = "Winding tunnels", tunnelWidth = 1f, bendLength = 11f, chambers = 0.5f, depth = 10f, height = 1f, size = 40f, commonness = 2f },
            new CaveKind { name = "Wide chambers", tunnelWidth = 1.3f, bendLength = 16f, chambers = 0.9f, depth = 8f, height = 0.7f, size = 30f, commonness = 1f },
            new CaveKind { name = "Deep rifts", tunnelWidth = 0.7f, bendLength = 24f, chambers = 0.15f, depth = 30f, height = 2.5f, size = 50f, commonness = 1f },
        };
    }

    /// <summary>Cave kinds saved as JSON in the project-root Caves folder (in a build: the player's data folder).</summary>
    public static class CaveKindLibrary
    {
        public static string Folder =>
            Application.isEditor ? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Caves"))
                                 : Path.Combine(Application.persistentDataPath, "Caves");

        /// <summary>Tests point this elsewhere so they never touch the real library.</summary>
        public static string folderOverride;
        static string Dir => folderOverride ?? Folder;
        static string PathFor(string name) => Path.Combine(Dir, BiomeLibrary.SafeFileName(name) + ".json");

        /// <summary>Every saved kind; the built-in ones are written first if the folder is empty.</summary>
        public static List<CaveKind> All()
        {
            var list = new List<CaveKind>();
            try
            {
                Directory.CreateDirectory(Dir);
                if (Directory.GetFiles(Dir, "*.json").Length == 0) foreach (var k in CaveKind.BuiltIn()) Save(k);
                var files = Directory.GetFiles(Dir, "*.json");
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                foreach (var f in files)
                {
                    var k = JsonUtility.FromJson<CaveKind>(File.ReadAllText(f));
                    if (k == null) continue;
                    k.Sanitize();
                    list.Add(k);
                }
            }
            catch (Exception e) { Debug.LogWarning("Cave kinds could not be read, using the built-in ones: " + e.Message); }
            return list.Count > 0 ? list : CaveKind.BuiltIn();
        }

        public static string Save(CaveKind k)
        {
            k.Sanitize();
            Directory.CreateDirectory(Dir);
            string path = PathFor(k.name);
            File.WriteAllText(path, JsonUtility.ToJson(k, true));
            return path;
        }

        public static void Delete(string name)
        {
            string path = PathFor(name);
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
