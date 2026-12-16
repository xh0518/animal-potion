using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace PotionLab
{
    public enum CraftButtonKind
    {
        Generate, // 橙色「生成」
        Clear     // 蓝色垃圾桶「清空」
    }

    /// <summary>
    /// 桌面按钮（静态 XRSimpleInteractable，射线扳机 / 戳按触发，不位移）。
    /// 橙=生成药水，蓝=清空缸体。按下有短暂缩放反馈。
    /// </summary>
    [RequireComponent(typeof(XRSimpleInteractable))]
    public class CraftButton : MonoBehaviour
    {
        public CraftButtonKind kind;

        private XRSimpleInteractable interactable;
        private Vector3 baseScale;
        private float pressTimer;

        private void Awake()
        {
            interactable = GetComponent<XRSimpleInteractable>();
            baseScale = transform.localScale;
            interactable.selectEntered.AddListener(OnPressed);
        }

        private void OnDestroy()
        {
            if (interactable != null) interactable.selectEntered.RemoveListener(OnPressed);
        }

        private void OnPressed(SelectEnterEventArgs args)
        {
            var mgr = PotionLabManager.Instance;
            if (mgr == null) return;
            SFX.Click();
            if (kind == CraftButtonKind.Generate) mgr.GeneratePotion();
            else mgr.ClearVat();
            pressTimer = 0.15f;
        }

        private void Update()
        {
            if (pressTimer <= 0f) return;
            pressTimer -= Time.deltaTime;
            transform.localScale = pressTimer > 0f ? baseScale * 0.9f : baseScale;
        }
    }
}