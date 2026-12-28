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
    public class Order { public string Kind = "", File = "", Args = "", Code = "", Key = "", Version = "", Undo = ""; public List<string> Ids = new List<string>(); }
    public class Change { public string Key = "", Name = "", From = "", To = ""; public bool Quiet; }
    public class Outcome { public string Error = "", Text = ""; public bool Removed; public List<Change> Changes = new List<Change>(); public List<Upd> Updates = new List<Upd>(); public List<string[]> Rows = new List<string[]>(); }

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
            if ((new Reg(t).Dword(@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full", "Release") ?? 0) < 461808) throw new UserError($"{t.Host} ต้องมี .NET Framework 4.7.2 ขึ้นไป (Windows 10 รุ่น 1803 และ Server 2019 ขึ้นไปมีมาให้แล้ว)");
        }

        public static Outcome Do(Target t, Order o, Parcel files, Ctx x, Action<long> sent = null)
        {
            Ready(t); t.ConnectShare(); string id = Guid.NewGuid().ToString("N"), at = $@"{Home}\Deploy\{id}", dir = $@"{t.Root}\{at}", local = $@"{(t.IsLocal ? t.Root : "C:")}\{at}"; bool begun = false, install = o.Kind == "install";
            try
            {
                Util.Lock($@"{t.Root}\{Home}"); var deploy = Path.GetDirectoryName(dir);
                if (Directory.Exists(deploy)) foreach (var old in Directory.GetDirectories(deploy)) if (Directory.GetLastWriteTimeUtc(old) < DateTime.UtcNow.AddDays(-2)) try { Directory.Delete(old, true); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { } // ค้างจากรอบที่ปิดโปรแกรมก่อนจบ
                x.Say("ส่งไฟล์ไป " + t.Label); Self.Value.Put(t, local, x); files?.Put(t, local, x, sent); Save(Orders, dir + @"\order.xml", o); x.Check();
                Wmi.Start(t, $"\"{local}\\ITToolbox.exe\" /start {id}"); begun = true; return Wait(t, dir, id, install, x);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { throw new UserError($"ใช้แชร์ไฟล์ของ {t.Label} ไม่ได้: {e.Message.Trim()}"); }
            finally { if (!begun || File.Exists(dir + @"\result.xml")) for (int i = 0; i < 20 && Directory.Exists(dir); i++) try { Directory.Delete(dir, true); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Thread.Sleep(500); } } // exe ยังปิดไม่เสร็จ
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
            if (!Regex.IsMatch(id, "^[0-9a-f]{32}$") || !Path.GetFileName(Dir).Equals(id, StringComparison.OrdinalIgnoreCase)) return 2; Outcome r = null; var name = "deploy-" + id;
            try { if (cmd == "/start") { Sched.RunNow(name, typeof(Remote).Assembly.Location, "/work " + id); return 0; } r = Work(Load<Order>(Orders, Dir + @"\order.xml")); }
            catch (OperationCanceledException) { r = new Outcome { Error = "ยกเลิก" }; } catch (Exception e) { r = new Outcome { Error = e is UserError ? e.Message : $"{e.Message} ({e.GetType().Name})" }; }
            Save(Outcomes, Dir + @"\result.xml", r); Sched.Forget(name); return 0;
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
                    case "find": var f = Updates.Find(new Target(), x); return new Outcome { Updates = f.list, Text = f.note };
                    case "update": return new Outcome { Rows = Flat(Updates.InstallIds(o.Ids, x)) };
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
