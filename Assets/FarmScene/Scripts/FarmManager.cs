using System;
using System.Collections.Generic;
using PotionLab.UI;
using PotionShop;
using UnityEngine;

namespace FarmScene
{
    public enum FarmSpellType
    {
        Sun = 0,
        Rain = 1
    }

    /// <summary>
    /// 种田模块的运行时主体：持有 9 个地块、技能点、背包，并派发阳光 / 降雨。
    ///
    /// 规则：
    ///  - 初始只开放 2 个地块，其余锁定；
    ///  - 每次收获获得 1 技能点，消耗技能点解锁下一块地（按 plots 数组顺序）；
    ///  - 阳光与水分各 0..1，生长度 = min(阳光, 水分)，两者都满才成熟；
    ///  - 法术对“所有生长中的地块”生效。
    /// </summary>
    public class FarmManager : MonoBehaviour
    {
        public static FarmManager Instance { get; private set; }

        [Header("地块（按解锁顺序排列，前 N 个初始开放）")]
        public FarmPlot[] plots;

        [Tooltip("初始开放的地块数量。")]
        public int initiallyUnlocked = 2;

        [Tooltip("解锁下一块地消耗的技能点。")]
        public int unlockCost = 1;

        [Tooltip("每次收获获得的技能点。")]
        public int skillPointsPerHarvest = 1;

        [Header("运行时（只读）")]
        [SerializeField] private int skillPoints;

        public int SkillPoints => skillPoints;
        public int UnlockedCount { get; private set; }
        public bool AllUnlocked => plots != null && UnlockedCount >= plots.Length;

        public FarmBackpack Backpack { get; private set; }

        public event Action OnStateChanged;
        public event Action<string> OnHint;

        private void Awake()
        {
            Instance = this;

            Backpack = GetComponent<FarmBackpack>();
            if (Backpack == null) Backpack = gameObject.AddComponent<FarmBackpack>();

            if (plots == null || plots.Length == 0)
                plots = FindObjectsOfType<FarmPlot>();
        }

        private void Start()
        {
            ApplyInitialStates();
        }

        private bool initialStatesApplied;

        /// <summary>
        /// 把地块重置成初始开放状态。由 FarmManager.Start 和 FarmPlotPersist.Start 调用，
        /// 只执行一次 —— 保证「先重置，再按存档恢复」，读档不会被 Start 顺序打乱。
        /// </summary>
        public void ApplyInitialStates()
        {
            if (plots == null || initialStatesApplied) return;
            initialStatesApplied = true;

            UnlockedCount = 0;
            for (int i = 0; i < plots.Length; i++)
            {
                var plot = plots[i];
                if (plot == null) continue;
                bool open = i < initiallyUnlocked;
                plot.SetState(open ? PlotState.Empty : PlotState.Locked, true);
                if (open) UnlockedCount++;
            }

            // 名字排序会打乱“解锁顺序”，因此初始开放地块由 builder 明确指定；
            // 这里若发现前 N 个之外已经有开放地块，按实际开放数修正。
            UnlockedCount = CountUnlocked();
            OnStateChanged?.Invoke();
        }

        private int CountUnlocked()
        {
            int count = 0;
            if (plots == null) return count;
            for (int i = 0; i < plots.Length; i++)
                if (plots[i] != null && plots[i].State != PlotState.Locked) count++;
            return count;
        }

        public void Hint(string message)
        {
            if (!string.IsNullOrEmpty(message)) OnHint?.Invoke(message);
        }

        public void AddSkillPoints(int amount)
        {
            if (amount == 0) return;
            skillPoints = Mathf.Max(0, skillPoints + amount);
            OnStateChanged?.Invoke();
        }

        /// <summary>解锁下一块锁定地块。成功返回 true。</summary>
        public bool TryUnlockNextPlot()
        {
            if (plots == null || plots.Length == 0) return false;
            if (AllUnlocked)
            {
                Hint("所有地块都已解锁。");
                return false;
            }
            if (skillPoints < unlockCost)
            {
                Hint($"技能点不足：需要 {unlockCost} 点，收获作物可获得技能点。");
                return false;
            }

            for (int i = 0; i < plots.Length; i++)
            {
                var plot = plots[i];
                if (plot == null || plot.State != PlotState.Locked) continue;

                plot.SetState(PlotState.Empty);
                skillPoints -= unlockCost;
                UnlockedCount = CountUnlocked();
                Hint($"解锁成功：{plot.name}（消耗 {unlockCost} 技能点）");
                OnStateChanged?.Invoke();
                return true;
            }

            return false;
        }

        /// <summary>地块索引（按解锁顺序）。</summary>
        public int IndexOf(FarmPlot plot)
        {
            if (plots == null || plot == null) return -1;
            for (int i = 0; i < plots.Length; i++)
                if (plots[i] == plot) return i;
            return -1;
        }

        /// <summary>对全部生长中的地块施加一次阳光。</summary>
        public int CastSun(float amount)
        {
            int affected = ApplyToGrowing(plot => plot.AddSun(amount));
            Hint(affected > 0
                ? $"阳光 +{Mathf.RoundToInt(amount * 100f)}%（{affected} 块地）"
                : "没有生长中的作物。先种下植物并等它长叶。");
            return affected;
        }

        /// <summary>对全部生长中的地块施加一次降雨。</summary>
        public int CastRain(float amount)
        {
            int affected = ApplyToGrowing(plot => plot.AddWater(amount));
            Hint(affected > 0
                ? $"水分 +{Mathf.RoundToInt(amount * 100f)}%（{affected} 块地）"
                : "没有生长中的作物。先种下植物。");
            return affected;
        }

        /// <summary>降雨手势按住时逐帧补水（不刷提示）。</summary>
        public int AddRainContinuous(float amount)
        {
            return ApplyToGrowing(plot => plot.AddWater(amount));
        }

        public int CastSpell(FarmSpellType spell, float amount)
        {
            return spell == FarmSpellType.Sun ? CastSun(amount) : CastRain(amount);
        }

        private int ApplyToGrowing(Action<FarmPlot> apply)
        {
            if (plots == null) return 0;
            int affected = 0;
            for (int i = 0; i < plots.Length; i++)
            {
                var plot = plots[i];
                if (plot == null || plot.State != PlotState.Growing) continue;
                apply(plot);
                affected++;
            }
            return affected;
        }

        /// <summary>收割一块成熟地块：入背包、加技能点、地块回到空置。</summary>
        public bool Harvest(FarmPlot plot)
        {
            if (plot == null || plot.State != PlotState.Mature) return false;

            var harvestedId = plot.Herb != null ? plot.Herb.id : null;
            plot.CompleteHarvest();
            PotionShop.FarmBagSync.Add(harvestedId);
            Backpack.Add("草药", 1);
            AddSkillPoints(skillPointsPerHarvest);
            Hint($"收获草药 ×1（背包共 {Backpack.Get("草药")}，技能点 +{skillPointsPerHarvest}）");
            UIRewardView.Instance?.ShowHerb(plot.Herb != null ? plot.Herb.id : null);
            // 图鉴只统计成熟状态；只有首次解锁才亮红点（重复收获同一株不会再亮）。
            if (plot.Herb != null)
                ShopSession.UnlockHerbAndMarkNew(plot.Herb.id);
            OnStateChanged?.Invoke();
            return true;
        }

        /// <summary>找到离世界坐标最近、且满足条件的成熟地块。</summary>
        public FarmPlot FindNearestMature(Vector3 worldPosition, float radius)
        {
            if (plots == null) return null;
            FarmPlot best = null;
            float bestDistance = radius;
            for (int i = 0; i < plots.Length; i++)
            {
                var plot = plots[i];
                if (plot == null || plot.State != PlotState.Mature) continue;
                float distance = Vector3.Distance(worldPosition, plot.PlantWorldPosition);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = plot;
                }
            }
            return best;
        }

        /// <summary>找到世界坐标下方最近的空置（已解锁）地块，用于种子落地。</summary>
        public FarmPlot FindPlantableAt(Vector3 worldPosition, float radius)
        {
            if (plots == null) return null;
            FarmPlot best = null;
            float bestDistance = radius;
            for (int i = 0; i < plots.Length; i++)
            {
                var plot = plots[i];
                if (plot == null || !plot.CanPlant) continue;
                float distance = plot.DistanceToTop(worldPosition);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = plot;
                }
            }
            return best;
        }

        /// <summary>调试/演示用：立即种满所有已开放地块。</summary>
        public void DebugPlantAll()
        {
            if (plots == null) return;
            for (int i = 0; i < plots.Length; i++)
            {
                var plot = plots[i];
                if (plot != null && plot.CanPlant) plot.Plant();
            }
        }
    }
}
