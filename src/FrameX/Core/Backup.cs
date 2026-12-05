using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Win32;

namespace FrameX.Core
{
    /// <summary>
    /// backup session: เก็บค่าเดิมก่อนแก้ (registry / service / file / undo action ที่ whitelist ไว้)
    /// ไฟล์ backup ไม่เก็บคำสั่ง shell ดิบ — restore ทำได้เฉพาะ action ที่รู้จัก พร้อม validate ค่า
    /// </summary>
    public static class Backup
    {
        private static List<JObj> _session;
        private static HashSet<string> _seen;
        public static string SessionId { get; private set; }
        public static bool Active => _session != null;

        public static string Dir => Path.Combine(Fmo.Root, "backups");

        public static void Start()
        {
            _session = new List<JObj>();
            _seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string id = DateTime.Now.ToString("yyyyMMdd_HHmmss", Fmo.IC);
            string cand = id; int n = 0;
            while (File.Exists(Path.Combine(Dir, $"backup_{cand}.json")) || File.Exists(Path.Combine(Dir, $"restored_{cand}.json"))) { n++; cand = $"{id}_{n}"; }
            SessionId = cand;
        }

        /// <summary>true เมื่อ target นี้ยังไม่เคย backup ใน session นี้</summary>
        public static bool FirstTouch(string key)
        {
            if (_seen == null) return false;
            return _seen.Add(key);
        }

        public static void Add(JObj item)
        {
            if (Fmo.CurrentTweak != null && !item.Contains("Tweak")) item["Tweak"] = Fmo.CurrentTweak;
            if (_session != null && !Fmo.DryRun) _session.Add(item);
        }

        public static JObj Item(string kind, params object[] kv)
        {
            var o = new JObj { ["Kind"] = kind };
            for (int i = 0; i + 1 < kv.Length; i += 2) o[(string)kv[i]] = kv[i + 1];
            return o;
        }

        public static JObj Action(string action, params object[] kv)
        {
            var o = Item("Action", kv);
            o["Action"] = action;
            return o;
        }

        /// <summary>เขียนไฟล์ backup (atomic) — keep=true เขียนระหว่างทางโดยยังไม่ปิด session</summary>
        public static string Save(IEnumerable<string> appliedTweaks, bool keep)
        {
            var s = _session;
            if (!keep) { _session = null; _seen = null; Fmo.CurrentTweak = null; }
            if (s == null || s.Count == 0) return null;
            string file = Path.Combine(Dir, $"backup_{SessionId}.json");
            var obj = new JObj
            {
                ["Created"] = DateTime.Now.ToString("s", Fmo.IC),
                ["Computer"] = Environment.MachineName,
                ["User"] = Fmo.CurrentUser(),
                ["OS"] = $"{Fmo.Win.OSName} build {Fmo.Win.Build}",
                ["App"] = typeof(Backup).Assembly.GetName().Version.ToString(),
                ["Tweaks"] = appliedTweaks.Cast<object>().ToList(),
                ["Items"] = s.Cast<object>().ToList()
            };
            Json.WriteFile(file, obj);
            if (!Integrity.InProtectedDir(file)) Integrity.Sign(file);   // โหมด portable: เซ็นกันไฟล์ถูกแก้
            return file;
        }

        public static List<FileInfo> List()
        {
            if (!Directory.Exists(Dir)) return new List<FileInfo>();
            return new DirectoryInfo(Dir).GetFiles("backup_*.json").OrderByDescending(f => f.Name, StringComparer.Ordinal).ToList();
        }

        // ================================================================ registry backup item
        public static JObj RegItem(string path, string name, RegState st)
        {
            var it = Item("Registry", "Path", path, "Name", name, "Existed", st.Existed);
            if (!st.Existed) return it;
            it["Type"] = st.Kind.ToString();
            switch (st.Value)
            {
                case string s: it["ValueB64"] = new List<object> { B64(s) }; break;
                case string[] sa: it["ValueB64"] = sa.Select(x => (object)B64(x)).ToList(); break;
                case byte[] b: it["Value"] = b.Select(x => (object)(long)x).ToList(); break;
                case int i: it["Value"] = (long)(uint)i; break;
                case long l: it["Value"] = l; break;
                default: it["Value"] = Convert.ToString(st.Value, Fmo.IC); break;
            }
            return it;
        }

        private static string B64(string s) => Convert.ToBase64String(Encoding.UTF8.GetBytes(s ?? ""));
        private static string UnB64(object s) => Encoding.UTF8.GetString(Convert.FromBase64String(Convert.ToString(s, Fmo.IC)));

        public static void RestoreReg(JObj i)
        {
            string path = i.Str("Path"), name = i.Str("Name") ?? "";
            if (string.IsNullOrEmpty(path) || !(path.StartsWith("HKLM\\", StringComparison.OrdinalIgnoreCase) || path.StartsWith("HKCU\\", StringComparison.OrdinalIgnoreCase)))
                throw new FmoException("path registry ไม่ถูกต้อง: " + path);
            if (i["Existed"] is bool ex && ex)
            {
                var kind = (RegistryValueKind)Enum.Parse(typeof(RegistryValueKind), i.Str("Type"), true);
                object val;
                if (i["ValueB64"] is List<object> b64)
                {
                    var strs = b64.Select(UnB64).ToArray();
                    val = kind == RegistryValueKind.MultiString ? (object)strs : strs.FirstOrDefault() ?? "";
                }
                else val = i["Value"];
                Reg.Write(path, name, kind, val);
            }
            else Reg.DeleteValue(path, name);
        }

        // ================================================================ restore
        public static void RestoreItem(JObj i)
        {
            switch (i.Str("Kind"))
            {
                case "Registry":
                    RestoreReg(i);
                    Fmo.Log($"  reg  {i.Str("Path")}\\{i.Str("Name")} -> {((i["Existed"] as bool?) == true ? "ค่าเดิม" : "(ลบ)")}");
                    break;
                case "Service":
                    Ops.RestoreService(i.Str("Name"), i.Str("Mode"));
                    Fmo.Log($"  svc  {i.Str("Name")} -> {i.Str("Mode")}");
                    break;
                case "File":
                    {
                        string copy = i.Str("Copy"), dest = i.Str("Path");
                        string bdir = Path.GetFullPath(Path.Combine(Dir, "files")).TrimEnd('\\') + "\\";
                        // backup ก่อน 2.2 เก็บ path เต็มของโฟลเดอร์เดิม (Program Files\5M Optimizer\backups\files) — ไฟล์ถูกย้ายมาแล้ว ใช้ชื่อไฟล์เดียวกันในโฟลเดอร์ปัจจุบัน
                        if (copy != null && !Path.GetFullPath(copy).StartsWith(bdir, StringComparison.OrdinalIgnoreCase)
                            && (Path.GetDirectoryName(Path.GetFullPath(copy)) ?? "").EndsWith("\\backups\\files", StringComparison.OrdinalIgnoreCase))
                            copy = Path.Combine(bdir, Path.GetFileName(copy));
                        if (copy == null || !Path.GetFullPath(copy).StartsWith(bdir, StringComparison.OrdinalIgnoreCase)) throw new FmoException("ไฟล์สำรองต้องอยู่ใน backups\\files");
                        if (!Ops.IsAllowedRestoreFile(dest)) throw new FmoException("ไม่อนุญาตให้กู้คืนไฟล์ไปที่ " + dest);
                        var fi = new FileInfo(dest);
                        if (fi.Exists && fi.IsReadOnly) fi.IsReadOnly = false;
                        File.Copy(copy, dest, true);
                        Fmo.Log("  file " + dest);
                        break;
                    }
                case "Action":
                    Ops.RestoreAction(i);
                    break;
                default: throw new FmoException("kind ไม่รู้จัก: " + i.Str("Kind"));
            }
        }

        public static (int ok, int fail) RestoreItems(IList<JObj> items)
        {
            int ok = 0, fail = 0;
            foreach (var i in items)
            {
                try { RestoreItem(i); ok++; }
                catch (Exception e) { fail++; Fmo.Log("  ล้มเหลว: " + e.Message, LogLevel.ERR); }
            }
            Fmo.Log($"กู้คืนเสร็จ: สำเร็จ {ok} / ล้มเหลว {fail}  (แนะนำให้รีสตาร์ตเครื่อง)", fail == 0 ? LogLevel.OK : LogLevel.WARN);
            return (ok, fail);
        }

        public static List<JObj> ReadItems(string file)
        {
            // กู้คืนรันด้วยสิทธิ์ admin -> ไม่ทำตามไฟล์ที่อาจถูกโปรแกรมอื่นแก้ (ไฟล์นอก Program Files ต้องมีลายเซ็นถูกต้อง)
            if (!Integrity.Trusted(file))
                throw new FmoException("ไม่กู้คืนจากไฟล์นี้: ไม่มีลายเซ็นของโปรแกรมหรือไฟล์ถูกแก้ไข (" + Path.GetFileName(file) + ") — ถ้าเป็นไฟล์เก่าจริง ให้คัดลอกไปไว้ใน " + Path.Combine(Fmo.InstallDir, "backups") + " แล้วกู้คืนจากโปรแกรมที่ติดตั้ง");
            var d = Json.ReadFile(file) as JObj ?? throw new FmoException("อ่านไฟล์ backup ไม่ได้: " + file);
            return (d["Items"] as List<object> ?? new List<object>()).OfType<JObj>().ToList();
        }

        public static bool RestoreFile(string file)
        {
            if (string.Equals(file, "latest", StringComparison.OrdinalIgnoreCase))
            {
                var f = List().FirstOrDefault();
                if (f == null) { Fmo.Log("ไม่พบไฟล์ backup", LogLevel.ERR); return false; }
                file = f.FullName;
            }
            if (!File.Exists(file)) { Fmo.Log("ไม่พบไฟล์ " + file, LogLevel.ERR); return false; }
            Fmo.Log("กู้คืนจาก " + file, LogLevel.HEAD);
            var items = ReadItems(file);
            items.Reverse();
            var (_, fail) = RestoreItems(items);
            try { Tweaks.Drift.Forget(((Json.ReadFile(file) as JObj)?["Tweaks"] as List<object> ?? new List<object>()).Select(x => Convert.ToString(x, Fmo.IC))); } catch { }
            // เปลี่ยนชื่อเป็น restored_* : ไม่นับเป็น 'ค่าเดิม' ตอนย้อนทีละรายการอีก (ยังเปิดกู้คืนซ้ำได้)
            string leaf = Path.GetFileName(file);
            if (leaf.StartsWith("backup_", StringComparison.OrdinalIgnoreCase))
            {
                try { Integrity.MoveWithSig(file, Path.Combine(Path.GetDirectoryName(file), "restored_" + leaf.Substring(7))); } catch { }
            }
            return fail == 0;
        }

        public static string ItemKey(JObj i)
        {
            switch (i.Str("Kind"))
            {
                case "Registry": return ("REG|" + i.Str("Path") + "|" + i.Str("Name")).ToLowerInvariant();
                case "Service": return ("SVC|" + i.Str("Name")).ToLowerInvariant();
                case "File": return ("FILE|" + i.Str("Path")).ToLowerInvariant();
                default:
                    return string.Join("|", new[] { "ACT", i.Str("Action"), i.Str("Name"), i.Str("Guid"), i.Str("Path"), i.Str("Adapter"), i.Str("TaskPath"), i.Str("TaskName") }).ToLowerInvariant();
            }
        }

        /// <summary>ย้อนเฉพาะ tweak เดียว: ใช้ค่าเก่าสุดของแต่ละจุดจากทุกไฟล์ backup (= ค่าก่อนโปรแกรมแตะครั้งแรก)</summary>
        public static bool RevertTweak(string id)
        {
            var files = List(); files.Reverse();   // เก่า -> ใหม่
            var seen = new HashSet<string>();
            var items = new List<JObj>();
            foreach (var f in files)
            {
                List<JObj> its;
                try { its = ReadItems(f.FullName); }
                catch (Exception e) { Fmo.Log($"  อ่าน {f.Name} ไม่ได้ ({e.Message}) — ค่าที่ย้อนอาจไม่ใช่ค่าเดิมแท้", LogLevel.WARN); continue; }
                foreach (var i in its)
                {
                    if (i.Str("Tweak") != id) continue;
                    if (seen.Add(ItemKey(i))) items.Add(i);
                }
            }
            if (items.Count == 0) { Fmo.Log($"ไม่พบข้อมูล backup ของ '{id}' (ยังไม่เคย apply หรือเป็นงานครั้งเดียวที่ไม่ต้องย้อน)", LogLevel.WARN); return false; }
            Fmo.Log($"ย้อนกลับ '{id}' ({items.Count} จุด) เป็นค่าก่อนใช้โปรแกรม", LogLevel.HEAD);
            if (items.Any(x => x.Str("Kind") == "File")) Fmo.Log("  หมายเหตุ: ไฟล์จะกลับเป็นสำเนาแรกก่อนโปรแกรมแตะ (ค่าที่แก้เองในเกมหลังจากนั้นจะหาย)", LogLevel.WARN);
            items.Reverse();
            var (_, fail) = RestoreItems(items);
            Tweaks.Drift.Forget(new[] { id });
            return fail == 0;
        }
    }
}
