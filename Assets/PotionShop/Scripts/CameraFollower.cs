using UnityEngine;

namespace PotionShop
{
    /// <summary>
    /// 让世界空间面板固定在相机视野的某个位置（仍挂在场景根下，这样电脑端鼠标射线
    /// 不会被 PCControlMode 的「忽略相机自身碰撞体」规则挡掉）。
    /// </summary>
    public class CameraFollower : MonoBehaviour
    {
        public Camera targetCamera;

        [Tooltip("相对相机的局部偏移（米）：x 右 / y 上 / z 前。")]
        public Vector3 localOffset = new Vector3(0.42f, -0.22f, 0.82f);

        [Tooltip("是否让面板朝相机（-Z 面朝相机，文字不镜像）。")]
        public bool faceCamera = true;

        [Tooltip("跟随平滑系数，0 = 硬跟随。")]
        public float sharpness = 18f;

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
            Vector3 target = cam.TransformPoint(localOffset);

            if (sharpness <= 0f)
            {
                transform.position = target;
            }
            else
            {
                float t = 1f - Mathf.Exp(-sharpness * Time.unscaledDeltaTime);
                transform.position = Vector3.Lerp(transform.position, target, t);
            }

            if (faceCamera)
                transform.rotation = Quaternion.LookRotation(transform.position - cam.position, Vector3.up);
        }
    }
}
