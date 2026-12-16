using UnityEngine;
using UnityEngine.UI;

namespace PotionLab
{
    /// <summary>
    /// 程序化六维雷达图形（uGUI MaskableGraphic）。米白底 + 网格 + 三层数据多边形：
    /// 蓝=上限、淡紫=研磨中、黄=确定。数据顺序 可爱/优雅/力量/陆地/天空/海洋，
    /// 视觉顶点顺时针 可爱(TL)→陆地(TR)→天空(R)→海洋(BR)→力量(BL)→优雅(L)。
    /// </summary>
    public class RadarGraphic : MaskableGraphic
    {
        // 数据下标 -> 顶点角度（度）。
        private static readonly float[] Angles = { 120f, 180f, 240f, 60f, 0f, 300f };
        // 沿圆周逆时针的数据下标顺序。扇形三角化与边框必须按此顺序，
        // 直接按 Angles 的下标顺序会连出跨圆心的退化三角形。
        private static readonly int[] Ring = { 4, 3, 0, 1, 2, 5 };

        private PotionAttributes yellow, purple, blue;
        public bool drawGrid = true;
        public bool drawBackground = true;

        public void SetData(PotionAttributes y, PotionAttributes p, PotionAttributes b)
        {
            yellow = y; purple = p; blue = b;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var rect = rectTransform.rect;
            Vector2 c = rect.center;
            float maxR = Mathf.Min(rect.width, rect.height) * 0.40f;

            // 米白底（使用 UIHandbookDetails 底图时跳过程序化底）。
            if (drawBackground) DrawHex(vh, c, maxR, new Color(0.984f, 0.965f, 0.918f, 1f));
            if (drawGrid) DrawGrid(vh, c, maxR);

            if (blue != null && !blue.IsZero())
                DrawDataPoly(vh, c, maxR, blue, new Color(0.435f, 0.694f, 0.961f, 0.40f));
            if (purple != null && !purple.IsZero())
                DrawDataPoly(vh, c, maxR, purple, new Color(0.788f, 0.627f, 0.941f, 0.50f));
            if (yellow != null && !yellow.IsZero())
                DrawDataPoly(vh, c, maxR, yellow, new Color(0.949f, 0.788f, 0.298f, 0.62f));

            // 中心烧瓶图标占位（圆点）。
            DrawCircle(vh, c, maxR * 0.09f, new Color(0.55f, 0.36f, 0.78f, 1f));
        }

        private static void AddVert(VertexHelper vh, Vector2 p, Color col)
        {
            var v = UIVertex.simpleVert;
            v.color = col;
            v.position = p;
            vh.AddVert(v);
        }

        private void DrawHex(VertexHelper vh, Vector2 c, float r, Color col)
        {
            int s = vh.currentVertCount;
            AddVert(vh, c, col);
            for (int i = 0; i < 6; i++)
            {
                float a = Angles[Ring[i]] * Mathf.Deg2Rad;
                AddVert(vh, c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r, col);
            }
            for (int i = 0; i < 6; i++) vh.AddTriangle(s, s + 1 + i, s + 1 + (i + 1) % 6);
        }

        private void DrawDataPoly(VertexHelper vh, Vector2 c, float maxR, PotionAttributes attr, Color col)
        {
            int s = vh.currentVertCount;
            AddVert(vh, c, col);
            for (int i = 0; i < 6; i++)
            {
                int d = Ring[i];
                float r = Mathf.Clamp01(attr[d] / PotionAttributes.MaxValue) * maxR;
                float a = Angles[d] * Mathf.Deg2Rad;
                AddVert(vh, c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r, col);
            }
            for (int i = 0; i < 6; i++) vh.AddTriangle(s, s + 1 + i, s + 1 + (i + 1) % 6);
        }

        private void DrawLine(VertexHelper vh, Vector2 a, Vector2 b, float w, Color col)
        {
            Vector2 dir = (b - a).normalized;
            Vector2 perp = new Vector2(-dir.y, dir.x) * w * 0.5f;
            int s = vh.currentVertCount;
            AddVert(vh, a + perp, col);
            AddVert(vh, a - perp, col);
            AddVert(vh, b - perp, col);
            AddVert(vh, b + perp, col);
            vh.AddTriangle(s, s + 1, s + 2);
            vh.AddTriangle(s, s + 2, s + 3);
        }

        private void DrawGrid(VertexHelper vh, Vector2 c, float maxR)
        {
            Color grid = new Color(0.72f, 0.66f, 0.55f, 0.75f);
            for (int i = 0; i < 6; i++)
            {
                float a = Angles[Ring[i]] * Mathf.Deg2Rad;
                Vector2 v = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * maxR;
                DrawLine(vh, c, v, 4f, grid);
            }
            for (int i = 0; i < 6; i++)
            {
                float a = Angles[Ring[i]] * Mathf.Deg2Rad;
                float a2 = Angles[Ring[(i + 1) % 6]] * Mathf.Deg2Rad;
                Vector2 v = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * maxR;
                Vector2 v2 = c + new Vector2(Mathf.Cos(a2), Mathf.Sin(a2)) * maxR;
                DrawLine(vh, v, v2, 4f, grid);
            }
            float[] rings = { 0.333f, 0.667f };
            foreach (var f in rings)
            {
                for (int i = 0; i < 6; i++)
                {
                    float a = Angles[Ring[i]] * Mathf.Deg2Rad;
                    float a2 = Angles[Ring[(i + 1) % 6]] * Mathf.Deg2Rad;
                    Vector2 v = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * maxR * f;
                    Vector2 v2 = c + new Vector2(Mathf.Cos(a2), Mathf.Sin(a2)) * maxR * f;
                    DrawLine(vh, v, v2, 3f, grid);
                }
            }
        }

        private void DrawCircle(VertexHelper vh, Vector2 c, float r, Color col)
        {
            const int seg = 16;
            int s = vh.currentVertCount;
            AddVert(vh, c, col);
            for (int i = 0; i < seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2f;
                AddVert(vh, c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r, col);
            }
            for (int i = 0; i < seg; i++) vh.AddTriangle(s, s + 1 + i, s + 1 + (i + 1) % seg);
        }
    }
}