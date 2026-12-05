using System;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using Microsoft.Win32;

namespace FrameX.Core
{
    /// <summary>
    /// กันไฟล์ที่โปรแกรม (สิทธิ์ admin) อ่านกลับมาทำงาน ถูกแก้โดยโปรแกรมอื่นที่ไม่มีสิทธิ์ admin
    ///  - ไฟล์ในโฟลเดอร์ติดตั้ง (Program Files) = เชื่อถือได้ (ผู้ใช้ธรรมดาเขียนไม่ได้)
    ///  - ไฟล์ที่อื่น (โหมด portable) ต้องมีลายเซ็น HMAC-SHA256 (.sig) ที่สร้างด้วยกุญแจใน HKLM ซึ่งอ่าน/เขียนได้เฉพาะ admin/SYSTEM
    /// </summary>
    public static class Integrity
    {
        private const string KeyPath = "SOFTWARE\\FrameX\\Integrity";
        // ก่อน 2.2 — ย้ายกุญแจเดิมมาใช้ต่อ ลายเซ็นของ backup เดิมจึงยังใช้ได้
        private const string LegacyKeyPath = "SOFTWARE\\5M Optimizer\\Integrity";
        private static byte[] _key;

        /// <summary>สร้าง/ย้ายกุญแจตอนนี้เลย (ตัวติดตั้งเรียกก่อนลบ registry ชื่อเดิม)</summary>
        public static void EnsureKey() => Key();

        private static byte[] Key()
        {
            if (_key != null) return _key;
            using (var hk = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            {
                using (var k = hk.OpenSubKey(KeyPath))
                    if (k?.GetValue("BackupKey") is byte[] b && b.Length == 32) return _key = b;
                byte[] legacy = null;
                try { using (var k = hk.OpenSubKey(LegacyKeyPath)) if (k?.GetValue("BackupKey") is byte[] lb && lb.Length == 32) legacy = lb; } catch { }
                // สร้างใหม่: ACL เฉพาะ Administrators + SYSTEM (Users อ่านไม่ได้ จึงปลอมลายเซ็นไม่ได้)
                var sec = new RegistrySecurity();
                sec.SetAccessRuleProtection(true, false);
                foreach (var sid in new[] { WellKnownSidType.BuiltinAdministratorsSid, WellKnownSidType.LocalSystemSid })
                    sec.AddAccessRule(new RegistryAccessRule(new SecurityIdentifier(sid, null), RegistryRights.FullControl,
                        InheritanceFlags.ContainerInherit, PropagationFlags.None, AccessControlType.Allow));
                using (var k = hk.CreateSubKey(KeyPath, RegistryKeyPermissionCheck.ReadWriteSubTree, sec))
                {
                    k.SetAccessControl(sec);
                    var nk = legacy;
                    if (nk == null) { nk = new byte[32]; using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(nk); }
                    k.SetValue("BackupKey", nk, RegistryValueKind.Binary);
                    return _key = nk;
                }
            }
        }

        private static string Mac(string file)
        {
            using (var h = new HMACSHA256(Key()))
                return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(file))).Replace("-", "");
        }

        public static string SigPath(string file) => file + ".sig";

        /// <summary>อยู่ในโฟลเดอร์ติดตั้ง (Program Files) — ผู้ใช้ธรรมดาแก้ไม่ได้</summary>
        public static bool InProtectedDir(string file)
        {
            try
            {
                string full = Path.GetFullPath(file);
                string dir = Path.GetFullPath(Fmo.InstallDir).TrimEnd('\\') + "\\";
                return full.StartsWith(dir, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        public static void Sign(string file)
        {
            try { File.WriteAllText(SigPath(file), Mac(file)); }
            catch (Exception e) { Fmo.Log("เซ็นไฟล์ backup ไม่ได้: " + e.Message, LogLevel.WARN); }
        }

        public static bool Trusted(string file)
        {
            if (InProtectedDir(file)) return true;
            try
            {
                string sig = SigPath(file);
                if (!File.Exists(sig)) return false;
                string want = File.ReadAllText(sig).Trim();
                string got = Mac(file);
                // เทียบแบบเวลาคงที่
                if (want.Length != got.Length) return false;
                int diff = 0;
                for (int i = 0; i < got.Length; i++) diff |= want[i] ^ got[i];
                return diff == 0;
            }
            catch { return false; }
        }

        /// <summary>ย้าย/เปลี่ยนชื่อไฟล์พร้อมลายเซ็น</summary>
        public static void MoveWithSig(string from, string to)
        {
            File.Move(from, to);
            try { if (File.Exists(SigPath(from))) File.Move(SigPath(from), SigPath(to)); } catch { }
        }
    }
}
