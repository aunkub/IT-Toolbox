using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace ITToolbox
{
    public class App { public string Name, Version, Publisher, Location, Uninstall, Date, Key; public bool User; public double SizeMb; }
    public class Leftover { public string Kind, Path, Why; public bool Sure; }

    public static class Apps
    {
        const string Unin = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", Unin32 = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall";

        public static List<App> List(Target t)
        {
            var list = new List<App>(); var reg = new Reg(t);
            foreach (var root in new[] { Unin, Unin32 })
                foreach (var k in reg.Keys(root)) Add(list, root + "\\" + k, false, (key, n) => reg.Str(key, n), (key, n) => reg.Dword(key, n));
            if (t.IsLocal)
                using (var cu = Registry.CurrentUser.OpenSubKey(Unin))
                    foreach (var k in cu?.GetSubKeyNames() ?? new string[0])
                        Add(list, Unin + "\\" + k, true, (key, n) => { using (var o = Registry.CurrentUser.OpenSubKey(key)) return o?.GetValue(n)?.ToString() ?? ""; }, (key, n) => { using (var o = Registry.CurrentUser.OpenSubKey(key)) return o?.GetValue(n) as int?; });
            return list.OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }
        static void Add(List<App> list, string key, bool user, Func<string, string, string> s, Func<string, string, int?> d)
        {
            var name = s(key, "DisplayName");
            if (name == "" || d(key, "SystemComponent") == 1 || s(key, "ParentKeyName") != "") return;
            var un = s(key, "UninstallString");
            // MSI บางตัวลงทะเบียนเป็น /I (เปิดหน้าแก้ไข) ต้องใช้ /X จึงจะถอน
            if (Regex.IsMatch(un, @"msiexec", RegexOptions.IgnoreCase)) { var g = Regex.Match(un, @"\{[0-9A-Fa-f\-]{36}\}"); if (g.Success) un = "msiexec.exe /X" + g.Value; }
            list.Add(new App { Name = name, Version = s(key, "DisplayVersion"), Publisher = s(key, "Publisher"), Location = s(key, "InstallLocation").Trim(' ', '"'), Uninstall = un, Date = s(key, "InstallDate"), Key = key, User = user, SizeMb = Math.Round((uint)(d(key, "EstimatedSize") ?? 0) / 1024.0, 1) });
        }
        public static DataTable Table(List<App> apps)
        {
            var t = Util.Tab("โปรแกรม", "เวอร์ชัน", "ผู้ผลิต", "ขนาด (MB):n", "ติดตั้งเมื่อ", "โฟลเดอร์", "_i:i");
            for (int i = 0; i < apps.Count; i++)
            {
                var a = apps[i]; var d = Regex.Match(a.Date, @"^(\d{4})(\d\d)(\d\d)$");
                t.Rows.Add(a.Name, a.Version, a.Publisher, a.SizeMb, d.Success ? $"{d.Groups[1]}-{d.Groups[2]}-{d.Groups[3]}" : a.Date, a.Location, i);
            }
            return t;
        }

        /// <summary>แยก UninstallString เป็นไฟล์ exe กับ argument; รองรับ path ที่มีช่องว่างแต่ไม่ใส่ quote</summary>
        public static (string exe, string args) Split(string cmd, Func<string, bool> exists)
        {
            cmd = Environment.ExpandEnvironmentVariables((cmd ?? "").Trim());
            if (cmd.StartsWith("\"")) { int e = cmd.IndexOf('"', 1); if (e > 0) return (cmd.Substring(1, e - 1), cmd.Substring(e + 1).Trim()); }
            foreach (Match m in Regex.Matches(cmd, @"\.(exe|cmd|bat|com)(?=\s|$)", RegexOptions.IgnoreCase))
            {
                var p = cmd.Substring(0, m.Index + m.Length);
                if (exists(p)) return (p, cmd.Substring(p.Length).Trim());
            }
            var sp = cmd.Split(new[] { ' ' }, 2);
            return (sp[0], sp.Length > 1 ? sp[1] : "");
        }

        public static void RunUninstaller(App a, Ctx x)
        {
            if (a.Uninstall == "") throw new UserError("โปรแกรมนี้ไม่ได้ลงทะเบียนคำสั่งถอนการติดตั้ง");
            var (exe, args) = Split(a.Uninstall, File.Exists);
            x.Say("กำลังรันตัวถอนการติดตั้งของ " + a.Name);
            try { using (var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true })) while (p != null && !p.WaitForExit(300)) x.Check(); }
            catch (System.ComponentModel.Win32Exception e) { throw new UserError($"รันตัวถอนไม่ได้: {exe}\n{e.Message}"); }
            for (int i = 0; i < 20 && StillInstalled(a); i++) { x.Check(); System.Threading.Thread.Sleep(500); } // ตัวถอนแบบ NSIS จบก่อนแล้วทำงานต่อในอีก process
        }

        static RegistryKey Hive(bool user) => RegistryKey.OpenBaseKey(user ? RegistryHive.CurrentUser : RegistryHive.LocalMachine, RegistryView.Registry64);
        public static bool StillInstalled(App a) { using (var h = Hive(a.User)) using (var k = h.OpenSubKey(a.Key)) return k != null; }

        // ---------- สิ่งตกค้าง ----------
        /// <summary>ชื่อที่ตัดเวอร์ชัน/สถาปัตยกรรมออก ใช้เทียบ "ตรงทั้งชื่อ" เท่านั้น ไม่ใช้เทียบบางส่วน</summary>
        public static string Simple(string s)
        {
            s = Regex.Replace(s ?? "", @"\([^)]*\)|\b(version|x64|x86|64-bit|32-bit)\b|\bv?\d+(\.\d+)+\b", " ", RegexOptions.IgnoreCase);
            return Regex.Replace(s, @"[^\p{L}\p{M}\p{Nd}+#]", "").ToLowerInvariant();
        }
        static readonly HashSet<string> Generic = new HashSet<string> { "microsoft", "windows", "commonfiles", "google", "intel", "java", "driver", "drivers", "setup", "update", "tools", "software", "internetexplorer", "classes", "policies", "packages", "system", "temp" };

        static bool Under(string text, string dir) => text != null && dir != "" && Regex.IsMatch(text, @"(^|[""\s=>]|\\\?\?\\)" + Regex.Escape(dir) + @"(\\|""|<|$)", RegexOptions.IgnoreCase);

        public static List<Leftover> Leftovers(App a, List<App> others, Ctx x)
        {
            var r = new List<Leftover>(); string name = Simple(a.Name), pub = Simple(a.Publisher);
            bool nameOk = name.Length >= 4 && !Generic.Contains(name) && !others.Any(o => Simple(o.Name) == name);
            string loc = ""; try { if (a.Location != "") loc = Disk.Norm(a.Location); } catch (Exception e) when (e is ArgumentException || e is NotSupportedException || e is PathTooLongException) { }
            // ไม่แตะโฟลเดอร์ที่โปรแกรมอื่นใช้ร่วมหรืออยู่ข้างใน
            bool locOk = loc != "" && !Disk.IsProtected(loc) && !others.Any(o => o.Location != "" && (Same(o.Location, loc) || o.Location.StartsWith(loc + "\\", StringComparison.OrdinalIgnoreCase)));
            void Add(string kind, string path, string why, bool sure) { if (!r.Any(l => l.Kind == kind && Same(l.Path, path))) r.Add(new Leftover { Kind = kind, Path = path, Why = why, Sure = sure }); }

            if (locOk && Directory.Exists(loc)) Add("โฟลเดอร์", loc, "โฟลเดอร์ติดตั้งของโปรแกรม", true);

            string F(Environment.SpecialFolder f) => Environment.GetFolderPath(f);
            x.Say("ค้นหาโฟลเดอร์ตกค้าง");
            if (nameOk)
                foreach (var root in new[] { F(Environment.SpecialFolder.ProgramFiles), F(Environment.SpecialFolder.ProgramFilesX86), F(Environment.SpecialFolder.CommonApplicationData), F(Environment.SpecialFolder.LocalApplicationData), F(Environment.SpecialFolder.ApplicationData), Path.Combine(F(Environment.SpecialFolder.LocalApplicationData), "Programs") }.Where(d => d != "" && Directory.Exists(d)).Distinct())
                    foreach (var d in SubDirs(root))
                    {
                        var s = Simple(Path.GetFileName(d));
                        if (s == name) { if (!Disk.IsProtected(d)) Add("โฟลเดอร์", d, "ชื่อตรงกับโปรแกรม", false); }
                        else if (s == pub && pub != "") foreach (var e in SubDirs(d)) if (Simple(Path.GetFileName(e)) == name && !Disk.IsProtected(e)) Add("โฟลเดอร์", e, "ชื่อตรงกับโปรแกรมใต้โฟลเดอร์ผู้ผลิต", false);
                    }

            x.Say("ค้นหา registry ตกค้าง");
            if (StillInstalled(a)) Add("Registry", (a.User ? "HKCU\\" : "HKLM\\") + a.Key, "รายการถอนการติดตั้งที่ค้างอยู่", true);
            foreach (bool user in new[] { false, true })
                using (var h = Hive(user))
                {
                    var hn = user ? "HKCU\\" : "HKLM\\";
                    if (nameOk)
                        foreach (var root in new[] { "SOFTWARE", @"SOFTWARE\WOW6432Node" })
                            using (var k = h.OpenSubKey(root))
                                foreach (var s in k?.GetSubKeyNames() ?? new string[0])
                                {
                                    var n = Simple(s);
                                    if (n == name) Add("Registry", $@"{hn}{root}\{s}", "ชื่อตรงกับโปรแกรม", false);
                                    else if (n == pub && pub != "" ) using (var p = TryOpen(k, s)) foreach (var c in p?.GetSubKeyNames() ?? new string[0]) if (Simple(c) == name) Add("Registry", $@"{hn}{root}\{s}\{c}", "ชื่อตรงกับโปรแกรมใต้ผู้ผลิต", false);
                                }
                    if (locOk)
                        foreach (var root in new[] { @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run" })
                            using (var k = h.OpenSubKey(root))
                                foreach (var v in k?.GetValueNames() ?? new string[0]) if (Under(k.GetValue(v)?.ToString(), loc)) Add("เริ่มอัตโนมัติ", $"{hn}{root}|{v}", "ชี้ไปที่โฟลเดอร์ของโปรแกรม", true);
                }
            if (locOk)
            {
                x.Say("ค้นหาบริการและงานตกค้าง");
                using (var h = Hive(false)) using (var k = h.OpenSubKey(@"SYSTEM\CurrentControlSet\Services"))
                    foreach (var s in k?.GetSubKeyNames() ?? new string[0]) using (var o = TryOpen(k, s)) if (Under(o?.GetValue("ImagePath")?.ToString(), loc)) Add("บริการ", s, "ไฟล์อยู่ในโฟลเดอร์ของโปรแกรม", true);
                var tasks = Path.Combine(Environment.SystemDirectory, "Tasks");
                if (Directory.Exists(tasks)) foreach (var f in Disk.Files(tasks, x, _ => { })) try { if (Under(File.ReadAllText(f.FullName), loc)) Add("งานตามเวลา", f.FullName.Substring(tasks.Length), "รันไฟล์ในโฟลเดอร์ของโปรแกรม", true); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
            }
            x.Say("ค้นหา shortcut ตกค้าง");
            foreach (var root in new[] { Environment.SpecialFolder.CommonPrograms, Environment.SpecialFolder.Programs, Environment.SpecialFolder.CommonDesktopDirectory, Environment.SpecialFolder.DesktopDirectory }.Select(F).Where(d => d != "" && Directory.Exists(d)).Distinct())
                foreach (var f in Disk.Files(root, x, _ => { }).Where(f => f.Extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase)))
                {
                    bool byPath = locOk && Under(LinkTarget(f.FullName), loc);
                    if (byPath || nameOk && Simple(Path.GetFileNameWithoutExtension(f.Name)) == name) Add("Shortcut", f.FullName, byPath ? "ชี้ไปที่โฟลเดอร์ของโปรแกรม" : "ชื่อตรงกับโปรแกรม", byPath);
                }
            return r;
        }
        static bool Same(string a, string b) => a.TrimEnd('\\').Equals(b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        static string[] SubDirs(string d) { try { return Directory.GetDirectories(d); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return new string[0]; } }
        static RegistryKey TryOpen(RegistryKey k, string s) { try { return k.OpenSubKey(s); } catch (System.Security.SecurityException) { return null; } }
        static string LinkTarget(string lnk)
        {
            try { dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); return (string)sh.CreateShortcut(lnk).TargetPath; } catch { return ""; }
        }

        /// <summary>ลบสิ่งตกค้าง 1 รายการ: registry ถูก export เป็น .reg ก่อน, ไฟล์เข้าถังรีไซเคิล</summary>
        public static void Remove(Leftover l, string backupDir)
        {
            void Export(string key)
            {
                var file = Path.Combine(backupDir, Regex.Replace(key, @"[^\w\-]+", "_") + ".reg");
                if (Exec("reg.exe", $"export \"{key}\" \"{file}\" /y /reg:64") != 0 || !File.Exists(file)) throw new UserError("สำรอง registry ไม่สำเร็จ จึงไม่ลบ: " + key);
            }
            switch (l.Kind)
            {
                case "โฟลเดอร์": case "Shortcut": Disk.Delete(l.Path); break;
                case "Registry":
                    Export(l.Path);
                    using (var h = Hive(l.Path.StartsWith("HKCU"))) h.DeleteSubKeyTree(l.Path.Substring(5), false);
                    break;
                case "เริ่มอัตโนมัติ":
                    var p = l.Path.Split(new[] { '|' }, 2); Export(p[0]);
                    using (var h = Hive(p[0].StartsWith("HKCU"))) using (var k = h.OpenSubKey(p[0].Substring(5), true)) k?.DeleteValue(p[1], false);
                    break;
                case "บริการ":
                    Export(@"HKLM\SYSTEM\CurrentControlSet\Services\" + l.Path);
                    Exec("sc.exe", $"stop \"{l.Path}\"");
                    int c = Exec("sc.exe", $"delete \"{l.Path}\""); if (c != 0) throw new UserError($"ลบบริการ {l.Path} ไม่ได้ (รหัส {c})");
                    break;
                case "งานตามเวลา":
                    File.Copy(Path.Combine(Environment.SystemDirectory, "Tasks") + l.Path, Path.Combine(backupDir, Path.GetFileName(l.Path) + ".xml"), true);
                    c = Exec("schtasks.exe", $"/Delete /TN \"{l.Path}\" /F"); if (c != 0) throw new UserError($"ลบงาน {l.Path} ไม่ได้ (รหัส {c})");
                    break;
            }
        }
        static int Exec(string exe, string args)
        {
            using (var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, exe), args) { UseShellExecute = false, CreateNoWindow = true })) { p.WaitForExit(); return p.ExitCode; }
        }
    }
}
