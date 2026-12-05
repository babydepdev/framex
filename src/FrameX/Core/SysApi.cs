using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace FrameX.Core
{
    // ==================================================================== Memory compression (PS_MMAgent WMI = ตัวเดียวกับ Disable-MMAgent)
    public static class MemoryCompression
    {
        private const string Ns = "root\\Microsoft\\Windows\\PS_MMAgent";

        public static bool? Get()
        {
            try
            {
                var r = Wmi.CallStatic(Ns, "PS_MMAgent", "Get");
                var outp = r?["CmdletOutput"] as ManagementBaseObject;
                if (outp == null) return null;
                return (bool)outp["MemoryCompression"];
            }
            catch { return null; }
        }

        public static void Set(bool on)
        {
            var r = Wmi.CallStatic(Ns, "PS_MMAgent", on ? "Enable" : "Disable", new Dictionary<string, object> { ["MemoryCompression"] = true });
            uint rv = Wmi.ReturnValue(r);
            if (rv != 0) throw new FmoException($"{(on ? "Enable" : "Disable")}-MMAgent คืนค่า {rv}");
        }
    }

    // ==================================================================== Windows Defender (MSFT_MpPreference = ตัวเดียวกับ Add-MpPreference)
    public static class Defender
    {
        private const string Ns = "root\\Microsoft\\Windows\\Defender";

        public static bool Available()
        {
            try { return Wmi.Query("SELECT * FROM MSFT_MpPreference", Ns).Count > 0; } catch { return false; }
        }

        public static void Current(out string[] paths, out string[] procs)
        {
            var o = Wmi.First("SELECT ExclusionPath, ExclusionProcess FROM MSFT_MpPreference", Ns);
            paths = (o?["ExclusionPath"] as string[]) ?? new string[0];
            procs = (o?["ExclusionProcess"] as string[]) ?? new string[0];
        }

        private static void Call(string method, string[] paths, string[] procs)
        {
            var args = new Dictionary<string, object>();
            if (paths != null && paths.Length > 0) args["ExclusionPath"] = paths;
            if (procs != null && procs.Length > 0) args["ExclusionProcess"] = procs;
            if (args.Count == 0) return;
            var r = Wmi.CallStatic(Ns, "MSFT_MpPreference", method, args);
            uint rv = Wmi.ReturnValue(r);
            if (rv != 0) throw new FmoException($"Defender {method} คืนค่า {rv}");
        }

        public static void Add(string[] paths, string[] procs) => Call("Add", paths, procs);
        public static void Remove(string[] paths, string[] procs) => Call("Remove", paths, procs);

        /// <summary>เพิ่ม exclusion พร้อม backup</summary>
        public static void AddExclusions(IEnumerable<string> paths, IEnumerable<string> procs)
        {
            if (!Available()) { Fmo.Log("  ไม่พบ Windows Defender (อาจใช้ antivirus อื่น) — ข้าม", LogLevel.WARN); return; }
            Current(out var curP, out var curX);
            foreach (var p in paths.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (curP.Contains(p, StringComparer.OrdinalIgnoreCase)) { Fmo.Log("  defender: มี exclusion อยู่แล้ว " + p); continue; }
                if (Backup.FirstTouch("DEF|P|" + p)) Backup.Add(Backup.Action("DefenderRemovePath", "Path", p));
                if (Fmo.DryRun) { Fmo.Log("  [จำลอง] defender exclusion path: " + p, LogLevel.DRY); continue; }
                Add(new[] { p }, null);
                Fmo.Log("  defender exclusion path: " + p);
            }
            foreach (var x in procs.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (curX.Contains(x, StringComparer.OrdinalIgnoreCase)) { Fmo.Log("  defender: มี exclusion อยู่แล้ว " + x); continue; }
                if (Backup.FirstTouch("DEF|X|" + x)) Backup.Add(Backup.Action("DefenderRemoveProcess", "Path", x));
                if (Fmo.DryRun) { Fmo.Log("  [จำลอง] defender exclusion process: " + x, LogLevel.DRY); continue; }
                Add(null, new[] { x });
                Fmo.Log("  defender exclusion process: " + x);
            }
        }
    }

    // ==================================================================== Network adapters
    public sealed class Adapter
    {
        public string Guid;      // {xxxxxxxx-...}
        public string Name;      // "Ethernet"
        public string Desc;      // "Realtek PCIe GbE Family Controller"
        public string ClassKey;  // HKLM\SYSTEM\CurrentControlSet\Control\Class\{4d36e972...}\00XX
    }

    public static class Nic
    {
        public const string NetClass = "HKLM\\SYSTEM\\CurrentControlSet\\Control\\Class\\{4d36e972-e325-11ce-bfc1-08002be10318}";

        /// <summary>การ์ดจริง (NCF_PHYSICAL) ที่เชื่อมต่ออยู่</summary>
        public static List<Adapter> PhysicalUp()
        {
            var up = new Dictionary<string, NetworkInterface>(StringComparer.OrdinalIgnoreCase);
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                if (ni.OperationalStatus == OperationalStatus.Up && ni.NetworkInterfaceType != NetworkInterfaceType.Loopback) up[ni.Id] = ni;
            var list = new List<Adapter>();
            foreach (var sub in Reg.SubKeys(NetClass))
            {
                if (!System.Text.RegularExpressions.Regex.IsMatch(sub, @"^\d{4}$")) continue;
                string k = NetClass + "\\" + sub;
                string guid = Reg.Get(k, "NetCfgInstanceId") as string;
                if (guid == null || !up.ContainsKey(guid)) continue;
                long ch = Reg.ToLong(Reg.Get(k, "Characteristics") ?? 0);
                if ((ch & 0x4) == 0) continue;   // NCF_PHYSICAL
                var ni = up[guid];
                list.Add(new Adapter { Guid = guid, Name = ni.Name, Desc = ni.Description, ClassKey = k });
            }
            return list;
        }

        /// <summary>advanced property มีจริงบน adapter นี้ (มี Ndi\Params\keyword หรือมีค่าอยู่แล้ว) — ชื่อเทียบตรงตัว (*EEE ไม่ใช่ wildcard)</summary>
        public static bool HasProperty(Adapter a, string keyword) =>
            Reg.KeyExists(a.ClassKey + "\\Ndi\\Params\\" + keyword) || Reg.GetState(a.ClassKey, keyword).Existed;

        public static string PropertyDisplay(Adapter a, string keyword) =>
            Reg.Get(a.ClassKey + "\\Ndi\\Params\\" + keyword, "ParamDesc") as string ?? keyword;

        /// <summary>ตั้งค่าแบบเดียวกับ Set-NetAdapterAdvancedProperty -NoRestart (เขียน driver key — มีผลหลังรีสตาร์ต adapter)</summary>
        public static bool SetProperty(Adapter a, string keyword, string value)
        {
            if (!HasProperty(a, keyword)) return false;
            // รองรับเฉพาะค่าที่ driver ประกาศไว้ (enum) ถ้ามีรายการ
            string enumKey = a.ClassKey + "\\Ndi\\Params\\" + keyword + "\\enum";
            if (Reg.KeyExists(enumKey))
            {
                using (var k = Reg.Open(enumKey))
                    if (k != null && !k.GetValueNames().Contains(value)) { Fmo.Log($"  nic  {a.Name} {keyword}: driver ไม่รองรับค่า {value} (ข้าม)"); return true; }
            }
            Fmo.Log($"  nic  {a.Name}: {PropertyDisplay(a, keyword)}");
            Ops.SetReg(a.ClassKey, keyword, RegistryValueKind.String, value);
            return true;
        }

        private static ManagementObject PmObject(string guid)
        {
            var scope = new ManagementScope("root\\StandardCimv2");
            using (var s = new ManagementObjectSearcher(scope, new ObjectQuery($"SELECT * FROM MSFT_NetAdapterPowerManagementSettingData WHERE InstanceID='{Wmi.Esc(guid)}'")))
                foreach (ManagementObject o in s.Get()) return o;
            return null;
        }

        /// <summary>อ่าน 'Allow the computer to turn off this device' : true/false/null(ไม่รองรับ)</summary>
        public static bool? GetPowerManagement(string guid)
        {
            using (var o = PmObject(guid))
            {
                if (o == null) return null;
                // ValueMap ของ class: 0 = Unsupported, 1 = Disabled, 2 = Enabled
                uint v = Convert.ToUInt32(o["AllowComputerToTurnOffDevice"]);
                if (v == 2) return true;
                if (v == 1) return false;
                return null;
            }
        }

        /// <summary>เปลี่ยนเฉพาะ AllowComputerToTurnOffDevice (ไม่แตะ Wake-on-LAN / ARP offload)</summary>
        public static void SetPowerManagement(string guid, bool allow)
        {
            if (!System.Text.RegularExpressions.Regex.IsMatch(guid ?? "", @"^\{[0-9A-Fa-f\-]{36}\}$")) throw new FmoException("GUID adapter ไม่ถูกต้อง");
            using (var o = PmObject(guid))
            {
                if (o == null) throw new FmoException("ไม่พบ adapter " + guid);
                o["AllowComputerToTurnOffDevice"] = allow ? 2u : 1u;
                // เหมือน Set-NetAdapterPowerManagement -NoRestart (cim:OperationOption:NoRestart) — ไม่ตัดอินเทอร์เน็ตระหว่าง Apply
                var ctx = new ManagementNamedValueCollection { { "NoRestart", true } };
                o.Put(new PutOptions(ctx, TimeSpan.MaxValue, false, PutType.UpdateOnly));
            }
        }

        public static void DisablePowerManagement(Adapter a)
        {
            bool? cur;
            try { cur = GetPowerManagement(a.Guid); } catch { cur = null; }
            if (cur == null) { Fmo.Log($"  nic  {a.Name} ไม่รองรับ AllowComputerToTurnOffDevice — ข้าม"); return; }
            if (cur == false) { Fmo.Log($"  nic  {a.Name} power management ปิดอยู่แล้ว"); return; }
            if (Backup.FirstTouch("NICPM|" + a.Guid))
            {
                // driver เขียน PnPCapabilities เอง -> เก็บค่าเดิมไว้ด้วย (restore: เปิด PM ก่อน แล้วคืน PnPCapabilities ให้ตรงของเดิม)
                Backup.Add(Backup.RegItem(a.ClassKey, "PnPCapabilities", Reg.GetState(a.ClassKey, "PnPCapabilities")));
                Backup.Add(Backup.Action("NetPmSet", "Guid", a.Guid, "Adapter", a.Name, "Value", "Enabled"));
            }
            if (Fmo.DryRun) { Fmo.Log($"  [จำลอง] nic {a.Name} : ปิด 'Allow the computer to turn off this device'", LogLevel.DRY); return; }
            SetPowerManagement(a.Guid, false);
            Fmo.Log($"  nic  {a.Name} : ปิด 'Allow the computer to turn off this device'");
        }

        // ---------------------------------------------------------------- DNS (IPv4 ผ่าน Win32_NetworkAdapterConfiguration — ไม่แตะ IPv6)
        private static ManagementObject Config(string guid)
        {
            using (var s = new ManagementObjectSearcher($"SELECT * FROM Win32_NetworkAdapterConfiguration WHERE SettingID='{Wmi.Esc(guid)}'"))
                foreach (ManagementObject o in s.Get()) return o;
            return null;
        }

        public static void SetDns(string guid, string[] servers)
        {
            if (!System.Text.RegularExpressions.Regex.IsMatch(guid ?? "", @"^\{[0-9A-Fa-f\-]{36}\}$")) throw new FmoException("GUID adapter ไม่ถูกต้อง");
            using (var o = Config(guid))
            {
                if (o == null) throw new FmoException("ไม่พบ adapter " + guid);
                var inp = o.GetMethodParameters("SetDNSServerSearchOrder");
                inp["DNSServerSearchOrder"] = servers;   // null = กลับไปใช้ DNS จาก DHCP
                var r = o.InvokeMethod("SetDNSServerSearchOrder", inp, null);
                uint rv = Wmi.ReturnValue(r);
                if (rv != 0 && rv != 1) throw new FmoException("SetDNSServerSearchOrder คืนค่า " + rv);
            }
        }

        public static string StaticDns(string guid) =>
            Reg.Get("HKLM\\SYSTEM\\CurrentControlSet\\Services\\Tcpip\\Parameters\\Interfaces\\" + guid, "NameServer") as string ?? "";

        public static void SetDnsWithBackup(Adapter a, string[] servers)
        {
            string ns = StaticDns(a.Guid);
            var cur = ns.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (cur.SequenceEqual(servers)) { Fmo.Log($"  dns  {a.Name} = {string.Join(",", servers)} (ตั้งไว้แล้ว)"); return; }
            if (Backup.FirstTouch("DNS|" + a.Guid))
                Backup.Add(cur.Length == 0
                    ? Backup.Action("DnsReset", "Guid", a.Guid, "Adapter", a.Name)
                    : Backup.Action("DnsSet", "Guid", a.Guid, "Adapter", a.Name, "Servers", cur.Cast<object>().ToList()));
            if (Fmo.DryRun) { Fmo.Log($"  [จำลอง] dns {a.Name} : {(cur.Length == 0 ? "DHCP" : string.Join(",", cur))} -> {string.Join(",", servers)}", LogLevel.DRY); return; }
            SetDns(a.Guid, servers);
            Fmo.Log($"  dns  {a.Name} -> {string.Join(",", servers)}");
        }
    }

    // ==================================================================== Task Scheduler (COM Schedule.Service)
    public static class Tasks
    {
        private static dynamic Service()
        {
            dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
            s.Connect();
            return s;
        }

        private static dynamic Folder(dynamic svc, string path, bool create = false)
        {
            string p = path.TrimEnd('\\'); if (p == "") p = "\\";
            try { return svc.GetFolder(p); }
            catch (Exception)
            {
                if (!create) return null;
                dynamic root = svc.GetFolder("\\");
                return root.CreateFolder(p.TrimStart('\\'), Type.Missing);
            }
        }

        private static dynamic Get(string folder, string name)
        {
            dynamic svc = Service();
            dynamic f = Folder(svc, folder);
            if (f == null) return null;
            try { return f.GetTask(name); } catch (Exception) { return null; }
        }

        public static bool Exists(string folder, string name) => Get(folder, name) != null;

        /// <summary>null = ไม่มี task</summary>
        public static bool? IsEnabled(string folder, string name)
        {
            dynamic t = Get(folder, name);
            if (t == null) return null;
            return (bool)t.Enabled;
        }

        public static void SetEnabled(string folder, string name, bool enabled)
        {
            dynamic t = Get(folder, name) ?? throw new FmoException($"ไม่พบ task {folder}{name}");
            t.Enabled = enabled;
        }

        public static void Delete(string folder, string name)
        {
            dynamic svc = Service();
            dynamic f = Folder(svc, folder);
            if (f == null) return;
            try { f.DeleteTask(name, 0); } catch (Exception) { if (Exists(folder, name)) throw; }
        }

        public static List<string> ListNames(string folder)
        {
            var l = new List<string>();
            dynamic svc = Service();
            dynamic f = Folder(svc, folder);
            if (f == null) return l;
            foreach (dynamic t in f.GetTasks(1)) l.Add((string)t.Name);   // TASK_ENUM_HIDDEN
            return l;
        }

        public static void DeleteFolderIfEmpty(string folder)
        {
            try
            {
                dynamic svc = Service();
                dynamic f = Folder(svc, folder);
                if (f == null) return;
                if (ListNames(folder).Count > 0) return;
                dynamic root = svc.GetFolder("\\");
                root.DeleteFolder(folder.Trim('\\'), 0);
            }
            catch { }
        }

        /// <summary>สร้าง/แทนที่ task จาก XML (TASK_CREATE_OR_UPDATE, logon แบบ interactive token)</summary>
        public static void Register(string folder, string name, string xml)
        {
            dynamic svc = Service();
            dynamic f = Folder(svc, folder, create: true);
            f.RegisterTask(name, xml, 6, Type.Missing, Type.Missing, 3, Type.Missing);
        }

        /// <summary>XML ของ task (null = ไม่มี) — ใช้ย้าย task ชื่อเดิมไปชื่อใหม่โดยคง trigger เดิมไว้</summary>
        public static string GetXml(string folder, string name)
        {
            dynamic t = Get(folder, name);
            if (t == null) return null;
            try { return (string)t.Xml; } catch { return null; }
        }

        public static void Run(string folder, string name)
        {
            dynamic t = Get(folder, name);
            if (t == null) return;
            try { t.Stop(0); } catch { }
            t.Run(null);   // IRegisteredTask.Run(VARIANT) — Type.Missing ทำให้ E_INVALIDARG
        }

        public static void Stop(string folder, string name)
        {
            dynamic t = Get(folder, name);
            if (t == null) return;
            try { t.Stop(0); } catch { }
        }

        /// <summary>ปิด task ของ Windows พร้อม backup</summary>
        public static void DisableWithBackup(string fullPath)
        {
            int i = fullPath.LastIndexOf('\\');
            string tp = fullPath.Substring(0, i + 1), tn = fullPath.Substring(i + 1);
            bool? en;
            try { en = IsEnabled(tp, tn); } catch (Exception e) { Fmo.Log($"  task {tn}: {e.Message}", LogLevel.WARN); return; }
            if (en == null) { Fmo.Log($"  ไม่พบ task {fullPath} (ข้าม)"); return; }
            if (en == false) { Fmo.Log($"  task {tn} ปิดอยู่แล้ว"); return; }
            if (Backup.FirstTouch("TASK|" + fullPath)) Backup.Add(Backup.Action("TaskEnable", "TaskPath", tp, "TaskName", tn));
            if (Fmo.DryRun) { Fmo.Log("  [จำลอง] disable task " + fullPath, LogLevel.DRY); return; }
            try { SetEnabled(tp, tn, false); Fmo.Log($"  task {fullPath} -> disabled"); }
            catch (Exception e) { Fmo.Log($"  task {tn} : {e.Message}", LogLevel.WARN); }
        }
    }

    // ==================================================================== System Restore Point
    public static class RestorePoint
    {
        public static void Create()
        {
            if (Fmo.DryRun) { Fmo.Log("[จำลอง] สร้าง System Restore Point", LogLevel.DRY); return; }
            Fmo.Log("กำลังสร้าง System Restore Point...");
            const string k = "HKLM\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\SystemRestore";
            var old = Reg.GetState(k, "SystemRestorePointCreationFrequency");
            try
            {
                // ปกติ Windows ยอมสร้างได้ทุก 24 ชม. -> ตั้ง 0 ชั่วคราว
                Reg.Write(k, "SystemRestorePointCreationFrequency", RegistryValueKind.DWord, 0);
                try { Wmi.CallStatic("root\\default", "SystemRestore", "Enable", new Dictionary<string, object> { ["Drive"] = Path.GetPathRoot(Environment.SystemDirectory) }); } catch { }
                var r = Wmi.CallStatic("root\\default", "SystemRestore", "CreateRestorePoint", new Dictionary<string, object>
                {
                    ["Description"] = "FrameX (FiveM)",
                    ["RestorePointType"] = 12u,   // MODIFY_SETTINGS
                    ["EventType"] = 100u          // BEGIN_SYSTEM_CHANGE
                });
                uint rv = Wmi.ReturnValue(r);
                if (rv != 0) throw new FmoException($"CreateRestorePoint คืนค่า {rv} (System Protection อาจปิดอยู่)");
                Fmo.Log("สร้าง Restore Point สำเร็จ", LogLevel.OK);
            }
            catch (Exception e) { Fmo.Log("สร้าง Restore Point ไม่สำเร็จ: " + e.Message + " (ยังมีไฟล์ backup ของโปรแกรมใช้กู้คืนได้)", LogLevel.WARN); }
            finally
            {
                try
                {
                    if (old.Existed) Reg.Write(k, "SystemRestorePointCreationFrequency", old.Kind, old.Value);
                    else Reg.DeleteValue(k, "SystemRestorePointCreationFrequency");
                }
                catch { }
            }
        }
    }
}
