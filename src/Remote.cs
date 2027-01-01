using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;
using System.Threading;

namespace ITToolbox
{
    /// <summary>สิ่งที่สั่งให้เครื่องปลายทางทำ; install: ถอน Key (ถ้ามี) แล้วติดตั้ง File (ถ้ามี)</summary>
    public class Order { public string Kind = "", File = "", Args = "", Code = "", Key = "", Version = "", Undo = ""; public List<string> Ids = new List<string>(); public DateTime From, Until, Sent; public bool Reboot; } // เวลาเป็น UTC ใช้เฉพาะงานที่ตั้งเวลา
    public class Change { public string Key = "", Name = "", From = "", To = ""; public bool Quiet; }
    public class Outcome { public string Error = "", Text = ""; public bool Removed, Boot; public DateTime At; public List<Change> Changes = new List<Change>(); public List<Upd> Updates = new List<Upd>(); public List<string[]> Rows = new List<string[]>(); }

    /// <summary>ให้ Windows เครื่องอื่นทำงานแทน: ส่งโปรแกรมนี้ไปไว้ในโฟลเดอร์ที่เฉพาะผู้ดูแลเขียนได้ แล้วรันเป็นงานของ SYSTEM ที่เครื่องนั้น
    /// งานจึงจบได้แม้เครือข่ายขาด และใช้ Windows Update ได้ ซึ่งสั่งข้ามเครื่องโดยตรงไม่ได้</summary>
    public static class Remote
    {
        const string Home = @"ProgramData\ITToolbox"; static readonly Lazy<Parcel> Self = new Lazy<Parcel>(() => Parcel.Read(typeof(Remote).Assembly.Location, new Ctx()));
        static readonly DataContractSerializer Orders = new DataContractSerializer(typeof(Order)), Outcomes = new DataContractSerializer(typeof(Outcome));
        static void Save(DataContractSerializer s, string f, object o) { using (var w = File.Create(f + ".new")) s.WriteObject(w, o); File.Move(f + ".new", f); }
        static T Load<T>(DataContractSerializer s, string f) { using (var r = File.OpenRead(f)) return (T)s.ReadObject(r); }

        /// <summary>ตรวจก่อนส่งอะไรไป: ต่อได้ทั้ง WMI และแชร์ไฟล์ และมี .NET ที่โปรแกรมนี้ใช้</summary>
        public static void Ready(Target t)
        {
            Groups.Reach(t, 135); Groups.Reach(t, 445); if (t.IsLocal) return;
            if ((new Reg(t).Dword(@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full", "Release") ?? 0) < 461808) throw new Unsupported($"{t.Host} ต้องมี .NET Framework 4.7.2 ขึ้นไป (Windows 10 รุ่น 1803 และ Server 2019 ขึ้นไปมีมาให้แล้ว)\nฟังก์ชันที่ไม่ต้องรันโปรแกรมที่เครื่องนั้นยังใช้ได้ เช่น ตรวจสถานะ, Inventory, วิเคราะห์ Log และส่งไฟล์");
            Open(t);
        }
        /// <summary>Directory.Exists ตอบ false ทั้งเมื่อไม่มีจริงและเมื่อเข้าไม่ได้ จึงต้องแยกให้ออกก่อนสรุปว่างานหายไป</summary>
        static void Open(Target t)
        {
            t.ConnectShare(); if (Directory.Exists(t.Root)) return; int e = 0; try { File.GetAttributes(t.Root); return; } catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { e = x.HResult & 0xFFFF; }
            string say = $"เข้าแชร์ {t.Root} ไม่ได้: {new System.ComponentModel.Win32Exception(e).Message.Trim()} (รหัส {e})\n"; if (Offline.Is(e)) throw new Offline(say + "ถ้าเครื่องเพิ่งเปิด ให้รอ 2 ถึง 3 นาทีแล้วลองใหม่ ถ้ายังไม่ได้ ตรวจว่าเครื่องนั้นเปิดแชร์ C$ ไว้");
            throw new UserError(say + "ต้องใช้บัญชีผู้ดูแลของเครื่องนั้น: ใส่บัญชีและรหัสผ่านให้ชัดเจน ถ้าเครื่องเพิ่งเปิด ให้รอ 2 ถึง 3 นาทีแล้วลองใหม่");
        }
        static bool There(string dir) { try { File.GetAttributes(dir); return true; } catch (Exception e) when (e is FileNotFoundException || e is DirectoryNotFoundException) { return false; } }

        static (string dir, string local) At(Target t, string part, string id) => ($@"{t.Root}\{Home}\{part}\{id}", $@"{(t.IsLocal ? t.Root : "C:")}\{Home}\{part}\{id}");
        /// <summary>ส่งโปรแกรมนี้และไฟล์งานไปไว้ในโฟลเดอร์ที่ล็อกสิทธิ์ และลบโฟลเดอร์ที่ค้างเกิน days วัน</summary>
        static void Place(Target t, string dir, string local, int days, Parcel files, Ctx x, Action<long> sent = null)
        {
            Util.Lock($@"{t.Root}\{Home}"); var part = Path.GetDirectoryName(dir);
            if (Directory.Exists(part)) foreach (var old in Directory.GetDirectories(part)) if (Directory.GetLastWriteTimeUtc(old) < DateTime.UtcNow.AddDays(-days)) try { Directory.Delete(old, true); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
            x.Say("ส่งไฟล์ไป " + t.Label); Self.Value.Put(t, local, x); files?.Put(t, local, x, sent);
        }
        static void Clear(string dir) { for (int i = 0; i < 20 && Directory.Exists(dir); i++) try { Directory.Delete(dir, true); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Thread.Sleep(500); } } // exe ยังปิดไม่เสร็จ
        static UserError Share(Target t, Exception e) => new UserError($"ใช้แชร์ไฟล์ของ {t.Label} ไม่ได้: {e.Message.Trim()}");

        // ---------- ตั้งเวลา ----------
        /// <summary>ส่งไฟล์ไปเตรียมไว้ แล้วให้เครื่องนั้นสร้างงานของ SYSTEM เอง จึงไม่ต้องเก็บรหัสผ่าน; ไม่สำเร็จ = ไม่เหลืออะไรค้าง</summary>
        public static void Plan(Target t, string id, Order o, Parcel files, Ctx x)
        {
            Ready(t); var (dir, local) = At(t, "Planned", id); bool ok = false;
            try { Place(t, dir, local, 120, files, x); o.Sent = DateTime.UtcNow; Save(Orders, dir + @"\order.xml", o); x.Check(); Ok(Tell(t, dir, local, id, "/plan", "ready.xml")); ok = true; }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { throw Share(t, e); }
            finally { if (!ok) try { if (Directory.Exists(dir)) File.WriteAllText(dir + @"\cancel", ""); Clear(dir); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { } }
        }
        /// <summary>ให้ปลายทางทำคำสั่งสั้น ๆ แล้วตอบเป็นไฟล์</summary>
        static Outcome Tell(Target t, string dir, string local, string id, string cmd, string answer)
        {
            Wmi.Start(t, $"\"{local}\\ITToolbox.exe\" {cmd} {id}"); for (int i = 0; i < 120; i++) { Thread.Sleep(500); if (Directory.GetFiles(dir, answer).Length > 0) return Load<Outcome>(Outcomes, dir + "\\" + answer); }
            throw new UserError($"{t.Label} ไม่ตอบใน 60 วินาที");
        }
        /// <summary>state: wait, begun, done หรือว่างเมื่อไม่มีงานนี้แล้ว; จดผลแล้วจึงเรียก Tidy</summary>
        public static (string state, Outcome r) Planned(Target t, string id)
        {
            Open(t); var (dir, _) = At(t, "Planned", id);
            try
            {
                if (!There(dir)) return ("", null); if (File.Exists(dir + @"\result.xml")) return ("done", Load<Outcome>(Outcomes, dir + @"\result.xml"));
                return (File.Exists(dir + @"\begun") ? "begun" : "wait", null);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { throw Share(t, e); }
        }
        public static void Tidy(Target t, string id) => Clear(At(t, "Planned", id).dir);
        public static void Unplan(Target t, string id, Ctx x)
        {
            Open(t); var (dir, local) = At(t, "Planned", id);
            try
            {
                if (!There(dir)) return; File.WriteAllText(dir + @"\cancel", ""); Thread.Sleep(1000); if (File.Exists(dir + @"\begun")) { File.Delete(dir + @"\cancel"); throw new UserError("งานนี้เริ่มทำไปแล้ว ยกเลิกไม่ได้ กดตรวจสอบผลเพื่อดูผล"); } // cancel ที่ค้างจะทำให้งานที่หยุดกลางคันไม่รายงานผล
                Ok(Tell(t, dir, local, id, "/forget", "gone.xml")); Clear(dir);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { throw Share(t, e); }
        }

        public static Outcome Do(Target t, Order o, Parcel files, Ctx x, Action<long> sent = null)
        {
            Ready(t); string id = Guid.NewGuid().ToString("N"); var (dir, local) = At(t, "Deploy", id); bool begun = false, install = o.Kind == "install" || o.Kind == "store";
            try
            {
                Place(t, dir, local, 2, files, x, sent); Save(Orders, dir + @"\order.xml", o); x.Check();
                Wmi.Start(t, $"\"{local}\\ITToolbox.exe\" /start {id}"); begun = true; return Wait(t, dir, id, install, x);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { throw Share(t, e); }
            finally { if (!begun || File.Exists(dir + @"\result.xml")) Clear(dir); }
        }
        /// <summary>การติดตั้งที่เริ่มแล้วหยุดกลางทางไม่ได้ จึงรอจนจบแม้กดยกเลิก; งานอื่นบอกให้หยุดแล้วเลิกรอ</summary>
        static Outcome Wait(Target t, string dir, string id, bool install, Ctx x)
        {
            var good = DateTime.Now; int gone = 0;
            for (int n = 1; ; n++)
            {
                if (x.Ct.IsCancellationRequested && !install) { try { File.WriteAllText(dir + @"\stop", ""); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { } x.Check(); }
                Thread.Sleep(1000);
                try
                {
                    if (Directory.GetFiles(dir, "result.xml").Length > 0) { var r = Load<Outcome>(Outcomes, dir + @"\result.xml"); return r; }
                    if (File.Exists(dir + @"\say.txt")) using (var s = new StreamReader(new FileStream(dir + @"\say.txt", FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))) x.Say($"{t.Label}: {s.ReadToEnd()}{(x.Ct.IsCancellationRequested ? " · ยกเลิกแล้ว รอเครื่องที่เริ่มไปแล้วให้จบ" : "")}");
                    if (n % 10 == 0) { gone = Wmi.Q(t, "SELECT CommandLine FROM Win32_Process WHERE Name='ITToolbox.exe'").Any(p => Wmi.S(p, "CommandLine").Contains(id)) ? 0 : gone + 1; if (gone == 3) throw new InvalidOperationException(); }
                    good = DateTime.Now;
                }
                catch (InvalidOperationException) { throw new UserError($"งานที่ {t.Label} หยุดไปก่อนจบ เครื่องอาจรีสตาร์ต ดูผลจริงได้จากรายการโปรแกรมของเครื่องนั้น"); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is UserError) { if (DateTime.Now - good > TimeSpan.FromMinutes(10)) throw new UserError($"การเชื่อมต่อกับ {t.Label} ขาดเกิน 10 นาที งานที่เครื่องนั้นอาจยังทำอยู่ ดูผลได้จากรายการโปรแกรมของเครื่องนั้น\n{e.Message}"); x.Say($"{t.Label}: การเชื่อมต่อขาด กำลังต่อใหม่"); }
            }
        }

        // ---------- ส่วนที่รันที่เครื่องปลายทาง ----------
        static string Dir => Path.GetDirectoryName(typeof(Remote).Assembly.Location);
        /// <summary>/start สร้างงานของ SYSTEM แล้วจบ, /work คืองานนั้น; ผลทุกแบบ (รวมข้อผิดพลาด) กลับไปทาง result.xml</summary>
        public static int Main(string cmd, string id)
        {
            if (cmd != "/start" && cmd != "/work") return Regex.IsMatch(id, "^[0-9a-f]{32}$") && Path.GetFileName(Dir).Equals(id, StringComparison.OrdinalIgnoreCase) ? Scheduled(cmd, id) : 2;
            if (!Regex.IsMatch(id, "^[0-9a-f]{32}$") || !Path.GetFileName(Dir).Equals(id, StringComparison.OrdinalIgnoreCase)) return 2; Outcome r = null; var name = "deploy-" + id;
            try { if (cmd == "/start") { Sched.RunNow(name, typeof(Remote).Assembly.Location, "/work " + id); return 0; } r = Work(Load<Order>(Orders, Dir + @"\order.xml")); }
            catch (OperationCanceledException) { r = new Outcome { Error = "ยกเลิก" }; } catch (Exception e) { r = new Outcome { Error = e is UserError ? e.Message : $"{e.Message} ({e.GetType().Name})" }; }
            Save(Outcomes, Dir + @"\result.xml", r); Sched.Forget(name); return 0;
        }
        /// <summary>/plan สร้างงานตามเวลา, /forget ลบงาน, /window คืองานนั้น: เริ่มเฉพาะในช่วงเวลา และเริ่มครั้งเดียว</summary>
        static int Scheduled(string cmd, string id)
        {
            string name = "later-" + id; string F(string f) => Dir + "\\" + f; Order o = null; var r = new Outcome();
            try
            {
                if (cmd == "/forget") { Sched.Forget(name); Save(Outcomes, F("gone.xml"), r); return 0; }
                o = Load<Order>(Orders, F("order.xml"));
                if (cmd == "/plan") { var off = Math.Abs((DateTime.UtcNow - o.Sent).TotalMinutes); if (off > 5) throw new UserError($"นาฬิกาของเครื่องนั้นต่างจากเครื่องนี้ {off:N0} นาที งานจะเริ่มผิดเวลา ตั้งนาฬิกาให้ตรงก่อน"); Sched.Within(name, typeof(Remote).Assembly.Location, "/window " + id, o.From, o.Until); }
            }
            catch (Exception e) when (cmd == "/plan") { r.Error = e is UserError ? e.Message : $"{e.Message} ({e.GetType().Name})"; }
            if (cmd == "/plan") { Save(Outcomes, F("ready.xml"), r); return 0; }
            if (File.Exists(F("result.xml"))) { Sched.Forget(name); return 0; }
            if (File.Exists(F("cancel")) || !When.Open(o.From, o.Until, DateTime.UtcNow)) return 0;
            if (File.Exists(F("begun"))) r.Error = "งานหยุดกลางคัน เครื่องอาจดับหรือรีสตาร์ตระหว่างทำ ตรวจที่เครื่องนั้นแล้วตั้งเวลาใหม่";
            else { File.WriteAllText(F("begun"), ""); try { r = Work(o); } catch (Exception e) { r = new Outcome { Error = e is UserError ? e.Message : $"{e.Message} ({e.GetType().Name})" }; } }
            bool boot = r.Boot && o.Reboot && r.Error == "", now = boot && When.Open(o.From, o.Until, DateTime.UtcNow); if (boot) r.Text = now ? "รีสตาร์ตเครื่องให้แล้ว" : "ยังไม่ได้รีสตาร์ต เพราะทำเสร็จหลังช่วงเวลาที่กำหนด ต้องรีสตาร์ตเอง";
            r.At = DateTime.UtcNow; Save(Outcomes, F("result.xml"), r); Sched.Forget(name); if (now) Process.Start("shutdown.exe", "/r /t 60 /d p:4:1 /c \"IT Toolbox\""); return 0;
        }
        static Outcome Work(Order o)
        {
            var stop = new CancellationTokenSource(); var last = DateTime.MinValue; var gate = new object(); void Say(string s) { lock (gate) { if (DateTime.Now - last < TimeSpan.FromMilliseconds(700)) return; last = DateTime.Now; try { File.WriteAllText(Dir + @"\say.txt", s); } catch (IOException) { } } } // อีกฝั่งกำลังอ่าน
            using (new Timer(_ => { if (File.Exists(Dir + @"\stop")) stop.Cancel(); }, null, 1000, 1000))
            {
                var x = new Ctx { Ct = stop.Token, Say = Say };
                switch (o.Kind)
                {
                    case "install": return Installer.Work(o, Dir, x);
                    case "store": return Store.Work(o, Dir, x);
                    case "find": var f = Updates.Find(new Target(), x); return new Outcome { Updates = f.list, Text = f.note };
                    case "update": return new Outcome { Rows = Flat(Updates.InstallIds(o.Ids, x)), Boot = Updates.BootNeeded() };
                    case "history": return new Outcome { Rows = Flat(Updates.History(new Target(), x)) };
                    case "undo": return new Outcome { Text = Updates.Undo(new Target(), o.Undo, x) };
                    default: throw new UserError("ไม่รู้จักคำสั่ง " + o.Kind);
                }
            }
        }
        static List<string[]> Flat(DataTable t) => t.Rows.Cast<DataRow>().Select(r => r.ItemArray.Select(v => v is DateTime d ? d.ToString("o") : v.ToString()).ToArray()).ToList();
        /// <summary>เติมแถวที่ได้จากเครื่องอื่นลงตารางที่มีคอลัมน์เดียวกัน</summary>
        public static DataTable Fill(DataTable t, List<string[]> rows) { foreach (var r in rows) t.Rows.Add(r.Select((v, i) => t.Columns[i].DataType == typeof(DateTime) ? DateTime.TryParse(v, null, System.Globalization.DateTimeStyles.RoundtripKind, out var d) ? (object)d : DBNull.Value : v).ToArray()); return t; }
        public static Outcome Ok(Outcome r) => r.Error == "" ? r : throw new UserError(r.Error);
    }
}
