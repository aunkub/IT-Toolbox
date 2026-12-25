using System;
using System.Collections.Generic;
using File = System.IO.File;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace ITToolbox
{
    public class MapNode { public string Id, Name = "", Note = ""; public bool Target, Failed; }

    /// <summary>แผนภาพการเชื่อมต่อ: client อยู่ซ้าย server อยู่ขวา ลากย้ายเครื่องได้ ล้อเมาส์+Ctrl เพื่อซูม</summary>
    public class FlowMap : ScrollViewer
    {
        class N { public MapNode M; public FrameworkElement El; public Point Pos; }
        class E { public List<Conn> C; public N A, B; public Path Glow, Line, Head; public Border Tag; public double At; }
        readonly Canvas _c = new Canvas { Background = Brushes.Transparent }; readonly ScaleTransform _z = new ScaleTransform(1, 1);
        readonly Dictionary<string, N> _n = new Dictionary<string, N>(); readonly List<E> _e = new List<E>();
        const double W = 150, H = 132;
        static readonly Color[] Palette = { Iso.Cyan, Iso.Green, Iso.Amber, Iso.Violet, Iso.Orange, Iso.Blue };

        public FlowMap()
        {
            _c.LayoutTransform = _z; Content = _c; HorizontalScrollBarVisibility = VerticalScrollBarVisibility = ScrollBarVisibility.Auto; Focusable = false;
            PreviewMouseWheel += (o, e) => { if (Keyboard.Modifiers != ModifierKeys.Control) return; Zoom(e.Delta > 0 ? 1.15 : 1 / 1.15); e.Handled = true; };
        }
        public void Zoom(double k) { _z.ScaleX = _z.ScaleY = Math.Max(.3, Math.Min(2.5, _z.ScaleX * k)); }

        /// <summary>จัดตำแหน่ง: ฝั่งเรียกใช้ → ทั้งสองบทบาท → ฝั่งให้บริการ</summary>
        public static Dictionary<string, Point> Layout(IEnumerable<string> ids, List<Conn> conns)
        {
            const int perCol = 7; var res = new Dictionary<string, Point>(); double x = 40;
            var src = new HashSet<string>(conns.Select(c => c.Src)); var dst = new HashSet<string>(conns.Select(c => c.Dst));
            var cols = ids.GroupBy(i => src.Contains(i) && !dst.Contains(i) ? 0 : dst.Contains(i) && !src.Contains(i) ? 2 : 1).OrderBy(g => g.Key).Select(g => g.OrderByDescending(i => conns.Count(c => c.Src == i || c.Dst == i)).ThenBy(i => i).ToList()).ToList();
            double tall = cols.Select(c => Math.Min(perCol, c.Count)).DefaultIfEmpty(1).Max() * (H + 26);
            foreach (var col in cols)
            {
                for (int i = 0; i < col.Count; i++) { int inCol = Math.Min(perCol, col.Count - i / perCol * perCol); res[col[i]] = new Point(x + i / perCol * (W + 30), 30 + (tall - inCol * (H + 26)) / 2 + i % perCol * (H + 26)); }
                x += (col.Count - 1) / perCol * (W + 30) + W + 210;
            }
            return res;
        }

        public void Set(List<MapNode> nodes, List<Conn> conns)
        {
            _c.Children.Clear(); _n.Clear(); _e.Clear();
            var pos = Layout(nodes.Select(n => n.Id), conns); var servers = new HashSet<string>(conns.Select(c => c.Dst));
            foreach (var m in nodes) _n[m.Id] = new N { M = m, Pos = pos[m.Id] };
            int k = 0;
            foreach (var g in conns.GroupBy(c => (c.Src, c.Dst)))
            {
                var col = Palette[k % Palette.Length]; var br = new SolidColorBrush(col);
                var e = new E { C = g.OrderByDescending(c => c.Count).ToList(), A = _n[g.Key.Src], B = _n[g.Key.Dst], At = .36 + k % 4 * .09 }; k++;
                e.Glow = new Path { Stroke = new SolidColorBrush(Color.FromArgb(50, col.R, col.G, col.B)), StrokeThickness = 9, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
                e.Line = new Path { Stroke = br, StrokeThickness = Math.Min(5, 1.8 + Math.Log10(g.Sum(c => c.Count)) * 1.3), StrokeDashArray = new DoubleCollection { 5, 3 } };
                e.Line.BeginAnimation(Shape.StrokeDashOffsetProperty, new DoubleAnimation(8, 0, TimeSpan.FromSeconds(1.1)) { RepeatBehavior = RepeatBehavior.Forever });
                e.Head = new Path { Fill = br, Data = Geometry.Parse("M0,0 L-14,-7 L-10,0 L-14,7 Z") };
                var lines = e.C.Take(3).Select(c => $"{Net.Svc(c.Port)} :{c.Port} ×{c.Count}".Trim()).ToList(); if (e.C.Count > 3) lines.Add($"+ อีก {e.C.Count - 3} พอร์ต");
                e.Tag = new Border { CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(Iso.C("#F00C1528")), BorderBrush = br, BorderThickness = new Thickness(1), Padding = new Thickness(8, 3, 8, 4), Child = new TextBlock { Text = string.Join("\n", lines), FontSize = 11.5, Foreground = UI.Br("Ink") },
                    ToolTip = UI.Text(string.Join("\n", e.C.Select(c => $"พอร์ต {c.Port} {Net.Svc(c.Port)} · {c.Count} การเชื่อมต่อ\n   {(c.SrcProc == "" ? "?" : c.SrcProc)} → {(c.DstProc == "" ? "?" : c.DstProc)}"))) };
                foreach (UIElement i in new UIElement[] { e.Glow, e.Line, e.Head }) _c.Children.Add(i);
                _e.Add(e);
            }
            foreach (var n in _n.Values)
            {
                var m = n.M; var s = new StackPanel { Width = W, Background = Brushes.Transparent, Cursor = Cursors.SizeAll };
                s.Children.Add(new Image { Source = Iso.Image(m.Id == "Internet" ? "n-cloud" : m.Failed ? "n-bad" : servers.Contains(m.Id) ? "n-server" : "n-pc"), Height = 82 });
                var t = new StackPanel(); void L(string v, double size, Brush b, bool bold) { if (v != "") t.Children.Add(new TextBlock { Text = v, FontSize = size, Foreground = b, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }); }
                L(m.Id, 13, Brushes.White, true); L(m.Name, 11.5, UI.Br("Mute"), false); if (m.Note != "" && !m.Failed) L("อ่านข้างในไม่ได้", 11.5, UI.Br("Mute"), false);
                s.Children.Add(new Border { CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 4, 8, 5), HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = W, Background = new SolidColorBrush(Iso.C(m.Target ? "#1D4ED8" : "#1B2844")), BorderBrush = m.Failed ? new SolidColorBrush(Iso.Red) : m.Target ? new SolidColorBrush(Iso.Cyan) : UI.Br("Line"), BorderThickness = new Thickness(1), Child = t });
                if (m.Note != "") s.ToolTip = UI.Text(m.Note);
                n.El = s; _c.Children.Add(s); Drag(n);
            }
            foreach (var e in _e) _c.Children.Add(e.Tag); // ป้ายอยู่บนสุดเสมอ
            Refresh();
            if (ViewportWidth > 0) _z.ScaleX = _z.ScaleY = Math.Max(.6, Math.Min(1, Math.Min((ViewportWidth - 4) / _c.Width, (ViewportHeight - 4) / _c.Height)));
        }
        void Drag(N n)
        {
            Point from = default, at = default;
            n.El.MouseLeftButtonDown += (o, e) => { from = e.GetPosition(_c); at = n.Pos; n.El.CaptureMouse(); e.Handled = true; };
            n.El.MouseMove += (o, e) => { if (!n.El.IsMouseCaptured) return; var p = e.GetPosition(_c); n.Pos = new Point(Math.Max(0, at.X + p.X - from.X), Math.Max(0, at.Y + p.Y - from.Y)); Refresh(); };
            n.El.MouseLeftButtonUp += (o, e) => n.El.ReleaseMouseCapture();
        }
        void Refresh()
        {
            foreach (var n in _n.Values) { Canvas.SetLeft(n.El, n.Pos.X); Canvas.SetTop(n.El, n.Pos.Y); }
            var used = _n.Values.Select(n => new Rect(n.Pos.X + 20, n.Pos.Y, W - 40, H)).ToList();
            foreach (var e in _e)
            {
                bool right = e.B.Pos.X >= e.A.Pos.X + W * .7, left = e.B.Pos.X <= e.A.Pos.X - W * .7; double my = 46;
                Point a = new Point(e.A.Pos.X + (left ? 26 : W - 26), e.A.Pos.Y + my), b = new Point(e.B.Pos.X + (right ? 22 : W - 22), e.B.Pos.Y + my);
                double dx = right || left ? Math.Max(60, Math.Abs(b.X - a.X) * .5) : 110; int d1 = left ? -1 : 1, d2 = right ? -1 : 1;
                Point c1 = new Point(a.X + dx * d1, a.Y), c2 = new Point(b.X + dx * d2, b.Y);
                double t = e.At, u = 1 - t; double B(double p0, double p1, double p2, double p3) => u * u * u * p0 + 3 * u * u * t * p1 + 3 * u * t * t * p2 + t * t * t * p3;
                var others = _n.Values.Where(n => n != e.A && n != e.B).Select(n => new Rect(n.Pos.X + 20, n.Pos.Y + 6, W - 40, H - 6)).ToList();
                bool Clear(double bend) { for (int i = 1; i < 40; i++) { t = i / 40.0; u = 1 - t; var p = new Point(B(a.X, c1.X, c2.X, b.X), B(a.Y, c1.Y + bend, c2.Y + bend, b.Y)); if (p.Y < 4 || others.Any(o => o.Contains(p))) return false; } return true; }
                double off = new[] { 0.0, -75, 130, -140, 200, -210, 290 }.Where(Clear).FirstOrDefault(); c1.Y += off; c2.Y += off; // โค้งหลบเครื่องที่ไม่เกี่ยวกับเส้นนี้
                var g = new PathGeometry(new[] { new PathFigure(a, new[] { new BezierSegment(c1, c2, b, true) }, false) }); e.Glow.Data = e.Line.Data = g;
                e.Head.RenderTransform = new TransformGroup { Children = { new RotateTransform(Math.Atan2(b.Y - c2.Y, b.X - c2.X) * 180 / Math.PI), new TranslateTransform(b.X, b.Y) } };
                e.Tag.Measure(new Size(400, 400)); var z = e.Tag.DesiredSize; Rect At(double at) { t = at; u = 1 - t; return new Rect(B(a.X, c1.X, c2.X, b.X) - z.Width / 2, B(a.Y, c1.Y, c2.Y, b.Y) - z.Height / 2, z.Width, z.Height); }
                var spot = new[] { e.At, .5, .36, .64, .27, .73, .2, .8 }.Select(At).FirstOrDefault(r => !used.Any(o => o.IntersectsWith(r))); if (spot.Width == 0) spot = At(e.At); // เลื่อนป้ายตามเส้นจนไม่ทับกัน
                used.Add(spot); Canvas.SetLeft(e.Tag, spot.X); Canvas.SetTop(e.Tag, spot.Y);
            }
            _c.Width = _n.Values.Select(n => n.Pos.X + W + 40).DefaultIfEmpty(0).Max(); _c.Height = _n.Values.Select(n => n.Pos.Y + H + 30).DefaultIfEmpty(0).Max();
        }
        public void SavePng(string file)
        {
            _c.UpdateLayout(); var size = new Size(Math.Max(1, _c.Width), Math.Max(1, _c.Height)); const double k = 2; var b = new RenderTargetBitmap((int)(size.Width * k), (int)(size.Height * k), 96 * k, 96 * k, PixelFormats.Pbgra32);
            var v = new DrawingVisual(); using (var d = v.RenderOpen()) { d.DrawRectangle(new SolidColorBrush(Iso.C("#0D1730")), null, new Rect(size)); d.DrawRectangle(new VisualBrush(_c) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(size) }, null, new Rect(size)); }
            b.Render(v); var p = new PngBitmapEncoder(); p.Frames.Add(BitmapFrame.Create(b)); using (var f = File.Create(file)) p.Save(f);
        }
    }
}
