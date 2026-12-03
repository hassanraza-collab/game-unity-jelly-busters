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


UGUI_BY_FIELDS = [   # (fields that identify the class, our script GUID)
    (('m_Sprite', 'm_Type', 'm_FillMethod'), 'fe87c0e1cc204ed48ad3b37840f39efc'),        # Image
    (('m_Texture', 'm_UVRect'), '1344c3c82d62a2a41a3576d8abb8e3ea'),                    # RawImage
    (('m_ShowMaskGraphic',), '31a19414c41e5ae4aae2af33fee712f6'),                        # Mask
    (('m_Softness',), '3312d7739989d2b4e91e6319e9a96d76'),                              # RectMask2D
    (('m_IgnoreReversedGraphics',), 'dc42784cf147c0c48a680349fa168899'),                # GraphicRaycaster
    (('m_HorizontalFit', 'm_VerticalFit'), '3245ec927659c4140ac4f8d17403cc18'),          # ContentSizeFitter
    (('m_IgnoreLayout', 'm_MinWidth'), '306cc8c2b49d7114eaa3623786fc2126'),              # LayoutElement
    (('m_UiScaleMode',), '0cd44c1031e13a943bb63640046fad76'),                            # CanvasScaler
    (('m_StartCorner', 'm_CellSize'), '8a8695521f0d02e499659fee002a26c2'),               # GridLayoutGroup
    (('m_AspectMode',), '86710e43de46f6f4bac7c8e50813a599'),                             # AspectRatioFitter
    (('m_IsOn', 'onValueChanged'), '9085046f02f69544eb97fd06b6048fe2'),                  # Toggle
    (('m_OnClick', 'm_TargetGraphic'), '4e29b1a8efbd4b44bb3f3716e73f07ff'),              # Button (+ MoonActive subclass)
]
HLG, VLG = '30649d3a9faa99c48a7b1166b86bf2a0', '59f8146938fff824cb5fd77236b75775'


def classify(body, key):
    """Our script GUID for an original MonoBehaviour, or None to strip it (the original game's own logic)."""
    if key is None:
        return None
    if key in REMAP:
        return REMAP[key]
    fields = set(re.findall(r'(?m)^  (\w+):', body))
    if 'm_text' in fields and 'm_fontAsset' in fields:
        return 'f4688fdb7df04437aeb418b961361dc5'                    # any TMP text subclass -> TextMeshProUGUI
    if key[1] not in (UGUI, ZEN) and not ('m_OnClick' in fields and 'm_TargetGraphic' in fields):
        return None
    if 'm_ChildAlignment' in fields and 'm_ChildForceExpandWidth' in fields:
        return HLG if key[0] == '-405508275' else VLG
    for need, g in UGUI_BY_FIELDS:
        if all(f in fields for f in need):
            return g
    return None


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
    dst = os.path.join(PROJ, 'Assets', 'UI', 'Original', rel.replace('Resources/', 'Res/'))   # no Resources folders: they ship whole
    if not os.path.exists(dst):
        os.makedirs(os.path.dirname(dst), exist_ok=True)
        shutil.copy2(src, dst)
        shutil.copy2(src + '.meta', dst + '.meta')
    idx_out.add(rel)


def remap_scripts_in_file(dst):
    """Animation clips bind curves to a component by its script: point them at our UI / TMP scripts."""
    txt = open(dst, encoding='utf-8', errors='ignore').read()
    def rep(m):
        key = (m.group(1), m.group(2))
        g = REMAP.get(key)
        if g is None and key[1] == UGUI and key[0] == '-765806418':
            g = 'fe87c0e1cc204ed48ad3b37840f39efc'
        return 'script: {fileID: 11500000, guid: %s, type: 3}' % g if g else m.group(0)
    new = re.sub(r'script: \{fileID: (-?\d+), guid: ([0-9a-f]{32}), type: 3\}', rep, txt)
    if new != txt:
        open(dst, 'w', encoding='utf-8', newline='\n').write(new)


def copy_deps(rel, idx, copied):
    if rel in copied:
        return
    copy_with_meta(rel, copied)
    if rel.endswith('.anim'):
        remap_scripts_in_file(os.path.join(PROJ, 'Assets', 'UI', 'Original', rel.replace('Resources/', 'Res/')))
    txt = open(os.path.join(RIP, rel), encoding='utf-8', errors='ignore').read()
    for g in set(re.findall(r'guid: ([0-9a-f]{32})', txt)):
        r2 = idx.get(g, '')
        if r2.endswith(('.controller', '.anim', '.overrideController')):
            copy_deps(r2, idx, copied)


FACE_TEX = {}
KEEP_LEGACY = os.environ.get('KEEP_LEGACY') == '1'


def mat_style(path):
    s = open(os.path.join(RIP, path), encoding='utf-8').read()
    vk = re.search(r'm_ValidKeywords:\n((?:  - .*\n)*)', s)
    kw = set(re.findall(r'- (\S+)', vk.group(1))) if vk else set(re.findall(r'[A-Z_]{4,}', s))
    on = lambda k: k in kw
    ft = ''
    if on('FACE_TEX_ON'):
        m = re.search(r'_FaceTex:\s*\n\s*m_Texture: \{fileID: \d+, guid: ([0-9a-f]{32})', s)
        if m and m.group(1) in FACE_TEX:
            ft = FACE_TEX[m.group(1)]

    def col(k):
        m = re.search(r'(?:- )?' + k + r': \{r: ([-\d.e]+), g: ([-\d.e]+), b: ([-\d.e]+), a: ([-\d.e]+)\}', s)
        return [float(x) for x in m.groups()] if m else None

    def flt(k, d=0.0):
        m = re.search(r'(?:- )?' + k + r': ([-\d.e]+)', s)
        return float(m.group(1)) if m else d
    if on('SHADOW_ON'):      # the original custom shader's drop shadow == TMP underlay
        return dict(faceTex=ft, vcolOutline=on('V_COL_OUTLINE'),face=col('_FaceColor') or [1, 1, 1, 1], outline=col('_OutlineColor') or [0, 0, 0, 1],
                    outlineWidth=flt('_OutlineWidth') if on('OUTLINE_ON') else 0.0, dilate=flt('_FaceDilate'),
                    underlay=col('_ShadowColor') or [0, 0, 0, 0], underlayX=flt('_ShadowOffsetX'),
                    underlayY=flt('_ShadowOffsetY'), underlayDilate=flt('_ShadowDilate'), underlaySoft=flt('_ShadowSoftness'))
    ul = col('_UnderlayColor') or [0, 0, 0, 0]
    if not on('UNDERLAY_ON') and not on('UNDERLAY_INNER'):
        ul = [ul[0], ul[1], ul[2], 0.0]          # keyword off in the original: no underlay drawn
    return dict(faceTex=ft, vcolOutline=on('V_COL_OUTLINE'), face=col('_FaceColor') or [1, 1, 1, 1], outline=col('_OutlineColor') or [0, 0, 0, 1],
                outlineWidth=flt('_OutlineWidth') if on('OUTLINE_ON') else 0.0, dilate=flt('_FaceDilate'),
                underlay=ul, underlayX=flt('_UnderlayOffsetX'),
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
        if 'stripped' in hdr:                # placeholder for an object of a nested prefab instance
            kept.append([t, fid, hdr, body]); continue
        if t == '111' and not KEEP_LEGACY:   # legacy Animation (kept with KEEP_LEGACY=1: built-in, its clips are copied)
            strip.add(fid); continue
        if t == '114':
            m = re.search(r'm_Script: \{fileID: (-?\d+), guid: ([0-9a-f]+), type: \d\}', body)
            target = classify(body, (m.group(1), m.group(2)) if m else None)
            if target is None:
                strip.add(fid); continue
            body = body.replace(m.group(0), 'm_Script: {fileID: 11500000, guid: %s, type: 3}' % target)
        kept.append([t, fid, hdr, body])
    # objects, names, hierarchy
    go_name, comp_go, tr_father, go_tr = {}, {}, {}, {}
    for t, fid, hdr, body in kept:
        if t == '1':
            go_name[fid] = re.search(r'm_Name: (.*)', body).group(1).strip()
            for c in re.findall(r'component: \{fileID: (-?\d+)\}', body):
                comp_go[c] = fid
        if t in ('4', '224'):
            mg = re.search(r'm_GameObject: \{fileID: (-?\d+)\}', body)
            mf = re.search(r'm_Father: \{fileID: (-?\d+)\}', body)
            if mg and mf:
                go_tr[mg.group(1)] = fid
                tr_father[fid] = mf.group(1)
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
            if go_name.get(fid) in ('REF', 'REFERENCE', 'reference'):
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
        # animator controllers / clips / override controllers: built-in types, copy with their GUIDs (recursively)
        for g in set(re.findall(r'guid: ([0-9a-f]{32})', body)):
            rel = idx.get(g, '')
            if rel.endswith(('.controller', '.anim', '.overrideController')):
                copy_deps(rel, idx, copied)
        # image materials: drop (custom shaders)
        if 'fe87c0e1cc204ed48ad3b37840f39efc' in body:
            body = re.sub(r'm_Material: \{fileID: \d+, guid: [0-9a-f]+, type: \d\}', 'm_Material: {fileID: 0}', body)
        if 'f4688fdb7df04437aeb418b961361dc5' in body:
            mg = re.search(r'm_sharedMaterial: \{fileID: \d+, guid: ([0-9a-f]{32})', body)
            mrel = idx.get(mg.group(1)) if mg else None
            go = comp_go.get(fid)
            if go and mrel:
                mtxt = open(os.path.join(RIP, mrel), encoding='utf-8', errors='ignore').read()
                if 'FACE_TEX_ON' in mtxt:
                    fm = re.search(r'_FaceTex:\s*\n\s*m_Texture: \{fileID: \d+, guid: ([0-9a-f]{32})', mtxt)
                    if fm and fm.group(1) in idx:
                        copy_with_meta(idx[fm.group(1)], copied)
                        FACE_TEX[fm.group(1)] = 'Assets/UI/Original/' + idx[fm.group(1)].replace('Resources/', 'Res/')
                st = mat_style(mrel)
                fc = re.search(r'm_fontColor: \{r: ([-\d.e]+), g: ([-\d.e]+), b: ([-\d.e]+), a: ([-\d.e]+)\}', body)
                st['fontColor'] = [float(x) for x in fc.groups()] if fc else [1, 1, 1, 1]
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
    name = os.path.splitext(os.path.basename(out_rel))[0]
    json.dump({'prefab': out_rel.replace('\\', '/'), 'items': texts}, open(os.path.join(PROJ, 'Logs', 'ui_textmats_%s.json' % name), 'w'), indent=1)
    print('stripped', len(strip), 'copied', len(copied), 'texts', len(texts))


if __name__ == '__main__':
    a = sys.argv[1:]
    for i in range(0, len(a), 2):
        main(a[i], a[i + 1])
