using System.Collections.Generic;
using UnityEngine;

namespace JellyBusters
{
    /// <summary>
    /// Levels taken from the real game (cached on the BlueStacks device in
    /// /sdcard/Android/data/com.moonactive.jellybusters/files/Levels, mapped to level numbers with
    /// OfflineData/LevelStateData.json "ProgressionLevels", LevelIndex is 0-based). Stored as Resources/RealLevels/Level_n.json.
    ///
    /// Format (format_version 1): gridWidth / gridHeight; elements with element_type, position {x, y} (cells span the whole
    /// grid, y up) and configurations. regular_cell: color. shooter: color, shoot.amount, locked + blocker_group (an ice
    /// block holding that jelly; it melts after UnlockConditions[group].goal jellies leave the queue), blocker_group >= 1000
    /// without "locked" (connected jellies), hidden ("?" jelly). Shooters: x = queue column, the highest y is the front.
    /// </summary>
    public static class RealLevels
    {
        [System.Serializable] class Pos { public int x, y; }
        [System.Serializable] class Cfg { public string name; public string color_id; public int amount; public int group_id; public string view_type; public int health; }
        [System.Serializable] class Elem { public string element_type; public Pos position; public Cfg[] configurations; }
        [System.Serializable] class Unlock { public int id; public int condition; public int goal; }
        [System.Serializable] class Root { public int gridWidth, gridHeight, shootersQueueColumns; public Elem[] elements; public Unlock[] UnlockConditions; }

        static readonly Dictionary<int, LevelData> cache = new Dictionary<int, LevelData>();

        public static bool Has(int n) { return Resources.Load<TextAsset>("RealLevels/Level_" + n) != null; }

        /// <summary>The real level n, or null when we don't have its file.</summary>
        public static LevelData Load(int n)
        {
            if (cache.TryGetValue(n, out var hit)) return hit == null ? null : Clone(hit);
            var ta = Resources.Load<TextAsset>("RealLevels/Level_" + n);
            if (ta == null) { cache[n] = null; return null; }
            var r = JsonUtility.FromJson<Root>(ta.text);
            int W = r.gridWidth, H = r.gridHeight;
            int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
            foreach (var e in r.elements)
                if (e.element_type == "regular_cell")
                {
                    minX = Mathf.Min(minX, e.position.x); minY = Mathf.Min(minY, e.position.y);
                    maxX = Mathf.Max(maxX, e.position.x); maxY = Mathf.Max(maxY, e.position.y);
                }
            // cells normally span the grid; if not, centre them
            int ox = minX - Mathf.Max(0, (W - (maxX - minX + 1)) / 2), oy = minY - Mathf.Max(0, (H - (maxY - minY + 1)) / 2);
            var L = new LevelData { id = n, w = W, h = H, cells = new int[W * H], title = "Level " + n };
            for (int i = 0; i < L.cells.Length; i++) L.cells[i] = -1;
            var goals = new Dictionary<int, int>();
            if (r.UnlockConditions != null) foreach (var u in r.UnlockConditions) goals[u.id] = u.goal;
            var shooters = new List<Elem>();
            foreach (var e in r.elements)
            {
                if (e.element_type == "regular_cell")
                {
                    int x = e.position.x - ox, y = e.position.y - oy;
                    if (x >= 0 && x < W && y >= 0 && y < H) L.cells[y * W + x] = Palette.IndexOf(ColorId(e));   // file orientation = real board (level 17 cell-by-cell check vs BlueStacks)
                }
                else if (e.element_type == "shooter") shooters.Add(e);
                else Debug.LogWarning("RealLevels: level " + n + " has unsupported element " + e.element_type);
            }
            int sminX = int.MaxValue; foreach (var e in shooters) sminX = Mathf.Min(sminX, e.position.x);
            int C = Mathf.Max(1, r.shootersQueueColumns);
            L.columns = new List<JellySpec>[C];
            for (int c = 0; c < C; c++) L.columns[c] = new List<JellySpec>();
            shooters.Sort((a, b) => b.position.y.CompareTo(a.position.y));          // front first
            var groupIds = new Dictionary<int, int>();
            int order = 0;
            foreach (var e in shooters)
            {
                int c = Mathf.Clamp(e.position.x - sminX, 0, C - 1);
                var s = new JellySpec { color = Palette.IndexOf(ColorId(e)), order = order++ };
                bool locked = false; int grp = -1;
                foreach (var cf in e.configurations)
                {
                    if (cf.name == "shoot") s.ammo = cf.amount;
                    else if (cf.name == "locked") locked = true;
                    else if (cf.name == "hidden") s.hidden = true;
                    else if (cf.name == "blocker_group") grp = cf.group_id;
                }
                if (locked) s.ice = goals.TryGetValue(grp, out var g) ? Mathf.Max(1, g) : 5;
                else if (grp >= 0)
                {
                    if (!groupIds.TryGetValue(grp, out var gi)) { gi = groupIds.Count; groupIds[grp] = gi; }
                    s.group = gi;
                }
                L.columns[c].Add(s);
            }
            cache[n] = L;
            return Clone(L);
        }

        static string ColorId(Elem e)
        {
            foreach (var cf in e.configurations) if (cf.name == "color") return cf.color_id;
            return "28_white";
        }

        static LevelData Clone(LevelData s)
        {
            var d = new LevelData { id = s.id, w = s.w, h = s.h, cells = (int[])s.cells.Clone(), holderSlots = s.holderSlots, title = s.title, columns = new List<JellySpec>[s.columns.Length] };
            for (int c = 0; c < s.columns.Length; c++) { d.columns[c] = new List<JellySpec>(); foreach (var j in s.columns[c]) d.columns[c].Add(j.Clone()); }
            foreach (var w in s.walls) d.walls.Add(new WallSpec { x = w.x, y = w.y, w = w.w, h = w.h, hp = w.hp, hedge = w.hedge, wires = w.wires, cupcakes = w.cupcakes == null ? null : (int[])w.cupcakes.Clone() });
            d.mystery.AddRange(s.mystery);
            foreach (var bk in s.blocks) d.blocks.Add(new BlockSpec { x = bk.x, y = bk.y, w = bk.w, h = bk.h });
            foreach (var q in s.pencils) d.pencils.Add(new PencilSpec { x = q.x, y = q.y, dx = q.dx, dy = q.dy, len = q.len, color = q.color, seg = q.seg == null ? null : (int[])q.seg.Clone(), hydrant = q.hydrant, accordion = q.accordion });
            return d;
        }

        /// <summary>Lobby preview like the real level map: the cell grid, each cell a little cube (lighter top, darker base).</summary>
        public static Texture2D Preview(LevelData L, int px = 6)
        {
            var t = new Texture2D(L.w * px, L.h * px, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var empty = new Color(0.17f, 0.15f, 0.16f, 1f);
            var buf = new Color32[t.width * t.height];
            for (int y = 0; y < L.h; y++)
                for (int x = 0; x < L.w; x++)
                {
                    int ci = L.cells[y * L.w + x];
                    Color c = ci < 0 ? empty : Palette.Colors[ci];
                    for (int yy = 0; yy < px; yy++)
                        for (int xx = 0; xx < px; xx++)
                        {
                            Color k = c;
                            if (ci >= 0)
                            {
                                if (yy == px - 1 || xx == 0) k = Color.Lerp(c, Color.white, 0.25f);         // top / left light
                                else if (yy == 0 || xx == px - 1) k = Color.Lerp(c, Color.black, 0.3f);      // bottom / right shade
                            }
                            buf[(y * px + yy) * t.width + x * px + xx] = k;
                        }
                }
            t.SetPixels32(buf);
            t.Apply();
            return t;
        }
    }
}
