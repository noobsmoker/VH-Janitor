# Small stand-in apps for the freeze tests. They answer one line on stdout for each line on stdin.
import sys, os, time, hashlib, threading, subprocess, queue
m = sys.argv[1]; say = lambda x: print(x, flush=True)
if m == 'child':
    d = bytearray(os.urandom(int(sys.argv[2]) << 20)); say('ready')
    for l in sys.stdin: say(hashlib.sha256(d).hexdigest())
elif m == 'spin':          # hard at work, for ever or for some seconds
    end = time.time() + float(sys.argv[2]) if len(sys.argv) > 2 else 1e99
    while time.time() < end: pass
    time.sleep(1e6)
elif m == 'worker':       # an app with several processes, memory, a clock and steady processor use
    d = bytearray(os.urandom(int(sys.argv[2]) << 20)); me = [sys.executable, __file__]; c = subprocess.Popen(me + ['child', '60'], stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True); c.stdout.readline(); s = subprocess.Popen(me + ['spin'], stdin=subprocess.DEVNULL); n = [0]
    def tick():
        while 1: n[0] += 1; time.sleep(.01)
    threading.Thread(target=tick, daemon=True).start(); say('ready')
    for l in sys.stdin:
        if l.strip() == 'ping': say(n[0])
        elif l.strip() == 'more': say(subprocess.Popen(me + ['spin', '0'], stdin=subprocess.DEVNULL).pid)
        else: c.stdin.write('x\n'); c.stdin.flush(); say(hashlib.sha256(d).hexdigest() + c.stdout.readline().strip())
    s.kill(); c.kill()
elif m == 'editor':       # a real window with unsaved text
    import tkinter as tk
    r = tk.Tk(); r.title(sys.argv[3] if len(sys.argv) > 3 else 'Unsaved'); len(sys.argv) > 4 and r.geometry(sys.argv[4]); t = tk.Text(r); t.pack(); t.insert('1.0', sys.argv[2]); q = queue.Queue(); threading.Thread(target=lambda: [q.put(l.strip()) for l in sys.stdin], daemon=True).start()
    def go():
        while not q.empty():
            l = q.get()
            if l == 'text': say(t.get('1.0', 'end-1c'))
            elif l == 'min': r.iconify(); say('ok')
            elif l == 'show': r.deiconify(); say('ok')
            elif l == 'hide': r.withdraw(); say('ok')
            elif l == 'copy': r.clipboard_clear(); r.clipboard_append('copied words'); r.update(); say('ok')
            elif l == 'hwnd': say(int(r.wm_frame(), 16))
            else: t.insert('end', l[4:]); say('ok')
        r.after(20, go)
    r.after(20, go); r.after(300, lambda: say('ready')); r.mainloop()
elif m == 'sound':        # plays silence, which Windows still counts as playing
    import winsound, wave
    with wave.open(sys.argv[2], 'wb') as f: f.setnchannels(1); f.setsampwidth(2); f.setframerate(44100); f.writeframes(bytes(88200))
    say('ready')
    for l in sys.stdin:
        if l.strip() == 'play': winsound.PlaySound(sys.argv[2], winsound.SND_FILENAME | winsound.SND_ASYNC | winsound.SND_LOOP)
        elif l.strip() == 'stop': winsound.PlaySound(None, 0)
        say('ok')
elif m == 'starter':      # an app that has started something else
    import subprocess
    c = subprocess.Popen(sys.argv[2:], stdin=subprocess.PIPE, stdout=subprocess.DEVNULL); say('ready')
    for l in sys.stdin: say(c.pid)
elif m == 'download':
    import urllib.request
    say('ready'); r = urllib.request.urlopen(sys.argv[2])
    with open(sys.argv[3], 'wb') as f:
        while b := r.read(65536): f.write(b)
elif m == 'lock':
    import ctypes as C
    k = C.WinDLL('kernel32'); k.CreateFileW.restype = C.c_void_p; h = k.CreateFileW(sys.argv[2], 0xC0000000, 0, None, 4, 0, None); say('ready' if h != C.c_void_p(-1).value else 'failed')
    for l in sys.stdin: k.CloseHandle(C.c_void_p(h)); say('closed')
