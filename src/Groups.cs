using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ITToolbox
{
    public class Member { public string Group = "", Host = ""; public bool Linux; }

    /// <summary>กลุ่มเครื่อง: เก็บเฉพาะชื่อกลุ่ม ระบบ และชื่อเครื่อง ไม่เก็บบัญชีหรือรหัสผ่าน</summary>
    public static class Groups
    {
        static string FileName => Path.Combine(Util.DataDir("Groups"), "groups.txt");
        public static List<Member> Load() => !File.Exists(FileName) ? new List<Member>() : File.ReadAllLines(FileName).Select(l => l.Split('\t')).Where(p => p.Length == 3).Select(p => new Member { Group = p[0], Linux = p[1] == "linux", Host = p[2] }).ToList();
        public static void Save(IEnumerable<Member> all)
        {
            var tmp = FileName + ".new"; File.WriteAllLines(tmp, all.OrderBy(m => m.Group, StringComparer.OrdinalIgnoreCase).Select(m => $"{m.Group}\t{(m.Linux ? "linux" : "windows")}\t{m.Host}"));
            if (File.Exists(FileName)) File.Replace(tmp, FileName, null); else File.Move(tmp, FileName);
        }
        static string Clean(string group) { group = Regex.Replace(group ?? "", @"\s+", " ").Trim(); return group != "" && group.Length <= 60 ? group : throw new UserError("ชื่อกลุ่มต้องมี 1 ถึง 60 ตัวอักษร"); }
        public static string Rename(List<Member> all, string from, string to)
        {
            to = Clean(to); if (!to.Equals(from, StringComparison.OrdinalIgnoreCase) && all.Any(m => m.Group.Equals(to, StringComparison.OrdinalIgnoreCase))) throw new UserError($"มีกลุ่มชื่อ {to} อยู่แล้ว"); // ไม่รวมสองกลุ่มโดยไม่ตั้งใจ
            foreach (var m in all.Where(m => m.Group == from)) m.Group = to; return to;
        }
        /// <summary>เพิ่มหลายเครื่องพร้อมกัน เครื่องที่มีในกลุ่มแล้วจะเปลี่ยนเฉพาะระบบ; คืนจำนวนที่เพิ่ม</summary>
        public static int Add(List<Member> all, string group, bool linux, string hosts)
        {
            group = Clean(group);
            var list = hosts.Split(new[] { ',', ';', ' ', '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries).Select(Target.CleanHost).Where(h => h != "").Distinct(StringComparer.OrdinalIgnoreCase).ToList(); if (list.Count == 0) throw new UserError("ใส่ชื่อเครื่องหรือ IP อย่างน้อย 1 เครื่อง");
            int n = 0; foreach (var h in list) { var old = all.FirstOrDefault(m => m.Group.Equals(group, StringComparison.OrdinalIgnoreCase) && m.Host.Equals(h, StringComparison.OrdinalIgnoreCase)); if (old != null) old.Linux = linux; else { all.Add(new Member { Group = group, Host = h, Linux = linux }); n++; } }
            return n;
        }

        /// <summary>ถามพอร์ตก่อน เครื่องที่ปิดอยู่จึงรู้ผลใน 3 วินาที ไม่ต้องรอ WMI หรือ SMB หมดเวลา</summary>
        public static void Reach(Target t, int port)
        {
            if (t.IsLocal) return; if (t.Linux) port = t.Name != t.Host && int.TryParse(t.Host.Split(':')[1], out var p) ? p : 22;
            var s = (string)Net.TestPorts(t.Name, new List<int> { port }, 3000, false, new Ctx()).Rows[0]["สถานะ"];
            if (s != "Open") throw new Offline($"ติดต่อไม่ได้ (พอร์ต {port}): เครื่องปิดอยู่หรือ Firewall ยังไม่เปิด");
        }

        /// <summary>ทำพร้อมกันหลายเครื่อง เครื่องที่ไม่สำเร็จไม่ทำให้เครื่องอื่นหยุด; error = null คือสำเร็จ</summary>
        public static (T value, Exception error)[] Each<T>(IList<Target> on, int together, Func<Target, T> work, Ctx x)
        {
            var r = new (T, Exception)[on.Count]; int done = 0; var no = new Dictionary<(string, string), string>();
            foreach (var g in on.Where(t => !t.IsLocal && !t.Linux).GroupBy(t => (t.User, t.Pass))) no[g.Key] = g.First().Refused(g.ToList());
            Parallel.For(0, on.Count, new ParallelOptions { MaxDegreeOfParallelism = together }, i =>
            {
                try { x.Check(); if (!on[i].IsLocal && !on[i].Linux && no[(on[i].User, on[i].Pass)] is string why) throw new UserError(why); r[i] = (work(on[i]), null); }
                catch (OperationCanceledException e) { r[i] = (default, x.Ct.IsCancellationRequested ? (Exception)e : new UserError("ยังไม่ได้ยืนยันลายนิ้วมือของเครื่องนี้")); }
                catch (Exception e) { r[i] = (default, e); }
                x.Say($"เสร็จ {Interlocked.Increment(ref done)} จาก {on.Count} เครื่อง");
            });
            return r;
        }
    }

    /// <summary>ปลายทางมีไฟล์ชื่อเดียวกันอยู่แล้ว และผู้ใช้ยังไม่ได้ตกลงให้เขียนทับ: ยังไม่มีอะไรถูกเขียน</summary>
    public class TakenError : UserError { public TakenError(string m) : base(m) { } }

    /// <summary>อ่านไฟล์พร้อมนับความคืบหน้าและหยุดได้กลางไฟล์ ใช้ได้ทั้งคำนวณ hash คัดลอก และ SFTP</summary>
    class Watched : FileStream
    {
        readonly Ctx _x; readonly Action<int> _read;
        public Watched(string f, Ctx x, Action<int> read = null) : base(f, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.SequentialScan) { _x = x; _read = read; }
        public override int Read(byte[] b, int at, int n) { _x.Check(); int got = base.Read(b, at, n); _read?.Invoke(got); return got; }
    }

    /// <summary>ส่งไฟล์หรือโฟลเดอร์ไปยังเครื่องอื่น: เขียนเป็นไฟล์ชั่วคราว ตรวจ SHA-256 ที่ปลายทาง แล้วจึงเปลี่ยนชื่อ ไฟล์เดิมจึงไม่มีวันค้างครึ่งเดียว</summary>
    public class Parcel
    {
        public string Source, Name; public long Bytes; public int Links;
        public readonly List<(string rel, string full, long size, DateTime when, string sha)> Files = new List<(string, string, long, DateTime, string)>(); public readonly List<string> Dirs = new List<string>();
        public string Label => $"{(Dirs.Count > 0 ? $"{Files.Count:N0} ไฟล์" : Name)} ({Util.Size(Bytes)})";

        /// <summary>อ่านต้นทางและคำนวณ hash ครั้งเดียว ใช้กับทุกเครื่อง</summary>
        public static Parcel Read(string source, Ctx x)
        {
            source = (source ?? "").Trim().Trim('"'); if (source == "" || !Path.IsPathRooted(source)) throw new UserError("เลือกไฟล์หรือโฟลเดอร์ที่จะส่ง");
            source = Path.GetFullPath(source).TrimEnd(Path.DirectorySeparatorChar); bool dir = Directory.Exists(source); if (!dir && !File.Exists(source)) throw new UserError("ไม่พบไฟล์หรือโฟลเดอร์: " + source + "\nถ้าอยู่ในไดรฟ์เครือข่าย ให้ใช้ path แบบ \\\\เครื่อง\\แชร์ เพราะโปรแกรมที่รันแบบผู้ดูแลมองไม่เห็นไดรฟ์ที่ map ไว้");
            var p = new Parcel { Source = source, Name = Path.GetFileName(source) }; if (p.Name == "" || p.Name.EndsWith(":")) throw new UserError("ส่งทั้งไดรฟ์ไม่ได้ ให้เลือกโฟลเดอร์");
            void One(FileInfo f, string rel) { x.Say("อ่าน " + rel); using (var s = new Watched(f.FullName, x)) p.Files.Add((rel, f.FullName, f.Length, f.LastWriteTimeUtc, Hash(s))); p.Bytes += f.Length; }
            void Walk(DirectoryInfo d, string rel)
            {
                x.Check(); p.Dirs.Add(rel);
                foreach (var i in d.GetFileSystemInfos().OrderBy(i => i.Name, StringComparer.Ordinal)) { var r = rel + "\\" + i.Name; if (Disk.IsLink(i)) p.Links++; else if (i is DirectoryInfo s) Walk(s, r); else One((FileInfo)i, r); }
            }
            try { if (dir) Walk(new DirectoryInfo(source), p.Name); else One(new FileInfo(source), p.Name); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { throw new UserError("อ่านต้นทางไม่ได้: " + e.Message); }
            return p;
        }
        static string Hash(Stream s) { using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(s)).Replace("-", "").ToLowerInvariant(); }

        /// <summary>ส่งไปไว้ในโฟลเดอร์ปลายทาง; over = ผู้ใช้ตกลงให้เขียนทับแล้ว</summary>
        public string Send(Target t, string dest, bool over, Ctx x, Action<long> sent = null)
        {
            dest = Dest(t.Linux, dest); var stop = Files.Select(f => f.rel).Concat(Dirs).Select(r => t.Linux ? dest + "/" + r.Replace('\\', '/') : dest + "\\" + r).FirstOrDefault(t.Linux ? LinManage.IsProtected : (Func<string, bool>)Disk.IsProtected);
            if (stop != null) throw new UserError("เป็นโฟลเดอร์หรือไฟล์ของระบบ ไม่ส่งให้: " + stop);
            if (t.Linux) ToLinux(t, dest, over, x, sent); else ToWindows(t, dest, over, x, sent); return $"{Label} ตรงกับต้นฉบับทุกไฟล์" + (Links > 0 ? $" · ข้ามลิงก์ {Links}" : "");
        }
        /// <summary>ส่งเข้าโฟลเดอร์ทำงานของโปรแกรมเอง ซึ่ง Send ไม่ยอมให้ผู้ใช้เลือก</summary>
        internal void Put(Target t, string dest, Ctx x, Action<long> sent = null) { if (t.Linux) ToLinux(t, dest, false, x, sent); else ToWindows(t, dest, false, x, sent); }
        /// <summary>รหัสของเนื้อหาทั้งชุด: ไฟล์เดียวคือ SHA-256 ของไฟล์</summary>
        public string Id => Dirs.Count == 0 ? Files[0].sha : Hash(new MemoryStream(Encoding.UTF8.GetBytes(string.Concat(Files.Select(f => f.rel + "\n" + f.sha + "\n")))));
        /// <summary>ส่งแล้วลงบันทึกรายเครื่อง; TakenError ยังไม่มีอะไรถูกเขียน จึงไม่ลงบันทึก</summary>
        public string Deliver(Target t, string dest, bool over, Ctx x, Action<long> sent = null)
        {
            void Log(string result, string info) => Audit.Add("ส่งไฟล์", t, $"{Source} → {dest} · {Label}" + (Dirs.Count == 0 ? " · SHA-256 " + Files[0].sha : "") + (over ? " · เขียนทับ" : ""), result, info); string ok;
            try { ok = Send(t, dest, over, x, sent); }
            catch (Exception e) when (!(e is TakenError)) { Log(e is OperationCanceledException && x.Ct.IsCancellationRequested ? Audit.Stop : Audit.Fail, e.Message); throw; }
            try { Log(Audit.Ok, ok); } catch (Exception e) when (e is UserError || e is IOException || e is UnauthorizedAccessException) { ok += " · แต่ลงบันทึกไม่ได้: " + e.Message; } return ok;
        }
        /// <summary>path แบบเต็ม ไม่มี / ต่อท้าย (/ ของ Linux จึงเป็นค่าว่าง)</summary>
        public static string Dest(bool linux, string d)
        {
            d = (d ?? "").Trim();
            if (linux) { if (!Regex.IsMatch(d, @"^/([^/\\\p{Cc}]+/?)*$") || d.Split('/').Any(s => s == "." || s == "..")) throw new UserError("ปลายทางบน Linux ต้องเป็น path เต็ม เช่น /opt/deploy"); return d.TrimEnd('/'); }
            d = d.Replace('/', '\\'); if (!Regex.IsMatch(d, @"^[A-Za-z]:\\([^\\:*?""<>|\p{Cc}]+\\?)*$") || d.Split('\\').Any(s => s == "." || s == ".." || s.Length > 0 && s.TrimEnd('.', ' ') != s)) throw new UserError(@"ปลายทางบน Windows ต้องเป็น path เต็ม เช่น C:\Deploy"); return d.TrimEnd('\\');
        }
        static string Few(List<string> l) => string.Join(", ", l.Take(3)) + (l.Count > 3 ? $" และอีก {l.Count - 3:N0} ไฟล์" : "");

        // ---------- Windows (SMB) ----------
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool GetDiskFreeSpaceEx(string dir, out ulong free, IntPtr total, IntPtr all);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool ReadFile(Microsoft.Win32.SafeHandles.SafeFileHandle h, IntPtr b, int n, out int got, IntPtr o);
        /// <summary>อ่านจากดิสก์ของปลายทางจริง ไม่ใช่ cache ของเครื่องนี้ (FILE_FLAG_NO_BUFFERING บังคับให้ buffer ตรงขอบ sector ซึ่ง FileStream ทำให้ไม่ได้)</summary>
        static string DiskHash(string f, Ctx x)
        {
            const int N = 1 << 20; var raw = Marshal.AllocHGlobal(N + 4096); var at = new IntPtr((raw.ToInt64() + 4095) & ~4095L); var b = new byte[N];
            try
            {
                using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, (FileOptions)0x20000000)) using (var h = SHA256.Create())
                {
                    int got; do { x.Check(); if (!ReadFile(s.SafeFileHandle, at, N, out got, IntPtr.Zero)) throw new IOException(new System.ComponentModel.Win32Exception().Message); Marshal.Copy(at, b, 0, got); h.TransformBlock(b, 0, got, null, 0); } while (got == N);
                    h.TransformFinalBlock(b, 0, 0); return BitConverter.ToString(h.Hash).Replace("-", "").ToLowerInvariant();
                }
            }
            finally { Marshal.FreeHGlobal(raw); }
        }
        void ToWindows(Target t, string dest, bool over, Ctx x, Action<long> sent)
        {
            Groups.Reach(t, 445); t.ConnectShare(); string root = t.IsLocal ? dest.Substring(0, 2) : $@"\\{t.Host}\{dest[0]}$", to = root + dest.Substring(2);
            try
            {
                if (!Directory.Exists(root + "\\")) throw new UserError($"เข้าไดรฟ์ {dest[0]}: ของ {t.Label} ไม่ได้ ไม่มีไดรฟ์นี้ หรือบัญชีไม่ใช่ Administrator ของเครื่องนั้น");
                // ผู้ใช้ทั่วไปของเครื่องนั้นอาจวางลิงก์ดักไว้ ให้ไฟล์ไปลงที่อื่นด้วยสิทธิ์ผู้ดูแล
                void Real(string dir) { for (var d = dir; d.Length > root.Length + 1; d = Path.GetDirectoryName(d)) if (Directory.Exists(d) && Disk.IsLink(new DirectoryInfo(d))) throw new UserError("ปลายทางเป็นลิงก์ไปที่อื่น ไม่ส่งให้: " + d); }
                foreach (var d in Files.Select(f => Path.GetDirectoryName(to + "\\" + f.rel)).Concat(Dirs.Select(d => to + "\\" + d)).Distinct()) Real(d);
                var folder = Files.FirstOrDefault(f => Directory.Exists(to + "\\" + f.rel)).rel ?? Dirs.FirstOrDefault(d => File.Exists(to + "\\" + d)); if (folder != null) throw new UserError("ชื่อซ้ำกับของเดิมที่เป็นคนละชนิด (ไฟล์กับโฟลเดอร์): " + folder);
                var old = Files.Where(f => File.Exists(to + "\\" + f.rel)).Select(f => f.rel).ToList(); if (old.Count > 0 && !over) throw new TakenError(Few(old));
                if (GetDiskFreeSpaceEx(root + "\\", out var free, IntPtr.Zero, IntPtr.Zero) && free < (ulong)Bytes + 100 * (ulong)Util.MB) throw new UserError($"พื้นที่ไม่พอ: ต้องใช้ {Util.Size(Bytes)} แต่เหลือ {Util.Size(free)}");
                Directory.CreateDirectory(to); foreach (var d in Dirs) Directory.CreateDirectory(to + "\\" + d);
                foreach (var f in Files)
                {
                    string end = to + "\\" + f.rel, tmp = Path.Combine(Path.GetDirectoryName(end), ".ittb-" + Guid.NewGuid().ToString("N"));
                    try
                    {
                        using (var i = new Watched(f.full, x, n => sent?.Invoke(n))) using (var o = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { i.CopyTo(o, 1 << 20); o.Flush(true); }
                        if (DiskHash(tmp, x) != f.sha) throw new UserError("ไฟล์ที่ปลายทางไม่ตรงกับต้นฉบับ: " + f.rel);
                        File.SetLastWriteTimeUtc(tmp, f.when); if (File.Exists(end)) { if (!over) throw new TakenError(f.rel); File.Replace(tmp, end, null, true); } else File.Move(tmp, end);
                    }
                    finally { if (File.Exists(tmp)) File.Delete(tmp); }
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { throw new UserError(e.Message.Trim()); }
        }

        // ---------- Linux (SFTP) ----------
        const string Lib = @"
ok() { e=$1; while [ ! -e ""$e"" ] && [ ! -L ""$e"" ]; do e=${e%/*}; [ -n ""$e"" ] || e=/; done; [ -d ""$e"" ] && [ ""$(cd -P -- ""$e"" && pwd -P)"" = ""$e"" ] || { echo ""ปลายทางเป็นลิงก์หรือไม่ใช่โฟลเดอร์ ไม่ส่งให้: $e""; exit 0; }; }
TAB=$(printf '\t'); last=-
";
        /// <summary>SFTP ใช้สิทธิ์ของผู้ใช้ที่ล็อกอิน จึงวางที่พักก่อน แล้วให้ root ตรวจและย้ายเข้าที่</summary>
        void ToLinux(Target t, string dest, bool over, Ctx x, Action<long> sent)
        {
            Groups.Reach(t, 22); var stage = Ssh.Run(t, "d=$(mktemp -d /var/tmp/ittb-XXXXXXXX) && chown \"${SUDO_USER:-$(id -un)}\" \"$d\" && echo \"$d\"", x).Trim(); if (!Regex.IsMatch(stage, @"^/var/tmp/ittb-\w+$")) throw new UserError("สร้างโฟลเดอร์ชั่วคราวไม่ได้: " + stage);
            var vars = $"S={stage}; D={Ssh.Arg(dest)}; over={(over ? 1 : 0)}{Lib}"; var list = Path.GetTempFileName();
            try
            {
                string L(string r) => r.Replace('\\', '/'); File.WriteAllText(list, string.Concat(Dirs.Select(d => $"-\t0\t{L(d)}\n")) + string.Concat(Files.Select(f => $"{f.sha}\t{new DateTimeOffset(f.when).ToUnixTimeSeconds()}\t{L(f.rel)}\n")), new UTF8Encoding(false));
                Ssh.Upload(t, new[] { (list, stage + "/list") }, x, null);
                long need = (Bytes + (Files.Count == 0 ? 0 : Files.Max(f => f.size))) / 1024 + 100 * 1024;
                var o = Ssh.Run(t, vars + $@"ok ""$D""; base=$e; for d in ""$S"" ""$base""; do a=$(df -Pk -- ""$d"" | awk 'NR==2{{print $4}}'); [ ""${{a:-0}}"" -ge {need} ] || {{ echo ""พื้นที่ไม่พอที่ $d: ต้องใช้ {need / 1024} MB แต่เหลือ $((${{a:-0}}/1024)) MB""; exit 0; }}; done
while IFS=$TAB read -r h m p; do f=$D/$p; if [ ""$h"" = - ]; then ok ""$f""; continue; fi; d=${{f%/*}}; [ ""$d"" = ""$last"" ] || ok ""$d""; last=$d
[ ! -d ""$f"" ] || {{ echo ""ชื่อซ้ำกับโฟลเดอร์เดิม: $f""; exit 0; }}; if [ -e ""$f"" ] || [ -L ""$f"" ]; then echo ""@@old	$p""; fi; done < ""$S/list""; echo ok", x, 600).Trim().Split('\n');
                var old = o.Where(l => l.StartsWith("@@old\t")).Select(l => l.Substring(6)).ToList(); if (o.Last() != "ok") throw new UserError(o.Last()); if (old.Count > 0 && !over) throw new TakenError(Few(old));
                Ssh.Upload(t, Files.Select((f, i) => (f.full, $"{stage}/{i + 1}")), x, sent);
                x.Say($"ตรวจไฟล์ที่ {t.Host}"); var end = Ssh.Run(t, vars + @"umask 022; n=0; bad() { [ -z ""$k"" ] || rm -f -- ""$k""; echo ""$1 (เขียนแล้ว $((n>0?n-1:0)) ไฟล์)""; exit 0; }
while IFS=$TAB read -r h m p; do f=$D/$p; k=; if [ ""$h"" = - ]; then ok ""$f""; w=$(mkdir -p -- ""$f"" 2>&1) || bad ""$w""; continue; fi
n=$((n+1)); d=${f%/*}; if [ ""$d"" != ""$last"" ]; then ok ""$d""; w=$(mkdir -p -- ""${d:-/}"" 2>&1) || bad ""$w""; last=$d; fi
k=$(mktemp -- ""$d/.ittb-XXXXXXXX"" 2>&1) || { w=$k; k=; bad ""$w""; }
w=$(cp -- ""$S/$n"" ""$k"" 2>&1) || bad ""$w""; [ ""$(sha256sum < ""$k"" | cut -c1-64)"" = ""$h"" ] || bad ""ไฟล์ที่ปลายทางไม่ตรงกับต้นฉบับ: $p""
if [ -f ""$f"" ] && [ ! -L ""$f"" ]; then chown --reference=""$f"" -- ""$k"" 2>/dev/null; chmod --reference=""$f"" -- ""$k""; else chmod 644 -- ""$k""; fi; touch -d ""@$m"" -- ""$k""
if [ $over = 0 ] && { [ -e ""$f"" ] || [ -L ""$f"" ]; }; then bad ""มีไฟล์เดิมเกิดขึ้นระหว่างส่ง: $p""; fi; w=$(mv -fT -- ""$k"" ""$f"" 2>&1) || bad ""$w""; rm -f -- ""$S/$n""; done < ""$S/list""; echo ok", x, 3600).Trim(); if (end != "ok") throw new UserError(end);
            }
            finally { File.Delete(list); try { Ssh.Run(t, "rm -rf -- " + stage); } catch (UserError) { } } // หลุดไปแล้ว: systemd-tmpfiles ล้าง /var/tmp ให้เอง
        }
    }
}
