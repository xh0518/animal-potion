using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace PotionLab
{
    /// <summary>
    /// 世界空间六维雷达图。自建 Canvas + RadarGraphic + 六轴标签（名称+数值）。
    /// 常驻背景雷达与药瓶弹窗共用。SetLayers(黄, 淡紫, 蓝)；标签数值取主层（黄优先）。
    /// </summary>
    public class RadarChart : MonoBehaviour
    {
        [Tooltip("雷达世界半径（米）。")]
        public float radius = 0.25f;
        public bool showLabels = true;
        public bool faceCamera = true;

        [Header("六维底图（UIHandbookDetails 素材）")]
        [Tooltip("底图：ui_handbookdetails_3（Image_six_bg）")]
        public Sprite backgroundSprite;
        [Tooltip("线图：ui_handbookdetails_4（Image_six_line）")]
        public Sprite lineSprite;

        private static readonly float[] Angles = { 120f, 180f, 240f, 60f, 0f, 300f };

        private RadarGraphic graphic;
        private TextMeshProUGUI[] labels;
        private Transform canvasTransform;
        private Camera cam;
        private PotionAttributes primary = new PotionAttributes();

        private void Awake()
        {
            Build();
        }

        private void Build()
        {
            var canvasGo = new GameObject("RadarCanvas", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = Camera.main;
            var crt = canvasGo.GetComponent<RectTransform>();
            crt.sizeDelta = new Vector2(600f, 600f);
            canvasGo.transform.localScale = Vector3.one * (radius * 2f / 600f);
            canvasTransform = canvasGo.transform;

            // CanvasRenderer 必须显式声明：仅靠 RequireComponent 在构造函数路径下不会补齐，
            // 缺失时 OnPopulateMesh 的网格不会提交渲染。
            var gGo = new GameObject("Radar", typeof(RectTransform), typeof(CanvasRenderer), typeof(RadarGraphic));
            gGo.transform.SetParent(canvasGo.transform, false);
            var grt = gGo.GetComponent<RectTransform>();
            grt.anchorMin = Vector2.zero;
            grt.anchorMax = Vector2.one;
            grt.offsetMin = Vector2.zero;
            grt.offsetMax = Vector2.zero;
            graphic = gGo.GetComponent<RadarGraphic>();

            if (backgroundSprite != null || lineSprite != null)
            {
                // 用 UIHandbookDetails 的两张六维图替换程序化底图/网格，只保留数据多边形。
                graphic.drawGrid = false;
                graphic.drawBackground = false;
                var bg = MakeRadarImage(canvasGo.transform, "Image_six_bg", backgroundSprite);
                var line = MakeRadarImage(canvasGo.transform, "Image_six_line", lineSprite);
                if (bg != null) bg.transform.SetSiblingIndex(0);
                if (line != null) line.transform.SetSiblingIndex(1);
                gGo.transform.SetSiblingIndex(2);
            }

            labels = new TextMeshProUGUI[6];
            float maxRpx = 600f * 0.40f;
            for (int i = 0; i < 6; i++)
            {
                float a = Angles[i] * Mathf.Deg2Rad;
                Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                labels[i] = MakeLabel(canvasGo.transform, "Axis" + i, dir * (maxRpx * 1.22f));
            }
            RefreshLabels();
        }

        private TextMeshProUGUI MakeLabel(Transform parent, string name, Vector2 pos)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(160f, 90f);
            rt.anchoredPosition = pos;
            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.fontSize = 44f;
            tmp.alignment = TextAlignmentOptions.Center;
            // 用带中文的回退字体（NotoSansSC），保证汉字和描边生效；先设字体再设描边，
            // 否则切换字体会把描边材质属性重置。
            TMP_FontAsset font = TMP_Settings.defaultFontAsset;
            if (TMP_Settings.fallbackFontAssets != null && TMP_Settings.fallbackFontAssets.Count > 0
                && TMP_Settings.fallbackFontAssets[0] != null)
                font = TMP_Settings.fallbackFontAssets[0];
            if (font != null) tmp.font = font;
            // 白字 + 黑描边：雷达悬在杂乱场景前，深色字完全看不清。
            tmp.color = Color.white;
            tmp.outlineColor = Color.black;
            tmp.outlineWidth = 0.25f;
            tmp.raycastTarget = false;
            return tmp;
        }

        private Image MakeRadarImage(Transform parent, string name, Sprite sprite)
        {
            if (sprite == null) return null;
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(536f, 466f);
            rt.anchoredPosition = Vector2.zero;
            var img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.preserveAspect = true;
            img.raycastTarget = false;
            return img;
        }

        public void SetLayers(PotionAttributes yellow, PotionAttributes purple, PotionAttributes blue)
        {
            if (graphic != null) graphic.SetData(yellow, purple, blue);
            primary = (yellow != null && !yellow.IsZero()) ? yellow
                    : (purple != null && !purple.IsZero()) ? purple
                    : new PotionAttributes();
            RefreshLabels();
        }

        private void RefreshLabels()
        {
            if (labels == null) return;
            for (int i = 0; i < 6; i++)
            {
                if (labels[i] == null) continue;
                labels[i].gameObject.SetActive(showLabels);
                labels[i].text = PotionAttributes.AxisNames[i] + "\n" + primary.Format(i);
            }
        }

        private void Update()
        {
            if (!faceCamera || canvasTransform == null) return;
            if (cam == null) cam = Camera.main;
            if (cam == null) return;
            Vector3 dir = canvasTransform.position - cam.transform.position;
            if (dir.sqrMagnitude > 0.0001f)
                canvasTransform.rotation = Quaternion.LookRotation(dir);
        }
    }
}