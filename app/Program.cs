// Starting, the tray icon, installing and removing. No network code.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]      // without this, .NET rejects long paths
[assembly: AssemblyTitle("VH Janitor")] [assembly: AssemblyProduct("VH Janitor")] [assembly: AssemblyDescription("Frees disk space and quiets apps you aren't using")] [assembly: AssemblyCompany("Vanu Technology")] [assembly: AssemblyCopyright("Copyright 2026 Vanu Technology. PolyForm Noncommercial License 1.0.0")] [assembly: AssemblyVersion("0.4.2.0")]
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]      // never load a Windows part from the folder the download is in
namespace Janitor {
static class Program {
    public static string Resource(string n) { using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(n))) return r.ReadToEnd(); }
    const string Task = "VH Janitor", Uninst = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\VHJanitor";
    static readonly string exe = Assembly.GetExecutingAssembly().Location, dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "VH Janitor"), put = Path.Combine(dir, "VHJanitor.exe"), link = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), "VH Janitor.lnk");
    static bool Admin { get { return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); } }
    [DllImport("wtsapi32", CharSet = CharSet.Unicode)] static extern bool WTSQuerySessionInformationW(IntPtr s, int id, int what, out IntPtr b, out int n); [DllImport("wtsapi32")] static extern void WTSFreeMemory(IntPtr b);
    static bool Mine() { IntPtr b; int n; if (!WTSQuerySessionInformationW(IntPtr.Zero, -1, 5, out b, out n)) return false; string s = Marshal.PtrToStringUni(b); WTSFreeMemory(b); return s.Equals(Environment.UserName, StringComparison.OrdinalIgnoreCase); }      // not started with somebody else's administrator account

    [DllImport("kernel32")] static extern bool SetProcessShutdownParameters(uint level, uint flags); [DllImport("user32", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessageW(string s); [DllImport("user32")] static extern bool ChangeWindowMessageFilter(uint m, uint f);
    static string Version { get { return Assembly.GetExecutingAssembly().GetName().Version.ToString(3); } }

    // With administrator rights, the settings and undo lists live where other programs can't edit them. Otherwise a program could trick this one into moving files for it.
    static string Home() {
        if (!Admin) { var h = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VHJanitor"); Directory.CreateDirectory(h); return h; }
        string top = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "VHJanitor"); Lock(top); string p = Path.Combine(top, WindowsIdentity.GetCurrent().User.Value); Lock(p); return p;
    }
    static void Lock(string p) {
        var s = new DirectorySecurity(); s.SetAccessRuleProtection(true, false); var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null); s.SetOwner(admins); foreach (var w in new[] { admins, new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null) }) s.AddAccessRule(new FileSystemAccessRule(w, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        Func<bool> ours = () => (File.GetAttributes(p) & FileAttributes.ReparsePoint) == 0 && Directory.GetAccessControl(p).GetOwner(typeof(SecurityIdentifier)).Equals(admins);
        if (Directory.Exists(p) && !ours()) Directory.Move(p, p + ".not-ours-" + DateTime.UtcNow.Ticks);      // made by a program without administrator rights, so nothing in it can be trusted
        if (!Directory.Exists(p)) Directory.CreateDirectory(p, s); if (!ours()) throw new InvalidOperationException("The settings folder " + p + " belongs to another program."); Directory.SetAccessControl(p, s);
    }

    static int Run(string file, string args) { using (var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, file), args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true })) { p.BeginErrorReadLine(); p.StandardOutput.ReadToEnd(); p.WaitForExit(); return p.ExitCode; } }
    static bool Installed { get { return exe.Equals(put, StringComparison.OrdinalIgnoreCase); } }
    static bool Starts() { return Run("schtasks.exe", "/query /tn \"" + Task + "\"") == 0; }
    // Starts at sign-in and is looked for again every 5 minutes, so it comes back if it ever stops by itself.
    static void Startup(bool on) {
        if (!on) { Run("schtasks.exe", "/delete /f /tn \"" + Task + "\""); return; } if (!Installed && !File.Exists(put)) return; string me = WindowsIdentity.GetCurrent().User.Value, f = Path.Combine(Home(), "task.xml");
        File.WriteAllText(f, "<?xml version=\"1.0\" encoding=\"UTF-16\"?><Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\"><Triggers><LogonTrigger><UserId>" + me + "</UserId><Repetition><Interval>PT5M</Interval></Repetition></LogonTrigger></Triggers><Principals><Principal id=\"A\"><UserId>" + me + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals><Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>7</Priority></Settings><Actions Context=\"A\"><Exec><Command>\"" + System.Security.SecurityElement.Escape(put) + "\"</Command><Arguments>--start</Arguments></Exec></Actions></Task>", System.Text.Encoding.Unicode);
        int r = Run("schtasks.exe", "/create /f /tn \"" + Task + "\" /xml \"" + f + "\""); File.Delete(f); if (r != 0) throw new InvalidOperationException("Windows wouldn't add it to startup.");
    }
    // Asks the running copy to stop, and says whether there was one.
    static bool StopOthers() { EventWaitHandle e; if (!EventWaitHandle.TryOpenExisting("Local\\VHJanitorQuit", out e)) return false; e.Set(); int me = Process.GetCurrentProcess().Id; for (int i = 0; i < 80 && Process.GetProcessesByName("VHJanitor").Any(p => p.Id != me); i++) Thread.Sleep(250); return true; }
    static void Again() { try { File.Delete(Path.Combine(Home(), "quit.txt")); } catch (IOException) { } if (File.Exists(put)) Process.Start(put, "--start"); }
    static int Install() {
        if (!Admin) return 3; bool update = File.Exists(put), starts = !update || Starts();      // an update keeps the choice about starting with the computer
        if (!Installed) {
            if (update) { System.Version have; if (System.Version.TryParse(FileVersionInfo.GetVersionInfo(put).FileVersion, out have) && have > Assembly.GetExecutingAssembly().GetName().Version && MessageBox.Show("A newer version, " + have.ToString(3) + ", is already installed. Replace it with " + Program.Version + "?", "VH Janitor", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return 5; }
            bool ran = StopOthers(); try {
                Directory.CreateDirectory(dir); string n = put + ".new"; File.Copy(exe, n, true); N.DeleteFileW(n + ":Zone.Identifier");      // Windows' "downloaded" mark, which File.Copy brings along
                if (!N.MoveFileExW(n, put, 9)) { string old = put + "." + DateTime.UtcNow.Ticks + ".old"; if (!N.MoveFileExW(put, old, 8) || !N.MoveFileExW(n, put, 9)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()); N.MoveFileExW(old, null, 4); }      // still open somewhere, such as in another account: step aside, and go at the next restart
            } catch (Exception) { if (ran) Again(); throw; }
        }
        if (starts) Startup(true);
        dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); var l = sh.CreateShortcut(link); l.TargetPath = put; l.Save();
        using (var k = Registry.LocalMachine.CreateSubKey(Uninst)) { k.SetValue("DisplayName", "VH Janitor"); k.SetValue("DisplayVersion", Program.Version); k.SetValue("Publisher", "Vanu Technology"); k.SetValue("DisplayIcon", put); k.SetValue("UninstallString", "\"" + put + "\" --uninstall"); k.SetValue("NoModify", 1); k.SetValue("NoRepair", 1); } return 0;
    }
    // Shrunk files open without the app, so removing it can never strand them. It still offers to return them to full size.
    static int Uninstall(string home, string apps, bool quiet) {
        if (!Admin) return 3; const string T = "Remove VH Janitor"; bool starts = Starts(); Startup(false); bool ran = StopOthers(); Func<int> back = () => { if (starts) Startup(true); if (ran) Again(); return 1; };
        var c = new Core(home, null, false, apps); try { c.Rules().PutBack(); Engine.Pending = Path.Combine(home, "pending.txt"); Engine.Recover(); } catch (Exception e) { c.Log(e); }      // in case it was stopped in the middle of something
        long need, room = c.Room(out need); if (need > 0 && room <= 0 && !quiet && MessageBox.Show("There isn't enough room to return your shrunk files to full size, so they stay small. They still open normally without the app.\n\nRemove the app?", T, MessageBoxButton.OKCancel) != MessageBoxResult.OK) return back();
        if (need > 0 && room > 0) {
            var a = quiet ? MessageBoxResult.Yes : MessageBox.Show("Return your shrunk files to full size first?\n\nThis uses " + Ui.Size(need) + ". If you choose No they stay small, and they still open normally without the app.", T, MessageBoxButton.YesNoCancel); if (a == MessageBoxResult.Cancel) return back();
            if (a == MessageBoxResult.Yes) {
                using (var f = new Forms.Form { Text = T, ClientSize = new System.Drawing.Size(420, 96), FormBorderStyle = Forms.FormBorderStyle.FixedDialog, ControlBox = false, StartPosition = Forms.FormStartPosition.CenterScreen }) {
                    var l = new Forms.Label { Text = "Returning your files to full size", Left = 14, Top = 14, Width = 392, Height = 34, AutoEllipsis = true }; var stop = new Forms.Button { Text = "Stop", Left = 326, Top = 58, Width = 80, Height = 27 }; stop.Click += (o, e) => c.StopUndo(); f.Controls.Add(l); f.Controls.Add(stop); if (!quiet) f.Show();
                    lock (c.Gate) c.St.on = false; c.Start(); c.TurnOff(true); var from = DateTime.UtcNow; while (c.Undoing || (DateTime.UtcNow - from).TotalSeconds < 1) { var n = c.Now; if (c.Undoing) l.Text = "Returning your files to full size, " + (int)(n.part * 100) + "%\n" + n.name; Forms.Application.DoEvents(); Thread.Sleep(100); } c.Quit();
                }
                if (c.Saved > 0 && !quiet && MessageBox.Show("Some files stayed small. They still open normally. Remove the app anyway?", T, MessageBoxButton.YesNo) != MessageBoxResult.Yes) return back();
            }
        }
        Registry.LocalMachine.DeleteSubKeyTree(Uninst, false); if (File.Exists(link)) File.Delete(link); if (Installed) Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /s /c \"\"" + Path.Combine(Environment.SystemDirectory, "ping.exe") + "\" -n 3 127.0.0.1 >nul & del /q \"" + put + "\" \"" + put + ".new\" & rd \"" + dir + "\"\"") { WorkingDirectory = Environment.SystemDirectory, UseShellExecute = false, CreateNoWindow = true }); return 0;
    }

    static Icon Draw(bool on) { using (var b = new Bitmap(32, 32)) using (var g = Graphics.FromImage(b)) { g.SmoothingMode = SmoothingMode.AntiAlias; g.FillRectangle(Brushes.Navy, 1, 4, 30, 24); g.FillRectangle(Brushes.DarkOrange, 4, 8, 14, 16); g.FillRectangle(Brushes.White, 20, 8, 8, 9); using (var l = new SolidBrush(on ? Color.Lime : Color.Gray)) g.FillEllipse(l, 21, 19, 6, 6); return Icon.FromHandle(b.GetHicon()); } }
    // Which sign-in this is: Windows' own time for it, or when the desktop started if Windows won't say.
    static string Session() { IntPtr b; int n; if (WTSQuerySessionInformationW(IntPtr.Zero, -1, 24, out b, out n)) { long t = n >= 216 ? Marshal.ReadInt64(b, 200) : 0; WTSFreeMemory(b); if (t != 0) return t.ToString(); } try { return Process.GetProcessesByName("explorer").Where(p => p.SessionId == Process.GetCurrentProcess().SessionId).Min(p => p.StartTime.ToFileTimeUtc()).ToString(); } catch (Exception) { return "?"; } }

    static void Problem(string home, Exception e) { try { File.AppendAllText(Path.Combine(home, "problems.txt"), DateTime.Now + " " + Program.Version + " " + e + "\r\n"); } catch (Exception) { } }
    [STAThread] static int Main(string[] a) {
        if (a.Length > 1 && a[0] == "--work") return Core.Work(a[1]);
        try { return Go(a); } catch (Exception e) { string h = null; try { h = Home(); Problem(h, e); } catch (Exception) { } if (!a.Contains("--quiet") && !a.Contains("--start")) MessageBox.Show("VH Janitor had to stop. " + e.Message + (h == null ? "" : "\n\nThe details are in " + Path.Combine(h, "problems.txt")), "VH Janitor"); return 1; }
    }
    static int Go(string[] a) {
        Func<string, string> arg = n => { int i = Array.IndexOf(a, n); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; };
        if (!Admin) { try { Process.Start(new ProcessStartInfo(exe, string.Join(" ", a.Select(x => "\"" + x + "\""))) { Verb = "runas" }); } catch (System.ComponentModel.Win32Exception) { } return 0; }
        if (Admin && !Mine()) { MessageBox.Show("VH Janitor needs to run in your own Windows account, not another administrator's.", "VH Janitor"); return 4; }
        string apps = Resource("apps.json"); string home = null, root = null; bool quick = false;
        if (Core.Lab) { home = arg("--home"); root = arg("--root"); quick = a.Contains("--quick"); }      // for the tests in Windows Sandbox
        home = home ?? Home(); if (a.Contains("--install")) return Install(); if (a.Contains("--uninstall")) return Uninstall(home, apps, a.Contains("--quiet"));
        if (a.Length == 0 && !Installed) { try { int r = Install(); if (r != 0) return r == 5 ? 0 : r; Process.Start(put); return 0; } catch (Exception e) { MessageBox.Show("VH Janitor couldn't be installed. " + e.Message, "VH Janitor"); return 1; } }      // opening the download installs it, or updates it, and starts it
        string mark = Path.Combine(home, "quit.txt"); if (a.Contains("--start")) { try { if (File.Exists(mark) && File.ReadAllText(mark) == Session()) return 0; } catch (IOException) { } } bool first; var one = new Mutex(true, "Local\\VHJanitor", out first); bool y; var show = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\VHJanitorShow", out y); var end = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\VHJanitorQuit", out y); if (!first) { if (!a.Contains("--start")) show.Set(); return 0; }
        try { File.Delete(mark); } catch (IOException) { }
        var core = new Core(home, root, quick, apps); SetProcessShutdownParameters(0x3FF, 0);      // told about a shutdown before other apps, so frozen ones are awake in time to save
        core.Start(); var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; app.DispatcherUnhandledException += (o, e) => { core.Log(e.Exception); core.Note = "Something went wrong: " + e.Exception.Message; e.Handled = true; }; AppDomain.CurrentDomain.UnhandledException += (o, e) => Problem(home, (Exception)e.ExceptionObject);
        ChangeWindowMessageFilter(RegisterWindowMessageW("TaskbarCreated"), 1);      // lets Explorer say it restarted, so the icon by the clock comes back
        Icon on = Draw(true), off = Draw(false); Ui ui = null; 
        var tray = new Forms.NotifyIcon { Icon = core.St.on ? on : off, Text = "VH Janitor", Visible = true };
        Action open = () => { if (ui == null) { ui = new Ui(core, Imaging.CreateBitmapSourceFromHIcon(on.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions())); if (Installed) { ui.Starts = Starts; ui.Startup = Startup; } ui.Win.StateChanged += (o, e) => { if (ui != null && ui.Win.WindowState == WindowState.Minimized && ui.Win.OwnedWindows.Count == 0) ui.Win.Close(); };      // closing or minimizing leaves it in the system tray
                ui.Win.Closed += (o, e) => { ui = null; app.Dispatcher.BeginInvoke(new Action(() => { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }), System.Windows.Threading.DispatcherPriority.ApplicationIdle); };      // the window is really gone while the app waits by the clock, which frees its memory
            } ui.Win.Show(); if (ui.Win.WindowState == WindowState.Minimized) ui.Win.WindowState = WindowState.Normal; ui.Win.Activate(); };
        Action quit = () => { try { File.WriteAllText(mark, Session()); } catch (IOException) { } app.Shutdown(); };
        tray.MouseClick += (o, e) => { if (e.Button == Forms.MouseButtons.Left) open(); }; var menu = new Forms.ContextMenuStrip(); menu.Items.Add("Open VH Janitor", null, (o, e) => open()); menu.Items.Add("Wake all apps", null, (o, e) => core.WakeAll()); menu.Items.Add("Quit until next sign-in", null, (o, e) => quit()); tray.ContextMenuStrip = menu;
        var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; t.Tick += (o, e) => { if (show.WaitOne(0)) open(); if (end.WaitOne(0)) quit(); var i = core.St.on ? on : off; if (tray.Icon != i) tray.Icon = i; }; t.Start();
        if (!a.Contains("--start")) open(); app.SessionEnding += (o, e) => core.Quit(); int code = app.Run(); tray.Visible = false; core.Quit(); GC.KeepAlive(one); return code;
    }
}
}
