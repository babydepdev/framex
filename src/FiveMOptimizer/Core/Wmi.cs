using System;
using System.Collections.Generic;
using System.Management;

namespace FiveMOptimizer.Core
{
    /// <summary>ตัวช่วย WMI/CIM (แทน Get-CimInstance / Invoke-CimMethod)</summary>
    public static class Wmi
    {
        public static List<ManagementBaseObject> Query(string wql, string ns = "root\\cimv2")
        {
            var list = new List<ManagementBaseObject>();
            var scope = new ManagementScope(ns);
            using (var s = new ManagementObjectSearcher(scope, new ObjectQuery(wql)))
            using (var res = s.Get())
                foreach (var o in res) list.Add(o);
            return list;
        }

        public static ManagementBaseObject First(string wql, string ns = "root\\cimv2")
        {
            var l = Query(wql, ns);
            return l.Count > 0 ? l[0] : null;
        }

        public static List<ManagementBaseObject> TryQuery(string wql, string ns = "root\\cimv2")
        {
            try { return Query(wql, ns); } catch { return new List<ManagementBaseObject>(); }
        }

        /// <summary>เรียก static method ของ class</summary>
        public static ManagementBaseObject CallStatic(string ns, string cls, string method, IDictionary<string, object> args = null)
        {
            using (var mc = new ManagementClass(new ManagementScope(ns), new ManagementPath(cls), null))
            {
                ManagementBaseObject inp = mc.GetMethodParameters(method);
                if (args != null) foreach (var kv in args) inp[kv.Key] = kv.Value;
                return mc.InvokeMethod(method, inp, null);
            }
        }

        public static uint ReturnValue(ManagementBaseObject r)
        {
            if (r == null) return 0;
            try { return Convert.ToUInt32(r["ReturnValue"]); } catch { return 0; }
        }

        public static string Esc(string s) => (s ?? "").Replace("\\", "\\\\").Replace("'", "\\'");
    }
}
