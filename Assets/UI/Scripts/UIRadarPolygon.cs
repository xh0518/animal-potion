using UnityEngine;
using UnityEngine.UI;

namespace PotionLab.UI
{
    /// <summary>
    /// 图鉴详情里的六维雷达「数值多边形」：画在 Panel_line 上，叠在六轴线底图上。
    /// 六轴顺序与药水雷达一致：可爱 120° / 优雅 180° / 力量 240° / 陆地 60° / 天空 0° / 海洋 300°。
    /// </summary>
    public class UIRadarPolygon : MaskableGraphic
    {
        private static readonly float[] Angles = { 120f, 180f, 240f, 60f, 0f, 300f };
        private static readonly int[] Ring = { 4, 3, 0, 1, 2, 5 };

        [Tooltip("数值 9 时多边形顶点到中心的距离（相对 min(宽,高)）")]
        public float radiusScale = 0.44f;

        public Color fillColor = new Color(1f, 0.55f, 0.15f, 0.40f);
        public Color lineColor = new Color(0.95f, 0.40f, 0.08f, 0.95f);
        public float lineWidth = 5f;

        private PotionAttributes data;

        public void SetData(PotionAttributes attributes)
        {
            data = attributes;
            SetVerticesDirty();
        }

        public PotionAttributes Data => data;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (data == null) return;

            var rect = rectTransform.rect;
            Vector2 center = rect.center;
            float maxR = Mathf.Min(rect.width, rect.height) * radiusScale;

            int start = vh.currentVertCount;
            AddVert(vh, center, fillColor);
            for (int i = 0; i < 6; i++)
            {
                int d = Ring[i];
                float r = Mathf.Clamp01(data[d] / PotionAttributes.MaxValue) * maxR;
                float a = Angles[d] * Mathf.Deg2Rad;
                AddVert(vh, center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r, fillColor);
            }
            for (int i = 0; i < 6; i++)
                vh.AddTriangle(start, start + 1 + i, start + 1 + (i + 1) % 6);

            for (int i = 0; i < 6; i++)
            {
                int d = Ring[i];
                int d2 = Ring[(i + 1) % 6];
                Vector2 p1 = Vertex(center, maxR, d);
                Vector2 p2 = Vertex(center, maxR, d2);
                DrawLine(vh, p1, p2, lineWidth, lineColor);
            }

            // 顶点小圆点，读数更清楚。
            for (int i = 0; i < 6; i++)
            {
                int d = Ring[i];
                DrawCircle(vh, Vertex(center, maxR, d), lineWidth * 1.1f, lineColor);
            }
        }

        private Vector2 Vertex(Vector2 center, float maxR, int axis)
        {
            float r = Mathf.Clamp01(data[axis] / PotionAttributes.MaxValue) * maxR;
            float a = Angles[axis] * Mathf.Deg2Rad;
            return center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
        }

        private static void AddVert(VertexHelper vh, Vector2 p, Color col)
        {
            var v = UIVertex.simpleVert;
            v.color = col;
            v.position = p;
            vh.AddVert(v);
        }

        private void DrawLine(VertexHelper vh, Vector2 a, Vector2 b, float w, Color col)
        {
            Vector2 dir = (b - a).normalized;
            if (dir.sqrMagnitude < 1e-6f) return;
            Vector2 perp = new Vector2(-dir.y, dir.x) * w * 0.5f;
            int s = vh.currentVertCount;
            AddVert(vh, a + perp, col);
            AddVert(vh, a - perp, col);
            AddVert(vh, b - perp, col);
            AddVert(vh, b + perp, col);
            vh.AddTriangle(s, s + 1, s + 2);
            vh.AddTriangle(s, s + 2, s + 3);
        }

        private void DrawCircle(VertexHelper vh, Vector2 c, float r, Color col)
        {
            int s = vh.currentVertCount;
            AddVert(vh, c, col);
            const int segments = 10;
            for (int i = 0; i < segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                AddVert(vh, c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r, col);
            }
            for (int i = 0; i < segments; i++)
                vh.AddTriangle(s, s + 1 + i, s + 1 + (i + 1) % segments);
        }
    }
}
