using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using Evolution.Creatures;
using Evolution.Organism;

namespace Evolution.Sim
{
    /// <summary>
    /// Shareable seed strings (roadmap step 118): one creature or tree as a line of text that can be copied, pasted into a
    /// chat, and imported into any world. The text is the genome against the built-in default organism (base 0, which every
    /// copy of the game knows), plus the tissue IDs, compressed and base64-encoded:
    /// <c>EVO-C1:...</c> for a creature, <c>EVO-T1:...</c> for a tree. Importing gives back exactly the same genes.
    /// </summary>
    public static class SeedString
    {
        /// <summary>Short strings (2026-12-07, <see cref="ShortGenes"/>): rounded to about 2%, mostly 40 to 150 characters.</summary>
        public const string CreaturePrefix = "EVO-C2:", TreePrefix = "EVO-T2:";
        /// <summary>The older, longer exact strings: still read.</summary>
        public const string OldCreaturePrefix = "EVO-C1:", OldTreePrefix = "EVO-T1:";

        static List<string> _creatureNames, _treeNames;
        static List<string> CreatureNames { get { if (_creatureNames == null) { var d = CreatureForm.CreateDefault(); _creatureNames = new List<string> { d.gut.name, d.muscle.name, d.skin.name }; } return _creatureNames; } }
        static List<string> TreeNames { get { if (_treeNames == null) { var d = new TreeSeedGenome(0, null).ToDNA(); _treeNames = new List<string> { d.roots.name, d.bark.name, d.leaves.name }; } return _treeNames; } }

        // ---------------- Creatures ----------------

        public static string Export(CreatureForm f)
        {
            if (f.Exact) return Body.BodyGenome.Of(f.graph, CreatureGenome.Flatten(f)).Export(f.name);   // an exact body: its whole design
            return CreaturePrefix + ShortGenes.Encode(0, CreatureGenome.Base(0).genes, CreatureGenome.Flatten(f),
                new List<string> { f.gut.name, f.muscle.name, f.skin.name }, CreatureNames);
        }

        /// <summary>Rebuilds a creature form from a seed string (it gets a name when it joins a population).</summary>
        public static bool TryImport(string text, out CreatureForm form, out string error)
        {
            form = null;
            if ((text ?? "").Trim().StartsWith(Body.BodyGenome.Prefix) || (text ?? "").Trim().StartsWith(Body.BodyGenome.OldPrefix))
            {
                // A body seed string (designer tool 3): the creature lives on exactly that body.
                if (!Body.BodyGenome.TryImport(text.Trim(), out var bg, out error)) return false;
                try
                {
                    var genes = bg.Brain();
                    form = CreatureForm.FromGraph(bg.ToGraph(), genes != null ? CreatureGenome.GetBrain(genes) : null);
                    form.mutation = "imported from a body seed string";
                    return true;
                }
                catch (Exception e) { error = "That seed string doesn't make a creature: " + e.Message; return false; }
            }
            if ((text ?? "").Trim().StartsWith(CreaturePrefix))
            {
                if (!ShortGenes.TryDecode(text.Trim().Substring(CreaturePrefix.Length), _ => CreatureGenome.Base(0).genes, _ => CreatureNames, out _, out var sg, out var sn) || sn.Count != 3)
                { error = "The seed string is damaged (it may have been cut short)."; return false; }
                try
                {
                    int sid = CreatureGenome.RegisterBase(sg, sn[0], sn[1], sn[2]);
                    form = new CreatureGenome(sid, null).ToForm(); error = null;
                    form.mutation = "imported from a seed string";
                    return true;
                }
                catch (Exception e) { error = "That seed string doesn't make a creature: " + e.Message; return false; }
            }
            if (!TryOpen(text, OldCreaturePrefix, 5, out var parts, out error)) return false;
            if (!CompactGenes.TryDecode(parts[4], out _, out var deltas)) { error = "The genes in the seed string can't be read."; return false; }
            try
            {
                var genes = CompactGenes.Expand(CreatureGenome.Base(0).genes, deltas);
                int id = CreatureGenome.RegisterBase(genes, parts[0], parts[1], parts[2]);
                form = new CreatureGenome(id, null).ToForm();
                form.mutation = string.IsNullOrEmpty(parts[3]) ? "imported from a seed string" : $"imported from a seed string (was {parts[3]})";
                return true;
            }
            catch (Exception e) { error = "That seed string doesn't make a creature: " + e.Message; return false; }
        }

        // ---------------- Trees ----------------

        public static string Export(TreeDNA d, string name = null)
        {
            return TreePrefix + ShortGenes.Encode(0, TreeSeedGenome.Base(0).genes, TreeSeedGenome.Flatten(d),
                new List<string> { d.roots.name, d.bark.name, d.leaves.name }, TreeNames);
        }

        public static bool TryImport(string text, out TreeDNA dna, out string error)
        {
            dna = null;
            if ((text ?? "").Trim().StartsWith(TreePrefix))
            {
                if (!ShortGenes.TryDecode(text.Trim().Substring(TreePrefix.Length), _ => TreeSeedGenome.Base(0).genes, _ => TreeNames, out _, out var sg, out var sn) || sn.Count != 3)
                { error = "The seed string is damaged (it may have been cut short)."; return false; }
                try
                {
                    int sid = TreeSeedGenome.RegisterBase(sg, sn[0], sn[1], sn[2]);
                    dna = new TreeSeedGenome(sid, null).ToDNA(); error = null;
                    return true;
                }
                catch (Exception e) { error = "That seed string doesn't make a tree: " + e.Message; return false; }
            }
            if (!TryOpen(text, OldTreePrefix, 5, out var parts, out error)) return false;
            if (!CompactGenes.TryDecode(parts[4], out _, out var deltas)) { error = "The genes in the seed string can't be read."; return false; }
            try
            {
                var genes = CompactGenes.Expand(TreeSeedGenome.Base(0).genes, deltas);
                int id = TreeSeedGenome.RegisterBase(genes, parts[0], parts[1], parts[2]);
                dna = new TreeSeedGenome(id, null).ToDNA();
                return true;
            }
            catch (Exception e) { error = "That seed string doesn't make a tree: " + e.Message; return false; }
        }

        /// <summary>"creature", "tree" or null, from the prefix.</summary>
        public static string KindOf(string text)
        {
            text = text?.Trim() ?? "";
            return text.StartsWith(CreaturePrefix) || text.StartsWith(OldCreaturePrefix) || text.StartsWith(Body.BodyGenome.Prefix) || text.StartsWith(Body.BodyGenome.OldPrefix) ? "creature"
                 : text.StartsWith(TreePrefix) || text.StartsWith(OldTreePrefix) ? "tree" : null;
        }

        // ---------------- Packing ----------------

        static string Clean(string s) => (s ?? "").Replace("|", "/");

        static bool TryOpen(string text, string prefix, int fields, out string[] parts, out string error)
        {
            parts = null;
            error = null;
            text = (text ?? "").Trim();
            if (!text.StartsWith(prefix))
            {
                error = KindOf(text) != null ? $"That is a {KindOf(text)} seed string." : $"A seed string starts with {prefix}";
                return false;
            }
            string payload;
            try { payload = Unpack(text.Substring(prefix.Length)); }
            catch (Exception) { error = "The seed string is damaged (it may have been cut short)."; return false; }
            parts = payload.Split('|');
            if (parts.Length != fields) { error = "The seed string has the wrong number of parts."; return false; }
            return true;
        }

        static string Unpack(string s)
        {
            s = s.Replace('-', '+').Replace('_', '/').Replace("\n", "").Replace("\r", "").Replace(" ", "");
            while (s.Length % 4 != 0) s += "=";
            var bytes = Convert.FromBase64String(s);
            using var input = new MemoryStream(bytes);
            using var z = new DeflateStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            z.CopyTo(output);
            return Encoding.UTF8.GetString(output.ToArray());
        }
    }
}
