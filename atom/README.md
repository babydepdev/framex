# Atom (PostInstall pack)

สคริปต์ปรับแต่ง Windows หลังติดตั้ง (`.bat` / `.reg` / `.cmd` / `.pow` / `.nip` / `.ps1`) ย้ายมาจาก `C:\Project Atom`
วิธีใช้และคำเตือนของแต่ละหมวดอยู่ใน [`PostInstall/Read Me.txt`](PostInstall/Read%20Me.txt)

> โฟลเดอร์นี้เป็นสคริปต์แยกต่างหาก **ไม่ได้ถูกฝังใน FRAME X** และไม่มีระบบ backup/กู้คืนของโปรแกรม
> หลายตัวปิดระบบความปลอดภัย (Defender, Firewall, UAC, SmartScreen, VBS, Windows Update) — สร้าง restore point ก่อนทุกครั้ง

## ไฟล์ที่ไม่ได้นำมา

ไม่เก็บโปรแกรมของบุคคลที่สาม (`.exe` / `.dll` / `.msix` / `.zip`) ไว้ใน repo เพราะติดเรื่องสิทธิ์การแจกจ่ายต่อและทำให้ repo ใหญ่ขึ้นถาวร
ถ้าต้องใช้ ให้ดาวน์โหลดจากผู้พัฒนาแล้ววางไว้ที่ path เดิม

| โฟลเดอร์ | ไฟล์ |
|---|---|
| `PostInstall/4 Hardware/GPU/AMD/Tools/` | MoreClockTool.exe, MorePowerTool.exe, RadeonMod.exe, RadeonSoftwareSlimmer/ (ทั้งโฟลเดอร์) |
| `PostInstall/4 Hardware/GPU/Nvidia/Driver/` | NVCleanstall_1.19.0.exe |
| `PostInstall/4 Hardware/GPU/Nvidia/Inspector/` | nvidiaProfileInspector.exe |
| `PostInstall/4 Hardware/GPU/Nvidia/Services/` | NVIDIA Control Panel.exe |
| `PostInstall/5 Advanced/Affinity Policy/` | AutoGpuAffinity.zip, LatencyMon.exe, intPolicy_x64.exe, intPolicy_x86.exe |
| `PostInstall/5 Advanced/Services Lab/` | !NSudo.exe |
| `PostInstall/5 Advanced/Timer Resolution/` | SetTimerResolution.exe, MeasureSleep.exe, dpclat.exe |
| `PostInstall/5 Advanced/Windows Update Disabler/` | PsExec.exe |
| `PostInstall/6 Tools/` | 00 7-Zip, 02 Winaero Tweaker, 03 OOSU10, 04 WPD, 05 DeviceCleanup, 06 MSI Utility V3, 07 ParkControl, 08 Process Lasso, 09 Lightshot, 10 AltTabTer, 11 iView PhotoViewer, 12 UnparkCpu, 13 PowerSettings Explorer, 15 Autoruns, 16 Brave, 17 RawAccel.zip |
| `PostInstall/6 Tools/Remove Edge/` | Remove-Edge.exe, Remove-EdgeWeb.exe, Remove-NoTerm.exe |
| `PostInstall/7 Reverts & Fixes/System/Services/Other Services/` | MS_Store.msix |

สคริปต์ที่ใช้งานไม่ได้ถ้าไม่มีไฟล์ข้างบน:

- `5 Advanced/Windows Update Disabler/disable updates.bat`, `reenable updates.bat` — ต้องมี `PsExec.exe` ในโฟลเดอร์เดียวกัน
- `5 Advanced/Timer Resolution/Timer Resolution.ps1`, `bench.ps1` — ต้องมี `SetTimerResolution.exe` / `MeasureSleep.exe`

สคริปต์ใน `7 Reverts & Fixes/ToolBox/` และ `4 Hardware/GPU/Nvidia/Services/` บางตัวเรียก `C:\Windows\AtlasModules\nsudo` ซึ่งมีเฉพาะเครื่องที่ลง AtlasOS
