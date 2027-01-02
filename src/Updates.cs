using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace ITToolbox
{
    /// <summary>อัปเดตหนึ่งรายการ: ไดรเวอร์ ระบบ หรือแอป</summary>
    public class Upd
    {
        public string Kind, Name, Id = "", From = "", To = "", Need, What = "", About = "", Why = "", Reboot = "", Undo = "", Url = "", Log = "", Via, Uid = "", Warn = ""; public double SizeMb; public bool Feature; [System.Runtime.Serialization.IgnoreDataMember] public object Tag;
        public const string Must = "จำเป็น", Should = "แนะนำ", IfNeeded = "เลือกได้";
    }

    /// <summary>ตรวจ อัปเดต และย้อนกลับ ผ่านช่องทางของระบบเอง: Windows Update, winget, DISM และ apt/dnf</summary>
    public static class Updates
    {
        // ---------- ใช้ร่วมกัน ----------
        static readonly List<(Regex rx, string kind, string what)> LinuxKb = LoadKb(0), WindowsKb = LoadKb(1);
        static List<(Regex, string, string)> LoadKb(int part)
        {
            using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("UpdateKb.txt")))
                return Regex.Split(r.ReadToEnd(), "^## Windows.*$", RegexOptions.Multiline)[part].Split('\n').Select(l => l.Trim()).Where(l => l != "" && l[0] != '#').Select(l => Regex.Match(l, @"^(.*)\|([dsa])\|([^|]*)$")).Select(m => (new Regex(m.Groups[1].Value, RegexOptions.IgnoreCase), m.Groups[2].Value == "d" ? "ไดรเวอร์" : m.Groups[2].Value == "s" ? "ระบบ" : "แอป", m.Groups[3].Value)).ToList();
        }
        public static (string kind, string what) Lookup(string name, bool linux = false) => (linux ? LinuxKb : WindowsKb).Where(k => k.rx.IsMatch(name)).Select(k => (k.kind, k.what)).DefaultIfEmpty(("", "")).First();
        /// <summary>คำอธิบายของแอป winget: ลองจากรหัสก่อน แล้วจากชื่อ (กฎของไดรเวอร์กว้างเกินไปสำหรับชื่อแอป)</summary>
        public static string App(params string[] names) => names.SelectMany(n => WindowsKb.Where(k => k.kind != "ไดรเวอร์" && k.rx.IsMatch(n))).Select(k => k.what).FirstOrDefault() ?? "";

        public static (List<Upd> list, string note) Find(Target t, Ctx x)
        {
            if (t.Linux) return LinUpdates.Find(t, x); if (!t.IsLocal) { var r = Remote.Ok(Remote.Do(t, new Order { Kind = "find" }, null, x)); return (r.Updates, r.Text); } var list = new List<Upd>(); var notes = new List<string>();
            try { list.AddRange(WindowsUpdate(x, notes)); } catch (UserError e) { notes.Add(e.Message); }
            if (System.Security.Principal.WindowsIdentity.GetCurrent().IsSystem) notes.Add("แอป (winget) ตรวจได้เฉพาะเมื่อเปิด IT Toolbox ที่เครื่องนั้น"); // winget ติดตั้งรายผู้ใช้
            else try { list.AddRange(Winget.Upgrades(x)); } catch (UserError e) { notes.Add(e.Message); }
            notes.AddRange(list.Select(u => u.Warn).Where(w => w != "").Distinct()); return (list, string.Join("\n\n", notes));
        }
        /// <summary>พบกับ KB5137295 (ธ.ค. 2026): .NET ไม่ผ่านการตรวจสิทธิ์ ESU ตอนรีสตาร์ต และ Windows ย้อนกลับรายเดือนที่ลงรอบเดียวกันไปด้วย; เตือนแต่ไม่ห้าม เพราะรุ่นที่ไม่ใช่ Evaluation อาจลงได้</summary>
        internal const string Net2016 = "Server 2016: อัปเดต .NET อาจถูก Windows ย้อนกลับหลังรีสตาร์ต (0x800F0922) อย่าลงพร้อมอัปเดตรายเดือน ให้ลงรายเดือนและรีสตาร์ตก่อน";
        internal static string Warn(int build, string title) => build == 14393 && title.Contains(".NET Framework") ? Net2016 : "";
        static readonly string[] Order = { Upd.Must, Upd.Should, Upd.IfNeeded };
        public static DataTable Table(List<Upd> list)
        {
            var t = Util.Tab("เลือก:b", "ชนิด", "รายการ", "เวอร์ชันเดิม", "เวอร์ชันใหม่", "ความจำเป็น", "ทำหน้าที่", "ขนาด (MB):n", "_i:i");
            foreach (var u in list.OrderBy(u => Array.IndexOf(Order, u.Need)).ThenBy(u => u.Kind).ThenBy(u => u.Name, StringComparer.OrdinalIgnoreCase)) t.Rows.Add(false, u.Kind, u.Name, u.From, u.To, u.Need, u.What, u.SizeMb > 0 ? (object)Math.Round(u.SizeMb, 4) : DBNull.Value, list.IndexOf(u));
            if (!list.Any(u => u.SizeMb > 0)) t.Columns.Remove("ขนาด (MB)"); return t;
        }
        /// <summary>หน้ารายละเอียด: ช่องว่างจะไม่แสดง ลิงก์แสดงเป็นปุ่ม</summary>
        public static DataTable Detail(Target t, Upd u, Ctx x)
        {
            string log = ""; try { log = t.Linux ? LinUpdates.Changelog(t, u, x) : u.Via == "winget" ? Winget.Show(u, x) : ""; } catch (UserError e) { log = "อ่านรายการแก้ไขไม่ได้: " + e.Message; }
            var r = Util.Tab("รายการ", "ทำหน้าที่", "คำอธิบายจากผู้พัฒนา", "เวอร์ชัน", "ความจำเป็น", "รีสตาร์ต", "ย้อนกลับ", "มีอะไรเปลี่ยน", "หน้าดาวน์โหลด");
            r.Rows.Add(u.Name, u.What, u.About, u.From == "" ? u.To : $"{u.From}  →  {u.To}", $"{u.Need}: {u.Why}", u.Reboot, u.Undo, log, u.Url); return r;
        }
        /// <summary>อัปเดตหลายรายการของ Windows คืนผลรายตัว; ส่วน Linux ใช้ LinUpdates.Prepare/Apply เพราะต้องคำนวณแพ็กเกจที่พ่วงมาด้วย</summary>
        public static DataTable Install(Target t, List<Upd> pick, Ctx x)
        {
            var r = Util.Tab("ผล", "รายการ", "รายละเอียดผล", "_log"); if (!t.IsLocal) return Remote.Fill(r, Remote.Ok(Remote.Do(t, new Order { Kind = "update", Ids = pick.Select(u => u.Uid).ToList() }, null, x)).Rows);
            foreach (var u in pick.OrderBy(u => u.Via == "winget" ? 0 : u.Feature ? 2 : 1)) // ข้ามรุ่นต้องเป็นตัวสุดท้ายก่อนรีสตาร์ต
            {
                x.Check(); x.Say("อัปเดต " + u.Name);
                try { r.Rows.Add("สำเร็จ", u.Name, u.Via == "winget" ? Winget.Upgrade(u, x) : InstallWu(u, x), u.Log); } catch (Exception e) when (e is UserError || e is COMException) { r.Rows.Add("ไม่สำเร็จ", u.Name, e is COMException c ? WuError(c) : e.Message, u.Log); }
            }
            return r;
        }

        internal static bool BootNeeded() { try { dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.SystemInfo", true)); return (bool)s.RebootRequired; } catch (COMException) { return false; } }
        /// <summary>เครื่องอื่นสั่งมา: ค้นใหม่ แล้วติดตั้งตามรหัสที่เลือกไว้</summary>
        public static DataTable InstallIds(List<string> ids, Ctx x)
        {
            var pick = WindowsUpdate(x).Where(u => ids.Contains(u.Uid)).ToList(); var r = Install(new Target(), pick, x);
            if (pick.Count < ids.Count) r.Rows.Add("ไม่สำเร็จ", $"อีก {ids.Count - pick.Count} รายการ", "Windows Update ไม่เสนอรายการนี้แล้ว กดตรวจสอบใหม่", ""); return r;
        }

        // ---------- Windows Update ----------
        /// <summary>อัปเดตข้ามรุ่น เช่น "Windows 11, version 26H2" ไม่ใช่อัปเดตรายเดือน "2026-12 Cumulative Update for Windows 11, version 26H2"</summary>
        internal static bool IsFeature(string title) => Regex.IsMatch(title, @"^(Feature update to )?Windows 1\d,? version \d\dH\d\b", RegexOptions.IgnoreCase);
        static dynamic Com(string id) => Activator.CreateInstance(Type.GetTypeFromProgID(id) ?? throw new UserError("Windows เครื่องนี้ไม่มี " + id));
        static string WuError(COMException e) => WuError((uint)e.ErrorCode, e.Message.Trim());
        internal static string WuError(uint code, string other) => (code == 0x80070422 ? "บริการ Windows Update ถูกปิดไว้ (เปิดที่ services.msc > Windows Update)" : code == 0x80240016 ? "Windows กำลังติดตั้งอัปเดตอื่นหรือรอรีสตาร์ต ลองใหม่หลังรีสตาร์ต" : other) + $" (0x{code:X8})";
        /// <summary>ระหว่างที่ตั้งหยุดอัปเดตไว้ Windows Update ตอบเหมือนไม่มีอัปเดต ต้องบอกเอง; ends = เวลาสิ้นสุด (UTC) จาก Registry</summary>
        internal static string Paused(IEnumerable<string> ends, DateTime now)
        {
            var end = ends.Select(e => DateTime.TryParse(e, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var d) ? d : DateTime.MinValue).DefaultIfEmpty().Max();
            return end <= now ? "" : $"เครื่องนี้ตั้งหยุดอัปเดตไว้ถึง {end.ToLocalTime():yyyy-MM-dd} จึงอาจไม่แสดงอัปเดตรายเดือนและรุ่นใหม่ เปิด Settings > Windows Update แล้วกด Resume updates ก่อนตรวจสอบใหม่";
        }
        static List<Upd> WindowsUpdate(Ctx x, List<string> notes = null)
        {
            var list = new List<Upd>(); int.TryParse(new Reg(new Target()).Str(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuildNumber"), out int build); var reg = new Reg(new Target()); var paused = Paused(new[] { "PauseUpdatesExpiryTime", "PauseQualityUpdatesEndTime", "PauseFeatureUpdatesEndTime" }.Select(n => reg.Str(@"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings", n)), DateTime.UtcNow); if (paused != "") notes?.Add(paused); x.Say("ถาม Windows Update (อาจใช้เวลา 1 ถึง 3 นาที)");
            try
            {
                dynamic s = Com("Microsoft.Update.Session"); s.ClientApplicationID = "IT Toolbox"; const string all = "IsInstalled=0 and IsHidden=0"; dynamic q = s.CreateUpdateSearcher(), found; // ไดรเวอร์และอัปเดตเสริมเป็น OptionalInstallation ซึ่งปกติไม่ถูกค้น
                try { found = q.Search($"{all} and DeploymentAction='Installation' or {all} and DeploymentAction='OptionalInstallation'").Updates; }
                catch (COMException e) when ((uint)e.ErrorCode == 0x80240032) { found = q.Search(all).Updates; notes?.Add("Windows รุ่นนี้ค้นหาอัปเดตเสริมและไดรเวอร์ผ่านโปรแกรมไม่ได้ จึงแสดงเฉพาะอัปเดตหลัก"); } // Server 2016 ไม่รู้จัก OptionalInstallation
                var mine = (int)found.Count > 0 ? Drivers(new Target()) : null;
                for (int i = 0; i < (int)found.Count; i++)
                {
                    dynamic u = found.Item(i); string title = u.Title, sev = u.MsrcSeverity ?? ""; bool drv = (int)u.Type == 2; var cats = new List<string>(); foreach (dynamic c in u.Categories) cats.Add((string)c.Name); var urls = new List<string>(); foreach (var m in u.MoreInfoUrls) urls.Add((string)m); var kbs = new List<string>(); foreach (var k in u.KBArticleIDs) kbs.Add((string)k);
                    bool sec = sev != "" || cats.Any(c => c.StartsWith("Security") || c.StartsWith("Critical")), def = cats.Contains("Definition Updates"); var (kind, what) = Lookup(title); bool early = title.Contains("Preview"); int boot = (int)u.InstallationBehavior.RebootBehavior;
                    var o = new Upd
                    {
                        Kind = drv ? "ไดรเวอร์" : kind == "แอป" ? "แอป" : "ระบบ", Name = title, Via = "wu", Uid = (string)u.Identity.UpdateID, Tag = u, SizeMb = (decimal)u.MaxDownloadSize == (decimal)u.MinDownloadSize ? (double)(decimal)u.MaxDownloadSize / Util.MB : 0, /* ค่าสูงสุดรวมไฟล์ที่เครื่องนี้ไม่ได้โหลด (Defender ขึ้น 1.49 GB) จึงแสดงเฉพาะขนาดที่แน่นอน */ About = u.Description ?? "", What = what, Need = drv || early ? Upd.IfNeeded : sec || def ? Upd.Must : Upd.Should, Id = kbs.Count > 0 ? "KB" + kbs[0] : "",
                        To = kbs.Count > 0 ? "KB" + kbs[0] : Regex.Match(title, @"\d+(\.\d+)+").Value, Why = drv ? "ถ้าอุปกรณ์ทำงานปกติ ไม่ต้องรีบอัปเดต" : early ? "รุ่นทดลองของอัปเดตเดือนถัดไป รอรุ่นจริงได้" : sec ? "แก้ช่องโหว่ความปลอดภัย" + (sev != "" ? $" ระดับ {sev}" : "") : def ? "ใช้ตรวจจับภัยคุกคามใหม่" : "แก้ข้อผิดพลาดหรือเพิ่มความสามารถ",
                        Reboot = boot == 0 ? "ไม่ต้อง" : boot == 1 ? "ต้องรีสตาร์ต" : "อาจต้องรีสตาร์ต", Undo = drv ? "ได้ ที่หัวข้อ \"ไดรเวอร์ในเครื่อง\"" : def ? "ไม่ได้" : "ถอนออกได้ที่หัวข้อ \"ประวัติและย้อนกลับ\" ถ้า Windows อนุญาต",
                        Url = urls.Concat(new[] { (string)(u.SupportUrl ?? "") }).FirstOrDefault(l => l.StartsWith("http")) ?? ""
                    };
                    o.Warn = Warn(build, title); if (o.Warn != "") o.Why += " · " + o.Warn; if (kbs.Count > 0 && !def && !drv) o.Url = "https://support.microsoft.com/help/" + kbs[0];
                    if (IsFeature(title)) { o.Feature = true; o.Kind = "รุ่นใหม่"; o.To = Regex.Match(title, @"\d\dH\d").Value; o.From = Sys.Release(new Target()); o.Need = Upd.Should; o.What = "เปลี่ยน Windows เป็นรุ่นใหม่"; o.Why = "รุ่นเก่าจะหยุดได้รับอัปเดตความปลอดภัยเมื่อหมดอายุ สำรองข้อมูลก่อน"; o.Reboot = "ต้องรีสตาร์ต"; o.Undo = "ถอนออกได้ที่หัวข้อ \"ประวัติและย้อนกลับ\" ถ้า Windows อนุญาต หรือใช้ Settings > System > Recovery > Go back ถ้ายังมีให้"; }
                    if (drv)
                    {
                        string hw = u.DriverHardwareID ?? ""; var cur = mine.FirstOrDefault(d => d.HardwareId.Equals(hw, StringComparison.OrdinalIgnoreCase)); o.From = cur?.Version ?? ""; o.About = $"{u.DriverManufacturer} · {u.DriverModel} · ลงวันที่ {(DateTime)u.DriverVerDate:yyyy-MM-dd}" + (cur != null ? $"\nใช้กับอุปกรณ์: {cur.Device}" : ""); o.Url = Catalog(hw); if (what == "") o.What = ClassName((string)u.DriverClass);
                    }
                    list.Add(o);
                }
            }
            catch (COMException e) { throw new UserError("ถาม Windows Update ไม่ได้: " + WuError(e)); }
            return list;
        }
        static string InstallWu(Upd u, Ctx x)
        {
            dynamic up = u.Tag; dynamic s = Com("Microsoft.Update.Session"); s.ClientApplicationID = "IT Toolbox"; dynamic c = Com("Microsoft.Update.UpdateColl"); if (!(bool)up.EulaAccepted) up.AcceptEula(); c.Add(up);
            if (!(bool)up.IsDownloaded) { x.Say("ดาวน์โหลด " + u.Name); dynamic d = s.CreateUpdateDownloader(); d.Updates = c; int dr = (int)d.Download().ResultCode; if (dr != 2 && dr != 3) throw new UserError("ดาวน์โหลดไม่สำเร็จ"); }
            x.Check(); x.Say("ติดตั้ง " + u.Name); dynamic n = s.CreateUpdateInstaller(); n.Updates = c; dynamic r = n.Install(); int code = (int)r.ResultCode; if (code != 2 && code != 3) throw new UserError(WuError((uint)(int)r.GetUpdateResult(0).HResult, "ติดตั้งไม่สำเร็จ"));
            // Microsoft: ถ้าไม่ Commit อัปเดตข้ามรุ่นจะไม่ถูกทำให้เสร็จตอนรีสตาร์ต และเรียกได้ครั้งเดียวก่อนรีสตาร์ต (IUpdateInstaller4::Commit)
            if (u.Feature && (bool)r.RebootRequired) try { n.Commit(0); } catch (Exception e) when (e is COMException || e is Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { throw new UserError("ติดตั้งแล้ว แต่ตั้งให้เปลี่ยนรุ่นตอนรีสตาร์ตไม่ได้\nเปิด Settings > Windows Update แล้วกด Restart now จากหน้านั้น\n" + e.Message); }
            return (bool)r.RebootRequired ? "ติดตั้งแล้ว ต้องรีสตาร์ตเครื่องจึงจะมีผล" : "ติดตั้งแล้ว";
        }

        // ---------- ประวัติและย้อนกลับ ----------
        /// <summary>_undo ว่าง = ย้อนไม่ได้; ค่าอื่นคือข้อมูลที่ Undo ต้องใช้</summary>
        public static DataTable HistoryTable() => Util.Tab("เมื่อ:d", "ช่องทาง", "รายการ", "เปลี่ยนแปลง", "ผล", "ย้อนกลับได้", "หมายเหตุ", "_undo");
        public static DataTable History(Target t, Ctx x)
        {
            if (t.Linux) return LinUpdates.History(t, x); var r = HistoryTable(); if (!t.IsLocal) { Remote.Fill(r, Remote.Ok(Remote.Do(t, new Order { Kind = "history" }, null, x)).Rows).DefaultView.Sort = "[เมื่อ] DESC"; foreach (var a in r.Select("_undo LIKE 'app*'")) { a["ย้อนกลับได้"] = "ไม่"; a["หมายเหตุ"] = "ย้อนได้เมื่อเปิด IT Toolbox ที่เครื่องนั้น"; a["_undo"] = ""; } return r; } x.Say("อ่านประวัติอัปเดต");
            foreach (var h in Winget.Records()) r.Rows.Add(h.time, "แอป (winget)", h.name, $"{h.from} → {h.to}", "สำเร็จ", h.last ? "ใช่" : "ไม่", h.last ? $"ติดตั้งเวอร์ชัน {h.from} ทับ" : "มีการเปลี่ยนเวอร์ชันหลังจากนี้แล้ว", h.last ? "app\t" + h.id + "\t" + h.name + "\t" + h.to + "\t" + h.from : "");
            foreach (var p in Dism(x)) r.Rows.Add(Util.Db(p.time), "Windows (DISM)", p.name, p.kb, p.state == "Installed" ? "สำเร็จ" : "รอรีสตาร์ต", p.state == "Installed" ? "อาจได้" : "ไม่", p.state == "Installed" ? "ถอนอัปเดตออก ต้องรีสตาร์ต; Windows อาจปฏิเสธถ้าเป็นส่วนถาวร" : "รีสตาร์ตเครื่องก่อน", p.state == "Installed" ? "kb\t" + p.id : "");
            try
            {
                dynamic q = ((dynamic)Com("Microsoft.Update.Session")).CreateUpdateSearcher(); int n = Math.Min((int)q.GetTotalHistoryCount(), 300);
                if (n > 0) foreach (dynamic h in q.QueryHistory(0, n)) { int res = (int)h.ResultCode; r.Rows.Add(DateTime.SpecifyKind((DateTime)h.Date, DateTimeKind.Utc).ToLocalTime(), "Windows Update", (string)h.Title, (int)h.Operation == 2 ? "ถอนออก" : "ติดตั้ง", res == 2 || res == 3 ? "สำเร็จ" : res < 2 ? "ยังไม่เสร็จ" : "ไม่สำเร็จ", "ไม่", res < 2 ? "รีสตาร์ตเครื่องนั้นแล้วกดตรวจสอบอีกครั้ง" : Regex.IsMatch((string)h.Title, @"KB\d+") ? "ถ้าถอนได้ จะมีรายการ Windows (DISM) ของ KB เดียวกัน" : "", ""); }
            }
            catch (COMException) { } // ปิดบริการ Windows Update ไว้: ยังมีประวัติจาก DISM และ winget
            r.DefaultView.Sort = "[เมื่อ] DESC"; return r;
        }
        public static string Undo(Target t, string undo, Ctx x)
        {
            if (t.Linux) return LinUpdates.Rollback(t, undo, x); if (!t.IsLocal) return Remote.Ok(Remote.Do(t, new Order { Kind = "undo", Undo = undo }, null, x)).Text; var p = undo.Split('\t');
            if (p[0] == "app") return Winget.Rollback(p[1], p[2], p[3], p[4], x);
            var (code, o) = Tool("dism.exe", "/online /english /remove-package /norestart /quiet /packagename:" + p[1], x); if (code == 0 || code == 3010) return "ถอนอัปเดตแล้ว" + (code == 3010 ? " ต้องรีสตาร์ตเครื่องจึงจะเสร็จ" : "");
            throw new UserError((uint)code == 0x800F0825 ? "Windows กำหนดให้อัปเดตนี้เป็นส่วนถาวร ถอนไม่ได้" : $"DISM ถอนไม่สำเร็จ (0x{code:X8})\n" + string.Join("\n", o.Skip(Math.Max(0, o.Count - 5))));
        }
        static List<(string id, string name, string kb, string state, DateTime? time)> Dism(Ctx x)
        {
            var r = new List<(string, string, string, string, DateTime?)>(); var (code, o) = Tool("dism.exe", "/online /english /get-packages /format:list", x); if (code != 0) return r;
            foreach (var p in DismList(o))
            {
                var kb = Regex.Match(p.id, @"KB\d+").Value; if (kb == "") kb = Regex.Match(string.Join("\n", Tool("dism.exe", "/online /english /get-packageinfo /packagename:" + p.id, x).lines), @"KB\d+").Value; // RollupFix เก็บเลข KB ไว้ในรายละเอียด
                r.Add((p.id, (p.id.Contains("DotNet") ? "อัปเดตรวม .NET Framework" : p.id.Contains("RollupFix") ? "อัปเดตรวมของ Windows" : p.type.Contains("Security") ? "อัปเดตความปลอดภัย" : "อัปเดต Windows") + $" ({p.id.Split('~').Last()})", kb, p.state, Installed(p.id)));
            }
            return r;
        }
        /// <summary>เวลาที่ Windows บันทึกไว้เอง: ข้อความของ DISM เปลี่ยนตามภูมิภาคของเครื่อง (ไทยได้ วัน/เดือน/พ.ศ. แม้สั่ง /english) จึงไม่แปลจากข้อความ</summary>
        static DateTime? Installed(string id)
        {
            using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\Packages\" + id)) return k?.GetValue("InstallTimeHigh") is int h && k.GetValue("InstallTimeLow") is int l ? DateTime.FromFileTime(((long)h << 32) | (uint)l) : (DateTime?)null;
        }
        /// <summary>เฉพาะแพ็กเกจอัปเดต ไม่รวมส่วนประกอบหรือภาษาของ Windows</summary>
        public static List<(string id, string state, string type)> DismList(IEnumerable<string> lines)
        {
            var r = new List<(string, string, string)>(); string id = "", st = "", ty = "";
            foreach (var l in lines)
            {
                var m = Regex.Match(l, @"^(Package Identity|State|Release Type|Install Time) : ?(.*)$"); if (!m.Success) continue; var v = m.Groups[2].Value.Trim();
                switch (m.Groups[1].Value) { case "Package Identity": id = v; break; case "State": st = v; break; case "Release Type": ty = v; break; default: if (Regex.IsMatch(id, @"^Package_for_(?!ServicingStack)") && (st == "Installed" || st == "Install Pending")) r.Add((id, st, ty)); break; }
            }
            return r;
        }
        /// <summary>รันโปรแกรมของระบบแบบไม่มีหน้าต่าง คืนรหัสผลและข้อความ (UTF-8)</summary>
        internal static (int code, List<string> lines) Tool(string exe, string args, Ctx x)
        {
            var lines = new List<string>(); using (var p = new Process { StartInfo = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, exe), args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 } })
            {
                DataReceivedEventHandler add = (o, e) => { if (e.Data != null) lock (lines) lines.Add(e.Data); }; p.OutputDataReceived += add; p.ErrorDataReceived += add;
                try { p.Start(); } catch (System.ComponentModel.Win32Exception e) { throw new UserError($"เปิด {Path.GetFileName(exe)} ไม่ได้: {e.Message}"); }
                p.BeginOutputReadLine(); p.BeginErrorReadLine(); while (!p.WaitForExit(200)) if (x.Ct.IsCancellationRequested) { try { p.Kill(); } catch (Exception e) when (e is InvalidOperationException || e is System.ComponentModel.Win32Exception) { } p.WaitForExit(5000); x.Check(); } // รอให้ปล่อยไฟล์ก่อน ผู้เรียกจึงลบไฟล์ชั่วคราวได้
                p.WaitForExit(); return (p.ExitCode, lines);
            }
        }

        // ---------- ไดรเวอร์ ----------
        public class Drv { public string Device, Maker, Version = "", Class, HardwareId = "", InstanceId = "", Inf = "", Problem = ""; public DateTime? Date; }
        static string ClassName(string c) { switch ((c ?? "").ToUpperInvariant()) { case "DISPLAY": return "การ์ดจอ"; case "NET": return "เครือข่าย"; case "MEDIA": case "AUDIOENDPOINT": return "เสียง"; case "BLUETOOTH": return "Bluetooth"; case "HDC": case "SCSIADAPTER": return "ตัวควบคุมดิสก์"; case "DISKDRIVE": return "ดิสก์"; case "USB": case "USBDEVICE": return "USB"; case "PRINTER": return "เครื่องพิมพ์"; case "FIRMWARE": return "Firmware"; case "PROCESSOR": return "CPU"; case "MONITOR": return "จอภาพ"; case "HIDCLASS": case "KEYBOARD": case "MOUSE": return "คีย์บอร์ด/เมาส์"; case "CAMERA": case "IMAGE": return "กล้อง/สแกนเนอร์"; case "SYSTEM": return "เมนบอร์ด/ระบบ"; default: return c ?? ""; } }
        public static List<Drv> Drivers(Target t)
        {
            if (Wmi.Far(t)) return Wmi.Watch(t, () => Drivers(t));
            // ไม่ใช้ Win32_PnPSignedDriver: WMI จำรายการเก่าไว้ หลังอัปเดตหรือย้อนไดรเวอร์จะยังเห็นเวอร์ชันเดิม
            var reg = new Reg(t); string Problem(int c) => c == 0 ? "" : c == 28 ? "ไม่มีไดรเวอร์" : c == 22 ? "ปิดใช้งาน" : c == 45 ? "ไม่ได้เชื่อมต่อ" : $"มีปัญหา (รหัส {c})";
            return Wmi.Q(t, "SELECT DeviceID,Name,PNPClass,ConfigManagerErrorCode,HardwareID FROM Win32_PnPEntity").Select(o =>
            {
                string id = Wmi.S(o, "DeviceID"), name = Wmi.S(o, "Name"), drv = reg.Str(@"SYSTEM\CurrentControlSet\Enum\" + id, "Driver"), key = @"SYSTEM\CurrentControlSet\Control\Class\" + drv; string V(string n) => drv == "" ? "" : reg.Str(key, n);
                return new Drv { Device = name != "" ? name : id, Maker = V("ProviderName"), Version = V("DriverVersion"), Date = DateTime.TryParseExact(V("DriverDate"), "M-d-yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : (DateTime?)null, Class = ClassName(Wmi.S(o, "PNPClass")), HardwareId = Wmi.S(o, "HardwareID").Split(',')[0], InstanceId = id, Inf = V("InfPath"), Problem = Problem((int)Wmi.D(o, "ConfigManagerErrorCode")) };
            }).Where(d => d.Version != "" || d.Problem != "").ToList();
        }
        /// <summary>มีปัญหาอยู่บนสุด ตามด้วยไดรเวอร์จากผู้ผลิต ส่วนของ Microsoft มากับ Windows จึงอยู่ท้าย</summary>
        public static DataTable DriverTable(Target t)
        {
            if (t.Linux) return LinUpdates.Drivers(t); var r = Util.Tab("ชนิด", "อุปกรณ์", "สถานะ", "ผู้ผลิต", "เวอร์ชัน", "วันที่", "Hardware ID", "_id", "_url", "_from");
            foreach (var d in Drivers(t).OrderBy(d => d.Problem == "" ? d.Maker == "Microsoft" ? 2 : 1 : 0).ThenBy(d => d.Class).ThenBy(d => d.Device)) r.Rows.Add(d.Class, d.Device, d.Problem == "" ? "OK" : d.Problem, d.Maker, d.Version, d.Date?.ToString("yyyy-MM-dd") ?? "", d.HardwareId, d.InstanceId, Page(d.Maker + " " + d.Device, Catalog(d.HardwareId)), d.Maker == "Microsoft" ? "ms" : ""); return r;
        }
        static string Catalog(string hw) => hw == "" ? "" : "https://www.catalog.update.microsoft.com/Search.aspx?q=" + Uri.EscapeDataString(Regex.Match(hw, @"^[^\\]+\\VEN_\w+&DEV_\w+|^USB\\VID_\w+&PID_\w+").Value is var s && s != "" ? s : hw);
        /// <summary>ผู้ผลิตที่มีหน้าดาวน์โหลดไดรเวอร์รวม; รายอื่นใช้หน้าที่ให้มา</summary>
        public static string Page(string maker, string other) => Regex.IsMatch(maker, "nvidia", RegexOptions.IgnoreCase) ? "https://www.nvidia.com/en-us/drivers/" : Regex.IsMatch(maker, @"\bintel\b", RegexOptions.IgnoreCase) ? "https://www.intel.com/content/www/us/en/download-center/home.html" : Regex.IsMatch(maker, @"advanced micro devices|\bAMD\b|\bATI\b", RegexOptions.IgnoreCase) ? "https://www.amd.com/en/support" : other;

        [StructLayout(LayoutKind.Sequential)] struct DevInfo { public int Size; public Guid Class; public int Inst; public IntPtr Reserved; }
        [DllImport("setupapi.dll", SetLastError = true)] static extern IntPtr SetupDiCreateDeviceInfoList(IntPtr cls, IntPtr hwnd);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetupDiOpenDeviceInfo(IntPtr set, string id, IntPtr hwnd, int flags, ref DevInfo d);
        [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
        [DllImport("newdev.dll", SetLastError = true)] static extern bool DiRollbackDriver(IntPtr set, ref DevInfo d, IntPtr hwnd, int flags, out bool reboot);
        /// <summary>กลับไปใช้ไดรเวอร์ก่อนหน้าที่ Windows สำรองไว้ (ปุ่ม Roll Back Driver ใน Device Manager)</summary>
        public static string RollbackDriver(string instanceId)
        {
            var set = SetupDiCreateDeviceInfoList(IntPtr.Zero, IntPtr.Zero); if (set == new IntPtr(-1)) throw new UserError(new System.ComponentModel.Win32Exception().Message);
            try
            {
                var d = new DevInfo { Size = Marshal.SizeOf(typeof(DevInfo)) }; if (!SetupDiOpenDeviceInfo(set, instanceId, IntPtr.Zero, 0, ref d)) throw new UserError("ไม่พบอุปกรณ์นี้แล้ว: " + new System.ComponentModel.Win32Exception().Message);
                if (DiRollbackDriver(set, ref d, IntPtr.Zero, 1, out var boot)) return "ย้อนไดรเวอร์แล้ว" + (boot ? " ต้องรีสตาร์ตเครื่องจึงจะมีผล" : ""); int e = Marshal.GetLastWin32Error();
                throw new UserError(e == 259 ? "Windows ไม่มีไดรเวอร์ก่อนหน้าของอุปกรณ์นี้เก็บไว้\nย้อนได้เฉพาะอุปกรณ์ที่เคยอัปเดตไดรเวอร์มาแล้วอย่างน้อย 1 ครั้ง" : $"ย้อนไดรเวอร์ไม่ได้: {new System.ComponentModel.Win32Exception(e).Message} (รหัส {e})"); // 259 = ERROR_NO_MORE_ITEMS
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
        }
    }

    /// <summary>แอปบน Windows ผ่าน winget ของ Microsoft; จำเวอร์ชันเดิมไว้เพื่อย้อนกลับ</summary>
    public static class Winget
    {
        const string Quiet = " --accept-source-agreements --disable-interactivity", Silent = " --silent --accept-package-agreements" + Quiet;
        static string Exe => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\winget.exe");
        static string RecordFile => Path.Combine(Util.DataDir("Updates"), "apps.tsv");
        static (int code, List<string> lines) Run(string args, Ctx x) { if (!File.Exists(Exe)) throw new UserError("ไม่พบ winget ในบัญชีผู้ใช้นี้ จึงตรวจแอปไม่ได้ (Windows Server ก่อน 2025 ไม่มีมาให้ ส่วน Windows 10/11 ติดตั้ง App Installer จาก Microsoft Store)"); var r = Updates.Tool(Exe, args, x); return (r.code, r.lines.Select(l => l.Substring(l.LastIndexOf('\r') + 1)).ToList()); }
        static string Id(string id) => Regex.IsMatch(id, @"^[\w.+\-…]+$") ? id : throw new UserError("รหัสแอปไม่ถูกต้อง: " + id);

        /// <summary>อ่านตารางของ winget จากขวามาซ้าย: รหัสและเวอร์ชันไม่มีช่องว่าง จึงไม่ขึ้นกับภาษาและความกว้างของชื่อ</summary>
        public static List<(string name, string id, string from, string to)> Parse(IEnumerable<string> lines) => lines.Select(l => Regex.Match(l.TrimEnd(), @"^(.+?)\s+(\S+\.\S+|[0-9A-Z]{12})\s+((?:[<>] )?\S+)\s+(\S+)\s+(winget|msstore)$")).Where(m => m.Success).Select(m => (m.Groups[1].Value.Trim(), m.Groups[2].Value, m.Groups[3].Value, m.Groups[4].Value)).ToList();
        public static List<Upd> Upgrades(Ctx x)
        {
            x.Say("ถาม winget ว่ามีแอปใดมีเวอร์ชันใหม่"); var (_, lines) = Run("upgrade --include-unknown" + Quiet, x);
            return Parse(lines).Select(a =>
            {
                var id = a.id.EndsWith("…") ? Regex.Match(string.Join("\n", Run($"show --id {Id(a.id).TrimEnd('…')}" + Quiet, x).lines), @"\[([^\]\s]+)\]").Groups[1].Value : a.id; if (id == "") return null; bool known = Regex.IsMatch(a.from, @"^\d"); var what = Updates.App(id, a.name);
                return new Upd { Kind = "แอป", Via = "winget", Name = a.name, Id = id, From = known ? a.from : "ไม่ทราบ", To = a.to, Need = Upd.Should, What = what, Why = "มีเวอร์ชันใหม่จากผู้พัฒนา มักมีการแก้ข้อผิดพลาดและช่องโหว่" + (known && a.from.Split('.')[0] != a.to.Split('.')[0] ? $"\nเลขรุ่นหลักเปลี่ยน ({a.from.Split('.')[0]} → {a.to.Split('.')[0]}) อ่านรายการแก้ไขก่อน" : ""), Reboot = "ปกติไม่ต้อง ปิดแอปนี้ก่อนอัปเดต", Undo = known ? "" : "ไม่ได้ เพราะไม่ทราบเวอร์ชันเดิม" };
            }).Where(u => u != null).ToList();
        }
        /// <summary>เวอร์ชันเดิมยังมีให้ติดตั้งหรือไม่ ตรวจก่อนอัปเดตเพื่อไม่ให้ผู้ใช้มารู้ทีหลัง</summary>
        public static bool CanUndo(Upd u, Ctx x) { if (u.Undo == "") u.Undo = Run($"show --id {Id(u.Id)} -e -v {Version(u.From)}" + Quiet, x).code == 0 ? $"ได้ โดยติดตั้งเวอร์ชัน {u.From} ทับ" : $"ไม่ได้ เพราะ winget ไม่มีเวอร์ชัน {u.From} ให้ติดตั้งแล้ว"; return u.Undo.StartsWith("ได้"); }
        static string Version(string v) => Regex.IsMatch(v, @"^[\w.+\-]+$") ? v : throw new UserError("เวอร์ชันไม่ถูกต้อง: " + v);
        public static string Show(Upd u, Ctx x)
        {
            CanUndo(u, x);
            var l = Run($"show --id {Id(u.Id)} -e" + Quiet, x).lines; string G(string k) => l.Where(s => s.StartsWith(k + ":")).Select(s => s.Substring(k.Length + 1).Trim()).FirstOrDefault() ?? "";
            string Block(string k) { int i = l.FindIndex(s => s.StartsWith(k + ":")); return i < 0 ? "" : (G(k) + "\n" + string.Join("\n", l.Skip(i + 1).TakeWhile(s => s.StartsWith("  ")).Select(s => s.Trim()))).Trim(); }
            u.About = Block("Description"); var pages = new[] { "Homepage", "Release Notes Url", "Publisher Url" }.Select(G).Where(s => s.StartsWith("http")).ToList(); if (pages.Count > 0) u.Url = pages[0]; var n = Block("Release Notes"); return n.Length > 4000 ? n.Substring(0, 4000) + "…" : n;
        }
        /// <summary>เวอร์ชันที่ติดตั้งอยู่จริงตาม winget</summary>
        public static string Installed(string id, Ctx x) => Run($"list --id {Id(id)} -e" + Quiet, x).lines.Select(l => Regex.Match(l, @"\s" + Regex.Escape(id) + @"\s+((?:[<>] )?\S+)")).Where(m => m.Success).Select(m => m.Groups[1].Value).FirstOrDefault() ?? "";
        internal static void Fail(int code, List<string> l) { if ((uint)code == 0x80190194) throw new UserError("ผู้พัฒนาย้ายหรือลบไฟล์ที่ winget ชี้ไปแล้ว โปรแกรมเดิมไม่เปลี่ยนแปลง ใช้ปุ่ม \"หน้าดาวน์โหลด\" แทน หรือลองใหม่ภายหลัง (404)"); if (code != 0 && (uint)code != 0x8A150109 && code != 3010) throw new UserError($"{Reason(l)} (0x{code:X8})"); } // 0x8A150109 = สำเร็จแต่ต้องรีสตาร์ต
        /// <summary>บรรทัดสุดท้ายที่ winget บอกเหตุผล (ไม่นับแถบความคืบหน้าและที่อยู่ของ log)</summary>
        internal static string Reason(IEnumerable<string> l) => l.Select(s => s.Trim()).LastOrDefault(s => s.Any(char.IsLetter) && s.IndexOfAny(new[] { '█', '▒' }) < 0 && !s.StartsWith("Installer log is available")) ?? "ไม่มีข้อความจาก winget";
        /// <summary>แอปแบบ MSIX ที่เปิดอยู่: winget ลงไฟล์แล้ว แต่ Windows จะสลับเวอร์ชันเมื่อปิดแอป</summary>
        internal static bool Deferred(IEnumerable<string> l) => l.Any(s => s.Contains("Restart the application to complete"));
        static string Log(string args, int code, List<string> l, DateTime start)
        {
            string s = $"winget {args}\nรหัสผล 0x{code:X8}\n\n" + string.Join("\n", l.Select(i => i.TrimEnd()).Where(i => i.Any(char.IsLetterOrDigit) && i.IndexOfAny(new[] { '█', '▒' }) < 0)); var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Packages\Microsoft.DesktopAppInstaller_8wekyb3d8bbwe\LocalState\DiagOutputDir");
            try { var f = new DirectoryInfo(dir).GetFiles("WinGet-*.log").Where(i => i.LastWriteTime >= start).OrderByDescending(i => i.LastWriteTime).FirstOrDefault(); if (f != null) using (var r = new StreamReader(new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))) { var all = r.ReadToEnd().Split('\n'); s += $"\n\n{f.FullName}\n" + string.Join("\n", all.Skip(all.Length - 60).Select(i => i.TrimEnd())); } }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { } // ไม่มี log ละเอียดก็ยังมีข้อความของ winget ด้านบน
            return s;
        }
        public static string Upgrade(Upd u, Ctx x)
        {
            var start = DateTime.Now.AddSeconds(-1); var args = $"upgrade --id {Id(u.Id)} -e --include-unknown" + Silent; var (code, l) = Run(args, x); u.Log = Log(args, code, l, start); Fail(code, l); var now = Installed(u.Id, x); bool wait = Deferred(l) && now != u.To; if (wait) now = u.To; if (u.From != "ไม่ทราบ" && now == u.From) throw new UserError($"ตัวติดตั้งทำงานจบ แต่เวอร์ชันยังเป็น {now}\nwinget แจ้งว่า: {Reason(l)}");
            if (u.From != "ไม่ทราบ") File.AppendAllText(RecordFile, string.Join("\t", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), u.Id, u.Name.Replace('\t', ' '), u.From, now) + "\r\n"); return $"{u.From} → {now}" + (wait ? $"\nปิดแล้วเปิด {u.Name} ใหม่ เวอร์ชันจึงจะเปลี่ยน" : code != 0 ? " ต้องรีสตาร์ตเครื่อง" : "");
        }
        public static string Rollback(string id, string name, string now, string to, Ctx x)
        {
            x.Say($"ติดตั้ง {name} {to}"); var (code, l) = Run($"install --id {Id(id)} -e -v {Version(to)} --force" + Silent, x);
            if ((uint)code == 0x8A150017) throw new UserError($"winget ไม่มี {name} {to} ให้ติดตั้ง จึงย้อนกลับไม่ได้"); Fail(code, l); var v = Installed(id, x); if (v == now && Deferred(l)) v = to; else if (v == now) throw new UserError($"ตัวติดตั้งของ {name} ไม่ยอมลดเวอร์ชัน ยังเป็น {v}\nwinget แจ้งว่า: {Reason(l)}\nวิธีที่เหลือ: ถอนโปรแกรม แล้วติดตั้งเวอร์ชัน {to} ใหม่");
            File.AppendAllText(RecordFile, string.Join("\t", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), id, name, now, v) + "\r\n"); return $"{name}: {now} → {v}" + (Deferred(l) ? $"\nปิดแล้วเปิด {name} ใหม่ เวอร์ชันจึงจะเปลี่ยน" : "");
        }
        /// <summary>last = รายการล่าสุดของแอปนั้น จึงย้อนได้</summary>
        public static List<(DateTime time, string id, string name, string from, string to, bool last)> Records()
        {
            var f = RecordFile; if (!File.Exists(f)) return new List<(DateTime, string, string, string, string, bool)>();
            var all = File.ReadAllLines(f).Select(l => l.Split('\t')).Where(p => p.Length == 5).ToList(); return all.Select((p, i) => (DateTime.Parse(p[0], CultureInfo.InvariantCulture), p[1], p[2], p[3], p[4], !all.Skip(i + 1).Any(o => o[1] == p[1]))).ToList();
        }
    }
}
