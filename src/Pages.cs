using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace ITToolbox
{
    public static class Pages
    {
        static PageDef P(string id, string group, string name, string title, string sub, string c1, string c2, bool remote, Func<Shell, UIElement> b) => new PageDef { Id = id, Group = group, Name = name, Title = title, Sub = sub, C1 = Iso.C(c1), C2 = Iso.C(c2), Remote = remote, Build = b };
        public static readonly PageDef[] All = {
            P("home", "ภาพรวม", "แดชบอร์ด", "แดชบอร์ด", "สุขภาพของเครื่องในหน้าเดียว", "#1E4FB8", "#0F2350", true, Home),
            P("scan", "เครือข่าย", "สแกนเครือข่าย", "สแกนเครือข่าย", "ค้นหา IP ชื่อเครื่อง และระบบปฏิบัติการในวงที่ต้องการ", "#0E7490", "#0C2A45", false, Scan),
            P("flow", "เครือข่าย", "แผนภาพเชื่อมต่อ", "แผนภาพการเชื่อมต่อ", "เลือก IP แล้วดูว่าเครื่องใดคุยกับใคร ผ่านพอร์ตและโปรแกรมใด", "#1D4ED8", "#1B1F57", true, Flow),
            P("tools", "เครือข่าย", "ทดสอบเครือข่าย", "ทดสอบเครือข่าย", "Ping, Telnet, Tracert และคำสั่งพื้นฐาน", "#047857", "#0B2C3A", false, Tools),
            P("ports", "เครือข่าย", "พอร์ต", "พอร์ต", "ทดสอบพอร์ตปลายทาง และดูพอร์ตที่ถูกใช้งานอยู่", "#B45309", "#33203A", true, Ports),
            P("inventory", "เครื่อง", "Inventory", "Inventory", "ฮาร์ดแวร์ ซอฟต์แวร์ และทรัพยากรของเครื่องเป้าหมาย", "#6D28D9", "#1C1C4E", true, Inventory),
            P("firewall", "เครื่อง", "Firewall", "Firewall", "สถานะการป้องกัน และกฎที่เปิดใช้อยู่", "#C2410C", "#3A1630", true, Firewall),
            P("logs", "เครื่อง", "วิเคราะห์ Log", "วิเคราะห์ Log", "รวมเหตุการณ์ผิดปกติ พร้อมความหมายและแนวทางแก้ไข", "#B7791F", "#2B2140", true, LogPage),
            P("groups", "เครื่อง", "กลุ่มเครื่อง", "กลุ่มเครื่อง", "ดูสถานะ ส่งไฟล์ และติดตั้งโปรแกรมหลายเครื่องพร้อมกัน", "#0E7490", "#132A55", false, GroupPage),
            P("updates", "ดูแลรักษา", "อัปเดตและไดรเวอร์", "อัปเดตและไดรเวอร์", "ดูว่าอะไรควรอัปเดต อัปเดตได้ทันที และย้อนกลับได้", "#15803D", "#0B2E33", true, UpdatePage),
            P("store", "ดูแลรักษา", "คลังอัปเดต", "คลังอัปเดต", "เก็บไฟล์อัปเดตของ Windows ไว้ที่เดียว สำหรับเครื่องที่ออกอินเทอร์เน็ตไม่ได้", "#0E7490", "#0B2A4A", false, StorePage),
            P("apps", "ดูแลรักษา", "ถอนโปรแกรม", "ถอนโปรแกรม", "ถอนการติดตั้ง แล้วเก็บกวาดสิ่งที่ตกค้าง", "#7C3AED", "#2A1548", true, AppPage),
            P("disk", "ดูแลรักษา", "พื้นที่ดิสก์", "พื้นที่ดิสก์", "ไฟล์และโฟลเดอร์ เรียงจากใหญ่ไปเล็ก", "#0369A1", "#11284F", true, DiskPage),
            P("clean", "ดูแลรักษา", "ล้างไฟล์ขยะ", "ล้างไฟล์ขยะ", "ตรวจขนาดก่อน แล้วเลือกลบ", "#0F8A5F", "#0A2B38", true, Clean),
            P("changes", "ดูแลรักษา", "ไฟล์ที่เปลี่ยน", "ไฟล์ที่เปลี่ยนแปลง", "ไฟล์ที่สร้างหรือแก้ไขในช่วงเวลาที่กำหนด", "#2563EB", "#152357", true, Changes),
            P("sched", "ดูแลรักษา", "ตั้งเวลา", "ตั้งเวลาอัตโนมัติ", "ทำงานผ่าน Windows Task Scheduler แม้ไม่ได้เปิดโปรแกรม", "#6D28D9", "#2B1450", false, SchedPage),
            P("audit", "ดูแลรักษา", "บันทึกการทำงาน", "บันทึกการทำงาน", "ใครทำอะไรกับเครื่องใด เมื่อไร และผลเป็นอย่างไร", "#1D4ED8", "#101F45", false, AuditPage),
        };
        /// <summary>ช่องเลือกว่าทำทันทีหรือตามเวลา; get คืน null เมื่อทำทันที</summary>
        static (FrameworkElement ui, Func<When> get) WhenBox(Action<bool> changed = null, int machines = 1)
        {
            var gaps = new[] { 0, 1, 2, 5, 10 }; var gap = UI.Combo(210, 1, gaps.Select(g => g == 0 ? "เริ่มพร้อมกันทุกเครื่อง" : $"เว้นเครื่องละ {g} นาที").ToArray()); var wave = UI.Bar(UI.Field("ทยอยเริ่ม", gap));
            var pick = UI.Combo(150, 0, "ทันที", "ตามเวลาที่กำหนด"); var from = UI.Box(DateTime.Today.AddHours(22).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), 172); var until = UI.Box("05:00", 100); var boot = UI.Check("รีสตาร์ตเองเมื่อจำเป็น"); boot.Margin = new Thickness(0, 0, 0, 10);
            var more = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom }; foreach (var c in new UIElement[] { UI.When("เริ่มได้ตั้งแต่", from, "yyyy-MM-dd HH:mm", UI.Soon), UI.When("เริ่มได้ถึงเวลา", until, "HH:mm"), boot }) more.Children.Add(c); var tip = UI.Text($"งานที่เริ่มแล้วจะทำจนจบ · ถ้าเครื่องปิดอยู่จะลองใหม่ช่วงเดิมของวันถัดไป รวม {When.Days} วัน · ปิด IT Toolbox ได้ ผลดูที่ ตั้งเวลา > เครื่องอื่น", 12.5, UI.Br("Mute")); tip.Margin = new Thickness(0, 0, 0, 4);
            var ui = new StackPanel(); ui.Children.Add(UI.Bar(UI.Field("ทำเมื่อ", pick), more)); if (machines > 1) ui.Children.Add(wave); ui.Children.Add(tip); wave.Visibility = more.Visibility = tip.Visibility = Visibility.Collapsed;
            pick.SelectionChanged += (o, e) => { bool on = pick.SelectedIndex == 1; wave.Visibility = more.Visibility = tip.Visibility = on ? Visibility.Visible : Visibility.Collapsed; changed?.Invoke(on); };
            return (ui, () => { if (pick.SelectedIndex == 0) return null; var w = When.Parse(from.Text, until.Text, boot.IsChecked == true, DateTime.Now); w.Gap = gaps[gap.SelectedIndex]; w.For(machines - 1); return w; });
        }
        static Grid TableCard(TableView t)
        {
            var g = UI.Card(t, 0); var hid = new List<UIElement>();
            t.Widen(on => { if (on) hid = (g.Parent as Grid)?.Children.Cast<UIElement>().Where(c => c != g && c.Visibility == Visibility.Visible).ToList() ?? hid; foreach (var c in hid) c.Visibility = on ? Visibility.Collapsed : Visibility.Visible; (Window.GetWindow(g) as Shell)?.Widen(on); });
            return g;
        }
        static string Lines(IEnumerable<string> l, int n = 14) { var a = l.ToList(); return string.Join("\n", a.Take(n)) + (a.Count > n ? $"\n... อีก {a.Count - n}" : ""); }

        // ---------- แดชบอร์ด ----------
        static UIElement Home(Shell s)
        {
            var tanks = new UniformGrid { Rows = 1 }; var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
            void Load() => Shell.Try(() => { var at = s.Target; s.Run("อ่านสถานะของ " + at.Label, x => Sys.GetHealth(at), h =>
            {
                s.Shown("home", at); tanks.Children.Clear(); info.Children.Clear();
                void Tank(string name, double pct, string detail)
                {
                    var p = new StackPanel { Margin = new Thickness(6, 0, 6, 0) }; p.Children.Add(new Image { Source = Iso.Tank(pct), Height = 114 });
                    foreach (var (t, z, b, bold) in new[] { ($"{pct:N0}%", 23.0, (Brush)Brushes.White, true), (name, 13.5, UI.Br("Ink"), true), (detail, 12, UI.Br("Mute"), false) }) { var l = UI.Text(t, z, b, bold); l.HorizontalAlignment = HorizontalAlignment.Center; p.Children.Add(l); }
                    tanks.Children.Add(p);
                }
                Tank("CPU", h.Cpu, $"{h.Threads} threads"); Tank("หน่วยความจำ", h.MemUsed * 100 / Math.Max(1, h.MemTotal), $"{h.MemUsed / Util.GB:N1} / {h.MemTotal / Util.GB:N1} GB");
                foreach (var (d, used, total) in h.Disks.Take(4)) Tank("ไดรฟ์ " + d, used * 100 / total, $"ว่าง {Util.Size(total - used)}");
                foreach (var (k, v) in new[] { ("เครื่อง", h.Name), ("ระบบ", h.Os), ("IP", h.Ip), ("เปิดมาแล้ว", $"{(int)h.Up.TotalDays} วัน {h.Up.Hours} ชม.") }) { var a = UI.Text(k, 12, UI.Br("Mute")); a.Margin = new Thickness(0, 5, 0, 0); info.Children.Add(a); info.Children.Add(UI.Text(v, 14.5, null, true)); }
                var r = UI.Btn("รีเฟรช", Load, "Ghost"); r.IsDefault = true; r.HorizontalAlignment = HorizontalAlignment.Left; r.Margin = new Thickness(0, 14, 0, 0); info.Children.Add(r);
            }, true); });
            var top = new Grid(); top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) }); top.ColumnDefinitions.Add(new ColumnDefinition()); top.Children.Add(info); Grid.SetColumn(tanks, 1); top.Children.Add(tanks); top.MinHeight = 200;
            var tiles = new UniformGrid { Columns = 4, Margin = new Thickness(-7, -6, -7, 0), VerticalAlignment = VerticalAlignment.Top };
            foreach (var p in All.Skip(1))
            {
                var g = new DockPanel(); var i = UI.Art(p.Id, 42); i.Width = 62; i.Margin = new Thickness(0, 0, 12, 0); g.Children.Add(i); var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; var l = UI.Text(p.Name, 14.5, null, true); l.TextWrapping = TextWrapping.NoWrap; t.Children.Add(new Viewbox { Child = l, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left }); g.Children.Add(t);
                var b = new Button { Style = (Style)UI.Theme["Tile"], Content = g, Margin = new Thickness(7, 5, 7, 5), HorizontalContentAlignment = HorizontalAlignment.Left, Height = 60 }; System.Windows.Automation.AutomationProperties.SetName(b, p.Name); b.Click += (o, e) => s.Go(p.Id); tiles.Children.Add(b);
            }
            tiles.SizeChanged += (o, e) => tiles.Columns = tiles.ActualWidth < 1000 ? 3 : 4;
            Load();
            return UI.Rows((UI.Card(top), false), (new ScrollViewer { Content = tiles, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(8, 8, 8, 14), Margin = new Thickness(-8, 0, -8, 0), Focusable = false }, true));
        }

        // ---------- สแกน ----------
        static TextBox _flowIps; static Action _readInventory;
        static UIElement Scan(Shell s)
        {
            var me = Net.PrimaryIP(); var range = UI.Box(me.Substring(0, me.LastIndexOf('.')) + ".0/24", 320, "192.168.1.0/24, 10.0.0.5-50"); var wmi = UI.Check("อ่าน OS ผ่าน WMI (บัญชีผู้ดูแล)"); TableView tv = null;
            void Use(DataRowView r)
            {
                if (r == null) return; var ip = (string)r["IP"]; var way = Net.Way(new Target { Host = ip }.IsLocal, (string)r["พอร์ตที่เปิด"], (string)r["ระบบปฏิบัติการ"]);
                if (way == "") { Dlg.Info($"อ่านข้อมูลของ {ip} ไม่ได้", "ไม่พบช่องทางที่ใช้อ่าน (Windows: พอร์ต 135, Linux: พอร์ต 22)\nมักเป็นมือถือ เราเตอร์ หรืออุปกรณ์อื่นในเครือข่าย\n\nถ้าเป็น Windows: รันตัวติดตั้ง IT Toolbox ที่เครื่องนั้น แล้วติ๊ก \"ให้เครื่องอื่นดูข้อมูลเครื่องนี้ได้\"\nถ้าเป็น Linux: เปิด SSH ถ้าใช้พอร์ตอื่น ให้ใส่ IP:พอร์ต ที่หน้า Inventory เอง", "scan"); return; }
                s.Host.Text = ip; s.Os.SelectedIndex = way == "linux" ? 1 : 0; s.Go("inventory"); if (way == "linux" && s.User.Text.Trim() == "") { s.Status("ใส่บัญชีและรหัสผ่านของ " + ip + " แล้วกดอ่านข้อมูล"); s.User.Focus(); } else _readInventory();
            }
            tv = new TableView("scan", "ระบุวง IP แล้วกดสแกน", UI.Btn("เปิด Inventory", () => Use(tv.Selected), "Ghost"), UI.Btn("แสดงแผนภาพเชื่อมต่อ", () =>
            {
                var ips = tv.Checked().Select(r => (string)r["IP"]).ToList(); if (ips.Count == 0) { Dlg.Info("ยังไม่ได้เลือกเครื่อง", "ติ๊กเลือก IP อย่างน้อย 1 เครื่อง", "flow"); return; }
                s.Go("flow"); _flowIps.Text = string.Join(", ", ips);
            }, "Ghost")) { Title = "network-scan", OnOpen = Use };
            var go = UI.Btn("สแกน", () => Shell.Try(() =>
            {
                var ips = Net.ParseRange(range.Text); bool w = wmi.IsChecked == true; var cred = s.Target;
                s.Run("สแกนเครือข่าย", x => Net.Scan(ips, w, cred, x), t => { foreach (DataRow r in t.Rows) if ((string)r["ชื่อเครื่อง"] != "") s.Names[(string)r["IP"]] = ((string)r["ชื่อเครื่อง"]).Split('.')[0]; tv.Set(t, "ไม่พบเครื่องที่ตอบสนองในวงนี้"); });
            }));
            return UI.Rows((UI.Card(UI.Bar(UI.Field("วง IP", range), go, wmi)), false), (TableCard(tv), true));
        }

        // ---------- แผนภาพ ----------
        static UIElement Flow(Shell s)
        {
            _flowIps = UI.Box(Net.PrimaryIP(), 330, "192.168.1.10, 192.168.1.20"); var scope = UI.Combo(200, 1, "เฉพาะระหว่าง IP ที่เลือก", "ทุกเครื่องในวงภายใน", "รวม Internet"); var time = UI.Combo(130, 0, "ครั้งเดียว", "เฝ้า 1 นาที", "เฝ้า 5 นาที");
            var tool = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 12, 12, 0), Visibility = Visibility.Collapsed };
            var map = new FlowMap(); var tv = new TableView("flow", "ยังไม่มีข้อมูล") { Title = "connections", Visibility = Visibility.Collapsed };
            var empty = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, IsHitTestVisible = false }; empty.Children.Add(UI.Art("flow", 170)); var et = UI.Text("ใส่ IP ที่ต้องการดู แล้วกดสร้างแผนภาพ", 14, UI.Br("Mute")); et.Margin = new Thickness(0, 12, 0, 0); empty.Children.Add(et);
            void Show(List<MapNode> nodes, List<Conn> conns)
            {
                empty.Visibility = Visibility.Collapsed; tool.Visibility = map.Visibility; map.Set(nodes, conns); var t = Util.Tab("ต้นทาง", "โปรแกรมต้นทาง", "ปลายทาง", "พอร์ต:i", "บริการ", "โปรแกรมปลายทาง", "จำนวน:i");
                foreach (var c in conns.OrderByDescending(c => c.Count)) t.Rows.Add(c.Src, c.SrcProc, c.Dst, c.Port, Net.Svc(c.Port), c.DstProc, c.Count); tv.Set(t, "ไม่พบการเชื่อมต่อในขอบเขตที่เลือก");
            }
            var go = UI.Btn("สร้างแผนภาพ", () => Shell.Try(() =>
            {
                var hosts = _flowIps.Text.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(Target.CleanHost).Where(h => h != "").Distinct().ToList(); if (hosts.Count == 0 || hosts.Count > 30) throw new UserError("ระบุ 1 ถึง 30 เครื่อง");
                var cred = s.Target; int sc = scope.SelectedIndex, sec = new[] { 0, 60, 300 }[time.SelectedIndex];
                s.Run("เก็บข้อมูลการเชื่อมต่อ", x => Collect(hosts, cred, sc == 0, sc == 2, sec, x), r =>
                {
                    var ids = r.conns.SelectMany(c => new[] { c.Src, c.Dst }).Concat(r.targets.Values).Distinct(); var bad = r.errors; bool Quiet(string e) => e.Contains(Wmi.NoAnswer); // เราเตอร์ ทีวี มือถือ: ไม่ตอบ WMI เป็นเรื่องปกติ
                    Show(ids.Select(i => new MapNode { Id = i, Name = i == "Internet" ? "" : s.Names.TryGetValue(i, out var n) ? n : i == Net.PrimaryIP() ? Environment.MachineName : "", Target = r.targets.ContainsValue(i), Failed = bad.TryGetValue(i, out var m) && !Quiet(m), Note = m ?? "" }).ToList(), r.conns);
                    var show = bad.Count == r.targets.Values.Distinct().Count() ? bad.ToList() : bad.Where(b => !Quiet(b.Value)).ToList();
                    if (show.Count > 0) Dlg.Info($"อ่านข้อมูลไม่ได้ {show.Count} เครื่อง", string.Join("\n\n", show.Select(b => b.Key + ": " + b.Value)), "n-bad");
                    else if (bad.Count > 0) s.Status($"อ่านข้างในไม่ได้ {bad.Count} เครื่อง เห็นเฉพาะเส้นจากเครื่องอื่น · ชี้ที่เครื่องในแผนภาพเพื่อดูวิธีแก้");
                });
            }));
            var view = new Grid(); view.Children.Add(map); view.Children.Add(empty); view.Children.Add(tv); view.Children.Add(tool);
            var png = UI.Btn("บันทึกรูป", () => { if (tv.Table == null) return; var d = new Microsoft.Win32.SaveFileDialog { Filter = "PNG|*.png", FileName = "connection-map.png" }; if (d.ShowDialog() == true) Shell.Try(() => map.SavePng(d.FileName)); }, "Ghost");
            var seg = UI.Seg(new[] { "แผนภาพ", "ตาราง" }, i => { tv.Visibility = i == 1 ? Visibility.Visible : Visibility.Collapsed; map.Visibility = i == 0 ? Visibility.Visible : Visibility.Collapsed; tool.Visibility = i == 0 && tv.Table != null ? Visibility.Visible : Visibility.Collapsed; if (tv.Table == null) empty.Visibility = i == 0 ? Visibility.Visible : Visibility.Collapsed; }); seg.Margin = new Thickness(0, 0, 12, 0); seg.VerticalAlignment = VerticalAlignment.Bottom;
            var zi = UI.Btn("+", () => map.Zoom(1.2), "Ghost"); var zo = UI.Btn("−", () => map.Zoom(1 / 1.2), "Ghost"); zi.Padding = zo.Padding = new Thickness(13, 8, 13, 8); zi.ToolTip = "ขยาย (Ctrl+ล้อเมาส์)"; zo.ToolTip = "ย่อ (Ctrl+ล้อเมาส์)"; foreach (var b in new[] { zo, zi, png }) tool.Children.Add(b);
            return UI.Rows((UI.Card(UI.Bar(UI.Field("IP ที่ต้องการ", _flowIps), UI.Field("ขอบเขต", scope), UI.Field("ช่วงเก็บข้อมูล", time), go, seg)), false), (UI.Card(view, 4), true));
        }
        /// <summary>เครื่อง Linux ที่เคยเข้าได้ใช้บัญชีเดิม แผนภาพเดียวจึงมีทั้ง Windows และ Linux ได้</summary>
        static Target Of(string host, Target cred) => new Target { Host = host }.IsLocal ? new Target { Host = host } : Ssh.Known(host) ?? new Target { Host = host, User = cred.User, Pass = cred.Pass, Linux = cred.Linux };
        /// <summary>อ่านตาราง TCP ของทุกเครื่องพร้อมกันผ่าน WMI (ไม่ต้องติดตั้ง agent) ซ้ำตามช่วงเวลาที่เลือก</summary>
        static (List<Conn> conns, Dictionary<string, string> targets, Dictionary<string, string> errors) Collect(List<string> hosts, Target cred, bool only, bool inet, int seconds, Ctx x)
        {
            var ids = new Dictionary<string, string>(); var err = new Dictionary<string, string>(); var all = new List<Conn>();
            foreach (var h in hosts)
            {
                var t = new Target { Host = h, Linux = cred.Linux && !new Target { Host = h }.IsLocal }; var name = t.Name;
                if (t.IsLocal) ids[h] = IPAddress.TryParse(h, out _) && !h.StartsWith("127.") ? h : Net.PrimaryIP();
                else if (IPAddress.TryParse(name, out _)) ids[h] = name;
                else try { ids[h] = Dns.GetHostAddresses(name).First(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork).ToString(); } catch (Exception e) when (e is System.Net.Sockets.SocketException || e is InvalidOperationException) { ids[h] = h; err[h] = "หาชื่อใน DNS ไม่พบ"; }
            }
            if (cred.Refused(ids.Keys.Select(h => Of(h, cred)).Where(t => !t.IsLocal && !t.Linux).ToList()) is string no) foreach (var i in ids) { var t = Of(i.Key, cred); if (!t.IsLocal && !t.Linux && !err.ContainsKey(i.Value)) err[i.Value] = no; }
            var end = DateTime.Now.AddSeconds(seconds); int round = 0;
            do
            {
                x.Check(); round++;
                var got = new Dictionary<string, List<TcpRow>>();
                Task.WaitAll(ids.Where(i => !err.ContainsKey(i.Value)).GroupBy(i => i.Value).Select(g => Task.Run(() =>
                {
                    try { var r = Net.TcpRows(Of(g.First().Key, cred)); lock (got) got[g.Key] = r; } catch (UserError e) { lock (got) err[g.Key] = e.Message; } catch (OperationCanceledException) { lock (got) err[g.Key] = "ยังไม่ได้ยืนยันลายนิ้วมือของเครื่องนี้"; }
                })).ToArray());
                foreach (var id in ids.Values) if (!got.ContainsKey(id)) got[id] = new List<TcpRow>(); // อ่านไม่ได้ก็ยังเห็นจากฝั่งตรงข้าม
                Net.Merge(all, Net.BuildMap(got, only, inet));
                x.Say($"รอบที่ {round} · พบ {all.Count} เส้นทาง" + (seconds > 0 ? $" · เหลือ {Math.Max(0, (int)(end - DateTime.Now).TotalSeconds)} วินาที" : ""));
                if (DateTime.Now < end) x.Ct.WaitHandle.WaitOne(3000);
            } while (DateTime.Now < end && err.Count < ids.Values.Distinct().Count());
            return (all, ids, err);
        }

        // ---------- ทดสอบเครือข่าย ----------
        static UIElement Tools(Shell s)
        {
            var host = UI.Box("", 230, "IP หรือชื่อเครื่อง"); var port = UI.Box("443", 80);
            var con = new TextBox { IsReadOnly = true, FontFamily = new FontFamily("Consolas, Leelawadee UI, Noto Sans Thai, Loma"), FontSize = 13.5, Foreground = new SolidColorBrush(Iso.C("#A7F3D0")), Background = new SolidColorBrush(Iso.C("#070D1A")), BorderBrush = Brushes.Transparent, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalContentAlignment = VerticalAlignment.Top, Padding = new Thickness(18, 14, 18, 14), TextWrapping = TextWrapping.Wrap };
            void Line(string l) => con.Dispatcher.BeginInvoke(new Action(() => { con.AppendText(l + "\n"); con.ScrollToEnd(); }));
            string H() { var h = Target.CleanHost(host.Text); return h != "" ? h : throw new UserError("กรุณาใส่ IP หรือชื่อเครื่องปลายทาง"); }
            Button Cmd(string name, string exe, Func<string> args, string kind = "Ghost") => UI.Btn(name, () => Shell.Try(() => { var a = args(); s.Run(name, x => { Line($"> {exe} {a}"); Net.Command(exe + ".exe", a, Line, x.Ct); Line(""); return 0; }, _ => { }); }), kind);
            var bar = UI.Bar(UI.Field("ปลายทาง", host), Cmd("Ping", "ping", () => "-n 4 " + H(), "Accent"), Cmd("Ping ต่อเนื่อง", "ping", () => "-t " + H()), Cmd("Tracert", "tracert", () => "-d -w 1000 " + H()), Cmd("PathPing", "pathping", () => "-n -q 10 " + H()), Cmd("NSLookup", "nslookup", H), UI.Field("พอร์ต", port),
                UI.Btn("Telnet", () => Shell.Try(() => { var h = H(); int p = Net.ParsePorts(port.Text)[0]; s.Run("Telnet", x => { Line($"> telnet {h} {p}"); Net.Telnet(h, p, Line); Line(""); return 0; }, _ => { }); }), "Accent"));
            var bar2 = UI.Bar(Cmd("IP Config", "ipconfig", () => "/all"), Cmd("ARP", "arp", () => "-a"), Cmd("Route", "route", () => "print"), Cmd("ล้าง DNS Cache", "ipconfig", () => "/flushdns"), UI.Copy(() => con.Text), UI.Btn("ล้างหน้าจอ", () => con.Clear(), "Ghost"));
            var st = new StackPanel(); st.Children.Add(bar); st.Children.Add(bar2);
            return UI.Rows((UI.Card(st), false), (UI.Card(con, 6), true));
        }

        // ---------- พอร์ต ----------
        static UIElement Ports(Shell s)
        {
            var common = string.Join(",", Net.Services.Keys); var ports = UI.Box("22,80,443,445,3389,5985", 360, "80,443,1-1024"); var open = UI.Check("แสดงเฉพาะที่เปิด");
            var tv = new TableView("ports", "ใส่เครื่องเป้าหมายด้านบน แล้วเลือกการทดสอบ") { Title = "ports" };
            void Test(string p) => Shell.Try(() => { var t = s.Target; var list = Net.ParsePorts(p); bool o = open.IsChecked == true; var h = t.IsLocal ? "127.0.0.1" : t.Name; s.Run("ทดสอบพอร์ต " + t.Label, x => Net.TestPorts(h, list, 3000, o, x), r => { tv.Set(r, "ไม่พบพอร์ตที่เปิด"); s.Shown("ports", t); }); });
            var used = UI.Btn("ดูพอร์ตที่ใช้งานในเครื่อง", () => Shell.Try(() => { var t = s.Target; s.Run("อ่านพอร์ตของ " + t.Label, x => Net.UsedPorts(t, x), r => { tv.Set(r); s.Shown("ports", t); }); }));
            var all = UI.Btn("ทดสอบพอร์ตยอดนิยม", () => Test(common), "Ghost");
            return UI.Rows((UI.Card(UI.Bar(UI.Field("พอร์ต TCP", ports), UI.Btn("ทดสอบ", () => Test(ports.Text)), all, open, used)), false), (TableCard(tv), true));
        }

        // ---------- Inventory ----------
        static UIElement Inventory(Shell s)
        {
            int cur = 0; var tv = new TableView("inventory", "กดอ่านข้อมูลเพื่อเริ่ม"); var drives = new WrapPanel { Margin = new Thickness(-7, -6, -7, -6) }; var driveBox = new ScrollViewer { Content = drives, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 270, Visibility = Visibility.Collapsed, Focusable = false };
            void Load() => Shell.Try(() =>
            {
                int n = cur; var t = s.Target; var i = Sys.Inventory[n]; tv.Title = $"{t.Label}-{i.name}";
                s.Run($"อ่าน {i.name} ของ {t.Label}", x => i.get(t), r => { if (n != cur) return; /* เปลี่ยนแท็บไประหว่างรอ */ tv.Set(r); s.Shown("inventory", t); driveBox.Visibility = i.name == "ไดรฟ์" ? Visibility.Visible : Visibility.Collapsed; if (i.name == "ไดรฟ์") Drives(drives, r); });
            });
            _readInventory = Load; var other = UI.Box("", 190, "IP หรือชื่อเครื่อง"); var compare = UI.Bar(UI.Field("เทียบกับเครื่อง", other), UI.Btn("เปรียบเทียบ Services", () => Shell.Try(() =>
            {
                var a = s.Target; var b = new Target { Host = Target.CleanHost(other.Text), User = a.User, Pass = a.Pass, Linux = a.Linux }; if (other.Text.Trim() == "") throw new UserError("ใส่ IP หรือชื่อเครื่องที่ต้องการเทียบ"); if (a.Label.Equals(b.Label, StringComparison.OrdinalIgnoreCase)) throw new UserError("ทั้งสองช่องเป็นเครื่องเดียวกัน");
                var get = Sys.Inventory.First(i => i.name == "Services").get; tv.Title = $"services-{a.Label}-{b.Label}";
                s.Run($"เทียบ Services ของ {a.Label} กับ {b.Label}", x => { var one = Task.Run(() => get(a)); var two = get(b); return Sys.CompareServices(one.GetAwaiter().GetResult(), two, a.Label, b.Label); }, r => { tv.Set(r.table); tv.Note = r.summary; s.Shown("inventory", a); });
            })), UI.Text("ใช้บัญชีและรหัสผ่านด้านบนกับเครื่องที่ไม่ใช่เครื่องนี้", 12.5, UI.Br("Mute"))); compare.Visibility = Visibility.Collapsed;
            var seg = UI.Seg(Sys.Inventory.Select(i => i.name).ToArray(), i => { cur = i; compare.Visibility = Sys.Inventory[i].name == "Services" ? Visibility.Visible : Visibility.Collapsed; driveBox.Visibility = Visibility.Collapsed; tv.Wait(s.Busy, "อ่านข้อมูล"); s.Next(Load); }); seg.VerticalAlignment = VerticalAlignment.Center;
            var full = UI.Btn("รายงานฉบับเต็ม", () => Shell.Try(() =>
            {
                var t = s.Target; var d = new Microsoft.Win32.SaveFileDialog { Filter = "รายงาน HTML|*.html", FileName = $"inventory-{t.Label}-{DateTime.Now:yyyyMMdd}" }; if (d.ShowDialog() != true) return;
                s.Run("สร้างรายงานของ " + t.Label, x => { Util.SaveHtml(d.FileName, "Inventory " + t.Label, Sys.Report(t, x)); return d.FileName; }, UI.Open);
            }), "Ghost");
            var bar = new DockPanel(); var right = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }; right.Children.Add(UI.Btn("อ่านข้อมูล", Load)); full.Margin = new Thickness(0); right.Children.Add(full); DockPanel.SetDock(right, Dock.Right); bar.Children.Add(right); bar.Children.Add(seg);
            var top = new StackPanel(); compare.Margin = new Thickness(0, 10, 0, 0); top.Children.Add(bar); top.Children.Add(compare);
            return UI.Rows((UI.Card(top), false), (driveBox, false), (TableCard(tv), true));
        }
        static void Drives(Panel p, DataTable t)
        {
            p.Children.Clear();
            foreach (DataRow r in t.Rows)
            {
                double free = (double)r["ว่าง (%)"]; var g = new DockPanel(); g.Children.Add(new Image { Source = Iso.Tank(100 - free), Height = 92, Margin = new Thickness(0, 0, 14, 0) }); var l = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; g.Children.Add(l);
                l.Children.Add(UI.Text($"{r["ไดรฟ์"]} {((string)r["ชื่อ"] == "" ? "Local Disk" : r["ชื่อ"])}", 15, null, true)); l.Children.Add(UI.Text($"ว่าง {free:N1}%", 21, new SolidColorBrush(free < 10 ? Iso.Red : free < 20 ? Iso.Amber : Iso.Cyan), true)); l.Children.Add(UI.Text($"{r["ว่าง (GB)"]:N2} จาก {r["ทั้งหมด (GB)"]:N2} GB", 12, UI.Br("Mute")));
                var c = UI.Card(g, 12); c.Width = 272; c.Margin = new Thickness(7, 6, 7, 6); p.Children.Add(c);
            }
        }

        // ---------- Firewall ----------
        static UIElement Firewall(Shell s)
        {
            var cards = new UniformGrid { Rows = 1, Margin = new Thickness(-8, 0, -8, 0), VerticalAlignment = VerticalAlignment.Top }; var svc = UI.Text("", 13.5, UI.Br("Mute")); svc.Margin = new Thickness(6, 0, 0, 0); var tv = new TableView("firewall", "กำลังอ่านกฎ");
            void Load() => Shell.Try(() => { var t = s.Target; s.Run("ตรวจ Firewall ของ " + t.Label, x => { var f = Sys.Firewall(t); return (f.profiles, f.service, rules: Sys.FirewallRules(t, f.profiles, x)); }, r =>
            {
                s.Shown("firewall", t); tv.Title = "firewall-" + t.Label; tv.Set(r.rules, "ไม่มีกฎที่เปิดใช้อยู่"); int N(string q) => r.rules.Select(q).Length;
                if (r.rules.Rows.Count > 0) tv.Note = $"กฎที่เปิดใช้ {r.rules.Rows.Count:N0} กฎ · มีผลกับเครือข่ายที่ใช้อยู่ตอนนี้: ขาเข้าอนุญาต {N("[ทิศทาง]='ขาเข้า' AND [การทำงาน]='อนุญาต' AND [มีผลตอนนี้]='ใช่'"):N0} · บล็อก {N("[การทำงาน]='บล็อก' AND [มีผลตอนนี้]='ใช่'"):N0}";
                cards.Children.Clear(); bool run = t.Linux || r.service == "Running"; svc.Text = t.Linux ? "ระบบ Firewall: " + r.service : $"Service Windows Defender Firewall: {(run ? "ทำงานอยู่" : r.service)}";
                foreach (var p in r.profiles)
                {
                    bool on = p.State == "เปิด" && run; var c = on ? Iso.Green : p.State == "ไม่ทราบ" ? Iso.Amber : Iso.Red; var g = new DockPanel(); g.Children.Add(new Image { Source = Iso.Image("firewall"), Height = 88, Margin = new Thickness(0, 0, 14, 0), Opacity = on ? 1 : .45 }); var ls = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; g.Children.Add(ls);
                    void L(string v, double z, Brush b, bool bold) { ls.Children.Add(UI.Text(v, z, b, bold)); }
                    L(p.Name, 15, null, true); L(p.State, 21, new SolidColorBrush(c), true); L(p.Active ? "● กำลังใช้โปรไฟล์นี้" : "ไม่ได้ใช้อยู่", 12.5, p.Active ? new SolidColorBrush(Iso.Cyan) : UI.Br("Mute"), p.Active); L(p.State == "ไม่ทราบ" ? "อ่านค่าไม่ได้" : $"ขาเข้า: {p.Inbound} · {p.From}", 12, UI.Br("Mute"), false);
                    var card = UI.Card(g, 12); card.Margin = new Thickness(8, 0, 8, 0); cards.Children.Add(card);
                }
            }); });
            var ui = UI.Rows((UI.Card(UI.Bar(UI.Btn("ตรวจสอบ", Load), UI.Btn("เปิดหน้าตั้งค่า Firewall", () => { if (s.Linux) Dlg.Info("Linux ไม่มีหน้าตั้งค่าแบบหน้าต่าง", "แก้กฎด้วยคำสั่ง ufw (Ubuntu, Debian) หรือ firewall-cmd (Rocky, RHEL) ที่เครื่องนั้น", "firewall"); else UI.Open("wf.msc"); }, "Ghost"), svc)), false), (cards, false), (TableCard(tv), true)); Load(); return ui;
        }

        // ---------- Log ----------
        static UIElement LogPage(Shell s)
        {
            var log = UI.Combo(230, 0, "System + Application", "System", "Application", "Security", "Setup"); log.IsEditable = true; log.Text = "System + Application"; var span = UI.Combo(130, 1, "24 ชั่วโมง", "7 วัน", "30 วัน", "90 วัน"); int[] hours = { 24, 168, 720, 2160 }; var warn = UI.Check("รวมคำเตือน", true);
            var tv = new TableView("logs", "กดวิเคราะห์เพื่ออ่าน log จากเครื่องโดยตรง ไม่ต้อง export ไฟล์") { Title = "log-analysis" }; var chips = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(4, 0, 0, 6) };
            void Show(DataTable t, bool capped)
            {
                chips.Children.Clear(); foreach (var lv in new[] { "วิกฤต", "ข้อผิดพลาด", "คำเตือน", "ตรวจสอบ" }) { long n = t.Rows.Cast<DataRow>().Where(r => (string)r["ระดับ"] == lv).Sum(r => t.Columns.Contains("จำนวน") ? (long)r["จำนวน"] : 1); if (n > 0) chips.Children.Add(new ContentPresenter { Content = new PillConverter().Convert(lv, null, null, null) is PillInfo p ? new PillInfo { Text = $"{lv} {n:N0}", Dot = p.Dot, Fill = p.Fill } : null, ContentTemplate = (DataTemplate)UI.Theme["Pill"], Margin = new Thickness(0, 0, 8, 0) }); }
                tv.Set(t, "ไม่พบความผิดปกติในช่วงเวลานี้"); if (capped) Dlg.Info("แสดงเฉพาะเหตุการณ์ล่าสุด", "มีเหตุการณ์เกิน 20,000 รายการต่อ log ลองลดช่วงเวลา", "logs");
            }
            var go = UI.Btn("วิเคราะห์", () => Shell.Try(() =>
            {
                var t = s.Target; var logs = log.Text.Split('+').Select(l => l.Trim()).Where(l => l != "").ToList(); int h = hours[span.SelectedIndex]; bool w = warn.IsChecked == true, cap = false;
                s.Run("วิเคราะห์ log ของ " + t.Label, x => { if (t.Linux) { var (lt, c2) = Lin.Logs(t, h, w, x); cap = c2; return lt; } var ev = new List<Ev>(); foreach (var l in logs) { ev.AddRange(EventReader.Read(t, l, null, h, w, x, out var c)); cap |= c; } x.Say("จัดกลุ่มและวิเคราะห์"); return Logs.Analyze(ev); }, r => { s.Shown("logs", t); Show(r, cap); });
            }));
            var file = UI.Btn("เปิดไฟล์ .evtx / .log", () =>
            {
                var d = new Microsoft.Win32.OpenFileDialog { Filter = "ไฟล์ log|*.evtx;*.log;*.txt|ทุกไฟล์|*.*" }; if (d.ShowDialog() != true) return; bool w = warn.IsChecked == true, cap = false;
                s.Run("อ่าน " + Path.GetFileName(d.FileName), x => d.FileName.EndsWith(".evtx", StringComparison.OrdinalIgnoreCase) ? Logs.Analyze(EventReader.Read(new Target(), Path.GetFileName(d.FileName), d.FileName, 0, w, x, out cap)) : Logs.TextLog(d.FileName, x), r => { s.Shown("logs", null); Show(r, cap); });
            }, "Ghost");
            var which = UI.Field("Log", log); void Os() => which.Visibility = s.Linux ? Visibility.Collapsed : Visibility.Visible; Os(); s.Os.SelectionChanged += (o, e) => Os(); // Linux รวมทุก log ไว้ใน journal เดียว
            return UI.Rows((UI.Card(UI.Bar(which, UI.Field("ย้อนหลัง", span), warn, go, file, chips)), false), (TableCard(tv), true));
        }

        // ---------- กลุ่มเครื่องและส่งไฟล์ ----------
        static UIElement GroupPage(Shell s)
        {
            var all = Groups.Load(); var shown = new List<Member>(); TableView tv = null; var group = UI.Combo(160, -1); PasswordBox Pw() => new PasswordBox { Width = 110, Height = 37 };
            TextBox wu = UI.Box("", 150, @"DOMAIN\admin"), lu = UI.Box("", 130, "root หรือผู้ใช้ sudo"); PasswordBox wp = Pw(), lp = Pw(); Account.Bind(wu, wp, () => false); Account.Bind(lu, lp, () => true); string from = "", win = @"C:\Deploy", lin = "/opt/deploy";
            Target At(DataRow r) { var m = shown[(int)(long)r["_i"]]; return new Target { Host = m.Host, Linux = m.Linux, User = (m.Linux ? lu : wu).Text.Trim(), Pass = (m.Linux ? lp : wp).Password }; }
            const string Fresh = "+ สร้างกลุ่มใหม่", Again = "เปลี่ยนชื่อกลุ่มนี้"; string at = null;
            void Fill()
            {
                at = group.SelectedItem as string; shown = all.Where(m => m.Group == at).ToList(); var t = Util.Tab("เลือก:b", "เครื่อง", "สถานะ", "รายละเอียดผล", "ชื่อเครื่อง", "ระบบ", "CPU (%):n", "หน่วยความจำ (%):n", "ดิสก์ที่เต็มสุด", "เปิดมาแล้ว", "_i:i");
                for (int i = 0; i < shown.Count; i++) t.Rows.Add(false, shown[i].Host, "", "", "", shown[i].Linux ? "Linux" : "Windows", DBNull.Value, DBNull.Value, "", "", i); tv.Set(t, "กดเพิ่มเครื่องเพื่อสร้างกลุ่มแรก");
            }
            void Names(string pick) { var n = all.Select(m => m.Group).Distinct().OrderBy(g => g, StringComparer.OrdinalIgnoreCase).ToList(); group.ItemsSource = n.Concat(n.Count > 0 ? new[] { Fresh, Again } : new[] { Fresh }).ToList(); group.SelectedIndex = Math.Max(n.IndexOf(pick), n.Count > 0 ? 0 : -1); Fill(); }
            void AddTo(bool fresh) => Shell.Try(() =>
            {
                var name = UI.Box(fresh ? "" : at ?? "", 260, "เช่น บัญชี หรือ Server"); var os = UI.Combo(150, 0, "Windows", "Linux (SSH)"); var hosts = new TextBox { Width = 790, Height = 84, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalContentAlignment = VerticalAlignment.Top, Tag = "192.168.1.10, 192.168.1.20, PC-ACC01" };
                var b = new StackPanel(); b.Children.Add(UI.Bar(UI.Field("ชื่อกลุ่ม", name), UI.Field("ระบบของเครื่องที่เพิ่ม", os))); b.Children.Add(UI.Bar(UI.Field("ชื่อเครื่องหรือ IP (หลายเครื่องคั่นด้วย , หรือขึ้นบรรทัดใหม่)", hosts))); b.Children.Add(UI.Text("กลุ่มเดียวมีทั้ง Windows และ Linux ได้ โดยเพิ่มทีละระบบ · ไม่เก็บบัญชีหรือรหัสผ่าน", 12.5, UI.Br("Mute")));
                if (!Dlg.Custom(fresh ? "สร้างกลุ่มใหม่" : "เพิ่มเครื่องเข้ากลุ่ม", b, fresh ? "สร้าง" : "เพิ่ม", "groups")) return; int n = Groups.Add(all, name.Text, os.SelectedIndex == 1, hosts.Text); Groups.Save(all); Names(all.First(m => m.Group.Equals(System.Text.RegularExpressions.Regex.Replace(name.Text, @"\s+", " ").Trim(), StringComparison.OrdinalIgnoreCase)).Group); s.Status($"เพิ่ม {n} เครื่อง");
            });
            void Rename() => Shell.Try(() =>
            {
                var name = UI.Box(at, 320); if (!Dlg.Custom("เปลี่ยนชื่อกลุ่ม", UI.Bar(UI.Field("ชื่อใหม่", name)), "เปลี่ยนชื่อ", "groups")) return;
                string now = Groups.Rename(all, at, name.Text); Groups.Save(all); Names(now); s.Status("เปลี่ยนชื่อกลุ่มเป็น " + now);
            });
            void Remove() => Shell.Try(() =>
            {
                var pick = tv.Checked().Select(r => shown[(int)(long)r["_i"]]).ToList(); if (pick.Count == 0) throw new UserError("ติ๊กเลือกเครื่องที่จะนำออกก่อน");
                if (Dlg.Ask($"นำ {pick.Count} เครื่องออกจากกลุ่ม?", Lines(pick.Select(m => m.Host)) + "\n\nเอาออกจากรายการเท่านั้น ไม่มีผลกับเครื่องเหล่านี้", "นำออก", "groups", false)) { all.RemoveAll(pick.Contains); Groups.Save(all); Names(group.SelectedItem as string); }
            });
            void Check() => Shell.Try(() =>
            {
                var t = tv.Table; if (t == null || t.Rows.Count == 0) throw new UserError("กลุ่มนี้ยังไม่มีเครื่อง กดเพิ่มเครื่องก่อน"); var rows = t.Rows.Cast<DataRow>().ToList(); var on = rows.Select(At).ToList();
                s.Run("ตรวจสถานะกลุ่ม " + group.SelectedItem, x => Groups.Each(on, 16, m => { Groups.Reach(m, 135); return Sys.GetHealth(m); }, x), r =>
                {
                    if (tv.Table != t) return; // เปลี่ยนกลุ่มไประหว่างรอ
                    for (int i = 0; i < rows.Count; i++)
                    {
                        var (h, e) = r[i]; var w = rows[i]; w["สถานะ"] = e == null ? "ออนไลน์" : e is OperationCanceledException ? Audit.Stop : e.Message.Contains("ปฏิเสธสิทธิ์") || e.Message.Contains("ไม่รับชื่อผู้ใช้") ? "บัญชีไม่ผ่าน" : "ติดต่อไม่ได้"; w["รายละเอียดผล"] = e?.Message ?? (h.Os.Contains("Server 2016") ? "คำเตือน: อัปเดต .NET ของรุ่นนี้อาจไม่สำเร็จ ฟังก์ชันอื่นใช้ได้ตามปกติ · Microsoft สิ้นสุดการสนับสนุน 12 ม.ค. 2027" : ""); if (e != null) continue;
                        var d = h.Disks.OrderByDescending(k => k.used / k.total).FirstOrDefault(); w["ชื่อเครื่อง"] = h.Name; w["ระบบ"] = h.Os.Replace("Microsoft ", ""); w["CPU (%)"] = Math.Round(h.Cpu, 1); w["หน่วยความจำ (%)"] = Math.Round(h.MemUsed * 100 / Math.Max(1, h.MemTotal), 1); w["ดิสก์ที่เต็มสุด"] = d.total > 0 ? $"{d.drive} {d.used * 100 / d.total:N0}%" : ""; w["เปิดมาแล้ว"] = $"{(int)h.Up.TotalDays} วัน {h.Up.Hours} ชม.";
                    }
                    int ok = r.Count(i => i.error == null); tv.Changed(); tv.Note = $"ออนไลน์ {ok} จาก {rows.Count} เครื่อง" + (rows.Select((w, i) => !on[i].Linux && (r[i].error?.Message.StartsWith("ติดต่อไม่ได้") ?? false)).Any(b => b) ? "\n" + Wmi.HowToOpen.Split('\n')[1] : "");
                });
            });
            void Send() => Shell.Try(() =>
            {
                var rows = tv.Checked(); if (rows.Count == 0) throw new UserError("ติ๊กเลือกเครื่องที่จะส่งไฟล์ไปก่อน"); var on = rows.Select(At).ToList(); bool hasL = on.Any(t => t.Linux), hasW = on.Any(t => !t.Linux); if (hasL && lu.Text.Trim() == "") throw new UserError("ใส่บัญชีและรหัสผ่าน Linux ก่อน");
                var src = UI.Box(from, 560, @"C:\งาน\setup.msi หรือ \\server\share\โฟลเดอร์"); var w = UI.Box(win, 380); var l = UI.Box(lin, 380); var b = new StackPanel();
                b.Children.Add(UI.Bar(UI.Field("ไฟล์หรือโฟลเดอร์ที่จะส่ง", src), UI.Btn("เลือกไฟล์", () => { var d = new Microsoft.Win32.OpenFileDialog(); if (d.ShowDialog() == true) src.Text = d.FileName; }, "Ghost"), UI.Btn("เลือกโฟลเดอร์", () => { using (var d = new System.Windows.Forms.FolderBrowserDialog()) if (d.ShowDialog() == System.Windows.Forms.DialogResult.OK) src.Text = d.SelectedPath; }, "Ghost")));
                var to = UI.Bar(); if (hasW) to.Children.Add(UI.Field("วางในโฟลเดอร์นี้บน Windows", w)); if (hasL) to.Children.Add(UI.Field("วางในโฟลเดอร์นี้บน Linux", l)); b.Children.Add(to);
                var who = UI.Text($"ส่งไป: {Lines(on.Select(t => t.Label), 12).Replace("\n", ", ")}", 13); who.Margin = new Thickness(0, 10, 0, 0); b.Children.Add(who); var tip = UI.Text("สร้างโฟลเดอร์ปลายทางให้ถ้ายังไม่มี · ถ้ามีไฟล์ชื่อเดียวกันจะถามก่อนเขียนทับ · ตรวจทุกไฟล์ว่าตรงกับต้นฉบับ (SHA-256)", 12.5, UI.Br("Mute")); tip.Margin = new Thickness(0, 10, 0, 0); b.Children.Add(tip);
                bool go = Dlg.Custom($"ส่งไฟล์ไป {rows.Count} เครื่อง", b, "เริ่มส่ง", "groups"); from = src.Text.Trim(); win = w.Text; lin = l.Text; if (!go) return; if (hasW) Parcel.Dest(false, win); if (hasL) Parcel.Dest(true, lin);
                Post(null, rows, on, rows);
            });
            void Post(Parcel p, List<DataRow> rows, List<Target> on, List<DataRow> every) => s.Run("ส่งไฟล์", x =>
            {
                bool over = p != null; var q = p ?? Parcel.Read(from, x); long sent = 0; var total = Util.Size((double)q.Bytes * on.Count);
                return (q, r: Groups.Each(on, 4, t => q.Deliver(t, t.Linux ? lin : win, over, x, n => x.Say($"ส่งแล้ว {Util.Size(Interlocked.Add(ref sent, n))} จาก {total}")), x));
            }, o =>
            {
                var taken = new List<int>();
                for (int i = 0; i < rows.Count; i++) { var (ok, e) = o.r[i]; if (e is TakenError) taken.Add(i); rows[i]["เลือก"] = e != null; rows[i]["สถานะ"] = e == null ? "ส่งแล้ว" : e is TakenError ? "ข้าม" : e is OperationCanceledException ? Audit.Stop : Audit.Fail; rows[i]["รายละเอียดผล"] = e is TakenError ? "มีไฟล์เดิมอยู่ ไม่ได้เขียนทับ: " + e.Message : e?.Message ?? ok; }
                tv.Changed();
                if (taken.Count > 0 && Dlg.Ask($"{taken.Count} เครื่องมีไฟล์ชื่อเดียวกันอยู่แล้ว", Lines(taken.Select(i => $"• {on[i].Label}: {o.r[i].error.Message}")) + "\n\nเครื่องเหล่านี้ยังไม่ได้รับไฟล์ ถ้าเขียนทับ ไฟล์เดิมจะกู้คืนไม่ได้", "เขียนทับ", "groups")) { Post(o.q, taken.Select(i => rows[i]).ToList(), taken.Select(i => on[i]).ToList(), every); return; }
                var res = Util.Tab("เครื่อง", "ผล", "รายละเอียดผล"); foreach (var r in every) res.Rows.Add(r["เครื่อง"], (string)r["สถานะ"] == "ส่งแล้ว" ? Audit.Ok : r["สถานะ"], r["รายละเอียดผล"]); int bad = res.Select($"[ผล]<>'{Audit.Ok}'").Length;
                var v = new TableView("groups", "") { Title = "send-result", Height = 300 }; v.Set(res); if (bad > 0) v.Note = "เครื่องที่ยังไม่ได้รับถูกติ๊กไว้ให้แล้ว กดส่งไฟล์อีกครั้งเพื่อส่งซ้ำเฉพาะเครื่องเหล่านี้"; Dlg.Custom(bad == 0 ? $"ส่งครบ {res.Rows.Count} เครื่อง" : $"ยังไม่ได้รับ {bad} จาก {res.Rows.Count} เครื่อง", v, "ตกลง", bad == 0 ? "groups" : "n-bad", null);
            });
            // ---------- ติดตั้งและย้อนกลับ ----------
            void Mark(DataRow r, string state, string detail, bool again) { r["เลือก"] = again; r["สถานะ"] = state; r["รายละเอียดผล"] = detail; }
            string State(Exception e) => e == null ? Audit.Ok : e is OperationCanceledException ? Audit.Stop : Audit.Fail;
            void Results(string title, List<(string host, Exception error, string text)> all, string note)
            {
                var res = Util.Tab("เครื่อง", "ผล", "รายละเอียดผล"); foreach (var i in all) res.Rows.Add(i.host, State(i.error), i.error?.Message ?? i.text); int bad = all.Count(i => i.error != null);
                var v = new TableView("groups", "") { Title = "install-result", Height = 300 }; v.Set(res); if (bad > 0) v.Note = note; Dlg.Custom(bad == 0 ? $"{title}ครบ {all.Count} เครื่อง" : $"{title}ไม่สำเร็จ {bad} จาก {all.Count} เครื่อง", v, "ตกลง", bad == 0 ? "groups" : "n-bad", null);
            }
            string pkg = "", args = "", names = ""; int stop = 1;
            void Install() => Shell.Try(() =>
            {
                var rows = tv.Checked(); if (rows.Count == 0) throw new UserError("ติ๊กเลือกเครื่องที่จะติดตั้งก่อน"); var on = rows.Select(At).ToList(); bool hasL = on.Any(t => t.Linux), all = !on.Any(t => !t.Linux); if (hasL && !all) throw new UserError("ตัวติดตั้งของ Windows และ Linux เป็นคนละไฟล์ ติ๊กทีละระบบ"); if (hasL && lu.Text.Trim() == "") throw new UserError("ใส่บัญชีและรหัสผ่าน Linux ก่อน");
                var f = UI.Box(pkg, 560, hasL ? @"C:\งาน\app.deb หรือ app.rpm" : @"C:\งาน\setup.msi หรือ setup.exe"); var a = UI.Box(args, 560, "ไม่บังคับสำหรับ .msi เช่น ALLUSERS=1"); var n = UI.Box(names, 560, "เช่น htop nginx"); var dir = UI.Check("ส่งทั้งโฟลเดอร์ของไฟล์นี้ (เมื่อตัวติดตั้งมีไฟล์ประกอบ)"); var b = new StackPanel(); var tip = UI.Text("", 12.5, UI.Br("Mute")); tip.Margin = new Thickness(0, 10, 0, 0);
                void Known() { try { var p = f.Text.Trim().Trim('"'); if (!File.Exists(p) || Package.KindOf(p) != "exe") return; var g = Package.Guess(p); if (g != "") a.Text = g; tip.Text = g != "" ? "ใส่คำสั่งเงียบให้แล้วตามชนิดของตัวติดตั้ง ตรวจกับเว็บผู้พัฒนาอีกครั้ง" : "ไม่รู้จักตัวติดตั้งแบบนี้ ให้หาคำสั่งติดตั้งแบบเงียบจากเว็บผู้พัฒนา"; } catch (Exception e) when (e is UserError || e is IOException || e is UnauthorizedAccessException) { } } // ข้อความผิดพลาดแสดงตอนกดถัดไป
                f.LostFocus += (o, e) => { if (f.Text.Trim() != pkg) Known(); };
                b.Children.Add(UI.Bar(UI.Field("ไฟล์ติดตั้ง", f), UI.Btn("เลือกไฟล์", () => { var d = new Microsoft.Win32.OpenFileDialog { Filter = hasL ? "Linux (*.deb;*.rpm)|*.deb;*.rpm" : "Windows (*.msi;*.exe)|*.msi;*.exe" }; if (d.ShowDialog() == true) { f.Text = d.FileName; a.Text = ""; Known(); } }, "Ghost")));
                if (hasL) b.Children.Add(UI.Bar(UI.Field("หรือชื่อแพ็กเกจจาก repository (คั่นด้วยช่องว่าง)", n))); else { b.Children.Add(UI.Bar(UI.Field("คำสั่งเงียบหรือตัวเลือกเพิ่ม (อย่าใส่รหัสผ่าน ผู้ใช้เครื่องนั้นอาจเห็นได้)", a))); b.Children.Add(dir); } b.Children.Add(tip);
                var ways = Ways(b, on);
                bool go = Dlg.Custom($"ติดตั้งโปรแกรมที่ {on.Count} เครื่อง", b, "ตรวจก่อนติดตั้ง", "groups"); pkg = f.Text.Trim(); args = a.Text.Trim(); names = n.Text.Trim(); if (!go) return; if (hasL && pkg != "" && names != "") throw new UserError("เลือกอย่างเดียว: ไฟล์ติดตั้ง หรือชื่อแพ็กเกจ"); bool whole = dir.IsChecked == true;
                Steps(rows, on, ways(), x =>
                {
                    var p = hasL && names != "" ? new Package { Kind = "repo", Names = names.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries).ToList(), Signer = "ระบบของเครื่องปลายทางตรวจลายเซ็นของ repository ให้", Trusted = true } : Package.Read(pkg, whole, args, x); var old = Installer.History(); return (p, c: Groups.Each(on, 8, t => Installer.Look(t, p, old, x), x));
                });
            });
            /// <summary>ส่วนที่เหมือนกันของหน้าต่างติดตั้ง: ทำเมื่อไร ลองเครื่องเดียวก่อนไหม และหยุดเมื่อใด</summary>
            Func<(When when, bool pilot, int max)> Ways(StackPanel b, List<Target> on)
            {
                var try1 = UI.Check($"ลองกับ {on[0].Label} เครื่องเดียวก่อน แล้วถามก่อนทำที่เหลือ", true); var limits = new[] { 1, 3, 5, 0 }; var lim = UI.Combo(170, stop, "ไม่สำเร็จ 1 เครื่อง", "ไม่สำเร็จ 3 เครื่อง", "ไม่สำเร็จ 5 เครื่อง", "ไม่หยุดเอง"); lim.SelectionChanged += (o, e) => stop = lim.SelectedIndex; var many = UI.Bar(UI.Field("หยุดเมื่อ", lim), try1); var (box, get) = WhenBox(on1 => many.Visibility = on1 ? Visibility.Collapsed : Visibility.Visible, on.Count); b.Children.Add(box); if (on.Count > 1) b.Children.Add(many);
                var who = UI.Text($"ติดตั้งที่: {Lines(on.Select(t => t.Label), 12).Replace("\n", ", ")}", 13); who.Margin = new Thickness(0, 10, 0, 0); b.Children.Add(who); return () => (get(), on.Count > 1 && try1.IsChecked == true, limits[stop]);
            }
            void FromStore() => Shell.Try(() =>
            {
                var rows = tv.Checked(); if (rows.Count == 0) throw new UserError("ติ๊กเลือกเครื่องที่จะอัปเดตก่อน"); var on = rows.Select(At).ToList(); if (on.Any(t => t.Linux)) throw new UserError("คลังอัปเดตใช้กับ Windows เท่านั้น เอาเครื่อง Linux ออกก่อน"); if (Store.Root == "") throw new UserError("ยังไม่ได้ตั้งที่เก็บไฟล์อัปเดต ไปที่หน้า \"คลังอัปเดต\" ก่อน");
                var b = new StackPanel(); b.Children.Add(UI.Text($"โปรแกรมจะดูว่าแต่ละเครื่องขาดอัปเดตตัวใดในคลัง แล้วแสดงให้ยืนยันก่อนติดตั้ง\nคลัง: {Store.Root}", 13.5)); var ways = Ways(b, on); if (!Dlg.Custom($"อัปเดต {on.Count} เครื่องจากคลัง", b, "ตรวจว่าขาดอะไร", "store")) return;
                Steps(rows, on, ways(), x => { var all = Store.List(Store.Root, x); if (all.Count == 0) throw new UserError("คลังยังว่างอยู่ เพิ่มอัปเดตที่หน้า \"คลังอัปเดต\" ก่อน"); var ready = new Dictionary<string, Package>(); return (new Package { Kind = "msu", Trusted = true, Signer = "ทุกไฟล์ลงลายเซ็นโดย Microsoft (ตรวจแล้วถูกต้อง)" }, Groups.Each(on, 8, t => Store.Plan(t, all, ready, x), x)); });
            });
            /// <summary>ตรวจทุกเครื่อง แสดงให้ยืนยัน แล้วติดตั้งหรือตั้งเวลา</summary>
            void Steps(List<DataRow> rows, List<Target> on, (When when, bool pilot, int max) way, Func<Ctx, (Package p, (Installer.Check value, Exception error)[] c)> look)
            {
                var (when, pilot, max) = way; bool hasL = on.Any(t => t.Linux);
                s.Run("ตรวจก่อนติดตั้ง", look, r =>
                {
                    string Say(Installer.Check c, Exception e) => e is Unsupported ? "ไม่รองรับ" : e != null ? "ทำไม่ได้" : c.Skip ? "ข้าม" : c.Note != "" ? "พร้อม มีคำเตือน" : "พร้อม"; var p = r.p; bool store = p.Kind == "msu"; var t = Util.Tab("เครื่อง", "สถานะ", "รายละเอียดผล", "เวอร์ชันเดิม", "หลังติดตั้ง", "ย้อนกลับ"); var ok = new List<int>();
                    for (int i = 0; i < on.Count; i++) { var (c, e) = r.c[i]; bool can = e == null && !c.Skip; if (can) ok.Add(i); t.Rows.Add(on[i].Label, Say(c, e), e?.Message ?? c?.Note ?? "", c?.Now ?? "", c?.After ?? "", c?.Back ?? ""); Mark(rows[i], Say(c, e), e?.Message ?? string.Join(" · ", new[] { c.After, c.Note }.Where(n => n != "")), can || e != null && !(e is Unsupported)); }
                    tv.Changed(); var info = new StackPanel(); info.Children.Add(UI.Text($"{p.Label}{(p.Files == null ? "" : " · " + Util.Size(p.Files.Bytes))}", 14, null, true)); if (!store || ok.Count > 0) info.Children.Add(UI.Text(p.Signer, 13, p.Trusted ? UI.Br("Ink") : new SolidColorBrush(Iso.C("#FBBF24")))); if (p.Files != null) info.Children.Add(UI.Text("SHA-256 " + p.Files.Id, 12, UI.Br("Mute")));
                    var v = new TableView("groups", "") { Title = "install-check", Height = 260 }; v.Set(t); info.Children.Add(v); info.Children.Add(UI.Text((when?.Reboot == true ? "ติดตั้งแบบเงียบ รีสตาร์ตเองเมื่อจำเป็น" : "ติดตั้งแบบเงียบ ไม่รีสตาร์ตเครื่องให้") + (store ? " · อัปเดต Windows มีผลหลังรีสตาร์ต" : " และย้อนกลับไม่คืนข้อมูลที่เวอร์ชันใหม่แปลงไปแล้ว"), 12.5, UI.Br("Mute")));
                    void Drop() { if (hasL) s.Run("ลบไฟล์ที่เตรียมไว้", x => Groups.Each(ok.Select(i => on[i]).ToList(), 8, m => { LinUpdates.Forget(m, r.c[on.IndexOf(m)].value.Plan); return 0; }, x), _ => { }); }
                    if (ok.Count == 0) { Dlg.Custom(store ? "ไม่มีเครื่องที่อัปเดตได้ตอนนี้" : "ไม่มีเครื่องที่ต้องติดตั้ง", info, "ตกลง", "groups", null); return; } if (when != null) info.Children.Add(UI.Text("เริ่มได้ " + when.All(ok.Count), 14, null, true)); if (!Dlg.Custom(when != null ? $"ตั้งเวลาติดตั้งที่ {ok.Count} เครื่อง?" : $"ติดตั้งที่ {ok.Count} เครื่อง?", info, when != null ? "ตั้งเวลา" : pilot && ok.Count > 1 ? "ลองเครื่องแรก" : "ติดตั้ง", "groups")) { Drop(); return; }
                    if (when != null)
                    {
                        s.Run("ตั้งเวลาติดตั้ง " + p.Label, x => { Installer.Keep(p, x); var go2 = ok.Select(i => on[i]).ToList(); return Groups.Each(go2, 4, m => Later.Install(m, p, r.c[on.IndexOf(m)].value, when.For(go2.IndexOf(m)), x), x); }, o =>
                        {
                            for (int i = 0; i < ok.Count; i++) Mark(rows[ok[i]], o[i].error == null ? "ตั้งเวลาแล้ว" : State(o[i].error), o[i].error?.Message ?? o[i].value, o[i].error != null); tv.Changed(); Results("ตั้งเวลา", ok.Select((n1, i) => (on[n1].Label, o[i].error, o[i].value)).ToList(), "เครื่องที่ยังไม่สำเร็จถูกติ๊กไว้ให้แล้ว แก้สาเหตุแล้วลองอีกครั้ง");
                        });
                        return;
                    }
                    var got = new List<(string, Exception, string)>();
                    void Go(List<int> part, List<int> rest)
                    {
                        foreach (var i in part) Mark(rows[i], "กำลังติดตั้ง", "", true); tv.Changed();
                        s.Run("ติดตั้ง " + p.Label, x => { try { return Installer.All(part.Select(i => on[i]).ToList(), part.Select(i => r.c[i].value).ToList(), p, max, x); } catch (Exception e) { return part.Select(_ => (value: (string)null, error: e)).ToArray(); } }, o => // ผิดพลาดก่อนเริ่มเครื่องแรกก็ต้องแสดงผลในทุกแถว
                    {
                        for (int i = 0; i < part.Count; i++) { var (m, e) = o[i]; got.Add((on[part[i]].Label, e, m)); Mark(rows[part[i]], e == null ? "ติดตั้งแล้ว" : State(e), e?.Message ?? m, e != null); } tv.Changed();
                        if (rest.Count > 0) { ok = rest; if (Dlg.Ask(o[0].error == null ? "เครื่องแรกผ่าน" : "เครื่องแรกไม่สำเร็จ", $"{on[part[0]].Label}: {o[0].error?.Message ?? o[0].value}\n\n{(store ? "รีสตาร์ตเครื่องนั้นแล้วดูว่าใช้งานได้ปกติก่อนได้" : "ลองเปิดโปรแกรมที่เครื่องนั้นดูก่อนได้")} หน้าต่างนี้รอได้\nอีก {rest.Count} เครื่อง: {Lines(rest.Select(i => on[i].Label), 12).Replace("\n", ", ")}", $"ทำอีก {rest.Count} เครื่อง", "groups", o[0].error != null)) { Go(rest, new List<int>()); return; } Drop(); }
                        Results("ติดตั้ง", got, "เครื่องที่ยังไม่สำเร็จถูกติ๊กไว้ให้แล้ว แก้สาเหตุแล้วกดติดตั้งโปรแกรมอีกครั้ง");
                    });
                    }
                    bool one = pilot && ok.Count > 1; Go(one ? ok.Take(1).ToList() : ok, one ? ok.Skip(1).ToList() : new List<int>());
                });
            }
            void Undo() => Shell.Try(() =>
            {
                var hist = Installer.History(); var mine = Installer.Latest(hist).Where(d => shown.Any(m => m.Linux == d.Linux && m.Host.Equals(d.Host, StringComparison.OrdinalIgnoreCase))).ToList(); if (mine.Count == 0) throw new UserError("ไม่มีโปรแกรมให้ย้อนกลับในกลุ่มนี้\nย้อนได้เฉพาะที่ติดตั้งจาก IT Toolbox เครื่องนี้ ดูรายการที่ย้อนไปแล้วได้ในบันทึกการทำงาน");
                var v = new TableView("groups", "") { Title = "install-history", Height = 300, PickAll = true }; var way = UI.Combo(250, 0, "กลับเป็นเวอร์ชันเดิม", "ถอนออกอย่างเดียว (Windows)");
                void Fill2() { var t = Util.Tab("เลือก:b", "เมื่อ:d", "เครื่อง", "โปรแกรม", "เวอร์ชัน", "ย้อนแล้วได้", "_i:i"); for (int i = 0; i < mine.Count; i++) { var d = mine[i]; t.Rows.Add(false, d.When, d.Host, d.Name, d.From == "" ? d.To : $"{d.From} → {d.To}", Installer.Plan(d, hist, way.SelectedIndex == 1).how, i); } v.Set(t); } Fill2(); way.SelectionChanged += (o, e) => Fill2();
                var b = new StackPanel(); b.Children.Add(UI.Bar(UI.Field("วิธีย้อน", way), UI.Btn("เปิดที่เก็บตัวติดตั้ง", () => Shell.Try(() => UI.Open(Installer.Folder)), "Ghost"))); b.Children.Add(v); b.Children.Add(UI.Text("แสดงเฉพาะการติดตั้งครั้งล่าสุดของแต่ละโปรแกรม · คืนเฉพาะตัวโปรแกรม ไม่คืนข้อมูลที่เวอร์ชันใหม่แปลงไปแล้ว", 12.5, UI.Br("Mute")));
                if (!Dlg.Custom("ย้อนกลับโปรแกรมที่ติดตั้งไป", b, "ย้อนกลับที่เลือก", "groups")) return; bool only = way.SelectedIndex == 1; var pick = v.Checked().Select(r => mine[(int)(long)r["_i"]]).ToList(); if (pick.Count == 0) throw new UserError("ติ๊กเลือกรายการที่จะย้อนก่อน");
                if (pick.GroupBy(d => d.Host.ToLowerInvariant()).Any(g => g.Count() > 1)) throw new UserError("เลือกได้เครื่องละ 1 รายการต่อครั้ง"); var no = pick.FirstOrDefault(d => !Installer.Plan(d, hist, only).ok); if (no != null) throw new UserError($"{no.Host}: {no.Name}\n{Installer.Plan(no, hist, only).how}"); if (pick.Any(d => d.Linux) && lu.Text.Trim() == "") throw new UserError("ใส่บัญชีและรหัสผ่าน Linux ก่อน");
                if (!Dlg.Ask($"ย้อนกลับ {pick.Count} เครื่อง?", Lines(pick.Select(d => $"• {d.Host}: {d.Name} {d.To}\n   {Installer.Plan(d, hist, only).how}")) + "\n\nโปรแกรมที่เปิดอยู่อาจถูกปิดทันที", "ยืนยันย้อนกลับ", "groups")) return;
                var on = pick.Select(d => new Target { Host = d.Host, Linux = d.Linux, User = (d.Linux ? lu : wu).Text.Trim(), Pass = (d.Linux ? lp : wp).Password }).ToList();
                void Row(int i, string state, string detail) { foreach (var w in tv.Table.Rows.Cast<DataRow>().Where(w => { var t = At(w); return t.Linux == on[i].Linux && t.Host.Equals(on[i].Host, StringComparison.OrdinalIgnoreCase); })) Mark(w, state, detail, false); }
                for (int i = 0; i < on.Count; i++) Row(i, "กำลังย้อนกลับ", ""); tv.Changed();
                s.Run("ย้อนกลับโปรแกรม", x => Groups.Each(on, 4, t => Installer.Undo(t, pick[on.IndexOf(t)], hist, only, x), x), r => { for (int i = 0; i < on.Count; i++) Row(i, r[i].error == null ? "ย้อนกลับแล้ว" : State(r[i].error), r[i].error?.Message ?? r[i].value); tv.Changed(); Results("ย้อนกลับ", on.Select((t, i) => (t.Label, r[i].error, r[i].value)).ToList(), "แก้สาเหตุแล้วกดย้อนกลับอีกครั้ง"); });
            });
            tv = new TableView("groups", "กดเพิ่มเครื่องเพื่อสร้างกลุ่มแรก", UI.Btn("นำออกจากกลุ่ม", Remove, "Ghost"), UI.Btn("ย้อนกลับ", Undo, "Ghost"), UI.Btn("อัปเดตจากคลัง", FromStore, "Ghost"), UI.Btn("ติดตั้งโปรแกรม", Install, "Ghost"), UI.Btn("ส่งไฟล์", Send)) { Title = "group-status", PickAll = true }; Names("");
            group.SelectionChanged += (o, e) =>
            {
                var pick = group.SelectedItem as string; if (pick == Fresh || pick == Again) group.Dispatcher.BeginInvoke((Action)(() => { group.SelectedItem = at; if (pick == Fresh) AddTo(true); else Rename(); })); // กลับไปกลุ่มเดิมก่อน กดยกเลิกแล้วผลและช่องที่ติ๊กไว้จึงยังอยู่
                else if (pick != null && pick != at) Fill();
            };
            return UI.Rows((UI.Card(UI.Bar(UI.Field("กลุ่ม", group), UI.Btn("เพิ่มเครื่อง", () => AddTo(false), "Ghost"), UI.Field("บัญชี Windows", wu), UI.Field("รหัสผ่าน Windows", wp), UI.Field("บัญชี Linux", lu), UI.Field("รหัสผ่าน Linux", lp), UI.Btn("ตรวจสถานะ", Check))), false), (TableCard(tv), true));
        }

        // ---------- คลังอัปเดต ----------
        static UIElement StorePage(Shell s)
        {
            var at = UI.Box(Store.Root, 420, @"D:\Updates หรือ \\เครื่อง\แชร์"); var spare = UI.Box(Store.Spare.ToString(), 90); TableView tv = null; List<Stock> all = null; string arch = "x64";
            void Load() { if (Store.Root == "") { tv.Set(new DataTable(), "เลือกที่เก็บไฟล์อัปเดตด้านบนก่อน\nใช้ได้ทั้งไดรฟ์ในเครื่องและแชร์"); return; } tv.Wait(s.Busy, "รีเฟรช"); s.Next(() => s.Run("อ่านคลังอัปเดต", x => (l: Store.List(Store.Root, x), free: Util.Free(Store.Root)), r => { all = r.l; tv.Set(Store.Table(all), "คลังยังว่างอยู่ กด \"เพิ่มจาก Microsoft\" เพื่อเก็บอัปเดตเดือนล่าสุด"); tv.Note = all.Count == 0 ? "" : $"ใช้ไป {Util.Size(all.Sum(i => i.Bytes))} · ที่เก็บเหลือ {Util.Size(r.free)} · ติดตั้งให้เครื่องอื่นได้ที่หน้า กลุ่มเครื่อง > อัปเดตจากคลัง"; })); }
            void Folder() { using (var d = new System.Windows.Forms.FolderBrowserDialog { Description = "เลือกที่เก็บไฟล์อัปเดต", SelectedPath = at.Text }) if (d.ShowDialog() == System.Windows.Forms.DialogResult.OK) at.Text = d.SelectedPath; }
            void Keep() => Shell.Try(() =>
            {
                if (!int.TryParse(spare.Text.Trim(), out var gb) || gb < 1 || gb > 10000) throw new UserError("พื้นที่ที่เว้นไว้ต้องเป็นตัวเลข 1 ถึง 10000 GB"); string to = at.Text, was = Store.Root;
                s.Run("ตรวจที่เก็บ", x => { var p = Store.Check(to); int old = was == "" ? 0 : Count(was, x); return (path: p, old, twin: old > 0 && Twin(was, p)); }, r =>
                {
                    Store.Spare = gb; bool same = r.path.Equals(was, StringComparison.OrdinalIgnoreCase), move = !same && r.old > 0 && !r.twin && Dlg.Ask($"ย้ายไฟล์เดิม {r.old} รายการตามไปด้วยไหม?", $"จาก {was}\nไป {r.path}\n\nคัดลอกและตรวจทีละรายการ แล้วจึงลบของเดิม ถ้าไม่ย้าย ไฟล์เดิมจะยังอยู่ที่เดิม", "ย้ายไปด้วย", "store", false, "ไม่ย้าย");
                    s.Run("เปลี่ยนที่เก็บ", x => Store.Use(r.path, move, x), m => { at.Text = Store.Root; Audit.Add("ตั้งที่เก็บอัปเดต", new Target(), $"{Store.Root} · เว้นว่าง {gb} GB", Audit.Ok, m); Dlg.Info("บันทึกแล้ว", $"{m}\n{Store.Root}", "store"); Load(); });
                });
            });
            int Count(string root, Ctx x) { try { return Store.List(root, x).Count; } catch (UserError) { return 0; } } // ที่เก็บเดิมเข้าไม่ได้แล้ว ต้องยังเปลี่ยนไปที่ใหม่ได้
            bool Twin(string a, string b) { try { return Store.Same(a, b); } catch (UserError) { return false; } } // ที่เก็บเดิมเขียนไม่ได้: ให้ Use แจ้งเมื่อเลือกย้าย
            void Need() { if (Store.Root == "") throw new UserError("เลือกที่เก็บไฟล์อัปเดตแล้วกด \"ใช้ที่เก็บนี้\" ก่อน"); }
            void Add() => Shell.Try(() =>
            {
                Need(); var mine = Store.Mine; var b = new StackPanel(); b.Children.Add(UI.Text("เครื่องนี้จะค้นหาและดาวน์โหลดจาก Microsoft Update Catalog โดยตรง เลือกเฉพาะรุ่นที่มีใช้งาน", 13.5)); var wrap = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) }; var boxes = Store.Wins.Select(w => { var c = UI.Check(w, mine.Contains(w)); c.Width = 190; wrap.Children.Add(c); return c; }).ToList(); var cpu = UI.Combo(150, arch == "x64" ? 0 : 1, "x64", "arm64"); b.Children.Add(wrap); b.Children.Add(UI.Bar(UI.Field("CPU", cpu)));
                if (!Dlg.Custom("เพิ่มอัปเดตจาก Microsoft", b, "ค้นหา", "store")) return; var pick = Store.Wins.Where((w, i) => boxes[i].IsChecked == true).ToArray(); if (pick.Length == 0) throw new UserError("เลือกรุ่น Windows อย่างน้อย 1 รุ่น"); Store.Mine = pick; arch = (string)cpu.SelectedItem;
                s.Run("ค้นหาอัปเดต", x => (f: Store.Search(pick, arch, x), have: Store.List(Store.Root, x), free: Util.Free(Store.Root)), r =>
                {
                    if (r.f.Count == 0) { Dlg.Info("ไม่พบอัปเดต", $"Microsoft ไม่มีอัปเดตของรุ่นที่เลือกสำหรับ {arch}", "store"); return; } var best = Store.Newest(r.f); r.f = r.f.OrderBy(f => best.Contains(f) ? 0 : 1).ToList(); bool Has(Stock i) => r.have.Any(h => h.Win == i.Win && h.Arch == i.Arch && h.Kb == i.Kb);
                    var t = Util.Tab("เลือก:b", "รุ่น Windows", "ชนิด", "KB", "ขนาด (MB):n", "ออกเมื่อ", "สถานะ", "รายการ", "_i:i"); for (int i = 0; i < r.f.Count; i++) { var f = r.f[i]; bool has = Has(f); t.Rows.Add(best.Contains(f) && !has, f.Win, f.Kind, f.Kb, Math.Round((double)f.Bytes / Util.MB, 1), f.Date > default(DateTime) ? f.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "", has ? "มีในคลังแล้ว" : best.Contains(f) ? "ล่าสุด" : "", f.Title, i); }
                    var v = new TableView("store", "") { Title = "catalog", Height = 380, PickAll = true }; v.Set(t); v.Note = $"ติ๊กตัวล่าสุดของแต่ละรุ่นไว้ให้แล้ว · อัปเดตรายเดือนรวมของเดือนก่อนหน้าไว้ครบ จึงไม่ต้องเก็บตัวเก่า · ที่เก็บเหลือ {Util.Size(r.free)}"; if (!Dlg.Custom($"พบ {r.f.Count} รายการ", v, "ดาวน์โหลดที่เลือก", "store")) return;
                    var want = v.Checked().Select(w => r.f[(int)(long)w["_i"]]).ToList(); if (want.Count == 0) throw new UserError("ติ๊กเลือกรายการที่จะดาวน์โหลดก่อน"); Get(want);
                });
            });
            void Get(List<Stock> want) => s.Run("ดาวน์โหลดอัปเดต", x =>
            {
                var r = Util.Tab("ผล", "รุ่น Windows", "KB", "รายละเอียดผล"); foreach (var w in want) { string ok = null, bad = null; try { x.Check(); ok = Store.Fetch(w, x); } catch (OperationCanceledException) { bad = "ยกเลิก"; } catch (Exception e) { bad = e.Message; } r.Rows.Add(bad == null ? Audit.Ok : bad == "ยกเลิก" ? Audit.Stop : Audit.Fail, w.Win, w.Kb, ok ?? bad); Audit.Add("ดาวน์โหลดอัปเดตเข้าคลัง", new Target(), w.Title, bad == null ? Audit.Ok : bad == "ยกเลิก" ? Audit.Stop : Audit.Fail, ok ?? bad); }
                List<Stock> now; try { now = Store.List(Store.Root, new Ctx()); } catch (UserError) { now = new List<Stock>(); } return (r, old: now.Where(i => !Store.Latest(i, now)).ToList()); // ยกเลิกหรือแชร์หลุดตอนท้าย ต้องยังเห็นว่าตัวใดเสร็จแล้ว
            }, o => { var r = o.r; int bad = r.Select($"[ผล]<>'{Audit.Ok}'").Length; var v = new TableView("store", "") { Title = "download-result", Height = 300 }; v.Set(r); Load(); Dlg.Custom(bad == 0 ? $"เก็บครบ {r.Rows.Count} รายการ" : $"ยังไม่ได้ {bad} จาก {r.Rows.Count} รายการ", v, "ตกลง", bad == 0 ? "store" : "n-bad", null); if (o.old.Count > 0) Remove(o.old, "ตัวใหม่กว่าที่มีในคลังใช้แทนได้แล้ว\n"); });
            void Import() => Shell.Try(() =>
            {
                Need(); var d = new Microsoft.Win32.OpenFileDialog { Filter = "Windows Update (*.msu)|*.msu", Multiselect = true, Title = "เลือกไฟล์ .msu ทั้งหมดของ KB เดียวกัน" }; if (d.ShowDialog() != true) return; var win = UI.Combo(240, 0, new[] { "อ่านจากไฟล์" }.Concat(Store.Wins).ToArray());
                var b = new StackPanel(); b.Children.Add(UI.Text(Lines(d.FileNames.Select(System.IO.Path.GetFileName)), 13.5)); b.Children.Add(UI.Bar(UI.Field("ใช้กับ Windows รุ่น", win))); if (!Dlg.Custom("นำไฟล์เข้าคลัง", b, "นำเข้า", "store")) return; var w = win.SelectedIndex == 0 ? "" : (string)win.SelectedItem;
                s.Run("นำไฟล์เข้าคลัง", x => Store.Import(d.FileNames, w, x), m => { Dlg.Info("นำไฟล์เข้าคลัง", m, "store"); Load(); }, log: new Target(), detail: string.Join(", ", d.FileNames));
            });
            void Drop() => Shell.Try(() =>
            {
                var pick = tv.Checked().Select(r => all[(int)(long)r["_i"]]).ToList(); if (pick.Count == 0) throw new UserError("ติ๊กเลือกรายการที่จะลบก่อน"); Remove(pick, "");
            });
            void Remove(List<Stock> pick, string why)
            {
                if (!Dlg.Ask($"ลบ {pick.Count} รายการออกจากคลัง?", why + Lines(pick.Select(p => $"• {p.Win} {p.Arch}: {p.Label}")) + $"\n\nคืนพื้นที่ {Util.Size(pick.Sum(p => p.Bytes))} ดาวน์โหลดใหม่ได้ภายหลัง เครื่องที่ติดตั้งไปแล้วไม่ได้รับผลกระทบ", "ลบออกจากคลัง", "store")) return;
                s.Run("ลบออกจากคลัง", x => { foreach (var p in pick) { x.Check(); x.Say("ลบ " + p.Kb); Store.Drop(p); } return 0; }, _ => Load(), log: new Target(), detail: string.Join(", ", pick.Select(p => $"{p.Win} {p.Kb}")));
            }
            tv = new TableView("store", "", UI.Btn("ลบ", Drop, "Danger")) { Title = "update-store", PickAll = true };
            var top = new StackPanel(); top.Children.Add(UI.Bar(UI.Field("ที่เก็บไฟล์อัปเดต", at), UI.Btn("เลือกโฟลเดอร์", Folder, "Ghost"), UI.Field("เว้นว่าง (GB)", spare), UI.Btn("ใช้ที่เก็บนี้", Keep), UI.Btn("เปิดโฟลเดอร์", () => Shell.Try(() => { Need(); UI.Open(Store.Root); }), "Ghost"))); var add = UI.Bar(UI.Btn("เพิ่มจาก Microsoft", Add), UI.Btn("นำไฟล์เข้า", Import, "Ghost"), UI.Btn("รีเฟรช", Load, "Ghost")); add.Margin = new Thickness(0, 8, 0, 0); top.Children.Add(add); // อยู่นอกตาราง เพราะแถบปุ่มของตารางซ่อนเมื่อคลังว่าง
            var ui = UI.Rows((UI.Card(top), false), (TableCard(tv), true)); Load(); return ui;
        }

        // ---------- บันทึกการทำงาน ----------
        static UIElement AuditPage(Shell s)
        {
            int Now() => Math.Max(0, Array.FindIndex(Audit.Keeps, k => k.days == Audit.Keep)); int was = Now(); var keep = UI.Combo(120, was, Audit.Keeps.Select(k => k.name).ToArray()); var tv = new TableView("audit", "ยังไม่มีบันทึก") { Title = "audit" };
            void Load() => s.Run("อ่านบันทึก", Audit.Read, r =>
            {
                tv.Set(r.table, "ยังไม่มีบันทึก งานที่แก้ไขเครื่องจะแสดงที่นี่"); if (r.table.Rows.Count == 0) return;
                tv.Note = r.bad == "" ? $"ตั้งแต่ {r.table.Compute("MIN([เมื่อ])", ""):yyyy-MM-dd} · ลำดับบันทึกครบ ไม่พบการแก้ไข" : $"ลำดับบันทึกขาด {r.bad} · อาจถูกแก้ไขหรือลบบางบรรทัด";
            }, true);
            keep.SelectionChanged += (o, e) => Shell.Try(() =>
            {
                int to = keep.SelectedIndex; if (to == was) return; var (name, days) = Audit.Keeps[to]; bool less = days != 0 && (Audit.Keeps[was].days == 0 || days < Audit.Keeps[was].days);
                if (less && !Dlg.Ask($"เก็บบันทึกแค่ {name}?", "เดือนที่เก่ากว่านี้จะถูกลบทันที กู้คืนไม่ได้\nถ้ากฎหมายหรือองค์กรกำหนดให้เก็บนานกว่านี้ ให้ส่งออกหรือสำเนาไว้ก่อน", "เปลี่ยน", "audit")) { keep.SelectedIndex = was; return; }
                Audit.Keep = days; Audit.Add("เปลี่ยนระยะเก็บบันทึก", new Target(), $"{Audit.Keeps[was].name} → {name}", Audit.Ok); was = to; Load();
            });
            int topic = 0; const string D = "yyyy-MM-dd"; var from = UI.Box(DateTime.Today.AddDays(-6).ToString(D, CultureInfo.InvariantCulture), 140, "ปปปป-ดด-วว"); var to = UI.Box(DateTime.Today.ToString(D, CultureInfo.InvariantCulture), 140, "ปปปป-ดด-วว"); var span = UI.Combo(150, 0, "ทุกวัน", "วันนี้", "7 วันล่าสุด", "30 วันล่าสุด", "กำหนดเอง"); var custom = new StackPanel { Orientation = Orientation.Horizontal, Visibility = Visibility.Collapsed };
            void Show() => Shell.Try(() =>
            {
                DateTime Day(TextBox b) => DateTime.TryParseExact(b.Text.Trim(), D, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : throw new UserError("รูปแบบวันที่: ปปปป-ดด-วว (ค.ศ.) เช่น " + DateTime.Today.ToString(D, CultureInfo.InvariantCulture));
                bool own = span.SelectedIndex == 4; custom.Visibility = own ? Visibility.Visible : Visibility.Collapsed; DateTime b2 = own ? Day(to) : DateTime.Today, a = own ? Day(from) : b2.AddDays(-new[] { 0, 0, 6, 29 }[span.SelectedIndex]); if (a > b2) throw new UserError("วันเริ่มต้องไม่หลังวันสิ้นสุด");
                tv.Also = string.Join(" AND ", new[] { topic == 0 ? "" : $"[_topic] = '{Audit.Topics[topic]}'", span.SelectedIndex == 0 ? "" : Audit.Between(a, b2) }.Where(f => f != ""));
            });
            custom.Children.Add(UI.When("ตั้งแต่วันที่", from, D)); custom.Children.Add(UI.When("ถึงวันที่", to, D)); custom.Children.Add(UI.Btn("แสดง", Show, "Ghost")); span.SelectionChanged += (o, e) => Show(); var seg = UI.Seg(Audit.Topics, i => { topic = i; Show(); }); seg.Margin = new Thickness(0, 8, 0, 0);
            var says = UI.Text("ไม่บันทึกรหัสผ่านหรือเนื้อหาไฟล์", 12.5, UI.Br("Mute")); says.VerticalAlignment = VerticalAlignment.Bottom; says.Margin = new Thickness(6, 0, 0, 12);
            var ui = UI.Rows((UI.Card(UI.Rows((UI.Bar(UI.Field("ช่วงวันที่ดู", span), custom, UI.Btn("รีเฟรช", Load), UI.Field("เก็บย้อนหลัง", keep), UI.Btn("เปิดโฟลเดอร์", () => Shell.Try(() => UI.Open(Audit.Dir)), "Ghost"), says), false), (seg, false))), false), (TableCard(tv), true)); ui.Loaded += (o, e) => Load(); return ui;
        }

        // ---------- อัปเดต ----------
        static UIElement UpdatePage(Shell s)
        {
            int cur = 0; TableView tv = null; Target at = null; List<Upd> list = null; var cache = new DataTable[3]; var notes = new string[3]; Button info = null, page = null, undo = null, up = null;
            void Load() => Shell.Try(() =>
            {
                var t = s.Target; int c = cur; if (at == null || at.Label != t.Label || at.Linux != t.Linux) Array.Clear(cache, 0, 3); tv.Title = $"{t.Label}-{(c == 0 ? "updates" : c == 1 ? "update-history" : "drivers")}";
                void Done(DataTable r, string note, List<Upd> l) { at = t; s.Shown("updates", t); cache[c] = r; notes[c] = note; if (c == 0) list = l; if (c == cur) Show(); }
                if (c == 0) s.Run("ตรวจอัปเดตของ " + t.Label, x => Updates.Find(t, x), r => { int N(string n) => r.list.Count(u => u.Need == n); Done(Updates.Table(r.list), (r.list.Count > 0 ? $"จำเป็น {N(Upd.Must)} · แนะนำ {N(Upd.Should)} · เลือกได้ {N(Upd.IfNeeded)}" : "") + (r.note == "" ? "" : (r.list.Count > 0 ? " · " : "") + r.note), r.list); });
                else s.Run((c == 1 ? "อ่านประวัติอัปเดตของ " : "อ่านไดรเวอร์ของ ") + t.Label, x => c == 1 ? Updates.History(t, x) : Updates.DriverTable(t), r => Done(r, "", null));
            });
            void Show() { tv.Set(cache[cur], cur == 0 ? "ทุกอย่างเป็นเวอร์ชันล่าสุดแล้ว" : "ยังไม่มีประวัติ"); tv.Note = notes[cur]; }
            void Pick(int i) { cur = i; info.Visibility = up.Visibility = i == 0 ? Visibility.Visible : Visibility.Collapsed; page.Visibility = i != 1 ? Visibility.Visible : Visibility.Collapsed; undo.Visibility = i != 0 ? Visibility.Visible : Visibility.Collapsed; if (cache[i] != null) { Show(); return; } tv.Wait(s.Busy, "ตรวจสอบ"); s.Next(() => { if (cache[cur] == null) Load(); }); }
            DataRowView Sel() => tv.Selected ?? throw new UserError("คลิกเลือกรายการในตารางก่อน");
            Upd U() => list[(int)(long)Sel()["_i"]];
            void Detail() => Shell.Try(() => { if (cur != 0) { Dlg.Row(Sel()); return; } var u = U(); var t = at; s.Run("อ่านรายละเอียดของ " + u.Name, x => Updates.Detail(t, u, x), r => Dlg.Row(r.DefaultView[0])); });
            void Web() => Shell.Try(() =>
            {
                void Go(string url) { if (Dlg.Link(url)) UI.Open(url); else Dlg.Info("ไม่มีหน้าดาวน์โหลด", "ผู้พัฒนาไม่ได้ระบุเว็บไซต์ของรายการนี้", "updates"); }
                if (cur == 2) { Go((string)Sel()["_url"]); return; } var u = U(); s.Run("หาหน้าดาวน์โหลด", x => { if (u.Url == "" && u.Via == "winget") Winget.Show(u, x); return u.Url; }, Go);
            });
            void After(string title, string text) { Dlg.Info(title, text, "updates"); Array.Clear(cache, 0, 3); Load(); }
            void Install() => Shell.Try(() =>
            {
                var pick = tv.Checked().Select(r => list[(int)(long)r["_i"]]).ToList(); var t = at; if (pick.Count == 0) throw new UserError("ติ๊กเลือกรายการที่ต้องการอัปเดตก่อน");
                if (t.Linux) s.Run("เตรียมอัปเดต " + t.Label, x => LinUpdates.Prepare(t, pick.Select(u => u.Id), x), p =>
                {
                    if (p.Changes.Count + p.Added.Count == 0) { Dlg.Info("ไม่มีอะไรเปลี่ยน", "ระบบไม่อัปเดตรายการที่เลือก อาจถูกล็อกเวอร์ชันไว้ หรือกำลังทยอยปล่อยให้ผู้ใช้ทีละกลุ่ม", "updates"); return; }
                    var text = "จะเปลี่ยน " + p.Changes.Count + " แพ็กเกจ (รวมส่วนที่ต้องอัปเดตพร้อมกัน)\n" + Lines(p.Changes.Select(c => $"• {c.name}  {c.from} → {c.to}")) + (p.Added.Count > 0 ? "\n\nติดตั้งเพิ่ม: " + Lines(p.Added) : "") + (p.Removed.Count > 0 ? "\n\nจะถูกถอนออก: " + Lines(p.Removed) : "")
                        + (p.Missing.Count > 0 ? "\n\nเก็บแพ็กเกจเดิมไม่ได้ จึงย้อนกลับทั้งชุดนี้ไม่ได้:\n" + Lines(p.Missing) : "\n\nเก็บแพ็กเกจเดิมไว้แล้ว ย้อนกลับได้ที่หัวข้อ \"ประวัติและย้อนกลับ\"") + (p.Changes.Any(c => c.name.StartsWith("openssh")) ? "\n\nSSH อาจหลุดชั่วครู่ โปรแกรมจะต่อใหม่เอง" : "");
                    var (go, when) = AskWhen($"อัปเดต {t.Label}?", text, () => { if (p.Removed.Count > 0) throw new UserError("ตั้งเวลาไม่ได้ เพราะชุดนี้จะถอนแพ็กเกจอื่นออก ให้ทำทันทีและดูผลเอง"); }); if (!go) { s.Run("ลบไฟล์ที่เตรียมไว้", x => { LinUpdates.Forget(t, p); return 0; }, _ => { }); return; }
                    if (when != null) { Schedule(t, null, p, when); return; } s.Run("อัปเดต " + t.Label, x => LinUpdates.Apply(t, p, x), m => After("อัปเดตแล้ว", m), log: t, detail: string.Join(", ", p.Changes.Select(c => $"{c.name} {c.from} → {c.to}").Concat(p.Added.Select(a => "+" + a)).Concat(p.Removed.Select(a => "-" + a))));
                });
                else s.Run("ตรวจว่าย้อนกลับได้หรือไม่", x => { foreach (var u in pick.Where(u => u.Via == "winget")) { x.Say("ตรวจ " + u.Name); Winget.CanUndo(u, x); } return 0; }, _ =>
                {
                    Shell.Try(() => { var (go, when) = AskWhen($"อัปเดต {pick.Count} รายการ?", string.Concat(pick.Select(u => u.Warn).Where(w => w != "").Distinct().Select(w => $"คำเตือน: {w}\n\n")) + Lines(pick.Select(u => $"• {u.Name}" + (u.From != "" ? $"  {u.From} → {u.To}" : "") + $"\n   ย้อนกลับ: {u.Undo}")) + "\n\nบันทึกงานและปิดแอปที่จะอัปเดตก่อน โปรแกรมจะไม่รีสตาร์ตเครื่องเอง เว้นแต่เลือกไว้ตอนตั้งเวลา", () => { if (pick.Any(u => u.Via == "winget")) throw new UserError("แอปจาก winget ตั้งเวลาไม่ได้ เพราะต้องทำในบัญชีของผู้ใช้\nติ๊กเฉพาะรายการของ Windows"); }); if (!go) return; if (when != null) { Schedule(t, pick, null, when); return; }
                    s.Run("อัปเดต", x => Updates.Install(t, pick, x), r => { int bad = r.Select("[ผล]<>'สำเร็จ'").Length; TableView v = null; void Log(DataRowView i) => Dlg.Info((string)i["รายการ"], (string)i["รายละเอียดผล"] + "\n\n" + ((string)i["_log"] == "" ? "รายการนี้ไม่มี log เพิ่มเติม" : (string)i["_log"]), "logs"); v = new TableView("updates", "", UI.Btn("ดู log", () => Log(v.Selected ?? v.Table.DefaultView.Cast<DataRowView>().FirstOrDefault(i => (string)i["ผล"] != "สำเร็จ") ?? v.Table.DefaultView[0]), "Ghost")) { Title = "update-result", Height = 300, OnOpen = Log }; v.Set(r); Dlg.Custom(bad == 0 ? "อัปเดตแล้วทุกรายการ" : $"ไม่สำเร็จ {bad} จาก {r.Rows.Count} รายการ", v, "ตกลง", "updates", null); Array.Clear(cache, 0, 3); Load(); }, log: t, detail: string.Join(", ", pick.Select(u => $"{u.Name} {u.From} → {u.To}")), bad: r => string.Join(", ", r.Select("[ผล]<>'สำเร็จ'").Select(i => $"{i["รายการ"]}: {i["รายละเอียดผล"]}"))); });
                });
            });
            (bool go, When when) AskWhen(string title, string text, Action check)
            {
                var (box, get) = WhenBox(); var say = UI.Text(text, 13.5); var b = new StackPanel(); b.Children.Add(new ScrollViewer { Content = say, MaxHeight = 330, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }); box.Margin = new Thickness(0, 12, 0, 0); b.Children.Add(box);
                while (Dlg.Custom(title, b, "อัปเดต", "updates")) try { var w = get(); if (w != null) check(); return (true, w); } catch (UserError e) { Dlg.Info("ตรวจสอบข้อมูลที่กรอก", e.Message); (b.Parent as Panel)?.Children.Remove(b); } return (false, null);
            }
            void Schedule(Target t, List<Upd> pick, LinUpdates.Plan plan, When w) => s.Run("ตั้งเวลาอัปเดต " + t.Label, x => Later.Update(t, pick, plan, w, x), m => Dlg.Info(m, $"{t.Label} จะอัปเดตเองในช่วงเวลานี้ ปิด IT Toolbox ได้\nดูผลหรือยกเลิกที่หน้า ตั้งเวลา > เครื่องอื่น", "sched"));
            void Undo() => Shell.Try(() =>
            {
                var r = Sel(); var t = at;
                if (cur == 2)
                {
                    if (t.Linux) throw new UserError("ไดรเวอร์ของ Linux มากับแพ็กเกจ kernel หรือ firmware\nย้อนได้ที่หัวข้อ \"ประวัติและย้อนกลับ\""); if (!t.IsLocal) throw new UserError("Windows ให้ย้อนไดรเวอร์ได้จากเครื่องนั้นเอง เปิด IT Toolbox ที่เครื่องนั้น");
                    string id = (string)r["_id"], dev = (string)r["อุปกรณ์"]; if (Dlg.Ask("ย้อนไดรเวอร์?", $"{dev}\nเวอร์ชันปัจจุบัน {r["เวอร์ชัน"]}\n\nWindows จะกลับไปใช้ไดรเวอร์ก่อนหน้าที่เก็บไว้ อุปกรณ์อาจหยุดทำงานชั่วครู่", "ย้อนไดรเวอร์", "updates")) s.Run("ย้อนไดรเวอร์", x => Updates.RollbackDriver(id), m => After("ย้อนไดรเวอร์แล้ว", dev + "\n" + m), log: t, detail: $"{dev} จาก {r["เวอร์ชัน"]}"); return;
                }
                var key = (string)r["_undo"]; var why = (string)r["หมายเหตุ"]; if (key == "") throw new UserError("รายการนี้ย้อนกลับไม่ได้" + (why == "" ? "" : "\n" + why));
                if (Dlg.Ask("ย้อนกลับ?", $"{Lines(((string)r["รายการ"]).Split(new[] { ", " }, StringSplitOptions.None), 5).Replace("\n", ", ")}\n\n{Lines(System.Text.RegularExpressions.Regex.Replace((string)r["เปลี่ยนแปลง"], "(?m)^(.*  )?(.+) → (.+)$", "$1$3 → $2").Split('\n'))}\n\n{why}", "ย้อนกลับ", "updates")) s.Run("ย้อนกลับ", x => Updates.Undo(t, key, x), m => After("ย้อนกลับแล้ว", m), log: t, detail: $"{r["รายการ"]}: {r["เปลี่ยนแปลง"]}");
            });
            info = UI.Btn("รายละเอียด", Detail, "Ghost"); page = UI.Btn("หน้าดาวน์โหลด", Web, "Ghost"); undo = UI.Btn("ย้อนกลับ", Undo, "Danger"); up = UI.Btn("อัปเดตที่เลือก", Install); undo.Visibility = Visibility.Collapsed;
            tv = new TableView("updates", "กดตรวจสอบเพื่อดูว่ามีอะไรควรอัปเดต", info, page, undo, up) { Title = "updates", PickAll = true, OnOpen = _ => Detail() };
            var seg = UI.Seg(new[] { "มีอัปเดต", "ประวัติและย้อนกลับ", "ไดรเวอร์ในเครื่อง" }, Pick); seg.VerticalAlignment = VerticalAlignment.Bottom; seg.Margin = new Thickness(0, 0, 12, 0);
            return UI.Rows((UI.Card(UI.Bar(seg, UI.Btn("ตรวจสอบ", Load), UI.Text("ใช้ช่องทางของระบบเอง: Windows Update, winget, apt และ dnf", 12.5, UI.Br("Mute")))), false), (TableCard(tv), true));
        }

        // ---------- ถอนโปรแกรม ----------
        static UIElement AppPage(Shell s)
        {
            List<App> apps = null; TableView tv = null; Target at = null;
            void Load() => Read(s.Target);
            void Read(Target t) => s.Run("อ่านรายการโปรแกรมของ " + t.Label, x => t.Linux ? Lin.Packages(t) : Apps.List(t), r => { apps = r; at = t; s.Shown("apps", t); var d = Apps.Table(r); if (t.Linux) d.Columns["โฟลเดอร์"].ColumnName = "ทำหน้าที่"; tv.Set(d); }, true);
            App Sel() { var r = tv.Selected; if (r == null) { Dlg.Info("ยังไม่ได้เลือกโปรแกรม", "คลิกเลือกโปรแกรมในตารางก่อน", "apps"); return null; } return apps[(int)(long)r["_i"]]; }
            void Sweep(App a)
            {
                bool still = Apps.StillInstalled(a);
                s.Run("ค้นหาสิ่งตกค้างของ " + a.Name, x => Apps.Leftovers(a, apps.Where(o => o.Key != a.Key).ToList(), x), left =>
                {
                    if (left.Count == 0) { Dlg.Info("สะอาดแล้ว", $"ไม่พบไฟล์หรือ registry ตกค้างของ {a.Name}", "clean"); Load(); return; }
                    var t = Util.Tab("เลือก:b", "ชนิด", "ตำแหน่ง", "เหตุผล", "_i:i"); for (int i = 0; i < left.Count; i++) t.Rows.Add(left[i].Sure && !still, left[i].Kind, left[i].Path, left[i].Why, i);
                    var lv = new TableView("apps", "") { Title = "leftovers", Height = 330 }; lv.Set(t);
                    if (!Dlg.Custom(still ? $"{a.Name} ยังติดตั้งอยู่ เลือกเฉพาะรายการที่มั่นใจ" : $"สิ่งตกค้างของ {a.Name}", lv, "ลบที่เลือก", "apps")) { Load(); return; }
                    var pick = lv.Checked().Select(r => left[(int)(long)r["_i"]]).ToList(); if (pick.Count == 0) { Load(); return; }
                    s.Run("ลบสิ่งตกค้าง", x =>
                    {
                        var dir = Util.DataDir(Path.Combine("Backup", DateTime.Now.ToString("yyyyMMdd-HHmmss"))); var bad = new List<string>();
                        foreach (var l in pick) { x.Check(); x.Say("ลบ " + l.Path); try { Apps.Remove(l, dir); } catch (Exception e) when (!(e is OperationCanceledException)) { bad.Add(l.Path + ": " + e.Message); } }
                        return (dir, bad);
                    }, r => { Dlg.Info(r.bad.Count == 0 ? "ลบสิ่งตกค้างแล้ว" : $"ลบไม่ได้ {r.bad.Count} รายการ", $"ลบสำเร็จ {pick.Count - r.bad.Count} รายการ\nโฟลเดอร์อยู่ในถังรีไซเคิล registry สำรองไว้ที่\n{r.dir}" + (r.bad.Count > 0 ? "\n\n" + string.Join("\n", r.bad) : ""), "clean"); Load(); }, log: at, detail: $"{a.Name}: " + string.Join(", ", pick.Select(l => l.Path)), bad: r => string.Join(", ", r.bad));
                });
            }
            void Purge(App a)
            {
                var t = at; s.Run("คำนวณสิ่งที่จะหายไปถ้าถอน " + a.Name, x => LinManage.PurgePlan(t, a.Key, x), gone =>
                {
                    var also = gone.Where(g => g != a.Key).ToList(); double mb = apps.Where(o => gone.Contains(o.Key)).Sum(o => o.SizeMb);
                    if (!Dlg.Ask($"ถอน {a.Name} จาก {t.Label}?", (also.Count == 0 ? "ไม่มีแพ็กเกจอื่นหายไปด้วย" : $"อีก {also.Count} แพ็กเกจจะหายไปด้วย เพราะต้องใช้ {a.Name}\n{Lines(also, 15)}") + $"\n\nคืนพื้นที่ประมาณ {Util.Size(mb * Util.MB)}\n\nลบไฟล์ตั้งค่าด้วย และบางแพ็กเกจลบข้อมูลของตัวเอง เช่น ฐานข้อมูล\nกู้คืนไม่ได้ ให้สำรองข้อมูลก่อน", "ยืนยันถอน", "apps")) return;
                    s.Run("ถอน " + a.Name, x => LinManage.Purge(t, a.Key, gone, x), r => { Dlg.Info("ถอนแล้ว", r, "clean"); Read(t); }, log: t, detail: string.Join(", ", gone));
                });
            }
            void Uninstall()
            {
                var a = Sel(); if (a != null && !at.IsLocal) { if (at.Linux) Purge(a); else Far(a); return; } if (a == null || !Dlg.Ask("ถอน " + a.Name + "?", $"1. รันตัวถอนการติดตั้งของโปรแกรมเอง\n2. ค้นหาไฟล์ registry service งานตามเวลา shortcut และกฎ Firewall ที่ตกค้าง\n3. ให้คุณเลือกลบ โดยสำรอง registry ให้ก่อน\n\n{a.Uninstall}", "ถอนการติดตั้ง", "apps")) return;
                s.Run("ถอน " + a.Name, x => { Apps.RunUninstaller(a, x); return 0; }, _ =>
                {
                    while (Apps.StillInstalled(a)) if (!Dlg.Ask("รอตัวถอนการติดตั้ง", $"{a.Name} ยังลงทะเบียนอยู่ในเครื่อง\nถ้าหน้าต่างถอนการติดตั้งยังเปิดอยู่ ให้ทำจนเสร็จแล้วกดตรวจอีกครั้ง", "ตรวจอีกครั้ง", "sched", false)) { Load(); return; }
                    Sweep(a);
                }, log: at, detail: $"{a.Name} {a.Version}", bad: _ => Apps.StillInstalled(a) ? "ยังลงทะเบียนอยู่ในเครื่องเมื่อตัวถอนจบ" : "");
            }
            void Far(App a)
            {
                var t = at; var cmd = Apps.Silent(a, "…"); if (cmd == "") { Dlg.Info("ต้องถอนที่เครื่องนั้น", $"{a.Name} ไม่มีคำสั่งถอนแบบเงียบ\nWindows ไม่แสดงหน้าต่างของงานที่สั่งข้ามเครื่อง ตัวถอนจึงจะค้างรอคำตอบ\n\nเปิด IT Toolbox ที่ {t.Label} แล้วถอนจากที่นั่น", "apps"); return; }
                if (!Dlg.Ask($"ถอน {a.Name} จาก {t.Label}?", $"ถอนแบบเงียบ ไม่มีหน้าต่างขึ้นที่เครื่องนั้น โปรแกรมที่เปิดอยู่อาจถูกปิดทันที\nถ้าเป็น VPN หรือโปรแกรมเครือข่าย การเชื่อมต่อกับเครื่องนั้นอาจขาด\n\nเสร็จแล้วตรวจซ้ำให้ว่าหายไปจริง ส่วนการเก็บกวาดสิ่งตกค้างต้องทำที่เครื่องนั้น\n\n{cmd}", "ถอนการติดตั้ง", "apps")) return;
                s.Run("ถอน " + a.Name, x => Apps.RemoteUninstall(t, a, x), r => { Dlg.Info("ถอนแล้ว", $"{a.Name} ไม่อยู่ใน {t.Label} แล้ว" + (r == "" ? "" : "\n" + r), "clean"); Read(t); }, log: t, detail: $"{a.Name} {a.Version}");
            }
            tv = new TableView("apps", "กดรีเฟรชเพื่ออ่านรายการโปรแกรม", UI.Btn("รีเฟรช", () => Shell.Try(Load), "Ghost"), UI.Btn("สแกนสิ่งตกค้าง", () => { var a = Sel(); if (a == null) return; if (at.Linux) Dlg.Info("ใช้กับ Windows เท่านั้น", "การถอนบน Linux ลบไฟล์ตั้งค่าให้อยู่แล้ว", "apps"); else if (!at.IsLocal) Dlg.Info("ต้องสแกนที่เครื่องนั้น", $"เปิด IT Toolbox ที่ {at.Label} เพื่อค้นหาและลบสิ่งตกค้าง", "apps"); else Sweep(a); }, "Ghost"), UI.Btn("ถอนการติดตั้ง", Uninstall, "Danger")) { Title = "programs" };
            if (!s.Linux && s.Host.Text.Trim() == "") Load(); return TableCard(tv);
        }

        // ---------- ดิสก์ ----------
        static UIElement DiskPage(Shell s)
        {
            var path = UI.Box("", 330, "ว่างไว้ = ทั้งไดรฟ์ระบบ"); DiskScan d = null; Target of = null; bool top = false; TableView tv = null; var where = UI.Text("", 13, UI.Br("Mute"));
            void Show() { if (d == null) return; if (top) { tv.Set(Disk.TopFiles(d)); where.Text = "ไฟล์ใหญ่ที่สุดใน " + d.Root + " (สูงสุด 1,000 รายการ)"; } else Shell.Try(() => { tv.Set(Disk.Children(d, d.Root)); Where();}); }
            void Where() => where.Text = $"{d.Root}   ·   {Util.Size(d.Dirs[d.Root])}" + (d.Files > 0 ? $"   ·   สแกนแล้ว {d.Files:N0} ไฟล์" : "") + (d.Skipped > 0 ? $"   ·   เข้าไม่ได้ {d.Skipped:N0}" : "") + "   ·   กด ▶ หรือดับเบิลคลิกเพื่อกางโฟลเดอร์";
            void Del()
            {
                var pick = tv.Checked(); if (pick.Count == 0) { Dlg.Info("ยังไม่ได้เลือก", "ติ๊กเลือกไฟล์หรือโฟลเดอร์ที่ต้องการลบ", "disk"); return; }
                var lin = d.Linux; var done = new HashSet<string>(); pick = pick.Where(r => !pick.Any(o => Disk.Inside((string)r["_path"], (string)o["_path"]))).ToList(); // ติ๊กทั้งแม่และลูก: นับและลบครั้งเดียวที่แม่
                var paths = pick.Select(r => (string)r["_path"]).ToList(); var guard = paths.Where(lin != null ? LinManage.IsProtected : (Func<string, bool>)Disk.IsProtected).ToList(); if (guard.Count > 0) { Dlg.Info("เป็นไฟล์ของระบบ", "ลบไม่ได้ เพราะระบบอาจเสียหาย:\n" + string.Join("\n", guard.Take(10)) + (lin == null ? "\n\nกางโฟลเดอร์แล้วเลือกเฉพาะรายการข้างในแทน" : "\n\nถ้าเป็นโฟลเดอร์เก็บข้อมูล เช่น /home หรือ /var/log ให้กางแล้วเลือกรายการข้างในแทน"), "firewall"); return; }
                bool net = lin != null || d.Root.StartsWith(@"\\"); var od = net ? new List<string>() : Disk.OneDrives(); double mb = pick.Sum(r => (double)r["ขนาด (MB)"]);
                if (!Dlg.Ask($"ลบ {paths.Count} รายการ ({Util.Size(mb * Util.MB)})?", string.Join("\n", paths.Take(12)) + (paths.Count > 12 ? $"\n... อีก {paths.Count - 12}" : "") + (net ? "\n\nเครื่องปลายทางไม่มีถังรีไซเคิล: ลบแล้วกู้คืนไม่ได้" : "\n\nย้ายไปถังรีไซเคิล (รายการที่ใหญ่เกินถังจะถูกลบถาวร)") + (paths.Any(p => Disk.Synced(p, od)) ? "\n\nอยู่ใน OneDrive: ลบแล้วไฟล์บนคลาวด์และเครื่องอื่นที่ซิงก์จะหายด้วย\nถ้าต้องการแค่พื้นที่ในเครื่อง ให้คลิกขวาที่โฟลเดอร์ใน File Explorer แล้วเลือก Free up space" : ""), "ลบ", "clean")) return;
                s.Run("ลบไฟล์", x => { var bad = new List<string>(); foreach (var p in paths) { x.Check(); x.Say("ลบ " + p); try { if (lin != null) { LinManage.Delete(lin, p, x); done.Add(p); } else Disk.Delete(p); } catch (Exception e) when (!(e is OperationCanceledException)) { bad.Add(p + ": " + e.Message); } } return bad; }, bad =>
                {
                    Disk.Removed(d, tv.Table, pick.Select(r => (p: (string)r["_path"], mb: (double)r["ขนาด (MB)"])).Where(i => lin != null ? done.Contains(i.p) : !File.Exists(i.p) && !Directory.Exists(i.p)).Select(i => (i.p, d.Dirs.TryGetValue(i.p, out var ds) ? ds : (long)(i.mb * Util.MB))).ToList());
                    tv.Changed(); if (!top) Where(); if (bad.Count > 0) Dlg.Info($"ลบไม่ได้ {bad.Count} รายการ", string.Join("\n", bad.Take(20)), "disk");
                }, log: of, detail: string.Join(", ", paths), bad: b => string.Join(", ", b));
            }
            void Again() => Shell.Try(() => // อ่านใหม่เฉพาะโฟลเดอร์ที่เลือก จึงไม่ต้องรอทั้งไดรฟ์
            {
                if (d == null) return; var was = d; var at = tv.Selected == null ? "" : (string)tv.Selected["_path"]; // shortcut: Linux และหน้าไฟล์ใหญ่ที่สุดอ่านใหม่ทั้งหมด, แยกโฟลเดอร์เมื่อมีคนบอกว่าช้า
                var dir = top || d.Linux != null || at == "" ? d.Root : (string)tv.Selected["_arrow"] != "" ? at : Path.GetDirectoryName(at);
                bool all = dir.Equals(d.Root, StringComparison.OrdinalIgnoreCase); d.Dirs.TryGetValue(dir, out var old);
                s.Run("สแกนซ้ำ " + dir, x => was.Linux != null ? Lin.Scan(was.Linux, dir, x) : all || Directory.Exists(dir) ? Disk.Scan(dir, x) : null, now =>
                {
                    if (d != was) return; if (all) d = now; else Disk.Merge(d, dir, now); if (top) { Show(); return; }
                    Disk.Rebuild(d, tv.Table); tv.Changed(); Where(); where.Text += $"\n{dir}   {Util.Size(old)} → " + (now == null ? "ถูกลบแล้ว" : Util.Size(d.Dirs[dir]));
                    var row = tv.Table.DefaultView.Cast<DataRowView>().FirstOrDefault(r => (string)r["_path"] == at); if (row != null) { tv.Grid.SelectedItem = row; tv.Grid.ScrollIntoView(row); }
                });
            });
            var again = UI.Btn("สแกนซ้ำ", Again, "Ghost"); again.ToolTip = "อ่านขนาดล่าสุดของโฟลเดอร์ที่เลือก ถ้าไม่ได้เลือกจะอ่านใหม่ทั้งหมด";
            tv = new TableView("disk", "กดสแกนเพื่อดูว่าอะไรใช้พื้นที่มากที่สุด", UI.Btn("เปิดตำแหน่ง", () => { if (!(tv.Selected is DataRowView r)) return; if (d.Linux != null) Dlg.Row(r); else UI.Open(Path.GetDirectoryName((string)r["_path"])); }, "Ghost"), again, UI.Btn("ลบที่เลือก", Del, "Danger")) { Title = "disk-usage" };
            tv.OnToggle = r => Shell.Try(() => { Disk.Toggle(d, tv.Table, r.Row); tv.Changed(); }); tv.OnOpen = r => { if (!top && (string)r["_arrow"] != "") tv.OnToggle(r); else Dlg.Row(r); };
            var go = UI.Btn("สแกน", () => Shell.Try(() => { var t = s.Target; var p = path.Text.Trim() == "" ? t.Linux ? "/" : t.Root + "\\" : path.Text.Trim(); if (!t.Linux && !t.IsLocal && p.Length > 1 && p[1] == ':') p = $@"\\{t.Host}\{p[0]}${p.Substring(2)}"; s.Run("สแกนพื้นที่ " + p, x => { if (t.Linux) return Lin.Scan(t, p, x); t.ConnectShare(); return Disk.Scan(p, x); }, r => { d = r; of = t; s.Shown("disk", t); Show(); }); }));
            var seg = UI.Seg(new[] { "โฟลเดอร์", "ไฟล์ใหญ่ที่สุด" }, i => { top = i == 1; Show(); }); seg.Margin = new Thickness(0, 0, 12, 0); seg.VerticalAlignment = VerticalAlignment.Bottom; where.Margin = new Thickness(4, 8, 0, 0);
            var st = new StackPanel(); st.Children.Add(UI.Bar(UI.Field("โฟลเดอร์", path), go, seg)); st.Children.Add(where);
            return UI.Rows((UI.Card(st), false), (TableCard(tv), true));
        }

        // ---------- ไฟล์ขยะ ----------
        static UIElement Clean(Shell s)
        {
            var days = UI.Box("1", 70); TableView tv = null; var total = UI.Text("", 22, new SolidColorBrush(Iso.Green), true); total.Margin = new Thickness(8, 0, 0, 2); total.VerticalAlignment = VerticalAlignment.Bottom; Target at = null; int atDays = 1; CleanItem[] Items(Target t) => t.Linux ? LinManage.Junk : Disk.Junk; (long bytes, int files, int locked) One(Target t, CleanItem j, int n, bool del, Ctx x) => t.Linux ? LinManage.Clean(t, j, n, del, x) : Disk.Clean(t.Root, j, n, del, x);
            int Days() => int.TryParse(days.Text, out var n) && n >= 0 && n <= 3650 ? n : throw new UserError("จำนวนวันต้องเป็น 0 ถึง 3650");
            void Check() => Shell.Try(() => { var t = s.Target; int n = Days(); s.Run("ตรวจไฟล์ขยะของ " + t.Label, x =>
            {
                if (!t.Linux) t.ConnectShare(); var r = Util.Tab("เลือก:b", "รายการ", "ไฟล์:i", "ขนาด (MB):n", "หมายเหตุ", "_i:i"); for (int i = 0; i < Items(t).Length; i++) { var j = Items(t)[i]; x.Say("ตรวจ " + j.Name); var m = One(t, j, n, false, x); r.Rows.Add(j.Default && m.files > 0, j.Name, m.files, Util.Mb(m.bytes), j.Note, i); } return r;
            }, r => { at = t; s.Shown("clean", t); atDays = n; tv.Set(r); total.Text = "พบ " + Util.Size(r.Rows.Cast<DataRow>().Sum(o => (double)o["ขนาด (MB)"]) * Util.MB); }); });
            void Del()
            {
                var pick = tv.Checked().Select(r => Items(at)[(int)(long)r["_i"]]).ToList(); if (pick.Count == 0) { Dlg.Info("ยังไม่ได้เลือก", "ตรวจสอบก่อน แล้วติ๊กรายการที่ต้องการลบ", "clean"); return; }
                if (!Dlg.Ask($"ลบไฟล์ขยะบน {at.Label}?", string.Join("\n", pick.Select(p => "• " + p.Name + "\n   " + p.Note)) + $"\n\nลบถาวรเฉพาะไฟล์ที่เก่ากว่า {atDays} วัน ไฟล์ที่ใช้งานอยู่จะถูกข้าม", "ลบ", "clean")) return;
                s.Run("ล้างไฟล์ขยะ", x => { long b = 0; int f = 0, l = 0; foreach (var p in pick) { var r = One(at, p, atDays, true, x); b += r.bytes; f += r.files; l += r.locked; } return (b, f, l); }, r => { Dlg.Info("ล้างไฟล์ขยะแล้ว", $"คืนพื้นที่ {Util.Size(r.b)} จาก {r.f:N0} ไฟล์\nข้ามไฟล์ที่ใช้งานอยู่ {r.l:N0} ไฟล์", "clean"); Check(); }, log: at, detail: string.Join(", ", pick.Select(p => p.Name)) + $" เก่ากว่า {atDays} วัน");
            }
            tv = new TableView("clean", "กดตรวจสอบเพื่อดูขนาดไฟล์ขยะ", UI.Btn("ลบที่เลือก", Del, "Danger")) { Title = "junk", PickAll = true };
            return UI.Rows((UI.Card(UI.Bar(UI.Field("เก่ากว่า (วัน)", days), UI.Btn("ตรวจสอบ", Check), total)), false), (TableCard(tv), true));
        }

        // ---------- ไฟล์ที่เปลี่ยน ----------
        static UIElement Changes(Shell s)
        {
            const string F = "yyyy-MM-dd HH:mm"; var path = UI.Box("", 270, "ว่างไว้ = โฟลเดอร์ของผู้ใช้"); var ext = UI.Box("", 130, "docx, xlsx"); var span = UI.Combo(130, 0, "24 ชั่วโมง", "7 วัน", "30 วัน", "กำหนดเอง"); var from = UI.Box(DateTime.Today.AddDays(-1).ToString(F), 172); var to = UI.Box(DateTime.Now.ToString(F), 172);
            var custom = UI.Bar(UI.When("ตั้งแต่", from, F), UI.When("ถึง", to, F)); custom.Visibility = Visibility.Collapsed; span.SelectionChanged += (o, e) => custom.Visibility = span.SelectedIndex == 3 ? Visibility.Visible : Visibility.Collapsed;
            DataTable files = null, sum = null; Target of = null; bool detail = true; int skipped = 0; TableView tv = null;
            void Previous() => Shell.Try(() =>
            {
                if (!detail || !(tv.Selected is DataRowView sel)) throw new UserError("คลิกเลือกไฟล์ในตาราง \"รายไฟล์\" ก่อน");
                var file = (string)sel["_path"]; if (file.StartsWith("/")) throw new UserError("ย้อนเวอร์ชันของไฟล์ใช้ได้กับ Windows เท่านั้น เพราะอาศัย Shadow Copy"); s.Run("หาเวอร์ชันก่อนหน้า", x => Disk.Versions(file), v =>
                {
                    if (v.table.Rows.Count == 0) { Dlg.Info("ไม่มีเวอร์ชันก่อนหน้า", (v.snaps == 0 ? $"Windows ยังไม่มีจุดสำรองของไดรฟ์ {file.Substring(0, 2)}" : $"มีจุดสำรอง {v.snaps} จุด แต่ไม่มีไฟล์นี้เวอร์ชันอื่น") + "\n\nไฟล์จะย้อนได้เมื่อมีจุดสำรองก่อนถูกแก้ไขเท่านั้น เปิดไว้ล่วงหน้าได้ที่\n• Windows 10/11: System Protection ของไดรฟ์\n• Windows Server: Shadow Copies ของไดรฟ์", "changes"); return; }
                    var vt = new TableView("changes", "") { Title = "versions", Height = 260 }; vt.Set(v.table); vt.Grid.SelectedIndex = 0; var over = UI.Check("เขียนทับไฟล์ปัจจุบัน (เก็บสำเนาของปัจจุบันไว้ก่อน)"); var body = new StackPanel(); var note = UI.Text(file, 12.5, UI.Br("Mute")); note.Margin = new Thickness(4, 0, 0, 8); over.Margin = new Thickness(4, 12, 0, 0); body.Children.Add(note); body.Children.Add(vt); body.Children.Add(over);
                    if (!Dlg.Custom("เวอร์ชันก่อนหน้าของไฟล์", body, "ย้อนไฟล์", "changes") || !(vt.Selected is DataRowView r)) return;
                    string src = (string)r["_src"]; var when = (DateTime)r["แก้ไขเมื่อ"]; bool o = over.IsChecked == true;
                    s.Run("ย้อนไฟล์", x => { var bak = o ? Util.DataDir(Path.Combine("Backup", DateTime.Now.ToString("yyyyMMdd-HHmmss"))) : ""; return (to: Disk.Restore(src, file, when, o, bak), bak); }, d => Dlg.Info("ย้อนไฟล์แล้ว", $"เวอร์ชันของ {when:yyyy-MM-dd HH:mm} อยู่ที่\n{d.to}" + (o ? $"\n\nสำเนาก่อนย้อนอยู่ที่\n{d.bak}" : ""), "changes"), log: of, detail: $"{file} เป็นเวอร์ชัน {when:yyyy-MM-dd HH:mm}" + (o ? " · เขียนทับ" : ""));
                });
            });
            tv = new TableView("changes", "เลือกช่วงเวลา แล้วกดค้นหา", UI.Btn("เวอร์ชันก่อนหน้า", Previous, "Ghost")) { Title = "file-changes" }; void Show() { if (files == null) return; tv.Set(detail ? files : sum, "ไม่มีไฟล์เปลี่ยนแปลงในช่วงเวลานี้"); if (skipped > 0) tv.Note = $"เข้าไม่ได้ {skipped:N0} โฟลเดอร์ ผลนี้จึงอาจไม่ครบ"; }
            DateTime D(TextBox b) => DateTime.TryParseExact(b.Text.Trim(), new[] { F, "yyyy-MM-dd" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : throw new UserError("รูปแบบวันที่: ปปปป-ดด-วว ชช:นน (ค.ศ.) เช่น " + DateTime.Now.ToString(F));
            var go = UI.Btn("ค้นหา", () => Shell.Try(() =>
            {
                var t = s.Target; var p = path.Text.Trim() == "" ? t.Linux ? "/home" : t.Root + @"\Users" : path.Text.Trim(); if (!t.Linux && !t.IsLocal && p.Length > 1 && p[1] == ':') p = $@"\\{t.Host}\{p[0]}${p.Substring(2)}"; if (p.EndsWith(":")) p += "\\";
                DateTime b = span.SelectedIndex == 3 ? D(to) : DateTime.Now, a = span.SelectedIndex == 3 ? D(from) : b.AddDays(-new[] { 1, 7, 30 }[span.SelectedIndex]); if (a >= b) throw new UserError("เวลาเริ่มต้องมาก่อนเวลาสิ้นสุด"); var e = ext.Text;
                s.Run("ค้นหาไฟล์ที่เปลี่ยน", x => { if (t.Linux) return Lin.Changes(t, p, a, b, e, x); t.ConnectShare(); return Disk.Changes(p, a, b, e, x); }, r => { files = r.files; sum = r.summary; skipped = r.skipped; of = t; s.Shown("changes", t); Show(); if (r.capped) Dlg.Info("ผลลัพธ์มากเกินไป", $"แสดง {Disk.MaxChanges:N0} ไฟล์แรกที่พบ ลองลดช่วงเวลาหรือระบุนามสกุล", "changes"); });
            }));
            var seg = UI.Seg(new[] { "รายไฟล์", "สรุปตามชนิด" }, i => { detail = i == 0; Show(); }); seg.VerticalAlignment = VerticalAlignment.Bottom;
            return UI.Rows((UI.Card(UI.Bar(UI.Field("โฟลเดอร์", path), UI.Field("นามสกุล", ext), UI.Field("ช่วงเวลา", span), custom, go, seg)), false), (TableCard(tv), true));
        }

        // ---------- ตั้งเวลา ----------
        static UIElement SchedPage(Shell s)
        {
            const string F = "yyyy-MM-dd HH:mm"; const string Other = "โปรแกรม / คำสั่งอื่น"; var name = UI.Box("", 170, "ชื่องาน"); var job = UI.Combo(260, 0, Jobs.All.Select(j => j.name).Concat(new[] { Other }).ToArray()); var arg = UI.Box(Jobs.All[0].def, 230); var argL = UI.Field(Jobs.All[0].hint, arg);
            var kind = UI.Combo(130, 1, Sched.Kinds); var start = UI.Box(DateTime.Today.AddDays(1).AddHours(8).ToString(F), 172); var acc = UI.Combo(170, 0, "SYSTEM", "ผู้ใช้ที่ล็อกอินอยู่"); TableView tv = null;
            job.SelectionChanged += (o, e) => { int i = job.SelectedIndex; bool c = i == Jobs.All.Length; ((TextBlock)((StackPanel)argL).Children[0]).Text = c ? "คำสั่ง" : Jobs.All[i].hint; arg.Text = c ? "" : Jobs.All[i].def; argL.Visibility = c || Jobs.All[i].hint != "" ? Visibility.Visible : Visibility.Collapsed; };
            void Did(string what, string detail) => Audit.Add(what, new Target(), detail, Audit.Ok);
            void Load() => Shell.Try(() => tv.Set(Sched.List(), "ยังไม่มีงาน สร้างงานแรกจากแบบฟอร์มด้านบน"));
            void Create() => Shell.Try(() =>
            {
                if (!DateTime.TryParseExact(start.Text.Trim(), F, CultureInfo.InvariantCulture, DateTimeStyles.None, out var st)) throw new UserError("รูปแบบเวลาเริ่ม: ปปปป-ดด-วว ชช:นน (ค.ศ.)");
                var p = new Plan { Name = name.Text.Trim(), Kind = kind.SelectedIndex, Start = st, AsSystem = acc.SelectedIndex == 0 };
                if (job.SelectedIndex == Jobs.All.Length) { if (arg.Text.Trim() == "") throw new UserError("กรุณาใส่คำสั่ง"); (p.Exe, p.Args) = Apps.Split(arg.Text, File.Exists); }
                else
                {
                    var j = Jobs.All[job.SelectedIndex]; var a = arg.Text.Trim(); if (j.hint != "" && a == "") throw new UserError("กรุณาใส่" + j.hint); if (a.Contains("\"")) throw new UserError("ค่านี้มีเครื่องหมาย \" ไม่ได้");
                    p.Exe = Assembly.GetExecutingAssembly().Location; p.Args = $"/job {j.id} \"{a}{(a.EndsWith("\\") ? "\\" : "")}\""; // C:\ ต้องเป็น C:\\ มิฉะนั้น \" จะกลายเป็นเครื่องหมายคำพูด
                }
                if (!p.AsSystem && p.Exe == Assembly.GetExecutingAssembly().Location) p.AsSystem = true; Sched.Create(p); Did("สร้างงานตั้งเวลา", $"{p.Name}: {p.Exe} {p.Args} · {Sched.Kinds[p.Kind]} · {(p.AsSystem ? "SYSTEM" : "ผู้ใช้ที่ล็อกอินอยู่")}"); Load();
            });
            string Sel() { var r = tv.Selected; if (r == null) throw new UserError("คลิกเลือกงานในตารางก่อน"); return (string)r["ชื่องาน"]; }
            tv = new TableView("sched", "", UI.Btn("รันทันที", () => Shell.Try(() => { var n = Sel(); Sched.Run(n); Did("รันงานตั้งเวลา", n); Load(); }), "Ghost"), UI.Btn("เปิด/ปิดงาน", () => Shell.Try(() => { var n = Sel(); Sched.Toggle(n); Did("เปิด/ปิดงานตั้งเวลา", n); Load(); }), "Ghost"), UI.Btn("ลบ", () => Shell.Try(() => { var n = Sel(); if (Dlg.Ask("ลบงาน " + n + "?", "งานนี้จะไม่ทำงานตามเวลาอีก", "ลบงาน", "sched")) { Sched.Delete(n); Did("ลบงานตั้งเวลา", n); Load(); } }), "Danger")) { Title = "schedule" };
            var ui = UI.Rows((UI.Card(UI.Bar(UI.Field("ชื่องาน", name), UI.Field("สิ่งที่ให้ทำ", job), argL, UI.Field("รอบ", kind), UI.When("เริ่ม", start, F, UI.Soon), UI.Field("ทำงานในชื่อ", acc), UI.Btn("สร้างงาน", Create), UI.Btn("รีเฟรช", Load, "Ghost"), UI.Btn("รายงานที่ได้", () => Shell.Try(() => UI.Open(Jobs.ReportDir)), "Ghost"))), false), (TableCard(tv), true)); Load();
            var other = OtherSched(s); other.ui.Visibility = Visibility.Collapsed; other.ui.Loaded += (o, e) => { if (other.ui.Visibility == Visibility.Visible) other.load(); }; // กลับมาหน้านี้ขณะค้างที่แท็บนี้ งานที่เพิ่งตั้งต้องขึ้น
            var both = new Grid(); both.Children.Add(ui); both.Children.Add(other.ui); return UI.Rows((UI.Seg(new[] { "เครื่องนี้", "เครื่องอื่น" }, i => { ui.Visibility = i == 0 ? Visibility.Visible : Visibility.Collapsed; other.ui.Visibility = i == 1 ? Visibility.Visible : Visibility.Collapsed; if (i == 1) other.load(); }), false), (both, true));
        }
        /// <summary>งานติดตั้งและอัปเดตที่ตั้งไว้ที่เครื่องอื่น: ผลอยู่ที่ปลายทาง ตรวจเมื่อเปิดหน้านี้ กดตรวจสอบผล หรือทุก 1 นาทีขณะเปิดหน้านี้ค้างไว้</summary>
        static (FrameworkElement ui, Action load) OtherSched(Shell s)
        {
            TextBox wu = UI.Box("", 160, "ว่าง = บัญชีที่ใช้อยู่"), lu = UI.Box("", 150, "root หรือผู้ใช้ sudo"); PasswordBox wp = new PasswordBox { Width = 120, Height = 37 }, lp = new PasswordBox { Width = 120, Height = 37 }; TableView tv = null; List<Later> all = null; string refused = null, last = "", seen = null; Account.Bind(wu, wp, () => false); Account.Bind(lu, lp, () => true);
            Target At(Later l) => new Target { Host = l.Host, Linux = l.Linux, User = (l.Linux ? lu : wu).Text.Trim(), Pass = (l.Linux ? lp : wp).Password };
            void Show() => Shell.Try(() => { all = Later.All(); tv.Set(Later.Table(all), "ยังไม่มีงานที่ตั้งเวลาไว้ที่เครื่องอื่น\nเลือก \"ตามเวลาที่กำหนด\" ตอนติดตั้งโปรแกรมในหน้ากลุ่มเครื่อง หรือตอนอัปเดต"); Sum(); });
            string Who() => string.Join("\n", wu.Text, wp.Password, lu.Text, lp.Password);
            void Sum() { int n = all.Count(l => !l.Over); if (all.Count > 0) tv.Note = $"รอเวลาหรือกำลังทำ {n} งาน · จบแล้ว {all.Count - n} งาน{last}"; }
            // เครื่องที่ยังไม่ได้ใส่บัญชี Linux ข้ามไปก่อน; โหมดเงียบไม่เด้งข้อความเมื่อต่อไม่ได้
            void Fetch(bool quiet, bool again = false) => Shell.Try(() =>
            {
                if (!again) Show(); var due = (all ?? new List<Later>()).Where(l => l.Due && (!l.Linux || lu.Text.Trim() != "")).ToList(); if (due.Count == 0) { if (!quiet) throw new UserError(all.Any(l => l.Due) ? "ใส่บัญชีและรหัสผ่าน Linux ก่อน" : "ยังไม่มีงานที่ถึงเวลา"); return; }
                var who = Who(); if (quiet && who == refused) return; // ไม่ลองบัญชีที่เพิ่งไม่ผ่านซ้ำเองทุกครั้งที่เปิดหน้า บัญชีโดเมนอาจถูกล็อก
                var on = due.Select(At).ToList();
                var before = string.Join(",", due.Select(l => l.State)); s.Run("ตรวจสอบผลงานที่ตั้งเวลา", x => Groups.Each(on, 8, t => { due[on.IndexOf(t)].Fetch(t, x); return 0; }, x), r =>
                {
                    var bad = r.Select((i, n) => (i.error, on[n].Label)).Where(i => i.error != null).ToList(); bool off = bad.All(i => Offline.Is(i.error)); refused = off ? null : who; if (bad.Count == 0) last = $" · ตรวจสอบผลล่าสุดเมื่อ {DateTime.Now:HH:mm}";
                    if (!again || before != string.Join(",", due.Select(l => l.State))) Show(); else if (bad.Count == 0) Sum(); // ไม่มีอะไรเปลี่ยน: ไม่วาดตารางใหม่ แถวที่เลือกไว้จึงไม่หลุด
                    if (bad.Count == 0) return; if (quiet) tv.Note = $"ยังตรวจสอบผลไม่ได้ {bad.Count} งาน " + (off ? "เครื่องอาจกำลังรีสตาร์ต จะลองใหม่ทุก 1 นาที" : "ใส่บัญชีแล้วกดตรวจสอบผล"); else Dlg.Info($"ตรวจสอบผลไม่ได้ {bad.Count} งาน", Lines(bad.Select(i => $"• {i.Label}: {i.error.Message}")), "sched");
                }, quiet);
            });
            void Cancel() => Shell.Try(() =>
            {
                var l = all[(int)(long)(tv.Selected ?? throw new UserError("คลิกเลือกงานในตารางก่อน"))["_i"]]; var t = At(l); if (l.Over) { l.Cancel(t, new Ctx()); Show(); return; } if (l.Linux && t.User == "") throw new UserError("ใส่บัญชีและรหัสผ่าน Linux ก่อน");
                if (Dlg.Ask("ยกเลิกงานนี้?", $"{t.Label}\n{l.What}: {l.Detail}\n{l.When}\n\nงานและไฟล์ที่ส่งไปเตรียมไว้จะถูกลบออกจากเครื่องนั้น", "ยกเลิกงาน", "sched", cancel: "เก็บงานไว้")) s.Run("ยกเลิกงานตั้งเวลา", x => { l.Cancel(t, x); return 0; }, _ => Show());
            });
            tv = new TableView("sched", "", UI.Btn("ยกเลิกหรือเอาออก", Cancel, "Danger")) { Title = "remote-schedule" }; Later.Added = () => s.Dispatcher.BeginInvoke(new Action(Show));
            var ui = UI.Rows((UI.Card(UI.Bar(UI.Field("บัญชี Windows", wu), UI.Field("รหัสผ่าน Windows", wp), UI.Field("บัญชี Linux", lu), UI.Field("รหัสผ่าน Linux", lp), UI.Btn("ตรวจสอบผล", () => Fetch(false)))), false), (TableCard(tv), true));
            var clock = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) }; clock.Tick += (o, e) => { bool typing = seen != Who(); seen = Who(); if (!typing && ui.IsVisible && !s.Busy && all?.Any(l => l.Due) == true) Fetch(true, true); }; clock.Start(); /* บัญชีเพิ่งเปลี่ยน = อาจพิมพ์รหัสยังไม่ครบ รอรอบหน้า */ return (ui, () => Fetch(true));
        }

        public static void SelfTest(Shell s) => s.Run("ทดสอบโปรแกรม", ITToolbox.SelfTest.Run, t =>
        {
            var tv = new TableView("tools", "") { Title = "selftest", Height = 400 }; tv.Set(t); int bad = t.Rows.Cast<DataRow>().Count(r => (string)r["ผล"] == "ไม่สำเร็จ"); Dlg.Custom(bad == 0 ? $"ผ่านทั้ง {t.Rows.Count} รายการ" : $"ไม่ผ่าน {bad} จาก {t.Rows.Count} รายการ", tv, "ตกลง", bad == 0 ? "firewall" : "logs", null);
        });
    }
}
