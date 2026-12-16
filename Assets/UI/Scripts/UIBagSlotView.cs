using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PotionLab.UI
{
    /// <summary>
    /// 背包格子视图：根据道具品质切换 Image_frame 的边框贴图，并显示数量（∞ = 无限）。
    /// 品质按 <see cref="ItemTable.ItemDefinition.quality"/> 取 1–5（数字越大越稀有）：
    /// 1 普通（绿）/ 2 优秀（蓝）/ 3 精英（紫）/ 4 史诗（橙）/ 5 传说（红）。
    /// </summary>
    public class UIBagSlotView : MonoBehaviour
    {
        public const string InfiniteSymbol = "∞";

        [Header("引用")]
        [Tooltip("Image_frame：边框，按品质换图")]
        public Image frame;
        [Tooltip("Image_icon_bg：格子底（可选）")]
        public Image iconBg;
        [Tooltip("图标（可选，当前预制体里还没有该节点时留空）")]
        public Image icon;
        [Tooltip("道具名字（可选）")]
        public TMP_Text nameText;
        [Tooltip("数量文本（Text (TMP)）：无限时显示 ∞")]
        public TMP_Text countText;
        [Tooltip("Panel_3d_effect 上的 3D 模型预览（可选）")]
        public UIBagItemPreview preview;


        /// <summary>新收录 / 新解锁的红点（贴在右上角）。</summary>
        public void SetNewDot(bool on)
        {
            RedDot.Set(transform, on);
        }

        [Header("品质边框（索引 = 品质等级）")]
        [Tooltip("0 普通 / 1 优秀 / 2 精英 / 3 史诗 / 4 传说，默认依次为绿 / 蓝 / 紫 / 橙 / 红")]
        public Sprite[] qualityFrames = new Sprite[5];

        [Header("编辑器预览")]
        [Tooltip("在编辑器里按 previewQuality / previewCount 显示，方便查看效果")]
        public bool previewInEditor = true;
        [Range(1, 5)] public int previewQuality = 1;
        [Min(1)] public int previewCount = 1;
        public bool previewInfinite;

        /// <summary>当前显示的道具品质（1–5；0 表示空格子）。</summary>
        public int Quality { get; private set; }

        /// <summary>格子里当前是否有道具。</summary>
        public bool HasItem { get; private set; }

        /// <summary>格子里当前显示的道具（用于 3D 模型预览）。</summary>
        public IStorable Item { get; private set; }

        private void OnValidate()
        {
            if (Application.isPlaying || !previewInEditor) return;
            if (frame != null) SetQuality(Mathf.Max(1, previewQuality));
            if (countText != null) SetCount(previewCount, previewInfinite);
        }

        /// <summary>按品质换 Image_frame 的图。越界会钳制到有效范围。</summary>
        public void SetQuality(int quality)
        {
            Quality = quality;
            if (frame == null || qualityFrames == null || qualityFrames.Length == 0) return;

            if (quality <= 0)
            {
                frame.enabled = false;
                return;
            }

            int index = Mathf.Clamp(quality - 1, 0, qualityFrames.Length - 1);
            var sprite = qualityFrames[index];
            if (sprite == null) return;

            frame.sprite = sprite;
            frame.enabled = true;
        }

        /// <summary>填充一个道具（不带无限数量，也不带 3D 模型）。</summary>
        public void SetItem(string displayName, int quality, int count = 1, Sprite iconSprite = null)
        {
            SetItem(null, displayName, quality, count, false, iconSprite);
        }

        /// <summary>填充一个道具（带无限数量，不带 3D 模型）。</summary>
        public void SetItem(string displayName, int quality, int count, bool infinite, Sprite iconSprite = null)
        {
            SetItem(null, displayName, quality, count, infinite, iconSprite);
        }

        /// <summary>填充一个道具：名字 / 品质 / 数量 / 是否无限 / 图标，并在 Panel_3d_effect 里渲染 3D 模型。</summary>
        public void SetItem(IStorable item, string displayName, int quality, int count, bool infinite, Sprite iconSprite = null)
        {
            Item = item;
            HasItem = true;
            SetQuality(quality);

            if (nameText != null) nameText.text = displayName ?? string.Empty;
            SetCount(count, infinite);

            if (icon != null)
            {
                icon.sprite = iconSprite;
                icon.enabled = iconSprite != null;
            }

            if (preview != null)
            {
                if (item != null) preview.Show(item);
                else preview.Hide();
            }
        }

        /// <summary>只更新数量：infinite 时显示 ∞。</summary>
        public void SetCount(int count, bool infinite)
        {
            if (countText == null) return;
            countText.text = infinite
                ? InfiniteSymbol
                : (count > 0 ? count.ToString() : string.Empty);
        }

        /// <summary>清空格子（隐藏品质边框、数量与 3D 模型）。</summary>
        public void SetEmpty()
        {
            HasItem = false;
            Item = null;
            if (nameText != null) nameText.text = string.Empty;
            if (countText != null) countText.text = string.Empty;
            if (icon != null) icon.enabled = false;
            if (frame != null) frame.enabled = false;
            if (preview != null) preview.Hide();
            Quality = 0;
        }

        /// <summary>按品质等级取对应边框贴图（供外部自行调用）。</summary>
        public Sprite FrameFor(int quality)
        {
            if (qualityFrames == null || qualityFrames.Length == 0) return null;
            return qualityFrames[Mathf.Clamp(quality - 1, 0, qualityFrames.Length - 1)];
        }
    }
}
