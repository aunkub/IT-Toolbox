using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace ITToolbox
{
    /// <summary>วาดภาพประกอบ isometric เป็นเวกเตอร์ ทุกภาพประกอบจากกล่อง ทรงกระบอก และลายบนผิว</summary>
    public class Iso
    {
        readonly DrawingContext _d;
        Iso(DrawingContext d) { _d = d; }

        public static readonly Color Navy = C("#1E3A6E"), Blue = C("#3B82F6"), Cyan = C("#22D3EE"), Steel = C("#64799F"), Dark = C("#26375C"), White = C("#DCE8FB"), Green = C("#34D399"), Amber = C("#FBBF24"), Red = C("#FB5A6E"), Violet = C("#8B5CF6"), Orange = C("#FB923C");
        public static Color C(string s) => (Color)ColorConverter.ConvertFromString(s);
        static Color Mix(Color a, Color b, double t) => Color.FromArgb(a.A, (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
        static Color Lt(Color c, double t) => Mix(c, Colors.White, t);
        static Color Dk(Color c, double t) => Mix(c, C("#050A18"), t);
        static Color Al(Color c, double a) => Color.FromArgb((byte)(255 * a), c.R, c.G, c.B);
        static Brush G(Color a, Color b, bool down = true) => new LinearGradientBrush(a, b, down ? 90 : 0);
        static Brush S(Color c) => new SolidColorBrush(c);
        static Point P(double x, double y, double z) => new Point((x - y) * .866, (x + y) * .5 - z);

        void Poly(Brush b, Pen p, params Point[] pts)
        {
            var g = new StreamGeometry();
            using (var c = g.Open()) { c.BeginFigure(pts[0], true, true); c.PolyLineTo(pts.Skip(1).ToList(), true, true); }
            _d.DrawGeometry(b, p, g);
        }
        void Box(double x, double y, double z, double w, double d, double h, Color c)
        {
            Poly(G(c, Dk(c, .28)), null, P(x, y + d, z + h), P(x + w, y + d, z + h), P(x + w, y + d, z), P(x, y + d, z));
            Poly(G(Dk(c, .3), Dk(c, .58)), null, P(x + w, y + d, z + h), P(x + w, y, z + h), P(x + w, y, z), P(x + w, y + d, z));
            Poly(G(Lt(c, .5), Lt(c, .18), false), null, P(x, y, z + h), P(x + w, y, z + h), P(x + w, y + d, z + h), P(x, y + d, z + h));
            var e = new Pen(S(Al(Colors.White, .45)), .7);
            _d.DrawLine(e, P(x, y + d, z + h), P(x + w, y + d, z + h)); _d.DrawLine(e, P(x + w, y + d, z + h), P(x + w, y, z + h));
        }
        // ลายบนผิวด้านซ้าย (ระนาบ y คงที่) และด้านบน
        void L(double x, double y, double z, double w, double h, Brush b, Pen p = null) => Poly(b, p, P(x, y, z + h), P(x + w, y, z + h), P(x + w, y, z), P(x, y, z));
        void R(double x, double y, double z, double d, double h, Brush b) => Poly(b, null, P(x, y + d, z + h), P(x, y, z + h), P(x, y, z), P(x, y + d, z));
        void T(double x, double y, double z, double w, double d, Brush b) => Poly(b, null, P(x, y, z), P(x + w, y, z), P(x + w, y + d, z), P(x, y + d, z));
        void Cyl(double x, double y, double z, double r, double h, Color c)
        {
            Point lo = P(x, y, z), hi = P(x, y, z + h); double rx = r * 1.2247, ry = r * .7071;
            var side = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            side.GradientStops.Add(new GradientStop(Dk(c, .15), 0)); side.GradientStops.Add(new GradientStop(Lt(c, .35), .28)); side.GradientStops.Add(new GradientStop(c, .5)); side.GradientStops.Add(new GradientStop(Dk(c, .55), 1));
            var g = new StreamGeometry();
            using (var k = g.Open()) { k.BeginFigure(new Point(hi.X - rx, hi.Y), true, true); k.LineTo(new Point(lo.X - rx, lo.Y), true, false); k.ArcTo(new Point(lo.X + rx, lo.Y), new Size(rx, ry), 0, false, SweepDirection.Counterclockwise, true, false); k.LineTo(new Point(hi.X + rx, hi.Y), true, false); }
            _d.DrawGeometry(side, null, g);
            _d.DrawEllipse(G(Lt(c, .55), Lt(c, .12), false), new Pen(S(Al(Colors.White, .45)), .7), hi, rx, ry);
        }
        void Glow(double x, double y, double z, double r, Color c, double a = .55) => _d.DrawEllipse(new RadialGradientBrush(Al(c, a), Al(c, 0)), null, P(x, y, z), r * 1.22, r * .71);
        void Link(Color c, params Point[] pts)
        {
            for (int i = 0; i + 1 < pts.Length; i++) { _d.DrawLine(new Pen(S(Al(c, .28)), 6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, pts[i], pts[i + 1]); _d.DrawLine(new Pen(S(Lt(c, .3)), 1.8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, pts[i], pts[i + 1]); }
        }
        void Base(Color c, double s = 120)
        {
            Glow(s / 2, s / 2, -14, s * .95, c, .5);
            Box(0, 0, -10, s, s, 4, Dk(c, .55)); Box(3, 3, -6, s - 6, s - 6, 6, C("#22355F"));
            var p = new Pen(S(Al(Lt(c, .35), .9)), 1.2);
            Poly(null, p, P(9, 9, 0), P(s - 9, 9, 0), P(s - 9, s - 9, 0), P(9, s - 9, 0));
        }

        // ---------- ชิ้นส่วน ----------
        void Server(double x, double y, double z, Color led, int units = 4, double w = 38)
        {
            for (int i = 0; i < units; i++)
            {
                double zz = z + i * 15; Box(x, y, zz, w, w, 13.5, Steel); Box(x, y, zz + 13.5, w, w, 1.5, Dark);
                L(x + 3, y + w, zz + 3, w - 6, 8, S(C("#0B1428"))); for (int k = 0; k < 5; k++) L(x + 6 + k * 4, y + w, zz + 4.5, 2.2, 5, S(Al(Cyan, .35)));
                L(x + w - 9, y + w, zz + 5, 3, 4, S(led)); R(x + w, y + 5, zz + 3.5, w - 10, 7, S(Al(Colors.Black, .35)));
            }
        }
        void Monitor(double x, double y, double z, Action<double, double, double> screen, double w = 62, double h = 42)
        {
            Box(x + w / 2 - 11, y - 6, z, 22, 18, 2.5, Steel); Box(x + w / 2 - 3, y, z + 2.5, 6, 4, 9, Dark); Box(x, y, z + 11, w, 5, h, Dark);
            L(x + 2.5, y + 5, z + 13.5, w - 5, h - 5, G(C("#0B2A55"), C("#07152E"))); screen(x + 2.5, y + 5, z + 13.5);
            L(x + 2.5, y + 5, z + 11 + h - 14, w - 5, 11.5, S(Al(Colors.White, .05)));
        }
        void Pc(double x, double y, double z, Color c) => Monitor(x, y, z, (a, b, s) => { L(a + 4, b, s + 14, 14, 3, S(c)); L(a + 4, b, s + 8, 20, 2, S(Al(White, .5))); }, 36, 26);
        void Disk(double x, double y, double z, Color c, int n = 3, double r = 20) { for (int i = 0; i < n; i++) { Cyl(x, y, z + i * 13, r, 10.5, Steel); Cyl(x, y, z + i * 13 + 10.5, r, 2.5, c); } }
        void Paper(double x, double y, double z, Color tag) { Box(x, y, z, 44, 56, 3, White); T(x + 6, y + 6, z + 3.1, 13, 9, S(tag)); for (int i = 0; i < 4; i++) T(x + 6, y + 21 + i * 8, z + 3.1, 32 - i % 2 * 10, 2.6, S(Al(Steel, .75))); }
        void Bars(double x, double y, double z, params (double h, Color c)[] b) { for (int i = 0; i < b.Length; i++) L(x + i * 9, y, z, 6, b[i].h, G(Lt(b[i].c, .2), Dk(b[i].c, .2))); }

        // ---------- ภาพของแต่ละหน้า ----------
        static readonly Dictionary<string, Action<Iso>> Art = new Dictionary<string, Action<Iso>> {
            ["logo"] = i => { i.Glow(20, 20, 0, 46, Cyan, .5); i.Box(0, 0, 0, 40, 40, 14, Blue); i.Box(5, 5, 14, 30, 30, 11, Cyan); i.Box(11, 11, 25, 18, 18, 10, White); },
            ["home"] = i => { i.Base(Blue); i.Server(12, 14, 0, Green, 5, 34); i.Monitor(50, 40, 0, (x, y, z) => i.Bars(x + 5, y, z + 4, (10, Cyan), (18, Blue), (13, Cyan), (25, Green), (20, Violet), (30, Cyan))); i.Disk(30, 86, 0, Cyan, 2, 15); i.Box(76, 84, 0, 22, 22, 12, Violet); i.Box(80, 88, 12, 14, 14, 7, Amber); },
            ["scan"] = i => { i.Base(Cyan); foreach (var r in new[] { 54.0, 38, 22 }) i._d.DrawEllipse(S(Al(Cyan, .07)), new Pen(S(Al(Cyan, .75)), 1.4), P(60, 60, 0), r * 1.22, r * .707); i.Poly(new LinearGradientBrush(Al(Cyan, .65), Al(Cyan, .02), 0), null, P(60, 60, 0), P(60, 6, 0), P(98, 22, 0)); i.Pc(8, 20, 0, Green); i.Server(82, 14, 0, Green, 2, 24); i.Cyl(60, 60, 0, 8, 26, Blue); i.Cyl(60, 60, 26, 13, 5, Cyan); i.Pc(16, 94, 0, Amber); i.Box(86, 84, 0, 24, 20, 13, Violet); i.L(90, 104, 4, 15, 5, S(White)); },
            ["inventory"] = i => { i.Base(Violet); i.Server(10, 12, 0, Cyan, 5, 38); i.Disk(82, 34, 0, Violet, 3, 19); i.Box(52, 66, 0, 46, 40, 5, C("#116B53")); i.Box(63, 76, 5, 23, 20, 5, Dark); i.T(67, 79, 10.1, 15, 14, S(Al(Cyan, .8))); for (int k = 0; k < 6; k++) i.L(56 + k * 7, 106, 1, 3.5, 3, S(Amber)); i.Box(10, 72, 0, 9, 38, 20, Green); i.Box(24, 72, 0, 9, 38, 20, Green); },
            ["flow"] = i => { i.Base(Blue, 130); Point a = P(32, 32, 5), b = P(104, 26, 5), c = P(60, 72, 5), d = P(28, 108, 5), e = P(106, 100, 5); i.Link(Cyan, a, c); i.Link(Green, b, c); i.Link(Amber, d, c); i.Link(Violet, c, e); i.Pc(12, 24, 0, Cyan); i.Pc(88, 16, 0, Green); i.Server(46, 56, 0, Green, 3, 30); i.Pc(8, 100, 0, Amber); i.Disk(106, 100, 0, Violet, 3, 15); },
            ["tools"] = i => { i.Base(Green); i.Monitor(22, 24, 0, (x, y, z) => { i.L(x + 5, y, z + 38, 5, 3, S(Green)); i.L(x + 13, y, z + 38, 30, 3, S(White)); i.L(x + 5, y, z + 30, 40, 2.6, S(Al(Cyan, .8))); i.L(x + 5, y, z + 23, 52, 2.6, S(Al(Cyan, .55))); i.L(x + 5, y, z + 16, 34, 2.6, S(Al(Cyan, .8))); i.L(x + 5, y, z + 8, 7, 3, S(Green)); }, 78, 50); i.Box(16, 72, 0, 54, 26, 10, Dark); for (int k = 0; k < 5; k++) i.L(21 + k * 9, 98, 3, 6, 4.5, S(k == 3 ? Amber : Green)); i.Cyl(20, 76, 10, 2, 26, Steel); i.Cyl(65, 76, 10, 2, 26, Steel); i.Box(84, 76, 0, 24, 24, 7, Blue); i.Box(89, 81, 7, 14, 14, 6, Cyan); },
            ["ports"] = i => { i.Base(Amber); i.Box(12, 16, 0, 96, 44, 34, Steel); i.L(16, 60, 4, 88, 26, S(C("#0B1428"))); for (int r = 0; r < 2; r++) for (int k = 0; k < 8; k++) { var c = (k * 3 + r * 5) % 7 < 3 ? Green : (k + r) % 5 == 0 ? Red : Dark; i.L(19 + k * 10.6, 60, 6 + r * 12, 8, 8.5, S(C("#33476F"))); i.L(20.5 + k * 10.6, 60, 7 + r * 12, 5, 4.5, S(c)); } i.Link(Amber, P(34, 60, 10), P(34, 82, 4), P(34, 96, 4)); i.Link(Cyan, P(76, 60, 10), P(76, 84, 4), P(76, 96, 4)); i.Box(24, 92, 0, 20, 18, 11, Amber); i.Box(66, 92, 0, 20, 18, 11, Cyan); },
            ["firewall"] = i => { i.Base(Orange); for (int r = 0; r < 5; r++) for (int k = 0; k < (r % 2 == 0 ? 4 : 5); k++) { double x = r % 2 == 0 ? 10 + k * 25 : k == 0 ? 10 : 10 + k * 25 - 12.5, w = r % 2 == 1 && (k == 0 || k == 4) ? 11 : 23.5; i.Box(x, 34, r * 13, w, 18, 12, (r + k) % 3 == 0 ? Orange : C("#D9482B")); } var s = P(62, 78, 34); var g = Geometry.Parse("M0,-34 L27,-24 C27,4 18,22 0,34 C-18,22 -27,4 -27,-24 Z").Clone(); g.Transform = new TranslateTransform(s.X, s.Y); i.Glow(62, 82, 0, 40, Cyan, .7); i._d.DrawGeometry(G(Lt(Cyan, .25), Dk(Blue, .25)), new Pen(S(White), 2.4), g); var t = Geometry.Parse("M-12,0 L-3,10 L13,-10").Clone(); t.Transform = g.Transform; i._d.DrawGeometry(null, new Pen(S(Colors.White), 5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, t); },
            ["apps"] = i => { i.Base(Violet); var c = new[] { Blue, Cyan, Violet, Green, Amber, Blue, Cyan, Violet, Orange }; for (int k = 0; k < 9; k++) if (k != 4) i.Box(12 + k % 3 * 33, 12 + k / 3 * 33, 0, 28, 28, 14, c[k]); i.Glow(59, 59, 6, 26, Red, .9); i.Box(45, 45, 40, 28, 28, 14, Red); var q = P(59, 59, 54.2); var p = new Pen(S(Colors.White), 3.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; i._d.DrawLine(p, P(53, 53, 54.2), P(65, 65, 54.2)); i._d.DrawLine(p, P(65, 53, 54.2), P(53, 65, 54.2)); },
            ["disk"] = i => { i.Base(Cyan); i.Cyl(40, 40, 0, 30, 14, Steel); i.Cyl(40, 40, 14, 30, 18, Red); i.Cyl(40, 40, 32, 30, 14, Amber); i.Cyl(40, 40, 46, 30, 18, Cyan); i.Box(80, 20, 0, 16, 16, 52, Red); i.Box(80, 44, 0, 16, 16, 36, Amber); i.Box(80, 68, 0, 16, 16, 22, Cyan); i.Box(80, 92, 0, 16, 16, 11, Green); i.Box(24, 86, 0, 34, 22, 9, Blue); },
            ["clean"] = i => { i.Base(Green); i.Cyl(50, 50, 0, 27, 50, Dark); foreach (var z in new[] { 10.0, 24, 38 }) { var o = P(50, 50, z); var g = new StreamGeometry(); using (var k = g.Open()) { k.BeginFigure(new Point(o.X - 33, o.Y), false, false); k.ArcTo(new Point(o.X + 33, o.Y), new Size(33, 19), 0, false, SweepDirection.Counterclockwise, true, false); } i._d.DrawGeometry(null, new Pen(S(Al(Green, .65)), 2), g); } i.Cyl(50, 50, 50, 31, 5, Green); i.Cyl(50, 50, 55, 7, 5, White); i.Box(88, 30, 0, 14, 14, 14, Amber); i.Box(92, 62, 0, 10, 10, 10, Red); i.Box(26, 96, 0, 16, 12, 9, Violet); i.Box(60, 94, 0, 11, 11, 11, Cyan); },
            ["changes"] = i => { i.Base(Blue); i.Paper(14, 12, 0, Red); i.Paper(20, 18, 14, Amber); i.Paper(26, 24, 28, Green); i.Cyl(88, 70, 0, 21, 8, Blue); i._d.DrawEllipse(S(White), null, P(88, 70, 8.1), 21, 12); var p = new Pen(S(C("#17305E")), 2.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; i._d.DrawLine(p, P(88, 70, 8.2), P(88, 58, 8.2)); i._d.DrawLine(p, P(88, 70, 8.2), P(97, 70, 8.2)); i.Box(30, 94, 0, 40, 14, 7, Violet); },
            ["logs"] = i => { i.Base(Amber); i.Monitor(12, 24, 0, (x, y, z) => { i.Bars(x + 6, y, z + 5, (12, Green), (20, Cyan), (9, Green), (34, Red), (15, Cyan), (26, Amber), (11, Green)); }, 78, 50); i.Paper(24, 58, 0, Red); var s = P(92, 88, 20); i.Glow(92, 90, 0, 30, Amber, .8); var g = Geometry.Parse("M0,-24 L25,20 L-25,20 Z").Clone(); g.Transform = new TranslateTransform(s.X, s.Y); i._d.DrawGeometry(G(Lt(Amber, .3), Orange), new Pen(S(Lt(Amber, .5)), 4) { LineJoin = PenLineJoin.Round }, g); i._d.DrawRoundedRectangle(S(C("#3B2203")), null, new Rect(s.X - 2.4, s.Y - 9, 4.8, 16), 2, 2); i._d.DrawEllipse(S(C("#3B2203")), null, new Point(s.X, s.Y + 13), 2.8, 2.8); },
            ["groups"] = i => { i.Base(Cyan, 130); Point c = P(64, 62, 5); foreach (var (x, y, k) in new[] { (26.0, 24.0, Green), (104, 28, Violet), (24, 104, Amber), (106, 104, Cyan) }) i.Link(k, c, P(x, y, 5)); i.Pc(6, 16, 0, Green); i.Server(90, 14, 0, Cyan, 3, 28); i.Box(48, 46, 0, 32, 32, 9, Blue); i.Box(53, 51, 9, 22, 22, 13, Amber); i.L(53, 73, 15, 22, 3, S(White)); i.Pc(6, 94, 0, Amber); i.Server(94, 94, 0, Green, 1, 28); },
            ["audit"] = i => { i.Base(Blue); i.Paper(12, 10, 0, Cyan); i.Paper(18, 16, 14, Green); i.Paper(24, 22, 28, Blue); foreach (var (x, k) in new[] { (12.0, Cyan), (46, Blue), (80, Green) }) i.Box(x, 90, 0, 24, 20, 13, k); i.Link(White, P(36, 100, 8), P(46, 100, 8)); i.Link(White, P(70, 100, 8), P(80, 100, 8)); },
            ["sched"] = i => { i.Base(Violet); i.Box(14, 34, 0, 76, 10, 62, White); i.L(14, 44, 48, 76, 14, G(Red, Dk(Red, .3))); for (int r = 0; r < 3; r++) for (int k = 0; k < 6; k++) i.L(20 + k * 11.4, 44, 5 + r * 14, 8, 9, S(r == 1 && k == 3 ? Blue : r == 0 && k == 1 ? Green : C("#B9CAE6"))); i.Cyl(78, 86, 0, 25, 9, Violet); i._d.DrawEllipse(S(White), null, P(78, 86, 9.1), 25, 14.4); var p = new Pen(S(C("#2B1B5E")), 3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; i._d.DrawLine(p, P(78, 86, 9.2), P(78, 72, 9.2)); i._d.DrawLine(p, P(78, 86, 9.2), P(89, 86, 9.2)); },
            ["store"] = i => { i.Base(Cyan, 130); i.Server(16, 18, 0, Cyan, 3, 34); i.Box(66, 20, 0, 28, 28, 22, Blue); i.Box(98, 20, 0, 24, 28, 14, Violet); i.Box(70, 24, 22, 20, 20, 16, Green); i.Box(20, 88, 0, 26, 26, 16, Amber); i.Pc(74, 84, 0, Green); i.Link(White, P(46, 66, 5), P(82, 82, 5)); },
            ["updates"] = i =>
            {
                i.Base(Green); i.Box(12, 30, 0, 50, 50, 34, Blue); i.T(33, 30, 34.1, 8, 50, S(Al(White, .8))); i.L(33, 80, 0, 8, 34, S(Al(White, .55))); i.Box(78, 18, 0, 26, 26, 20, Violet); i.Box(82, 22, 20, 18, 18, 9, Cyan); i.Glow(78, 84, 0, 40, Green, .85);
                void Arrow(double cx, double cy, bool up, Color c) { var o = P(cx, cy, 0); double k = up ? -1 : 1; Point Q(double x, double y) => new Point(o.X + x, o.Y - 26 + k * y); var pts = new[] { Q(-7, -22), Q(7, -22), Q(7, 2), Q(17, 2), Q(0, 24), Q(-17, 2), Q(-7, 2) }; for (int z = 5; z > 0; z--) i.Poly(S(Dk(c, .5)), null, pts.Select(q => new Point(q.X + z, q.Y + z * .5)).ToArray()); i.Poly(G(Lt(c, .35), c), new Pen(S(Al(Colors.White, .6)), 1), pts); }
                Arrow(84, 72, true, Green); Arrow(60, 104, false, Amber);
            },
            ["n-server"] = i => { i.Glow(22, 22, -4, 44, Cyan, .55); i.Server(3, 3, 0, Green, 4, 38); },
            ["n-pc"] = i => { i.Glow(28, 8, -4, 40, Blue, .5); i.Monitor(0, 0, 0, (x, y, z) => i.Bars(x + 6, y, z + 5, (9, Cyan), (17, Blue), (12, Green), (22, Cyan)), 54, 38); },
            ["n-bad"] = i => { i.Glow(28, 8, -4, 40, Red, .55); i.Monitor(0, 0, 0, (x, y, z) => { var p = new Pen(S(Red), 4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; i._d.DrawLine(p, P(x + 16, y, z + 7), P(x + 33, y, z + 26)); i._d.DrawLine(p, P(x + 33, y, z + 7), P(x + 16, y, z + 26)); }, 54, 38); },
            ["n-cloud"] = i => { i.Glow(20, 20, -26, 46, Violet, .5); foreach (var (x, y, r) in new[] { (-22.0, 24.0, 15.0), (24, 24, 14), (-8, 12, 19), (12, 16, 17), (0, 27, 16) }) i._d.DrawEllipse(new RadialGradientBrush(Lt(White, .8), C("#7FA2DC")) { GradientOrigin = new Point(.35, .2), Center = new Point(.45, .4), RadiusX = .75, RadiusY = .75 }, null, new Point(x, y), r, r * .86); },
        };

        static readonly Dictionary<string, ImageSource> Cache = new Dictionary<string, ImageSource>();
        public static ImageSource Image(string name)
        {
            if (Cache.TryGetValue(name, out var img)) return img;
            return Cache[name] = Draw(i => Art[name](i));
        }
        static ImageSource Draw(Action<Iso> a)
        {
            var g = new DrawingGroup(); using (var d = g.Open()) a(new Iso(d));
            var i = new DrawingImage(g); i.Freeze(); return i;
        }

        /// <summary>ถังแก้ว 3 มิติแสดงเปอร์เซ็นต์การใช้งาน</summary>
        public static ImageSource Tank(double pct)
        {
            pct = Math.Max(0, Math.Min(100, pct)); var c = pct >= 90 ? Red : pct >= 75 ? Amber : Cyan;
            return Draw(i =>
            {
                i.Glow(0, 0, -6, 48, c, .6); i.Cyl(0, 0, -8, 34, 7, Dark);
                double h = 62 * pct / 100; if (h > .5) i.Cyl(0, 0, 0, 29, h, c);
                Point lo = P(0, 0, 0), hi = P(0, 0, 64); double rx = 30 * 1.2247, ry = 30 * .7071;
                var glass = new LinearGradientBrush { EndPoint = new Point(1, 0) }; foreach (var (o, al) in new[] { (0.0, .30), (.12, .05), (.24, .26), (.34, .04), (.85, .05), (1, .24) }) glass.GradientStops.Add(new GradientStop(Al(Colors.White, al), o));
                var g = new StreamGeometry(); using (var k = g.Open()) { k.BeginFigure(new Point(hi.X - rx, hi.Y), true, true); k.LineTo(new Point(lo.X - rx, lo.Y), true, false); k.ArcTo(new Point(lo.X + rx, lo.Y), new Size(rx, ry), 0, false, SweepDirection.Counterclockwise, true, false); k.LineTo(new Point(hi.X + rx, hi.Y), true, false); }
                i._d.DrawGeometry(glass, null, g); i._d.DrawEllipse(S(Al(Colors.White, .08)), new Pen(S(Al(Colors.White, .55)), 1.2), hi, rx, ry);
            });
        }
    }
}
