using System;
using System.Collections.Generic;
using System.Text;

namespace QuirkySeries.Spawning
{
    /// <summary>
    /// 六维轴。数值与顺序必须和 <c>PotionLab.PotionAxis</c> 一致：
    /// 可爱 / 优雅 / 力量 / 陆地 / 天空 / 海洋。
    /// </summary>
    public enum PotionAxis
    {
        Cute = 0,
        Elegant = 1,
        Power = 2,
        Land = 3,
        Sky = 4,
        Ocean = 5
    }

    /// <summary>六维属性值，每维 0–9。与魔药系统同尺度。</summary>
    [Serializable]
    public sealed class PotionProfile
    {
        public const int AxisCount = 6;
        public const float MaxValue = 9f;

        public float[] values = new float[AxisCount];

        public PotionProfile() { }

        public PotionProfile(float[] source)
        {
            values = new float[AxisCount];
            if (source != null)
            {
                int n = source.Length < AxisCount ? source.Length : AxisCount;
                for (int i = 0; i < n; i++) values[i] = Clamp(source[i]);
            }
        }

        public PotionProfile(float cute, float elegant, float power, float land, float sky, float ocean)
        {
            values = new[] { Clamp(cute), Clamp(elegant), Clamp(power), Clamp(land), Clamp(sky), Clamp(ocean) };
        }

        public static float Clamp(float v) => v < 0f ? 0f : (v > MaxValue ? MaxValue : v);

        public float this[PotionAxis axis]
        {
            get => values[(int)axis];
            set => values[(int)axis] = Clamp(value);
        }

        public float this[int axis]
        {
            get => values[axis];
            set => values[axis] = Clamp(value);
        }

        public static PotionProfile Zero() => new PotionProfile();

        public static PotionProfile AllMax() => new PotionProfile(MaxValue, MaxValue, MaxValue, MaxValue, MaxValue, MaxValue);

        public PotionProfile Clone() => new PotionProfile(values);

        public bool IsZero()
        {
            for (int i = 0; i < AxisCount; i++) if (values[i] > 0.0001f) return false;
            return true;
        }

        public bool IsAllMax()
        {
            for (int i = 0; i < AxisCount; i++) if (values[i] < MaxValue - 0.0001f) return false;
            return true;
        }

        public bool IsAllAtLeast(float threshold)
        {
            for (int i = 0; i < AxisCount; i++) if (values[i] < threshold) return false;
            return true;
        }

        /// <summary>逐轴求和并钳制到 0–9；用于「多只动物投入缸体」的叠算。</summary>
        public static PotionProfile Sum(IList<PotionProfile> sources)
        {
            var result = new PotionProfile();
            if (sources == null) return result;
            for (int s = 0; s < sources.Count; s++)
            {
                var src = sources[s];
                if (src == null || src.values == null) continue;
                for (int i = 0; i < AxisCount; i++) result.values[i] = Clamp(result.values[i] + src.values[i]);
            }
            return result;
        }

        /// <summary>各轴差值绝对值之和，用于判定偏差。</summary>
        public float DistanceTo(PotionProfile other)
        {
            if (other == null) return float.MaxValue;
            float d = 0f;
            for (int i = 0; i < AxisCount; i++) d += Math.Abs(values[i] - other.values[i]);
            return d;
        }

        /// <summary>稳定签名，便于日志与去重。</summary>
        public string Signature()
        {
            var sb = new StringBuilder(32);
            for (int i = 0; i < AxisCount; i++)
            {
                if (i > 0) sb.Append(':');
                sb.Append(values[i].ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        public override string ToString() => Signature();
    }

    /// <summary>一只动物的刷出档案。</summary>
    [Serializable]
    public sealed class AnimalProfile
    {
        public string id;
        public string nameZh;
        public string biome;
        public string megaPack;
        public string prefabPath;
        public PotionProfile attributes;

        public bool IsValid =>
            !string.IsNullOrEmpty(id) &&
            !string.IsNullOrEmpty(biome) &&
            attributes != null && attributes.values != null && attributes.values.Length == PotionAxisCount;

        private const int PotionAxisCount = PotionProfile.AxisCount;

        public PotionProfile AttributesOrZero => attributes ?? PotionProfile.Zero();
    }

    public enum SpawnPlanKind
    {
        /// <summary>单只动物即一份魔药。</summary>
        Single = 0,
        /// <summary>2–3 只动物在缸体叠加。</summary>
        Compose = 1,
        /// <summary>空配方：不投入素材，产出全 0 的空白药水。</summary>
        Void = 2
    }

    /// <summary>一次刷出：目标魔药属性 + 需要出现的动物。</summary>
    [Serializable]
    public sealed class SpawnPlan
    {
        public int slotIndex;
        public string biome;
        public SpawnPlanKind kind;
        public PotionProfile target;
        public List<AnimalProfile> animals = new List<AnimalProfile>();
        public bool guaranteed;
        public string guaranteeTag;
        public int seed;

        /// <summary>目标与实际叠算结果的偏差（正常为 0）。</summary>
        public float deviation;

        public AnimalProfile[] Animals => animals != null ? animals.ToArray() : new AnimalProfile[0];

        public string[] AnimalIds()
        {
            if (animals == null) return new string[0];
            var ids = new string[animals.Count];
            for (int i = 0; i < animals.Count; i++) ids[i] = animals[i] != null ? animals[i].id : null;
            return ids;
        }

        public string[] PrefabPaths()
        {
            if (animals == null) return new string[0];
            var paths = new string[animals.Count];
            for (int i = 0; i < animals.Count; i++) paths[i] = animals[i] != null ? animals[i].prefabPath : null;
            return paths;
        }
    }

    /// <summary>一轮刷出（固定 20 个槽位）。</summary>
    [Serializable]
    public sealed class SpawnRound
    {
        public int roundIndex;
        public int seed;
        public List<SpawnPlan> plans = new List<SpawnPlan>();

        public SpawnPlan FindByTag(string tag)
        {
            if (plans == null) return null;
            for (int i = 0; i < plans.Count; i++)
            {
                if (plans[i] != null && plans[i].guaranteeTag == tag) return plans[i];
            }
            return null;
        }
    }
}
