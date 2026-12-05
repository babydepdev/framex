using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace FrameX.Core
{
    /// <summary>การแก้ไขระบบทุกแบบ — ทุกฟังก์ชัน backup ค่าเดิมก่อนเขียน และเคารพ Fmo.DryRun</summary>
    public static class Ops
    {
        // ================================================================ Registry
        /// <summary>เขียน registry + backup — ถ้าค่าเท่าเดิมอยู่แล้ว ไม่เขียนและไม่ backup</summary>
        public static void SetReg(string path, string name, RegistryValueKind kind, object value)
        {
            var cur = Reg.GetState(path, name);
            string disp = Reg.Display(Reg.Normalize(kind, value));
            if (Reg.Equal(cur, kind, value)) { Fmo.Log($"  {path}\\{name} = {disp} (ตั้งไว้แล้ว)"); return; }
            // key ที่โปรแกรมสร้างใหม่ -> บันทึกไว้ลบตอน restore (เฉพาะถ้าว่าง) ต้องมาก่อน item ของ value (restore ทำย้อนลำดับ)
            string created = FirstMissingKey(path);
            if (created != null && Backup.FirstTouch("KEY|" + created)) Backup.Add(Backup.Action("RegDeleteEmptyKey", "Path", created));
            if (Backup.FirstTouch($"REG|{path}|{name}")) Backup.Add(Backup.RegItem(path, name, cur));
            if (Fmo.DryRun) { Fmo.Log($"  [จำลอง] {path}\\{name} : {(cur.Existed ? Reg.Display(cur.Value) : "(ไม่มี)")} -> {disp} ({kind})", LogLevel.DRY); return; }
            Reg.Write(path, name, kind, value);
            Fmo.Log($"  {path}\\{name} = {disp}");
        }

        public static void SetDword(string path, string name, long value) => SetReg(path, name, RegistryValueKind.DWord, value);

        /// <summary>key ระดับบนสุดใน path ที่ยังไม่มีอยู่ (null = มีครบแล้ว)</summary>
        public static string FirstMissingKey(string path)
        {
            var parts = path.Split('\\');
            string cur = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                cur += "\\" + parts[i];
                if (!Reg.KeyExists(cur)) return cur;
            }
            return null;
        }

        private static bool TreeHasValues(RegistryKey k)
        {
            if (k.ValueCount > 0) return true;
            foreach (var s in k.GetSubKeyNames()) using (var c = k.OpenSubKey(s)) if (c != null && TreeHasValues(c)) return true;
            return false;
        }

        /// <summary>ลบ key ที่โปรแกรมสร้าง เฉพาะเมื่อทั้ง tree ไม่มี value เหลือ (ไม่ลบค่าที่ผู้ใช้/โปรแกรมอื่นเพิ่มทีหลัง)</summary>
        public static bool DeleteKeyIfEmpty(string path)
        {
            if (!(path.StartsWith("HKLM\\", StringComparison.OrdinalIgnoreCase) || path.StartsWith("HKCU\\", StringComparison.OrdinalIgnoreCase)) || path.Split('\\').Length < 3)
                throw new FmoException("path key ไม่ถูกต้อง: " + path);
            using (var k = Reg.Open(path))
            {
                if (k == null) return true;
                if (TreeHasValues(k)) return false;
            }
            Reg.Split(path, out var hk, out var sub);
            using (hk) hk.DeleteSubKeyTree(sub, false);
            return true;
        }

        // ================================================================ Services
        public static readonly string[] ServiceModes = { "auto", "delayed-auto", "demand", "disabled" };
        private static readonly Regex SvcName = new Regex(@"^[A-Za-z0-9_.\-]{1,80}$");

        public static string GetServiceMode(string name)
        {
            if (!SvcName.IsMatch(name ?? "")) return null;
            string k = "HKLM\\SYSTEM\\CurrentControlSet\\Services\\" + name;
            object st = Reg.Get(k, "Start");
            if (st == null) return null;
            switch (Convert.ToInt32(st))
            {
                case 0: return "boot";
                case 1: return "system";
                case 2: return Convert.ToInt32(Reg.Get(k, "DelayedAutostart") ?? 0) == 1 ? "delayed-auto" : "auto";
                case 3: return "demand";
                case 4: return "disabled";
                default: return "demand";
            }
        }

        public static void SetServiceMode(string name, string mode)
        {
            if (!ServiceModes.Contains(mode)) throw new FmoException("mode ไม่ถูกต้อง: " + mode);
            string cur = GetServiceMode(name);
            if (cur == null) { Fmo.Log($"  ไม่พบ service '{name}' (ข้าม)", LogLevel.WARN); return; }
            if (cur == "boot" || cur == "system") { Fmo.Log($"  '{name}' เป็น driver/boot service (ข้ามเพื่อความปลอดภัย)", LogLevel.WARN); return; }
            if (cur == mode) { Fmo.Log($"  service {name} = {mode} (ตั้งไว้แล้ว)"); return; }
            if (Backup.FirstTouch("SVC|" + name)) Backup.Add(Backup.Item("Service", "Name", name, "Mode", cur));
            if (Fmo.DryRun) { Fmo.Log($"  [จำลอง] service {name} : {cur} -> {mode}", LogLevel.DRY); return; }
            var r = Native.Exec("sc.exe", "config", name, "start=", mode);
            if (!r.Ok) throw new FmoException($"sc config {name} ล้มเหลว: {r.Output.Trim()}");
            if (mode == "disabled") StopService(name);
            Fmo.Log($"  service {name} : {cur} -> {mode}");
        }

        public static void StopService(string name)
        {
            try
            {
                using (var sc = new ServiceController(name))
                {
                    if (sc.Status != ServiceControllerStatus.Stopped && sc.CanStop) { sc.Stop(); sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(15)); }
                }
            }
            catch { }
        }

        public static void StartService(string name)
        {
            try { using (var sc = new ServiceController(name)) if (sc.Status == ServiceControllerStatus.Stopped) { sc.Start(); sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(15)); } }
            catch { }
        }

        public static void RestoreService(string name, string mode)
        {
            if (!SvcName.IsMatch(name ?? "")) throw new FmoException("ชื่อ service ไม่ถูกต้อง");
            if (!ServiceModes.Contains(mode)) throw new FmoException("mode ไม่ถูกต้อง: " + mode);
            var r = Native.Exec("sc.exe", "config", name, "start=", mode);
            if (!r.Ok) throw new FmoException($"sc config {name} ล้มเหลว: {r.Output.Trim()}");
        }

        // ================================================================ Power / BCD
        private static readonly Regex GuidRx = new Regex(@"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");

        public static string ActiveScheme()
        {
            var m = GuidRx.Match(Native.Exec("powercfg.exe", "/getactivescheme").Output);
            return m.Success ? m.Value.ToLowerInvariant() : null;
        }

        public static bool SchemeExists(string guid) =>
            Native.Exec("powercfg.exe", "/list").Output.IndexOf(guid, StringComparison.OrdinalIgnoreCase) >= 0;

        public static string BcdGet(string name)
        {
            var r = Native.Exec("bcdedit.exe", "/enum", "{current}");
            foreach (var line in r.Output.Split('\n'))
            {
                var m = Regex.Match(line, @"^\s*" + Regex.Escape(name) + @"\s+(\S+)", RegexOptions.IgnoreCase);
                if (m.Success) return m.Groups[1].Value.Trim();
            }
            return null;
        }

        public static void BcdSet(string name, string value)
        {
            string cur = BcdGet(name);
            if (cur != null && string.Equals(cur, value, StringComparison.OrdinalIgnoreCase)) { Fmo.Log($"  bcd {name} = {value} (ตั้งไว้แล้ว)"); return; }
            if (Backup.FirstTouch("BCD|" + name))
                Backup.Add(cur == null ? Backup.Action("BcdDelete", "Name", name) : Backup.Action("BcdSet", "Name", name, "Value", cur));
            Native.Do("bcdedit.exe", "/set", "{current}", name, value);
        }

        public static void BcdDelete(string name)
        {
            string cur = BcdGet(name);
            if (cur == null) { Fmo.Log($"  bcd {name} ไม่ได้ตั้งไว้ (ดีอยู่แล้ว)"); return; }
            if (Backup.FirstTouch("BCD|" + name)) Backup.Add(Backup.Action("BcdSet", "Name", name, "Value", cur));
            Native.Do("bcdedit.exe", "/deletevalue", "{current}", name);
        }

        // ================================================================ Files
        public static void BackupFile(string path)
        {
            if (!File.Exists(path)) return;
            // ไฟล์ config ของเกมอยู่ในโฟลเดอร์ที่ผู้ใช้เขียนได้ — ไม่อ่าน/เขียนผ่าน junction/symlink ด้วยสิทธิ์ admin
            // (ทุกที่ที่แก้ไฟล์เรียก BackupFile ก่อนเสมอ จึงกันได้ทั้งการอ่านไฟล์ลับและการเขียนทับไฟล์ระบบ)
            SafeFs.RequireRealFile(path);
            if (!Backup.FirstTouch("FILE|" + path)) return;
            if (Fmo.DryRun) return;
            string dest = Path.Combine(Backup.Dir, "files", $"{Backup.SessionId}_{Path.GetFileName(path)}");
            File.Copy(path, dest, true);
            Backup.Add(Backup.Item("File", "Path", path, "Copy", dest));
            Fmo.Log("  สำรองไฟล์ -> " + dest);
        }

        /// <summary>ไฟล์ที่ restore อนุญาตให้เขียนทับ (กันไฟล์ backup ที่ถูกแก้ชี้ไปไฟล์ระบบ)</summary>
        public static bool IsAllowedRestoreFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string full = Path.GetFullPath(path);
            var fm = FiveM.Paths();
            var allowed = new List<string>(fm.Settings) { Path.Combine(fm.App, "CitizenFX.ini"), Tweaks.FiveMSettings.CitizenCfg };
            if (!allowed.Any(a => string.Equals(Path.GetFullPath(a), full, StringComparison.OrdinalIgnoreCase))) return false;
            try { SafeFs.RequireRealFile(full); return true; }   // ชื่อตรงแต่ถูก redirect ไปที่อื่น = ไม่เขียน
            catch (Exception e) { Fmo.Log("  " + e.Message, LogLevel.WARN); return false; }
        }

        // ================================================================ Restore actions (whitelist)
        public static void RestoreAction(JObj i)
        {
            string a = i.Str("Action");
            switch (a)
            {
                case "PowerActive":
                    {
                        string g = i.Str("Guid");
                        if (!GuidRx.IsMatch(g ?? "") || g.Length != 36) throw new FmoException("GUID ไม่ถูกต้อง");
                        var r = Native.Exec("powercfg.exe", "/setactive", g);
                        if (!r.Ok) throw new FmoException("powercfg /setactive ล้มเหลว: " + r.Output.Trim());
                        Fmo.Log("  power plan -> " + g);
                        break;
                    }
                case "PowerDeletePlan":
                    {
                        // ลบเฉพาะ plan ของโปรแกรมเอง (GUID คงที่ชุดเดียว) — ต้องสลับไป plan อื่นก่อน
                        string pg = (i.Str("Guid") ?? Fmo.PlanGuid).ToLowerInvariant();
                        if (!Tweaks.PowerPlans.OwnGuids.Contains(pg)) throw new FmoException("ลบได้เฉพาะ power plan ของโปรแกรม");
                        if (string.Equals(ActiveScheme(), pg, StringComparison.OrdinalIgnoreCase))
                            Native.Exec("powercfg.exe", "/setactive", "381b4222-f694-41f0-9685-ff5bb260df2e");
                        if (SchemeExists(pg))
                        {
                            var r = Native.Exec("powercfg.exe", "/delete", pg);
                            if (!r.Ok) throw new FmoException("ลบ power plan ไม่ได้: " + r.Output.Trim());
                        }
                        Fmo.Log("  ลบ power plan ของโปรแกรม");
                        break;
                    }
                case "HibernateOn":
                    {
                        var r = Native.Exec("powercfg.exe", "/hibernate", "on");
                        if (!r.Ok) throw new FmoException("powercfg /hibernate on ล้มเหลว: " + r.Output.Trim());
                        Fmo.Log("  hibernate -> on");
                        break;
                    }
                case "MMAgentCompressionOn":
                    // Memory compression ต้องให้ SysMain ทำงาน -> เปิด SysMain ก่อน
                    if (GetServiceMode("SysMain") == "disabled") Native.Exec("sc.exe", "config", "SysMain", "start=", "auto");
                    StartService("SysMain");
                    MemoryCompression.Set(true);
                    Fmo.Log("  memory compression -> on");
                    break;
                case "BcdDelete":
                    {
                        string n = i.Str("Name");
                        if (!Regex.IsMatch(n ?? "", "^[a-z]+$")) throw new FmoException("ชื่อ bcd ไม่ถูกต้อง");
                        var r = Native.Exec("bcdedit.exe", "/deletevalue", "{current}", n);
                        if (!r.Ok && BcdGet(n) != null) throw new FmoException("bcdedit ล้มเหลว: " + r.Output.Trim());
                        Fmo.Log($"  bcd  {n} -> (ลบ)");
                        break;
                    }
                case "BcdSet":
                    {
                        string n = i.Str("Name"), v = i.Str("Value");
                        if (!Regex.IsMatch(n ?? "", "^[a-z]+$") || !Regex.IsMatch(v ?? "", "^[A-Za-z0-9]+$")) throw new FmoException("ค่า bcd ไม่ถูกต้อง");
                        var r = Native.Exec("bcdedit.exe", "/set", "{current}", n, v);
                        if (!r.Ok) throw new FmoException("bcdedit ล้มเหลว: " + r.Output.Trim());
                        Fmo.Log($"  bcd  {n} -> {v}");
                        break;
                    }
                case "DefenderRemovePath":
                    Defender.Remove(paths: new[] { i.Str("Path") }, procs: null);
                    Fmo.Log("  defender: ลบ exclusion path " + i.Str("Path"));
                    break;
                case "DefenderRemoveProcess":
                    Defender.Remove(paths: null, procs: new[] { i.Str("Path") });
                    Fmo.Log("  defender: ลบ exclusion process " + i.Str("Path"));
                    break;
                case "RegDeleteEmptyKey":
                    Fmo.Log(DeleteKeyIfEmpty(i.Str("Path")) ? "  reg  ลบ key ที่โปรแกรมสร้าง " + i.Str("Path") : "  reg  คง key " + i.Str("Path") + " (มีค่าอื่นอยู่)");
                    break;
                case "NetPmSet":
                    Nic.SetPowerManagement(i.Str("Guid"), i.Str("Value") == "Enabled");
                    Fmo.Log($"  nic  {i.Str("Adapter")} AllowComputerToTurnOffDevice -> {i.Str("Value")}");
                    break;
                case "DnsSet":
                case "DnsReset":
                    {
                        var servers = a == "DnsReset" ? null : (i["Servers"] as List<object> ?? new List<object>()).Select(x => Convert.ToString(x, Fmo.IC)).ToArray();
                        if (servers != null && servers.Any(s => !Regex.IsMatch(s, @"^[0-9a-fA-F:.]+$"))) throw new FmoException("DNS ไม่ถูกต้อง");
                        Nic.SetDns(i.Str("Guid"), servers);
                        Fmo.Log($"  dns  {i.Str("Adapter")} -> {(servers == null ? "DHCP" : string.Join(",", servers))}");
                        break;
                    }
                case "TaskUnregister":
                    {
                        string tn = i.Str("TaskName");
                        if (tn == null || tn.Contains("\\") || !(tn.StartsWith(Fmo.AppName + " ", StringComparison.Ordinal) || tn.StartsWith(Fmo.LegacyAppName + " ", StringComparison.Ordinal))) throw new FmoException("ชื่อ task ไม่ถูกต้อง");
                        // backup ก่อน 2.2 ใช้ชื่อเดิม ("5M Optimizer ...") แต่ตัวติดตั้งย้าย task เป็นชื่อใหม่แล้ว — ลบทั้งชื่อใหม่และชื่อเดิม
                        string tnNew = tn.StartsWith(Fmo.LegacyAppName + " ", StringComparison.Ordinal) ? Fmo.AppName + tn.Substring(Fmo.LegacyAppName.Length) : tn;
                        // หยุด instance ที่กำลังรัน (เช่น watcher ของ Auto mode) ก่อนลบ — DeleteTask ไม่ปิด process ที่รันอยู่
                        foreach (var (folder, name) in new[] { (Fmo.TaskFolder, tnNew), (Fmo.LegacyTaskFolder, tn) })
                        {
                            Tasks.Stop(folder, name);
                            Tasks.Delete(folder, name);
                        }
                        tn = tnNew;
                        Fmo.Log($"  task {tn} -> หยุดและลบแล้ว");
                        break;
                    }
                case "TaskEnable":
                    {
                        string tp = i.Str("TaskPath"), tn = i.Str("TaskName");
                        if (tp == null || !tp.StartsWith("\\Microsoft\\Windows\\", StringComparison.OrdinalIgnoreCase)) throw new FmoException("task path ไม่ถูกต้อง");
                        Tasks.SetEnabled(tp, tn, true);
                        Fmo.Log($"  task {tp}{tn} -> enabled");
                        break;
                    }
                case "DeleteCreatedFile":
                    {
                        string p = i.Str("Path");
                        if (!string.Equals(Path.GetFullPath(p ?? "x"), Path.GetFullPath(Path.Combine(FiveM.Paths().App, "CitizenFX.ini")), StringComparison.OrdinalIgnoreCase)) throw new FmoException("path ไม่ถูกต้อง");
                        if (File.Exists(p)) File.Delete(p);
                        Fmo.Log("  ลบไฟล์ที่โปรแกรมสร้าง " + p);
                        break;
                    }
                case "IniRemoveKeys":
                    {
                        string p = i.Str("Path"), sec = i.Str("Section");
                        var keys = (i["Keys"] as List<object> ?? new List<object>()).Select(x => Convert.ToString(x, Fmo.IC)).ToList();
                        if (!string.Equals(Path.GetFullPath(p ?? "x"), Path.GetFullPath(Path.Combine(FiveM.Paths().App, "CitizenFX.ini")), StringComparison.OrdinalIgnoreCase)) throw new FmoException("path ไม่ถูกต้อง");
                        if (!IniSection.IsMatch(sec ?? "") || keys.Any(k => !IniKey.IsMatch(k ?? ""))) throw new FmoException("section/key ไม่ถูกต้อง");
                        RemoveIniKeys(p, sec, keys);
                        Fmo.Log($"  ini  ลบ key ที่โปรแกรมเพิ่ม [{sec}] {string.Join(", ", keys)} จาก {p}");
                        break;
                    }
                case "DisplayFrequency":
                    {
                        string dev = i.Str("Device");
                        int hz = (int)Reg.ToLong(i["Hz"]);
                        Tweaks.Display.SetHz(dev, hz);   // validate ชื่อจอ + ช่วง Hz + CDS_TEST ภายใน
                        Fmo.Log($"  จอ {dev} -> {hz}Hz");
                        break;
                    }
                default: throw new FmoException("action ไม่รู้จัก: " + a);
            }
        }

        // ================================================================ INI (คง encoding เดิม)
        private static List<string> ReadIniLines(string path, out Encoding enc)
        {
            var lines = new List<string>();
            enc = new UTF8Encoding(false);
            if (File.Exists(path))
            {
                byte[] b = File.ReadAllBytes(path);
                if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) enc = new UTF8Encoding(true);
                else if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE) enc = Encoding.Unicode;
                else
                {
                    // ไม่มี BOM + ไม่ใช่ UTF-8 ที่ถูกต้อง -> ANSI code page ของเครื่อง (เช่น CP874)
                    try { new UTF8Encoding(false, true).GetString(b); }
                    catch (DecoderFallbackException) { enc = Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.ANSICodePage); }
                }
                string text = enc.GetString(b);
                if (text.Length > 0 && text[0] == '﻿') text = text.Substring(1);
                lines.AddRange(Regex.Split(text, "\r?\n"));
                if (lines.Count > 0 && lines[lines.Count - 1] == "") lines.RemoveAt(lines.Count - 1);
            }
            return lines;
        }

        private static readonly Regex IniSection = new Regex(@"^[\w ]+$"), IniKey = new Regex(@"^[\w.]+$");

        /// <summary>
        /// ย้อน CitizenFX.ini ที่โปรแกรมสร้างขึ้นเอง: ลบเฉพาะ key ที่โปรแกรมใส่ (FiveM อาจเขียนค่าของตัวเองลงไฟล์ภายหลัง — ห้ามลบทั้งไฟล์)
        /// ลบไฟล์ก็ต่อเมื่อไม่เหลือ key ใดเลย
        /// </summary>
        public static void RemoveIniKeys(string path, string section, IEnumerable<string> keys)
        {
            if (!File.Exists(path)) return;
            var lines = ReadIniLines(path, out var enc);
            var drop = new HashSet<string>(keys, StringComparer.OrdinalIgnoreCase);
            int sec = lines.FindIndex(l => string.Equals(l.Trim(), "[" + section + "]", StringComparison.OrdinalIgnoreCase));
            if (sec >= 0)
            {
                int end = lines.Count;
                for (int j = sec + 1; j < lines.Count; j++) if (lines[j].Trim().StartsWith("[")) { end = j; break; }
                for (int j = end - 1; j > sec; j--)
                {
                    int eq = lines[j].IndexOf('=');
                    if (eq > 0 && drop.Contains(lines[j].Substring(0, eq).Trim())) lines.RemoveAt(j);
                }
            }
            bool anyKey = lines.Any(l => { var t = l.Trim(); return t.Length > 0 && !t.StartsWith("[") && !t.StartsWith(";") && !t.StartsWith("#"); });
            if (!anyKey) { File.Delete(path); return; }
            // section ว่าง -> เอาหัว section ออกด้วย
            if (sec >= 0 && (sec + 1 >= lines.Count || lines[sec + 1].Trim().StartsWith("[")) ) lines.RemoveAt(sec);
            File.WriteAllText(path, string.Join("\r\n", lines) + "\r\n", enc);
        }

        public static int SetIniValues(string path, string section, IEnumerable<KeyValuePair<string, string>> values)
        {
            SafeFs.RequireRealFile(path);
            var lines = ReadIniLines(path, out var enc);
            int sec = lines.FindIndex(l => string.Equals(l.Trim(), "[" + section + "]", StringComparison.OrdinalIgnoreCase));
            if (sec < 0) { lines.Add("[" + section + "]"); sec = lines.Count - 1; }
            int changed = 0;
            var lv = Fmo.DryRun ? LogLevel.DRY : LogLevel.INFO;
            foreach (var kv in values)
            {
                int end = lines.Count;
                for (int j = sec + 1; j < lines.Count; j++) if (lines[j].Trim().StartsWith("[")) { end = j; break; }
                bool found = false;
                for (int j = sec + 1; j < end; j++)
                {
                    var m = Regex.Match(lines[j], @"^\s*" + Regex.Escape(kv.Key) + @"\s*=(.*)$", RegexOptions.IgnoreCase);
                    if (!m.Success) continue;
                    found = true;
                    if (m.Groups[1].Value.Trim() != kv.Value) { Fmo.Log($"  [{section}] {kv.Key} : {m.Groups[1].Value.Trim()} -> {kv.Value}", lv); lines[j] = kv.Key + "=" + kv.Value; changed++; }
                    break;
                }
                if (!found) { lines.Insert(end, kv.Key + "=" + kv.Value); Fmo.Log($"  [{section}] + {kv.Key}={kv.Value}", lv); changed++; }
            }
            if (changed > 0 && !Fmo.DryRun) File.WriteAllText(path, string.Join("\r\n", lines) + "\r\n", enc);
            return changed;
        }
    }
}
