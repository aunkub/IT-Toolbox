using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace ITToolbox
{
    /// <summary>ตัวติดตั้งที่เลือกไว้ พร้อมสิ่งที่อ่านได้จากไฟล์ก่อนส่งไปเครื่องใด; Kind = msi, exe, deb, rpm, repo หรือ msu (จากคลังอัปเดต)</summary>
    public class Package
    {
        public Parcel Files; public string Kind = "", File = "", Args = "", Product = "", Version = "", Code = "", Signer = ""; public List<string> Names = new List<string>(); public bool Trusted;
        public bool Linux => Kind == "deb" || Kind == "rpm" || Kind == "repo";
        public string Label => Kind == "msu" ? (Names.Count == 0 ? "อัปเดตจากคลัง" : string.Join(", ", Names.Select(n => n.Split('|')[2]))) : Kind == "repo" ? string.Join(", ", Names) : $"{Path.GetFileName(File)}{(Product == "" ? "" : $" ({Product} {Version})")}";

        /// <summary>คำสั่งเงียบของตัวติดตั้งที่รู้จัก ดูจากชื่อที่เครื่องมือสร้างตัวติดตั้งฝังไว้ช่วงต้นไฟล์; ว่าง = ไม่รู้จัก ผู้ใช้ต้องหาจากเว็บผู้พัฒนา</summary>
        public static string Guess(string file)
        {
            var b = new byte[4 << 20]; int n = 0; using (var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read)) for (int got; n < b.Length && (got = s.Read(b, n, b.Length - n)) > 0; n += got) { }
            var t = Encoding.GetEncoding(28591).GetString(b, 0, n); bool Has(string w) => t.IndexOf(w, StringComparison.Ordinal) >= 0;
            return Has("Nullsoft.NSIS") ? "/S" : Has("JR.Inno.Setup") ? "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART" : Has(".wixburn") ? "/quiet /norestart" : "";
        }
        public static string KindOf(string file) { var e = Path.GetExtension(file).ToLowerInvariant().TrimStart('.'); return new[] { "msi", "exe", "deb", "rpm" }.Contains(e) ? e : throw new UserError("ใช้ได้เฉพาะ .msi .exe .deb และ .rpm"); }

        /// <summary>folder = ส่งทั้งโฟลเดอร์ เมื่อตัวติดตั้งมีไฟล์ประกอบอยู่ข้างๆ</summary>
        public static Package Read(string file, bool folder, string args, Ctx x)
        {
            file = (file ?? "").Trim().Trim('"'); if (file == "") throw new UserError("เลือกไฟล์ติดตั้งก่อน"); var p = new Package { Kind = KindOf(file), Args = (args ?? "").Trim() }; if (p.Linux) folder = false;
            if (p.Kind == "exe" && p.Args == "") throw new UserError("ใส่คำสั่งติดตั้งแบบเงียบของ .exe นี้ก่อน ดูได้จากเว็บผู้พัฒนา\nถ้าไม่เงียบ ตัวติดตั้งจะค้างรอคำตอบในหน้าต่างที่ไม่มีใครเห็น");
            p.Files = Parcel.Read(folder ? Path.GetDirectoryName(file) : file, x); p.File = folder ? p.Files.Name + "\\" + Path.GetFileName(file) : p.Files.Name;
            if (p.Kind == "msi") { p.Product = Msi.Property(file, "ProductName"); p.Version = Msi.Property(file, "ProductVersion"); p.Code = Msi.Property(file, "ProductCode"); if (p.Code == "") throw new UserError("ไฟล์ .msi นี้เสียหรืออ่านไม่ได้"); }
            if (p.Kind == "exe") { var v = FileVersionInfo.GetVersionInfo(file); p.Product = v.ProductName?.Trim() ?? ""; p.Version = v.ProductVersion?.Trim() ?? ""; }
            x.Say("ตรวจลายเซ็นของไฟล์"); p.Signer = p.Linux ? "ตรวจลายเซ็นของ .deb และ .rpm จาก Windows ไม่ได้ ให้เทียบ SHA-256 กับเว็บผู้พัฒนา" : Sign(p, file, x); return p;
        }
        /// <summary>state = Valid, NotSigned, HashMismatch, ... หรือ ? เมื่อตรวจไม่ได้; by = Subject ของใบรับรอง</summary>
        internal static (string state, string by) Signature(string file, Ctx x)
        {
            var name = Convert.ToBase64String(Encoding.Unicode.GetBytes(file)); // ส่งชื่อไฟล์แบบเข้ารหัส: ชื่อแปลกๆ จะไม่กลายเป็นคำสั่ง
            var cmd = $"$ProgressPreference='SilentlyContinue'; [Console]::OutputEncoding=[Text.Encoding]::UTF8; $s=Get-AuthenticodeSignature -LiteralPath ([Text.Encoding]::Unicode.GetString([Convert]::FromBase64String('{name}'))); \"@@$($s.Status)`t$(if($s.SignerCertificate){{$s.SignerCertificate.Subject}})\"";
            var l = Updates.Tool(@"WindowsPowerShell\v1.0\powershell.exe", "-NoProfile -NonInteractive -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(cmd)), x).lines.LastOrDefault(i => i.StartsWith("@@"))?.Substring(2).Split('\t') ?? new[] { "?", "" }; return (l[0], l[1]);
        }
        static string Sign(Package p, string file, Ctx x)
        {
            var (state, by) = Signature(file, x); var l = new[] { state, Regex.Match(by, @"(?:^|, )CN=(""[^""]*""|[^,]*)").Groups[1].Value.Trim('"') };
            if (l[0] == "HashMismatch") throw new UserError($"ไฟล์ถูกแก้ไขหลังจาก {l[1]} ลงลายเซ็น จึงไม่ติดตั้งให้\nดาวน์โหลดใหม่จากเว็บผู้พัฒนา");
            p.Trusted = l[0] == "Valid"; return p.Trusted ? $"ลงลายเซ็นโดย {l[1]} (ตรวจแล้วถูกต้อง)" : l[0] == "NotSigned" ? "ไม่มีลายเซ็น จึงไม่รู้ว่าใครสร้างไฟล์นี้" : l[0] == "?" ? "ตรวจลายเซ็นไม่ได้" : $"มีลายเซ็นของ {l[1]} แต่เครื่องนี้ไม่เชื่อถือ ({l[0]})";
        }
    }

    public static class Msi
    {
        [DllImport("msi.dll", CharSet = CharSet.Unicode)] static extern int MsiOpenDatabase(string f, IntPtr mode, out int h);
        [DllImport("msi.dll", CharSet = CharSet.Unicode)] static extern int MsiDatabaseOpenView(int h, string q, out int v);
        [DllImport("msi.dll")] static extern int MsiViewExecute(int v, int r);
        [DllImport("msi.dll")] static extern int MsiViewFetch(int v, out int r);
        [DllImport("msi.dll", CharSet = CharSet.Unicode)] static extern int MsiRecordGetString(int r, int i, StringBuilder s, ref int n);
        [DllImport("msi.dll")] static extern int MsiCloseHandle(int h);
        /// <summary>ค่าจากตาราง Property ของไฟล์ .msi; ว่าง = ไม่มีหรืออ่านไม่ได้</summary>
        public static string Property(string file, string name)
        {
            int db = 0, v = 0, r = 0;
            try { var s = new StringBuilder(2048); int n = s.Capacity; return MsiOpenDatabase(file, IntPtr.Zero, out db) == 0 && MsiDatabaseOpenView(db, $"SELECT `Value` FROM `Property` WHERE `Property`='{name}'", out v) == 0 && MsiViewExecute(v, 0) == 0 && MsiViewFetch(v, out r) == 0 && MsiRecordGetString(r, 1, s, ref n) == 0 ? s.ToString() : ""; }
            finally { foreach (var h in new[] { r, v, db }) if (h != 0) MsiCloseHandle(h); }
        }
    }

    /// <summary>สิ่งที่ติดตั้งไปแล้วหนึ่งเครื่อง: ข้อมูลที่ต้องใช้ตอนย้อนกลับ; Pack = โฟลเดอร์ที่เก็บตัวติดตั้งไว้, Stamp = รหัสที่ Linux ใช้</summary>
    public class Done
    {
        public string Id = Guid.NewGuid().ToString("N"), Host = "", Name = "", From = "", To = "", Key = "", Pack = "", File = "", Args = "", Kind = "", Code = "", Stamp = "", Undone = ""; public DateTime When = DateTime.Now; public bool Linux, Quiet;
    }

    /// <summary>ติดตั้งและย้อนกลับโปรแกรมที่เครื่องอื่น</summary>
    public static class Installer
    {
        // ---------- ที่เครื่องปลายทาง (รันเป็น SYSTEM) ----------
        const int Minutes = 60; // shortcut: ตัวติดตั้ง .exe มีเวลา 60 นาที, ให้ผู้ใช้ตั้งเองเมื่อมีโปรแกรมที่นานกว่านี้
        static string Why(int c) { switch (c) { case 1602: return "ตัวติดตั้งถูกยกเลิก"; case 1603: return "ตัวติดตั้งหยุดเพราะข้อผิดพลาดร้ายแรง"; case 1618: return "มีการติดตั้งอื่นทำงานอยู่ ลองใหม่ภายหลัง"; case 1619: case 1620: return "เปิดไฟล์ติดตั้งไม่ได้"; case 1625: return "นโยบายของเครื่องนั้นห้ามติดตั้ง"; case 1633: return "ไฟล์นี้ใช้กับ CPU ของเครื่องนั้นไม่ได้"; case 1638: return "มีเวอร์ชันอื่นของโปรแกรมนี้อยู่ และต้องถอนก่อน"; case 1639: return "ตัวเลือกที่ใส่ไม่ถูกต้อง"; default: return ""; } }
        static string Error(int c, string why) => $"ตัวติดตั้งแจ้งรหัส {c}" + (Why(c) == "" ? "" : ": " + Why(c)) + (why == "" ? "" : "\n" + why);

        internal static int Run(string cmd, string dir, bool kill, string say, Ctx x)
        {
            var (exe, args) = Apps.Split(cmd, System.IO.File.Exists); var sw = Stopwatch.StartNew();
            try
            {
                using (var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = dir }))
                {
                    while (!p.WaitForExit(1000)) { x.Say($"{say} · {sw.Elapsed.TotalSeconds:N0} วินาที"); if (kill && sw.Elapsed.TotalMinutes > Minutes) { Updates.Tool("taskkill.exe", $"/T /F /PID {p.Id}", new Ctx()); throw new UserError($"ไม่จบใน {Minutes} นาที จึงสั่งปิด ตัวติดตั้งอาจรอคำตอบในหน้าต่างที่ไม่มีใครเห็น ตรวจว่าคำสั่งเงียบถูกต้อง"); } }
                    return p.ExitCode;
                }
            }
            catch (System.ComponentModel.Win32Exception e) { throw new UserError($"รันไม่ได้: {exe}\n{e.Message}"); }
        }
        static List<App> Machine() => Apps.List(new Target()).Where(a => !a.User).ToList();
        /// <summary>ชื่อที่ไม่มีเลขเวอร์ชัน: "7-Zip 23.01 (x64)" กับ "7-Zip 24.08 (x64)" คือโปรแกรมเดียวกัน</summary>
        public static string Bare(string name) => Regex.Replace(Regex.Replace(name, @"\bv?\d+(\.\d+)+\b", ""), @"[\s\-]+", " ").Trim().ToLowerInvariant();
        /// <summary>เทียบรายการโปรแกรมก่อนและหลัง: ตัวที่เพิ่มหรือเวอร์ชันเปลี่ยน พร้อมเวอร์ชันเดิม</summary>
        public static List<Change> Diff(List<App> before, List<App> after)
        {
            var was = before.GroupBy(a => a.Key, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase); var gone = before.Where(b => !after.Any(a => a.Key.Equals(b.Key, StringComparison.OrdinalIgnoreCase))).ToList();
            return after.Where(a => !was.TryGetValue(a.Key, out var o) || o.Version != a.Version).Select(a => new Change { Key = a.Key, Name = a.Name, To = a.Version, Quiet = Apps.Silent(a, "x") != "", From = was.TryGetValue(a.Key, out var o) ? o.Version : gone.FirstOrDefault(g => Bare(g.Name) == Bare(a.Name))?.Version ?? "" }).ToList();
        }
        /// <summary>ถอนตัวที่สั่ง (ถ้ามี) แล้วติดตั้ง (ถ้ามี) และตรวจจากรายการโปรแกรมว่าเปลี่ยนจริง; รหัส 0 อย่างเดียวไม่ถือว่าสำเร็จ</summary>
        internal static Outcome Work(Order o, string dir, Ctx x)
        {
            var r = new Outcome(); var before = Machine(); var notes = new List<string>(); const string log = "msi.log"; string Log() => "\\" + log;
            (int, string) MsiResult() => Apps.MsiLog(new Target(), dir.Substring(3) + Log()); bool Fine(int c) => c == 0 || c == 3010 || c == 1641; void Boot(int c) { if ((c == 3010 || c == 1641) && notes.Count == 0) { r.Boot = true; notes.Add("ต้องรีสตาร์ตเครื่องนั้นจึงจะเสร็จสมบูรณ์ (โปรแกรมไม่รีสตาร์ตให้)"); } }
            if (o.Key != "")
            {
                var a = before.FirstOrDefault(i => i.Key.Equals(o.Key, StringComparison.OrdinalIgnoreCase)) ?? throw new UserError("โปรแกรมนี้ไม่อยู่ในเครื่องแล้ว"); if (a.Version != o.Version) throw new UserError($"ตอนนี้เป็นเวอร์ชัน {a.Version} ไม่ใช่ {o.Version} มีการเปลี่ยนหลังจากนั้นแล้ว จึงไม่ย้อนให้");
                var cmd = Apps.Silent(a, dir + Log()); if (cmd == "") throw new UserError($"{a.Name} ไม่มีคำสั่งถอนแบบเงียบ"); int c = Run(cmd, Environment.SystemDirectory, true, "กำลังถอน " + a.Name, x); var (_, why) = MsiResult();
                for (int i = 0; i < 40 && Apps.StillInstalled(a); i++) Thread.Sleep(1000); if (Apps.StillInstalled(a)) throw new UserError($"ถอน {a.Name} ไม่สำเร็จ จึงยังไม่เปลี่ยนอะไร\n{Error(c, why)}"); r.Removed = true; Boot(c); before = Machine();
            }
            if (o.File == "") { r.Text = string.Join("\n", notes); return r; }
            string file = dir + "\\" + o.File; bool msi = o.File.EndsWith(".msi", StringComparison.OrdinalIgnoreCase); int code; string err;
            try { code = Run(msi ? $"msiexec.exe /i \"{file}\" /qn /norestart /l*v \"{dir}{Log()}\" {o.Args}" : $"\"{file}\" {o.Args}", Path.GetDirectoryName(file), !msi, "กำลังติดตั้ง " + Path.GetFileName(file), x); err = msi ? MsiResult().Item2 : ""; } catch (UserError e) { code = -1; err = e.Message; }
            for (int i = 0; ; i++) { r.Changes = Diff(before, Machine()); if (r.Changes.Count > 0 || !Fine(code) || i == 30 || msi && i == 3) break; x.Say("ตรวจรายการโปรแกรม"); Thread.Sleep(1000); } // shortcut: ตัวติดตั้งที่จบก่อนแล้วทำงานต่อในอีก process รอแค่จนเห็นการเปลี่ยนแปลงแรก, ใช้ Job Object เมื่อเจอตัวที่ลงไม่ครบ
            Boot(code); bool same = r.Changes.Count == 0 && before.Any(a => o.Code != "" && a.Key.EndsWith(o.Code, StringComparison.OrdinalIgnoreCase)); if (same) notes.Insert(0, "มีเวอร์ชันนี้อยู่แล้ว ไม่มีอะไรเปลี่ยน");
            if (!Fine(code)) r.Error = (code == -1 ? err : Error(code, err)) + (r.Changes.Count > 0 ? "\nแต่พบการเปลี่ยนแปลง: " + string.Join(", ", r.Changes.Select(c => $"{c.Name} {c.To}")) : "");
            else if (r.Changes.Count == 0 && !same) r.Error = "ตัวติดตั้งจบโดยไม่แจ้งข้อผิดพลาด แต่ไม่มีโปรแกรมใดเพิ่มหรือเปลี่ยนเวอร์ชัน\nอาจมีเวอร์ชันนี้อยู่แล้ว คำสั่งเงียบไม่ถูกต้อง หรือเป็นโปรแกรมที่ติดตั้งเฉพาะผู้ใช้";
            if (r.Error != "" && r.Removed) r.Error = "ถอนแล้ว แต่ลงเวอร์ชันเดิมไม่สำเร็จ\n" + r.Error; r.Text = string.Join("\n", notes); return r;
        }

        // ---------- ประวัติ (ที่เครื่องนี้) ----------
        [ThreadStatic] internal static string TestDir; static string Home => TestDir ?? Util.DataDir("Packages"); static readonly DataContractSerializer Xml = new DataContractSerializer(typeof(Done));
        public static string Folder => Home;
        static string PackDir(string id) => Path.Combine(Home, "files", id);
        /// <summary>ไฟล์ละรายการ จึงเขียนพร้อมกันหลายเครื่องได้</summary>
        public static void Save(Done d) { var f = Path.Combine(Directory.CreateDirectory(Path.Combine(Home, "log")).FullName, d.Id + ".xml"); using (var w = System.IO.File.Create(f + ".new")) Xml.WriteObject(w, d); if (System.IO.File.Exists(f)) System.IO.File.Replace(f + ".new", f, null); else System.IO.File.Move(f + ".new", f); }
        public static List<Done> History()
        {
            var r = new List<Done>(); var dir = Path.Combine(Home, "log"); if (!Directory.Exists(dir)) return r;
            foreach (var f in Directory.GetFiles(dir, "*.xml")) try { using (var s = System.IO.File.OpenRead(f)) r.Add((Done)Xml.ReadObject(s)); } catch (SerializationException) { } // ปิดเครื่องระหว่างเขียน
            return r.OrderByDescending(d => d.When).ToList();
        }
        /// <summary>เก็บสำเนาตัวติดตั้งไว้ย้อนกลับ; ชุดเดิมเก็บครั้งเดียว</summary>
        internal static void Keep(Package p, Ctx x) { if (p.Files == null || p.Linux || Directory.Exists(PackDir(p.Files.Id))) return; var tmp = PackDir("tmp-" + Guid.NewGuid().ToString("N")); x.Say("เก็บสำเนาตัวติดตั้ง"); try { p.Files.Put(new Target(), tmp, x); Directory.Move(tmp, PackDir(p.Files.Id)); } finally { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } } // กดยกเลิกหรือดิสก์เต็ม: ไม่ทิ้งสำเนาครึ่งเดียวไว้
        /// <summary>รายการที่เคยติดตั้งเวอร์ชันนี้และยังมีไฟล์อยู่</summary>
        public static Done Stored(List<Done> all, string name, string version) => version == "" ? null : all.FirstOrDefault(d => d.Pack != "" && d.To == version && Bare(d.Name) == Bare(name) && Directory.Exists(PackDir(d.Pack)));

        // ---------- ติดตั้ง ----------
        public class Check { public string Now = "", After = "", Back = "", Note = ""; public bool Skip; public LinUpdates.Plan Plan; public Package Pack; } // Pack = ชุดไฟล์เฉพาะเครื่องนี้ (จากคลังอัปเดต)
        /// <summary>ดูว่าเครื่องนี้จะเปลี่ยนอะไรและย้อนได้แค่ไหน ยังไม่ติดตั้ง (Linux เก็บแพ็กเกจเดิมไว้ในขั้นนี้)</summary>
        public static Check Look(Target t, Package p, List<Done> all, Ctx x)
        {
            if (p.Linux != t.Linux) throw new UserError(p.Linux ? "เป็น Windows ใช้ตัวติดตั้งนี้ไม่ได้" : "เป็น Linux ใช้ตัวติดตั้งนี้ไม่ได้");
            if (t.Linux)
            {
                var l = LinUpdates.PrepareNew(t, p.Names, p.Files, x); if (l.Removed.Count > 0) { LinUpdates.Forget(t, l); throw new UserError("ไม่ติดตั้งให้ เพราะแพ็กเกจอื่นจะถูกถอนออก: " + string.Join(", ", l.Removed.Take(10))); }
                var c = l.Changes.FirstOrDefault(i => i.name.Split(':')[0] == l.Main); bool none = l.Changes.Count + l.Added.Count == 0; if (none) LinUpdates.Forget(t, l);
                return new Check { Plan = l, Skip = none, Now = c.from ?? "", After = none ? "มีเวอร์ชันนี้แล้ว" : $"{l.Main} {(l.MainTo != "" ? l.MainTo : c.to)}".Trim() + (l.Changes.Count + l.Added.Count > 1 ? $" (รวม {l.Changes.Count + l.Added.Count} แพ็กเกจ)" : ""), Back = none ? "" : l.Missing.Count == 0 ? "ได้" : "ไม่ได้ เพราะเก็บแพ็กเกจเดิมไม่ได้: " + string.Join(", ", l.Missing.Take(5)) };
            }
            Remote.Ready(t); var apps = Apps.List(t).Where(a => !a.User).ToList(); if (p.Code != "" && apps.Any(a => a.Key.EndsWith(p.Code, StringComparison.OrdinalIgnoreCase))) return new Check { Skip = true, Now = p.Version, After = "มีเวอร์ชันนี้แล้ว" };
            string want = Bare(p.Product); var old = want == "" ? null : apps.FirstOrDefault(a => Bare(a.Name) == want) ?? (p.Kind == "exe" && want.Length > 3 ? apps.FirstOrDefault(a => Bare(a.Name).StartsWith(want)) : null);
            return new Check { Now = old?.Version ?? (p.Kind == "exe" ? "ไม่พบ" : ""), After = $"{p.Product} {p.Version}".Trim(), Back = p.Kind == "exe" && old == null ? "รู้หลังติดตั้งเครื่องแรก" : old == null ? "ถอนออก" : Stored(all, old.Name, old.Version) != null ? $"ถอนแล้วลง {old.Version} คืน" : $"ถอนออกได้ แต่ลง {old.Version} คืนไม่ได้ เพราะไม่มีตัวติดตั้งเก็บไว้" };
        }
        /// <summary>ตัวหลักของการติดตั้ง: ตรงรหัสของ .msi, ชื่อ, หรือเวอร์ชันของไฟล์ ก่อนตัวประกอบที่ลงมาพร้อมกัน</summary>
        public static Change Main(List<Change> c, Package p) { var want = Bare(p.Product); return c.FirstOrDefault(i => p.Code != "" && i.Key.EndsWith(p.Code, StringComparison.OrdinalIgnoreCase)) ?? c.FirstOrDefault(i => want != "" && (Bare(i.Name).Contains(want) || want.Contains(Bare(i.Name)))) ?? c.FirstOrDefault(i => p.Version != "" && i.To == p.Version) ?? c.FirstOrDefault(i => !Regex.IsMatch(i.Name, "Redistributable|Runtime", RegexOptions.IgnoreCase)) ?? c.First(); }

        /// <summary>ข้อมูลที่รู้ก่อนติดตั้ง; To คือเวอร์ชันที่คาดว่าจะได้</summary>
        internal static Done Blank(Target t, Package p) => new Done { Host = t.Host, Linux = t.Linux, Name = p.Product, To = p.Version, Kind = p.Kind, Pack = p.Linux ? "" : p.Files.Id, File = p.File, Args = p.Args, Code = p.Code };
        /// <summary>เทียบผลจาก Windows ปลายทาง แล้วจดไว้ย้อนกลับ; คืนข้อความผล</summary>
        internal static string Finish(Done d, Outcome r)
        {
            if (r.Changes.Count == 0) return r.Text; var c = Main(r.Changes, new Package { Product = d.Name, Version = d.To, Code = d.Code }); d.Name = c.Name; d.From = c.From; d.To = c.To; d.Key = c.Key; d.Quiet = c.Quiet; Save(d);
            return $"{d.Name} {d.To}" + (d.From == "" ? "" : $" (เดิม {d.From})") + (r.Changes.Count > 1 ? $" และอีก {r.Changes.Count - 1} รายการ" : "") + (d.Quiet ? "" : " · ย้อนกลับจากที่นี่ไม่ได้ เพราะไม่มีคำสั่งถอนแบบเงียบ") + (r.Text == "" ? "" : "\n" + r.Text);
        }

        public static string Put(Target t, Package p, Check k, Ctx x, Action<long> sent = null) => k.Pack != null ? FromStore(t, k.Pack, x) : Logged("ติดตั้งโปรแกรม", t, p.Label + (p.Files == null ? "" : " · SHA-256 " + p.Files.Id), x, () =>
        {
            var d = Blank(t, p); var quiet = new Ctx { Say = x.Say }; // เริ่มแล้วต้องรอจนจบ
            if (t.Linux)
            {
                x.Check(); var m = k.Plan; d.Name = m.Main; d.Stamp = m.Stamp; d.Quiet = m.Missing.Count == 0; var text = LinUpdates.Apply(t, m, quiet); var now = LinUpdates.Versions(t, m.Main.Split(new[] { ", " }, StringSplitOptions.None).Concat(m.Added), quiet); var lost = m.Added.Where(a => !now.TryGetValue(a, out var v) || v == "").ToList(); if (lost.Count > 0) throw new UserError("ติดตั้งจบแล้ว แต่ไม่พบ " + string.Join(", ", lost));
                d.From = k.Now; if (now.TryGetValue(m.Main, out var to)) d.To = to; Save(d); return $"{d.Name} {d.To}".Trim() + (d.From == "" ? "" : $" (เดิม {d.From})") + (m.Changes.Count + m.Added.Count > 1 ? $" รวม {m.Changes.Count + m.Added.Count} แพ็กเกจ" : "") + (text.Contains("\n") ? text.Substring(text.IndexOf('\n')) : "");
            }
            var r = Remote.Do(t, new Order { Kind = "install", File = p.File, Args = p.Args, Code = p.Code }, p.Files, x, sent);
            var done = Finish(d, r); Remote.Ok(r); return done;
        });
        static string FromStore(Target t, Package p, Ctx x) => Logged("อัปเดตจากคลัง", t, p.Label, x, () =>
        {
            var r = Remote.Ok(Remote.Do(t, Store.Job(p), p.Files, x)); var say = string.Join("\n", r.Rows.Select(i => $"{i[1]}: {i[2]}")); return r.Rows.All(i => i[0] == Audit.Ok) ? say : throw new UserError(say);
        });
        /// <summary>เตรียมก่อนติดตั้งหลายเครื่อง แล้วทำพร้อมกันไม่เกิน 4 เครื่อง; ไม่สำเร็จครบ limit แล้วเครื่องที่ยังไม่เริ่มจะไม่ถูกแตะ (0 = ไม่หยุด)</summary>
        public static (string value, Exception error)[] All(IList<Target> on, IList<Check> checks, Package p, int limit, Ctx x)
        {
            Keep(p, x); int bad = 0; return Groups.Each(on, 4, t =>
            {
                if (limit > 0 && Volatile.Read(ref bad) >= limit) throw new UserError($"ยังไม่ได้ทำ: หยุดเพราะไม่สำเร็จครบ {limit} เครื่อง");
                try { return Put(t, p, checks[on.IndexOf(t)], x); } catch (Exception e) when (!(e is OperationCanceledException)) { Interlocked.Increment(ref bad); throw; }
            }, x);
        }

        // ---------- ย้อนกลับ ----------
        const string Gone = " (ถอนออก)";
        /// <summary>รายการที่ย้อนได้ตอนนี้: เครื่องและโปรแกรมละ 1 รายการ คือครั้งล่าสุด; ย้อนแล้วจึงเห็นครั้งก่อนหน้าที่ตรงกับเวอร์ชันที่กลับไป</summary>
        public static List<Done> Latest(List<Done> newestFirst)
        {
            var r = new List<Done>();
            foreach (var g in newestFirst.GroupBy(d => (d.Host.ToLowerInvariant(), d.Linux, Bare(d.Name))))
            {
                string now = null;
                foreach (var d in g) { if (now != null && d.To != now) continue; if (d.Undone == "") { r.Add(d); break; } if (d.From == "" || d.Undone.EndsWith(Gone)) break; now = d.From; }
            }
            return r;
        }
        /// <summary>บอกก่อนเริ่มว่าย้อนแล้วจะได้อะไร; ok = false คือย้อนไม่ได้</summary>
        public static (bool ok, string how) Plan(Done d, List<Done> all, bool only)
        {
            if (d.Undone != "") return (false, "ย้อนกลับแล้ว"); if (!d.Quiet) return (false, d.Linux ? "ไม่ได้ เก็บแพ็กเกจเดิมไว้ไม่ครบ" : "ไม่ได้ โปรแกรมไม่มีคำสั่งถอนแบบเงียบ"); if (d.Linux) return (true, d.From == "" ? "ถอนออก" : "กลับไป " + d.From);
            return d.From == "" || only ? (true, "ถอนออก") : Stored(all, d.Name, d.From) != null ? (true, $"ถอนแล้วลง {d.From} คืน") : (false, $"ไม่มีตัวติดตั้งของ {d.From} เก็บไว้ ทำได้เฉพาะถอนออก");
        }
        public static string Undo(Target t, Done d, List<Done> all, bool only, Ctx x) => Logged("ย้อนกลับโปรแกรม", t, $"{d.Name} {d.To}{(d.From == "" || only ? "" : " → " + d.From)}", x, () =>
        {
            var (ok, how) = Plan(d, all, only); if (!ok) throw new UserError(how); x.Check(); string Mark(string s, bool gone = false) { d.Undone = DateTime.Now.ToString("yyyy-MM-dd HH:mm") + (gone ? Gone : ""); Save(d); return s; }
            if (t.Linux && d.To != "") { LinUpdates.Versions(t, new[] { d.Name }, x).TryGetValue(d.Name, out var v); if (string.IsNullOrEmpty(v)) throw new UserError("โปรแกรมนี้ไม่อยู่ในเครื่องแล้ว"); if (v != d.To) throw new UserError($"ตอนนี้เป็นเวอร์ชัน {v} ไม่ใช่ {d.To} มีการเปลี่ยนหลังจากนั้นแล้ว จึงไม่ย้อนให้"); }
            if (t.Linux) return Mark(LinUpdates.Rollback(t, d.Stamp, new Ctx { Say = x.Say }));
            var old = d.From == "" || only ? null : Stored(all, d.Name, d.From); Parcel files = null;
            if (old != null) { var dir = PackDir(old.Pack); files = Parcel.Read(Path.Combine(dir, old.File.Split('\\')[0]), x); if (files.Id != old.Pack) throw new UserError("ตัวติดตั้งที่เก็บไว้ถูกแก้ไข จึงไม่ใช้\n" + dir); }
            var r = Remote.Do(t, new Order { Kind = "install", Key = d.Key, Version = d.To, File = old?.File ?? "", Args = old?.Args ?? "", Code = old?.Code ?? "" }, files, x);
            if (r.Error != "" && r.Removed) Mark("", true); if (r.Error != "") throw new UserError(r.Error + (r.Removed ? "\nตัวติดตั้งเดิมอยู่ที่ " + PackDir(old.Pack) : ""));
            if (old != null && !r.Changes.Any(c => c.To == d.From)) { Mark(""); throw new UserError($"ถอนแล้ว แต่เวอร์ชันหลังติดตั้งไม่ใช่ {d.From}: " + string.Join(", ", r.Changes.Select(c => $"{c.Name} {c.To}"))); }
            return Mark(how + "แล้ว" + (r.Text == "" ? "" : "\n" + r.Text), old == null);
        });

        static string Logged(string what, Target t, string detail, Ctx x, Func<string> work)
        {
            string ok; try { ok = work(); } catch (Exception e) { Audit.Add(what, t, detail, e is OperationCanceledException ? Audit.Stop : Audit.Fail, e.Message); throw; }
            try { Audit.Add(what, t, detail, Audit.Ok, ok); } catch (Exception e) when (e is UserError || e is IOException || e is UnauthorizedAccessException) { ok += "\nแต่ลงบันทึกไม่ได้: " + e.Message; } return ok;
        }
    }
}
