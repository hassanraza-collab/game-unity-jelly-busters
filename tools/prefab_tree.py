"""Print a prefab's hierarchy: name, active flag, rect (anchor/pos/size), image sprite and text. Usage: prefab_tree.py <prefab> [maxdepth]"""
import re, sys, json, os
idx = json.load(open(os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), 'Logs', 'rip_guids.json')))
s = open(sys.argv[1], encoding='utf-8').read()
maxd = int(sys.argv[2]) if len(sys.argv) > 2 else 99
parts = re.split(r'(?m)^--- !u!(\d+) &(-?\d+).*\n', s)
objs = {}
for i in range(1, len(parts), 3):
    objs[parts[i + 1]] = (parts[i], parts[i + 2])
go_name, go_comps, tr_children, tr_go, go_tr, go_active = {}, {}, {}, {}, {}, {}
for fid, (t, b) in objs.items():
    if t == '1':
        go_name[fid] = re.search(r'm_Name: (.*)', b).group(1).strip()
        go_active[fid] = re.search(r'm_IsActive: (\d)', b).group(1)
        go_comps[fid] = re.findall(r'component: \{fileID: (-?\d+)\}', b)
    if t in ('4', '224'):
        mm = re.search(r'm_GameObject: \{fileID: (-?\d+)\}', b)
        if not mm: continue
        g = mm.group(1)
        tr_go[fid] = g; go_tr[g] = fid
        tr_children[fid] = re.findall(r'- \{fileID: (-?\d+)\}', b.split('m_Children:')[1].split('m_Father')[0]) if 'm_Children:' in b else []
roots = [fid for fid, (t, b) in objs.items() if t in ('4', '224') and re.search(r'm_Father: \{fileID: 0\}', b)]
def desc(tr):
    t, b = objs[tr]
    out = ''
    if t == '224' and 'm_AnchorMin' in b:
        g = lambda k: (re.search(k + r': \{x: ([-\d.e]+), y: ([-\d.e]+)', b) or re.search('()()', '')).groups()
        out += ' a%s-%s p%s s%s' % (g('m_AnchorMin'), g('m_AnchorMax'), g('m_AnchoredPosition'), g('m_SizeDelta'))
    for c in go_comps.get(tr_go.get(tr), []):
        ct, cb = objs.get(c, ('', ''))
        m = re.search(r'm_Sprite: \{fileID: \d+, guid: ([0-9a-f]{32})', cb)
        if m: out += ' IMG:' + os.path.basename(idx.get(m.group(1), '?'))
        m = re.search(r'm_text: (.*)', cb)
        if m: out += ' TXT:' + m.group(1)[:40]
        m = re.search(r'm_SourcePrefab: \{fileID: \d+, guid: ([0-9a-f]{32})', cb)
    return out
def walk(tr, d):
    if d > maxd: return
    g = tr_go.get(tr)
    if g not in go_name:
        print('  ' * d + '(nested prefab)'); return
    print('  ' * d + go_name[g] + ('' if go_active[g] == '1' else ' [off]') + desc(tr))
    for c in tr_children.get(tr, []):
        if c in objs: walk(c, d + 1)
for r in roots: walk(r, 0)
# nested prefab instances
for fid, (t, b) in objs.items():
    if t == '1001':
        m = re.search(r'm_SourcePrefab: \{fileID: \d+, guid: ([0-9a-f]{32})', b)
        print('PREFAB INSTANCE', idx.get(m.group(1), m.group(1)) if m else '?')
