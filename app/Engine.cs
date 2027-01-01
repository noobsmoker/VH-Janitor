// The only code that changes files. An original is never compressed in place: copy, shrink the copy, save it to disk,
// read it back and compare, then swap it in with one atomic step. No network code.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Janitor {
class Skip : Exception { public Skip(string why) : base(why) { } }

static class N {
    [DllImport("kernel32", SetLastError = true)] public static extern bool ReadFile(SafeFileHandle h, IntPtr b, uint n, out uint got, IntPtr z);
    [DllImport("kernel32", SetLastError = true)] public static extern bool FlushFileBuffers(SafeFileHandle h);
    [DllImport("kernel32", SetLastError = true)] public static extern bool DeviceIoControl(SafeFileHandle h, uint code, uint[] b, int n, IntPtr o, int on, out uint got, IntPtr z);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool CopyFileExW(string a, string b, Copying tell, IntPtr data, IntPtr cancel, uint flags); public delegate uint Copying(long size, long done, long part, long partDone, uint stream, uint why, IntPtr a, IntPtr b, IntPtr data);
    [DllImport("kernel32", SetLastError = true)] public static extern bool SetFileInformationByHandle(SafeFileHandle h, int what, byte[] b, int n);
    [DllImport("kernel32", SetLastError = true)] public static extern bool GetFileTime(SafeFileHandle h, out long c, out long a, out long m);
    [DllImport("kernel32", SetLastError = true)] public static extern bool SetFileTime(SafeFileHandle h, ref long c, ref long a, ref long m);
    [DllImport("advapi32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool GetFileSecurityW(string p, uint what, byte[] b, int n, out int need);
    [DllImport("advapi32", CharSet = CharSet.Unicode)] public static extern int SetNamedSecurityInfoW(string p, int type, uint what, IntPtr owner, IntPtr group, IntPtr dacl, IntPtr sacl);
    [DllImport("advapi32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool SetFileSecurityW(string p, uint what, byte[] b);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] public struct Stream { public long size; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 296)] public string name; }
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern IntPtr FindFirstStreamW(string p, int level, out Stream s, int z);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool FindNextStreamW(IntPtr h, out Stream s);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool GetDiskFreeSpaceExW(string p, out ulong mine, out ulong size, out ulong free);
    [StructLayout(LayoutKind.Sequential)] public struct FileId { public int size, type; public long id, pad; }
    [DllImport("kernel32", SetLastError = true)] public static extern SafeFileHandle OpenFileById(SafeFileHandle vol, ref FileId id, uint acc, uint share, IntPtr z, uint flags);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern int GetFinalPathNameByHandleW(SafeFileHandle h, StringBuilder b, int n, int flags);
    [DllImport("kernel32")] public static extern IntPtr VirtualAlloc(IntPtr at, UIntPtr n, uint how, uint prot);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool DeleteFileW(string p);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool SetFileAttributesW(string p, uint a);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern uint GetFileAttributesW(string p);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool MoveFileExW(string a, string b, int flags);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool GetVolumeNameForVolumeMountPointW(string p, StringBuilder b, int n);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] public struct FileOp { public IntPtr w; public uint what; public string from, to; public ushort flags; public int aborted; public IntPtr maps; public string title; }
    [DllImport("shell32", CharSet = CharSet.Unicode)] public static extern int SHFileOperationW(ref FileOp o);
    [DllImport("shell32", CharSet = CharSet.Unicode)] public static extern void SHChangeNotify(int e, int flags, string a, IntPtr b);
}

class Rec { public string p; public long id, size, disk; public int k; }          // one shrunk file. k: 1 when the strongest setting was used, or tried and didn't help
class Work { public string p, t, sha, streams; public long[] stamp; public byte[] sec, label; public uint marks; public long size; public int at; }

static class Engine {
    public const string Tail = ".sstmp-7c1e40"; static readonly Regex Ours = new Regex(@"\.[0-9a-f]{16}\.sstmp-7c1e40$");
    // links, sparse, encrypted, offline, cloud placeholders, system, already compressed by the drive
    const uint Never = 0x400 | 0x200 | 0x4000 | 0x1000 | 0x40000 | 0x400000 | 0x4 | 0x800;
    public static readonly HashSet<string> NeverType = new HashSet<string>(".vhdx .vhd .avhdx .vmdk .vdi .qcow2 .hdd .db .db3 .sqlite .sqlite3 .sqlite-wal .sqlite-shm .db-wal .db-shm .wal .sdf .mdf .ndf .ldf .edb .pst .ost .log1 .log2 .etl .evtx .sys .ldb .accdb .mdb".Split(' '));
    static readonly HashSet<string> Parts = new HashSet<string>(".dll .pyd .so .lib .node .ocx .jar .pyc .a .o .pdb".Split(' '));      // each program needs its own copy of these
    public static bool Removable(string p) { string e = Path.GetExtension(p).ToLowerInvariant(); return !NeverType.Contains(e) && !Parts.Contains(e); }      // may an extra copy of this ever go to the Recycle Bin?
    public static volatile bool Stop; public static Action<int, int> Step = (i, s) => { }; public static string Journal, Pending;

    public static string Lp(string p) { p = Path.GetFullPath(p.StartsWith("\\\\?\\") ? p.Substring(4) : p); return p.StartsWith("\\\\") ? p : "\\\\?\\" + p; }
    static Exception Err(string what) { int e = Marshal.GetLastWin32Error(); return new Win32Exception(e, what + ": " + new Win32Exception(e).Message); }
    static SafeFileHandle Open(string p, uint acc, uint share, uint flags = 0) { var h = Win.CreateFileW(Lp(p), acc, share, IntPtr.Zero, 3, flags, IntPtr.Zero); if (h.IsInvalid) throw Err("open"); return h; }
    static SafeFileHandle Reading(string p, uint flags = 0) { var h = Win.Quiet(Lp(p), 7, flags); if (h.IsInvalid) throw Err("open"); return h; }
    public static long OnDisk(string p) { uint hi, lo = Win.GetCompressedFileSizeW(Lp(p), out hi); int e = Marshal.GetLastWin32Error(); if (lo == 0xFFFFFFFF && e != 0) throw Err("size"); return ((long)hi << 32) | lo; }
    static uint Attr(string p) { uint a = N.GetFileAttributesW(Lp(p)); if (a == 0xFFFFFFFF) throw Err("attributes"); return a; }

    const int BUF = 1 << 20; static readonly IntPtr mem = N.VirtualAlloc(IntPtr.Zero, (UIntPtr)BUF, 0x3000, 4); static readonly byte[] arr = new byte[BUF];
    // fromDisk skips Windows' memory cache, so it checks what was really written.
    public static string Digest(string p, bool fromDisk = false) {
        using (var h = Reading(p, fromDisk ? 0x20000000u : 0)) return Digest(h);
    }
    static string Digest(SafeFileHandle h) {
        using (var m = new SHA256CryptoServiceProvider()) {
            while (true) {
                if (Stop) throw new Skip("stopped"); uint g; if (!N.ReadFile(h, mem, BUF, out g, IntPtr.Zero)) { if (Marshal.GetLastWin32Error() == 38) break; throw Err("read"); }
                if (g == 0) break; Marshal.Copy(mem, arr, 0, (int)g); m.TransformBlock(arr, 0, (int)g, null, 0);
            }
            m.TransformFinalBlock(arr, 0, 0); return BitConverter.ToString(m.Hash).Replace("-", "").ToLowerInvariant();
        }
    }
    static byte[] Security(string p) { int n; N.GetFileSecurityW(Lp(p), 7, null, 0, out n); var b = new byte[n]; if (!N.GetFileSecurityW(Lp(p), 7, b, n, out n)) throw Err("read permissions"); return b; }
    // The trust label Windows puts on some files, such as ones made by a locked-down browser. Empty for nearly all.
    static byte[] Label(string p, out byte[] whole) {
        int n; N.GetFileSecurityW(Lp(p), 0x10, null, 0, out n); whole = new byte[n]; if (!N.GetFileSecurityW(Lp(p), 0x10, whole, n, out n)) throw Err("read permissions");
        int at = BitConverter.ToInt32(whole, 12); return at == 0 || BitConverter.ToUInt16(whole, at + 4) == 0 ? new byte[0] : whole.Skip(at + 8).Take(BitConverter.ToUInt16(whole, at + 2) - 8).ToArray();
    }
    const uint Marks = 0x2127;      // read-only, hidden, system, archive, temporary, not indexed
    static void Mark(string p, uint a) { if ((Attr(p) & Marks) != a && !N.SetFileAttributesW(Lp(p), a == 0 ? 0x80 : a)) throw Err("attributes"); }
    static string Streams(string p) {       // extra data attached to files, such as "downloaded from the internet"
        N.Stream s; var l = new List<string>(); IntPtr h = N.FindFirstStreamW(Lp(p), 0, out s, 0); if (h == new IntPtr(-1)) return "";
        do l.Add(s.name + "|" + s.size); while (N.FindNextStreamW(h, out s)); Win.FindClose(h); l.Sort(StringComparer.Ordinal); return string.Join("\n", l);
    }
    static long[] Stamp(SafeFileHandle h) {   // write time, change time and size: any save by another program alters this
        IntPtr b = Marshal.AllocHGlobal(40); try { if (!Win.GetFileInformationByHandleEx(h, 0, b, 40)) throw Err("stamp"); long w = Marshal.ReadInt64(b, 16), c = Marshal.ReadInt64(b, 24); if (!Win.GetFileInformationByHandleEx(h, 1, b, 24)) throw Err("stamp"); return new[] { w, c, Marshal.ReadInt64(b, 8) }; } finally { Marshal.FreeHGlobal(b); }
    }
    static long IdOf(SafeFileHandle h) { Win.Info i; if (!Win.GetFileInformationByHandle(h, out i)) throw Err("id"); return ((long)i.idHi << 32) | i.idLo; }
    public static long IdAt(string p) { using (var h = Open(p, 0x80, 7)) return IdOf(h); }
    // Where a file is now, even if it was renamed or moved on the same drive.
    public static string Find(string p, long id) {
        try {
            using (var v = Win.CreateFileW(Path.GetPathRoot(p), 0x80, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero)) {
                if (v.IsInvalid) return null; var f = new N.FileId { size = Marshal.SizeOf(typeof(N.FileId)), id = id };
                using (var h = N.OpenFileById(v, ref f, 0x80, 7, IntPtr.Zero, 0x00200000)) { if (h.IsInvalid) return null; var b = new StringBuilder(32768); int n = N.GetFinalPathNameByHandleW(h, b, b.Capacity, 0); string at = n > 4 && n < b.Capacity ? b.ToString().Substring(4) : null; return at == null || Ours.IsMatch(at) ? null : at; }      // stopped just before a swap, the id still belongs to our own copy
            }
        } catch (ArgumentException) { return null; }
    }
    // A folder's real place, so one chosen through a link or a short name still matches what a scan finds. No ending slash.
    public static string Real(string d) {
        using (var h = Win.CreateFileW(Lp(d), 0x80, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero)) { if (!h.IsInvalid) { var b = new StringBuilder(32768); int n = N.GetFinalPathNameByHandleW(h, b, b.Capacity, 0); if (n > 4 && n < b.Capacity && !b.ToString().StartsWith("\\\\?\\UNC\\")) d = b.ToString().Substring(4); } } return d.TrimEnd('\\');
    }
    static void FlushVolume(string p) {
        using (var h = Win.CreateFileW("\\\\.\\" + Path.GetPathRoot(Path.GetFullPath(p)).TrimEnd('\\'), 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero)) { if (h.IsInvalid) throw Err("open drive"); if (!N.FlushFileBuffers(h)) throw Err("save to disk"); }
    }
    static void Wof(string p, uint alg) {
        using (var h = Open(p, 0x80000000, 7)) { uint g; if (!N.DeviceIoControl(h, 0x9030C, new uint[] { 1, 2, 1, alg, 0 }, 20, IntPtr.Zero, 0, out g, IntPtr.Zero)) { if (Marshal.GetLastWin32Error() == 344) throw new Skip("would not shrink"); throw Err("compress"); } }
    }
    public const uint Fast = 2, Strong = 1; public const long StrongMax = 256L << 20;      // Windows' everyday setting (XPRESS8K), and its strongest (LZX): about a fifth smaller, several times the work. Shrinking can't be interrupted inside a file, so very large ones stay on the fast one
    static bool IsFast(string p) { bool e; uint v, n = 8; var b = new uint[2]; return Win.WofIsExternalFile(Lp(p), out e, out v, b, ref n) == 0 && e && v == 2 && b[0] == Fast; }
    static void Swap(string t, string p) {      // replaces in one step, allowed while we still hold the original open
        var name = Encoding.Unicode.GetBytes(Lp(p)); var b = new byte[20 + name.Length + 2]; BitConverter.GetBytes(0x43).CopyTo(b, 0); BitConverter.GetBytes(name.Length).CopyTo(b, 16); name.CopyTo(b, 20);
        using (var h = Open(t, 0x10000 | 0x100000, 7)) if (!N.SetFileInformationByHandle(h, 22, b, b.Length)) throw Err("swap");
    }
    static double Estimate(string p, long size) {      // share of its size a file would keep, from a few 32 KB pieces
        const int B = 32768; long n = (size + B - 1) / B, raw = 0, small = 0; var rnd = new Random((int)size); var buf = new byte[B];
        using (var h = Reading(p)) using (var f = new FileStream(h, FileAccess.Read, 1)) {
            var at = n <= 10 ? Enumerable.Range(0, (int)n).Select(i => (long)i) : Enumerable.Range(0, 10).Select(i => (long)(rnd.NextDouble() * n));
            foreach (long i in at) { f.Position = i * B; int g = 0, r; while (g < B && (r = f.Read(buf, g, B - g)) > 0) g += r; using (var o = new MemoryStream()) { using (var d = new DeflateStream(o, CompressionLevel.Fastest, true)) d.Write(buf, 0, g); raw += g; small += Math.Min(g, o.Length); } }
        }
        return raw == 0 ? 1 : (double)small / raw;
    }
    public static void Remove(string t) { if (!Ours.IsMatch(t)) return; N.SetFileAttributesW(Lp(t), 0x80); N.DeleteFileW(Lp(t)); }      // only ever a copy we made
    static void Append(string f, string line) { if (f == null) return; using (var s = new FileStream(f, FileMode.Append, FileAccess.Write, FileShare.Read)) { var b = Encoding.UTF8.GetBytes("\n" + line + "\n"); s.Write(b, 0, b.Length); s.Flush(true); } }

    // null puts a file back to full size with the same safe swap.
    static Work Stage(string p, uint? alg, long reserve, int at) {
        if (Stop) throw new Skip("stopped"); if (Path.GetFullPath(p) != p) throw new Skip("unusual name"); if ((Attr(p) & Never) != 0) throw new Skip("protected kind of file"); if (NeverType.Contains(Path.GetExtension(p).ToLowerInvariant())) throw new Skip("protected type");
        SafeFileHandle h; try { h = Open(p, 0x80000000, 1 | 4); } catch (Win32Exception e) { if (e.NativeErrorCode == 32 || e.NativeErrorCode == 5) throw new Skip("in use"); throw; }      // refused if a program has it open for writing
        long[] first; long c, a, m; Win.Info i; using (h) { first = Stamp(h); if (!N.GetFileTime(h, out c, out a, out m)) throw Err("times");      // before we read it, so our own reading doesn't count as someone opening it
        if (!Win.GetFileInformationByHandle(h, out i)) throw Err("info"); }
        long size = first[2]; if (i.links > 1) throw new Skip("has several names"); if (size <= 4096) throw new Skip("too small"); long disk = OnDisk(p);
        bool again = alg == Strong && disk < size && IsFast(p); if (alg != null && disk < size && !again) throw new Skip("already compressed"); if (alg == null && disk >= size) throw new Skip("already full size");
        ulong mine, tot, fr; if (!N.GetDiskFreeSpaceExW(Path.GetPathRoot(Path.GetFullPath(p)), out mine, out tot, out fr)) throw Err("free space"); if (mine < size * 1.1 + reserve) throw new Skip("not enough free space");
        if (alg != null && !again && Estimate(p, size) > .9) throw new Skip("would not shrink");
        var r = new byte[8]; using (var g = new RNGCryptoServiceProvider()) g.GetBytes(r); string t = Path.GetFullPath(p) + "." + BitConverter.ToString(r).Replace("-", "").ToLowerInvariant() + Tail; bool made = false;
        using (h = Open(p, 0x80000000, 7)) try {
            var w = new Work { p = p, t = t, stamp = first, size = size, at = at }; Step(at, 0); w.sha = Digest(p); w.sec = Security(p); w.streams = Streams(p);
            Append(Pending, t); if (!N.CopyFileExW(Lp(p), Lp(t), copying, IntPtr.Zero, IntPtr.Zero, 1)) { if (Stop) throw new Skip("stopped"); throw Err("copy"); } made = true;
            int ctl = w.sec[2] | w.sec[3] << 8; uint keep = (ctl & 0x1000) != 0 ? 0x80000000 : 0; var ask = (byte[])w.sec.Clone(); if ((ctl & 0x400) != 0) ask[3] |= 1;      // keep "inheritance off" and the "inherited" marker
            if (!N.SetFileSecurityW(Lp(t), 7 | keep, ask)) N.SetFileSecurityW(Lp(t), 4 | keep, ask);
            byte[] sd; w.label = Label(p, out sd); if (w.label.Length > 0) N.SetFileSecurityW(Lp(t), 0x10, sd); w.marks = Attr(p) & Marks; Mark(t, w.marks);
            using (var x = Open(t, 0x100, 7)) if (!N.SetFileTime(x, ref c, ref a, ref m)) throw Err("times");
            if (alg != null) { Step(at, 1); Wof(t, alg.Value); if (OnDisk(t) > (again ? disk * .95 : size * .9)) throw new Skip("would not shrink"); }
            return w;
        } catch (Exception) { if (made) Remove(t); throw; }
    }
    static readonly N.Copying copying = (a, b, c, d, e, f, g, h, i) => Stop ? 1u : 0u;      // so Pause doesn't wait for a huge file. Windows then deletes the part it copied
    static bool Same(byte[] a, byte[] b) { return a.Length == b.Length && a.SequenceEqual(b); }
    static void Commit(List<Work> l, string action, int k, Action<Work, Rec, string> tell) {
        if (l.Count == 0) return; string all = null; try { FlushVolume(l[0].p); } catch (Win32Exception e) { all = e.Message; }
        foreach (var w in l) {
            try {
                if (all != null) throw new Skip(all); Step(w.at, 2); if (Digest(w.t, true) != w.sha) throw new Skip("the copy did not match");
                if (!Same(Security(w.t), w.sec)) throw new Skip("permissions could not be kept"); byte[] sd; if (!Same(Label(w.t, out sd), w.label)) throw new Skip("permissions could not be kept"); if (Streams(w.t) != w.streams) throw new Skip("attached data could not be kept");
                var r = new Rec { p = Path.GetFullPath(w.p), size = w.size, disk = OnDisk(w.t), k = k }; using (var x = Open(w.t, 0x80, 7)) r.id = IdOf(x);
                Append(Journal, Json.Out(new Dictionary<string, object> { { "a", action }, { "p", r.p }, { "id", r.id }, { "size", r.size }, { "disk", r.disk }, { "k", k }, { "sha", w.sha } }));      // written down before the swap, so nothing we shrink is ever forgotten
                Step(w.at, 3); SafeFileHandle h; try { h = Open(w.p, 0x80000000, 1 | 4); } catch (Win32Exception) { throw new Skip("in use"); }      // blocks saving only for this moment
                using (h) { if (!Stamp(h).SequenceEqual(w.stamp) || !Same(Security(w.p), w.sec) || IdAt(w.p) != IdOf(h)) throw new Skip("changed while working"); Swap(w.t, w.p); }
                try { Mark(w.p, w.marks); } catch (Win32Exception) { }      // the swap itself sets the "needs backing up" mark
                tell(w, r, null);
            } catch (Exception e) { if (!(e is Skip || e is Win32Exception || e is IOException || e is UnauthorizedAccessException)) throw; Remove(w.t); tell(w, null, e.Message); }
        }
        l.Clear(); Tidy();
    }
    public static void Run(IList<string> paths, uint? alg, long reserve, Action<int, Rec, string> tell) {
        var l = new List<Work>(); Action<Work, Rec, string> t = (w, r, why) => tell(w.at, r, why); string act = alg == null ? "undo" : "shrink", drive = null; long sum = 0; int k = alg == Strong ? 1 : 0;
        for (int i = 0; i < paths.Count; i++) {
            try {
                string d = Path.GetPathRoot(Path.GetFullPath(paths[i])).ToUpperInvariant(); if (drive != d) { Commit(l, act, k, t); sum = 0; drive = d; }
                var w = Stage(paths[i], alg, reserve, i); l.Add(w); sum += w.size;
            } catch (Exception e) { if (!(e is Skip || e is Win32Exception || e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException)) throw; tell(i, null, e.Message); }
            if (l.Count >= 64 || sum >= 256L << 20) { Commit(l, act, k, t); sum = 0; }
        }
        Commit(l, act, k, t);
    }
    public static bool There(string t) { return N.GetFileAttributesW(Lp(t)) != 0xFFFFFFFF; }
    // Removes the listed copies that are still there. One that can't be removed yet, such as while another program reads it, stays listed for next time.
    static int Tidy() {
        if (Pending == null || !File.Exists(Pending)) return 0; int n = 0; var keep = new List<string>();
        foreach (var t in File.ReadAllLines(Pending).Distinct()) if (Ours.IsMatch(t) && There(t)) { Remove(t); if (There(t)) keep.Add(t); else n++; }
        File.WriteAllLines(Pending, keep); return n;
    }
    // After a crash the originals are whole, so half-made copies are simply removed.
    public static int Recover() {
        return Tidy();
    }

    // ---- duplicates ----
    static bool SameBytes(string a, string b) {
        using (var x = new FileStream(Reading(a), FileAccess.Read, 1)) using (var y = new FileStream(Reading(b), FileAccess.Read, 1)) {
            if (x.Length != y.Length) return false; byte[] p = new byte[BUF], q = new byte[BUF];
            while (true) { if (Stop) throw new Skip("stopped"); int n = Fill(x, p), m = Fill(y, q); if (n != m) return false; if (n == 0) return true; for (int i = 0; i < n; i++) if (p[i] != q[i]) return false; }
        }
    }
    static int Fill(Stream f, byte[] b) { int g = 0, r; while (g < b.Length && (r = f.Read(b, g, b.Length - g)) > 0) g += r; return g; }
    // Windows deletes a file for good when the bin is off or too small, and pushes older files out when it is full. Neither may happen here.
    public static string BinRefuses(string p, long size) {
        string root = Path.GetPathRoot(p); long cap = 0; bool nuke = false;
        foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine }) using (var k = hive.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer")) if (k != null && Convert.ToInt32(k.GetValue("NoRecycleFiles", 0)) != 0) return "the Recycle Bin is turned off";
        var b = new StringBuilder(64); if (N.GetVolumeNameForVolumeMountPointW(root, b, 64)) { var m = Regex.Match(b.ToString(), @"\{[^}]+\}"); using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\BitBucket\Volume\" + m.Value)) if (k != null) { nuke = Convert.ToInt32(k.GetValue("NukeOnDelete", 0)) != 0; cap = (long)Convert.ToInt32(k.GetValue("MaxCapacity", 0)) << 20; } }
        if (nuke) return "the Recycle Bin is turned off"; if (cap <= 0) { ulong a, t, f; if (!N.GetDiskFreeSpaceExW(root, out a, out t, out f)) return "the Recycle Bin can't be checked"; cap = (long)(t / 20); }
        var q = new Win.Bin { size = Marshal.SizeOf(typeof(Win.Bin)) }; if (Win.SHQueryRecycleBinW(root, ref q) != 0) q.bytes = 0; return size + q.bytes > cap ? "it doesn't fit in the Recycle Bin" : null;
    }
    static string Bin(string p) { return Path.GetPathRoot(p) + "$Recycle.Bin\\" + System.Security.Principal.WindowsIdentity.GetCurrent().User.Value; }
    static string InBin(string p, DateTime after) {       // the bin's own record says which file came from where
        string found = null; DateTime best = after; var d = new DirectoryInfo(Bin(p)); if (!d.Exists) return null;
        foreach (var f in d.GetFiles("$I*")) try {
            if (f.LastWriteTimeUtc < best) continue; var b = File.ReadAllBytes(f.FullName); if (b.Length < 28) continue; long v = BitConverter.ToInt64(b, 0); string s = v == 2 ? Encoding.Unicode.GetString(b, 28, Math.Min(b.Length - 28, BitConverter.ToInt32(b, 24) * 2)) : Encoding.Unicode.GetString(b, 24, b.Length - 24);
            if (s.TrimEnd('\0').Equals(p, StringComparison.OrdinalIgnoreCase)) { string r = Path.Combine(d.FullName, "$R" + f.Name.Substring(2)); if (File.Exists(r)) { found = r; best = f.LastWriteTimeUtc; } }
        } catch (IOException) { } catch (UnauthorizedAccessException) { }
        return found;
    }
    // Compares every byte, compresses the extra copy, then sends it to the Recycle Bin while holding the kept copy so it can't change or vanish.
    public static Dictionary<string, object> Recycle(string keep, string extra, long reserve) {
        if (Path.GetFullPath(keep) != keep || Path.GetFullPath(extra) != extra) throw new Skip("unusual name"); keep = Path.GetFullPath(keep); extra = Path.GetFullPath(extra); if (keep.Equals(extra, StringComparison.OrdinalIgnoreCase)) throw new Skip("same file"); if (extra.Length > 250) throw new Skip("its path is too long for the Recycle Bin");
        if (!Removable(extra)) throw new Skip("protected type"); if ((Attr(extra) & Never) != 0 || (Attr(keep) & Never) != 0) throw new Skip("protected kind of file");
        SafeFileHandle hold; try { hold = Open(keep, 0x80000000, 1); } catch (Win32Exception) { throw new Skip("the kept copy is in use"); }
        using (hold) {
            long[] at; using (var h = Open(extra, 0x80000000, 1 | 4)) { at = Stamp(h); Win.Info i, j; if (!Win.GetFileInformationByHandle(h, out i) || !Win.GetFileInformationByHandle(hold, out j)) throw Err("info"); if (i.links > 1) throw new Skip("has several names"); if (i.vol == j.vol && i.idHi == j.idHi && i.idLo == j.idLo) throw new Skip("same file"); }
            long size = at[2]; string no = BinRefuses(extra, size); if (no != null) throw new Skip(no); Step(0, 0); if (!SameBytes(keep, extra)) throw new Skip("no longer an exact copy"); Step(0, 1);
            long before = Math.Min(size, OnDisk(extra)); Step(0, 2); int steps = 0; var was = Step; Step = (x, y) => steps++; Rec small = null; try { Run(new[] { extra }, Fast, reserve, (x, r, why) => small = r); } finally { Step = was; }      // many can't shrink, and that's fine
            if (Stop) throw new Skip("stopped"); using (var h = Open(extra, 0x80000000, 1 | 4)) { var now = Stamp(h); if (now[2] != size || now[0] != at[0]) throw new Skip("changed while working"); } if (!SameBytes(keep, extra)) throw new Skip("changed while working");
            Step(0, 3); long disk = Math.Min(size, OnDisk(extra)); var t = DateTime.UtcNow.AddSeconds(-5);       // 0x2000: only this file. Otherwise Windows takes a saved web page's folder of pictures along with it
            var o = new N.FileOp { what = 3, from = extra + "\0", flags = 0x2000 | 0x40 | 0x10 | 0x4 | 0x400 }; int e = N.SHFileOperationW(ref o); if (e != 0 || o.aborted != 0) throw new Skip("Windows couldn't move it (" + e + ")");
            string r2 = InBin(extra, t); if (r2 == null) throw new Skip("it left its folder but isn't in the Recycle Bin");
            return new Dictionary<string, object> { { "p", extra }, { "keep", keep }, { "r", r2 }, { "size", size }, { "before", before }, { "disk", disk } };
        }
    }
    // Going through the Recycle Bin can leave a file with the bin's permissions. This takes the inherited ones from its folder again and keeps any of its own.
    static void Inherit(string p) {
        var sd = Security(p); int at = BitConverter.ToInt32(sd, 16); if (at == 0 || (sd[3] & 0x10) != 0) return; var pin = GCHandle.Alloc(sd, GCHandleType.Pinned);
        try { N.SetNamedSecurityInfoW(p, 1, 0x20000004, IntPtr.Zero, IntPtr.Zero, new IntPtr(pin.AddrOfPinnedObject().ToInt64() + at), IntPtr.Zero); } finally { pin.Free(); }
    }
    // We have administrator rights, so a folder that has become a link could make us write somewhere a normal program can't.
    static void NoLinks(string d) { for (; d != null; d = Path.GetDirectoryName(d)) { uint a = N.GetFileAttributesW(Lp(d)); if (a != 0xFFFFFFFF && (a & 0x400) != 0 && Path.GetDirectoryName(d) != null) throw new Skip("its folder is now a link to somewhere else"); } }
    public static void Restore(string r, string p) {
        if (!File.Exists(r)) throw new Skip("Windows has already deleted this copy"); if (File.Exists(p) || Directory.Exists(p)) throw new Skip("a file with that name is there again"); string dir = Path.GetDirectoryName(p); NoLinks(dir); Directory.CreateDirectory(dir);
        using (var hold = Win.CreateFileW(Lp(dir), 0x80, 3, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero)) { if (hold.IsInvalid) throw Err("open its folder"); NoLinks(dir); if (!N.MoveFileExW(Lp(r), Lp(p), 8)) throw Err("restore"); try { Inherit(p); } catch (Win32Exception) { } }      // held, so the folder can't be exchanged for a link on the way
        string i = Path.Combine(Path.GetDirectoryName(r), "$I" + Path.GetFileName(r).Substring(2)); N.DeleteFileW(Lp(i)); N.SHChangeNotify(0x1000, 5, Path.GetDirectoryName(p), IntPtr.Zero);
    }
}

static class Json {
    static System.Web.Script.Serialization.JavaScriptSerializer S() { return new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue }; }
    public static string Out(object o) { return S().Serialize(o); }
    public static T In<T>(string s) { return S().Deserialize<T>(s); }
    public static void Save(string f, object o) { Write(f, Out(o)); }
    public static void Write(string f, string text) { string t = f + ".new"; using (var s = new FileStream(t, FileMode.Create)) { var b = Encoding.UTF8.GetBytes(text); s.Write(b, 0, b.Length); s.Flush(true); } if (!N.MoveFileExW(t, f, 9)) throw new Win32Exception(Marshal.GetLastWin32Error()); }
    public static T Load<T>(string f) where T : class { try { return File.Exists(f) ? In<T>(File.ReadAllText(f)) : null; } catch (Exception) { try { File.Copy(f, f + ".bad", true); } catch (Exception) { } return null; } }      // a damaged file counts as missing, and is kept for a look
}
}
