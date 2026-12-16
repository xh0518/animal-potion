using FarmScene;
using PotionLab;
using UnityEngine;

namespace PotionShop
{
    /// <summary>
    /// 把「商店赚到的种子」接进种植园（FarmScene）的播种：
    ///  - 种下（<see cref="FarmPlot.Planted"/>）时扣 1 颗种子；没有种子则把地块退回空置并提示；
    ///  - 收割（<see cref="FarmPlot.Harvested"/>）时返还 1 株植物（计入会话的草药）。
    ///
    /// 规则：**种一颗种子，收一株植物**（收割不返还种子）。
    /// 用 FarmPlot 的事件而不是轮询：收割和成熟可能在一帧内连续发生，轮询会漏。
    /// 由 <see cref="ShopSceneFlow"/> 在进入 FarmScene 时自动挂上，不修改 FarmScene 原有脚本。
    /// </summary>
    public class FarmSeedBridge : MonoBehaviour
    {
        private FarmManager manager;

        public static FarmSeedBridge Ensure()
        {
            var existing = FindObjectOfType<FarmSeedBridge>();
            if (existing != null) return existing;
            var go = new GameObject("FarmSeedBridge");
            return go.AddComponent<FarmSeedBridge>();
        }

        private void Awake()
        {
            manager = FarmManager.Instance;
        }

        private void OnEnable()
        {
            FarmPlot.Planted += OnPlanted;
            FarmPlot.Harvested += OnHarvested;
        }

        private void OnDisable()
        {
            FarmPlot.Planted -= OnPlanted;
            FarmPlot.Harvested -= OnHarvested;
        }

        private void OnPlanted(FarmPlot plot)
        {
            if (plot == null) return;

            // 种子无限：点击空地块即可种植，不再消耗种子。
            Hint($"播种「{plot.HerbName}」{plot.HerbTier}，需成长 {plot.GrowSeconds:0} 秒");
        }

        private void OnHarvested(FarmPlot plot)
        {
            // 种一颗种子，收一株植物（计入草药库存）。
            string name = plot != null ? plot.HerbName : null;
            ShopSession.AddHerbs(1);
            Hint(string.IsNullOrEmpty(name)
                ? $"收获草药 ×1（库存 {ShopSession.Herbs} 株）"
                : $"收获「{name}」×1（库存 {ShopSession.Herbs} 株）");
        }

        private void Hint(string message)
        {
            if (manager == null) manager = FarmManager.Instance;
            if (manager != null) manager.Hint(message);
            else Debug.Log("[FarmSeedBridge] " + message);
        }
    }
}
