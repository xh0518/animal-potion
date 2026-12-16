using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace PotionLab
{
    /// <summary>
    /// 生成的药水。注视（hover）或拿取（select）时瓶体正上方显示六维雷达+数值；
    /// 松手回到展示格。可被展示区挪回背包（IStorable）。
    /// </summary>
    [RequireComponent(typeof(XRGrabInteractable))]
    [RequireComponent(typeof(Rigidbody))]
    public class PotionBottle : MonoBehaviour, IStorable
    {
        public PotionAttributes Attributes = new PotionAttributes();
        public string displayName = "药水";
        public int SlotIndex = -1;

        [Tooltip("新制作、还没在背包里点开看过的魔药（种植/工坊红点用，运行时不存档）。")]
        [System.NonSerialized] public bool isNew;

        [Header("品质（按六维自动计算，1–5）")]
        [Range(1, 5)] public int quality = 1;

        /// <summary>品质标签：「品质3」。</summary>
        public string QualityLabel => PotionQuality.Label(quality);

        [Header("六维瓶身外观")]
        [Tooltip("六维最高项决定瓶身；留空时自动从子物体找")]
        public PotionBottleSkin skin;

        [Header("弹窗雷达")]
        public float radarHeight = 0.30f;
        public float radarRadius = 0.12f;

        [Header("松手行为")]
        [Tooltip("松手后是否自动回到记录的展示格。售卖场景由 ShopBottle 接管归位/交付，改成 false。")]
        public bool snapBackOnRelease = true;

        /// <summary>松手时触发（在任何归位逻辑之前），供场景侧接管后续处理。</summary>
        public event System.Action<PotionBottle> Released;

        public string DisplayName => displayName;
        public BackpackCategory Category => BackpackCategory.Prop;

        private XRGrabInteractable grab;
        private Rigidbody rb;
        private Collider col;
        private RadarChart popupRadar;
        private GameObject radarRoot;
        private bool grabbed;
        private Vector3 slotPosition;
        private bool hasSlot;

        private void Awake()
        {
            grab = GetComponent<XRGrabInteractable>();
            rb = GetComponent<Rigidbody>();
            col = GetComponent<Collider>();
            grab.movementType = XRBaseInteractable.MovementType.VelocityTracking;
            grab.throwOnDetach = false;
            grab.selectEntered.AddListener(OnSelect);
            grab.selectExited.AddListener(OnDeselect);
            grab.hoverEntered.AddListener(OnHoverEnter);
            grab.hoverExited.AddListener(OnHoverExit);
            if (skin == null) skin = GetComponentInChildren<PotionBottleSkin>(true);
            if (skin != null) skin.Apply(Attributes);
            BuildRadar();
            SetRadarVisible(false);
            RefreshQuality();
        }

        private void OnDestroy()
        {
            if (grab == null) return;
            grab.selectEntered.RemoveListener(OnSelect);
            grab.selectExited.RemoveListener(OnDeselect);
            grab.hoverEntered.RemoveListener(OnHoverEnter);
            grab.hoverExited.RemoveListener(OnHoverExit);
        }

        public void SetAttributes(PotionAttributes attrs)
        {
            Attributes.CopyFrom(attrs);
            RefreshQuality();
            if (skin == null) skin = GetComponentInChildren<PotionBottleSkin>(true);
            if (skin != null) skin.Apply(Attributes);
            if (popupRadar != null) popupRadar.SetLayers(Attributes, null, null);
        }

        /// <summary>按六维总和重新计算品质（0:0:0:0:0:0 → 1，9:9:9:9:9:9 → 5）。</summary>
        public void RefreshQuality()
        {
            quality = PotionQuality.Of(Attributes);
        }

        private void BuildRadar()
        {
            radarRoot = new GameObject("PopupRadar");
            radarRoot.transform.SetParent(transform, false);
            radarRoot.transform.localPosition = new Vector3(0f, radarHeight, 0f);
            popupRadar = radarRoot.AddComponent<RadarChart>();
            popupRadar.radius = radarRadius;
            popupRadar.SetLayers(Attributes, null, null);
        }

        /// <summary>投掷瞄准期间临时屏蔽弹窗雷达（任何 hover/select 都不再显示）。</summary>
        public bool SuppressRadar { get; set; }

        /// <summary>显示/隐藏瓶上方的六维弹窗（投掷预览期间会临时隐藏，避免挡住抛物线）。</summary>
        public void SetRadarVisible(bool v)
        {
            if (radarRoot != null) radarRoot.SetActive(v && !SuppressRadar);
        }

        private void OnHoverEnter(HoverEnterEventArgs args) => SetRadarVisible(true);

        private void OnHoverExit(HoverExitEventArgs args)
        {
            if (!grabbed) SetRadarVisible(false);
        }

        private void OnSelect(SelectEnterEventArgs args)
        {
            grabbed = true;
            SetRadarVisible(true);
        }

        private void OnDeselect(SelectExitEventArgs args)
        {
            grabbed = false;
            SetRadarVisible(false);
            Released?.Invoke(this);
            if (snapBackOnRelease && hasSlot) transform.position = slotPosition;
        }

        /// <summary>由展示区调用，记录归属格以便松手回位。</summary>
        public void SetSlot(Vector3 position, int index)
        {
            slotPosition = position;
            SlotIndex = index;
            hasSlot = true;
        }

        public bool HasSlot => hasSlot;

        /// <summary>离开展示格（交付 / 回背包）时清掉归属记录，避免再次松手飞回旧位置。</summary>
        public void ClearSlot()
        {
            hasSlot = false;
            SlotIndex = -1;
        }

        public void OnEnterBackpack()
        {
            if (grab != null) grab.enabled = false;
            if (rb != null) rb.isKinematic = true;
            if (col != null) col.enabled = false;
            SetRadarVisible(false);
            foreach (var r in GetComponentsInChildren<Renderer>(true))
                if (r != null && (radarRoot == null || !r.transform.IsChildOf(radarRoot.transform)))
                    r.enabled = false;
        }

        public void OnLeaveBackpack()
        {
            if (grab != null) grab.enabled = true;
            if (rb != null) rb.isKinematic = false;
            if (col != null) col.enabled = true;
            foreach (var r in GetComponentsInChildren<Renderer>(true))
                if (r != null && (radarRoot == null || !r.transform.IsChildOf(radarRoot.transform)))
                    r.enabled = true;
        }
    }
}