using System;
using System.Collections.Generic;
using UnityEngine;

namespace PotionLab
{
    /// <summary>
    /// 20 株草药的总目录：六维属性 + 4 个状态的模型（嫩芽 / 成熟 / 研磨 / 材质球）+ 成熟需求。
    ///
    /// 数据由统一道具表格（<c>ItemTable</c>）提供，见编辑器脚本 <c>ItemTableBuilder</c>：从 <c>Resources/HerbAttributes.json</c> 与
    /// <c>Assets/Herbs/Prefabs</c> 生成到 <c>Assets/Resources/HerbCatalog.asset</c>；
    /// 运行时通过 <see cref="Load"/> 取用，种植园与魔药工坊共用。
    ///
    /// 成熟需求目前只有「阳光 / 水分 + 成长时间」；更高品质用更长的成长时间区分。
    /// 后续新增需求（温度、月光、肥料…）时，在 <see cref="Entry.growSeconds"/> 同级加字段，
    /// 并在 <c>FarmPlot</c> 的 <c>EvaluateRequirements</c> 里加一项判定即可（已留出扩展点）。
    /// </summary>
    [CreateAssetMenu(fileName = "HerbCatalog", menuName = "PotionLab/草药目录")]
    public class HerbCatalog : ScriptableObject
    {
        public const string ResourcePath = "HerbCatalog";

        [Serializable]
        public class ModelSet
        {
            public GameObject sprout;   // 嫩芽：种下后到成熟前
            public GameObject mature;   // 成熟：收割前
            public GameObject grind;    // 研磨：在研磨钵里
            public GameObject ball;     // 材质球：抓起研磨后的素材
        }

        [Serializable]
        public class Entry
        {
            public string id;
            public string nameZh;
            public string tier;          // 普通 / 优秀 / 精英 / 传说
            public int tierRank;         // 0..3
            [Tooltip("品质 1–5（由 ItemTable 提供，草药目前为 1–4）。")]
            public int quality = 1;
            public PotionAttributes initial = new PotionAttributes();
            public PotionAttributes ground = new PotionAttributes();
            public ModelSet models = new ModelSet();

            [Header("成熟需求（当前：阳光 / 水分 / 成长时间）")]
            [Tooltip("成熟所需的成长时间（秒）。品质越高越长。")]
            public float growSeconds = 12f;
            [Tooltip("成熟需要的阳光（0–1）。")]
            public float sunNeed = 1f;
            [Tooltip("成熟需要的水分（0–1）。")]
            public float waterNeed = 1f;

            /// <summary>未来需求的预留位：例如 { id="temperature", label="温度", threshold=1 }。</summary>
            public List<GrowthRequirement> extraRequirements = new List<GrowthRequirement>();
        }

        /// <summary>
        /// 一条可扩展的成熟需求：由其他系统写入 <see cref="value"/>（0–1 的满足度），
        /// 达到 <see cref="threshold"/> 才算满足。这样以后加「温度 / 月光 / 肥料」不用改结构。
        /// </summary>
        [Serializable]
        public class GrowthRequirement
        {
            public string id;
            public string label;
            [Range(0f, 1f)] public float threshold = 1f;
            [Range(0f, 1f)] public float value;
            public bool enabled = true;
        }

        public List<Entry> entries = new List<Entry>();

        [Header("播种随机权重（普通 / 优秀 / 精英 / 传说）")]
        public int[] tierWeights = { 50, 30, 15, 5 };

        private Dictionary<string, Entry> lookup;

        public int Count => entries != null ? entries.Count : 0;

        private static HerbCatalog cached;

        /// <summary>
        /// 运行时视图：优先从统一「道具表格」（<see cref="ItemTable"/>）里的草药行构建；
        /// 表格缺失时才回退到旧的 HerbCatalog.asset。
        /// 这样草药数据只维护在一张表里，种植园 / 工坊的既有调用不用改。
        /// </summary>
        public static HerbCatalog Load()
        {
            if (cached != null) return cached;

            var table = ItemTable.Load();
            if (table != null && table.CountOf(ItemKind.Herb) > 0)
            {
                cached = CreateInstance<HerbCatalog>();
                cached.name = "HerbCatalog (from ItemTable)";
                cached.entries = new List<Entry>();
                cached.tierWeights = table.herbTierWeights;
                foreach (var def in table.Herbs)
                {
                    cached.entries.Add(new Entry
                    {
                        id = def.id,
                        nameZh = def.nameZh,
                        tier = def.tier,
                        tierRank = def.tierRank,
                        quality = def.quality,
                        initial = def.initial,
                        ground = def.ground,
                        models = new ModelSet
                        {
                            sprout = def.models != null ? def.models.sprout : null,
                            mature = def.models != null ? def.models.mature : null,
                            grind = def.models != null ? def.models.grind : null,
                            ball = def.models != null ? def.models.ball : null
                        },
                        growSeconds = def.growSeconds,
                        sunNeed = def.sunNeed,
                        waterNeed = def.waterNeed,
                        extraRequirements = def.extraRequirements
                    });
                }
                return cached;
            }

            cached = Resources.Load<HerbCatalog>(ResourcePath);
            if (cached == null)
                Debug.LogWarning("[HerbCatalog] 未找到 Resources/" + ResourcePath +
                                 ".asset，也未找到 Resources/ItemTable.asset（菜单 PotionShop/刷新道具表格 可生成）。");
            else if (cached.entries != null)
            {
                // 旧资产没有 quality 字段：按设计档位补 1–5。
                foreach (var entry in cached.entries)
                    if (entry != null && entry.quality <= 0)
                        entry.quality = Mathf.Clamp(entry.tierRank + 1, 1, 5);
            }
            return cached;
        }

        public static void Invalidate()
        {
            cached = null;
            ItemTable.Invalidate();
        }

        public Entry Get(string id)
        {
            if (entries == null || string.IsNullOrEmpty(id)) return null;
            if (lookup == null || lookup.Count != entries.Count)
            {
                lookup = new Dictionary<string, Entry>(entries.Count, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < entries.Count; i++)
                    if (entries[i] != null) lookup[entries[i].id] = entries[i];
            }
            Entry entry;
            return lookup.TryGetValue(id, out entry) ? entry : null;
        }

        /// <summary>按档位取所有草药。</summary>
        public List<Entry> GetByTier(string tierNameZh)
        {
            var result = new List<Entry>();
            if (entries == null) return result;
            for (int i = 0; i < entries.Count; i++)
                if (entries[i] != null && string.Equals(entries[i].tier, tierNameZh, StringComparison.Ordinal))
                    result.Add(entries[i]);
            return result;
        }

        /// <summary>播种时按档位权重随机一株；同一 seed 可复现（测试用）。</summary>
        /// <summary>
        /// 按种子随机抽一株草药。<paramref name="excludeIds"/> 里的草药不会出现在随机池里
        /// （例如 H01 绒球草固定由背包无限提供，不再从种植地里随机长出来）。
        /// </summary>
        public Entry PickForSeed(int seed, string[] excludeIds = null)
        {
            if (entries == null || entries.Count == 0) return null;

            var pool = new List<Entry>(entries.Count);
            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                if (e == null) continue;
                if (excludeIds != null && excludeIds.Length > 0 && System.Array.IndexOf(excludeIds, e.id) >= 0) continue;
                pool.Add(e);
            }
            if (pool.Count == 0)
                for (int i = 0; i < entries.Count; i++) if (entries[i] != null) pool.Add(entries[i]);
            if (pool.Count == 0) return null;

            var rng = new System.Random(seed);
            int total = 0;
            for (int i = 0; i < 4; i++) total += Mathf.Max(0, WeightOf(i));
            if (total <= 0) return pool[rng.Next(pool.Count)];

            int roll = rng.Next(total);
            int tierRank = 0;
            for (int i = 0; i < 4; i++)
            {
                int weight = Mathf.Max(0, WeightOf(i));
                if (roll < weight) { tierRank = i; break; }
                roll -= weight;
            }

            var candidates = new List<Entry>();
            for (int i = 0; i < pool.Count; i++)
                if (pool[i].tierRank == tierRank) candidates.Add(pool[i]);
            if (candidates.Count == 0) candidates = pool;
            return candidates[rng.Next(candidates.Count)];
        }

        private int WeightOf(int tierRank)
        {
            if (tierWeights == null || tierRank >= tierWeights.Length) return 1;
            return tierWeights[tierRank];
        }

        /// <summary>把六维写进数组（日志 / 自测用）。</summary>
        public static string Describe(PotionAttributes attributes)
        {
            if (attributes == null) return "-";
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < PotionAttributes.AxisCount; i++)
            {
                if (i > 0) sb.Append('/');
                sb.Append(attributes[i].ToString("0.#"));
            }
            return sb.ToString();
        }
    }
}
