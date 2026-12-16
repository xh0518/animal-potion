using System;
using System.Collections.Generic;
using UnityEngine;

namespace PotionLab
{
    /// <summary>道具大类：草药素材 / 魔药成品。</summary>
    public enum ItemKind
    {
        Herb = 0,
        Potion = 1
    }

    /// <summary>
    /// 统一的「道具表格」：草药与魔药共用一张表。
    ///
    /// 每行 = 一个道具定义：
    ///  - 通用：id / 大类 / 名字 / 背包分类 / 品质；
    ///  - 六维：草药有「初始 / 研磨后」两套，魔药有「成品」一套；
    ///  - 草药：嫩芽/成熟/研磨/材质球 4 个状态模型 + 成熟需求（时间/阳光/水分/扩展需求）；
    ///  - 魔药：瓶身模型 + 颜色，并支持把任意六维「最近匹配」到表里的一条（命名 / 图标）。
    ///
    /// 数据由编辑器菜单 <b>PotionShop/刷新道具表格</b> 从
    /// <c>Resources/HerbAttributes.json</c> + <c>Assets/Herbs/Prefabs</c> + <c>Resources/PotionDefinitions.json</c>
    /// 生成到 <c>Assets/Resources/ItemTable.asset</c>；运行时用 <see cref="Load"/> 取用。
    /// </summary>
    [CreateAssetMenu(fileName = "ItemTable", menuName = "PotionLab/道具表格")]
    public class ItemTable : ScriptableObject
    {
        public const string ResourcePath = "ItemTable";
        public const string PotionDefinitionsResourcePath = "PotionDefinitions";

        [Serializable]
        public class ModelSet
        {
            public GameObject sprout;
            public GameObject mature;
            public GameObject grind;
            public GameObject ball;
        }

        [Serializable]
        public class ItemDefinition
        {
            [Header("通用")]
            public string id;
            public ItemKind kind = ItemKind.Herb;
            public string nameZh;
            public BackpackCategory category = BackpackCategory.Herb;
            public string tier;
            public int tierRank;

            [Tooltip("品质 1–5，数字越大越稀有。草药=设计档位+1（1–4）；魔药=按六维总和分区（1–5）。")]
            [Range(1, 5)] public int quality = 1;

            [Header("六维（草药：初始 / 研磨后；魔药：成品）")]
            public PotionAttributes initial = new PotionAttributes();
            public PotionAttributes ground = new PotionAttributes();

            [Header("草药：4 个状态模型 + 成熟需求")]
            public ModelSet models = new ModelSet();
            public float growSeconds = 12f;
            public float sunNeed = 1f;
            public float waterNeed = 1f;
            public List<HerbCatalog.GrowthRequirement> extraRequirements = new List<HerbCatalog.GrowthRequirement>();

            [Header("魔药：瓶身 + 颜色")]
            public GameObject model;
            public Color color = Color.white;
            [Tooltip("魔药是否按六维最近匹配到这一行（同一时间只会命中一条）。")]
            public bool matchable = true;

            public string DisplayName => string.IsNullOrEmpty(nameZh) ? id : nameZh;

            /// <summary>品质标签：「品质3」。</summary>
            public string QualityLabel => PotionQuality.Label(quality);

            /// <summary>把设计档位（0–3）换算成品质 1–4；以后加第 5 档时改这里即可。</summary>
            public static int QualityFromTierRank(int rank) => Mathf.Clamp(rank + 1, PotionQuality.Min, PotionQuality.Max);

            /// <summary>研磨后六维总和（草药品质参考）。</summary>
            public float GroundTotal
            {
                get
                {
                    if (ground == null) return 0f;
                    float sum = 0f;
                    for (int i = 0; i < PotionAttributes.AxisCount; i++) sum += ground[i];
                    return sum;
                }
            }
        }

        public List<ItemDefinition> items = new List<ItemDefinition>();

        [Header("播种时按品质抽草药的权重（普通 / 优秀 / 精英 / 传说）")]
        public int[] herbTierWeights = { 50, 30, 15, 5 };

        private Dictionary<string, ItemDefinition> lookup;

        private static ItemTable cached;

        public static ItemTable Load()
        {
            if (cached != null) return cached;
            cached = Resources.Load<ItemTable>(ResourcePath);
            return cached;
        }

        public static void Invalidate()
        {
            cached = null;
        }

        public int Count => items != null ? items.Count : 0;

        public int CountOf(ItemKind kind)
        {
            if (items == null) return 0;
            int n = 0;
            for (int i = 0; i < items.Count; i++)
                if (items[i] != null && items[i].kind == kind) n++;
            return n;
        }

        public ItemDefinition Get(string id)
        {
            if (items == null || string.IsNullOrEmpty(id)) return null;
            if (lookup == null || lookup.Count != items.Count)
            {
                lookup = new Dictionary<string, ItemDefinition>(items.Count, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < items.Count; i++)
                    if (items[i] != null && !string.IsNullOrEmpty(items[i].id)) lookup[items[i].id] = items[i];
            }
            ItemDefinition def;
            return lookup.TryGetValue(id, out def) ? def : null;
        }

        public List<ItemDefinition> OfKind(ItemKind kind)
        {
            var result = new List<ItemDefinition>();
            if (items == null) return result;
            for (int i = 0; i < items.Count; i++)
                if (items[i] != null && items[i].kind == kind) result.Add(items[i]);
            return result;
        }

        public List<ItemDefinition> Herbs => OfKind(ItemKind.Herb);
        public List<ItemDefinition> Potions => OfKind(ItemKind.Potion);

        /// <summary>按品质筛草药（普通 / 优秀 / 精英 / 传说）。</summary>
        public List<ItemDefinition> HerbsOfTier(string tierNameZh)
        {
            var result = new List<ItemDefinition>();
            if (items == null) return result;
            for (int i = 0; i < items.Count; i++)
                if (items[i] != null && items[i].kind == ItemKind.Herb
                    && string.Equals(items[i].tier, tierNameZh, StringComparison.Ordinal))
                    result.Add(items[i]);
            return result;
        }

        // ── 魔药：六维最近匹配 ───────────────────────────────────

        /// <summary>
        /// 把任意六维匹配到表里的魔药行（欧氏距离最近；全 0 会命中「空白药水」）。
        /// 找不到可匹配的魔药时返回 null。
        /// </summary>
        public ItemDefinition MatchPotion(PotionAttributes attributes)
        {
            if (attributes == null || items == null) return null;

            ItemDefinition best = null;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < items.Count; i++)
            {
                var def = items[i];
                if (def == null || def.kind != ItemKind.Potion || !def.matchable || def.ground == null) continue;

                float distance = 0f;
                for (int axis = 0; axis < PotionAttributes.AxisCount; axis++)
                {
                    float diff = attributes[axis] - def.ground[axis];
                    distance += diff * diff;
                }
                if (distance < bestDistance - 1e-6f)
                {
                    bestDistance = distance;
                    best = def;
                }
            }
            return best;
        }

        /// <summary>给一瓶药水起名：优先用表格里最近匹配的魔药名。</summary>
        public static string DescribePotion(PotionAttributes attributes)
        {
            var table = Load();
            var def = table != null ? table.MatchPotion(attributes) : null;
            if (def != null) return def.DisplayName;

            // 表格缺失时的兜底：按最高一维命名。
            if (attributes == null || attributes.IsZero()) return "空白药水";
            int best = 0;
            for (int i = 1; i < PotionAttributes.AxisCount; i++)
                if (attributes[i] > attributes[best]) best = i;
            return PotionAttributes.AxisNames[best] + "药水";
        }

        /// <summary>按品质权重抽一株草药（播种用）。</summary>
        public ItemDefinition PickHerb(int seed)
        {
            var herbs = Herbs;
            if (herbs.Count == 0) return null;

            var rng = new System.Random(seed);
            int total = 0;
            for (int i = 0; i < 4; i++) total += Mathf.Max(0, TierWeight(i));
            if (total <= 0) return herbs[rng.Next(herbs.Count)];

            int roll = rng.Next(total);
            int tierRank = 0;
            for (int i = 0; i < 4; i++)
            {
                int weight = Mathf.Max(0, TierWeight(i));
                if (roll < weight) { tierRank = i; break; }
                roll -= weight;
            }

            var candidates = new List<ItemDefinition>();
            for (int i = 0; i < herbs.Count; i++)
                if (herbs[i].tierRank == tierRank) candidates.Add(herbs[i]);
            if (candidates.Count == 0) candidates = herbs;
            return candidates[rng.Next(candidates.Count)];
        }

        private int TierWeight(int tierRank)
        {
            if (herbTierWeights == null || tierRank >= herbTierWeights.Length) return 1;
            return herbTierWeights[tierRank];
        }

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
