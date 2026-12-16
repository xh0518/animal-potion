using System;
using System.Collections.Generic;
using UnityEngine;
using PotionLab;

namespace QuirkySeries
{
    /// <summary>
    /// Quirky Series 180 只动物的六维属性库。
    /// 数据源：Assets/Resources/AnimalAttributes.json（每维 0–9，一位小数）。
    /// 轴顺序与 <see cref="PotionAxis"/> 完全一致：可爱 / 优雅 / 力量 / 陆地 / 天空 / 海洋，
    /// 因此可直接转换成 <see cref="PotionAttributes"/> 参与魔药配方计算。
    /// </summary>
    public static class AnimalAttributeDatabase
    {
        /// <summary>Resources 下的文件名（不含扩展名）。</summary>
        public const string ResourcePath = "AnimalAttributes";

        [Serializable]
        public class ScaleInfo
        {
            public float min;
            public float max;
            public int decimals;
        }

        /// <summary>六维原始数值，字段名与 JSON 一致。</summary>
        [Serializable]
        public class SixAxis
        {
            public float cute;
            public float elegant;
            public float power;
            public float land;
            public float sky;
            public float ocean;

            /// <summary>按 PotionAxis 顺序装填成魔药六维（自动 Clamp 到 0–9）。</summary>
            public PotionAttributes ToPotionAttributes()
            {
                var attributes = new PotionAttributes();
                attributes[PotionAxis.Cute] = cute;
                attributes[PotionAxis.Elegant] = elegant;
                attributes[PotionAxis.Power] = power;
                attributes[PotionAxis.Land] = land;
                attributes[PotionAxis.Sky] = sky;
                attributes[PotionAxis.Ocean] = ocean;
                return attributes;
            }
        }

        [Serializable]
        public class AnimalEntry
        {
            public string id;
            public string nameEn;
            public string nameZh;
            public string megaPack;
            public string biome;
            public string note;
            public string prefab;
            public SixAxis attributes;

            public PotionAttributes ToPotionAttributes() => attributes != null ? attributes.ToPotionAttributes() : new PotionAttributes();
        }

        [Serializable]
        public class Database
        {
            public string schema;
            public string generatedFor;
            public ScaleInfo scale;
            public string[] axisOrder;
            public string[] axisNamesZh;
            public List<AnimalEntry> animals;
        }

        private static Database database;
        private static Dictionary<string, AnimalEntry> lookup;

        /// <summary>整表数据；首次访问时从 Resources 读取，失败则返回空表。</summary>
        public static Database Data
        {
            get
            {
                EnsureLoaded();
                return database;
            }
        }

        public static int Count
        {
            get
            {
                EnsureLoaded();
                return database != null && database.animals != null ? database.animals.Count : 0;
            }
        }

        public static void EnsureLoaded()
        {
            if (database != null) return;
            Reload();
        }

        public static void Reload()
        {
            database = null;
            lookup = null;

            var asset = Resources.Load<TextAsset>(ResourcePath);
            if (asset == null)
            {
                Debug.LogWarning("[AnimalAttributeDatabase] 未找到 Resources/" + ResourcePath + ".json");
                database = new Database { animals = new List<AnimalEntry>() };
                lookup = new Dictionary<string, AnimalEntry>(StringComparer.OrdinalIgnoreCase);
                return;
            }

            database = JsonUtility.FromJson<Database>(asset.text);
            if (database == null || database.animals == null)
            {
                database = new Database { animals = new List<AnimalEntry>() };
            }

            lookup = new Dictionary<string, AnimalEntry>(database.animals.Count, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < database.animals.Count; i++)
            {
                var entry = database.animals[i];
                if (entry != null && !string.IsNullOrEmpty(entry.id))
                {
                    lookup[entry.id] = entry;
                }
            }
        }

        public static bool TryGet(string id, out AnimalEntry entry)
        {
            EnsureLoaded();
            entry = null;
            return !string.IsNullOrEmpty(id) && lookup != null && lookup.TryGetValue(id, out entry);
        }

        public static AnimalEntry Get(string id)
        {
            AnimalEntry entry;
            return TryGet(id, out entry) ? entry : null;
        }

        /// <summary>取某只动物的六维属性；找不到时返回全 0。</summary>
        public static PotionAttributes GetAttributes(string id)
        {
            var entry = Get(id);
            return entry != null ? entry.ToPotionAttributes() : new PotionAttributes();
        }

        /// <summary>按 Mega Pack 名筛选（如 "Mega Pack Vol.3"）。</summary>
        public static List<AnimalEntry> GetByMegaPack(string megaPack)
        {
            EnsureLoaded();
            var result = new List<AnimalEntry>();
            if (database == null || database.animals == null) return result;
            for (int i = 0; i < database.animals.Count; i++)
            {
                var entry = database.animals[i];
                if (entry != null && string.Equals(entry.megaPack, megaPack, StringComparison.OrdinalIgnoreCase))
                {
                    result.Add(entry);
                }
            }
            return result;
        }

        /// <summary>按生态区名筛选（如 "Arctic Vol.1"）。</summary>
        public static List<AnimalEntry> GetByBiome(string biome)
        {
            EnsureLoaded();
            var result = new List<AnimalEntry>();
            if (database == null || database.animals == null) return result;
            for (int i = 0; i < database.animals.Count; i++)
            {
                var entry = database.animals[i];
                if (entry != null && string.Equals(entry.biome, biome, StringComparison.OrdinalIgnoreCase))
                {
                    result.Add(entry);
                }
            }
            return result;
        }
    }
}
