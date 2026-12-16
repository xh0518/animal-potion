using UnityEngine;

namespace PotionLab
{
    /// <summary>
    /// 研磨棒：握拳研磨时出现并跟随右手（保持竖直），停手隐藏。
    /// 钵体本身不可移动，棒仅做视觉跟随，不参与物理。
    /// </summary>
    public class PestleController : MonoBehaviour
    {
        [Tooltip("研磨棒相对手心的偏移（米）。")]
        public Vector3 handOffset = new Vector3(0f, -0.02f, 0f);

        [Header("尺寸归一化")]
        [Tooltip("把生成模型的长度归一化到该值（米）；模型原始尺寸差异很大，直接跟随会像一根大木桩。")]
        public bool normalizeScale = true;

        [Tooltip("归一化后的研磨棒总长度（米）。")]
        public float targetLength = 0.22f;

        [Header("碗口范围限制")]
        [Tooltip("研磨棒沿碗口边缘的水平余量（米）。")]
        public float edgeMargin = 0.02f;
        [Tooltip("研磨棒底端至少高出钵内底面多少（米）。")]
        public float rimClearance = 0.01f;

        private Transform hand;
        private bool active;
        private Renderer[] rends;
        private bool hasBowl;
        private Vector3 bowlCenter;
        private float bowlRadius;
        private float bowlFloorY;
        private float bottomOffset = 0.08f;

        private void Awake()
        {
            rends = GetComponentsInChildren<Renderer>(true);
            NormalizeScale();
            MeasureBottom();
            Hide();
        }

        /// <summary>量出研磨棒底端到根节点的距离（用网格包围盒，节点隐藏时也有效）。</summary>
        private void MeasureBottom()
        {
            float minY = float.MaxValue;
            var filters = GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < filters.Length; i++)
            {
                var mf = filters[i];
                if (mf == null || mf.sharedMesh == null) continue;
                Bounds lb = mf.sharedMesh.bounds;
                for (int k = 0; k < 8; k++)
                {
                    Vector3 corner = lb.center + Vector3.Scale(lb.extents,
                        new Vector3((k & 1) == 0 ? -1f : 1f, (k & 2) == 0 ? -1f : 1f, (k & 4) == 0 ? -1f : 1f));
                    float wy = mf.transform.TransformPoint(corner).y;
                    if (wy < minY) minY = wy;
                }
            }
            if (minY < float.MaxValue - 1f)
                bottomOffset = Mathf.Max(0f, transform.position.y - minY);
        }

        public void SetGrinding(bool on, Transform handTransform)
        {
            active = on;
            hand = handTransform;
            SetVisible(on);
        }

        /// <summary>
        /// 限制研磨棒只能在钵内活动：水平半径 radius，底端不低于钵内底面 floorY
        /// （不再按碗口抬高，棒可以伸进钵里贴近素材研磨）。
        /// </summary>
        public void SetBowl(Vector3 center, float radius, float floorY)
        {
            hasBowl = true;
            bowlCenter = center;
            bowlRadius = Mathf.Max(0f, radius);
            bowlFloorY = floorY;
        }

        public void Hide()
        {
            active = false;
            SetVisible(false);
        }

        private void Update()
        {
            if (!active || hand == null) return;
            Vector3 p = hand.position + handOffset;

            if (hasBowl)
            {
                // 水平限制在碗口内
                Vector3 flat = p - bowlCenter;
                flat.y = 0f;
                float maxR = Mathf.Max(0f, bowlRadius - edgeMargin);
                if (flat.sqrMagnitude > maxR * maxR) flat = flat.normalized * maxR;
                p.x = bowlCenter.x + flat.x;
                p.z = bowlCenter.z + flat.z;

                // 底端可以伸进钵里，只限制在不穿出钵内底面
                float minY = bowlFloorY + bottomOffset + rimClearance;
                if (p.y < minY) p.y = minY;
            }

            transform.position = p;
            transform.rotation = Quaternion.identity;
        }

        /// <summary>
        /// 3D 生成出来的研磨棒模型尺寸不统一（实测可达 30cm 长），
        /// 直接挂在手上会像一根大木桩并穿出钵体。这里按包围盒高度缩放到
        /// 适合一口 24cm 研磨钵的长度。
        /// </summary>
        private void NormalizeScale()
        {
            if (!normalizeScale || targetLength <= 0f) return;

            var renderers = GetComponentsInChildren<Renderer>(true);
            bool has = false;
            Bounds bounds = default(Bounds);
            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null) continue;
                if (has) bounds.Encapsulate(r.bounds);
                else { bounds = r.bounds; has = true; }
            }
            if (!has || bounds.size.y <= 0.001f) return;

            float scale = targetLength / bounds.size.y;
            if (scale <= 0f || Mathf.Abs(scale - 1f) < 0.01f) return;
            transform.localScale = transform.localScale * scale;
        }

        private void SetVisible(bool v)
        {
            if (rends == null) return;
            foreach (var r in rends) if (r != null) r.enabled = v;
        }
    }
}
