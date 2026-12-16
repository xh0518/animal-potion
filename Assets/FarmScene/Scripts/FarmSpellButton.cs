using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using PotionLab;

namespace FarmScene
{
    /// <summary>
    /// 画面内悬浮的「切换法术」按钮：
    /// 点击一次对全部生长中地块施放当前法术，然后切换到另一种法术。
    /// 阳光 / 降雨的手势施法由 FarmSpellCaster 独立处理。
    /// </summary>
    [RequireComponent(typeof(XRSimpleInteractable))]
    public class FarmSpellButton : MonoBehaviour
    {
        public FarmManager manager;

        [Tooltip("当前要施放的法术（点击后切换）。")]
        public FarmSpellType currentSpell = FarmSpellType.Sun;

        [Tooltip("每次点击增加的量（0..1）。")]
        [Range(0.1f, 1f)] public float amountPerClick = 0.5f;

        [Header("图标")]
        public GameObject sunIcon;
        public GameObject rainIcon;

        private XRSimpleInteractable interactable;
        private Vector3 baseScale;
        private float pressTimer;

        public FarmSpellType NextSpell =>
            currentSpell == FarmSpellType.Sun ? FarmSpellType.Rain : FarmSpellType.Sun;

        private void Awake()
        {
            interactable = GetComponent<XRSimpleInteractable>();
            interactable.selectEntered.AddListener(OnPressed);
            baseScale = transform.localScale;
        }

        private void Start()
        {
            ApplyVisual();
        }

        private void OnDestroy()
        {
            if (interactable != null) interactable.selectEntered.RemoveListener(OnPressed);
        }

        private void OnPressed(SelectEnterEventArgs args)
        {
            if (manager == null) manager = FarmManager.Instance;
            if (manager == null) return;

            int affected = manager.CastSpell(currentSpell, amountPerClick);
            if (affected > 0)
            {
                // 按当前法术播对应音效，再切换下一种。
                if (currentSpell == FarmSpellType.Sun) SFX.Sun();
                else SFX.Rain();
                // 施放后切换，下一次点击施放另一种法术。
                currentSpell = NextSpell;
                ApplyVisual();
            }
            pressTimer = 0.18f;
        }

        private void ApplyVisual()
        {
            if (sunIcon != null) sunIcon.SetActive(currentSpell == FarmSpellType.Sun);
            if (rainIcon != null) rainIcon.SetActive(currentSpell == FarmSpellType.Rain);
        }

        private void Update()
        {
            if (pressTimer <= 0f) return;
            pressTimer -= Time.deltaTime;
            transform.localScale = pressTimer > 0f ? baseScale * 0.9f : baseScale;
        }
    }
}
