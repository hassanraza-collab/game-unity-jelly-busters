using System.Collections.Generic;
using UnityEngine;

namespace JellyBusters
{
    /// <summary>
    /// Minimal player for the original's Spine 4.2 win jelly (Jelly_Win_Animation: json + atlas + png in Resources/Spine).
    /// Supports exactly what that file uses: bones (translate / rotate / scale, normal inheritance), region and weighted /
    /// unweighted mesh attachments, slots in draw order, and rotate / translate / translatex / translatey / scale / scalex /
    /// scaley bone timelines with linear, stepped and Bezier curves. Rendered as one mesh (1 spine unit = UnitScale world).
    /// </summary>
    public class SpinePlayer : MonoBehaviour
    {
        class Bone { public string name; public int parent = -1; public float x, y, rot, sx = 1, sy = 1; public float ax, ay, arot, asx, asy; public float a, b, c, d, wx, wy; }
        class Key { public float t; public float[] v; public float[] curve; public bool stepped; }
        class Timeline { public int bone; public string type; public List<Key> keys = new List<Key>(); }
        class Attach { public int slotBone; public bool mesh; public float[] verts; public bool weighted; public int[] tris; public Vector2[] uv; public int vcount; }
        class Region { public float u, v, u2, v2; public int w, h, ox, oy, ow, oh; public bool rot; }

        readonly List<Bone> bones = new List<Bone>();
        readonly List<Timeline> tls = new List<Timeline>();
        readonly List<Attach> draw = new List<Attach>();
        public float Duration;
        public float UnitScale = 0.006f;
        public float Time01 => Duration > 0 ? t / Duration : 1;
        float t;
        Mesh mesh;
        readonly List<Vector3> pos = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<int> idx = new List<int>();

        public static SpinePlayer Create(Transform parent, string name, int sortingOrder, Material mat)
        {
            var json = Resources.Load<TextAsset>("Spine/" + name + "_json");
            var atlas = Resources.Load<TextAsset>("Spine/" + name + "_atlas");
            var tex = Resources.Load<Texture2D>("Spine/" + name);
            if (json == null || atlas == null || tex == null) return null;
            var go = new GameObject("spine_" + name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            var p = go.AddComponent<SpinePlayer>();
            p.Load(json.text, atlas.text, tex.width, tex.height);
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat; mr.sortingOrder = sortingOrder;
            var mpb = new MaterialPropertyBlock(); mpb.SetTexture("_MainTex", tex); mr.SetPropertyBlock(mpb);
            p.mesh = new Mesh(); p.mesh.MarkDynamic();
            go.GetComponent<MeshFilter>().sharedMesh = p.mesh;
            p.SetTime(0f);
            return p;
        }

        static float F(object o) { return o == null ? 0f : System.Convert.ToSingle(o, System.Globalization.CultureInfo.InvariantCulture); }
        static float F(Dictionary<string, object> d, string k, float def) { return d.TryGetValue(k, out var o) ? F(o) : def; }

        void Load(string jsonText, string atlasText, int texW, int texH)
        {
            var root = (Dictionary<string, object>)MiniJson.Parse(jsonText);
            var regions = ParseAtlas(atlasText, texW, texH);
            var boneIndex = new Dictionary<string, int>();
            foreach (Dictionary<string, object> b in (List<object>)root["bones"])
            {
                var bn = new Bone { name = (string)b["name"], x = F(b, "x", 0), y = F(b, "y", 0), rot = F(b, "rotation", 0), sx = F(b, "scaleX", 1), sy = F(b, "scaleY", 1) };
                if (b.TryGetValue("parent", out var pn)) bn.parent = boneIndex[(string)pn];
                boneIndex[bn.name] = bones.Count; bones.Add(bn);
            }
            var slotBone = new Dictionary<string, int>(); var slotOrder = new List<string>(); var slotAtt = new Dictionary<string, string>();
            foreach (Dictionary<string, object> s in (List<object>)root["slots"])
            {
                string n = (string)s["name"]; slotOrder.Add(n); slotBone[n] = boneIndex[(string)s["bone"]];
                if (s.TryGetValue("attachment", out var a)) SetSlotAtt(slotAtt, n, (string)a);
            }
            var skins = (List<object>)root["skins"];
            var atts = (Dictionary<string, object>)((Dictionary<string, object>)skins[0])["attachments"];
            foreach (var sn in slotOrder)
            {
                if (!slotAtt.TryGetValue(sn, out var an) || !atts.ContainsKey(sn)) continue;
                var ad = (Dictionary<string, object>)((Dictionary<string, object>)atts[sn])[an];
                string path = ad.TryGetValue("path", out var pth) ? (string)pth : an;
                if (!regions.TryGetValue(path, out var rg)) continue;
                string type = ad.TryGetValue("type", out var ty) ? (string)ty : "region";
                var at = new Attach { slotBone = slotBone[sn] };
                if (type == "mesh")
                {
                    at.mesh = true;
                    var ruv = ((List<object>)ad["uvs"]).ConvertAll(F);
                    var vs = ((List<object>)ad["vertices"]).ConvertAll(F);
                    at.vcount = ruv.Count / 2; at.weighted = vs.Count > ruv.Count; at.verts = vs.ToArray();
                    at.tris = ((List<object>)ad["triangles"]).ConvertAll(o => (int)F(o)).ToArray();
                    at.uv = MeshUVs(rg, ruv, texW, texH);
                }
                else
                {
                    // region: four corners in bone space (Spine RegionAttachment.updateRegion), order BL, UL, UR, BR
                    float w = F(ad, "width", rg.ow), h = F(ad, "height", rg.oh), scx = F(ad, "scaleX", 1), scy = F(ad, "scaleY", 1);
                    float ax = F(ad, "x", 0), ay = F(ad, "y", 0), ar = F(ad, "rotation", 0) * Mathf.Deg2Rad;
                    float rsx = w / rg.ow * scx, rsy = h / rg.oh * scy;
                    float lx = -w / 2 * scx + rg.ox * rsx, ly = -h / 2 * scy + rg.oy * rsy;
                    float lx2 = lx + rg.w * rsx, ly2 = ly + rg.h * rsy;
                    float cs = Mathf.Cos(ar), sn2 = Mathf.Sin(ar);
                    var c = new[] { new Vector2(lx, ly), new Vector2(lx, ly2), new Vector2(lx2, ly2), new Vector2(lx2, ly) };
                    at.verts = new float[8];
                    for (int i = 0; i < 4; i++) { at.verts[2 * i] = c[i].x * cs - c[i].y * sn2 + ax; at.verts[2 * i + 1] = c[i].x * sn2 + c[i].y * cs + ay; }
                    at.vcount = 4; at.tris = new[] { 0, 1, 2, 2, 3, 0 };
                    at.uv = rg.rot
                        ? new[] { new Vector2(rg.u2, 1 - rg.v2), new Vector2(rg.u, 1 - rg.v2), new Vector2(rg.u, 1 - rg.v), new Vector2(rg.u2, 1 - rg.v) }
                        : new[] { new Vector2(rg.u, 1 - rg.v2), new Vector2(rg.u, 1 - rg.v), new Vector2(rg.u2, 1 - rg.v), new Vector2(rg.u2, 1 - rg.v2) };
                }
                draw.Add(at);
            }
            var anims = (Dictionary<string, object>)root["animations"];
            foreach (var kv in anims)
            {
                var an = (Dictionary<string, object>)kv.Value;
                if (!an.TryGetValue("bones", out var bo)) break;
                foreach (var bk in (Dictionary<string, object>)bo)
                    foreach (var tk in (Dictionary<string, object>)bk.Value)
                    {
                        var tl = new Timeline { bone = boneIndex[bk.Key], type = tk.Key };
                        bool two = tk.Key == "translate" || tk.Key == "scale";
                        float def = tk.Key.StartsWith("scale") ? 1f : 0f;
                        foreach (Dictionary<string, object> k in (List<object>)tk.Value)
                        {
                            var key = new Key { t = F(k, "time", 0) };
                            key.v = two ? new[] { F(k, "x", def), F(k, "y", def) } : new[] { F(k, "value", def) };
                            if (k.TryGetValue("curve", out var cv)) { if (cv is string) key.stepped = true; else key.curve = ((List<object>)cv).ConvertAll(F).ToArray(); }
                            tl.keys.Add(key);
                            Duration = Mathf.Max(Duration, key.t);
                        }
                        tls.Add(tl);
                    }
                break;      // the file has one animation
            }
        }

        static void SetSlotAtt(Dictionary<string, string> d, string k, string v) { d[k] = v; }

        static Dictionary<string, Region> ParseAtlas(string text, int texW, int texH)
        {
            var res = new Dictionary<string, Region>();
            Region cur = null; string name = null;
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0) continue;
                int colon = line.IndexOf(':');
                if (colon < 0)
                {
                    if (line.EndsWith(".png")) continue;
                    cur = new Region(); name = line; res[name] = cur; continue;
                }
                if (cur == null) continue;
                string k = line.Substring(0, colon), v = line.Substring(colon + 1);
                var p = v.Split(',');
                if (k == "bounds") { int x = int.Parse(p[0]), y = int.Parse(p[1]); cur.w = int.Parse(p[2]); cur.h = int.Parse(p[3]); cur.u = x / (float)texW; cur.v = y / (float)texH; cur.ow = cur.w; cur.oh = cur.h; }
                else if (k == "offsets") { cur.ox = int.Parse(p[0]); cur.oy = int.Parse(p[1]); cur.ow = int.Parse(p[2]); cur.oh = int.Parse(p[3]); }
                else if (k == "rotate") cur.rot = v.Trim() == "90" || v.Trim() == "true";
            }
            foreach (var r in res.Values)
            {
                float px = r.u * texW, py = r.v * texH;
                if (r.rot) { r.u2 = (px + r.h) / texW; r.v2 = (py + r.w) / texH; }
                else { r.u2 = (px + r.w) / texW; r.v2 = (py + r.h) / texH; }
            }
            return res;
        }

        // Spine MeshAttachment.updateRegion (v down in atlas space), flipped to Unity's v up
        static Vector2[] MeshUVs(Region r, List<float> ruv, int texW, int texH)
        {
            int n = ruv.Count / 2; var o = new Vector2[n];
            float u = r.u, v = r.v, w, h;
            if (r.rot)
            {
                u -= (r.oh - r.oy - r.h) / (float)texW; v -= (r.ow - r.ox - r.w) / (float)texH;
                w = r.oh / (float)texW; h = r.ow / (float)texH;
                for (int i = 0; i < n; i++) o[i] = new Vector2(u + ruv[2 * i + 1] * w, 1f - (v + (1 - ruv[2 * i]) * h));
            }
            else
            {
                u -= r.ox / (float)texW; v -= (r.oh - r.oy - r.h) / (float)texH;
                w = r.ow / (float)texW; h = r.oh / (float)texH;
                for (int i = 0; i < n; i++) o[i] = new Vector2(u + ruv[2 * i] * w, 1f - (v + ruv[2 * i + 1] * h));
            }
            return o;
        }

        static float Bezier(Key a, Key b, int ch, float time)
        {
            float v0 = a.v[ch], v1 = b.v[ch];
            if (a.stepped) return v0;
            if (a.curve == null) return Mathf.Lerp(v0, v1, (time - a.t) / Mathf.Max(1e-5f, b.t - a.t));
            float cx1 = a.curve[4 * ch], cy1 = a.curve[4 * ch + 1], cx2 = a.curve[4 * ch + 2], cy2 = a.curve[4 * ch + 3];
            float lo = 0, hi = 1, s = 0.5f;
            for (int i = 0; i < 24; i++)
            {
                s = (lo + hi) * 0.5f; float m = 1 - s;
                float x = m * m * m * a.t + 3 * m * m * s * cx1 + 3 * m * s * s * cx2 + s * s * s * b.t;
                if (x < time) lo = s; else hi = s;
            }
            float mm = 1 - s;
            return mm * mm * mm * v0 + 3 * mm * mm * s * cy1 + 3 * mm * s * s * cy2 + s * s * s * v1;
        }

        static float Sample(Timeline tl, int ch, float time)
        {
            var k = tl.keys;
            if (time <= k[0].t) return k[0].v[ch];
            for (int i = 0; i < k.Count - 1; i++) if (time < k[i + 1].t) return Bezier(k[i], k[i + 1], ch, time);
            return k[k.Count - 1].v[ch];
        }

        public void SetTime(float time)
        {
            t = Mathf.Clamp(time, 0f, Duration);
            foreach (var b in bones) { b.ax = b.x; b.ay = b.y; b.arot = b.rot; b.asx = b.sx; b.asy = b.sy; }
            foreach (var tl in tls)
            {
                var b = bones[tl.bone];
                switch (tl.type)
                {
                    case "rotate": b.arot = b.rot + Sample(tl, 0, t); break;
                    case "translate": b.ax = b.x + Sample(tl, 0, t); b.ay = b.y + Sample(tl, 1, t); break;
                    case "translatex": b.ax = b.x + Sample(tl, 0, t); break;
                    case "translatey": b.ay = b.y + Sample(tl, 0, t); break;
                    case "scale": b.asx = b.sx * Sample(tl, 0, t); b.asy = b.sy * Sample(tl, 1, t); break;
                    case "scalex": b.asx = b.sx * Sample(tl, 0, t); break;
                    case "scaley": b.asy = b.sy * Sample(tl, 0, t); break;
                }
            }
            foreach (var b in bones)
            {
                float r = b.arot * Mathf.Deg2Rad, cs = Mathf.Cos(r), sn = Mathf.Sin(r);
                float la = cs * b.asx, lb = -sn * b.asy, lc = sn * b.asx, ld = cs * b.asy;
                if (b.parent < 0) { b.a = la; b.b = lb; b.c = lc; b.d = ld; b.wx = b.ax; b.wy = b.ay; continue; }
                var p = bones[b.parent];
                b.a = p.a * la + p.b * lc; b.b = p.a * lb + p.b * ld; b.c = p.c * la + p.d * lc; b.d = p.c * lb + p.d * ld;
                b.wx = p.a * b.ax + p.b * b.ay + p.wx; b.wy = p.c * b.ax + p.d * b.ay + p.wy;
            }
            Rebuild();
        }

        void Rebuild()
        {
            pos.Clear(); uvs.Clear(); idx.Clear();
            foreach (var at in draw)
            {
                int start = pos.Count;
                if (at.mesh && at.weighted)
                {
                    int vi = 0;
                    for (int n = 0; n < at.vcount; n++)
                    {
                        int count = (int)at.verts[vi++]; float x = 0, y = 0;
                        for (int k = 0; k < count; k++)
                        {
                            var b = bones[(int)at.verts[vi]]; float bx = at.verts[vi + 1], by = at.verts[vi + 2], w = at.verts[vi + 3]; vi += 4;
                            x += (b.a * bx + b.b * by + b.wx) * w; y += (b.c * bx + b.d * by + b.wy) * w;
                        }
                        pos.Add(new Vector3(x * UnitScale, y * UnitScale, 0f));
                    }
                }
                else
                {
                    var b = bones[at.slotBone];
                    for (int n = 0; n < at.vcount; n++)
                    {
                        float bx = at.verts[2 * n], by = at.verts[2 * n + 1];
                        pos.Add(new Vector3((b.a * bx + b.b * by + b.wx) * UnitScale, (b.c * bx + b.d * by + b.wy) * UnitScale, 0f));
                    }
                }
                uvs.AddRange(at.uv);
                foreach (var i in at.tris) idx.Add(start + i);
            }
            mesh.Clear();
            mesh.SetVertices(pos); mesh.SetUVs(0, uvs);
            var cols = new Color32[pos.Count]; for (int i = 0; i < cols.Length; i++) cols[i] = new Color32(255, 255, 255, 255);
            mesh.colors32 = cols;
            mesh.SetTriangles(idx, 0);
            mesh.RecalculateBounds();
        }
    }

    /// <summary>Small JSON reader (objects, arrays, strings, numbers, bools, null) for the Spine file.</summary>
    static class MiniJson
    {
        public static object Parse(string s) { int i = 0; return Val(s, ref i); }
        static void Ws(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }
        static object Val(string s, ref int i)
        {
            Ws(s, ref i);
            char c = s[i];
            if (c == '{')
            {
                var d = new Dictionary<string, object>(); i++;
                while (true) { Ws(s, ref i); if (s[i] == '}') { i++; return d; } var k = Str(s, ref i); Ws(s, ref i); i++; d[k] = Val(s, ref i); Ws(s, ref i); if (s[i] == ',') i++; }
            }
            if (c == '[')
            {
                var l = new List<object>(); i++;
                while (true) { Ws(s, ref i); if (s[i] == ']') { i++; return l; } l.Add(Val(s, ref i)); Ws(s, ref i); if (s[i] == ',') i++; }
            }
            if (c == '"') return Str(s, ref i);
            if (s.Substring(i).StartsWith("true")) { i += 4; return true; }
            if (s.Substring(i).StartsWith("false")) { i += 5; return false; }
            if (s.Substring(i).StartsWith("null")) { i += 4; return null; }
            int st = i; while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
            return double.Parse(s.Substring(st, i - st), System.Globalization.CultureInfo.InvariantCulture);
        }
        static string Str(string s, ref int i)
        {
            i++; var sb = new System.Text.StringBuilder();
            while (s[i] != '"') { if (s[i] == '\\') { i++; sb.Append(s[i] == 'n' ? '\n' : s[i]); } else sb.Append(s[i]); i++; }
            i++; return sb.ToString();
        }
    }
}
