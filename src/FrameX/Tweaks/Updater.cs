using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;
using FrameX.Core;

namespace FrameX.Tweaks
{
    /// <summary>
    /// อัปเดตตัวเองจาก GitHub Releases (repo ตั้งใน HKLM ที่เขียนได้เฉพาะ admin)
    /// ตรวจก่อนติดตั้ง: (1) SHA256 ตรงกับไฟล์ .sha256 ใน release (2) ถ้าตัวที่ติดตั้งอยู่มีลายเซ็นดิจิทัล ตัวใหม่ต้องมีลายเซ็นของผู้ลงนามเดียวกัน
    /// (3) เป็นโปรแกรม FrameX จริง — ไม่อัปเดตระหว่างเปิดเกม
    /// </summary>
    public static class Updater
    {
        public const string AssetName = "FrameX-Setup.exe";
        // ชื่อไฟล์ใน release ก่อนเปลี่ยนชื่อ — ตัวอัปเดตของเวอร์ชัน 2.0.0 หาเฉพาะชื่อนี้ (build.ps1 จึงสร้างไฟล์ชื่อนี้คู่กันด้วย)
        public const string LegacyAssetName = "FRAME-X-Setup.exe";
        private const string RepoValue = "UpdateRepo", LastCheckValue = "UpdateLastCheck";
        private static readonly Regex RepoRx = new Regex(@"^[A-Za-z0-9](?:[A-Za-z0-9-]{0,38})/[A-Za-z0-9._-]{1,100}$");

        public sealed class Info { public string Version, Tag, ExeUrl, ShaUrl, Notes; public double SizeMB; public bool Newer; }

        /// <summary>ชื่อสินค้าใน exe: FrameX หรือชื่อเดิม (FRAME X / 5M Optimizer)</summary>
        private static bool OurProduct(string p) => p == Fmo.Brand || p == Fmo.LegacyBrand || p == Fmo.AppName || p == Fmo.LegacyAppName;

        public static string Repo
        {
            get { string r = Reg.Get(Tools.AppRegKey, RepoValue) as string; return r != null && RepoRx.IsMatch(r) ? r : null; }
        }

        public static void SetRepo(string repo)
        {
            repo = (repo ?? "").Trim();
            var m = Regex.Match(repo, @"github\.com/([^/\s]+/[^/\s#?]+)", RegexOptions.IgnoreCase);
            if (m.Success) repo = m.Groups[1].Value;
            repo = repo.TrimEnd('/');
            if (repo.EndsWith(".git", StringComparison.OrdinalIgnoreCase)) repo = repo.Substring(0, repo.Length - 4);
            if (repo == "") { Reg.DeleteValue(Tools.AppRegKey, RepoValue); Fmo.Log("ปิดการตรวจอัปเดต", LogLevel.OK); return; }
            if (!RepoRx.IsMatch(repo)) throw new FmoException("รูปแบบไม่ถูกต้อง — ใช้ owner/repo เช่น myname/framex");
            Reg.Write(Tools.AppRegKey, RepoValue, Microsoft.Win32.RegistryValueKind.String, repo);
            Fmo.Log("แหล่งอัปเดต: github.com/" + repo, LogLevel.OK);
        }

        private static Version Parse(string v)
        {
            var m = Regex.Match(v ?? "", @"(\d+)\.(\d+)(?:\.(\d+))?");
            if (!m.Success) return null;
            return new Version(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0);
        }

        public static Info Check()
        {
            string repo = Repo ?? throw new FmoException("ยังไม่ได้ตั้งแหล่งอัปเดต (เมนู ตั้งค่าโปรแกรม > ตั้งแหล่งอัปเดต)");
            string json;
            using (var h = Tools.Http()) json = h.GetStringAsync($"https://api.github.com/repos/{repo}/releases/latest").GetAwaiter().GetResult();
            var rel = Json.Parse(json) as JObj ?? throw new FmoException("อ่านข้อมูล release ไม่ได้");
            var info = new Info { Tag = rel.Str("tag_name"), Notes = rel.Str("body") ?? "" };
            var ver = Parse(info.Tag) ?? throw new FmoException("tag ของ release ไม่ใช่เลขเวอร์ชัน: " + info.Tag);
            info.Version = ver.ToString(3);
            string prefix = "https://github.com/" + repo + "/releases/download/";
            var assets = new Dictionary<string, JObj>(StringComparer.OrdinalIgnoreCase);
            foreach (var a in (rel["assets"] as List<object> ?? new List<object>()).OfType<JObj>())
            {
                string name = a.Str("name") ?? "", url = a.Str("browser_download_url") ?? "";
                if (url.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && !assets.ContainsKey(name)) assets[name] = a;
            }
            // ชื่อใหม่ก่อน ไม่มีค่อยใช้ชื่อเดิม (release ที่ออกก่อนเปลี่ยนชื่อ)
            foreach (var n in new[] { AssetName, LegacyAssetName })
            {
                if (!assets.TryGetValue(n, out var exe)) continue;
                info.ExeUrl = exe.Str("browser_download_url");
                info.SizeMB = Math.Round(Json.Num(exe["size"]) / 1048576, 1);
                if (assets.TryGetValue(n + ".sha256", out var sha)) info.ShaUrl = sha.Str("browser_download_url");
                break;
            }
            if (info.ExeUrl == null) throw new FmoException($"release {info.Tag} ไม่มีไฟล์ {AssetName}");
            info.Newer = ver > Parse(Installer.Version);
            if (info.Notes.Length > 600) info.Notes = info.Notes.Substring(0, 600) + "…";
            try { Reg.Write(Tools.AppRegKey, LastCheckValue, Microsoft.Win32.RegistryValueKind.String, DateTime.UtcNow.ToString("o")); } catch { }
            return info;
        }

        /// <summary>ควรตรวจอัตโนมัติไหม (ตั้ง repo แล้ว + ไม่ได้ตรวจมา 24 ชม.)</summary>
        public static bool DueForCheck()
        {
            if (Repo == null) return false;
            return !(Reg.Get(Tools.AppRegKey, LastCheckValue) is string s && DateTime.TryParse(s, null, System.Globalization.DateTimeStyles.RoundtripKind, out var t)) || (DateTime.UtcNow - t).TotalHours >= 24;
        }

        private static X509Certificate2 Signer(string path)
        {
            try { return Tools.SignatureValid(path) ? new X509Certificate2(X509Certificate.CreateFromSignedFile(path)) : null; }
            catch { return null; }
        }

        /// <summary>ดาวน์โหลด + ตรวจ คืน path ไฟล์ที่พร้อมติดตั้ง</summary>
        public static string Download(Info info)
        {
            string dir = Path.Combine(Fmo.Root, "updates");
            Directory.CreateDirectory(dir);
            string dest = Path.Combine(dir, $"FrameX-Setup-{info.Version}.exe"), tmp = dest + ".download";
            Fmo.Log($"ดาวน์โหลด {AssetName} {info.Version} ({info.SizeMB} MB)");
            Tools.Download(info.ExeUrl, tmp);
            try
            {
                string hash = Tools.Sha256(tmp);
                var cur = Signer(Fmo.ExePath);
                var neu = Signer(tmp);
                if (info.ShaUrl != null)
                {
                    string shaTmp = tmp + ".sha256";
                    Tools.Download(info.ShaUrl, shaTmp);
                    string want = Regex.Match(File.ReadAllText(shaTmp), @"\b[0-9a-fA-F]{64}\b").Value;
                    File.Delete(shaTmp);
                    if (!want.Equals(hash, StringComparison.OrdinalIgnoreCase)) throw new FmoException("SHA256 ของไฟล์ไม่ตรงกับที่ release ประกาศ — ไฟล์เสียหายหรือถูกแก้ไข ไม่ติดตั้ง");
                }
                else if (neu == null) throw new FmoException("release นี้ไม่มีไฟล์ .sha256 และไฟล์ไม่มีลายเซ็นดิจิทัล — ตรวจไม่ได้ จึงไม่ติดตั้ง");

                if (cur != null)
                {
                    // ตัวที่ใช้อยู่ลงนามแล้ว -> ตัวใหม่ต้องลงนามด้วยกุญแจเดียวกัน (กัน release ปลอมถ้าบัญชี GitHub ถูกเจาะ)
                    if (neu == null) throw new FmoException("ไฟล์ใหม่ไม่มีลายเซ็นดิจิทัล ทั้งที่เวอร์ชันปัจจุบันมี — ไม่ติดตั้ง");
                    if (!neu.GetPublicKeyString().Equals(cur.GetPublicKeyString(), StringComparison.OrdinalIgnoreCase) && neu.Subject != cur.Subject)
                        throw new FmoException($"ผู้ลงนามไฟล์ใหม่ ({neu.GetNameInfo(X509NameType.SimpleName, false)}) ไม่ใช่รายเดิม — ไม่ติดตั้ง");
                }
                var vi = FileVersionInfo.GetVersionInfo(tmp);
                if (!OurProduct(vi.ProductName)) throw new FmoException("ไฟล์ที่ดาวน์โหลดไม่ใช่ " + Fmo.Brand + " — ไม่ติดตั้ง");
                if (File.Exists(dest)) File.Delete(dest);
                File.Move(tmp, dest);
                Fmo.Log($"ตรวจไฟล์ผ่าน (SHA256 {hash}{(neu != null ? ", ลงนามโดย " + neu.GetNameInfo(X509NameType.SimpleName, false) : ", ไม่มีลายเซ็นดิจิทัล")})", LogLevel.OK);
                return dest;
            }
            catch { try { File.Delete(tmp); } catch { } throw; }
        }

        /// <summary>เริ่มตัวติดตั้งรุ่นใหม่ (ปิดตัวเก่า/Auto mode ให้เอง แล้วเปิด GUI ใหม่) — ผู้เรียกต้องปิดหน้าต่างตัวเองต่อทันที</summary>
        public static void StartInstall(string setup)
        {
            if (FiveM.Running()) throw new FmoException("FiveM เปิดอยู่ — ปิดเกมก่อนแล้วค่อยอัปเดต");
            using (Tools.LockForExec(setup))
            {
                // ตรวจซ้ำตอนจะรัน (ไฟล์อยู่ใน Program Files แต่กันไว้อีกชั้น)
                if (!OurProduct(FileVersionInfo.GetVersionInfo(setup).ProductName)) throw new FmoException("ไฟล์อัปเดตไม่ถูกต้อง");
                Process.Start(new ProcessStartInfo(setup, "-install -quiet -relaunch") { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(setup) })?.Dispose();
            }
            Fmo.Log("เริ่มติดตั้งเวอร์ชันใหม่ — โปรแกรมจะเปิดใหม่เอง", LogLevel.OK);
        }
    }
}
