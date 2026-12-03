"""Dump a Unity .anim (YAML) clip: length, then every float/position/scale/euler curve as path.attr: t=value keys."""
import sys, re
def dump(p, brief=False):
    t = open(p, encoding='utf8').read()
    m = re.search(r'm_StopTime: ([\d.e-]+)', t); print('==', p.split('/')[-1], 'length', m and m.group(1), 'loop', re.search(r'm_LoopTime: (\d)', t).group(1))
    for sec in ['m_PositionCurves', 'm_ScaleCurves', 'm_EulerCurves', 'm_FloatCurves', 'm_PPtrCurves']:
        body = re.search(sec + r':(.*?)\n  m_\w+:', t, re.S)
        if not body or body.group(1).strip() == '[]': continue
        for cur in re.split(r'\n  - (?=curve:|serializedVersion)', body.group(1)):
            path = re.search(r'path: (.*)', cur); attr = re.search(r'attribute: (.*)', cur)
            keys = re.findall(r'time: ([\d.e-]+)\s+value: (\{[^}]*\}|[-\d.e]+)', cur)
            if not keys:
                keys = re.findall(r'time: ([\d.e-]+)\s+value: \{fileID: (\d+)', cur)
            if not keys: continue
            ks = '  '.join(f"{float(a):.3f}={re.sub(r'[{} ]|[xyzw]:', '', b)}" for a, b in keys)
            print(f"  {sec[2:-6]:8s} {(path.group(1) if path else '').strip()!s:50.50s} {(attr.group(1) if attr else ''):28.28s} {ks}")
for p in sys.argv[1:]: dump(p)
