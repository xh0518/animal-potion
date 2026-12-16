using System;
using System.Collections.Generic;
using UnityEngine;

namespace FarmScene
{
    /// <summary>
    /// 种田模块的轻型背包：按作物名累计数量，并广播变化给 HUD。
    /// 与魔药场景的 PotionLab.Backpack 相互独立，避免农场依赖魔药分类。
    /// </summary>
    public class FarmBackpack : MonoBehaviour
    {
        private readonly Dictionary<string, int> counts = new Dictionary<string, int>();

        public event Action OnChanged;

        public int Get(string cropId)
        {
            return counts.TryGetValue(cropId, out int value) ? value : 0;
        }

        public int Total
        {
            get
            {
                int total = 0;
                foreach (var pair in counts) total += pair.Value;
                return total;
            }
        }

        public IReadOnlyDictionary<string, int> Items => counts;

        public void Add(string cropId, int amount = 1)
        {
            if (string.IsNullOrEmpty(cropId) || amount == 0) return;
            counts[cropId] = Get(cropId) + amount;
            OnChanged?.Invoke();
        }

        public void Clear()
        {
            counts.Clear();
            OnChanged?.Invoke();
        }
    }
}
