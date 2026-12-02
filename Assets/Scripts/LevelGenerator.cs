using System;
using System.Collections.Generic;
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
        public int seed = 1;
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
                int[] pref = { 12, 4, 13, 9, 8, 3, 1 };
                foreach (int c in pref) if (!chosen.Contains(c)) { bg = c; break; }
                if (bg < 0) bg = 12;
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
            var sim = new BoardGrid(W, H, cells);
            List<JellySpec> seq = BuildSequence(sim, rng);

            int C = Mathf.Max(1, p.columns);
            AssignPairs(seq, C, p.pairs, rng);

            LevelData best = null;
            int swaps = p.scrambleSwaps;
            for (int attempt = 0; attempt < 6; attempt++)
            {
                var L = Assemble(cells, W, H, seq, C, p);
                if (swaps > 0) Scramble(L, swaps, rng);
                int steps;
                if (Solve(L, out steps, 6000)) { best = L; break; }
                swaps /= 2;
                if (attempt == 5 || best == null) best = best ?? L;
            }
            // guarantee the un-scrambled order is used as a fallback
            int st;
            if (best == null || !Solve(best, out st, 6000)) best = Assemble(cells, W, H, seq, C, p);
            MarkHidden(best, p.hidden, rng);
            return best;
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
                if (col[r].hidden || col[r].group >= 0) continue;
                col[r].hidden = true;
                count--;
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
        static List<JellySpec> BuildSequence(BoardGrid g, System.Random rng)
        {
            var seq = new List<JellySpec>();
            int guard = 0;
            while (g.remaining > 0 && guard++ < 4000)
            {
                var opts = new List<KeyValuePair<int, int>>(); // color, hits
                for (int col = 0; col < Palette.Count; col++)
                {
                    var tmp = g.Clone();
                    int hits = tmp.SimLap(col, 100000);
                    if (hits > 0) opts.Add(new KeyValuePair<int, int>(col, hits));
                }
                if (opts.Count == 0) break;
                opts.Sort((a, b) => b.Value.CompareTo(a.Value));
                int top = Mathf.Min(3, opts.Count);
                var chosen = opts[rng.Next(top)];
                int h = chosen.Value;
                int ammo;
                if (h <= 12) ammo = h;
                else
                {
                    int maxK = Mathf.Min(5, h / 10);
                    ammo = rng.Next(1, maxK + 1) * 10;
                }
                int done = g.SimLap(chosen.Key, ammo);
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
        class SJ { public int color, ammo, group; }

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
                    foreach (var m in cols[c]) n.cols[c].Add(new SJ { color = m.color, ammo = m.ammo, group = m.group });
                }
                foreach (var m in holder) n.holder.Add(new SJ { color = m.color, ammo = m.ammo, group = m.group });
                return n;
            }
        }

        struct Cand
        {
            public int[] queueCols;
            public int[] holderIdx;
            public int hits;
            public bool efficient;
        }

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
                foreach (var m in cols[c]) st.cols[c].Add(new SJ { color = m[0], ammo = m[1], group = m[2] });
            }
            foreach (var m in holder) st.holder.Add(new SJ { color = m[0], ammo = m[1], group = m[2] });
            nodes = 0;
            move = default(Move);
            var cands = Candidates(st);
            if (cands.Count == 0) return false;
            cands.Sort((a, b) =>
            {
                if (a.efficient != b.efficient) return a.efficient ? -1 : 1;
                return b.hits.CompareTo(a.hits);
            });
            for (int i = 0; i < Mathf.Min(cands.Count, 4); i++)
            {
                var ns = st.Clone();
                if (!Apply(ns, cands[i], cap)) continue;
                if (Dfs(ns, 1, cap))
                {
                    move = new Move { queueCols = cands[i].queueCols, holderIdx = cands[i].holderIdx };
                    return true;
                }
            }
            if (fallbackBest)
            {
                move = new Move { queueCols = cands[0].queueCols, holderIdx = cands[0].holderIdx };
                return true;
            }
            return false;
        }

        static int maxNodes = 40000;
        static int nodes;

        public static bool Solve(LevelData L, out int steps, int budget = 40000)
        {
            maxNodes = budget;
            var st = new St { g = new BoardGrid(L.w, L.h, L.cells), holder = new List<SJ>() };
            st.cols = new List<SJ>[L.columns.Length];
            for (int c = 0; c < L.columns.Length; c++)
            {
                st.cols[c] = new List<SJ>();
                foreach (var s in L.columns[c]) st.cols[c].Add(new SJ { color = s.color, ammo = s.ammo, group = s.group });
            }
            nodes = 0;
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
            foreach (var m in members) { hits += tmp.SimLap(m.color, m.ammo); ammo += m.ammo; }
            if (hits <= 0) return;
            list.Add(new Cand { queueCols = qc, holderIdx = hi, hits = hits, efficient = hits == ammo });
        }

        static bool Apply(St s, Cand c, int cap)
        {
            var members = new List<SJ>();
            foreach (int col in c.queueCols) members.Add(s.cols[col][0]);
            foreach (int i in c.holderIdx) members.Add(s.holder[i]);
            foreach (var m in members) m.ammo -= s.g.SimLap(m.color, m.ammo);
            foreach (int col in c.queueCols) s.cols[col].RemoveAt(0);
            foreach (var m in members) s.holder.Remove(m);
            foreach (var m in members) if (m.ammo > 0 || m.group >= 0) s.holder.Add(m);
            var groups = new HashSet<int>();
            foreach (var m in s.holder) if (m.group >= 0) groups.Add(m.group);
            foreach (int gr in groups)
            {
                bool spent = true;
                foreach (var m in s.holder) if (m.group == gr && m.ammo > 0) spent = false;
                if (spent) s.holder.RemoveAll(m => m.group == gr);
            }
            return s.holder.Count <= cap;
        }
    }
}
