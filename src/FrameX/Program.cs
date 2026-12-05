using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using FrameX.Core;
using FrameX.Tweaks;

namespace FrameX
{
    public static class Program
    {
        // ---------------------------------------------------------------- console (exe เป็น WinExe: CLI ต้องต่อ console เอง)
        [DllImport("kernel32.dll")] private static extern bool AttachConsole(int pid);
        [DllImport("kernel32.dll")] private static extern bool AllocConsole();
        [DllImport("kernel32.dll")] private static extern IntPtr GetStdHandle(int n);
        [DllImport("kernel32.dll")] private static extern uint GetFileType(IntPtr h);
        [DllImport("kernel32.dll")] private static extern bool SetConsoleOutputCP(uint cp);

        private static bool _ownConsole;

        private static void SetupConsole()
        {
            IntPtr h = GetStdHandle(-11);
            uint ft = h == IntPtr.Zero || h == new IntPtr(-1) ? 0 : GetFileType(h);
            if (ft == 1 /*disk*/ || ft == 3 /*pipe*/)
            {
                // stdout ถูก redirect (เช่น | Out-String) -> เขียน UTF-8 ตรง
                Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
            }
            else
            {
                if (!AttachConsole(-1)) { AllocConsole(); _ownConsole = true; }
                SetConsoleOutputCP(65001);
                Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
                if (!_ownConsole) Console.WriteLine();
            }
            Fmo.ConsoleSink = (line, lv) =>
            {
                try
                {
                    var c = lv == LogLevel.OK ? ConsoleColor.Green : lv == LogLevel.WARN ? ConsoleColor.Yellow : lv == LogLevel.ERR ? ConsoleColor.Red : lv == LogLevel.DRY ? ConsoleColor.Cyan : lv == LogLevel.HEAD ? ConsoleColor.White : ConsoleColor.Gray;
                    Console.ForegroundColor = c; Console.WriteLine(line); Console.ResetColor();
                }
                catch { }
            };
        }

        private static void Out(string s, ConsoleColor c = ConsoleColor.Gray)
        {
            try { Console.ForegroundColor = c; Console.WriteLine(s); Console.ResetColor(); } catch { }
        }

        // ---------------------------------------------------------------- args
        private sealed class Args
        {
            public readonly Dictionary<string, string> Opt = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public readonly List<string> Raw = new List<string>();
            public bool Has(string k) => Opt.ContainsKey(k);
            public string this[string k] => Opt.TryGetValue(k, out var v) ? v : null;
        }

        private static readonly string[] WithValue = { "preset", "config", "restore", "seconds", "label", "graphics", "reverttweak", "exportconfig", "fivempath", "runs", "abtest", "rounds", "nettest", "days", "plugins", "channel", "play", "importcode", "goal", "use", "import", "importfivem", "only", "profiler", "frames", "mods" };
        private static readonly string[] Modes = { "apply", "restore", "list", "status", "cleancache", "boost", "watch", "diagnose", "benchmark", "report", "graphics", "reverttweak", "exportconfig", "uninstall", "install", "selftest", "abtest", "monitor", "crashes", "nettest", "drift", "servers", "cleanbuilds", "cleannui", "plugins", "channel", "health", "adminreport", "plays",
                                                   "dnstest", "bundle", "play", "checkupdate", "update", "compatcheck", "sharecode", "importcode", "gfxadvice", "powerplan", "conflicts", "exportfivem", "importfivem", "cleanjunk", "fps", "profiler", "mods" };

        private static Args Parse(string[] argv)
        {
            var a = new Args();
            for (int i = 0; i < argv.Length; i++)
            {
                string t = argv[i];
                a.Raw.Add(t);
                string k = t.TrimStart('-', '/').ToLowerInvariant();
                if (k == "") continue;
                if (WithValue.Contains(k))
                {
                    if (i + 1 >= argv.Length || argv[i + 1].StartsWith("-")) throw new FmoException($"-{k} ต้องมีค่า");
                    a.Opt[k] = argv[++i]; a.Raw.Add(argv[i]);
                }
                else a.Opt[k] = "1";
            }
            return a;
        }

        private static readonly string Usage =
@"FrameX — ปรับแต่ง Windows สำหรับ FiveM

  (ไม่มี argument)             เปิด GUI
  -Apply -Preset Safe|Balanced|Extreme   หรือ  -Apply -Config x.json
  -DryRun                      จำลอง (ใช้ได้กับ -Apply / -Graphics / -CleanCache)
  -NoRestorePoint              ไม่สร้าง System Restore Point
  -Restore latest|<file>       กู้คืนจาก backup
  -RevertTweak <id>            ย้อนกลับเฉพาะ tweak เดียว
  -Status [-Preset x]          ตรวจว่า tweak ไหนใช้อยู่แล้ว
  -List                        แสดงรายการ tweak ทั้งหมด
  -Diagnose                    ตรวจเครื่อง + สร้าง config\recommended.json
  -Benchmark [-Runs 3] [-Seconds 60] [-Label before]   วัด FPS ด้วย PresentMon (หลายรอบ + stutter + VRAM)
  -AbTest <tweak> [-Rounds 2] [-Seconds 30]           A/B test: สลับเปิด/ปิด tweak ระหว่างเล่นแล้วเทียบ FPS
  -Monitor [-Seconds 60]       ดู GPU / VRAM / CPU / ความร้อน / DPC สด
  -Crashes [-Days 30]          วิเคราะห์ crash ของ FiveM (Event Log + log FiveM)
  -NetTest <ip:port|cfx.re/join/xxx> [-Label x]   ping / jitter / loss ไปเซิร์ฟเวอร์ + เราเตอร์
  -Drift [-Reapply]            ตรวจ tweak ที่ Windows เปลี่ยนกลับ (-Reapply = ใช้อีกครั้ง)
  -Health                      สุขภาพเครื่อง: รวมผลทุกตัวตรวจ เรียงตามความด่วน (exit 3 = มีเรื่องด่วน)
  -AdminReport [-Days 30]      ข้อความรายงานสำหรับแอดมินเซิร์ฟเวอร์ (วางใน Discord)
  -Plays                       ปัญหาที่เกิดซ้ำจากการเล่นจริง (Auto mode เก็บให้)
  -Fps                         ประวัติ FPS จากการเล่นจริง (แยกเซิร์ฟเวอร์ / ก่อน-หลังเปลี่ยน driver / tweak) + สาเหตุที่เกมสะดุด
  -Profiler <file.json> [-Frames 500]   อ่านไฟล์จาก 'profiler saveJSON' (F8 ในเกม) ว่า resource ไหนของเซิร์ฟเวอร์กิน FPS
  -Servers [-Days 30]          วิเคราะห์เซิร์ฟเวอร์จาก log FiveM: เวลาเข้า, script error, ค้าง, โหลด asset, ดาวน์โหลดล้มเหลว
  -CleanBuilds [-DryRun]       ลบไฟล์เกมของ build/client เก่าใน game-storage ที่ไม่ได้ใช้
  -CleanNui [-Days 30] [-DryRun]   ลบ NUI storage ของเซิร์ฟเวอร์ที่ไม่ได้เข้าเกิน N วัน
  -Plugins on|off              เปิด/ปิด ReShade/ENB ในโฟลเดอร์ plugins (ย้ายไฟล์ ไม่ลบ)
  -Mods on|off                 เปิด/ปิด mods ฝั่ง client ใน FiveM.app\mods (ย้ายไฟล์ ไม่ลบ)
  -Channel production|beta|canary   ช่องอัปเดตของ FiveM
  -Report                      สร้างรายงาน HTML
  -Graphics Auto|FPS|Competitive|Balanced ปรับกราฟิกในเกม (Auto = ตาม VRAM)
  -CleanJunk [-DryRun] [-Only temp,wu,...]   เคลียร์ขยะ (ค่าเริ่ม = หมวดที่ปลอดภัย, -DryRun = สแกนอย่างเดียว)
  -Conflicts                 ตรวจโปรแกรมที่ชนกับ FiveM (RTSS เก่า, booster ซ้อน, overlay, antivirus, Wi-Fi)
  -ExportFiveM / -ImportFiveM <zip>   สำรอง / คืนปุ่มลัด + ค่า FiveM
  -PowerPlan [-Use fivem|lowlat|laptop|ultimate|atom:<ชื่อ>|<GUID>] [-Import x.pow]   ดู/เลือก/เพิ่ม/นำเข้า power plan (ย้อนได้, atom:* = ชุด Atom ที่ฝังในโปรแกรม)
  -GfxAdvice [-Goal fps|balanced|quality] [-Apply]   แนะนำการตั้งค่ากราฟิกในเกมทีละรายการตามเครื่องนี้ (-Apply = ใช้ค่าที่แนะนำ)
  -CleanCache                  ล้าง cache FiveM
  -Boost                       Game Booster (กดก่อนเล่น)
  -Watch                       Auto mode (ใช้โดย scheduled task)
  -ExportConfig x.json         เขียน config เต็มทุก tweak/param (คู่กับ -Preset/-Config ได้)
  -ShareCode [-Preset x|-Config x.json]   สร้างโค้ดแชร์ชุดตั้งค่า (ส่งให้เพื่อน)
  -ImportCode <โค้ด> [-DryRun]   ใช้ชุดตั้งค่าจากโค้ดแชร์ (แสดงรายการก่อน ถามยืนยัน)
  -DnsTest [-Apply]            วัดความเร็ว DNS หลายเจ้า (-Apply = ตั้งตัวที่เร็วสุด ย้อนได้)
  -Bundle [-Dumps]             รวม log/ผลวิเคราะห์ crash เป็น zip บน Desktop (-Dumps = ใส่ไฟล์ .dmp)
  -Play <ชื่อเซิร์ฟเวอร์>            ตั้งกราฟิกตามเซิร์ฟเวอร์ที่บันทึกไว้แล้วเข้าเซิร์ฟเวอร์
  -CheckUpdate / -Update       ตรวจ / ติดตั้งเวอร์ชันใหม่จาก GitHub Releases
  -CompatCheck                 ตรวจว่า tweak ทุกตัวอ่านสถานะ/จำลองบนเครื่องนี้ได้ไม่ error (ส่งผลให้ผู้พัฒนาได้)
  -FiveMPath <dir>             โฟลเดอร์ FiveM (ค่าเริ่ม %LOCALAPPDATA%\FiveM)
  /uninstall [/quiet]          ถอนการติดตั้ง";

        // ---------------------------------------------------------------- entry
        [STAThread]   // WPF ต้องรันบน STA thread
        public static int Main(string[] argv)
        {
            Fmo.ExePath = Process.GetCurrentProcess().MainModule.FileName;
            Args a;
            try { a = Parse(argv); }
            catch (Exception e) { SetupConsole(); Out(e.Message, ConsoleColor.Red); Out(Usage); return 2; }

            // -Apply คู่กับ -DnsTest = ตั้ง DNS ที่เร็วสุด (ไม่ใช่โหมด -Apply preset)
            if (a.Has("dnstest") && a.Has("apply")) { a.Opt.Remove("apply"); a.Opt["dnsapply"] = "1"; }
            if (a.Has("gfxadvice") && a.Has("apply")) { a.Opt.Remove("apply"); a.Opt["gfxapply"] = "1"; }
            var modes = Modes.Where(a.Has).ToList();
            bool gui = modes.Count == 0;
            bool background = a.Has("watch") || a.Has("cleancache") && a.Has("quiet");
            bool cliConsole = !gui && !a.Has("watch") && !a.Has("uninstall") && !a.Has("install");

            if (a.Has("help") || a.Has("?") || a.Has("h")) { SetupConsole(); Out(Usage); return 0; }
            if (background || !cliConsole) Fmo.Quiet = true;   // โหมดเบื้องหลัง (Watch / CleanCache จาก task): ไม่มี console / MessageBox
            else SetupConsole();

            if (modes.Count > 1 && !(modes.Count == 2 && modes.Contains("exportconfig") && modes.Contains("apply")))
            { Out("ใช้ได้ทีละโหมด: " + string.Join(" / ", Modes.Select(m => "-" + m)) + " (ยกเว้น -ExportConfig คู่กับ -Apply)", ConsoleColor.Red); return Finish(2); }
            if (a.Has("dryrun") && !(a.Has("apply") || a.Has("graphics") || a.Has("cleancache") || a.Has("cleanbuilds") || a.Has("cleannui") || a.Has("importcode") || a.Has("gfxadvice") || a.Has("cleanjunk")))
            { Out("-DryRun ใช้ได้กับ -Apply / -Graphics / -CleanCache / -CleanBuilds / -CleanNui เท่านั้น", ConsoleColor.Red); return Finish(2); }
            if (a.Has("preset") && !new[] { "safe", "balanced", "extreme" }.Contains(a["preset"].ToLowerInvariant()))
            { Out("-Preset ต้องเป็น Safe / Balanced / Extreme", ConsoleColor.Red); return Finish(2); }
            if (a.Has("graphics") && !new[] { "auto", "fps", "competitive", "balanced" }.Contains(a["graphics"].ToLowerInvariant()))
            { Out("-Graphics ต้องเป็น Auto / FPS / Competitive / Balanced", ConsoleColor.Red); return Finish(2); }

            // resolve path แบบ relative ก่อน elevate (process ที่ elevate เริ่มใน System32)
            foreach (var k in new[] { "config", "exportconfig", "fivempath", "profiler" }) if (a.Has(k)) a.Opt[k] = Path.GetFullPath(a[k]);
            if (a.Has("restore") && !a["restore"].Equals("latest", StringComparison.OrdinalIgnoreCase)) a.Opt["restore"] = Path.GetFullPath(a["restore"]);

            bool readOnly = a.Has("list") || a.Has("selftest") || a.Has("sharecode") || (a.Has("exportconfig") && !a.Has("apply"));
            if (!readOnly && !Fmo.IsAdmin()) return Elevate(a, background);

            string root = Path.GetDirectoryName(Path.GetFullPath(Fmo.ExePath));
            try { Fmo.Init(root); }
            catch (Exception e) { Out("เริ่มโปรแกรมไม่ได้: " + e.Message, ConsoleColor.Red); return Finish(1); }
            if (a.Has("fivempath")) Fmo.FiveMRoot = a["fivempath"];
            // หลังอัปเดตจากชื่อเดิม (5M Optimizer): exe เดิมอาจยังถูกล็อกตอนติดตั้ง — ลบโฟลเดอร์เดิมที่เหลือว่างให้
            if (Fmo.IsInstalledCopy) try { Installer.CleanupLegacyDir(); } catch { }

            try
            {
                if (gui) return Ui.GuiHost.Run(argv);
                int rc = RunCli(a);
                return Finish(rc);
            }
            catch (Exception e)
            {
                e = Engine.Unwrap(e);
                Fmo.Log("ผิดพลาดร้ายแรง: " + e.Message + (e is FmoException ? "" : "\n" + e.StackTrace), LogLevel.ERR);
                return Finish(1);
            }
        }

        private static int Finish(int rc)
        {
            if (_ownConsole)
            {
                // เปิดหน้าต่างค้างไว้ (เหมือน -NoExit) ให้ผู้ใช้อ่านผล
                try { Out(""); Out("กด Enter เพื่อปิดหน้าต่าง...", ConsoleColor.DarkGray); Console.In.ReadLine(); } catch { }
            }
            return rc;
        }

        private static int Elevate(Args a, bool background)
        {
            var psi = new ProcessStartInfo(Fmo.ExePath, Native.JoinArgs(a.Raw.ToArray()))
            {
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = Path.GetDirectoryName(Fmo.ExePath)
            };
            try
            {
                using (var p = Process.Start(psi))
                {
                    if (a.Raw.Count == 0) return 0;   // GUI: ไม่ต้องรอ
                    p.WaitForExit();
                    return p.ExitCode;
                }
            }
            catch (Win32Exception)
            {
                // ผู้ใช้กด No ที่ UAC
                if (!background) Out("ต้องรันแบบ Administrator (กด Yes ที่หน้าต่าง UAC)", ConsoleColor.Red);
                else if (a.Raw.Count == 0) Ui.GuiHost.ShowError("ต้องรันแบบ Administrator (กด Yes ที่หน้าต่าง UAC)");
                return Finish(1);
            }
        }

        // ---------------------------------------------------------------- CLI modes
        private static JObj ResolveConfig(Args a)
        {
            if (a.Has("config")) return Engine.LoadConfig(a["config"]);
            return Engine.LoadPreset(a["preset"] ?? "Balanced");
        }

        private static int RunCli(Args a)
        {
            if (!a.Has("watch") && !a.Has("selftest") && !a.Has("list") && Fmo.UserMismatch())
                Fmo.Log($"โปรแกรมรันด้วยบัญชี {Fmo.CurrentUser()} ไม่ใช่บัญชีที่ log on อยู่ — ค่า HKCU/FiveM จะไปลงบัญชีนั้น", LogLevel.WARN);

            if (a.Has("selftest"))
            {
                var fails = Diagnostics.SelfTest();
                foreach (var f in fails) Out("FAIL " + f, ConsoleColor.Red);
                Out(fails.Count == 0 ? "selftest: ผ่านทั้งหมด" : $"selftest: ล้มเหลว {fails.Count}", fails.Count == 0 ? ConsoleColor.Green : ConsoleColor.Red);
                return fails.Count == 0 ? 0 : 1;
            }

            if (a.Has("list"))
            {
                foreach (var cat in Engine.Categories)
                {
                    Out($"\n== {cat.Value} ==", ConsoleColor.DarkYellow);
                    foreach (var t in Catalog.All.Where(x => x.Category == cat.Key))
                        Out(string.Format("{0,-20} {1,-7} {2,-6} {3}{4}", t.Id, t.Risk, t.OS == "All" ? "10/11" : t.OS, t.Name, t.Supported(Fmo.Win) ? "" : " (ไม่รองรับเครื่องนี้)"));
                }
                return 0;
            }

            if (a.Has("exportconfig") && !a.Has("apply"))
            {
                var cfg = a.Has("preset") || a.Has("config") ? ResolveConfig(a) : new JObj { ["tweaks"] = new JObj() };
                var en = Catalog.All.ToDictionary(t => t.Id, t => Engine.Enabled(cfg, t.Id));
                var pa = Catalog.All.ToDictionary(t => t.Id, t => Engine.ParamsOf(cfg, t.Id));
                Json.WriteFile(a["exportconfig"], Engine.FullConfig(en, pa, cfg.Str("name") ?? "Custom", true, cfg.Str("fivemPath")));
                Fmo.Log("เขียน config เต็มไปที่ " + a["exportconfig"], LogLevel.OK);
                return 0;
            }

            if (a.Has("status"))
            {
                var cfg = ResolveConfig(a);
                if (!string.IsNullOrWhiteSpace(cfg.Str("fivemPath")) && !a.Has("fivempath")) Fmo.FiveMRoot = cfg.Str("fivemPath");
                foreach (var t in Catalog.All)
                {
                    string st = Engine.State(t, Engine.ParamsOf(cfg, t.Id));
                    var c = st == Engine.StOn ? ConsoleColor.Green : st == Engine.StPartial ? ConsoleColor.Yellow : st == Engine.StNA ? ConsoleColor.DarkGray : ConsoleColor.Gray;
                    Out(string.Format("{0,-20} {1,-10} {2}", t.Id, st, t.Name), c);
                }
                return 0;
            }

            if (a.Has("restore")) return Backup.RestoreFile(a["restore"]) ? 0 : 1;
            if (a.Has("reverttweak"))
            {
                if (Engine.Get(a["reverttweak"]) == null) { Fmo.Log("ไม่รู้จัก tweak: " + a["reverttweak"], LogLevel.ERR); return 2; }
                return Backup.RevertTweak(a["reverttweak"]) ? 0 : 1;
            }

            if (a.Has("cleancache"))
            {
                string r = Engine.RunSingle("fivem.cache", null, a.Has("dryrun"));
                return r == "Failed" ? 1 : 0;
            }

            if (a.Has("boost"))
            {
                // ใช้รายการ Booster ที่เปิดใน preset/config (ค่าเริ่ม Balanced)
                var cfg = ResolveConfig(a);
                var pa = Catalog.All.Where(t => t.Category == "Booster").ToDictionary(t => t.Id, t => Engine.ParamsOf(cfg, t.Id));
                var en = Catalog.All.Where(t => t.Category == "Booster" && Engine.Enabled(cfg, t.Id)).Select(t => t.Id).ToList();
                Engine.Boost(pa, en);
                return 0;
            }
            if (a.Has("watch")) return AutoMode.Watch();

            if (a.Has("diagnose"))
            {
                var hw = Diagnostics.Detect();
                foreach (var d in Diagnostics.Run(hw))
                {
                    var c = d.Level == "OK" ? ConsoleColor.Green : d.Level == "INFO" ? ConsoleColor.Cyan : d.Level == "WARN" ? ConsoleColor.Yellow : ConsoleColor.Red;
                    Out(string.Format("[{0,-4}] {1,-8} {2}", d.Level, d.Area, d.Message), c);
                    if (d.Fix != "") Out("         -> " + d.Fix, ConsoleColor.DarkGray);
                }
                var (cfg, notes) = Diagnostics.Recommend(hw);
                Out("\n== แนะนำตามสเป็ก ==", ConsoleColor.DarkYellow);
                foreach (var n in notes) Out(n);
                string outp = Path.Combine(Fmo.Root, "config", "recommended.json");
                Json.WriteFile(outp, cfg);
                Out($"\nบันทึกเป็น {outp}  (ใช้: -Apply -Config \"{outp}\")", ConsoleColor.Green);
                return 0;
            }

            Func<string, bool> ask = m => { Out(m + " [y/N]", ConsoleColor.Yellow); var l = Console.In.ReadLine() ?? ""; return l.Trim().StartsWith("y", StringComparison.OrdinalIgnoreCase); };
            int IntOpt(string k, int def, int min, int max)
            {
                if (!a.Has(k)) return def;
                if (!int.TryParse(a[k], out int v) || v < min || v > max) throw new FmoException($"-{k} ต้องเป็น {min}-{max}");
                return v;
            }
            void Print(IEnumerable<Finding> fs)
            {
                foreach (var d in fs)
                {
                    var c = d.Level == "OK" ? ConsoleColor.Green : d.Level == "INFO" ? ConsoleColor.Cyan : d.Level == "WARN" ? ConsoleColor.Yellow : ConsoleColor.Red;
                    Out(string.Format("[{0,-4}] {1,-9} {2}", d.Level, d.Area, d.Message), c);
                    if (d.Fix != "") Out("          -> " + d.Fix, ConsoleColor.DarkGray);
                }
            }

            if (a.Has("benchmark"))
            {
                int sec = IntOpt("seconds", 60, 10, 3600), runs = IntOpt("runs", 1, 1, 10);
                var s = Perf.Benchmark(runs, sec, a["label"] ?? "test", ask);
                Out(""); Print(Perf.Findings(s));
                return 0;
            }

            if (a.Has("abtest"))
            {
                var r = Perf.AbTest(a["abtest"], IntOpt("rounds", 2, 2, 6), IntOpt("seconds", 30, 10, 300), ask);
                Out(""); Print(Perf.AbFindings(r));
                return 0;
            }

            if (a.Has("monitor"))
            {
                var sum = Sampler.Run(IntOpt("seconds", 60, 5, 3600), null, s => Out(Sampler.Line(s)));
                Out(""); Print(sum.Findings());
                return 0;
            }

            if (a.Has("crashes")) { Print(Doctor.Crashes(IntOpt("days", 30, 1, 365))); return 0; }
            if (a.Has("servers")) { Print(FiveMInsight.ServerFindings(IntOpt("days", 30, 1, 365))); return 0; }
            if (a.Has("plays")) { Print(PlayStats.Recurring()); return 0; }
            if (a.Has("fps")) { Print(FpsHistory.Findings(FpsHistory.Points())); Out(""); Print(Stutter.Findings()); return 0; }
            if (a.Has("profiler"))
            {
                var rep = ScriptProfiler.Analyze(a["profiler"], IntOpt("frames", 500, 1, 100000));
                Print(ScriptProfiler.Findings(rep));
                if (rep.Resources.Count > 0) { Out(""); Out(ScriptProfiler.AdminText(rep)); }
                return 0;
            }
            if (a.Has("adminreport")) { Out(FiveMInsight.AdminText(IntOpt("days", 30, 1, 365)) ?? "ไม่พบประวัติการเข้าเซิร์ฟเวอร์ใน log"); return 0; }
            if (a.Has("health"))
            {
                var rep = Health.Build(step => Out("  ... " + step, ConsoleColor.DarkGray));
                Out("\n== " + Health.Headline(rep) + " ==", ConsoleColor.DarkYellow);
                foreach (var e in rep.Errors) Out("ตรวจไม่สำเร็จ: " + e, ConsoleColor.Red);
                Print(rep.Items.Where(x => x.Level != "OK"));
                foreach (var x in rep.Items.Where(x => x.ActionId != null)) Out($"  [ปุ่ม] {x.ActionLabel} -> {x.ActionId}", ConsoleColor.DarkGray);
                return rep.Bad > 0 ? 3 : 0;
            }

            if (a.Has("cleanbuilds"))
            {
                var (rm, why) = FiveMInsight.StaleStorage();
                Out(why, ConsoleColor.DarkGray);
                if (rm.Count == 0) { Out("ไม่มีไฟล์ที่ลบได้อย่างปลอดภัย", ConsoleColor.Green); return 0; }
                FiveMInsight.CleanStorage(rm, a.Has("dryrun"));
                return 0;
            }
            if (a.Has("cleannui")) { FiveMInsight.CleanNui(IntOpt("days", 30, 1, 3650), a.Has("dryrun")); return 0; }
            if (a.Has("plugins"))
            {
                string v = a["plugins"].ToLowerInvariant();
                if (v != "on" && v != "off") { Out("-Plugins ต้องเป็น on หรือ off", ConsoleColor.Red); return 2; }
                FiveMInsight.SetPlugins(v == "on");
                return 0;
            }
            if (a.Has("mods"))
            {
                string v = a["mods"].ToLowerInvariant();
                if (v != "on" && v != "off") { Out("-Mods ต้องเป็น on หรือ off", ConsoleColor.Red); return 2; }
                FiveMInsight.SetMods(v == "on");
                return 0;
            }
            if (a.Has("channel"))
            {
                string r = Engine.RunSingle("fivem.channel", new JObj { ["Channel"] = a["channel"] }, false);
                return r == "Failed" ? 1 : 0;
            }

            if (a.Has("nettest"))
            {
                var (_, fs) = Doctor.NetTest(a["nettest"], a["label"] ?? "test");
                Out(""); Print(fs);
                return 0;
            }

            if (a.Has("drift"))
            {
                var items = Drift.Check();
                if (items.Count == 0) { Out("ไม่มี tweak ที่ถูกเปลี่ยนกลับ", ConsoleColor.Green); return 0; }
                Out(Drift.Describe(items), ConsoleColor.Yellow);
                if (!a.Has("reapply")) { Out("\nใช้ -Drift -Reapply เพื่อใช้อีกครั้ง", ConsoleColor.DarkGray); return 3; }
                var res = Drift.Reapply(items);
                return res.Results.Any(x => (string)x.Value == "Failed") ? 3 : 0;
            }

            if (a.Has("sharecode"))
            {
                var cfg = ResolveConfig(a);
                Out(Share.Encode(cfg), ConsoleColor.Green);
                Out("ส่งโค้ดนี้ให้เพื่อน — เพื่อนใช้: หน้า เครื่องมือ > โค้ดแชร์ชุดตั้งค่า > นำเข้าของเพื่อน หรือ -ImportCode <โค้ด> (path ในเครื่องไม่ถูกใส่ในโค้ด)", ConsoleColor.DarkGray);
                return 0;
            }
            if (a.Has("importcode"))
            {
                var (cfg, summary) = Share.Decode(a["importcode"]);
                Out($"ชุดตั้งค่า '{cfg.Str("name")}' ({summary.Count} รายการ):", ConsoleColor.DarkYellow);
                foreach (var s in summary) Out("  • " + s, s.StartsWith("⚠") ? ConsoleColor.Yellow : ConsoleColor.Gray);
                if (!a.Has("dryrun") && !ask("ใช้ชุดนี้เลยไหม? (ค่าเดิมถูก backup ย้อนได้)")) { Out("ยกเลิก"); return 0; }
                var res = Engine.ApplyConfig(cfg, a.Has("dryrun"), a.Has("norestorepoint"));
                return res.Results.Any(x => (string)x.Value == "Failed") ? 3 : 0;
            }
            if (a.Has("dnstest"))
            {
                var rs = DnsBench.Run(s => Out("  ... " + s, ConsoleColor.DarkGray));
                Out(""); Print(DnsBench.Findings(rs));
                var best = DnsBench.Best(rs);
                if (a.Has("dnsapply"))
                {
                    if (!DnsBench.ShouldSwitch(rs)) { Out("DNS ที่ใช้อยู่ดีอยู่แล้ว — ไม่เปลี่ยน", ConsoleColor.Green); return 0; }
                    string r = Engine.RunSingle("net.dns", new JObj { ["Servers"] = best.Servers.Cast<object>().ToList() }, false);
                    return r == "Failed" ? 1 : 0;
                }
                if (DnsBench.ShouldSwitch(rs)) Out("\nใช้ -DnsTest -Apply เพื่อตั้ง " + best.Name, ConsoleColor.DarkGray);
                return 0;
            }
            if (a.Has("cleanjunk"))
            {
                var cats = Junk.Categories();
                if (a.Has("only"))
                {
                    var ids = a["only"].Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim().ToLowerInvariant()).ToList();
                    var unknown = ids.Where(i => cats.All(c => c.Id != i)).ToList();
                    if (unknown.Count > 0) { Out("ไม่รู้จัก: " + string.Join(", ", unknown) + " — ใช้ได้: " + string.Join(", ", cats.Select(c => c.Id)), ConsoleColor.Red); return 2; }
                    cats = cats.Where(c => ids.Contains(c.Id)).ToList();
                }
                Junk.Scan(cats);
                foreach (var c in cats) Out(string.Format("{0} {1,-11} {2,9}  {3}", (a.Has("only") || c.Default) ? "[x]" : "[ ]", c.Id, Junk.Human(c.Bytes), c.Name), c.Bytes > 0 ? ConsoleColor.Gray : ConsoleColor.DarkGray);
                var go = cats.Where(c => a.Has("only") || c.Default).ToList();
                Out($"\nจะลบ {Junk.Human(go.Where(c => c.Bytes > 0).Sum(c => c.Bytes))} (ลบถาวร — เป็นไฟล์ชั่วคราว/cache)", ConsoleColor.DarkYellow);
                if (a.Has("dryrun")) return 0;
                if (!a.Has("quiet") && !ask("ลบเลยไหม?")) return 0;
                Junk.Clean(go);
                return 0;
            }
            if (a.Has("conflicts")) { Print(Conflicts.Scan()); return 0; }
            if (a.Has("exportfivem")) { FiveMSettings.Export(); return 0; }
            if (a.Has("importfivem"))
            {
                var items = FiveMSettings.Peek(a["importfivem"]);
                if (items.Count == 0) { Out("ไฟล์นี้ไม่ใช่ไฟล์สำรองค่า FiveM", ConsoleColor.Red); return 2; }
                foreach (var i in items) Out("  • " + i);
                if (!ask("คืนค่าเหล่านี้ทับของเดิม? (ไฟล์เดิมถูก backup)")) return 0;
                FiveMSettings.Import(a["importfivem"]);
                return 0;
            }
            if (a.Has("powerplan"))
            {
                if (a.Has("import")) { PowerPlans.Import(a["import"]); return 0; }
                if (a.Has("use"))
                {
                    string u = a["use"].Trim().ToLowerInvariant();
                    if (u == "ultimate") PowerPlans.AddWindowsUltimate();
                    else if (PowerPlans.Presets.Any(x => x.Id == u)) PowerPlans.UsePreset(u);
                    else if (PowerPlans.GuidRx.IsMatch(u)) PowerPlans.Activate(u);
                    else if (u.StartsWith("atom:")) PowerPlans.UsePack(u.Substring(5));
                    else { Out("-Use ต้องเป็น fivem / lowlat / laptop / ultimate / atom:<ชื่อ> หรือ GUID", ConsoleColor.Red); return 2; }
                    return 0;
                }
                var (rid, rwhy) = PowerPlans.Recommend(Diagnostics.Detect());
                foreach (var p in PowerPlans.List())
                    Out($"{(p.Active ? "●" : " ")} {p.Guid}  {p.Name}{(p.BuiltIn ? "  [Windows]" : PowerPlans.IsPack(p.Guid) ? "  [Atom]" : p.Own ? "  [FrameX]" : "")}", p.Active ? ConsoleColor.Green : ConsoleColor.Gray);
                Out("\nเพิ่มได้ฟรี (-Use <id>):", ConsoleColor.DarkYellow);
                foreach (var pr in PowerPlans.Presets) Out($"  {pr.Id,-8} {pr.Name}{(pr.Id == rid ? "  ★ แนะนำ" : "")}\n           {pr.Desc}");
                Out($"  {"ultimate",-8} Ultimate Performance (ของ Windows)");
                if (PowerPlans.Pack.Length > 0)
                    Out($"\nชุด Atom (-Use atom:<ชื่อ>): {string.Join(", ", PowerPlans.Pack.Select(x => x.Id))}", ConsoleColor.DarkYellow);
                Out("\nแนะนำ: " + rwhy, ConsoleColor.DarkGray);
                return 0;
            }
            if (a.Has("gfxadvice"))
            {
                var adv = GfxAdvisor.Build(Diagnostics.Detect(), a["goal"]?.ToLowerInvariant());
                Out(adv.Summary, ConsoleColor.DarkYellow);
                Print(GfxAdvisor.AsFindings(adv));
                Out("\nนอกเมนูกราฟิก:", ConsoleColor.DarkYellow);
                foreach (var t in adv.Tips) Out("  • " + t);
                if (!a.Has("gfxapply")) { if (adv.Differs > 0) Out($"\nควรปรับ {adv.Differs} รายการ — ใช้ -GfxAdvice -Apply (ต้องปิด FiveM)", ConsoleColor.DarkGray); return 0; }
                string r = Engine.RunSingle("fivem.graphics", new JObj { ["Profile"] = "Custom", ["Settings"] = adv.Settings }, a.Has("dryrun"));
                return r == "Failed" ? 1 : 0;
            }
            if (a.Has("bundle")) { Bundle.Create(a.Has("dumps"), s => Out("  ... " + s, ConsoleColor.DarkGray)); return 0; }
            if (a.Has("play"))
            {
                var p = ServerProfiles.Find(a["play"]);
                if (p == null) { Fmo.Log($"ไม่พบเซิร์ฟเวอร์ชื่อ '{a["play"]}' — เพิ่มที่หน้า เครื่องมือ > เซิร์ฟเวอร์ของฉัน", LogLevel.ERR); return 2; }
                ServerProfiles.Play(p);
                return 0;
            }
            if (a.Has("checkupdate") || a.Has("update"))
            {
                var info = Updater.Check();
                if (!info.Newer) { Out($"ใช้เวอร์ชันล่าสุดแล้ว ({Installer.Version})", ConsoleColor.Green); return 0; }
                Out($"มีเวอร์ชันใหม่ {info.Version} (ตอนนี้ {Installer.Version}) — {info.SizeMB} MB", ConsoleColor.Yellow);
                if (info.Notes != "") Out(info.Notes, ConsoleColor.DarkGray);
                if (!a.Has("update")) { Out("ใช้ -Update เพื่อติดตั้ง", ConsoleColor.DarkGray); return 0; }
                if (!Installer.IsInstalled) { Out("อัปเดตได้เฉพาะตัวที่ติดตั้งแล้ว", ConsoleColor.Red); return 2; }
                Updater.StartInstall(Updater.Download(info));
                return 0;
            }
            if (a.Has("compatcheck"))
            {
                var lines = Diagnostics.CompatCheck(s => Out("  ... " + s, ConsoleColor.DarkGray));
                foreach (var l in lines) Out(l, l.StartsWith("FAIL") ? ConsoleColor.Red : l.StartsWith("WARN") ? ConsoleColor.Yellow : ConsoleColor.Gray);
                return lines.Any(l => l.StartsWith("FAIL")) ? 1 : 0;
            }

            if (a.Has("report"))
            {
                string f = Tools.Report();
                try { Process.Start(new ProcessStartInfo(f) { UseShellExecute = true }); } catch { }
                return 0;
            }

            if (a.Has("graphics"))
            {
                string prof = Graphics.ProfileNames.First(x => x.Equals(a["graphics"], StringComparison.OrdinalIgnoreCase));
                string r = Engine.RunSingle("fivem.graphics", new JObj { ["Profile"] = prof }, a.Has("dryrun"));
                return r == "Failed" ? 1 : 0;
            }

            if (a.Has("apply"))
            {
                var cfg = ResolveConfig(a);
                if (a.Has("exportconfig"))
                {
                    var en = Catalog.All.ToDictionary(t => t.Id, t => Engine.Enabled(cfg, t.Id));
                    var pa = Catalog.All.ToDictionary(t => t.Id, t => Engine.ParamsOf(cfg, t.Id));
                    Json.WriteFile(a["exportconfig"], Engine.FullConfig(en, pa, cfg.Str("name") ?? "Custom", true, cfg.Str("fivemPath")));
                    Fmo.Log("เขียน config เต็มไปที่ " + a["exportconfig"], LogLevel.OK);
                }
                if (a.Has("fivempath")) cfg["fivemPath"] = a["fivempath"];
                var res = Engine.ApplyConfig(cfg, a.Has("dryrun"), a.Has("norestorepoint"));
                return res.Results.Any(x => (string)x.Value == "Failed") ? 3 : 0;
            }

            if (a.Has("install"))
            {
                bool ok = Installer.Install(silent: a.Has("quiet"));
                // อัปเดตจากในโปรแกรม: เปิด GUI รุ่นใหม่ให้ต่อ
                if (ok && a.Has("relaunch") && Installer.IsInstalled) try { Process.Start(new ProcessStartInfo(Installer.Exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(Installer.Exe) })?.Dispose(); } catch { }
                return ok ? 0 : 1;
            }
            if (a.Has("uninstall")) return Installer.Uninstall(quiet: a.Has("quiet")) ? 0 : 1;
            Out(Usage);
            return 2;
        }
    }
}
