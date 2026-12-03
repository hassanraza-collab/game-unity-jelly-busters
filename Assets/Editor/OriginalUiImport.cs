using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

/// <summary>
/// Brings the original game's UI prefabs (decompiled) into this project so popups use the exact original layout,
/// sprites and text styles instead of hand-measured copies.
///   1. BatchUiSetup: imports TMP Essential Resources and builds the Lato Black SDF font asset (the original font).
///   2. Tools/ui_import.py: copies a prefab and its sprites with their original GUIDs, remaps script references to
///      this project's UI / TextMeshPro scripts, strips the original game's own MonoBehaviours, and writes a JSON list of
///      the original text materials (outline / underlay values).
///   3. BatchUiFinish: recreates those text materials on our font and assigns them to the texts in the prefab.
/// </summary>
public static class OriginalUiImport
{
    const string FontPath = "Assets/UI/Fonts/LatoBlack SDF.asset";
    const int Padding = 18;     // room for the original thick outline + drop shadow (9 clipped them)

    /// <summary>Re-bakes the existing font asset with Padding (keeps its GUID so prefabs stay linked).</summary>
    public static void RepadFont()
    {
        var fa = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        var so = new SerializedObject(fa);
        so.FindProperty("m_AtlasPadding").intValue = Padding;
        so.ApplyModifiedProperties();
        fa.ClearFontAssetData(true);
        fa.TryAddCharacters(" !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~");
        fa.material.SetFloat("_GradientScale", Padding + 1);
        ApplyOriginalFaceInfo(fa);
        EditorUtility.SetDirty(fa);
        AssetDatabase.SaveAssets();
        Debug.Log("REPAD DONE padding=" + fa.atlasPadding);
    }

    public static void BatchUiSetup()
    {
        if (!Directory.Exists("Assets/TextMesh Pro"))
        {
            var pkg = Directory.GetFiles("Library/PackageCache", "TMP Essential Resources.unitypackage", SearchOption.AllDirectories);
            if (pkg.Length > 0) AssetDatabase.ImportPackage(pkg[0], false);
            AssetDatabase.Refresh();
        }
        if (AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath) == null)
        {
            Directory.CreateDirectory("Assets/UI/Fonts");
            var font = AssetDatabase.LoadAssetAtPath<Font>("Assets/Resources/Fonts/Lato-Black.otf");
            var fa = TMP_FontAsset.CreateFontAsset(font, 90, Padding, GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic, true);
            fa.name = "LatoBlack SDF";
            AssetDatabase.CreateAsset(fa, FontPath);
            fa.atlasTexture.name = "LatoBlack SDF Atlas";
            fa.material.name = "LatoBlack SDF Material";
            AssetDatabase.AddObjectToAsset(fa.atlasTexture, fa);
            AssetDatabase.AddObjectToAsset(fa.material, fa);
            fa.TryAddCharacters(" !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~");
            EditorUtility.SetDirty(fa);
            AssetDatabase.SaveAssets();
        }
        var f = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        string guid; long id;
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(f, out guid, out id);
        File.WriteAllText("Logs/ui_font.txt", guid + " " + id);
        Debug.Log("UISETUP DONE font=" + guid + " shader=" + (Shader.Find("TextMeshPro/Distance Field") != null));
    }

    /// <summary>
    /// The original font asset ("Lato-Black (2) SDF", face Merge Bold, point size 105) has tuned metrics: ascent 95.7,
    /// cap 71, mean 55, baseline -5, descent -26.25. Our generated asset gets the font file's own (ascent 0.75 em,
    /// baseline 0), which sets every label about 0.13 em higher than the real game. Copy the original's, scaled.
    /// </summary>
    static void ApplyOriginalFaceInfo(TMP_FontAsset fa)
    {
        var fi = fa.faceInfo;
        float k = fi.pointSize / 105f;
        fi.ascentLine = 95.7f * k; fi.capLine = 71f * k; fi.meanLine = 55f * k; fi.baseline = -5f * k;
        fi.descentLine = -26.25f * k; fi.lineHeight = 105.945f * k;
        fi.superscriptOffset = 78.75f * k; fi.subscriptOffset = -26.25f * k;
        fi.underlineOffset = -10.5f * k; fi.strikethroughOffset = 22f * k;
        fa.faceInfo = fi;
    }

    [System.Serializable] class TextMat { public float[] fontColor; public string faceTex; public bool vcolOutline; public string path; public string name; public float[] face; public float[] outline; public float outlineWidth; public float dilate; public float[] underlay; public float underlayX; public float underlayY; public float underlayDilate; public float underlaySoft; }
    [System.Serializable] class TextMatList { public string prefab; public TextMat[] items; }

    /// <summary>Finishes every prefab imported by tools/ui_import.py (one Logs/ui_textmats_*.json per prefab).</summary>
    public static void BatchUiFinish()
    {
        AssetDatabase.Refresh();
        foreach (var f in Directory.GetFiles("Logs", "ui_textmats_*.json")) FinishOne(f);
    }

    /// <summary>
    /// The original "ButtonCoin_TMP" sprite asset used by "Play On <sprite=0>800": coin big.png, 256 x 256 glyph,
    /// bearing Y 206.78, advance 261.1, scale 1.3. Rebuilt with the same metrics on our TMP sprite shader.
    /// </summary>
    static TMP_SpriteAsset CoinSpriteAsset()
    {
        const string path = "Assets/UI/Fonts/ButtonCoin_TMP.asset";
        var sa = AssetDatabase.LoadAssetAtPath<TMP_SpriteAsset>(path);
        if (sa != null)
        {
            if (sa.spriteGlyphTable.Count == 0) FillCoinTables(sa);
            if (sa.material == null)            // first version lost its material sub-asset
            {
                var m2 = new Material(Shader.Find("TextMeshPro/Sprite")) { name = "ButtonCoin_TMP Material" };
                m2.SetTexture("_MainTex", sa.spriteSheet);
                AssetDatabase.AddObjectToAsset(m2, sa);
                sa.material = m2;
                EditorUtility.SetDirty(sa);
                AssetDatabase.SaveAssets();
            }
            return sa;
        }
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/UI/Original/Res/areyousure/assets/materials/coin big.png");
        sa = ScriptableObject.CreateInstance<TMP_SpriteAsset>();
        sa.name = "ButtonCoin_TMP";
        sa.spriteSheet = tex;
        var mat = new Material(Shader.Find("TextMeshPro/Sprite")) { name = "ButtonCoin_TMP Material" };
        mat.SetTexture("_MainTex", tex);
        sa.material = mat;
        AssetDatabase.CreateAsset(sa, path);
        AssetDatabase.AddObjectToAsset(mat, sa);
        sa.material = mat;
        FillCoinTables(sa);
        return sa;
    }

    // Sets the version first so TMP's legacy upgrade (which rebuilds the tables from the empty old sprite list) never runs.
    static void FillCoinTables(TMP_SpriteAsset sa)
    {
        var so = new SerializedObject(sa);
        so.FindProperty("m_Version").stringValue = "1.1.0";
        so.ApplyModifiedPropertiesWithoutUndo();
        var fi = sa.faceInfo; fi.pointSize = 256; fi.scale = 1f; fi.ascentLine = 206.78f; fi.descentLine = -49.22f; fi.lineHeight = 256f;
        sa.faceInfo = fi;
        sa.spriteGlyphTable.Clear(); sa.spriteCharacterTable.Clear();
        var glyph = new TMP_SpriteGlyph(0, new UnityEngine.TextCore.GlyphMetrics(256, 256, 0, 206.78f, 261.1f), new UnityEngine.TextCore.GlyphRect(0, 0, 256, 256), 1.3f, 0);
        sa.spriteGlyphTable.Add(glyph);
        sa.spriteCharacterTable.Add(new TMP_SpriteCharacter(0xFFFE, glyph) { name = "coin big", scale = 1f });
        sa.UpdateLookupTables();
        EditorUtility.SetDirty(sa);
        AssetDatabase.SaveAssets();
    }

    static void FinishOne(string jsonPath)
    {
        var list = JsonUtility.FromJson<TextMatList>(File.ReadAllText(jsonPath));
        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        Directory.CreateDirectory("Assets/UI/Materials");
        var root = PrefabUtility.LoadPrefabContents(list.prefab);
        int n = 0;
        foreach (var it in list.items)
        {
            var t = root.transform.Find(it.path);
            if (t == null) { Debug.LogWarning("UIFINISH missing " + it.path); continue; }
            var tmp = t.GetComponent<TextMeshProUGUI>();
            if (tmp == null) continue;
            // V_COL_OUTLINE (original shader): the text's vertex colour tints the outline and shadow, the face stays white.
            // TMP tints the face instead, so bake that colour into a per-colour material and make the text white.
            Color vtint = Color.white;
            string matName = it.name;
            if (it.vcolOutline)
            {
                vtint = it.fontColor != null && it.fontColor.Length == 4 ? C(it.fontColor) : tmp.color;   // original colour: safe to re-run
                matName += "_" + ColorUtility.ToHtmlStringRGB(vtint);
                tmp.color = Color.white;
            }
            string mp = "Assets/UI/Materials/" + matName + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(mp);
            if (m == null)
            {
                m = new Material(font.material) { name = matName };
                AssetDatabase.CreateAsset(m, mp);
            }
            m.shader = Shader.Find("TextMeshPro/Distance Field");
            m.SetTexture("_MainTex", font.atlasTexture);
            m.SetColor("_FaceColor", C(it.face));
            var ftex = string.IsNullOrEmpty(it.faceTex) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(it.faceTex);
            m.SetTexture("_FaceTex", ftex);           // original gradient face (e.g. the gold win title)
            if (ftex != null) { tmp.horizontalMapping = TextureMappingOptions.Line; tmp.verticalMapping = TextureMappingOptions.Line; }
            // The original "Outline,Shadow" shader draws its outline outside the glyph; TMP's Distance Field shader centres
            // it on the edge, so width 0.9 would eat the white face. Equivalent look (checked against the real game in the
            // Editor): outline at a third of the width with the face dilated outward by the same amount, all scaled from
            // the original's gradient scale (10) to ours (Padding + 1).
            float gs = Padding + 1, k = 10f / gs;
            float ow = it.outlineWidth / 3f * 1.15f * k;
            m.SetFloat("_GradientScale", gs);
            m.SetFloat("_FaceDilate", (it.dilate + (it.outlineWidth > 0f ? 0.09f : 0f)) * k + ow);
            m.SetColor("_OutlineColor", C(it.outline) * vtint);
            m.SetFloat("_OutlineWidth", ow);
            if (it.outlineWidth > 0f) m.EnableKeyword("OUTLINE_ON"); else m.DisableKeyword("OUTLINE_ON");
            var ulc = C(it.underlay) * vtint; ulc.a = C(it.underlay).a;
            m.SetColor("_UnderlayColor", ulc);
            m.SetFloat("_UnderlayOffsetX", it.underlayX);
            m.SetFloat("_UnderlayOffsetY", it.underlayY * 8f * k);   // original shadow offset units -> TMP underlay units
            m.SetFloat("_UnderlayDilate", Mathf.Min(1f, it.underlayDilate * 0.9f * k + ow));
            m.SetFloat("_UnderlaySoftness", it.underlaySoft);
            if (it.underlay != null && it.underlay.Length == 4 && it.underlay[3] > 0f) m.EnableKeyword("UNDERLAY_ON"); else m.DisableKeyword("UNDERLAY_ON");
            EditorUtility.SetDirty(m);
            tmp.font = font;
            tmp.fontSharedMaterial = m;
            if (tmp.text.Contains("<sprite")) tmp.spriteAsset = CoinSpriteAsset();
            n++;
        }
        // AssetRipper trims a sprite's rect to its visible pixels when the texture is its own (e.g. the green button is
        // 230 x 192 inside a 256 x 220 texture). The original sprite covered the whole texture, and that transparent
        // margin is what lets a frame drawn behind at the same size show around it. Restore full-texture sprites.
        int padded = 0;
        foreach (var im in root.GetComponentsInChildren<UnityEngine.UI.Image>(true))
        {
            var sp = im.sprite;
            if (sp == null || sp.texture == null) continue;
            var tex = sp.texture;
            var r = sp.rect;
            if (r.width >= tex.width - 1 && r.height >= tex.height - 1) continue;
            if (!tex.name.StartsWith(sp.name)) continue;            // shared atlas texture: leave alone
            string spPath = "Assets/UI/Original/Padded/" + sp.name + ".asset";
            var full = AssetDatabase.LoadAssetAtPath<Sprite>(spPath);
            if (full == null)
            {
                Directory.CreateDirectory("Assets/UI/Original/Padded");
                var b = sp.border;
                var border = new Vector4(b.x + r.x, b.y + r.y, b.z + (tex.width - r.xMax), b.w + (tex.height - r.yMax));
                full = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), sp.pixelsPerUnit, 0, SpriteMeshType.FullRect, border);
                full.name = sp.name;
                AssetDatabase.CreateAsset(full, spPath);
            }
            im.sprite = full;
            padded++;
        }
        Debug.Log("UIFINISH padded sprites=" + padded);
        // Atlas sprites trimmed by the rip (their neighbours sit right next to them, so the margin can't be restored from
        // the texture): scale the image by trimmed / original size instead. Original sizes are known from their
        // untrimmed sibling art (e.g. the pause toggles are 180 px like Pause_Popup_Button_Frame).
        var atlasOriginal = new Dictionary<string, float> { { "Pause_Popup_Music", 180f }, { "Pause_Popup_Sound", 180f }, { "Pause_Popup_Haptic", 180f }, { "Pause_Popup_Support", 180f } };
        foreach (var im in root.GetComponentsInChildren<UnityEngine.UI.Image>(true))
        {
            if (im.sprite == null) continue;
            foreach (var kv in atlasOriginal)
                if (im.sprite.name.StartsWith(kv.Key))
                {
                    im.transform.localScale = new Vector3(im.sprite.rect.width / kv.Value, im.sprite.rect.height / kv.Value, 1f);
                    break;
                }
        }
        PrefabUtility.SaveAsPrefabAsset(root, list.prefab);
        PrefabUtility.UnloadPrefabContents(root);
        AssetDatabase.SaveAssets();
        Debug.Log("UIFINISH DONE texts=" + n + " of " + list.items.Length);
    }

    static Color C(float[] v) { return v == null || v.Length < 4 ? Color.clear : new Color(v[0], v[1], v[2], v[3]); }
}
