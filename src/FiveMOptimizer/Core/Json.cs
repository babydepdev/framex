using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace FiveMOptimizer.Core
{
    /// <summary>JSON object ที่คงลำดับ key ตามที่อ่าน/ใส่ (Dictionary ของ .NET Framework คงลำดับถ้าไม่ลบ แต่ไม่รับประกัน จึงเก็บลำดับเอง)</summary>
    public sealed class JObj : IEnumerable<KeyValuePair<string, object>>
    {
        private readonly Dictionary<string, object> _map = new Dictionary<string, object>(StringComparer.Ordinal);
        private readonly List<string> _keys = new List<string>();

        public object this[string key]
        {
            get { object v; return _map.TryGetValue(key, out v) ? v : null; }
            set { if (!_map.ContainsKey(key)) _keys.Add(key); _map[key] = value; }
        }
        public bool Contains(string key) => _map.ContainsKey(key);
        public bool Remove(string key) { if (!_map.Remove(key)) return false; _keys.Remove(key); return true; }
        public IList<string> Keys => _keys.AsReadOnly();
        public int Count => _keys.Count;

        public IEnumerator<KeyValuePair<string, object>> GetEnumerator()
        {
            foreach (var k in _keys) yield return new KeyValuePair<string, object>(k, _map[k]);
        }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public JObj Obj(string key) => this[key] as JObj;
        public string Str(string key) => this[key] == null ? null : Convert.ToString(this[key], CultureInfo.InvariantCulture);

        /// <summary>deep copy</summary>
        public JObj Clone() => (JObj)Json.DeepCopy(this);
    }

    public static class Json
    {
        // ----------------------------------------------------------- parse
        public static object Parse(string text)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            if (text.Length > 0 && text[0] == '﻿') text = text.Substring(1);
            var p = new Parser(text);
            p.Ws();
            var v = p.Value();
            p.Ws();
            if (!p.End) throw p.Err("มีข้อมูลเกินหลังจบ JSON");
            return v;
        }

        /// <summary>แปลงเป็นตัวเลขแบบไม่ throw (ไฟล์ประวัติเสีย/ถูกแก้ ไม่ทำให้โปรแกรมล่ม)</summary>
        public static double Num(object v, double def = 0)
        {
            try { if (v == null) return def; double d = Convert.ToDouble(v, System.Globalization.CultureInfo.InvariantCulture); return double.IsNaN(d) || double.IsInfinity(d) ? def : d; }
            catch { return def; }
        }

        public static object ReadFile(string path)
        {
            if (new FileInfo(path).Length > 16L * 1024 * 1024) throw new FormatException("ไฟล์ JSON ใหญ่ผิดปกติ (>16 MB): " + Path.GetFileName(path));
            return Parse(File.ReadAllText(path, Encoding.UTF8));
        }

        private sealed class Parser
        {
            private const int MaxDepth = 64;
            private readonly string s; private int i, depth;
            public Parser(string s) { this.s = s; }
            public bool End => i >= s.Length;
            public FormatException Err(string m)
            {
                int line = 1; for (int k = 0; k < Math.Min(i, s.Length); k++) if (s[k] == '\n') line++;
                return new FormatException($"JSON ไม่ถูกต้อง (บรรทัด {line}): {m}");
            }
            public void Ws() { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }
            public object Value()
            {
                if (End) throw Err("ข้อมูลจบก่อนเวลา");
                char c = s[i];
                    if (c == '{' || c == '[')
                {
                    // กัน JSON ซ้อนลึกผิดปกติ -> StackOverflow (จับ exception ไม่ได้ โปรแกรมปิดทันที)
                    if (++depth > MaxDepth) throw Err("ซ้อนกันลึกเกินไป");
                    try { return c == '{' ? (object)Object() : Array(); } finally { depth--; }
                }
                if (c == '"') return String();
                if (c == 't' && Lit("true")) return true;
                if (c == 'f' && Lit("false")) return false;
                if (c == 'n' && Lit("null")) return null;
                if (c == '-' || (c >= '0' && c <= '9')) return Number();
                throw Err($"ไม่รู้จักตัวอักษร '{c}'");
            }
            private bool Lit(string w)
            {
                if (string.CompareOrdinal(s, i, w, 0, w.Length) != 0) return false;
                i += w.Length; return true;
            }
            private JObj Object()
            {
                var o = new JObj(); i++; Ws();
                if (i < s.Length && s[i] == '}') { i++; return o; }
                while (true)
                {
                    Ws(); if (End || s[i] != '"') throw Err("ต้องเป็นชื่อ key");
                    string k = String(); Ws();
                    if (End || s[i] != ':') throw Err("ต้องมี ':'"); i++; Ws();
                    o[k] = Value(); Ws();
                    if (End) throw Err("object ไม่ปิด");
                    if (s[i] == ',') { i++; continue; }
                    if (s[i] == '}') { i++; return o; }
                    throw Err("ต้องเป็น ',' หรือ '}'");
                }
            }
            private List<object> Array()
            {
                var a = new List<object>(); i++; Ws();
                if (i < s.Length && s[i] == ']') { i++; return a; }
                while (true)
                {
                    Ws(); a.Add(Value()); Ws();
                    if (End) throw Err("array ไม่ปิด");
                    if (s[i] == ',') { i++; continue; }
                    if (s[i] == ']') { i++; return a; }
                    throw Err("ต้องเป็น ',' หรือ ']'");
                }
            }
            private string String()
            {
                var sb = new StringBuilder(); i++;
                while (true)
                {
                    if (End) throw Err("string ไม่ปิด");
                    char c = s[i++];
                    if (c == '"') return sb.ToString();
                    if (c != '\\') { sb.Append(c); continue; }
                    if (End) throw Err("escape ไม่สมบูรณ์");
                    char e = s[i++];
                    switch (e)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (i + 4 > s.Length) throw Err("\\u ไม่สมบูรณ์");
                            sb.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture)); i += 4; break;
                        default: throw Err($"escape ไม่รู้จัก \\{e}");
                    }
                }
            }
            private object Number()
            {
                int st = i;
                if (s[i] == '-') i++;
                while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.' || s[i] == 'e' || s[i] == 'E' || s[i] == '+' || s[i] == '-')) i++;
                string t = s.Substring(st, i - st);
                if (t.IndexOfAny(new[] { '.', 'e', 'E' }) < 0 && long.TryParse(t, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long l)) return l;
                if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out double d)) return d;
                throw Err($"ตัวเลขไม่ถูกต้อง '{t}'");
            }
        }

        // ----------------------------------------------------------- write
        public static string Serialize(object v, bool indent = true)
        {
            var sb = new StringBuilder();
            Write(sb, v, indent, 0);
            return sb.ToString();
        }

        /// <summary>เขียนแบบ atomic: เขียน .tmp แล้วสลับด้วย File.Replace (ไฟล์เดิมไม่หายถ้าเครื่องดับกลางทาง)</summary>
        public static void WriteFile(string path, object v)
        {
            string full = Path.GetFullPath(path);
            string dir = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = full + ".tmp";
            File.WriteAllText(tmp, Serialize(v), new UTF8Encoding(false));
            if (File.Exists(full)) File.Replace(tmp, full, null);
            else File.Move(tmp, full);
        }

        private static void Nl(StringBuilder sb, bool indent, int depth)
        {
            if (!indent) return;
            sb.Append("\r\n"); sb.Append(' ', depth * 2);
        }

        private static void Write(StringBuilder sb, object v, bool indent, int depth)
        {
            switch (v)
            {
                case null: sb.Append("null"); return;
                case string str: Str(sb, str); return;
                case bool b: sb.Append(b ? "true" : "false"); return;
                case char ch: Str(sb, ch.ToString()); return;
                case JObj o:
                    if (o.Count == 0) { sb.Append("{}"); return; }
                    sb.Append('{'); bool first = true;
                    foreach (var kv in o)
                    {
                        if (!first) sb.Append(','); first = false;
                        Nl(sb, indent, depth + 1); Str(sb, kv.Key); sb.Append(indent ? ": " : ":");
                        Write(sb, kv.Value, indent, depth + 1);
                    }
                    Nl(sb, indent, depth); sb.Append('}'); return;
                case IDictionary d:
                    {
                        var o2 = new JObj(); foreach (DictionaryEntry e in d) o2[Convert.ToString(e.Key, CultureInfo.InvariantCulture)] = e.Value;
                        Write(sb, o2, indent, depth); return;
                    }
                case byte[] bytes:
                    {
                        var l = new List<object>(); foreach (var x in bytes) l.Add((long)x);
                        Write(sb, l, indent, depth); return;
                    }
                case IEnumerable en:
                    {
                        var items = new List<object>(); foreach (var x in en) items.Add(x);
                        if (items.Count == 0) { sb.Append("[]"); return; }
                        bool simple = items.TrueForAll(x => !(x is JObj) && !(x is IDictionary) && !(x is IList));
                        sb.Append('[');
                        for (int k = 0; k < items.Count; k++)
                        {
                            if (k > 0) sb.Append(simple && indent ? ", " : ",");
                            if (!simple) Nl(sb, indent, depth + 1);
                            Write(sb, items[k], indent, depth + 1);
                        }
                        if (!simple) Nl(sb, indent, depth);
                        sb.Append(']'); return;
                    }
                case double dd:
                    if (double.IsNaN(dd) || double.IsInfinity(dd)) { sb.Append("null"); return; }
                    sb.Append(dd.ToString("R", CultureInfo.InvariantCulture)); return;
                case float ff: sb.Append(((double)ff).ToString("R", CultureInfo.InvariantCulture)); return;
                case decimal dm: sb.Append(dm.ToString(CultureInfo.InvariantCulture)); return;
                case DateTime dt: Str(sb, dt.ToString("s", CultureInfo.InvariantCulture)); return;
                case Enum en2: Str(sb, en2.ToString()); return;
                case IFormattable f: sb.Append(f.ToString(null, CultureInfo.InvariantCulture)); return;
                default: Str(sb, v.ToString()); return;
            }
        }

        private static void Str(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        // ----------------------------------------------------------- helpers
        public static object DeepCopy(object v)
        {
            switch (v)
            {
                case JObj o: { var n = new JObj(); foreach (var kv in o) n[kv.Key] = DeepCopy(kv.Value); return n; }
                case string _: return v;
                case IList l: { var n = new List<object>(); foreach (var x in l) n.Add(DeepCopy(x)); return n; }
                default: return v;
            }
        }
    }
}
