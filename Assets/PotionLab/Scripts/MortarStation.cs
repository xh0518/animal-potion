using UnityEngine;

namespace PotionLab
{
    /// <summary>
    /// 研磨钵（静态、不可移动、带物理碰撞）。投入素材后显示上限（蓝）与当前研磨值（淡紫）。
    ///
    /// 流程：
    ///  1. 素材刚放进钵里时仍保持**草药**外观，不会立刻变成药泥；
    ///  2. 右手握拳悬于钵上方 → 呼出（显示）研磨棒；
    ///  3. 手在钵口上方**横向搅动** → 开始研磨：六维向蓝值靠近，搅够时间后
    ///     草药才换成药泥模型；
    ///  4. 内容物始终贴着钵体内底面摆放，不会悬空。
    ///
    /// 抓住钵内素材会把它取出来：已经磨成药的变成素材球，没磨过的仍是草药。
    /// </summary>
    public class MortarStation : MonoBehaviour
    {
        public PotionAttributes CurrentAttributes = new PotionAttributes();
        public PotionAttributes CapAttributes = new PotionAttributes();

        [Header("研磨速度")]
        [Tooltip("研磨速度：每维每秒向蓝值靠近的绝对量。")]
        public float grindRate = 2.0f;

        [Header("手部判定")]
        [Tooltip("手相对钵心的水平半径阈值，判定\"悬于钵上方\"。")]
        public float aboveRadius = 0.75f;

        [Tooltip("手高出钵体太多时不再呼出研磨棒（米）。")]
        public float aboveHeight = 1.30f;
        [Tooltip("半握也能呼出研磨棒的最低握持值（0~1）。")]
        [Range(0f, 1f)] public float summonGripThreshold = 0.35f;
        [Tooltip("勾选后手只要在钵上方就能呼出研磨棒，不再要求握拳。")]
        public bool summonWithoutFist = true;

        [Tooltip("横向搅动速度超过该值（米/秒）才算在研磨；只握拳举着不动不会出药泥。")]
        public float stirSpeedThreshold = 0.06f;

        [Tooltip("累计搅动多少秒完成\"草药→药泥\"。")]
        public float stirSecondsToPaste = 1.2f;

        [Tooltip("搅动进度达到该比例时把草药模型换成药泥模型（0~1）。")]
        [Range(0f, 1f)] public float pasteThreshold = 0.25f;

        [Header("摆放")]
        [Tooltip("内容物相对钵内底面再抬高一点，避免与网格穿插。")]
        public float contentLift = 0.01f;

        [Header("研磨棒范围")]
        [Tooltip("研磨棒只能在碗口范围内移动；水平半径（米），0 = 自动按碗体网格尺寸。")]
        public float pestleBowlRadius = 0f;

        public bool HasMaterial => currentItem != null;
        public IngredientItem CurrentItem => currentItem;

        /// <summary>本帧是否握拳悬于钵上方（研磨棒已呼出）。</summary>
        public bool IsGrinding { get; private set; }

        /// <summary>本帧是否真的在横向搅动（只有搅动才会研磨）。</summary>
        public bool IsStirring { get; private set; }

        /// <summary>搅动进度 0~1。</summary>
        public float StirProgress { get; private set; }

        /// <summary>草药是否已经变成药泥。</summary>
        public bool IsPaste => StirProgress >= pasteThreshold;

        private bool hasBowl;
        private Vector3 bowlCenter;
        private float bowlRadius = 0.09f;
        private float bowlRimY;

        private IngredientItem currentItem;
        private PestleController pestle;
        private HandFistDetector fist;
        private float logTimer;

        private Vector3 lastHandPosition;
        private bool hasLastHandPosition;
        private float smoothedStirSpeed;

        private Vector3 contentAnchor;
        private bool hasContentAnchor;

        private void Awake()
        {
            var mgr = PotionLabManager.Instance;
            if (mgr != null) { pestle = mgr.Pestle; fist = mgr.FistDetector; }
        }

        private void Start()
        {
            if (pestle == null && PotionLabManager.Instance != null) pestle = PotionLabManager.Instance.Pestle;
            if (fist == null && PotionLabManager.Instance != null) fist = PotionLabManager.Instance.FistDetector;
            if (pestle != null) pestle.Hide();
        }

        private void OnTriggerEnter(Collider other) => TryAccept(other);

        /// <summary>
        /// 拖拽时素材状态是 Held，进入触发盒的 Enter 事件会被丢弃；松手后素材才变成
        /// InFlight，此时已经身处盒内，不会再有新的 Enter。用 Stay 兜底，保证"拖着
        /// 素材移到钵口上方再松手"也能被接收。
        /// </summary>
        private void OnTriggerStay(Collider other) => TryAccept(other);

        private void TryAccept(Collider other)
        {
            if (HasMaterial) return; // 钵内已有素材，忽略
            var item = other.GetComponentInParent<IngredientItem>();
            if (item == null || item.State != IngredientState.InFlight) return;
            Accept(item);
        }

        private void Accept(IngredientItem item)
        {
            currentItem = item;
            StirProgress = 0f;
            IsGrinding = false;
            IsStirring = false;
            ResetStirTracking();

            // 内底面在放入前先量好：这时钵内还没有内容物，量得准。
            contentAnchor = ComputeContentAnchor();
            hasContentAnchor = true;

            item.EnterMortar(contentAnchor, contentLift);
            item.SetMortarPaste(false);

            CurrentAttributes.CopyFrom(item.Current);
            CapAttributes.CopyFrom(item.Cap);

            if (pestle != null) pestle.Hide();
        }

        /// <summary>抓住钵内素材 → 取出。磨成药的变成素材球，没磨过的保持草药。</summary>
        public void ReleaseFromMortar(IngredientItem item)
        {
            if (currentItem != item) return;

            item.Current.CopyFrom(CurrentAttributes);

            // 保留碰撞体并清掉速度，方便随后被 XR 抓取接管。
            // 刚体的运动学状态由 IngredientItem 在松手事件里恢复（见 OnSelectExited）。
            item.PrepareForGrab();

            if (item.IsPaste || item.IsBall) item.BecomeBall();
            else item.LeaveMortarAsHerb();

            currentItem = null;
            StirProgress = 0f;
            IsGrinding = false;
            IsStirring = false;
            SFX.SetGrinding(false);
            hasContentAnchor = false;
            ResetStirTracking();
            CurrentAttributes = new PotionAttributes();
            CapAttributes = new PotionAttributes();
            if (pestle != null) pestle.Hide();
        }

        private void Update()
        {
            if (!HasMaterial)
            {
                IsGrinding = false;
                IsStirring = false;
                SFX.SetGrinding(false);
                if (pestle != null) pestle.Hide();
                return;
            }

            var hand = fist != null ? fist.HandTransform : null;
            // 握拳或半握（grip 达到阈值）都算，呼出更容易。
            bool gripEnough = fist != null && (fist.IsFist || fist.GripValue >= summonGripThreshold);
            bool fistAbove = fist != null && (gripEnough || summonWithoutFist) && IsHandAboveMortar();

            // 握拳悬于钵上方 = 呼出研磨棒；停手即收起。
            IsGrinding = fistAbove;
            if (pestle != null)
            {
                if (fistAbove) EnsureBowlBounds();
                pestle.SetGrinding(fistAbove, fistAbove ? hand : null);
                // 棒的下限用钵内底面（素材所在的高度），这样棒能伸进去贴着素材，而不是悬在碗口。
                if (fistAbove) pestle.SetBowl(bowlCenter, bowlRadius, hasContentAnchor ? contentAnchor.y : bowlRimY);
            }

            bool stirring = false;
            if (fistAbove && hand != null)
            {
                if (hasLastHandPosition)
                {
                    // 只看水平位移：上下抖动不算搅动，绕圈 / 来回搓才算。
                    Vector3 delta = hand.position - lastHandPosition;
                    delta.y = 0f;
                    float speed = delta.magnitude / Mathf.Max(Time.deltaTime, 1e-4f);
                    float smooth = 1f - Mathf.Exp(-12f * Time.deltaTime);
                    smoothedStirSpeed = Mathf.Lerp(smoothedStirSpeed, speed, smooth);
                    stirring = smoothedStirSpeed >= stirSpeedThreshold;
                }
                lastHandPosition = hand.position;
                hasLastHandPosition = true;
            }
            else
            {
                ResetStirTracking();
            }

            IsStirring = stirring;
            SFX.SetGrinding(stirring);
            if (!stirring) return; // 举着研磨棒不动：不研磨、不出药泥

            StirProgress = Mathf.Clamp01(StirProgress + Time.deltaTime / Mathf.Max(0.05f, stirSecondsToPaste));
            CurrentAttributes.MoveTowards(CapAttributes, grindRate * Time.deltaTime);
            if (currentItem != null) currentItem.Current.CopyFrom(CurrentAttributes);

            // 搅够时间 → 草药换药泥；换模型后按新模型的包围盒重新贴到内底面。
            if (currentItem != null && IsPaste != currentItem.IsPaste)
            {
                currentItem.SetMortarPaste(IsPaste);
                PlaceContentOnBottom();
            }

            LogDiagnostics(hand);
        }

        /// <summary>量出碗口：中心、内沿半径、碗口高度（用网格包围盒，视觉对象隐藏时也能算）。</summary>
        private void EnsureBowlBounds()
        {
            if (hasBowl) return;

            bool has = false;
            Bounds b = default;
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
                    Vector3 w = mf.transform.TransformPoint(corner);
                    if (has) b.Encapsulate(w); else { b = new Bounds(w, Vector3.zero); has = true; }
                }
            }

            if (has)
            {
                bowlCenter = new Vector3(b.center.x, b.center.y, b.center.z);
                bowlRimY = b.max.y;
                // 外沿再收 20% 作为内沿（碗壁厚度），保证棒不越出碗口。
                bowlRadius = pestleBowlRadius > 0f ? pestleBowlRadius : Mathf.Min(b.extents.x, b.extents.z) * 0.8f;
            }
            else
            {
                bowlCenter = transform.position;
                bowlRimY = transform.position.y + 0.09f;
                bowlRadius = pestleBowlRadius > 0f ? pestleBowlRadius : 0.09f;
            }
            hasBowl = true;
        }

        private void PlaceContentOnBottom()
        {
            if (currentItem == null) return;
            if (!hasContentAnchor)
            {
                contentAnchor = ComputeContentAnchor();
                hasContentAnchor = true;
            }
            currentItem.PlaceAtMortarAnchor(contentAnchor, contentLift);
        }

        /// <summary>
        /// 在 Scene 视图里画出「呼出研磨棒」的判定区域：
        /// 以钵体中心为轴、半径 aboveRadius、向上 aboveHeight 的圆柱。
        /// 选中 Mortar 对象即可看到。
        /// </summary>
        private void OnDrawGizmosSelected()
        {
            Vector3 basePos = transform.position;
            Vector3 topPos = basePos + Vector3.up * aboveHeight;
            Gizmos.color = new Color(0.2f, 0.9f, 1f, 0.9f);
            DrawCircle(basePos, aboveRadius, 48);
            DrawCircle(topPos, aboveRadius, 48);

            Vector3[] corners = new Vector3[4];
            for (int i = 0; i < 4; i++)
            {
                float a = i * Mathf.PI * 0.5f;
                Vector3 offset = new Vector3(Mathf.Cos(a) * aboveRadius, 0f, Mathf.Sin(a) * aboveRadius);
                Gizmos.DrawLine(basePos + offset, topPos + offset);
            }

            // 最外圈的填充提示（选中时才画，避免遮挡）
            Gizmos.color = new Color(0.2f, 0.9f, 1f, 0.12f);
            var disc = new Vector3[48];
            for (int i = 0; i < 48; i++)
            {
                float a = i / 48f * Mathf.PI * 2f;
                disc[i] = basePos + new Vector3(Mathf.Cos(a) * aboveRadius, 0f, Mathf.Sin(a) * aboveRadius);
            }
            for (int i = 0; i < 48; i++)
                Gizmos.DrawLine(basePos, disc[i]);
        }

        private static void DrawCircle(Vector3 center, float radius, int segments)
        {
            Vector3 prev = center + new Vector3(radius, 0f, 0f);
            for (int i = 1; i <= segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                Vector3 next = center + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
                Gizmos.DrawLine(prev, next);
                prev = next;
            }
        }

        private void ResetStirTracking()
        {
            hasLastHandPosition = false;
            smoothedStirSpeed = 0f;
        }

        private bool IsHandAboveMortar()
        {
            if (fist == null || fist.HandTransform == null) return false;
            Vector3 hp = fist.HandTransform.position;
            Vector3 mp = transform.position;
            float horiz = Vector2.Distance(new Vector2(hp.x, hp.z), new Vector2(mp.x, mp.z));
            return horiz < aboveRadius && hp.y > mp.y && hp.y < mp.y + aboveHeight;
        }

        /// <summary>
        /// 求钵体内底面的世界坐标（水平取钵体中心）。向下打一条射线，
        /// 只接受本钵体自己的碰撞体——非凸 MeshCollider 会正好命中的内底面。
        /// 射线打不到时按外包围盒估一个高度兜底。
        /// </summary>
        private Vector3 ComputeContentAnchor()
        {
            Bounds bounds = ComputeWorldBounds();
            Vector3 origin = new Vector3(bounds.center.x, bounds.max.y + 0.15f, bounds.center.z);
            float distance = bounds.size.y + 0.4f;

            RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, distance, ~0, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            Vector3 point = Vector3.zero;
            bool found = false;
            for (int i = 0; i < hits.Length; i++)
            {
                var hit = hits[i];
                if (hit.collider == null) continue;
                // 只认本钵体（子孙）的碰撞体：手里的素材、研磨棒、桌子都不算。
                if (!hit.collider.transform.IsChildOf(transform)) continue;
                if (hit.distance >= nearest) continue;
                nearest = hit.distance;
                point = hit.point;
                found = true;
            }
            if (found) return point;

            // 兜底：钵壁通常占外高的四成左右。
            return new Vector3(bounds.center.x, bounds.min.y + bounds.size.y * 0.42f, bounds.center.z);
        }

        private Bounds ComputeWorldBounds()
        {
            var renderers = GetComponentsInChildren<Renderer>(true);
            bool has = false;
            Bounds bounds = default(Bounds);
            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (has) bounds.Encapsulate(r.bounds);
                else { bounds = r.bounds; has = true; }
            }
            if (!has) bounds = new Bounds(transform.position, new Vector3(0.2f, 0.15f, 0.2f));
            return bounds;
        }

        private void LogDiagnostics(Transform hand)
        {
            logTimer += Time.deltaTime;
            if (logTimer < 2f) return;
            logTimer = 0f;
            if (hand == null) return;
            float horiz = Vector2.Distance(new Vector2(hand.position.x, hand.position.z),
                                           new Vector2(transform.position.x, transform.position.z));
            Debug.Log("[Mortar] fist=" + (fist.IsFist ? 1 : 0) + " stirring=" + (IsStirring ? 1 : 0) +
                      " progress=" + StirProgress.ToString("F2") +
                      " speed=" + smoothedStirSpeed.ToString("F2") +
                      " horiz=" + horiz.ToString("F2") +
                      " anchorY=" + contentAnchor.y.ToString("F3"));
        }
    }
}
