"""Trains the tiny model that tells a "safe" app from one to be careful with, using only its name, maker and file name.
python tools/train_sorter.py   writes app/sorter.json. Needs numpy, and only when the lists change.
Examples: tools/apps.txt, the default list, and tools/catalogue.txt."""
import json, math, random, re, os, sys
import numpy as np
H = 8192; here = os.path.dirname(os.path.abspath(__file__))
def fnv(s):
    h = 2166136261
    for b in s.encode(): h = (h ^ b) * 16777619 & 0xFFFFFFFF
    return h % H
def feats(name, maker, file):          # Sorter in Learn.cs must do exactly the same
    out = set()
    for part, s in (('n', name), ('m', maker), ('f', re.sub(r'\.exe$', '', file.lower()))):
        for w in re.findall(r'[a-z0-9]+', s.lower()):
            out.add(fnv(part + '=' + w)); t = '<' + w + '>'
            if part != 'm': out |= {fnv(part + '~' + t[i:i + 4]) for i in range(len(t) - 3)}
    return sorted(out)
rows = [l.rstrip('\n').split('|') for l in open(here + '/apps.txt', encoding='utf-8') if l.strip() and l[0] != '#']
d = json.load(open(here + '/../app/dormant_apps.json', encoding='utf-8')); have = {r[3].lower() for r in rows}
rows += [['safe', (x.get('name') or x['exe'][:-4]), x.get('maker', ''), x['exe']] for x in d['freeze'] if x['exe'].lower() not in have] + [['careful', (x.get('name') or x['exe'][:-4]), x.get('maker', ''), x['exe']] for x in d['keep_awake'] if x['exe'].lower() not in have]
rows = [r for r in rows if len(r) == 4]
bare = lambda s: re.sub(r'[^a-z0-9]', '', s.lower())
wide = [l.rstrip('\n').split('|') for l in open(here + '/catalogue.txt', encoding='utf-8') if l[0] != '#']; Y = np.array([r[0] == 'safe' for r in rows])
def score(w, b, x): return b + sum(w[i] for i in x) / math.sqrt(len(x) or 1)
def fit(ex, seed=1):          # ex: (row, weight)
    F = [np.array(feats(*r[1:])) for r, _ in ex]; w = np.zeros(H); b = 0.0; r = random.Random(seed); ids = list(range(len(ex)))
    for ep in range(10):
        r.shuffle(ids); lr = .5 / (1 + ep * .3)
        for i in ids: f = F[i]; k = 1 / math.sqrt(len(f)); z = b + w[f].sum() * k; g = (1 / (1 + math.exp(-max(-30, min(30, z)))) - (ex[i][0][0] == 'safe')) * ex[i][1]; b -= lr * .05 * g; w[f] -= lr * (g * k + .0002 * w[f])
    return w, b
if __name__ == '__main__':
    makers = {bare(r[2]) for r in rows} | {re.findall('[a-z0-9]+', r[2].lower())[0] for r in rows if r[2]}; names = {bare(r[1]) for r in rows}; other = [(r, 1) for r in wide if bare(r[2]) not in makers and bare(r[1]) not in names]
    order = sorted({r[2].lower() for r in rows}); random.Random(4).shuffle(order); fold = {m: i % 5 for i, m in enumerate(order)}; s = np.zeros(len(rows))      # every app is judged by a model that never saw its maker
    for f in range(5):
        w, b = fit(other + [(r, 3) for r in rows if fold[r[2].lower()] != f])
        for i, r in enumerate(rows):
            if fold[r[2].lower()] == f: s[i] = 1 / (1 + math.exp(-score(w, b, feats(*r[1:]))))
    print(len(rows), 'hand-sorted apps,', Y.sum(), 'safe;', len(wide), 'from the catalogue')
    for p in (.5, .7, .8, .9): print(f'sure {p}: {(s[~Y] >= p).sum()} of {(~Y).sum()} careful apps called safe; {(s[Y] >= p).sum()} of {Y.sum()} safe apps recognised')
    w, b = fit([(r, 1) for r in wide] + [(r, 3) for r in rows]); w, b = [round(float(v), 2) + 0 for v in w], round(float(b), 3)
    json.dump({'b': b, 'w': w}, open(here + '/../app/sorter.json', 'w'), separators=(',', ':')); print('size', os.path.getsize(here + '/../app/sorter.json'))
    odd = [['', 'Zorbl', 'Zorbl Inc', 'zorbl.exe'], ['', 'Fern Image Editor', 'Fern Works', 'fernedit.exe'], ['', 'M\u00fcller Caf\u00e9 3D', '', 'x y.exe']]; json.dump([['|'.join(r[1:]), 1 / (1 + math.exp(-score(w, b, feats(*r[1:]))))] for r in rows[::6] + odd], open(here + '/../tests/sorter_check.json', 'w'), separators=(',', ':'))
    for r in odd + [['', 'Fern Photo Viewer', 'Fern Works', 'undo.exe'], ['', 'Fern Drawing Editor', 'Fern Works', 'net.exe'], ['', 'Fern Image Editor', 'Fern Works', 'good.exe'], ['', 'Fern Backup Agent', 'Fern Works', 'back.exe'], ['', 'Python', 'Python Software Foundation', 'python.exe']]: print(' ', r[1], round(1 / (1 + math.exp(-score(w, b, feats(*r[1:])))), 3))
