// Learns when a person uses each app, and earns its way to resting unfamiliar ones. Everything stays on this computer; there is no network code.
// It only suggests. Dormant.cs applies every safety rule afterwards, and those always win.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Janitor {
// ---- a tiny model, trained in advance by tools/train_sorter.py, that judges from its name and maker whether an app only matters while someone is using it ----
class Sorter {
    class Kept { public double b; public double[] w; } readonly Kept k; const int H = 8192;
    public Sorter(string json) { try { k = Json.In<Kept>(json); if (k.w == null || k.w.Length != H) k = null; } catch (Exception) { k = null; } }
    static int Fnv(string s) { uint h = 2166136261; foreach (char c in s) h = unchecked((h ^ c) * 16777619); return (int)(h % H); }
    static IEnumerable<string> Words(string s) { var b = new System.Text.StringBuilder(); foreach (char c in s.ToLowerInvariant() + " ") if (c >= 'a' && c <= 'z' || c >= '0' && c <= '9') b.Append(c); else if (b.Length > 0) { yield return b.ToString(); b.Clear(); } }
    public double Safe(string name, string maker, string file) {      // 0 to 1. Unknown means careful
        if (k == null) return 0; file = file.ToLowerInvariant(); if (file.EndsWith(".exe")) file = file.Substring(0, file.Length - 4); var on = new HashSet<int>();
        foreach (var part in new[] { new[] { "n", name ?? "" }, new[] { "m", maker ?? "" }, new[] { "f", file } }) foreach (string w in Words(part[1])) { on.Add(Fnv(part[0] + "=" + w)); if (part[0] == "m") continue; string t = "<" + w + ">"; for (int i = 0; i + 4 <= t.Length; i++) on.Add(Fnv(part[0] + "~" + t.Substring(i, 4))); }
        return on.Count == 0 ? 0 : 1 / (1 + Math.Exp(-(k.b + on.Sum(i => k.w[i]) / Math.Sqrt(on.Count))));
    }
}

// ---- two small learners. Each sees ten facts about an app at the start of an hour, 0 to 255, and whether it was then used ----
class Tree {
    class Node { public int f = -1, at; public Node no, yes; public double p; } Node top; const int Leaf = 30;
    public void Grow(List<byte[]> l) { top = l.Count < 200 ? null : Split(l, 0); }
    static double Cost(double y, double n) { return n == 0 ? 0 : y * (n - y) / n; }
    static Node Split(List<byte[]> l, int deep) {
        int k = Learn.Facts, n = l.Count, y = l.Count(e => e[k] == 1); var node = new Node { p = (y + 1.0) / (n + 4) }; if (deep == 5 || n < 2 * Leaf || y == 0 || y == n) return node; double best = Cost(y, n) - .5;
        for (int f = 0; f < k; f++) { var c = new int[256]; var u = new int[256]; foreach (var e in l) { c[e[f]]++; u[e[f]] += e[k]; } int a = 0, b = 0; for (int t = 0; t < 255; t++) { a += c[t]; b += u[t]; if (c[t] == 0 || a < Leaf || n - a < Leaf) continue; double s = Cost(b, a) + Cost(y - b, n - a); if (s < best) { best = s; node.f = f; node.at = t; } } }
        if (node.f >= 0) { node.no = Split(l.Where(e => e[node.f] <= node.at).ToList(), deep + 1); node.yes = Split(l.Where(e => e[node.f] > node.at).ToList(), deep + 1); } return node;
    }
    public double Ask(byte[] x) { var n = top; if (n == null) return .1; while (n.f >= 0) n = x[n.f] > n.at ? n.yes : n.no; return n.p; }
}
class Net {      // 10 inputs, 8 hidden, 1 output: 97 numbers
    const int H = 8; public double[] w; static readonly int I = Learn.Facts, N = (I + 1) * H + H + 1; readonly double[] h = new double[H];
    public Net(double[] from) { w = from != null && from.Length == N && from.All(v => Math.Abs(v) < 1e6) ? from : null; if (w == null) { var r = new Random(1); w = Enumerable.Range(0, N).Select(i => r.NextDouble() - .5).ToArray(); w[N - 1] = -2; } }
    public double Ask(byte[] x) { double o = w[N - 1]; for (int j = 0; j < H; j++) { double s = w[j * (I + 1) + I]; for (int i = 0; i < I; i++) s += w[j * (I + 1) + i] * (x[i] / 127.5 - 1); h[j] = Math.Tanh(s); o += h[j] * w[(I + 1) * H + j]; } return 1 / (1 + Math.Exp(-o)); }
    public void Teach(byte[] x, double rate) { double g = Ask(x) - x[I]; for (int j = 0; j < H; j++) { double d = g * w[(I + 1) * H + j] * (1 - h[j] * h[j]); w[(I + 1) * H + j] -= rate * g * h[j]; for (int i = 0; i < I; i++) w[j * (I + 1) + i] -= rate * d * (x[i] / 127.5 - 1); w[j * (I + 1) + I] -= rate * d; } w[N - 1] -= rate * g; }
}

class Habit { public string name = "", no; public bool tray; public long first, seen, day, gday; public int days, bad, step = 2, good, gdays, back; public long[] past = new long[3]; public double[] week = new double[168], hod = new double[48]; }      // no: why it must not be rested without asking. step: 2 slow, 3 short freezes, 4 normal. tray: it has never shown a window
class Tally { public int hit, miss, alarm, quiet; public double loss; }
class Learned { public Dictionary<string, Habit> apps = new Dictionary<string, Habit>(); public double[] week = new double[168], hod = new double[48], net; public long hour, first; public int hours, grown; public double weight; public double[] rule = { 1, 20, 1, 3 }; public List<string> used = new List<string>(); public string rows = ""; public Tally[] score; }
class Learn {
    public const int Facts = 10, Days = 7, Enough = 5, Keep = 3000; public static readonly string[] Who = { "the hour before", "habit counts", "decision tree", "neural network" };
    class Guess { public byte[] x; public double[] p; } readonly string file; readonly object gate = new object(); readonly Sorter sorter; Learned L; DateTime saved; Tree tree; Net net; List<byte[]> rows; Dictionary<string, Guess> guess; HashSet<string> told;
    // Names that suggest someone depends on it even when it looks idle. A wrong match only means the person is asked.
    static readonly string[] Careful = "secur|virus|malware|firewall|vpn|backup|back up|sync|password|encrypt|wallet|remote|monitor|medic|health|glucose|insulin|patient|accessib|magnif|screen reader|speech|voice|dictat|alarm|clock|timer|remind|calendar|call|phone|meeting|chat|messag|mail|update|install|driver|server|service|agent|temperature|camera|record|stream|print|trading|avast|avg |mcafee|norton|symantec|gen digital|eset|kaspersky|bitdefender|sophos|trend micro|crowdstrike|sentinel|webroot|f-secure".Split('|');
    // More names that matter when a program has no window to show what it does.
    static readonly string[] Quiet = "audio|sound|music|voice|mouse|keyboard|touch|stylus|tablet|display|graphics|bluetooth|hotkey|macro|overlay|fan|battery|power|network|wifi|proxy|cloud|drive|share|host|database|watch|guard|protect|home|lock".Split('|');
    public Learn(string f, Sorter s) { file = f; sorter = s; Load(file == null ? null : Json.Load<Learned>(file)); }
    static bool Whole(double[] a, int n) { return a != null && a.Length == n && a.All(v => v >= 0 && v < 1e9); }
    void Load(Learned l) {      // a damaged file means starting again, which is the careful direction
        if (l == null || l.apps == null || !Whole(l.week, 168) || !Whole(l.hod, 48) || !Whole(l.rule, 4) || l.used == null) l = new Learned(); if (l.score == null || l.score.Length != Who.Length || l.score.Any(s => s == null || !(s.loss >= 0))) { l.score = Who.Select(w => new Tally()).ToArray(); l.weight = 0; }
        l.apps = l.apps.Where(x => x.Value != null && Whole(x.Value.week, 168) && Whole(x.Value.hod, 48) && x.Value.past != null && x.Value.past.Length == 3).GroupBy(x => x.Key, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Value, StringComparer.OrdinalIgnoreCase);
        L = l; net = new Net(l.net); rows = new List<byte[]>(); guess = new Dictionary<string, Guess>(StringComparer.OrdinalIgnoreCase); told = new HashSet<string>(StringComparer.OrdinalIgnoreCase); try { var b = Convert.FromBase64String(l.rows ?? ""); for (int i = 0; i + Facts < b.Length; i += Facts + 1) { var x = new byte[Facts + 1]; Array.Copy(b, i, x, 0, x.Length); if (x[Facts] < 2) rows.Add(x); } } catch (FormatException) { } tree = new Tree(); tree.Grow(rows);
    }
    public void Save(DateTime now, double every) { lock (gate) { if (file == null || (now - saved).TotalSeconds < every && now >= saved) return; saved = now; L.net = net.w; L.rows = Convert.ToBase64String(rows.SelectMany(r => r).ToArray()); try { Json.Save(file, L); } catch (Exception) { } } }
    public void Forget() { lock (gate) { Load(null); saved = DateTime.MinValue; } }

    // ---- when each app is used ----
    static int Wk(long t) { var d = new DateTime(t); return (int)d.DayOfWeek * 24 + d.Hour; } static bool Rest(DateTime d) { return d.DayOfWeek == DayOfWeek.Saturday || d.DayOfWeek == DayOfWeek.Sunday; } static int Hd(long t) { var d = new DateTime(t); return (Rest(d) ? 24 : 0) + d.Hour; }
    double Chance(Habit h, long t) { int i = Wk(t), j = Hd(t); return (2 * h.week[i] + h.hod[j]) / (2 * L.week[i] + L.hod[j] + 1); }      // from the same hour of the week, and the same time on similar days
    static bool Bit(long[] p, int ago) { return ago >= 0 && ago < 192 && (p[ago / 64] >> ago % 64 & 1) == 1; }      // bit 0 is the hour just gone
    static void Shift(long[] p, long by, bool used) { if (by >= 192) { p[0] = p[1] = p[2] = 0; return; } for (; by > 0; by--) { p[2] = p[2] << 1 | (p[1] >> 63 & 1); p[1] = p[1] << 1 | (p[0] >> 63 & 1); p[0] = p[0] << 1 | (used ? 1 : 0); used = false; } }
    byte[] Facts_(Habit h, long t) {
        var d = new DateTime(t); int n = 0, since = 192; for (int i = 191; i >= 0; i--) if (Bit(h.past, i)) { n++; since = i; } double a = d.Hour * Math.PI / 12; Func<int, bool> near = i => Bit(h.past, i - 1) || Bit(h.past, i) || Bit(h.past, i + 1);
        return new[] { Chance(h, t), Bit(h.past, 0) ? 1 : 0, Bit(h.past, 1) || Bit(h.past, 2) ? 1 : 0, near(23) ? 1 : 0, near(167) ? 1 : 0, Math.Min(1, n / 60.0), Rest(d) ? 1 : 0, (1 + Math.Sin(a)) / 2, (1 + Math.Cos(a)) / 2, Math.Min(1, Math.Log(1 + since, 2) / 7.6), 0 }.Select(v => (byte)Math.Round(Math.Max(0, Math.Min(1, v)) * 255)).ToArray();
    }
    public void Tick(DateTime now) {      // at each new hour: mark the last guesses against what happened, learn from it, then guess again
        lock (gate) {
            long cur = now.Date.AddHours(now.Hour).Ticks; if (cur == L.hour) return; if (L.first == 0 || cur < L.hour) L.first = cur;
            if (L.hour != 0 && cur > L.hour) {
                var used = new HashSet<string>(L.used, StringComparer.OrdinalIgnoreCase); int i = Wk(L.hour), j = Hd(L.hour); long gone = (cur - L.hour) / TimeSpan.TicksPerHour;
                foreach (var g in guess) { bool u = used.Contains(g.Key); var x = g.Value.x; x[Facts] = (byte)(u ? 1 : 0); if (g.Value.p != null) { L.weight = L.weight * .9995 + 1; for (int k = 0; k < Who.Length; k++) Mark(L.score[k], g.Value.p[k], u); } int b = x[1] > 0 ? 0 : 2; L.rule[b + 1]++; if (u) L.rule[b]++; net.Teach(x, .03); rows.Add(x); }
                if (rows.Count > Keep) rows.RemoveRange(0, rows.Count - Keep); if (++L.hours - L.grown >= 24) { L.grown = L.hours; tree.Grow(rows); foreach (var x in rows) net.Teach(x, .01); }
                L.week[i] = L.week[i] * .85 + 1; L.hod[j] = L.hod[j] * .93 + 1; foreach (var a in L.apps) { double u = used.Contains(a.Key) ? 1 : 0; a.Value.week[i] = a.Value.week[i] * .85 + u; a.Value.hod[j] = a.Value.hod[j] * .93 + u; Shift(a.Value.past, gone, u > 0); }
            }
            L.used = new List<string>(); L.hour = cur; guess.Clear(); told.Clear(); foreach (var k in L.apps.Where(a => cur - a.Value.seen > 120 * TimeSpan.TicksPerDay).Select(a => a.Key).ToList()) L.apps.Remove(k);
            bool ready = cur - L.first >= Days * TimeSpan.TicksPerDay; foreach (var a in L.apps.Where(a => !a.Value.tray && cur - a.Value.seen < 14 * TimeSpan.TicksPerDay).OrderByDescending(a => a.Value.seen).Take(40)) { var x = Facts_(a.Value, cur); int b = x[1] > 0 ? 0 : 2; guess[a.Key] = new Guess { x = x, p = ready ? new[] { L.rule[b] / L.rule[b + 1], Chance(a.Value, cur), tree.Ask(x), net.Ask(x) } : null }; }
        }
    }
    static void Mark(Tally t, double p, bool was) { bool said = p >= .4; if (said && was) t.hit++; else if (was) t.miss++; else if (said) t.alarm++; else t.quiet++; p = Math.Max(.01, Math.Min(.99, p)); t.loss = t.loss * .9995 - Math.Log(was ? p : 1 - p); }
    // The best guesser so far, or 0 when nothing clearly beats "it was used in the hour before". Only a clear winner changes anything.
    int Best() { var s = L.score; if (L.weight < 500 || s[0].hit + s[0].miss < 30) return 0; int b = 0; for (int i = 1; i < s.Length; i++) if (s[i].loss < s[b].loss) b = i; return s[b].loss < .95 * s[0].loss ? b : 0; }
    double Now_(string p) { Guess g; int b = Best(); return b > 0 && guess.TryGetValue(p, out g) && g.p != null ? g.p[b] : -1; }
    public double Patience(string p) { lock (gate) { double c = Now_(p); return c < 0 ? 1 : c >= .5 ? 2 : c <= .03 ? .5 : 1; } }      // how long to wait before freezing, compared with the setting
    // How long to wait before slowing, compared with the setting. Hours it was in front during the last 8 days: two or fewer is rare, twenty or more is most of the day.
    public double Pace(string p, DateTime now) { lock (gate) { Habit h; if (!L.apps.TryGetValue(p, out h) || now.Ticks - h.first < Days * TimeSpan.TicksPerDay) return 1; int n = 0; for (int i = 0; i < 192; i++) if (Bit(h.past, i)) n++; return n >= 20 ? 5 : n <= 2 && !L.used.Contains(p, StringComparer.OrdinalIgnoreCase) ? .25 : 1; } }
    public bool Due(string p) { lock (gate) return Now_(p) >= .6 && told.Add(p); }      // about to be used, said once an hour

    // ---- earning trust ----
    Habit Get(string p, DateTime now) { Habit h; if (!L.apps.TryGetValue(p, out h)) { if (L.apps.Count >= 300) L.apps.Remove(L.apps.OrderBy(a => a.Value.seen).First().Key); L.apps[p] = h = new Habit { first = now.Ticks }; } return h; }
    public void Open(string p, string name, DateTime now, bool tray = false) { lock (gate) { bool met = L.apps.ContainsKey(p); var h = Get(p, now); h.tray = tray && (h.tray || !met); h.name = name; h.seen = now.Ticks; if (h.first > now.Ticks) { h.first = now.Ticks; h.days = 0; } if (h.day != now.Date.Ticks) { h.day = now.Date.Ticks; h.days++; } } }
    public void Use(string p, DateTime now) { lock (gate) { Get(p, now).seen = now.Ticks; if (!L.used.Contains(p, StringComparer.OrdinalIgnoreCase)) L.used.Add(p); } }
    public void Never(string p, string why) { lock (gate) { Habit h; if (L.apps.TryGetValue(p, out h) && h.no == null) h.no = why; } }
    public void Against(string p, DateTime now) { lock (gate) { var h = Get(p, now); h.bad++; h.first = now.Ticks; h.days = h.good = h.gdays = 0; h.day = 0; h.step = 2; } }      // the person undid it, so start watching again
    public bool Clean(string p, DateTime now) { lock (gate) { var h = Get(p, now); h.good++; if (h.gday != now.Date.Ticks) { h.gday = now.Date.Ticks; h.gdays++; } if (h.good < 5 || h.gdays < 3 || h.step >= 4) return false; h.step++; h.good = h.gdays = 0; return true; } }      // rested without trouble. Five times over three days earns the next step
    public void Trouble(string p, DateTime now) { lock (gate) { var h = Get(p, now); h.back++; h.good = h.gdays = 0; h.step = Math.Max(2, h.step - 1); } }      // needed straight after it was frozen
    double Safe(string p, Habit h, string maker) { return sorter == null ? 0 : sorter.Safe(h.name, maker, Path.GetFileName(p)); }
    // 1 watch, 2 slow, 3 short freezes, 4 freeze. Why says what holds it back.
    public int Level(string p, string maker, DateTime now) { lock (gate) { if (Why(p, maker, now) != null) return 1; var h = L.apps[p]; return h.tray || Updater(h.name, p) || h.back > 2 || Safe(p, h, maker) < .8 ? 2 : Math.Max(2, Math.Min(4, h.step)); } }
    // Updaters can run slowly without harm, but are never frozen.
    public static bool Updater(string name, string p) { return (name + "|" + Path.GetFileName(p)).IndexOf("updat", StringComparison.OrdinalIgnoreCase) >= 0; }
    public string Why(string p, string maker, DateTime now) {
        lock (gate) {
            Habit h; if (!L.apps.TryGetValue(p, out h)) return "not seen before"; if (h.no != null) return h.no; if (h.bad > 1) return "you turned it back up twice";
            string all = (h.name + "|" + maker + "|" + Path.GetFileName(p)).ToLowerInvariant(), low = p.ToLowerInvariant(); bool up = Updater(h.name, p); if (Careful.Any(w => all.Contains(w) && !(up && w == "update")) || h.tray && Quiet.Any(all.Contains)) return "its name suggests something you may rely on"; if (string.IsNullOrWhiteSpace(maker)) return "it doesn\u2019t say who made it"; if (low.Contains("\\temp\\") || low.Contains("\\downloads\\")) return "it isn\u2019t in a normal program folder"; if (!up && Safe(p, h, maker) < .5) return "not sure what it does";
            int left = Math.Max(Enough - h.days, (int)Math.Ceiling(Days - (now.Ticks - h.first) / (double)TimeSpan.TicksPerDay)); return left > 0 ? "watching it for " + left + (left == 1 ? " more day" : " more days") : null;
        }
    }
    public string Summary() {
        lock (gate) {
            if (L.apps.Count == 0) return "Nothing learned yet."; int d = L.first == 0 ? 0 : (int)Math.Max(0, (L.hour - L.first) / TimeSpan.TicksPerDay); string s = "Watched " + L.apps.Count + (L.apps.Count == 1 ? " app" : " apps") + " over " + d + (d == 1 ? " day." : " days."); int b = Best(), uses = L.score[0].hit + L.score[0].miss; if (uses < 30) return s + " It starts guessing when you\u2019ll use them after a week.";
            return s + (b == 0 ? " No method beats the simple rule yet, so it isn\u2019t changing when apps rest." : " Best method: " + Who[b] + ". It foresaw " + L.score[b].hit + " of " + uses + " uses, with " + L.score[b].alarm + " false alarms.");
        }
    }
    // For tests: plays back made-up hours, each line a time and the apps used in that hour, and says how every method did.
    public static string Replay(string from) { var l = new Learn(null, null); foreach (var s in File.ReadAllLines(from)) { var a = s.Split('\t'); var t = new DateTime(long.Parse(a[0])); l.Tick(t); foreach (var p in a.Skip(1).Where(x => x != "")) { l.Open(p, p, t); l.Use(p, t); } } return Json.Out(new Dictionary<string, object> { { "score", l.L.score }, { "best", l.Best() } }); }
}
}
