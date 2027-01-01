using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace ITToolbox
{
    public class CleanItem
    {
        public string Name, Note; public string[] Paths; public bool Default;
        public CleanItem(string name, bool def, string note, params string[] paths) { Name = name; Default = def; Note = note; Paths = paths; }
    }

    public class DiskScan
    {
        public string Root; public int Skipped; public long Files;
        public Dictionary<string, long> Dirs = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        public List<FileInfo> Top = new List<FileInfo>();
        public Target Linux; public List<(string path, long size, DateTime? time)> LinuxTop;
    }

    public static class Disk
    {
        // ---------- เดินไฟล์ ----------
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)] // FILETIME เรียงแบบ 4 ไบต์
        struct FindData
        {
            public uint Attr; public long C, A, W; public uint SizeHi, SizeLo, Tag, R1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string Alt;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindFirstFile(string p, out FindData d);
        [DllImport("kernel32.dll")] static extern bool FindClose(IntPtr h);

        /// <summary>junction/symlink ชี้ไปที่อื่น (ห้ามเดินเข้า) ต่างจาก OneDrive/Dedup ที่เป็น reparse point แต่เป็นโฟลเดอร์จริง</summary>
        internal static bool IsLink(FileSystemInfo f)
        {
            if ((f.Attributes & FileAttributes.ReparsePoint) == 0) return false;
            var h = FindFirstFile(f.FullName.TrimEnd('\\'), out var d);
            if (h == new IntPtr(-1)) return true;
            FindClose(h);
            return (d.Tag & 0x20000000) != 0; // IsReparseTagNameSurrogate
        }

        public static string Norm(string p) { p = Path.GetFullPath(p); return p.Length > 3 ? p.TrimEnd('\\') : p; }

        /// <summary>ไฟล์ทั้งหมดใต้ root; โฟลเดอร์ที่เข้าไม่ได้ถูกนับใน skipped ไม่ถูกละเงียบ ๆ</summary>
        public static IEnumerable<FileInfo> Files(string root, Ctx x, Action<string> skipped)
        {
            // shortcut: path ยาวเกิน 260 ตัวอักษรถูกนับเป็น "ข้าม" ถ้าเครื่องไม่ได้เปิด LongPathsEnabled, ใช้ \\?\ ถ้าต้องครบทุกไฟล์
            if (!Directory.Exists(root)) throw new UserError("ไม่พบโฟลเดอร์หรือไม่มีสิทธิ์: " + root);
            var stack = new Stack<DirectoryInfo>(); stack.Push(new DirectoryInfo(root));
            while (stack.Count > 0)
            {
                x.Check();
                var d = stack.Pop();
                FileSystemInfo[] items;
                try { items = d.GetFileSystemInfos(); }
                catch (Exception e) when (e is UnauthorizedAccessException || e is IOException) { skipped(d.FullName); continue; }
                foreach (var i in items)
                    if (i is DirectoryInfo sub) { if (!IsLink(sub)) stack.Push(sub); }
                    else yield return (FileInfo)i;
            }
        }

        // ไฟล์ OneDrive ที่ยังไม่ดาวน์โหลดไม่ได้กินพื้นที่จริง
        static long OnDisk(FileInfo f) => ((int)f.Attributes & 0x401000) != 0 ? 0 : f.Length;

        public static DiskScan Scan(string root, Ctx x)
        {
            var r = new DiskScan { Root = Norm(root) };
            r.Dirs[r.Root] = 0;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            foreach (var f in Files(r.Root, x, _ => r.Skipped++))
            {
                long len; string p;
                try { len = OnDisk(f); p = f.DirectoryName; } catch (IOException) { r.Skipped++; continue; }
                r.Files++;
                r.Dirs[p] = (r.Dirs.TryGetValue(p, out var s) ? s : 0) + len;
                r.Top.Add(f);
                if (r.Top.Count > 20000) Trim(r);
                if (sw.ElapsedMilliseconds > 300) { x.Say($"สแกนแล้ว {r.Files:N0} ไฟล์ · {p}"); sw.Restart(); }
            }
            Trim(r);
            foreach (var kv in r.Dirs.ToList()) Grow(r, kv.Key, kv.Value);
            return r;
        }
        /// <summary>บวกขนาดเข้าโฟลเดอร์แม่ทุกชั้นจนถึง root</summary>
        static void Grow(DiskScan r, string p, long by)
        {
            while (!r.Dirs.Comparer.Equals(p, r.Root) && (p = r.Linux != null ? Lin.Dir(p) : Path.GetDirectoryName(p)) != null) r.Dirs[p] = (r.Dirs.TryGetValue(p, out var s) ? s : 0) + by;
        }
        /// <summary>แทนผลเดิมของโฟลเดอร์เดียวด้วยผลสแกนใหม่ และปรับขนาดแม่ทุกชั้น; now = null ถ้าโฟลเดอร์ถูกลบไปแล้ว</summary>
        public static void Merge(DiskScan r, string dir, DiskScan now)
        {
            bool In(string p) => p.Equals(dir, StringComparison.OrdinalIgnoreCase) || Inside(p, dir);
            r.Dirs.TryGetValue(dir, out var old); foreach (var k in r.Dirs.Keys.Where(In).ToList()) r.Dirs.Remove(k); r.Top.RemoveAll(f => In(f.FullName));
            if (now != null) { foreach (var kv in now.Dirs) r.Dirs[kv.Key] = kv.Value; r.Top.AddRange(now.Top); Trim(r); }
            Grow(r, dir, (now == null ? 0 : now.Dirs[now.Root]) - old); r.Files = 0; // จำนวนไฟล์รวมไม่รู้แล้ว จึงไม่แสดง
        }
        /// <summary>สร้างแถวใหม่จากผลสแกนล่าสุด โดยคงโฟลเดอร์ที่กางและรายการที่ติ๊กไว้</summary>
        public static void Rebuild(DiskScan r, DataTable t)
        {
            HashSet<string> Paths(Func<DataRow, bool> f) => new HashSet<string>(t.Rows.Cast<DataRow>().Where(f).Select(i => (string)i["_path"]), r.Dirs.Comparer);
            var open = Paths(i => (string)i["_arrow"] == "▼"); var tick = Paths(i => (bool)i["เลือก"]); var fresh = Children(r, r.Root); t.Rows.Clear(); foreach (DataRow i in fresh.Rows) t.ImportRow(i);
            for (int i = 0; i < t.Rows.Count; i++) { var row = t.Rows[i]; var p = (string)row["_path"]; if (tick.Contains(p)) row["เลือก"] = true; if (open.Contains(p)) Toggle(r, t, row); }
        }
        static void Trim(DiskScan r) => r.Top = r.Top.OrderByDescending(OnDisk).Take(1000).ToList();

        /// <summary>รายการในโฟลเดอร์หนึ่งชั้น ใหญ่ไปเล็ก; สัดส่วนเทียบกับพื้นที่ที่สแกนทั้งหมด</summary>
        public static DataTable Children(DiskScan r, string dir, int depth = 0, int max = int.MaxValue)
        {
            if (r.Linux != null) return Lin.Children(r, dir, depth, max);
            var t = Util.Tab("เลือก:b", "ชื่อ", "ชนิด", "ขนาด (MB):n", "สัดส่วน:n", "แก้ไขล่าสุด:d", "ตำแหน่ง", "_path", "_depth:i", "_arrow");
            double total = r.Dirs.TryGetValue(r.Root, out var s) && s > 0 ? s : 1;
            var all = new DirectoryInfo(dir).GetFileSystemInfos().Select(i => (i, size: i is FileInfo f ? OnDisk(f) : r.Dirs.TryGetValue(i.FullName, out var ds) ? ds : 0)).OrderByDescending(i => i.size).ToList();
            foreach (var (i, size) in all.Take(max))
            {
                bool dirRow = i is DirectoryInfo && !IsLink(i);
                t.Rows.Add(false, i.Name, i is FileInfo ? TypeName(i.Extension) : dirRow ? "โฟลเดอร์" : "ลิงก์", Util.Mb(size), size * 100 / total, i.LastWriteTime, i.FullName, i.FullName, depth, dirRow ? "▶" : "");
            }
            if (all.Count > max) { var rest = all.Skip(max).Sum(i => i.size); t.Rows.Add(false, $"… อีก {all.Count - max:N0} รายการที่เล็กกว่า", "", Util.Mb(rest), rest * 100 / total, DBNull.Value, "", "", depth, ""); }
            return t;
        }
        /// <summary>กาง/พับโฟลเดอร์ในตารางเดิม แถวลูกอยู่ใต้แม่ จึงไม่เสียรายการที่ติ๊กไว้</summary>
        public static void Toggle(DiskScan r, DataTable t, DataRow row)
        {
            int at = t.Rows.IndexOf(row); long depth = (long)row["_depth"];
            if ((string)row["_arrow"] == "▼") { while (at + 1 < t.Rows.Count && (long)t.Rows[at + 1]["_depth"] > depth) t.Rows.RemoveAt(at + 1); row["_arrow"] = "▶"; return; }
            if ((string)row["_arrow"] == "") return;
            foreach (DataRow c in Children(r, (string)row["_path"], (int)depth + 1, 500).Rows) { var n = t.NewRow(); n.ItemArray = c.ItemArray; t.Rows.InsertAt(n, ++at); }
            row["_arrow"] = "▼";
        }
        public static bool Inside(string path, string dir) => dir.StartsWith("/") ? path.StartsWith(dir.TrimEnd('/') + "/", StringComparison.Ordinal) : path.StartsWith(dir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
        /// <summary>หลังลบ: เอาแถวที่หายไปออก และปรับขนาดของโฟลเดอร์แม่ทุกชั้น</summary>
        public static void Removed(DiskScan r, DataTable t, List<(string path, long size)> gone)
        {
            foreach (var (p, size) in gone)
            {
                Grow(r, p, -size);
                bool In(string q) => r.Dirs.Comparer.Equals(q, p) || Inside(q, p); r.Top.RemoveAll(f => In(f.FullName)); r.LinuxTop?.RemoveAll(f => In(f.path));
                for (int i = t.Rows.Count - 1; i >= 0; i--) if (In((string)t.Rows[i]["_path"])) t.Rows.RemoveAt(i);
            }
            if (!t.Columns.Contains("_arrow")) return;
            double total = Math.Max(1, r.Dirs[r.Root]);
            foreach (DataRow i in t.Rows) { if (r.Dirs.TryGetValue((string)i["_path"], out var s)) i["ขนาด (MB)"] = Util.Mb(s); i["สัดส่วน"] = (double)i["ขนาด (MB)"] * Util.MB * 100 / total; }
        }
        public static DataTable TopFiles(DiskScan r)
        {
            if (r.Linux != null) return Lin.TopFiles(r);
            var t = Util.Tab("เลือก:b", "ชื่อ", "ชนิด", "ขนาด (MB):n", "แก้ไขล่าสุด:d", "โฟลเดอร์", "_path");
            foreach (var f in r.Top) t.Rows.Add(false, f.Name, TypeName(f.Extension), Util.Mb(OnDisk(f)), f.LastWriteTime, f.DirectoryName, f.FullName);
            return t;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEINFO { public IntPtr Icon; public int Index; public uint Attr; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string Type; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SHGetFileInfo(string p, uint attr, ref SHFILEINFO i, int size, uint flags);
        static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> Types = new System.Collections.Concurrent.ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>ชื่อชนิดไฟล์ตามที่ Windows รู้จัก เช่น ".docx · Microsoft Word Document"</summary>
        public static string TypeName(string ext) => ext == "" ? "(ไม่มีนามสกุล)" : Types.GetOrAdd(ext, e =>
        {
            var i = new SHFILEINFO(); SHGetFileInfo("x" + e, 0x80, ref i, Marshal.SizeOf(i), 0x410);
            return e.ToLowerInvariant() + (string.IsNullOrEmpty(i.Type) ? "" : " · " + i.Type);
        });

        // ---------- ไฟล์ที่เปลี่ยนแปลง ----------
        public const int MaxChanges = 50000;
        public static (DataTable files, DataTable summary, int skipped, bool capped) Changes(string root, DateTime from, DateTime to, string exts, Ctx x)
        {
            var want = new HashSet<string>((exts ?? "").Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(e => "." + e.TrimStart('*', '.')), StringComparer.OrdinalIgnoreCase);
            var t = Util.Tab("ชื่อไฟล์", "ชนิดไฟล์", "การเปลี่ยนแปลง", "ขนาด (MB):n", "แก้ไขล่าสุด:d", "สร้างเมื่อ:d", "โฟลเดอร์", "_path");
            int skipped = 0, seen = 0; bool capped = false;
            var sum = new Dictionary<string, (long n, long c, double size)>();
            foreach (var f in Files(root, x, _ => skipped++))
            {
                if (++seen % 5000 == 0) x.Say($"ตรวจ {seen:N0} ไฟล์ · พบเปลี่ยนแปลง {t.Rows.Count:N0}");
                if (want.Count > 0 && !want.Contains(f.Extension)) continue;
                DateTime w = f.LastWriteTime, c = f.CreationTime;
                bool isNew = c >= from && c <= to;
                if (!isNew && (w < from || w > to)) continue;
                if (t.Rows.Count >= MaxChanges) { capped = true; break; }
                var type = TypeName(f.Extension);
                t.Rows.Add(f.Name, type, isNew ? "สร้างใหม่" : "แก้ไข", Util.Mb(f.Length), w, c, f.DirectoryName, f.FullName);
                sum.TryGetValue(type, out var s); sum[type] = (s.n + 1, s.c + (isNew ? 1 : 0), s.size + f.Length);
            }
            t.DefaultView.Sort = "[แก้ไขล่าสุด] DESC";
            return (t, Summary(sum), skipped, capped);
        }
        public static DataTable Summary(Dictionary<string, (long n, long c, double size)> sum)
        {
            var g = Util.Tab("ชนิดไฟล์", "จำนวน:i", "สร้างใหม่:i", "แก้ไข:i", "ขนาดรวม (MB):n");
            foreach (var kv in sum.OrderByDescending(k => k.Value.n)) g.Rows.Add(kv.Key, kv.Value.n, kv.Value.c, kv.Value.n - kv.Value.c, Util.Mb(kv.Value.size));
            return g;
        }

        // ---------- ย้อนไฟล์จาก Volume Shadow Copy ----------
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CopyFile(string from, string to, bool failIfExists);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool GetVolumeNameForVolumeMountPoint(string root, System.Text.StringBuilder name, int len);

        /// <summary>เวอร์ชันก่อนหน้าของไฟล์ในจุดสำรองของ Windows; เวอร์ชันที่เหมือนกันหลายจุดแสดงครั้งเดียว (snaps = จำนวนจุดสำรองของไดรฟ์นี้)</summary>
        public static (DataTable table, int snaps) Versions(string file)
        {
            if (!Regex.IsMatch(file, @"^[A-Za-z]:\\")) throw new UserError("ดูเวอร์ชันก่อนหน้าได้เฉพาะไฟล์ของเครื่องนี้");
            var t = Util.Tab("แก้ไขเมื่อ:d", "จุดสำรองเมื่อ:d", "ขนาด (MB):n", "_src"); var vol = new System.Text.StringBuilder(100); GetVolumeNameForVolumeMountPoint(file.Substring(0, 3), vol, vol.Capacity);
            var snaps = Wmi.Q(new Target(), "SELECT DeviceObject,VolumeName,InstallDate FROM Win32_ShadowCopy").Where(o => Wmi.S(o, "VolumeName").Equals(vol.ToString(), StringComparison.OrdinalIgnoreCase)).OrderByDescending(o => Wmi.T(o, "InstallDate")).ToList();
            var seen = new HashSet<(long, long)>(); if (File.Exists(file)) { var f = new FileInfo(file); seen.Add((f.LastWriteTimeUtc.ToFileTimeUtc(), f.Length)); }
            foreach (var o in snaps)
            {
                var src = Wmi.S(o, "DeviceObject") + file.Substring(2); var h = FindFirstFile(src, out var d); if (h == new IntPtr(-1)) continue; FindClose(h);
                long w = d.W, size = ((long)d.SizeHi << 32) + d.SizeLo; if ((d.Attr & 0x10) != 0 || !seen.Add((w, size))) continue;
                t.Rows.Add(DateTime.FromFileTimeUtc(w).ToLocalTime(), Util.Db(Wmi.T(o, "InstallDate")), Util.Mb(size), src);
            }
            return (t, snaps.Count);
        }
        /// <summary>replace = เขียนทับไฟล์ปัจจุบันหลังเก็บสำเนาไว้ใน backupDir; ไม่เช่นนั้นวางเป็นไฟล์ใหม่ข้างกัน คืนค่า path ที่ได้</summary>
        public static string Restore(string src, string file, DateTime when, bool replace, string backupDir)
        {
            void Copy(string a, string b, bool isNew) { if (!CopyFile(a, b, isNew)) throw new UserError($"คัดลอกไม่ได้: {b}\n{new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()).Message}"); }
            if (replace) { if (File.Exists(file)) Copy(file, Path.Combine(backupDir, Path.GetFileName(file)), true); Copy(src, file, false); return file; }
            var to = Path.Combine(Path.GetDirectoryName(file), $"{Path.GetFileNameWithoutExtension(file)} ({when:yyyy-MM-dd HHmmss}){Path.GetExtension(file)}"); Copy(src, to, true); return to;
        }

        // ---------- ลบไฟล์ ----------
        /// <summary>true = ห้ามลบ: โฟลเดอร์ระบบ, root ของไดรฟ์, โฟลเดอร์หลักของโปรแกรม/ผู้ใช้</summary>
        public static bool IsProtected(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || path.IndexOfAny(new[] { '*', '?' }) >= 0) return true;
            string p;
            try { p = Path.GetFullPath(path).TrimEnd('\\'); } catch { return true; }
            if (Regex.IsMatch(p, @"~\d")) return true; // ชื่อย่อ 8.3 เช่น PROGRA~1 ตรวจเทียบไม่ได้
            p = Regex.Replace(p, @"^\\\\[^\\]+\\([A-Za-z])\$", "$1:");
            if (!Regex.IsMatch(p, @"^[A-Za-z]:\\.")) return true;
            var rel = p.Substring(3).ToLowerInvariant();
            if (Regex.IsMatch(rel, @"^(windows|recovery|boot|efi|system volume information|\$[^\\]*|program files( \(x86\))?\\(windowsapps|windows defender|common files\\microsoft shared)|programdata\\microsoft(?!\\windows\\start menu\\programs\\.+\.lnk$))(\\|$)")) return true; // ยกเว้นไฟล์ shortcut ใน Start Menu ซึ่งโปรแกรมที่ถอนแล้วทิ้งไว้
            if (Regex.IsMatch(rel, @"^(program files( \(x86\))?(\\common files)?|programdata|users(\\[^\\]+(\\appdata(\\(local|locallow|roaming)(\\(programs|microsoft|temp|packages))?)?)?)?|pagefile\.sys|hiberfil\.sys|swapfile\.sys|bootmgr|bootnxt)$")) return true;
            var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            return p.Equals(win, StringComparison.OrdinalIgnoreCase) || p.StartsWith(win + "\\", StringComparison.OrdinalIgnoreCase);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] // โปรแกรม build เป็น x64 เท่านั้น (x86 ต้องใช้ Pack=1)
        struct SHFILEOPSTRUCT { public IntPtr Hwnd; public uint Func; public string From, To; public ushort Flags; public int Aborted; public IntPtr Map; public string Title; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHFileOperation(ref SHFILEOPSTRUCT o);
        static void Recycle(string path)
        {
            var o = new SHFILEOPSTRUCT { Func = 3, From = Path.GetFullPath(path) + "\0", Flags = 0x40 | 0x10 | 0x4 | 0x400 }; // ALLOWUNDO | NOCONFIRMATION | SILENT | NOERRORUI
            int e = SHFileOperation(ref o);
            if (e != 0 || o.Aborted != 0 || File.Exists(path) || Directory.Exists(path)) throw new IOException($"ลบไม่ได้ อาจถูกใช้งานอยู่หรือไม่มีสิทธิ์ (รหัส 0x{e:X})");
        }

        /// <summary>โฟลเดอร์ OneDrive ของทุกคนที่ล็อกอินอยู่ (โปรแกรมอาจรันด้วยบัญชีผู้ดูแลคนละคนกับเจ้าของไฟล์)</summary>
        public static List<string> OneDrives()
        {
            var r = new List<string>(); // shortcut: ไม่รวมคลัง SharePoint ที่ซิงก์ไว้นอกโฟลเดอร์ OneDrive, อ่านเพิ่มจาก ScopeIdToMountPointPathCache เมื่อมีคนใช้
            foreach (var u in Registry.Users.GetSubKeyNames())
                using (var k = Registry.Users.OpenSubKey(u + @"\Software\Microsoft\OneDrive\Accounts"))
                    foreach (var a in k?.GetSubKeyNames() ?? new string[0]) using (var i = k.OpenSubKey(a)) if (i?.GetValue("UserFolder") is string f && f != "") r.Add(f.TrimEnd('\\'));
            return r;
        }
        /// <summary>ลบแล้วกระทบไฟล์ใน OneDrive หรือไม่ (อยู่ข้างใน เป็นตัวโฟลเดอร์เอง หรือเป็นแม่ของมัน)</summary>
        public static bool Synced(string path, List<string> drives) => drives.Any(o => path.Equals(o, StringComparison.OrdinalIgnoreCase) || Inside(path, o) || Inside(o, path));

        /// <summary>เครื่องนี้ส่งเข้าถังรีไซเคิล; เครื่องอื่นผ่าน network ลบถาวร</summary>
        public static void Delete(string path)
        {
            if (IsProtected(path)) throw new UserError("ป้องกันไว้ ไม่อนุญาตให้ลบ: " + path);
            if (Directory.Exists(path))
            {
                if (IsLink(new DirectoryInfo(path))) Directory.Delete(path, false); // ลบเฉพาะตัวลิงก์ ไม่แตะปลายทาง
                else Recycle(path);
            }
            else if (File.Exists(path)) Recycle(path);
        }

        // ---------- ไฟล์ขยะ ----------
        public static readonly CleanItem[] Junk = {
            new CleanItem("Temp ของ Windows", true, @"C:\Windows\Temp", @"Windows\Temp"),
            new CleanItem("Temp ของผู้ใช้ทุกคน", true, @"AppData\Local\Temp", @"Users\*\AppData\Local\Temp"),
            new CleanItem("รายงานข้อผิดพลาด (WER)", true, "ไฟล์รายงานโปรแกรมล่มที่ส่งแล้ว/รอส่ง", @"ProgramData\Microsoft\Windows\WER\ReportArchive", @"ProgramData\Microsoft\Windows\WER\ReportQueue", @"Users\*\AppData\Local\Microsoft\Windows\WER"),
            new CleanItem("แคชเบราว์เซอร์ Edge / Chrome / Firefox", true, "ไม่ลบรหัสผ่าน ประวัติ หรือ cookie", @"Users\*\AppData\Local\Microsoft\Edge\User Data\*\Cache\Cache_Data", @"Users\*\AppData\Local\Google\Chrome\User Data\*\Cache\Cache_Data", @"Users\*\AppData\Local\Mozilla\Firefox\Profiles\*\cache2\entries"),
            new CleanItem("Crash dump", false, "อย่าลบถ้ากำลังวิเคราะห์จอฟ้า/โปรแกรมล่ม", @"Users\*\AppData\Local\CrashDumps", @"Windows\Minidump"),
            new CleanItem("แคชดาวน์โหลด Windows Update", false, "Windows จะดาวน์โหลดใหม่ถ้ายังติดตั้งไม่เสร็จ", @"Windows\SoftwareDistribution\Download"),
            new CleanItem("ถังรีไซเคิล (ทุกผู้ใช้)", false, "กู้คืนไม่ได้หลังลบ · อายุไฟล์นับจากวันที่แก้ไขเดิม", @"$Recycle.Bin\*"),
        };

        public static IEnumerable<string> Expand(string root, string pattern)
        {
            IEnumerable<string> cur = new[] { root + "\\" };
            foreach (var seg in pattern.Split('\\'))
                cur = cur.SelectMany(d =>
                {
                    if (seg != "*") return new[] { Path.Combine(d, seg) };
                    try { return new DirectoryInfo(d).GetDirectories().Where(i => !IsLink(i)).Select(i => i.FullName).ToArray(); } catch { return new string[0]; }
                }).ToList();
            return cur.Where(p => Directory.Exists(p) && !IsLink(new DirectoryInfo(p)));
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string p, uint access, uint share, IntPtr sec, uint mode, uint flags, IntPtr like);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern uint GetFinalPathNameByHandle(SafeFileHandle h, System.Text.StringBuilder p, int len, uint flags);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetFileInformationByHandle(SafeFileHandle h, int kind, byte[] data, int size);
        static IOException Last() => new IOException(new System.ComponentModel.Win32Exception().Message);
        static SafeFileHandle Open(string p, uint access, bool follow) { var h = CreateFile(p, access, 7, IntPtr.Zero, 3, follow ? 0x02000000u : 0x02200000u, IntPtr.Zero); return h.IsInvalid ? throw Last() : h; }
        static string Real(SafeFileHandle h) { var b = new System.Text.StringBuilder(32768); return GetFinalPathNameByHandle(h, b, b.Capacity, 0) == 0 ? throw Last() : b.ToString(); }
        /// <summary>ลบไฟล์หรือโฟลเดอร์ว่าง เฉพาะเมื่อของที่เปิดได้อยู่ที่ real จริง: ผู้ใช้สลับโฟลเดอร์ใน Temp เป็นลิงก์ระหว่างลบได้ และการลบด้วยชื่อจะตามลิงก์ออกไปนอก Temp</summary>
        static void Erase(string path, string real, bool readOnly)
        {
            using (var h = Open(path, readOnly ? 0x10180u : 0x10080u, false)) // DELETE และอ่าน/เขียน attribute
            {
                if (!Real(h).Equals(real, StringComparison.OrdinalIgnoreCase)) throw new IOException("ถูกย้ายไปที่อื่น: " + path);
                var normal = new byte[40]; normal[32] = 0x80; if (readOnly && !SetFileInformationByHandle(h, 0, normal, 40) || !SetFileInformationByHandle(h, 4, new byte[] { 1 }, 1)) throw Last(); // 0 = FileBasicInfo, 4 = FileDispositionInfo
            }
        }

        /// <summary>วัดหรือลบไฟล์ขยะที่เก่ากว่า days วัน; ไฟล์ที่ถูกใช้งานอยู่จะข้ามและนับไว้</summary>
        public static (long bytes, int files, int locked) Clean(string root, CleanItem item, int days, bool delete, Ctx x)
        {
            long bytes = 0; int files = 0, locked = 0;
            var limit = DateTime.Now.AddDays(-days);
            foreach (var dir in item.Paths.SelectMany(p => Expand(root, p)))
            {
                var top = Path.Combine(root + "\\", dir.Substring(root.Length).Trim('\\').Split('\\')[0]); string real = ""; // ชั้นแรก เช่น C:\Users: ผู้ใช้ทั่วไปสลับไม่ได้ แต่ผู้ดูแลอาจย้ายไปไดรฟ์อื่นด้วย junction
                if (delete) try { using (var h = Open(top, 0x80, true)) real = Real(h); } catch (IOException) { locked++; continue; }
                void Gone(FileSystemInfo i, bool ro) => Erase(i.FullName, real + i.FullName.Substring(top.Length), ro);
                foreach (var f in Files(dir, x, _ => locked++))
                {
                    try
                    {
                        if (f.LastWriteTime > limit || (f.CreationTime > limit && days > 0) || f.Name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                        long len = f.Length;
                        if (delete) Gone(f, f.IsReadOnly);
                        bytes += len; files++;
                        if (files % 500 == 0) x.Say($"{(delete ? "ลบแล้ว" : "ตรวจพบ")} {files:N0} ไฟล์ · {Util.Size(bytes)}");
                    }
                    catch (Exception e) when (e is UnauthorizedAccessException || e is IOException) { locked++; }
                }
                if (delete) RemoveEmpty(new DirectoryInfo(dir), limit, true, Gone);
            }
            return (bytes, files, locked);
        }
        static void RemoveEmpty(DirectoryInfo d, DateTime limit, bool top, Action<FileSystemInfo, bool> gone)
        {
            try
            {
                var created = d.CreationTime;
                foreach (var s in d.GetDirectories()) if (!IsLink(s)) RemoveEmpty(s, limit, false, gone);
                if (!top && created < limit && d.GetFileSystemInfos().Length == 0) gone(d, (d.Attributes & FileAttributes.ReadOnly) != 0);
            }
            catch (Exception e) when (e is UnauthorizedAccessException || e is IOException) { }
        }
    }
}
