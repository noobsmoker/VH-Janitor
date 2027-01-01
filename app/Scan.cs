// The scan: works out what is filling a computer and what could be saved.
// READ ONLY. This file opens files for reading only and has no code that writes, moves, deletes or uses a network.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Janitor {
static class Win {
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct Found { public uint attr; public uint cLo, cHi, aLo, aHi, mLo, mHi; public uint sizeHi, sizeLo, tag, r1; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string alt; }
    [StructLayout(LayoutKind.Sequential)]
    public struct Info { public uint attr, cLo, cHi, aLo, aHi, mLo, mHi, vol, sizeHi, sizeLo, links, idHi, idLo; }
    [StructLayout(LayoutKind.Sequential, Pack = 8)] public struct Bin { public int size; public long bytes, items; }
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern IntPtr FindFirstFileExW(string p, int level, out Found f, int op, IntPtr z, int flags);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool FindNextFileW(IntPtr h, out Found f);
    [DllImport("kernel32")] public static extern bool FindClose(IntPtr h);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern SafeFileHandle CreateFileW(string p, uint access, uint share, IntPtr sec, uint how, uint flags, IntPtr t);
    [DllImport("kernel32", SetLastError = true)] public static extern bool GetFileInformationByHandle(SafeFileHandle h, out Info i);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern uint GetCompressedFileSizeW(string p, out uint hi);
    [DllImport("ntdll")] public static extern int RtlGetCompressionWorkSpaceSize(ushort fmt, out uint a, out uint b);
    [DllImport("ntdll")] public static extern int RtlCompressBuffer(ushort fmt, IntPtr src, uint n, byte[] dst, uint cap, uint chunk, out uint got, byte[] work);
    [DllImport("wofutil", CharSet = CharSet.Unicode)] public static extern int WofIsExternalFile(string p, out bool ext, out uint provider, IntPtr info, IntPtr len); [DllImport("wofutil", CharSet = CharSet.Unicode)] public static extern int WofIsExternalFile(string p, out bool ext, out uint provider, uint[] info, ref uint len);
    [DllImport("shell32", CharSet = CharSet.Unicode)] public static extern int SHQueryRecycleBinW(string root, ref Bin b);
    [DllImport("kernel32", SetLastError = true)] public static extern bool GetFileInformationByHandleEx(SafeFileHandle h, int what, IntPtr buf, int n);
    // GENERIC_READ only. Sharing everything means no other program is ever kept from its file.
    public static SafeFileHandle Read(string p) { return Quiet(p, 7, 0x08000000); }
    // Opens a file to read without leaving a "last opened" time behind, so our own checks never make a forgotten file look used. Without the right to do that, it is simply read.
    public static SafeFileHandle Quiet(string p, uint share, uint flags) { var h = CreateFileW(p, 0x80000100, share, IntPtr.Zero, 3, flags, IntPtr.Zero); if (h.IsInvalid) return CreateFileW(p, 0x80000000, share, IntPtr.Zero, 3, flags, IntPtr.Zero); long same = 0, none = -1; N.SetFileTime(h, ref same, ref none, ref same); return h; }
}

public class Sample { public string path; public long size; public double key; }
public class Kind {          // files of one type
    public string ext; public long[] bytes = new long[2], count = new long[2]; public List<Sample>[] pick = { new List<Sample>(), new List<Sample>() };
    public double share, low, high; public long save, later;      // results
    public List<double> got = new List<double>();
}
public class Tip { public string name, advice; public long bytes, files; }
public class Copies { public long size; public List<string> paths = new List<string>(); }
public class Drive { public string name; public long size, free; }
public class Folder { public string path; public long bytes; }

public class Report {
    public List<Drive> drives = new List<Drive>();
    public long files, bytes, folders, noAccess, cloudFiles, cloudBytes, eligible, eligibleLater, week, month;
    public Dictionary<string, long> areas = new Dictionary<string, long>();
    public List<Kind> kinds = new List<Kind>(); public List<Tip> tips = new List<Tip>(); public List<Copies> copies = new List<Copies>();
    public List<Folder> big = new List<Folder>(), grew = new List<Folder>();
    public long save, saveLow, saveHigh, later, copyBytes; public int sampled, days; public bool stopped; public double seconds;
}

public class Scanner {
    const int KEEP = 40; const long MB = 1 << 20;
    public volatile bool Stop; public volatile string Step = ""; public volatile string Detail = ""; public double Part; public int Days = 30; public long MinCopy = MB;
    public Action<string, long, string, bool> Want; const int Long = 180;      // told about each file that could be shrunk now, and whether it hasn't been opened or changed for about six months
    public string[] Leave = new string[0];      // folders the person wants left alone
    public string[] Roots;       // null means every fixed drive; tests give their own folders
    readonly object gate = new object(); readonly Random rnd = new Random();
    readonly Dictionary<string, Kind> kinds = new Dictionary<string, Kind>(); readonly Dictionary<string, Tip> tips = new Dictionary<string, Tip>();
    readonly Dictionary<string, long> folder = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase), fresh = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
    readonly List<Sample> mine = new List<Sample>(); readonly Report R = new Report(); long now;

    static readonly string windir = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\'), home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).TrimEnd('\\'), temp = Path.GetTempPath().TrimEnd('\\');
    // Never offered for shrinking: live databases, mailboxes, virtual disks, drivers and Windows' own memory files.
    static readonly HashSet<string> never = new HashSet<string>(".vhd .vhdx .avhdx .vmdk .vdi .qcow2 .hdd .pst .ost .mdf .ndf .ldf .edb .db .db3 .sqlite .sqlite3 .sqlite-wal .sqlite-shm .db-wal .db-shm .wal .ldb .sdf .accdb .mdb .sys .etl .evtx".Split(' '));
    static readonly HashSet<string> whole = new HashSet<string>("hiberfil.sys pagefile.sys swapfile.sys ntuser.dat usrclass.dat".Split(' '));
    public static bool Under(string p, string root) { return p.Length > root.Length && p[root.Length] == '\\' && p.StartsWith(root, StringComparison.OrdinalIgnoreCase); }
    static bool Has(string p, string s) { return p.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0; }
    static bool Cloud(uint tag) { return (tag & 0xFFFF0FFF) == 0x9000001A; }

    string Area(string dir) {    // dir ends with a backslash
        if (Roots != null) return "Your files";
        if (Under(dir, windir) || Has(dir, ":\\Windows.old\\")) return "Windows";
        string t = dir.Substring(2);
        if (t.StartsWith("\\Program Files", StringComparison.OrdinalIgnoreCase)) return "Programs";
        if (t.StartsWith("\\ProgramData\\", StringComparison.OrdinalIgnoreCase) || Has(dir, "\\AppData\\")) return "App data";
        if (t.StartsWith("\\$Recycle.Bin", StringComparison.OrdinalIgnoreCase)) return "Recycle Bin";
        if (t.StartsWith("\\Users\\", StringComparison.OrdinalIgnoreCase)) return "Your files";
        return "Other";
    }
    static readonly string[][] places = {      // folder text, name, advice
        new[] { "\\Windows.old\\", "Previous Windows", "Windows removes this by itself, or use Storage settings. You can't go back to the old version afterwards." },
        new[] { "\\SoftwareDistribution\\Download\\", "Windows update downloads", "Windows clears these. Storage settings can do it sooner." },
        new[] { "\\CrashDumps\\", "Crash reports", "Only useful for diagnosing a crash." }, new[] { "\\Minidump\\", "Crash reports", "Only useful for diagnosing a crash." }, new[] { "\\LiveKernelReports\\", "Crash reports", "Only useful for diagnosing a crash." },
        new[] { "\\Cache\\Cache_Data\\", "Browser and app caches", "Safe to clear from the browser or app. It fills up again with use." }, new[] { "\\Code Cache\\", "Browser and app caches", "" }, new[] { "\\cache2\\entries\\", "Browser and app caches", "" }, new[] { "\\GPUCache\\", "Browser and app caches", "" },
        new[] { "\\huggingface\\hub\\", "Downloaded AI models", "Remove the ones you no longer use. They would need downloading again." }, new[] { "\\.ollama\\models\\", "Downloaded AI models", "" },
        new[] { "\\npm-cache\\", "Developer caches", "Clear with the tool that made them. They are downloaded again when needed." }, new[] { "\\pip\\cache\\", "Developer caches", "" }, new[] { "\\uv\\cache\\", "Developer caches", "" }, new[] { "\\.nuget\\packages\\", "Developer caches", "" }, new[] { "\\.gradle\\caches\\", "Developer caches", "" }, new[] { "\\.cargo\\registry\\", "Developer caches", "" }, new[] { "\\.cache\\", "Developer caches", "" },
    };
    void Count(string name, string advice, long b, long n) { Tip t; if (!tips.TryGetValue(name, out t)) tips[name] = t = new Tip { name = name, advice = advice }; if (t.advice == "") t.advice = advice; t.bytes += b; t.files += n; }

    class F { public string name; public long size, disk, born, changed, opened; public uint attr, tag; }

    // One file can have names in several folders, which Windows does a lot. The folder listing gives each file's number, so it is counted once.
    readonly HashSet<long> seen = new HashSet<long>(); readonly List<string> last = new List<string>(); List<string> tops = new List<string>();
    static Dictionary<string, long> Ids(string dir) {
        var o = new Dictionary<string, long>(StringComparer.Ordinal); const int N = 65536; IntPtr b = Marshal.AllocHGlobal(N);
        try { using (var h = Win.CreateFileW("\\\\?\\" + dir, 1, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero)) if (!h.IsInvalid) while (Win.GetFileInformationByHandleEx(h, 10, b, N))
            for (int at = 0; ; ) { o[Marshal.PtrToStringUni(b + at + 104, Marshal.ReadInt32(b, at + 60) / 2)] = Marshal.ReadInt64(b, at + 96); int next = Marshal.ReadInt32(b, at); if (next == 0) break; at += next; } } finally { Marshal.FreeHGlobal(b); }
        return o;
    }
    void Once(string dir, List<F> files) {
        if (files.Count == 0) return; var ids = Ids(dir); long disk = (long)char.ToUpperInvariant(dir[0]) << 40;      // the drive letter goes in bits a file number leaves empty
        lock (seen) files.RemoveAll(x => { long id; return ids.TryGetValue(x.name, out id) && id != 0 && !seen.Add(id ^ disk); });
    }

    void Folder1(string dir, Stack<string> todo) {
        var files = new List<F>(); var subs = new List<string>(); Win.Found f; IntPtr h = Win.FindFirstFileExW("\\\\?\\" + dir + "*", 1, out f, 0, IntPtr.Zero, 2);
        if (h == new IntPtr(-1)) { if (Marshal.GetLastWin32Error() != 2) lock (gate) R.noAccess++; return; }
        try {
            do {
                bool link = (f.attr & 0x400) != 0;
                if ((f.attr & 0x10) != 0) {
                    if (f.name == "." || f.name == ".." || (link && !Cloud(f.tag)) || (f.attr & 0x40000) != 0) continue;      // links would count twice or loop; the last is a folder still in the cloud
                    if (f.name.Equals("Windows.old", StringComparison.OrdinalIgnoreCase) && tops.Contains(dir)) { lock (last) last.Add(dir + f.name + "\\"); continue; }      // looked at last, so anything it shares with the current Windows isn't counted as removable
                    if (f.name.EndsWith(".") || f.name.EndsWith(" ")) continue; subs.Add(dir + f.name + "\\"); continue;
                }
                if (f.name.EndsWith(".") || f.name.EndsWith(" ")) continue;      // ordinary Windows calls would drop the ending and reach a different file
                if (link && (f.tag == 0xA000000C || f.tag == 0x8000001B)) continue;      // links to files elsewhere
                long size = ((long)f.sizeHi << 32) | f.sizeLo, disk = (size + 4095) & ~4095L;
                if ((f.attr & 0xA00) != 0) { uint hi; uint lo = Win.GetCompressedFileSizeW("\\\\?\\" + dir + f.name, out hi); if (lo != 0xFFFFFFFF || Marshal.GetLastWin32Error() == 0) disk = ((long)hi << 32) | lo; }
                files.Add(new F { name = f.name, size = size, disk = disk, attr = f.attr, tag = link ? f.tag : 0, born = ((long)f.cHi << 32) | f.cLo, changed = ((long)f.mHi << 32) | f.mLo, opened = ((long)f.aHi << 32) | f.aLo });
            } while (Win.FindNextFileW(h, out f));
        } finally { Win.FindClose(h); }
        Once(dir, files); Take(dir, files);
        lock (todo) { foreach (var s in subs) todo.Push(s); Monitor.PulseAll(todo); }
    }

    void Take(string dir, List<F> files) {
        string area = Area(dir), tip = null, advice = ""; bool tmp = Roots == null && !Has(dir, ":\\Windows.old\\") && (Under(dir, temp) || Under(dir, windir + "\\Temp") || Has(dir, "\\AppData\\Local\\Temp\\"));
        if (!tmp) foreach (var p in places) if (Has(dir, p[0])) { tip = p[1]; advice = p[2]; break; }
        bool part = Has(dir, "\\node_modules\\") || Has(dir, "\\site-packages\\") || Has(dir, "\\.");      // parts of programs and projects, not copies someone made
        bool left = Leave.Any(l => Under(dir, l)); long total = 0, young = 0, day = TimeSpan.TicksPerDay;
        lock (gate) {
            R.folders++;
            foreach (var x in files) {
                bool away = (x.attr & 0x401000) != 0;      // opening it would download it or fetch it from elsewhere
                if (away) { R.cloudFiles++; R.cloudBytes += x.size; continue; }
                R.files++; total += x.disk; long age = now - Math.Max(x.born, x.changed); if (now - x.born < 7 * day) { young += x.disk; R.week += x.disk; } if (now - x.born < 28 * day) R.month += x.disk;
                int dot = x.name.LastIndexOf('.'); string ext = dot > 0 && x.name.Length - dot <= 12 ? x.name.Substring(dot).ToLowerInvariant() : "(none)", low = x.name.ToLowerInvariant();
                if (tmp) Count("Temporary files", "Those over a week old are usually safe to clear in Storage settings. Leave recent ones: open programs may be using them.", x.disk, 1);
                else if (tip != null) Count(tip, advice, x.disk, 1);
                else if (low == "hiberfil.sys") Count("Hibernation file", "Needed for hibernation and fast start-up. Leave it unless you use neither.", x.disk, 1);
                else if (low == "memory.dmp") Count("Crash reports", "Only useful for diagnosing a crash.", x.disk, 1);
                else if (ext == ".vhdx" || ext == ".vhd" || ext == ".vmdk" || ext == ".vdi" || ext == ".avhdx") Count("Virtual disks", "Used by Linux on Windows, Docker and virtual machines. They often hold empty space that can be given back. Never delete one you use.", x.disk, 1);
                // could this one be shrunk?
                bool ok = !left && area != "Windows" && area != "Recycle Bin" && !tmp && x.size > 4096 && x.tag == 0 && (x.attr & 0x4A04) == 0 && !never.Contains(ext) && !whole.Contains(low);
                if (ok) {
                    Kind k; if (!kinds.TryGetValue(ext, out k)) { if (kinds.Count > 4000) ext = "(other)"; if (!kinds.TryGetValue(ext, out k)) kinds[ext] = k = new Kind { ext = ext }; }
                    int g = age >= Days * day ? 0 : 1; if (g == 0 && Want != null) Want(dir + x.name, x.size, ext, age >= Long * day && now - x.opened >= Long * day); k.bytes[g] += x.disk; k.count[g]++; if (g == 0) R.eligible += x.disk; else R.eligibleLater += x.disk;
                    double key = Math.Log(rnd.NextDouble() + 1e-300) / x.size; var l = k.pick[g];      // a random choice where bigger files are likelier, in proportion to size
                    if (l.Count < KEEP) l.Add(new Sample { path = dir + x.name, size = x.size, key = key });
                    else { int w = 0; for (int i = 1; i < l.Count; i++) if (l[i].key < l[w].key) w = i; if (key > l[w].key) l[w] = new Sample { path = dir + x.name, size = x.size, key = key }; }
                }
                if (!left && area == "Your files" && !part && Engine.Removable(x.name) && x.size >= MinCopy && x.tag == 0 && (x.attr & 4) == 0 && mine.Count < 300000 && (Roots != null || Under(dir, home))) mine.Add(new Sample { path = dir + x.name, size = x.size });
            }
            R.bytes += total; long a; R.areas.TryGetValue(area, out a); R.areas[area] = a + total;
            int at = 2; for (int d = 0; d < 7 && at < dir.Length && at >= 0; d++) { at = dir.IndexOf('\\', at + 1); if (at < 0) break; string p = dir.Substring(0, at); long v; folder.TryGetValue(p, out v); folder[p] = v + total; if (young > 0) { fresh.TryGetValue(p, out v); fresh[p] = v + young; } }
        }
        Detail = dir;
    }

    void Walk(IEnumerable<string> roots) {
        var todo = new Stack<string>(roots); int busy = 0; long goal = Math.Max(1, R.drives.Sum(d => d.size - d.free)); var team = new List<Thread>();
        for (int i = 0; i < 4; i++) { var t = new Thread(() => {
            while (true) {
                string d; lock (todo) { while (todo.Count == 0 && busy > 0 && !Stop) Monitor.Wait(todo, 200); if (todo.Count == 0 || Stop) { Monitor.PulseAll(todo); return; } d = todo.Pop(); busy++; }
                try { Folder1(d, todo); } catch (Exception) { lock (gate) R.noAccess++; } finally { lock (todo) { busy--; Monitor.PulseAll(todo); } }
                Part = Math.Min(.99, (double)R.bytes / goal);
            } }) { IsBackground = true, Priority = ThreadPriority.BelowNormal }; t.Start(); team.Add(t); }
        foreach (var t in team) t.Join();
    }

    // How much of one file Windows' fast compression would save. Works in memory, on up to four pieces of the file.
    const int UNIT = 8192 /* as Engine.cs shrinks them: XPRESS8K */, PIECE = 65536; byte[] raw = new byte[PIECE], packed = new byte[UNIT], work;
    double Try(Sample s) {
        string p = "\\\\?\\" + s.path; bool ext; uint prov; try { if (Win.WofIsExternalFile(p, out ext, out prov, IntPtr.Zero, IntPtr.Zero) == 0 && ext) return 0; } catch (DllNotFoundException) { }
        using (var h = Win.Read(p)) {
            if (h.IsInvalid) return -1; Win.Info i; if (Win.GetFileInformationByHandle(h, out i) && i.links > 1) return 0;      // shared by several names, so the saving is uncertain
            using (var f = new FileStream(h, FileAccess.Read, 1)) {
                long len = f.Length; if (len <= 4096) return 0; long a = 0, b = 0; int n = len <= 4L * PIECE ? (int)((len + PIECE - 1) / PIECE) : 4;
                for (int j = 0; j < n; j++) {
                    f.Position = len <= 4L * PIECE ? (long)j * PIECE : (long)((j + rnd.NextDouble()) / n * (len - PIECE)) / UNIT * UNIT; int got = 0, r; while (got < PIECE && (r = f.Read(raw, got, PIECE - got)) > 0) got += r;
                    var pin = GCHandle.Alloc(raw, GCHandleType.Pinned);
                    try { for (int o = 0; o < got; o += UNIT) { int m = Math.Min(UNIT, got - o); uint c; int st = Win.RtlCompressBuffer(4, pin.AddrOfPinnedObject() + o, (uint)m, packed, (uint)m, 4096, out c, work); a += m; b += st == 0 && c < m ? (long)c : m; } } finally { pin.Free(); }
                }
                if (a == 0) return -1; double full = (len + 4095) & ~4095L, small = Math.Ceiling(((double)b / a * len + (len / UNIT) * 4) / 4096) * 4096, saved = 1 - small / full; return saved < .10 ? 0 : saved;
            }
        }
    }

    void Estimate() {
        uint w1, w2; Win.RtlGetCompressionWorkSpaceSize(4, out w1, out w2); work = new byte[w1]; double all = Math.Max(1, kinds.Values.Sum(k => k.bytes[0] + k.bytes[1])); var list = kinds.Values.OrderByDescending(k => k.bytes[0] + k.bytes[1]).ToList(); int done = 0;
        foreach (var k in list) {
            if (Stop) break; double part = (k.bytes[0] + k.bytes[1]) / all; int n = Math.Min(KEEP, Math.Max(part > .0002 ? 4 : 1, (int)(part * 1200))); if (done > 1500) n = 1; if (done > 4000) break;
            foreach (var s in k.pick[0].OrderByDescending(x => x.key).Concat(k.pick[1].OrderByDescending(x => x.key)).Take(n)) { if (Stop) break; Detail = s.path; double v; try { v = Try(s); } catch (Exception) { v = -1; } if (v >= 0) { k.got.Add(v); done++; } }
            if (k.got.Count > 0) k.share = k.got.Average(); Part = Math.Min(.99, Part + part);
            k.save = (long)(k.bytes[0] * k.share); k.later = (long)(k.bytes[1] * k.share);
        }
        R.sampled = done; R.save = list.Sum(k => k.save); R.later = list.Sum(k => k.later); R.kinds = list;
        // Redraw the samples many times to see how far off the total could be.
        var tries = new List<double>(); for (int t = 0; t < 400; t++) { double sum = 0; foreach (var k in list) { int m = k.got.Count; if (m == 0) continue; double q = 0; for (int i = 0; i < m; i++) q += k.got[rnd.Next(m)]; sum += k.bytes[0] * q / m; } tries.Add(sum); }
        tries.Sort(); R.saveLow = (long)Math.Min(tries[20], R.save * .92); R.saveHigh = (long)Math.Max(tries[379], R.save * 1.08);
    }

    static string Hash(string p, bool ends, out string id, Scanner me) {
        id = null; using (var h = Win.Read("\\\\?\\" + p)) {
            if (h.IsInvalid) return null; Win.Info i; if (!Win.GetFileInformationByHandle(h, out i)) return null; id = i.vol + ":" + i.idHi + ":" + i.idLo;
            using (var f = new FileStream(h, FileAccess.Read, 1)) using (var sha = SHA256.Create()) {
                var b = new byte[ends ? 65536 : 1 << 20]; int n;
                if (ends) { n = Fill(f, b); sha.TransformBlock(b, 0, n, null, 0); f.Position = Math.Max(0, f.Length - b.Length); n = Fill(f, b); sha.TransformBlock(b, 0, n, null, 0); }
                else while ((n = f.Read(b, 0, b.Length)) > 0) { if (me.Stop) return null; sha.TransformBlock(b, 0, n, null, 0); }
                sha.TransformFinalBlock(b, 0, 0); return BitConverter.ToString(sha.Hash);
            }
        }
    }
    static int Fill(Stream f, byte[] b) { int g = 0, r; while (g < b.Length && (r = f.Read(b, g, b.Length - g)) > 0) g += r; return g; }

    void FindCopies() {
        var same = mine.GroupBy(x => x.size).Where(g => g.Count() > 1).OrderByDescending(g => g.Key).ToList(); double all = Math.Max(1, same.Sum(g => (double)g.Key * g.Count())), did = 0;
        foreach (var g in same) {
            if (Stop) break; var ids = new HashSet<string>(); var first = new Dictionary<string, List<string>>();
            foreach (var x in g) { if (Stop) break; string id = null, q = null; Detail = x.path; try { q = Hash(x.path, true, out id, this); } catch (Exception) { } if (q == null || !ids.Add(id)) continue; List<string> l; if (!first.TryGetValue(q, out l)) first[q] = l = new List<string>(); l.Add(x.path); }
            foreach (var l in first.Values.Where(v => v.Count > 1)) {
                var full = new Dictionary<string, List<string>>(); foreach (var p in l) { if (Stop) break; string id, q = null; Detail = p; try { q = Hash(p, false, out id, this); } catch (Exception) { } if (q == null) continue; List<string> m; if (!full.TryGetValue(q, out m)) full[q] = m = new List<string>(); m.Add(p); }
                foreach (var m in full.Values.Where(v => v.Count > 1)) { R.copies.Add(new Copies { size = g.Key, paths = m }); R.copyBytes += g.Key * (m.Count - 1); }
            }
            did += (double)g.Key * g.Count(); Part = Math.Min(.99, did / all);
        }
        R.copies = R.copies.OrderByDescending(c => c.size * (c.paths.Count - 1)).ToList();
    }

    static List<Folder> Top(Dictionary<string, long> all, int n) {      // go down a folder only while one folder inside it holds most of it
        var kids = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase); var tops = new List<string>();
        foreach (var p in all.Keys) { int i = p.LastIndexOf('\\'); string up = i > 0 ? p.Substring(0, i) : ""; if (up != "" && all.ContainsKey(up)) { List<string> l; if (!kids.TryGetValue(up, out l)) kids[up] = l = new List<string>(); l.Add(p); } else tops.Add(p); }
        var open = tops.ToList(); var o = new List<Folder>();
        while (open.Count > 0 && o.Count < n) {
            string b = open.OrderByDescending(p => all[p]).First(); open.Remove(b); List<string> l;
            if (kids.TryGetValue(b, out l) && (b.Count(c => c == '\\') < 3 || l.Max(p => all[p]) > all[b] * .6) && l.Sum(p => all[p]) > all[b] * .5) open.AddRange(l); else if (all[b] > 0) o.Add(new Folder { path = b, bytes = all[b] });
        }
        return o;
    }

    public Report Run() {
        var clock = System.Diagnostics.Stopwatch.StartNew(); now = DateTime.UtcNow.ToFileTimeUtc(); R.days = Days; var roots = new List<string>();
        if (Roots != null) roots.AddRange(Roots.Select(r => Path.GetFullPath(r).TrimEnd('\\') + "\\"));
        foreach (var d in DriveInfo.GetDrives()) try { if (d.DriveType == DriveType.Fixed && d.IsReady && d.DriveFormat == "NTFS" && (Roots == null || roots.Any(r => r.StartsWith(d.Name, StringComparison.OrdinalIgnoreCase)))) { R.drives.Add(new Drive { name = d.Name.TrimEnd('\\'), size = d.TotalSize, free = d.TotalFreeSpace }); if (Roots == null) roots.Add(d.Name); } } catch (IOException) { }
        Step = "Looking at your files"; Part = 0; tops = roots; Walk(roots); if (last.Count > 0) Walk(last.ToArray()); seen.Clear();
        Step = "Testing how far files shrink"; Part = 0; Estimate();
        Step = "Looking for exact copies"; Part = 0; FindCopies();
        if (Roots == null) { var b = new Win.Bin { size = Marshal.SizeOf(typeof(Win.Bin)) }; if (Win.SHQueryRecycleBinW(null, ref b) == 0 && b.bytes > 0) tips["Recycle Bin"] = new Tip { name = "Recycle Bin", advice = "Check it, then empty it.", bytes = b.bytes, files = b.items }; }
        R.tips = tips.Values.Where(t => t.bytes > 10 * MB || Roots != null).OrderByDescending(t => t.bytes).ToList(); R.big = Top(folder, 12); R.grew = Top(fresh, 8); R.stopped = Stop; R.seconds = clock.Elapsed.TotalSeconds; Detail = ""; Step = "Done"; return R;
    }
}
}
