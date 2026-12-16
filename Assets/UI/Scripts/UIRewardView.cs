using PotionLab;
using PotionShop;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PotionLab.UI
{
    /// <summary>
    /// 奖励弹窗（UIReward 预制体）：
    ///  - 收获草药 / 生成魔药：标题图显示「恭喜获得」（ui_reward_text）；
    ///  - 首次解锁新动物图鉴：标题图换成「解锁新图鉴」（ui_reward_new）；
    ///  - Panel_goods 显示名字 / 品质，Panel_3d_effect 渲染对应的 3D 模型（草药模型 / 药水瓶 / 动物）。
    /// 由 <see cref="UIBagBootstrap"/> 在场景加载时自动生成，点击返回或超时后收起。
    /// </summary>
    public class UIRewardView : MonoBehaviour
    {
        [Header("引用")]
        public Canvas canvas;
        [Tooltip("Image_text：标题图，恭喜获得 / 解锁新图鉴")]
        public Image titleImage;
        [Tooltip("Panel_goods：名字 / 品质 / 边框")]
        public UIBagSlotView goodsSlot;
        [Tooltip("Panel_3d_effect：3D 模型预览")]
        public UIBagItemPreview preview;
        public Button backButton;

        [Header("标题图")]
        [Tooltip("普通奖励：ui_reward_text（恭喜获得）")]
        public Sprite rewardSprite;
        [Tooltip("解锁新动物：ui_reward_new（解锁新图鉴）")]
        public Sprite unlockSprite;

        [Header("摆放")]
        [Tooltip("世界空间画布的缩放；1048x597 的界面大约 1.15m x 0.66m")]
        public float worldScale = 0.0011f;
        [Tooltip("出现在相机前方多远")]
        public float distance = 1.15f;
        public Vector3 offset = new Vector3(0f, -0.04f, 0f);
        [Tooltip("自动收起时间（秒）；0 = 不自动收")]
        public float autoHideSeconds = 3.2f;

        [Header("生成魔药：固定在缸体正上方")]
        [Tooltip("相对缸体顶部的偏移（米）。x/z=0 时就是正上方。")]
        public Vector3 vatOffset = new Vector3(0f, 0.42f, 0f);

        public static UIRewardView Instance { get; private set; }

        public bool IsShowing { get; private set; }

        private float hideAt;
        private bool pinnedAboveVat;
        private Vector3 pinnedPosition;

        private void Awake()
        {
            Instance = this;

            if (canvas == null) canvas = GetComponentInChildren<Canvas>(true);
            if (canvas != null) canvas.worldCamera = Camera.main;

            if (titleImage == null && canvas != null)
            {
                var t = canvas.transform.Find("Image_bg/Image_text");
                if (t != null) titleImage = t.GetComponent<Image>();
            }
            if (goodsSlot == null && canvas != null)
            {
                var t = canvas.transform.Find("Panel_goods");
                if (t != null) goodsSlot = t.GetComponent<UIBagSlotView>();
            }
            if (preview == null && canvas != null)
            {
                var t = canvas.transform.Find("Panel_goods/Panel_3d_effect");
                if (t != null) preview = t.GetComponent<UIBagItemPreview>();
            }
            if (backButton == null && canvas != null)
            {
                var t = canvas.transform.Find("Button_back");
                if (t != null) backButton = t.GetComponent<Button>();
            }

            if (backButton != null)
            {
                backButton.onClick.RemoveListener(Hide);
                backButton.onClick.AddListener(Hide);
            }

            Hide();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (IsShowing && hideAt > 0f && Time.time >= hideAt) Hide();
            if (IsShowing && pinnedAboveVat) MaintainPinned();
        }

        // ── 三种奖励 ────────────────────────────────────────────

        /// <summary>收获草药：恭喜获得 + 该草药的成熟模型。</summary>
        public void ShowHerb(string herbId)
        {
            var table = ItemTable.Load();
            var def = table != null ? table.Get(herbId) : null;
            if (def == null) return;

            var model = def.models != null ? def.models.mature : null;
            Show(false, def.DisplayName, def.quality, null, model);
        }

        /// <summary>生成魔药：恭喜获得 + 药水瓶模型。</summary>
        public void ShowPotion(PotionBottle bottle)
        {
            if (bottle == null) return;
            // 制作魔药的奖励弹窗：位置固定在缸体正上方，不跟着头显走。
            Show(false, bottle.DisplayName, bottle.quality, bottle, null, true);
        }

        /// <summary>解锁新动物：标题换成「解锁新图鉴」+ 动物模型。</summary>
        public void ShowAnimal(ShopAnimalCatalog.Entry animal, GameObject animalModel)
        {
            if (animal == null) return;
            Show(true, animal.DisplayName, animal.quality, null, animalModel != null ? animalModel : animal.prefab);
        }

        // ── 显示 / 隐藏 ─────────────────────────────────────────

        private void Show(bool unlock, string displayName, int quality, IStorable item, GameObject modelPrefab, bool pinAboveVat = false)
        {
            if (titleImage != null)
            {
                var sprite = unlock ? unlockSprite : rewardSprite;
                if (sprite != null) titleImage.sprite = sprite;
            }

            if (goodsSlot != null)
                goodsSlot.SetItem(displayName, Mathf.Clamp(quality, 1, 5), 1, null);

            if (preview != null)
            {
                if (modelPrefab != null) preview.ShowPrefab(modelPrefab);
                else preview.Show(item);
            }

            if (canvas != null)
            {
                canvas.transform.localScale = Vector3.one * Mathf.Max(0.0001f, worldScale);
                pinnedAboveVat = pinAboveVat && TryGetVatAnchor(out pinnedPosition);
                if (pinnedAboveVat)
                {
                    canvas.transform.position = pinnedPosition;
                    FaceCamera();
                }
                else
                {
                    PlaceInFrontOfCamera();
                }

                canvas.worldCamera = Camera.main;
                canvas.gameObject.SetActive(true);
            }
            else
            {
                pinnedAboveVat = false;
            }

            IsShowing = true;
            hideAt = autoHideSeconds > 0f ? Time.time + autoHideSeconds : 0f;
        }

        public void Hide()
        {
            IsShowing = false;
            hideAt = 0f;
            if (canvas != null) canvas.gameObject.SetActive(false);
        }

        private void PlaceInFrontOfCamera()
        {
            var cam = Camera.main;
            if (cam == null || canvas == null) return;

            canvas.transform.localScale = Vector3.one * Mathf.Max(0.0001f, worldScale);

            var t = canvas.transform;
            t.position = cam.transform.position
                         + cam.transform.forward * distance
                         + cam.transform.up * offset.y
                         + cam.transform.right * offset.x;
            t.rotation = Quaternion.LookRotation(t.position - cam.transform.position, Vector3.up);
        }

        /// <summary>固定在缸体正上方时保持位置不变，只转向相机。</summary>
        private void MaintainPinned()
        {
            if (canvas == null) return;
            canvas.transform.position = pinnedPosition;
            FaceCamera();
        }

        private void FaceCamera()
        {
            var cam = Camera.main;
            if (cam == null || canvas == null) return;
            var t = canvas.transform;
            t.rotation = Quaternion.LookRotation(t.position - cam.transform.position, Vector3.up);
        }

        /// <summary>缸体顶部中心（用网格包围盒，模型节点隐藏时也能算）。</summary>
        private bool TryGetVatAnchor(out Vector3 anchor)
        {
            anchor = Vector3.zero;
            var manager = PotionLabManager.Instance;
            var vat = manager != null ? manager.Vat : null;
            if (vat == null) return false;

            bool has = false;
            Bounds b = default;
            var filters = vat.GetComponentsInChildren<MeshFilter>(true);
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

            Vector3 top = has ? new Vector3(b.center.x, b.max.y, b.center.z) : vat.transform.position;
            anchor = top + vatOffset;
            return true;
        }
    }
}
