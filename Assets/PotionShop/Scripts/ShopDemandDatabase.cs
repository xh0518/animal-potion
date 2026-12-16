using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PotionLab;
using UnityEngine;

namespace PotionShop
{
    /// <summary>客人需求的一轴期望：六维中的某一轴至少要达到 threshold。</summary>
    [Serializable]
    public class DemandRequirement
    {
        [Tooltip("Cute / Elegant / Power / Land / Sky / Ocean，也接受中文轴名。")]
        public string axis = "Cute";

        [Tooltip("客人期望的数值（0–9）。实际值 / 期望值 = 该轴的满足比例。")]
        public float threshold = 2f;

        [Tooltip("多轴需求时的权重。")]
        public float weight = 1f;

        [NonSerialized] private PotionAxis parsedAxis = PotionAxis.Cute;
        [NonSerialized] private bool parsed;

        public PotionAxis Axis
        {
            get
            {
                if (!parsed)
                {
                    parsedAxis = ShopDemandDatabase.ParseAxis(axis);
                    parsed = true;
                }
                return parsedAxis;
            }
        }

        public string AxisNameZh => PotionAttributes.AxisNames[(int)Axis];
    }

    /// <summary>一位可配置的客人需求：气泡文案 + 若干轴期望。</summary>
    [Serializable]
    public class DemandDefinition
    {
        public string id;
        public string bubble;
        public DemandRequirement[] requirements;

        public bool IsValid => requirements != null && requirements.Length > 0;
    }

    /// <summary>一档满意度对应的奖励。</summary>
    [Serializable]
    public class RewardEntry
    {
        public int seeds;
        public int coins;
        public int herbs;
        public string bubble;
    }

    /// <summary>满意 / 普通 / 失望三档奖励表（奖励规则先占位，后面按需求再调）。</summary>
    [Serializable]
    public class RewardTable
    {
        public RewardEntry satisfied = new RewardEntry { seeds = 3, coins = 12, herbs = 1, bubble = "太满意了！这是谢礼～" };
        public RewardEntry normal = new RewardEntry { seeds = 1, coins = 5, herbs = 0, bubble = "还不错，谢谢你。" };
        public RewardEntry disappointed = new RewardEntry { seeds = 0, coins = 0, herbs = 0, bubble = "唉…这不是我想要的感觉。" };
    }

    [Serializable]
    public class ShopDemandFile
    {
        public string schema;
        public string note;
        public float satisfiedThreshold = 1f;
        public float normalThreshold = 0.5f;
        public float defaultCooldown = 0.8f;
        public RewardTable rewards = new RewardTable();
        public DemandDefinition[] demands;
    }

    public enum SatisfactionTier
    {
        Disappointed = 0,
        Normal = 1,
        Satisfied = 2
    }

    /// <summary>一次满意度判定结果，供气泡 / HUD / 日志复用。</summary>
    public struct DemandMatch
    {
        public DemandDefinition demand;
        public float ratio;          // 0..n（1.0 = 刚好达到期望；>1 = 超出期望）
        public SatisfactionTier tier;
        public string breakdown;     // 例如 "可爱 6.8/2.0"
        public string tierName;
        public RewardEntry reward;
    }

    /// <summary>
    /// 客人需求库：从 Resources/ShopDemands.json 读取可配置需求与奖励表。
    /// 判定规则（与需求一致）：
    ///   每轴满足比例 = clamp(实际值 / 期望值, 0, 1)；
    ///   总体比例 = 各轴按权重平均；
    ///   比例 &gt; satisfiedThreshold(默认 1.0，即“高于期望”) → 满意
    ///   比例 ∈ [normalThreshold(0.5), 1.0] → 普通
    ///   比例 &lt; 0.5 → 失望
    /// 例：期望可爱 2，实际 1 → 0.5 普通；实际 2 → 1.0 普通（不含 100%）；实际 &gt;2 → 满意。
    /// </summary>
    public static class ShopDemandDatabase
    {
        public const string ResourcePath = "ShopDemands";

        private static ShopDemandFile data;

        public static ShopDemandFile Data
        {
            get
            {
                if (data == null) Reload();
                return data;
            }
        }

        public static void Reload()
        {
            data = null;
            var asset = Resources.Load<TextAsset>(ResourcePath);
            if (asset == null)
            {
                Debug.LogWarning("[ShopDemandDatabase] 未找到 Resources/" + ResourcePath + ".json，使用内置默认需求。");
                data = BuildFallback();
                return;
            }

            try
            {
                data = JsonUtility.FromJson<ShopDemandFile>(asset.text);
            }
            catch (Exception ex)
            {
                Debug.LogError("[ShopDemandDatabase] 解析需求表失败：" + ex.Message);
                data = null;
            }

            if (data == null || data.demands == null || data.demands.Length == 0)
            {
                Debug.LogWarning("[ShopDemandDatabase] 需求表为空，使用内置默认需求。");
                data = BuildFallback();
            }

            if (data.rewards == null) data.rewards = new RewardTable();
        }

        public static void Invalidate() => data = null;

        private static ShopDemandFile BuildFallback()
        {
            return new ShopDemandFile
            {
                schema = "potion-shop-demands/v1",
                satisfiedThreshold = 1f,
                normalThreshold = 0.5f,
                defaultCooldown = 0.8f,
                rewards = new RewardTable(),
                demands = new[]
                {
                    new DemandDefinition
                    {
                        id = "cute2",
                        bubble = "希望自己可爱一点",
                        requirements = new[] { new DemandRequirement { axis = "Cute", threshold = 2f } }
                    }
                }
            };
        }

        public static DemandDefinition Get(string id)
        {
            var list = Data.demands;
            if (list == null) return null;
            for (int i = 0; i < list.Length; i++)
                if (list[i] != null && string.Equals(list[i].id, id, StringComparison.OrdinalIgnoreCase))
                    return list[i];
            return null;
        }

        /// <summary>按轮次随机抽一条需求；同一 seed 结果可复现。</summary>
        public static DemandDefinition PickDemand(int seed, string avoidId = null)
        {
            var list = Data.demands;
            if (list == null || list.Length == 0) return BuildFallback().demands[0];

            var rng = new System.Random(seed);
            for (int attempt = 0; attempt < 6; attempt++)
            {
                var candidate = list[rng.Next(list.Length)];
                if (candidate == null || !candidate.IsValid) continue;
                if (avoidId != null && string.Equals(candidate.id, avoidId, StringComparison.Ordinal))
                    continue;
                return candidate;
            }
            return list[rng.Next(list.Length)];
        }

        public static RewardEntry RewardFor(SatisfactionTier tier)
        {
            var rewards = Data.rewards;
            switch (tier)
            {
                case SatisfactionTier.Satisfied: return rewards.satisfied;
                case SatisfactionTier.Normal: return rewards.normal;
                default: return rewards.disappointed;
            }
        }

        public static PotionAxis ParseAxis(string axis)
        {
            if (string.IsNullOrEmpty(axis)) return PotionAxis.Cute;
            switch (axis.Trim().ToLowerInvariant())
            {
                case "cute":
                case "可爱":
                    return PotionAxis.Cute;
                case "elegant":
                case "优雅":
                    return PotionAxis.Elegant;
                case "power":
                case "力量":
                    return PotionAxis.Power;
                case "land":
                case "陆地":
                    return PotionAxis.Land;
                case "sky":
                case "天空":
                    return PotionAxis.Sky;
                case "ocean":
                case "海洋":
                    return PotionAxis.Ocean;
                default:
                    Debug.LogWarning("[ShopDemandDatabase] 未知轴名：" + axis + "，按可爱处理。");
                    return PotionAxis.Cute;
            }
        }

        /// <summary>
        /// 用一瓶药水的属性判定当前客人需求的满足程度。
        /// </summary>
        public static DemandMatch Evaluate(DemandDefinition demand, PotionAttributes potion)
        {
            var result = new DemandMatch
            {
                demand = demand,
                ratio = 0f,
                tier = SatisfactionTier.Disappointed,
                breakdown = string.Empty
            };

            if (demand == null || !demand.IsValid || potion == null)
            {
                result.tierName = "失望";
                result.reward = RewardFor(result.tier);
                return result;
            }

            float weightedSum = 0f;
            float weightSum = 0f;
            bool allAboveExpectation = true;
            var sb = new StringBuilder();
            for (int i = 0; i < demand.requirements.Length; i++)
            {
                var req = demand.requirements[i];
                if (req == null) continue;
                float actual = potion[(int)req.Axis];
                float threshold = Mathf.Max(0.0001f, req.threshold);
                float rawRatio = actual / threshold;
                if (rawRatio <= satisfiedThresholdBias) allAboveExpectation = false;
                float weight = Mathf.Max(0.0001f, req.weight);
                weightedSum += Mathf.Clamp01(rawRatio) * weight;
                weightSum += weight;
                if (sb.Length > 0) sb.Append(" · ");
                sb.Append(req.AxisNameZh).Append(' ').Append(actual.ToString("0.0", CultureInfo.InvariantCulture))
                  .Append('/').Append(threshold.ToString("0.0", CultureInfo.InvariantCulture));
            }

            result.ratio = weightSum > 0f ? weightedSum / weightSum : 0f;
            result.breakdown = sb.ToString();

            // 「高于期望」才算满意：每一轴都要严格超过期望值（恰好 100% 归入普通档，与需求一致）。
            if (allAboveExpectation)
            {
                result.tier = SatisfactionTier.Satisfied;
            }
            else
            {
                result.tier = result.ratio >= Data.normalThreshold - 1e-4f
                    ? SatisfactionTier.Normal
                    : SatisfactionTier.Disappointed;
            }

            result.tierName = TierName(result.tier);
            result.reward = RewardFor(result.tier);
            return result;
        }

        /// <summary>浮点比较容差：ratio 必须严格大于 1 才算“超过期望”。</summary>
        private const float satisfiedThresholdBias = 1.0f + 1e-4f;

        public static SatisfactionTier Judge(float ratio, float satisfiedThreshold = 1f, float normalThreshold = 0.5f)
        {
            // 需求明确写「高于期望」才算满意：恰好 100% 归入普通档。
            if (ratio > satisfiedThreshold + 1e-4f) return SatisfactionTier.Satisfied;
            if (ratio >= normalThreshold - 1e-4f) return SatisfactionTier.Normal;
            return SatisfactionTier.Disappointed;
        }

        public static string TierName(SatisfactionTier tier)
        {
            switch (tier)
            {
                case SatisfactionTier.Satisfied: return "满意";
                case SatisfactionTier.Normal: return "普通";
                default: return "失望";
            }
        }

        /// <summary>
        /// 把需求的轴和阈值拼成明确的一行，例如「可爱 ≥ 2  优雅 ≥ 2」。
        /// </summary>
        public static string RequirementText(DemandDefinition demand)
        {
            if (demand == null || demand.requirements == null || demand.requirements.Length == 0) return "";
            var sb = new StringBuilder();
            for (int i = 0; i < demand.requirements.Length; i++)
            {
                var req = demand.requirements[i];
                if (req == null) continue;
                if (sb.Length > 0) sb.Append("  ");
                sb.Append(req.AxisNameZh).Append(" ")
                  .Append(req.threshold.ToString("0.#", CultureInfo.InvariantCulture))
                  .Append(" 以上");
            }
            return sb.ToString();
        }

        /// <summary>客人气泡里的完整需求：性格描述 + 每个属性一行「属性 ≥ 阈值」。</summary>
        public static string DemandBubbleText(DemandDefinition demand)
        {
            if (demand == null) return "";
            string req = "";
            if (demand.requirements != null)
            {
                for (int i = 0; i < demand.requirements.Length; i++)
                {
                    var r = demand.requirements[i];
                    if (r == null) continue;
                    if (req.Length > 0) req += "\n";
                    // 不用 ≥ 符号（真机 TMP 多图集/符号渲染不稳），改成文字表达：「可爱 1.5 以上」
                    req += r.AxisNameZh + " " + r.threshold.ToString("0.#", CultureInfo.InvariantCulture) + " 以上";
                }
            }
            if (string.IsNullOrEmpty(req)) return demand.bubble ?? "";
            return string.IsNullOrEmpty(demand.bubble) ? req : demand.bubble + "\n" + req;
        }

        /// <summary>把奖励表拼成气泡/HUD 用的一行文字。</summary>
        public static string RewardText(RewardEntry reward)
        {
            if (reward == null) return "无奖励";
            var parts = new List<string>(3);
            if (reward.coins > 0) parts.Add("金币 ×" + reward.coins);
            if (reward.seeds > 0) parts.Add("种子 ×" + reward.seeds);
            if (reward.herbs > 0) parts.Add("草药 ×" + reward.herbs);
            return parts.Count == 0 ? "无奖励" : string.Join("  ", parts);
        }
    }
}
