using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using System.Text.RegularExpressions;
using System.Threading;
using FrameX.Core;

namespace FrameX.Tweaks
{
    /// <summary>Auto mode: scheduled task + watcher loop</summary>
    public static class AutoMode
    {
        public static string InstalledExe => Path.Combine(Fmo.InstallDir, Fmo.AppName + ".exe");

        /// <summary>task สิทธิ์ admin ต้องรันโปรแกรมจาก Program Files (ผู้ใช้ธรรมดาแก้ไม่ได้) — ห้ามรันจาก Downloads/Desktop</summary>
        private static string RequireInstalled()
        {
            string exe = InstalledExe;
            if (!File.Exists(exe)) throw new FmoException("ต้องติดตั้งโปรแกรมก่อน (เปิดไฟล์ติดตั้งแล้วกด 'ติดตั้ง') — scheduled task สิทธิ์ admin จะรันได้เฉพาะจาก " + Fmo.InstallDir);
            if (Fmo.UserMismatch()) throw new FmoException("รันด้วยบัญชี admin คนละคนกับที่ log on อยู่ — log on ด้วยบัญชีที่เล่นเกม (ต้องเป็น admin) แล้ว Apply ใหม่");
            return exe;
        }

        private static string TaskXml(string exe, string args, string triggerXml)
        {
            string user = SecurityElement.Escape(Fmo.CurrentUser());
            return $@"<?xml version=""1.0"" encoding=""UTF-16""?>
<Task version=""1.2"" xmlns=""http://schemas.microsoft.com/windows/2004/02/mit/task"">
  <RegistrationInfo><Author>FrameX</Author><Description>FrameX ({SecurityElement.Escape(args)})</Description></RegistrationInfo>
  <Triggers>{triggerXml}</Triggers>
  <Principals><Principal id=""Author""><UserId>{user}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <StartWhenAvailable>true</StartWhenAvailable>
    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
    <Priority>7</Priority>
    <Enabled>true</Enabled>
  </Settings>
  <Actions Context=""Author""><Exec><Command>""{SecurityElement.Escape(exe)}""</Command><Arguments>{SecurityElement.Escape(args)}</Arguments><WorkingDirectory>{SecurityElement.Escape(Path.GetDirectoryName(exe))}</WorkingDirectory></Exec></Actions>
</Task>";
        }

        // ---------------------------------------------------------------- เปิดโปรแกรมเองเมื่อเปิดเครื่อง (ตัวเลือกของแอป ไม่ใช่ tweak — ไม่เก็บใน backup)
        public const string TaskAutoStart = "5M Optimizer AutoStart";

        public static bool AutoStartEnabled
        {
            get { try { return Tasks.Exists(Fmo.TaskFolder, TaskAutoStart); } catch { return false; } }
        }

        /// <summary>
        /// task ตอน log on สิทธิ์สูงสุด -> เปิด GUI โดยไม่เด้ง UAC (ใส่ใน Startup ธรรมดาจะถาม UAC ทุกครั้ง)
        /// รันจาก Program Files เท่านั้น (เหมือน Auto mode) และหน่วง 20 วินาทีให้ desktop พร้อมก่อน
        /// </summary>
        public static void SetAutoStart(bool on)
        {
            if (!on) { Tasks.Delete(Fmo.TaskFolder, TaskAutoStart); Fmo.Log("ปิดการเปิดโปรแกรมเองเมื่อเปิดเครื่องแล้ว", LogLevel.OK); return; }
            string exe = RequireInstalled();
            string trig = $"<LogonTrigger><Enabled>true</Enabled><UserId>{SecurityElement.Escape(Fmo.CurrentUser())}</UserId><Delay>PT20S</Delay></LogonTrigger>";
            Tasks.Register(Fmo.TaskFolder, TaskAutoStart, TaskXml(exe, "", trig));
            Fmo.Log("เปิดโปรแกรมเองเมื่อเปิดเครื่องแล้ว (หลังล็อกอิน ~20 วินาที ไม่ถาม UAC)", LogLevel.OK);
        }

        private static void Register(string name, string args, string trigger)
        {
            if (!Tasks.Exists(Fmo.TaskFolder, name) && Backup.FirstTouch("FMOTASK|" + name)) Backup.Add(Backup.Action("TaskUnregister", "TaskName", name));
            if (Fmo.DryRun) { Fmo.Log($"  [จำลอง] สร้าง scheduled task '{name}' : {args}", LogLevel.DRY); return; }
            string exe = RequireInstalled();
            Tasks.Register(Fmo.TaskFolder, name, TaskXml(exe, args, trigger));
            Fmo.Log($"  scheduled task '{Fmo.TaskFolder}{name}' -> \"{exe}\" {args}");
        }

        public static void InstallWatchTask(P p)
        {
            if (!Fmo.DryRun) RequireInstalled();
            string cfg = Path.Combine(Fmo.InstallDir, "config", "watch.json");
            if (!Fmo.DryRun) { Json.WriteFile(cfg, p.Map); Fmo.Log("  บันทึกค่า -> " + cfg); }
            string trig = $"<LogonTrigger><Enabled>true</Enabled><UserId>{SecurityElement.Escape(Fmo.CurrentUser())}</UserId></LogonTrigger>";
            Register(Catalog.TaskAutoBoost, "--watch", trig);
            if (!Fmo.DryRun)
            {
                Tasks.Run(Fmo.TaskFolder, Catalog.TaskAutoBoost);
                Fmo.Log("  Auto mode ทำงานแล้ว (และจะเริ่มเองทุกครั้งที่ log on)", LogLevel.OK);
            }
        }

        public static void InstallCleanTask(P p)
        {
            string day = p.Str("DayOfWeek"), time = p.Str("Time");
            var days = new[] { "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday" };
            string d = days.FirstOrDefault(x => x.Equals(day, StringComparison.OrdinalIgnoreCase)) ?? throw new FmoException("DayOfWeek ต้องเป็น Monday..Sunday");
            var m = Regex.Match(time, @"^([01]?\d|2[0-3]):([0-5]\d)$");
            if (!m.Success) throw new FmoException("Time ต้องเป็นรูปแบบ HH:mm");
            string start = $"2024-01-07T{int.Parse(m.Groups[1].Value):00}:{m.Groups[2].Value}:00";
            string trig = $"<CalendarTrigger><StartBoundary>{start}</StartBoundary><Enabled>true</Enabled><ScheduleByWeek><DaysOfWeek><{d} /></DaysOfWeek><WeeksInterval>1</WeeksInterval></ScheduleByWeek></CalendarTrigger>";
            Register(Catalog.TaskCacheClean, "--cleancache --quiet", trig);
        }

        // ================================================================ watcher loop (exe --watch จาก scheduled task)
        public static int Watch()
        {
            if (!Fmo.IsInstalledCopy) { Fmo.Log("Auto mode ต้องรันจากโฟลเดอร์ติดตั้ง " + Fmo.InstallDir, LogLevel.ERR); return 1; }
            if (Fmo.UserMismatch()) { Fmo.Log("Auto mode: บัญชีที่รันไม่ตรงกับคนที่ log on — หยุดทำงาน", LogLevel.ERR); return 1; }
            using (var mutex = new Mutex(true, "Global\\5MOptimizerWatch", out bool created))
            {
                if (!created)
                {
                    // ตัวเก่าอาจกำลังถูกหยุด (task restart / อัปเดต) -> รอสักครู่ก่อนยอมแพ้
                    bool got;
                    try { got = mutex.WaitOne(TimeSpan.FromSeconds(15)); }
                    catch (AbandonedMutexException) { got = true; }   // ตัวเก่าถูก kill -> ได้ mutex
                    if (!got) { Fmo.Log("Auto mode ทำงานอยู่แล้ว", LogLevel.WARN); return 0; }
                }
                var t = Engine.Get("auto.watch");
                JObj ov = null;
                string cfg = Path.Combine(Fmo.Root, "config", "watch.json");
                try { if (File.Exists(cfg)) ov = Json.ReadFile(cfg) as JObj; } catch (Exception e) { Fmo.Log("อ่าน watch.json ไม่ได้: " + e.Message, LogLevel.WARN); }
                var p = new P(Engine.MergeParams(t, ov));
                int poll = (int)Math.Max(1, Math.Min(60, p.Long("PollSec")));
                Fmo.Log($"===== Auto mode เริ่มทำงาน (ตรวจทุก {poll} วินาที) =====", LogLevel.HEAD);
                // Win10 2004+ (build 19041-21999): timer resolution แยกราย process -> ไม่มีผลกับเกม จึงข้าม
                bool useTimer = Fmo.Win.IsWin11 || Fmo.Win.Build < 19041;
                double timerMs = p.Dbl("TimerResolutionMs");
                if (!useTimer && timerMs > 0) Fmo.Log("Windows 10 2004+: ข้าม timer resolution (Windows ไม่ให้ตั้งข้าม process)", LogLevel.WARN);
                bool active = false;
                var handled = new HashSet<int>();
                var pending = new Dictionary<int, (DateTime at, int tries)>();
                DateTime lastCheck = DateTime.MinValue;
                // ตรวจ tweak ที่ถูก Windows เปลี่ยนกลับ: 2 นาทีหลัง log on แล้วทุก 6 ชั่วโมง (เฉพาะตอนไม่ได้เล่น)
                bool driftOn = p.Bool("DriftCheck");
                DateTime nextDrift = DateTime.Now.AddMinutes(2);
                // บันทึกไฟล์ game-storage ที่เกมใช้จริง (ใช้ตัดสินว่าไฟล์ build ไหนลบได้) — 2 นาทีหลังเกมเปิด ครั้งเดียวต่อการเล่น
                DateTime recordStorageAt = DateTime.MaxValue;
                // สรุปการเล่นแต่ละครั้ง (VRAM / ความร้อน / NUI / DPC) — เก็บเองระหว่างเล่นจริง
                bool playStats = p.Bool("PlayStats");
                Sampler play = null; DateTime playStart = DateTime.MinValue;
                // ตัวเลือก "ตอนเล่น" (สลับ power plan / พักอัปเดต / สรุปหลังเล่น / driver) — อ่านใหม่ทุกครั้งที่เกมเริ่ม
                var ap = AutoPlay.Load();
                FrameMeter meter = null;
                try { AutoPlay.Recover(); } catch { }
                DateTime nextDriver = DateTime.Now.AddMinutes(1);
                while (true)
                {
                    try
                    {
                        var procs = FiveM.GameProcesses();
                        if (driftOn && procs.Count == 0 && DateTime.Now >= nextDrift)
                        {
                            nextDrift = DateTime.Now.AddHours(6);
                            Drift.CheckAndNotify();
                        }
                        if (procs.Count == 0 && DateTime.Now >= nextDriver)
                        {
                            nextDriver = DateTime.Now.AddHours(1);
                            ap = AutoPlay.Load();
                            if (ap.DriverWatch) try { AutoPlay.CheckDriver(true); } catch (Exception e) { Fmo.Log("ตรวจ driver: " + e.Message, LogLevel.WARN); }
                        }
                        try
                        {
                            if (procs.Count > 0)
                            {
                                if (!active)
                                {
                                    active = true;
                                    Fmo.Log("ตรวจพบ FiveM — เริ่ม boost", LogLevel.OK);
                                    recordStorageAt = DateTime.Now.AddMinutes(2);
                                    ap = AutoPlay.Load();
                                    try { AutoPlay.GameStarted(ap); } catch (Exception e) { Fmo.Log("ตอนเล่น: " + e.Message, LogLevel.WARN); }
                                    // TrackOthers: จดภาระของโปรแกรมอื่นทุกวินาที ไว้หาว่าอะไรทำให้กระตุก (Stutter)
                                    if ((playStats || ap.Summary) && play == null) { try { play = new Sampler(procs[0].Id) { TrackOthers = playStats }; play.Start(); playStart = DateTime.Now; } catch { play = null; } }
                                    // วัด FPS ระหว่างเล่นเสมอเมื่อเก็บสรุปการเล่น (ประวัติ FPS) — ใช้ PresentMon (ETW, ไม่ inject เข้าเกม)
                                    if ((playStats || ap.Summary) && meter == null) { try { meter = new FrameMeter("5MOWatch"); if (!meter.Start(procs[0].Id)) { meter.Dispose(); meter = null; } } catch { meter = null; } }
                                    if (timerMs > 0 && useTimer) Booster.SetTimer(timerMs, false);
                                    if (p.Bool("KillBackground")) Booster.KillBackground(p.List("KillProcesses"));
                                    if (p.Bool("PurgeOnStart")) Booster.PurgeMemory(4);
                                }
                                foreach (var pr in procs)
                                {
                                    if (handled.Contains(pr.Id)) continue;
                                    // รอเกมเริ่มเสร็จ 5 วินาที ไม่บล็อก loop + retry สูงสุด 5 ครั้ง
                                    if (!pending.TryGetValue(pr.Id, out var pe)) { pending[pr.Id] = (DateTime.Now.AddSeconds(5), 0); continue; }
                                    if (DateTime.Now < pe.at) continue;
                                    try
                                    {
                                        pr.Refresh();
                                        var _ = pr.Handle;
                                        Booster.SetLive(pr, p.Str("Priority"), p.Str("Affinity"));
                                        handled.Add(pr.Id); pending.Remove(pr.Id);
                                    }
                                    catch
                                    {
                                        if (pe.tries + 1 >= 5) { handled.Add(pr.Id); pending.Remove(pr.Id); }
                                        else pending[pr.Id] = (DateTime.Now.AddSeconds(5), pe.tries + 1);
                                    }
                                }
                                if (DateTime.Now >= recordStorageAt) { recordStorageAt = DateTime.MaxValue; FiveMInsight.RecordInUse(); }
                                if (play != null && play.Pid != procs[0].Id)
                                {
                                    play.Pid = procs[0].Id;   // เกมเปิดใหม่ (เปลี่ยน build) ระหว่างเล่น
                                    // PresentMon ผูกกับ pid เดิม (ปิดเองเมื่อ process จบ) -> เริ่มวัดตัวใหม่ ค่าสะสมเดิมหายแต่ไม่ผิด
                                    if (meter != null) { meter.Dispose(); meter = new FrameMeter("5MOWatch"); if (!meter.Start(procs[0].Id)) { meter.Dispose(); meter = null; } }
                                }
                                if (p.Bool("PurgeStandby") && (DateTime.Now - lastCheck).TotalSeconds >= Math.Max(2, p.Long("CheckIntervalSec")))
                                {
                                    lastCheck = DateTime.Now;
                                    if (Booster.MemoryState(out long sb, out long free) && sb >= p.Long("StandbyThresholdMB") && free < p.Long("FreeThresholdMB"))
                                    {
                                        Fmo.Log($"standby {sb}MB / free {free}MB — ล้าง standby");
                                        Booster.PurgeMemory(4);
                                    }
                                }
                            }
                            else if (active)
                            {
                                active = false; handled.Clear(); pending.Clear();
                                Fmo.Log("FiveM ปิดแล้ว — คืนค่า", LogLevel.OK);
                                if (timerMs > 0 && useTimer) Booster.SetTimer(timerMs, true);
                                try { AutoPlay.GameEnded(); } catch (Exception e) { Fmo.Log("คืนค่าหลังเล่น: " + e.Message, LogLevel.WARN); }
                                FrameMeter.Result fps = null;
                                List<DateTime> hitches = null;
                                if (meter != null) { try { fps = meter.Summary(); hitches = meter.Hitches(); } catch { } meter.Dispose(); meter = null; }
                                if (play != null)
                                {
                                    var end = DateTime.Now;
                                    try
                                    {
                                        var sum = play.Stop();
                                        Stutter.Report st = null;
                                        if (fps != null && hitches != null) { try { st = Stutter.Analyze(play.Snapshot(), hitches, fps.Hitches, (end - playStart).TotalMinutes); } catch { } }
                                        play.Dispose();
                                        JObj rec = playStats ? PlayStats.Save(sum, playStart, end, fps, st) : null;
                                        // FPS เป้าหมาย: ลด/คืนกราฟิกของเซิร์ฟเวอร์ที่บันทึกไว้ตามผลการเล่นครั้งนี้
                                        try { string tune = AutoTune.AfterPlay(rec); if (tune != null) Toast.Show("FrameX: FPS เป้าหมาย", tune, warn: false); }
                                        catch (Exception e) { Fmo.Log("FPS เป้าหมาย: " + e.Message, LogLevel.WARN); }
                                        if (ap.Summary) AutoPlay.NotifySummary(sum, fps, playStart, end, st);
                                    }
                                    catch (Exception e) { Fmo.Log("บันทึกการเล่นไม่ได้: " + e.Message, LogLevel.WARN); }
                                    play = null;
                                }
                            }
                        }
                        finally { foreach (var pr in procs) pr.Dispose(); }
                    }
                    catch (Exception e) { Fmo.Log("Auto mode: " + e.Message, LogLevel.WARN); }
                    Thread.Sleep(poll * 1000);
                }
            }
        }
    }
}
