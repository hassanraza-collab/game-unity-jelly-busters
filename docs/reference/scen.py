import os, re, json, sys, collections
ROOT = r"D:\Projects\Ripped\Jelly\ExportedProject\Assets"
guidmap = {}
for d, _, fs in os.walk(ROOT):
    for f in fs:
        if f.endswith('.meta'):
            try:
                with open(os.path.join(d, f), encoding='utf-8', errors='ignore') as h:
                    for line in h:
                        if line.startswith('guid:'):
                            guidmap[line.split()[1]] = os.path.relpath(os.path.join(d, f[:-5]), ROOT); break
            except Exception: pass

SKIP = {'$type','executingInProgress','muted','WaitForComplete','InjectCommand'}
docre = re.compile(r'^--- !u!(\d+) &(-?\d+)', re.M)

def parse(path):
    txt = open(path, encoding='utf-8', errors='ignore').read()
    parts = docre.split(txt)
    docs = {}
    for i in range(1, len(parts), 3):
        docs[parts[i+1]] = (parts[i], parts[i+2])
    names = {}
    for fid, (cls, body) in docs.items():
        if cls == '1':
            m = re.search(r'm_Name: (.*)', body)
            names[fid] = m.group(1).strip() if m else '?'
    # also stripped prefab instance names unknown
    out = []
    for fid, (cls, body) in docs.items():
        if cls != '114' or 'commandsJson:' not in body: continue
        go = re.search(r'm_GameObject: \{fileID: (-?\d+)', body).group(1)
        name = names.get(go, '?go' + go)
        saved = {}
        for k, sfid, sguid in re.findall(r'- key: (\S+)\n\s+savedObject: \{fileID: (-?\d+)(?:, guid: (\w+))?', body):
            if sguid:
                saved[k] = os.path.basename(guidmap.get(sguid, sguid))
            else:
                d = docs.get(sfid)
                if d and d[0] == '1': saved[k] = 'GO:' + names.get(sfid, '')
                elif d:
                    m = re.search(r'm_GameObject: \{fileID: (-?\d+)', d[1])
                    saved[k] = 'C%s@%s' % (d[0], names.get(m.group(1), '') if m else '')
                else: saved[k] = 'fid' + sfid
        cmds = []
        block = body.split('commandsJson:')[1].split('savedObjects:')[0]
        for s in re.findall(r'^\s+- "((?:[^"\\]|\\.)*)"', block, re.M):
            try:
                j = json.loads(json.loads('"' + s + '"'))
            except Exception as e:
                cmds.append('PARSEERR'); continue
            t = j.get('$type', '').split(',')[0].split('.')[-1]
            kv = []
            for k, v in j.items():
                if k in SKIP: continue
                if isinstance(v, dict) and 'guid' in v:
                    v = saved.get(v['guid'], '?')
                elif isinstance(v, (dict, list)):
                    v = json.dumps(v, separators=(',', ':'))[:120]
                if v in (False, None, '', 0, 0.0) and k not in ('_hapticFeedbackType',): continue
                kv.append('%s=%s' % (k.lstrip('_'), v))
            if j.get('WaitForComplete'): kv.append('WAIT')
            cmds.append(t + '(' + ', '.join(kv) + ')')
        mode = re.search(r'loopScenario: (\d)', body)
        out.append((name, cmds, 'loop' if mode and mode.group(1) == '1' else ''))
    return out

if __name__ == '__main__':
    files = sys.argv[1:]
    for f in files:
        p = os.path.join(ROOT, 'GameObject', f) if not os.path.isabs(f) else f
        res = parse(p)
        if not res: continue
        print('#####', os.path.basename(p))
        for name, cmds, loop in res:
            print('  [%s]%s' % (name, ' LOOP' if loop else ''))
            for c in cmds: print('     ' + c)
