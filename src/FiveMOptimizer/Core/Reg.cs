using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Win32;

namespace FiveMOptimizer.Core
{
    public sealed class RegState
    {
        public bool Existed;
        public RegistryValueKind Kind;
        public object Value;     // ค่าดิบจาก registry (int / long / string / string[] / byte[])
    }

    /// <summary>registry ระดับล่าง (64-bit view เสมอ) — path รูปแบบ HKLM\... / HKCU\...</summary>
    public static class Reg
    {
        public const string HKLM = "HKLM";
        public const string HKCU = "HKCU";

        public static void Split(string path, out RegistryKey hiveKey, out string sub)
        {
            int i = path.IndexOf('\\');
            string hive = (i < 0 ? path : path.Substring(0, i)).TrimEnd(':').ToUpperInvariant();
            sub = i < 0 ? "" : path.Substring(i + 1);
            RegistryHive h;
            switch (hive)
            {
                case "HKLM": case "HKEY_LOCAL_MACHINE": h = RegistryHive.LocalMachine; break;
                case "HKCU": case "HKEY_CURRENT_USER": h = RegistryHive.CurrentUser; break;
                default: throw new FmoException("hive ไม่รองรับ: " + hive);
            }
            hiveKey = RegistryKey.OpenBaseKey(h, RegistryView.Registry64);
        }

        public static RegistryKey Open(string path, bool writable = false)
        {
            Split(path, out var hk, out var sub);
            using (hk) return sub.Length == 0 ? hk : hk.OpenSubKey(sub, writable);
        }

        public static RegistryKey Create(string path)
        {
            Split(path, out var hk, out var sub);
            using (hk) return hk.CreateSubKey(sub, true);
        }

        public static bool KeyExists(string path)
        {
            using (var k = Open(path)) return k != null;
        }

        public static string[] SubKeys(string path)
        {
            using (var k = Open(path)) return k?.GetSubKeyNames() ?? new string[0];
        }

        public static object Get(string path, string name)
        {
            using (var k = Open(path)) return k?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        }

        public static RegState GetState(string path, string name)
        {
            using (var k = Open(path))
            {
                if (k == null || !k.GetValueNames().Contains(name, StringComparer.OrdinalIgnoreCase)) return new RegState { Existed = false };
                return new RegState
                {
                    Existed = true,
                    Kind = k.GetValueKind(name),
                    Value = k.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames)
                };
            }
        }

        public static RegistryValueKind ParseKind(string t)
        {
            switch ((t ?? "DWord").ToLowerInvariant())
            {
                case "dword": return RegistryValueKind.DWord;
                case "qword": return RegistryValueKind.QWord;
                case "string": case "sz": return RegistryValueKind.String;
                case "expandstring": return RegistryValueKind.ExpandString;
                case "multistring": return RegistryValueKind.MultiString;
                case "binary": return RegistryValueKind.Binary;
                default: throw new FmoException("ชนิด registry ไม่รู้จัก: " + t);
            }
        }

        /// <summary>แปลงค่าให้ตรงชนิด — DWord > 2^31 (0xFFFFFFFF, 0x80000001) เป็น Int32 ติดลบ</summary>
        public static object Normalize(RegistryValueKind kind, object v)
        {
            switch (kind)
            {
                case RegistryValueKind.DWord:
                    {
                        long l = ToLong(v);
                        if (l < int.MinValue || l > uint.MaxValue) throw new FmoException($"ค่า DWord เกินช่วง: {l}");
                        return unchecked((int)(uint)(l & 0xFFFFFFFFL));
                    }
                case RegistryValueKind.QWord:
                    {
                        if (v is ulong ul) return unchecked((long)ul);
                        if (v is string s && ulong.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong u2)) return unchecked((long)u2);
                        return ToLong(v);
                    }
                case RegistryValueKind.Binary:
                    {
                        if (v is byte[] b) return b;
                        if (v is IEnumerable e && !(v is string)) return e.Cast<object>().Select(x => (byte)ToLong(x)).ToArray();
                        throw new FmoException("ค่า Binary ต้องเป็น array ของ byte");
                    }
                case RegistryValueKind.MultiString:
                    {
                        if (v is string[] sa) return sa;
                        if (v is IEnumerable e && !(v is string)) return e.Cast<object>().Select(x => Convert.ToString(x, CultureInfo.InvariantCulture)).ToArray();
                        return new[] { Convert.ToString(v, CultureInfo.InvariantCulture) };
                    }
                default:
                    if (v is bool bb) return bb ? "1" : "0";
                    return Convert.ToString(v, CultureInfo.InvariantCulture) ?? "";
            }
        }

        public static long ToLong(object v)
        {
            switch (v)
            {
                case null: return 0;
                case bool b: return b ? 1 : 0;
                case int i: return i;
                case long l: return l;
                case uint u: return u;
                case ulong ul: return unchecked((long)ul);
                case byte by: return by;
                case short sh: return sh;
                case ushort us: return us;
                case double d: return (long)d;
                case decimal m: return (long)m;
                case string s:
                    s = s.Trim();
                    if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) return Convert.ToInt64(s.Substring(2), 16);
                    if (long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out long r)) return r;
                    if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double dd)) return (long)dd;
                    throw new FmoException($"ไม่ใช่ตัวเลข: '{s}'");
                default: return Convert.ToInt64(v, CultureInfo.InvariantCulture);
            }
        }

        /// <summary>เทียบค่า (ชนิดต้องตรง, string เทียบแบบ case-sensitive)</summary>
        public static bool Equal(RegState st, RegistryValueKind kind, object want)
        {
            if (!st.Existed) return false;
            if (st.Kind != kind) return false;
            object w = Normalize(kind, want);
            switch (kind)
            {
                case RegistryValueKind.DWord: return Convert.ToInt32(st.Value) == (int)w;
                case RegistryValueKind.QWord: return Convert.ToInt64(st.Value) == (long)w;
                case RegistryValueKind.Binary: return ((byte[])st.Value ?? new byte[0]).SequenceEqual((byte[])w);
                case RegistryValueKind.MultiString: return ((string[])st.Value ?? new string[0]).SequenceEqual((string[])w, StringComparer.Ordinal);
                default: return string.Equals(Convert.ToString(st.Value, CultureInfo.InvariantCulture), (string)w, StringComparison.Ordinal);
            }
        }

        public static void Write(string path, string name, RegistryValueKind kind, object value)
        {
            using (var k = Create(path))
            {
                if (k == null) throw new FmoException("สร้าง key ไม่ได้: " + path);
                k.SetValue(name, Normalize(kind, value), kind);
            }
        }

        /// <summary>ลบ value ด้วย .NET (ไม่ตีความ [ ] * ? เป็น wildcard)</summary>
        public static void DeleteValue(string path, string name)
        {
            using (var k = Open(path, true))
            {
                if (k == null) return;
                if (k.GetValueNames().Contains(name, StringComparer.OrdinalIgnoreCase)) k.DeleteValue(name, false);
            }
        }

        public static string Display(object v)
        {
            switch (v)
            {
                case null: return "(ไม่มี)";
                case byte[] b: return string.Join(" ", b.Select(x => x.ToString("X2", CultureInfo.InvariantCulture)));
                case string[] sa: return string.Join(",", sa);
                case int i: return ((uint)i).ToString(CultureInfo.InvariantCulture);
                case IEnumerable e when !(v is string): return string.Join(",", e.Cast<object>());
                default: return Convert.ToString(v, CultureInfo.InvariantCulture);
            }
        }
    }
}
