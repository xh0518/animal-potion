using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace PotionLab
{
    public enum IngredientState
    {
        OnTable,     // 静置桌面，可抓取
        Held,        // 被控制器抓住
        InFlight,    // 已投出 / 松手，自由物理
        InMortar,    // 在研磨钵内
        InVat,       // 已投入缸体（被消耗）
        InBackpack   // 已回背包
    }

    /// <summary>
    /// 可交互素材 / 素材球。远距抓取 + 投掷；丢到桌面回背包；投进研磨钵可研磨，
    /// 抓住研磨中的素材即变为素材球；投进缸体被消耗。
    /// </summary>
    [RequireComponent(typeof(XRGrabInteractable))]
    [RequireComponent(typeof(Rigidbody))]
    public class IngredientItem : MonoBehaviour, IStorable
    {
        [Header("属性")]
        public PotionAttributes Base = new PotionAttributes();
        public PotionAttributes Cap = new PotionAttributes();
        public PotionAttributes Current = new PotionAttributes();

        [Header("状态")]
        public bool IsBall;
        public IngredientState State = IngredientState.OnTable;
        public string displayName = "素材";
        [Tooltip("草药目录 id（H01..H20），背包 / 场景同步用。")]
        public string herbId;

        [Tooltip("数量无限（例如工坊常驻补给的绒球草）：背包 UI 的数量显示为 ∞。")]
        public bool infiniteCount;

        [Tooltip("静置在桌面上时是否自动收回背包。草药需要留在桌面等玩家拿去研磨，默认关。")]
        public bool returnToBackpackWhenResting = false;

        [Header("视觉")]
        public GameObject herbVisual;
        public GameObject ballVisual;
        [Tooltip("研磨状态模型（在研磨钵里时显示）；为空则沿用 herbVisual。")]
        public GameObject grindVisual;
        [Tooltip("药泥模型相对原始大小的倍数。")]
        public float pasteScale = 2f;
        private Vector3 grindBaseScale;
        private bool hasGrindBaseScale;

        public string DisplayName => displayName;
        public BackpackCategory Category => BackpackCategory.Herb;
        public XRGrabInteractable Grab => grab;
        public Rigidbody Body => rb;

        /// <summary>是否已经研磨成"药泥"。放进钵里不会自动为 true，要搅动才变。</summary>
        public bool IsPaste { get; private set; }

        private XRGrabInteractable grab;
        private Rigidbody rb;
        private Collider col;
        private float restTimer;
        private PotionLabManager manager;
        private string herbDisplayName;

        private PotionLabManager Manager
        {
            get
            {
                if (manager == null) manager = PotionLabManager.Instance;
                return manager;
            }
        }

        private void Awake()
        {
            grab = GetComponent<XRGrabInteractable>();
            rb = GetComponent<Rigidbody>();
            col = GetComponent<Collider>();

            grab.movementType = XRBaseInteractable.MovementType.VelocityTracking;
            grab.throwOnDetach = true;
            grab.throwSmoothingDuration = 0.1f;
            grab.throwVelocityScale = 1.2f;

            grab.selectEntered.AddListener(OnSelectEntered);
            grab.selectExited.AddListener(OnSelectExited);

            if (Current.IsZero()) Current.CopyFrom(Base);
            UpdateVisual();
        }

        private void OnDestroy()
        {
            if (grab != null)
            {
                grab.selectEntered.RemoveListener(OnSelectEntered);
                grab.selectExited.RemoveListener(OnSelectExited);
            }
        }

        private void OnSelectEntered(SelectEnterEventArgs args)
        {
            // 抓住研磨钵里的素材 → 离开钵体：磨成药的变素材球，没磨过的仍是草药。
            if (State == IngredientState.InMortar)
            {
                var mortar = Manager != null ? Manager.Mortar : null;
                if (mortar != null) mortar.ReleaseFromMortar(this);
            }
            State = IngredientState.Held;
            restTimer = 0f;
        }

        private void OnSelectExited(SelectExitEventArgs args)
        {
            if (State == IngredientState.Held)
                State = IngredientState.InFlight;
            restTimer = 0f;

            // 松手后立即恢复物理：XR 抓取在抓取瞬间记下"抓之前是运动学"（钵内素材），
            // 松手时会把它还原成运动学，表现为素材球冻在半空、扔不出去
            //（还会报 Cannot throw a kinematic Rigidbody）。这里在退出选择后修正回来。
            if (State == IngredientState.InFlight) SetPhysicsActive(true);
        }

        private void Update()
        {
            if (State != IngredientState.InFlight) return;

            // 掉出桌面（无地面）→ 回背包。
            if (transform.position.y < 0.1f)
            {
                ReturnToBackpack();
                return;
            }

            // 静置在桌面约 0.4s → 视为"丢在桌面"，回背包。
            // 草药要求留在桌面等待研磨，因此默认不回收（可在 Inspector 打开）。
            if (!returnToBackpackWhenResting) return;

            if (rb != null && rb.velocity.magnitude < 0.15f)
            {
                restTimer += Time.deltaTime;
                if (restTimer > 0.4f) ReturnToBackpack();
            }
            else restTimer = 0f;
        }

        public void ReturnToBackpack()
        {
            if (State == IngredientState.InBackpack) return;
            State = IngredientState.InBackpack;
            if (Manager != null && Manager.Backpack != null) Manager.Backpack.Store(this);
            else OnEnterBackpack();
        }

        public void OnEnterBackpack()
        {
            State = IngredientState.InBackpack;
            SetPhysicsActive(false);
            if (grab != null) grab.enabled = false;
            if (herbVisual != null) herbVisual.SetActive(false);
            if (ballVisual != null) ballVisual.SetActive(false);
            if (grindVisual != null) grindVisual.SetActive(false);
        }

        public void OnLeaveBackpack()
        {
            SetPhysicsActive(true);
            if (grab != null) grab.enabled = true;
            UpdateVisual();
        }

        /// <summary>放置到桌面某点，恢复可抓取。</summary>
        public void SpawnAt(Vector3 position)
        {
            transform.position = position;
            transform.rotation = Quaternion.identity;
            State = IngredientState.OnTable;
            SetPhysicsActive(true);
            if (grab != null) grab.enabled = true;
            if (rb != null) { rb.velocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
            UpdateVisual();
        }

        public void BecomeBall()
        {
            RememberHerbName();
            IsBall = true;
            IsPaste = false;
            displayName = "素材球";
            UpdateVisual();
            RefitColliderToVisual();
        }

        /// <summary>磨成药的草药恢复成草药（用于没研磨就把它抓出来的情况）。</summary>
        public void LeaveMortarAsHerb()
        {
            IsPaste = false;
            IsBall = false;
            if (!string.IsNullOrEmpty(herbDisplayName)) displayName = herbDisplayName;
            UpdateVisual();
            RefitColliderToVisual();
        }

        /// <summary>进入研磨钵：停在给定锚点（钵内底面）上，并保持草药外观。</summary>
        public void EnterMortar(Vector3 anchor, float lift)
        {
            State = IngredientState.InMortar;
            IsPaste = false;
            // 先清速度再切运动学，避免给运动学刚体写速度的警告。
            if (rb != null) { rb.velocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
            // 钵内素材必须保留碰撞体，否则射线打不中，无法再把它抓出来变成素材球。
            SetPhysicsActive(false, true);
            UpdateVisual();
            PlaceAtMortarAnchor(anchor, lift);
        }

        /// <summary>切换草药 / 药泥模型（由研磨钵在搅够时间后调用）。</summary>
        public void SetMortarPaste(bool paste)
        {
            if (IsPaste == paste) return;
            IsPaste = paste;
            UpdateVisual();
            RefitColliderToVisual();
            // 换成药泥模型后轴心/尺寸都变了，按原锚点重新贴一次钵底，避免穿模。
            if (State == IngredientState.InMortar && hasMortarAnchor)
                PlaceAtMortarAnchor(mortarAnchor, mortarLift);
        }

        /// <summary>
        /// 把当前显示的模型摆到钵内底面上：根节点的位置按"显示模型包围盒的底面"
        /// 反推，这样无论草药还是药泥（两者模型大小、轴心不同）都不会悬空。
        /// </summary>
        private Vector3 mortarAnchor;
        private float mortarLift;
        private bool hasMortarAnchor;

        public void PlaceAtMortarAnchor(Vector3 anchor, float lift)
        {
            mortarAnchor = anchor;
            mortarLift = lift;
            hasMortarAnchor = true;
            var t = transform;
            t.rotation = Quaternion.identity;
            t.position = new Vector3(anchor.x, anchor.y + lift, anchor.z);

            Bounds? bounds = ActiveVisualBounds();
            if (bounds.HasValue)
            {
                float deltaY = (anchor.y + lift) - bounds.Value.min.y;
                t.position += Vector3.up * deltaY;
            }

            RefitColliderToVisual();
        }

        /// <summary>
        /// 抓住钵内素材时先调用：保留碰撞体并清掉速度，方便随后被 XR 抓取接管。
        /// 刚体的运动学状态在松手事件里统一恢复（见 <see cref="OnSelectExited"/>）。
        /// </summary>
        public void PrepareForGrab()
        {
            if (col != null) col.enabled = true;
            if (rb != null && !rb.isKinematic) { rb.velocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
        }

        public void EnterVat()
        {
            State = IngredientState.InVat;
            SetPhysicsActive(false);
            if (grab != null) grab.enabled = false;
            if (herbVisual != null) herbVisual.SetActive(false);
            if (ballVisual != null) ballVisual.SetActive(false);
            if (grindVisual != null) grindVisual.SetActive(false);
        }

        /// <summary>
        /// 启用 / 停用物理模拟。keepCollider 为 true 时保留碰撞体，
        /// 让物体仍能被射线命中（钵内素材需要被再次抓取）。
        /// </summary>
        public void SetPhysicsActive(bool active, bool keepCollider = false)
        {
            if (rb != null)
            {
                rb.isKinematic = !active;
                rb.useGravity = active;
            }
            if (col != null) col.enabled = active || keepCollider;
        }

        private void UpdateVisual()
        {
            bool inMortar = State == IngredientState.InMortar;
            bool showPaste = inMortar && IsPaste && grindVisual != null;
            if (herbVisual != null) herbVisual.SetActive(!IsBall && !showPaste);
            if (grindVisual != null)
            {
                if (!hasGrindBaseScale) { grindBaseScale = grindVisual.transform.localScale; hasGrindBaseScale = true; }
                grindVisual.transform.localScale = showPaste ? grindBaseScale * pasteScale : grindBaseScale;
                grindVisual.SetActive(!IsBall && showPaste);
            }
            if (ballVisual != null) ballVisual.SetActive(IsBall);
        }

        /// <summary>按当前真正显示的模型重新拟合抓取碰撞盒，保证药泥 / 素材球也能被射线抓到。</summary>
        private void RefitColliderToVisual()
        {
            if (!(col is BoxCollider box)) return;
            Bounds? bounds = ActiveVisualBounds();
            if (!bounds.HasValue) return;

            var t = transform;
            Vector3 worldSize = bounds.Value.size;
            Vector3 scale = t.lossyScale;
            box.center = t.InverseTransformPoint(bounds.Value.center);
            box.size = new Vector3(
                worldSize.x / Mathf.Max(Mathf.Abs(scale.x), 1e-5f),
                worldSize.y / Mathf.Max(Mathf.Abs(scale.y), 1e-5f),
                worldSize.z / Mathf.Max(Mathf.Abs(scale.z), 1e-5f));
            // 留一点余量，射线 / 手势更容易命中。
            box.size += Vector3.one * 0.006f;
            // 水平方向只比模型略大一点点（0.13m，原来 0.24m 会互相顶开桌面上的相邻草药）；
            // 竖直方向不放大：碰撞盒顶面 = 模型顶面，否则堆叠时按碰撞盒顶摆放会悬空 6cm。
            const float minHorizontalWorld = 0.13f;
            box.size = new Vector3(
                Mathf.Max(box.size.x, minHorizontalWorld / Mathf.Max(Mathf.Abs(scale.x), 1e-5f)),
                box.size.y,
                Mathf.Max(box.size.z, minHorizontalWorld / Mathf.Max(Mathf.Abs(scale.z), 1e-5f)));
        }

        /// <summary>当前处于激活状态的可视模型包围盒（世界空间）。</summary>
        private Bounds? ActiveVisualBounds()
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
            return has ? bounds : (Bounds?)null;
        }

        private void RememberHerbName()
        {
            if (string.IsNullOrEmpty(herbDisplayName) && !string.IsNullOrEmpty(displayName) && displayName != "素材球")
                herbDisplayName = displayName;
        }
    }
}
