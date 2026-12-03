"""Copy one of the original game's UI prefabs (decompiled with AssetRipper) into this project.

Usage: python Tools/ui_import.py <prefab in the rip, relative to its Assets> <output prefab under Assets/>

- Remaps script references to this project's UI / TextMeshPro scripts (Image, Button, layout groups, TMP text).
- Strips the original game's own MonoBehaviours and legacy Animation components (they reference code we don't have).
- Clears persistent onClick calls (we wire buttons in code).
- Copies every referenced sprite (.asset) and its texture with their original GUIDs into Assets/UI/Original/.
- Writes Logs/ui_textmats.json: for each text, its path in the prefab and the original material's style values,
  which OriginalUiImport.BatchUiFinish recreates on our Lato Black font.
"""
import json, os, re, shutil, sys

RIP = 'D:/Projects/Ripped/Jelly/ExportedProject/Assets'
PROJ = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

UGUI = 'd3e719b59ab71ba3f6b398058c866280'      # the rip's UnityEngine.UI.dll
ZEN = '6bcfc370c6005620f0941f3101f23ce8'       # the rip's MoonActive.ZenMatch.Common.dll (button subclass)
REMAP = {
    ('-765806418', UGUI): 'fe87c0e1cc204ed48ad3b37840f39efc',   # Image
    ('1301386320', UGUI): 'dc42784cf147c0c48a680349fa168899',   # GraphicRaycaster
    ('-405508275', UGUI): '30649d3a9faa99c48a7b1166b86bf2a0',   # HorizontalLayoutGroup
    ('927687365', ZEN): '4e29b1a8efbd4b44bb3f3716e73f07ff',     # button subclass -> Button
    ('11500000', 'cab40609597d1ba6aece21ee81a779fc'): 'f4688fdb7df04437aeb418b961361dc5',  # TMP text -> TextMeshProUGUI
}


def guid_index():
    cache = os.path.join(PROJ, 'Logs', 'rip_guids.json')
    if os.path.exists(cache):
        return json.load(open(cache, encoding='utf-8'))
    idx = {}
    for d, _, fs in os.walk(RIP):
        for f in fs:
            if f.endswith('.meta'):
                p = os.path.join(d, f)
                try:
                    m = re.search(r'guid: ([0-9a-f]{32})', open(p, encoding='utf-8', errors='ignore').read(2000))
                except OSError:
                    continue
                if m:
                    idx[m.group(1)] = os.path.relpath(p[:-5], RIP).replace('\\', '/')
    json.dump(idx, open(cache, 'w', encoding='utf-8'))
    return idx


def copy_with_meta(rel, idx_out):
    src = os.path.join(RIP, rel)
    dst = os.path.join(PROJ, 'Assets', 'UI', 'Original', rel)
    if not os.path.exists(dst):
        os.makedirs(os.path.dirname(dst), exist_ok=True)
        shutil.copy2(src, dst)
        shutil.copy2(src + '.meta', dst + '.meta')
    idx_out.add(rel)


def mat_style(path):
    s = open(os.path.join(RIP, path), encoding='utf-8').read()

    def col(k):
        m = re.search(r'(?:- )?' + k + r': \{r: ([-\d.e]+), g: ([-\d.e]+), b: ([-\d.e]+), a: ([-\d.e]+)\}', s)
        return [float(x) for x in m.groups()] if m else None

    def flt(k, d=0.0):
        m = re.search(r'(?:- )?' + k + r': ([-\d.e]+)', s)
        return float(m.group(1)) if m else d
    if 'SHADOW_ON' in s:      # the original custom shader's drop shadow == TMP underlay
        return dict(face=col('_FaceColor') or [1, 1, 1, 1], outline=col('_OutlineColor') or [0, 0, 0, 1],
                    outlineWidth=flt('_OutlineWidth') if 'OUTLINE_ON' in s else 0.0, dilate=flt('_FaceDilate'),
                    underlay=col('_ShadowColor') or [0, 0, 0, 0], underlayX=flt('_ShadowOffsetX'),
                    underlayY=flt('_ShadowOffsetY'), underlayDilate=flt('_ShadowDilate'), underlaySoft=flt('_ShadowSoftness'))
    return dict(face=col('_FaceColor') or [1, 1, 1, 1], outline=col('_OutlineColor') or [0, 0, 0, 1],
                outlineWidth=flt('_OutlineWidth'), dilate=flt('_FaceDilate'),
                underlay=col('_UnderlayColor') or [0, 0, 0, 0], underlayX=flt('_UnderlayOffsetX'),
                underlayY=flt('_UnderlayOffsetY'), underlayDilate=flt('_UnderlayDilate'), underlaySoft=flt('_UnderlaySoftness'))


def main(src_rel, out_rel):
    idx = guid_index()
    font = open(os.path.join(PROJ, 'Logs', 'ui_font.txt')).read().split()
    s = open(os.path.join(RIP, src_rel), encoding='utf-8').read()
    parts = re.split(r'(?m)^(--- !u!\d+ &-?\d+.*\n)', s)
    head, docs = parts[0], [(parts[i], parts[i + 1]) for i in range(1, len(parts), 2)]
    strip = set()
    kept = []
    for hdr, body in docs:
        t, fid = re.match(r'--- !u!(\d+) &(-?\d+)', hdr).groups()
        if t == '111':                       # legacy Animation
            strip.add(fid); continue
        if t == '114':
            m = re.search(r'm_Script: \{fileID: (-?\d+), guid: ([0-9a-f]+), type: \d\}', body)
            key = (m.group(1), m.group(2)) if m else None
            if key not in REMAP:
                strip.add(fid); continue
            body = body.replace(m.group(0), 'm_Script: {fileID: 11500000, guid: %s, type: 3}' % REMAP[key])
        kept.append([t, fid, hdr, body])
    # objects, names, hierarchy
    go_name, comp_go, tr_father, go_tr = {}, {}, {}, {}
    for t, fid, hdr, body in kept:
        if t == '1':
            go_name[fid] = re.search(r'm_Name: (.*)', body).group(1).strip()
            for c in re.findall(r'component: \{fileID: (-?\d+)\}', body):
                comp_go[c] = fid
        if t in ('4', '224'):
            go_tr[re.search(r'm_GameObject: \{fileID: (-?\d+)\}', body).group(1)] = fid
            tr_father[fid] = re.search(r'm_Father: \{fileID: (-?\d+)\}', body).group(1)
    tr_go = {v: k for k, v in go_tr.items()}

    def path_of(go):
        names, tr = [], go_tr[go]
        while tr_father.get(tr, '0') != '0':
            names.append(go_name[tr_go[tr]]); tr = tr_father[tr]
        return '/'.join(reversed(names))
    copied, texts = set(), []
    out = [head]
    for t, fid, hdr, body in kept:
        if t == '1':
            body = ''.join(l for l in body.splitlines(True) if not any(('fileID: %s}' % x) in l for x in strip if 'component:' in l))
            if go_name.get(fid) == 'REF':
                body = re.sub(r'm_IsActive: \d', 'm_IsActive: 0', body)
        # clear persistent calls (they target the original game's scripts)
        body = re.sub(r'(m_PersistentCalls:\n\s+m_Calls:)\n(?:\s+- .*\n(?:\s{8,}.*\n)*)+', r'\1 []\n', body)
        # sprites
        for g in set(re.findall(r'm_Sprite: \{fileID: 21300000, guid: ([0-9a-f]{32})', body)):
            rel = idx.get(g)
            if not rel:
                continue
            copy_with_meta(rel, copied)
            sp = open(os.path.join(RIP, rel), encoding='utf-8', errors='ignore').read() if rel.endswith('.asset') else ''
            for tg in set(re.findall(r'guid: ([0-9a-f]{32})', sp)):
                if tg in idx and idx[tg].lower().endswith(('.png', '.tga', '.psd', '.jpg')):
                    copy_with_meta(idx[tg], copied)
        # image materials: drop (custom shaders)
        if 'fe87c0e1cc204ed48ad3b37840f39efc' in body:
            body = re.sub(r'm_Material: \{fileID: \d+, guid: [0-9a-f]+, type: \d\}', 'm_Material: {fileID: 0}', body)
        if 'f4688fdb7df04437aeb418b961361dc5' in body:
            mg = re.search(r'm_sharedMaterial: \{fileID: \d+, guid: ([0-9a-f]{32})', body)
            mrel = idx.get(mg.group(1)) if mg else None
            go = comp_go.get(fid)
            if go and mrel:
                st = mat_style(mrel)
                st.update(path=path_of(go), name=os.path.splitext(os.path.basename(mrel))[0].replace('Lato-Black (2) SDF ', 'Lato '))
                texts.append(st)
            body = re.sub(r'm_fontAsset: \{[^}]*\}', 'm_fontAsset: {fileID: %s, guid: %s, type: 2}' % (font[1], font[0]), body)
            body = re.sub(r'm_sharedMaterial: \{[^}]*\}', 'm_sharedMaterial: {fileID: 0}', body)
            body = re.sub(r'm_fontSharedMaterials: \[[^\]]*\]', 'm_fontSharedMaterials: []', body)
            body = re.sub(r'm_fontMaterial: \{[^}]*\}', 'm_fontMaterial: {fileID: 0}', body)
            body = re.sub(r'm_fontMaterials: \[[^\]]*\]', 'm_fontMaterials: []', body)
            body = re.sub(r'm_spriteAsset: \{[^}]*\}', 'm_spriteAsset: {fileID: 0}', body)
        out.append(hdr + body)
    dst = os.path.join(PROJ, out_rel)
    os.makedirs(os.path.dirname(dst), exist_ok=True)
    open(dst, 'w', encoding='utf-8', newline='\n').write(''.join(out))
    json.dump({'prefab': out_rel.replace('\\', '/'), 'items': texts}, open(os.path.join(PROJ, 'Logs', 'ui_textmats.json'), 'w'), indent=1)
    print('stripped', len(strip), 'copied', len(copied), 'texts', len(texts))


if __name__ == '__main__':
    main(sys.argv[1], sys.argv[2])
