using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;

namespace ITToolbox
{
    /// <summary>ช่วงเวลาที่อนุญาตให้เริ่มงาน (UTC): วันแรกคือ From ถึง Until แล้วซ้ำเวลาเดิมทุกวันจนครบ Days วัน ถ้ายังไม่ได้เริ่ม</summary>
    public class When
    {
        public const int Days = 7; const string F = "yyyy-MM-dd HH:mm"; // shortcut: ช่วงเลื่อนทีละ 24 ชั่วโมงพอดี, แปลงตามเขตเวลาเมื่อใช้ในประเทศที่ปรับเวลาตามฤดูกาล
        public DateTime From, Until; public bool Reboot; public int Gap; // Gap = เว้นกี่นาทีต่อเครื่อง ไม่ให้เครื่องที่ใช้ host หรือ storage เดียวกันทำงานหนักพร้อมกัน
        public static bool Open(DateTime from, DateTime until, DateTime now) { var n = now - from; return n >= TimeSpan.Zero && n.Days < Days && n - TimeSpan.FromDays(n.Days) < until - from; }
        public DateTime End => Until.AddDays(Days - 1);
        /// <summary>from = วันที่และเวลา, until = เวลา; น้อยกว่าหรือเท่ากับเวลาเริ่มคือวันถัดไป</summary>
        public static When Parse(string from, string until, bool reboot, DateTime now)
        {
            if (!DateTime.TryParseExact(from.Trim(), F, CultureInfo.InvariantCulture, DateTimeStyles.None, out var a)) throw new UserError("เวลาเริ่ม: ปปปป-ดด-วว ชช:นน (ค.ศ.) เช่น " + now.Date.AddHours(22).ToString(F));
            if (!DateTime.TryParseExact(until.Trim(), new[] { "H:mm", "HH:mm" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out var h)) throw new UserError("เริ่มได้ถึงเวลา: ชช:นน เช่น 05:00");
            var b = a.Date + h.TimeOfDay; if (b <= a) b = b.AddDays(1);
            if (b - a < TimeSpan.FromMinutes(10) || b - a > TimeSpan.FromHours(23)) throw new UserError("ช่วงเวลาต้องยาว 10 นาที ถึง 23 ชั่วโมง"); if (b <= now) throw new UserError("ช่วงเวลานี้ผ่านไปแล้ว"); if (a > now.AddDays(60)) throw new UserError("ตั้งล่วงหน้าได้ไม่เกิน 60 วัน");
            return new When { From = a.ToUniversalTime(), Until = b.ToUniversalTime(), Reboot = reboot };
        }
        /// <summary>ช่วงเวลาของเครื่องลำดับที่ n (เริ่มที่ 0); ลำดับเดิมทุกคืน จึงยังเหลื่อมกันเมื่อต้องรอคืนถัดไป</summary>
        public When For(int n)
        {
            var w = new When { From = From.AddMinutes(n * Gap), Until = Until, Reboot = Reboot }; if (n * Gap == 0 || Until - w.From >= TimeSpan.FromMinutes(10)) return w;
            throw new UserError($"{n + 1} เครื่อง เว้นเครื่องละ {Gap} นาที เกินช่วงเวลาที่กำหนด\nลดเวลาที่เว้น ขยายช่วงเวลา หรือแบ่งเป็นกลุ่มย่อย");
        }
        public string All(int count) => count < 2 || Gap == 0 ? ToString() : $"{this}\nเว้นเครื่องละ {Gap} นาที เครื่องสุดท้ายเริ่มได้ {For(count - 1).From.ToLocalTime():yyyy-MM-dd HH:mm}";
        public override string ToString() => $"{From.ToLocalTime():yyyy-MM-dd HH:mm} ถึง {Until.ToLocalTime():HH:mm}" + (Reboot ? " · รีสตาร์ตเองเมื่อจำเป็น" : "");
    }

    /// <summary>งานที่ตั้งเวลาไว้ที่เครื่องอื่น 1 รายการ (จดไว้ที่เครื่องนี้); ตัวงานและผลอยู่ที่ปลายทาง จึงทำได้แม้ปิดโปรแกรมนี้ และไม่ต้องเก็บรหัสผ่าน</summary>
    public class Later
    {
        public const string Wait = "รอเวลา", Now = "กำลังทำ", Late = "พ้นกำหนด";
        public string Id = Guid.NewGuid().ToString("N"), Host = "", What = "", Detail = "", Stamp = "", State = Wait, Text = ""; public bool Linux; public When When; public DateTime? Ended; public Done App; // Stamp = โฟลเดอร์งานที่ Linux ปลายทาง, App = ข้อมูลย้อนกลับของการติดตั้ง
        public bool Over => State != Wait && State != Now;
        public bool Due => !Over && DateTime.UtcNow >= When.From;

        static readonly DataContractSerializer Xml = new DataContractSerializer(typeof(Later));
        [ThreadStatic] internal static string TestDir; static string Home => TestDir ?? Util.DataDir("Later"); string File1 => Path.Combine(Home, Id + ".xml");
        internal void Save() { var f = File1; using (var w = File.Create(f + ".new")) Xml.WriteObject(w, this); if (File.Exists(f)) File.Replace(f + ".new", f, null); else File.Move(f + ".new", f); }
        /// <summary>ตั้งงานใหม่เสร็จ (เรียกจาก background thread): หน้าตั้งเวลาอาจเปิดรออยู่ก่อนแล้ว</summary>
        internal static Action Added;
        void Drop() => File.Delete(File1);
        /// <summary>เรียงงานที่ใกล้ถึงเวลาก่อน แล้วจึงงานที่จบแล้ว ใหม่ไปเก่า; งานที่จบเกิน 30 วันเอาออก (ผลอยู่ในบันทึกการทำงานแล้ว)</summary>
        public static List<Later> All()
        {
            var r = new List<Later>(); foreach (var f in Directory.GetFiles(Home, "*.xml")) try { using (var s = File.OpenRead(f)) r.Add((Later)Xml.ReadObject(s)); } catch (SerializationException) { } // ปิดเครื่องระหว่างเขียน
            foreach (var l in r.Where(l => l.Over && l.Ended < DateTime.UtcNow.AddDays(-30)).ToList()) { l.Drop(); r.Remove(l); }
            return r.Where(l => !l.Over).OrderBy(l => l.When.From).Concat(r.Where(l => l.Over).OrderByDescending(l => l.Ended)).ToList();
        }
        public static DataTable Table(List<Later> all)
        {
            var t = Util.Tab("สถานะ", "เครื่อง", "ทำอะไร", "เริ่มได้ตั้งแต่:d", "ถึงเวลา", "รีสตาร์ตเอง", "ทำเสร็จเมื่อ:d", "รายละเอียดผล", "รายละเอียด", "_i:i");
            for (int i = 0; i < all.Count; i++) { var l = all[i]; t.Rows.Add(l.State, new Target { Host = l.Host, Linux = l.Linux }.Label, l.What, l.When.From.ToLocalTime(), l.When.Until.ToLocalTime().ToString("HH:mm"), l.When.Reboot ? "เมื่อจำเป็น" : "ไม่", l.Ended == null ? (object)DBNull.Value : l.Ended.Value.ToLocalTime(), l.Text, l.Detail, i); }
            return t;
        }

        // ---------- ตั้งงาน ----------
        public static string Install(Target t, Package p, Installer.Check k, When w, Ctx x)
        {
            if (k.Pack != null) return new Later { What = "อัปเดต", Detail = "จากคลัง: " + k.Pack.Label }.Start(t, w, null, Store.Job(k.Pack), k.Pack.Files, x);
            var d = Installer.Blank(t, p); if (t.Linux) { d.Name = k.Plan.Main; d.Stamp = k.Plan.Stamp; }
            return new Later { What = "ติดตั้งโปรแกรม", Detail = p.Label, App = d }.Start(t, w, k.Plan, new Order { Kind = "install", File = p.File, Args = p.Args, Code = p.Code }, p.Files, x);
        }
        /// <summary>plan = แผนของ Linux, null คือ Windows</summary>
        public static string Update(Target t, List<Upd> pick, LinUpdates.Plan plan, When w, Ctx x) => new Later { What = "อัปเดต", Detail = plan != null ? string.Join(", ", plan.Changes.Select(c => $"{c.name} {c.from} → {c.to}")) : string.Join(", ", pick.Select(u => u.Name)) }.Start(t, w, plan, new Order { Kind = "update", Ids = pick?.Select(u => u.Uid).ToList() }, null, x);
        string Start(Target t, When w, LinUpdates.Plan plan, Order o, Parcel files, Ctx x)
        {
            Host = t.IsLocal ? "" : t.Host; Linux = t.Linux; When = w; if (Linux) Stamp = plan.Stamp; string say = $"{What}: {Detail} · {w}";
            try { Groups.Reach(t, 135); if (Linux) LinUpdates.Later(t, plan, w, x); else { o.From = w.From; o.Until = w.Until; o.Reboot = w.Reboot; Remote.Plan(t, Id, o, files, x); } Save(); Added?.Invoke(); }
            catch (Exception e) { Audit.Add("สร้างงานตั้งเวลา", t, say, e is OperationCanceledException ? Audit.Stop : Audit.Fail, e.Message); throw; }
            Audit.Add("สร้างงานตั้งเวลา", t, say, Audit.Ok); return "ตั้งเวลาแล้ว " + w;
        }

        // ---------- ดึงผลและยกเลิก ----------
        /// <summary>อ่านผลจากปลายทาง; จบแล้วจึงลงบันทึกและประวัติย้อนกลับ แล้วลบงานที่ปลายทาง</summary>
        public void Fetch(Target t, Ctx x)
        {
            Groups.Reach(t, 445); string was = State; State = Wait; bool read = false;
            if (Linux)
            {
                var p = LinUpdates.LaterState(t, Stamp, x); var s = p.One("state");
                if (s == "ok" || s == "fail")
                {
                    Ended = DateTimeOffset.FromUnixTimeSeconds((long)Lin.N(p.One("at"))).UtcDateTime; Text = string.Join("\n", p["why"]); State = s == "ok" ? Audit.Ok : Audit.Fail; var c = p["info"].Select(l => l.Split(' ')).Where(f => f.Length == 3).ToList();
                    if (s == "ok") Text = string.Join("\n", c.Take(15).Select(f => $"{f[0]} {f[1]} → {f[2]}").Concat(p["add"].Take(15).Select(a => "ติดตั้ง " + a)).Concat(p["why"]));
                    if (s == "ok" && App != null) { App.Quiet = p["miss"].Count == 0; App.From = c.FirstOrDefault(f => f[0].Split(':')[0] == App.Name)?[1] ?? ""; App.When = Ended.Value.ToLocalTime(); if (LinUpdates.Versions(t, App.Name.Split(new[] { ", " }, StringSplitOptions.None).Take(1), x).TryGetValue(App.Name, out var v)) App.To = v; if (c.Count + p["add"].Count > 0) Installer.Save(App); }
                }
                else if (s == "begun") State = Now; else if (s == "") (State, Text, Ended) = (Late, "ไม่พบงานนี้ที่เครื่องปลายทางแล้ว", DateTime.UtcNow);
            }
            else
            {
                var (s, r) = Remote.Planned(t, Id);
                if (r != null)
                {
                    read = true; Ended = r.At; var bad = r.Rows.Where(i => i[0] != Audit.Ok).ToList(); State = r.Error == "" && bad.Count == 0 ? Audit.Ok : Audit.Fail; Text = r.Error;
                    if (What == "อัปเดต") Text = string.Join("\n", new[] { r.Error }.Concat((bad.Count > 0 ? bad : r.Rows).Select(i => $"{i[1]}: {i[2]}")).Concat(new[] { r.Text }).Where(i => i != ""));
                    else { App.When = r.At.ToLocalTime(); var done = Installer.Finish(App, r); if (r.Error == "") Text = done; }
                }
                else if (s == "begun") State = Now; else if (s == "") (State, Text, Ended) = (Late, "ไม่พบงานนี้ที่เครื่องปลายทางแล้ว", DateTime.UtcNow);
            }
            if (State == Wait && DateTime.UtcNow > When.End) { Remove(t, x); (State, Text, Ended) = (Late, $"ไม่ได้เริ่มภายใน {When.Days} วัน เครื่องอาจปิดอยู่ในช่วงเวลานั้น", DateTime.UtcNow); }
            if (Over) Audit.Add(What, t, $"{Detail} · ตั้งเวลา {When}", State == Audit.Ok ? Audit.Ok : Audit.Fail, (State == Late ? "" : $"เสร็จเมื่อ {Ended.Value.ToLocalTime():yyyy-MM-dd HH:mm} · ") + Text); if (State != was) Save(); if (read) Remote.Tidy(t, Id); // ลบต้นฉบับหลังจดครบ ถ้าจดไม่สำเร็จจะดึงซ้ำได้
        }
        void Remove(Target t, Ctx x) { if (Linux) LinUpdates.LaterStop(t, Stamp, x); else Remote.Unplan(t, Id, x); }
        /// <summary>งานที่ยังไม่เริ่มเท่านั้น; งานที่จบแล้วเอาออกจากรายการโดยไม่ต้องต่อเครื่อง</summary>
        public void Cancel(Target t, Ctx x)
        {
            if (Over) { Drop(); return; } string say = $"{What}: {Detail} · {When}"; try { Groups.Reach(t, 135); Remove(t, x); } catch (Exception e) { Audit.Add("ลบงานตั้งเวลา", t, say, Audit.Fail, e.Message); throw; }
            Drop(); Audit.Add("ลบงานตั้งเวลา", t, say, Audit.Ok);
        }
    }
}
