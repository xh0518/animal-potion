using UnityEngine;
using UnityEngine.UI;

namespace PotionLab.UI
{
    /// <summary>
    /// 挂在格子的 Panel_3d_effect 上：把道具的 3D 模型渲染成贴图，显示在格子中间。
    /// 需要挂在 UIBagPreviewRenderer 上按需渲染，不常驻相机。
    /// 模型会缓慢绕 Y 轴旋转展示；图鉴详情里可通过 <see cref="Yaw"/> 拖动旋转。
    /// </summary>
    public class UIBagItemPreview : MonoBehaviour
    {
        [Tooltip("显示模型贴图的 RawImage；留空时运行时自动创建并铺满 Panel_3d_effect")]
        public RawImage image;

        [Tooltip("模型贴图分辨率")]
        public int textureSize = 256;

        [Header("旋转展示")]
        [Tooltip("是否缓慢旋转展示")]
        public bool animate = true;
        [Tooltip("旋转速度（度/秒）")]
        public float rotationSpeed = 22f;
        [Tooltip("重新渲染的间隔（秒），越小越顺滑、开销越大")]
        public float animInterval = 0.08f;

        private RenderTexture renderTexture;
        private IStorable currentItem;
        private GameObject currentModel;
        private Material currentMaterial;
        private float yaw = 200f;
        private float animTimer;

        /// <summary>当前展示角度，图鉴详情拖动时直接改它。</summary>
        public float Yaw
        {
            get => yaw;
            set
            {
                yaw = value;
                if (IsVisible()) RenderNow();
            }
        }

        public void AddYaw(float delta)
        {
            Yaw += delta;
        }

        private void Awake()
        {
            EnsureImage();
        }

        private void OnDestroy()
        {
            ReleaseTexture();
        }

        /// <summary>显示一个道具的 3D 模型；传 null 则隐藏。</summary>
        public void Show(IStorable item)
        {
            EnsureImage();

            if (item == null)
            {
                Hide();
                return;
            }

            currentItem = item;
            currentModel = null;
            currentMaterial = null;

            EnsureTexture();
            image.texture = renderTexture;
            image.enabled = true;
            RenderNow();
        }

        /// <summary>显示一个模型（预制体或场景里的实例，例如动物）的 3D 预览；可选覆盖材质。</summary>
        public void ShowPrefab(GameObject model, Material overrideMaterial = null)
        {
            EnsureImage();

            if (model == null)
            {
                Hide();
                return;
            }

            currentItem = null;
            currentModel = model;
            currentMaterial = overrideMaterial;

            EnsureTexture();
            image.texture = renderTexture;
            image.enabled = true;
            RenderNow();
        }

        private bool IsVisible() => image != null && image.enabled && (currentItem != null || currentModel != null);

        private void RenderNow()
        {
            if (renderTexture == null) return;

            if (currentItem != null)
                UIBagPreviewRenderer.Instance.Render(currentItem, renderTexture, yaw);
            else if (currentModel != null)
                UIBagPreviewRenderer.Instance.RenderPrefab(currentModel, renderTexture, currentMaterial, yaw);
        }

        private void Update()
        {
            if (!animate || !IsVisible()) return;

            yaw += (animate ? rotationSpeed : 0f) * Time.deltaTime;
            animTimer += Time.deltaTime;
            if (animTimer < Mathf.Max(0.01f, animInterval)) return;
            animTimer = 0f;
            RenderNow();
        }

        private void EnsureTexture()
        {
            if (renderTexture != null) return;
            renderTexture = new RenderTexture(textureSize, textureSize, 16, RenderTextureFormat.ARGB32)
            {
                name = "UIBagPreview",
                antiAliasing = 1
            };
            renderTexture.Create();
        }

        public void Hide()
        {
            if (image != null) image.enabled = false;
        }

        private void EnsureImage()
        {
            if (image != null) return;

            var go = new GameObject("PreviewImage", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            go.transform.SetParent(transform, false);

            var rect = (RectTransform)go.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            image = go.GetComponent<RawImage>();
            image.raycastTarget = false;
            image.enabled = false;
        }

        private void ReleaseTexture()
        {
            if (renderTexture == null) return;
            renderTexture.Release();
            Destroy(renderTexture);
            renderTexture = null;
        }
    }
}
