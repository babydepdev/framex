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
        /// ชื่อปุ่มจาก scan code (set 1) — คืน null ถ้าไม่ใช่ปุ่มที่ overlay สนใจ
        /// e0 = ปุ่มชุดขยาย (Ctrl/Alt ขวา, ลูกศร, ปุ่มมีเดีย) · e1 = Pause
        /// "Enter" ไม่ได้วาด แต่ใช้ปิดโหมดซ่อนตอนพิมพ์แชท
        /// </summary>
        public static string KeyFromScan(int makeCode, bool e0, bool e1)
        {
            if (e1) return null;
            if (e0)
            {
                switch (makeCode)
                {
                    case 0x5B: return "Win";     // Win ซ้าย
                    case 0x1C: return "Enter";   // Enter ของ numpad
                    default: return null;        // Ctrl/Alt ขวา, ลูกศร, Shift ปลอมของลูกศร (E0 2A), ปุ่มมีเดีย (E0 20/22/2E/30 ...)
                }
            }
            switch (makeCode)
            {
                case 0x01: return "Esc";
                case 0x02: return "1";
                case 0x03: return "2";
                case 0x04: return "3";
                case 0x05: return "4";
                case 0x06: return "5";
                case 0x0F: return "Tab";
                case 0x10: return "Q";
                case 0x11: return "W";
                case 0x12: return "E";
                case 0x13: return "R";
                case 0x14: return "T";
                case 0x3A: return "Caps";
                case 0x1E: return "A";
                case 0x1F: return "S";
                case 0x20: return "D";
                case 0x21: return "F";
                case 0x22: return "G";
                case 0x2A: return "Shift";   // Shift ซ้าย (ขวา = 0x36 ไม่แสดง)
                case 0x2C: return "Z";
                case 0x2D: return "X";
                case 0x2E: return "C";
                case 0x2F: return "V";
                case 0x30: return "B";
                case 0x1D: return "Ctrl";    // Ctrl ซ้าย
                case 0x38: return "Alt";     // Alt ซ้าย
                case 0x39: return "Space";
                case 0x1C: return "Enter";
                default: return null;
            }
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
                if (Hidden && (key == "Enter" || key == "Esc")) { Hidden = false; return false; }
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
                string key = KeyFromScan(make, (flags & RI_KEY_E0) != 0, (flags & RI_KEY_E1) != 0);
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
