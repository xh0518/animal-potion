using System.Collections.Generic;
using PotionLab;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace PotionLab.UI
{
    /// <summary>
    /// 图鉴详情界面（UIHandbookDetails 预制体）：
    ///  - Panel_platform_3d_effect：展示台 3D 模型（Assets/.../Platform.obj，由 GLB 转换）；
    ///  - Panel_icon_3d_effect：植物 / 动物 / 魔药模型；
    ///  - Image_bg/Text (TMP)：模型名字（背景按类别：素材 ui_handbookdetails_1 / 动物 2 / 魔药 5）；
    ///  - Panel_line：六维雷达数值多边形（叠在 Image_six_line 的六轴底图上）。
    /// 由 <see cref="UIBagBootstrap"/> 自动生成（隐藏），图鉴里点击已解锁格子时打开；
    /// 背包里点击魔药 / 素材也能打开（见 <see cref="ShowItem"/>）。
    /// </summary>
    public class UIHandbookDetailView : MonoBehaviour
    {
        [Header("引用")]
        public Canvas canvas;
        public UIBagItemPreview platformPreview;
        public UIBagItemPreview iconPreview;
        public TMP_Text nameText;
        public RectTransform linePanel;
        public Button backButton;

        [Header("背景图（素材 / 动物 / 魔药）")]
        public Image bgImage;
        public Sprite plantBg;
        public Sprite animalBg;
        public Sprite potionBg;

        [Header("关联界面")]
        public UIHandbookView handbook;

        [Header("3D 台子")]
        public GameObject platformModel;

        [Header("摆放")]
        public float worldScale = 0.0010f;
        public float distance = 0.85f;
        public Vector3 offset = new Vector3(0f, -0.02f, 0f);

        [Tooltip("跟手时的缩放")]
        public float handScale = 0.00062f;

        public static UIHandbookDetailView Instance { get; private set; }

        private enum DetailKind { Plant, Animal, Potion }

        private UIRadarPolygon radar;
        private readonly List<TMP_Text> axisLabels = new List<TMP_Text>();
        private bool chartBuilt;
        private bool visible;
        private bool openedFromHandbook;
        private GameObject navHidden;

        private static readonly float[] AxisAngles = { 120f, 180f, 240f, 60f, 0f, 300f };

        /// <summary>给动植物模型加拖动旋转；台子不加，保持静态。</summary>
        private void WirePreviewDrag()
        {
            var go = iconPreview.gameObject;
            var rect = go.transform as RectTransform;
            var box = go.GetComponent<BoxCollider>();
            if (box == null) box = go.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 0f, -12f);
            box.size = new Vector3(rect != null ? rect.rect.width : 260f, rect != null ? rect.rect.height : 260f, 24f);

            var interactable = go.GetComponent<XRSimpleInteractable>();
            if (interactable == null) interactable = go.AddComponent<XRSimpleInteractable>();

            var drag = go.GetComponent<PreviewDragRotate>();
            if (drag == null) drag = go.AddComponent<PreviewDragRotate>();
            drag.preview = iconPreview;
            interactable.selectEntered.AddListener(drag.OnSelectEntered);
            interactable.selectExited.AddListener(drag.OnSelectExited);
        }
        private void Awake()
        {
            Instance = this;

            if (canvas == null) canvas = GetComponentInChildren<Canvas>(true);
            if (canvas != null) canvas.worldCamera = Camera.main;

            if (platformPreview == null && canvas != null)
            {
                var t = canvas.transform.Find("Panel_platform_3d_effect");
                if (t != null) platformPreview = t.GetComponent<UIBagItemPreview>();
            }
            if (platformPreview != null) platformPreview.animate = false; // 台子固定，不跟模型旋转
            if (iconPreview == null && canvas != null)
            {
                var t = canvas.transform.Find("Panel_icon_3d_effect");
                if (t != null) iconPreview = t.GetComponent<UIBagItemPreview>();
            }

            if (iconPreview != null) WirePreviewDrag();
            if (nameText == null && canvas != null)
            {
                var t = canvas.transform.Find("Image_bg/Text (TMP)");
                if (t != null) nameText = t.GetComponent<TMP_Text>();
            }
            if (linePanel == null && canvas != null)
            {
                var t = canvas.transform.Find("Image_six_bg/Panel_line");
                if (t != null) linePanel = t as RectTransform;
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

            HideImmediate();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        // ── 图鉴里打开（植物 / 动物）────────────────────────────

        public void Show(string displayName, int quality, GameObject model, PotionAttributes attributes, bool isAnimal, Material modelMaterial = null)
        {
            ShowCore(displayName, quality, null, model,
                isAnimal ? DetailKind.Animal : DetailKind.Plant, attributes, modelMaterial, true);
        }

        // ── 背包里打开：魔药 / 素材 ─────────────────────────────

        /// <summary>
        /// 从背包打开某个道具的图鉴详情：
        ///  - 魔药：名字背景用 potionBg（ui_handbookdetails_5），3D 预览用药瓶本身；
        ///  - 素材（草药 / 研磨状态 / 素材球）：名字背景用 plantBg（ui_handbookdetails_1），
        ///    模型按当前状态取「草药 / 药泥 / 素材球」。
        /// </summary>
        public void ShowItem(IStorable item)
        {
            if (item == null) return;

            // 从背包点开的详情：先把背包界面关掉，否则 UIBag 会挡住详情面板。
            CloseBagUi();

            if (item is PotionBottle bottle)
            {
                ShowCore(bottle.DisplayName, Mathf.Clamp(bottle.quality, 1, 5), bottle, null,
                    DetailKind.Potion, bottle.Attributes, null, false);
                return;
            }

            if (item is IngredientItem herb)
            {
                var table = ItemTable.Load();
                var def = table != null ? table.Get(herb.herbId) : null;

                int quality = def != null ? def.quality : 1;
                string display = def != null ? def.DisplayName : herb.DisplayName;
                PotionAttributes attributes = def != null ? def.ground : herb.Current;

                GameObject model = null;
                if (def != null && def.models != null)
                {
                    if (herb.IsBall) model = def.models.ball;
                    else if (herb.IsPaste) model = def.models.grind;
                    else model = def.models.mature;
                }

                ShowCore(display, quality, null, model, DetailKind.Plant, attributes, null, false);
            }
        }

        /// <summary>关掉所有打开的背包页面（含 UIBagView 的 UIBagDisplay），不影响主菜单/设置页。</summary>
        private static void CloseBagUi()
        {
            var displays = FindObjectsOfType<UIBagDisplay>(true);
            for (int i = 0; i < displays.Length; i++)
            {
                var d = displays[i];
                if (d == null || !d.IsOpen) continue;
                if (d.GetComponentInChildren<UIBagView>(true) == null) continue;
                d.SetOpen(false);
            }
        }

        private void ShowCore(string displayName, int quality, IStorable item, GameObject model,
            DetailKind kind, PotionAttributes attributes, Material modelMaterial, bool fromHandbook)
        {
            visible = true;
            openedFromHandbook = fromHandbook;

            if (nameText != null) nameText.text = displayName;

            if (bgImage != null)
            {
                var sprite = kind == DetailKind.Animal ? animalBg
                           : kind == DetailKind.Potion ? potionBg
                           : plantBg;
                if (sprite != null) bgImage.sprite = sprite;
            }

            if (handbook == null) handbook = FindObjectOfType<UIHandbookView>(true);
            if (fromHandbook && handbook != null) handbook.Hide();

            // 详情打开时收起场景入口，避免挡住六维面板。
            if (navHidden == null)
            {
                navHidden = GameObject.Find("SceneNavigator");
                if (navHidden != null) navHidden.SetActive(false);
            }

            if (platformPreview != null) platformPreview.ShowPrefab(platformModel);
            if (iconPreview != null)
            {
                if (item != null) iconPreview.Show(item);
                else iconPreview.ShowPrefab(model, modelMaterial);
            }

            BuildChart();
            if (radar != null) radar.SetData(attributes);
            UpdateAxisLabels(attributes);

            Place();
            if (canvas != null)
            {
                canvas.worldCamera = Camera.main;
                canvas.gameObject.SetActive(true);
            }
        }

        public void Hide()
        {
            if (canvas != null) canvas.gameObject.SetActive(false);
            if (!visible) return;
            visible = false;

            // 从图鉴点进来的：返回图鉴；从背包点进来的：直接关闭。
            if (openedFromHandbook && handbook != null) handbook.Show();
            else if (navHidden != null) navHidden.SetActive(true);
            navHidden = null;
            openedFromHandbook = false;
        }

        /// <summary>松手关闭全部界面时用：直接收起，不回到图鉴。</summary>
        public void HideImmediate()
        {
            visible = false;
            openedFromHandbook = false;
            if (canvas != null) canvas.gameObject.SetActive(false);
            if (navHidden != null) { navHidden.SetActive(true); navHidden = null; }
        }

        // ── 六维 ────────────────────────────────────────────────

        private void BuildChart()
        {
            if (chartBuilt || linePanel == null) return;
            chartBuilt = true;

            // Panel_line 原本是 100x100 的占位；撑满六边形底图。
            linePanel.anchorMin = new Vector2(0.5f, 0.5f);
            linePanel.anchorMax = new Vector2(0.5f, 0.5f);
            linePanel.pivot = new Vector2(0.5f, 0.5f);
            linePanel.anchoredPosition = Vector2.zero;
            linePanel.sizeDelta = new Vector2(536f, 466f);

            var go = new GameObject("Panel_line_radar", typeof(RectTransform), typeof(CanvasRenderer), typeof(UIRadarPolygon));
            go.transform.SetParent(linePanel, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            radar = go.GetComponent<UIRadarPolygon>();

            var font = nameText != null ? nameText.font : null;
            if (font == null) font = TMP_Settings.defaultFontAsset;

            float radius = Mathf.Min(536f, 466f) * 0.42f;
            for (int i = 0; i < 6; i++)
            {
                var labelGo = new GameObject("Axis_" + i, typeof(RectTransform), typeof(CanvasRenderer));
                labelGo.transform.SetParent(linePanel, false);
                var lrt = (RectTransform)labelGo.transform;
                lrt.anchorMin = lrt.anchorMax = new Vector2(0.5f, 0.5f);
                lrt.pivot = new Vector2(0.5f, 0.5f);
                lrt.sizeDelta = new Vector2(120f, 28f);

                float a = AxisAngles[i] * Mathf.Deg2Rad;
                lrt.anchoredPosition = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;

                var label = labelGo.AddComponent<TextMeshProUGUI>();
                label.font = font;
                label.fontSize = 20f;
                label.alignment = TextAlignmentOptions.Center;
                label.color = new Color(0.35f, 0.18f, 0.06f, 1f);
                label.text = string.Empty;
                axisLabels.Add(label);
            }
        }

        private void UpdateAxisLabels(PotionAttributes attributes)
        {
            if (attributes == null) return;
            for (int i = 0; i < axisLabels.Count; i++)
            {
                string axisName = i < PotionAttributes.AxisNames.Length ? PotionAttributes.AxisNames[i] : ("轴" + i);
                axisLabels[i].text = axisName + " " + attributes[i].ToString("0.#");
            }
        }

        // ── 摆放 ────────────────────────────────────────────────

        private void Place()
        {
            if (canvas == null) return;
            HandPanelPlacement.Place(canvas.transform, worldScale, handScale, distance, offset);
        }
    }
}
