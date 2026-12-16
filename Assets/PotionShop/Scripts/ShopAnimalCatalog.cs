using System;
using System.Collections.Generic;
using System.Globalization;
using PotionLab;
using QuirkySeries;
using QuirkySeries.Spawning;
using UnityEngine;

namespace PotionShop
{
    /// <summary>
    /// 180 只动物预制体的引用目录（ScriptableObject）。
    /// 数据来自 Assets/Resources/AnimalAttributes.json，预制体引用由编辑器脚本
    /// <c>ShopSceneBuilder</c> / 菜单「PotionShop/刷新动物目录」生成——运行时 Resource 目录
    /// 里没有这些 prefab，所以必须靠资产引用才能在真机 / 打包里加载。
    /// </summary>
    [CreateAssetMenu(fileName = "ShopAnimalCatalog", menuName = "PotionShop/动物目录")]
    public class ShopAnimalCatalog : ScriptableObject
    {
        [Serializable]
        public class Entry
        {
            public string id;
            public string nameZh;
            public string biome;
            public string prefabPath;
            public GameObject prefab;
            [Tooltip("动物贴图（预制体材质上的 _MainTex）。运行时会用 URP/Unlit 重新组装材质，避免原包 shader 缺失时变成洋红。")]
            public Texture2D albedo;
            public PotionAttributes attributes = new PotionAttributes();

            [Tooltip("品质 1–5（按该动物的六维总和自动计算，与魔药同一套分区）。")]
            [Range(1, 5)] public int quality = 1;

            public string DisplayName => string.IsNullOrEmpty(nameZh) ? id : nameZh;

            public string QualityLabel => PotionQuality.Label(quality);
        }

        public List<Entry> entries = new List<Entry>();

        private Dictionary<string, Entry> lookup;

        public int Count => entries != null ? entries.Count : 0;

        public Entry Find(string id)
        {
            if (entries == null || string.IsNullOrEmpty(id)) return null;
            if (lookup == null || lookup.Count != entries.Count)
            {
                lookup = new Dictionary<string, Entry>(entries.Count, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < entries.Count; i++)
                {
                    var e = entries[i];
                    if (e != null && !string.IsNullOrEmpty(e.id)) lookup[e.id] = e;
                }
            }
            Entry entry;
            return lookup.TryGetValue(id, out entry) ? entry : null;
        }

        public List<Entry> WithPrefab()
        {
            var result = new List<Entry>();
            if (entries == null) return result;
            for (int i = 0; i < entries.Count; i++)
                if (entries[i] != null && entries[i].prefab != null) result.Add(entries[i]);
            return result;
        }

        /// <summary>
        /// 给全部动物生成 1–5 品质：按六维总和在动物目录内排名，均分成 5 档
        /// （最弱的 20% = 品质 1，最强的 20% = 品质 5）。这样 180 只动物能铺满 1–5。
        /// </summary>
        public void AssignRelativeQualities()
        {
            if (entries == null || entries.Count == 0) return;

            var valid = new List<Entry>(entries.Count);
            for (int i = 0; i < entries.Count; i++)
                if (entries[i] != null) valid.Add(entries[i]);
            if (valid.Count == 0) return;

            valid.Sort((a, b) => Sum(a.attributes).CompareTo(Sum(b.attributes)));
            int n = valid.Count;
            for (int i = 0; i < n; i++)
            {
                // i=0 → 1，i=n-1 → 5；每档约 n/5 只。
                int quality = 1 + Mathf.FloorToInt(i * 5f / n);
                valid[i].quality = Mathf.Clamp(quality, 1, 5);
            }
        }

        /// <summary>六维总和（品质排名用）。</summary>
        public static float Sum(PotionAttributes attributes)
        {
            if (attributes == null) return 0f;
            float sum = 0f;
            for (int i = 0; i < PotionAttributes.AxisCount; i++) sum += attributes[i];
            return sum;
        }
    }

    /// <summary>
    /// 动物材质缓存：Quirky Series 预制体自带 shader 在 URP 下会洋红，
    /// 这里重建为与草药一致的「马卡龙粉彩」URP/Lit 材质（2026-12-12 定稿）。
    /// entry.albedo 只是 8×8 占位图，真实贴图从 prefab 原材质里取面积最大的那张。
    /// </summary>
    public static class ShopAnimalMaterials
    {
        private static readonly Dictionary<string, Material> cache = new Dictionary<string, Material>();
        private static Material fallback;

        // 与 80 个草药 _Macaron.mat 同一组参数（见 Herbs/Materials/）
        private static readonly Color BaseTint = new Color(1.12f, 1.06f, 1.14f, 1f);
        private const float Smoothness = 0.08f;
        private const float Metallic = 0f;

        // 可能出现在 Quirky 包原材质上的贴图属性名
        private static readonly string[] AlbedoPropNames =
            { "_BaseMap", "_MainTex", "_MainTexture", "_Albedo", "_UnlitAlbedo" };

        public static Material For(ShopAnimalCatalog.Entry entry)
        {
            if (entry == null) return GetFallback();

            Material cached;
            if (cache.TryGetValue(entry.id, out cached) && cached != null) return cached;

            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) return GetFallback();

            var material = new Material(shader);
            material.name = "Mat_Animal_" + entry.id;

            var albedo = PickRealAlbedo(entry);
            if (albedo != null)
            {
                if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", albedo);
                if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", albedo);
            }

            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", BaseTint);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", Smoothness);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", Metallic);
            material.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            material.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            if (material.HasProperty("_SpecularHighlights")) material.SetFloat("_SpecularHighlights", 0f);
            if (material.HasProperty("_EnvironmentReflections")) material.SetFloat("_EnvironmentReflections", 0f);

            cache[entry.id] = material;
            return material;
        }

        /// <summary>从 prefab 所有 renderer 共享材质里取面积最大的 albedo 贴图，优先用它覆盖 entry.albedo 占位图。</summary>
        private static Texture PickRealAlbedo(ShopAnimalCatalog.Entry entry)
        {
            if (entry.prefab == null) return entry.albedo;
            Texture best = entry.albedo;
            int bestSize = 0;
            if (best is Texture2D b2) bestSize = b2.width * b2.height;

            var renderers = entry.prefab.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                var mats = renderers[i].sharedMaterials;
                for (int j = 0; j < mats.Length; j++)
                {
                    var m = mats[j];
                    if (m == null) continue;
                    for (int k = 0; k < AlbedoPropNames.Length; k++)
                    {
                        var prop = AlbedoPropNames[k];
                        if (!m.HasProperty(prop)) continue;
                        var t = m.GetTexture(prop);
                        if (t == null) continue;
                        int sz = 0;
                        var t2 = t as Texture2D;
                        if (t2 != null) sz = t2.width * t2.height;
                        if (sz > bestSize) { bestSize = sz; best = t; }
                    }
                }
            }
            return best;
        }

        private static Material GetFallback()
        {
            if (fallback != null) return fallback;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            fallback = shader != null ? new Material(shader) : null;
            if (fallback != null) fallback.name = "Mat_Animal_Fallback";
            return fallback;
        }

        public static void ClearCache()
        {
            cache.Clear();
        }
    }

    /// <summary>
    /// 药水六维 → 动物。沿用刷出导演的评分思路：
    /// 评分 = Σ 各轴 min(药水值, 动物值) / Σ 药水值，即「这只动物能兑现多少药水属性」；
    /// 在接近最优的前几名里按药水签名做确定性随机，保证同一瓶药水总刷出同一只动物、
    /// 不同药水又能落到不同动物身上。
    /// </summary>
    public static class ShopAnimalMatcher
    {
        public struct MatchResult
        {
            public ShopAnimalCatalog.Entry entry;
            public float score;
            public string reason;
        }

        public static MatchResult Pick(ShopAnimalCatalog catalog, PotionAttributes potion)
        {
            var result = new MatchResult { entry = null, score = 0f, reason = "no-catalog" };
            if (catalog == null || potion == null) return result;

            var candidates = catalog.WithPrefab();
            if (candidates.Count == 0)
            {
                result.reason = "catalog-empty";
                return result;
            }

            float targetSum = 0f;
            for (int i = 0; i < PotionAttributes.AxisCount; i++) targetSum += Mathf.Max(0f, potion[i]);

            // 空药水（全 0）没有可匹配的方向：给一只总属性最低的动物，读作「空白药水变出的小动物」。
            if (targetSum <= 0.0001f)
            {
                var plain = candidates[0];
                float plainSum = Sum(plain.attributes);
                for (int i = 1; i < candidates.Count; i++)
                {
                    float sum = Sum(candidates[i].attributes);
                    if (sum < plainSum) { plain = candidates[i]; plainSum = sum; }
                }
                result.entry = plain;
                result.score = 0f;
                result.reason = "void";
                return result;
            }

            // 1) 品质对齐：先在和魔药同品质的动物里挑（没有时退到最接近的品质）。
            int potionQuality = PotionQuality.Of(potion);
            var pool = new List<ShopAnimalCatalog.Entry>();
            for (int i = 0; i < candidates.Count; i++)
                if (candidates[i].quality == potionQuality) pool.Add(candidates[i]);
            if (pool.Count == 0)
            {
                int bestGap = int.MaxValue;
                for (int i = 0; i < candidates.Count; i++)
                {
                    int gap = Mathf.Abs(candidates[i].quality - potionQuality);
                    if (gap < bestGap) bestGap = gap;
                }
                for (int i = 0; i < candidates.Count; i++)
                    if (Mathf.Abs(candidates[i].quality - potionQuality) == bestGap) pool.Add(candidates[i]);
            }

            // 2) 魔药的六维必须覆盖动物：优先挑每个轴都 <= 魔药的动物（越接近魔药越好）。
            var covered = new List<KeyValuePair<ShopAnimalCatalog.Entry, float>>(pool.Count);
            float bestCover = -1f;
            for (int i = 0; i < pool.Count; i++)
            {
                var e = pool[i];
                bool fits = true;
                for (int axis = 0; axis < PotionAttributes.AxisCount; axis++)
                {
                    if (e.attributes[axis] > Mathf.Max(0f, potion[axis]) + 1e-4f) { fits = false; break; }
                }
                if (!fits) continue;
                float score = Similarity(potion, targetSum, e.attributes);
                if (score > bestCover) bestCover = score;
                covered.Add(new KeyValuePair<ShopAnimalCatalog.Entry, float>(e, score));
            }
            if (covered.Count > 0)
            {
                // 在「被魔药覆盖」的同品质动物里按六维相似度加权 + 药水签名确定性随机：
                // 既偏向和魔药接近的那只，又保证同品质的每只动物都可能出现
                // （之前只取最接近的一只时，q5 里有 13 只被同形状、总属性略高的动物永远压住，刷不到）。
                float totalW = 0f;
                for (int i = 0; i < covered.Count; i++) totalW += 1f + 4f * Mathf.Max(0f, covered[i].Value);
                var rng = new System.Random(SignatureHash(potion));
                double roll = rng.NextDouble() * totalW;
                var chosenCover = covered[0].Key;
                float acc = 0f;
                for (int i = 0; i < covered.Count; i++)
                {
                    acc += 1f + 4f * Mathf.Max(0f, covered[i].Value);
                    if (roll < acc) { chosenCover = covered[i].Key; break; }
                }
                result.entry = chosenCover;
                result.score = Mathf.Max(0f, bestCover);
                result.reason = "cover q" + potionQuality + " n=" + covered.Count + " " + bestCover.ToString("0.00", CultureInfo.InvariantCulture);
                return result;
            }

            // 3) 同品质里没有被覆盖的动物：挑六维最接近的一只，然后改它的属性，
            //    按比例缩到每个轴都 <= 魔药（保留形状，向下取整到 1 位小数，绝不超出魔药）。
            var scored = new List<KeyValuePair<ShopAnimalCatalog.Entry, float>>(pool.Count);
            float best = -1f;
            for (int i = 0; i < pool.Count; i++)
            {
                float score = Similarity(potion, targetSum, pool[i].attributes);
                if (score > best) best = score;
                scored.Add(new KeyValuePair<ShopAnimalCatalog.Entry, float>(pool[i], score));
            }
            var chosen = ChooseTop(scored, best, potion);
            if (chosen == null)
            {
                result.entry = pool.Count > 0 ? pool[0] : candidates[0];
                result.reason = "fallback";
                return result;
            }

            float k = 1f;
            for (int axis = 0; axis < PotionAttributes.AxisCount; axis++)
            {
                float a = chosen.attributes[axis];
                if (a <= 1e-4f) continue;
                float ratio = Mathf.Max(0f, potion[axis]) / a;
                if (ratio < k) k = ratio;
            }
            k = Mathf.Clamp01(k);
            float before = Sum(chosen.attributes);
            for (int axis = 0; axis < PotionAttributes.AxisCount; axis++)
            {
                float v = Mathf.Min(chosen.attributes[axis] * k, Mathf.Max(0f, potion[axis]));
                chosen.attributes[axis] = Mathf.Floor(v * 10f + 1e-4f) / 10f;
            }
            result.entry = chosen;
            result.score = Mathf.Max(0f, best);
            result.reason = "fit q" + potionQuality + " scale=" + k.ToString("0.00", CultureInfo.InvariantCulture)
                + " sum " + before.ToString("0.0", CultureInfo.InvariantCulture) + "->" + Sum(chosen.attributes).ToString("0.0", CultureInfo.InvariantCulture);
            return result;
        }

        /// <summary>接近最优的前几名里按药水签名确定性随机（同一瓶药水 → 同一只动物）。</summary>
        private static ShopAnimalCatalog.Entry ChooseTop(List<KeyValuePair<ShopAnimalCatalog.Entry, float>> scored, float best, PotionAttributes potion)
        {
            if (scored == null || scored.Count == 0) return null;
            float threshold = best > 0f ? best * 0.97f : 0f;
            var top = new List<ShopAnimalCatalog.Entry>();
            for (int i = 0; i < scored.Count; i++)
                if (scored[i].Value >= threshold - 1e-4f)
                    top.Add(scored[i].Key);
            if (top.Count == 0) return scored[0].Key;
            var rng = new System.Random(SignatureHash(potion));
            return top[rng.Next(top.Count)];
        }

        /// <summary>六维接近程度：形状（各轴占比）0.75 + 总强度 0.25，范围 0..1。</summary>
        private static float Similarity(PotionAttributes potion, float potionSum, PotionAttributes animal)
        {
            float aSum = Sum(animal);
            float diff = 0f;
            for (int i = 0; i < PotionAttributes.AxisCount; i++)
            {
                float pNorm = potionSum > 1e-4f ? Mathf.Max(0f, potion[i]) / potionSum : 0f;
                float aNorm = aSum > 1e-4f ? Mathf.Max(0f, animal[i]) / aSum : 0f;
                diff += Mathf.Abs(pNorm - aNorm);
            }
            float shape = Mathf.Clamp01(1f - diff * 0.5f);
            float mag = aSum > 1e-4f ? Mathf.Clamp01(1f - Mathf.Abs(potionSum - aSum) / Mathf.Max(potionSum, aSum)) : 0f;
            return shape * 0.75f + mag * 0.25f;
        }

        private static float Sum(PotionAttributes attributes)
        {
            if (attributes == null) return 0f;
            float sum = 0f;
            for (int i = 0; i < PotionAttributes.AxisCount; i++) sum += Mathf.Max(0f, attributes[i]);
            return sum;
        }

        private static int SignatureHash(PotionAttributes attributes)
        {
            unchecked
            {
                int hash = 17;
                for (int i = 0; i < PotionAttributes.AxisCount; i++)
                    hash = hash * 31 + Mathf.RoundToInt(attributes[i] * 100f);
                return hash;
            }
        }

        /// <summary>
        /// 目录缺失时的兜底：从 AnimalAttributeDatabase 读出 id/名字/生态区，
        /// 但没有预制体引用（只能用于日志与数据自检）。
        /// </summary>
        public static List<ShopAnimalCatalog.Entry> BuildEntriesWithoutPrefabs()
        {
            var result = new List<ShopAnimalCatalog.Entry>();
            AnimalAttributeDatabase.EnsureLoaded();
            var data = AnimalAttributeDatabase.Data;
            if (data == null || data.animals == null) return result;
            for (int i = 0; i < data.animals.Count; i++)
            {
                var animal = data.animals[i];
                if (animal == null) continue;
                result.Add(new ShopAnimalCatalog.Entry
                {
                    id = animal.id,
                    nameZh = animal.nameZh,
                    biome = animal.biome,
                    prefabPath = animal.prefab,
                    attributes = animal.ToPotionAttributes()
                });
            }
            return result;
        }
    }
}
