using TMPro;
using UnityEngine;

namespace PotionShop
{
    /// <summary>
    /// 客人需求面板（替代已废弃的气泡）。
    /// 世界空间 UI 面板：Canvas 一直保持激活，只用 CanvasGroup.alpha 控制显隐，
    /// 面板跟随客人并始终朝向相机，显示性格描述 + 每条需求（「可爱 2 以上」）以及交付后的反馈。
    /// </summary>
    public class ShopDemandPanel : MonoBehaviour
    {
        [Header("引用")]
        public Canvas canvas;
        public TMP_Text label;
        public CanvasGroup group;

        [Header("跟随")]
        [Tooltip("面板跟随的目标（客人根节点）。")]
        public Transform follow;
        public Vector3 followOffset = new Vector3(-0.62f, 1.72f, -0.02f);
        public float followSharpness = 16f;

        [Header("外观")]
        [Tooltip("基础字号（按行数自动缩小）。")]
        public int fontSize = 30;

        private Camera cam;
        private bool visible;
        private bool snapNext = true;

        private void Awake()
        {
            if (group == null) group = GetComponent<CanvasGroup>();
            if (group == null) group = gameObject.AddComponent<CanvasGroup>();
            if (label != null && TMP_Settings.defaultFontAsset != null && label.font != TMP_Settings.defaultFontAsset)
            {
                label.font = TMP_Settings.defaultFontAsset;
                label.fontSharedMaterial = TMP_Settings.defaultFontAsset.material;
            }
            ApplyVisible(false);
        }

        public void SetFollow(Transform target, Vector3 offset)
        {
            follow = target;
            followOffset = offset;
        }

        /// <summary>面板显示一段文字。</summary>
        public void SetText(string text)
        {
            if (!visible) snapNext = true;
            ApplyVisible(true);
            if (label != null)
            {
                // 行数多时缩小字号，保证完整落在面板里。
                int lineCount = 1;
                if (!string.IsNullOrEmpty(text)) lineCount += text.Split('\n').Length - 1;
                label.fontSize = lineCount <= 3 ? fontSize
                    : (lineCount == 4 ? Mathf.Min(fontSize, 26) : Mathf.Min(fontSize, 23));
                label.text = text ?? string.Empty;
                label.SetAllDirty();
                label.ForceMeshUpdate(true, true);
            }
        }

        public void Hide()
        {
            ApplyVisible(false);
        }

        public bool IsVisible => visible;

        private void ApplyVisible(bool value)
        {
            visible = value;
            if (group != null) group.alpha = value ? 1f : 0f;
        }

        private void LateUpdate()
        {
            if (!visible) return;

            if (follow == null)
            {
                cam = cam != null ? cam : Camera.main;
                if (cam == null) return;
                transform.position = cam.transform.position + cam.transform.forward * 1.2f + cam.transform.up * 0.25f;
                FaceCamera();
                return;
            }

            Vector3 target = follow.position + followOffset;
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
            transform.rotation = Quaternion.LookRotation(transform.position - cam.transform.position, Vector3.up);
        }

        /// <summary>直接摆好位置与朝向（编辑器预览 / 测试用）。</summary>
        public void SnapNow()
        {
            if (follow != null) transform.position = follow.position + followOffset;
            FaceCamera();
        }
    }
}
