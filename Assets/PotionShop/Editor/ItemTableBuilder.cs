using System.Collections.Generic;
using System.IO;
using System.Text;
using PotionLab;
using UnityEditor;
using UnityEngine;

namespace PotionShop.Editor
{
    /// <summary>
    /// 生成统一的「道具表格」<c>Assets/Resources/ItemTable.asset</c>：
    /// 草药 20 行（六维 + 4 状态模型 + 成熟需求）与魔药若干行（成品六维 + 瓶身 + 颜色）合在一张表里。
    ///
    /// 数据来源：
    ///  - 草药：<c>Resources/HerbAttributes.json</c> + <c>Assets/Herbs/Prefabs</c>；
    ///  - 魔药：<c>Resources/PotionDefinitions.json</c>（可编辑，缺失时会生成默认表）；
    ///  - 旧 <c>Resources/HerbCatalog.asset</c> 里手动调过的成熟需求会迁移过来，迁移后删除旧资产。
    /// </summary>
    public static class ItemTableBuilder
    {
        public const string TablePath = "Assets/Resources/ItemTable.asset";
        public const string LegacyHerbCatalogPath = "Assets/Resources/HerbCatalog.asset";
        public const string PotionDefsPath = "Assets/Resources/PotionDefinitions.json";
        public const string PrefabDir = "Assets/Herbs/Prefabs";
        public const string BottlePrefabPath = "Assets/PotionLab/Prefabs/PotionBottle.prefab";
        public const string DocPath = "Docs/道具表格.md";

        private static readonly string[] StateSuffixes = { "Sprout", "Mature", "Grind", "Ball" };

        [MenuItem("PotionShop/刷新道具表格", false, 22)]
        public static void RefreshMenu()
        {
            EnsureItemTable();
            AssetDatabase.SaveAssets();
            Debug.Log("[ItemTableBuilder] 道具表格已刷新：" + TablePath);
        }

        /// <summary>兼容旧菜单：刷新草药目录 = 刷新道具表格。</summary>
        [MenuItem("PotionShop/刷新草药目录", false, 23)]
        public static void RefreshLegacyMenu()
        {
            EnsureItemTable();
            AssetDatabase.SaveAssets();
            Debug.Log("[ItemTableBuilder] 旧的「草药目录」已并入道具表格：" + TablePath);
        }

        public static ItemTable EnsureItemTable()
        {
            EnsureFolder("Assets", "Resources");
            EnsurePotionDefinitions();

            var table = AssetDatabase.LoadAssetAtPath<ItemTable>(TablePath);
            if (table == null)
            {
                table = ScriptableObject.CreateInstance<ItemTable>();
                AssetDatabase.CreateAsset(table, TablePath);
            }

            // 旧 HerbCatalog 里的手动调参（成熟时间等）迁移过来。
            var legacy = AssetDatabase.LoadAssetAtPath<HerbCatalog>(LegacyHerbCatalogPath);
            var tuned = new Dictionary<string, HerbCatalog.Entry>();
            if (legacy != null && legacy.entries != null)
                foreach (var entry in legacy.entries)
                    if (entry != null && !string.IsNullOrEmpty(entry.id)) tuned[entry.id] = entry;

            var items = new List<ItemTable.ItemDefinition>();
            int missingModels = 0;

            // ── 草药 20 行 ──
            HerbAttributeDatabase.EnsureLoaded();
            var database = HerbAttributeDatabase.Data;
            var modelsById = ScanHerbModels();
            if (database != null && database.herbs != null)
            {
                for (int i = 0; i < database.herbs.Count; i++)
                {
                    var herb = database.herbs[i];
                    if (herb == null || string.IsNullOrEmpty(herb.id)) continue;

                    int tierRank = TierRank(herb.tier);
                    var def = new ItemTable.ItemDefinition
                    {
                        id = herb.id,
                        kind = ItemKind.Herb,
                        nameZh = herb.nameZh,
                        category = BackpackCategory.Herb,
                        tier = herb.tier,
                        tierRank = tierRank,
                        quality = ItemTable.ItemDefinition.QualityFromTierRank(tierRank),
                        initial = herb.InitialAttributes,
                        ground = herb.GroundAttributes,
                        models = new ItemTable.ModelSet()
                    };

                    ItemTable.ModelSet set;
                    if (modelsById.TryGetValue(herb.id, out set))
                    {
                        def.models = set;
                    }
                    else
                    {
                        missingModels++;
                    }

                    if (tuned.TryGetValue(herb.id, out var old))
                    {
                        def.growSeconds = old.growSeconds;
                        def.sunNeed = old.sunNeed;
                        def.waterNeed = old.waterNeed;
                        def.extraRequirements = old.extraRequirements ?? new List<HerbCatalog.GrowthRequirement>();
                    }
                    else
                    {
                        def.growSeconds = DefaultGrowSeconds(def.tierRank);
                        def.sunNeed = 1f;
                        def.waterNeed = 1f;
                        def.extraRequirements = new List<HerbCatalog.GrowthRequirement>();
                    }

                    items.Add(def);
                }
            }

            // ── 魔药 N 行 ──
            int potionCount = AppendPotions(items);

            table.items = items;
            table.herbTierWeights = legacy != null && legacy.tierWeights != null
                ? legacy.tierWeights
                : new[] { 50, 30, 15, 5 };

            EditorUtility.SetDirty(table);
            AssetDatabase.SaveAssets();

            // 只保留一张表：迁移完成后删除旧草药目录资产。
            if (legacy != null)
            {
                AssetDatabase.DeleteAsset(LegacyHerbCatalogPath);
                Debug.Log("[ItemTableBuilder] 已删除旧的 HerbCatalog.asset（数据已并入道具表格）");
            }

            WriteDoc(table);
            AssetDatabase.Refresh();

            Debug.Log($"[ItemTableBuilder] 道具表格 {items.Count} 行：草药 {table.CountOf(ItemKind.Herb)}" +
                      $"（缺模型 {missingModels}）、魔药 {potionCount}；成熟时间：普通 {DefaultGrowSeconds(0)}s / " +
                      $"优秀 {DefaultGrowSeconds(1)}s / 精英 {DefaultGrowSeconds(2)}s / 传说 {DefaultGrowSeconds(3)}s");
            return table;
        }

        public static float DefaultGrowSeconds(int tierRank)
        {
            switch (tierRank)
            {
                case 0: return 12f;
                case 1: return 24f;
                case 2: return 40f;
                case 3: return 60f;
                default: return 12f;
            }
        }

        public static int TierRank(string tierNameZh)
        {
            switch (tierNameZh)
            {
                case "普通": return 0;
                case "优秀": return 1;
                case "精英": return 2;
                case "传说": return 3;
                default: return 0;
            }
        }

        // ── 魔药定义 ────────────────────────────────────────────

        [System.Serializable]
        private class PotionDefFile
        {
            public string schema;
            public string note;
            public List<PotionDef> potions;
        }

        [System.Serializable]
        private class PotionDef
        {
            public string id;
            public string nameZh;
            public string tier;
            public string color;
            public PotionDefAxes attributes;
        }

        [System.Serializable]
        private class PotionDefAxes
        {
            public float cute, elegant, power, land, sky, ocean;
        }

        private static int AppendPotions(List<ItemTable.ItemDefinition> items)
        {
            var asset = AssetDatabase.LoadAssetAtPath<TextAsset>(PotionDefsPath);
            if (asset == null)
            {
                Debug.LogWarning("[ItemTableBuilder] 缺少 " + PotionDefsPath);
                return 0;
            }

            PotionDefFile file = null;
            try { file = JsonUtility.FromJson<PotionDefFile>(asset.text); }
            catch (System.Exception ex) { Debug.LogError("[ItemTableBuilder] 魔药表解析失败：" + ex.Message); }

            if (file == null || file.potions == null) return 0;

            var bottle = AssetDatabase.LoadAssetAtPath<GameObject>(BottlePrefabPath);
            int added = 0;
            for (int i = 0; i < file.potions.Count; i++)
            {
                var p = file.potions[i];
                if (p == null || string.IsNullOrEmpty(p.id)) continue;

                Color color = Color.white;
                if (!string.IsNullOrEmpty(p.color)) ColorUtility.TryParseHtmlString(p.color, out color);

                var axes = p.attributes ?? new PotionDefAxes();
                var attributes = new PotionAttributes();
                attributes[PotionAxis.Cute] = axes.cute;
                attributes[PotionAxis.Elegant] = axes.elegant;
                attributes[PotionAxis.Power] = axes.power;
                attributes[PotionAxis.Land] = axes.land;
                attributes[PotionAxis.Sky] = axes.sky;
                attributes[PotionAxis.Ocean] = axes.ocean;

                items.Add(new ItemTable.ItemDefinition
                {
                    id = p.id,
                    kind = ItemKind.Potion,
                    nameZh = string.IsNullOrEmpty(p.nameZh) ? p.id : p.nameZh,
                    category = BackpackCategory.Prop,
                    tier = p.tier,
                    tierRank = TierRank(p.tier),
                    quality = PotionQuality.Of(attributes),
                    initial = attributes.Clone(),
                    ground = attributes,
                    color = color,
                    model = bottle,
                    matchable = true
                });
                added++;
            }
            return added;
        }

        private static void EnsurePotionDefinitions()
        {
            if (AssetDatabase.LoadAssetAtPath<TextAsset>(PotionDefsPath) != null) return;

            EnsureFolder("Assets", "Resources");
            var json = @"{
  ""schema"": ""potion-definitions/v1"",
  ""note"": ""魔药定义表：任意药水匹配最近的一行来决定名字/图标。"",
  ""potions"": [
    { ""id"": ""P_void"", ""nameZh"": ""空白药水"", ""tier"": ""普通"", ""color"": ""#C9C6BF"",
      ""attributes"": { ""cute"": 0, ""elegant"": 0, ""power"": 0, ""land"": 0, ""sky"": 0, ""ocean"": 0 } },
    { ""id"": ""P_all9"", ""nameZh"": ""满配药水"", ""tier"": ""传说"", ""color"": ""#F2C94C"",
      ""attributes"": { ""cute"": 9, ""elegant"": 9, ""power"": 9, ""land"": 9, ""sky"": 9, ""ocean"": 9 } }
  ]
}";
            File.WriteAllText(PotionDefsPath, json, new UTF8Encoding(false));
            AssetDatabase.ImportAsset(PotionDefsPath);
            Debug.Log("[ItemTableBuilder] 已生成默认魔药表：" + PotionDefsPath);
        }

        // ── 模型扫描 ────────────────────────────────────────────

        private static Dictionary<string, ItemTable.ModelSet> ScanHerbModels()
        {
            var result = new Dictionary<string, ItemTable.ModelSet>();
            if (!Directory.Exists(PrefabDir))
            {
                Debug.LogWarning("[ItemTableBuilder] 找不到草药预制体目录：" + PrefabDir);
                return result;
            }

            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { PrefabDir }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var fileName = Path.GetFileNameWithoutExtension(path);
                int underscore = fileName.IndexOf('_');
                if (underscore <= 1) continue;

                string id = fileName.Substring(0, underscore);
                if (id.Length < 2 || id[0] != 'H') continue;

                string suffix = null;
                foreach (var candidate in StateSuffixes)
                {
                    if (fileName.EndsWith("_" + candidate, System.StringComparison.Ordinal))
                    {
                        suffix = candidate;
                        break;
                    }
                }
                if (suffix == null) continue;

                if (!result.TryGetValue(id, out var set))
                {
                    set = new ItemTable.ModelSet();
                    result[id] = set;
                }

                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                switch (suffix)
                {
                    case "Sprout": set.sprout = prefab; break;
                    case "Mature": set.mature = prefab; break;
                    case "Grind": set.grind = prefab; break;
                    case "Ball": set.ball = prefab; break;
                }
            }
            return result;
        }

        // ── 文档 ────────────────────────────────────────────────

        private static void WriteDoc(ItemTable table)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# 道具表格（草药 + 魔药）");
            sb.AppendLine();
            sb.AppendLine("> 运行时资产：`Assets/Resources/ItemTable.asset`");
            sb.AppendLine("> 生成菜单：**PotionShop/刷新道具表格**");
            sb.AppendLine("> 六维顺序：可爱 / 优雅 / 力量 / 陆地 / 天空 / 海洋（0–9）");
            sb.AppendLine();
            sb.AppendLine($"共 **{table.Count}** 行：草药 {table.CountOf(ItemKind.Herb)}、魔药 {table.CountOf(ItemKind.Potion)}。");
            sb.AppendLine();

            sb.AppendLine("## 草药");
            sb.AppendLine();
            sb.AppendLine("| id | 名称 | 品质 | 设计档位 | 成长(s) | 阳光 | 水分 | 初始六维 | 研磨后六维 | 模型 |");
            sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|");
            foreach (var def in table.Herbs)
            {
                int models = 0;
                if (def.models != null)
                {
                    if (def.models.sprout != null) models++;
                    if (def.models.mature != null) models++;
                    if (def.models.grind != null) models++;
                    if (def.models.ball != null) models++;
                }
                sb.AppendLine($"| {def.id} | {def.DisplayName} | **{def.quality}** | {def.tier} | {def.growSeconds:0.#} | {def.sunNeed:0.##} | {def.waterNeed:0.##} | " +
                              $"{ItemTable.Describe(def.initial)} | {ItemTable.Describe(def.ground)} | {models}/4 |");
            }
            sb.AppendLine();

            sb.AppendLine("## 魔药");
            sb.AppendLine();
            sb.AppendLine("| id | 名称 | 品质 | 六维总和 | 六维 | 颜色 | 匹配 |");
            sb.AppendLine("|---|---|---|---|---|---|---|");
            foreach (var def in table.Potions)
            {
                float sum = 0f;
                for (int i = 0; i < PotionAttributes.AxisCount; i++) sum += def.ground[i];
                sb.AppendLine($"| {def.id} | {def.DisplayName} | **{def.quality}** | {sum:0.#} | {ItemTable.Describe(def.ground)} | " +
                              $"#{ColorUtility.ToHtmlStringRGB(def.color)} | {(def.matchable ? "是" : "否")} |");
            }
            sb.AppendLine();
            sb.AppendLine("> 品质 1–5，数字越大越稀有。草药按设计档位（普通 1 / 优秀 2 / 精英 3 / 传说 4）；");
            sb.AppendLine("> 魔药按六维总和 0–54 分 5 档：`0:0:0:0:0:0` = 1、`9:9:9:9:9:9` = 5，每瓶新生成的药水自动计算品质。");
            sb.AppendLine("> 任意一瓶药水会按六维「最近匹配」到上面某一行（命名 / 图标）；空白药水命中 `P_void`。");

            var full = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), DocPath));
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            File.WriteAllText(full, sb.ToString(), new UTF8Encoding(false));
        }

        private static void EnsureFolder(string parent, string child)
        {
            if (!AssetDatabase.IsValidFolder(parent + "/" + child))
                AssetDatabase.CreateFolder(parent, child);
        }
    }
}
