using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;

namespace Evolution.Organism
{
    /// <summary>
    /// Short seed strings (2026-12-07): a genome as the genes that differ from a built-in base, packed as bytes instead of text.
    /// - Each changed gene is written by its place in the base's (sorted) gene list, as a gap from the previous one.
    /// - Whole numbers (counts, indices, kinds) are kept exactly.
    /// - Other values are rounded to steps of 2^(1/24), so within 1.5%: as a ratio to the base value when they have the same
    ///   sign, otherwise as a sign and a size on a log scale.
    /// - Genes the base doesn't have are written by name.
    /// The bytes are deflated when that is shorter, then written as URL-safe base64. If the rounded genome would not be valid
    /// (the caller's check), every value is kept exactly instead, which is longer but always right.
    /// </summary>
    public static class ShortGenes
    {
        public const double RatioStep = 1.0 / 24.0;

        /// <summary>Packs <paramref name="full"/> against <paramref name="bas"/>. <paramref name="valid"/> checks the rounded result.</summary>
        public static string Encode(int baseId, Genes bas, Genes full, IList<string> names, IList<string> baseNames, Func<Genes, bool> valid = null)
        {
            var bytes = Build(baseId, bas, full, names, baseNames, false);
            if (valid != null)
            {
                bool ok;
                try { ok = TryRead(bytes, _ => bas, _ => baseNames, out _, out var rounded, out _) && valid(rounded); }
                catch { ok = false; }
                if (!ok) bytes = Build(baseId, bas, full, names, baseNames, true);
            }
            return Pack(bytes);
        }

        /// <summary>Unpacks a string made by <see cref="Encode"/>.</summary>
        public static bool TryDecode(string text, Func<int, Genes> baseOf, Func<int, IList<string>> baseNamesOf,
                                     out int baseId, out Genes genes, out List<string> names)
        {
            baseId = 0; genes = null; names = null;
            byte[] bytes;
            try { bytes = Unpack(text); } catch { return false; }
            try { return TryRead(bytes, baseOf, baseNamesOf, out baseId, out genes, out names); }
            catch { return false; }
        }

        /// <summary>True when <paramref name="b"/> has every gene of <paramref name="a"/>, whole numbers equal and the rest within the
        /// rounding (1.5%). For tests and checks.</summary>
        public static bool Close(Genes a, Genes b, out string worst)
        {
            worst = null;
            foreach (var k in a.Keys)
            {
                if (!b.Has(k)) { worst = k + " missing"; return false; }
                double x = a[k], y = b[k];
                bool whole = x == Math.Round(x) && Math.Abs(x) < (1 << 24);
                if (whole ? x != y : Math.Abs(x - y) > 0.016 * Math.Abs(x) + 1e-9) { worst = $"{k}: {x} vs {y}"; return false; }
            }
            return true;
        }

        // ---------------- Bytes ----------------

        static List<string> SortedKeys(Genes bas)
        {
            var keys = new List<string>(bas.Keys);
            keys.Sort(StringComparer.Ordinal);
            return keys;
        }

        static byte[] Build(int baseId, Genes bas, Genes full, IList<string> names, IList<string> baseNames, bool exact)
        {
            using var ms = new MemoryStream();
            Var(ms, (ulong)baseId);
            if (SameNames(names, baseNames)) Var(ms, 0);
            else { Var(ms, (ulong)names.Count + 1); foreach (var n in names) Str(ms, n ?? ""); }

            var keys = SortedKeys(bas);
            var index = new Dictionary<string, int>(keys.Count);
            for (int i = 0; i < keys.Count; i++) index[keys[i]] = i;
            var changed = new List<(int idx, double v)>();
            var extra = new List<(string key, double v)>();
            foreach (var k in full.Keys)
            {
                double v = full[k];
                if (index.TryGetValue(k, out int i))
                {
                    if (BitConverter.DoubleToInt64Bits(bas[k]) != BitConverter.DoubleToInt64Bits(v)) changed.Add((i, v));
                }
                else extra.Add((k, v));
            }
            changed.Sort((a, b) => a.idx.CompareTo(b.idx));
            Var(ms, (ulong)changed.Count);
            int prev = -1;
            foreach (var (idx, v) in changed)
            {
                Var(ms, (ulong)(idx - prev - 1));
                Value(ms, bas[keys[idx]], v, exact);
                prev = idx;
            }
            // New genes by their pattern: "gut.absorb.3.rate" is the base's "gut.absorb.#.rate" with 3.
            var patterns = Patterns(keys);
            Var(ms, (ulong)extra.Count);
            foreach (var (key, v) in extra)
            {
                var nums = new List<int>();
                int pi = patterns.IndexOf(Pattern(key, nums));
                if (pi < 0) { Var(ms, 0); Str(ms, key); }
                else { Var(ms, (ulong)pi + 1); foreach (int x in nums) Var(ms, (ulong)x); }
                Value(ms, pi < 0 ? 0.0 : PatternBase(bas, keys, patterns[pi]), v, exact);
            }
            return ms.ToArray();
        }

        static bool TryRead(byte[] bytes, Func<int, Genes> baseOf, Func<int, IList<string>> baseNamesOf,
                            out int baseId, out Genes genes, out List<string> names)
        {
            genes = null; names = null;
            int p = 0;
            baseId = (int)ReadVar(bytes, ref p);
            var bas = baseOf(baseId);
            if (bas == null) return false;
            int nn = (int)ReadVar(bytes, ref p);
            if (nn == 0) names = new List<string>(baseNamesOf(baseId) ?? new List<string>());
            else { names = new List<string>(); for (int i = 0; i < nn - 1; i++) names.Add(ReadStr(bytes, ref p)); }

            var keys = SortedKeys(bas);
            genes = bas.Clone();
            int count = (int)ReadVar(bytes, ref p), idx = -1;
            for (int i = 0; i < count; i++)
            {
                idx += (int)ReadVar(bytes, ref p) + 1;
                if (idx < 0 || idx >= keys.Count) return false;
                genes.Put(keys[idx], ReadValue(bytes, ref p, bas[keys[idx]]));
            }
            var patterns = Patterns(keys);
            int ne = (int)ReadVar(bytes, ref p);
            for (int i = 0; i < ne; i++)
            {
                int pi = (int)ReadVar(bytes, ref p);
                string k;
                if (pi == 0) k = ReadStr(bytes, ref p);
                else
                {
                    if (pi - 1 >= patterns.Count) return false;
                    var sb = new System.Text.StringBuilder();
                    foreach (char ch in patterns[pi - 1]) { if (ch == '#') sb.Append(ReadVar(bytes, ref p)); else sb.Append(ch); }
                    k = sb.ToString();
                }
                genes.Put(k, ReadValue(bytes, ref p, pi == 0 ? 0.0 : PatternBase(bas, keys, patterns[pi - 1])));
            }
            return p == bytes.Length;
        }

        /// <summary>A key with every run of digits replaced by #; the numbers go to <paramref name="nums"/>.</summary>
        static string Pattern(string key, List<int> nums)
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < key.Length; i++)
            {
                if (char.IsDigit(key[i]))
                {
                    int j = i; while (j < key.Length && char.IsDigit(key[j])) j++;
                    string run = key.Substring(i, j - i);
                    if (run.Length > 1 && run[0] == '0' || !int.TryParse(run, out int x)) { sb.Append(run); i = j - 1; continue; }   // keep odd numbers as text
                    nums?.Add(x); sb.Append('#'); i = j - 1;
                }
                else sb.Append(key[i]);
            }
            return sb.ToString();
        }

        /// <summary>The base value of the first base key with this pattern: the reference a new gene's value is rounded against.</summary>
        static double PatternBase(Genes bas, List<string> sortedKeys, string pattern)
        {
            foreach (var k in sortedKeys) if (Pattern(k, null) == pattern) return bas[k];
            return 0.0;
        }

        static List<string> Patterns(List<string> sortedKeys)
        {
            var set = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var k in sortedKeys) set.Add(Pattern(k, null));
            return new List<string>(set);
        }

        static bool SameNames(IList<string> a, IList<string> b)
        {
            if (a == null || a.Count == 0) return true;
            if (b == null || a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if ((a[i] ?? "") != (b[i] ?? "")) return false;
            return true;
        }

        // A value: the low bits of its varint say how it is kept.
        //   ...0: ratio to the reference, in steps of 2^(1/24)        ..01: a whole number
        //   .011: sign and size on a log scale, steps of 2^(1/24)    .111: exact (8 bytes follow)
        static void Value(Stream s, double b, double v, bool exact)
        {
            if (!exact && v == Math.Round(v) && Math.Abs(v) < (1 << 24)) { Var(s, (ZigZag((long)v) << 2) | 1); return; }
            if (!exact && b != 0.0 && v != 0.0 && Math.Sign(b) == Math.Sign(v))
            {
                double q = Math.Round(Math.Log(v / b, 2.0) / RatioStep);
                if (Math.Abs(q) < (1 << 20)) { Var(s, ZigZag((long)q) << 1); return; }
            }
            if (!exact && v != 0.0)
            {
                double q = Math.Round(Math.Log(Math.Abs(v), 2.0) / RatioStep);
                if (Math.Abs(q) < (1 << 20)) { Var(s, (((ZigZag((long)q) << 1) | (v < 0 ? 1UL : 0UL)) << 3) | 3); return; }
            }
            Var(s, 7);
            s.Write(BitConverter.GetBytes(v), 0, 8);
        }

        static double ReadValue(byte[] d, ref int p, double b)
        {
            ulong code = ReadVar(d, ref p);
            if ((code & 1) == 0) return (double)(float)(b * Math.Pow(2.0, UnZigZag(code >> 1) * RatioStep));
            if ((code & 3) == 1) return UnZigZag(code >> 2);
            if ((code & 7) == 3)
            {
                ulong rest = code >> 3;
                double mag = Math.Pow(2.0, UnZigZag(rest >> 1) * RatioStep);
                return (double)(float)((rest & 1) == 1 ? -mag : mag);
            }
            double v = BitConverter.ToDouble(d, p); p += 8;
            return v;
        }

        static ulong ZigZag(long v) => (ulong)((v << 1) ^ (v >> 63));
        static long UnZigZag(ulong v) => (long)(v >> 1) ^ -(long)(v & 1);

        static void Var(Stream s, ulong v)
        {
            while (v >= 0x80) { s.WriteByte((byte)(v | 0x80)); v >>= 7; }
            s.WriteByte((byte)v);
        }

        static ulong ReadVar(byte[] d, ref int p)
        {
            ulong v = 0; int shift = 0;
            while (true)
            {
                byte b = d[p++];
                v |= (ulong)(b & 0x7F) << shift;
                if (b < 0x80) return v;
                shift += 7;
                if (shift > 63) throw new FormatException("varint too long");
            }
        }

        static void Str(Stream s, string t)
        {
            var b = System.Text.Encoding.UTF8.GetBytes(t);
            Var(s, (ulong)b.Length);
            s.Write(b, 0, b.Length);
        }

        static string ReadStr(byte[] d, ref int p)
        {
            int n = (int)ReadVar(d, ref p);
            if (n < 0 || p + n > d.Length) throw new FormatException("string too long");
            string t = System.Text.Encoding.UTF8.GetString(d, p, n);
            p += n;
            return t;
        }

        // ---------------- Text ----------------

        static string Pack(byte[] raw)
        {
            byte[] best = raw; byte flag = 0;
            using (var ms = new MemoryStream())
            {
                using (var z = new DeflateStream(ms, System.IO.Compression.CompressionLevel.Optimal, true)) z.Write(raw, 0, raw.Length);
                if (ms.Length < raw.Length) { best = ms.ToArray(); flag = 1; }
            }
            var all = new byte[best.Length + 1];
            all[0] = flag;
            Buffer.BlockCopy(best, 0, all, 1, best.Length);
            return Convert.ToBase64String(all).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        static byte[] Unpack(string s)
        {
            s = s.Trim().Replace('-', '+').Replace('_', '/').Replace("\n", "").Replace("\r", "").Replace(" ", "");
            while (s.Length % 4 != 0) s += "=";
            var all = Convert.FromBase64String(s);
            if (all.Length == 0) throw new FormatException("empty");
            var body = new byte[all.Length - 1];
            Buffer.BlockCopy(all, 1, body, 0, body.Length);
            if (all[0] == 0) return body;
            if (all[0] != 1) throw new FormatException("unknown packing");
            using var input = new MemoryStream(body);
            using var z = new DeflateStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            z.CopyTo(output);
            return output.ToArray();
        }
    }
}
