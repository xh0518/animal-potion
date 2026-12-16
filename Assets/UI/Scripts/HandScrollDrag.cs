using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace PotionLab.UI
{
    /// <summary>
    /// 背包 / 图鉴列表的手势上下拖动：捏合列表区域（格子之间的空隙或边缘），
    /// 手上下移动就滚动 ScrollRect。用 3D 碰撞体 + XRSimpleInteractable 接管，
    /// 不依赖 uGUI 的鼠标拖拽。
    /// </summary>
    public class HandScrollDrag : MonoBehaviour
    {
        public ScrollRect scrollRect;

        [Tooltip("滚动速度倍率（1 = 列表内容 1:1 跟手；越大越快）")]
        public float sensitivity = 1.6f;

        private IXRSelectInteractor interactor;
        private Vector3 startPoint;
        private float startNormalized;

        public void OnSelectEntered(SelectEnterEventArgs args)
        {
            if (scrollRect == null) return;
            interactor = args.interactorObject;
            startPoint = PointerPoint();
            startNormalized = scrollRect.verticalNormalizedPosition;
        }

        public void OnSelectExited(SelectExitEventArgs args)
        {
            interactor = null;
        }

        private Vector3 PointerPoint()
        {
            if (interactor == null) return Vector3.zero;
            var attach = interactor.GetAttachTransform(null);
            return attach != null ? attach.position : Vector3.zero;
        }

        private void Update()
        {
            if (interactor == null || scrollRect == null) return;

            float dy = PointerPoint().y - startPoint.y;
            scrollRect.verticalNormalizedPosition = Mathf.Clamp01(startNormalized - NormalizedDelta(scrollRect, dy, sensitivity));
        }

        /// <summary>
        /// 把手部移动（米）换算成 ScrollRect 的归一化位移：
        /// 先换成像素，再除以可滚动的高度。这样列表长短不同时，手移动同样的距离，
        /// 列表移动的视觉距离一致（之前固定按比例放大，长列表（动物图鉴）会一下滑到底）。
        /// </summary>
        public static float NormalizedDelta(ScrollRect scroll, float worldDy, float speed)
        {
            if (scroll == null || scroll.content == null) return worldDy * speed;
            var viewport = scroll.viewport != null ? scroll.viewport : scroll.transform as RectTransform;
            if (viewport == null) return worldDy * speed;

            float scrollable = Mathf.Max(1f, scroll.content.rect.height - viewport.rect.height);
            float pxPerMeter = 1f / Mathf.Max(1e-5f, Mathf.Abs(scroll.content.lossyScale.y));
            return worldDy * pxPerMeter * speed / scrollable;
        }

        /// <summary>给列表的 Viewport 补上 3D 拖拽滚动的碰撞体和交互器。</summary>
        public static HandScrollDrag Ensure(ScrollRect scrollRect)
        {
            if (scrollRect == null) return null;

            var viewport = scrollRect.viewport != null
                ? scrollRect.viewport
                : scrollRect.transform as RectTransform;
            if (viewport == null) return null;

            var existing = viewport.GetComponent<HandScrollDrag>();
            if (existing != null)
            {
                existing.scrollRect = scrollRect;
                return existing;
            }

            var collider = viewport.GetComponent<BoxCollider>();
            if (collider == null) collider = viewport.gameObject.AddComponent<BoxCollider>();
            collider.center = Vector3.zero;
            collider.size = new Vector3(viewport.rect.width, viewport.rect.height, 2f);

            var interactable = viewport.GetComponent<XRSimpleInteractable>();
            if (interactable == null) interactable = viewport.gameObject.AddComponent<XRSimpleInteractable>();

            var drag = viewport.gameObject.AddComponent<HandScrollDrag>();
            drag.scrollRect = scrollRect;
            interactable.selectEntered.AddListener(drag.OnSelectEntered);
            interactable.selectExited.AddListener(drag.OnSelectExited);
            return drag;
        }
    }
}
