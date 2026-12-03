"""List Animator / legacy Animation components in an original prefab: GameObject, controller, its states -> clip names."""
import re, sys, glob
RIP = 'D:/Projects/Ripped/Jelly/ExportedProject/Assets/'
guid2path = {}
def idx():
    for m in glob.glob(RIP + '**/*.controller.meta', recursive=True) + glob.glob(RIP + '**/*.anim.meta', recursive=True) + glob.glob(RIP + '**/*.overrideController.meta', recursive=True):
        g = re.search(r'guid: (\w+)', open(m, encoding='utf8').read()); guid2path[g.group(1)] = m[:-5].replace(chr(92), '/')
idx()
def name_of(p):
    try: return re.search(r'm_Name: (.*)', open(p, encoding='utf8').read()).group(1)
    except Exception: return p
for p in sys.argv[1:]:
    t = open(RIP + p, encoding='utf8').read(); by = {}
    for d in re.split(r'\n(?=--- !u!)', t):
        m = re.match(r'--- !u!(\d+) &(\d+)', d)
        if m: by[m.group(2)] = (m.group(1), d)
    names = {i: re.search(r'm_Name: (.*)', d).group(1) for i, (k, d) in by.items() if k == '1'}
    print('#####', p)
    for i, (k, d) in by.items():
        if k not in ('95', '111'): continue
        go = names.get(re.search(r'm_GameObject: \{fileID: (\d+)\}', d).group(1))
        en = re.search(r'm_Enabled: (\d)', d)
        if k == '95':
            g = re.search(r'm_Controller: \{fileID: \d+, guid: (\w+)', d)
            cp = guid2path.get(g.group(1)) if g else None
            states = []
            if cp:
                ct = open(cp, encoding='utf8').read()
                for sd in re.split(r'\n(?=--- !u!)', ct):
                    if sd.startswith('--- !u!1102 '):
                        sn = re.search(r'm_Name: (.*)', sd).group(1); mg = re.search(r'm_Motion: \{fileID: \d+, guid: (\w+)', sd)
                        states.append(f"{sn}:{name_of(guid2path[mg.group(1)]) if mg and mg.group(1) in guid2path else '-'}")
                dflt = re.search(r'm_DefaultState: \{fileID: (\d+)', ct)
            print(f"  Animator on {go} en={en and en.group(1)} ctrl={cp and cp.split('/')[-1]} states={states}")
        else:
            cl = re.findall(r'guid: (\w+), type: 2', d)
            print(f"  Animation on {go} auto={re.search(r'm_PlayAutomatically: (\d)', d).group(1)} clips={[name_of(guid2path.get(c,'?')) for c in cl]}")
