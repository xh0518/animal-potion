using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace PotionShop
{
    /// <summary>场景入口面板上的一个按钮：点一下切换到对应场景。</summary>
    public class ShopNavButton : MonoBehaviour
    {
        public string sceneName = ShopSceneFlow.ShopSceneName;
        public string label = "魔药商店";
        public XRSimpleInteractable interactable;
        public Renderer frame;
        public TextMeshProUGUI text;

        public Color idleColor = new Color(0.22f, 0.45f, 0.68f, 1f);
        public Color currentColor = new Color(0.30f, 0.68f, 0.48f, 1f);

        private Material runtimeMaterial;
        private bool frameIsCurrent;

        private void Awake()
        {
            if (interactable == null) interactable = GetComponentInChildren<XRSimpleInteractable>(true);
            EnsureHitCollider();
            if (interactable != null)
            {
                interactable.selectEntered.AddListener(OnClicked);
                interactable.hoverEntered.AddListener(OnHover);
                interactable.hoverExited.AddListener(OnHoverExit);
            }
        }

        private void OnDestroy()
        {
            if (interactable == null) return;
            interactable.selectEntered.RemoveListener(OnClicked);
            interactable.hoverEntered.RemoveListener(OnHover);
            interactable.hoverExited.RemoveListener(OnHoverExit);
        }

        /// <summary>
        /// 场景入口按钮必须有能被射线 / 手势命中的碰撞体。早期生成的预制体把
        /// Cube 自带的 Collider 删掉了，按钮看得见却永远选不中（表现为无法切换场景），
        /// 这里在运行时兜底补一个；新的生成器也会直接产出碰撞体。
        /// </summary>
        private void EnsureHitCollider()
        {
            if (interactable == null) return;

            var host = interactable.gameObject;
            var box = host.GetComponent<BoxCollider>();
            if (box == null)
            {
                box = host.AddComponent<BoxCollider>();
                // Frame 是 1 米立方体网格（再缩放到约 8.8cm × 4.2cm），
                // 局部空间稍微放大，手 / 视线抖动时也能点中。
                box.center = Vector3.zero;
                box.size = new Vector3(1.05f, 1.35f, 2f);
            }
            box.isTrigger = false;

            if (!interactable.colliders.Contains(box))
                interactable.colliders.Add(box);
        }

        private void OnClicked(SelectEnterEventArgs args)
        {
            ShopSceneFlow.LoadScene(sceneName);
        }

        private void OnHover(HoverEnterEventArgs args) => SetFrameColor(new Color(0.95f, 0.82f, 0.30f, 1f));

        private void OnHoverExit(HoverExitEventArgs args) => RefreshFrame();

        public void SetCurrent(bool isCurrent)
        {
            // 当前场景只用颜色区分：文字保持短标签，避免按钮放不下。
            if (text != null) text.text = label;
            frameIsCurrent = isCurrent;
            SetFrameColor(isCurrent ? currentColor : idleColor);
        }

        private void RefreshFrame()
        {
            SetFrameColor(frameIsCurrent ? currentColor : idleColor);
        }

        private void SetFrameColor(Color color)
        {
            if (frame == null) return;
            if (runtimeMaterial == null)
            {
                runtimeMaterial = new Material(frame.sharedMaterial);
                frame.material = runtimeMaterial;
            }
            if (runtimeMaterial.HasProperty("_BaseColor")) runtimeMaterial.SetColor("_BaseColor", color);
            if (runtimeMaterial.HasProperty("_Color")) runtimeMaterial.SetColor("_Color", color);
            runtimeMaterial.color = color;
        }
    }
}
