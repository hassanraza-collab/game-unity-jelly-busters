using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace JellyBusters
{
    public class LevelParams
    {
        public int id;
        public int width = 24;
        public int colors = 3;
        public int columns = 3;
        public int pairs = 0;
        public int scrambleSwaps = 0;
        public int hidden = 0;
        public int walls = 0;
        public int ice = 0;
        public int cones = 0;
        public int crates = 0;
        public int pencils = 0;
        public int mystery = 0;
        public int blocks = 0;
        public int hedges = 0;
        public int hydrants = 0;
        public int wires = 0;
        public int weights = 0;
        public int nesting = 0;
        public int locked = 0;
        public int accordions = 0;
        public int cupcakes = 0;
        public int halves = 0;
        public float chainChance = 0f;   // chance that a linked group is a chain of 3 (seen in the real game in later levels)

        /// <summary>Difficulty curve shared by the game, the batch tools and tests.</summary>
        /// <summary>Length of the campaign. After it the game continues endlessly at the hardest settings.</summary>
        public const int MaxLevel = 500;

        public static LevelParams For(int n)
        {
            var p = new LevelParams { id = n, seed = n * 7919 + 13 };
            int k = n;
            n = Mathf.Min(n, MaxLevel);   // difficulty stops growing at the end of the campaign
            // real early levels are small and quick (30-60 s): pictures start at 16 cells wide and grow to 34 by about level 60
            p.width = Mathf.Clamp(16 + Mathf.RoundToInt((n - 1) * 0.3f), 16, 34);
            p.colors = n <= 2 ? 2 : n <= 4 ? 3 : n <= 8 ? 4 : n <= 14 ? 5 : n <= 24 ? 6 : Mathf.Min(10, 6 + (n - 24) / 20);
            p.columns = n <= 2 ? 2 : n <= 300 ? 3 : 4;   // real game: 3 columns at levels 9, 16, 250, 415
            p.pairs = n < 6 ? 0 : Mathf.Min(1 + (n - 6) / 25, 6);
            p.chainChance = n < 31 ? 0f : Mathf.Min(0.25f + (n - 31) / 400f, 0.5f);
            p.scrambleSwaps = n < 4 ? 0 : Mathf.Min(2 + n / 2, 40);
            p.hidden = n < 24 ? 0 : Mathf.Min(1 + (n - 24) / 30, 8);
            // intro levels from the real game's AdminConfig (levelCompleteFeatureUnlock): jelly_buddies 6, ice_cube 14,
            // hidden_jelly 24, colored_cone 64, brick_wall 109, crate 626. How many per level is still our own curve.
            p.walls = n < 109 ? 0 : Mathf.Min(1 + (n - 109) / 60, 4);
            p.ice = n < 14 ? 0 : Mathf.Min(1 + (n - 14) / 70, 4);
            p.cones = n < 64 ? 0 : Mathf.Min(1 + (n - 64) / 80, 3);
            // real game (AdminConfig levelCompleteFeatureUnlock): the crate unlocks at level 626, after the 500-level campaign,
            // so it only shows up in the endless levels (k is the real level number, not clamped)
            p.crates = k < 626 ? 0 : Mathf.Min(1 + (k - 626) / 80, 3);
            p.weights = k < 517 ? 0 : Mathf.Min(1 + (k - 517) / 80, 3);   // real intro: weight 517 (endless levels)
            p.pencils = n < 84 ? 0 : Mathf.Min(1 + (n - 84) / 90, 3);
            p.mystery = n < 134 ? 0 : Mathf.Min(1 + (n - 134) / 90, 3);
            p.blocks = n < 159 ? 0 : Mathf.Min(1 + (n - 159) / 80, 4);
            p.hedges = n < 189 ? 0 : Mathf.Min(1 + (n - 189) / 150, 2);
            p.hydrants = n < 221 ? 0 : Mathf.Min(1 + (n - 221) / 120, 2);
            p.wires = n < 240 ? 0 : Mathf.Min(1 + (n - 240) / 160, 2);
            p.nesting = n < 380 ? 0 : Mathf.Min(1 + (n - 380) / 60, 3);
            p.locked = n < 252 ? 0 : Mathf.Min(2 + (n - 252) / 60, 6);
            p.accordions = n < 462 ? 0 : 1 + (n - 462) / 30;
            p.cupcakes = n < 289 ? 0 : Mathf.Min(1 + (n - 289) / 120, 2);
            p.halves = n < 347 ? 0 : Mathf.Min(1 + (n - 347) / 80, 3);   // real intro: yin_yang_blocker 347 (pairs per level: our curve)   // real intro: cupcake_box 289 (count per level: our curve)   // real intro: accordion 462 (count per level: our curve)   // real intro: locked_jellies 252 (count per level: our curve)   // design choice: nesting dolls are not in the real unlock list   // design choice: wires are not in the real unlock list   // real intro: color hydrant 221 (count per level: our curve)   // real intro: hedge 189 (count per level: our curve)   // real intro: cube block 159 (count per level: our curve)   // real intro: hidden_pixels 134 (patches per level: our curve)   // real intro: pencil 84 (count per level is our curve)
            p.seed = k * 7919 + 13;
            p.id = k;
            return p;
        }
        public int seed = 1;
    }

    /// <summary>The ordered list of source pictures: name-sorted, then shuffled (fixed seed) after the first five so similar icons are not adjacent.</summary>
    public static class PictureLibrary
    {
        static Texture2D[] cache;

        public static Texture2D[] Load()
        {
            if (cache != null && cache.Length > 0 && cache[0] != null) return cache;
            var pics = Resources.LoadAll<Texture2D>("Pictures");
            System.Array.Sort(pics, (a, b) => string.Compare(a.name, b.name, System.StringComparison.Ordinal));
            var rnd = new System.Random(2026);
            for (int i = pics.Length - 1; i > 5; i--)
            {
                int j = rnd.Next(5, i + 1);
                var t = pics[i]; pics[i] = pics[j]; pics[j] = t;
            }
            cache = pics;
            return cache;
        }

        public static Texture2D For(int level)
        {
            var p = Load();
            return p.Length == 0 ? null : p[(level - 1) % p.Length];
        }
    }

    /// <summary>Turns a picture into a solvable level: quantised pixel grid + ordered jelly queue.</summary>
    public static class LevelGenerator
    {
        public static LevelData FromTexture(Texture2D tex, LevelParams p)
        {
            var rng = new System.Random(p.seed);
            int W = p.width;
            int H = Mathf.Clamp(Mathf.RoundToInt(W * (float)tex.height / tex.width), 8, Mathf.RoundToInt(W * 1.15f));

            // 1. sample + nearest palette colour
            int n = W * H;
            var raw = new int[n];
            var counts = new int[Palette.Count];
            bool anyTransparent = false;
            for (int y = 0; y < H; y++)
            {
                for (int x = 0; x < W; x++)
                {
                    Color s = tex.GetPixelBilinear((x + 0.5f) / W, (y + 0.5f) / H);
                    int i = y * W + x;
                    if (s.a < 0.4f) { raw[i] = -1; anyTransparent = true; continue; }
                    raw[i] = Nearest(s, null);
                    counts[raw[i]]++;
                }
            }

            // 2. pick the K most used colours (+ a background colour for transparent pixels)
            int k = Mathf.Clamp(p.colors, 2, Palette.Count);
            var chosen = new List<int>();
            int pick = k; // a background colour (if the picture has transparency) is added on top of k
            for (int t = 0; t < pick; t++)
            {
                int best = -1;
                for (int c = 0; c < Palette.Count; c++)
                    if (!chosen.Contains(c) && counts[c] > 0 && (best < 0 || counts[c] > counts[best])) best = c;
                if (best < 0) break;
                chosen.Add(best);
            }
            int bg = -1;
            if (anyTransparent)
            {
                int[] pref = { Palette.IndexOf("23_creme"), Palette.IndexOf("19_cyan"), Palette.IndexOf("27_grey"), Palette.IndexOf("28_white"), Palette.IndexOf("07_pink"), Palette.IndexOf("21_green"), Palette.IndexOf("03_orange") };
                foreach (int c in pref) if (!chosen.Contains(c)) { bg = c; break; }
                if (bg < 0) bg = Palette.IndexOf("23_creme");
                chosen.Add(bg);
            }
            if (chosen.Count == 0) chosen.Add(0);

            // 3. remap
            var cells = new int[n];
            for (int y = 0; y < H; y++)
            {
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x;
                    if (raw[i] < 0) { cells[i] = bg; continue; }
                    Color col = Palette.Colors[raw[i]];
                    cells[i] = Nearest(col, chosen);
                }
            }

            return Build(cells, W, H, p, rng);
        }

        /// <summary>Builds queue columns for an existing colour grid.</summary>
        public static LevelData Build(int[] cells, int W, int H, LevelParams p, System.Random rng)
        {
            var wallSpecs = PlaceWalls(W, H, p.walls, rng);
            PlaceHedges(W, H, wallSpecs, p.hedges, new System.Random(p.seed * 29 + 3));
            PlaceHedges(W, H, wallSpecs, p.wires, new System.Random(p.seed * 41 + 9), true);
            { int before = wallSpecs.Count; PlaceHedges(W, H, wallSpecs, p.cupcakes, new System.Random(p.seed * 61 + 17)); for (int k = before; k < wallSpecs.Count; k++) wallSpecs[k].cupcakes = new int[0]; }
            var pencilSpecs = PlacePencils(W, H, cells, wallSpecs, p.pencils, rng);
            if (p.accordions > 0) pencilSpecs.AddRange(PlacePencils(W, H, cells, wallSpecs, p.accordions, new System.Random(p.seed * 59 + 13), pencilSpecs, false, true));
            if (p.hydrants > 0) pencilSpecs.AddRange(PlacePencils(W, H, cells, wallSpecs, p.hydrants, new System.Random(p.seed * 37 + 11), pencilSpecs, true));
            var blockSpecs = PlaceBlocks(W, H, cells, wallSpecs, pencilSpecs, p.blocks, new System.Random(p.seed * 23 + 7));
            int C = Mathf.Max(1, p.columns);
            BoardGrid sim = null;
            List<JellySpec> seq = null;
            // a wall only opens after enough cubes elsewhere are destroyed: lower the counters until play can reach them
            for (int wt = 0; wt < 6; wt++)
            {
                var rng2 = new System.Random(p.seed * 31 + wt);
                sim = new BoardGrid(W, H, cells, wallSpecs, pencilSpecs, blockSpecs);
                seq = BuildSequence(sim, wt == 0 ? rng : rng2, C, p.pairs, p.chainChance);
                if (sim.remaining == 0 || wallSpecs.Count == 0) break;
                if (wt == 4) wallSpecs.Clear();
                else foreach (var ws in wallSpecs) if (!ws.hedge) ws.hp = Mathf.Max(5, ws.hp / 2);
            }
            for (int oi = 0; oi < seq.Count; oi++) seq[oi].order = oi;


            LevelData best = null;
            int swaps = p.scrambleSwaps;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                var L = Assemble(cells, W, H, seq, C, p);
                L.walls = wallSpecs; L.pencils = pencilSpecs; L.blocks = blockSpecs;
                if (swaps > 0) Scramble(L, swaps, rng);
                int steps;
                if (Solve(L, out steps, 2500)) { best = L; break; }
                swaps /= 2;
                if (best == null) best = L;
            }
            // guarantee the un-scrambled order is used as a fallback
            int st;
            if (best == null || !Solve(best, out st, 2500)) { best = Assemble(cells, W, H, seq, C, p); best.walls = wallSpecs; best.pencils = pencilSpecs; best.blocks = blockSpecs; }
            PlaceIce(best, p.ice, rng);
            PlaceCones(best, p.cones, rng);
            MakeNesting(best, p.nesting, new System.Random(p.seed * 47 + 5));
            MarkLocked(best, p.locked, new System.Random(p.seed * 53 + 7));
            PlaceHalves(best, p.halves, new System.Random(p.seed * 67 + 19));
            PlaceCrates(best, p.crates, rng);
            PlaceWeights(best, p.weights, new System.Random(p.seed * 43 + 1));
            MarkHidden(best, p.hidden, rng);
            best.mystery = PlaceMystery(best, p.mystery, new System.Random(p.seed * 17 + 5));   // visual only: own rng keeps the rest unchanged
            return best;
        }

        /// <summary>Mystery cubes: patches of 8-24 cubes inside the picture (never exposed at the start, not under walls or
        /// pencils). Only the player's view changes, the solver needs nothing.</summary>
        static List<int> PlaceMystery(LevelData L, int patches, System.Random rng)
        {
            var list = new List<int>();
            if (patches <= 0) return list;
            var g = new BoardGrid(L.w, L.h, L.cells, L.walls, L.pencils, L.blocks);
            var taken = new bool[L.w * L.h];
            for (int pch = 0; pch < patches; pch++)
            {
                int want = rng.Next(8, 25);
                for (int tries = 0; tries < 30; tries++)
                {
                    int x0 = rng.Next(2, Mathf.Max(3, L.w - 2)), y0 = rng.Next(2, Mathf.Max(3, L.h - 2));
                    var patch = new List<int>(); var q = new Queue<int>(); q.Enqueue(y0 * L.w + x0);
                    var seen = new HashSet<int>();
                    while (q.Count > 0 && patch.Count < want)
                    {
                        int i = q.Dequeue(); if (!seen.Add(i)) continue;
                        int x = i % L.w, y = i / L.w;
                        if (x < 2 || y < 2 || x >= L.w - 2 || y >= L.h - 2) continue;
                        if (L.cells[i] < 0 || taken[i] || g.Covered(x, y) || g.Exposed(x, y) || g.blockId[i] >= 0) continue;
                        patch.Add(i);
                        int[] nb = { i - 1, i + 1, i - L.w, i + L.w };
                        foreach (int k in nb.OrderBy(_ => rng.Next())) q.Enqueue(k);
                    }
                    if (patch.Count < 6) continue;
                    foreach (int i in patch) { taken[i] = true; list.Add(i); }
                    break;
                }
            }
            return list;
        }

        /// <summary>Marks jellies as hidden "?" jellies: never a starting front jelly, never part of a linked group.</summary>
        static void MarkHidden(LevelData L, int count, System.Random rng)
        {
            int tries = 0;
            while (count > 0 && tries++ < 200)
            {
                int c = rng.Next(L.columns.Length);
                var col = L.columns[c];
                if (col.Count < 3) continue;
                int r = rng.Next(1, Mathf.Min(col.Count, 7));
                if (col[r].hidden || col[r].group >= 0 || col[r].ice > 0 || col[r].mower >= 0) continue;
                col[r].hidden = true;
                count--;
            }
        }

        static List<WallSpec> PlaceWalls(int W, int H, int count, System.Random rng)
        {
            var list = new List<WallSpec>();
            int tries = 0;
            while (list.Count < count && tries++ < 100)
            {
                int w = rng.Next(5, Mathf.Max(6, Mathf.Min(10, W / 3 + 1)));
                int h = rng.Next(4, Mathf.Max(5, Mathf.Min(8, H / 4 + 1)));
                int x = rng.Next(0, Mathf.Max(1, W - w));
                int y = rng.Next(0, Mathf.Max(1, H - h));
                bool overlap = false;
                foreach (var o in list)
                    if (x < o.x + o.w + 1 && o.x < x + w + 1 && y < o.y + o.h + 1 && o.y < y + h + 1) overlap = true;
                if (overlap) continue;
                int hp = Mathf.Max(20, Mathf.RoundToInt(w * h / 5f) * 5);
                list.Add(new WallSpec { x = x, y = y, w = w, h = h, hp = hp });
            }
            return list;
        }

        /// <summary>Pencils: straight lines of 4-8 cells near the picture's edge (so they stand in the line of fire), away from
        /// walls and each other, coloured like a colour of the picture; the base end is random.</summary>
        static List<PencilSpec> PlacePencils(int W, int H, int[] cells, List<WallSpec> walls, int count, System.Random rng, List<PencilSpec> existing = null, bool hydrant = false, bool accordion = false)
        {
            var list = new List<PencilSpec>();
            var used = new bool[W * H];
            if (existing != null)
                foreach (var ps in existing)
                    for (int s = -2; s <= ps.len; s++)
                        for (int oy = -1; oy <= 1; oy++)
                            for (int ox = -1; ox <= 1; ox++)
                            {
                                int x = ps.x + ps.dx * s + ox, y = ps.y + ps.dy * s + oy;
                                if (x >= 0 && y >= 0 && x < W && y < H) used[y * W + x] = true;
                            }
            foreach (var ws in walls)
                for (int y = ws.y - 1; y <= ws.y + ws.h; y++)
                    for (int x = ws.x - 1; x <= ws.x + ws.w; x++)
                        if (x >= 0 && y >= 0 && x < W && y < H) used[y * W + x] = true;
            int tries = 0;
            while (list.Count < count && tries++ < 200)
            {
                bool horiz = rng.Next(2) == 0;
                int len = hydrant ? rng.Next(6, Mathf.Max(7, Mathf.Min(11, (horiz ? W : H) / 2) + 1)) : rng.Next(4, Mathf.Min(9, (horiz ? W : H) / 2) + 1);
                int span = horiz ? W : H, depth = horiz ? H : W;
                int a = rng.Next(1, Mathf.Max(2, span - len));   // one cell in from the edge, so the sharpener sits on the board
                int b = rng.Next(2) == 0 ? rng.Next(1, Mathf.Min(4, depth)) : depth - 1 - rng.Next(1, Mathf.Min(4, depth));
                int x0 = horiz ? a : b, y0 = horiz ? b : a;
                int dx = horiz ? 1 : 0, dy = horiz ? 0 : 1;
                bool ok = true; int colourCells = 0; var cnt = new int[Palette.Count];
                for (int s = -1; s <= len && ok; s++)
                    for (int o = -1; o <= 1; o++)
                    {
                        int x = x0 + dx * s + (horiz ? 0 : o), y = y0 + dy * s + (horiz ? o : 0);
                        if (x < 0 || y < 0 || x >= W || y >= H) continue;
                        if (used[y * W + x]) { ok = false; break; }
                    }
                if (!ok) continue;
                for (int s = 0; s < len; s++) { int v = cells[(y0 + dy * s) * W + x0 + dx * s]; if (v >= 0) { cnt[v]++; colourCells++; } }
                if (colourCells < len) continue;                        // only over picture cubes
                var colours = new List<int>();
                foreach (int v in cells) if (v >= 0 && !colours.Contains(v)) colours.Add(v);
                int colour = colours[rng.Next(colours.Count)];
                if (rng.Next(2) == 0) { x0 += dx * (len - 1); y0 += dy * (len - 1); dx = -dx; dy = -dy; }   // base at either end
                var spec = new PencilSpec { x = x0, y = y0, dx = dx, dy = dy, len = len, color = colour };
                if (hydrant && colours.Count >= 2)
                {
                    // 2-3 colour phases, each at least 2 cells; the tip phase is wound up first
                    int phases = Mathf.Min(colours.Count, len >= 8 ? 3 : 2);
                    // phase colours that stand out from the cubes the hose lies on
                    int under = 0; for (int k2 = 1; k2 < cnt.Length; k2++) if (cnt[k2] > cnt[under]) under = k2;
                    var pick = new List<int>(colours); if (pick.Count > phases) pick.Remove(under);
                    var pc = new List<int>(); int guard2 = 0; while (pc.Count < phases && guard2++ < 50) { int c2 = pick[rng.Next(pick.Count)]; if (!pc.Contains(c2)) pc.Add(c2); }
                    if (pc.Count < phases) continue;
                    spec.seg = new int[len]; spec.hydrant = true;
                    int left = len;
                    for (int ph = 0, s = len - 1; ph < phases; ph++)
                    {
                        int n2 = ph == phases - 1 ? left : rng.Next(2, Mathf.Max(3, left - 2 * (phases - 1 - ph) + 1));
                        for (int q = 0; q < n2; q++, s--) spec.seg[s] = pc[ph];
                        left -= n2;
                    }
                    spec.color = spec.seg[len - 1];
                }
                else if (hydrant) continue;
                spec.accordion = accordion;
                list.Add(spec);
                for (int s = -1; s <= len; s++)
                    for (int o = -1; o <= 1; o++)
                    {
                        int x = x0 + dx * s + (dx == 0 ? o : 0), y = y0 + dy * s + (dy == 0 ? o : 0);
                        if (x >= 0 && y >= 0 && x < W && y < H) used[y * W + x] = true;
                    }
            }
            return list;
        }

        /// <summary>Cube blocks: 2x2 to 3x3 groups away from walls, pencils and each other. The block takes the most common colour
        /// of its cubes (the few others are recoloured, a small change to the picture).</summary>
        static List<BlockSpec> PlaceBlocks(int W, int H, int[] cells, List<WallSpec> walls, List<PencilSpec> pencils, int count, System.Random rng)
        {
            var list = new List<BlockSpec>();
            if (count <= 0) return list;
            var used = new bool[W * H];
            foreach (var ws in walls)
                for (int y = ws.y - 1; y <= ws.y + ws.h; y++)
                    for (int x = ws.x - 1; x <= ws.x + ws.w; x++)
                        if (x >= 0 && y >= 0 && x < W && y < H) used[y * W + x] = true;
            foreach (var ps in pencils)
                for (int s = -2; s <= ps.len; s++)
                    for (int oy = -2; oy <= 2; oy++)
                        for (int ox = -2; ox <= 2; ox++)
                        {
                            int x = ps.x + ps.dx * s + ox, y = ps.y + ps.dy * s + oy;
                            if (x >= 0 && y >= 0 && x < W && y < H) used[y * W + x] = true;
                        }
            int tries = 0;
            while (list.Count < count && tries++ < 200)
            {
                int bw = rng.Next(2, 4), bh = rng.Next(2, 4);
                int x0 = rng.Next(0, Mathf.Max(1, W - bw + 1)), y0 = rng.Next(0, Mathf.Max(1, H - bh + 1));
                bool ok = true; var cnt = new int[Palette.Count];
                for (int y = y0 - 1; y <= y0 + bh && ok; y++)
                    for (int x = x0 - 1; x <= x0 + bw && ok; x++)
                        if (x >= 0 && y >= 0 && x < W && y < H && used[y * W + x]) ok = false;
                if (!ok) continue;
                for (int y = y0; y < y0 + bh && ok; y++)
                    for (int x = x0; x < x0 + bw; x++) { int v = cells[y * W + x]; if (v < 0) { ok = false; break; } cnt[v]++; }
                if (!ok) continue;
                int colour = 0;
                for (int k = 1; k < cnt.Length; k++) if (cnt[k] > cnt[colour]) colour = k;
                if (cnt[colour] * 2 < bw * bh) continue;                     // mostly one colour already
                for (int y = y0; y < y0 + bh; y++)
                    for (int x = x0; x < x0 + bw; x++) { cells[y * W + x] = colour; used[y * W + x] = true; }
                for (int y = y0 - 1; y <= y0 + bh; y++)
                    for (int x = x0 - 1; x <= x0 + bw; x++)
                        if (x >= 0 && y >= 0 && x < W && y < H) used[y * W + x] = true;
                list.Add(new BlockSpec { x = x0, y = y0, w = bw, h = bh });
            }
            return list;
        }

        static int PickConeColour(LevelData L, System.Random rng)
        {
            var count = new int[Palette.Count];
            foreach (var v in L.cells) if (v >= 0) count[v]++;
            var opts = new List<int>();
            for (int k = 0; k < count.Length; k++) if (count[k] >= 8) opts.Add(k);
            return opts.Count == 0 ? -1 : opts[rng.Next(opts.Count)];
        }

        /// <summary>Puts cones at the front of queue columns; a cone is only kept if the level stays solvable.</summary>
        static void PlaceCones(LevelData L, int count, System.Random rng)
        {
            int cells = 0;
            foreach (var v in L.cells) if (v >= 0) cells++;
            for (int k = 0; k < count; k++)
            {
                for (int attempt = 0; attempt < 4; attempt++)
                {
                    int c = rng.Next(L.columns.Length);
                    var col = L.columns[c];
                    if (col.Count < 3 || (col.Count > 0 && col[0].cone > 0)) continue;
                    // the counter scales with the picture so smaller early pictures can still open the column
                    // the original's Colored Cone counts only cubes of its own colour
                    int colour = PickConeColour(L, rng);
                    if (colour < 0) break;
                    int have = 0;
                    foreach (var v in L.cells) if (v == colour) have++;
                    int n = Mathf.Clamp(Mathf.RoundToInt(have * (0.25f + 0.35f * (float)rng.NextDouble()) * (1f - 0.2f * attempt)), 3, Mathf.Max(3, have - 1));
                    col.Insert(0, new JellySpec { cone = n, color = colour });
                    int st;
                    if (Solve(L, out st, 1200)) break;
                    col.RemoveAt(0);
                }
            }
        }

        /// <summary>Inserts ice blocks into queue columns (never at the front); an ice block is only kept if the level stays solvable.</summary>
        static void PlaceIce(LevelData L, int count, System.Random rng)
        {
            for (int k = 0; k < count; k++)
            {
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    int c = rng.Next(L.columns.Length);
                    var col = L.columns[c];
                    if (col.Count < 4) continue;
                    int r = rng.Next(1, Mathf.Min(col.Count - 1, 5));
                    int n = Mathf.Max(2, rng.Next(3, 9) - attempt / 3);
                    col.Insert(r, new JellySpec { ice = n });
                    int st;
                    if (Solve(L, out st, 1200)) break;
                    col.RemoveAt(r);
                }
            }
        }

        /// <summary>Puts a crate over a queued jelly (never the front one, never a linked one): it breaks after 1-3 jellies of
        /// another colour in the level are cleared. A crate is only kept if the level stays solvable.</summary>
        static void PlaceCrates(LevelData L, int count, System.Random rng)
        {
            var colours = new List<int>();
            foreach (var col in L.columns) foreach (var j in col) if (j.ice <= 0 && j.cone <= 0 && j.mower < 0 && !colours.Contains(j.color)) colours.Add(j.color);
            if (colours.Count == 0) return;
            for (int k = 0; k < count; k++)
                for (int attempt = 0; attempt < 12; attempt++)
                {
                    var col = L.columns[rng.Next(L.columns.Length)];
                    if (col.Count < 4) continue;
                    int r = rng.Next(1, Mathf.Min(col.Count - 1, 6));
                    var j = col[r];
                    if (j.ice > 0 || j.cone > 0 || j.group >= 0 || j.hidden || j.ammo <= 0) continue;
                    j.crate = true; j.ice = 1 + rng.Next(3); j.crateColor = colours[rng.Next(colours.Count)];
                    int st;
                    if (Solve(L, out st, 1200)) break;
                    j.crate = false; j.ice = 0; j.crateColor = -1;
                }
        }

        /// <summary>Nesting dolls: a jelly takes over the next jelly of its column as its second layer (both plain, not linked,
        /// different colours); kept only if the level stays solvable.</summary>
        static void MakeNesting(LevelData L, int count, System.Random rng)
        {
            for (int k = 0; k < count; k++)
                for (int attempt = 0; attempt < 8; attempt++)
                {
                    var col = L.columns[rng.Next(L.columns.Length)];
                    if (col.Count < 4) continue;
                    int r = rng.Next(1, col.Count - 1);
                    var a = col[r]; var b = col[r + 1];
                    bool plain = a.ice <= 0 && a.cone <= 0 && a.mower < 0 && a.weight < 0 && a.group < 0 && !a.hidden && a.layers == null && a.ammo > 0
                              && b.ice <= 0 && b.cone <= 0 && b.mower < 0 && b.weight < 0 && b.group < 0 && !b.hidden && b.layers == null && b.ammo > 0 && b.color != a.color;
                    if (!plain) continue;
                    a.layers = new[] { b.color, b.ammo };
                    col.RemoveAt(r + 1);
                    int st;
                    if (Solve(L, out st, 1200)) break;
                    a.layers = null; col.Insert(r + 1, b);
                }
        }

        /// <summary>Locked jellies: plain queued jellies (not the starting front ones, not linked) get a lock, starting locked or
        /// unlocked at random; each one is kept only if the level stays solvable.</summary>
        static void MarkLocked(LevelData L, int count, System.Random rng)
        {
            int tries = 0;
            while (count > 0 && tries++ < 60)
            {
                var col = L.columns[rng.Next(L.columns.Length)];
                if (col.Count < 3) continue;
                int r = rng.Next(1, Mathf.Min(col.Count, 7));
                var j = col[r];
                if (j.flip != 0 || j.ice > 0 || j.cone > 0 || j.mower >= 0 || j.weight >= 0 || j.group >= 0 || j.hidden || j.ammo <= 0) continue;
                j.flip = rng.Next(2) == 0 ? 1 : 2;
                int st;
                if (Solve(L, out st, 1200)) count--;
                else j.flip = 0;
            }
        }

        /// <summary>Yin &amp; yang: a white and a black half in queue slots (never the front); kept if the level stays solvable.</summary>
        static void PlaceHalves(LevelData L, int pairs, System.Random rng)
        {
            for (int k = 0; k < pairs; k++)
                for (int attempt = 0; attempt < 6; attempt++)
                {
                    var ca = L.columns[rng.Next(L.columns.Length)]; var cb = L.columns[rng.Next(L.columns.Length)];
                    if (ca.Count < 3 || cb.Count < 3) continue;
                    int ra = rng.Next(1, Mathf.Min(ca.Count, 6)); ca.Insert(ra, new JellySpec { half = 1, color = -5 });
                    int rb = rng.Next(1, Mathf.Min(cb.Count, 6)); cb.Insert(rb, new JellySpec { half = 2, color = -5 });
                    int st;
                    if (Solve(L, out st, 1500)) break;
                    cb.RemoveAt(rb); ca.RemoveAt(ra);
                }
        }

        /// <summary>Weights: their own queue slot (never the front) of a colour the level has jellies of, counter 1-3.</summary>
        static void PlaceWeights(LevelData L, int count, System.Random rng)
        {
            var colours = new List<int>();
            foreach (var col in L.columns) foreach (var j in col) if (j.ice <= 0 && j.cone <= 0 && j.mower < 0 && j.ammo > 0 && !colours.Contains(j.color)) colours.Add(j.color);
            if (colours.Count == 0) return;
            for (int k = 0; k < count; k++)
                for (int attempt = 0; attempt < 6; attempt++)
                {
                    var col = L.columns[rng.Next(L.columns.Length)];
                    if (col.Count < 4) continue;
                    int r = rng.Next(1, Mathf.Min(col.Count - 1, 6));
                    col.Insert(r, new JellySpec { ice = 1 + rng.Next(3), weight = colours[rng.Next(colours.Count)] });
                    int st;
                    if (Solve(L, out st, 1200)) break;
                    col.RemoveAt(r);
                }
        }

        static LevelData Assemble(int[] cells, int W, int H, List<JellySpec> seq, int C, LevelParams p)
        {
            var L = new LevelData { id = p.id, w = W, h = H, cells = (int[])cells.Clone() };
            L.columns = new List<JellySpec>[C];
            for (int c = 0; c < C; c++) L.columns[c] = new List<JellySpec>();
            for (int i = 0; i < seq.Count; i++) L.columns[i % C].Add(seq[i].Clone());
            return L;
        }

        // ---- picture -> palette ------------------------------------------------------------------------
        static int Nearest(Color c, List<int> allowed)
        {
            int best = 0;
            float bd = float.MaxValue;
            for (int i = 0; i < Palette.Count; i++)
            {
                if (allowed != null && !allowed.Contains(i)) continue;
                Color q = Palette.Colors[i];
                float dr = c.r - q.r, dg = c.g - q.g, db = c.b - q.b;
                float d = dr * dr * 0.30f + dg * dg * 0.59f + db * db * 0.11f;
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }

        // ---- queue sequence (guarantees a solvable order) ---------------------------------------------------
        /// <summary>Hedges: 3-6 x 2-4 patches, like walls but removed by their lawnmower; away from walls and each other.</summary>
        static void PlaceHedges(int W, int H, List<WallSpec> walls, int count, System.Random rng, bool wires = false)
        {
            int tries = 0, placed = 0;
            while (placed < count && tries++ < 100)
            {
                int w = rng.Next(3, Mathf.Max(4, Mathf.Min(7, W / 4 + 1)));
                int h = rng.Next(2, Mathf.Max(3, Mathf.Min(5, H / 5 + 1)));
                int x = rng.Next(1, Mathf.Max(2, W - w - 1));
                int y = rng.Next(1, Mathf.Max(2, H - h - 1));
                bool overlap = false;
                foreach (var o in walls)
                    if (x < o.x + o.w + 1 && o.x < x + w + 1 && y < o.y + o.h + 1 && o.y < y + h + 1) overlap = true;
                if (overlap) continue;
                walls.Add(new WallSpec { x = x, y = y, w = w, h = h, hp = 1, hedge = true, wires = wires });
                placed++;
            }
        }

        /// <summary>Opens hedges during sequence building (the lawnmower's moment): once play has cleared a share of the picture,
        /// or when nothing else can be hit. The mower goes into the sequence right there.</summary>
        static void OpenHedges(BoardGrid g, List<JellySpec> seq, int[] openAt, bool stuck)
        {
            if (openAt == null) return;
            for (int k = 0; k < g.walls.Length; k++)
            {
                if (!g.walls[k].hedge || g.wallHp[k] <= 0) continue;
                if (!stuck && g.remaining > openAt[k]) continue;
                if (g.walls[k].cupcakes != null)
                {
                    // cupcake box: filled with the colours of the jellies just before this moment (they get used up first)
                    var cc = new List<int>();
                    for (int i = seq.Count - 1; i >= 0 && cc.Count < 5; i--) if (seq[i].mower < 0 && seq[i].ammo > 0) cc.Add(seq[i].color);
                    if (cc.Count < 3 && !stuck) continue;
                    g.walls[k].cupcakes = cc.ToArray();
                    g.RemoveHedge(k);
                    if (stuck) return;
                    continue;
                }
                g.RemoveHedge(k);
                seq.Add(new JellySpec { mower = k, color = 0, ammo = 0 });
                if (stuck) return;   // one at a time when stuck
            }
        }

        static List<KeyValuePair<int, int>> ColourOptions(BoardGrid g)
        {
            var opts = new List<KeyValuePair<int, int>>(); // colour, hits in one lap
            var present = new bool[Palette.Count];
            foreach (int v in g.c) if (v >= 0) present[v] = true;
            for (int k = 0; k < g.pencils.Length; k++) if (g.PencilAlive(k)) present[g.ReqColor(k)] = true;
            for (int col = 0; col < Palette.Count; col++)
            {
                if (!present[col]) continue;
                var tmp = g.Clone();
                int hits = tmp.SimLap(col, 100000);
                if (hits > 0) opts.Add(new KeyValuePair<int, int>(col, hits));
            }
            opts.Sort((a, b) => b.Value.CompareTo(a.Value));
            return opts;
        }

        static int PickAmmo(int hits, System.Random rng)
        {
            if (hits <= 12) return hits;
            int maxK = Mathf.Min(5, hits / 10);
            return rng.Next(1, maxK + 1) * 10;
        }

        /// <summary>
        /// Builds the jelly sequence by simulating play on the grid. Linked pairs are generated jointly
        /// (both jellies ride the belt together, so they are simulated together with SimGroupLap), which keeps
        /// the sequence exactly consistent with how the game plays them.
        /// </summary>
        static List<JellySpec> BuildSequence(BoardGrid g, System.Random rng, int columns, int pairs, float chainChance = 0f)
        {
            var seq = new List<JellySpec>();
            int guard = 0, nextGroup = 0;
            int[] openAt = null;
            for (int k = 0; k < g.walls.Length; k++)
                if (g.walls[k].hedge) { if (openAt == null) openAt = new int[g.walls.Length]; openAt[k] = Mathf.RoundToInt(g.remaining * (0.45f + 0.35f * (float)rng.NextDouble())); }
            while (g.remaining > 0 && guard++ < 4000)
            {
                OpenHedges(g, seq, openAt, false);
                var opts = ColourOptions(g);
                if (opts.Count == 0) { int before = seq.Count; OpenHedges(g, seq, openAt, true); if (seq.Count == before) break; continue; }

                // linked group? Members sit side by side in one queue row (the sequence is dealt round-robin into columns).
                // Pairs, and in later levels also chains of 3; all members ride the belt together.
                int slotInRow = seq.Count % columns;
                if (pairs > 0 && columns >= 2 && slotInRow != columns - 1
                    && rng.NextDouble() < (double)pairs / Mathf.Max(4, g.remaining / 25))
                {
                    int k = (columns >= 3 && slotInRow <= columns - 3 && rng.NextDouble() < chainChance) ? 3 : 2;
                    bool made = false;
                    for (int tries = 0; tries < 6 && !made; tries++)
                    {
                        var cols = new int[k];
                        var ams = new int[k];
                        for (int m = 0; m < k; m++)
                        {
                            var o = opts[rng.Next(Mathf.Min(3, opts.Count))];
                            cols[m] = o.Key;
                            ams[m] = PickAmmo(o.Value, rng);
                        }
                        var tmp = g.Clone();
                        int[] hh = tmp.SimGroupLap(cols, ams);
                        bool ok = true;
                        for (int m = 0; m < k; m++) if (hh[m] <= 0) ok = false;
                        if (ok)
                        {
                            g.SimGroupLap(cols, hh);
                            for (int m = 0; m < k; m++) seq.Add(new JellySpec { color = cols[m], ammo = hh[m], group = nextGroup });
                            nextGroup++;
                            pairs--;
                            made = true;
                        }
                    }
                    if (made) continue;
                }

                var chosen = opts[rng.Next(Mathf.Min(3, opts.Count))];
                int done = g.SimLap(chosen.Key, PickAmmo(chosen.Value, rng));
                seq.Add(new JellySpec { color = chosen.Key, ammo = done });
            }
            return seq;
        }

        static void AssignPairs(List<JellySpec> seq, int C, int pairs, System.Random rng)
        {
            if (C < 2 || pairs <= 0) return;
            int nextGroup = 0;
            int tries = 0;
            while (pairs > 0 && tries++ < 200)
            {
                int i = rng.Next(0, Mathf.Max(1, seq.Count - 1));
                if (i + 1 >= seq.Count) continue;
                if (i % C == C - 1) continue;           // partner would land in the next row
                if (seq[i].group >= 0 || seq[i + 1].group >= 0) continue;
                seq[i].group = nextGroup;
                seq[i + 1].group = nextGroup;
                nextGroup++;
                pairs--;
            }
        }

        static void Scramble(LevelData L, int swaps, System.Random rng)
        {
            int C = L.columns.Length;
            for (int s = 0; s < swaps; s++)
            {
                int c1 = rng.Next(C), c2 = rng.Next(C);
                if (L.columns[c1].Count == 0 || L.columns[c2].Count == 0) continue;
                int r1 = rng.Next(L.columns[c1].Count), r2 = rng.Next(L.columns[c2].Count);
                var a = L.columns[c1][r1];
                var b = L.columns[c2][r2];
                if (a.group >= 0 || b.group >= 0) continue;
                L.columns[c1][r1] = b;
                L.columns[c2][r2] = a;
            }
        }

        // ---- depth-first solver: verifies a level is winnable (also usable as a hint engine) ---------------------
        class SJ { public int color, ammo, group, ice, cone, order; public bool crate; public int crateColor = -1; public int mower = -1; public int weight = -1; public int[] layers; public int layer; public int flip; public int half; }

        class St
        {
            public BoardGrid g;
            public List<SJ>[] cols;
            public List<SJ> holder;

            public St Clone()
            {
                var n = new St { g = g.Clone(), cols = new List<SJ>[cols.Length], holder = new List<SJ>(holder.Count) };
                for (int c = 0; c < cols.Length; c++)
                {
                    n.cols[c] = new List<SJ>(cols[c].Count);
                    foreach (var m in cols[c]) n.cols[c].Add(new SJ { color = m.color, ammo = m.ammo, group = m.group, ice = m.ice, cone = m.cone, order = m.order, crate = m.crate, crateColor = m.crateColor, mower = m.mower, weight = m.weight, layers = m.layers, layer = m.layer, flip = m.flip, half = m.half });
                }
                foreach (var m in holder) n.holder.Add(new SJ { color = m.color, ammo = m.ammo, group = m.group, order = m.order, layers = m.layers, layer = m.layer, half = m.half });
                return n;
            }
        }

        struct Cand
        {
            public int[] queueCols;
            public int[] holderIdx;
            public int hits;
            public bool efficient;
            public int order;
        }

        public static bool LastUsedFallback;
        public static int LastNodes { get { return nodes; } }

        public struct Move
        {
            public int[] queueCols;
            public int[] holderIdx;
        }

        /// <summary>
        /// Plans the next move from a live position. Each jelly is {color, ammo, group}.
        /// holder is in slot order (empty slots skipped). Used by the auto-player and for hints.
        /// </summary>
        public static bool PlanNext(BoardGrid g, List<int[]>[] cols, List<int[]> holder, int cap, out Move move, int budget = 40000, bool fallbackBest = false)
        {
            maxNodes = budget;
            var st = new St { g = g.Clone(), holder = new List<SJ>(), cols = new List<SJ>[cols.Length] };
            for (int c = 0; c < cols.Length; c++)
            {
                st.cols[c] = new List<SJ>();
                foreach (var m in cols[c]) st.cols[c].Add(new SJ { color = m[0], ammo = m[1], group = m[2], ice = m.Length > 3 ? m[3] : 0, order = m.Length > 4 ? m[4] : 1000000, cone = m.Length > 5 ? m[5] : 0, crate = m.Length > 6 && m[6] > 0, crateColor = m.Length > 6 ? m[6] - 2 : -1, mower = m.Length > 7 ? m[7] - 1 : -1, weight = m.Length > 8 ? m[8] - 1 : -1, flip = m.Length > 9 ? m[9] : 0, half = m.Length > 10 ? m[10] : 0, layers = Tail(m) });
            }
            foreach (var m in holder) st.holder.Add(new SJ { color = m[0], ammo = m[1], group = m[2], order = m.Length > 4 ? m[4] : 1000000, half = m.Length > 10 ? m[10] : 0, layers = Tail(m) });
            SortHolder(st.holder);
            ActivateMowers(st);
            nodes = 0;
            LastUsedFallback = false;
            move = default(Move);
            var cands = Candidates(st);
            if (cands.Count == 0) return false;
            cands.Sort((a, b) =>
            {
                if (a.efficient != b.efficient) return a.efficient ? -1 : 1;
                if (a.efficient && a.order != b.order) return a.order.CompareTo(b.order);
                return b.hits.CompareTo(a.hits);
            });
            for (int i = 0; i < cands.Count; i++)          // try every first move, like Solve does
            {
                var ns = st.Clone();
                if (!Apply(ns, cands[i], cap)) continue;
                if (Dfs(ns, 1, cap))
                {
                    move = new Move { queueCols = cands[i].queueCols, holderIdx = cands[i].holderIdx };
                    var after = st.Clone(); Apply(after, cands[i], cap);
                    LastPredicted = Summ(after);
                    return true;
                }
            }
            if (fallbackBest)
            {
                LastUsedFallback = true;
                move = new Move { queueCols = cands[0].queueCols, holderIdx = cands[0].holderIdx };
                return true;
            }
            return false;
        }

        public static string LastPredicted;
        /// <summary>Compact state summary used to compare the solver's prediction with live play.</summary>
        public static string Summ(BoardGrid g, List<int[]>[] cols, List<int[]> holder)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("rem=").Append(g.remaining).Append(" walls=");
            foreach (var h in g.wallHp) sb.Append(h).Append(',');
            sb.Append(" heads=");
            foreach (var c in cols) { if (c.Count > 0) sb.Append(c[0][0]).Append('/').Append(c[0][1]).Append(c[0].Length > 5 && c[0][5] > 0 ? "c" + c[0][5] : "").Append(c[0][3] > 0 ? (c[0].Length > 6 && c[0][6] > 0 ? "k" : "i") + c[0][3] : ""); sb.Append(' '); }
            var hl = new List<string>(); foreach (var h in holder) hl.Add(h[0] + "/" + h[1] + (h[2] >= 0 ? "g" : ""));
            hl.Sort(); sb.Append(" holder=").Append(string.Join(",", hl.ToArray()));
            return sb.ToString();
        }
        static string Summ(St s)
        {
            var cols = new List<int[]>[s.cols.Length];
            for (int c = 0; c < cols.Length; c++) { cols[c] = new List<int[]>(); foreach (var m in s.cols[c]) cols[c].Add(new[] { m.color, m.ammo, m.group, m.ice, m.order, m.cone, m.crate ? m.crateColor + 2 : 0, m.mower + 1, m.weight + 1, m.flip, m.half }); }
            var hv = new List<int[]>(); foreach (var m in s.holder) hv.Add(new[] { m.color, m.ammo, m.group, 0, m.order });
            return Summ(s.g, cols, hv);
        }

        static int maxNodes = 40000;
        static int nodes;

        public static bool Solve(LevelData L, out int steps, int budget = 40000)
        {
            maxNodes = budget;
            var st = new St { g = new BoardGrid(L.w, L.h, L.cells, L.walls, L.pencils, L.blocks), holder = new List<SJ>() };
            st.cols = new List<SJ>[L.columns.Length];
            for (int c = 0; c < L.columns.Length; c++)
            {
                st.cols[c] = new List<SJ>();
                foreach (var s in L.columns[c]) st.cols[c].Add(new SJ { color = s.color, ammo = s.ammo, group = s.group, ice = s.ice, cone = s.cone, order = s.order, crate = s.crate, crateColor = s.crateColor, mower = s.mower, weight = s.weight, layers = s.layers, flip = s.flip, half = s.half });
            }
            nodes = 0;
            ActivateMowers(st);
            bool ok = Dfs(st, 0, L.holderSlots);
            steps = nodes;
            return ok;
        }

        static bool Dfs(St s, int depth, int cap)
        {
            if (s.g.remaining == 0) return true;
            if (nodes++ > maxNodes) return false;
            var cands = Candidates(s);
            if (cands.Count == 0) return false;
            cands.Sort((a, b) =>
            {
                if (a.efficient != b.efficient) return a.efficient ? -1 : 1;
                if (a.efficient && a.order != b.order) return a.order.CompareTo(b.order);
                return b.hits.CompareTo(a.hits);
            });
            int tryN = Mathf.Min(cands.Count, depth < 40 ? 3 : 2);
            for (int i = 0; i < tryN; i++)
            {
                var ns = s.Clone();
                if (!Apply(ns, cands[i], cap)) continue;
                if (Dfs(ns, depth + 1, cap)) return true;
                if (nodes > maxNodes) return false;
            }
            return false;
        }

        static List<Cand> Candidates(St s)
        {
            var list = new List<Cand>();
            int C = s.cols.Length;
            // queue heads (a group is only available when every member is at the head of its column)
            for (int c = 0; c < C; c++)
            {
                if (s.cols[c].Count == 0) continue;
                var head = s.cols[c][0];
                if (head.ice > 0 || head.cone > 0 || head.flip == 2) continue;   // frozen / locked: cannot be tapped yet
                if (head.half > 0)
                {
                    bool pairs = false; foreach (var hh in s.holder) if (hh.half > 0 && hh.half != head.half) pairs = true;
                    list.Add(new Cand { queueCols = new[] { c }, holderIdx = new int[0], hits = 0, efficient = pairs, order = head.order });
                    continue;
                }
                var colsOf = new List<int>();
                if (head.group < 0) colsOf.Add(c);
                else
                {
                    bool ok = true;
                    for (int c2 = 0; c2 < C && ok; c2++)
                    {
                        for (int r = 0; r < s.cols[c2].Count; r++)
                            if (s.cols[c2][r].group == head.group && r != 0) ok = false;
                        if (s.cols[c2].Count > 0 && s.cols[c2][0].group == head.group) colsOf.Add(c2);
                    }
                    if (!ok || colsOf[0] != c) continue;
                }
                var members = new List<SJ>();
                foreach (int cc in colsOf) members.Add(s.cols[cc][0]);
                AddCand(s, list, members, colsOf.ToArray(), new int[0]);
            }
            // holder units
            var seen = new HashSet<int>();
            for (int i = 0; i < s.holder.Count; i++)
            {
                var j = s.holder[i];
                var idx = new List<int>();
                if (j.group < 0) idx.Add(i);
                else
                {
                    if (!seen.Add(j.group)) continue;
                    for (int k = 0; k < s.holder.Count; k++) if (s.holder[k].group == j.group) idx.Add(k);
                }
                var members = new List<SJ>();
                foreach (int k in idx) members.Add(s.holder[k]);
                AddCand(s, list, members, new int[0], idx.ToArray());
            }
            return list;
        }

        static void AddCand(St s, List<Cand> list, List<SJ> members, int[] qc, int[] hi)
        {
            var tmp = s.g.Clone();
            int hits = 0, ammo = 0;
            foreach (var m in members) ammo += m.ammo;
            if (members.Count == 1) hits = tmp.SimLap(members[0].color, members[0].ammo);
            else
            {
                var cols = new int[members.Count];
                var amm = new int[members.Count];
                for (int k = 0; k < members.Count; k++) { cols[k] = members[k].color; amm[k] = members[k].ammo; }
                foreach (int h in tmp.SimGroupLap(cols, amm)) hits += h;
            }
            if (hits <= 0) return;
            int ord = int.MaxValue;
            foreach (var m in members) if (m.order < ord) ord = m.order;
            list.Add(new Cand { queueCols = qc, holderIdx = hi, hits = hits, efficient = hits == ammo, order = ord });
        }

        /// <summary>Each jelly that leaves the queue counts 1 off every ice block; at 0 the ice melts away.</summary>
        static void MeltIce(St s, int removed)
        {
            if (removed <= 0) return;
            foreach (var col in s.cols)
                for (int i = col.Count - 1; i >= 0; i--)
                    if (col[i].ice > 0 && !col[i].crate && col[i].weight < 0 && (col[i].ice -= removed) <= 0) { if (col[i].ammo > 0) col[i].ice = 0; else col.RemoveAt(i); }   // real ice holds a jelly
        }

        /// <summary>Crates: each cleared jelly of the crate's colour (any colour when -1) counts one off; at 0 the jelly inside is freed.</summary>
        static void CrateProgress(St s, List<int> cleared)
        {
            if (cleared.Count == 0) return;
            foreach (var col in s.cols)
                for (int i = col.Count - 1; i >= 0; i--)
                {
                    var k = col[i];
                    if (!k.crate || k.ice <= 0) continue;
                    foreach (int clr in cleared) if (k.crateColor < 0 || k.crateColor == clr) k.ice--;
                    if (k.ice > 0) continue;
                    if (k.ammo > 0) { k.ice = 0; k.crate = false; } else col.RemoveAt(i);
                }
        }

        static int[] Tail(int[] m) { if (m.Length <= 11) return null; var t = new int[m.Length - 11]; System.Array.Copy(m, 11, t, 0, t.Length); return t; }

        /// <summary>A jelly of a weight's colour sent to the belt counts it down; at 0 the weight goes.</summary>
        static void WeightProgress(St s, int colour)
        {
            foreach (var col in s.cols)
                for (int i = col.Count - 1; i >= 0; i--)
                    if (col[i].weight == colour && col[i].ice > 0 && --col[i].ice <= 0) col.RemoveAt(i);
        }

        /// <summary>A lawnmower at the head of its column drives off and removes its hedge.</summary>
        static void ActivateMowers(St s)
        {
            bool any = true;
            while (any)
            {
                any = false;
                foreach (var col in s.cols)
                    if (col.Count > 0 && col[0].mower >= 0) { s.g.RemoveHedge(col[0].mower); col.RemoveAt(0); any = true; }
            }
        }

        static bool Apply(St s, Cand c, int cap)
        {
            var members = new List<SJ>();
            foreach (int col in c.queueCols) members.Add(s.cols[col][0]);
            foreach (int i in c.holderIdx) members.Add(s.holder[i]);
            if (members.Count == 1 && members[0].half > 0)
            {
                // yin & yang: the half goes to the holder; with the other half there, both vanish
                var hm = members[0];
                s.cols[c.queueCols[0]].RemoveAt(0);
                MeltIce(s, 1);
                foreach (var col in s.cols) foreach (var q in col) if (q.flip != 0) q.flip = 3 - q.flip;
                SJ other = null; foreach (var hh in s.holder) if (hh.half > 0 && hh.half != hm.half) { other = hh; break; }
                if (other != null) s.holder.Remove(other); else s.holder.Add(hm);
                ActivateMowers(s);
                SortHolder(s.holder);
                return s.holder.Count <= cap;
            }
            int remainingBefore = s.g.remaining;
            var leftBefore = (int[])s.g.colorLeft.Clone();
            if (members.Count == 1) members[0].ammo -= s.g.SimLap(members[0].color, members[0].ammo);
            else
            {
                var cols = new int[members.Count];
                var amm = new int[members.Count];
                for (int k = 0; k < members.Count; k++) { cols[k] = members[k].color; amm[k] = members[k].ammo; }
                int[] hh = s.g.SimGroupLap(cols, amm);
                for (int k = 0; k < members.Count; k++) members[k].ammo -= hh[k];
            }
            foreach (int col in c.queueCols) s.cols[col].RemoveAt(0);
            MeltIce(s, c.queueCols.Length);
            foreach (var m in members) WeightProgress(s, m.color);
            foreach (var m in members) m.flip = 0;                                       // out of the queue: no more flipping
            foreach (var col in s.cols) foreach (var q in col) if (q.flip != 0) q.flip = 3 - q.flip;   // every send swaps the locks
            foreach (var m in members) s.holder.Remove(m);
            var cleared = new List<int>();
            foreach (var m in members)
                if (m.ammo <= 0 && m.group < 0 && m.layers != null && m.layer * 2 < m.layers.Length)
                { m.color = m.layers[m.layer * 2]; m.ammo = m.layers[m.layer * 2 + 1]; m.layer++; }   // nesting doll: next layer, back to the holder
            foreach (var m in members) if (m.ammo > 0 || m.group >= 0) s.holder.Add(m); else cleared.Add(m.color);
            var groups = new HashSet<int>();
            foreach (var m in s.holder) if (m.group >= 0) groups.Add(m.group);
            foreach (int gr in groups)
            {
                bool spent = true;
                foreach (var m in s.holder) if (m.group == gr && m.ammo > 0) spent = false;
                if (spent) { foreach (var m in s.holder) if (m.group == gr) cleared.Add(m.color); s.holder.RemoveAll(m => m.group == gr); }
            }
            CrateProgress(s, cleared);
            foreach (int clr in cleared) s.g.EatCupcake(clr);
            ActivateMowers(s);
            if (remainingBefore != s.g.remaining)
                foreach (var col in s.cols)
                    for (int i = col.Count - 1; i >= 0; i--)
                    {
                        if (col[i].cone <= 0) continue;
                        int d = leftBefore[col[i].color] - s.g.colorLeft[col[i].color];
                        if (d > 0 && (col[i].cone -= d) <= 0) col.RemoveAt(i);
                    }
            SortHolder(s.holder);
            return s.holder.Count <= cap;
        }

        // one canonical holder order for solver and live game, so re-planning explores moves in the same order
        static int HolderKey(SJ m) { return m.order * 64 + m.color; }
        static void SortHolder(List<SJ> h) { h.Sort((a, b) => { int k = HolderKey(a).CompareTo(HolderKey(b)); return k != 0 ? k : a.ammo.CompareTo(b.ammo); }); }
    }
}
