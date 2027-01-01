using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security;
using System.Text.RegularExpressions;

namespace ITToolbox
{
    public class Ev { public string Log, Source, Level; public int Id; public DateTime Time; public Func<string> Message; }
    public class Advice { public string Meaning, Fix, Url; public bool Known; }

    /// <summary>อ่าน Windows Event Log ผ่าน API ของระบบ</summary>
    public static class EventReader
    {
        [ThreadStatic] internal static Func<bool> TestBad; // จำลอง event ที่อ่านไม่ได้
        public static List<Ev> Read(Target t, string log, string evtxFile, int hours, bool warnings, Ctx x, out bool capped)
        {
            string time = evtxFile != null && hours <= 0 ? "" : $" and TimeCreated[timediff(@SystemTime) <= {hours * 3600000L}]";
            // Security log ไม่ใช้ Level: ดู Audit Failure (keyword 0x10000000000000) และเหตุการณ์สำคัญที่เป็น success
            string cond = log == "Security" && evtxFile == null ? "(band(Keywords,4503599627370496) or EventID=1102 or EventID=4740)" : warnings ? "(Level=1 or Level=2 or Level=3)" : "(Level=1 or Level=2)";
            var q = new EventLogQuery(evtxFile ?? log, evtxFile != null ? PathType.FilePath : PathType.LogName, $"*[System[{cond}{time}]]") { ReverseDirection = true };
            var list = new List<Ev>(); capped = false;
            try
            {
                if (evtxFile == null && !t.IsLocal)
                {
                    var pw = new SecureString(); foreach (var c in t.Pass) pw.AppendChar(c);
                    var u = t.User.Split(new[] { '\\' }, 2);
                    q.Session = t.User == "" ? new EventLogSession(t.Host) : new EventLogSession(t.Host, u.Length == 2 ? u[0] : null, u[u.Length - 1], pw, SessionAuthentication.Default);
                }
                int bad = 0;
                bool More()
                {
                    using (var r = new EventLogReader(q))
                    for (EventRecord e; (e = r.ReadEvent()) != null;)
                    {
                        x.Check();
                        if (list.Count >= Logs.MaxEvents) return true;
                        var rec = e; Ev Take() => new Ev { Log = rec.LogName ?? log, Source = rec.ProviderName ?? "", Id = rec.Id, Level = Logs.Levels[Math.Min((int)(rec.Level ?? 0), 5)], Time = rec.TimeCreated ?? DateTime.MinValue, Message = () => Describe(rec) };
                        // .NET อ่านหัวของ event จากเครื่องอื่นไม่สำเร็จเป็นบางครั้ง ("We do not have 18 variants"): ลองซ้ำ แล้วข้ามเฉพาะรายการนั้นและบอกจำนวน ไม่ทิ้งทั้ง log
                        Ev got = null; for (int n = 0; n < 3 && got == null; n++) try { if (TestBad?.Invoke() == true) throw new InvalidOperationException(); got = Take(); } catch (InvalidOperationException) { }
                        if (got == null) { bad++; continue; }
                        list.Add(got);
                        if (list.Count % 500 == 0) x.Say($"อ่าน {log} แล้ว {list.Count:N0} รายการ");
                    }
                    return false;
                }
                capped = evtxFile != null ? More() : Wmi.Watch(t, More);
                if (bad > 0) list.Add(new Ev { Log = log, Source = "IT Toolbox", Level = Logs.Levels[3], Time = DateTime.Now, Message = () => $"อ่านไม่ได้ {bad:N0} รายการ ผลนี้จึงไม่ครบ ลองวิเคราะห์อีกครั้ง หรือเปิด Event Viewer ที่เครื่องนั้น" });
            }
            catch (EventLogNotFoundException) { throw new UserError($"ไม่พบ log ชื่อ \"{log}\" บน {t.Label}"); }
            catch (UnauthorizedAccessException) { throw new UserError($"ไม่มีสิทธิ์อ่าน log \"{log}\" ของ {t.Label}"); }
            catch (EventLogException e) { throw new UserError($"อ่าน log ของ {t.Label} ไม่ได้: {e.Message}" + (e.Message == new System.ComponentModel.Win32Exception(1722).Message ? "\n" + Wmi.HowToOpen : "")); }
            return list;
        }
        static string Describe(EventRecord e)
        {
            string s = null;
            try { s = e.FormatDescription(); } catch (EventLogException) { }
            return string.IsNullOrWhiteSpace(s) ? "ข้อมูลใน event: " + string.Join(" | ", e.Properties.Select(p => p.Value is byte[] b ? BitConverter.ToString(b, 0, Math.Min(b.Length, 32)) : p.Value?.ToString())) : s.Trim();
        }
    }

    public static class Logs
    {
        public const int MaxEvents = 20000;

        static readonly List<(string src, HashSet<int> ids, Advice a)> Kb = LoadKb();
        static List<(string, HashSet<int>, Advice)> LoadKb()
        {
            using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("EventKb.txt")))
                return r.ReadToEnd().Split('\n').Select(l => l.Trim()).Where(l => l != "" && l[0] != '#').Select(l => l.Split('|')).Select(p =>
                    (p[0], p[1] == "*" ? null : new HashSet<int>(p[1].Split(',').Select(int.Parse)), new Advice { Meaning = p[2], Fix = p[3], Url = p[4], Known = true })).ToList();
        }
        public static int KbCount => Kb.Count;

        /// <summary>ต้องตรงทั้ง Source และ Event ID เพราะเลข ID เดียวกันของคนละ Source มีความหมายต่างกัน</summary>
        public static Advice Lookup(string source, int id)
        {
            foreach (var (src, ids, a) in Kb)
                if (source.IndexOf(src, StringComparison.OrdinalIgnoreCase) >= 0 && (ids == null || ids.Contains(id))) return a;
            return new Advice
            {
                Meaning = "ยังไม่มีในฐานความรู้ของโปรแกรม โปรดอ่านข้อความ event จริง", Fix = "กดเปิดเอกสารอ้างอิงเพื่อค้น Source + Event ID นี้ใน Microsoft Learn",
                Url = "https://learn.microsoft.com/en-us/search/?terms=" + Uri.EscapeDataString($"{source} event ID {id}")
            };
        }

        public static readonly string[] Levels = { "ตรวจสอบ", "วิกฤต", "ข้อผิดพลาด", "คำเตือน", "ข้อมูล", "ละเอียด" };

        /// <summary>รวมเหตุการณ์ซ้ำ (Source + ID + ระดับ) แล้วใส่ความหมายและแนวทางแก้</summary>
        public static DataTable Analyze(IEnumerable<Ev> events)
        {
            var t = Util.Tab("ระดับ", "จำนวน:i", "Source", "Event ID:i", "ความหมาย", "แนวทางแก้ไข", "ครั้งล่าสุด:d", "ครั้งแรก:d", "ข้อความล่าสุด", "Log", "เอกสารอ้างอิง", "_rank:i");
            foreach (var g in events.GroupBy(e => (e.Log, e.Source, e.Id, e.Level)))
            {
                var last = g.OrderByDescending(e => e.Time).First(); var a = Lookup(g.Key.Source, g.Key.Id); var msg = last.Message() ?? ""; var line = msg.Split('\r', '\n').FirstOrDefault(l => l.Trim() != "")?.Trim() ?? "";
                t.Rows.Add(g.Key.Level, g.Count(), g.Key.Source.Replace("Microsoft-Windows-", ""), g.Key.Id, a.Known || line == "" ? a.Meaning : line.Length > 200 ? line.Substring(0, 200) + "…" : line, a.Fix, last.Time, g.Min(e => e.Time), msg, g.Key.Log, a.Url, g.Key.Level == Levels[0] ? 2 : Array.IndexOf(Levels, g.Key.Level));
            }
            t.DefaultView.Sort = "_rank ASC, [จำนวน] DESC";
            return t;
        }

        /// <summary>ค้นบรรทัดผิดปกติในไฟล์ข้อความ (.log/.txt)</summary>
        public static DataTable TextLog(string path, Ctx x)
        {
            var t = Util.Tab("ระดับ", "บรรทัด:i", "ข้อความ");
            var rx = new Regex(@"\b(?:(fatal|critical|panic)|(error|fail(?:ed|ure)?|exception|denied)|(warn(?:ing)?|timed? ?out))\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
            long n = 0;
            using (var r = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)))
                for (string l; (l = r.ReadLine()) != null && t.Rows.Count < MaxEvents;)
                {
                    if (++n % 20000 == 0) { x.Check(); x.Say($"อ่าน {n:N0} บรรทัด"); }
                    var m = rx.Match(l);
                    if (m.Success) t.Rows.Add(Levels[m.Groups[1].Success ? 1 : m.Groups[2].Success ? 2 : 3], n, l.Length > 2000 ? l.Substring(0, 2000) : l);
                }
            return t;
        }
    }
}
