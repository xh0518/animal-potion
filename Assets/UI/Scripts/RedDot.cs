using UnityEngine;
using UnityEngine.UI;

namespace PotionLab.UI
{
    /// <summary>
    /// 新收录 / 新解锁的红点提示：默认贴在宿主（按钮 / 格子 / 卡片）的右上角。
    /// 图片：Resources/UI/red（Assets/UI/UIManual/red.png 的副本）。
    /// </summary>
    public static class RedDot
    {
        private static Sprite sprite;
        private static bool tried;

        public static Sprite Sprite
        {
            get
            {
                if (!tried)
                {
                    tried = true;
                    sprite = Resources.Load<Sprite>("UI/red");
                }
                return sprite;
            }
        }

        /// <summary>在 parent 上创建（或取到已有的）红点 Image；默认隐藏。</summary>
        public static Image Ensure(Transform parent, float size = 34f)
        {
            if (parent == null) return null;

            var existing = parent.Find("RedDot");
            if (existing != null) return existing.GetComponent<Image>();

            var go = new GameObject("RedDot", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);

            var rt = (RectTransform)go.transform;
            // 锚在右上角、轴心也在右上角：红点整个落在卡片范围内，不会被列表/视口裁掉半截。
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.sizeDelta = new Vector2(size, size);
            rt.anchoredPosition = new Vector2(-2f, -2f);

            var img = go.GetComponent<Image>();
            img.sprite = Sprite;
            img.preserveAspect = true;
            img.raycastTarget = false;

            go.SetActive(false);
            return img;
        }

        /// <summary>开关 parent 上的红点。</summary>
        public static void Set(Transform parent, bool on, float size = 34f)
        {
            var img = Ensure(parent, size);
            if (img != null && img.gameObject.activeSelf != on) img.gameObject.SetActive(on);
        }
    }
}
