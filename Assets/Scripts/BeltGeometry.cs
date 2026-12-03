using System.Collections.Generic;
using UnityEngine;

namespace JellyBusters
{
    /// <summary>
    /// Shared geometry of the conveyor frame, the picture area and the lane positions along the belt.
    /// Used by the game for rendering/firing and by the solver so that linked jellies (which ride the belt
    /// a fixed distance apart) are simulated exactly the way the game plays them.
    /// </summary>
    public static class BeltGeometry
    {
        /// <summary>World units per second: one lap takes the original's _treadmillLoopDuration (5.1 s).</summary>
        public static float Speed { get { return Path.Length / GameConfig.BeltLoopSeconds; } }
        public static float EntrySpacing { get { return GameConfig.EntryGap / Speed; } }   //    // seconds between consecutive jellies entering the belt (same ~0.85 u gap as before)
        public const float FrameScale = 0.529f;       // Level View prefab: 0.96 * 0.551
        public static readonly Vector2 FrameCenter = new Vector2(0f, 2.70f);
        const float PxW = 0.01f * FrameScale;

        /// <summary>Image pixel (of the 1368x1583 conveyor frame) to world position.</summary>
        public static Vector2 P(float px, float py)
        {
            return new Vector2(FrameCenter.x + (px - 684f) * PxW, FrameCenter.y + (791.5f - py) * PxW);
        }

        static BeltPath path;
        public static BeltPath Path
        {
            get { if (path == null) path = BuildPath(); return path; }
        }

        static BeltPath BuildPath()
        {
            var bp = new BeltPath();
            float R = 110f, xl = 82f, xr = 1285f, yt = 85f, yb = 1485f, xs = 205f, yg = 1230f;
            bp.Add(P(xs, yb));
            bp.bottomD0 = 0f;
            bp.bottomX0 = P(xs, yb).x;
            bp.Add(P(xr - R, yb));
            Arc(bp, xr - R, yb - R, R, 90f, 0f);
            bp.rightD0 = bp.Length;
            bp.rightY0 = P(xr, yb - R).y;
            bp.Add(P(xr, yt + R));
            Arc(bp, xr - R, yt + R, R, 0f, -90f);
            bp.topD0 = bp.Length;
            bp.topX0 = P(xr - R, yt).x;
            bp.Add(P(xl + R, yt));
            Arc(bp, xl + R, yt + R, R, -90f, -180f);
            bp.leftD0 = bp.Length;
            bp.leftY0 = P(xl, yt + R).y;
            bp.Add(P(xl, yg));
            return bp;
        }

        static void Arc(BeltPath bp, float cx, float cy, float r, float a0, float a1)
        {
            const int steps = 10;
            for (int i = 1; i <= steps; i++)
            {
                float a = Mathf.Lerp(a0, a1, i / (float)steps) * Mathf.Deg2Rad;
                bp.Add(P(cx + r * Mathf.Cos(a), cy + r * Mathf.Sin(a)));
            }
        }

        public struct Layout
        {
            public float cs, left, bottom;
        }

        /// <summary>Cell size and bottom-left corner of the picture for a w x h grid (inside the frame's lanes).</summary>
        public static Layout GridLayout(int w, int h)
        {
            // measured on the real level 17 (hud_static2.png): the picture is centred 44 screen px lower than our old centre
            // and its cells are ~18.1 px tall (ours were 17.5)
            Vector2 centre = P(690f, 712.5f) + new Vector2(0f, -0.4565f);
            float areaW = 970f * PxW, areaH = 1069f * PxW;
            // the bottom row shows a front face 0.65 cell tall (3D cubes): the whole block (rows + front) is centred
            const float front = 0.65f;
            float cs = Mathf.Min(areaW / w, areaH / (h + front));
            return new Layout { cs = cs, left = centre.x - w * cs * 0.5f, bottom = centre.y - (h + front) * cs * 0.5f + front * cs };
        }

        static readonly Dictionary<int, float[]> laneCache = new Dictionary<int, float[]>();

        /// <summary>Distance along the belt at which a jelly is aligned with each lane (same order as BoardGrid.LapLanes).</summary>
        public static float[] LaneDist(int w, int h)
        {
            int key = w * 10000 + h;
            float[] r;
            if (laneCache.TryGetValue(key, out r)) return r;
            var lay = GridLayout(w, h);
            var bp = Path;
            int[] lanes = BoardGrid.LapLanes(w, h);
            int n = lanes.Length / 2;
            r = new float[n];
            for (int i = 0; i < n; i++)
            {
                int side = lanes[2 * i], lane = lanes[2 * i + 1];
                float cx = lay.left + (lane + 0.5f) * lay.cs;
                float cy = lay.bottom + (lane + 0.5f) * lay.cs;
                switch (side)
                {
                    case 0: r[i] = bp.bottomD0 + (cx - bp.bottomX0); break;
                    case 1: r[i] = bp.rightD0 + (cy - bp.rightY0); break;
                    case 2: r[i] = bp.topD0 + (bp.topX0 - cx); break;
                    default: r[i] = bp.leftD0 + (bp.leftY0 - cy); break;
                }
            }
            laneCache[key] = r;
            return r;
        }
    }
}
