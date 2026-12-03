using TMPro;
using UnityEngine;

namespace JellyBusters
{
    /// <summary>
    /// Bends a TextMeshPro text along a curve, like the original game's title warp (WinScreenHole "HeaderText":
    /// curve 0 -> 1 -> 0 with slopes 4 / 0 / -4, curve scale 26). Each character is lifted by curve(x) * scale, where x is
    /// its position across the text bounds (0..1), and rotated to follow the curve's slope.
    /// </summary>
    [ExecuteAlways]
    public class TmpWarp : MonoBehaviour
    {
        public AnimationCurve curve = new AnimationCurve(new Keyframe(0f, 0f, 4f, 4f), new Keyframe(0.5f, 1f, 0f, 0f), new Keyframe(1f, 0f, -4f, -4f));
        public float curveScale = 26f;
        TMP_Text text;
        string lastText;
        float lastScale = -1f;

        void OnEnable() { text = GetComponent<TMP_Text>(); lastText = null; }

        void LateUpdate()
        {
            if (text == null) return;
            if (text.text == lastText && Mathf.Approximately(curveScale, lastScale) && !text.havePropertiesChanged) return;
            Warp();
        }

        public void Warp()
        {
            if (text == null) text = GetComponent<TMP_Text>();
            text.ForceMeshUpdate();
            lastText = text.text; lastScale = curveScale;
            var info = text.textInfo;
            if (info.characterCount == 0) return;
            float minX = text.bounds.min.x, maxX = text.bounds.max.x;
            for (int i = 0; i < info.characterCount; i++)
            {
                var ch = info.characterInfo[i];
                if (!ch.isVisible) continue;
                int vi = ch.vertexIndex, mi = ch.materialReferenceIndex;
                var verts = info.meshInfo[mi].vertices;
                Vector3 mid = new Vector2((verts[vi].x + verts[vi + 2].x) * 0.5f, ch.baseLine);
                for (int k = 0; k < 4; k++) verts[vi + k] -= mid;
                float x0 = (mid.x - minX) / Mathf.Max(0.0001f, maxX - minX);
                float x1 = x0 + 0.0001f;
                float y0 = curve.Evaluate(x0) * curveScale, y1 = curve.Evaluate(x1) * curveScale;
                var tangent = new Vector3(x1 * (maxX - minX) + minX, y1) - new Vector3(mid.x, y0);
                float angle = Mathf.Atan2(tangent.y, tangent.x) * Mathf.Rad2Deg;
                var m = Matrix4x4.TRS(new Vector3(0, y0, 0), Quaternion.Euler(0, 0, angle), Vector3.one);
                for (int k = 0; k < 4; k++) verts[vi + k] = m.MultiplyPoint3x4(verts[vi + k]) + mid;
            }
            text.UpdateVertexData();
        }
    }
}
