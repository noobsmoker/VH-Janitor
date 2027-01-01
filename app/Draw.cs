// The pictures: drive bars, pie and graphs. They all read the same zones, so the numbers never depend on the look.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Janitor {
class Skin {
    public string id, name, font, shape; public bool old, dark; public double rad; public Dictionary<string, Color> C = new Dictionary<string, Color>(); readonly Dictionary<string, Brush> b = new Dictionary<string, Brush>();
    static readonly string[] keys = "room pan ink sub ln key keyon keyed well cap capi hov u b s c f fz sl gf gs mon grid now ghost edge hot".Split(' ');
    public Skin(string i, string n, string f, string sh, double r, string cols) { id = i; name = n; font = f; shape = sh; rad = r; old = i == "old"; dark = i == "night"; var a = cols.Split(' '); for (int k = 0; k < keys.Length; k++) C[keys[k]] = (Color)ColorConverter.ConvertFromString("#" + a[k]); }
    public Brush this[string k] { get { Brush v; if (!b.TryGetValue(k, out v)) { v = new SolidColorBrush(C[k]); v.Freeze(); b[k] = v; } return v; } }
    public static readonly Skin[] All = {
        new Skin("old", "Old Windows", "Microsoft Sans Serif, Tahoma, Segoe UI", "bevel", 0, "008080 C0C0C0 000000 000000 808080 C0C0C0 D8D8D8 000000 FFFFFF 000080 FFFFFF E4E4F4 000080 B9D7F2 FF8000 00B7EF FFFFFF 008040 8000A0 1FB866 C06BE6 000000 0B4A22 7FE3FF FFFFFF C4C4C4 FFFFFF"),
        new Skin("clear", "Clear", "Segoe UI Variable Text, Segoe UI", "round", 9, "DFE5EC FFFFFF 172033 55617A D5DCE5 FFFFFF EEF3FD 1F56D8 F6F8FB FFFFFF 172033 EEF3FD 2B3D5C A9BFDC F0741E 2F9BE8 E8ECF1 17A05D A04FD0 17A05D A04FD0 FFFFFF E8ECF2 1F56D8 3B4656 D3DAE3 7EA6FF"),
        new Skin("night", "Night console", "Bahnschrift, Segoe UI", "cell", 3, "0B0D0E 1A1D20 EEF1F3 A9B2B9 343B40 24292D 2B3237 FF9A3D 121517 1A1D20 EEF1F3 262C30 53617A 8FB2CF FF9A3D 3FB2EA 2B3136 3FC47C C583EA 3FC47C C583EA 0D0F11 22282D 8FDCF5 EEF1F3 3D454B F4F7FA"),
        new Skin("desk", "Desk instrument", "Aptos, Arial, Segoe UI", "dot", 14, "8D938C E2DED3 24221F 56524A BCB6A7 F1EDE3 D6D1C3 A39C8B ECE8DD E2DED3 24221F D9D4C7 34322E 8FB0C2 EE5A1C 2B8FC4 F7F4EC 2F8F55 8D50B4 2F8F55 8D50B4 D3DAC2 BFC7AC 232B22 232B22 B9B3A4 FFB48F") };
    public static Color Mix(Color a, Color b, double k) { return Color.FromRgb((byte)(a.R + (b.R - a.R) * k), (byte)(a.G + (b.G - a.G) * k), (byte)(a.B + (b.B - a.B) * k)); }
    public static Brush Br(Color c, double a = 1) { var x = new SolidColorBrush(Color.FromArgb((byte)(a * 255), c.R, c.G, c.B)); x.Freeze(); return x; }
    public static Color On(Color c) { return .299 * c.R + .587 * c.G + .114 * c.B > 128 ? Color.FromRgb(0x10, 0x10, 0x10) : Colors.White; }
}
// Shared by every picture: how much is in each zone, what is under the mouse, and what is running.
class Zones {
    public double[] to = new double[5], at = new double[5]; public double total = 1, back, backTo, sweep; public bool on, busy; public string job = "", hover; public Skin K; public event Action Changed = () => { }; public void Tell() { Changed(); }
    public const string Keys = "ubscf"; public bool Ease() { bool m = false; for (int i = 0; i < 5; i++) { double d = to[i] - at[i]; if (Math.Abs(d) > total / 4000) { at[i] += d * .35; m = true; } else at[i] = to[i]; } if (Math.Abs(backTo - back) > .01) { back += (backTo - back) * .35; m = true; } else back = backTo; return m; }
    public static bool Calm { get { return !SystemParameters.ClientAreaAnimation; } }
}
abstract class Pic : FrameworkElement {
    protected readonly Zones Z; public Action<string> Pick = k => { }; protected Pic(Zones z) { Z = z; z.Changed += InvalidateVisual; Unloaded += (o, e) => z.Changed -= InvalidateVisual; Loaded += (o, e) => { z.Changed -= InvalidateVisual; z.Changed += InvalidateVisual; }; MouseMove += (o, e) => Hover(Hit(e.GetPosition(this))); MouseLeave += (o, e) => Hover(null); MouseLeftButtonUp += (o, e) => { var k = Hit(e.GetPosition(this)); if (k != null) Pick(k); }; }
    void Hover(string k) { Cursor = k == "s" || k == "c" ? Cursors.Hand : null; if (k == Z.hover) return; Z.hover = k; Z.Tell(); } protected abstract string Hit(Point p);
    protected FormattedText Txt(string s, double size, Brush b, bool bold = false) { return new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily(Z.K.font), FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal), size, b, null, TextFormattingMode.Display); }
    protected static Pen P1(Brush b, double w) { var p = new Pen(b, w); p.Freeze(); return p; }
}
class Bar : Pic {      // the block bar. The strip is a close-up of the last three zones
    readonly bool strip; readonly Func<string, double, string> label; public Bar(Zones z, bool close, Func<string, double, string> l) : base(z) { strip = close; label = l; Height = close ? 32 : 54; ClipToBounds = true; }
    int From { get { return strip ? 2 : 0; } } double Sum { get { double s = 0; for (int i = From; i < 5; i++) s += Z.at[i]; return Math.Max(1, s); } }
    string At(double x) { double a = 0, s = Sum; for (int i = From; i < 5; i++) { a += Z.at[i] / s * ActualWidth; if (x < a) return Zones.Keys[i].ToString(); } return "f"; } protected override string Hit(Point p) { return At(p.X); }
    protected override void OnRender(DrawingContext d) {
        var K = Z.K; double w = ActualWidth, h = ActualHeight; if (w < 20) return; d.DrawRectangle(K["well"], null, new Rect(0, 0, w, h)); int R = strip ? 2 : 3; double q = h / R; int n = Math.Max(1, (int)(w / (K.shape == "cell" ? q * .62 : q))); double cw = w / n, sum = Sum; var ed = P1(K["edge"], 1); var lit = Skin.Br(Colors.White, .35); var shade = Skin.Br(Colors.Black, .25); var veil = Skin.Br(K.C["well"], .68);
        var end = new double[5]; double x0 = 0; for (int i = From; i < 5; i++) end[i] = x0 += Z.at[i] / sum * w; double used = strip ? 0 : end[0] / w * n * R, head = Z.busy && !Zones.Calm ? Z.sweep % Math.Max(1, used) : -99;
        Action<Rect, Brush, Pen> cell = (r, b, p) => { if (K.shape == "dot") d.DrawEllipse(b, p, new Point(r.X + r.Width / 2, r.Y + r.Height / 2), Math.Min(r.Width, r.Height) / 2 - .5, Math.Min(r.Width, r.Height) / 2 - .5); else if (K.shape == "bevel") d.DrawRectangle(b, p, r); else d.DrawRoundedRectangle(b, p, r, K.shape == "round" ? 3 : 1, K.shape == "round" ? 3 : 1); };
        for (int i = 0; i < n * R; i++) {
            double x = (i + .5) / (n * R) * w; int z = From; while (z < 4 && x >= end[z]) z++; string k = Zones.Keys[z].ToString(); double z0 = z == From ? 0 : end[z - 1]; bool gone = k == "s" && (x - z0) / Math.Max(1, end[z] - z0) < Z.back; var r = new Rect(i / R * cw + .75, i % R * q + .75, Math.Max(1, cw - 1.5), q - 1.5);
            cell(r, K[gone ? "u" : k], k == "f" ? ed : null); if (gone) cell(new Rect(r.X + r.Width * .28, r.Y + r.Height * .28, r.Width * .44, r.Height * .44), K["s"], null); if (K.old && k != "f") { d.DrawRectangle(lit, null, new Rect(r.X, r.Y, r.Width, 1.5)); d.DrawRectangle(lit, null, new Rect(r.X, r.Y, 1.5, r.Height)); d.DrawRectangle(shade, null, new Rect(r.X, r.Bottom - 1.5, r.Width, 1.5)); }
            double b2 = head - i; if (k == "u" && b2 >= 0 && b2 < 14) cell(r, Skin.Br(K.C["hot"], b2 < 1 ? 1 : .75 - b2 * .05), null); if (k == "s" && !gone && Z.job == "shrink" && Z.busy && !Zones.Calm && Math.Sin(Z.sweep / 7 - i * .35) > .8) cell(r, lit, null); if (Z.hover != null && Z.hover != k) d.DrawRectangle(veil, null, new Rect(i / R * cw, i % R * q, cw + .5, q + .5));
        }
        for (int i = From; i < 5; i++) { string k = Zones.Keys[i].ToString(); if (!strip && k != "u") continue; double a = i == From ? 0 : end[i - 1], room = end[i] - a - 16; foreach (var s in new[] { label(k, 0), label(k, 1) }) { if (string.IsNullOrEmpty(s)) continue; var bg = K.C[k == "s" && Z.back > .5 ? "u" : k]; var t = Txt(s, 14, Skin.Br(Skin.On(bg))); if (t.Width + 12 > room) continue; var b = new Rect(a + 7, (h - t.Height - 4) / 2, t.Width + 12, t.Height + 4); d.DrawRoundedRectangle(Skin.Br(bg), null, b, K.old ? 0 : 4, K.old ? 0 : 4); d.DrawText(t, new Point(b.X + 6, b.Y + 2)); break; } }
        d.DrawRectangle(null, P1(K["ln"], K.old ? 2 : 1), new Rect(0, 0, w, h));
    }
}
class Caption : Pic {      // "476 GB drive" and the bracket over the saved part
    public string left = "", right = ""; public Caption(Zones z) : base(z) { Height = 32; } protected override string Hit(Point p) { return null; }
    protected override void OnRender(DrawingContext d) { double w = ActualWidth, T = Math.Max(1, Z.total), a = (Z.at[0] + Z.at[1]) / T * w, e = a + (Z.at[2] + Z.at[3]) / T * w; var l = Txt(left, 14, Z.K["ink"]); var t = Txt(right, 14, Z.K["ink"], true); double x = Math.Max(0, Math.Min(e, w) - t.Width); if (e - a > 1 && right != "") { d.DrawText(t, new Point(x, 2)); var p = P1(Z.K["ink"], 2); double b = Math.Max(a + 5, e) - 1; d.DrawLine(p, new Point(a + 1, 31), new Point(a + 1, 24)); d.DrawLine(p, new Point(a, 24), new Point(b + 1, 24)); d.DrawLine(p, new Point(b, 24), new Point(b, 31)); } if (e - a <= 1 || right == "" || x > l.Width + 14) d.DrawText(l, new Point(0, 2)); }
}
class Link : Pic { public Link(Zones z) : base(z) { Height = 9; } protected override string Hit(Point p) { return null; } protected override void OnRender(DrawingContext d) { double w = ActualWidth, a = (Z.at[0] + Z.at[1]) / Math.Max(1, Z.total) * w; var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(new Point(a, 0), true, true); c.LineTo(new Point(w, 0), true, false); c.LineTo(new Point(w, 9), true, false); c.LineTo(new Point(0, 9), true, false); } d.DrawGeometry(Z.K[Z.K.old ? "keyon" : "well"], P1(Z.K["ln"], 1), g); } }
class Mark : Pic {      // VH in small lights. They run while the app works
    static readonly string[] L = { "10001010001", "10001010001", "10001011111", "01010010001", "01010010001", "00100010001" }; public Mark(Zones z) : base(z) { Width = 46; Height = 26; } protected override string Hit(Point p) { return null; }
    protected override void OnRender(DrawingContext d) { double q = ActualWidth / 11; bool run = Z.busy && !Zones.Calm; for (int y = 0; y < 6; y++) for (int x = 0; x < 11; x++) { bool lit = L[y][x] == '1'; double far = Math.Abs(Z.sweep / 4 % 30 - x - y); d.DrawRectangle(!lit ? Skin.Br(Z.K.C["ln"], .45) : !Z.on ? Z.K["sub"] : run && far < 2 ? Z.K["ink"] : Z.K[x < 5 ? "s" : "now"], null, new Rect(x * q + .5, y * q + .5, q - 1, q - 1)); } }
}
class Pie : Pic {      // the slice under the mouse lifts out
    readonly double[] lift = new double[5]; public Pie(Zones z) : base(z) { } protected override Size MeasureOverride(Size s) { double w = Math.Min(270, double.IsInfinity(s.Width) ? 270 : s.Width); return new Size(w, w * 170 / 240); }
    public bool Ease() { bool m = false; for (int i = 0; i < 5; i++) { double t = Z.hover == Zones.Keys[i].ToString() ? 1 : 0; if (Zones.Calm) lift[i] = t; if (Math.Abs(t - lift[i]) > .02) { lift[i] += (t - lift[i]) * .4; m = true; } else lift[i] = t; } return m; }
    protected override string Hit(Point p) { double q = 240 / ActualWidth, x = p.X * q - 120, y = (p.Y * q - 74) / .52; if (Math.Sqrt(x * x + y * y) > 104) return null; double f = (Math.Atan2(y, x) / (2 * Math.PI) + 1.25) % 1, a = 0; for (int i = 0; i < 5; i++) { a += Z.at[i] / Math.Max(1, Z.total); if (f < a) return Zones.Keys[i].ToString(); } return "f"; }
    static Geometry Slice(double cx, double cy, double a, double b) { const double R = 100, V = 52; if (b - a > 2 * Math.PI - .002) return new EllipseGeometry(new Point(cx, cy), R, V); var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(new Point(cx, cy), true, true); c.LineTo(new Point(cx + R * Math.Cos(a), cy + V * Math.Sin(a)), true, false); c.ArcTo(new Point(cx + R * Math.Cos(b), cy + V * Math.Sin(b)), new Size(R, V), 0, b - a > Math.PI, SweepDirection.Clockwise, true, false); } g.Freeze(); return g; }
    protected override void OnRender(DrawingContext d) {
        var K = Z.K; d.PushTransform(new ScaleTransform(ActualWidth / 240, ActualWidth / 240)); d.DrawEllipse(Skin.Br(Colors.Black, .15), null, new Point(123, 101), 100, 52); var l = new List<double[]>(); double f = 0; for (int i = 0; i < 5; i++) { double v = Z.at[i] / Math.Max(1, Z.total); if (v > .0002) l.Add(new[] { i, -Math.PI / 2 + f * 2 * Math.PI, -Math.PI / 2 + (f + v) * 2 * Math.PI }); f += v; } l = l.OrderBy(e => Math.Sin((e[1] + e[2]) / 2)).ToList();
        Func<double[], Color> col = e => { var c = K.C[Zones.Keys[(int)e[0]].ToString()]; return e[0] == 2 ? Skin.Mix(c, K.C["u"], Z.back) : c; }; Func<double[], Point> pos = e => { double m = (e[1] + e[2]) / 2, k = lift[(int)e[0]]; return new Point(120 + Math.Cos(m) * 11 * k, 74 + Math.Sin(m) * 7 * k - 7 * k); };
        for (int y = 20; y > 0; y -= 1) foreach (var e in l) { var p = pos(e); d.DrawGeometry(Skin.Br(Skin.Mix(col(e), Colors.Black, y > 18 ? .65 : .42)), null, Slice(p.X, p.Y + y, e[1], e[2])); }
        var pen = P1(K.old ? Brushes.Black : K["pan"], K.old ? .8 : 1.2); var g = new LinearGradientBrush(Color.FromArgb(0x4d, 255, 255, 255), Color.FromArgb(0x1f, 0, 0, 0), 60); g.Freeze(); foreach (var e in l) { var p = pos(e); var s = Slice(p.X, p.Y, e[1], e[2]); d.DrawGeometry(Skin.Br(col(e)), pen, s); d.DrawGeometry(g, null, s); } d.Pop();
    }
}
class Use { public double now, base_, f, l; }
class Graph : FrameworkElement {      // last minute: in use now, plus what freezing and slowing are estimated to save
    public readonly List<Use> H = new List<Use>(); public Skin K; public string focus = ""; public Graph() { Height = 54; ClipToBounds = true; } public void Add(Use u) { H.Add(u); if (H.Count > 60) H.RemoveAt(0); InvalidateVisual(); }
    protected override void OnRender(DrawingContext d) {
        double w = ActualWidth, h = ActualHeight; d.DrawRectangle(K["mon"], null, new Rect(0, 0, w, h)); var gp = new Pen(K["grid"], 1); for (double y = h / 4; y < h; y += h / 4) d.DrawLine(gp, new Point(0, (int)y + .5), new Point(w, (int)y + .5)); for (double x = w % 20; x < w; x += 20) d.DrawLine(gp, new Point((int)x + .5, 0), new Point((int)x + .5, h));
        if (H.Count > 1) { double top = Math.Max(40, Math.Ceiling(H.Max(u => Math.Max(u.now, u.base_)) / 20) * 20 + 5); int o = 60 - H.Count; Func<int, double> X = i => (i + o) / 59.0 * w; Func<double, double> Y = v => h - 1 - v / top * (h - 3); Func<Use, double> n = u => u.now, t = u => Math.Max(u.now, u.base_), m = u => u.f + u.l > 0 ? u.now + (t(u) - u.now) * u.f / (u.f + u.l) : u.now;
            Action<Func<Use, double>, Func<Use, double>, string, double> band = (lo, hi, c, a) => { var g = new StreamGeometry(); using (var k = g.Open()) { k.BeginFigure(new Point(X(0), Y(lo(H[0]))), true, true); for (int i = 1; i < H.Count; i++) k.LineTo(new Point(X(i), Y(lo(H[i]))), false, false); for (int i = H.Count - 1; i >= 0; i--) k.LineTo(new Point(X(i), Y(hi(H[i]))), false, false); } d.DrawGeometry(Skin.Br(K.C[c], a), null, g); }; Action<Func<Use, double>, Pen> line = (f, p) => { var g = new StreamGeometry(); using (var k = g.Open()) { k.BeginFigure(new Point(X(0), Y(f(H[0]))), false, false); for (int i = 1; i < H.Count; i++) k.LineTo(new Point(X(i), Y(f(H[i]))), true, false); } d.DrawGeometry(null, p, g); };
            band(u => 0, n, "now", .2); band(n, m, "gf", focus == "sw" ? .25 : .88); band(m, t, "gs", focus == "fz" ? .25 : .88); if (H.Any(u => t(u) - u.now > .3)) line(t, new Pen(K["ghost"], 1.2) { DashStyle = new DashStyle(new double[] { 4, 3 }, 0) }); line(n, new Pen(K["now"], 2)); }
        d.DrawRectangle(null, new Pen(K["ln"], K.old ? 2 : 1), new Rect(0, 0, w, h));
    }
}
class Prog : FrameworkElement { public Skin K; public double v; public string k = ""; public Prog() { Height = 12; } public void Set(double x, string j) { if (Math.Abs(x - v) < .001 && j == k) return; v = x; k = j; InvalidateVisual(); }
    protected override void OnRender(DrawingContext d) { double w = ActualWidth, h = ActualHeight; d.DrawRoundedRectangle(K["well"], new Pen(K["ln"], K.old ? 2 : 1), new Rect(0, 0, w, h), K.old ? 0 : 3, K.old ? 0 : 3); var b = K[K.old ? "u" : k == "clean" ? "c" : k == "shrink" ? "s" : "now"]; double e = (w - 4) * Math.Max(0, Math.Min(1, v)); if (K.old) for (double x = 0; x < e; x += 12) d.DrawRectangle(b, null, new Rect(2 + x, 2, Math.Min(10, e - x), h - 4)); else if (e > 1) d.DrawRoundedRectangle(b, null, new Rect(2, 2, e, h - 4), 2, 2); } }
}
