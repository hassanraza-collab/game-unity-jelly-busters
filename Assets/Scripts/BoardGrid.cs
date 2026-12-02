using System.Collections.Generic;

namespace JellyBusters
{
    /// <summary>
    /// The pixel picture plus the "line of fire" rule. Sides: 0 = bottom (fires up), 1 = right (fires left),
    /// 2 = top (fires down), 3 = left (fires right). Pure logic, no Unity objects, so the generator,
    /// solver and game all share exactly the same rules.
    /// </summary>
    public class BoardGrid
    {
        public readonly int W, H;
        public readonly int[] c;
        public int remaining;

        public BoardGrid(int w, int h, int[] src)
        {
            W = w;
            H = h;
            c = (int[])src.Clone();
            remaining = 0;
            for (int i = 0; i < c.Length; i++)
                if (c[i] >= 0) remaining++;
        }

        public BoardGrid Clone() { return new BoardGrid(W, H, c); }

        public bool FirstInLine(int side, int lane, out int tx, out int ty)
        {
            tx = ty = -1;
            switch (side)
            {
                case 0:
                    for (int y = 0; y < H; y++)
                        if (c[y * W + lane] >= 0) { tx = lane; ty = y; return true; }
                    break;
                case 1:
                    for (int x = W - 1; x >= 0; x--)
                        if (c[lane * W + x] >= 0) { tx = x; ty = lane; return true; }
                    break;
                case 2:
                    for (int y = H - 1; y >= 0; y--)
                        if (c[y * W + lane] >= 0) { tx = lane; ty = y; return true; }
                    break;
                default:
                    for (int x = 0; x < W; x++)
                        if (c[lane * W + x] >= 0) { tx = x; ty = lane; return true; }
                    break;
            }
            return false;
        }

        /// <summary>Removes the first cell in the line of fire when its colour matches.</summary>
        public bool TryHit(int side, int lane, int color, out int tx, out int ty)
        {
            if (FirstInLine(side, lane, out tx, out ty) && c[ty * W + tx] == color)
            {
                c[ty * W + tx] = -1;
                remaining--;
                return true;
            }
            return false;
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

        /// <summary>Simulates one jelly lap alone on the belt; returns hits (cells removed from this grid).</summary>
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
    }
}
