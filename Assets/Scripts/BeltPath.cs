using System.Collections.Generic;
using UnityEngine;

namespace JellyBusters
{
    /// <summary>The conveyor loop as a polyline with rounded corners. Jellies are placed by distance along it.</summary>
    public class BeltPath
    {
        public readonly List<Vector2> pts = new List<Vector2>();
        public readonly List<float> cum = new List<float>();

        // distance where each straight side begins, and the world coordinate it starts from
        public float bottomD0, rightD0, topD0, leftD0;
        public float bottomX0, rightY0, topX0, leftY0;

        public float Length { get { return cum.Count == 0 ? 0f : cum[cum.Count - 1]; } }

        public void Add(Vector2 p)
        {
            if (pts.Count == 0) cum.Add(0f);
            else cum.Add(cum[cum.Count - 1] + Vector2.Distance(pts[pts.Count - 1], p));
            pts.Add(p);
        }

        public Vector2 Eval(float d)
        {
            if (pts.Count == 0) return Vector2.zero;
            d = Mathf.Clamp(d, 0f, Length);
            int lo = 0, hi = cum.Count - 1;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) / 2;
                if (cum[mid] <= d) lo = mid; else hi = mid;
            }
            float seg = cum[hi] - cum[lo];
            float t = seg < 1e-5f ? 0f : (d - cum[lo]) / seg;
            return Vector2.Lerp(pts[lo], pts[hi], t);
        }
    }
}
