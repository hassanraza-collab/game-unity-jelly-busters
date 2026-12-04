using System.Collections.Generic;

namespace JellyBusters
{
    /// <summary>
    /// The pixel picture plus the "line of fire" rule. Sides: 0 = bottom (fires up), 1 = right (fires left),
    /// 2 = top (fires down), 3 = left (fires right). Pure logic, no Unity objects, so the generator,
    /// solver and game all share exactly the same rules.
    ///
    /// Brick walls are overlays on top of picture cells (the original's BlockedArea). Their counter goes down by 1
    /// for every cube destroyed ANYWHERE on the board ("Remove the Brick Wall by hitting any cubes on the board!",
    /// UnlockConditionType.DestroyCells without a colour). Shots stop at a wall without effect; the cells under it
    /// become reachable when the counter reaches 0.
    /// </summary>
    public class BoardGrid
    {
        public const int WALL = -3;
        public const int PENCIL = -4;
        /// <summary>Colour id of the Joker pre-booster jelly: its shots destroy the first cell in line whatever its colour.</summary>
        public const int JOKER = -2;

        public readonly int W, H;
        public readonly int[] c;
        public int remaining;
        public readonly int[] colorLeft = new int[Palette.Count];   // cubes left per colour (colour-filtered counters use it)

        public readonly int[] wallId;      // per cell: index into walls, or -1
        public readonly int[] wallHp;      // per wall
        public readonly WallSpec[] walls;

        public readonly int[] pencilId;    // per cell: index into pencils, or -1 (layout, shared)
        public readonly int[] pencilSeq;   // per cell: its index from the pencil's base (0 = base cell)
        public readonly PencilSpec[] pencils;
        public readonly int[] pencilLen;   // per pencil: cells left (the tip is pencilLen - 1)
        public readonly int[] pencilLo;    // per pencil: cells gone from the base end (accordions shrink from both ends)
        /// <summary>Set by TryHit: the pencil that was shortened (or -1).</summary>
        public int lastPencil = -1;

        /// <summary>Set by TryHit: the wall that was damaged (or -1), and whether this hit destroyed it.</summary>
        public int lastWall = -1;
        public bool lastWallDied;

        public readonly int[] blockId;     // per cell: index into blocks, or -1 (layout, shared)
        public readonly BlockSpec[] blocks;
        public readonly int[] blockHp;     // per block: hits left
        /// <summary>Set by TryHit / DestroyCell: the cube block that was hit (or -1), and whether this hit broke it.</summary>
        public int lastBlock = -1;
        public bool lastBlockDied;

        public BoardGrid(int w, int h, int[] src, List<WallSpec> wallSpecs = null, List<PencilSpec> pencilSpecs = null, List<BlockSpec> blockSpecs = null)
        {
            W = w;
            H = h;
            c = (int[])src.Clone();
            remaining = 0;
            for (int i = 0; i < c.Length; i++)
                if (c[i] >= 0) { remaining++; colorLeft[c[i]]++; }

            wallId = new int[w * h];
            for (int i = 0; i < wallId.Length; i++) wallId[i] = -1;
            int n = wallSpecs == null ? 0 : wallSpecs.Count;
            walls = new WallSpec[n];
            wallHp = new int[n];
            for (int k = 0; k < n; k++)
            {
                var ws = wallSpecs[k];
                walls[k] = ws;
                wallHp[k] = ws.hp;
                for (int y = ws.y; y < ws.y + ws.h && y < h; y++)
                    for (int x = ws.x; x < ws.x + ws.w && x < w; x++)
                        wallId[y * w + x] = k;
                if (ws.cupcakes != null) { if (cupLeft == null) cupLeft = new int[n][]; cupLeft[k] = (int[])ws.cupcakes.Clone(); }
            }
            blockId = new int[w * h];
            for (int i = 0; i < blockId.Length; i++) blockId[i] = -1;
            int nb = blockSpecs == null ? 0 : blockSpecs.Count;
            blocks = new BlockSpec[nb];
            blockHp = new int[nb];
            for (int k = 0; k < nb; k++)
            {
                var bs = blockSpecs[k];
                blocks[k] = bs;
                blockHp[k] = bs.w * bs.h;
                for (int y = bs.y; y < bs.y + bs.h && y < h; y++)
                    for (int x = bs.x; x < bs.x + bs.w && x < w; x++)
                        blockId[y * w + x] = k;
            }
            pencilId = new int[w * h];
            pencilSeq = new int[w * h];
            for (int i = 0; i < pencilId.Length; i++) pencilId[i] = -1;
            int np = pencilSpecs == null ? 0 : pencilSpecs.Count;
            pencils = new PencilSpec[np];
            pencilLen = new int[np];
            pencilLo = new int[np];
            for (int k = 0; k < np; k++)
            {
                var ps = pencilSpecs[k];
                pencils[k] = ps;
                pencilLen[k] = ps.len;
                for (int s = 0; s < ps.len; s++)
                {
                    int x = ps.x + ps.dx * s, y = ps.y + ps.dy * s;
                    if (x < 0 || y < 0 || x >= w || y >= h) continue;
                    pencilId[y * w + x] = k; pencilSeq[y * w + x] = s;
                }
            }
        }

        BoardGrid(BoardGrid o)
        {
            W = o.W;
            H = o.H;
            c = (int[])o.c.Clone();
            remaining = o.remaining;
            System.Array.Copy(o.colorLeft, colorLeft, colorLeft.Length);
            wallId = o.wallId;                       // immutable layout, shared
            walls = o.walls;
            wallHp = (int[])o.wallHp.Clone();
            if (o.cupLeft != null) { cupLeft = new int[o.cupLeft.Length][]; for (int k = 0; k < cupLeft.Length; k++) if (o.cupLeft[k] != null) cupLeft[k] = (int[])o.cupLeft[k].Clone(); }
            pencilId = o.pencilId; pencilSeq = o.pencilSeq; pencils = o.pencils;
            blockId = o.blockId; blocks = o.blocks; blockHp = (int[])o.blockHp.Clone();
            pencilLen = (int[])o.pencilLen.Clone();
            pencilLo = (int[])o.pencilLo.Clone();
        }

        /// <summary>Mystery cube rule (original PixelFightHiddenPixelController): a hidden cube is revealed once a cube next to it
        /// is gone (FindAndScheduleAdjacentHiddenPixels) or it is the first cube from an edge in its row or column
        /// (FindAndScheduleEdgeExposedHiddenPixels / FindFirstCellFromEdge).</summary>
        public bool Exposed(int x, int y)
        {
            if (x > 0 && c[y * W + x - 1] < 0) return true;
            if (x < W - 1 && c[y * W + x + 1] < 0) return true;
            if (y > 0 && c[(y - 1) * W + x] < 0) return true;
            if (y < H - 1 && c[(y + 1) * W + x] < 0) return true;
            bool open = true;
            for (int i = 0; i < x && open; i++) if (c[y * W + i] >= 0) open = false;
            if (open) return true;
            open = true;
            for (int i = x + 1; i < W && open; i++) if (c[y * W + i] >= 0) open = false;
            if (open) return true;
            open = true;
            for (int i = 0; i < y && open; i++) if (c[i * W + x] >= 0) open = false;
            if (open) return true;
            open = true;
            for (int i = y + 1; i < H && open; i++) if (c[i * W + x] >= 0) open = false;
            return open;
        }

        public int[][] cupLeft;   // per wall: cupcake colours still in the box (-1 = eaten), or null

        /// <summary>A jelly of this colour was used up: it eats the first matching cupcake of any box. Returns the box (wall)
        /// index, or -1; lastCupcake is that cupcake's slot. An empty box opens.</summary>
        public int EatCupcake(int colour)
        {
            lastCupcake = -1;
            if (cupLeft == null) return -1;
            for (int k = 0; k < cupLeft.Length; k++)
            {
                var cl = cupLeft[k];
                if (cl == null || wallHp[k] <= 0) continue;
                for (int i = 0; i < cl.Length; i++)
                    if (cl[i] == colour)
                    {
                        cl[i] = -1; lastCupcake = i;
                        bool empty = true; foreach (int v in cl) if (v >= 0) empty = false;
                        if (empty) wallHp[k] = 0;
                        return k;
                    }
            }
            return -1;
        }
        public int lastCupcake = -1;

        /// <summary>The lawnmower trimmed hedge k away: its cells open.</summary>
        public void RemoveHedge(int k) { if (k >= 0 && k < wallHp.Length) wallHp[k] = 0; }

        public bool PencilAt(int i) { int k = pencilId[i]; return k >= 0 && pencilSeq[i] < pencilLen[k] && pencilSeq[i] >= pencilLo[k]; }
        public bool PencilAlive(int k) { return pencilLen[k] > pencilLo[k]; }
        /// <summary>The colour that shortens pencil / winds hydrant k now (a hydrant: the colour of its tip cell).</summary>
        public int ReqColor(int k) { var ps = pencils[k]; return ps.seg != null && pencilLen[k] > 0 ? ps.seg[pencilLen[k] - 1] : ps.color; }
        public bool PencilColourAlive(int colour)
        {
            for (int k = 0; k < pencils.Length; k++)
            {
                if (!PencilAlive(k)) continue;
                if (pencils[k].seg == null) { if (pencils[k].color == colour) return true; continue; }
                for (int s = 0; s < pencilLen[k]; s++) if (pencils[k].seg[s] == colour) return true;
            }
            return false;
        }
        public int PencilLeft { get { int n = 0; for (int k = 0; k < pencilLen.Length; k++) n += System.Math.Max(0, pencilLen[k] - pencilLo[k]); return n; } }

        public BoardGrid Clone() { return new BoardGrid(this); }

        public int WallCount { get { return walls.Length; } }

        public bool WallAlive(int k) { return wallHp[k] > 0; }

        public bool Covered(int x, int y)
        {
            int k = wallId[y * W + x];
            return (k >= 0 && wallHp[k] > 0) || PencilAt(y * W + x);
        }

        int Eff(int x, int y)
        {
            int i = y * W + x;
            int k = wallId[i];
            if (k >= 0 && wallHp[k] > 0) return WALL;
            if (PencilAt(i)) return PENCIL;
            return c[i];
        }

        public bool FirstInLine(int side, int lane, out int tx, out int ty)
        {
            tx = ty = -1;
            switch (side)
            {
                case 0:
                    for (int y = 0; y < H; y++)
                        if (Eff(lane, y) != -1) { tx = lane; ty = y; return true; }
                    break;
                case 1:
                    for (int x = W - 1; x >= 0; x--)
                        if (Eff(x, lane) != -1) { tx = x; ty = lane; return true; }
                    break;
                case 2:
                    for (int y = H - 1; y >= 0; y--)
                        if (Eff(lane, y) != -1) { tx = lane; ty = y; return true; }
                    break;
                default:
                    for (int x = 0; x < W; x++)
                        if (Eff(x, lane) != -1) { tx = x; ty = lane; return true; }
                    break;
            }
            return false;
        }

        /// <summary>A hit lands on the first cell in the line of fire if it is a picture cell of the jelly's colour; walls stop the shot.</summary>
        public bool TryHit(int side, int lane, int color, out int tx, out int ty)
        {
            lastWall = -1;
            lastWallDied = false;
            lastPencil = -1;
            lastBlock = -1;
            lastBlockDied = false;
            if (!FirstInLine(side, lane, out tx, out ty)) return false;
            int v = Eff(tx, ty);
            if (v == WALL) return false;
            if (v == PENCIL)
            {
                int k = pencilId[ty * W + tx];
                if (color != ReqColor(k) && color != JOKER) return false;   // other colours are stopped by it
                if (pencils[k].accordion && (pencilLen[k] - pencilLo[k]) % 2 == 0) pencilLo[k]++;   // accordion: alternate ends
                else pencilLen[k]--;                                               // a matching hit takes the tip cell off
                lastPencil = k;
                return true;
            }
            if (v == color || (color == JOKER && v >= 0))
            {
                DestroyCell(ty * W + tx);
                return true;
            }
            return false;
        }

        /// <summary>Removes one picture cube (by any means) and counts every brick wall down by 1. A cube of a cube block only
        /// costs the block one hit; the block's cubes all go when its hits run out.</summary>
        public void DestroyCell(int i)
        {
            int k = blockId[i];
            if (k >= 0 && blockHp[k] > 0 && c[i] >= 0)
            {
                lastBlock = k;
                if (--blockHp[k] > 0) return;
                lastBlockDied = true;
                var bs = blocks[k];
                for (int y = bs.y; y < bs.y + bs.h; y++)
                    for (int x = bs.x; x < bs.x + bs.w; x++) RemoveCube(y * W + x);
                return;
            }
            RemoveCube(i);
        }

        void RemoveCube(int i)
        {
            int v = c[i];
            if (v < 0) return;
            c[i] = -1;
            remaining--;
            colorLeft[v]--;
            for (int k = 0; k < wallHp.Length; k++)
                if (wallHp[k] > 0 && !walls[k].hedge && --wallHp[k] == 0) { lastWall = k; lastWallDied = true; }
        }

        // ---- lap order ----------------------------------------------------------------------------------
        static readonly Dictionary<int, int[]> laneCache = new Dictionary<int, int[]>();

        /// <summary>Lanes in the order a jelly passes them in one lap: (side, lane) pairs flattened.</summary>
        public static int[] LapLanes(int w, int h)
        {
            int key = w * 10000 + h;
            int[] r;
            if (laneCache.TryGetValue(key, out r)) return r;
            var l = new List<int>();
            for (int x = 0; x < w; x++) { l.Add(0); l.Add(x); }
            for (int y = 0; y < h; y++) { l.Add(1); l.Add(y); }
            for (int x = w - 1; x >= 0; x--) { l.Add(2); l.Add(x); }
            for (int y = h - 1; y >= 0; y--) { l.Add(3); l.Add(y); }
            r = l.ToArray();
            laneCache[key] = r;
            return r;
        }

        /// <summary>Simulates one jelly lap alone on the belt; returns hits (cells or wall HP removed from this grid).</summary>
        public int SimLap(int color, int ammo)
        {
            int[] lanes = LapLanes(W, H);
            int hits = 0, tx, ty;
            for (int i = 0; i < lanes.Length && ammo > 0; i += 2)
            {
                if (TryHit(lanes[i], lanes[i + 1], color, out tx, out ty))
                {
                    hits++;
                    ammo--;
                }
            }
            return hits;
        }

        /// <summary>
        /// Simulates a linked group riding the belt together: member m enters m * (Speed * EntrySpacing) distance
        /// behind the first, so members see each other's hits partway through the lap. Returns hits per member.
        /// </summary>
        public int[] SimGroupLap(int[] colors, int[] ammos)
        {
            int n = colors.Length;
            var hits = new int[n];
            var ammo = (int[])ammos.Clone();
            int[] lanes = LapLanes(W, H);
            float[] ld = BeltGeometry.LaneDist(W, H);
            int L = lanes.Length / 2;
            float gap = GameConfig.EntryGap;
            var keys = new float[n * L];
            var order = new int[n * L];
            for (int m = 0; m < n; m++)
                for (int i = 0; i < L; i++)
                {
                    keys[m * L + i] = ld[i] + m * gap + m * 1e-4f;   // tiny bias keeps member order stable on ties
                    order[m * L + i] = m * L + i;
                }
            System.Array.Sort(keys, order);
            int tx, ty;
            for (int e = 0; e < order.Length; e++)
            {
                int m = order[e] / L, i = order[e] % L;
                if (ammo[m] <= 0) continue;
                if (TryHit(lanes[2 * i], lanes[2 * i + 1], colors[m], out tx, out ty)) { hits[m]++; ammo[m]--; }
            }
            return hits;
        }
    }
}
