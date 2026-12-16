using System.Collections;
using UnityEngine;

namespace PotionShop
{
    /// <summary>
    /// 进入商店场景时，把 XR Rig 绕竖直轴转一下，让玩家当前面朝的方向对上商店的正前方（柜台/客人）。
    ///
    /// 商店的布局是写在世界坐标里的：玩家站在原点、面朝 +Z，客人在 z=1.62。VR 里「玩家面朝哪」
    /// 是头显的追踪空间朝向（由 PICO 系统的房间朝向/重置决定），不一定正好是 +Z，所以进场时
    /// 整个世界看起来会绕竖直轴歪一个角度。这里进场后一次性把 Rig 转到「玩家正前方 = 商店前方」。
    /// </summary>
    public class AlignShopToPlayer : MonoBehaviour
    {
        [Tooltip("XR Rig（不填则用自身）。")]
        public Transform rig;

        [Tooltip("等头显姿态稳定后再对齐（秒）。")]
        public float delay = 0.35f;

        [Tooltip("画面里调试日志。")]
        public bool debugLog = true;

        private int alignedFrame = -1;

        private IEnumerator Start()
        {
            Camera cam = Camera.main;
            float timeout = 3f;
            while ((cam == null || cam.transform.position.y < 0.5f) && timeout > 0f)
            {
                timeout -= Time.deltaTime;
                yield return null;
                cam = Camera.main;
            }
            if (delay > 0f) yield return new WaitForSeconds(delay);
            Align();
        }

        /// <summary>立即对齐一次（也可外部调用）。</summary>
        public void Align()
        {
            if (alignedFrame == Time.frameCount) return;
            alignedFrame = Time.frameCount;

            var cam = Camera.main;
            if (cam == null)
            {
                if (debugLog) Debug.LogWarning("[AlignShop] 找不到玩家相机，跳过对齐。");
                return;
            }

            Vector3 forward = cam.transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f) return;
            forward.Normalize();

            // 让玩家当前水平朝向 → 商店正前方(+Z) 需要转的角度
            float yaw = Vector3.SignedAngle(forward, Vector3.forward, Vector3.up);
            Transform t = rig != null ? rig : transform;

            if (Mathf.Abs(yaw) >= 0.5f)
            {
                // 绕玩家所在竖直轴旋转，保持玩家原地不动。
                Vector3 pivot = cam.transform.position;
                pivot.y = t.position.y;
                t.RotateAround(pivot, Vector3.up, yaw);
            }

            // 再把玩家平移到布局原本设计的站位（XZ = 0,0）：客人在 (0, 1.62) 面朝 -Z，
            // 这样玩家正好站在客人正前方，客人正对着玩家。
            Vector3 camPos = cam.transform.position;
            Vector3 shift = new Vector3(-camPos.x, 0f, -camPos.z);
            if (shift.sqrMagnitude > 0.0001f)
            {
                t.position += shift;
            }

            if (debugLog)
                Debug.Log("[AlignShop] 朝向对齐 yaw=" + yaw.ToString("0.0") + "°，玩家平移到布局站位 shift=" + shift.ToString("0.00") +
                          "，相机现在=" + cam.transform.position.ToString("0.00"));
        }
    }
}
