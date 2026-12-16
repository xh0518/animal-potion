using PotionLab;
using UnityEngine;

namespace FarmScene
{
    /// <summary>
    /// 握拳上拔收割：
    ///  - 握拳时找到拳心附近的成熟作物 → 作物跟随手部抬起；
    ///  - 手部相对握拳起点移动超过 pullDistance 视为“拔起”；
    ///  - 松开拳头：拔起则收进背包（FarmManager.Harvest），否则作物回位。
    ///
    /// PC 端由 PCControlMode 把右键长按写入 HandFistDetector.ExternalFist，
    /// 并把鼠标光标代理写入 HandTransform，因此同一套逻辑可在编辑器测试。
    /// </summary>
    public class FarmHarvest : MonoBehaviour
    {
        public FarmManager manager;
        public HandFistDetector fistDetector;

        [Tooltip("拳心距作物多近可以抓住（米）。")]
        public float grabRadius = 0.42f;

        [Tooltip("相对握拳起点移动多远算拔起（米）。")]
        public float pullDistance = 0.18f;

        [Tooltip("拔起后是否必须松手才入包（演示用：关闭则拔起即收）。")]
        public bool requireRelease = true;

        private bool wasFist;
        private FarmPlot pulling;
        private Vector3 grabStart;
        private float pullTime;

        private void Start()
        {
            if (manager == null) manager = FarmManager.Instance;
            if (fistDetector == null) fistDetector = FindObjectOfType<HandFistDetector>();
        }

        private void Update()
        {
            if (fistDetector == null) return;

            bool fist = fistDetector.IsFist;
            Transform hand = fistDetector.HandTransform;
            if (hand == null)
            {
                wasFist = false;
                return;
            }

            if (fist && !wasFist)
                TryBeginGrab(hand.position);

            if (fist && pulling != null)
            {
                pulling.MovePull(hand.position);
                pullTime += Time.deltaTime;

                if (Vector3.Distance(hand.position, grabStart) >= pullDistance && pullTime > 0.05f)
                {
                    if (!requireRelease)
                    {
                        FinishHarvest();
                    }
                }
            }

            if (!fist && wasFist && pulling != null)
            {
                if (Vector3.Distance(hand.position, grabStart) >= pullDistance)
                    FinishHarvest();
                else
                {
                    pulling.CancelPull();
                    pulling = null;
                    manager?.Hint("拔起高度不够：握拳后向上拉，再松手收入背包。");
                }
            }

            wasFist = fist;
        }

        private void TryBeginGrab(Vector3 handPosition)
        {
            if (manager == null) manager = FarmManager.Instance;
            if (manager == null || pulling != null) return;

            var plot = manager.FindNearestMature(handPosition, grabRadius);
            if (plot == null) return;

            pulling = plot;
            grabStart = handPosition;
            pullTime = 0f;
            plot.BeginPull(handPosition);
            manager.Hint("抓住草药了：保持握拳向上拔，松开拳头收入背包。");
        }

        private void FinishHarvest()
        {
            if (pulling == null) return;
            var plot = pulling;
            pulling = null;
            manager?.Harvest(plot);
        }
    }
}
