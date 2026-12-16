using PotionLab;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FarmScene
{
    /// <summary>
    /// 植物头顶的成长状态条：阳光 / 水分两条进度 + 草药名 / 成长进度 / 成熟提示。
    /// 只负责画数值，朝向由 <see cref="FarmPlot"/> 每帧做 billboard。
    ///
    /// 成熟需求扩展时（温度、月光…），把新的满足度也传给 <see cref="Apply"/> 即可，
    /// 或在 FarmPlot 里换成多行文本组件。
    /// </summary>
    public class FarmPlotStatus : MonoBehaviour
    {
        [Header("引用")]
        public Canvas canvas;
        public Image sunFill;
        public Image waterFill;
        public TMP_Text sunLabel;
        public TMP_Text waterLabel;
        public TMP_Text statusLabel;

        [Header("外观")]
        public float barWidth = 180f;
        public Color sunColor = new Color(1f, 0.78f, 0.22f, 1f);
        public Color waterColor = new Color(0.36f, 0.72f, 1f, 1f);
        public Color matureColor = new Color(0.45f, 1f, 0.55f, 1f);

        /// <summary>品质颜色：1 绿 / 2 蓝 / 3 紫 / 4 橙 / 5 红。</summary>
        public static Color ColorForQuality(int quality) => PotionQuality.ColorOf(quality);

        /// <summary>兼容旧签名（只有阳光 / 水分）。</summary>
        public void Apply(float sun, float water, bool mature)
        {
            Apply(sun, water, Mathf.Min(sun, water), mature, null, 1, sun >= 0.999f, water >= 0.999f);
        }

        /// <summary>
        /// 刷新状态条。
        /// sun / water：阳光、水分原始值（0–1）；
        /// timeProgress：成长时间进度（0–1）；
        /// herbName / quality：当前种的草药与品质（1–5）。
        /// </summary>
        public void Apply(float sun, float water, float timeProgress, bool mature,
            string herbName, int quality, bool sunMet, bool waterMet)
        {
            SetFill(sunFill, sun);
            SetFill(waterFill, water);

            if (sunLabel != null) sunLabel.text = $"阳光 {Mathf.RoundToInt(sun * 100f)}%";
            if (waterLabel != null) waterLabel.text = $"水分 {Mathf.RoundToInt(water * 100f)}%";

            if (statusLabel == null) return;

            if (mature)
            {
                statusLabel.text = "成熟 · 可收割";
                statusLabel.color = matureColor;
                return;
            }

            float total = Mathf.Min(Mathf.Min(sunMet ? 1f : sun, waterMet ? 1f : water), timeProgress);
            string name = string.IsNullOrEmpty(herbName) ? "草药" : herbName;
            statusLabel.text = $"植物：成熟度{Mathf.RoundToInt(total * 100f)}%";
            statusLabel.color = ColorForQuality(quality);
        }

        private void SetFill(Image fill, float value)
        {
            if (fill == null) return;
            if (fill.type == Image.Type.Filled)
            {
                fill.fillAmount = Mathf.Clamp01(value);
                return;
            }
            var rect = fill.rectTransform;
            rect.sizeDelta = new Vector2(barWidth * Mathf.Clamp01(value), rect.sizeDelta.y);
        }

        public void SetVisible(bool visible)
        {
            if (gameObject.activeSelf != visible) gameObject.SetActive(visible);
        }
    }
}
