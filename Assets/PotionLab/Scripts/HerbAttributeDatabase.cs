using System;
using System.Collections.Generic;
using UnityEngine;

namespace PotionLab
{
    /// <summary>
    /// 20 株草药的六维属性库。
    /// 数据源：<c>Assets/Resources/HerbAttributes.json</c>（由 Docs/HerbDesign/草药名单与六维属性.md 生成）。
    ///
    /// 每株草药有两套六维：
    /// <list type="bullet">
    /// <item><c>initial</c> 初始六维：0–1，表现「素材尚未激活」，对应 <see cref="IngredientItem.Base"/>。</item>
    /// <item><c>ground</c> 研磨后六维：每维 ≥ 1，对应 <see cref="IngredientItem.Cap"/>，研磨会从当前值向它逼近。</item>
    /// </list>
    /// </summary>
    public static class HerbAttributeDatabase
    {
        public const string ResourcePath = "HerbAttributes";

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
        public class TierInfo
        {
            public string id;
            public string nameZh;
            public int maxAxis;
            public int[] sumRange;
        }

        [Serializable]
        public class HerbEntry
        {
            public string id;
            public string nameZh;
            public string tier;
            public string role;
            public SixAxis initial;
            public SixAxis ground;

            public PotionAttributes InitialAttributes => initial != null ? initial.ToPotionAttributes() : new PotionAttributes();
            public PotionAttributes GroundAttributes => ground != null ? ground.ToPotionAttributes() : new PotionAttributes();
        }

        [Serializable]
        public class Database
        {
            public string schema;
            public string source;
            public ScaleInfo scale;
            public string[] axisOrder;
            public string[] axisNamesZh;
            public List<TierInfo> tiers;
            public List<HerbEntry> herbs;
        }

        private static Database database;
        private static Dictionary<string, HerbEntry> lookup;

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
                return database != null && database.herbs != null ? database.herbs.Count : 0;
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
                Debug.LogWarning("[HerbAttributeDatabase] 未找到 Resources/" + ResourcePath + ".json");
                database = new Database { herbs = new List<HerbEntry>() };
                lookup = new Dictionary<string, HerbEntry>(StringComparer.OrdinalIgnoreCase);
                return;
            }

            database = JsonUtility.FromJson<Database>(asset.text);
            if (database == null || database.herbs == null)
            {
                database = new Database { herbs = new List<HerbEntry>() };
            }

            lookup = new Dictionary<string, HerbEntry>(database.herbs.Count, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < database.herbs.Count; i++)
            {
                var entry = database.herbs[i];
                if (entry != null && !string.IsNullOrEmpty(entry.id)) lookup[entry.id] = entry;
            }
        }

        public static bool TryGet(string id, out HerbEntry entry)
        {
            EnsureLoaded();
            entry = null;
            return !string.IsNullOrEmpty(id) && lookup != null && lookup.TryGetValue(id, out entry);
        }

        public static HerbEntry Get(string id)
        {
            HerbEntry entry;
            return TryGet(id, out entry) ? entry : null;
        }

        public static PotionAttributes GetInitial(string id)
        {
            var entry = Get(id);
            return entry != null ? entry.InitialAttributes : new PotionAttributes();
        }

        public static PotionAttributes GetGround(string id)
        {
            var entry = Get(id);
            return entry != null ? entry.GroundAttributes : new PotionAttributes();
        }

        /// <summary>按档位筛选（普通 / 优秀 / 精英 / 传说）。</summary>
        public static List<HerbEntry> GetByTier(string tierNameZh)
        {
            EnsureLoaded();
            var result = new List<HerbEntry>();
            if (database == null || database.herbs == null) return result;
            for (int i = 0; i < database.herbs.Count; i++)
            {
                var entry = database.herbs[i];
                if (entry != null && string.Equals(entry.tier, tierNameZh, StringComparison.Ordinal)) result.Add(entry);
            }
            return result;
        }

        public static void Invalidate()
        {
            database = null;
            lookup = null;
        }
    }
}
