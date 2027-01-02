using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace ITToolbox
{
    /// <summary>ไฟล์ .msu หนึ่งไฟล์ในคลัง; Pack/Version = ชื่อและเวอร์ชันที่ Windows ใช้จำอัปเดตนี้ (ว่าง = อ่านจากไฟล์ไม่ได้)</summary>
    public class Msu { public string Name = "", Sha = "", Pack = "", Version = ""; public long Size; }

    /// <summary>อัปเดตหนึ่งรายการ: ผลค้นหาจาก Microsoft และรายการในคลังใช้แบบเดียวกัน; Rev = เลขหลังจุดของ build เช่น 17763.9625 คือ 9625 (0 = ไม่รู้)</summary>
    public class Stock
    {
        public string Id = "", Title = "", Win = "", Arch = "", Kb = "", Kind = "", Month = ""; public int Rev; public long Bytes; public DateTime Date, Added; public List<Msu> Files = new List<Msu>(); [IgnoreDataMember] public string Dir = "";
        public string Label => Kb + (Rev > 0 ? $" ({Store.Build(Win)}.{Rev})" : "") + (Kind == Store.Net ? " .NET" : Kind == Store.Jump ? $" (เปลี่ยนเป็น {Win})" : "");
    }

    /// <summary>คลังอัปเดต: เครื่องที่ออกอินเทอร์เน็ตได้ดึงไฟล์จาก Microsoft มาเก็บที่เดียว แล้วส่งให้เครื่องที่ออกไม่ได้เฉพาะตัวที่ขาด</summary>
    public static class Store
    {
        public const string Os = "อัปเดตรายเดือน", Net = ".NET Framework", Stack = "Servicing Stack", Jump = "เปลี่ยนรุ่น Windows";
        /// <summary>words = ข้อความในชื่อของ Microsoft; รุ่นใหม่ต้องเติมที่นี่</summary>
        static readonly (string name, string words, int build, bool server)[] Known = {
            ("Windows Server 2025", "Microsoft server operating system version 24H2", 26100, true), ("Windows Server 2022", "Microsoft server operating system version 21H2", 20348, true),
            ("Windows Server 2019", "Windows Server 2019", 17763, true), ("Windows Server 2016", "Windows Server 2016", 14393, true),
            ("Windows 11 26H2", "Windows 11 version 26H2", 26300, false), ("Windows 11 25H2", "Windows 11 version 25H2", 26200, false), ("Windows 11 24H2", "Windows 11 version 24H2", 26100, false), ("Windows 11 23H2", "Windows 11 version 23H2", 22631, false),
            ("Windows 10 22H2", "Windows 10 version 22H2", 19045, false), ("Windows 10 21H2", "Windows 10 version 21H2", 19044, false), ("Windows 10 1809", "Windows 10 version 1809", 17763, false) };
        /// <summary>ไฟล์เล็กที่เปลี่ยน Windows เป็นรุ่นใหม่ (enablement package) ต้องไม่ลงปนกับรายเดือน; rev = เลขหลังจุดของ build ที่ Microsoft กำหนดว่าต้องมีก่อน (0 = คลังไม่ติดตั้งให้)</summary>
        static readonly (string kb, string win, int rev)[] Jumps = { ("KB5121794", "Windows 11 26H2", 9546), ("KB5054156", "Windows 11 25H2", 0), ("KB5027397", "Windows 11 23H2", 0), ("KB5015684", "Windows 10 22H2", 0) }; // รุ่นใหม่ต้องเติมที่นี่จึงจะใช้เปลี่ยนรุ่นได้ ระหว่างนั้น Single กันไม่ให้นำเข้าเป็นรายเดือน
        /// <summary>รายเดือนชื่อ Package_for_RollupFix เสมอ ชื่อตามเลข KB คืออัปเดตเดี่ยว เช่น ไฟล์เปลี่ยนรุ่น</summary>
        internal static bool Single(string pack) => Regex.IsMatch(pack, @"^Package_for_KB\d");
        static (string kb, string win, int rev) Jumper(IEnumerable<string> names) => Jumps.FirstOrDefault(j => names.Any(n => Has(n, j.kb + "-")));
        /// <summary>build ที่เครื่องต้องมีก่อนเปลี่ยนรุ่นด้วยรายการนี้; 0 = ใช้เปลี่ยนรุ่นไม่ได้ (รุ่น 1.6.0 อาจเก็บรวมกับไฟล์อื่น)</summary>
        static int From(Stock s) => s.Kind == Jump && s.Files.Count == 1 ? Jumper(s.Files.Select(f => f.Name)).rev : 0;
        public static readonly string[] Wins = Known.Select(k => k.name).ToArray();
        public static int Build(string win) => Known.FirstOrDefault(k => k.name == win).build;
        public static string WinOf(int build, bool server) => Known.FirstOrDefault(k => k.build == build && k.server == server).name ?? "";

        // ---------- ที่เก็บ ----------
        [ThreadStatic] internal static string TestFile; static string Config => TestFile ?? Path.Combine(Util.DataDir("Store"), "store.txt");
        static string Setting(int i) { var l = File.Exists(Config) ? File.ReadAllLines(Config) : new string[0]; return l.Length > i ? l[i] : ""; }
        static void Set(int i, string v) { var l = Enumerable.Range(0, 3).Select(Setting).ToArray(); l[i] = v; File.WriteAllLines(Config, l, Encoding.UTF8); }
        public static string Root => Setting(0);
        /// <summary>พื้นที่ (GB) ที่ต้องเหลือไว้หลังดาวน์โหลด</summary>
        public static int Spare { get => int.TryParse(Setting(1), out var n) ? n : 10; set => Set(1, value.ToString()); }
        /// <summary>รุ่นที่เลือกค้นหาครั้งล่าสุด</summary>
        public static string[] Mine { get => Setting(2).Split('|').Where(w => w != "").ToArray(); set => Set(2, string.Join("|", value)); }

        /// <summary>ตรวจว่าใช้เป็นคลังได้จริง โดยลองเขียนและอ่าน; สร้างโฟลเดอร์ให้ถ้ายังไม่มี</summary>
        public static string Check(string path)
        {
            path = (path ?? "").Trim().Trim('"').Replace('/', '\\'); if (path == "") throw new UserError("เลือกที่เก็บไฟล์อัปเดตก่อน");
            if (!Regex.IsMatch(path, @"^([A-Za-z]:\\|\\\\[^\\/:*?""<>|]+\\[^\\/:*?""<>|]+)") || path.Split('\\').Any(s => s == "." || s == "..") || path.Substring(2).IndexOfAny(new[] { ':', '*', '?', '"', '<', '>', '|' }) >= 0) throw new UserError("ใส่ที่อยู่แบบเต็ม เช่น D:\\Updates หรือ \\\\เครื่อง\\แชร์");
            path = path.TrimEnd('\\'); if (path.Length == 2) path += "\\Updates"; if (path[1] == ':' && Disk.IsProtected(path)) throw new UserError("เป็นโฟลเดอร์ของระบบ ใช้เป็นคลังไม่ได้: " + path);
            if (path[1] == ':' && !Directory.Exists(path.Substring(0, 3))) throw new UserError($"ไม่พบไดรฟ์ {path.Substring(0, 2)}\nถ้าเป็นไดรฟ์เครือข่ายที่ map ไว้ ให้ใส่แบบ \\\\เครื่อง\\แชร์ เพราะโปรแกรมที่รันแบบผู้ดูแลมองไม่เห็นไดรฟ์ที่ map ไว้");
            try
            {
                Directory.CreateDirectory(path); var f = Path.Combine(path, ".ittb-" + Guid.NewGuid().ToString("N"));
                try { File.WriteAllText(f, "x"); if (File.ReadAllText(f) != "x") throw new IOException("อ่านกลับมาไม่ตรง"); } finally { File.Delete(f); }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { throw new UserError($"ใช้ {path} เป็นคลังไม่ได้: {e.Message.Trim()}" + (path[1] == '\\' ? $"\nบัญชีที่เปิดโปรแกรมนี้ ({Environment.UserDomainName}\\{Environment.UserName}) ต้องมีสิทธิ์เขียน ทั้งที่ตัวแชร์และที่โฟลเดอร์\nถ้าต้องใช้บัญชีอื่น เปิดแชร์นี้ใน File Explorer แล้วติ๊กจำรหัสผ่านไว้ก่อน" : "")); }
            return path;
        }
        /// <summary>เปลี่ยนที่เก็บ; move = ย้ายไฟล์เดิมตามไป ทีละรายการ: คัดลอก ตรวจ แล้วจึงลบต้นทาง</summary>
        public static string Use(string path, bool move, Ctx x)
        {
            path = Check(path); int n = 0; if (move && !Same(Root, path)) foreach (var s in List(Root, x))
                {
                    var to = Path.Combine(path, s.Dir.Substring(Root.TrimEnd('\\').Length + 1)); if (!File.Exists(Path.Combine(to, Info))) { Room(path, s.Files.Sum(f => f.Size)); Fresh(path, to, tmp => { foreach (var f in s.Files) using (var i = new Watched(Path.Combine(s.Dir, f.Name), x)) Save(i, Path.Combine(tmp, f.Name), f.Sha, $"ย้าย {s.Kb}", f.Size, x); Write(tmp, s); }); }
                    Drop(s); n++;
                }
            Set(0, path); return n == 0 ? "ใช้ที่เก็บนี้แล้ว" : $"ใช้ที่เก็บนี้แล้ว และย้ายไฟล์เดิมมา {n} รายการ";
        }
        /// <summary>D:\คลัง กับ \\เครื่อง\คลัง อาจเป็นโฟลเดอร์เดียวกัน: ถ้าย้ายจะเห็นว่าปลายทางมีแล้ว และลบไฟล์ชุดเดียวที่มีอยู่</summary>
        public static bool Same(string a, string b)
        {
            if (a == "" || a.Equals(b, StringComparison.OrdinalIgnoreCase)) return true; var f = ".ittb-" + Guid.NewGuid().ToString("N");
            try { try { File.WriteAllText(Path.Combine(a, f), "x"); return File.Exists(Path.Combine(b, f)); } finally { File.Delete(Path.Combine(a, f)); } } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { throw new UserError($"ย้ายจาก {a} ไม่ได้: {e.Message.Trim()}\nเปลี่ยนที่เก็บโดยเลือก \"ไม่ย้าย\" ได้"); }
        }
        static void Room(string root, long need) { long free = Util.Free(root); if (free - need < Spare * Util.GB) throw new UserError($"พื้นที่ของคลังไม่พอ: ต้องใช้ {Util.Size(need)} และเว้นไว้ {Spare} GB แต่เหลือ {Util.Size(free)}\nลบอัปเดตที่มีตัวใหม่กว่า หรือเปลี่ยนที่เก็บ"); }

        // ---------- รายการในคลัง ----------
        const string Info = "info.xml", New = ".new-"; static readonly DataContractSerializer Xml = new DataContractSerializer(typeof(Stock));
        static void Write(string dir, Stock s) { using (var w = File.Create(Path.Combine(dir, Info))) Xml.WriteObject(w, s); }
        /// <summary>ทำในโฟลเดอร์ชั่วคราวให้ครบก่อน แล้วจึงเปลี่ยนชื่อ: หลุดกลางทางจะไม่มีรายการครึ่งเดียวในคลัง</summary>
        static void Fresh(string root, string to, Action<string> fill)
        {
            var tmp = Path.Combine(root, New + Guid.NewGuid().ToString("N"));
            try { Directory.CreateDirectory(tmp); fill(tmp); Directory.CreateDirectory(Path.GetDirectoryName(to)); if (Directory.Exists(to)) Directory.Delete(to, true); Directory.Move(tmp, to); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { throw new UserError($"เขียนลงคลังไม่ได้: {e.Message.Trim()}"); }
            finally { try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { } } // แชร์หลุดอยู่: List ลบให้ภายหลัง
        }
        public static List<Stock> List(string root, Ctx x)
        {
            var r = new List<Stock>(); if (root == "") return r; x.Say("อ่านคลังอัปเดต");
            try
            {
                foreach (var d in new DirectoryInfo(root).GetDirectories())
                {
                    if (d.Name.StartsWith(New)) { if (d.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-1)) try { d.Delete(true); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { } continue; }
                    if (Wins.Any(w => d.Name.StartsWith(w + " "))) foreach (var k in d.GetDirectories())
                        {
                            x.Check(); var f = Path.Combine(k.FullName, Info); if (!File.Exists(f)) continue; Stock s; try { using (var i = File.OpenRead(f)) s = (Stock)Xml.ReadObject(i); } catch (Exception e) when (e is SerializationException || e is System.Xml.XmlException) { continue; }
                            s.Dir = k.FullName; if (Jumper(s.Files.Select(i => i.Name)) is var j && j.kb != null) { s.Kind = Jump; s.Win = j.win; } /* รุ่น 1.6.0 เก็บไว้เป็นรายเดือน */ if (s.Files.Count > 0 && s.Files.All(i => IsName(i.Name) && File.Exists(Path.Combine(s.Dir, i.Name)))) r.Add(s);
                        }
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { throw new UserError($"เปิดคลัง {root} ไม่ได้: {e.Message.Trim()}"); }
            return r.OrderBy(s => Array.IndexOf(Wins, s.Win)).ThenBy(s => s.Arch).ThenBy(s => s.Kind).ThenByDescending(Age).ToList();
        }
        static (string, int, DateTime) Age(Stock s) => (s.Month, s.Rev, s.Date);
        /// <summary>ไฟล์ที่นำเข้าเองไม่รู้เดือนที่ออก จึงเทียบ build ถ้ารู้ทั้งคู่ ไม่อย่างนั้นใช้เลข KB ซึ่ง Microsoft ออกเพิ่มขึ้นเรื่อย ๆ</summary>
        static int Order(Stock a, Stock b) => a.Rev > 0 && b.Rev > 0 ? a.Rev.CompareTo(b.Rev) : a.Month != "" && b.Month != "" ? Age(a).CompareTo(Age(b)) : long.Parse(a.Kb.Substring(2)).CompareTo(long.Parse(b.Kb.Substring(2)));
        /// <summary>ตัวล่าสุดของรุ่น สถาปัตยกรรม และชนิดเดียวกัน</summary>
        public static bool Latest(Stock s, List<Stock> all) => !all.Any(o => o != s && o.Win == s.Win && o.Arch == s.Arch && o.Kind == s.Kind && Order(o, s) > 0);
        public static DataTable Table(List<Stock> all)
        {
            var t = Util.Tab("เลือก:b", "รุ่น Windows", "ชนิด", "KB", "build", "ขนาด (MB):n", "ออกเมื่อ", "สถานะ", "รายการ", "_i:i");
            for (int i = 0; i < all.Count; i++) { var s = all[i]; t.Rows.Add(false, $"{s.Win} {s.Arch}", s.Kind, s.Kb, s.Rev > 0 && s.Kind == Os ? $"{Build(s.Win)}.{s.Rev}" : "", Math.Round((double)s.Bytes / Util.MB, 1), s.Date > default(DateTime) ? s.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "", s.Kind == Jump ? From(s) > 0 ? "เลือกเองตอนติดตั้ง" : "คลังไม่ติดตั้งให้ ลบได้" : Latest(s, all) ? "ล่าสุด" : "มีตัวใหม่กว่า", s.Title, i); }
            return t;
        }
        public static void Drop(Stock s) { try { Directory.Delete(s.Dir, true); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { throw new UserError($"ลบ {s.Kb} ไม่ได้: {e.Message.Trim()}"); } }

        // ---------- Microsoft Update Catalog ----------
        const string Home = "https://www.catalog.update.microsoft.com/";
        static bool IsName(string n) => Regex.IsMatch(n, @"^[A-Za-z0-9._\-]+\.msu$", RegexOptions.IgnoreCase);
        static HttpWebRequest Ask(string url)
        {
            var u = new Uri(url); if (u.Scheme != "https" || !Regex.IsMatch(u.Host, @"(^|\.)(microsoft|windowsupdate)\.com$", RegexOptions.IgnoreCase)) throw new UserError("ที่อยู่ดาวน์โหลดไม่ใช่ของ Microsoft: " + u.Host);
            var q = WebRequest.CreateHttp(u); q.UserAgent = "Mozilla/5.0"; q.Timeout = q.ReadWriteTimeout = 60000; if (q.Proxy != null) q.Proxy.Credentials = CredentialCache.DefaultCredentials; return q;
        }
        static UserError Web(WebException e) => new UserError("ต่อคลังของ Microsoft ไม่ได้: " + e.Message + "\nเครื่องนี้ต้องออกอินเทอร์เน็ตไปที่ *.update.microsoft.com, *.delivery.mp.microsoft.com และ *.windowsupdate.com ได้ ถ้าออกไม่ได้ ให้ดาวน์โหลดจากเครื่องอื่นแล้วใช้ \"นำไฟล์เข้า\"");
        static string Page(string url, string post = null)
        {
            try
            {
                var q = Ask(url); if (post != null) { q.Method = "POST"; q.ContentType = "application/x-www-form-urlencoded"; var b = Encoding.UTF8.GetBytes(post); using (var s = q.GetRequestStream()) s.Write(b, 0, b.Length); }
                using (var a = q.GetResponse()) using (var r = new StreamReader(a.GetResponseStream(), Encoding.UTF8)) return r.ReadToEnd();
            }
            catch (WebException e) { throw Web(e); }
        }
        /// <summary>แปลงชื่อของ Microsoft เป็นรุ่น ชนิด และ build; null = ไม่ใช่อัปเดตที่คลังนี้ใช้ เช่น Preview หรือ Dynamic Update</summary>
        public static Stock Parse(string title)
        {
            var plain = title.Replace(",", ""); var kb = Regex.Match(title, @"KB\d{6,8}").Value; if (kb == "" || Regex.IsMatch(title, @"Preview|Dynamic|\bSafe OS\b", RegexOptions.IgnoreCase)) return null;
            var kind = title.IndexOf("Servicing Stack Update", StringComparison.OrdinalIgnoreCase) >= 0 ? Stack : title.IndexOf("Cumulative Update", StringComparison.OrdinalIgnoreCase) < 0 ? null : title.Contains(".NET Framework") ? Net : Os; if (kind == null) return null;
            var w = Known.FirstOrDefault(k => plain.IndexOf(k.words + " for ", StringComparison.OrdinalIgnoreCase) >= 0); var arch = Regex.Match(title, @"\bfor (x64|arm64)\b", RegexOptions.IgnoreCase).Groups[1].Value.ToLowerInvariant(); if (w.name == null || arch == "") return null;
            var b = Regex.Match(title, @"\((\d{5})\.(\d+)\)"); return new Stock { Title = title, Win = w.name, Kind = kind, Kb = kb, Arch = arch, Month = Regex.Match(title, @"^\d{4}-\d\d").Value, Rev = b.Success ? int.Parse(b.Groups[2].Value) : 0 };
        }
        public static List<Stock> Read(string html)
        {
            var r = new List<Stock>();
            foreach (Match m in Regex.Matches(html, @"<tr id=""([0-9a-f\-]{36})_R\d+"".*?</tr>", RegexOptions.Singleline))
            {
                string id = m.Groups[1].Value; string Cell(string p) => WebUtility.HtmlDecode(Regex.Match(m.Value, p, RegexOptions.Singleline).Groups[1].Value).Trim(); var s = Parse(Cell("_link'[^>]*>(.*?)</a>")); if (s == null) continue; s.Id = id;
                if (DateTime.TryParseExact(Cell(@"_C4_R\d+"">(.*?)</td>"), "M/d/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) s.Date = d; long.TryParse(Cell(@"_originalSize"">(\d+)<"), out s.Bytes); r.Add(s);
            }
            return r;
        }
        /// <summary>อัปเดตของรุ่นที่เลือก ใหม่ไปเก่า; Microsoft ให้ 25 รายการแรก ซึ่งพอสำหรับเดือนล่าสุด</summary>
        public static List<Stock> Search(IEnumerable<string> wins, string arch, Ctx x)
        {
            var r = new List<Stock>(); foreach (var w in wins)
            {
                x.Check(); x.Say("ค้นหาอัปเดตของ " + w); var k = Known.First(i => i.name == w); foreach (var q in new[] { "Cumulative Update " }.Concat(k.build == 14393 ? new[] { "Servicing Stack Update " } : new string[0])) r.AddRange(Read(Page(Home + "Search.aspx?q=" + Uri.EscapeDataString(q + k.words + " " + arch))).Where(s => s.Win == w && s.Arch == arch && !(k.build == 14393 && s.Kind == Net)));
            }
            return r.GroupBy(s => s.Id).Select(g => g.First()).OrderBy(s => Array.IndexOf(Wins, s.Win)).ThenBy(s => s.Kind).ThenByDescending(Age).ToList();
        }
        /// <summary>ตัวที่ควรเก็บ: ล่าสุดของแต่ละชนิด; .NET ที่ออกพร้อมกันหลายชุด ใช้ชุดที่รวมหลายเวอร์ชันที่สุด</summary>
        public static List<Stock> Newest(List<Stock> found) => found.GroupBy(s => (s.Win, s.Arch, s.Kind)).Select(g => { var month = g.Max(s => s.Month); var l = g.Where(s => s.Month == month); return g.Key.Kind == Net ? l.OrderByDescending(s => Regex.Matches(Regex.Match(s.Title, @"\.NET Framework (.*?) for ").Value, @"\d\.\d").Count).First() : l.OrderByDescending(Age).First(); }).ToList();

        /// <summary>sha = SHA-256 หรือ SHA-1 เมื่อ Microsoft ไม่ให้ SHA-256 (Windows Server 2016 ถึง 2022 และ Windows 10)</summary>
        static List<(string url, string sha)> Links(string id)
        {
            var html = Page(Home + "DownloadDialog.aspx", "updateIDs=" + Uri.EscapeDataString($"[{{\"size\":0,\"languages\":\"\",\"uidInfo\":\"{id}\",\"updateID\":\"{id}\"}}]"));
            string Of(string n, string what) => Regex.Match(html, $@"downloadInformation\[0\]\.files\[{n}\]\.{what} = '([^']*)'").Groups[1].Value;
            return Regex.Matches(html, @"downloadInformation\[0\]\.files\[(\d+)\]\.url = '([^']*)'").Cast<Match>().Select(m => (m.Groups[2].Value, Of(m.Groups[1].Value, "sha256") is var h && h != "" ? h : Of(m.Groups[1].Value, "digest"))).Where(f => IsName(f.Item1.Split('/').Last())).ToList();
        }
        /// <summary>เนื้อไฟล์ตั้งแต่ไบต์ที่ at; ต่อไม่ติดจะผิดพลาดตอนอ่าน ผู้เรียกจึงนับและลองใหม่ที่เดียว</summary>
        static Stream More(string url, long at)
        {
            var q = Ask(url); q.AddRange(at); try { var a = q.GetResponse(); if (a.Headers["Content-Range"]?.StartsWith($"bytes {at}-") == true) return a.GetResponseStream(); a.Dispose(); return new Cut("เซิร์ฟเวอร์ไม่ให้ต่อจากเดิม"); } catch (WebException e) { e.Response?.Dispose(); return new Cut(e.Message); }
        }
        class Cut : MemoryStream { readonly string _why; public Cut(string why) { _why = why; } public override int Read(byte[] b, int at, int n) => throw new IOException(_why); }
        /// <summary>คัดลอกพร้อมคำนวณ SHA-256 (base64 แบบที่ Microsoft ใช้) แล้วเทียบ; more = เปิดต่อจากไบต์ที่ระบุเมื่อขาดกลางทาง; คืน SHA-256; sha ที่ยาว 28 ตัวคือ SHA-1</summary>
        static string Save(Stream from, string to, string sha, string what, long size, Ctx x, Func<long, Stream> more = null)
        {
            using (var h = SHA256.Create()) using (var h1 = SHA1.Create()) using (var o = new FileStream(to, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var b = new byte[1 << 20]; long done = 0; int bad = 0;
                int Next()
                {
                    while (true)
                        try { int n = from.Read(b, 0, b.Length); if (n == 0 && done < size && more != null) throw new IOException("ได้ไฟล์ไม่ครบ"); bad = 0; return n; }
                        catch (Exception e) when (more != null && (e is IOException || e is WebException))
                        {
                            from.Dispose(); if (++bad > 10) throw new UserError("การดาวน์โหลดขาดกลางทาง ลองใหม่อีกครั้ง\n" + e.Message.Trim());
                            x.Say($"{what} · การเชื่อมต่อขาด จะต่อจาก {Util.Size(done)} (ครั้งที่ {bad} จาก 10)"); if (x.Ct.WaitHandle.WaitOne(bad * 3000)) x.Check(); from = more(done);
                        }
                }
                for (int n; (n = Next()) > 0;) { x.Check(); o.Write(b, 0, n); h.TransformBlock(b, 0, n, null, 0); h1.TransformBlock(b, 0, n, null, 0); done += n; x.Say($"{what} · {Util.Size(done)}" + (size > 0 ? $" จาก {Util.Size(size)}" : "")); }
                h.TransformFinalBlock(b, 0, 0); h1.TransformFinalBlock(b, 0, 0); from.Dispose(); o.Flush(true); var got = Convert.ToBase64String(h.Hash); if (sha != "" && sha != (sha.Length == 28 ? Convert.ToBase64String(h1.Hash) : got)) throw new UserError($"{Path.GetFileName(to)} ไม่ตรงกับต้นฉบับ อาจเสียระหว่างทาง ลองใหม่อีกครั้ง"); return got;
            }
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool CreateHardLink(string to, string from, IntPtr zero);
        /// <summary>ดาวน์โหลดหนึ่งรายการเข้าคลัง; คืนข้อความผล</summary>
        public static string Fetch(Stock s, Ctx x)
        {
            var root = Check(Root); var to = Path.Combine(root, $"{s.Win} {s.Arch}", s.Kb); if (File.Exists(Path.Combine(to, Info))) return "มีในคลังแล้ว"; var links = Links(s.Id); if (links.Count == 0) throw new UserError("Microsoft ไม่มีไฟล์ .msu ของรายการนี้"); Room(root, s.Bytes); s.Files.Clear(); var have = List(root, x).SelectMany(o => o.Files.Select(f => (file: Path.Combine(o.Dir, f.Name), f))).ToList(); // Windows หลายรุ่นใช้ไฟล์เดียวกัน เช่น 11 24H2 กับ 25H2
            Fresh(root, to, tmp =>
            {
                foreach (var (url, sha) in links) // shortcut: เน็ตขาดเกินราว 3 นาทีหรือปิดโปรแกรม ต้องเริ่มไฟล์นั้นใหม่, เก็บไฟล์ที่ค้างไว้ต่อเมื่อมีคนเจอบ่อย
                    try
                    {
                        var name = url.Split('/').Last(); var same = have.FirstOrDefault(h => h.f.Name == name); // ชื่อไฟล์ของ Microsoft มีรหัสของเนื้อหาอยู่แล้ว
                        if (same.f != null && CreateHardLink(Path.Combine(tmp, name), same.file, IntPtr.Zero)) { s.Files.Add(same.f); continue; }
                        using (var a = Ask(url).GetResponse()) using (var i = a.GetResponseStream()) s.Files.Add(new Msu { Name = name, Size = a.ContentLength, Sha = Save(i, Path.Combine(tmp, name), sha, $"ดาวน์โหลด {s.Kb} ({s.Win})", a.ContentLength, x, at => More(url, at)) });
                    }
                    catch (WebException e) { throw Web(e); }
                Finish(s, tmp, x);
            });
            return $"เก็บแล้ว {s.Files.Count} ไฟล์ {Util.Size(s.Bytes)}";
        }
        /// <summary>ตรวจลายเซ็น อ่านเวอร์ชันจากในไฟล์ แล้วเขียนรายละเอียด</summary>
        static void Finish(Stock s, string dir, Ctx x)
        {
            foreach (var f in s.Files) { x.Say("ตรวจลายเซ็นของ " + f.Name); Genuine(Path.Combine(dir, f.Name), x); (f.Pack, f.Version, _) = Identity(Path.Combine(dir, f.Name), x); }
            var main = s.Files.FirstOrDefault(f => Has(f.Name, s.Kb)); if (s.Kind == Os && s.Rev == 0 && main != null && main.Pack.Contains("RollupFix") && Version.TryParse(main.Version, out var v)) s.Rev = v.Minor; s.Bytes = s.Files.Sum(f => f.Size); s.Added = DateTime.Now; Write(dir, s);
        }
        static bool Has(string file, string kb) => file.IndexOf(kb, StringComparison.OrdinalIgnoreCase) >= 0;
        /// <summary>คลังอาจอยู่ในแชร์ที่คนอื่นเขียนได้ และไฟล์นี้จะรันด้วยสิทธิ์สูงสุดที่ปลายทาง: รับเฉพาะที่ Microsoft ลงลายเซ็น</summary>
        static void Genuine(string file, Ctx x)
        {
            var (state, by) = Package.Signature(file, x); if (state == "" || state == "?") throw new UserError($"อ่าน {file} เพื่อตรวจลายเซ็นไม่ได้ ถ้าคลังอยู่ในแชร์ ตรวจว่ายังเข้าแชร์ได้"); if (state != "Valid" || !Regex.IsMatch(by, @"(^|, )O=Microsoft Corporation(,|$)")) throw new UserError($"{Path.GetFileName(file)} ไม่มีลายเซ็นที่ถูกต้องของ Microsoft จึงไม่ใช้ไฟล์นี้ ({state})");
        }
        /// <summary>ชื่อ เวอร์ชัน และสถาปัตยกรรม จาก .xml ในไฟล์; รายเดือนของ Server 2019, 2022 และ Windows 10 บอกไว้ใน WSUSSCAN.cab แทน; ไฟล์ของ Windows 11 24H2 ขึ้นไปเป็นอีกรูปแบบ อ่านแบบนี้ไม่ได้ จึงว่าง</summary>
        internal static (string pack, string version, string arch) Identity(string file, Ctx x)
        {
            var dir = Path.Combine(Util.DataDir("Store"), "x-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(dir); var list = Updates.Tool("expand.exe", $"-D \"{file}\"", x).lines; var name = list.Select(l => Regex.Match(l, @"([\w.\-]+)\.xml\s*$").Groups[1].Value).FirstOrDefault(n => n != "" && !n.EndsWith("_uup", StringComparison.OrdinalIgnoreCase));
                if (name == null)
                {
                    if (!list.Any(l => l.TrimEnd().EndsWith("WSUSSCAN.cab", StringComparison.OrdinalIgnoreCase))) return ("", "", ""); string a = Path.Combine(dir, "a"), b = Path.Combine(dir, "b"); Directory.CreateDirectory(a); Directory.CreateDirectory(b);
                    Updates.Tool("expand.exe", $"-F:WSUSSCAN.cab \"{file}\" \"{dir}\"", x); Updates.Tool("expand.exe", $"\"{Path.Combine(dir, "WSUSSCAN.cab")}\" -F:* \"{a}\"", x); foreach (var cab in Directory.GetFiles(a, "*.cab")) Updates.Tool("expand.exe", $"\"{cab}\" -F:* \"{b}\"", x);
                    var core = Path.Combine(b, "core"); if (Directory.Exists(core)) foreach (var c in Directory.EnumerateFiles(core)) { var m = Regex.Match(File.ReadAllText(c), @"<assemblyIdentity name=""(Package_for_RollupFix)"" version=""([\d.]+)"" processorArchitecture=""(\w+)"""); if (m.Success) return (m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value); }
                    return ("", "", "");
                }
                Updates.Tool("expand.exe", $"\"-F:{name}.xml\" \"{file}\" \"{dir}\"", x); var f = Path.Combine(dir, name + ".xml"); if (!File.Exists(f)) return ("", "", "");
                var id = Regex.Match(File.ReadAllText(f), "<assemblyIdentity[^>]*>").Value; string A(string a) => Regex.Match(id, $@"\b{a}=""([^""]*)""").Groups[1].Value; return (A("name"), A("version"), A("processorArchitecture"));
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }
        /// <summary>เลือกหลาย KB มาพร้อมกันจะถูกเก็บเป็นรายการเดียวและลงไม่ครบ จึงไม่รับเมื่อเห็นชัดว่าคนละชนิดหรือคนละ CPU</summary>
        internal static bool Mixed(List<Msu> f) => f.Select(i => i.Pack.Contains("DotNet") || Has(i.Name, "-ndp")).Distinct().Count() > 1 || f.Select(i => Has(i.Name, "-arm64")).Distinct().Count() > 1;
        /// <summary>นำไฟล์ที่ดาวน์โหลดจากเครื่องอื่นเข้าคลัง: ทุกไฟล์ของ KB เดียวกัน; win ว่าง = อ่านรุ่นจากไฟล์</summary>
        public static string Import(string[] files, string win, Ctx x)
        {
            var root = Check(Root); var bad = files.FirstOrDefault(f => !IsName(Path.GetFileName(f)) || !Regex.IsMatch(Path.GetFileName(f), @"kb\d{6,8}-(x64|arm64)", RegexOptions.IgnoreCase)); if (files.Length == 0 || bad != null) throw new UserError("ใช้ได้เฉพาะไฟล์ .msu ชื่อเดิมจาก Microsoft เช่น windows10.0-kb5143582-x64_….msu" + (bad == null ? "" : "\nที่เลือกมา: " + Path.GetFileName(bad)));
            var jump = Jumper(files.Select(Path.GetFileName)); if (jump.rev > 0 && files.Length > 1) throw new UserError($"{jump.kb} เปลี่ยน Windows เป็นรุ่นใหม่ ({jump.win}) นำเข้าไฟล์นี้ไฟล์เดียว แยกจากอัปเดตอื่น"); if (jump.kb != null && jump.rev == 0) throw new UserError($"{jump.kb} เปลี่ยน Windows เป็นรุ่นใหม่ ({jump.win}) ไม่ใช่อัปเดตรายเดือน คลังจึงไม่เก็บ\nถ้าต้องการเปลี่ยนรุ่น สำรองข้อมูลก่อน แล้วใช้หน้า \"อัปเดตและไดรเวอร์\" ของเครื่องนั้น (ต้องออกอินเทอร์เน็ตได้หรือมี WSUS)");
            string Kb(string f) => "KB" + Regex.Match(Path.GetFileName(f), @"kb(\d+)", RegexOptions.IgnoreCase).Groups[1].Value; var main = files.OrderByDescending(f => long.Parse(Kb(f).Substring(2))).First(); var name = Path.GetFileName(main); /* ชื่อโฟลเดอร์อาจมี -arm64 หรือ -ndp */ x.Say("อ่าน " + name); Genuine(main, x); // ตัวประกอบ (checkpoint) ออกก่อนเสมอ เลข KB จึงน้อยกว่า
            var (pack, version, _) = Identity(main, x); var net = pack.Contains("DotNet") || Has(name, "-ndp"); var s = new Stock { Kb = Kb(name), Arch = Regex.Match(name, @"-(x64|arm64)", RegexOptions.IgnoreCase).Groups[1].Value.ToLowerInvariant(), Win = jump.win ?? win, Kind = jump.kb != null ? Jump : net ? Net : pack.Contains("ServicingStack") ? Stack : Os, Date = File.GetLastWriteTime(main).Date };
            if (s.Win == "") { int b = Version.TryParse(version, out var v) ? v.Major : 0; var fit = Known.Where(k => k.build == b).ToList(); if (fit.Count != 1) throw new UserError((fit.Count == 0 ? "อ่านรุ่น Windows จากไฟล์นี้ไม่ได้" : "ไฟล์นี้ใช้ได้กับ " + string.Join(" และ ", fit.Select(k => k.name))) + "\nเลือกรุ่น Windows เองแล้วลองอีกครั้ง"); s.Win = fit[0].name; }
            if (s.Kind == Os && Single(pack) && !Known.First(k => k.name == s.Win).server) throw new UserError($"{s.Kb} ไม่ใช่อัปเดตรายเดือน และอาจเปลี่ยนรุ่น Windows คลังจึงไม่เก็บ\nใช้หน้า \"อัปเดตและไดรเวอร์\" ของเครื่องนั้นแทน (ต้องออกอินเทอร์เน็ตได้หรือมี WSUS)"); // ไม่รวม Server เพราะ Servicing Stack ของ 2016 อาจใช้ชื่อแบบเดียวกัน
            s.Title = "นำเข้าเอง: " + string.Join(", ", files.Select(Path.GetFileName)); var to = Path.Combine(root, $"{s.Win} {s.Arch}", s.Kb); if (File.Exists(Path.Combine(to, Info))) return $"{s.Kb} มีในคลังแล้ว"; Room(root, files.Sum(f => new FileInfo(f).Length));
            Fresh(root, to, tmp => { foreach (var f in files) using (var i = new Watched(f, x)) s.Files.Add(new Msu { Name = Path.GetFileName(f), Size = i.Length, Sha = Save(i, Path.Combine(tmp, Path.GetFileName(f)), "", "คัดลอก " + Path.GetFileName(f), i.Length, x) }); Finish(s, tmp, x); if (Mixed(s.Files)) throw new UserError("ไฟล์ที่เลือกเป็นคนละอัปเดตกัน เลือกนำเข้าทีละ KB"); });
            return s.Kind == Jump ? $"เก็บ {s.Label} แล้ว\nไฟล์นี้ไม่ลงพร้อมอัปเดตรายเดือน" : $"เก็บ {s.Label} ของ {s.Win} แล้ว";
        }

        // ---------- เทียบกับเครื่องปลายทาง ----------
        const string Cbs = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing";
        public class Machine { public int Build, Rev, Net; public string Win = "", Arch = "", Edition = ""; public bool Pending; public List<string> Packs = new List<string>(), Kbs = new List<string>(); public Dictionary<string, int> Undone = new Dictionary<string, int>(); } // Undone = แพ็กเกจที่ Windows ย้อนกลับหลังรีสตาร์ต และรหัส
        public static Machine Look(Target t)
        {
            if (Wmi.Far(t)) return Wmi.Watch(t, () => Look(t)); const string cv = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion"; var g = new Reg(t); var m = new Machine { Edition = g.Str(cv, "EditionID"), Rev = (int)(g.Dword(cv, "UBR") ?? 0), Net = (int)(g.Dword(@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full", "Release") ?? 0) }; int.TryParse(g.Str(cv, "CurrentBuildNumber"), out m.Build);
            m.Win = WinOf(m.Build, g.Str(cv, "InstallationType") != "Client"); m.Arch = g.Str(@"SYSTEM\CurrentControlSet\Control\Session Manager\Environment", "PROCESSOR_ARCHITECTURE") == "ARM64" ? "arm64" : "x64"; if (m.Win == "") throw new Unsupported($"คลังยังไม่รองรับ Windows build {m.Build}");
            m.Pending = g.Keys(Cbs).Contains("RebootPending"); foreach (var k in g.Keys(Cbs + @"\Packages").Where(k => Regex.IsMatch(k, "^Package_for_(DotNet|RollupFix|KB)")))
            {
                if (g.Dword(Cbs + @"\Packages\" + k, "CurrentState") >= 96) m.Packs.Add(k); else if (g.Dword(Cbs + @"\Packages\" + k, "LastError") is int bad && bad < 0) m.Undone[k] = bad;
            }
             m.Kbs = Wmi.Q(t, "SELECT HotFixID FROM Win32_QuickFixEngineering").Select(q => Wmi.S(q, "HotFixID")).ToList(); return m; // 96 = รอรีสตาร์ต, 112 = ติดตั้งแล้ว; Kbs ใช้เมื่อไม่รู้ build ของไฟล์
        }
        /// <summary>เครื่องนี้ยังไม่มีไฟล์นี้หรือตัวใหม่กว่า</summary>
        static bool Lacks(Machine m, Msu f)
        {
            if (Has(f.Name, "-ndp481") && m.Net < 533320 || Has(f.Name, "-ndp48_") && (m.Net < 528040 || m.Net >= 533320) || f.Pack.Contains("DotNet") && !Has(f.Name, "-ndp") && m.Net >= 528040) return false; // .NET คนละเวอร์ชันกับที่เครื่องมี; ไม่มี -ndp = 4.7.2 ที่มากับ Server 2019
            if (!Version.TryParse(f.Version, out var want)) return true; return !m.Packs.Any(p => p.Split('~') is var i && i.Length == 5 && i[0].Equals(f.Pack, StringComparison.OrdinalIgnoreCase) && Version.TryParse(i[4], out var have) && have >= want);
        }
        public static List<Stock> Need(Machine m, List<Stock> all)
        {
            var r = all.Where(s => s.Win == m.Win && s.Arch == m.Arch && s.Kind != Jump && Latest(s, all) && (s.Kind == Os ? s.Rev == 0 ? !m.Kbs.Contains(s.Kb) : m.Rev < s.Rev : s.Kind == Stack ? !m.Kbs.Contains(s.Kb) : s.Files.Any(f => Lacks(m, f)))).OrderBy(s => s.Kind == Stack ? 0 : s.Kind == Net ? 1 : 2).ToList();
            if (!r.Any(s => s.Kind == Os)) r.RemoveAll(s => s.Kind == Stack); // Servicing Stack มีไว้ให้ลงรายเดือนได้เท่านั้น
            if (m.Build == 14393) r.RemoveAll(s => s.Kind == Net); // ดู Updates.Net2016
            return r;
        }

        /// <summary>ไฟล์เปลี่ยนรุ่นสำหรับเครื่องนี้ แยกจาก Need เพราะต้องเลือกเองทุกครั้ง; ว่าง = เป็นรุ่นนั้นหรือใหม่กว่าแล้ว</summary>
        internal static List<Stock> Change(Machine m, List<Stock> all)
        {
            var s = all.FirstOrDefault(i => From(i) > 0 && i.Arch == m.Arch) ?? throw new UserError($"คลังยังไม่มีไฟล์เปลี่ยนรุ่น Windows สำหรับ {m.Arch}\nนำไฟล์เข้าที่หน้า \"คลังอัปเดต\" ก่อน"); if (!m.Win.StartsWith("Windows 11 ") || m.Build < 26100) throw new Unsupported($"{s.Kb} ใช้ได้เฉพาะ Windows 11 24H2 และ 25H2 เครื่องนี้เป็น {m.Win}"); if (Regex.IsMatch(m.Edition, "^(IoT)?EnterpriseS")) throw new Unsupported("เครื่องนี้เป็น Windows รุ่น LTSC ซึ่งอยู่รุ่นเดิมตลอดอายุการใช้งาน จึงไม่เปลี่ยนรุ่นให้");
            if (m.Build >= Build(s.Win)) return new List<Stock>(); if (m.Rev < From(s)) throw new UserError($"ต้องลงอัปเดตรายเดือนให้ถึง {m.Build}.{From(s)} ก่อน (ตอนนี้ {m.Build}.{m.Rev})\nลงอัปเดตที่ขาด รีสตาร์ต แล้วลองใหม่"); return new List<Stock> { s };
        }

        /// <summary>เตือนก่อนลงซ้ำ: wusa ตอบว่าสำเร็จทุกครั้ง แต่ Windows ย้อนกลับหลังรีสตาร์ต</summary>
        internal static string Failed(Machine m, List<Stock> need) => string.Join("\n", need.SelectMany(s => m.Undone.Where(u => u.Key.Split('~') is var i && i.Length == 5 && (s.Files.Any(f => f.Pack == i[0] && f.Version == i[4]) || s.Kind == Os && s.Rev > 0 && i[0] == "Package_for_RollupFix" && i[4].StartsWith($"{m.Build}.{s.Rev}."))).Select(u => $"{s.Label}: ครั้งก่อน Windows ย้อนกลับหลังรีสตาร์ต รหัส 0x{u.Value:X8}")));

        /// <summary>สิ่งที่เครื่องนี้ขาดในคลัง ใช้กับขั้นตอนตรวจก่อนติดตั้งของหน้ากลุ่มเครื่อง; ready = ชุดไฟล์ที่อ่านแล้ว ใช้ร่วมกันทุกเครื่องที่ขาดเหมือนกัน</summary>
        public static Installer.Check Plan(Target t, List<Stock> all, Dictionary<string, Package> ready, Ctx x, bool change = false)
        {
            if (t.Linux) throw new UserError("คลังนี้ใช้กับ Windows เท่านั้น"); Remote.Ready(t); var m = Look(t); var now = $"{m.Win} ({m.Build}.{m.Rev})"; if (m.Pending) throw new UserError("รอรีสตาร์ตจากการติดตั้งก่อนหน้า รีสตาร์ตเครื่องนั้นก่อน แล้วตรวจใหม่");
            if (!change && !all.Any(s => s.Win == m.Win && s.Arch == m.Arch && s.Kind != Jump)) throw new UserError($"คลังยังไม่มีอัปเดตของ {m.Win} {m.Arch}"); var need = change ? Change(m, all) : Need(m, all); var old = m.Build == 14393 ? "คลังไม่รองรับอัปเดต .NET ของ Server 2016 เพราะ Windows อาจย้อนกลับหลังรีสตาร์ต (0x800F0922) อัปเดตรายเดือนใช้ได้ตามปกติ" : ""; if (need.Count == 0) return new Installer.Check { Skip = true, Now = now, After = change ? "เป็นรุ่นนี้หรือใหม่กว่าแล้ว" : "ไม่ขาดอัปเดตในคลัง", Note = old };
            long bytes = need.Sum(s => s.Bytes), free = Room(t); if (free < bytes * 3 + 8 * (long)Util.GB) throw new UserError($"ไดรฟ์ C: เหลือ {Util.Size(free)} ควรมีอย่างน้อย {Util.Size(bytes * 3 + 8 * Util.GB)} เพราะ Windows ต้องแตกไฟล์ก่อนติดตั้ง"); // shortcut: วัดจริง Server 2016 ใช้ 6.6 GB และ 2019 ใช้ 6.3 GB บวกไฟล์ที่ส่งไป, แยกตามรุ่นเมื่อมีตัวเลขครบทุกรุ่น
            Package p; lock (ready) { var key = string.Join("|", need.Select(s => s.Dir)); if (!ready.TryGetValue(key, out p)) ready[key] = p = Pack(need, x); }
            return new Installer.Check { Pack = p, Note = string.Join("\n", new[] { change ? $"Windows จะเปลี่ยนเป็นรุ่นใหม่ ({need[0].Win}) สำรองข้อมูลหรือทำ snapshot ก่อน ถ้าเป็นเครื่อง Citrix ตรวจก่อนว่า VDA รองรับรุ่นนี้" : "", old, Failed(m, need) }.Where(n => n != "")), Now = now, After = string.Join(", ", need.Select(s => s.Label)), Back = "ถอนได้ที่หน้าอัปเดต > ประวัติและย้อนกลับ ถ้า Windows อนุญาต" };
        }
        static long Room(Target t) => (long)Wmi.D(Wmi.Q(t, "SELECT FreeSpace FROM Win32_LogicalDisk WHERE DeviceID='C:'")[0], "FreeSpace");
        /// <summary>รวมหลายรายการเป็นชุดเดียว และตรวจลายเซ็นใหม่ก่อนส่ง</summary>
        public static Package Pack(List<Stock> need, Ctx x)
        {
            var all = new Parcel { Name = "updates", Source = Root }; foreach (var s in need)
            {
                foreach (var f in s.Files) { x.Say("ตรวจลายเซ็นของ " + f.Name); Genuine(Path.Combine(s.Dir, f.Name), x); } var p = Parcel.Read(s.Dir, x);
                foreach (var f in s.Files) if (p.Files.First(i => i.rel == s.Kb + "\\" + f.Name).sha != BitConverter.ToString(Convert.FromBase64String(f.Sha)).Replace("-", "").ToLowerInvariant()) throw new UserError($"{f.Name} ในคลังไม่ตรงกับตอนที่เก็บ ลบ {s.Kb} แล้วดาวน์โหลดใหม่");
                all.Files.AddRange(p.Files); all.Dirs.AddRange(p.Dirs); all.Bytes += p.Bytes;
            }
            return new Package { Kind = "msu", Files = all, Names = need.Select(s => $"{s.Kb}|{(s.Kind == Os ? "os" : s.Kind == Stack ? "first" : "each")}|{s.Label}").ToList(), Trusted = true, Signer = "ลงลายเซ็นโดย Microsoft (ตรวจแล้วถูกต้อง)" };
        }
        internal static Order Job(Package p) => new Order { Kind = "store", Ids = p.Names };

        // ---------- ที่เครื่องปลายทาง (รันเป็น SYSTEM) ----------
        internal static Outcome Work(Order o, string dir, Ctx x)
        {
            var r = new Outcome(); var win = Environment.SystemDirectory + "\\";
            foreach (var i in o.Ids)
            {
                var p = i.Split('|'); string kb = p[0], label = p[2]; string state = Audit.Ok, say;
                try
                {
                    var files = Directory.GetFiles(Path.Combine(dir, kb), "*.msu").OrderBy(f => f).ToList(); foreach (var f in files) { x.Say("ตรวจลายเซ็นของ " + Path.GetFileName(f)); Genuine(f, x); }
                    var main = p[1] == "os" ? files.Where(f => Has(Path.GetFileName(f), kb)).Take(1).ToList() : files; if (main.Count == 0) throw new UserError("ไม่มีไฟล์ของ " + kb); var codes = new List<int>();
                    foreach (var f in main) codes.Add(Installer.Run(p[1] == "os" && files.Count > 1 ? $"\"{win}dism.exe\" /online /quiet /norestart /add-package \"/packagepath:{f}\"" : $"\"{win}wusa.exe\" \"{f}\" /quiet /norestart", win, false, "กำลังติดตั้ง " + label, x)); // Microsoft: ชุดที่มี checkpoint ต้องใช้ DISM ซึ่งหาไฟล์ที่ต้องลงก่อนจากโฟลเดอร์เดียวกัน
                    (state, say) = Judge(codes, p[1] == "first"); if (codes.Contains(3010)) r.Boot = true;
                }
                catch (UserError e) { state = Audit.Fail; say = e.Message; }
                r.Rows.Add(new[] { state, label, say, "" }); if (state != Audit.Ok && p[1] == "first") break;
            }
            return r;
        }
        /// <summary>แปลรหัสผลของ wusa และ DISM; หลายไฟล์ (.NET หลายเวอร์ชัน) สำเร็จเมื่อไม่มีไฟล์ใดผิดพลาดจริง</summary>
        internal static (string state, string say) Judge(List<int> codes, bool stack = false)
        {
            const int have = 0x240006, no = unchecked((int)0x80240017), no2 = unchecked((int)0x800f081e); var bad = codes.Where(c => c != 0 && c != 3010 && c != have && c != no && c != no2).ToList();
            if (bad.Count > 0) return (Audit.Fail, string.Join("\n", bad.Select(c => $"Windows แจ้งรหัส 0x{c:X8}" + Why((uint)c)))); if (codes.Contains(3010)) return (Audit.Ok, "ติดตั้งแล้ว ต้องรีสตาร์ตเครื่องจึงจะมีผล"); if (codes.Contains(0)) return (Audit.Ok, "ติดตั้งแล้ว");
            return codes.Contains(have) ? (Audit.Ok, "มีอยู่แล้ว") : stack ? (Audit.Ok, "ไม่จำเป็น เครื่องนี้มีตัวใหม่กว่าแล้ว") : (Audit.Fail, "Windows แจ้งว่าอัปเดตนี้ใช้กับเครื่องนี้ไม่ได้ อาจมีตัวใหม่กว่าแล้ว หรือขาดอัปเดตที่ต้องลงก่อน");
        }
        static string Why(uint c) { switch (c) { case 0x80070422: return ": บริการ Windows Update ถูกปิดไว้ เปิดที่ services.msc แล้วลองใหม่"; case 0x80070070: return ": พื้นที่ดิสก์ไม่พอ"; case 0x80240016: case 0x800f0905: return ": กำลังติดตั้งอัปเดตอื่นหรือรอรีสตาร์ต ลองใหม่หลังรีสตาร์ต"; case 0x800f0823: return ": ต้องลง Servicing Stack Update ก่อน"; case 0x800b0100: case 0x80096010: return ": ลายเซ็นของไฟล์ไม่ถูกต้อง"; default: return ""; } }
    }
}
