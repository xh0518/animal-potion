using UnityEngine;

namespace FarmScene
{
    /// <summary>
    /// 让悬浮按钮跟随相机，但仍挂在场景根下（不是相机的子物体）。
    /// 这样电脑端的鼠标射线不会被 PCControlMode 的“忽略相机自身碰撞体”规则挡掉。
    /// </summary>
    public class FarmCameraAnchor : MonoBehaviour
    {
        public Camera targetCamera;
        public Vector3 localOffset = new Vector3(0.40f, 0.07f, 1.0f);

        private void Awake()
        {
            if (targetCamera == null) targetCamera = Camera.main;
        }

        private void LateUpdate()
        {
            if (targetCamera == null)
            {
                targetCamera = Camera.main;
                if (targetCamera == null) return;
            }

            var cam = targetCamera.transform;
            transform.SetPositionAndRotation(cam.TransformPoint(localOffset), cam.rotation);
        }
    }
}
