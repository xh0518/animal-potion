using UnityEngine;

namespace PotionLab
{
    /// <summary>
    /// 六维药水瓶身外观：6 个模型分别对应 可爱/优雅/力量/陆地/天空/海洋。
    /// 生成药水时取六维最高的一项显示对应瓶身；最高值并列时在并列项里随机。
    /// </summary>
    public class PotionBottleSkin : MonoBehaviour
    {
        [Tooltip("六维顺序：可爱 / 优雅 / 力量 / 陆地 / 天空 / 海洋")]
        public GameObject[] bottleModels = new GameObject[PotionAttributes.AxisCount];

        [Tooltip("当前显示的最高维（-1 表示还没选）")]
        public int currentAxis = -1;

        public void Apply(PotionAttributes attributes)
        {
            if (attributes == null || bottleModels == null || bottleModels.Length < PotionAttributes.AxisCount) return;

            float best = attributes[0];
            for (int i = 1; i < PotionAttributes.AxisCount; i++)
                if (attributes[i] > best + 0.0001f) best = attributes[i];

            int tieCount = 0;
            for (int i = 0; i < PotionAttributes.AxisCount; i++)
                if (Mathf.Abs(attributes[i] - best) <= 0.0001f) tieCount++;

            int pick;
            if (tieCount <= 1)
            {
                pick = 0;
                for (int i = 0; i < PotionAttributes.AxisCount; i++)
                    if (Mathf.Abs(attributes[i] - best) <= 0.0001f) { pick = i; break; }
            }
            else
            {
                int roll = Random.Range(0, tieCount);
                pick = 0;
                for (int i = 0; i < PotionAttributes.AxisCount; i++)
                {
                    if (Mathf.Abs(attributes[i] - best) > 0.0001f) continue;
                    if (roll == 0) { pick = i; break; }
                    roll--;
                }
            }

            Show(pick);
        }

        public void Show(int axis)
        {
            currentAxis = axis;
            for (int i = 0; i < bottleModels.Length; i++)
                if (bottleModels[i] != null)
                    bottleModels[i].SetActive(i == axis);
        }

        private void Awake()
        {
            for (int i = 0; i < bottleModels.Length; i++)
                if (bottleModels[i] != null) bottleModels[i].SetActive(false);
        }
    }
}
