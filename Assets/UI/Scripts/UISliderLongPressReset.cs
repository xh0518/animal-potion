using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace PotionLab.UI
{
    /// <summary>
    /// 长按滑块旋钮（Handle）后把滑块重置到指定值（默认 70%）。
    /// 关键：重置走 <see cref="Slider.value"/>，让 Slider 自己把 Handle/Fill 摆到正确位置，
    /// 不要直接改 Handle 的 anchoredPosition（那会落到错误的物理位置）。
    /// 同时支持鼠标/射线（UI 指针）和徒手捏合/戳（XRSimpleInteractable 代理）两种长按。
    /// </summary>
    [RequireComponent(typeof(Slider))]
    public class UISliderLongPressReset : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IBeginDragHandler, IDragHandler
    {
        [Header("引用")]
        public Slider slider;

        [Header("长按")]
        [Tooltip("长按多少秒后触发重置")]
        public float holdSeconds = 0.6f;
        [Tooltip("重置到的值（0–1），默认 70%")]
        [Range(0f, 1f)] public float resetValue = 0.7f;
        [Tooltip("给旋钮补徒手可长按的 3D 代理")]
        public bool buildHandProxy = true;

        [Header("事件")]
        public UnityEvent onReset;

        private float pointerDownTime;
        private bool pointerArmed;
        private bool dragged;

        private void Awake()
        {
            if (slider == null) slider = GetComponent<Slider>();
            if (resetValue <= 0f) resetValue = AudioVolumeSettings.DefaultVolume;
        }

        private void Start()
        {
            if (buildHandProxy && slider != null && slider.handleRect != null)
                BuildHandProxy(slider.handleRect.gameObject);
        }

        // ── 鼠标 / 射线（UI 指针） ─────────────────────────────

        public void OnPointerDown(PointerEventData eventData)
        {
            var handle = slider != null ? slider.handleRect : null;
            pointerArmed = handle != null &&
                RectTransformUtility.RectangleContainsScreenPoint(handle, eventData.position, eventData.pressEventCamera);
            pointerDownTime = Time.unscaledTime;
            dragged = false;
        }

        public void OnBeginDrag(PointerEventData eventData) => dragged = true;

        public void OnDrag(PointerEventData eventData) => dragged = true;

        public void OnPointerUp(PointerEventData eventData)
        {
            if (!pointerArmed) return;
            pointerArmed = false;
            if (dragged) return;
            if (Time.unscaledTime - pointerDownTime < holdSeconds) return;
            ResetNow();
        }

        /// <summary>把滑块重置到 resetValue；Slider 会同步 Handle / Fill 的位置。</summary>
        public void ResetNow()
        {
            if (slider == null) return;
            slider.value = resetValue;
            onReset?.Invoke();
        }

        // ── 徒手长按代理 ────────────────────────────────────────

        private void BuildHandProxy(GameObject handle)
        {
            if (handle.GetComponent<UIHandKnobProxy>() != null) return;

            var rect = handle.transform as RectTransform;
            float w = rect != null && rect.rect.width > 1f ? rect.rect.width : 64f;
            float h = rect != null && rect.rect.height > 1f ? rect.rect.height : 62f;

            var collider = handle.GetComponent<BoxCollider>();
            if (collider == null) collider = handle.AddComponent<BoxCollider>();
            collider.center = new Vector3(0f, 0f, -12f);
            collider.size = new Vector3(w, h, 24f);

            var interactable = handle.GetComponent<XRSimpleInteractable>();
            if (interactable == null) interactable = handle.AddComponent<XRSimpleInteractable>();

            var proxy = handle.AddComponent<UIHandKnobProxy>();
            proxy.reset = this;
            proxy.holdSeconds = holdSeconds;
            interactable.selectEntered.AddListener(proxy.OnSelectEntered);
            interactable.selectExited.AddListener(proxy.OnSelectExited);
        }
    }

    /// <summary>旋钮的徒手长按代理：只在 HandPokeInteractor 按住旋钮超过时长后触发重置。</summary>
    public class UIHandKnobProxy : MonoBehaviour
    {
        public UISliderLongPressReset reset;
        public float holdSeconds = 0.6f;
        public bool onlyHandPoke = true;

        private float enterTime = -1f;

        public void OnSelectEntered(SelectEnterEventArgs args)
        {
            if (onlyHandPoke && !(args.interactorObject is HandPokeInteractor))
            {
                enterTime = -1f;
                return;
            }
            enterTime = Time.unscaledTime;
        }

        public void OnSelectExited(SelectExitEventArgs args)
        {
            float started = enterTime;
            enterTime = -1f;
            if (reset == null || started < 0f) return;
            if (Time.unscaledTime - started < holdSeconds) return;
            reset.ResetNow();
        }
    }
}
