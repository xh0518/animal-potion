using System.Collections;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PotionLab
{
    /// <summary>
    /// 进入场景时检测一次玩家头部的位置与朝向，把桌子摆到玩家正前方。
    /// 只执行一次，不跟随头部移动。
    ///
    ///  - 桌面高度保持原样（默认桌子 base 在 y=0）；
    ///  - 距离 = 头部到桌子中心的水平距离；
    ///  - 朝向 = 玩家水平朝向，桌子的正面（原场景中朝玩家的 -Z）继续朝向玩家。
    ///
    /// 可以通过 sceneNames 限定只在某些场景生效（默认 BasicScene 魔药工坊）。
    /// </summary>
    public class PlaceTableInFrontOfPlayer : MonoBehaviour
    {
        [Header("生效场景")]
        [Tooltip("留空 = 所有场景；默认只在进入游戏时的魔药工坊生效")]
        public string[] sceneNames = { "BasicScene" };

        [Header("摆放")]
        [Tooltip("桌子中心到玩家头部的水平距离（米）")]
        public float distance = 1.2f;
        [Tooltip("进入场景后等待多少秒再检测头部（等 XR 头显姿态稳定）")]
        public float delay = 0.35f;
        [Tooltip("保持桌子原来的 Y（桌腿落在地面）")]
        public bool keepOriginalHeight = true;
        [Tooltip("桌子正面朝向玩家")]
        public bool facePlayer = true;
        public bool debugLog = true;

        [Header("桌面上的物件")]
        [Tooltip("把桌面上方的 3D 物件一起移动")]
        public bool moveTabletopItems = true;
        [Tooltip("桌面物件的父容器名（默认魔药工坊的 PotionLab）")]
        public string tabletopRootName = "PotionLab";

        private bool placed;

        private IEnumerator Start()
        {
            if (!ShouldPlaceHere())
            {
                enabled = false;
                yield break;
            }

            float timeout = 3f;
            Camera cam = ResolveCamera();
            // 等头部相机就绪，并且等到一个像样的头部高度（XR 追踪姿态稳定）。
            while ((cam == null || cam.transform.position.y < 0.5f) && timeout > 0f)
            {
                timeout -= Time.deltaTime;
                yield return null;
                cam = ResolveCamera();
            }

            if (delay > 0f) yield return new WaitForSeconds(delay);

            PlaceNow();
        }

        /// <summary>立即按当前头部位置/朝向摆放一次（也可外部手动调用）。</summary>
        public void PlaceNow()
        {
            if (placed) return;

            var cam = ResolveCamera();
            if (cam == null)
            {
                Debug.LogWarning("[PlaceTable] 找不到玩家头部相机，桌子保持原位。");
                return;
            }

            Vector3 forward = cam.transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.forward;
            forward.Normalize();

            // 先把桌面上的物件找出来，再移动桌子，最后让物件跟着桌子的位移/旋转走。
            List<Transform> tabletop = moveTabletopItems ? CollectTabletopItems() : null;
            Vector3 oldPosition = transform.position;
            Quaternion oldRotation = transform.rotation;

            Vector3 target = cam.transform.position + forward * distance;
            if (keepOriginalHeight) target.y = oldPosition.y;

            transform.position = target;
            if (facePlayer) transform.rotation = Quaternion.LookRotation(forward, Vector3.up);

            if (tabletop != null && tabletop.Count > 0)
            {
                Quaternion deltaRotation = transform.rotation * Quaternion.Inverse(oldRotation);
                for (int i = 0; i < tabletop.Count; i++)
                {
                    var item = tabletop[i];
                    if (item == null) continue;
                    Vector3 offset = item.position - oldPosition;
                    item.position = transform.position + deltaRotation * offset;
                    item.rotation = deltaRotation * item.rotation;
                }
                if (debugLog)
                    Debug.Log($"[PlaceTable] 桌面物件同步移动 {tabletop.Count} 个");
            }

            placed = true;
            if (debugLog)
                Debug.Log($"[PlaceTable] 桌子已摆到正前方：pos={target.ToString("F2")} yaw={transform.eulerAngles.y:F0}°");
        }

        /// <summary>找出放在桌面上的 3D 物件（PotionLab 的直接子物体里，位于桌面上方且水平在桌面范围内）。</summary>
        private List<Transform> CollectTabletopItems()
        {
            var result = new List<Transform>();
            if (string.IsNullOrEmpty(tabletopRootName)) return result;

            var root = GameObject.Find(tabletopRootName);
            if (root == null) return result;

            Bounds tableBounds = GetTableBounds();
            foreach (Transform child in root.transform)
            {
                if (child == transform || child.IsChildOf(transform)) continue;
                // 跳过 UI（RectTransform / Canvas），只搬 3D 物件。
                if (child is RectTransform ||
                    child.GetComponentInChildren<RectTransform>(true) != null ||
                    child.GetComponentInChildren<Canvas>(true) != null) continue;

                var renderers = child.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length == 0) continue;

                Bounds b = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);

                // 必须坐在桌面或桌面上方
                if (b.min.y < tableBounds.max.y - 0.12f) continue;
                // 水平中心必须落在桌面范围内（留一点余量）
                if (b.center.x < tableBounds.min.x - 0.1f || b.center.x > tableBounds.max.x + 0.1f) continue;
                if (b.center.z < tableBounds.min.z - 0.1f || b.center.z > tableBounds.max.z + 0.1f) continue;

                result.Add(child);
            }
            return result;
        }

        private Bounds GetTableBounds()
        {
            var renderers = GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
                return new Bounds(transform.position, new Vector3(1f, 0.75f, 1f));

            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            return b;
        }

        private bool ShouldPlaceHere()
        {
            if (sceneNames == null || sceneNames.Length == 0) return true;

            string active = SceneManager.GetActiveScene().name;
            for (int i = 0; i < sceneNames.Length; i++)
                if (!string.IsNullOrEmpty(sceneNames[i]) &&
                    string.Equals(sceneNames[i], active, System.StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        /// <summary>优先取 XR Origin 的头部相机（即使 MainCamera 标签还没就绪），否则退回 Camera.main。</summary>
        private static Camera ResolveCamera()
        {
            var origin = FindObjectOfType<XROrigin>();
            if (origin != null)
            {
                if (origin.Camera != null) return origin.Camera;
                var child = origin.GetComponentInChildren<Camera>(true);
                if (child != null) return child;
            }
            return Camera.main;
        }
    }
}
