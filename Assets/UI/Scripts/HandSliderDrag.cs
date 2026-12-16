using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace PotionLab.UI
{
    /// <summary>
    /// 设置界面的音量条徒手拖动：给 Slider 补一个 3D 碰撞体 + XRSimpleInteractable，
    /// 捏合后手左右移动，按手的位置投影到滑条上直接改值。
    /// （uGUI 的 Slider 原本只响应 EventSystem 鼠标/射线，徒手点不到。）
    /// </summary>
    public class HandSliderDrag : MonoBehaviour
    {
        public Slider slider;

        private IXRSelectInteractor interactor;

        public void OnSelectEntered(SelectEnterEventArgs args)
        {
            interactor = args.interactorObject;
            Apply();
        }

        public void OnSelectExited(SelectExitEventArgs args)
        {
            interactor = null;
        }

        private void Update()
        {
            if (interactor != null) Apply();
        }

        private void Apply()
        {
            if (slider == null || interactor == null) return;
            var attach = interactor.GetAttachTransform(null);
            if (attach == null) return;

            var rt = slider.transform as RectTransform;
            if (rt == null) return;

            Vector3 a = rt.TransformPoint(new Vector3(rt.rect.xMin, 0f, 0f));
            Vector3 b = rt.TransformPoint(new Vector3(rt.rect.xMax, 0f, 0f));
            Vector3 ab = b - a;
            float t = ab.sqrMagnitude > 1e-8f
                ? Vector3.Dot(attach.position - a, ab) / ab.sqrMagnitude
                : 0f;
            t = Mathf.Clamp01(t);
            if (slider.direction == Slider.Direction.RightToLeft) t = 1f - t;

            slider.value = Mathf.Lerp(slider.minValue, slider.maxValue, t);
        }

        /// <summary>给设置界面的滑条补上徒手拖动。</summary>
        public static HandSliderDrag Attach(Slider slider)
        {
            if (slider == null) return null;

            var go = slider.gameObject;
            var drag = go.GetComponent<HandSliderDrag>();
            if (drag != null)
            {
                drag.slider = slider;
                return drag;
            }

            var rt = slider.transform as RectTransform;
            float w = rt != null && rt.rect.width > 1f ? rt.rect.width : 300f;
            float h = rt != null && rt.rect.height > 1f ? rt.rect.height : 40f;

            var collider = go.GetComponent<BoxCollider>();
            if (collider == null) collider = go.AddComponent<BoxCollider>();
            // 滑条本身只有 20px 高，徒手很难戳中：加高到 40px，并把碰撞盒整体往玩家一侧伸出 48px，
            // 这样手指贴近时更早进入可交互范围。
            collider.center = new Vector3(0f, 0f, -24f);
            collider.size = new Vector3(w, Mathf.Max(h, 40f), 48f);
            go.layer = 0;

            var interactable = go.GetComponent<XRSimpleInteractable>();
            if (interactable == null) interactable = go.AddComponent<XRSimpleInteractable>();

            drag = go.AddComponent<HandSliderDrag>();
            drag.slider = slider;
            interactable.selectEntered.AddListener(drag.OnSelectEntered);
            interactable.selectExited.AddListener(drag.OnSelectExited);
            return drag;
        }
    }
}
