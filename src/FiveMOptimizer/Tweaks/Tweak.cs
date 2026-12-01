using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using FiveMOptimizer.Core;
using Microsoft.Win32;

namespace FiveMOptimizer.Tweaks
{
    public struct RegEntry
    {
        public string Path, Name;
        public RegistryValueKind Kind;
        public object Value;
        public RegEntry(string path, string name, RegistryValueKind kind, object value) { Path = path; Name = name; Kind = kind; Value = value; }
    }

    /// <summary>throw ภายใน Apply เพื่อให้ผลเป็น Skipped (ไม่ใช่ Failed) เช่น ไม่พบ FiveM / เป็นโน้ตบุ๊ก</summary>
    public sealed class SkipException : Exception { public SkipException(string m) : base(m) { } }

    public sealed class Tweak
    {
        public string Id, Category, Name, Desc;
        public string Risk = "Low";      // Low / Medium / High
        public bool Reboot;
        public string OS = "All";        // All / 10 / 11
        public JObj Params = new JObj();
        public Func<P, IEnumerable<RegEntry>> Registry;
        public Action<P> Apply;
        public Func<P, bool> Test;

        public bool Supported(WinInfo w) => OS == "11" ? w.IsWin11 : OS == "10" ? !w.IsWin11 : true;
    }

    /// <summary>ตัวอ่าน params แบบทนทาน (ค่าจาก JSON / GUI อาจเป็น string)</summary>
    public sealed class P
    {
        public readonly JObj Map;
        public P(JObj m) { Map = m ?? new JObj(); }
        public object this[string k] => Map[k];
        public bool Has(string k) => Map.Contains(k) && Map[k] != null && !(Map[k] is string s && s.Trim() == "");

        public static bool ToBool(object v)
        {
            switch (v)
            {
                case null: return false;
                case bool b: return b;
                case string s: s = s.Trim().ToLowerInvariant(); return s == "true" || s == "1" || s == "yes" || s == "on";
                default: try { return Convert.ToDouble(v, CultureInfo.InvariantCulture) != 0; } catch { return false; }
            }
        }
        public bool Bool(string k) => ToBool(Map[k]);
        public long Long(string k) { try { return Reg.ToLong(Map[k]); } catch { throw new FmoException($"ค่า {k} ต้องเป็นตัวเลข (ได้ '{Map[k]}')"); } }
        public int Int(string k) => (int)Long(k);
        public double Dbl(string k)
        {
            var v = Map[k];
            if (v is string s) { if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double d)) return d; throw new FmoException($"ค่า {k} ต้องเป็นตัวเลข (ได้ '{s}')"); }
            return v == null ? 0 : Convert.ToDouble(v, CultureInfo.InvariantCulture);
        }
        public string Str(string k) => Map[k] == null ? "" : (Map[k] is bool b ? (b ? "true" : "false") : Convert.ToString(Map[k], CultureInfo.InvariantCulture));
        public List<string> List(string k)
        {
            var v = Map[k];
            if (v == null) return new List<string>();
            if (v is string s) return s.Split(new[] { ',', '\n', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x != "").ToList();
            if (v is IEnumerable e) return e.Cast<object>().Where(x => x != null).Select(x => Convert.ToString(x, CultureInfo.InvariantCulture).Trim()).Where(x => x != "").ToList();
            return new List<string> { Convert.ToString(v, CultureInfo.InvariantCulture) };
        }
        public JObj Obj(string k) => Map[k] as JObj ?? new JObj();
    }

    public static class Engine
    {
        public static readonly JObj Categories = new JObj
        {
            ["Power"] = "พลังงาน / CPU",
            ["Game"] = "เกม / Scheduler",
            ["FiveM"] = "FiveM เฉพาะ",
            ["Input"] = "เมาส์ / คีย์บอร์ด",
            ["Gpu"] = "GPU / Driver / Interrupt",
            ["Network"] = "เครือข่าย / Ping",
            ["System"] = "ระบบ Windows / Background",
            ["Cpu"] = "CPU / Security trade-off",
            ["Booster"] = "Game Booster (กดก่อนเล่น)",
            ["Auto"] = "อัตโนมัติ / ตั้งเวลา",
        };

        public static Tweak Get(string id) => Catalog.All.FirstOrDefault(t => t.Id == id);

        /// <summary>รวม default ของ tweak กับค่าที่ผู้ใช้กำหนด (deep copy; dictionary merge 1 ชั้น; แปลง "true"/"false"/"123" ตามชนิดของ default)</summary>
        public static JObj MergeParams(Tweak t, JObj over)
        {
            var p = t.Params.Clone();
            if (over == null) return p;
            foreach (var kv in over)
            {
                object def = p[kv.Key], ov = kv.Value;
                if (def is JObj dj && ov is JObj oj) { foreach (var x in oj) dj[x.Key] = Json.DeepCopy(x.Value); continue; }
                if (def is bool && !(ov is bool)) { p[kv.Key] = P.ToBool(ov); continue; }   // [bool]"false" = True ใน PowerShell — แปลงให้ถูก
                if ((def is long || def is double) && ov is string s && s.Trim() != "")
                {
                    if (def is long && long.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long l)) { p[kv.Key] = l; continue; }
                    if (double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double d)) { p[kv.Key] = def is long && d == Math.Floor(d) ? (object)(long)d : d; continue; }
                }
                if (def is IList && ov is string ls) { p[kv.Key] = new P(new JObj { ["x"] = ls }).List("x").Cast<object>().ToList(); continue; }
                p[kv.Key] = Json.DeepCopy(ov);
            }
            return p;
        }

        public static string Invoke(Tweak t, JObj parms)
        {
            Fmo.CurrentTweak = t.Id;
            Fmo.Log($"▶ {t.Name}  [{t.Id}]", LogLevel.HEAD);
            if (!t.Supported(Fmo.Win)) { Fmo.Log($"  ข้าม: รองรับเฉพาะ Windows {t.OS}", LogLevel.WARN); return "Skipped"; }
            var p = new P(parms);
            int errors = 0;
            try
            {
                if (t.Registry != null)
                {
                    foreach (var e in t.Registry(p).ToList())
                    {
                        try { Ops.SetReg(e.Path, e.Name, e.Kind, e.Value); }
                        catch (Exception ex) { errors++; Fmo.Log($"  {e.Path}\\{e.Name}: {ex.Message}", LogLevel.ERR); }
                    }
                }
                t.Apply?.Invoke(p);
            }
            catch (SkipException s) { Fmo.Log("  ข้าม: " + s.Message, LogLevel.WARN); return errors > 0 ? "Partial" : "Skipped"; }
            catch (Exception ex) { Fmo.Log("  ล้มเหลว: " + Unwrap(ex).Message, LogLevel.ERR); return "Failed"; }
            return errors > 0 ? "Partial" : "OK";
        }

        public static Exception Unwrap(Exception e)
        {
            while ((e is TargetInvocationException || e is AggregateException) && e.InnerException != null) e = e.InnerException;
            return e;
        }

        public const string StOn = "ใช้แล้ว", StPartial = "บางส่วน", StOff = "ยังไม่ใช้", StNA = "ไม่รองรับ", StNone = "-";

        /// <summary>ตรวจสถานะ — Registry block รันด้วย DryRun = true และไม่เขียน log</summary>
        public static string State(Tweak t, JObj parms)
        {
            if (!t.Supported(Fmo.Win)) return StNA;
            var p = new P(parms);
            bool saveDry = Fmo.DryRun, saveSilent = Fmo.Silent;
            try
            {
                Fmo.DryRun = true;
                Fmo.Silent = true;
                if (t.Test != null) return t.Test(p) ? StOn : StOff;
                if (t.Registry != null)
                {
                    var entries = t.Registry(p).ToList();
                    if (entries.Count == 0) return StNone;
                    int hit = entries.Count(e => Reg.Equal(Reg.GetState(e.Path, e.Name), e.Kind, e.Value));
                    return hit == entries.Count ? StOn : hit > 0 ? StPartial : StOff;
                }
            }
            catch { }
            finally { Fmo.DryRun = saveDry; Fmo.Silent = saveSilent; }
            return StNone;
        }

        // ================================================================ Config
        public static JObj LoadPreset(string name)
        {
            string res = "presets/" + name.ToLowerInvariant() + ".json";
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(res))
            {
                if (s == null) throw new FmoException("ไม่พบ preset " + name);
                using (var r = new StreamReader(s, System.Text.Encoding.UTF8))
                    return Normalize(Json.Parse(r.ReadToEnd()) as JObj);
            }
        }

        public static JObj LoadConfig(string path)
        {
            object o;
            try { o = Json.ReadFile(path); }
            catch (FormatException e) { throw new FmoException(e.Message); }
            return Normalize(o as JObj ?? throw new FmoException("config ต้องเป็น JSON object: " + path));
        }

        public static JObj Normalize(JObj cfg)
        {
            if (cfg == null) throw new FmoException("อ่าน config ไม่ได้");
            if (!(cfg["tweaks"] is JObj)) cfg["tweaks"] = new JObj();
            foreach (var id in cfg.Obj("tweaks").Keys) if (Get(id) == null) Fmo.Log($"config: ไม่รู้จัก tweak '{id}' (ข้าม)", LogLevel.WARN);
            return cfg;
        }

        public static bool Enabled(JObj cfg, string id) => P.ToBool((cfg?.Obj("tweaks")?.Obj(id))?["enabled"]);
        public static JObj ParamsOf(JObj cfg, string id) => Get(id) is Tweak t ? MergeParams(t, cfg?.Obj("tweaks")?.Obj(id)?.Obj("params")) : null;

        /// <summary>config เต็มทุก tweak + ทุก param</summary>
        public static JObj FullConfig(IDictionary<string, bool> enabled, IDictionary<string, JObj> parms, string name, bool restorePoint = true, string fivemPath = "")
        {
            var tw = new JObj();
            foreach (var t in Catalog.All)
            {
                enabled.TryGetValue(t.Id, out bool en);
                parms.TryGetValue(t.Id, out JObj pj);
                tw[t.Id] = new JObj { ["enabled"] = en, ["params"] = pj ?? MergeParams(t, null) };
            }
            return new JObj
            {
                ["name"] = name,
                ["description"] = "สร้างโดย FRAME X",
                ["createRestorePoint"] = restorePoint,
                ["fivemPath"] = fivemPath ?? "",
                ["tweaks"] = tw
            };
        }

        public sealed class ApplyResult
        {
            public JObj Results = new JObj();
            public string BackupFile;
            public bool NeedReboot;
        }

        /// <param name="progress">(ลำดับที่ 1-based, จำนวนทั้งหมด, ชื่อ tweak) — เรียกก่อนเริ่มแต่ละรายการ (จาก background thread)</param>
        public static ApplyResult ApplyConfig(JObj cfg, bool dryRun, bool noRestorePoint = false, Func<bool> cancel = null, Action<int, int, string> progress = null)
        {
            var res = new ApplyResult();
            Fmo.DryRun = dryRun;
            Fmo.FiveMRoot = string.IsNullOrWhiteSpace(cfg.Str("fivemPath")) ? null : cfg.Str("fivemPath");
            var w = Fmo.Win;
            Fmo.Log($"===== FRAME X : {(dryRun ? "DRY RUN (จำลอง ไม่แก้ไขจริง)" : "APPLY")} | {w.OSName} build {w.Build} | config: {cfg.Str("name")} =====", LogLevel.HEAD);
            var selected = Catalog.All.Where(t => Enabled(cfg, t.Id)).ToList();
            if (selected.Count == 0) { Fmo.Log("ไม่ได้เลือก tweak ใด ๆ", LogLevel.WARN); Fmo.DryRun = false; return res; }
            if (!dryRun)
            {
                if (cfg["createRestorePoint"] as bool? != false && !noRestorePoint) RestorePoint.Create();
                Backup.Start();
            }
            try
            {
                for (int idx = 0; idx < selected.Count; idx++)
                {
                    var t = selected[idx];
                    if (cancel != null && cancel()) { Fmo.Log("ยกเลิกโดยผู้ใช้", LogLevel.WARN); break; }
                    try { progress?.Invoke(idx + 1, selected.Count, t.Name); } catch { }
                    string r = Invoke(t, ParamsOf(cfg, t.Id));
                    res.Results[t.Id] = r;
                    if ((r == "OK" || r == "Partial") && t.Reboot) res.NeedReboot = true;
                    // เขียน backup หลังทุก tweak — ถ้าโปรแกรมถูกปิด/ค้างกลางทาง ค่าที่แก้ไปแล้วยังกู้คืนได้
                    if (!dryRun) { var b = Backup.Save(res.Results.Keys, keep: true); if (b != null) res.BackupFile = b; }
                }
            }
            finally
            {
                if (!dryRun) { var b = Backup.Save(res.Results.Keys, keep: false); if (b != null) res.BackupFile = b; }
                Fmo.CurrentTweak = null;
                Fmo.DryRun = false;
                if (!dryRun) Drift.Record(res.Results, id => ParamsOf(cfg, id));
            }
            var sum = res.Results.GroupBy(x => (string)x.Value).Select(g => $"{g.Key}={g.Count()}");
            Fmo.Log($"===== เสร็จสิ้น: {string.Join(", ", sum)} =====", res.Results.Any(x => (string)x.Value == "Failed") ? LogLevel.WARN : LogLevel.OK);
            if (res.BackupFile != null) Fmo.Log($"ไฟล์ backup: {res.BackupFile}  (ใช้ปุ่ม 'กู้คืน' หรือ -Restore latest)", LogLevel.OK);
            if (res.NeedReboot && !dryRun) Fmo.Log("มีการตั้งค่าที่ต้องรีสตาร์ทเครื่องเพื่อให้มีผลเต็มที่", LogLevel.WARN);
            return res;
        }

        /// <summary>รันงานครั้งเดียว (ล้าง cache / กราฟิก) พร้อม backup ถ้ามี</summary>
        public static string RunSingle(string id, JObj over, bool dryRun)
        {
            var t = Get(id);
            Fmo.DryRun = dryRun;
            if (!dryRun) Backup.Start();
            string r;
            var merged = MergeParams(t, over);
            try { r = Invoke(t, merged); }
            finally
            {
                if (!dryRun) { var b = Backup.Save(new[] { id }, keep: false); if (b != null) Fmo.Log("backup: " + b, LogLevel.OK); }
                Fmo.DryRun = false; Fmo.CurrentTweak = null;
            }
            if (!dryRun) Drift.Record(new JObj { [id] = r }, _ => merged);
            return r;
        }

        /// <summary>Game Booster: รัน tweak หมวด Booster ที่เลือกไว้ (งานครั้งเดียว ไม่ต้อง backup)</summary>
        public static void Boost(IDictionary<string, JObj> parms, ICollection<string> enabled)
        {
            Fmo.DryRun = false;
            Fmo.Log("===== GAME BOOSTER =====", LogLevel.HEAD);
            var list = Catalog.All.Where(x => x.Category == "Booster" && enabled.Contains(x.Id)).ToList();
            if (list.Count == 0) Fmo.Log("ไม่ได้เลือกรายการในหมวด Game Booster — ทำแค่ flush DNS", LogLevel.WARN);
            foreach (var t in list)
            {
                JObj pj = null; parms?.TryGetValue(t.Id, out pj);
                Invoke(t, pj ?? MergeParams(t, null));
            }
            Native.Try("ipconfig.exe", "/flushdns");
            Fmo.CurrentTweak = null;
            Fmo.Log("Boost เสร็จ — เปิด FiveM ได้เลย", LogLevel.OK);
        }
    }
}
