"""For original popup prefabs: what their _openPopup / _closePopup scenarios play (clip names), then dump those clips."""
import re, sys, glob, json, subprocess
RIP = 'D:/Projects/Ripped/Jelly/ExportedProject/Assets/'
clips = {}
for f in glob.glob(RIP + 'AnimationClip/*.anim'): clips[f.replace(chr(92), '/').split('/')[-1][:-5]] = f.replace(chr(92), '/')
def docs(p):
    t = open(p, encoding='utf8').read(); by = {}
    for d in re.split(r'\n(?=--- !u!)', t):
        m = re.match(r'--- !u!(\d+) &(\d+)', d)
        if m: by[m.group(2)] = (m.group(1), d)
    return by
for p in sys.argv[1:]:
    by = docs(RIP + p); print('#####', p)
    for k, d in by.values():
        for fld in ('_openPopup', '_closePopup'):
            m = re.search(fld + r': \{fileID: (\d+)\}', d)
            if not m: continue
            fid = m.group(1)
            if fid == '0': print('  ', fld, '-> none (default PopUp tween)'); continue
            sd = by[fid][1].replace('\n', '').replace('\\"', '"')
            names = re.findall(r'"(?:CurrentAnimationName|_animationName)": "([^"]+)"', sd)
            types = re.findall(r'ScenarioActions\.(?:Common\.ScenarioEditor\.ScenarioActions\.)?(\w+), Assembly', sd)
            print('  ', fld, '->', types, names)
            for n in set(names):
                if n in clips: subprocess.run([sys.executable, 'tools/anim_dump.py', clips[n]])
                else: print('     (clip', n, 'not found by name)')
