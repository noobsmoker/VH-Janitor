// Freezes or slows apps nobody is using and wakes them the moment they are needed.
// Windows undoes a freeze when the handle that made it closes, so every app wakes if this program stops for any reason.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace Janitor {
static class P {
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] public struct Entry { public int size, usage, pid; public IntPtr heap; public int module, threads, ppid, pri, flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string name; }
    [StructLayout(LayoutKind.Sequential)] public struct Io { public ulong ro, wo, oo, rb, wb, ob; }
    [StructLayout(LayoutKind.Sequential)] public struct Pt { public int x, y; }
    [StructLayout(LayoutKind.Sequential)] public struct Msg { public IntPtr w; public uint m; public IntPtr a, b; public uint t; public Pt p; public uint z; }
    [StructLayout(LayoutKind.Sequential)] public struct Throttle { public uint version, mask, state; }
    [StructLayout(LayoutKind.Sequential)] public struct Rid { public ushort page, use; public uint flags; public IntPtr to; }
    [StructLayout(LayoutKind.Sequential)] public struct LastInput { public uint size, t; }
    [StructLayout(LayoutKind.Sequential)] public struct Mem { public uint cb, faults; public UIntPtr peak, ws, a, b, c, d, commit, pc; }
    public delegate void Event(IntPtr h, uint e, IntPtr w, int o, int c, uint t, uint ms); public delegate bool Enum(IntPtr w, IntPtr l);
    [DllImport("kernel32", SetLastError = true)] public static extern IntPtr CreateToolhelp32Snapshot(uint what, uint pid);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] public static extern bool Process32FirstW(IntPtr s, ref Entry e);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] public static extern bool Process32NextW(IntPtr s, ref Entry e);
    [DllImport("kernel32", SetLastError = true)] public static extern IntPtr OpenProcess(uint acc, bool inherit, int pid);
    [DllImport("kernel32")] public static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] public static extern bool QueryFullProcessImageNameW(IntPtr h, uint f, StringBuilder b, ref int n);
    [DllImport("kernel32")] public static extern bool GetProcessTimes(IntPtr h, out long c, out long e, out long k, out long u);
    [DllImport("kernel32")] public static extern bool GetProcessIoCounters(IntPtr h, out Io i);
    [DllImport("kernel32")] public static extern bool IsProcessCritical(IntPtr h, out bool c);
    [DllImport("kernel32")] public static extern bool K32EmptyWorkingSet(IntPtr h);
    [DllImport("kernel32")] public static extern bool K32GetProcessMemoryInfo(IntPtr h, ref Mem m, uint n);
    [DllImport("kernel32")] public static extern bool SetProcessInformation(IntPtr h, int c, ref Throttle t, int n);
    [DllImport("kernel32")] public static extern bool SetProcessInformation(IntPtr h, int c, ref uint t, int n);
    [DllImport("kernel32")] public static extern bool GetProcessInformation(IntPtr h, int c, ref Throttle t, int n);
    [DllImport("kernel32")] public static extern bool GetProcessInformation(IntPtr h, int c, ref uint t, int n);
    [DllImport("kernel32")] public static extern uint GetPriorityClass(IntPtr h);
    [DllImport("kernel32")] public static extern bool SetPriorityClass(IntPtr h, uint c);
    [DllImport("kernel32")] public static extern uint GetTickCount();
    [DllImport("ntdll")] public static extern int NtCreateProcessStateChange(out IntPtr c, uint acc, IntPtr oa, IntPtr h, ulong z);
    [DllImport("ntdll")] public static extern int NtChangeProcessState(IntPtr c, IntPtr h, int what, IntPtr z, UIntPtr n, ulong y);
    [DllImport("ntdll")] public static extern int NtQueryInformationProcess(IntPtr h, int c, IntPtr b, int n, IntPtr z);
    [DllImport("iphlpapi")] static extern uint GetExtendedTcpTable(IntPtr b, ref int n, bool sort, int family, int what, uint z);
    public static HashSet<int> Online() {      // programs that accept connections, or hold one to another computer. Null when Windows won't say
        var on = new HashSet<int>(); foreach (int v in new[] { 2, 23 }) { int n = 0; GetExtendedTcpTable(IntPtr.Zero, ref n, false, v, 5, 0); n += 16384; IntPtr b = Marshal.AllocHGlobal(n); try { if (GetExtendedTcpTable(b, ref n, false, v, 5, 0) != 0) return null; int c = Marshal.ReadInt32(b), size = v == 2 ? 24 : 56; for (int i = 0; i < c; i++) { IntPtr r = b + 4 + i * size; int state = Marshal.ReadInt32(r, v == 2 ? 0 : 48), pid = Marshal.ReadInt32(r, v == 2 ? 20 : 52); bool self = v == 2 ? Marshal.ReadByte(r, 12) == 127 : Marshal.ReadInt64(r, 24) == 0 && Marshal.ReadInt32(r, 32) == 0 && Marshal.ReadInt32(r, 36) == 0x1000000; if (state == 2 || state == 5 && !self) on.Add(pid); } } finally { Marshal.FreeHGlobal(b); } } return on;
    }
    [DllImport("kernel32")] public static extern bool ProcessIdToSessionId(int p, out int s); [DllImport("user32")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] public static extern uint GetWindowThreadProcessId(IntPtr w, out int pid);
    [DllImport("user32")] public static extern IntPtr WindowFromPoint(Pt p);
    [DllImport("user32")] public static extern IntPtr GetAncestor(IntPtr w, uint f);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern int GetClassNameW(IntPtr w, StringBuilder b, int n);
    [DllImport("user32")] public static extern bool IsIconic(IntPtr w);
    [DllImport("user32")] public static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32")] public static extern bool EnumWindows(Enum f, IntPtr l);
    [DllImport("user32")] public static extern bool GetCursorPos(out Pt p);
    [DllImport("user32")] public static extern short GetAsyncKeyState(int k);
    [DllImport("user32")] public static extern IntPtr HungWindowFromGhostWindow(IntPtr w);
    [DllImport("user32")] public static extern bool GetLastInputInfo(ref LastInput i);
    [DllImport("user32")] public static extern IntPtr SetWinEventHook(uint a, uint b, IntPtr m, Event f, uint p, uint t, uint fl);
    [DllImport("user32")] public static extern bool UnhookWinEvent(IntPtr h);
    [DllImport("user32")] public static extern bool RegisterRawInputDevices(ref Rid r, uint n, uint size);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern IntPtr CreateWindowExW(uint ex, string cls, string name, uint st, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr p);
    [DllImport("user32")] public static extern bool DestroyWindow(IntPtr w);
    [DllImport("user32")] public static extern bool PeekMessageW(out Msg m, IntPtr w, uint a, uint b, uint rm);
    [DllImport("user32")] public static extern IntPtr DispatchMessageW(ref Msg m);
    [DllImport("user32")] public static extern uint MsgWaitForMultipleObjectsEx(uint n, IntPtr h, uint ms, uint mask, uint f);
    [DllImport("user32")] public static extern IntPtr GetClipboardOwner();
    [DllImport("user32", SetLastError = true)] static extern IntPtr OpenInputDesktop(uint f, bool inherit, uint acc); [DllImport("user32")] static extern bool CloseDesktop(IntPtr d);
    public static bool Hidden() { IntPtr d = OpenInputDesktop(0, false, 1); if (d == IntPtr.Zero) return true; CloseDesktop(d); return false; }      // Windows is showing its own screen: locked, or asking for permission
    [DllImport("kernel32")] static extern bool K32EnumProcesses(int[] ids, int size, out int got); static int[] ids = new int[4096];
    public static HashSet<int> Ids() { int n; while (K32EnumProcesses(ids, ids.Length * 4, out n) && n == ids.Length * 4) ids = new int[ids.Length * 2]; return new HashSet<int>(ids.Take(n / 4)); }
    public static HashSet<int> Windowed() { var o = new HashSet<int>(); EnumWindows((w, l) => { if (IsWindowVisible(w)) o.Add(Owner(w)); return true; }, IntPtr.Zero); return o; }
    [DllImport("ole32")] public static extern int CoInitializeEx(IntPtr z, uint f);

    public static double Away() { var i = new LastInput { size = 8 }; return GetLastInputInfo(ref i) ? (GetTickCount() - i.t) / 1000.0 : 0; }      // seconds since the mouse or keyboard was touched; never which key
    public static int Owner(IntPtr w) { if (w == IntPtr.Zero) return 0; IntPtr r = IntPtr.Zero; try { r = HungWindowFromGhostWindow(w); } catch (EntryPointNotFoundException) { } int p; GetWindowThreadProcessId(r != IntPtr.Zero ? r : w, out p); return p; }
    public static string Class(IntPtr w) { var b = new StringBuilder(80); GetClassNameW(w, b, 80); return b.ToString(); }
    static bool With(int pid, uint acc, Action<IntPtr> f) { IntPtr h = OpenProcess(acc, false, pid); if (h == IntPtr.Zero) return false; try { f(h); } finally { CloseHandle(h); } return true; }
    public static string PathOf(int pid) { string r = null; With(pid, 0x1000, h => { var b = new StringBuilder(32768); int n = b.Capacity; if (QueryFullProcessImageNameW(h, 0, b, ref n)) r = b.ToString(); }); return r; }
    public static long Start(int pid) { long c = 0, x; With(pid, 0x1000, h => GetProcessTimes(h, out c, out x, out x, out x)); return c; }
    public static bool Critical(int pid) { bool c = true, ok = false; With(pid, 0x1000, h => ok = IsProcessCritical(h, out c)); return !ok || c; }
    // processor seconds and bytes moved, over these processes
    public static double[] Used(IEnumerable<int> ps) { double cpu = 0, io = 0; foreach (int p in ps) With(p, 0x1000, h => { long c, e, k, u; if (GetProcessTimes(h, out c, out e, out k, out u)) cpu += (k + u) / 1e7; Io i; if (GetProcessIoCounters(h, out i)) io += i.rb + i.wb + i.ob; }); return new[] { cpu, io }; }
    public static long Memory(IEnumerable<int> ps) { long t = 0; foreach (int p in ps) With(p, 0x1000, h => { var m = new Mem { cb = (uint)Marshal.SizeOf(typeof(Mem)) }; if (K32GetProcessMemoryInfo(h, ref m, m.cb)) t += (long)m.ws; }); return t; }
    public static string Command(int pid) {      // how a program was started, or null if Windows will not say
        string r = null; With(pid, 0x1000, h => { IntPtr b = Marshal.AllocHGlobal(65552); try { if (NtQueryInformationProcess(h, 60, b, 65552, IntPtr.Zero) >= 0) { int n = (ushort)Marshal.ReadInt16(b); IntPtr q = Marshal.ReadIntPtr(b, 8); r = n > 0 && q != IntPtr.Zero ? Marshal.PtrToStringUni(q, n / 2) : ""; } } finally { Marshal.FreeHGlobal(b); } }); return r;
    }
    public static HashSet<int> Services() { var s = new HashSet<int>(); using (var q = new System.Management.ManagementObjectSearcher("SELECT ProcessId FROM Win32_Service WHERE ProcessId > 0")) foreach (System.Management.ManagementObject o in q.Get()) using (o) s.Add(Convert.ToInt32(o["ProcessId"])); if (s.Count == 0) throw new InvalidOperationException("services can't be listed"); return s; }
}

class Table {      // every running process: parent and name. Start times are looked up only when needed
    public readonly Dictionary<int, int> Parent = new Dictionary<int, int>(); public readonly Dictionary<int, string> Name = new Dictionary<int, string>(); readonly Dictionary<int, long> start = new Dictionary<int, long>(); readonly Dictionary<int, List<int>> kids = new Dictionary<int, List<int>>();
    public Table() { IntPtr s = P.CreateToolhelp32Snapshot(2, 0); var e = new P.Entry { size = Marshal.SizeOf(typeof(P.Entry)) }; for (bool ok = P.Process32FirstW(s, ref e); ok; ok = P.Process32NextW(s, ref e)) { Parent[e.pid] = e.ppid; Name[e.pid] = e.name.ToLowerInvariant(); List<int> l; if (!kids.TryGetValue(e.ppid, out l)) kids[e.ppid] = l = new List<int>(); l.Add(e.pid); } P.CloseHandle(s); }
    public bool Has(int p) { return Name.ContainsKey(p); }
    public long Start(int p) { long v; if (!start.TryGetValue(p, out v)) start[p] = v = P.Start(p); return v; }
    public List<int> Tree(int root) { var o = new List<int>(); if (!Has(root)) return o; o.Add(root); for (int i = 0; i < o.Count; i++) { List<int> l; if (kids.TryGetValue(o[i], out l)) foreach (int q in l) if (!o.Contains(q) && Start(q) >= Start(o[i])) o.Add(q); } return o; }      // a reused parent number is not a parent
}

// ---- sound, microphone and camera ----
[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class DeviceEnumerator { }
[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IDevEnum { void EnumAudioEndpoints(int flow, int mask, out IDevs d); }
[ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IDevs { void GetCount(out int n); void Item(int i, out IDev d); }
[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IDev { void Activate(ref Guid g, int ctx, IntPtr z, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
[ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface ISessions { void a(IntPtr x, int y, out IntPtr z); void b(IntPtr x, int y, out IntPtr z); void GetSessionEnumerator(out ISessionEnum e); }
[ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface ISessionEnum { void GetCount(out int n); void GetSession(int i, [MarshalAs(UnmanagedType.IUnknown)] out object s); }
[ComImport, Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface ISession {
    void GetState(out int s); void d(out IntPtr s); void e(IntPtr s, IntPtr g); void f(out IntPtr s); void g(IntPtr s, IntPtr g); void h(out Guid g); void i(ref Guid g, IntPtr x); void j(IntPtr x); void k(IntPtr x); void l(out IntPtr s); void m(out IntPtr s); [PreserveSig] int GetProcessId(out int p); }
static class Media {
    static void Drop(object o) { if (o != null) Marshal.ReleaseComObject(o); }
    static Dictionary<int, string> Sounds() {
        var r = new Dictionary<int, string>(); var en = (IDevEnum)new DeviceEnumerator();
        try { for (int flow = 0; flow < 2; flow++) { IDevs col; en.EnumAudioEndpoints(flow, 1, out col); int n; col.GetCount(out n);
            for (int i = 0; i < n; i++) { IDev dev = null; object mgr = null; ISessionEnum se = null; try { col.Item(i, out dev); var g = typeof(ISessions).GUID; dev.Activate(ref g, 23, IntPtr.Zero, out mgr); ((ISessions)mgr).GetSessionEnumerator(out se); int m; se.GetCount(out m);
                for (int j = 0; j < m; j++) { object o = null; try { se.GetSession(j, out o); int st, pid; ((ISession)o).GetState(out st); if (st == 1 && ((ISession)o).GetProcessId(out pid) >= 0) r[pid] = flow == 0 ? "playing sound" : "using the microphone"; } finally { Drop(o); } } } finally { Drop(se); Drop(mgr); Drop(dev); } } Drop(col); } } finally { Drop(en); }
        return r;
    }
    const string Store = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\";
    static void Look(RegistryKey k, string why, Dictionary<string, string> o) { if (k == null) return; using (k) foreach (var n in k.GetSubKeyNames()) { if (n == "NonPackaged") { Look(k.OpenSubKey(n), why, o); continue; } using (var e = k.OpenSubKey(n)) try { if (e != null && Convert.ToInt64(e.GetValue("LastUsedTimeStart", 0L)) != 0 && Convert.ToInt64(e.GetValue("LastUsedTimeStop", 1L)) == 0) o[n.Replace('#', '\\').ToLowerInvariant()] = why; } catch (InvalidCastException) { } } }
    static string Family(string p) { int i = p.ToLowerInvariant().IndexOf("\\windowsapps\\"); if (i < 0) return ""; var a = p.ToLowerInvariant().Substring(i + 13).Split('\\')[0].Split('_'); return a.Length > 2 ? a[0] + "_" + a[a.Length - 1] : ""; }
    public class Seen { public Dictionary<int, string> sound; public Dictionary<string, string> rec; public bool failed; }
    // Why these processes must stay awake, or null. If sound can't be checked, they stay awake. One look is shared by a whole scan.
    public static string Why(IEnumerable<int> ps, ref Seen s) {
        if (s == null) { s = new Seen { rec = new Dictionary<string, string>() }; try { s.sound = Sounds(); } catch (Exception) { s.failed = true; } Look(Registry.CurrentUser.OpenSubKey(Store + "microphone"), "using the microphone", s.rec); Look(Registry.CurrentUser.OpenSubKey(Store + "webcam"), "using the camera", s.rec); }
        if (s.failed) return "sound can't be checked"; string w; foreach (int p in ps) if (s.sound.TryGetValue(p, out w)) return w;
        if (s.rec.Count > 0) foreach (var q in ps.Select(P.PathOf).Where(q => q != null)) if (s.rec.TryGetValue(q.ToLowerInvariant(), out w) || s.rec.TryGetValue(Family(q), out w)) return w; return null;
    }
}

// ---- graphics use, by process ----
static class Gpu {
    [DllImport("pdh", CharSet = CharSet.Unicode)] static extern int PdhOpenQueryW(string s, IntPtr u, out IntPtr q); [DllImport("pdh", CharSet = CharSet.Unicode)] static extern int PdhAddEnglishCounterW(IntPtr q, string p, IntPtr u, out IntPtr c); [DllImport("pdh")] static extern int PdhCollectQueryData(IntPtr q);
    [DllImport("pdh", CharSet = CharSet.Unicode)] static extern int PdhGetFormattedCounterArrayW(IntPtr c, uint fmt, ref int size, out int n, IntPtr b);
    static IntPtr q, c; static bool dead; static readonly object gate = new object();
    // Percent by process, for the busiest part of the card. Null if this PC doesn't report it. Needs two calls a moment apart.
    public static Dictionary<int, double> Read() {
        lock (gate) {
            if (dead) return null; if (q == IntPtr.Zero && (PdhOpenQueryW(null, IntPtr.Zero, out q) != 0 || PdhAddEnglishCounterW(q, "\\GPU Engine(*)\\Utilization Percentage", IntPtr.Zero, out c) != 0)) { dead = true; return null; }
            if (PdhCollectQueryData(q) != 0) return null; int size = 0, n; PdhGetFormattedCounterArrayW(c, 0x200, ref size, out n, IntPtr.Zero); if (size <= 0) return null; IntPtr b = Marshal.AllocHGlobal(size);
            try {
                if (PdhGetFormattedCounterArrayW(c, 0x200, ref size, out n, b) != 0) return null; var by = new Dictionary<string, Dictionary<int, double>>(); var o = new Dictionary<int, double>();
                for (int i = 0; i < n; i++) { string s = Marshal.PtrToStringUni(Marshal.ReadIntPtr(b, i * 24)); double v = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(b, i * 24 + 16)); int us = s.IndexOf('_', 4), pid, e = s.IndexOf("_engtype_"); if (us < 0 || !int.TryParse(s.Substring(4, us - 4), out pid) || v <= 0) continue; string t = e > 0 ? s.Substring(e) : ""; Dictionary<int, double> d; if (!by.TryGetValue(t, out d)) by[t] = d = new Dictionary<int, double>(); double was; d.TryGetValue(pid, out was); d[pid] = was + v; }
                foreach (var d in by.OrderByDescending(x => x.Value.Values.Sum()).Take(1)) return d.Value; return o;
            } finally { Marshal.FreeHGlobal(b); }
        }
    }
}

// ---- the default list ----
class AppList {
    public class L { public string name, exe, maker, group; } class All { public string[] slow_groups; public L[] freeze, keep_awake; }
    public readonly Dictionary<string, L> Freeze = new Dictionary<string, L>(), Keep = new Dictionary<string, L>(); public readonly HashSet<string> Slow = new HashSet<string>();
    public AppList(string json) { try { var a = Json.In<All>(json); foreach (var x in a.freeze) if (!string.IsNullOrEmpty(x.exe) && !string.IsNullOrEmpty(x.maker)) Freeze[x.exe.ToLowerInvariant()] = x; foreach (var x in a.keep_awake) { Keep[x.exe.ToLowerInvariant()] = x; if (a.slow_groups.Contains(x.group)) Slow.Add(x.exe.ToLowerInvariant()); } } catch (Exception) { Freeze.Clear(); Slow.Clear(); } }      // damaged list: nothing by default
    static readonly Dictionary<string, string> made = new Dictionary<string, string>();
    public static string Maker(string p) { string v; lock (made) { if (made.TryGetValue(p, out v)) return v; try { v = FileVersionInfo.GetVersionInfo(p).CompanyName ?? ""; } catch (Exception) { v = ""; } return made[p] = v; } }
}

class Asleep { public string path, name; public double cpu, gpu, before; public long mem;      // percent of the whole processor and card saved, and memory given up
    public int root; public bool slow; }
class Watch {
    // choices the person made, by program path: "freeze", "slow" or "leave". These beat the list.
    public Dictionary<string, string> Choice = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); public volatile bool DoFreeze = true, DoSlow = true, Quit; public double Nap = 1800, Calm = 120; public long Reserve = 5L << 30; public Learn Habits; public volatile bool Auto; public Func<DateTime> Clock = () => DateTime.Now;
    public Action<Asleep, string> Told = (a, w) => { }; readonly AppList list; readonly object gate = new object(); readonly string record;
    class Hold { public IntPtr h, c; } class Pace { public uint pri, mask, state, mem; } class Was { public long start; public Pace pace; }
    readonly Dictionary<int, Dictionary<int, Hold>> z = new Dictionary<int, Dictionary<int, Hold>>(); readonly Dictionary<int, Dictionary<int, Was>> sl = new Dictionary<int, Dictionary<int, Was>>(); readonly Dictionary<int, Asleep> info = new Dictionary<int, Asleep>();
    Dictionary<int, int> who = new Dictionary<int, int>(); readonly Dictionary<int, double> last = new Dictionary<int, double>(); readonly Dictionary<int, double[]> io = new Dictionary<int, double[]>(); readonly Dictionary<int, List<int>> help = new Dictionary<int, List<int>>(); readonly Dictionary<int, string> said = new Dictionary<int, string>();
    static readonly Stopwatch clock = Stopwatch.StartNew(); static double Now { get { return clock.Elapsed.TotalSeconds; } }
    static readonly string windir = Environment.GetFolderPath(Environment.SpecialFolder.Windows).ToLowerInvariant() + "\\";
    static HashSet<string> Set(string s) { return new HashSet<string>(s.Split('|')); }
    static readonly HashSet<string> Never = Set("msmpeng.exe|nissrv.exe|mpdefendercoreservice.exe|mbam.exe|mbamservice.exe|1password.exe|bitwarden.exe|keepass.exe|keepassxc.exe|nvda.exe|jfw.exe|msiexec.exe|trustedinstaller.exe|setup.exe"), Shells = Set("cmd.exe|powershell.exe|pwsh.exe|bash.exe|wsl.exe|wslhost.exe"), Parts = Set("msedgewebview2.exe|conhost.exe|openconsole.exe");
    static readonly HashSet<string> Bar = Set("Shell_TrayWnd|Shell_SecondaryTrayWnd|NotifyIconOverflowWindow|TopLevelWindowForOverflowXamlIsland"), Switching = Set("ForegroundStaging|XamlExplorerHostIslandWindow|MultitaskingViewFrame");
    public Watch(AppList l, string home) { list = l; record = Path.Combine(home, "slowed.json"); }
    public List<Asleep> State() { lock (gate) return info.Values.ToList(); }

    Dictionary<int, int> autos = new Dictionary<int, int>();      // rested because of what was learned, not because of the list or a choice, and the step each is at
    readonly Dictionary<int, double> since = new Dictionary<int, double>(), owed = new Dictionary<int, double>();      // when each was rested, and rests that ended because the mouse came near
    void Judge(int r, string why, bool frozen) {      // how the rest went decides whether the app earns the next step
        double t; string p; if (Habits == null || !autos.ContainsKey(r) || (p = P.PathOf(r)) == null) return; var day = Clock(); if (why == "you asked" || why == "woke all") { if (why == "you asked") Habits.Against(p, day); since.Remove(r); owed.Remove(r); return; }      // waking everything says nothing about one app
        bool near = why == "mouse over it" || why == "switching windows" || why == "about to be used"; if (!since.TryGetValue(r, out t)) { if (near || !owed.TryGetValue(r, out t)) return; owed.Remove(r); } else { since.Remove(r); t = Now - t; if (near) { if (frozen) owed[r] = t; return; } }
        bool quick = Nap < 60; if (frozen && why == "something was waiting" || autos[r] > 2 && t < (quick ? 1 : 60)) { Habits.Trouble(p, day); Say(r, "needed too soon, so a step back"); } else if (t >= (quick ? 1 : 60) && Habits.Clean(p, day)) Say(r, "earned the next step");
    }
    bool Free(string p) { lock (Choice) if (Choice.ContainsKey(p)) return false; string n = File_(p); return !list.Keep.ContainsKey(n) && !list.Freeze.ContainsKey(n) && !list.Slow.Contains(n) && !Never.Contains(n) && !Shells.Contains(n); }
    public string Learned(string p) { return Habits == null || !Auto || !Free(p) ? null : Habits.Why(p, AppList.Maker(p), Clock()) ?? (Habits.Level(p, AppList.Maker(p), Clock()) > 2 ? "freeze, learned" : "slow down, learned"); }
    static string File_(string p) { return Path.GetFileName(p).ToLowerInvariant(); }
    public string Mode(string p) { string c; lock (Choice) if (Choice.TryGetValue(p, out c)) return c == "leave" ? null : c; return Default(p); }
    public string Default(string p) {
        string n = File_(p); if (list.Slow.Contains(n)) return "slow";
        AppList.L l; return list.Freeze.TryGetValue(n, out l) && !list.Keep.ContainsKey(n) && AppList.Maker(p).IndexOf(l.maker, StringComparison.OrdinalIgnoreCase) >= 0 ? "freeze" : null;
    }
    bool Browser(string p) { AppList.L l; return list.Freeze.TryGetValue(File_(p), out l) && l.group == "browsers"; }
    static bool Stranger(string root, string p) {      // a different program that this app started, such as a game or a terminal
        string n = File_(p); if (Shells.Contains(n)) return true; if (Parts.Contains(n) || p.ToLowerInvariant().StartsWith(windir) || p.StartsWith(Path.GetDirectoryName(root) + "\\", StringComparison.OrdinalIgnoreCase)) return false; string m = AppList.Maker(p); return m == "" || m != AppList.Maker(root);
    }
    // Also anything it started that has a window of its own, such as a game started by a launcher from the same folder, and whatever those started.
    static List<int> Strangers(int root, Table T) { string r = P.PathOf(root) ?? "x:\\x"; HashSet<int> win = null; var o = new HashSet<int>(); foreach (int p in T.Tree(root)) { if (p == root || o.Contains(p)) continue; string q = P.PathOf(p); if (q == null) continue; if (Stranger(r, q) || !q.Equals(r, StringComparison.OrdinalIgnoreCase) && !Parts.Contains(File_(q)) && (win ?? (win = P.Windowed())).Contains(p)) o.UnionWith(T.Tree(p)); } o.Remove(root); return o.ToList(); }
    static string Protected(int pid, Table T, HashSet<int> svc) {      // rules no choice can override
        for (int q = Process.GetCurrentProcess().Id; T.Has(q); ) { if (q == pid) return "this program or what started it"; int n = T.Parent[q]; if (n == q || !T.Has(n) || T.Start(n) > T.Start(q)) break; q = n; }
        string p = P.PathOf(pid); if (p == null) return "can't be checked"; if (p.ToLowerInvariant().StartsWith(windir)) return "part of Windows"; if (Never.Contains(File_(p))) return "security, accessibility or installer"; if (svc.Contains(pid)) return "a service"; return P.Critical(pid) ? "critical to Windows" : null;
    }
    static bool Driven(int p) { string c = P.Command(p); return c == null || new[] { "--remote-debugging-port", "--remote-debugging-pipe", "--headless", "--enable-automation" }.Any(f => c.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0); }
    static void LetGo(Dictionary<int, Hold> held) { foreach (var x in held.Values) if (x != null) { P.CloseHandle(x.c); P.CloseHandle(x.h); } }

    string Freeze(int root, bool web) {      // null when frozen, or why it was left awake
        var T = new Table(); if (!T.Has(root)) return "not running"; HashSet<int> svc; try { svc = P.Services(); } catch (Exception) { return "services can't be checked"; }
        string why = Protected(root, T, svc); if (why != null) return why; if (Strangers(root, T).Count > 0 && !web) return "running another program"; var held = new Dictionary<int, Hold>();
        for (int k = 0; k < 6; k++) {      // again until nothing new appeared while we were freezing
            T = new Table(); var apart = Strangers(root, T); var fresh = T.Tree(root).Where(p => !held.ContainsKey(p)).ToList(); if (fresh.Count == 0) { z[root] = held; return null; }
            foreach (int p in fresh) {
                if (apart.Contains(p) || Protected(p, T, svc) != null) { held[p] = null; continue; }      // Windows helpers inside an app stay awake
                IntPtr h = P.OpenProcess(0x1B00, false, p), c; if (h == IntPtr.Zero) { if (P.Start(p) == 0) continue; LetGo(held); return "part of it can't be opened"; }
                int r = P.NtCreateProcessStateChange(out c, 0x1F0001, IntPtr.Zero, h, 0); if (r >= 0) { held[p] = new Hold { h = h, c = c }; r = P.NtChangeProcessState(c, h, 0, IntPtr.Zero, UIntPtr.Zero, 0); } else P.CloseHandle(h);
                if (r < 0 && P.Start(p) != 0) { LetGo(held); return "Windows refused"; }      // never leave an app half frozen
            }
        }
        LetGo(held); return "it kept starting new parts";
    }
    void Wake(int r) { Dictionary<int, Hold> h; if (z.TryGetValue(r, out h)) { z.Remove(r); LetGo(h); } }

    // ---- slowing: this outlasts our program, so what each app had is written down first and put back when we next start ----
    const uint Below = 0x4000, LowMem = 2;
    static Pace Read(IntPtr h) { var t = new P.Throttle { version = 1 }; uint m = 0; bool a = P.GetProcessInformation(h, 4, ref t, 12); return new Pace { pri = P.GetPriorityClass(h), mask = a ? t.mask : 0, state = a ? t.state : 0, mem = P.GetProcessInformation(h, 0, ref m, 4) ? m : 5 }; }
    static bool Extra(uint p) { return p == 0x20 || p == 0x8000 || p == 0x80; }
    static void Back(int pid, Was x) {      // undo only our own settings: if the app changed one since, that stands
        IntPtr h = P.OpenProcess(0x1200, false, pid); if (h == IntPtr.Zero) return; try { long c, e; if (!P.GetProcessTimes(h, out c, out e, out e, out e) || c != x.start) return; var n = Read(h); if (n.pri == Below && Extra(x.pace.pri)) P.SetPriorityClass(h, x.pace.pri); if (n.mask == 1 && n.state == 1 && x.pace.mask == 0) { var t = new P.Throttle { version = 1 }; P.SetProcessInformation(h, 4, ref t, 12); } if (n.mem == LowMem && x.pace.mem > LowMem && x.pace.mem <= 5) { uint m = x.pace.mem; P.SetProcessInformation(h, 0, ref m, 4); } } finally { P.CloseHandle(h); }
    }
    static void Heirs(Dictionary<int, Was> held, Table T) { var seen = new Dictionary<int, Was>(held); var todo = held.Keys.ToList(); for (int i = 0; i < todo.Count; i++) foreach (var kv in T.Parent) if (kv.Value == todo[i] && !seen.ContainsKey(kv.Key) && T.Start(kv.Key) >= seen[todo[i]].start) { var w = seen[todo[i]].pace; var x = new Was { start = T.Start(kv.Key), pace = new Pace { pri = w.pri, mask = 1, state = 0, mem = w.mem } }; seen[kv.Key] = x; todo.Add(kv.Key); Back(kv.Key, x); } }
    void Write() { try { Json.Save(record, sl.Values.SelectMany(h => h).Select(x => new object[] { x.Key, x.Value.start, x.Value.pace.pri, x.Value.pace.mask, x.Value.pace.state, x.Value.pace.mem }).ToArray()); } catch (Exception) { throw new IOException("record"); } }
    public void PutBack() { var old = Json.Load<object[][]>(record); if (old == null) return; var T = new Table(); var held = new Dictionary<int, Was>(); foreach (var o in old) try { int p = Convert.ToInt32(o[0]); long s = Convert.ToInt64(o[1]); if (!T.Has(p) || T.Start(p) == s) held[p] = new Was { start = s, pace = new Pace { pri = Convert.ToUInt32(o[2]), mask = Convert.ToUInt32(o[3]), state = Convert.ToUInt32(o[4]), mem = Convert.ToUInt32(o[5]) } }; } catch (Exception) { } foreach (var x in held) Back(x.Key, x.Value); Heirs(held, T); }
    bool Slow(int r, List<int> ps, Table T) {
        Dictionary<int, Was> held; if (!sl.TryGetValue(r, out held)) held = new Dictionary<int, Was>(); var fresh = new Dictionary<int, Was>();
        foreach (int p in ps) { if (held.ContainsKey(p)) continue; IntPtr h = P.OpenProcess(0x1000, false, p); if (h == IntPtr.Zero) continue; var w = Read(h); P.CloseHandle(h); Was mum; if (held.TryGetValue(T.Parent[p], out mum)) { if (w.pri == Below) w.pri = mum.pace.pri; if (w.mem == LowMem) w.mem = mum.pace.mem; } fresh[p] = new Was { start = T.Start(p), pace = w }; }
        if (fresh.Count == 0) return false; bool first = held.Count == 0; foreach (var x in fresh) held[x.Key] = x.Value; sl[r] = held; try { Write(); } catch (IOException) { foreach (int p in fresh.Keys) held.Remove(p); if (held.Count == 0) sl.Remove(r); return false; }      // nothing is touched unless it is written down
        foreach (var x in fresh) { IntPtr h = P.OpenProcess(0x1200, false, x.Key); if (h == IntPtr.Zero) continue; if (Extra(x.Value.pace.pri)) P.SetPriorityClass(h, Below); if (x.Value.pace.mask == 0) { var t = new P.Throttle { version = 1, mask = 1, state = 1 }; P.SetProcessInformation(h, 4, ref t, 12); } if (x.Value.pace.mem > LowMem) { uint m = LowMem; P.SetProcessInformation(h, 0, ref m, 4); } P.CloseHandle(h); }
        return first;
    }
    void Full(int r) { Dictionary<int, Was> h; if (!sl.TryGetValue(r, out h)) return; sl.Remove(r); foreach (var x in h) Back(x.Key, x.Value); Heirs(h, new Table()); try { Write(); } catch (IOException) { } }

    // ---- deciding ----
    int front, none; bool haveAt; P.Pt at; object over; int overN; public int Glances;
    void Say(int r, string what) { string w; if (!said.TryGetValue(r, out w) || w != what) { said[r] = what; Asleep a; info.TryGetValue(r, out a); string p = a != null ? a.path : P.PathOf(r); Told(a ?? new Asleep { path = p, root = r, name = p == null ? "" : NameOf(p) }, what); } }
    string NameOf(string p) { AppList.L l; if (list.Freeze.TryGetValue(File_(p), out l) && !string.IsNullOrEmpty(l.name)) return l.name; try { var d = FileVersionInfo.GetVersionInfo(p).FileDescription; if (!string.IsNullOrWhiteSpace(d)) return d; } catch (Exception) { } return Path.GetFileNameWithoutExtension(p); }
    void Used(int pid, string why) { int r; if (who.TryGetValue(pid, out r)) Use(r, why); if (z.Count > 0) foreach (var q in z.ToList()) { Hold h; if (q.Value.TryGetValue(pid, out h) && h != null) Use(q.Key, why); } }      // a program can belong to one app and have been frozen with another
    void Use(int r, string why) { last[r] = Now; Judge(r, why, z.ContainsKey(r)); if (z.ContainsKey(r)) { Wake(r); lock (gate) { Asleep a; if (info.TryGetValue(r, out a)) { Say(r, "woke: " + why); info.Remove(r); } } } if (sl.ContainsKey(r)) { Full(r); Say(r, "full speed: " + why); lock (gate) info.Remove(r); } }
    void Peek(int r, string why) { Used(r, why); last[r] = Now - Nap + Math.Min(20, Nap / 2); }      // it may be about to be used, so wake it, but only briefly unless it is
    void BarClick(IntPtr h) { if (z.Count == 0 || !Bar.Contains(P.Class(h))) return; var w = new HashSet<int>(); P.EnumWindows((x, l) => { if (P.IsWindowVisible(x) && !P.IsIconic(x)) w.Add(P.Owner(x)); return true; }, IntPtr.Zero); foreach (var q in z.ToList()) if (!q.Value.Keys.Any(w.Contains)) Used(q.Key, "taskbar clicked"); }
    // Opening an app, a link or a document again starts a second copy that hands over to the first, so the first has to be awake.
    HashSet<int> known; double lookAgain; bool Again() {
        if (z.Count == 0) { known = null; return false; } double now = Now; if (now < lookAgain) return false; lookAgain = now + (P.Away() < 10 ? .4 : 2); var all = P.Ids(); var was = known; known = all; if (was == null) return false; bool any = false;
        foreach (int p in all) if (!was.Contains(p)) { string q = P.PathOf(p); if (q != null) foreach (var a in State()) if (!a.slow && a.path.Equals(q, StringComparison.OrdinalIgnoreCase)) { Used(a.root, "opened again"); any = true; } } return any;
    }
    void Look() {
        Glances++; Again(); P.Pt pt; P.GetCursorPos(out pt); bool moved = haveAt && (pt.x != at.x || pt.y != at.y); at = pt; haveAt = true;
        if (z.Count > 0 && (moved || overN == 1)) {
            IntPtr h = P.WindowFromPoint(pt); int r; object t = null; if (Bar.Contains(P.Class(P.GetAncestor(h, 2)))) t = "bar"; else if (who.TryGetValue(P.Owner(h), out r) && z.ContainsKey(r)) t = r;
            overN = Equals(t, over) ? overN + 1 : 1; over = t; if (t != null && overN == 2) foreach (int q in t is int ? new List<int> { (int)t } : z.Keys.ToList()) Peek(q, "mouse over it");      // seen twice, so not just passing
        } else if (z.Count == 0) { over = null; overN = 0; }
        IntPtr f = P.GetForegroundWindow(); int p = P.Owner(f);
        if (p != 0) { front = p; none = 0; Used(p, "switched to"); BarClick(f); if (z.Count > 0 && Switching.Contains(P.Class(f))) foreach (int q in z.Keys.ToList()) Peek(q, "switching windows"); }
        else { none++; if (none == 2) Used(P.Owner(P.WindowFromPoint(pt)), "switched to"); else if (none == 4 && !P.Hidden()) foreach (int q in z.Keys.ToList()) Used(q, "something was waiting"); else if (none == 60) front = 0; }      // nothing in front means someone is waiting for a frozen window
        bool click = false; foreach (int b in new[] { 1, 2, 4 }) click |= (P.GetAsyncKeyState(b) & 0x8001) != 0; if (click) { IntPtr h = P.WindowFromPoint(pt); Used(P.Owner(h), "clicked"); BarClick(P.GetAncestor(h, 2)); }      // mouse buttons only, never the keyboard
    }
    void Trim(int r) { try { if (new DriveInfo(windir.Substring(0, 3)).AvailableFreeSpace < Reserve) return; } catch (IOException) { return; } foreach (var x in z[r].Values) if (x != null) P.K32EmptyWorkingSet(x.h); }      // moving memory out needs disk space
    // Programs with no window that Windows started by itself, such as updaters. Anything another program started belongs to that program and is left out.
    readonly int mySession = Process.GetCurrentProcess().SessionId, self = Process.GetCurrentProcess().Id; double lastQuiet = -1e9; List<string> quiet = new List<string>();
    List<string> Background(Table T, HashSet<string> open) {
        if (Now - lastQuiet < Math.Min(60, Nap / 2)) return quiet; lastQuiet = Now; HashSet<int> svc; try { svc = P.Services(); } catch (Exception) { return quiet = new List<string>(); } var o = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (int i in T.Name.Keys) {
            string n = T.Name[i], p; int s; if (i == self || Parts.Contains(n) || Shells.Contains(n) || Never.Contains(n) || svc.Contains(i) || !P.ProcessIdToSessionId(i, out s) || s != mySession || (p = P.PathOf(i)) == null || p.ToLowerInvariant().StartsWith(windir) || open.Contains(p) || !Free(p)) continue;
            int m = T.Parent[i]; if (T.Has(m) && T.Start(m) <= T.Start(i)) { string q = P.PathOf(m); if (q == null || Shells.Contains(File_(q)) || !q.ToLowerInvariant().StartsWith(windir) && !q.Equals(p, StringComparison.OrdinalIgnoreCase)) continue; } o.Add(p);
        } return quiet = o.ToList();
    }
    void Step() {
        var T = new Table(); HashSet<string> names; lock (Choice) names = new HashSet<string>(Choice.Keys.Select(File_)); names.UnionWith(list.Freeze.Keys); names.UnionWith(list.Slow); var open = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var day = Clock(); bool learn = Auto && Habits != null; var hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);      // running without a window
        if (learn) { Habits.Tick(day); var ids = new HashSet<int>(); P.EnumWindows((w, l) => { if (P.IsWindowVisible(w)) ids.Add(P.Owner(w)); return true; }, IntPtr.Zero); int me = Process.GetCurrentProcess().Id; foreach (int i in ids) { string p = i == me ? null : P.PathOf(i); if (p == null || p.ToLowerInvariant().StartsWith(windir) || Parts.Contains(File_(p)) || !open.Add(p)) continue; Habits.Open(p, NameOf(p), day); names.Add(File_(p)); } foreach (string p in Background(T, open)) if (!open.Contains(p)) { Habits.Open(p, NameOf(p), day, true); names.Add(File_(p)); hidden.Add(p); } open.UnionWith(hidden); }
        var fresh = new Dictionary<int, int>(); HashSet<int> online = null; bool looked = false; var how = new Dictionary<int, string>(); var path = new Dictionary<int, string>();
        foreach (var kv in T.Name) if (names.Contains(kv.Value)) { string p = P.PathOf(kv.Key), m = p == null ? null : Mode(p); if (m == null && p != null && open.Contains(p)) { m = "watch"; int lv = Free(p) ? Habits.Level(p, AppList.Maker(p), day) : 1;
                if (lv > 2 && hidden.Contains(p)) lv = 2; if (lv > 2 && !z.ContainsKey(kv.Key)) { if (!looked) { online = P.Online(); looked = true; } if (!DoFreeze || online == null || T.Tree(kv.Key).Any(online.Contains)) lv = 2; }      // anything connected may be expecting something, so it is only slowed
                if (lv > 1) { m = lv > 2 ? "freeze" : "slow"; fresh[kv.Key] = lv; } } if (m != null) { how[kv.Key] = m; path[kv.Key] = p; } }
        var roots = how.Keys.Where(p => { string q; return !path.TryGetValue(T.Parent[p], out q) || q != path[p]; }).ToList(); double now = Now; autos = fresh; who = new Dictionary<int, int>(); Media.Seen seen = null;
        foreach (int r in z.Keys.ToList()) if (!T.Has(r) || !DoFreeze || !how.ContainsKey(r)) { Wake(r); if (T.Has(r)) Say(r, "woke: turned off"); lock (gate) info.Remove(r); } foreach (int r in sl.Keys.ToList()) if (!T.Has(r) || !DoSlow || !how.ContainsKey(r) || how[r] != "slow") { Full(r); if (T.Has(r)) Say(r, "full speed: turned off"); lock (gate) info.Remove(r); }
        foreach (int r in roots) {
            var ps = T.Tree(r); foreach (int p in ps) who[p] = r; if (!last.ContainsKey(r)) last[r] = now; bool locked = front == 0 && none < 60; double[] was, use = P.Used(ps); io.TryGetValue(r, out was); double gap = was == null ? 1 : Math.Max(.1, now - was[0]), cpu = was == null ? 0 : (use[0] - was[2]) / gap;
            if (learn && ps.Contains(front) && P.Away() < 120) Habits.Use(path[r], day);
            if (how[r] == "watch" || autos.ContainsKey(r) && !z.ContainsKey(r)) {      // anything that suggests someone depends on it means it is never slowed without asking
                if (ps.Contains(front)) last[r] = now; if (was != null && now - last[r] >= Calm && Free(path[r])) {
                    string no = cpu > .25 ? "it works in the background" : (use[1] - was[1]) / gap > 100000 ? "it moves data in the background" : Strangers(r, T).Count > 0 ? "it runs other programs" : Media.Why(ps, ref seen); if (no != null && no.StartsWith("playing")) no = null; if (no != null && !no.StartsWith("it runs") && Learn.Updater(NameOf(path[r]), path[r])) { last[r] = now; if (sl.ContainsKey(r)) { Full(r); lock (gate) info.Remove(r); Say(r, "full speed: updating"); } io[r] = new[] { now, use[1], use[0], 0 }; continue; }      // busy now, not always
                    if (no != null) { Habits.Never(path[r], no); if (sl.ContainsKey(r)) { Full(r); lock (gate) info.Remove(r); Say(r, "left at full speed: " + no); } autos.Remove(r); io[r] = new[] { now, use[1], use[0], 0 }; continue; }
                }
                if (how[r] == "watch") { io[r] = new[] { now, use[1], use[0], 0 }; continue; }
            }
            if (how[r] == "slow") {
                io[r] = new[] { now, use[1], use[0], 0 }; if (!DoSlow) continue; if (ps.Contains(front)) { Used(r, "switched to"); continue; } Asleep s; lock (gate) if (info.TryGetValue(r, out s)) s.cpu = Math.Max(0, s.before - cpu * 100 / Environment.ProcessorCount);
                if (now - last[r] < Calm * (learn ? Habits.Pace(path[r], day) : 1) && !sl.ContainsKey(r) || locked) continue; string m = Media.Why(ps, ref seen); if (m != null) { if (sl.ContainsKey(r)) { Full(r); lock (gate) info.Remove(r); } Say(r, "left at full speed: " + m); continue; } Dictionary<int, Was> h; if (sl.TryGetValue(r, out h) && ps.All(p => h.ContainsKey(p) || spared.Contains(p))) continue; HashSet<int> svc;
                try { if (Protected(r, T, svc = P.Services()) != null) continue; } catch (Exception) { continue; } var ap = Strangers(r, T); double share = Math.Max(0, cpu * 100 / Environment.ProcessorCount);
                var go = ps.Where(p => !ap.Contains(p) && Protected(p, T, svc) == null).ToList(); spared.UnionWith(ps.Except(go)); if (Slow(r, go, T)) { lock (gate) info[r] = new Asleep { path = path[r], name = NameOf(path[r]), root = r, slow = true, before = share }; since[r] = now; Say(r, "slowed"); } continue;
            }
            int step; if (z.ContainsKey(r) && learn) { double t; if (autos.TryGetValue(r, out step) && step == 3 && since.TryGetValue(r, out t) && now - t > (Nap < 60 ? 3 : 300)) { since.Remove(r); Wake(r); lock (gate) info.Remove(r); Say(r, "woke: short freeze over"); if (Habits.Clean(path[r], day)) Say(r, "earned the next step"); last[r] = now - Nap * 2 / 3; continue; } if (Habits.Due(path[r])) { Used(r, "about to be used"); continue; } }
            if (!DoFreeze) { io[r] = new[] { now, use[1], use[0], 0 }; continue; }
            bool web = Browser(path[r]); var apart = web ? Strangers(r, T) : new List<int>(); double talk = P.Used(apart)[1]; help[r] = apart; io[r] = new[] { now, use[1], use[0], talk };
            if (was != null && web && talk - was[3] > 2000) Used(r, "another program is using it"); if (was != null && !web && cpu > .25) { last[r] = now; Say(r, "left awake: working"); continue; }      // rendering or exporting; web pages burn time for nothing
            if (ps.Contains(front)) last[r] = now; if (z.ContainsKey(r) || now - last[r] < Nap * (learn ? Habits.Patience(path[r]) : 1) || was == null || locked) continue;
            string why = web && Driven(r) ? "steered by another program" : (use[1] - was[1]) / gap > 100000 ? "moving data" : Media.Why(ps, ref seen); if (why != null) { Say(r, "left awake: " + why); continue; }
            double g = 0; var g0 = Gpu.Read(); if (g0 != null) { Thread.Sleep(400); g0 = Gpu.Read(); if (g0 != null) foreach (int p in ps) { double v; if (g0.TryGetValue(p, out v)) g += v; } } if (g > 5 && !web) { Say(r, "left awake: using the graphics card"); continue; } if (ps.Contains(P.Owner(P.GetClipboardOwner()))) { Say(r, "left awake: holding what you copied"); continue; } long mem = P.Memory(ps); why = Freeze(r, web);
            if (why != null) { Say(r, "left awake: " + why); continue; } lock (gate) info[r] = new Asleep { path = path[r], name = NameOf(path[r]), root = r, cpu = Math.Max(0, cpu * 100 / Environment.ProcessorCount), gpu = Math.Min(100, g), mem = mem }; since[r] = now; owed.Remove(r); Say(r, "froze"); Trim(r);
        }
        if (learn) Habits.Save(day, Nap < 60 ? 3 : 600); foreach (int r in last.Keys.ToList()) if (!T.Has(r)) { last.Remove(r); io.Remove(r); said.Remove(r); help.Remove(r); since.Remove(r); owed.Remove(r); } spared.IntersectWith(T.Name.Keys);
    }
    readonly HashSet<int> spared = new HashSet<int>();      // parts of slowed apps that are left at full speed
    void Listen() { Media.Seen seen = null; foreach (var x in sl.ToList()) { string m = Media.Why(x.Value.Keys, ref seen); if (m != null) { Full(x.Key); lock (gate) info.Remove(x.Key); Say(x.Key, "left at full speed: " + m); } } }
    readonly System.Collections.Concurrent.ConcurrentQueue<string> wakeNow = new System.Collections.Concurrent.ConcurrentQueue<string>(); volatile bool soon;
    public void WakeApp(string path) { wakeNow.Enqueue(path); soon = true; } public void WakeAll() { WakeApp("*"); } public void Recheck() { soon = true; }
    void Asked() { string p; while (wakeNow.TryDequeue(out p)) foreach (var a in State()) if (p == "*") Used(a.root, "woke all"); else if (a.path.Equals(p, StringComparison.OrdinalIgnoreCase)) Used(a.root, "you asked"); }

    // Sleeps until Windows reports a window switch or, while something is asleep, that the mouse moved.
    public void Run() {
        P.CoInitializeEx(IntPtr.Zero, 0); PutBack(); bool rang = false, armed = false, ok; P.Event fn = (a, b, c, d, e, f, g) => rang = true; IntPtr win = P.CreateWindowExW(0, "Static", null, 0, 0, 0, 0, 0, new IntPtr(-3), IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); var hooks = new[] { P.SetWinEventHook(3, 3, IntPtr.Zero, fn, 0, 0, 0), P.SetWinEventHook(0x14, 0x17, IntPtr.Zero, fn, 0, 0, 0) }; ok = win != IntPtr.Zero && hooks.All(h => h != IntPtr.Zero);
        Action<bool> arm = on => { if (on == armed) return; var d = new P.Rid { page = 1, use = 2, flags = on ? 0x100u : 1, to = on ? win : IntPtr.Zero }; if (!P.RegisterRawInputDevices(ref d, 1, (uint)Marshal.SizeOf(d)) && on) ok = false; armed = on; };
        Func<bool> heard = () => { P.Msg m; while (P.PeekMessageW(out m, IntPtr.Zero, 0, 0, 1)) { if (m.m == 0xFF) rang = true; P.DispatchMessageW(ref m); } bool r = rang; rang = false; return r; }; Func<double, bool> wait = s => { P.MsgWaitForMultipleObjectsEx(0, IntPtr.Zero, (uint)Math.Max(0, s * 1000), 0x4FF, 4); return heard(); };
        double scan = Math.Max(1, Math.Min(30, Nap / 4)), ear = Math.Min(15, scan), nxt = 0, hot = 0, hear = 0;
        try {
            while (!Quit) {
                double now = Now; Asked(); if (now >= nxt || soon) { soon = false; Look(); Step(); now = Now; nxt = now + scan; hear = now + ear; } else if (sl.Count > 0 && now >= hear) { Listen(); hear = now + ear; }
                if (now < hot || (none > 0 && none < 60) || !ok) { var was = at; arm(false); Look(); if (heard() || at.x != was.x || at.y != was.y) hot = Math.Max(hot, Now + .5); Thread.Sleep(50); continue; }      // something is happening: look closely until it stops
                bool asleep = z.Count > 0; arm(asleep); if (asleep) { var was = at; Look(); if (at.x != was.x || at.y != was.y) { hot = now + .5; continue; } }
                double tick = nxt - now; if (sl.Count > 0) tick = Math.Min(tick, Math.Max(.01, hear - now)); if (z.Keys.Any(r => help.ContainsKey(r) && help[r].Count > 0)) tick = Math.Min(tick, 2); IntPtr f0 = P.GetForegroundWindow(); double end = now + tick; P.Pt pt;
                while (!Quit && !soon) {      // a frozen window can't always announce that it was switched to, so glance a few times a second
                    double left = end - Now; if (wait(Math.Min(left, asleep ? (P.Away() < 10 ? .25 : 1) : 1))) { hot = Now + 1; break; }
                    if (asleep && (Again() || P.GetForegroundWindow() != f0 || f0 == IntPtr.Zero || (P.GetCursorPos(out pt) && (pt.x != at.x || pt.y != at.y)))) { hot = Now + 1; break; } if (Now >= end) break;
                }
                foreach (int r in z.Keys.ToList()) if (help.ContainsKey(r) && help[r].Count > 0 && P.Used(help[r])[1] - io[r][3] > 2000) Used(r, "another program is using it");
            }
        } finally { foreach (int r in z.Keys.ToList()) Wake(r); foreach (int r in sl.Keys.ToList()) Full(r); lock (gate) info.Clear(); if (Auto && Habits != null) Habits.Save(DateTime.Now, 0); arm(false); foreach (var h in hooks) if (h != IntPtr.Zero) P.UnhookWinEvent(h); if (win != IntPtr.Zero) P.DestroyWindow(win); GC.KeepAlive(fn); }
    }
}
}
