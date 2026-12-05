using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace FrameX.Core
{
    /// <summary>
    /// อ่านปุ่มคีย์บอร์ด/เมาส์ด้วย Raw Input (RIDEV_INPUTSINK) บนหน้าต่าง message-only ใน thread ของตัวเอง
    /// แค่ "ฟัง" อย่างเดียว: ไม่ใช้ SetWindowsHookEx (ไม่เพิ่ม input latency) · ไม่ส่งปุ่มปลอม · ไม่แตะหน่วยความจำของ FiveM
    /// ไม่เก็บ/ไม่ส่งปุ่มที่กดไปไหน — ส่งต่อให้ overlay วาดเท่านั้น
    /// แปลงปุ่มจาก scan code (ตำแหน่งปุ่มจริง) ไม่ใช่ตัวอักษร จึงใช้ได้กับคีย์บอร์ดภาษาไทย
    /// </summary>
    public sealed class RawInput : IDisposable
    {
        // ---------------------------------------------------------------- แปลง scan code -> ชื่อปุ่ม (ทดสอบใน SelfTest)
        /// <summary>
        /// ชื่อปุ่มจาก scan code (set 1) — คืน null ถ้าไม่ใช่ปุ่มที่ overlay รู้จัก
        /// e0 = ปุ่มชุดขยาย (Ctrl/Alt ขวา, ลูกศร, Insert/Home/…, ปุ่มมีเดีย) · e1 = Pause
        /// ปุ่มฝั่งขวาใช้ชื่อแยก (RCtrl / RAlt / RShift) จึงไม่ไปติดไฟปุ่มฝั่งซ้าย · numpad ขึ้นต้นด้วย Num
        /// </summary>
        public static string KeyFromScan(int makeCode, bool e0, bool e1)
        {
            if (e1) return makeCode == 0x1D ? "Pause" : null;   // Pause = E1 1D (แล้วตามด้วย 45 ที่ต้องข้าม — ดู Read)
            if (e0)
            {
                switch (makeCode)
                {
                    case 0x5B: return "Win";     // Win ซ้าย
                    case 0x5C: return "RWin";
                    case 0x5D: return "Menu";
                    case 0x1D: return "RCtrl";
                    case 0x38: return "RAlt";    // Alt ขวา / AltGr
                    case 0x1C: return "NumEnter";   // Enter ของ numpad
                    case 0x35: return "Num/";
                    case 0x37: return "PrtSc";
                    case 0x46: return "Pause";      // Ctrl+Pause (Break)
                    case 0x52: return "Ins";
                    case 0x47: return "Home";
                    case 0x49: return "PgUp";
                    case 0x53: return "Del";
                    case 0x4F: return "End";
                    case 0x51: return "PgDn";
                    case 0x48: return "Up";
                    case 0x4B: return "Left";
                    case 0x50: return "Down";
                    case 0x4D: return "Right";
                    default: return null;        // Shift ปลอมของลูกศร (E0 2A / E0 36), ปุ่มมีเดีย (E0 20/22/2E/30 ...)
                }
            }
            if (makeCode >= 0x3B && makeCode <= 0x44) return "F" + (makeCode - 0x3A);   // F1–F10
            return makeCode >= 0 && makeCode < Plain.Length ? Plain[makeCode] : null;
        }

        // scan code ปกติ (ไม่มี E0) 0x00–0x58 -> ชื่อปุ่ม (null = ไม่แสดง เช่น numpad)
        private static readonly string[] Plain = BuildPlain();
        private static string[] BuildPlain()
        {
            var a = new string[0x59];
            void Row(int first, params string[] names) { for (int i = 0; i < names.Length; i++) a[first + i] = names[i]; }
            Row(0x01, "Esc", "1", "2", "3", "4", "5", "6", "7", "8", "9", "0", "-", "=", "Back", "Tab");
            Row(0x10, "Q", "W", "E", "R", "T", "Y", "U", "I", "O", "P", "[", "]", "Enter", "Ctrl");
            Row(0x1E, "A", "S", "D", "F", "G", "H", "J", "K", "L", ";", "'", "`", "Shift", "\\");
            Row(0x2C, "Z", "X", "C", "V", "B", "N", "M", ",", ".", "/", "RShift");
            a[0x38] = "Alt"; a[0x39] = "Space"; a[0x3A] = "Caps"; a[0x57] = "F11"; a[0x58] = "F12";
            a[0x37] = "Num*"; a[0x45] = "NumLock"; a[0x46] = "ScrLk"; a[0x54] = "PrtSc";   // 0x54 = Alt+PrintScreen
            // numpad (ไม่มี E0 = ปุ่ม numpad เสมอ ไม่ว่า NumLock เปิดหรือปิด — ลูกศร/Home ชุดแยกจะมี E0)
            Row(0x47, "Num7", "Num8", "Num9", "Num-", "Num4", "Num5", "Num6", "Num+", "Num1", "Num2", "Num3", "Num0", "Num.");
            return a;
        }

        /// <summary>
        /// โหมด "ซ่อนตอนพิมพ์แชท": กด T (เปิดแชทใน FiveM) -> หยุดแสดงปุ่มคีย์บอร์ด จนกว่าจะกด Enter หรือ Esc
        /// ปุ่มที่ปล่อย (key up) ผ่านได้เสมอ เพื่อให้ปุ่มที่ค้างไฟดับ
        /// </summary>
        public sealed class ChatGate
        {
            public bool Enabled = true;
            public bool Hidden { get; private set; }

            /// <summary>true = แสดงเหตุการณ์นี้ได้</summary>
            public bool Allow(string key, bool down)
            {
                if (!Enabled) { Hidden = false; return true; }
                if (!down) return true;
                if (!Hidden && key == "T") { Hidden = true; return false; }
                if (Hidden && (key == "Enter" || key == "NumEnter" || key == "Esc")) { Hidden = false; return false; }
                return !Hidden;
            }

            public void Reset() { Hidden = false; }
        }

        // ---------------------------------------------------------------- Win32
        private delegate IntPtr WndProcFn(IntPtr h, uint msg, IntPtr w, IntPtr l);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WNDCLASSEX
        {
            public uint cbSize, style; public IntPtr lpfnWndProc; public int cbClsExtra, cbWndExtra;
            public IntPtr hInstance, hIcon, hCursor, hbrBackground; public string lpszMenuName, lpszClassName; public IntPtr hIconSm;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RAWINPUTDEVICE { public ushort usUsagePage, usUsage; public uint dwFlags; public IntPtr hwndTarget; }

        [StructLayout(LayoutKind.Sequential)]
        private struct RAWINPUTHEADER { public uint dwType, dwSize; public IntPtr hDevice, wParam; }

        [StructLayout(LayoutKind.Sequential)]
        private struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int x, y; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern ushort RegisterClassEx(ref WNDCLASSEX c);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool UnregisterClass(string cls, IntPtr hInst);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateWindowEx(int ex, string cls, string name, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
        [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr h);
        [DllImport("user32.dll")] private static extern IntPtr DefWindowProc(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] private static extern int GetMessage(out MSG m, IntPtr h, uint min, uint max);
        [DllImport("user32.dll")] private static extern IntPtr DispatchMessage(ref MSG m);
        [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] private static extern void PostQuitMessage(int code);
        [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] d, uint n, uint size);
        [DllImport("user32.dll")] private static extern uint GetRawInputData(IntPtr h, uint cmd, IntPtr data, ref uint size, uint headerSize);
        [DllImport("user32.dll")] private static extern uint MapVirtualKey(uint code, uint type);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string name);

        private const uint WM_INPUT = 0x00FF, WM_CLOSE = 0x0010, WM_DESTROY = 0x0002;
        private const uint RID_INPUT = 0x10000003, RIM_TYPEMOUSE = 0, RIM_TYPEKEYBOARD = 1;
        private const uint RIDEV_INPUTSINK = 0x100, RIDEV_REMOVE = 0x1;
        private const ushort RI_KEY_BREAK = 1, RI_KEY_E0 = 2, RI_KEY_E1 = 4;
        private static readonly IntPtr HWND_MESSAGE = new IntPtr(-3);

        // ---------------------------------------------------------------- ตัวฟัง
        /// <summary>ปุ่มเปลี่ยนสถานะ (ชื่อ, กด/ปล่อย) — เรียกจาก thread ของ RawInput (ไม่ใช่ UI thread)
        /// ส่งเฉพาะตอนเปลี่ยนจริง (ไม่ส่งซ้ำตอนกดค้าง) · ลูกกลิ้ง = "WheelUp"/"WheelDown" แบบกดอย่างเดียว</summary>
        public event Action<string, bool> Changed;

        private readonly HashSet<string> _down = new HashSet<string>(StringComparer.Ordinal);   // ใช้ใน thread ของ RawInput เท่านั้น
        private bool _afterPause;
        private readonly string _cls = "FrameXRawInput_" + Guid.NewGuid().ToString("N");
        private WndProcFn _proc;   // เก็บไว้ไม่ให้ GC เก็บ delegate
        private IntPtr _hwnd, _buf; private uint _bufSize;
        private Thread _thread;
        private readonly int _hdr = Marshal.SizeOf(typeof(RAWINPUTHEADER));

        /// <summary>เริ่มฟัง (คืน false ถ้าสร้างหน้าต่าง/ลงทะเบียนไม่ได้)</summary>
        public bool Start()
        {
            if (_thread != null) return _hwnd != IntPtr.Zero;
            bool ok = false;
            using (var ready = new ManualResetEventSlim(false))
            {
                _thread = new Thread(() => Loop(ready, r => ok = r)) { IsBackground = true, Name = "FrameX RawInput" };
                _thread.Start();
                ready.Wait(3000);
            }
            return ok;
        }

        private void Loop(ManualResetEventSlim ready, Action<bool> result)
        {
            IntPtr inst = GetModuleHandle(null);
            try
            {
                _proc = WndProc;
                var wc = new WNDCLASSEX { cbSize = (uint)Marshal.SizeOf(typeof(WNDCLASSEX)), lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_proc), hInstance = inst, lpszClassName = _cls };
                if (RegisterClassEx(ref wc) == 0) { Fmo.Log("Input overlay: RegisterClassEx ไม่สำเร็จ (" + Marshal.GetLastWin32Error() + ")", LogLevel.WARN); result(false); ready.Set(); return; }
                _hwnd = CreateWindowEx(0, _cls, "", 0, 0, 0, 0, 0, HWND_MESSAGE, IntPtr.Zero, inst, IntPtr.Zero);
                if (_hwnd == IntPtr.Zero) { Fmo.Log("Input overlay: สร้างหน้าต่างรับ input ไม่ได้ (" + Marshal.GetLastWin32Error() + ")", LogLevel.WARN); UnregisterClass(_cls, inst); result(false); ready.Set(); return; }
                var devs = new[]
                {
                    new RAWINPUTDEVICE { usUsagePage = 0x01, usUsage = 0x06, dwFlags = RIDEV_INPUTSINK, hwndTarget = _hwnd },   // keyboard
                    new RAWINPUTDEVICE { usUsagePage = 0x01, usUsage = 0x02, dwFlags = RIDEV_INPUTSINK, hwndTarget = _hwnd },   // mouse
                };
                if (!RegisterRawInputDevices(devs, (uint)devs.Length, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE))))
                {
                    Fmo.Log("Input overlay: ลงทะเบียน Raw Input ไม่ได้ (" + Marshal.GetLastWin32Error() + ")", LogLevel.WARN);
                    DestroyWindow(_hwnd); _hwnd = IntPtr.Zero; UnregisterClass(_cls, inst); result(false); ready.Set(); return;
                }
                result(true); ready.Set();
                while (GetMessage(out MSG m, IntPtr.Zero, 0, 0) > 0) DispatchMessage(ref m);
            }
            catch (Exception ex) { Fmo.Log("Input overlay: " + ex.Message, LogLevel.WARN); result(false); try { ready.Set(); } catch { } }
            finally
            {
                _hwnd = IntPtr.Zero;
                try { UnregisterClass(_cls, inst); } catch { }
                if (_buf != IntPtr.Zero) { Marshal.FreeHGlobal(_buf); _buf = IntPtr.Zero; _bufSize = 0; }
            }
        }

        private IntPtr WndProc(IntPtr h, uint msg, IntPtr w, IntPtr l)
        {
            switch (msg)
            {
                case WM_INPUT:
                    try { Read(l); } catch { }
                    break;   // ต้องเรียก DefWindowProc ต่อเพื่อให้ระบบคืนหน่วยความจำของ input
                case WM_CLOSE:
                    try
                    {
                        var rm = new[]
                        {
                            new RAWINPUTDEVICE { usUsagePage = 0x01, usUsage = 0x06, dwFlags = RIDEV_REMOVE, hwndTarget = IntPtr.Zero },
                            new RAWINPUTDEVICE { usUsagePage = 0x01, usUsage = 0x02, dwFlags = RIDEV_REMOVE, hwndTarget = IntPtr.Zero },
                        };
                        RegisterRawInputDevices(rm, (uint)rm.Length, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE)));
                    }
                    catch { }
                    DestroyWindow(h);
                    return IntPtr.Zero;
                case WM_DESTROY:
                    PostQuitMessage(0);
                    return IntPtr.Zero;
            }
            return DefWindowProc(h, msg, w, l);
        }

        private void Read(IntPtr hRaw)
        {
            uint size = 0;
            GetRawInputData(hRaw, RID_INPUT, IntPtr.Zero, ref size, (uint)_hdr);
            if (size == 0) return;
            if (size > _bufSize)
            {
                if (_buf != IntPtr.Zero) Marshal.FreeHGlobal(_buf);
                _buf = Marshal.AllocHGlobal((int)size); _bufSize = size;
            }
            if (GetRawInputData(hRaw, RID_INPUT, _buf, ref size, (uint)_hdr) == unchecked((uint)-1)) return;
            uint type = (uint)Marshal.ReadInt32(_buf, 0);
            if (type == RIM_TYPEKEYBOARD)
            {
                // RAWKEYBOARD: MakeCode, Flags, Reserved, VKey (ushort) ...
                int make = (ushort)Marshal.ReadInt16(_buf, _hdr);
                int flags = (ushort)Marshal.ReadInt16(_buf, _hdr + 2);
                int vk = (ushort)Marshal.ReadInt16(_buf, _hdr + 6);
                if (make == 0xFF) return;                                  // keyboard overrun
                if (make == 0 && vk != 0) make = (int)MapVirtualKey((uint)vk, 0);   // คีย์บอร์ดบางรุ่นไม่ส่ง scan code
                bool e1 = (flags & RI_KEY_E1) != 0;
                // Pause ส่งมา 2 ชิ้น: E1 1D แล้ว 45 (ซ้ำกับ NumLock) — ข้ามชิ้นที่ 2
                if (!e1 && make == 0x45 && _afterPause) { _afterPause = false; return; }
                _afterPause = e1 && make == 0x1D;
                string key = KeyFromScan(make, (flags & RI_KEY_E0) != 0, e1);
                if (key == null) return;
                bool down = (flags & RI_KEY_BREAK) == 0;
                if (down ? !_down.Add(key) : !_down.Remove(key)) return;   // กดค้าง (auto-repeat) ไม่ส่งซ้ำ
                Changed?.Invoke(key, down);
            }
            else if (type == RIM_TYPEMOUSE)
            {
                // RAWMOUSE: usFlags (ushort) + pad, usButtonFlags, usButtonData ... — การขยับเมาส์ (buttonFlags = 0) ไม่ทำอะไร
                int bf = (ushort)Marshal.ReadInt16(_buf, _hdr + 4);
                if (bf == 0) return;
                short data = Marshal.ReadInt16(_buf, _hdr + 6);
                void B(int downBit, string key)
                {
                    if ((bf & downBit) != 0 && _down.Add(key)) Changed?.Invoke(key, true);
                    if ((bf & (downBit << 1)) != 0 && _down.Remove(key)) Changed?.Invoke(key, false);
                }
                B(0x0001, "MLeft"); B(0x0004, "MRight"); B(0x0010, "MMid"); B(0x0040, "X1"); B(0x0100, "X2");
                if ((bf & 0x0400) != 0 && data != 0) Changed?.Invoke(data > 0 ? "WheelUp" : "WheelDown", true);
            }
        }

        public void Dispose()
        {
            var h = _hwnd;
            if (h != IntPtr.Zero) PostMessage(h, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
            try { _thread?.Join(1000); } catch { }
            _thread = null; Changed = null;
        }
    }
}
