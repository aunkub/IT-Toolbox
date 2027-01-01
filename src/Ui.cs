using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace ITToolbox
{
    public class PillInfo { public string Text { get; set; } public Brush Dot { get; set; } public Brush Fill { get; set; } }
    public class PillConverter : IValueConverter
    {
        static readonly Dictionary<string, Color> Map = new Dictionary<string, Color>();
        static PillConverter()
        {
            void A(Color c, string s) { foreach (var k in s.Split('|')) Map[k] = c; }
            A(Iso.Red, "พ้นกำหนด|วิกฤต|ข้อผิดพลาด|Closed|ปิด|ปิดใช้งาน|ไม่สำเร็จ|สถานะต่างกัน|บล็อก|จำเป็น|ติดต่อไม่ได้|บัญชีไม่ผ่าน|ทำไม่ได้|Failed|ไม่มีไดรเวอร์"); A(Iso.Amber, "ยังไม่เสร็จ|รอเวลา|กำลังทำ|ตั้งเวลาแล้ว|กำลังติดตั้ง|กำลังย้อนกลับ|เลือกได้|อาจได้|ย้อนกลับแล้ว|รอรีสตาร์ต|คำเตือน|ตรวจสอบ|Filtered|TimeWait|CloseWait|ข้าม|ไม่รองรับ|พร้อม มีคำเตือน|แก้ไข|เริ่มแบบต่างกัน"); A(Iso.Green, "Open|เปิด|Listen|พร้อม|Running|OK|ใช้งาน|สำเร็จ|ลบแล้ว|สร้างใหม่|เหมือนกัน|อนุญาต|แนะนำ|ใช่|ออนไลน์|ส่งแล้ว|ติดตั้งแล้ว"); A(Iso.Cyan, "Established|กำลังทำงาน");
        }
        public object Convert(object v, Type t, object p, CultureInfo c)
        {
            var s = v as string ?? ""; if (s == "") return null;
            var col = Map.TryGetValue(s, out var k) ? k : Iso.C("#A9B9D8");
            return new PillInfo { Text = s, Dot = new SolidColorBrush(col), Fill = new SolidColorBrush(Color.FromArgb(38, col.R, col.G, col.B)) };
        }
        public object ConvertBack(object v, Type t, object p, CultureInfo c) => null;
    }

    /// <summary>คอลัมน์ "(MB)" เก็บค่าเป็น MB เพื่อเรียงและส่งออก แต่แสดงเป็น KB/MB/GB ตามขนาด</summary>
    public class SizeConverter : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c) => v is double d ? Util.Size(d * Util.MB) : "";
        public object ConvertBack(object v, Type t, object p, CultureInfo c) => null;
    }
    public class IndentConverter : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c) => new Thickness(v is long d ? d * 20 : 0, 0, 0, 0);
        public object ConvertBack(object v, Type t, object p, CultureInfo c) => null;
    }

    /// <summary>รหัสผ่านที่แสดงขณะกดปุ่มรูปตาค้าง ปล่อยแล้วไม่เหลือข้อความ</summary>
    public class PeekConverter : IMultiValueConverter
    {
        public object Convert(object[] v, Type t, object p, CultureInfo c) => v[1] is true && v[0] is PasswordBox b ? b.Password == "" ? "ยังไม่ได้ใส่รหัสผ่าน" : b.Password : "";
        public object[] ConvertBack(object v, Type[] t, object p, CultureInfo c) => null;
    }

    /// <summary>บัญชีชุดเดียวใช้ร่วมกันทุกหน้า แยก Windows กับ Linux: แก้ที่ช่องไหน ช่องอื่นเปลี่ยนตาม อยู่ในหน่วยความจำจนปิดโปรแกรมเท่านั้น</summary>
    public static class Account
    {
        static readonly string[] Users = { "", "" }, Words = { "", "" }; static event Action Changed;
        /// <summary>ผูกช่องคู่หนึ่ง คืนคำสั่งแสดงค่าใหม่ ไว้เรียกเมื่อ linux เปลี่ยน</summary>
        public static Action Bind(TextBox u, PasswordBox p, Func<bool> linux)
        {
            int At() => linux() ? 1 : 0; void Show() { if (u.Text != Users[At()]) u.Text = Users[At()]; if (p.Password != Words[At()]) p.Password = Words[At()]; }
            u.TextChanged += (o, e) => { Users[At()] = u.Text; Changed(); }; p.PasswordChanged += (o, e) => { Words[At()] = p.Password; Changed(); }; Changed += Show; Show(); return Show;
        }
    }

    public class EyeButton : Button
    {
        // ปุ่มอยู่ในช่องรหัสผ่าน: กด Spacebar ค้าง ต้องไม่กลายเป็นช่องว่างในรหัสผ่าน
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.Key == Key.Space) e.Handled = true; }
    }

    public static class UI
    {
        // ตัวไทยของ Leelawadee UI เล็กกว่าตัวอังกฤษของ Segoe UI ที่ขนาดเดียวกัน จึงขยายเฉพาะช่วงอักขระไทย
        public static readonly FontFamily Font = new FontFamily { FamilyMaps = {
            new FontFamilyMap { Unicode = "0E00-0E7F", Target = "Leelawadee UI, Noto Sans Thai, Loma, Segoe UI", Scale = 1.13 }, new FontFamilyMap { Target = "Segoe UI" } } };
        public static readonly ResourceDictionary Theme = (ResourceDictionary)XamlReader.Load(Assembly.GetExecutingAssembly().GetManifestResourceStream("Theme.xaml"));
        public static Brush Br(string k) => (Brush)Theme[k];

        public static TextBlock Text(string s, double size = 13.5, Brush b = null, bool bold = false) => new TextBlock { Text = s, FontSize = size, Foreground = b ?? Br("Ink"), FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        public static Button Btn(string s, Action click, string kind = "Accent")
        {
            var b = new Button { Content = s, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Bottom };
            if (kind == "Ghost") b.Background = new SolidColorBrush(Iso.C("#2A3B60")); else b.Background = Br(kind);
            b.Click += (o, e) => click(); return b;
        }
        /// <summary>ปุ่มคัดลอกลงคลิปบอร์ด และบอกผลบนปุ่มเอง</summary>
        public static Button Copy(Func<string> text)
        {
            Button b = null; var back = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) }; back.Tick += (o, e) => { back.Stop(); b.Content = "คัดลอก"; };
            return b = Btn("คัดลอก", () =>
            {
                var s = text(); if (s == "") return;
                try { Clipboard.SetDataObject(s, true); } catch (System.Runtime.InteropServices.ExternalException e) { Dlg.Info("คัดลอกไม่ได้", "โปรแกรมอื่นกำลังใช้คลิปบอร์ดอยู่ ลองอีกครั้ง\n" + e.Message); return; }
                b.Content = "คัดลอกแล้ว ✓"; back.Stop(); back.Start();
            }, "Ghost");
        }
        public static TextBox Box(string text = "", double width = 200, string hint = null) => new TextBox { Text = text, Width = width, Height = 37, Tag = hint };
        public static ComboBox Combo(double width, int sel, params string[] items) { var c = new ComboBox { Width = width, Height = 37, ItemsSource = items, SelectedIndex = sel }; return c; }
        public static CheckBox Check(string s, bool on = false) => new CheckBox { Content = s, IsChecked = on, Margin = new Thickness(0, 0, 14, 8), VerticalAlignment = VerticalAlignment.Bottom };
        public static FrameworkElement Field(string label, FrameworkElement c)
        {
            var s = new StackPanel { Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Bottom };
            var t = Text(label, 12, Br("Mute")); t.Margin = new Thickness(2, 0, 0, 5); s.Children.Add(t); s.Children.Add(c);
            System.Windows.Automation.AutomationProperties.SetName(c, label); return s;
        }
        /// <summary>ช่องวันเวลา: พิมพ์เองได้ หรือคลิกเลือก; format บอกว่ามีวันที่ เวลา หรือทั้งคู่</summary>
        public static FrameworkElement When(string label, TextBox box, string format, params (string name, Func<DateTime> at)[] quick)
        {
            var inv = CultureInfo.InvariantCulture; bool date = format.Contains("yyyy"), time = format.Contains("HH"); var f = (StackPanel)Field(label, box); f.Children.Remove(box); box.Padding = new Thickness(10, 7, 26, 7);
            var open = new Button { Style = (Style)Theme["Icon"], Content = Geometry.Parse(date ? "M1,3 H15 V15 H1 Z M1,7 H15 M5,1 V4 M11,1 V4" : "M8,1 A7,7 0 1 0 8.01,1 Z M8,4 V8 L11,10") }; System.Windows.Automation.AutomationProperties.SetName(open, "เลือก " + label);
            var g = new Grid { HorizontalAlignment = HorizontalAlignment.Left }; g.Children.Add(box); g.Children.Add(open); f.Children.Add(g);
            var all = new StackPanel(); var pop = new Popup { PlacementTarget = box, VerticalOffset = 4, StaysOpen = false, AllowsTransparency = true, Child = new Border { CornerRadius = new CornerRadius(10), Background = Br("Pop"), BorderBrush = Br("Line"), BorderThickness = new Thickness(1), Padding = new Thickness(12), Child = all } }; g.Children.Add(pop);
            DateTime? Read() => DateTime.TryParseExact(box.Text.Trim(), format, inv, DateTimeStyles.None, out var d) ? d : (DateTime?)null;
            DateTime Old() => Read() ?? DateTime.Today; void Put(DateTime d) { box.Text = d.ToString(format, inv); box.CaretIndex = box.Text.Length; }
            bool sync = false; RadioButton Cell(string s, string say, string group, Action pick) { var r = new RadioButton { Content = s, GroupName = group, Style = (Style)Theme["Cell"] }; System.Windows.Automation.AutomationProperties.SetName(r, say); r.Checked += (o, e) => { if (!sync) pick(); }; r.Click += (o, e) => { if (!time) pop.IsOpen = false; }; return r; }
            UniformGrid Cells(int columns, IEnumerable<UIElement> c) { var u = new UniformGrid { Columns = columns }; foreach (var i in c) u.Children.Add(i); return u; }
            TextBlock Head(string s) { var t = Text(s, 12, Br("Mute")); t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 4, 0, 4); return t; }
            var id = Guid.NewGuid().ToString(); var days = new ContentControl { Focusable = false, MinHeight = 224 }; /* 6 สัปดาห์: ปุ่มด้านล่างไม่ขยับเมื่อเปลี่ยนเดือน */ var title = Text("", 14, null, true); title.HorizontalAlignment = HorizontalAlignment.Center; DateTime month = default;
            string[] Two(IEnumerable<int> n) => n.Select(i => i.ToString("00")).ToArray(); ComboBox hours = Combo(74, -1, Two(Enumerable.Range(0, 24))), minutes = Combo(74, -1, Two(Enumerable.Range(0, 12).Select(i => i * 5)));
            void Clock(ComboBox c, string say) { c.MaxDropDownHeight = 230; System.Windows.Automation.AutomationProperties.SetName(c, say); c.SelectionChanged += (o, e) => { e.Handled = true; if (!sync && hours.SelectedItem != null) Put(Old().Date.AddHours(hours.SelectedIndex).AddMinutes(int.Parse((string)minutes.SelectedItem ?? "0"))); }; } Clock(hours, "ชั่วโมง"); Clock(minutes, "นาที");
            void Month(DateTime m)
            {
                bool was = sync; sync = true; month = new DateTime(m.Year, m.Month, 1); title.Text = Months[month.Month - 1] + " " + month.Year; // ปี ค.ศ. ให้ตรงกับช่อง
                days.Content = Cells(7, new[] { "อา", "จ", "อ", "พ", "พฤ", "ศ", "ส" }.Select(Head).Concat(Enumerable.Range(0, (int)month.DayOfWeek).Select(_ => (UIElement)new Border())).Concat(Enumerable.Range(0, DateTime.DaysInMonth(month.Year, month.Month)).Select(n =>
                {
                    var day = month.AddDays(n); var r = Cell((n + 1).ToString(), $"{n + 1} {title.Text}", id + "d", () => Put(day + Old().TimeOfDay)); r.Tag = day; r.IsChecked = Read()?.Date == day; if (day == DateTime.Today) r.FontWeight = FontWeights.Bold; return r;
                }))); sync = was;
            }
            void Sync()
            {
                sync = true; var d = Read(); if (date) { var at = d ?? DateTime.Today; if (month.Year != at.Year || month.Month != at.Month) Month(at); foreach (var r in ((UniformGrid)days.Content).Children.OfType<RadioButton>()) r.IsChecked = d?.Date == (DateTime)r.Tag; }
                hours.SelectedIndex = d?.Hour ?? -1; var mm = d?.ToString("mm", inv); if (mm != null && !minutes.Items.Contains(mm)) minutes.ItemsSource = Two(Enumerable.Range(0, 60).Where(i => i % 5 == 0 || i == d.Value.Minute)); minutes.SelectedItem = mm; sync = false; // นาทีที่พิมพ์เอง เช่น 21 ต้องแสดงได้
            }
            void Open() { if (pop.IsOpen) return; month = default; Sync(); pop.IsOpen = true; }
            if (date)
            {
                Button Turn(string s, string say, int by, Dock dock) { var b = new Button { Style = (Style)Theme["Icon"], Content = Geometry.Parse(s), Margin = new Thickness(0) }; System.Windows.Automation.AutomationProperties.SetName(b, say); b.Click += (o, e) => Month(month.AddMonths(by)); DockPanel.SetDock(b, dock); return b; }
                var top = new DockPanel(); top.Children.Add(Turn("M10,3 L5,8 L10,13", "เดือนก่อนหน้า", -1, Dock.Left)); top.Children.Add(Turn("M6,3 L11,8 L6,13", "เดือนถัดไป", 1, Dock.Right)); top.Children.Add(title); var cal = new StackPanel(); cal.Children.Add(top); cal.Children.Add(days); all.Children.Add(cal);
            }
            var clock = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, date ? 8 : 0, 0, 0) }; foreach (var i in new FrameworkElement[] { Text("เวลา", 13, Br("Mute")), hours, Text(":", 16, null, true), minutes }) { i.VerticalAlignment = VerticalAlignment.Center; i.Margin = new Thickness(0, 0, 8, 0); clock.Children.Add(i); } if (time) all.Children.Add(clock);
            if (time) { var end = new WrapPanel { Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Right }; foreach (var q in quick) end.Children.Add(Btn(q.name, () => { Put(q.at()); pop.IsOpen = false; }, "Ghost")); var ok = Btn("เสร็จ", () => pop.IsOpen = false); ok.Margin = new Thickness(0); if (date) { end.Children.Add(ok); all.Children.Add(end); } else clock.Children.Add(ok); }
            open.Click += (o, e) => Open(); box.PreviewMouseLeftButtonUp += (o, e) => Open(); box.TextChanged += (o, e) => { if (pop.IsOpen) Sync(); };
            KeyEventHandler esc = (o, e) => { if (e.Key != Key.Escape || !pop.IsOpen || hours.IsDropDownOpen || minutes.IsDropDownOpen) return; pop.IsOpen = false; e.Handled = true; }; g.PreviewKeyDown += esc; all.PreviewKeyDown += esc; // Esc ปิดปฏิทินก่อน ไม่ใช่ปิดทั้งหน้าต่าง
            return f;
        }
        static readonly string[] Months = { "มกราคม", "กุมภาพันธ์", "มีนาคม", "เมษายน", "พฤษภาคม", "มิถุนายน", "กรกฎาคม", "สิงหาคม", "กันยายน", "ตุลาคม", "พฤศจิกายน", "ธันวาคม" };
        public static readonly (string, Func<DateTime>)[] Soon = { ("อีก 10 นาที", () => DateTime.Now.AddMinutes(10)), ("คืนนี้ 22:00", () => DateTime.Today.AddHours(22)) };
        public static WrapPanel Bar(params UIElement[] c) { var w = new WrapPanel(); foreach (var i in c) { if (i is FrameworkElement f) f.Margin = new Thickness(f.Margin.Left, 4, f.Margin.Right, Math.Max(4, f.Margin.Bottom)); w.Children.Add(i); } return w; }

        /// <summary>การ์ดลอย: เงาอยู่คนละชั้นกับเนื้อหา ตัวอักษรจึงไม่เบลอ</summary>
        public static Grid Card(UIElement child, double pad = 16, double radius = 14)
        {
            var g = new Grid();
            g.Children.Add(new Border { CornerRadius = new CornerRadius(radius), Background = new SolidColorBrush(Iso.C("#131E35")), Effect = new DropShadowEffect { BlurRadius = 26, ShadowDepth = 7, Direction = 270, Opacity = .55, Color = Iso.C("#02050D") } });
            g.Children.Add(new Border { CornerRadius = new CornerRadius(radius), Background = Br("CardFill"), BorderBrush = Br("CardEdge"), BorderThickness = new Thickness(1), Padding = new Thickness(pad), Child = child });
            return g;
        }
        public static FrameworkElement Seg(string[] names, Action<int> pick)
        {
            var p = new WrapPanel(); var grp = Guid.NewGuid().ToString();
            for (int i = 0; i < names.Length; i++) { int k = i; var r = new RadioButton { Content = names[i], Style = (Style)Theme["Seg"], GroupName = grp, IsChecked = i == 0 }; r.Checked += (o, e) => pick(k); p.Children.Add(r); }
            return new Border { CornerRadius = new CornerRadius(10), Background = Br("Field"), BorderBrush = Br("Line"), BorderThickness = new Thickness(1), Padding = new Thickness(2), Child = p, HorizontalAlignment = HorizontalAlignment.Left };
        }
        public static Image Art(string name, double h) => new Image { Source = Iso.Image(name), Height = h, Stretch = Stretch.Uniform, IsHitTestVisible = false };
        public static Grid Rows(params (UIElement e, bool fill)[] rows)
        {
            var g = new Grid();
            for (int i = 0; i < rows.Length; i++) { g.RowDefinitions.Add(new RowDefinition { Height = rows[i].fill ? new GridLength(1, GridUnitType.Star) : GridLength.Auto }); if (i > 0 && rows[i].e is FrameworkElement f) f.Margin = new Thickness(f.Margin.Left, 14, f.Margin.Right, f.Margin.Bottom); Grid.SetRow(rows[i].e, i); g.Children.Add(rows[i].e); }
            return g;
        }
        public static void Open(string target) { try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); } catch (Win32Exception e) { Dlg.Info("เปิดไม่ได้", target + "\n" + e.Message, "logs"); } }
    }

    public static class Dlg
    {
        static bool Show(string title, UIElement body, string art, string ok, string cancel, bool danger, double width)
        {
            var w = new Window { WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, SizeToContent = SizeToContent.Height, Width = width, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, FontFamily = UI.Font, FontSize = 13.5, Resources = UI.Theme, Title = title };
            if (Application.Current?.MainWindow is Window m && m.IsVisible && m != w) w.Owner = m; else w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 2) };
            if (cancel != null) { var c = UI.Btn(cancel, () => w.Close(), "Ghost"); c.IsCancel = true; btns.Children.Add(c); }
            var y = UI.Btn(ok, () => w.DialogResult = true, danger ? "Danger" : "Accent"); y.Margin = new Thickness(0); y.IsDefault = !danger; y.IsCancel = cancel == null; btns.Children.Add(y);
            var head = new DockPanel(); var img = UI.Art(art, 74); img.Margin = new Thickness(0, 0, 18, 0); head.Children.Add(img); head.Children.Add(UI.Text(title, 19, null, true)); head.MouseLeftButtonDown += (o, e) => { if (e.ButtonState == MouseButtonState.Pressed) w.DragMove(); };
            var sv = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 460, Margin = new Thickness(0, 12, 0, 0) };
            var s = new StackPanel(); s.Children.Add(head); s.Children.Add(sv); s.Children.Add(btns);
            var card = UI.Card(s, 24, 18); card.Margin = new Thickness(24); w.Content = card;
            return w.ShowDialog() == true;
        }
        static UIElement Body(string s) => new TextBox { Text = s, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, Padding = new Thickness(0) };
        public static bool Ask(string title, string text, string ok, string art, bool danger = true, string cancel = "ยกเลิก") => Show(title, Body(text), art, ok, cancel, danger, 580);
        public static void Info(string title, string text, string art = "logs") => Show(title, Body(text), art, "ตกลง", null, false, 580);
        public static bool Custom(string title, UIElement body, string ok, string art, string cancel = "ยกเลิก") => Show(title, body, art, ok, cancel, false, 900);

        /// <summary>เปิดได้เฉพาะลิงก์เว็บ เพราะข้อความอาจมาจากเครื่องอื่นหรือผู้พัฒนาแอป</summary>
        public static bool Link(string s) => System.Text.RegularExpressions.Regex.IsMatch(s, @"^https?://\S+$");
        public static void Row(DataRowView r)
        {
            var s = new StackPanel();
            foreach (DataColumn c in r.Row.Table.Columns)
            {
                if (c.ColumnName.StartsWith("_") || c.DataType == typeof(bool)) continue;
                var v = r[c.ColumnName]; var str = v is DateTime d ? d.ToString("yyyy-MM-dd HH:mm:ss") : v is double n ? c.ColumnName.EndsWith(" (MB)") ? Util.Size(n * Util.MB) : n.ToString("N2") : v.ToString(); if (str == "") continue;
                var t = UI.Text(c.ColumnName.Replace(" (MB)", ""), 12, UI.Br("Mute")); t.Margin = new Thickness(0, 10, 0, 3); s.Children.Add(t);
                if (Link(str)) { var b = UI.Btn(c.ColumnName == "หน้าดาวน์โหลด" ? "เปิดหน้าดาวน์โหลด" : "เปิดเอกสารอ้างอิง", () => UI.Open(str), "Ghost"); b.HorizontalAlignment = HorizontalAlignment.Left; s.Children.Add(b); }
                else s.Children.Add(Body(str));
            }
            Show("รายละเอียด", s, "changes", "ปิด", null, false, 700);
        }
    }

    /// <summary>ตารางมาตรฐานของทุกหน้า: ค้นหา เรียง ส่งออก และภาพประกอบเมื่อยังไม่มีข้อมูล</summary>
    public class TableView : Grid
    {
        public readonly DataGrid Grid; readonly TextBlock _count, _note = UI.Text("", 13.5, new SolidColorBrush(Iso.Cyan), true); readonly WrapPanel _filters = new WrapPanel(); readonly TextBox _find; readonly StackPanel _empty, _right = new StackPanel { Orientation = Orientation.Horizontal }; readonly TextBlock _emptyText; Action<bool> _widen;
        readonly DockPanel _bar = new DockPanel { Margin = new Thickness(12, 10, 12, 8) };
        public DataTable Table; public string Title = "report"; public Action<DataRowView> OnOpen = Dlg.Row, OnToggle; public bool PickAll;
        static readonly HashSet<string> Pills = new HashSet<string> { "สถานะ", "ระดับ", "ผล", "การเปลี่ยนแปลง", "ผลเทียบ", "การทำงาน", "ความจำเป็น" }
            , Wraps = new HashSet<string> { "ความหมาย", "แนวทางแก้ไข", "รายละเอียดผล" }, Picks = new HashSet<string>(Pills) { "เริ่มแบบ", "ทิศทาง", "มีผลตอนนี้", "ชนิด", "ช่องทาง", "ย้อนกลับได้" }; // คอลัมน์ที่มีช่องเลือกกรอง
        /// <summary>สรุปหนึ่งบรรทัดเหนือตาราง ติดไปกับรายงาน HTML ด้วย (Set ล้างค่าเดิม)</summary>
        public string Note { get => _note.Text; set { _note.Text = value; _note.Visibility = value == "" ? Visibility.Collapsed : Visibility.Visible; } }

        string _also = ""; /// <summary>เงื่อนไขเพิ่มจากหน้าที่ใช้ตาราง เช่น แถบหัวข้อ; ใช้ร่วมกับช่องค้นหาและตัวกรอง และคงอยู่เมื่อโหลดใหม่</summary>
        public string Also { set { _also = value; Filter(); } }

        public TableView(string art, string emptyText, params UIElement[] actions)
        {
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); RowDefinitions.Add(new RowDefinition());
            _find = UI.Box("", 210, "ค้นหาในตาราง"); _find.TextChanged += (o, e) => Filter(); _find.Margin = new Thickness(0, 0, 0, 4); System.Windows.Automation.AutomationProperties.SetName(_find, "ค้นหาในตาราง");
            _count = UI.Text("", 12.5, UI.Br("Mute")); _count.Margin = new Thickness(12, 0, 12, 0);
            var left = new WrapPanel(); left.Children.Add(_find); left.Children.Add(_count); left.Children.Add(_filters);
            var right = _right; foreach (var a in actions) right.Children.Add(a);
            right.VerticalAlignment = VerticalAlignment.Top; right.Children.Add(UI.Copy(() => Table == null ? "" : Util.Tsv(Table))); var ex = UI.Btn("ส่งออก", Export, "Ghost"); ex.ToolTip = "ส่งออกเฉพาะแถวที่แสดงอยู่ (หลังกรอง)"; ex.Margin = new Thickness(0); right.Children.Add(ex);
            DockPanel.SetDock(right, Dock.Right); _bar.Children.Add(right); _bar.Children.Add(left); _bar.SizeChanged += (o, e) => DockPanel.SetDock(right, _bar.ActualWidth < right.DesiredSize.Width + _find.Width ? Dock.Top : Dock.Right); // หน้าต่างแคบ: ปุ่มขึ้นบรรทัดบน ช่องค้นหาต้องไม่หาย
 _note.Margin = new Thickness(16, 0, 12, 10); Note = ""; var head = new StackPanel(); head.Children.Add(_bar); head.Children.Add(_note); Children.Add(head);

            Grid = new DataGrid { AutoGenerateColumns = true, EnableRowVirtualization = true, ClipboardCopyMode = DataGridClipboardCopyMode.IncludeHeader };
            VirtualizingPanel.SetScrollUnit(Grid, ScrollUnit.Pixel);
            Grid.AutoGeneratedColumns += (o, e) => Grid.FrozenColumnCount = Table.Columns.Count > 0 && Table.Columns[0].DataType == typeof(bool) ? 1 : 0; // เลื่อนไปทางขวาแล้วช่องติ๊กต้องยังเห็นอยู่
            Grid.AutoGeneratingColumn += Column; Grid.MouseDoubleClick += (o, e) => { if (Grid.SelectedItem is DataRowView r && InRow(e.OriginalSource)) OnOpen?.Invoke(r); };
            Grid.PreviewKeyDown += (o, e) => { if (OnToggle != null && (e.Key == Key.Right || e.Key == Key.Left) && Selected is DataRowView n && (string)n["_arrow"] == (e.Key == Key.Right ? "▶" : "▼")) { e.Handled = true; OnToggle(n); return; } if (e.Key == Key.Enter && Grid.SelectedItem is DataRowView r) { e.Handled = true; OnOpen?.Invoke(r); } };
            SetRow(Grid, 1); Children.Add(Grid);

            _emptyText = UI.Text(emptyText, 14, UI.Br("Mute")); _emptyText.HorizontalAlignment = HorizontalAlignment.Center; _emptyText.TextAlignment = TextAlignment.Center; _emptyText.Margin = new Thickness(0, 14, 0, 0);
            _empty = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, IsHitTestVisible = false, MaxWidth = 460 }; _empty.Children.Add(UI.Art(art, 150)); _empty.Children.Add(_emptyText);
            SetRowSpan(_empty, 2); Children.Add(_empty); _bar.Visibility = Grid.Visibility = Visibility.Collapsed;
        }
        /// <summary>เพิ่มปุ่มขยายตาราง; to(true) = ซ่อนส่วนอื่นของหน้า</summary>
        public void Widen(Action<bool> to)
        {
            var b = UI.Btn("", () => _widen(!_wide), "Ghost"); b.Content = new System.Windows.Shapes.Path { Data = Geometry.Parse("M0,5 V0 H5 M9,0 H14 V5 M14,9 V14 H9 M5,14 H0 V9"), Stroke = UI.Br("Ink"), StrokeThickness = 1.8, Width = 15, Height = 15 }; b.Margin = new Thickness(10, 0, 0, 0); b.Padding = new Thickness(11, 9, 11, 9); _right.Children.Add(b);
            _widen = on => { _wide = on; b.ToolTip = on ? "กลับขนาดปกติ (Esc)" : "ขยายตาราง ซ่อนส่วนบนของหน้า"; System.Windows.Automation.AutomationProperties.SetName(b, on ? "ย่อตาราง" : "ขยายตาราง"); to(on); };
            b.ToolTip = "ขยายตาราง ซ่อนส่วนบนของหน้า"; System.Windows.Automation.AutomationProperties.SetName(b, "ขยายตาราง"); PreviewKeyDown += (o, e) => { if (_wide && e.Key == Key.Escape) { e.Handled = true; _widen(false); } };
        }
        bool _wide;
        static bool InRow(object src) { for (var d = src as DependencyObject; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d)) if (d is DataGridRow) return true; else if (d is CheckBox) return false; return false; }

        /// <summary>เปลี่ยนแท็บแล้วยังไม่มีข้อมูล: ไม่ปล่อยรายการของแท็บเดิมค้างไว้ใต้ชื่อแท็บใหม่; again = ปุ่มที่ใช้อ่านซ้ำ</summary>
        public void Wait(bool busy, string again) => Set(new DataTable(), busy ? "รองานก่อนหน้าเสร็จ แล้วจะอ่านให้เอง" : $"กำลังอ่าน อาจใช้เวลาสักครู่\nถ้าอ่านไม่สำเร็จ กด{again}อีกครั้ง");
        public void Set(DataTable t, string none = "ไม่พบข้อมูล")
        {
            Table = t; bool has = t.Rows.Count > 0; _find.Text = Note = ""; _filters.Children.Clear();
            foreach (var c in t.Columns.Cast<DataColumn>().Where(c => Picks.Contains(c.ColumnName)))
            {
                var vals = t.Rows.Cast<DataRow>().GroupBy(r => r[c].ToString()).Where(g => g.Key != "").OrderByDescending(g => g.Count()).ToList(); if (vals.Count < 2 || vals.Count > 15) continue;
                var pick = UI.Combo(172, 0, new[] { c.ColumnName + ": ทั้งหมด" }.Concat(vals.Select(g => $"{g.Key} ({g.Count():N0})")).ToArray()); pick.Margin = new Thickness(0, 0, 10, 4); System.Windows.Automation.AutomationProperties.SetName(pick, "กรอง " + c.ColumnName);
                pick.Tag = new Func<string>(() => pick.SelectedIndex <= 0 ? "" : $"[{c.ColumnName}] = '{vals[pick.SelectedIndex - 1].Key.Replace("'", "''")}'"); pick.SelectionChanged += (o, e) => Filter(); _filters.Children.Add(pick);
            }
            Grid.ItemsSource = null; Grid.ItemsSource = t.DefaultView; _bar.Visibility = Grid.Visibility = has ? Visibility.Visible : Visibility.Collapsed; _empty.Visibility = has ? Visibility.Collapsed : Visibility.Visible; _emptyText.Text = none; Filter(); if (!has && _wide) _widen(false); // ปุ่มย่อซ่อนอยู่กับแถบเครื่องมือ
            if (has) Grid.ScrollIntoView(t.DefaultView[0]);
        }
        /// <summary>แสดงผลใหม่หลังแก้แถวในตารางเดิม โดยคงตำแหน่งที่ดูอยู่</summary>
        public void Changed() { _find.Text = ""; Count(); Grid.Items.Refresh(); }
        void Count() => _count.Text = Table == null ? "" : Table.DefaultView.Count == Table.Rows.Count ? $"{Table.Rows.Count:N0} รายการ" : $"{Table.DefaultView.Count:N0} จาก {Table.Rows.Count:N0}";
        void Filter()
        {
            if (Table == null) return;
            var q = string.Concat(_find.Text.Trim().Select(c => "[]*%".IndexOf(c) >= 0 ? "[" + c + "]" : c == '\'' ? "''" : c.ToString()));
            var find = q == "" ? "" : "(" + string.Join(" OR ", Table.Columns.Cast<DataColumn>().Where(c => !c.ColumnName.StartsWith("_") && (c.DataType == typeof(string) || c.DataType == typeof(long))).Select(c => $"CONVERT([{c.ColumnName}], 'System.String') LIKE '%{q}%'")) + ")";
            Table.DefaultView.RowFilter = string.Join(" AND ", _filters.Children.Cast<ComboBox>().Select(p => ((Func<string>)p.Tag)()).Concat(new[] { find, _also }).Where(s => s != ""));
            Count();
        }
        void Column(object o, DataGridAutoGeneratingColumnEventArgs e)
        {
            var n = e.PropertyName; if (n.StartsWith("_")) { e.Cancel = true; return; }
            var b = new Binding("[" + n + "]"); DataGridColumn c;
            FrameworkElementFactory f;
            if (e.PropertyType == typeof(bool))
            {
                f = new FrameworkElementFactory(typeof(CheckBox)); b.Mode = BindingMode.TwoWay; b.UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged; f.SetBinding(CheckBox.IsCheckedProperty, b);
                c = new DataGridTemplateColumn { CellTemplate = new DataTemplate { VisualTree = f }, Width = 64 };
            }
            else if (n == "ชื่อ" && Table.Columns.Contains("_arrow"))
            {
                f = new FrameworkElementFactory(typeof(DockPanel)); f.SetBinding(MarginProperty, new Binding("[_depth]") { Mode = BindingMode.OneWay, Converter = new IndentConverter() });
                var a = new FrameworkElementFactory(typeof(Button)); a.SetValue(StyleProperty, UI.Theme["Arrow"]); a.SetBinding(ContentControl.ContentProperty, new Binding("[_arrow]") { Mode = BindingMode.OneWay }); a.SetBinding(System.Windows.Automation.AutomationProperties.NameProperty, new Binding("[ชื่อ]") { Mode = BindingMode.OneWay, StringFormat = "กางหรือพับ {0}" });
                a.AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, new RoutedEventHandler((x, y) => { if (((FrameworkElement)x).DataContext is DataRowView r) OnToggle?.Invoke(r); })); f.AppendChild(a);
                b.Mode = BindingMode.OneWay; var l = new FrameworkElementFactory(typeof(TextBlock)); l.SetBinding(TextBlock.TextProperty, b); l.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis); l.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center); f.AppendChild(l);
                c = new DataGridTemplateColumn { CellTemplate = new DataTemplate { VisualTree = f }, Width = 430 };
            }
            else if (n == "สัดส่วน")
            {
                f = new FrameworkElementFactory(typeof(ProgressBar)); b.Mode = BindingMode.OneWay; f.SetBinding(ProgressBar.ValueProperty, b); f.SetValue(WidthProperty, 120.0);
                c = new DataGridTemplateColumn { CellTemplate = new DataTemplate { VisualTree = f }, SortMemberPath = n, Width = 150 };
            }
            else if (Pills.Contains(n) || n.StartsWith("สถานะ "))
            {
                b.Converter = new PillConverter(); f = new FrameworkElementFactory(typeof(ContentPresenter)); f.SetBinding(ContentPresenter.ContentProperty, b); f.SetValue(ContentPresenter.ContentTemplateProperty, UI.Theme["Pill"]);
                c = new DataGridTemplateColumn { CellTemplate = new DataTemplate { VisualTree = f }, SortMemberPath = n };
            }
            else
            {
                var st = new Style(typeof(TextBlock)); bool num = e.PropertyType == typeof(double) || e.PropertyType == typeof(long), wrap = Wraps.Contains(n);
                b.Mode = BindingMode.OneWay; if (n.EndsWith(" (MB)")) b.Converter = new SizeConverter(); else if (e.PropertyType == typeof(double)) b.StringFormat = "N2"; else if (e.PropertyType == typeof(DateTime)) b.StringFormat = "yyyy-MM-dd HH:mm";
                st.Setters.Add(new Setter(TextBlock.TextWrappingProperty, wrap ? TextWrapping.Wrap : TextWrapping.NoWrap)); st.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
                if (num) st.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Right)); if (!num && !wrap && e.PropertyType == typeof(string)) {
                    st.Setters.Add(new Setter(TextBlock.MaxHeightProperty, 20.0)); st.Setters.Add(new Setter(ToolTipProperty, new Binding("Text") { RelativeSource = RelativeSource.Self })); // ชี้ที่ข้อความที่ถูกตัดเพื่ออ่านเต็ม
                    st.Setters.Add(new EventSetter(ToolTipOpeningEvent, new ToolTipEventHandler((x, y) => { var a = (TextBlock)x; var all = new TextBlock { Text = a.Text, FontSize = a.FontSize, FontFamily = a.FontFamily }; all.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); y.Handled = all.DesiredSize.Width <= ((a.Parent as DataGridCell)?.ActualWidth ?? 0) - 23 && all.DesiredSize.Height <= 24; })));
                }
                c = new DataGridTextColumn { Binding = b, ElementStyle = st, SortMemberPath = n, MaxWidth = wrap ? 400 : n == "ค่า" ? 760 : 380 }; if (wrap) c.Width = n == "ความหมาย" ? 285 : n == "รายละเอียดผล" ? 400 : 330; if (wrap && Table.Columns.Contains("หลังติดตั้ง")) c.Width = 290; if (n == "เอกสารอ้างอิง") c.Width = 180;
            }
            if (Table.Columns.Contains("_arrow")) c.CanUserSort = false; // เรียงใหม่แล้วลูกจะหลุดจากแม่
            c.Header = n.Replace(" (MB)", ""); if (PickAll && n == "เลือก") { var all = new CheckBox { ToolTip = "เลือกทุกแถวที่แสดงอยู่ (หลังกรอง)" }; System.Windows.Automation.AutomationProperties.SetName(all, "เลือกทุกแถวที่แสดง"); void Pick(object x, RoutedEventArgs y) { foreach (var r in Table.DefaultView.Cast<DataRowView>().ToList()) r.Row[n] = all.IsChecked == true; } all.Checked += Pick; all.Unchecked += Pick; c.Header = all; } c.IsReadOnly = true; c.MinWidth = 60; e.Column = c;
        }
        public List<DataRow> Checked() => Table == null || !Table.Columns.Contains("เลือก") ? new List<DataRow>() : Table.Rows.Cast<DataRow>().Where(r => r.RowState != DataRowState.Deleted && r["เลือก"] is bool b && b).ToList();
        public DataRowView Selected => Grid.SelectedItem as DataRowView;

        void Export()
        {
            var d = new Microsoft.Win32.SaveFileDialog { Filter = "รายงาน HTML|*.html|CSV (Excel)|*.csv", FileName = $"{Title}-{DateTime.Now:yyyyMMdd-HHmm}" };
            if (d.ShowDialog() != true) return;
            try { if (d.FilterIndex == 2) Util.SaveCsv(d.FileName, Table); else Util.SaveHtml(d.FileName, Title, (Note == "" ? Title : Note, Table)); UI.Open(d.FileName); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Dlg.Info("บันทึกไม่ได้", e.Message); }
        }
    }
}
