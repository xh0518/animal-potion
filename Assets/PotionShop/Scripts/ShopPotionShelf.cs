using System.Collections.Generic;
using PotionLab;
using UnityEngine;

namespace PotionShop
{
    /// <summary>
    /// 售卖柜台上的药水陈列区：最多摆 <see cref="maxBottles"/> 瓶（需求：上限 6 瓶）。
    /// 只会记录「哪些瓶子在桌上」，不负责实例化；实例化与背包同步在 ShopPotionService。
    /// 槽位由编辑器脚本生成成子物体 Slot_0..N（世界坐标），缺省时按 origin + 间距兜底。
    /// </summary>
    public class ShopPotionShelf : MonoBehaviour
    {
        [Tooltip("桌面最多摆放几瓶药水。")]
        public int maxBottles = 6;

        [Header("槽位（为空时按下面的布局兜底）")]
        public Transform slotsRoot;
        public Vector3 origin = new Vector3(0f, 0.848f, 0.56f);
        public float spacingX = 0.30f;
        public float spacingZ = 0.28f;
        public int columns = 3;

        [Header("「丢在桌面上」判定盒（世界坐标）")]
        public Vector3 tableCenter = new Vector3(0f, 0.90f, 0.70f);
        public Vector3 tableSize = new Vector3(1.80f, 0.60f, 0.80f);

        private readonly List<PotionBottle> bottles = new List<PotionBottle>();
        private Vector3[] slotPositions;

        public int Count => bottles.Count;

        /// <summary>清空追踪列表（药瓶对象由调用方销毁/重建）。</summary>
        public void ClearTracking()
        {
            bottles.Clear();
        }
        public int Capacity => Mathf.Max(0, maxBottles);
        public bool IsFull => Count >= Capacity;
        public IReadOnlyList<PotionBottle> Bottles => bottles;

        private void Awake()
        {
            BuildSlots();
        }

        private void BuildSlots()
        {
            if (slotsRoot != null && slotsRoot.childCount > 0)
            {
                slotPositions = new Vector3[slotsRoot.childCount];
                for (int i = 0; i < slotsRoot.childCount; i++)
                    slotPositions[i] = slotsRoot.GetChild(i).position;
                return;
            }

            int count = Mathf.Max(Capacity, 1);
            columns = Mathf.Max(1, columns);
            int rows = Mathf.CeilToInt(count / (float)columns);
            slotPositions = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                int r = i / columns;
                int c = i % columns;
                slotPositions[i] = origin + new Vector3(
                    (c - (columns - 1) * 0.5f) * spacingX,
                    0f,
                    (r - (rows - 1) * 0.5f) * spacingZ);
            }
        }

        private void EnsureSlots()
        {
            if (slotPositions == null || slotPositions.Length == 0) BuildSlots();
        }

        public Vector3 SlotPosition(int index)
        {
            EnsureSlots();
            if (slotPositions == null || slotPositions.Length == 0) return transform.position;
            return slotPositions[Mathf.Clamp(index, 0, slotPositions.Length - 1)];
        }

        public int SlotCount
        {
            get { EnsureSlots(); return slotPositions != null ? slotPositions.Length : 0; }
        }

        /// <summary>找一个空槽；没有空槽返回 -1。</summary>
        public int FindFreeSlot()
        {
            int count = Mathf.Max(SlotCount, Capacity);
            for (int i = 0; i < count; i++)
            {
                bool used = false;
                for (int b = 0; b < bottles.Count; b++)
                {
                    if (bottles[b] != null && bottles[b].SlotIndex == i) { used = true; break; }
                }
                if (!used) return i;
            }
            return -1;
        }

        /// <summary>把一瓶药水放上桌；桌面已满返回 false。</summary>
        public bool TryPlace(PotionBottle bottle, out int slotIndex)
        {
            slotIndex = -1;
            if (bottle == null) return false;
            if (Count >= Capacity) return false;

            slotIndex = FindFreeSlot();
            if (slotIndex < 0) return false;

            var pos = SlotPosition(slotIndex);
            bottle.transform.SetPositionAndRotation(pos, Quaternion.identity);
            bottle.SetSlot(pos, slotIndex);
            if (!bottles.Contains(bottle)) bottles.Add(bottle);
            return true;
        }

        /// <summary>把瓶子从桌面登记中移除（交付 / 回背包时调用），槽位随即变空。</summary>
        public bool Remove(PotionBottle bottle)
        {
            if (bottle == null) return false;
            return bottles.Remove(bottle);
        }

        public bool Contains(PotionBottle bottle) => bottle != null && bottles.Contains(bottle);

        public int IndexOf(PotionBottle bottle) => bottle != null ? bottles.IndexOf(bottle) : -1;

        /// <summary>重新扫描场景里已摆好的瓶子（场景恢复 / 撤销操作后用）。</summary>
        public void Rescan()
        {
            bottles.Clear();
            var found = GetComponentsInChildren<PotionBottle>(true);
            for (int i = 0; i < found.Length; i++)
            {
                if (found[i] == null) continue;
                bottles.Add(found[i]);
                if (found[i].SlotIndex < 0) found[i].SlotIndex = i;
            }
        }

        /// <summary>世界坐标是否落在桌面上方（用于「丢到桌面就回背包」判定）。</summary>
        public bool IsOverTable(Vector3 worldPosition)
        {
            var local = worldPosition - tableCenter;
            return Mathf.Abs(local.x) <= tableSize.x * 0.5f
                && Mathf.Abs(local.y) <= tableSize.y * 0.5f
                && Mathf.Abs(local.z) <= tableSize.z * 0.5f;
        }

        /// <summary>找离某点最近的桌面药水（调试 / 自动测试用）。</summary>
        public PotionBottle NearestBottle(Vector3 worldPosition, float radius)
        {
            PotionBottle best = null;
            float bestDistance = radius;
            for (int i = 0; i < bottles.Count; i++)
            {
                var bottle = bottles[i];
                if (bottle == null) continue;
                float distance = Vector3.Distance(bottle.transform.position, worldPosition);
                if (distance < bestDistance) { bestDistance = distance; best = bottle; }
            }
            return best;
        }

        /// <summary>桌面上所有瓶子的属性快照（存档用）。</summary>
        public List<PotionAttributes> SnapshotAttributes()
        {
            var result = new List<PotionAttributes>();
            for (int i = 0; i < bottles.Count; i++)
                if (bottles[i] != null) result.Add(bottles[i].Attributes.Clone());
            return result;
        }
    }
}
