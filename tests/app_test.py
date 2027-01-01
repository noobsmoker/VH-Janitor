# Tests the real app in Windows Sandbox by pressing its buttons. app_test.py <part>, as listed in run.ps1
import sys, os, json, time, hashlib, random, subprocess, shutil, glob, queue, threading, ctypes as C
from ctypes import wintypes as W
b = C.create_unicode_buffer(257); n = W.DWORD(257); C.windll.advapi32.GetUserNameW(b, C.byref(n))
if b.value != 'WDAGUtilityAccount': sys.exit('Refusing to run outside Windows Sandbox.')
part = sys.argv[1]; T = os.environ['RUNNER_TEMP'] + '\\w'; os.makedirs(T); EXE = os.path.abspath('VHJanitor.exe'); HOME = T + '\\home'; fails = []; rnd = random.Random(9); OLD = time.time() - 90 * 86400; k = C.WinDLL('kernel32', use_last_error=True); kids = []
def check(n, ok, i=''): print('PASS' if ok else 'FAIL', n, i, flush=True); ok or fails.append(n)
def sh(c): return subprocess.run(c, capture_output=True, text=True, errors='replace', shell=isinstance(c, str))
def until(f, secs, gap=.3):
    end = time.time() + secs
    while time.time() < end:
        if v := f(): return v
        time.sleep(gap)
k.GetCompressedFileSizeW.restype = W.DWORD
def disk(p): h = W.DWORD(); lo = k.GetCompressedFileSizeW(p, C.byref(h)); return h.value << 32 | lo
sha = lambda p: hashlib.sha256(open(p, 'rb').read()).hexdigest()
class Pipe:
    def __init__(s, c, **kw): s.p = subprocess.Popen(c, stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True, encoding='utf-8', **kw); kids.append(s.p); s.pid = s.p.pid; s.q = queue.Queue(); threading.Thread(target=lambda: [s.q.put(l.rstrip('\r\n')) for l in s.p.stdout], daemon=True).start(); assert s.get(90) == 'ready', c
    def get(s, t):
        try: return s.q.get(timeout=t)
        except queue.Empty: return None
    def ask(s, x, t=30): s.p.stdin.write(x + '\n'); s.p.stdin.flush(); return s.get(t)
ui = Pipe(['powershell', '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', 'app_ui.ps1']); app = None
def start(*a, wait=True):
    global app; app = subprocess.Popen([EXE, '--home', HOME, '--quick', *a]); ui.ask(f'app|{app.pid}'); return until(lambda: ui.ask('name|Free') not in ('none', None, ''), 60) if wait else True
def click(i): r = ui.ask('click|' + i); return r == 'ok' or print('  click', i, r)
def name(i): return ui.ask('name|' + i)
def there(i, t=10): return bool(until(lambda: ui.ask('state|' + i) != 'none', t))
def shot(n): return ui.ask(f'shot|C:\\out\\{part}-{n}.png')
def load(f):
    try: return json.load(open(f'{HOME}\\{f}.json', encoding='utf-8'))
    except (OSError, ValueError): return {} if f == 'settings' else []
def kill(): sh(['taskkill', '/f', '/pid', str(app.pid)]); app.wait(20)
def done():
    for f in glob.glob(HOME + '\\problems.txt'): print('  the app wrote down problems:', open(f, encoding='utf-8').read()[:3000]); fails.append('problems.txt')
    for p in kids: p.kill()
    app and app.poll() is None and kill(); print(f'SUMMARY {part}: failures', fails); sys.stdout.flush(); os._exit(bool(fails))
def settings(**kw): os.makedirs(HOME, exist_ok=True); json.dump({**dict(on=False, fz=True, sw=True, dup=False, days=30, nap=30, groups=['text', 'media', 'design'], apps={}, learn=False), **kw}, open(HOME + '\\settings.json', 'w'))
def drive(L, mb):
    open(T + '\\dp.txt', 'w').write(f'create vdisk file="{T}\\{L}.vhdx" maximum={mb} type=expandable\nattach vdisk\ncreate partition primary\nformat fs=ntfs quick\nassign letter={L}\n'); sh(['diskpart', '/s', T + '\\dp.txt']); sh('fltmc load wof'); sh(f'fltmc attach wof {L}:'); assert os.path.exists(L + ':\\'); return L + ':\\data'
k.CreateFileW.restype = C.c_void_p; k.CreateFileW.argtypes = [C.c_wchar_p, W.DWORD, W.DWORD, C.c_void_p, W.DWORD, W.DWORD, C.c_void_p]; k.CloseHandle.argtypes = [C.c_void_p]
k.SetFileTime.argtypes = [C.c_void_p] * 4
def age(p): v = C.c_ulonglong(int((OLD + 11644473600) * 1e7)); h = k.CreateFileW(p, 0x100, 7, None, 3, 0, None); assert k.SetFileTime(h, C.byref(v), None, C.byref(v)), p; k.CloseHandle(h)
def put(p, d, old=True): os.makedirs(os.path.dirname(p), exist_ok=True); open(p, 'wb').write(d); old and age(p); return p
def old(p, days, opened=None):      # sets when it was made, changed and last opened
    v, o = (C.c_ulonglong(int((time.time() - d * 86400 + 11644473600) * 1e7)) for d in (days, days if opened is None else opened)); h = k.CreateFileW(p, 0x100, 7, None, 3, 0, None); assert k.SetFileTime(h, C.byref(v), C.byref(o), C.byref(v)), p; k.CloseHandle(h); return p
def how(p):      # Windows' compression setting: 2 everyday, 1 strongest, None for a normal file
    e, v, n, b = W.BOOL(), W.DWORD(), W.DWORD(8), (W.DWORD * 2)(); return b[0] if C.windll.wofutil.WofIsExternalFile(C.c_wchar_p(p), C.byref(e), C.byref(v), b, C.byref(n)) == 0 and e.value else None
words = [bytes(rnd.choices(b'abcdefghijklmnopqrstuvwxyz', k=rnd.randint(2, 9))) for _ in range(3000)]; pool = b' '.join(rnd.choices(words, k=900000)); text = lambda n: (lambda a: (rnd.randbytes(8).hex().encode() + pool[a:] + pool * (n // len(pool) + 1))[:n])(rnd.randrange(len(pool)))
def run():
    if part == 'appfiles':
        R = drive('V', 3000); good = [put(f'{R}\\docs\\{i}.log', text(rnd.randint(30000, 900000))) for i in range(220)] + [put(f'{R}\\big\\{i}.csv', text(45 << 20)) for i in range(3)] + [put(f'{R}\\names\\日本語 ünï 🙂.txt', text(500000))]
        dll = put(R + '\\prog\\tool.dll', text(3000000)); young = put(R + '\\docs\\new.log', text(400000), False); jpg = [put(f'{R}\\pics\\{i}.jpg', rnd.randbytes(700000)) for i in range(5)]; ro = put(R + '\\docs\\readonly.txt', text(300000)); os.chmod(ro, 0o444); good.append(ro); busy = put(R + '\\docs\\busy.log', text(500000)); hold = k.CreateFileW(busy, 0xC0000000, 3, None, 3, 0, None)
        X, Y, Z = text(4000000), rnd.randbytes(3000000), rnd.randbytes(2500000); pairs = {}
        for d, e, c in (('photo', '.dat', X), ('clip', '.mp4', Y), ('keepboth', '.jpg', Z)): pairs[d] = put(f'{R}\\mine\\{d}{e}', c), put(f'{R}\\mine\\downloads\\{d} (1){e}', c)
        every = [os.path.join(d, f) for d, _, fs in os.walk(R) for f in fs]; was = {p: (sha(p), os.stat(p).st_mtime_ns, os.stat(p).st_birthtime_ns) for p in every if p != busy}; security = sh(['icacls', good[5]]).stdout
        def same(l, times=True): return [p for p in l if not os.path.exists(p) or sha(p) != was[p][0] or times and (os.stat(p).st_mtime_ns, os.stat(p).st_birthtime_ns) != was[p][1:]]
        left = lambda: [f for d, _, fs in os.walk(R) for f in fs if '.sstmp' in f]; small = lambda l: [p for p in l if disk(p) < os.path.getsize(p)]
        check('the window opens', start('--root', R)); shot('1-off'); check('nothing happens before it is turned on', name('Master') == 'Turn on VH Janitor' and not small(every), name('Free')); check('the switches wait for the app', ui.ask('state|Dup').startswith('False'))
        click('Look'); check('checking what could be saved changes nothing', bool(until(lambda: os.path.exists(HOME + '\\found.json'), 120)) and not small(every) and not same(was)); time.sleep(1); shot('2-checked')
        click('Master'); check('turning on asks first, with duplicates unticked', there('AlsoDup') and ui.ask('state|AlsoDup') == 'True Off', ui.ask('state|AlsoDup')); shot('3-confirm'); click('Ask1'); time.sleep(1); check('Cancel starts nothing', not load('settings').get('on') and not small(every))
        click('Master'); there('AlsoDup'); click('Ask0'); click('Pause'); ok = until(lambda: name('Job') == 'Paused', 20); time.sleep(4); check('paused straight after turning on, nothing is shrunk', bool(ok) and not small(good), name('Job')); click('Pause'); t = time.time(); first = until(lambda: len(small(good)) > 3, 45); assert first, 'nothing was shrunk'; kill(); time.sleep(.5); n1 = len(small(good)); check('stopped by force in the middle, every file is whole', bool(first) and not same(was), f'({n1} of {len(good)} shrunk by then)')
        # recreate being stopped in the instant between the log and the swap, once while shrinking and once while undoing
        f1 = next(p for p in good if p not in small(good)); f2 = small(good)[0]; t1, t2 = (f + '.' + '0123456789abcdef' + '.sstmp-7c1e40' for f in (f1, f2)); shutil.copy2(f1, t1); shutil.copy2(f2, t2); sh(['compact', '/c', '/exe:xpress8k', t1]); assert disk(t1) < os.path.getsize(t1) and disk(t2) >= os.path.getsize(t2)
        with open(HOME + '\\journal.jsonl', 'a', encoding='utf-8') as j: [j.write('\n' + json.dumps(dict(a=a, p=f, id=os.stat(t_).st_ino, size=os.path.getsize(f), disk=disk(t_), sha='')) + '\n') for a, f, t_ in (('shrink', f1, t1), ('undo', f2, t2))]
        with open(HOME + '\\pending.txt', 'a', encoding='utf-8') as j: j.write(f'\n{t1}\n{t2}\n')
        check('it starts again', start('--root', R)); shot('4-working'); until(lambda: name('LampWork') == 'Working', 30); click('Speed10'); time.sleep(.5); click('Pause'); ok = until(lambda: name('Job') == 'Paused', 15); time.sleep(1); a = len(small(good)); shot('4b-paused'); time.sleep(5); check('Pause stops the work', bool(ok) and a == len(small(good)) < len(good) and name('LampWork') == 'Paused', f'({a} of {len(good)} shrunk)'); check('with every file whole', not same(was)); check('the speed is remembered', load('settings').get('speed') == 10 and load('settings').get('pause')); click('Pause'); check('and finishes the job', bool(until(lambda: len(small(good)) == len(good), 160)), f'({len(small(good))} of {len(good)} in {time.time() - t:.0f} s)'); until(lambda: name('Job') == 'Up to date', 30); time.sleep(1); hp = [q.lower() for x in load('history') if x['k'] == 'shrink' for q in x['paths']]; check('stopped just before a swap, it never lists its own copy as your file', not any('.sstmp' in q for q in hp)); check('and still knows the file it had not finished undoing', f2.lower() in hp); print('  still full size:', [os.path.basename(p) for p in good if p not in small(good)][:8])
        check('every file is identical, with its dates', not same(was), str(same(was)[:3])); check('permissions are kept', sh(['icacls', good[5]]).stdout == security); check('no half-made copies are left', not left(), str(left()[:3])); check('unapproved, new and incompressible files are untouched', not small([dll, young] + jpg)); check('a file another program is writing to is left alone', disk(busy) >= 500000)
        real = sum(os.path.getsize(p) - disk(p) for p in small(every)); shown = name('Saved'); check('the saving shown is the real one', abs(float(shown.split()[0]) * (1e6 if 'MB' in shown else 1e9) - real) < 2e6, f'({shown} shown, {real / 1e6:.1f} MB real)'); time.sleep(1); ui.ask('max'); time.sleep(1); shot('5-done')
        check('duplicates were left alone while off', all(os.path.exists(p) for q in pairs.values() for p in q)); click('Dup'); ok = there('See', 60); check('the first time, it shows the list before moving anything', ok and all(os.path.exists(p) for q in pairs.values() for p in q)); click('See'); there('Pair0'); shot('6-duplicates'); names = [name(f'Pair{i}') for i in range(3)]; print('  list:', names); i = next(i for i, x in enumerate(names) if x.startswith('keepboth')); ui.ask(f'tick|Pair{i}'); click('Ask0')
        gone = lambda d: not os.path.exists(pairs[d][1]); check('approved copies go, the unticked one stays', bool(until(lambda: gone('photo') and gone('clip'), 60)) and not gone('keepboth')); check('one copy always stays, unchanged', not same([q[0] for q in pairs.values()])); until(lambda: len([x for x in load('history') if x['k'] == 'clean']) == 2, 20); h = {x['name']: x for x in load('history') if x['k'] == 'clean'}
        q = h.get('photo (1).dat'); check('the extra copy waits in the Recycle Bin', len(h) == 2 and all(os.path.exists(x['r']) for x in h.values()), str([x['r'] for x in h.values()])); check('it was compressed first', bool(q) and disk(q['r']) < 4000000 * .8, f'({q and disk(q["r"])} of 4000000)'); shot('7-in-bin')
        click(f'Undo{q["id"]}'); p = pairs['photo'][1]; check('Undo brings it back whole, in its place', bool(until(lambda: os.path.exists(p) and disk(p) >= 4000000, 30)) and not same([p])); click('Dup'); time.sleep(.5); click('Dup'); time.sleep(4); check('and it is not removed again', os.path.exists(p))
        c = h['clip (1).mp4']; sh(['powershell', '-NoProfile', '-Command', 'Clear-RecycleBin -DriveLetter V -Force']); check('emptying the bin is noticed', bool(until(lambda: any(x.get('gone') for x in load('history')), 30))); time.sleep(1); check('and Undo is then switched off', ui.ask(f'state|Undo{c["id"]}') == 'False', ui.ask(f'state|Undo{c["id"]}'))
        p = R + '\\big\\0.csv'; big = next((x for x in load('history') if x['k'] == 'shrink' and any(q.lower() == p.lower() for q in x['paths'])), None); check('work done before the forced stop can still be undone', bool(big)); print('  undoing', big['name']); click(f'Undo{big["id"]}'); check('Undo on a shrunk file makes it full size again', bool(until(lambda: not small(big['paths']), 60)) and not same([x for x in big['paths'] if x in was])); back = len(big['paths']); i = next(i for i, x in enumerate(good) if disk(x) < os.path.getsize(x)); mv = R + '\\docs\\renamed.log'; os.rename(good[i], mv); was[mv] = was.pop(good[i]); good[i] = mv; rest = len(small(good))
        kill(); start('--root', R); until(lambda: name('Job') == 'Up to date', 60); check('a file put back by hand is not shrunk again', disk(p) >= os.path.getsize(p)); check('still knows what it shrank after a restart', len(small(good)) == rest)
        click('Master'); check('turning off asks what to do with the files', there('Ask2')); shot('8-turn-off'); click('Ask1'); time.sleep(2); check('keeping them small changes nothing', len(small(good)) == rest and not load('settings').get('on')); check('Decompress all asks first', click('All') and there('Ask1')); shot('9-decompress'); click('Ask0'); time.sleep(.6); kill(); check('stopped in the middle of Decompress all, every file is whole', not same([x for x in was if os.path.exists(x)]), f'({len(small(good))} still small)')
        start('--root', R); click('All'); there('Ask1') and click('Ask0'); check('Decompress all returns every file, even a renamed one', bool(until(lambda: not small(good), 100)), str(small(good)[:3])); until(lambda: not name('Job').endswith('files'), 20); time.sleep(1.5); check('every file is identical at the end', not same([x for x in was if x != pairs['clip'][1]]), str(same([x for x in was if x != pairs['clip'][1]])[:3])); check('no half-made copies are left at the end', not left()); check('nothing is shrunk again afterwards', not small(good)); shot('10-back'); k.CloseHandle(hold)
    if part == 'appapps':
        d = T + '\\apps'; os.makedirs(d); [shutil.copy(p, d) for p in glob.glob(sys.base_prefix + '\\*.dll') + [sys.base_prefix + '\\python.exe']]; ed, wk = d + '\\editapp.exe', d + '\\chatapp.exe'; shutil.copy(d + '\\python.exe', ed); shutil.copy(d + '\\python.exe', wk); env = {**os.environ, 'PYTHONHOME': sys.base_prefix, 'PYTHONIOENCODING': 'utf-8'}; R = T + '\\empty'; os.makedirs(R); FA = os.path.abspath('freeze_app.py')
        e = Pipe([ed, FA, 'editor', 'unsaved words', 'EditOne', '360x200+20+20'], env=env); w = Pipe([wk, FA, 'worker', '40'], env=env); other = Pipe([sys.executable, FA, 'editor', 'x', 'Other', '360x200+420+20']); settings(apps={ed: 'freeze', wk: 'slow'}); k.GetPriorityClass.argtypes = [C.c_void_p]; k.OpenProcess.restype = C.c_void_p
        def pri(p): h = k.OpenProcess(0x1000, False, p); v = k.GetPriorityClass(h); k.CloseHandle(h); return v
        ev = lambda a, what: [l for l in open(HOME + '\\events.txt', encoding='utf-8') if l.split('\t')[1] == str(a.pid) and what in l] if os.path.exists(HOME + '\\events.txt') else []
        check('the window opens', start('--root', R)); click('Master'); there('AlsoDup'); click('Ask0'); check('an unused app is frozen', bool(until(lambda: ev(e, 'froze'), 60))); check('it really is paused', e.ask('text', 1) is None); check('an unused chat app is slowed', bool(until(lambda: ev(w, 'slowed'), 60)) and pri(w.pid) == 0x4000, hex(pri(w.pid))); check('a slowed app still answers', (w.ask('ping', 5) or '').isdigit()); time.sleep(1.5); print('  cards:', name('Fz'), '|', name('Sw')); shot('1-asleep')
        def froze(n): return until(lambda: len(ev(e, 'froze')) > n, 60)
        click('Fz'); t = time.time(); check('switching Frozen apps off wakes it, with its text', e.get(5) == 'unsaved words', f'({time.time() - t:.2f} s)'); check('the card says so', until(lambda: name('Fz') == 'Frozen apps, off', 5) is not None, name('Fz')); time.sleep(10); check('and it stays awake while off', e.ask('text', 3) == 'unsaved words'); click('Sw'); check('switching Slowed apps off gives full speed back', bool(until(lambda: pri(w.pid) == 0x20, 10)), hex(pri(w.pid))); click('Sw')
        n = len(ev(e, 'froze')); click('Fz'); check('switching it on again freezes it again', bool(froze(n)) and e.ask('text', 1) is None); u = C.windll.user32; n = len(ev(e, 'froze')); print('  list:', name('App0'), '|', name('App1')); click('App0'); check('its Wake button wakes it', e.get(5) == 'unsaved words'); froze(n); until(lambda: pri(w.pid) == 0x4000, 40); q = e.ask('text', 1) is None; n = len(ev(e, 'froze')); shot('2-resting'); click('WakeAll'); check('Wake all wakes both', q and e.get(5) == 'unsaved words' and bool(until(lambda: pri(w.pid) == 0x20, 10))); froze(n); e.ask('text', 1); h = u.FindWindowW(None, 'EditOne')
        class RC(C.Structure): _fields_ = [(x, C.c_long) for x in 'ltrb']
        rc = RC(); u.GetWindowRect(h, C.byref(rc)); other_h = u.FindWindowW(None, 'VH Janitor'); u.ShowWindow(other_h, 6); time.sleep(1.5); t = time.time(); x, y = (rc.l + rc.r) // 2, (rc.t + rc.b) // 2; u.mouse_event(0x8001, x * 65535 // (u.GetSystemMetrics(0) - 1), y * 65535 // (u.GetSystemMetrics(1) - 1), 0, 0); a = e.get(5); check('moving the mouse to it wakes it before a click', a == 'unsaved words', f'({(time.time() - t) * 1000:.0f} ms)'); u.mouse_event(0x8001, 65000, 30000, 0, 0); u.ShowWindow(other_h, 9)
        n = len(ev(e, 'froze')); froze(n); until(lambda: pri(w.pid) == 0x4000, 40); quiet = e.ask('text', 1) is None; kill(); t = time.time(); check('if the app is killed, frozen apps wake at once', quiet and e.get(5) == 'unsaved words', f'({(time.time() - t) * 1000:.0f} ms)'); check('a slowed app is still slowed, until', pri(w.pid) == 0x4000)
        settings(on=True, apps={}); start('--root', R); check('the next start puts its speed back', bool(until(lambda: pri(w.pid) == 0x20, 15)), hex(pri(w.pid))); time.sleep(12); check('apps nobody approved are left alone', e.ask('text', 3) == 'unsaved words' and pri(w.pid) == 0x20)
        settings(on=True, apps={ed: 'freeze', wk: 'slow'}); kill(); settings(on=True, apps={ed: 'freeze', wk: 'slow'}); start('--root', R); froze(len(ev(e, 'froze'))); until(lambda: pri(w.pid) == 0x4000, 40); q = e.ask('text', 1) is None; click('Master'); check('turning the app off puts everything back', q and e.get(8) == 'unsaved words' and bool(until(lambda: pri(w.pid) == 0x20, 10)))
        kill(); time.sleep(1)
        dl = T + '\\Downloads\\VHJanitor.exe'; os.makedirs(os.path.dirname(dl)); shutil.copy(EXE, dl); open(dl + ':Zone.Identifier', 'w').write('[ZoneTransfer]\nZoneId=3\n'); r = subprocess.run([dl], timeout=60).returncode; there_ = lambda: C.windll.user32.FindWindowW(None, 'VH Janitor')
        P_ = r'C:\Program Files\VH Janitor\VHJanitor.exe'; check('opening the download installs it and opens the app', r == 0 and bool(until(there_, 30))); check('without the download mark', os.path.exists(P_) and not os.path.exists(P_ + ':Zone.Identifier')); check('with a Start menu entry', os.path.exists(r'C:\ProgramData\Microsoft\Windows\Start Menu\Programs\VH Janitor.lnk')); ids = lambda: sh('tasklist /fi "imagename eq VHJanitor.exe" /fo csv /nh').stdout.split('"')[3::10]
        one = ids(); ui.ask(f'app|{one[0]}'); check('and it starts turned off', until(lambda: name('Master') == 'Turn on VH Janitor', 15), name('Master')); shot('installed'); r = subprocess.run([dl], timeout=60).returncode; check('opening it again updates it while it runs', r == 0 and bool(until(lambda: len(ids()) == 1 and ids() != one and there_(), 30)), f'(exit {r})')
        put_ = r'C:\Program Files\VH Janitor\VHJanitor.exe'; check('it installs', r == 0 and os.path.exists(put_), f'(exit {r})'); x = sh('schtasks /query /tn "VH Janitor" /xml').stdout; check('and is set to start with the computer', 'LogonTrigger' in x and '--start' in x); sh('schtasks /run /tn "VH Janitor"'); up = lambda: 'VHJanitor.exe' in sh('tasklist /fi "imagename eq VHJanitor.exe"').stdout; check('Windows can start it', bool(until(up, 30))); sec = sh('icacls C:\\ProgramData\\VHJanitor').stdout; check('only administrators can change its settings', 'Users' not in sec and 'Everyone' not in sec, ' '.join(sec.split())[:200])
        r = subprocess.run([put_, '--uninstall', '--quiet'], timeout=120).returncode; check('it uninstalls cleanly', r == 0 and bool(until(lambda: not os.path.exists(put_) and not up(), 30)) and 'VH Janitor' not in sh('schtasks /query').stdout, f'(exit {r})')
    if part == 'applooks':
        R = drive('W', 1500); [put(f'{R}\\{i}.csv', text(30 << 20)) for i in range(6)]; dup = text(5000000); [put(f'{R}\\{x}.dat', dup) for x in ('a', 'a (1)')]; settings(on=True, dup=True, seenDups=True); start('--root', R); until(lambda: name('Job') == 'Up to date', 200); print('  size', shot('x')); w_ = C.windll.user32; h_ = w_.FindWindowW(None, 'VH Janitor'); w_.MoveWindow(h_, 40, 10, 680, 740, True); time.sleep(1.5); shot('narrow'); w_.MoveWindow(h_, 40, 10, 1180, 620, True); time.sleep(2)
        pt = lambda i: float(open(f'{T}\\{i}').read())
        for th in ('Old Windows', 'Clear', 'Night console', 'Desk instrument'):
            click('Settings'); there('Kind_text'); th == 'Old Windows' and (check('Night console is the look a new user gets', ui.ask('chosen|Look') == 'Night console', ui.ask('chosen|Look')), shot('settings')); check(f'can switch to {th}', ui.ask(f'pick|Look|{th}') == 'ok'); time.sleep(.3); click('Ask0'); until(lambda: name('Free') not in ('none', ''), 10); ui.ask('max'); time.sleep(2.5); shot('look-' + th.split()[0].lower())
        # processor use of the app itself, with nothing to do: window open, then hidden
        class FT(C.Structure): _fields_ = [('v', C.c_ulonglong)]
        k.GetProcessTimes.argtypes = [C.c_void_p] * 5
        def cpu(): t = [C.c_ulonglong() for _ in range(4)]; k.GetProcessTimes(int(app._handle), *map(C.byref, t)); return (t[2].value + t[3].value) / 1e7
        def rate(s): a = cpu(); time.sleep(s); return (cpu() - a) / s * 100 / os.cpu_count()
        print(f'  window open: {rate(20):.2f}% of the processor'); h = C.windll.user32.FindWindowW(None, 'VH Janitor'); C.windll.user32.PostMessageW(h, 0x10, 0, 0); time.sleep(3); check('closing the window keeps it running', app.poll() is None); r = rate(45); check('waiting in the background is light', r < .1, f'({r:.3f}% of the processor)'); m = sh(['powershell', '-NoProfile', '-Command', f'(Get-Process -Id {app.pid}).PrivateMemorySize64/1MB']).stdout.strip(); print('  cores', os.cpu_count()); print('  memory after the window was opened and closed:', m, 'MB')
        time.sleep(1); app2 = subprocess.run([EXE, '--open'], timeout=30); check('opening it again brings the window back', app2.returncode == 0 and there('Free')); C.windll.user32.PostMessageW(C.windll.user32.FindWindowW(None, 'VH Janitor'), 0x112, 0xF020, 0); time.sleep(3); check('minimizing tucks it away too', app.poll() is None and not C.windll.user32.FindWindowW(None, 'VH Janitor')); subprocess.run([EXE, '--open'], timeout=30); check('and it opens again', there('Free')); kill(); settings(); start('--root', R); C.windll.user32.PostMessageW(C.windll.user32.FindWindowW(None, 'VH Janitor'), 0x10, 0, 0); time.sleep(2); shot('tray'); check('it stays in the tray when turned off', app.poll() is None); subprocess.run([EXE, '--open'], timeout=30); check('and opens from there', there('Free')); kill(); settings(on=True, dup=True, seenDups=True); start('--root', R, '--start', wait=False); time.sleep(20); m = sh(['powershell', '-NoProfile', '-Command', f'(Get-Process -Id {app.pid}).PrivateMemorySize64/1MB']).stdout.strip(); check('waiting takes under 50 MB of memory', float(m) < 50, m + ' MB')
class VT(C.Structure): _fields_ = [('id', W.DWORD), ('ven', C.c_ubyte * 16)]
def vdisk(do):    # takes effect at once, unlike the command-line tool
    vd = C.WinDLL('virtdisk'); t = VT(0, (C.c_ubyte * 16)()); h = C.c_void_p(); e = vd.OpenVirtualDisk(C.byref(t), T + '\\X.vhdx', 0x3F0000, 0, None, C.byref(h)); assert e == 0, e
    e = vd.DetachVirtualDisk(h, 0, 0) if do == 'off' else vd.AttachVirtualDisk(h, None, 4, 0, None, None); k.CloseHandle(h); assert e == 0, (do, e)
def off(): vdisk('off')
def on(): vdisk('on'); assert until(lambda: os.path.exists('X:\\data') or os.path.exists('X:\\'), 20, .05), 'the disk did not come back'; sh('fltmc attach wof X:')
def lost():        # the disk vanishes in the middle of work, with the app's own records on it too
    D = drive('X', 900); H = 'X:\\home'; off(); on(); fs = [put(f'{D}\\{i}.log', text(rnd.randint(50000, 900000))) for i in range(90)] + [put(f'{D}\\big{i}.csv', text(18 << 20)) for i in range(3)]; was = {p: sha(p) for p in fs};
    def work(order, cut):
        w = subprocess.Popen([EXE, '--work', H], stdin=subprocess.PIPE, stdout=subprocess.PIPE, encoding='utf-8'); out = []; go = threading.Event()
        def rd():
            for l in w.stdout:
                out.append(l.strip()); cut and out[-1].startswith('at') and out[-1].split('\t')[2] == cut[0] and sum(x.startswith('at') and x.split('\t')[2] == cut[0] for x in out) >= cut[1] and go.set()
                if out[-1] == 'end': go.set(); break
        t = threading.Thread(target=rd); t.start(); w.stdin.write(order + '\n'); w.stdin.flush()
        if cut is not None: go.wait(60); time.sleep(rnd.random() * (.004 if cut[0] == '3' else .05)); off(); mid = 'end' not in out; time.sleep(.3); w.kill()
        else: mid = False; t.join(90); w.kill()
        t.join(10); return mid, out
    cuts = {'shrink': 0, 'undo': 0, 'harder': 0}; bad = []; forgot = 0; steps = {}; end = time.time() + 480; turn = 0      # aims at each step in turn: 0 copy, 1 shrink, 2 check, 3 swap
    while time.time() < end and sum(cuts.values()) < 32:
        kind = min(cuts, key=cuts.get); send = lambda o, l: l and work(f'{o}\t{1 << 26}\t' + '\t'.join(l), None)      # each kind of work in turn, on files made ready for it
        if kind == 'shrink': send('undo', [p for p in fs if how(p)])
        else: send('undo', [p for p in fs if how(p) == 1]); send('shrink', [p for p in fs if not how(p)])
        l = list(fs)
        rnd.shuffle(l); mid, out = work(f'{kind}\t{1 << 26}\t' + '\t'.join(l), ('0123'[turn % 4], rnd.randrange(1, 12))); turn += 1; at = [x.split('\t')[2] for x in out if x.startswith('at')]
        on()
        if mid: cuts[kind] += 1; steps[at[-1] if at else '-'] = steps.get(at[-1] if at else '-', 0) + 1
        for p in fs:
            try: ok = sha(p) == was[p]
            except OSError: ok = False
            ok or bad.append((kind, p))
        work('recover', None); j = {}
        for x in open(H + '\\journal.jsonl', encoding='utf-8', errors='replace') if os.path.exists(H + '\\journal.jsonl') else []:      # cut off before the first swap: no log yet, and nothing may be shrunk
            try: y = json.loads(x); j[y['p'].lower()] = y['a']
            except ValueError: pass
        forgot += sum(1 for p in fs if disk(p) < os.path.getsize(p) and p.lower() not in j)
    global HOME; HOME = H; real = sum(os.path.getsize(p) - disk(p) for p in fs if disk(p) < os.path.getsize(p)); start('--root', D); shown = name('Saved'); check('and the app itself still counts them all', abs(float(shown.split()[0]) * (1e6 if 'MB' in shown else 1e9) - real) < 1.1e6, f'({shown} shown, {real / 1e6:.1f} MB real)'); kill()
    n = sum(cuts.values()); check('no file is damaged when the disk vanishes', n >= 20 and not bad, f'({n} interruptions {cuts}, by step {steps}, damaged {len(bad)} {bad[:3]})'); check('it never forgets a file it shrank', forgot == 0, f'({forgot})'); ls = glob.glob(D + '\\*.sstmp*'); there_ = [p for p in ls if os.path.exists(p)]; check('half-made copies are cleaned up', not there_, str(len(there_)))
    if ls:      # names in the folder list with no file behind them: the pulled disk's own damage, which Windows' repair clears
        def why(p): k.GetFileAttributesW.argtypes = [C.c_wchar_p]; C.set_last_error(0); a = k.GetFileAttributesW(p); return a, C.get_last_error()
        print('  leftover names', [(os.path.basename(p), why(p)) for p in ls]); r = sh(['chkdsk', 'X:', '/f', '/x']); print('  repair', r.returncode, ' | '.join(x.strip() for x in r.stdout.splitlines() if x.strip())[-900:]); on_ = until(lambda: os.path.exists(D), 20); left = glob.glob(D + '\\*.sstmp*'); print('  after', on_, [(os.path.basename(p), why(p)) for p in left]); check('names without a file were the disk\'s own damage, and Windows repairs it', not left, f'({len(ls)} before, {len(left)} after)'); check('every file is still whole after the repair', all(sha(p) == was[p] for p in fs))
def strong():      # files nobody has opened for about six months get Windows' strongest setting
    R = drive('V', 2600); F = {}
    for i in range(12): F[old(put(f'{R}\\old\\{i}.log', text(rnd.randint(200000, 900000))), 400)] = 1
    for i in range(6): F[old(put(f'{R}\\recent\\{i}.log', text(400000)), 90)] = 2
    opened = old(put(R + '\\old\\opened.log', text(700000)), 400, 20); F[opened] = 2; tool = old(put(R + '\\old\\tool.dll', text(900000)), 400); F[tool] = 1; huge = old(put(R + '\\old\\huge.csv', text(300 << 20)), 400); F[huge] = 2; flat = old(put(R + '\\recent\\flat.log', b'\0' * 300000), 90); F[flat] = 2
    meta = lambda p: (os.stat(p).st_mtime_ns, os.stat(p).st_birthtime_ns); dates = {p: meta(p) for p in F}; kept = {}
    for p in F: a = os.stat(p).st_atime; d = (time.time() - os.path.getmtime(p)) / 86400; kept[p] = sha(p); old(p, d, (time.time() - a) / 86400); dates[p] = meta(p)      # reading it counts as opening it, so the times go back
    whole = lambda: [p for p in F if sha(p) != kept[p] or meta(p) != dates[p]]; left = lambda: [f for d, _, fs in os.walk(R) for f in fs if '.sstmp' in f]; settings(on=True, fz=False, sw=False, speed=10, groups=['text', 'programs'])
    pics = [old(put(f'{R}\\pics\\{i}.bmp', text(3000000)), 90) for i in range(2)]      # only looked at: this kind isn't ticked, and being the same size their contents are compared
    idle = lambda s: until(lambda: name('Job') == 'Up to date', s, .5); check('the window opens', start('--root', R)); time.sleep(3); ok = until(lambda: all(how(p) for p in F), 200, 1); idle(60); got = {os.path.basename(p): how(p) for p in F if how(p) != F[p]}
    check('old files get the strongest setting, and recent, recently opened and very large ones the everyday one', bool(ok) and not got, str(got))
    days = [(time.time() - os.stat(p).st_atime) / 86400 for p in [p for p in F if 'recent' in p] + pics]; check('our own reading does not count as someone opening it', min(days) > 80, f'({min(days):.0f} days)')
    check('every file is identical, with its dates', not whole(), str(whole()[:3])); check('no half-made copies are left', not left())
    # time passes: the ones shrunk the everyday way are now old
    rec = [p for p in F if 'recent' in p]; kill(); time.sleep(.5); [old(p, 400) for p in rec]; dates.update({p: meta(p) for p in rec}); a = {p: disk(p) for p in rec}; n = len(load('history')); v0 = sum(x['v'] for x in load('history'))
    start('--root', R); time.sleep(3); ok = until(lambda: all(how(p) == 1 for p in rec if p != flat), 90, 1); idle(60); time.sleep(1); b_ = {p: disk(p) for p in rec}; check('files shrunk before are shrunk further once they are old', bool(ok) and all(b_[p] < a[p] for p in rec if p != flat), f'({sum(a.values()) / 1e6:.2f} to {sum(b_.values()) / 1e6:.2f} MB)')
    h = load('history'); real = sum(os.path.getsize(p) - disk(p) for p in F); check('without being listed twice, and the totals add up', len(h) == n and abs(sum(x['v'] for x in h) - real) < 5000, f'({n} lines, then {len(h)}; {v0 / 1e6:.2f} then {sum(x["v"] for x in h) / 1e6:.2f} MB listed, {real / 1e6:.2f} MB real)'); shown = name('Saved'); check('the saving shown is the real one', abs(float(shown.split()[0]) * (1e6 if 'MB' in shown else 1e9) - real) < 2e6, f'({shown}, {real / 1e6:.1f} MB real)')
    tries = lambda: sum('"kept"' in l for l in open(HOME + '\\journal.jsonl', encoding='utf-8')); print('  one that can barely shrink further: setting', how(flat), disk(flat), 'bytes, noted', tries(), 'time(s)'); m = os.stat(flat).st_ino; kill(); start('--root', R); time.sleep(3); idle(60); check('one that gains nothing is not tried again', os.stat(flat).st_ino == m and tries() == 0, f'({tries()})')
    # stopped by force in the middle, again and again
    hit = 0
    for i in range(8):
        app.poll() is None and kill(); time.sleep(.3); more = [old(put(f'{R}\\again{i}\\{j}.log', text(900000)), 400) for j in range(40)]
        for p in more: F[p] = 1; kept[p] = sha(p); old(p, 400); dates[p] = meta(p)
        start('--root', R, wait=False); seen = until(left, 30, .01); time.sleep(rnd.random() * 1.2); kill(); hit += bool(seen) and not all(how(p) for p in more)
    time.sleep(.5); check('stopped by force in the middle, every file is whole', hit >= 4 and not whole(), f'({hit} of 8 stopped part-way, {whole()[:3]})')
    start('--root', R); time.sleep(3); until(lambda: all(how(p) for p in F), 120, 1); idle(60); check('and the work is finished afterwards', all(how(p) for p in F) and not left()); click('All'); there('Ask1') and click('Ask0'); check('Decompress all returns every file to full size', bool(until(lambda: not any(how(p) for p in F), 200, 1)) and not whole(), str([p for p in F if how(p)][:3]))
def leave():       # folders the person wants left alone
    R = drive('V', 2600); K = R + '\\keep'; f = lambda d, n=6: [put(f'{R}\\{d}\\{i}.log', text(rnd.randint(200000, 700000))) for i in range(n)]; work, kept, near = f('work'), f('keep') + f('keep\\deep\\er'), f('keepsake')
    X, Y, Z = (rnd.randbytes(1500000) for _ in range(3)); two = lambda a, b, c: (put(f'{R}\\{a}', c), put(f'{R}\\{b}', c)); gone, mixed, both = two('work\\x.dat', 'work\\x copy.dat', X), two('work\\y.dat', 'keep\\y copy.dat', Y), two('keep\\z.dat', 'keep\\z copy.dat', Z)
    was = {p: sha(p) for p in [*work, *kept, *near, *gone, *mixed, *both]}; small = lambda l: [p for p in l if os.path.exists(p) and disk(p) < os.path.getsize(p)]; idle = lambda: until(lambda: name('Job') == 'Up to date', 60, .5); left = lambda: [q for d, _, fs in os.walk(R) for q in fs if '.sstmp' in q]; here = lambda l: all(map(os.path.exists, l))
    settings(on=True, dup=True, seenDups=True, fz=False, sw=False, speed=10, leave=[K.upper()]); check('the window opens', start('--root', R)); ok = until(lambda: len(small(work + near)) == 12 and not os.path.exists(gone[1]), 90, .5); idle(); time.sleep(2)
    check('files elsewhere are shrunk, even in a folder whose name starts the same', bool(ok), f'({len(small(work + near))} of 12)'); check('nothing in the folder, or in folders inside it, is shrunk', not small(kept)); check('no duplicate in it is removed, and it is not used to remove one elsewhere', here(mixed + both))
    kill(); late = [put(f'{R}\\late\\{i}.csv', text(30 << 20)) for i in range(14)]; was.update({p: sha(p) for p in late}); S_ = load('settings'); S_['speed'] = 1; json.dump(S_, open(HOME + '\\settings.json', 'w')); start('--root', R); busy = until(left, 60, .05)
    click('Settings'); there('AddFolder'); check('Settings lists the folder', name('Unleave0') == 'Remove ' + K.upper(), name('Unleave0')); click('AddFolder'); time.sleep(2); shot('choose'); at = ui.ask('where|OK'); print('  OK button at', at); C.windll.user32.SetCursorPos(*map(int, at.split())); time.sleep(.3); C.windll.user32.mouse_event(2, 0, 0, 0, 0); C.windll.user32.mouse_event(4, 0, 0, 0, 0); ok = there('Unleave1'); check('a folder can be added with the Windows folder chooser', ok and name('Unleave1') == 'Remove ' + R, name('Unleave1')); shot('settings'); click('Ask0'); stopped = until(lambda: not left() and name('Job') == 'Up to date', 40, .2); n = len(small(late)); time.sleep(6)
    check('adding a folder stops work already under way in it', bool(busy and stopped) and len(small(late)) == n < 14 and not left(), f'({n} of 14 shrunk, {name("Job")})'); check('it is remembered', [q.lower() for q in load('settings')['leave']] == [K.lower(), R.lower()], str(load('settings')['leave']))
    click('Settings'); there('Unleave1'); click('Unleave1'); time.sleep(.3); click('Ask1'); time.sleep(.5); check('Cancel changes nothing', len(load('settings')['leave']) == 2); click('Settings'); there('Unleave1'); click('Unleave1'); time.sleep(.3); click('Unleave0'); check('both can be removed', bool(until(lambda: ui.ask('state|Unleave0') == 'none', 5))); click('Ask0'); time.sleep(.5); click('Speed10')
    ok = until(lambda: len(small(kept + late)) == len(kept + late) and sum(map(os.path.exists, mixed)) == 1 and sum(map(os.path.exists, both)) == 1, 150, 1); check('then the work carries on there', bool(ok), f'({len(small(kept + late))} of {len(kept + late)})'); idle(); check('every file is whole', not [p for p in was if os.path.exists(p) and sha(p) != was[p]] and not left())
def light():       # at normal speed, turned on, waiting by the clock
    global app; R = T + '\\none'; os.makedirs(R); settings(learn=True, on=True); app = subprocess.Popen([EXE, '--home', HOME, '--root', R, '--start']); time.sleep(25); k.GetProcessTimes.argtypes = [C.c_void_p] * 5
    def cpu(): t = [C.c_ulonglong() for _ in range(4)]; k.GetProcessTimes(int(app._handle), *map(C.byref, t)); return (t[2].value + t[3].value) / 1e7
    a = cpu(); time.sleep(90); v = (cpu() - a) / 90 * 100; check('waiting uses under 0.1% of the processor', v / os.cpu_count() < .1 and app.poll() is None, f'({v:.2f}% of one core, {v / os.cpu_count():.3f}% of the whole processor)')
def scan():        # the scan itself: finds the right files and copies, estimates honestly, changes nothing
    R = drive('V', 1500); elig = [put(f'{R}\\logs\\{i}.log', text(rnd.randint(20000, 900000))) for i in range(80)] + [put(f'{R}\\mixed\\half.csv', text(9000000) + rnd.randbytes(9000000)), put(f'{R}\\names\\日本語 файл 🙂.txt', text(300000))]
    A, B = rnd.randbytes(5000000), rnd.randbytes(3000000); want = [{put(f'{R}\\copies\\a1.jpg', A), put(f'{R}\\copies\\sub\\a2.jpg', A), put(f'{R}\\other\\a3.jpg', A)}, {put(f'{R}\\copies\\b1.mp4', B), put(f'{R}\\other\\b2.mp4', B)}]
    E = bytearray(rnd.randbytes(4000000)); put(f'{R}\\near\\1.dat', bytes(E)); E[2000000] ^= 1; put(f'{R}\\near\\2.dat', bytes(E)); h1 = put(f'{R}\\near\\h1.dat', rnd.randbytes(6000000)); os.link(h1, f'{R}\\near\\h2.dat')
    out = [put(f'{R}\\skip\\{n}', text(2000000)) for n in ('disk.vhdx', 'mail.pst', 'live.sqlite')] + [put(f'{R}\\skip\\system.txt', text(2000000)), put(f'{R}\\skip\\cloud.txt', text(2500000)), put(f'{R}\\skip\\new.txt', text(400000), False)]; sh(['attrib', '+s', out[3]]); k.SetFileAttributesW(out[4], 0x1080); sh(['cmd', '/c', 'mklink', '/J', R + '\\loop', R])
    def state(): return {p: (os.stat(p).st_size, os.stat(p).st_mtime_ns, os.stat(p).st_file_attributes, sha(p)) for d, ds, fs in os.walk(R) for p in ([ds.remove('loop')] if 'loop' in ds else []) + [os.path.join(d, f) for f in fs] if p}
    was = state(); w = subprocess.Popen([EXE, '--work', HOME], stdin=subprocess.PIPE, stdout=subprocess.PIPE, encoding='utf-8'); say = lambda o: (w.stdin.write(o + '\n'), w.stdin.flush(), next(x for x in w.stdout if x.strip() == 'end')); say(f'scan\t{R}\t30\t{HOME}\\s.json\t.log .csv .txt .vhdx .pst .sqlite'); r = load('s')
    check('it finds exactly the files that may be shrunk', {f[0] for f in r['files']} == set(elig), str({f[0] for f in r['files']} ^ set(elig))[:300]); check('it finds the exact copies and nothing else', sorted(map(sorted, r['same'])) == sorted(map(sorted, want))); check('nothing changed', state() == was, f'({len(was)} files)')
    est = r['types']; guess = est.get('.log', 0) + est.get('.csv', 0) + est.get('.txt', 0); say('shrink\t' + str(1 << 26) + '\t' + '\t'.join(elig)); real = sum(os.path.getsize(p) - disk(p) for p in elig if disk(p) < os.path.getsize(p)); w.kill(); check('the estimate is within 10% of what Windows really saves', real > 1e6 and abs(guess - real) < real * .1, f'({guess / 1e6:.1f} MB estimated, {real / 1e6:.1f} MB real)')
def speed():       # each limit in turn, on work that lasts: processor used, true speed, and how long another program is kept from saving
    global app; n = os.cpu_count(); R = drive('V', 5000); k.GetProcessTimes.argtypes = [C.c_void_p] * 5; k.OpenProcess.restype = C.c_void_p
    find = lambda: [int(x) for x in sh(['powershell', '-NoProfile', '-Command', "(Get-CimInstance Win32_Process | ? { $_.Name -eq 'VHJanitor.exe' -and $_.CommandLine -match '--work' }).ProcessId"]).stdout.split()]; find()      # slow the first time, so not while measuring
    for v, big in ((1, 40), (5, 40), (10, 40)):
        D = f'{R}\\s{v}'; busy = [put(f'{D}\\{i}.log', text(rnd.randint(300000, 900000))) for i in range(6)]; one = text(30 << 20); fs = [put(f'{D}\\big{i}.csv', b'%016d' % i + one[16:]) for i in range(big)]; total = sum(map(os.path.getsize, fs)); settings(on=True, speed=v); start('--root', D); worst = [0.0]; go = [True]
        def poke():          # keeps trying to open the files for writing, as a program saving them would
            since = {}
            while go[0]:
                for p in busy:
                    try: open(p, 'r+b').close(); t0 = since.pop(p, None); worst[0] = max(worst[0], time.time() - t0) if t0 else worst[0]
                    except OSError: since.setdefault(p, time.time())
                time.sleep(.005)
        until(lambda: name('Job') not in ('Looking at your files', 'Looking for exact copies', 'Up to date', None, 'none'), 60, .1)
        w = find()
        if not w: check(f'{v}%: the worker is running', False); kill(); continue
        h = k.OpenProcess(0x1000, False, w[0])
        def cpu(): t = [C.c_ulonglong() for _ in range(4)]; k.GetProcessTimes(h, *map(C.byref, t)); return (t[2].value + t[3].value) / 1e7
        def life(): t = [C.c_ulonglong() for _ in range(4)]; k.GetProcessTimes(h, *map(C.byref, t)); return (t[2].value + t[3].value) / 1e7 / (time.time() + 11644473600 - t[0].value / 1e7) / n * 100      # since it started, so nothing is missed
        early = not all(disk(p) < os.path.getsize(p) for p in fs); check(f'{v}%: the measurement began in time', early); threading.Thread(target=poke, daemon=True).start(); a, t = cpu(), time.time(); done = until(lambda: all(disk(p) < os.path.getsize(p) for p in fs), 110, .25); el = time.time() - t; used = (cpu() - a) / el / n * 100; go[0] = False; whole = life()
        check(f'{v}%: stays within its limit', 0 < used < v * 1.15 + .1 and whole < v * 1.15 + .1, f'({used:.2f}% of the processor, {whole:.2f}% since the worker started, {n} cores, ' + (f'{total / 1e6:.0f} MB in {el:.0f} s, {total / 1e6 / el:.1f} MB a second' if done else f'{total / 1e6:.0f} MB not finished in {el:.0f} s') + f', a save waited at most {worst[0]:.2f} s)'); kill(); time.sleep(.5); shutil.rmtree(D)
def person(r, days=70, plain=False):      # a made-up person: when the computer is on, and which apps are used in each hour
    from datetime import datetime, timedelta
    t0 = datetime(2026, 3, 2); wake, bed = r.randint(6, 9), r.randint(20, 23); apps = []
    for i in range(r.randint(8, 16)):
        kind = r.choice(['work', 'work', 'evening', 'weekend', 'daily', 'rare', 'rare', 'burst']); at = r.randint(wake, bed); apps.append(dict(n=f'C:\\Apps\\a{i}.exe', kind='any' if plain else kind, at=at, len=r.randint(1, 4), p=r.uniform(.45, .9), day=r.randrange(7), turn=r.randint(25, 45) if r.random() < .25 else 999))
    lines = []; on = {}
    for h in range(days * 24):
        t = t0 + timedelta(hours=h); d, wk = h // 24, t.weekday() >= 5
        if not wake <= t.hour <= bed or r.random() < (.35 if wk else .12): on = {}; continue
        now = {}
        for a in apps:
            at = (a['at'] + (5 if d > a['turn'] else 0)) % 24; near = 0 <= t.hour - at < a['len']; q = {'work': .75 * a['p'] if not wk and 9 <= t.hour < 17 else .01, 'evening': a['p'] if near and t.hour > 15 else .01, 'weekend': a['p'] if wk and near else .01, 'daily': a['p'] if near else .02, 'rare': .012, 'burst': .03, 'any': .12}[a['kind']]
            if a['n'] in on and a['kind'] != 'any': q = max(q, .5 if a['kind'] in ('burst', 'work') else .3)      # people carry on with what they were doing
            if r.random() < q: now[a['n']] = 1
        on = now; lines.append('\t'.join([str((t - datetime(1, 1, 1)) // timedelta(microseconds=1) * 10), *now]))
    return lines
def learn():
    w = subprocess.Popen([EXE, '--work', T + '\\w'], stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True, encoding='utf-8')
    def ask(x):
        w.stdin.write(x + '\n'); w.stdin.flush()
        while (l := w.stdout.readline()):
            if l.startswith('ok\t'): return l.rstrip('\n').split('\t', 2)[2]
    far = max(abs(float(ask('sort\t' + q)) - v) for q, v in json.load(open('sorter_check.json', encoding='utf-8'))); check('the app sorter gives the same answers as in training', far < 1e-6, f'(furthest apart {far:.1e})')
    who = ['the hour before', 'habit counts', 'decision tree', 'neural network']
    for title, plain, seeds in (('people with routines', False, range(100, 130)), ('people with no pattern at all', True, range(200, 210))):
        tot = [[0] * 4 for _ in who]; best = [0] * 4; loss = [0] * 4; right = 0; t0 = time.time()
        for sd in seeds:
            open(T + '\\p.txt', 'w').write('\n'.join(person(random.Random(sd), plain=plain))); r = json.loads(ask('replay\t' + T + '\\p.txt')); best[r['best']] += 1; ls = [x['loss'] for x in r['score']]; right += r['best'] == 0 or ls[r['best']] < ls[0]
            for i, x in enumerate(r['score']): tot[i] = [a + x[q] for a, q in zip(tot[i], ('hit', 'miss', 'alarm', 'quiet'))]; loss[i] += ls[i] / len(seeds)
        print(f'  {title}: {len(seeds)} people, 70 days each, {time.time() - t0:.0f} s')
        for i, n in enumerate(who): h, m, a, q = tot[i]; print(f'    {n}: foresaw {h} of {h + m} uses ({h / (h + m):.0%}), {a} false alarms ({a / max(1, a + h):.0%} of its calls), error {loss[i]:.1f}, chosen for {best[i]}')
        if not plain: check('learning beats the simple rule for most people', sum(best[1:]) >= .8 * len(seeds), str(best))
        else: check('with nothing to learn, it changes nothing', best[0] >= .9 * len(seeds), str(best))
    w.kill()
STAND = r"""using System; using System.Net; using System.Net.Sockets; using System.Reflection; using System.Windows.Forms; using System.Drawing;
[assembly: AssemblyTitle("NAME")] [assembly: AssemblyCompany("MAKER")]
static class A { [STAThread] static void Main(string[] a) { if (a[2] != "0") new TcpListener(IPAddress.Loopback, int.Parse(a[2])).Start(); var f = new Form { Text = "NAME", StartPosition = FormStartPosition.Manual, Location = new Point(int.Parse(a[0]), int.Parse(a[1])), Size = new Size(230, 150) }; f.Controls.Add(new TextBox { Multiline = true, Dock = DockStyle.Fill, Text = "unsaved words" }); Application.Run(f); } }"""
def trust():        # a day passes in 12 seconds here, so a week of watching takes about a minute and a half
    u = C.windll.user32; csc = r'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'; d = T + '\\programs'; os.makedirs(d); R = T + '\\empty'; os.makedirs(R); A = {}
    for i, (key, n, mk, port) in enumerate((('good', 'Fern Image Editor', 'Fern Works', 0), ('undo', 'Fern Photo Viewer', 'Fern Works', 0), ('net', 'Fern Drawing Editor', 'Fern Works', 5599), ('back', 'Fern Backup Agent', 'Fern Works', 0), ('odd', 'Zorbl', 'Zorbl Inc', 0), ('anon', 'Fern Text Editor', '', 0))):
        p = f'{d}\\{key}.exe'; open(T + '\\a.cs', 'w').write(STAND.replace('NAME', n).replace('MAKER', mk)); r = sh([csc, '/nologo', '/target:winexe', '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll', '/out:' + p, T + '\\a.cs']); assert os.path.exists(p), r.stdout; q = subprocess.Popen([p, str(10 + i % 4 * 240), str(420 + i // 4 * 155), str(port)]); kids.append(q); A[key] = dict(pid=q.pid, path=p, x=125 + i % 4 * 240, y=505 + i // 4 * 155, n=n)
    other = Pipe([sys.executable, 'freeze_app.py', 'editor', 'x', 'Other', '200x120+760+590']); time.sleep(1.5); HW = {q: u.FindWindowW(None, a['n']) for q, a in A.items()}
    def evs(key=None): return [l.rstrip('\n').split('\t') for l in open(HOME + '\\events.txt', encoding='utf-8') if key is None or l.split('\t')[1] == str(A[key]['pid'])] if os.path.exists(HOME + '\\events.txt') else []
    said = lambda key, what: sum(what == e[3] or e[3].startswith(what) for e in evs(key))
    def alive(key): r = C.c_size_t(); return bool(u.SendMessageTimeoutW(C.c_void_p(HW[key]), 0, 0, 0, 2, 400, C.byref(r)))
    def go(x, y, click=True):
        u.mouse_event(0x8001, x * 65535 // (u.GetSystemMetrics(0) - 1), y * 65535 // (u.GetSystemMetrics(1) - 1), 0, 0); time.sleep(.25)
        if click: u.mouse_event(2, 0, 0, 0, 0); time.sleep(.05); u.mouse_event(4, 0, 0, 0, 0)
    def use(key): go(A[key]['x'], A[key]['y']); time.sleep(1.2); go(860, 660)
    settings(on=True, learn=True); check('the window opens', start('--root', R)); w_ = u.FindWindowW(None, 'VH Janitor'); u.MoveWindow(w_, 10, 0, 1000, 415, True); t0 = time.time(); time.sleep(1); use('good')
    while time.time() - t0 < 70: use(random.choice(list(A))); time.sleep(5)
    check('while it is still watching, nothing is rested', not [e for e in evs() if e[3] in ('slowed', 'froze')], str(evs()[-3:])); H = lambda key: next((v for q, v in (load('habits') or {'apps': {}})['apps'].items() if q.lower() == A[key]['path'].lower()), {})
    t1 = time.time(); first = {}
    def watch(key, what, secs, busy=('good',)):
        end = time.time() + secs; n = said(key, what)
        while time.time() < end:
            for b_ in busy: use(b_)
            t = time.time()
            while time.time() - t < 6.5:
                if said(key, what) > n: return True
                time.sleep(.2)
        return False
    check('after a week it slows an app that looks safe', watch('good', 'slowed', 60), f'({time.time() - t0:.0f} s in)'); check('but does not freeze it yet', not said('good', 'froze')); until(lambda: said('undo', 'slowed') and said('net', 'slowed'), 30)
    for _ in range(2):      # the person presses Speed up, which counts against it
        until(lambda: any(u'Speed up' in (name(f'App{i}') or '') and 'Photo Viewer' in name(f'App{i}') for i in range(6)), 115, 1); i = next((i for i in range(6) if 'Photo Viewer' in (name(f'App{i}') or '')), None); i is not None and click(f'App{i}'); time.sleep(1.5); break
    b_ = H('undo'); check('pressing Speed up sends that app back to being watched', said('undo', 'full speed: you asked') == 1, str(evs('undo')[-2:])); m = said('undo', 'slowed')
    check('five good rests over three days earn short freezes', said('good', 'earned the next step') or watch('good', 'earned the next step', 110), f'({time.time() - t0:.0f} s in)'); check('it was only slowed until then', not said('good', 'froze')); go(860, 660)
    ok = until(lambda: said('good', 'froze'), 40, .05); check('then it is frozen for a short time', bool(ok) and not alive('good')); check('and woken again by itself', bool(until(lambda: said('good', 'woke: short freeze over'), 15)) and bool(until(lambda: alive('good') or None, 3)))
    check('five good short freezes earn normal freezing', bool(until(lambda: said('good', 'earned the next step') >= 2, 100)), f'({time.time() - t0:.0f} s in)'); n = said('good', 'froze'); until(lambda: said('good', 'froze') > n, 40); time.sleep(6); check('which lasts until it is needed', not alive('good')); shot('asleep'); t = time.time(); go(A['good']['x'], A['good']['y'], False); ok = until(lambda: alive('good'), 5, .02); check('and it still wakes as the mouse arrives', bool(ok), f'({(time.time() - t) * 1000:.0f} ms with the mouse move)'); go(860, 660)
    check('an app holding a network connection is slowed, never frozen', said('net', 'slowed') > 0 and not said('net', 'froze')); check('a backup program is left alone', not evs('back') and alive('back'), str(evs('back')[-2:])); check('an app it cannot place is left alone', not evs('odd'), str(evs('odd')[-2:])); check('an app that hides its maker is left alone', not evs('anon'), str(evs('anon')[-2:])); check('the app sent back was not frozen', not said('undo', 'froze'), str(evs('undo')[-3:]))
    n = said('good', 'froze'); until(lambda: said('good', 'froze') > n, 40, .02); go(A['good']['x'], A['good']['y']); check('needing it straight after a freeze costs it a step', bool(until(lambda: said('good', 'needed too soon'), 6)), str([e[3] for e in evs('good')[-3:]])); go(860, 660)
    click('Settings'); there('Learn'); shot('settings'); print('  summary:', name('Learned')); click('Ask1'); kill(); time.sleep(1); check('nothing stays frozen when the app is killed', all(alive(q) for q in A)); print('  size of what it learned:', os.path.getsize(HOME + '\\habits.json'))
def samples():      # sample files and apps, for trying the app and for the pictures in docs
    global apps
    R = drive('V', 3000); wav = lambda n: b''.join(int(9000 * ((i // 40 % 2) * 2 - 1) * (1 - i % 4000 / 4000)).to_bytes(2, 'little', signed=True) for i in range(20000)) * (n // 40000)
    for n in ('Sales 2023', 'Sales 2024', 'Customer export', 'Website visits', 'Survey answers', 'Stock list'): put(f'{R}\\Documents\\{n}.csv', text(rnd.randint(18, 34) << 20))
    for n in ('Interview recording', 'Podcast draft', 'Rain sounds'): put(f'{R}\\Music\\{n}.wav', wav(rnd.randint(25, 45) << 20))
    for i in range(160): put(f'{R}\\Logs\\app-{i:03}.log', text(rnd.randint(50000, 900000)))
    for i in range(12): put(f'{R}\\Pictures\\Holiday {i + 1}.jpg', rnd.randbytes(3000000))
    for n, d in (('Contract scan.tif', text(24 << 20)), ('Beach video.mp4', rnd.randbytes(30 << 20)), ('Old backup.dat', text(16 << 20))): a, e = n.rsplit('.', 1); put(f'{R}\\Documents\\{n}', d); put(f'{R}\\Downloads\\{a} (1).{e}', d)
    d = T + '\\apps'; os.makedirs(d); [shutil.copy(p, d) for p in glob.glob(sys.base_prefix + '\\*.dll')]; env = {**os.environ, 'PYTHONHOME': sys.base_prefix, 'PYTHONIOENCODING': 'utf-8'}; FA = os.path.abspath('freeze_app.py'); pick = {}; k.BeginUpdateResourceW.restype = C.c_void_p; k.EndUpdateResourceW.argtypes = [C.c_void_p, W.BOOL]
    for n, mode, a in (('Sample notes', 'freeze', ['editor', 'Type here. Leave this window alone for a few seconds and VH Janitor freezes it. Move the mouse over it to wake it.', 'Sample notes', '360x190+20+560']), ('Sample drawing', 'freeze', ['editor', 'Another sample app to freeze and wake.', 'Sample drawing', '360x190+400+560']), ('Sample chat', 'slow', ['worker', '40'])):
        p = f'{d}\\{n}.exe'; shutil.copy(sys.base_prefix + '\\python.exe', p); h = k.BeginUpdateResourceW(p, True); k.EndUpdateResourceW(h, False); pick[p] = mode; Pipe([p, FA, *a], env=env)
    apps = pick; return R
def live():        # not a test: leaves the app open for a person to try, until the sandbox is closed
    R = samples(); settings(apps=apps); check('the window opens', start('--root', R)); w_ = C.windll.user32; w_.MoveWindow(w_.FindWindowW(None, 'VH Janitor'), 170, 5, 1180, 620, True); time.sleep(2); shot('ready'); open(r'C:\out\live.txt', 'w').write('ready\n')
    while True:
        time.sleep(2)
        if app.poll() is not None: start('--root', R)
def pictures():     # not a test: takes the pictures in docs/
    R = samples(); w_ = C.windll.user32; place = lambda: w_.MoveWindow(w_.FindWindowW(None, 'VH Janitor'), 170, 5, 1180, 620, True); settings(on=False, apps=apps, speed=10); start('--root', R); place(); time.sleep(4); shot('off')
    click('Master'); there('AlsoDup'); time.sleep(.6); shot('confirm'); click('Ask0'); until(lambda: name('Saved') not in ('0.0 GB', 'none') and name('Job') not in ('Up to date', 'none'), 60); time.sleep(3); shot('working')
    until(lambda: name('Job') == 'Up to date', 240, 1); click('Dup'); there('See', 60); click('See'); there('Pair0'); time.sleep(.6); shot('duplicates'); click('Ask0'); until(lambda: len([x for x in load('history') if x['k'] == 'clean']) == 3, 60)
    u = C.windll.user32; u.SetCursorPos(1500, 700); until(lambda: name('App2') != 'none', 120); time.sleep(6); shot('window')
    click('Settings'); time.sleep(1.5); shot('settings')
    for th in ('Old Windows', 'Clear', 'Desk instrument', 'Night console'):
        there('Kind_text', 2) or click('Settings'); there('Kind_text'); ui.ask(f'pick|Look|{th}'); time.sleep(.3); click('Ask0'); until(lambda: name('Free') not in ('none', ''), 10); place(); time.sleep(3); shot('look-' + th.split()[0].lower())
    check('pictures taken', True)
def edge():      # awkward files, awkward moments, damaged records. Uses drives R: and S:. Register as 'appedge'
    global HOME
    D = drive('R', 1200); H = T + '\\edgehome'; L = lambda p: '\\\\?\\' + p      # python uses L(p), the app gets plain p
    adv = C.WinDLL('advapi32', use_last_error=True); adv.GetFileSecurityW.argtypes = [C.c_wchar_p, W.DWORD, C.c_void_p, W.DWORD, C.c_void_p]; adv.ConvertSecurityDescriptorToStringSecurityDescriptorW.argtypes = [C.c_void_p, W.DWORD, W.DWORD, C.c_void_p, C.c_void_p]
    class STREAM(C.Structure): _fields_ = [('size', C.c_longlong), ('name', C.c_wchar * 296)]
    k.FindFirstStreamW.restype = C.c_void_p; k.FindFirstStreamW.argtypes = [C.c_wchar_p, C.c_int, C.c_void_p, W.DWORD]; k.FindNextStreamW.argtypes = [C.c_void_p, C.c_void_p]; k.FindClose.argtypes = [C.c_void_p]; k.SetFileAttributesW.argtypes = [C.c_wchar_p, W.DWORD]
    k.CreateFileMappingW.restype = C.c_void_p; k.CreateFileMappingW.argtypes = [C.c_void_p, C.c_void_p, W.DWORD, W.DWORD, W.DWORD, C.c_wchar_p]; k.MapViewOfFile.restype = C.c_void_p; k.MapViewOfFile.argtypes = [C.c_void_p, W.DWORD, W.DWORD, W.DWORD, C.c_size_t]; k.FlushViewOfFile.argtypes = [C.c_void_p, C.c_size_t]; k.UnmapViewOfFile.argtypes = [C.c_void_p]
    def sd(p):      # owner, group, permissions and integrity label, as text
        n = W.DWORD(); adv.GetFileSecurityW(L(p), 0x17, None, 0, C.byref(n)); buf = C.create_string_buffer(n.value); assert adv.GetFileSecurityW(L(p), 0x17, buf, n.value, C.byref(n)), p
        s = C.c_void_p(); assert adv.ConvertSecurityDescriptorToStringSecurityDescriptorW(buf, 1, 0x17, C.byref(s), None), p; return C.wstring_at(s)
    def streams(p):
        s = STREAM(); h = k.FindFirstStreamW(L(p), 0, C.byref(s), 0); out = {}
        if h in (None, C.c_void_p(-1).value): return out
        while True:
            if s.name != '::$DATA': out[s.name] = sha(L(p) + s.name[:-6])
            if not k.FindNextStreamW(h, C.byref(s)): break
        k.FindClose(h); return out
    FIELDS = ('content', 'size', 'written', 'created', 'attributes', 'permissions', 'streams')
    def snap(p):
        if not os.path.exists(L(p)): return None
        s = os.stat(L(p)); return (sha(L(p)), s.st_size, s.st_mtime_ns, s.st_birthtime_ns, s.st_file_attributes, sd(p), streams(p))
    def diff(was):      # [] when every file is as it was, or else which parts changed
        out = []
        for p, a in was.items():
            b = snap(p)
            if a != b: out.append((os.path.basename(p)[-40:], 'gone' if b is None else 'appeared' if a is None else [f for f, x, y in zip(FIELDS, a, b) if x != y]))
        return out
    small = lambda p: os.path.exists(L(p)) and disk(L(p)) < os.path.getsize(L(p))
    leftovers = lambda root: [f for d, _, fs in os.walk(L(root)) for f in fs if '.sstmp' in f]
    def mk(p, data, old=True): put(L(p), data, old); return p
    def mktext(rel, n=300000): return mk(f'{D}\\{rel}', text(n))

    worker = subprocess.Popen([EXE, '--work', H], stdin=subprocess.PIPE, stdout=subprocess.PIPE, encoding='utf-8'); kids.append(worker)
    def say(order, on=None):
        worker.stdin.write(order + '\n'); worker.stdin.flush(); out = []
        for line in worker.stdout:
            line = line.rstrip('\r\n')
            if line == 'end': return out
            a = line.split('\t'); out.append(a); on and on(a)
        raise AssertionError('the worker died on: ' + order[:80])
    def change(kind, paths, on=None):      # kind is shrink or undo; returns {index: answer}
        return {int(a[1]): a for a in say(kind + '\t0\t' + '\t'.join(paths), on) if a[0] in ('ok', 'no')}
    why = lambda r, i: r.get(i, ['', '', 'no answer'])[-1]

    # ---- 1. awkward names, attributes, streams, permissions, long paths ----
    names = ['with many  spaces in it.log', ' leading space.log', 'emoji 🙂🎉👨‍👩‍👧.txt', 'Русский 中文 العربية ελληνικά.csv', 'café-composed.log', 'cafe\u0301-composed.log', "odd & (1) %TEMP% ^ # ; ' = , ! [x].log", 'two..dots...inside.log']
    named = [mktext('names\\' + n) for n in names]
    def attrs(rel, a): p = mktext(rel); assert k.SetFileAttributesW(L(p), a), p; return p
    flagged = [attrs('attr\\readonly.log', 0x21), attrs('attr\\hidden.log', 0x22), attrs('attr\\hidden readonly unindexed.log', 0x2023)]
    ads = mktext('ads\\streams.log'); open(ads + ':Zone.Identifier', 'w').write('[ZoneTransfer]\nZoneId=3\n'); open(ads + ':notes ünï 🙂', 'wb').write(rnd.randbytes(70000)); open(ads + ':empty', 'wb').close(); age(ads)
    def acl(rel, *args): p = mktext(rel); r = sh(['icacls', p, *args]); assert r.returncode == 0, r.stdout + r.stderr; return p
    perms = [acl('acl\\extra allow.log', '/grant', '*S-1-5-32-546:(R)'), acl('acl\\a deny entry.log', '/deny', '*S-1-5-32-546:(W)'), acl('acl\\inheritance off.log', '/inheritance:d')]
    odd_perms = [acl('acl\\owned by system.log', '/setowner', '*S-1-5-18'), acl('acl\\nobody may write.log', '/deny', '*S-1-1-0:(WD,AD)')]
    label = acl('acl\\low integrity.log', '/setintegritylevel', 'L')
    def longp(n):
        base = f'{D}\\long\\{n}'
        while len(base) + 60 < n: base += '\\' + 'd' * 50
        return mk(base + '\\' + 'f' * (n - len(base) - 5) + '.log', text(200000))
    longs = [longp(n) for n in (258, 259, 260, 261, 520)]
    widename = mktext('long\\' + 'n' * 240 + '.log')      # too long once the temporary ending is added
    tiny = [mk(f'{D}\\tiny\\{n}.log', (b'a' * n)) for n in (0, 1, 4096, 4097)]
    sparse = mktext('kinds\\sparse.log'); assert sh(['fsutil', 'sparse', 'setflag', sparse]).returncode == 0
    ntfs = mktext('kinds\\ntfs compressed.log'); sh(['compact', '/c', ntfs]); assert os.stat(ntfs).st_file_attributes & 0x800
    linked = mktext('kinds\\hard one.log'); other = f'{D}\\kinds\\hard two.log'; os.link(linked, other)
    target = mktext('kinds\\link target.log'); symlink = f'{D}\\kinds\\a symlink.log'; os.symlink(target, symlink)
    locked = mktext('busy\\locked.log'); written = mktext('busy\\open for writing.log'); reading = mktext('busy\\open for reading.log')
    h1 = k.CreateFileW(locked, 0x80000000, 0, None, 3, 0, None); h2 = k.CreateFileW(written, 0xC0000000, 3, None, 3, 0, None); reader = open(reading, 'rb')
    k.CloseHandle(h1); was_locked = snap(locked); h1 = k.CreateFileW(locked, 0x80000000, 0, None, 3, 0, None)

    must = named + flagged + [ads] + perms + longs
    never = [sparse, ntfs, linked, other, symlink, written] + tiny[:3]
    maybe = odd_perms + [widename, tiny[3], label, reading]      # reading: open without delete sharing, so the swap may be refused
    was = {p: snap(p) for p in must + never + maybe + [target]}; disks = {p: disk(L(p)) for p in never}; links = os.stat(linked).st_nlink
    batch = must + never + maybe + [locked]; r = change('shrink', batch)
    k.CloseHandle(h1); k.CloseHandle(h2); reader.close(); was[locked] = was_locked
    pick = lambda l: {p: was[p] for p in l}
    missed = [(os.path.basename(p)[-40:], why(r, batch.index(p))) for p in must if not small(p)]
    check('files with awkward names, attributes, streams, permissions and long paths are shrunk', not missed, str(missed)[:400])
    check('spaces, emoji and other alphabets: content, dates, attributes and permissions unchanged', not diff(pick(named)), str(diff(pick(named))))
    check('read-only and hidden files keep their attributes and everything else', not diff(pick(flagged)), str(diff(pick(flagged))))
    check('extra data streams keep their names and content', not diff(pick([ads])) and len(streams(ads)) == 3, str(diff(pick([ads]))))
    check('added, refused and non-inherited permissions are kept', not diff(pick(perms)), str(diff(pick(perms))))
    check('a file another program is only reading stays as it was', not diff(pick([reading])), str(diff(pick([reading]))))
    check('unusual ownership or write refusal: kept, or the file is left alone', not diff(pick(odd_perms)), str(diff(pick(odd_perms))))
    check('a low integrity label is kept', '(ML;;NW;;;LW)' in sd(label) and all(d[1] == ['permissions'] for d in diff(pick([label]))), f'({was[label][5]} then {sd(label)})')
    check('paths around and well over 260 characters are unchanged', not diff(pick(longs + [widename])), str(diff(pick(longs + [widename]))))
    check('empty and tiny files are left alone', not diff(pick(tiny)) and all(r.get(batch.index(p), [''])[0] == 'no' for p in tiny[:3]), str(diff(pick(tiny))))
    kept = [p for p in never if disk(L(p)) != disks[p]]
    check('sparse, NTFS-compressed, hard-linked, symlinked and part-written files are not touched', not kept and not diff(pick(never + [target])) and os.path.islink(symlink) and os.stat(linked).st_nlink == links, str([os.path.basename(p) for p in kept]) + str(diff(pick(never + [target]))))
    check('a file locked by another program is left alone', r[batch.index(locked)][0] == 'no' and not small(locked) and not diff(pick([locked])), why(r, batch.index(locked)))
    check('no half-made copies after the awkward files', not leftovers(D), str(leftovers(D)[:3]))
    u = change('undo', must)
    check('returning them to full size leaves every file exactly as at the start', not diff(pick(must)) and not any(small(p) for p in must), str(diff(pick(must))) + str([why(u, i) for i, p in enumerate(must) if small(p)])[:200])
    cleared = attrs('attr\\backup bit cleared.log', 0x80); a0 = snap(cleared); change('shrink', [cleared])
    check('a file already backed up is not marked as changed (archive attribute)', not diff({cleared: a0}), f'({hex(a0[4])} then {hex(os.stat(cleared).st_file_attributes)})')

    # ---- 2. a folder whose name ends in a dot, next to one without ----
    dotted = mk(f'{D}\\dot\\report.\\data.log', text(400000)); twin = mk(f'{D}\\dot\\report\\data.log', text(400000), False)      # the twin is new, so it was never approved
    a0 = {dotted: snap(dotted), twin: snap(twin)}; say(f'scan\t{D}\\dot\t30\t{H}\\dot.json\t.log'); found = [f[0] for f in json.load(open(H + '\\dot.json', encoding='utf-8'))['files']]
    change('shrink', found or [dotted])
    check('a folder name ending in a dot never makes it work on the folder without the dot', not small(twin) and not diff(a0), f'(offered {found}, new twin shrunk: {small(twin)})')

    # ---- 3. links that lead outside the chosen folder ----
    outside = mktext('outside\\private.log'); inside = mktext('linkroot\\mine.log'); assert sh(['cmd', '/c', 'mklink', '/J', f'{D}\\linkroot\\junction', f'{D}\\outside']).returncode == 0; os.symlink(f'{D}\\outside', f'{D}\\linkroot\\dirlink', target_is_directory=True); os.symlink(outside, f'{D}\\linkroot\\filelink.log')
    say(f'scan\t{D}\\linkroot\t30\t{H}\\link.json\t.log'); found = [f[0] for f in json.load(open(H + '\\link.json', encoding='utf-8'))['files']]
    check('the scan does not follow junctions or symbolic links', found == [inside], str(found))

    # ---- 4. changed after it was copied and before it was swapped in ----
    acts = ['added to', 'changed with its date put back', 'renamed', 'deleted', 'given a stream', 'hidden', 'given a second name', 'given new permissions']
    race = [mktext(f'race\\{i}.log', 600000) for i in range(len(acts))]; big = mktext('race\\big.csv', 90 << 20); after = {}
    def meddle(a):
        if a[:3] != ['at', str(len(race)), '0'] or after: return
        p = race
        open(p[0], 'ab').write(b'new words')
        t = os.stat(p[1])
        with open(p[1], 'r+b') as f: f.seek(5000); f.write(b'@@@@')
        os.utime(p[1], ns=(t.st_atime_ns, t.st_mtime_ns))
        os.rename(p[2], p[2] + '.moved'); os.remove(p[3]); open(p[4] + ':added', 'wb').write(b'x'); k.SetFileAttributesW(p[5], 0x22); os.link(p[6], p[6] + '.second'); sh(['icacls', p[7], '/grant', '*S-1-5-32-546:(R)'])
        for q in p + [p[2] + '.moved', p[6] + '.second']: after[q] = snap(q)
    r = change('shrink', race + [big], meddle)
    assert after, 'the moment between copy and swap was never reached'
    for i, act in enumerate(acts):
        p = race[i]; mine = {q: s for q, s in after.items() if q == p or q.startswith(p + '.')}
        ok = not diff(mine) and not small(p) and (i != 6 or os.stat(p).st_nlink == 2)
        check(f'a file {act} during the work is left as the person made it', ok, f'({why(r, i)}; {diff(mine)})')
    check('no half-made copies after files changed during the work', not leftovers(D + '\\race'), str(leftovers(D + '\\race')))

    mapped = mktext('map\\mapped.log', 2000000); h = k.CreateFileW(mapped, 0xC0000000, 7, None, 3, 0, None); m = k.CreateFileMappingW(h, None, 4, 0, 0, None); v = k.MapViewOfFile(m, 2, 0, 0, 0); k.CloseHandle(h); assert m and v
    r = change('shrink', [mapped]); C.memmove(v, b'CHANGED', 7); k.FlushViewOfFile(v, 0); k.UnmapViewOfFile(v); k.CloseHandle(m)
    check('a change made through a file still mapped in memory is not lost', open(mapped, 'rb').read(7) == b'CHANGED', f'(app said {r[0][0]} {why(r, 0)})')

    saved = mktext('writer\\growing.log', 8000000); base = open(saved, 'rb').read(); added = []; go = [True]
    def saver():
        i = 0
        while go[0]:
            try:
                line = b'line %d\n' % i
                with open(saved, 'ab') as f: f.write(line)
                added.append(line); i += 1
            except OSError: pass
            time.sleep(.01)
    th = threading.Thread(target=saver); th.start()
    for _ in range(4): change('shrink', [saved])
    go[0] = False; th.join()
    check('a file saved over and over during the work loses nothing', added and open(saved, 'rb').read() == base + b''.join(added), f'({len(added)} saves)')

    halted = [mktext(f'stop\\{i}.csv', 25 << 20) for i in range(3)]; a0 = {p: snap(p) for p in halted}; sent = []
    def halt(a):
        if a[:3] == ['at', '1', '1'] and not sent: worker.stdin.write('stop\n'); worker.stdin.flush(); sent.append(1)
    r = change('shrink', halted, halt)
    check('told to stop mid-file, it leaves every file whole and no copies', sent and any(x[-1] == 'stopped' for x in r.values()) and not diff(a0) and not leftovers(D + '\\stop'), str(diff(a0)) + str([x[0] for x in r.values()]))

    # ---- 5. the app's own list of copies to clean up ----
    mine = mktext('pend\\my file.log'); alike = mktext('pend\\notes.log.sstmp-7c1e40'); ours = mktext('pend\\x.log.0123456789abcdef.sstmp-7c1e40'); a0 = {mine: snap(mine), alike: snap(alike)}
    open(H + '\\pending.txt', 'wb').write('\n'.join(['\0' * 40, '{broken', mine, alike, f'{D}\\pend\\half a li', ours, '']).encode())
    say('recover')
    check('a damaged cleanup list only ever removes the app\'s own copies', not os.path.exists(ours) and not diff(a0), str(diff(a0)) + f' own copy left: {os.path.exists(ours)}')

    # ---- 6. duplicates that stop being duplicates, and putting them back ----
    def pair(tag, n=1500000):
        data = text(n); return mk(f'{D}\\dups\\{tag}\\keep.dat', data), mk(f'{D}\\dups\\{tag}\\extra.dat', data)
    def recycle(keep, extra): return next(a for a in say(f'same\t0\t{keep}\t{extra}') if a[0] in ('ok', 'no'))
    def refused(title, keep, extra, also=()):
        a0 = {p: snap(p) for p in (keep, extra, *also)}; a = recycle(keep, extra); check(title, a[0] == 'no' and not diff(a0), f'({a}; {diff(a0)})')
    kp, ex = pair('one byte'); t = os.stat(ex)
    with open(ex, 'r+b') as f: f.seek(777); f.write(b'@')
    os.utime(ex, ns=(t.st_atime_ns, t.st_mtime_ns)); refused('an extra copy changed since it was found is kept', kp, ex)
    kp, ex = pair('kept changed'); open(kp, 'ab').write(b'more'); refused('if the kept copy changed, the extra stays', kp, ex)
    kp, ex = pair('kept gone'); os.remove(kp); refused('if the kept copy is gone, the extra stays', kp, ex)
    kp, ex = pair('in use'); h = k.CreateFileW(ex, 0xC0000000, 3, None, 3, 0, None); a = recycle(kp, ex); k.CloseHandle(h); check('a duplicate another program is writing is kept', a[0] == 'no' and os.path.exists(ex) and os.path.exists(kp), str(a))
    kp, ex = pair('hard'); os.remove(ex); os.link(kp, ex); refused('two names of one file are not duplicates (hard link)', kp, ex)
    kp, ex = pair('junction'); os.remove(ex); assert sh(['cmd', '/c', 'mklink', '/J', f'{D}\\dups\\jlink', f'{D}\\dups\\junction']).returncode == 0; refused('one file reached through a junction is not its own duplicate', kp, f'{D}\\dups\\jlink\\keep.dat')
    kp, ex = pair('long ' + 'z' * 100 + '\\' + 'y' * 130); refused('a duplicate with a path over 250 characters is left where it is', kp, ex)
    import winreg
    vol = C.create_unicode_buffer(64); assert k.GetVolumeNameForVolumeMountPointW('R:\\', vol, 64); key = r'Software\Microsoft\Windows\CurrentVersion\Explorer\BitBucket\Volume' + '\\' + vol.value[vol.value.index('{'):vol.value.index('}') + 1]
    with winreg.CreateKey(winreg.HKEY_CURRENT_USER, key) as q:
        def bin_set(nuke, mb): winreg.SetValueEx(q, 'NukeOnDelete', 0, winreg.REG_DWORD, nuke); winreg.SetValueEx(q, 'MaxCapacity', 0, winreg.REG_DWORD, mb)
        kp, ex = pair('bin off'); bin_set(1, 500); refused('with the Recycle Bin off for the drive, nothing is removed', kp, ex)
        kp, ex = pair('bin small', 3000000); bin_set(0, 1); refused('a copy too big for the Recycle Bin is not removed', kp, ex)
        bin_set(0, 500)
    kp, ex = pair('round trip 🙂 ünï')
    open(ex + ':note', 'wb').write(b'only on this copy'); age(ex); sh(['icacls', ex, '/grant', '*S-1-5-32-546:(R)']); k.SetFileAttributesW(ex, 0x23); a0 = {kp: snap(kp), ex: snap(ex)}
    a = recycle(kp, ex); gone_ok = a[0] == 'ok' and not os.path.exists(ex) and os.path.exists(a[-1])
    check('a read-only hidden duplicate goes to the Recycle Bin and the kept copy is unchanged', gone_ok and not diff({kp: a0[kp]}), f'({a})')
    if gone_ok:
        binned = a[-1]; inbin = snap(binned); restore = f'restore\t{binned}\t{ex}'
        mk(ex, b'something new with the same name'); new = snap(ex); b = say(restore)[0]
        check('restoring never overwrites a file that is there again', b[0] == 'no' and snap(ex) == new and snap(binned) == inbin, str(b))
        os.remove(ex); os.mkdir(ex); b = say(restore)[0]
        check('restoring never replaces a folder of the same name', b[0] == 'no' and os.path.isdir(ex) and snap(binned) == inbin, str(b))
        os.rmdir(ex); b = say(restore)[0]
        check('restored from the bin with content, dates, attributes, permissions and streams intact', b[0] == 'ok' and not diff(a0), f'({b}; {diff(a0)}; {a0[ex][5]} then {sd(ex)})')

    # ---- 7. a nearly full disk ----
    S = drive('S', 200); waiting = mk(S + '\\waiting.log', text(8 << 20)); small_one = mk(S + '\\already.log', text(6 << 20)); r = change('shrink', [small_one]); assert r[0][0] == 'ok', r; record = r[0]
    with open('S:\\filler.bin', 'wb', buffering=0) as f:
        for _ in range(max(0, (shutil.disk_usage('S:\\').free - (3 << 20)) >> 20)): f.write(bytes(1 << 20))
    a0 = {waiting: snap(waiting), small_one: snap(small_one)}; free = shutil.disk_usage('S:\\').free
    r = change('shrink', [waiting]); u = change('undo', [small_one])
    check('on a nearly full disk it neither shrinks nor expands a file it has no room to copy', r[0][0] == 'no' and u[0][0] == 'no' and not small(waiting) and small(small_one) and not diff(a0) and not leftovers('S:\\'), f'({free >> 20} MB free; {why(r, 0)}; {why(u, 0)}; {diff(a0)})')
    os.remove('S:\\filler.bin'); worker.stdin.write('quit\n'); worker.stdin.flush()

    # ---- 8. the window: damaged records ----
    base_home = HOME
    def shut():
        if app and app.poll() is None: kill(); time.sleep(.5)
    def clean_log(): return not os.path.exists(HOME + '\\problems.txt') or print('  problems:', open(HOME + '\\problems.txt', encoding='utf-8').read()[:600])
    def journal(p, a): return json.dumps(dict(a='shrink', p=p, id=int(a[4]), size=int(a[2]), disk=int(a[3]), sha=''))
    def listed(p):
        for line in open(HOME + '\\journal.jsonl', encoding='utf-8', errors='replace'):
            try:
                if json.loads(line)['p'].lower() == p.lower(): return True
            except (ValueError, KeyError, TypeError, AttributeError): pass
        return False
    for tag, junk in (('empty', b''), ('cut off', b'{"on":true,"apps":{"C:'), ('garbage', bytes(64) + rnd.randbytes(200))):
        HOME = T + '\\bad ' + tag; os.makedirs(HOME)
        for f in ('settings.json', 'history.json', 'found.json', 'habits.json', 'slowed.json', 'pending.txt'): open(f'{HOME}\\{f}', 'wb').write(junk)
        open(HOME + '\\journal.jsonl', 'wb').write(junk + b'\n' + journal(small_one, record).encode() + b'\n{"a":"shrink","p":"S:\\\\da')
        a0 = {small_one: snap(small_one)}; opened = start('--root', D + '\\none')
        check(f'with {tag} records it opens, turned off, and still knows its shrunk file', bool(opened) and name('Master') == 'Turn on VH Janitor' and name('Saved') not in ('0.0 GB', 'none') and listed(small_one) and not diff(a0) and clean_log(), f'(opened {bool(opened)}, saved {opened and name("Saved")})')
        shut()

    # ---- 9. a drive that is not there when the app starts ----
    HOME = T + '\\away'; settings(); open(HOME + '\\journal.jsonl', 'w', encoding='utf-8').write(journal(small_one, record) + '\n')
    def dp(do): open(T + '\\dp2.txt', 'w').write(f'select vdisk file="{T}\\S.vhdx"\n{do} vdisk\n'); sh(['diskpart', '/s', T + '\\dp2.txt'])
    dp('detach'); assert until(lambda: not os.path.exists('S:\\'), 20), 'S: did not go'
    opened = start('--root', D + '\\none'); shut(); dp('attach'); assert until(lambda: os.path.exists(small_one), 30), 'S: did not come back'; sh('fltmc attach wof S:')
    check('it still remembers a shrunk file whose drive was away at start-up', bool(opened) and listed(small_one), f'(file still shrunk: {small(small_one)})')

    # ---- 10. which duplicates it offers ----
    HOME = T + '\\offer'; data = rnd.randbytes(2000000); P = D + '\\offer'; os.makedirs(P + '\\proj\\.git')
    for rel in ('a.dat', 'plain\\plain-extra.dat', 'proj\\in-project.dat', 'backup\\in-backup.dat', 'Backups\\in-backups.dat'): mk(f'{P}\\{rel}', data)
    settings(on=True, dup=True, seenDups=False, fz=False, sw=False); start('--root', P); offered = []
    if there('See', 60): click('See'); there('Pair0'); offered = [x for x in (name(f'Pair{i}') for i in range(5)) if x != 'none']; click('Ask1')
    has = lambda s: any(x.startswith(s) for x in offered)
    check('an ordinary extra copy is offered', has('plain-extra.'), str(offered))
    check('copies inside a project or a backup folder are not offered', offered and not has('in-project.') and not has('in-backup.'), str(offered))
    check('a folder called Backups counts as a backup folder', offered and not has('in-backups.'), str(offered))
    check('nothing moves when the person says not now', offered and all(os.path.exists(os.path.join(d, f)) for d, f in ((P, 'a.dat'), (P + '\\plain', 'plain-extra.dat'))), '')
    shut()

    HOME = base_home
def mid():       # Pause and turning off in the middle of a file
    global HOME; D = drive('R', 2600); base_home = HOME; L = lambda p: '\\\\?\\' + p
    adv = C.WinDLL('advapi32', use_last_error=True); adv.GetFileSecurityW.argtypes = [C.c_wchar_p, W.DWORD, C.c_void_p, W.DWORD, C.c_void_p]; adv.ConvertSecurityDescriptorToStringSecurityDescriptorW.argtypes = [C.c_void_p, W.DWORD, W.DWORD, C.c_void_p, C.c_void_p]
    class STREAM(C.Structure): _fields_ = [('size', C.c_longlong), ('name', C.c_wchar * 296)]
    k.FindFirstStreamW.restype = C.c_void_p; k.FindFirstStreamW.argtypes = [C.c_wchar_p, C.c_int, C.c_void_p, W.DWORD]; k.FindNextStreamW.argtypes = [C.c_void_p, C.c_void_p]; k.FindClose.argtypes = [C.c_void_p]; k.SetFileAttributesW.argtypes = [C.c_wchar_p, W.DWORD]
    k.CreateFileMappingW.restype = C.c_void_p; k.CreateFileMappingW.argtypes = [C.c_void_p, C.c_void_p, W.DWORD, W.DWORD, W.DWORD, C.c_wchar_p]; k.MapViewOfFile.restype = C.c_void_p; k.MapViewOfFile.argtypes = [C.c_void_p, W.DWORD, W.DWORD, W.DWORD, C.c_size_t]; k.FlushViewOfFile.argtypes = [C.c_void_p, C.c_size_t]; k.UnmapViewOfFile.argtypes = [C.c_void_p]
    def sd(p):      # owner, group, permissions and integrity label, as text
        n = W.DWORD(); adv.GetFileSecurityW(L(p), 0x17, None, 0, C.byref(n)); buf = C.create_string_buffer(n.value); assert adv.GetFileSecurityW(L(p), 0x17, buf, n.value, C.byref(n)), p
        s = C.c_void_p(); assert adv.ConvertSecurityDescriptorToStringSecurityDescriptorW(buf, 1, 0x17, C.byref(s), None), p; return C.wstring_at(s)
    def streams(p):
        s = STREAM(); h = k.FindFirstStreamW(L(p), 0, C.byref(s), 0); out = {}
        if h in (None, C.c_void_p(-1).value): return out
        while True:
            if s.name != '::$DATA': out[s.name] = sha(L(p) + s.name[:-6])
            if not k.FindNextStreamW(h, C.byref(s)): break
        k.FindClose(h); return out
    FIELDS = ('content', 'size', 'written', 'created', 'attributes', 'permissions', 'streams')
    def snap(p):
        if not os.path.exists(L(p)): return None
        s = os.stat(L(p)); return (sha(L(p)), s.st_size, s.st_mtime_ns, s.st_birthtime_ns, s.st_file_attributes, sd(p), streams(p))
    def diff(was):      # [] when every file is as it was, or else which parts changed
        out = []
        for p, a in was.items():
            b = snap(p)
            if a != b: out.append((os.path.basename(p)[-40:], 'gone' if b is None else 'appeared' if a is None else [f for f, x, y in zip(FIELDS, a, b) if x != y]))
        return out
    small = lambda p: os.path.exists(L(p)) and disk(L(p)) < os.path.getsize(L(p))
    leftovers = lambda root: [f for d, _, fs in os.walk(L(root)) for f in fs if '.sstmp' in f]
    def mk(p, data, old=True): put(L(p), data, old); return p
    def mktext(rel, n=300000): return mk(f'{D}\\{rel}', text(n))

    def shut():
        if app and app.poll() is None: kill(); time.sleep(.5)
    def clean_log(): return not os.path.exists(HOME + '\\problems.txt') or print('  problems:', open(HOME + '\\problems.txt', encoding='utf-8').read()[:600])
    # ---- 11. pause and turn off in the middle of a job ----
    HOME = T + '\\midjob'; Q = D + '\\midjob'; fs = [mk(f'{Q}\\{i}.csv', text(30 << 20)) for i in range(7)]; a0 = {p: snap(p) for p in fs}; count = lambda: sum(map(small, fs))
    settings(on=True, fz=False, sw=False, speed=1); start('--root', Q)
    t = time.time(); working = until(lambda: leftovers(Q), 90, .05); t1 = time.time(); click('Pause'); paused = until(lambda: name('Job') == 'Paused', 60, .1); print('  job while waiting:', name('Job')) if not working else print(f'  first copy after {t1 - t:.1f} s, paused {time.time() - t1:.1f} s after the click, now: {name("Job")}'); time.sleep(1); n = count(); time.sleep(4)
    check('Pause in the middle of a file leaves every file whole and no copies', bool(working and paused) and count() == n < len(fs) and not diff(a0) and not leftovers(Q), f'({n} of {len(fs)} shrunk, {diff(a0)}, {leftovers(Q)})')
    click('Pause'); working = until(lambda: leftovers(Q), 60, .05); click('Master'); there('Ask1', 3) and click('Ask1'); off_ = until(lambda: name('Master') == 'Turn on VH Janitor' and not leftovers(Q), 20); n = count(); time.sleep(5)
    check('turning off in the middle of a file stops the work and leaves every file whole', bool(working and off_) and count() == n < len(fs) and not diff(a0) and not load('settings').get('on') and clean_log(), f'({n} of {len(fs)} shrunk, {diff(a0)}, {leftovers(Q)})')
    shut(); HOME = base_home
def fresh():       # one check for each problem the December 2026 review found
    global HOME, app; D = drive('N', 1500); H = T + '\\freshhome'; w = subprocess.Popen([EXE, '--work', H], stdin=subprocess.PIPE, stdout=subprocess.PIPE, encoding='utf-8'); kids.append(w)
    def say(o):
        w.stdin.write(o + '\n'); w.stdin.flush(); out = []
        while (l := w.stdout.readline().strip()) != 'end': out.append(l.split('\t'))
        return next(a for a in out if a[0] in ('ok', 'no'))
    data = text(1500000); a, b2 = put(D + '\\one\\page.html', data), put(D + '\\two\\page.html', data); pic = put(D + '\\two\\page_files\\only.bin', b'the only copy'); r = say(f'same\t0\t{a}\t{b2}'); check('a duplicate web page goes without its folder of pictures', r[0] == 'ok' and not os.path.exists(b2) and os.path.exists(pic), str(r))
    for ext in ('pst', 'sqlite', 'vhdx', 'dll'): a, c = put(f'{D}\\one\\x.{ext}', data), put(f'{D}\\two\\x.{ext}', data); r = say(f'same\t0\t{a}\t{c}'); check(f'an extra .{ext} is never removed', r[0] == 'no' and os.path.exists(c), str(r))
    a, c = put(D + '\\one\\y.csv', data), put(D + '\\gone\\y.csv', data); r = say(f'same\t0\t{a}\t{c}'); os.rmdir(D + '\\gone'); os.makedirs(D + '\\elsewhere'); sh(['cmd', '/c', 'mklink', '/J', D + '\\gone', D + '\\elsewhere']); q = say(f'restore\t{r[-1]}\t{c}'); check('Undo never writes through a folder that became a link', r[0] == 'ok' and q[0] == 'no' and not os.listdir(D + '\\elsewhere') and os.path.exists(r[-1]), str(q)); w.stdin.write('quit\n'); w.stdin.flush()
    import winreg; vol = C.create_unicode_buffer(64); k.GetVolumeNameForVolumeMountPointW('N:\\', vol, 64); q = winreg.CreateKey(winreg.HKEY_CURRENT_USER, r'Software\Microsoft\Windows\CurrentVersion\Explorer\BitBucket\Volume' + '\\' + vol.value[vol.value.index('{'):vol.value.index('}') + 1]); winreg.SetValueEx(q, 'NukeOnDelete', 0, winreg.REG_DWORD, 0); winreg.SetValueEx(q, 'MaxCapacity', 0, winreg.REG_DWORD, 900)      # room for them all
    M = D + '\\many'; raw = rnd.randbytes(1100000); keep = put(M + '\\a.dat', raw); [put(f'{M}\\x\\item {i} copy.dat', raw) for i in range(404)]; settings(on=True, dup=True, seenDups=False, fz=False, sw=False, speed=10); start('--root', M); left = lambda: len(os.listdir(M + '\\x'))
    ok = there('See', 90); click('See'); there('Pair0'); click('Ask0'); until(lambda: left() <= 4, 240, 1); n = left(); again = there('See', 60); time.sleep(3); check('more than 400 duplicates: the rest are shown before they move', ok and again and n == 4 and left() == 4, f'({n} left, list shown again: {again})'); click('Dup'); kill(); time.sleep(1)
    # apps
    d = T + '\\apps'; g = d + '\\game'; os.makedirs(g); dl = glob.glob(sys.base_prefix + '\\*.dll'); [shutil.copy(p, x) for p in dl for x in (d, g)]; ed, la, ga = d + '\\editapp.exe', d + '\\launcher.exe', g + '\\game.exe'; [shutil.copy(sys.base_prefix + '\\python.exe', x) for x in (ed, la, ga)]; env = {**os.environ, 'PYTHONHOME': sys.base_prefix, 'PYTHONIOENCODING': 'utf-8'}; FA = os.path.abspath('freeze_app.py')
    e = Pipe([ed, FA, 'editor', 'unsaved words', 'EditOne', '360x200+20+20'], env=env); l = Pipe([la, FA, 'starter', ga, FA, 'editor', 'x', 'Game', '360x200+420+20'], env=env); HOME = T + '\\home2'; R = T + '\\empty'; os.makedirs(R); settings(on=True, apps={ed: 'freeze', la: 'freeze'}); start('--root', R)
    ev = lambda a, what: [x for x in open(HOME + '\\events.txt', encoding='utf-8') if x.split('\t')[1] == str(a.pid) and what in x] if os.path.exists(HOME + '\\events.txt') else []
    check('an unused app is frozen', bool(until(lambda: ev(e, 'froze'), 60)) and e.ask('text', 1) is None); t = time.time(); x = subprocess.Popen([ed, '-c', 'import time; time.sleep(6)'], env=env); a = e.get(5); check('opening a frozen app again wakes it', a == 'unsaved words', f'({time.time() - t:.1f} s)'); x.wait(20)
    check('a launcher stays awake while its game has a window', bool(until(lambda: ev(l, 'running another program'), 40)) and not ev(l, 'froze'))
    e.ask('copy', 5); n = len(ev(e, 'froze')); check('an app holding what you copied stays awake', bool(until(lambda: ev(e, 'holding what you copied'), 60)) and len(ev(e, 'froze')) == n and e.ask('text', 3) == 'unsaved words'); sh(['powershell', '-NoProfile', '-Command', 'Set-Clipboard other']); check('and is frozen once something else is copied', bool(until(lambda: len(ev(e, 'froze')) > n, 60))); kill(); time.sleep(1)
    # the settings folder made by somebody else first
    p = r'C:\ProgramData\VHJanitor'; os.path.exists(p) and shutil.rmtree(p, ignore_errors=True); os.makedirs(p + '\\S-1'); open(p + '\\S-1\\trap.txt', 'w').write('x'); sh(['icacls', p, '/setowner', '*S-1-5-32-546']); r = subprocess.run([EXE, '--install'], timeout=60).returncode; own = sh(['powershell', '-NoProfile', '-Command', f'(Get-Acl {p}).Owner']).stdout.strip(); check('a settings folder made by another program is put aside, not trusted', r == 0 and own.endswith('Administrators') and not os.path.exists(p + '\\S-1'), f'(exit {r}, owner {own})')
    put_ = r'C:\Program Files\VH Janitor\VHJanitor.exe'; sh('schtasks /delete /f /tn "VH Janitor"'); shutil.copy(EXE, T + '\\VHJanitor.exe'); r = subprocess.run([T + '\\VHJanitor.exe'], timeout=60).returncode; check('an update keeps "start with the computer" switched off', r == 0 and 'VH Janitor' not in sh('schtasks /query').stdout); time.sleep(3); r = subprocess.run([put_, '--uninstall', '--quiet'], timeout=120).returncode; check('it uninstalls while it is running', r == 0 and bool(until(lambda: not os.path.exists(os.path.dirname(put_)), 40)), f'(exit {r})')
    app = None
def pace():        # slowing that follows habits, and programs with no window. Two hours pass each second here
    if part == 'appnight': sh('time 23:45:00')      # the same again, late in the evening
    import datetime as dt; csc = r'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'; d = T + '\\programs'; os.makedirs(d); R = T + '\\empty'; os.makedirs(R); A = {}
    bare = 'using System; using System.IO; using System.Reflection; using System.Diagnostics; using System.Threading; [assembly: AssemblyTitle("NAME")] [assembly: AssemblyCompany("MAKER")] static class A { static void Main(string[] a) { File.WriteAllText(a[0], Process.GetCurrentProcess().Id.ToString()); Thread.Sleep(-1); } }'
    for i, (key, n, mk, win) in enumerate((('rare', 'Fern Image Editor', 'Fern Works', 1), ('busy', 'Fern Photo Viewer', 'Fern Works', 1), ('mid', 'Fern Drawing Editor', 'Fern Works', 1), ('updater', 'Fern Updater', 'Fern Works', 0), ('sound', 'Fern Audio Mixer', 'Fern Works', 0), ('guard', 'Updater', 'Avast Software', 0), ('new', 'Birch Updater', 'Birch Works', 0), ('child', 'Oak Updater', 'Oak Works', 0))):
        p = f'{d}\\{key}.exe'; open(T + '\\a.cs', 'w').write((STAND if win else bare).replace('NAME', n).replace('MAKER', mk)); r = sh([csc, '/nologo', '/target:winexe', '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll', '/out:' + p, T + '\\a.cs']); assert os.path.exists(p), r.stdout
        if win: q = subprocess.Popen([p, str(10 + i * 240), '420', '0']); kids.append(q); pid = q.pid
        elif key == 'child': q = subprocess.Popen([p, p + '.pid']); kids.append(q); pid = q.pid      # started by this test program, so it belongs to that
        else: subprocess.run(f'start "" "{p}" "{p}.pid"', shell=True, stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=20); assert until(lambda: os.path.exists(p + '.pid') and open(p + '.pid').read(), 10), key; pid = int(open(p + '.pid').read())
        A[key] = dict(pid=pid, path=p, n=n)
    other = Pipe([sys.executable, 'freeze_app.py', 'editor', 'x', 'Other', '200x120+760+590']); time.sleep(1); k.GetPriorityClass.argtypes = [C.c_void_p]; k.OpenProcess.restype = C.c_void_p
    def pri(key): h = k.OpenProcess(0x1000, False, A[key]['pid']); v = k.GetPriorityClass(h); k.CloseHandle(h); return v
    t = dt.datetime.now(); day = t.replace(hour=0, minute=0, second=0, microsecond=0); ticks = lambda x: int((x - dt.datetime(1, 1, 1)).total_seconds()) * 10 ** 7; now = ticks(day + dt.timedelta(seconds=(t - day).total_seconds() * 7200)); past = {'rare': 0, 'busy': -1, 'mid': 0x3FF}
    h = {a['path']: dict(name=a['n'], tray=key not in past, first=now - 12 * 864 * 10 ** 9, seen=now, day=0, gday=0, days=9, bad=0, step=2, good=0, gdays=0, back=0, past=[past.get(key, 0)] * (3 if key == 'busy' else 1) + [0] * (0 if key == 'busy' else 2), week=[0] * 168, hod=[0] * 48) for key, a in A.items() if key != 'new'}
    settings(on=True, learn=True, fz=False); json.dump(dict(apps=h), open(HOME + '\\habits.json', 'w')); check('the window opens', start('--root', R)); t0 = time.time(); at = {}
    while time.time() - t0 < 45:
        for key in A:
            if key not in at and pri(key) == 0x4000: at[key] = time.time() - t0
        time.sleep(.1)
        if 'updater' in at and 'shot' not in at and 'mid' in at: at['shot'] = 0; shot('slowed')
    if len(at) < 3: print('  events:', open(HOME + '\\events.txt', encoding='utf-8').read()[-1500:] if os.path.exists(HOME + '\\events.txt') else 'none', '\n  files:', os.listdir(HOME), '\n  learned:', str({q.split(chr(92))[-1]: {x: v[x] for x in ('first', 'seen', 'days', 'no', 'tray', 'step')} for q, v in (load('habits') or {'apps': {}})['apps'].items()})[:2500], '\n  clock:', now, dt.datetime.now(), sh(['powershell', '-NoProfile', '-Command', '(Get-Date).ToString(); (Get-TimeZone).Id']).stdout.split('\n'), '\n  sound service:', sh('sc query audiosrv').stdout[-400:]); shot('none')
    print('  seconds until slowed:', {q: round(v, 1) for q, v in at.items()}); check('an app you rarely use is slowed first', 'rare' in at and 'mid' in at and at['rare'] < at['mid'], str(at)); check('one you use all day waits much longer', 'mid' in at and at.get('busy', 99) > at['mid'] + 10)
    check('a background updater is slowed', 'updater' in at); check('a background audio program is left alone', 'sound' not in at); check('an updater from a security company is left alone', 'guard' not in at); check('one it has only just met is left alone', 'new' not in at or at['new'] > 40, str(at.get('new'))); check('a program another program started is left alone', 'child' not in at)
    click('Sw'); check('switching Slowed apps off gives all of them full speed back', bool(until(lambda: all(pri(x) == 0x20 for x in A), 15)), str({x: hex(pri(x)) for x in A}))
try: {'appleave': leave, 'appold': strong, 'apppace': pace, 'appnight': pace, 'appedge': edge, 'appmid': mid, 'appnew': fresh, 'appscan': scan, 'appspeed': speed, 'applive': live, 'apppics': pictures, 'applost': lost, 'applearn': learn, 'apptrust': trust, 'applight': light}.get(part, run)()
except Exception: import traceback; traceback.print_exc(); fails.append('stopped early'); shot('problem')
done()
