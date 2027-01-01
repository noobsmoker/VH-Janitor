// What the app decides: when to work, what to work on, and what it has done. Fixed rules, no network code.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Janitor {
class Settings {
    public bool on, fz = true, sw = true, learn = true, dup, seenDups, pause; public int days = 30, nap = 30, speed = 5; public string theme = "night"; public long cleaned;
    public List<string> groups = new List<string> { "text", "media", "design" }; public Dictionary<string, string> apps = new Dictionary<string, string>(); public List<string> hands = new List<string>(), leave = new List<string>();      // hands: files a person put back, so they are left alone. leave: folders where nothing is shrunk or removed
}
class Item { public int id; public string k, name, r, path; public long v, disk; public List<string> paths = new List<string>(); public List<long> ids = new List<long>(); public DateTime t; public bool gone; }
class Job { public string k = "", name = "", step = ""; public double part; }
class Pair { public string keep, extra; public long size; }
class Found { public long size, free, save, low, high, copies; public Dictionary<string, long> types = new Dictionary<string, long>(); public List<object[]> files = new List<object[]>(); public List<List<string>> same = new List<List<string>>(); public List<long> sameSize = new List<long>(); public DateTime when; }
class Group { public string id, name, note; public string[] ext; }

// The worker is a second copy of this program with the lowest priority and a hard limit on processor use. If the app stops, Windows stops it too.
class Hand : IDisposable {
    [DllImport("kernel32")] static extern IntPtr CreateJobObjectW(IntPtr a, IntPtr n); [DllImport("kernel32", SetLastError = true)] static extern bool SetInformationJobObject(IntPtr j, int c, byte[] b, int n); [DllImport("kernel32", SetLastError = true)] static extern bool AssignProcessToJobObject(IntPtr j, IntPtr p);
    readonly Process p; readonly IntPtr job; readonly BlockingCollection<string> lines = new BlockingCollection<string>(); readonly StreamWriter w; int cap = -1;
    public Hand(string home) {
        p = Process.Start(new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location, "--work \"" + home + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, StandardOutputEncoding = new UTF8Encoding(false) });
        job = CreateJobObjectW(IntPtr.Zero, IntPtr.Zero); var b = new byte[144]; b[17] = 0x20; if (!SetInformationJobObject(job, 9, b, 144) || !AssignProcessToJobObject(job, p.Handle)) { p.Kill(); throw new InvalidOperationException("the worker can't be limited"); }
        Cap(100); w = new StreamWriter(p.StandardInput.BaseStream, new UTF8Encoding(false)) { AutoFlush = true }; var t = new Thread(() => { try { string s; while ((s = p.StandardOutput.ReadLine()) != null) lines.Add(s); } catch (Exception) { } lines.CompleteAdding(); }) { IsBackground = true }; t.Start();
    }
    public int Id { get { return p.Id; } }
    public void Cap(int n) { if (n == cap) return; cap = n; var b = new byte[8]; b[0] = 5; BitConverter.GetBytes(n).CopyTo(b, 4); SetInformationJobObject(job, 15, b, 8); }      // hundredths of a percent of the whole processor
    public void Stop() { try { w.WriteLine("stop"); } catch (IOException) { } }
    // Sends one order and passes each answer on until it is finished. False means the worker died.
    public bool Ask(string order, Action<string[]> got, Action tick) {
        try { w.WriteLine(order); } catch (IOException) { return false; }
        while (true) { string s; if (lines.TryTake(out s, 200)) { if (s == "end") return true; got(s.Split('\t')); } else if (lines.IsCompleted) return false; tick(); }
    }
    public void Dispose() { try { w.WriteLine("quit"); if (!p.WaitForExit(500)) p.Kill(); } catch (Exception) { } P.CloseHandle(job); p.Dispose(); }
}

class Core {
    public static readonly bool Lab = Environment.UserName == "WDAGUtilityAccount";      // Windows Sandbox, where the tests may use their own folders and a faster clock
    public static readonly Group[] Groups = {
        new Group { id = "text", name = "Documents, text and data", note = "Text, logs, spreadsheets saved as text, web pages, code and older Office files", ext = ".txt .log .csv .tsv .json .jsonl .xml .html .htm .css .js .ts .py .c .cpp .h .cs .java .sql .md .rtf .doc .xls .ppt .srt .tex .ipynb .yaml .yml".Split(' ') },
        new Group { id = "media", name = "Uncompressed pictures and sound", note = "BMP, TIFF, Photoshop, SVG and WAV. Not JPEG, MP3 or video, which are already compressed", ext = ".bmp .tif .tiff .psd .psb .svg .eps .tga .dds .exr .hdr .wav .aif .aiff".Split(' ') },
        new Group { id = "design", name = "3D and design files", note = "Blender, CAD and 3D models", ext = ".blend .fbx .obj .stl .ply .dae .dwg .dxf .step .stp .3ds .max .ai .gltf".Split(' ') },
        new Group { id = "games", name = "Game data", note = "Large game files. Levels may load slightly slower", ext = ".bsa .pak .ba2 .vpk .wad .forge .rpf .assets .bundle .uasset .umap .bank".Split(' ') },
        new Group { id = "programs", name = "Programs and their parts", note = "Often saves the most. The first start may be slightly slower", ext = ".exe .dll .pyd .so .lib .pdb .node .ocx .jar .pyc .a .o".Split(' ') } };
    public readonly string Home; public readonly string Root; public readonly bool Quick; public readonly object Gate = new object(); public Settings St; public List<Item> Hist = new List<Item>(); readonly Dictionary<string, Rec> recs = new Dictionary<string, Rec>(StringComparer.Ordinal);
    public Job Now = new Job(); public string Note = ""; public volatile string Next = ""; public Found Seen; public volatile bool Watching; public long Back; public Watch W; public Learn Habits; public List<Pair> Review; public bool Undoing; readonly AppList list; Thread loop, watch; volatile bool quit; readonly AutoResetEvent bell = new AutoResetEvent(false); readonly ConcurrentQueue<Action> asked = new ConcurrentQueue<Action>(); volatile bool stopUndo;
    List<KeyValuePair<string, long>> todo = new List<KeyValuePair<string, long>>(), old = new List<KeyValuePair<string, long>>();      // old: not opened for about six months, so worth Windows' strongest setting. Done after the rest
    List<Pair> pairs = new List<Pair>(); Hand hand; DateTime handUsed; bool wantScan, byHand; int nextId = 1; public int WorkerId { get { var h = hand; return h == null ? 0 : h.Id; } }
    string F(string n) { return Path.Combine(Home, n); }
    public Core(string home, string root, bool quick, string apps) {
        Home = home; Root = root; Quick = quick && Lab; Directory.CreateDirectory(home); St = Json.Load<Settings>(F("settings.json")) ?? new Settings(); if (St.groups == null) St.groups = new List<string>(); if (St.apps == null) St.apps = new Dictionary<string, string>(); if (St.hands == null) St.hands = new List<string>(); if (St.leave == null) St.leave = new List<string>(); St.leave.RemoveAll(string.IsNullOrWhiteSpace); St.days = Math.Max(1, St.days); St.nap = Math.Max(5, Math.Min(240, St.nap)); St.speed = St.speed == 16 ? 10 : St.speed == 8 ? 5 : St.speed == 3 ? 1 : Math.Max(1, Math.Min(10, St.speed));      // 16, 8 and 3 were the earlier limits
        Hist = Json.Load<List<Item>>(F("history.json")) ?? new List<Item>(); Hist.RemoveAll(i => i == null || i.paths == null || i.ids == null || i.k == "freeze" || i.k == "slow"); nextId = Hist.Count == 0 ? 1 : Hist.Max(i => i.id) + 1; list = new AppList(apps); Habits = new Learn(F("habits.json"), new Sorter(Program.Resource("sorter.json"))); Seen = Json.Load<Found>(F("found.json")); if (Seen != null && (Seen.types == null || Seen.same == null || Seen.sameSize == null || Seen.same.Count != Seen.sameSize.Count || Seen.same.Contains(null))) Seen = null; LoadJournal();
    }
    public void Start() { loop = new Thread(Loop) { IsBackground = true }; loop.Start(); if (St.on) { wantScan = true; StartWatch(); } }
    public void Save() {
        lock (Gate) try {
            if (Hist.Count > 400) { var old = new HashSet<Item>(Hist.Skip(400).Where(i => i.k != "clean" || i.gone)); St.cleaned += old.Where(i => i.k == "clean").Sum(i => i.v); Hist.RemoveAll(old.Contains); }      // copies still in the Recycle Bin always stay listed, so they can be put back
            Json.Save(F("settings.json"), St); Json.Save(F("history.json"), Hist);
        } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException || e is System.ComponentModel.Win32Exception)) throw; Log(e); Note = "Your settings couldn't be saved: " + e.Message; }      // a full drive must not stop the app that could free it
    }
    public string[] Types { get { return Groups.Where(g => St.groups.Contains(g.id)).SelectMany(g => g.ext).ToArray(); } }
    public string Drive { get { return Path.GetPathRoot(Root ?? Environment.GetFolderPath(Environment.SpecialFolder.Windows)); } }
    static bool On(string p, string drive) { return drive == null || p != null && p.StartsWith(drive, StringComparison.OrdinalIgnoreCase); }      // null means every drive
    public long SavedOn(string drive) { lock (Gate) return recs.Values.Where(r => On(r.p, drive)).Sum(r => Math.Max(0, r.size - r.disk)); } public long Saved { get { return SavedOn(null); } } public int Count { get { lock (Gate) return recs.Count; } }
    public long Waiting(string drive) { lock (Gate) return Hist.Where(i => i.k == "clean" && !i.gone && On(i.path, drive)).Sum(i => i.disk); }
    public long Cleaned(string drive) { lock (Gate) return St.cleaned + Hist.Where(i => i.k == "clean" && On(i.path, drive)).Sum(i => i.gone ? i.v : i.v - i.disk); }

    void LoadJournal() {      // the disk decides whether a file is still shrunk, not the journal
        string f = F("journal.jsonl"); if (!File.Exists(f)) return; var l = new Dictionary<string, Rec>(StringComparer.Ordinal);
        foreach (var s in File.ReadAllLines(f)) try { var o = Json.In<Dictionary<string, object>>(s); var r = new Rec { p = (string)o["p"], id = Convert.ToInt64(o["id"]), size = Convert.ToInt64(o["size"]), disk = Convert.ToInt64(o["disk"]), k = o.ContainsKey("k") ? Convert.ToInt32(o["k"]) : 0 }; l[r.p] = r; } catch (Exception) { }      // "undo" lines count too: they are written before the swap, so a sudden stop can leave that file still shrunk. A line cut short is skipped
        foreach (var r in l.Values) { string at = Engine.Find(r.p, r.id), p = at ?? r.p; if (p.IndexOf("\\$Recycle.Bin\\", StringComparison.OrdinalIgnoreCase) >= 0) continue; try { long n = new FileInfo(Engine.Lp(p)).Length, d = Engine.OnDisk(p); if (d < n) recs[p] = new Rec { p = p, id = at != null ? r.id : Engine.IdAt(p), size = n, disk = d, k = r.k }; } catch (Exception) { if (!Directory.Exists(Path.GetPathRoot(p)) || Engine.There(p)) recs[p] = r; } }      // on a drive that is unplugged or locked: keep the record for when it is back
        var has = new HashSet<long>(Hist.Where(i => i.k == "shrink").SelectMany(i => i.ids)); var lost = recs.Values.Where(r => !has.Contains(r.id)).ToList(); if (lost.Count > 0) Add("shrink", lost.Count == 1 ? Path.GetFileName(lost[0].p) : lost.Count.ToString("N0") + " files shrunk earlier", lost.Sum(r => r.size - r.disk), lost);      // a sudden stop can lose the list on screen, never the record
        try { Json.Write(f, string.Concat(recs.Values.Select(r => Json.Out(new Dictionary<string, object> { { "a", "shrink" }, { "p", r.p }, { "id", r.id }, { "size", r.size }, { "disk", r.disk }, { "k", r.k } }) + "\n"))); } catch (Exception e) { Log(e); }      // the longer list is still there and still right
    }

    // ---- what the person asks for ----
    void Do(Action a) { asked.Enqueue(a); var h = hand; if (h != null && !Undoing && !mine) h.Stop(); bell.Set(); } volatile bool mine;      // work the person asked for is never cut short by another click
    public string TurnOn(bool dup) { if (Types.Length == 0) return "Choose at least one kind of file in Settings first."; lock (Gate) { St.on = true; St.dup = dup; St.pause = false; Back = 0; } Save(); StartWatch(); Do(() => { wantScan = byHand = true; }); return null; }
    public void TurnOff(bool full) { lock (Gate) { St.on = false; Review = null; } Save(); StopWatch(); Do(() => { todo.Clear(); old.Clear(); pairs.Clear(); if (full) UndoAll(); }); }
    public void StopUndo() { stopUndo = true; var h = hand; if (h != null) h.Stop(); }
    public void SetDup(bool v) { lock (Gate) { St.dup = v; if (!v) Review = null; } Save(); Do(() => { pairs.Clear(); if (v) Pairs(); }); }
    public void SetFreeze(bool v) { lock (Gate) St.fz = v; Save(); var w = W; if (w != null) { w.DoFreeze = v; w.Recheck(); } } public void SetSlow(bool v) { lock (Gate) St.sw = v; Save(); var w = W; if (w != null) { w.DoSlow = v; w.Recheck(); } }
    public void SetLearn(bool v) { lock (Gate) St.learn = v; Save(); var w = W; if (w != null) { w.Auto = v; w.Recheck(); } } public void Forget() { Habits.Forget(); try { File.Delete(F("habits.json")); } catch (IOException) { } var w = W; if (w != null) w.Recheck(); }
    public void SetApp(string p, string c) { lock (Gate) { if (c == null) St.apps.Remove(p); else St.apps[p] = c; } Save(); var w = W; if (w != null) { lock (w.Choice) { if (c == null) w.Choice.Remove(p); else w.Choice[p] = c; } w.Recheck(); } }
    public void SetPause(bool v) { lock (Gate) St.pause = v; Save(); Do(() => { }); }      // the file in hand is put aside, whole, and tried again later
    public void SetSpeed(int v) { lock (Gate) St.speed = v; Save(); }      // percent of the whole processor. Taken up straight away, even in the middle of a file
    public void WakeApp(string p) { var w = W; if (w != null) w.WakeApp(p); } public void WakeAll() { var w = W; if (w != null) w.WakeAll(); }
    public void SetNap(int m) { lock (Gate) St.nap = m; Save(); if (W != null) { StopWatch(); StartWatch(); } } public void Rescan() { Do(() => wantScan = byHand = true); } public void SetGroups() { Save(); Do(() => { todo.Clear(); old.Clear(); wantScan = St.on; }); }
    bool Left(string p) { lock (Gate) return St.leave.Any(l => Scanner.Under(p, l)); }
    public void SetLeave(List<string> l) { lock (Gate) { St.leave = l; Review = null; } Save(); Do(() => { todo.Clear(); old.Clear(); Pairs(); wantScan = St.on; }); }      // work in hand is stopped first, and the lists are made again without these folders
    public void Approve(List<Pair> ok, bool all) { lock (Gate) { Review = null; if (all) St.seenDups = true; } Save(); Do(() => { pairs = ok; if (ok.Count == 0 && !all) Pairs(); }); }      // all: the whole list was shown. Otherwise the rest is shown next
    public void Undo(int id) {
        Item i; lock (Gate) i = Hist.FirstOrDefault(x => x.id == id); if (i == null) return; if (i.k == "freeze" || i.k == "slow") { var w = W; if (w != null) w.WakeApp(i.path); return; }
        Do(() => { lock (Gate) if (!Hist.Contains(i)) return; mine = true; Now = new Job { k = "undo", name = i.name, step = i.k == "clean" ? "Back where it was" : "Back to full size" }; try {
            if (i.k == "clean") { string bad = null; Send("restore\t" + i.r + "\t" + i.path, a => { if (a[0] == "no") bad = a[2]; }, null, 5000); if (bad != null) { Note = "That copy couldn't be put back: " + bad + "."; return; } lock (Gate) { St.hands.Add(i.path); Hist.Remove(i); } Full(new List<string> { i.path }); Save(); return; }
            var l = new List<string>(); for (int k = 0; k < i.paths.Count; k++) l.Add(Engine.Find(i.paths[k], i.ids[k]) ?? i.paths[k]); int left = Full(l); lock (Gate) { St.hands.AddRange(l); if (left == 0) Hist.Remove(i); } Note = left > 0 ? left + " of those files couldn't be put back yet. " + why : ""; Save();
        } finally { mine = false; Now = new Job(); } });
    }
    string why = "";
    int Full(List<string> l) {      // back to full size; returns how many are still shrunk
        for (int k = 0; k < l.Count; k += 64) { var part = l.Skip(k).Take(64).ToList(); Send("undo\t" + (1L << 28) + "\t" + string.Join("\t", part), a => { if (a[0] == "ok") lock (Gate) recs.Remove(part[int.Parse(a[1])]); else if (a[0] == "no") { why = a[2]; if (a[2] == "already full size") lock (Gate) recs.Remove(part[int.Parse(a[1])]); } }, null, 5000); }
        lock (Gate) return l.Count(recs.ContainsKey);
    }
    public string Tight = "";
    // What the fullest drive would have to spare after returning its files to full size. Below zero: it doesn't fit. Each file briefly exists twice.
    public long Room(out long need) {
        List<Rec> l; lock (Gate) l = recs.Values.ToList(); need = l.Sum(r => r.size - r.disk); long least = long.MaxValue; Tight = Drive;
        foreach (var g in l.GroupBy(r => Path.GetPathRoot(r.p).ToUpperInvariant())) { long free; try { free = new DriveInfo(g.Key).AvailableFreeSpace; } catch (Exception) { continue; } long v = free - g.Sum(r => r.size - r.disk) - g.OrderByDescending(r => r.size).Take(64).Sum(r => r.size) - (1L << 28); if (v < least) { least = v; Tight = g.Key; } }      // a drive that isn't there can't be checked, and its files are left as they are
        return least == long.MaxValue ? new DriveInfo(Drive).AvailableFreeSpace : least;
    }
    void UndoAll() {
        long need; List<Rec> l; lock (Gate) l = recs.Values.OrderBy(r => r.size).ToList(); if (l.Count == 0) { Note = "Every file is already full size."; return; } if (Room(out need) < 0) { Note = "There isn't enough room on " + Tight.TrimEnd('\\') + " to return every file to full size. Free some space first."; return; }
        lock (Gate) { Undoing = true; Back = SavedOn(Drive); } stopUndo = false; double all = l.Sum(r => (double)r.size), done = 0; int left = 0;
        try {
            for (int k = 0; k < l.Count && !stopUndo && !quit; ) {
                var part = new List<Rec>(); long sum = 0; while (k < l.Count && part.Count < 64 && (part.Count == 0 || sum + l[k].size < 256L << 20)) { sum += l[k].size; part.Add(l[k++]); } Now = new Job { k = "undo", name = part.Count == 1 ? Path.GetFileName(part[0].p) : part.Count + " files", step = "Back to full size", part = done / all };
                bool ok = Send("undo\t" + (1L << 28) + "\t" + string.Join("\t", part.Select(r => r.p)), a => { if (a[0] == "ok" || (a[0] == "no" && a[2] == "already full size")) lock (Gate) recs.Remove(part[int.Parse(a[1])].p); else if (a[0] == "no" && a[2] != "stopped") { left++; why = a[2]; } }, null, 5000); done += sum; if (!ok) { why = "the work was interrupted"; lock (Gate) left += part.Count(r => recs.ContainsKey(r.p)); }
            }
            lock (Gate) Hist.RemoveAll(i => i.k == "shrink" && !i.paths.Any(recs.ContainsKey)); Note = stopUndo ? "Stopped. " + Count.ToString("N0") + " files are still shrunk and still open normally." : left > 0 ? left + " files couldn't be returned yet (" + why + "). They still open normally." : "Every file is back to full size.";
        } finally { lock (Gate) Undoing = false; Now = new Job(); Save(); }
    }

    // ---- apps ----
    public Watch Rules() { return new Watch(list, Home); }      // to look up the default for an app, without running anything
    void StartWatch() { if (W != null) return; W = new Watch(list, Home) { DoFreeze = St.fz, DoSlow = St.sw, Nap = Quick ? 6 : St.nap * 60, Calm = Quick ? 4 : 120, Told = Told, Habits = Habits, Auto = St.learn }; if (Quick) { var from = DateTime.Today; W.Clock = () => from.AddSeconds((DateTime.Now - from).TotalSeconds * 7200); } foreach (var x in St.apps) W.Choice[x.Key] = x.Value; var w = W; watch = new Thread(() => { while (!w.Quit) try { w.Run(); } catch (Exception e) { Log(e); Thread.Sleep(2000); } }) { IsBackground = true, Priority = ThreadPriority.AboveNormal }; watch.Start(); }
    void StopWatch() { var w = W; if (w == null) return; w.Quit = true; w.Recheck(); watch.Join(8000); W = null; lock (Gate) Hist.RemoveAll(i => i.k == "freeze" || i.k == "slow"); }
    public readonly List<string> Events = new List<string>();
    void Told(Asleep a, string what) { lock (Gate) { Events.Add(a.name + ": " + what); if (Events.Count > 500) Events.RemoveAt(0); if (Quick) try { File.AppendAllText(F("events.txt"), DateTime.Now.ToString("HH:mm:ss.fff") + "\t" + a.root + "\t" + a.path + "\t" + what + "\n"); } catch (IOException) { } if (what != "froze" && what != "slowed") return; string k = what == "froze" ? "freeze" : "slow"; Hist.RemoveAll(i => i.k == k && i.path == a.path); Hist.Insert(0, new Item { id = nextId++, k = k, name = a.name, path = a.path, v = a.mem, t = DateTime.UtcNow }); } }
    public void Log(Exception e) { try { var f = F("problems.txt"); if (File.Exists(f) && new FileInfo(f).Length > 1 << 20) File.Delete(f); File.AppendAllText(f, DateTime.Now + " " + e + "\r\n"); } catch (Exception) { } }

    // ---- when it may work ----
    [StructLayout(LayoutKind.Sequential)] struct Power { public byte ac, flag, life, saver; public int a, b; } [DllImport("kernel32")] static extern bool GetSystemPowerStatus(out Power p); [DllImport("kernel32")] static extern bool GetSystemTimes(out long i, out long k, out long u);
    long i0, t0; double others; DateTime at0;
    string Wait() {      // null when it may work, or why not
        if (St.pause) return "Paused"; if (Quick) return null; Power p; bool low; try { var d = new DriveInfo(Drive); low = d.AvailableFreeSpace < Math.Max(d.TotalSize / 10, 10L << 30); } catch (IOException) { return "The drive can't be read"; }
        if (GetSystemPowerStatus(out p) && p.ac == 0) return "Waiting for mains power"; if (!low && !Watching && P.Away() < 60) return "Waiting until you take a break";
        if ((DateTime.UtcNow - at0).TotalSeconds > .9) { long i, k, u; GetSystemTimes(out i, out k, out u); if (t0 != 0 && k + u > t0) others = 1 - (double)(i - i0) / (k + u - t0); i0 = i; t0 = k + u; at0 = DateTime.UtcNow; } return others > .5 ? "Waiting for other programs to finish" : null;
    }
    bool Send(string order, Action<string[]> got, string auto, int cap) {      // auto: may be interrupted when the person comes back
        if (hand == null) { hand = new Hand(Home); hand.Ask("recover", a => { }, () => { }); } hand.Cap(cap); bool told = false; DateTime sent = DateTime.UtcNow; string w = null; DateTime look = DateTime.UtcNow;
        bool ok = hand.Ask(order, got, () => { if (auto != null && !told) hand.Cap(St.speed * 100); if (auto != null && !told && (DateTime.UtcNow - look).TotalSeconds > .4) { look = DateTime.UtcNow; w = Wait(); if (w != null && w != "Waiting for other programs to finish" || !St.on || !asked.IsEmpty || quit) { told = true; hand.Stop(); hand.Cap(100); } } if (quit && !told) { told = true; hand.Stop(); } });
        handUsed = DateTime.UtcNow; if (!ok) { hand.Dispose(); hand = null; } return ok;
    }

    string LeaveList() { lock (Gate) return string.Join("|", St.leave); }      // no Windows path can contain that character
    void Scan() {
        wantScan = false; string f = F("scan.json"); try { File.Delete(f); } catch (IOException) { } Now = new Job { k = "scan", name = "Looking at your files", step = "Nothing is changed by this" };
        bool cut = false, ok = Send("scan\t" + (Root ?? "*") + "\t" + St.days + "\t" + f + "\t" + string.Join(" ", Types) + "\t" + LeaveList(), a => { if (a[0] == "at") { Now = new Job { k = "scan", name = a[1], step = "Nothing is changed by this", part = double.Parse(a[2], System.Globalization.CultureInfo.InvariantCulture) }; } else if (a[0] == "no" && a[2] == "stopped") cut = true; }, null, Quick ? 9000 : byHand ? 1000 : St.speed * 100); byHand &= cut; Now = new Job(); var s = Json.Load<Found>(f); if (cut) { wantScan = St.on; return; } if (!ok || s == null) { Note = "The scan didn't finish. It will try again later."; return; }
        s.when = DateTime.UtcNow; Seen = s; HashSet<string> no, hands; lock (Gate) { hands = new HashSet<string>(St.hands, StringComparer.OrdinalIgnoreCase); no = new HashSet<string>(recs.Values.Where(r => r.k > 0 || r.size > Engine.StrongMax).Select(r => r.p), StringComparer.OrdinalIgnoreCase); no.UnionWith(hands); } todo = new List<KeyValuePair<string, long>>(); old = new List<KeyValuePair<string, long>>();
        foreach (var x in s.files) { var f1 = new KeyValuePair<string, long>((string)x[0], Convert.ToInt64(x[1])); if (no.Contains(f1.Key) || Left(f1.Key)) continue; if (Convert.ToInt32(x[2]) == 1 && f1.Value <= Engine.StrongMax) old.Add(f1); else { lock (Gate) if (recs.ContainsKey(f1.Key)) continue; todo.Add(f1); } }      // one already shrunk the fast way is done again once it is old enough
        s.files = new List<object[]>(); Json.Save(F("found.json"), s); File.Delete(f); refused.Clear(); Pairs();
    }
    static bool Project(string p) { for (var d = Path.GetDirectoryName(p); d != null; d = Path.GetDirectoryName(d)) if (Directory.Exists(Path.Combine(d, ".git")) || File.Exists(Path.Combine(d, ".git"))) return true; return false; }
    static int Rank(string p) { string l = p.ToLowerInvariant(), n = Path.GetFileNameWithoutExtension(l); int r = 0; if (l.Contains("\\downloads\\") || l.Contains("\\temp\\")) r += 2; if (n.EndsWith("copy") || n.EndsWith(")") || n.Contains(" copy")) r += 3; return r; }      // the copy with the plainest name and place is kept
    readonly HashSet<string> refused = new HashSet<string>(StringComparer.OrdinalIgnoreCase);      // left alone this time, for a reason already shown
    void Pairs() {
        pairs = new List<Pair>(); if (!St.on || !St.dup || Seen == null) return; HashSet<string> no; lock (Gate) no = new HashSet<string>(St.hands, StringComparer.OrdinalIgnoreCase); var l = new List<Pair>();
        for (int i = 0; i < Seen.same.Count; i++) { var g = Seen.same[i].Where(p => File.Exists(p) && !no.Contains(p) && !refused.Contains(p) && !Left(p) && Engine.Removable(p) && !Project(p) && Path.GetDirectoryName(p).IndexOf("backup", StringComparison.OrdinalIgnoreCase) < 0).OrderBy(Rank).ThenBy(p => File.GetCreationTimeUtc(p)).ThenBy(p => p.Length).ToList(); for (int k = 1; k < g.Count; k++) l.Add(new Pair { keep = g[0], extra = g[k], size = Seen.sameSize[i] }); }
        if (l.Count == 0) return; if (St.seenDups) pairs = l; else lock (Gate) Review = l;      // the first time, the person sees the list before anything moves
    }
    static readonly string[] StepS = { "Make a copy", "Shrink the copy", "Check every byte", "Swap it in" }, StepD = { "Compare every byte", "Keep one copy", "Compress the extra copy", "Send it to the Recycle Bin" };
    void Shrink() {
        bool hard = todo.Count == 0; var todo_ = hard ? old : todo; var part = new List<string>(); long sum = 0; while (todo_.Count > 0 && part.Count < 64 && (part.Count == 0 || sum + todo_[0].Value < (hard ? 64L : 256L) << 20)) { sum += todo_[0].Value; part.Add(todo_[0].Key); todo_.RemoveAt(0); } var good = new List<Rec>(); var again = new HashSet<int>(); int n = part.Count, seen = 0;
        Next = Following(); Action<int, int> show = (i, s) => { Now = new Job { k = "shrink", name = Path.GetFileName(part[i]), step = hard && s == 1 ? "Shrink the copy, strongest setting" : StepS[s], part = n == 1 ? (s + .5) / 4 : Math.Min(.99, (s < 2 ? i * .6 : n * .6 + i * .4) / n) }; }; show(0, 0);
        Send((hard ? "harder\t" : "shrink\t") + (1L << 30) + "\t" + string.Join("\t", part), a => { int i = int.Parse(a[1]); if (a[0] == "at") show(i, int.Parse(a[2])); else if (a[0] == "ok") { var r = new Rec { p = part[i], size = long.Parse(a[2]), disk = long.Parse(a[3]), id = long.Parse(a[4]), k = hard ? 1 : 0 }; lock (Gate) { Rec was; if (recs.TryGetValue(r.p, out was)) Smaller(was, r); else good.Add(r); recs[r.p] = r; } seen++; } else if (a[0] == "no") { seen++; if (a[2] == "stopped") again.Add(i); if (hard && a[2] == "would not shrink") NoBetter(part[i]); if (a[2] == "not enough free space") Note = "Some files need more free space before they can be shrunk."; } }, "auto", St.speed * 100);
        for (int i = 0; i < n; i++) if (again.Contains(i)) todo_.Insert(0, new KeyValuePair<string, long>(part[i], sum / n));
        lock (Gate) { foreach (var r in good.Where(r => r.size >= 20 << 20)) Add("shrink", Path.GetFileName(r.p), r.size - r.disk, new List<Rec> { r }); var small = good.Where(r => r.size < 20 << 20).ToList(); if (small.Count > 0) Add("shrink", small.Count == 1 ? Path.GetFileName(small[0].p) : small.Count + " smaller files", small.Sum(r => r.size - r.disk), small); } if (good.Count > 0 || hard) Save(); Now = new Job();
    }
    string Following() { return pairs.Count > 0 ? Path.GetFileName(pairs[0].extra) : todo.Count > 0 ? Path.GetFileName(todo[0].Key) : old.Count > 0 ? Path.GetFileName(old[0].Key) : ""; }
    // A file shrunk before got smaller still: its line in the list grows, instead of the same file being listed twice.
    void Smaller(Rec was, Rec r) { long v = was.disk - r.disk; foreach (var i in Hist) if (i.k == "shrink") for (int j = 0; j < i.ids.Count; j++) if (i.ids[j] == was.id) { i.ids[j] = r.id; i.v += v; i.t = DateTime.UtcNow; Hist.Remove(i); Hist.Insert(0, i); return; } Add("shrink", Path.GetFileName(r.p), v, new List<Rec> { r }); }
    void NoBetter(string p) { lock (Gate) { Rec r; if (!recs.TryGetValue(p, out r)) return; r.k = 1; try { File.AppendAllText(F("journal.jsonl"), "\n" + Json.Out(new Dictionary<string, object> { { "a", "kept" }, { "p", r.p }, { "id", r.id }, { "size", r.size }, { "disk", r.disk }, { "k", 1 } }) + "\n"); } catch (IOException) { } } }      // remembered, so it isn't tried again at every scan
    void Add(string k, string name, long v, List<Rec> l) { Hist.Insert(0, new Item { id = nextId++, k = k, name = name, v = v, paths = l.Select(r => r.p).ToList(), ids = l.Select(r => r.id).ToList(), t = DateTime.UtcNow }); }
    void OnePair() {
        var q = pairs[0]; pairs.RemoveAt(0); Next = Following(); string n = Path.GetFileName(q.extra); Now = new Job { k = "clean", name = n, step = StepD[0] }; bool again = false;
        Send("same\t" + (1L << 28) + "\t" + q.keep + "\t" + q.extra, a => { if (a[0] == "at") { int s = int.Parse(a[2]); Now = new Job { k = "clean", name = n, step = StepD[s], part = (s + .5) / 4 }; } else if (a[0] == "ok") lock (Gate) { Hist.Insert(0, new Item { id = nextId++, k = "clean", name = n, path = q.extra, r = a[4], v = long.Parse(a[2]), disk = long.Parse(a[3]), t = DateTime.UtcNow }); recs.Remove(q.extra); } else if (a[0] == "no") { if (a[2] == "stopped") again = true; else { refused.Add(q.extra); Note = n + " was left alone: " + a[2] + "."; } } }, "auto", St.speed * 100);
        if (again) pairs.Insert(0, q); Now = new Job(); Save(); if (pairs.Count == 0 && !St.seenDups) Pairs();
    }
    void CheckBin() { bool ch = false; lock (Gate) foreach (var i in Hist.Where(i => i.k == "clean" && !i.gone).ToList()) if (!File.Exists(i.r) && Directory.Exists(Path.GetPathRoot(i.r))) { if (File.Exists(i.path)) { Hist.Remove(i); St.hands.Add(i.path); } else i.gone = true; ch = true; } if (ch) Save(); }      // restored by hand, or deleted by Windows
    void Loop() {
        DateTime bin = DateTime.MinValue;
        while (!quit) {
            try {
                Action a; while (asked.TryDequeue(out a)) { Note = ""; a(); } if ((DateTime.UtcNow - bin).TotalSeconds > (Quick ? 1 : 10)) { CheckBin(); bin = DateTime.UtcNow; }
                if (hand != null && (DateTime.UtcNow - handUsed).TotalSeconds > 45) { hand.Dispose(); hand = null; }      // an idle worker only takes up memory
                if (wantScan && !(St.on && St.pause)) { Scan(); continue; } if (St.on) {
                    if (Seen == null || (DateTime.UtcNow - Seen.when).TotalHours > 24 && P.Away() > 300) wantScan = true; bool any = pairs.Count > 0 || todo.Count > 0 || old.Count > 0; string w = any ? Wait() : null;
                    if (any && w == null) { if (pairs.Count > 0) OnePair(); else Shrink(); continue; } if (!any) Next = ""; Now = new Job { name = St.pause ? "Paused" : w ?? (Review != null ? "Waiting for you to check the duplicates" : "Up to date") };
                } else { Next = ""; Now = new Job { name = "App is off" }; }
            } catch (Exception e) { Log(e); Now = new Job(); if (hand != null) { hand.Dispose(); hand = null; } Thread.Sleep(1000); }
            bell.WaitOne(1000);
        }
        if (hand != null) hand.Dispose(); bell.Set();
    }
    public void Quit() { StopWatch(); quit = true; bell.Set(); var h = hand; if (h != null) h.Stop(); if (loop != null) loop.Join(5000); Save(); }

    // ---- the worker's side ----
    [DllImport("ntdll")] static extern byte RtlSetProcessPlaceholderCompatibilityMode(byte m);
    // Does Windows note when files are opened? If not, a program used every day looks untouched, so programs and games stay on the fast setting.
    static bool Tracked() { try { return (Convert.ToInt64(Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\FileSystem", "NtfsDisableLastAccessUpdate", 1)) & 1) == 0; } catch (Exception) { return false; } }
    public static int Work(string home) {
        try { RtlSetProcessPlaceholderCompatibilityMode(2); } catch (EntryPointNotFoundException) { }      // see OneDrive files as what they are, so they are left alone
        try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.Idle; P.SetPriorityClass(Process.GetCurrentProcess().Handle, 0x100000); } catch (Exception) { } Directory.CreateDirectory(home); Engine.Journal = Path.Combine(home, "journal.jsonl"); Engine.Pending = Path.Combine(home, "pending.txt");
        var u = new UTF8Encoding(false); var o = new StreamWriter(Console.OpenStandardOutput(), u) { AutoFlush = true }; var q = new BlockingCollection<string>(); Scanner scan = null; Action<string> say = s => { lock (o) o.WriteLine(s); };
        var t = new Thread(() => { var i = new StreamReader(Console.OpenStandardInput(), u); string s; while ((s = i.ReadLine()) != null) { if (s == "stop") { Engine.Stop = true; if (scan != null) scan.Stop = true; } else q.Add(s); } Environment.Exit(0); }) { IsBackground = true }; t.Start();
        Engine.Step = (i, s) => say("at\t" + i + "\t" + s); Func<string, string> clean = s => s.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ');
        while (true) {
            var a = q.Take().Split('\t'); Engine.Stop = false;
            try {
                if (a[0] == "quit") return 0; if (a[0] == "recover") say("ok\t0\t" + Engine.Recover());
                if (a[0] == "shrink" || a[0] == "harder" || a[0] == "undo") Engine.Run(a.Skip(2).ToList(), a[0] == "undo" ? (uint?)null : a[0] == "harder" ? Engine.Strong : Engine.Fast, long.Parse(a[1]), (i, r, why) => say(r == null ? "no\t" + i + "\t" + clean(why) : "ok\t" + i + "\t" + r.size + "\t" + r.disk + "\t" + r.id));
                if (a[0] == "same") { var r = Engine.Recycle(a[2], a[3], long.Parse(a[1])); say("ok\t0\t" + r["before"] + "\t" + r["disk"] + "\t" + r["r"]); } if (a[0] == "restore") { Engine.Restore(a[1], a[2]); say("ok\t0"); }
                if (a[0] == "sort" && Lab) { var s = a[1].Split('|'); say("ok\t0\t" + new Sorter(Program.Resource("sorter.json")).Safe(s[0], s[1], s[2]).ToString("R", System.Globalization.CultureInfo.InvariantCulture)); }
                if (a[0] == "replay" && Lab) say("ok\t0\t" + Learn.Replay(a[1]));
                if (a[0] == "scan") {
                    var types = new HashSet<string>(a[4].Split(' ')); var f = new Found(); var l = new List<KeyValuePair<string, long>>(); var aged = new HashSet<string>(); bool tracked = Tracked(); var busy = new HashSet<string>(Groups.Where(g => g.id == "games" || g.id == "programs").SelectMany(g => g.ext)); string mine = AppDomain.CurrentDomain.BaseDirectory; scan = new Scanner { Days = int.Parse(a[2]), Roots = a[1] == "*" ? null : new[] { a[1] }, Leave = a.Length > 5 ? a[5].Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries) : new string[0] };
                    scan.Want = (p, n, ext, long_) => { if (!types.Contains(ext) || p.StartsWith(mine, StringComparison.OrdinalIgnoreCase) || p.StartsWith(home, StringComparison.OrdinalIgnoreCase)) return; l.Add(new KeyValuePair<string, long>(p, n)); if (long_ && (tracked || !busy.Contains(ext))) aged.Add(p); if (l.Count > 120000) { l.Sort((x, y) => y.Value.CompareTo(x.Value)); l.RemoveRange(60000, l.Count - 60000); } };      // the largest first; the rest get their turn at the next scan
                    Report r = null; var th = new Thread(() => r = scan.Run()) { IsBackground = true }; th.Start(); while (!th.Join(500)) say("at\t" + scan.Step + "\t" + scan.Part.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)); if (r == null) throw new Skip("the scan failed"); if (r.stopped) throw new Skip("stopped");      // half a scan would miss files, so it is done again
                    foreach (var k in r.kinds) f.types[k.ext] = k.save; f.save = r.save; f.low = r.saveLow; f.high = r.saveHigh; f.copies = r.copyBytes; f.size = r.drives.Sum(d => d.size); f.free = r.drives.Sum(d => d.free); foreach (var c in r.copies) { f.same.Add(c.paths); f.sameSize.Add(c.size); } f.files = l.OrderByDescending(x => x.Value).Take(60000).Select(x => new object[] { x.Key, x.Value, aged.Contains(x.Key) ? 1 : 0 }).ToList(); Json.Save(a[3], f); scan = null; say("ok\t0");
                }
            } catch (Exception e) { say("no\t0\t" + clean(e.Message)); }
            say("end");
        }
    }
}
}
