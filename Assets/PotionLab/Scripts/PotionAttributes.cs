using System;
using UnityEngine;

namespace PotionLab
{
    /// <summary>
    /// 六维药水属性。数据顺序与需求表一致：可爱 / 优雅 / 力量 / 陆地 / 天空 / 海洋。
    /// 每维 0–9，保留一位小数。雷达渲染时再按视觉顺序映射到六边形顶点。
    /// </summary>
    public enum PotionAxis
    {
        Cute = 0,    // 可爱
        Elegant = 1, // 优雅
        Power = 2,   // 力量
        Land = 3,    // 陆地
        Sky = 4,     // 天空
        Ocean = 5    // 海洋
    }

    [Serializable]
    public class PotionAttributes
    {
        public const int AxisCount = 6;
        public const float MaxValue = 9f;

        public static readonly string[] AxisNames = { "可爱", "优雅", "力量", "陆地", "天空", "海洋" };

        [SerializeField] private float[] values = new float[AxisCount];

        public float[] Values => values;

        public float this[PotionAxis axis]
        {
            get => values[(int)axis];
            set => values[(int)axis] = Mathf.Clamp(value, 0f, MaxValue);
        }

        public float this[int index]
        {
            get => values[index];
            set => values[index] = Mathf.Clamp(value, 0f, MaxValue);
        }

        public PotionAttributes() { }

        public PotionAttributes(float uniform)
        {
            for (int i = 0; i < AxisCount; i++) values[i] = Mathf.Clamp(uniform, 0f, MaxValue);
        }

        public PotionAttributes Clone()
        {
            var copy = new PotionAttributes();
            Array.Copy(values, copy.values, AxisCount);
            return copy;
        }

        public void CopyFrom(PotionAttributes other)
        {
            if (other == null) return;
            Array.Copy(other.values, values, AxisCount);
        }

        public void Add(PotionAttributes other)
        {
            if (other == null) return;
            for (int i = 0; i < AxisCount; i++) this[i] = values[i] + other.values[i];
        }

        public void Lerp(PotionAttributes target, float t)
        {
            if (target == null) return;
            for (int i = 0; i < AxisCount; i++) this[i] = Mathf.Lerp(values[i], target.values[i], t);
        }

        public void MoveTowards(PotionAttributes target, float maxDelta)
        {
            if (target == null) return;
            for (int i = 0; i < AxisCount; i++) values[i] = Mathf.MoveTowards(values[i], target.values[i], maxDelta);
        }

        public void ClampAll()
        {
            for (int i = 0; i < AxisCount; i++) values[i] = Mathf.Clamp(values[i], 0f, MaxValue);
        }

        public bool IsZero()
        {
            for (int i = 0; i < AxisCount; i++) if (values[i] > 0.0001f) return false;
            return true;
        }

        /// <summary>按一位小数格式化某维数值。</summary>
        public string Format(int index) => values[index].ToString("0.0");
    }
}