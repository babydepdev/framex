<p align="center"><img src="src/FrameX/Resources/logo.png" width="520" alt="FrameX — FiveM Optimize"></p>

# FrameX — FiveM Optimize (C#)

โปรแกรมปรับแต่ง Windows 10/11 ให้ FiveM ได้ FPS สูงสุดและลดอาการกระตุก ทุกการเปลี่ยนแปลงถูก backup และกู้คืนได้
เขียนใหม่เป็น **C# / WPF บน .NET Framework 4.8** เป็นไฟล์ `.exe` ไฟล์เดียว ไม่เรียก PowerShell เลย

## ดาวน์โหลด / ติดตั้ง

**[⬇ ดาวน์โหลด FrameX-Setup.exe (เวอร์ชันล่าสุด)](https://github.com/babydepdev/framex/releases/latest/download/FrameX-Setup.exe)** — เปิดแล้วกด ติดตั้ง (ต้องกด Yes ที่ UAC)

ไฟล์ยังไม่ได้ลงนามดิจิทัล Windows จึงเตือนก่อนเปิด:

- เบราว์เซอร์บอกว่าไฟล์ "ไม่ค่อยมีคนดาวน์โหลด" → ในรายการดาวน์โหลดกด **…** → **เก็บไว้ (Keep)**
- หน้าจอสีน้ำเงิน **"Windows protected your PC" / "Windows ปกป้องพีซีของคุณ"** (มีแค่ปุ่ม ไม่ต้องเรียกใช้) → กดตัวหนังสือ **More info / ข้อมูลเพิ่มเติม** ใต้ข้อความ → จะมีปุ่ม **Run anyway / เรียกใช้ต่อไป** โผล่ขึ้นมา → กดปุ่มนั้น
- **"Smart App Control blocked…"** (Windows 11) → Windows Security → App & browser control → Smart App Control → ปิด (ปิดแล้วเปิดคืนไม่ได้ถ้าไม่ลง Windows ใหม่)
- ไฟล์หายเอง / แจ้งว่าเจอไวรัส → Windows Security → Virus & threat protection → Protection history → เลือกรายการ FrameX → **Allow / Restore**
- ติดตั้งลง Program Files ต้องใช้บัญชี admin (เครื่องร้านอินเทอร์เน็ตมักติดตั้งไม่ได้)

ในหน้า Release โหลดแค่ `FrameX-Setup.exe` — `FRAME-X-Setup.exe` คือไฟล์เดียวกัน (ไว้ให้ตัวอัปเดตของ 2.0.0), `.sha256` = ค่าตรวจไฟล์

## เครื่องมือที่ใช้พัฒนา

| เครื่องมือ | ใช้ทำอะไร |
|---|---|
| **.NET SDK 8** (`winget install Microsoft.DotNet.SDK.8`) | คอมไพล์โปรเจกต์ (`dotnet build`) — C# 12 |
| **.NET Framework 4.8** (target) | runtime ที่มีในทุก Windows 10/11 ผู้ใช้ไม่ต้องลงอะไรเพิ่ม |
| **WPF** | GUI (ธีมมืด, sidebar หมวด, ปุ่ม Apply กลม) |
| Microsoft.NETFramework.ReferenceAssemblies (NuGet, โหลดอัตโนมัติตอน build ครั้งแรก) | reference assemblies ของ net48 |
| Windows API / WMI / COM โดยตรง | registry (`Microsoft.Win32`), WMI (`System.Management`), Task Scheduler (COM `Schedule.Service`), `ntdll` (standby list / timer), `wintrust` (ตรวจลายเซ็น) |
| เครื่องมือ native ของ Windows | `powercfg`, `bcdedit`, `sc`, `ipconfig`, `netsh` (เรียกตรงแบบไม่ผ่าน shell) |
| แก้โค้ด | VS Code / Visual Studio 2022 / Rider เปิด `src\FrameX\FrameX.csproj` ได้เลย |

## Build

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

ได้ `dist\FrameX-Setup.exe` (รัน self-test regex ของการตรวจเครื่องให้ด้วย) + `dist\FRAME-X-Setup.exe` สำเนาชื่อเดิม

แนบทั้ง 4 ไฟล์ใน `dist\` (exe + `.sha256` ทั้งสองชื่อ) ลง GitHub Release — ตัวอัปเดตของเวอร์ชัน 2.0.0 หาเฉพาะชื่อ `FRAME-X-Setup.exe` และรับเฉพาะไฟล์ที่ ProductName = `FRAME X` (จึงยังคงไว้ใน csproj)

## exe ตัวเดียวทำ 3 อย่าง

1. **เปิดจากที่อื่น** (เช่น Downloads) → หน้าติดตั้ง: ติดตั้ง/อัปเดตไป `C:\Program Files\FrameX\FrameX.exe` (เวอร์ชันก่อน 2.2 ใช้ชื่อ `5M Optimizer` — ตัวติดตั้งย้ายโฟลเดอร์ข้อมูล, scheduled task, registry และกุญแจลายเซ็น backup มาให้เอง backup เดิมจึงกู้คืนได้ และโค้ดแชร์แบบเดิม `5MO1-` ยังนำเข้าได้; ลบเครื่องหมายไฟล์จากอินเทอร์เน็ตออกจาก exe ที่ติดตั้ง จึงถามยืนยันแค่ UAC ครั้งเดียว) + shortcut Desktop/Start Menu + Settings > Apps (เก็บ backups / logs / config เดิมไว้เมื่ออัปเดต) หรือ "เปิดโดยไม่ติดตั้ง"
2. **เปิดจากโฟลเดอร์ติดตั้ง** → โปรแกรมหลัก (GUI) — มี argument = โหมด CLI
3. **`/uninstall`** (จาก Settings > Apps) → ถามว่าจะคืนค่า Windows จาก backup ทั้งหมดก่อนไหม, ลบ scheduled tasks, shortcut, registry, ย้าย backups/logs ไป `Documents\FrameX (backup)` แล้วลบโฟลเดอร์โปรแกรม

## CLI

```
-Apply -Preset Safe|Balanced|Extreme      -Apply -Config x.json      -DryRun   -NoRestorePoint
-Restore latest|<file>     -RevertTweak <id>     -Status     -List     -Diagnose
-Benchmark [-Runs 3] -Seconds 60 -Label before     -Report     -Graphics Auto|FPS|Competitive|Balanced
-AbTest <tweak> [-Rounds 2] [-Seconds 30]     -Monitor [-Seconds 60]     -Crashes [-Days 30]
-NetTest <ip:port|cfx.re/join/xxx> [-Label x]     -Drift [-Reapply]
-Servers [-Days 30]     -CleanBuilds [-DryRun]     -CleanNui [-Days 30] [-DryRun]     -Plugins on|off     -Mods on|off     -Channel production|beta|canary
-Fps     -Profiler <file.json> [-Frames 500]
-CleanCache     -Boost     -Watch     -ExportConfig x.json     -FiveMPath <dir>     -selftest
```

ใช้ได้ทีละโหมด, path แบบ relative ถูก resolve ก่อน elevate, UAC ถูกปฏิเสธ = exit 1, Apply ที่มีรายการ Failed = exit 3

## โครงสร้าง

```
src/FrameX/
  Program.cs              entry: CLI + self-elevate + console + เลือก GUI/ตัวติดตั้ง
  Installer.cs            ติดตั้ง / อัปเดต / ถอนการติดตั้ง
  Core/Fmo.cs             สถานะกลาง, log (เปลี่ยนไฟล์ตามวัน), WinInfo, ตรวจบัญชี
  Core/Json.cs            JSON parser/writer (คงลำดับ key, ไม่แปลงวันที่, เขียน atomic)
  Core/Reg.cs             registry 64-bit, DWord > 2^31, ลบ value แบบ literal
  Core/Backup.cs          backup session, restore, ย้อนทีละ tweak
  Core/Ops.cs             เขียน registry + backup, service, powercfg/bcdedit, ไฟล์, INI, undo action whitelist
  Core/SysApi.cs          Memory Compression, Defender, NIC, DNS, Task Scheduler, Restore Point
  Core/FiveM.cs           path FiveM / exe ทุก build, ลบไฟล์แบบปลอดภัย (ไม่ตาม junction)
  Tweaks/Catalog.cs       รายการ tweak ทั้งหมด (56 รายการ)
  Tweaks/Tweak.cs         engine: apply / state / config / preset / boost
  Tweaks/Extras.cs        graphics profiles, startup apps, NVIDIA .nip
  Tweaks/Booster.cs       standby list, kill bg, priority/affinity, timer resolution
  Tweaks/AutoMode.cs      scheduled task + watcher
  Tweaks/Diagnostics.cs   ตรวจเครื่อง + แนะนำ + self-test regex
  Tweaks/Tools.cs         PresentMon / NPI (ดาวน์โหลดเมื่อยืนยัน + ตรวจลายเซ็น), วัด FPS, รายงาน HTML
  Tweaks/Perf.cs          วัดหลายรอบ + ช่วงความเชื่อมั่น 95%, วิเคราะห์ stutter, CPU/GPU-bound, A/B test ทีละ tweak, กราฟ frame time
  Tweaks/Monitor.cs       live monitor: GPU/VRAM (perf counter), ความร้อน/throttle (nvidia-smi), CPU clock, DPC/ISR
  Tweaks/Drift.cs         จำ tweak ที่ apply (config\applied.json) + ตรวจ/แจ้งเตือนเมื่อ Windows Update เปลี่ยนกลับ
  Tweaks/FiveMInsight.cs  อ่าน log FiveM แยกราย server (เวลาเข้า, SCRIPT ERROR, ค้าง, asset ระหว่างเล่น, ดาวน์โหลดล้มเหลว), ล้าง game-storage ของ build เก่า, NUI storage, plugins, update channel
  Tweaks/Doctor.cs        วิเคราะห์ crash (Event Log + log FiveM), ทดสอบ ping/jitter/loss, โปรแกรมที่ชนกับ FiveM
  Tweaks/FpsInsight.cs    ประวัติ FPS จากการเล่นจริง (แยกเซิร์ฟเวอร์ / ก่อน-หลังเปลี่ยน driver / tweak), หาสาเหตุกระตุก (จับคู่เฟรมกระตุกกับโปรแกรมที่แย่ง CPU/GPU/ดิสก์), แนะนำค่าจำกัด FPS
  Tweaks/AutoTune.cs      FPS เป้าหมาย: ลดกราฟิกของเซิร์ฟเวอร์ที่บันทึกไว้ทีละขั้นหลังเล่นจริง (Auto mode) แล้ววัดผลรอบถัดไป — ไม่ดีขึ้นคืนค่าเดิม
  Tweaks/ScriptProfiler.cs อ่านไฟล์จาก 'profiler saveJSON' (F8 ใน FiveM) จัดอันดับ resource ของเซิร์ฟเวอร์ตาม ms ต่อเฟรม + ข้อความส่งแอดมิน
  Ui/                     WPF: MainWindow, SetupWindow, Dialogs, ToolWindows (ผลลัพธ์ / A/B / Live monitor), Theme
config/presets/*.json     safe / balanced / extreme (ฝังใน exe)
build.ps1                 build + copy ไป dist
```

## ความปลอดภัย

- ทุกค่าที่แก้ถูก backup ก่อน (ค่าเท่าเดิม = ไม่แตะ/ไม่ backup), เขียนไฟล์ backup แบบ atomic หลังทุก tweak
- ไฟล์ backup เก็บเฉพาะ undo action ที่ whitelist ไว้และ validate ค่าก่อนทำ (ไม่เก็บคำสั่ง shell)
- key registry ที่โปรแกรมสร้างถูกลบตอนกู้คืนถ้าไม่มีค่าเหลือ
- Auto mode / ล้าง cache ตามเวลา รันเฉพาะจาก Program Files (ผู้ใช้ธรรมดาแก้ไม่ได้) และปฏิเสธถ้าบัญชีไม่ตรงกับคนที่ log on
- ลบไฟล์: ปฏิเสธ root ไดรฟ์ / Windows / Program Files / ProgramData / โพรไฟล์ / Documents / Desktop / Downloads / โฟลเดอร์ที่มีโปรแกรมนี้ (รวม path แบบ 8.3) และไม่ตาม junction/symlink
- ไม่แตะไฟล์เกม/หน่วยความจำของเกม — ปรับเฉพาะการตั้งค่า Windows
- ไม่ดาวน์โหลดอะไรโดยไม่ถาม; PresentMon ตรวจลายเซ็น `O=Intel Corporation` ทุกครั้งก่อนรัน

## License

โค้ดของ FrameX ใช้ [MIT License](LICENSE)
ยกเว้นโฟลเดอร์ `atom/` (สคริปต์และ power plan จากชุมชน ไม่อยู่ภายใต้ MIT) และฟอนต์ Inter / Noto Sans Thai (SIL Open Font License)

การลงนามดิจิทัลของไฟล์ใน Release: ดู [Code signing policy](CODE_SIGNING_POLICY.md) — Free code signing provided by SignPath.io, certificate by SignPath Foundation (หลังได้รับอนุมัติ)
