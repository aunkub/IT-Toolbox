using System;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace ITToolbox
{
    /// <summary>บันทึกว่าใครทำอะไรกับเครื่องใด: ไฟล์ละเดือน ทุกบรรทัดมี hash ที่รวมบรรทัดก่อนหน้า จึงรู้เมื่อมีการแก้หรือลบกลางทาง
    /// (ผู้ดูแลของเครื่องยังลบทั้งไฟล์หรือสร้าง hash ใหม่ทั้งหมดได้ ถ้าต้องใช้เป็นหลักฐานให้ส่งสำเนาไปเก็บที่อื่น)</summary>
    public static class Audit
    {
        public const string Ok = "สำเร็จ", Fail = "ไม่สำเร็จ", Stop = "ยกเลิก";
        public static readonly (string name, int days)[] Keeps = { ("90 วัน", 90), ("1 ปี", 366), ("2 ปี", 731), ("ไม่ลบ", 0) };
        [ThreadStatic] internal static string TestDir; // การทดสอบโปรแกรมต้องไม่แตะบันทึกจริง
        public static string Dir => TestDir ?? Util.DataDir("Audit");
        static string KeepFile => Path.Combine(Dir, "keep.txt");
        static string[] Files() => Directory.GetFiles(Dir, "audit-??????.log").OrderBy(f => f, StringComparer.Ordinal).ToArray();
        static string Hash(string s) { using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(s))).Replace("-", ""); }
        static string Last(string f) => File.ReadLines(f).LastOrDefault(l => l != "")?.Split('\t').Last() ?? "";
        static string Clean(string s) { s = Regex.Replace((s ?? "").Trim(), @"[\t\r\n]+", " / "); return s.Length > 2000 ? s.Substring(0, 2000) + "…" : s; }

        /// <summary>หลายหน้าต่างและงานตั้งเวลาเขียนไฟล์เดียวกันได้ จึงให้เข้าทีละตัว</summary>
        static T Alone<T>(Func<T> f)
        {
            using (var m = new Mutex(false, @"Global\ITToolbox.Audit"))
            {
                try { if (!m.WaitOne(15000)) throw new UserError("ไฟล์บันทึกถูกใช้งานอยู่นานเกินไป"); } catch (AbandonedMutexException) { } // โปรแกรมก่อนหน้าปิดกลางคัน ได้สิทธิ์แล้ว
                try { return f(); } finally { m.ReleaseMutex(); }
            }
        }

        public static void Add(string what, Target to, string detail, string result, string info = "") => Alone(() =>
        {
            var all = Files(); var f = Path.Combine(Dir, $"audit-{DateTime.Now:yyyyMM}.log"); if (all.Length > 0 && string.CompareOrdinal(all.Last(), f) > 0) f = all.Last(); // นาฬิกาถูกตั้งถอยหลัง: เขียนต่อไฟล์ล่าสุด ลำดับจะได้ไม่ขาด
            var utf = new UTF8Encoding(false); if (!File.Exists(f)) { File.WriteAllText(f, "#\t" + (all.Length > 0 ? Last(all.Last()) : "") + "\n", utf); Prune(); }
            var line = string.Join("\t", new[] { DateTime.Now.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture), Environment.UserDomainName + "\\" + Environment.UserName, Environment.MachineName, to.Label, to.IsLocal ? "" : to.User, what, detail, result, info }.Select(Clean));
            // shortcut: อ่านไฟล์ของเดือนนี้ทุกครั้งเพื่อหา hash ล่าสุด, จำตำแหน่งท้ายไฟล์เมื่อเดือนหนึ่งเกินหลักแสนบรรทัด
            using (var s = new FileStream(f, FileMode.Open, FileAccess.ReadWrite, FileShare.Read)) { s.Seek(-1, SeekOrigin.End); bool cut = s.ReadByte() != '\n'; if (cut) s.WriteByte((byte)'\n'); }
            File.AppendAllText(f, line + "\t" + Hash(Last(f) + line) + "\n", utf); return 0;
        });

        public static int Keep
        {
            get => File.Exists(KeepFile) && int.TryParse(File.ReadAllText(KeepFile), out var d) ? d : 366;
            set => Alone(() => { File.WriteAllText(KeepFile, value.ToString()); Prune(); return 0; });
        }
        /// <summary>ลบทั้งไฟล์เมื่อทุกบรรทัดในเดือนนั้นเก่าเกินกำหนด</summary>
        static void Prune()
        {
            int keep = Keep; if (keep == 0) return;
            foreach (var f in Files()) if (DateTime.TryParseExact(Path.GetFileNameWithoutExtension(f).Substring(6), "yyyyMM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var m) && m.AddMonths(1) < DateTime.Now.AddDays(-keep)) File.Delete(f);
        }

        /// <summary>หัวข้อสำหรับเลือกดู; งานอื่นอยู่ใน "ทั้งหมด" เท่านั้น</summary>
        public static readonly string[] Topics = { "ทั้งหมด", "ติดตั้งและถอน", "อัปเดต", "ส่งไฟล์", "ลบและย้อนไฟล์", "งานตั้งเวลา" };
        public static string Topic(string what)
        {
            bool Is(params string[] s) => s.Any(i => what.StartsWith(i, StringComparison.Ordinal));
            return what.EndsWith("งานตั้งเวลา", StringComparison.Ordinal) ? Topics[5] : Is("ติดตั้ง", "ถอน", "ย้อนกลับโปรแกรม", "ลบสิ่งตกค้าง") ? Topics[1] : Is("อัปเดต", "ย้อนกลับ", "ย้อนไดรเวอร์", "ดาวน์โหลดอัปเดต", "ตั้งที่เก็บ", "นำไฟล์เข้าคลัง", "ลบออกจากคลัง") ? Topics[2] : Is("ส่งไฟล์") ? Topics[3] : Is("ลบ", "ล้าง", "ย้อนไฟล์") ? Topics[4] : "";
        }

        /// <summary>เงื่อนไขกรองตาราง ตั้งแต่ต้นวัน a ถึงสิ้นวัน b</summary>
        public static string Between(DateTime a, DateTime b) { string F(DateTime d) => d.ToString("MM'/'dd'/'yyyy", CultureInfo.InvariantCulture); return $"[เมื่อ] >= #{F(a.Date)}# AND [เมื่อ] < #{F(b.Date.AddDays(1))}#"; }

        /// <summary>อ่านทั้งหมด ใหม่ไปเก่า; bad = จุดที่ลำดับขาด (ว่าง = ไม่พบการแก้ไข)</summary>
        public static (DataTable table, string bad) Read(Ctx x) => Alone(() =>
        {
            var t = Util.Tab("เมื่อ:d", "ผู้ใช้", "จากเครื่อง", "ไปเครื่อง", "บัญชีที่ใช้", "ทำอะไร", "ผล", "รายละเอียด", "รายละเอียดผล", "_topic"); string prev = null, bad = ""; int broken = 0;
            foreach (var f in Files())
            {
                x.Check(); int n = 0;
                foreach (var l in File.ReadLines(f))
                {
                    n++; var c = l.Split('\t'); bool ok;
                    if (n == 1) { ok = c.Length == 2 && c[0] == "#" && (prev == null || c[1] == prev); prev = c.Last(); }
                    else
                    {
                        ok = c.Length == 10 && c[9] == Hash(prev + l.Substring(0, l.Length - c[9].Length - 1)); prev = c.Last();
                        if (c.Length == 10) t.Rows.Add(DateTimeOffset.TryParse(c[0], CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? (object)d.LocalDateTime : DBNull.Value, c[1], c[2], c[3], c[4], c[5], c[7], c[6], c[8], Topic(c[5]));
                    }
                    if (!ok && broken++ == 0) bad = $"{Path.GetFileName(f)} บรรทัด {n}";
                }
            }
            t.DefaultView.Sort = "[เมื่อ] DESC"; return (t, broken == 0 ? "" : $"{broken} จุด เริ่มที่ {bad}");
        });
    }
}
