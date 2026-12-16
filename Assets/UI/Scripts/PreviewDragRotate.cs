using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace PotionLab.UI
{
    /// <summary>
    /// 图鉴详情里，拖动动物 / 植物的 3D 预览来左右旋转。
    /// 台子（Panel_platform_3d_effect）不加这个组件，保持静态展示。
    /// </summary>
    public class PreviewDragRotate : MonoBehaviour
    {
        public UIBagItemPreview preview;

        [Tooltip("手水平移动 1 米对应的旋转角度")]
        public float degreesPerMeter = 900f;

        private IXRSelectInteractor interactor;
        private Vector3 startPoint;
        private float startYaw;

        public void OnSelectEntered(SelectEnterEventArgs args)
        {
            if (preview == null) preview = GetComponentInChildren<UIBagItemPreview>(true);
            if (preview == null) return;

            interactor = args.interactorObject;
            startYaw = preview.Yaw;
            startPoint = PointerPoint();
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
            if (interactor == null || preview == null) return;
            float dx = PointerPoint().x - startPoint.x;
            preview.Yaw = startYaw + dx * degreesPerMeter;
        }
    }
}
