using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using FiveMOptimizer.Core;

namespace FiveMOptimizer.Tweaks
{
    /// <summary>
    /// อ่าน sensor การ์ด AMD ผ่าน ADL (atiadlxx.dll ที่มากับ driver AMD) — Overdrive 8 PMLog (RDNA / Vega ขึ้นไป)
    /// index ของ sensor ตรวจกับ RX 7600 จริงแล้ว: 1=GFX clock, 2=MEM clock, 8=edge °C, 9=VRAM °C, 14=fan RPM, 15=fan %, 19=GFX activity %, 27=hotspot °C, 23/73=power W
    /// </summary>
    public sealed class AmdGpu : IDisposable
    {
        private delegate IntPtr AdlAlloc(int size);
        private static readonly AdlAlloc _alloc = s => Marshal.AllocHGlobal(s);   // ต้องเก็บ reference ไว้ ไม่ให้ GC เก็บ callback

        [DllImport("atiadlxx.dll")] private static extern int ADL2_Main_Control_Create(AdlAlloc cb, int enumConnected, out IntPtr ctx);
        [DllImport("atiadlxx.dll")] private static extern int ADL2_Main_Control_Destroy(IntPtr ctx);
        [DllImport("atiadlxx.dll")] private static extern int ADL2_Adapter_NumberOfAdapters_Get(IntPtr ctx, out int n);
        [DllImport("atiadlxx.dll")] private static extern int ADL2_Adapter_AdapterInfo_Get(IntPtr ctx, IntPtr info, int size);
        [DllImport("atiadlxx.dll")] private static extern int ADL2_Adapter_Active_Get(IntPtr ctx, int idx, out int active);
        [DllImport("atiadlxx.dll")] private static extern int ADL2_Overdrive_Caps(IntPtr ctx, int idx, out int supported, out int enabled, out int version);
        [DllImport("atiadlxx.dll")] private static extern int ADL2_New_QueryPMLogData_Get(IntPtr ctx, int idx, IntPtr output);

        private const int InfoSize = 1572;              // sizeof(AdapterInfo) แบบ 64-bit (ADL_MAX_PATH = 256)
        private const int PmSize = 4 + 256 * 8;         // ADLPMLogDataOutput { int size; ADLSingleSensorData sensors[256]; }
        public const int GfxClk = 1, MemClk = 2, TempEdge = 8, TempMem = 9, FanRpm = 14, FanPct = 15, GfxActivity = 19, AsicPower = 23, TempHotspot = 27, BoardPower = 73;

        private IntPtr _ctx;
        private readonly int _idx;
        private readonly IntPtr _buf;
        public string Name { get; }

        private AmdGpu(IntPtr ctx, int idx, string name) { _ctx = ctx; _idx = idx; Name = name; _buf = Marshal.AllocHGlobal(PmSize); }

        /// <summary>คืน null ถ้าไม่มีการ์ด AMD / driver ไม่มี ADL / การ์ดรุ่นเก่ากว่า Overdrive 8</summary>
        public static AmdGpu TryOpen()
        {
            if (!Environment.Is64BitProcess || !File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "atiadlxx.dll"))) return null;
            IntPtr ctx = IntPtr.Zero, buf = IntPtr.Zero;
            try
            {
                if (ADL2_Main_Control_Create(_alloc, 1, out ctx) != 0 || ctx == IntPtr.Zero) return null;
                if (ADL2_Adapter_NumberOfAdapters_Get(ctx, out int n) != 0 || n <= 0 || n > 64) { ADL2_Main_Control_Destroy(ctx); return null; }
                buf = Marshal.AllocHGlobal(InfoSize * n);
                for (int i = 0; i < n; i++) Marshal.WriteInt32(buf, i * InfoSize, InfoSize);
                if (ADL2_Adapter_AdapterInfo_Get(ctx, buf, InfoSize * n) != 0) { ADL2_Main_Control_Destroy(ctx); return null; }
                var seenBus = new HashSet<int>();
                for (int i = 0; i < n; i++)
                {
                    IntPtr p = buf + i * InfoSize;
                    int idx = Marshal.ReadInt32(p, 4), bus = Marshal.ReadInt32(p, 264), vendor = Marshal.ReadInt32(p, 276);
                    string name = Marshal.PtrToStringAnsi(p + 280) ?? "AMD";
                    if (vendor != 0x3EA && vendor != 0x1002) continue;   // ADL รายงาน 1002 เป็นทศนิยม 1002 (=0x3EA)
                    if (!seenBus.Add(bus)) continue;                      // 1 การ์ดมีหลาย adapter index (ต่อช่องจอ)
                    if (ADL2_Adapter_Active_Get(ctx, idx, out int act) != 0 || act == 0) continue;
                    if (Diagnostics.IsIntegrated(name)) continue;          // ข้ามการ์ดออนบอร์ด AMD
                    if (ADL2_Overdrive_Caps(ctx, idx, out int sup, out _, out int ver) != 0 || sup == 0 || ver < 8) continue;
                    var g = new AmdGpu(ctx, idx, name);
                    if (g.Read() != null) return g;
                    g.FreeBuf();
                }
                ADL2_Main_Control_Destroy(ctx);
                return null;
            }
            catch { try { if (ctx != IntPtr.Zero) ADL2_Main_Control_Destroy(ctx); } catch { } return null; }
            finally { if (buf != IntPtr.Zero) Marshal.FreeHGlobal(buf); }
        }

        /// <summary>อ่าน sensor ทั้งหมดที่รองรับ: index -> ค่า (null = อ่านไม่ได้)</summary>
        public Dictionary<int, int> Read()
        {
            if (_ctx == IntPtr.Zero) return null;
            try
            {
                Marshal.WriteInt32(_buf, 0, PmSize);
                if (ADL2_New_QueryPMLogData_Get(_ctx, _idx, _buf) != 0) return null;
                var d = new Dictionary<int, int>();
                for (int k = 0; k < 256; k++)
                    if (Marshal.ReadInt32(_buf, 4 + k * 8) != 0) d[k] = Marshal.ReadInt32(_buf, 8 + k * 8);
                return d.Count > 0 ? d : null;
            }
            catch { return null; }
        }

        /// <summary>เติมค่าลง sample (อุณหภูมิที่ไม่สมเหตุสมผลจะถูกข้าม)</summary>
        public void Fill(MonSample s)
        {
            var d = Read(); if (d == null) return;
            int v;
            if (d.TryGetValue(TempEdge, out v) && v > 0 && v < 150) s.GpuTempC = v;
            if (d.TryGetValue(TempHotspot, out v) && v > 0 && v < 150) s.GpuHotspotC = v;
            if (d.TryGetValue(TempMem, out v) && v > 0 && v < 150) s.GpuMemTempC = v;
            if (d.TryGetValue(GfxClk, out v) && v > 0 && v < 5000) s.GpuClockMHz = v;
            if (d.TryGetValue(FanPct, out v) && v >= 0 && v <= 100) s.GpuFanPct = v;
            if ((d.TryGetValue(AsicPower, out v) || d.TryGetValue(BoardPower, out v)) && v > 0 && v < 1000) s.GpuPowerW = v;
            if (s.GpuUtil < 0 && d.TryGetValue(GfxActivity, out v) && v >= 0 && v <= 100) s.GpuUtil = v;
        }

        private void FreeBuf() { try { Marshal.FreeHGlobal(_buf); } catch { } }

        public void Dispose()
        {
            if (_ctx == IntPtr.Zero) return;
            try { ADL2_Main_Control_Destroy(_ctx); } catch { }
            _ctx = IntPtr.Zero;
            FreeBuf();
        }
    }
}
