using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace ITToolbox
{

    public class PageDef { public string Id, Group, Name, Title, Sub; public Color C1, C2; public bool Remote, Wide; public Func<Shell, UIElement> Build; public UIElement View; public Target At; }

    public class Shell : Window
    {
        readonly Dictionary<string, PageDef> _pages = Pages.All.ToDictionary(p => p.Id); readonly Dictionary<string, RadioButton> _nav = new Dictionary<string, RadioButton>();
        readonly ContentControl _view = new ContentControl { Focusable = false }; readonly Border _hero = new Border { CornerRadius = new CornerRadius(18), BorderThickness = new Thickness(1) };
        readonly TextBlock _title = UI.Text("", 25, Brushes.White, true), _sub = UI.Text("", 13.5, new SolidColorBrush(Iso.C("#D4E3FF"))), _status = UI.Text("พร้อมใช้งาน", 12.5, UI.Br("Mute"));
        readonly Image _art = new Image { Height = 156, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        readonly WrapPanel _txt = new WrapPanel { VerticalAlignment = VerticalAlignment.Center }; readonly StackPanel _names = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; readonly Grid _heroBox = new Grid();
        readonly StackPanel _targetBar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 9, 0, 0) };
        public readonly TextBox Host = UI.Box("", 175, "เครื่องนี้"), User = UI.Box("", 160, @"DOMAIN\admin"); public readonly PasswordBox Pass = new PasswordBox { Width = 135, Height = 37 }; public readonly ComboBox Os = UI.Combo(130, 0, "Windows", "Linux (SSH)"); static readonly object Asking = new object();
        readonly Border _run = new Border { Width = 170, Height = 5, CornerRadius = new CornerRadius(3), Background = UI.Br("Field"), Visibility = Visibility.Hidden, ClipToBounds = true, Margin = new Thickness(14, 0, 14, 0) };
        readonly TextBlock _stale = UI.Text("", 13.5, new SolidColorBrush(Iso.Amber), true);
        readonly Button _cancel; CancellationTokenSource _cts; bool _closing;
        public readonly Dictionary<string, string> Names = new Dictionary<string, string>(); // IP → ชื่อเครื่อง จากการสแกนล่าสุด
        public string Current;

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);

        public Shell()
        {
            Title = "IT Toolbox"; Width = Math.Min(1360, SystemParameters.WorkArea.Width); Height = Math.Min(860, SystemParameters.WorkArea.Height); MinWidth = 1000; MinHeight = 640; WindowStartupLocation = WindowStartupLocation.CenterScreen; Resources = UI.Theme; FontFamily = UI.Font; FontSize = 13.5; Foreground = UI.Br("Ink"); UseLayoutRounding = true;
            Background = new LinearGradientBrush(Iso.C("#0D1730"), Iso.C("#080E1C"), 60);
            SourceInitialized += (o, e) => { try { int on = 1, cap = 0x2A150B; var h = new WindowInteropHelper(this).Handle; DwmSetWindowAttribute(h, 20, ref on, 4); DwmSetWindowAttribute(h, 35, ref cap, 4); } catch (DllNotFoundException) { } }; // แถบชื่อสีเข้มเข้าชุด
            _cancel = UI.Btn("ยกเลิก", () => _cts?.Cancel(), "Ghost"); _cancel.Padding = new Thickness(12, 3, 12, 3); _cancel.Visibility = Visibility.Hidden;

            var root = new Grid(); root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(236) }); root.ColumnDefinitions.Add(new ColumnDefinition()); root.Children.Add(Side());
            var account = Account.Bind(User, Pass, () => Linux); Os.SelectionChanged += (o, e) => { account(); bool l = Linux; Host.Tag = l ? "IP หรือชื่อเครื่อง" : "เครื่องนี้"; User.Tag = l ? "root หรือผู้ใช้ sudo" : @"DOMAIN\admin"; Stale(); }; Host.TextChanged += (o, e) => Stale(); _stale.Visibility = Visibility.Collapsed;
            // ถามทีละเครื่อง: แผนภาพต่อหลายเครื่องพร้อมกัน
            Ssh.Confirm = (h, key) => { lock (Asking) return Dispatcher.Invoke(() => Dlg.Ask($"เชื่อมต่อ {h} ครั้งแรก", $"ลายนิ้วมือ (host key) ของเครื่องนี้คือ\n{key}\n\nเทียบให้ตรงได้โดยรันที่เครื่องนั้น\nssh-keygen -lf /etc/ssh/ssh_host_ed25519_key.pub\n\nโปรแกรมจะจำไว้ และหยุดทันทีถ้าครั้งหน้าไม่ตรง", "เชื่อถือและเชื่อมต่อ", "firewall", false)); };
            // ชั้น hero
            _art.Margin = new Thickness(0, 0, 26, 0);
            _targetBar.Children.Add(UI.Field("ระบบ", Os)); _targetBar.Children.Add(UI.Field("เครื่องเป้าหมาย", Host)); _targetBar.Children.Add(UI.Field("บัญชีผู้ดูแล (ถ้าต่างเครื่อง)", User)); _targetBar.Children.Add(UI.Field("รหัสผ่าน", Pass));
            foreach (StackPanel f in _targetBar.Children) ((TextBlock)f.Children[0]).Foreground = _sub.Foreground; // บนพื้นสี สีเทาอ่านไม่ออก
            _names.Children.Add(_title); _names.Children.Add(_sub); _txt.Children.Add(_names); _txt.Children.Add(_targetBar); SizeChanged += (o, e) => Fit();
            var hg = new Grid(); hg.Children.Add(_art); hg.Children.Add(_txt); _hero.Child = hg; _hero.BorderBrush = UI.Br("CardEdge");
            _heroBox.Children.Add(new Border { CornerRadius = new CornerRadius(18), Background = Brushes.Black, Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 30, ShadowDepth = 8, Direction = 270, Opacity = .6, Color = Iso.C("#02050D") } }); _heroBox.Children.Add(_hero);

            var foot = new DockPanel { LastChildFill = true, Margin = new Thickness(6, 0, 6, 0), Height = 28 }; DockPanel.SetDock(_cancel, Dock.Right); DockPanel.SetDock(_run, Dock.Right); foot.Children.Add(_cancel); foot.Children.Add(_run); _status.TextTrimming = TextTrimming.CharacterEllipsis; _status.TextWrapping = TextWrapping.NoWrap; foot.Children.Add(_status);
            var bar = new Border { Width = 60, Height = 5, CornerRadius = new CornerRadius(3), Background = UI.Br("Accent"), HorizontalAlignment = HorizontalAlignment.Left, RenderTransform = new TranslateTransform() }; _run.Child = bar;
            var main = UI.Rows((_heroBox, false), (_stale, false), (_view, true), (foot, false)); main.Margin = new Thickness(20, 18, 22, 10); Grid.SetColumn(main, 1); root.Children.Add(main); Content = root;
            Loaded += (o, e) => { ((TranslateTransform)bar.RenderTransform).BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-60, 170, TimeSpan.FromSeconds(1.2)) { RepeatBehavior = RepeatBehavior.Forever }); Go("home"); };
            Closing += (o, e) => { if (_cts == null) return; e.Cancel = true; if (_closing || !Dlg.Ask("มีงานกำลังทำอยู่", "ปิดโปรแกรมตอนนี้ งานจะหยุดกลางคัน", "ปิดโปรแกรม", "sched")) return;
                // รอให้งานหยุด ลบไฟล์ชั่วคราว และลงบันทึกก่อน แต่ไม่เกิน 15 วินาที
                _closing = true; if (_cts == null) { Dispatcher.BeginInvoke(new Action(Close)); return; } _cts.Cancel(); _status.Text = "กำลังหยุดงานแล้วปิดโปรแกรม"; var end = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) }; end.Tick += (a, b) => Environment.Exit(0); end.Start(); };
        }

        UIElement Side()
        {
            var list = new StackPanel { Margin = new Thickness(0, 0, 0, 10) }; string g = null;
            foreach (var p in Pages.All)
            {
                if (p.Group != g) { g = p.Group; var t = UI.Text(g, 11.5, new SolidColorBrush(Iso.C("#7086B0")), true); t.Margin = new Thickness(22, 10, 0, 3); list.Children.Add(t); }
                var row = new StackPanel { Orientation = Orientation.Horizontal }; row.Children.Add(new Image { Source = Iso.Image(p.Id), Width = 34, Height = 30, Margin = new Thickness(0, 0, 10, 0) }); row.Children.Add(new TextBlock { Text = p.Name, VerticalAlignment = VerticalAlignment.Center, FontSize = 13.5 });
                var r = new RadioButton { Content = row, Style = (Style)UI.Theme["Nav"] }; System.Windows.Automation.AutomationProperties.SetName(r, p.Name); r.Checked += (o, e) => Go(p.Id); _nav[p.Id] = r; list.Children.Add(r);
            }
            var logo = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(18, 16, 0, 6) }; logo.Children.Add(UI.Art("logo", 46)); var n = new StackPanel { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }; n.Children.Add(UI.Text("IT Toolbox", 18, Brushes.White, true)); n.Children.Add(UI.Text("เวอร์ชัน " + typeof(Shell).Assembly.GetName().Version.ToString(3), 11.5, UI.Br("Mute"))); logo.Children.Add(n);
            var test = UI.Btn("ทดสอบโปรแกรม", () => Pages.SelfTest(this), "Ghost"); test.Margin = new Thickness(16, 8, 16, 14); test.ToolTip = "ตรวจทุกฟังก์ชันบนเครื่องนี้โดยไม่แก้ไขข้อมูลของคุณ";
            var d = new DockPanel(); DockPanel.SetDock(logo, Dock.Top); DockPanel.SetDock(test, Dock.Bottom); d.Children.Add(logo); d.Children.Add(test); d.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
            return new Border { Background = new LinearGradientBrush(Iso.C("#16233F"), Iso.C("#0B1326"), 90), BorderBrush = UI.Br("Line"), BorderThickness = new Thickness(0, 0, 1, 0), Child = d, Effect = null };
        }

        public bool Linux => Os.SelectedIndex == 1;
        public Target Target => new Target { Linux = Linux, Host = Target.CleanHost(Host.Text), User = User.Text.Trim(), Pass = Pass.Password };

        public void Go(string id)
        {
            if (Current == id) return; Current = id; var p = _pages[id]; _nav[id].IsChecked = true;
            _title.Text = p.Title; _sub.Text = p.Sub; _art.Source = Iso.Image(id); _targetBar.Visibility = p.Remote ? Visibility.Visible : Visibility.Collapsed;
            _hero.Background = new LinearGradientBrush(p.C1, p.C2, 18);
            if (p.View == null) p.View = p.Build(this); Fit();
            _view.Content = p.View; Stale();
            _view.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
            _art.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(420)));
        }

        /// <summary>ซ่อนส่วนหัวของหน้านี้ ให้ตารางใช้พื้นที่ทั้งหมด</summary>
        public void Widen(bool on) { _pages[Current].Wide = on; Fit(); }
        /// <summary>หน้าต่างเตี้ย (จอเล็ก หรือขยายตัวอักษรของ Windows): ส่วนหัวเหลือบรรทัดเดียว ให้พื้นที่กับตาราง</summary>
        void Fit()
        {
            if (Current == null) return; var p = _pages[Current]; bool low = ActualHeight < 760; _heroBox.Visibility = p.Wide ? Visibility.Collapsed : Visibility.Visible; _heroBox.Height = low ? double.NaN : 174;
            _art.Visibility = low ? Visibility.Collapsed : Visibility.Visible; _title.FontSize = low ? 20 : 25; _sub.Margin = new Thickness(0, low ? 0 : 4, 0, 0); _sub.Visibility = low && p.Remote ? Visibility.Collapsed : Visibility.Visible;
            _txt.Orientation = low ? Orientation.Horizontal : Orientation.Vertical; _txt.Margin = low ? new Thickness(22, 8, 10, 10) : new Thickness(28, 0, 20, 4); _names.Margin = new Thickness(0, 0, low ? 24 : 0, 0); _targetBar.Margin = new Thickness(0, low ? 0 : 9, 0, 0);
        }

        /// <summary>หน้าแจ้งว่าตารางที่แสดงอยู่เป็นของเครื่องใด (null = มาจากไฟล์)</summary>
        public void Shown(string page, Target t) { _pages[page].At = t; Stale(); }
        /// <summary>เปลี่ยนเครื่องเป้าหมายแล้วแต่ยังไม่ได้อ่านใหม่: บอกให้ชัดว่าข้อมูลที่เห็นเป็นของเครื่องเดิม</summary>
        void Stale()
        {
            Target at = Current == null ? null : _pages[Current].At, now = null; try { now = Target; } catch (UserError) { } // กำลังพิมพ์ชื่อเครื่องอยู่
            bool old = at != null && now != null && (at.Label != now.Label || at.Linux != now.Linux); _stale.Visibility = old ? Visibility.Visible : Visibility.Collapsed;
            _stale.Text = !old ? "" : $"ข้อมูลด้านล่างยังเป็นของ {at.Label} · ยังไม่ได้อ่าน {(now.Label == "" ? "เครื่องใหม่" : now.Label)}";
        }

        public void Status(string s) => _status.Text = s;
        public bool Busy => _cts != null;
        Action _next;
        /// <summary>ทำทันที หรือทำเองเมื่องานปัจจุบันจบ; เก็บเฉพาะคำขอล่าสุด</summary>
        public void Next(Action a) { if (Busy) _next = a; else a(); }
        /// <summary>รันงานเบื้องหลังทีละงาน พร้อมสถานะ ปุ่มยกเลิก และข้อความผิดพลาดที่อ่านรู้เรื่อง; งานที่แก้ไขเครื่องต้องใส่ log = เครื่องที่ถูกแก้ เพื่อลงบันทึก, detail = แก้อะไร, bad = ส่วนที่ไม่สำเร็จ (ว่าง = สำเร็จทั้งหมด)</summary>
        public async void Run<T>(string what, Func<Ctx, T> work, Action<T> done, bool quiet = false, Target log = null, string detail = "", Func<T, string> bad = null)
        {
            if (_cts != null) { if (!quiet) Dlg.Info("มีงานกำลังทำอยู่", "รอให้งานปัจจุบันเสร็จ หรือกดยกเลิกที่มุมขวาล่าง", "sched"); return; }
            var cts = _cts = new CancellationTokenSource(); long last = -80; var sw = System.Diagnostics.Stopwatch.StartNew(); // ไม่ใช้ Environment.TickCount: ติดลบเมื่อเครื่องเปิดมา 25 ถึง 50 วัน แล้วความคืบหน้าจะไม่ขึ้นเลย
            void Idle() { if (_cts == cts) _cts = null; if (_cts == null) _run.Visibility = _cancel.Visibility = Visibility.Hidden; }
            var x = new Ctx { Ct = cts.Token, Say = s => { long now = sw.ElapsedMilliseconds; if (now - Interlocked.Read(ref last) < 80) return; Interlocked.Exchange(ref last, now); Dispatcher.BeginInvoke(new Action(() => { if (_cts == cts) _status.Text = s; })); } };
            _status.Text = what + " ..."; _run.Visibility = _cancel.Visibility = Visibility.Visible; string end;
            void Log(string result, string info) { if (log != null) try { Audit.Add(what, log, detail, result, info); } catch (Exception e) when (e is UserError || e is System.IO.IOException || e is UnauthorizedAccessException) { Dlg.Info("ลงบันทึกไม่ได้", $"งาน \"{what}\" {result} แต่บันทึกไม่ได้\n{e.Message}"); } }
            try { var r = await Task.Run(() => Util.Awake(() => work(x))); var part = bad?.Invoke(r) ?? ""; Log(part == "" ? Audit.Ok : Audit.Fail, part); _cts = null; Idle(); end = $"{what} เสร็จใน {sw.Elapsed.TotalSeconds:N1} วินาที"; _status.Text = end; done(r); return; }
            catch (OperationCanceledException) { end = what + " ถูกยกเลิก"; Log(Audit.Stop, "อาจทำไปแล้วบางส่วน"); }
            catch (Exception e) { end = what + " ไม่สำเร็จ"; Log(Audit.Fail, e.Message); Idle(); _status.Text = end; Dlg.Info(end, e is UserError ? e.Message : e.Message + "\n\n" + e.GetType().Name); }
            finally { if (_cts == cts) _cts = null; Idle(); cts.Dispose(); if (_closing) Close(); else if (_cts == null && _next is Action a) { _next = null; _ = Dispatcher.BeginInvoke(a); } }
            _status.Text = end;
        }
        /// <summary>ตรวจค่าที่กรอกบน UI thread; ค่าผิดแสดงเป็นข้อความ ไม่ใช่ exception</summary>
        public static void Try(Action a) { try { a(); } catch (UserError e) { Dlg.Info("ตรวจสอบข้อมูลที่กรอก", e.Message); } catch (Exception e) { Dlg.Info("ทำรายการไม่สำเร็จ", e.Message); } }
    }
}
