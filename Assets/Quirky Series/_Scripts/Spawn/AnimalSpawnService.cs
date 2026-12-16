using System.Collections.Generic;
using UnityEngine;

namespace QuirkySeries.Spawning
{
    /// <summary>
    /// 把 <see cref="AnimalAttributeDatabase"/> 里 180 只动物的六维数据接成刷出导演，
    /// 并负责输出可被其他系统直接消费的「刷出计划」。
    ///
    /// 典型用法：
    /// <code>
    /// var director = AnimalSpawnService.CreateDirector(seed: 42);
    /// SpawnRound round = director.RollNextRound();
    /// foreach (var plan in round.plans)
    /// {
    ///     // plan.target  → 目标魔药六维（0–9）
    ///     // plan.animals → 需要刷出的动物（prefabPath 可直接实例化）
    /// }
    /// </code>
    /// </summary>
    public static class AnimalSpawnService
    {
        private static List<AnimalProfile> cachedProfiles;

        /// <summary>从属性库读出 180 只动物的刷出档案。</summary>
        public static List<AnimalProfile> LoadProfiles(bool forceReload = false)
        {
            if (cachedProfiles != null && !forceReload) return cachedProfiles;

            AnimalAttributeDatabase.EnsureLoaded();
            var database = AnimalAttributeDatabase.Data;
            var result = new List<AnimalProfile>(database != null && database.animals != null ? database.animals.Count : 0);

            if (database != null && database.animals != null)
            {
                for (int i = 0; i < database.animals.Count; i++)
                {
                    var entry = database.animals[i];
                    if (entry == null || entry.attributes == null) continue;

                    result.Add(new AnimalProfile
                    {
                        id = entry.id,
                        nameZh = entry.nameZh,
                        biome = entry.biome,
                        megaPack = entry.megaPack,
                        prefabPath = entry.prefab,
                        attributes = new PotionProfile(
                            entry.attributes.cute,
                            entry.attributes.elegant,
                            entry.attributes.power,
                            entry.attributes.land,
                            entry.attributes.sky,
                            entry.attributes.ocean)
                    });
                }
            }

            cachedProfiles = result;
            return result;
        }

        /// <summary>创建刷出导演；同一个 seed 必得同一套轮次。</summary>
        public static AnimalSpawnDirector CreateDirector(int seed = 0, bool forceReload = false)
        {
            return new AnimalSpawnDirector(LoadProfiles(forceReload), seed);
        }

        /// <summary>把刷出计划导出成 JSON，便于交给外部系统或落盘。</summary>
        public static string ToJson(SpawnRound round, bool pretty = true)
        {
            return round == null ? "{}" : JsonUtility.ToJson(round, pretty);
        }

        /// <summary>把目标六维转成魔药系统的 PotionAttributes（可直接参与配方计算）。</summary>
        public static PotionLab.PotionAttributes ToPotionAttributes(PotionProfile profile)
        {
            var attributes = new PotionLab.PotionAttributes();
            if (profile == null) return attributes;

            attributes[PotionLab.PotionAxis.Cute] = profile[PotionAxis.Cute];
            attributes[PotionLab.PotionAxis.Elegant] = profile[PotionAxis.Elegant];
            attributes[PotionLab.PotionAxis.Power] = profile[PotionAxis.Power];
            attributes[PotionLab.PotionAxis.Land] = profile[PotionAxis.Land];
            attributes[PotionLab.PotionAxis.Sky] = profile[PotionAxis.Sky];
            attributes[PotionLab.PotionAxis.Ocean] = profile[PotionAxis.Ocean];
            return attributes;
        }

        /// <summary>清空缓存（改过 JSON 数据后调用）。</summary>
        public static void Invalidate()
        {
            cachedProfiles = null;
        }
    }
}
