using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;

namespace ITToolbox
{
    public class Plan
    {
        public string Name, Exe, Args; public DateTime Start; public int Kind; // 0 ครั้งเดียว 1 ทุกวัน 2 ทุกสัปดาห์ 3 ทุกเดือน 4 เมื่อเปิดเครื่อง
        public bool AsSystem = true;
    }

    /// <summary>ใช้ Windows Task Scheduler โดยตรง งานจึงทำงานแม้ไม่ได้เปิดโปรแกรมนี้</summary>
    public static class Sched
    {
        public const string Folder = "ITToolbox";
        public static readonly string[] Kinds = { "ครั้งเดียว", "ทุกวัน", "ทุกสัปดาห์", "ทุกเดือน", "เมื่อเปิดเครื่อง" };

        static dynamic Root() { dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true)); s.Connect(); return s; }
        static dynamic Dir(dynamic svc, bool create)
        {
            try { return svc.GetFolder("\\" + Folder); }
            catch (Exception e) when (e is FileNotFoundException || e is DirectoryNotFoundException || e is COMException) { return create ? svc.GetFolder("\\").CreateFolder(Folder) : null; }
        }

        public static void Create(Plan p)
        {
            if (string.IsNullOrWhiteSpace(p.Name) || p.Name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw new UserError("ชื่องานว่างหรือมีอักขระต้องห้าม");
            if (p.Kind == 0 && p.Start <= DateTime.Now) throw new UserError("เวลาเริ่มต้องอยู่ในอนาคต");
            dynamic svc = Root(), d = svc.NewTask(0);
            d.RegistrationInfo.Description = "สร้างโดย IT Toolbox"; d.Settings.StartWhenAvailable = true; d.Settings.DisallowStartIfOnBatteries = false; d.Settings.StopIfGoingOnBatteries = false;
            d.Principal.RunLevel = 1;
            dynamic t = d.Triggers.Create(new[] { 1, 2, 3, 4, 8 }[p.Kind]);
            if (p.Kind != 4) t.StartBoundary = p.Start.ToString("yyyy-MM-dd'T'HH:mm:ss");
            if (p.Kind == 1) t.DaysInterval = (short)1;
            if (p.Kind == 2) { t.WeeksInterval = (short)1; t.DaysOfWeek = (short)(1 << (int)p.Start.DayOfWeek); }
            if (p.Kind == 3)
            {
                int day = p.Start.Day, few = Enumerable.Range(1, 12).Where(m => DateTime.DaysInMonth(2027, m) < day).Sum(m => 1 << (m - 1)); // เดือนที่ไม่มีวันนี้ Windows จะข้ามไป จึงให้ทำวันสุดท้ายแทน
                t.DaysOfMonth = 1 << (day - 1); t.MonthsOfYear = (short)(0xFFF & ~few);
                if (few != 0) { dynamic end = d.Triggers.Create(4); end.StartBoundary = t.StartBoundary; end.DaysOfMonth = 0; end.RunOnLastDayOfMonth = true; end.MonthsOfYear = (short)few; }
            }
            dynamic a = d.Actions.Create(0); a.Path = p.Exe; a.Arguments = p.Args ?? ""; if (Path.IsPathRooted(p.Exe)) a.WorkingDirectory = Path.GetDirectoryName(p.Exe);
            dynamic f = Dir(svc, true);
            if (p.AsSystem) f.RegisterTaskDefinition(p.Name, d, 6, "SYSTEM", null, 5); else f.RegisterTaskDefinition(p.Name, d, 6, null, null, 3);
        }

        public static DataTable List()
        {
            var t = Util.Tab("ชื่องาน", "สถานะ", "รันครั้งถัดไป:d", "รันล่าสุด:d", "ผลล่าสุด", "คำสั่ง");
            dynamic f = Dir(Root(), false); if (f == null) return t;
            foreach (dynamic k in f.GetTasks(1))
            {
                DateTime n = k.NextRunTime, l = k.LastRunTime; int r = k.LastTaskResult; dynamic a = k.Definition.Actions[1]; int st = k.State;
                t.Rows.Add((string)k.Name, st == 1 ? "ปิดใช้งาน" : st == 4 ? "กำลังทำงาน" : "พร้อม", n.Year > 2000 ? (object)n : DBNull.Value, l.Year > 2000 ? (object)l : DBNull.Value,
                    r == 0 ? "สำเร็จ" : r == 0x41303 ? "ยังไม่เคยรัน" : r == 0x41301 ? "กำลังทำงาน" : "ผิดพลาด 0x" + r.ToString("X"), (string)a.Path + " " + (string)a.Arguments);
            }
            return t;
        }
        /// <summary>งานของ SYSTEM ที่ไม่มีกำหนดเวลา เริ่มทันที และทำต่อแม้ใช้แบตเตอรี่</summary>
        public static void RunNow(string name, string exe, string args)
        {
            dynamic svc = Root(), d = svc.NewTask(0); d.RegistrationInfo.Description = "สร้างโดย IT Toolbox"; d.Settings.DisallowStartIfOnBatteries = false; d.Settings.StopIfGoingOnBatteries = false; d.Principal.RunLevel = 1;
            dynamic a = d.Actions.Create(0); a.Path = exe; a.Arguments = args; a.WorkingDirectory = Path.GetDirectoryName(exe); dynamic f = Dir(svc, true); f.RegisterTaskDefinition(name, d, 6, "SYSTEM", null, 5); f.GetTask(name).Run(null);
        }
        /// <summary>งานของ SYSTEM ที่ถูกปลุกทุก 5 นาทีในช่วงเวลาที่กำหนดของแต่ละวัน เครื่องที่เปิดช้าจึงยังทัน; ตัวงานตรวจเวลาเองอีกครั้งก่อนเริ่ม</summary>
        public static void Within(string name, string exe, string args, DateTime from, DateTime until)
        {
            dynamic svc = Root(), d = svc.NewTask(0); d.RegistrationInfo.Description = "สร้างโดย IT Toolbox"; d.Settings.DisallowStartIfOnBatteries = false; d.Settings.StopIfGoingOnBatteries = false; d.Principal.RunLevel = 1;
            string U(DateTime v) => v.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"); dynamic t = d.Triggers.Create(2); t.StartBoundary = U(from.AddSeconds(1)); /* U ตัดเศษวินาที ถ้าปลุกก่อนเวลาแม้เสี้ยววินาที งานจะต้องรอรอบถัดไปอีก 5 นาที */ t.EndBoundary = U(until.AddDays(When.Days - 1)); t.DaysInterval = (short)1; t.Repetition.Interval = "PT5M"; t.Repetition.Duration = $"PT{(int)(until - from).TotalMinutes}M";
            dynamic a = d.Actions.Create(0); a.Path = exe; a.Arguments = args; a.WorkingDirectory = Path.GetDirectoryName(exe); Dir(svc, true).RegisterTaskDefinition(name, d, 6, "SYSTEM", null, 5);
        }
        /// <summary>ลบงานของ RunNow และโฟลเดอร์งานถ้าไม่มีงานอื่นของโปรแกรมนี้เหลือ</summary>
        public static void Forget(string name)
        {
            try { dynamic svc = Root(), f = Dir(svc, false); if (f == null) return; f.DeleteTask(name, 0); if ((int)f.GetTasks(1).Count == 0) svc.GetFolder("\\").DeleteFolder(Folder, 0); }
            catch (Exception e) when (e is COMException || e is IOException) { }
        }
        public static void Run(string n) => Dir(Root(), false)?.GetTask(n).Run(null);
        public static void Toggle(string n) { dynamic t = Dir(Root(), false)?.GetTask(n); if (t != null) t.Enabled = !(bool)t.Enabled; }
        public static void Delete(string n) => Dir(Root(), false)?.DeleteTask(n, 0);
        public static void DeleteAll()
        {
            dynamic svc = Root(), f = Dir(svc, false); if (f == null) return;
            var names = new List<string>(); foreach (dynamic k in f.GetTasks(1)) names.Add((string)k.Name);
            foreach (var n in names) f.DeleteTask(n, 0);
            svc.GetFolder("\\").DeleteFolder(Folder, 0);
        }
    }

    /// <summary>งานที่รันแบบไม่มีหน้าจอ (จาก Task Scheduler): ITToolbox.exe /job ชื่อ [ค่า]</summary>
    public static class Jobs
    {
        public static readonly (string id, string name, string hint, string def)[] All = {
            ("cleanup", "ล้างไฟล์ขยะ (เก่ากว่า n วัน)", "จำนวนวัน", "7"),
            ("eventlog", "รายงาน Event Log ย้อนหลัง n วัน", "จำนวนวัน", "1"),
            ("changes", "รายงานไฟล์ที่เปลี่ยนใน 24 ชม.", "โฟลเดอร์", @"C:\Users"),
            ("disk", "รายงานไฟล์/โฟลเดอร์ใหญ่", "โฟลเดอร์", @"C:\"),
            ("inventory", "รายงาน Inventory เครื่องนี้", "", ""),
            ("scan", "สแกนเครือข่าย", "ช่วง IP", "192.168.1.0/24"),
            ("ports", "ตรวจพอร์ตปลายทาง", "เครื่อง พอร์ต", "192.168.1.1 80,443"),
        };

        public static (string title, (string, DataTable)[] tables) Run(string id, string arg, Ctx x)
        {
            var me = new Target(); var job = All.FirstOrDefault(j => j.id == id); if (job.id == null) throw new UserError("ไม่รู้จักงาน: " + id);
            int Days() => int.TryParse(arg, out int d) && d >= 0 && d <= 3650 ? d : throw new UserError("จำนวนวันไม่ถูกต้อง: " + arg);
            switch (id)
            {
                case "cleanup":
                    var c = Util.Tab("รายการ", "ลบแล้ว (ไฟล์):i", "คืนพื้นที่ (MB):n", "ข้าม (ใช้งานอยู่):i"); int days = Days();
                    foreach (var i in Disk.Junk.Where(i => i.Default)) { var r = Disk.Clean(me.Root, i, days, true, x); c.Rows.Add(i.Name, r.files, Util.Mb(r.bytes), r.locked); Audit.Add("ล้างไฟล์ขยะ (ตั้งเวลา)", me, $"{i.Name} เก่ากว่า {days} วัน", Audit.Ok, $"{r.files:N0} ไฟล์ {Util.Size(r.bytes)}"); }
                    return (job.name, new[] { ("ผลการล้าง", c) });
                case "eventlog":
                    int h = Days() * 24; var ev = new[] { "System", "Application", "Security" }.SelectMany(l => EventReader.Read(me, l, null, h, true, x, out _)).ToList();
                    return (job.name, new[] { ("ผลวิเคราะห์", Logs.Analyze(ev)) });
                case "changes": var ch = Disk.Changes(arg, DateTime.Now.AddDays(-1), DateTime.Now, "", x); return (job.name + " " + arg, new[] { ("สรุปตามชนิด", ch.summary), ("ไฟล์", ch.files) });
                case "disk": var s = Disk.Scan(arg, x); return (job.name + " " + arg, new[] { ("โฟลเดอร์", Disk.Children(s, s.Root)), ("ไฟล์ใหญ่ที่สุด", Disk.TopFiles(s)) });
                case "inventory": return (job.name, Sys.Report(me, x));
                case "scan": return (job.name + " " + arg, new[] { ("เครื่องที่พบ", Net.Scan(Net.ParseRange(arg), false, me, x)) });
                default:
                    var p = arg.Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries); if (p.Length < 2) throw new UserError("ระบุเป็น: เครื่อง พอร์ต");
                    return (job.name, new[] { ("ผลทดสอบ", Net.TestPorts(Target.CleanHost(p[0]), Net.ParsePorts(p[1]), 3000, false, x)) });
            }
        }
        public static string ReportDir => Util.DataDir("Reports");
        public static string Save(string id, string title, (string, DataTable)[] tables)
        {
            var f = Path.Combine(ReportDir, $"{DateTime.Now:yyyyMMdd-HHmmss}-{id}.html"); Util.SaveHtml(f, title, tables); return f;
        }
    }
}
