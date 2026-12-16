using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace FarmScene
{
    /// <summary>
    /// 悬浮「解锁」按钮：消耗技能点开放下一块锁定地块（技能点来自收获）。
    /// </summary>
    [RequireComponent(typeof(XRSimpleInteractable))]
    public class FarmSkillUnlock : MonoBehaviour
    {
        public FarmManager manager;

        private XRSimpleInteractable interactable;
        private Vector3 baseScale;
        private float pressTimer;

        private void Awake()
        {
            interactable = GetComponent<XRSimpleInteractable>();
            interactable.selectEntered.AddListener(OnPressed);
            baseScale = transform.localScale;
        }

        private void OnDestroy()
        {
            if (interactable != null) interactable.selectEntered.RemoveListener(OnPressed);
        }

        private void OnPressed(SelectEnterEventArgs args)
        {
            if (manager == null) manager = FarmManager.Instance;
            if (manager == null) return;
            manager.TryUnlockNextPlot();
            pressTimer = 0.18f;
        }

        private void Update()
        {
            if (pressTimer <= 0f) return;
            pressTimer -= Time.deltaTime;
            transform.localScale = pressTimer > 0f ? baseScale * 0.9f : baseScale;
        }
    }
}
