using UnityEngine;

namespace PotionLab
{
    /// <summary>
    /// 道具品质：1–5，数字越大越稀有。
    ///
    /// 魔药按六维总和分区（0–54）：
    ///   1：[0, 10.8)   2：[10.8, 21.6)   3：[21.6, 32.4)   4：[32.4, 43.2)   5：[43.2, 54]
    /// 即 0:0:0:0:0:0 → 品质 1，9:9:9:9:9:9 → 品质 5。
    /// 每瓶新生成的药水在 <see cref="PotionBottle.SetAttributes"/> 时自动计算并缓存品质。
    /// </summary>
    public static class PotionQuality
    {
        public const int Min = 1;
        public const int Max = 5;

        /// <summary>六维上限总和（6 轴 × 9）。</summary>
        public const float MaxSum = PotionAttributes.MaxValue * PotionAttributes.AxisCount;

        /// <summary>每个品质档位覆盖的六维总和宽度（54 / 5 = 10.8）。</summary>
        public const float BandWidth = MaxSum / Max;

        /// <summary>按六维总和计算品质 1–5。</summary>
        public static int Of(PotionAttributes attributes)
        {
            if (attributes == null) return Min;

            float sum = 0f;
            for (int i = 0; i < PotionAttributes.AxisCount; i++)
                sum += Mathf.Clamp(attributes[i], 0f, PotionAttributes.MaxValue);

            if (sum <= 0.0001f) return Min;
            return Mathf.Clamp(1 + Mathf.FloorToInt(sum / BandWidth), Min, Max);
        }

        /// <summary>分档边界（调试 / 文档用）：返回品质 q 覆盖的总和区间。</summary>
        public static Vector2 RangeOf(int quality)
        {
            int q = Mathf.Clamp(quality, Min, Max);
            return new Vector2((q - 1) * BandWidth, q * BandWidth);
        }

        /// <summary>品质标签：「品质3」。</summary>
        public static string Label(int quality) => "品质" + Mathf.Clamp(quality, Min, Max);

        /// <summary>品质颜色：1 绿 / 2 蓝 / 3 紫 / 4 橙 / 5 红。</summary>
        public static Color ColorOf(int quality)
        {
            switch (Mathf.Clamp(quality, Min, Max))
            {
                case 1: return new Color(0.55f, 0.92f, 0.55f, 1f);
                case 2: return new Color(0.52f, 0.76f, 1f, 1f);
                case 3: return new Color(0.78f, 0.58f, 1f, 1f);
                case 4: return new Color(1f, 0.68f, 0.36f, 1f);
                default: return new Color(1f, 0.45f, 0.45f, 1f);
            }
        }
    }
}
