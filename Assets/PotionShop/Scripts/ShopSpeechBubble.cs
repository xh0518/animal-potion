using TMPro;
using UnityEngine;

namespace PotionShop
{
    /// <summary>
    /// 客人旁边的气泡：世界空间 quad 贴图 + world-space Canvas 文字。
    /// 约定：quad / canvas 的 -Z 面朝相机（用 LookRotation(自己-相机) 让贴图不镜像，与背包面板同一套）。
    /// </summary>
    public class ShopSpeechBubble : MonoBehaviour
    {
        [Header("引用")]
        public Transform visual;
        public Canvas canvas;
        public TextMeshProUGUI label;

        [Header("跟随")]
        [Tooltip("气泡跟随的目标（客人根节点）。为空时用相机前上方兜底。")]
        public Transform follow;
        public Vector3 followOffset = new Vector3(-0.56f, 1.62f, -0.02f);
        public float followSharpness = 16f;

        [Header("外观")]
        public float bubbleSize = 0.70f;
        [Tooltip("气泡整体放大倍数：需求要写好几行，放大一点更好读。")]
        public float bubbleScale = 1.25f;
        public int fontSize = 34;

        private Camera cam;
        private float hideAt = -1f;
        private bool visible;
        private bool snapNext = true;

        private void Awake()
        {
            if (bubbleScale > 0f) transform.localScale = Vector3.one * bubbleScale;
            if (label != null)
            {
                label.fontSize = fontSize;
                label.enableWordWrapping = true;
                label.alignment = TextAlignmentOptions.Center;
                label.raycastTarget = false;
                if (TMP_Settings.defaultFontAsset != null) label.font = TMP_Settings.defaultFontAsset;
            }
            ApplyVisible(false);
        }

        public void SetFollow(Transform target, Vector3 offset)
        {
            follow = target;
            followOffset = offset;
        }

        /// <summary>显示一段文字；autoHideSeconds &gt; 0 时到点自动隐藏。</summary>
        public void SetText(string text, float autoHideSeconds = 0f)
        {
            if (!visible) snapNext = true;
            // 先把 label 激活再写文字：气泡隐藏时 label 被停用，停用状态下改 text
            // 有时不会立刻重建 TMP 网格，重新激活后会看到“气泡空着没字”。
            ApplyVisible(true);
            if (label != null)
            {
                EnsureFontFor(text);
                // 需求每多一行就缩小一点字号，保证「属性 ≥ 阈值」几行都完整显示在气泡里。
                int lineCount = 1;
                if (!string.IsNullOrEmpty(text)) lineCount += text.Split('\n').Length - 1;
                label.fontSize = lineCount <= 2 ? fontSize
                    : (lineCount == 3 ? Mathf.Min(fontSize, 34) : (lineCount == 4 ? Mathf.Min(fontSize, 30) : Mathf.Min(fontSize, 26)));
                label.text = text ?? string.Empty;
                label.SetAllDirty();
                label.ForceMeshUpdate(true, true);
                if (!string.IsNullOrEmpty(text) && label.textInfo != null && label.textInfo.characterCount == 0)
                    Debug.LogWarning("[ShopSpeechBubble] 气泡文字渲染为空（字体/字形缺失？）：" + text);
            }
            hideAt = autoHideSeconds > 0f ? Time.unscaledTime + autoHideSeconds : -1f;
        }

        /// <summary>
        /// 确认当前字体链（asset 自带 fallback + TMP 全局 fallback）能画出这段文字；
        /// 画不出就直接切到能画出来的全局 fallback 字体（通常是 NotoSansSC / normal SDF）。
        /// </summary>
        private void EnsureFontFor(string text)
        {
            if (label == null || string.IsNullOrEmpty(text)) return;
            var current = label.font;
            if (current != null && current.HasCharacters(text, out uint[] missing, true, false) && (missing == null || missing.Length == 0))
                return;

            var globals = TMP_Settings.fallbackFontAssets;
            if (globals == null) return;
            for (int i = 0; i < globals.Count; i++)
            {
                var f = globals[i];
                if (f == null) continue;
                if (f.HasCharacters(text, out uint[] m2, true, false) && (m2 == null || m2.Length == 0))
                {
                    label.font = f;
                    return;
                }
            }
        }

        public void Hide()
        {
            hideAt = -1f;
            ApplyVisible(false);
        }

        public bool IsVisible => visible;

        private void ApplyVisible(bool value)
        {
            visible = value;
            if (visual != null) visual.gameObject.SetActive(value);
            if (canvas != null) canvas.gameObject.SetActive(value);
            if (label != null) label.gameObject.SetActive(value);
        }

        private void LateUpdate()
        {
            if (hideAt > 0f && Time.unscaledTime >= hideAt)
            {
                hideAt = -1f;
                ApplyVisible(false);
            }

            if (!visible) return;

            Vector3 target;
            if (follow != null)
            {
                // 世界坐标偏移：客人根节点带 180° 朝向，用局部偏移会把气泡甩到右侧。
                target = follow.position + followOffset;
            }
            else
            {
                var mainCam = Camera.main;
                target = mainCam != null
                    ? mainCam.transform.position + mainCam.transform.forward * 1.2f + mainCam.transform.up * 0.25f
                    : transform.position;
            }

            if (snapNext)
            {
                snapNext = false;
                transform.position = target;
            }
            else
            {
                float t = 1f - Mathf.Exp(-followSharpness * Time.unscaledDeltaTime);
                transform.position = Vector3.Lerp(transform.position, target, t);
            }
            FaceCamera();
        }

        private void FaceCamera()
        {
            if (cam == null) cam = Camera.main;
            if (cam == null) return;
            Quaternion look = Quaternion.LookRotation(transform.position - cam.transform.position, Vector3.up);
            if (visual != null) visual.rotation = look;
            if (canvas != null) canvas.transform.rotation = look;
        }

        /// <summary>直接摆好位置与朝向（编辑器预览 / 测试用）。</summary>
        public void SnapNow()
        {
            if (follow != null)
                transform.position = follow.position + new Vector3(followOffset.x, followOffset.y, followOffset.z);
            FaceCamera();
        }
    }
}
