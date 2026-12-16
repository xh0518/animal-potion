using System.Collections.Generic;
using UnityEngine;

namespace PotionLab
{
    /// <summary>
    /// 左侧魔药展示区（3 列 × 2 行）。生成的药水自动摆放；若目标格被占用，
    /// 先把障碍药水挪回背包，再放入新药水。
    /// </summary>
    public class PotionDisplayArea : MonoBehaviour
    {
        public int columns = 3;
        public int rows = 2;
        public Vector2 spacing = new Vector2(0.24f, 0.34f);
        [Tooltip("药瓶摆放时的统一朝向（绕 Y 轴，负值=从上方看的逆时针）")]
        public float bottleYaw = -90f;

        [Header("掉落回收")]
        [Tooltip("药瓶低于所在格多少米视为掉出桌面，拉回原格（米）。")]
        public float fallDistance = 0.45f;

        private readonly List<PotionBottle> bottles = new List<PotionBottle>();

        private int SlotCount => Mathf.Max(0, columns * rows);

        /// <summary>
        /// 槽位按展示区自身的局部坐标计算（TransformPoint 会带上父级的位移/旋转/缩放）。
        /// 以前只在 Awake 里用世界坐标算一次，桌子被移动/旋转后药水仍生成在旧位置，
        /// 悬空掉落后又不断被拉回旧格。
        /// </summary>
        private Vector3 SlotPosition(int index)
        {
            if (index < 0 || index >= SlotCount) return transform.position;
            int r = index / columns;
            int c = index % columns;
            return transform.TransformPoint(new Vector3(
                (c - (columns - 1) * 0.5f) * spacing.x,
                0f,
                (r - (rows - 1) * 0.5f) * spacing.y));
        }

        public void PlaceBottle(PotionBottle bottle)
        {
            if (bottle == null) return;
            int slot = FindFreeSlot();
            if (slot < 0)
            {
                // 全满：把最早的障碍挪回背包，腾出第 0 格。
                var obstacle = bottles[0];
                bottles.RemoveAt(0);
                var mgr = PotionLabManager.Instance;
                if (mgr != null && mgr.Backpack != null) mgr.Backpack.Store(obstacle);
                else obstacle.OnEnterBackpack();
                obstacle.gameObject.SetActive(false);
                slot = 0;
            }

            // 先恢复成正常道具状态（可能刚从背包取出，渲染器/碰撞被关过）
            bottle.OnLeaveBackpack();
            Vector3 slotPos = SlotPosition(slot);
            bottle.transform.position = slotPos;
            // 统一朝向：默认逆时针 90°（相对展示区/桌子，桌子旋转时药瓶一起转）。
            bottle.transform.rotation = transform.rotation * Quaternion.Euler(0f, bottleYaw, 0f);
            // 展示中的药水保留物理：受重力、和桌面碰撞，抓起来也能正常落回
            var rb = bottle.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.isKinematic = false;
                rb.useGravity = true;
                rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            }
            var col = bottle.GetComponent<Collider>();
            if (col != null) col.enabled = true;
            FitBottleCollider(bottle, slotPos.y);
            bottle.SetSlot(slotPos, slot);
            bottles.Add(bottle);
        }

        /// <summary>
        /// 药瓶自带的 BoxCollider 是按小尺寸设的，远小于可视模型，导致互相穿透、重叠。
        /// 这里按实际渲染包围盒重设碰撞体，并把瓶底抬到指定高度。
        /// </summary>
        private static void FitBottleCollider(PotionBottle bottle, float bottomY)
        {
            if (bottle == null) return;
            var renderers = bottle.GetComponentsInChildren<Renderer>(true);
            bool has = false;
            Bounds bounds = default;
            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (r is ParticleSystemRenderer) continue;
                if (!has) { bounds = r.bounds; has = true; }
                else bounds.Encapsulate(r.bounds);
            }
            if (!has) return;

            var box = bottle.GetComponent<BoxCollider>();
            if (box != null)
            {
                var t = bottle.transform;
                Vector3 lossy = t.lossyScale;
                box.center = t.InverseTransformPoint(bounds.center);
                box.size = new Vector3(
                    bounds.size.x / Mathf.Max(Mathf.Abs(lossy.x), 1e-5f),
                    bounds.size.y / Mathf.Max(Mathf.Abs(lossy.y), 1e-5f),
                    bounds.size.z / Mathf.Max(Mathf.Abs(lossy.z), 1e-5f));
            }

            // 让可视模型的底面落在目标高度上。
            bottle.transform.position += Vector3.up * (bottomY - bounds.min.y);
        }

        /// <summary>场景重载前清空追踪列表（对象本身由调用方销毁）。</summary>
        public void ClearTracking()
        {
            bottles.Clear();
        }

        private int FindFreeSlot()
        {
            // 不只按 SlotIndex 判断：被抓起又放回、掉下桌子的瓶子 SlotIndex 可能被清掉，
            // 但实际还占着位置；这里再用物理位置查一次，避免两瓶生成在同一格。
            var all = UnityEngine.Object.FindObjectsOfType<PotionBottle>(true);
            for (int i = 0; i < SlotCount; i++)
            {
                Vector3 slot = SlotPosition(i);
                bool occupied = false;
                foreach (var b in bottles)
                    if (b != null && b.SlotIndex == i) { occupied = true; break; }
                if (!occupied)
                {
                    foreach (var b in all)
                    {
                        if (b == null || !b.gameObject.activeInHierarchy) continue;
                        // 只看水平距离：被顶高的瓶子 y 会差很多，但仍在同一格正上方。
                        Vector3 d = b.transform.position - slot;
                        if (d.x * d.x + d.z * d.z < 0.15f * 0.15f) { occupied = true; break; }
                    }
                }
                if (!occupied) return i;
            }
            return -1;
        }

        private void Update()
        {
            // 药瓶掉出桌面（没有地面）时拉回原格，避免一直往下掉、或挡住后续生成。
            for (int i = bottles.Count - 1; i >= 0; i--)
            {
                var b = bottles[i];
                if (b == null) { bottles.RemoveAt(i); continue; }
                if (b.SlotIndex < 0 || b.SlotIndex >= SlotCount) { bottles.RemoveAt(i); continue; }
                Vector3 slot = SlotPosition(b.SlotIndex);
                if (b.transform.position.y > slot.y - fallDistance) continue;
                b.transform.position = slot;
                var rb = b.GetComponent<Rigidbody>();
                if (rb != null) { rb.velocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
            }
        }
    }
}
