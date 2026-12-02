"""Convert original Unity AnimationClip YAML files (from the decompiled dump) into a JsonUtility-friendly file.

Usage: python tools/anim2json.py <AnimationClip dir> <out json> <clip names...>
Output: {"clips":[{"name","length","tracks":[{"path","prop","attr","t":[...],"x":[...],"y":[...],"z":[...]}]}]}
prop is euler | pos | scale | float (attr holds the float property, e.g. blendShape.SquashStretch).
"""
import json, re, sys, os

NUM = r'[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?|[-+]?Infinity|NaN'

def parse_val(s):
    s = s.strip()
    if s.startswith('{'):
        d = dict(re.findall(r'(\w): (' + NUM + ')', s))
        return [float(d.get('x', 0)), float(d.get('y', 0)), float(d.get('z', 0))]
    return [float(s), 0.0, 0.0]

def section(text, name):
    m = re.search(r'\n  ' + name + r':(.*?)(?=\n  m_\w+:)', text, re.S)
    if not m or m.group(1).strip() in ('[]', ''):
        return []
    blocks = re.split(r'\n  - ', '\n' + m.group(1))
    return [b for b in blocks if 'm_Curve' in b]

def convert(path):
    text = open(path, encoding='utf-8', errors='ignore').read()
    name = re.search(r'm_Name: (.*)', text).group(1).strip()
    stop = re.search(r'm_StopTime: (' + NUM + ')', text)
    clip = {'name': name, 'length': float(stop.group(1)) if stop else 0.0, 'tracks': []}
    for sec, prop in (('m_EulerCurves', 'euler'), ('m_PositionCurves', 'pos'), ('m_ScaleCurves', 'scale'), ('m_FloatCurves', 'float')):
        for b in section(text, sec):
            keys = re.findall(r'time: (' + NUM + r')\n\s+value: (\{[^}]*\}|' + NUM + ')', b)
            if not keys:
                continue
            p = re.search(r'\n\s+path: (.*)', b)
            a = re.search(r'\n\s+attribute: (.*)', b)
            tr = {'path': p.group(1).strip() if p else '', 'prop': prop, 'attr': a.group(1).strip() if (a and prop == 'float') else '',
                  't': [], 'x': [], 'y': [], 'z': []}
            for t, v in keys:
                x, y, z = parse_val(v)
                tr['t'].append(round(float(t), 5)); tr['x'].append(round(x, 5)); tr['y'].append(round(y, 5)); tr['z'].append(round(z, 5))
            clip['tracks'].append(tr)
    return clip

if __name__ == '__main__':
    src, out, names = sys.argv[1], sys.argv[2], sys.argv[3:]
    clips = [convert(os.path.join(src, n + '.anim')) for n in names]
    json.dump({'clips': clips}, open(out, 'w'), indent=1)
    for c in clips:
        print(c['name'], c['length'], [(t['prop'], t['path'].split('/')[-1], t['attr'], len(t['t'])) for t in c['tracks']])
