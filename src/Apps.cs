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
    public class App { public string Name, Version, Publisher, Location, Uninstall, Date, Key, Icon = "", Quiet = ""; public bool User; public double SizeMb; }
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
            list.Add(new App { Name = name, Version = s(key, "DisplayVersion"), Publisher = s(key, "Publisher"), Location = s(key, "InstallLocation").Trim(' ', '"'), Uninstall = un, Quiet = s(key, "QuietUninstallString"), Date = s(key, "InstallDate"), Icon = s(key, "DisplayIcon"), Key = key, User = user, SizeMb = Math.Round((uint)(d(key, "EstimatedSize") ?? 0) / 1024.0, 4) });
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

        // ---------- ถอนจากเครื่องอื่น ----------
        /// <summary>คำสั่งถอนที่ไม่เปิดหน้าต่างถาม: .msi หรือคำสั่งเงียบที่ผู้พัฒนาลงทะเบียนไว้เอง; ว่าง = ไม่มี (Windows ไม่แสดงหน้าต่างของงานที่สั่งข้ามเครื่อง จึงไม่เดาคำสั่งเอง)</summary>
        public static string Silent(App a, string log) => a.Uninstall.StartsWith("msiexec.exe /X{", StringComparison.Ordinal) ? $"msiexec.exe {a.Uninstall.Substring(12)} /qn /norestart /l*v \"{log}\"" : a.Quiet.Trim();

        static bool Remains(Target t, App a)
        {
            int i = a.Key.LastIndexOf('\\'); var all = new Reg(t).Keys(a.Key.Substring(0, i)); if (all.Length == 0) throw new UserError($"อ่าน registry ของ {t.Label} ไม่ได้ จึงยังไม่รู้ว่าถอนสำเร็จหรือไม่");
            return all.Contains(a.Key.Substring(i + 1), StringComparer.OrdinalIgnoreCase);
        }
        /// <summary>สั่งถอนแบบเงียบที่เครื่องปลายทาง รอจนจบ แล้วตรวจ registry ซ้ำว่าหายไปจริง</summary>
        public static string RemoteUninstall(Target t, App a, Ctx x)
        {
            string log = @"Windows\Temp\ittb-" + Guid.NewGuid().ToString("N") + ".log", cmd = Silent(a, @"C:\" + log); if (cmd == "") throw new UserError($"{a.Name} ไม่มีคำสั่งถอนแบบเงียบ ต้องถอนที่เครื่อง {t.Label}");
            if (!Remains(t, a)) throw new UserError($"{a.Name} ไม่อยู่ใน {t.Label} แล้ว กดรีเฟรช"); uint pid;
            try
            {
                var s = Wmi.Scope(t, "cimv2"); s.Connect(); using (var c = new System.Management.ManagementClass(s, new System.Management.ManagementPath("Win32_Process"), null)) using (var p = c.GetMethodParameters("Create"))
                { p["CommandLine"] = cmd; using (var r = c.InvokeMethod("Create", p, null)) { var e = Convert.ToUInt32(r["ReturnValue"]); if (e != 0) throw new UserError($"{t.Label} ไม่ยอมรันตัวถอน (รหัส {e}{(e == 2 || e == 3 ? " ไม่มีสิทธิ์" : e == 9 ? " ไม่พบไฟล์ตัวถอน" : "")})\n{cmd}"); pid = Convert.ToUInt32(r["ProcessId"]); } }
            }
            catch (Exception e) when (!(e is UserError)) { throw new UserError(Wmi.Explain(t, e)); }
            var sw = Stopwatch.StartNew(); bool Runs() => Wmi.Q(t, "SELECT ProcessId FROM Win32_Process WHERE ProcessId=" + pid).Count > 0;
            while (Runs()) { x.Say($"{t.Label} กำลังถอน {a.Name} · {sw.Elapsed.TotalSeconds:N0} วินาที"); if (sw.Elapsed.TotalMinutes > 20) throw new UserError($"ตัวถอนของ {a.Name} ยังไม่จบใน 20 นาที อาจรอคำตอบอยู่ที่เครื่อง {t.Label}"); if (x.Ct.WaitHandle.WaitOne(1500)) x.Check(); }
            bool still = Remains(t, a); for (int i = 0; i < 20 && still; i++) { if (x.Ct.WaitHandle.WaitOne(1500)) x.Check(); still = Remains(t, a); } // ตัวถอนบางตัวจบก่อน แล้วทำงานต่อในอีก process
            var (code, why) = MsiLog(t, log); if (still) throw new UserError($"{a.Name} ยังติดตั้งอยู่ใน {t.Label}" + (code == 0 ? "" : $"\nWindows Installer แจ้งรหัส {code}" + (code == 1618 ? ": มีการติดตั้งอื่นทำงานอยู่ ลองใหม่ภายหลัง" : "")) + (why == "" ? "" : "\n" + why));
            return code == 3010 || code == 1641 ? "ต้องรีสตาร์ตเครื่องนั้นเพื่อลบไฟล์ที่ใช้งานอยู่ให้หมด (โปรแกรมไม่รีสตาร์ตให้)" : "";
        }
        /// <summary>อ่านผลจาก log ของ Windows Installer แล้วลบทิ้ง; อ่านไม่ได้ (ปิดพอร์ต 445) ก็ยังตรวจผลจาก registry ได้</summary>
        static (int code, string why) MsiLog(Target t, string log)
        {
            try
            {
                t.ConnectShare(); var f = t.Root + "\\" + log; if (!File.Exists(f)) return (0, ""); var s = File.ReadAllText(f); File.Delete(f);
                string Last(string p) => Regex.Matches(s, p, RegexOptions.Multiline).Cast<Match>().Select(m => m.Groups[1].Value.Trim()).LastOrDefault() ?? "";
                return (int.TryParse(Last(@"MainEngineThread is returning (\d+)"), out var c) ? c : 0, Last(@"Product: .+? -- (Error .+)$"));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is UserError) { return (0, ""); }
        }

        // ---------- สิ่งตกค้าง ----------
        /// <summary>ชื่อที่ตัดเวอร์ชัน/สถาปัตยกรรมออก ใช้เทียบ "ตรงทั้งชื่อ" เท่านั้น ไม่ใช้เทียบบางส่วน</summary>
        public static string Simple(string s)
        {
            s = Regex.Replace(s ?? "", @"\([^)]*\)|\b(version|x64|x86|64-bit|32-bit)\b|\bv?\d+(\.\d+)+\b", " ", RegexOptions.IgnoreCase);
            return Regex.Replace(s, @"[^\p{L}\p{M}\p{Nd}+#]", "").ToLowerInvariant();
        }
        static readonly HashSet<string> Generic = new HashSet<string> { "microsoft", "windows", "commonfiles", "google", "intel", "java", "driver", "drivers", "setup", "update", "tools", "software", "internetexplorer", "classes", "policies", "packages", "system", "temp" };

        static bool Under(string text, string dir) => text != null && dir != "" && Regex.IsMatch(text, @"(^|[""\s=>]|\\\?\?\\)" + Regex.Escape(dir) + @"(\\|""|<|$)", RegexOptions.IgnoreCase);

        /// <summary>โฟลเดอร์ติดตั้ง: หลายโปรแกรมไม่ลงทะเบียน InstallLocation จึงใช้โฟลเดอร์ของไอคอนหรือตัวถอนแทน เฉพาะที่อยู่ใต้ที่ติดตั้งโปรแกรมปกติ</summary>
        public static (string dir, bool exact) Home(App a)
        {
            string N(string p) { try { return Disk.Norm(p); } catch (Exception e) when (e is ArgumentException || e is NotSupportedException || e is PathTooLongException) { return ""; } }
            if (a.Location != "" && N(a.Location) is string loc && loc != "") return (loc, true);
            var roots = new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData }.Select(Environment.GetFolderPath).Where(r => r != "").ToList();
            foreach (var f in new[] { Regex.Replace(a.Icon.Trim(), @",\s*-?\d+$", "").Trim('"', ' '), Split(a.Uninstall, File.Exists).exe })
            {
                var dir = f.IndexOf('\\') > 0 && Path.IsPathRooted(f) && f.IndexOfAny(Path.GetInvalidPathChars()) < 0 ? N(Path.GetDirectoryName(f) ?? "") : "";
                if (dir != "" && !Disk.IsProtected(dir) && dir.IndexOf("\\Common Files\\", StringComparison.OrdinalIgnoreCase) < 0 && roots.Any(r => dir.StartsWith(r + "\\", StringComparison.OrdinalIgnoreCase))) return (dir, false);
            }
            return ("", false);
        }

        public static List<Leftover> Leftovers(App a, List<App> others, Ctx x)
        {
            var r = new List<Leftover>(); string name = Simple(a.Name), pub = Simple(a.Publisher);
            bool nameOk = name.Length >= 4 && !Generic.Contains(name) && !others.Any(o => Simple(o.Name) == name);
            var (loc, exact) = Home(a);
            // ไม่แตะโฟลเดอร์ที่โปรแกรมอื่นใช้ร่วมหรืออยู่ข้างใน
            bool locOk = loc != "" && !Disk.IsProtected(loc) && !others.Select(o => Home(o).dir).Any(o => o != "" && (Same(o, loc) || o.StartsWith(loc + "\\", StringComparison.OrdinalIgnoreCase)));
            void Add(string kind, string path, string why, bool sure) { if (!r.Any(l => l.Kind == kind && Same(l.Path, path))) r.Add(new Leftover { Kind = kind, Path = path, Why = why, Sure = sure }); }

            if (locOk && Directory.Exists(loc)) Add("โฟลเดอร์", loc, exact ? "โฟลเดอร์ติดตั้งของโปรแกรม" : "โฟลเดอร์ที่เก็บไฟล์โปรแกรมหรือตัวถอน", exact);

            string F(Environment.SpecialFolder f) => Environment.GetFolderPath(f);
            x.Say("ค้นหาโฟลเดอร์ตกค้าง");
            var mine = F(Environment.SpecialFolder.UserProfile); var profiles = new List<string>(); // โปรแกรมที่ลงให้ทั้งเครื่องทิ้งข้อมูลไว้ในโปรไฟล์ของผู้ใช้คนอื่นได้
            if (!a.User && mine != "") profiles.AddRange(SubDirs(Path.GetDirectoryName(mine) ?? "").Where(d => !Same(d, mine) && (File.GetAttributes(d) & FileAttributes.ReparsePoint) == 0));
            if (nameOk)
                foreach (var root in new[] { F(Environment.SpecialFolder.ProgramFiles), F(Environment.SpecialFolder.ProgramFilesX86), F(Environment.SpecialFolder.CommonApplicationData), F(Environment.SpecialFolder.LocalApplicationData), F(Environment.SpecialFolder.ApplicationData), Path.Combine(F(Environment.SpecialFolder.LocalApplicationData), "Programs"), Path.Combine(mine, @"AppData\LocalLow") }.Concat(profiles.SelectMany(d => new[] { "Local", "LocalLow", "Roaming" }.Select(n => Path.Combine(d, "AppData", n)))).Where(d => d != "" && Directory.Exists(d)).Distinct())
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
                        foreach (var root in new[] { @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run" }.SelectMany(p => new[] { p, p + "Once" }))
                            using (var k = h.OpenSubKey(root))
                                foreach (var v in k?.GetValueNames() ?? new string[0]) if (Under(k.GetValue(v)?.ToString(), loc)) Add("เริ่มอัตโนมัติ", $"{hn}{root}|{v}", "ชี้ไปที่โฟลเดอร์ของโปรแกรม", true);
                    if (locOk) // ทะเบียนที่ชี้ไปยังไฟล์ของโปรแกรม: ทางลัดชื่อ exe และส่วนขยาย COM (เช่น เมนูคลิกขวา)
                        foreach (var (root, subs, why) in new[] { (@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths", new[] { "" }, "App Paths ของโปรแกรม"), (@"SOFTWARE\Classes\CLSID", new[] { "InprocServer32", "LocalServer32" }, "ส่วนขยาย COM ของโปรแกรม"), (@"SOFTWARE\Classes\WOW6432Node\CLSID", new[] { "InprocServer32", "LocalServer32" }, "ส่วนขยาย COM ของโปรแกรม (32-bit)") })
                            using (var k = h.OpenSubKey(root))
                                foreach (var s in k?.GetSubKeyNames() ?? new string[0])
                                {
                                    x.Check(); if (subs.Any(b => { using (var o = TryOpen(k, b == "" ? s : s + "\\" + b)) return Under(o?.GetValue("")?.ToString(), loc); })) Add("Registry", $@"{hn}{root}\{s}", why, true);
                                }
                }
            if (locOk)
            {
                x.Say("ค้นหา service งานตามเวลา และกฎ Firewall ตกค้าง");
                using (var h = Hive(false)) using (var k = h.OpenSubKey(Sys.FwLocal))
                    foreach (var id in k?.GetValueNames() ?? new string[0]) if (Under(Environment.ExpandEnvironmentVariables(string.Concat(Sys.FwParse(k.GetValue(id)?.ToString() ?? "")["App"])), loc)) Add("กฎ Firewall", id, "กฎของไฟล์ในโฟลเดอร์ของโปรแกรม", true);
                using (var h = Hive(false)) using (var k = h.OpenSubKey(@"SYSTEM\CurrentControlSet\Services"))
                    foreach (var s in k?.GetSubKeyNames() ?? new string[0]) using (var o = TryOpen(k, s)) if (Under(o?.GetValue("ImagePath")?.ToString(), loc)) Add("Service", s, "ไฟล์อยู่ในโฟลเดอร์ของโปรแกรม", true);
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
            return r.OrderBy(l => l.Kind == "โฟลเดอร์").ToList(); // โฟลเดอร์ไปท้ายสุด: หยุด service และลบงานที่ใช้ไฟล์อยู่ก่อน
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
                case "โฟลเดอร์": Disk.Delete(l.Path); break;
                case "Shortcut":
                    Disk.Delete(l.Path); var menu = Path.GetDirectoryName(l.Path); // โฟลเดอร์ของโปรแกรมใน Start Menu ที่ว่างแล้ว
                    if (Path.GetFileName(Path.GetDirectoryName(menu)) == "Programs" && !Directory.EnumerateFileSystemEntries(menu).Any()) Directory.Delete(menu);
                    break;
                case "Registry":
                    Export(l.Path);
                    using (var h = Hive(l.Path.StartsWith("HKCU"))) h.DeleteSubKeyTree(l.Path.Substring(5), false);
                    break;
                case "เริ่มอัตโนมัติ":
                    var p = l.Path.Split(new[] { '|' }, 2); Export(p[0]);
                    using (var h = Hive(p[0].StartsWith("HKCU"))) using (var k = h.OpenSubKey(p[0].Substring(5), true)) k?.DeleteValue(p[1], false);
                    break;
                case "กฎ Firewall":
                    Export(@"HKLM\" + Sys.FwLocal);
                    var ps = $"Remove-NetFirewallRule -Name '{l.Path.Replace("'", "''")}' -ErrorAction Stop";
                    int c = Exec(@"WindowsPowerShell\v1.0\powershell.exe", "-NoProfile -NonInteractive -EncodedCommand " + Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(ps))); if (c != 0) throw new UserError($"ลบกฎ Firewall ไม่ได้ (รหัส {c})");
                    break;
                case "Service":
                    Export(@"HKLM\SYSTEM\CurrentControlSet\Services\" + l.Path);
                    Exec("sc.exe", $"stop \"{l.Path}\"");
                    c = Exec("sc.exe", $"delete \"{l.Path}\""); if (c != 0) throw new UserError($"ลบ service {l.Path} ไม่ได้ (รหัส {c})");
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
