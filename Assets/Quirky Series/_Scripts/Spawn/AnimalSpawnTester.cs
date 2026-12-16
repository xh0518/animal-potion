using System.Text;
using UnityEngine;

namespace QuirkySeries.Spawning
{
    /// <summary>
    /// 编辑器里快速验收用：把组件挂到任意空物体，右键菜单执行 Roll Round / Roll 10 Rounds，
    /// 在 Console 里查看 20 个槽位构成与极端值槽位。
    /// 不参与运行时逻辑，可随时删除。
    /// </summary>
    public sealed class AnimalSpawnTester : MonoBehaviour
    {
        [Tooltip("相同 seed 必得相同的一组轮次")]
        public int seed = 2026;

        [Tooltip("连续刷多少轮")]
        public int roundCount = 1;

        private AnimalSpawnDirector director;

        [ContextMenu("Roll Round")]
        public void RollRound()
        {
            if (!Application.isPlaying)
            {
                Debug.Log("[AnimalSpawnTester] 建议在 Play 模式下执行（Resources 读取依赖运行时）。");
            }

            director = AnimalSpawnService.CreateDirector(seed, true);
            var sb = new StringBuilder();

            for (int i = 0; i < Mathf.Max(1, roundCount); i++)
            {
                var round = director.RollNextRound();
                var problems = director.Validate(round);

                sb.AppendLine($"[Round {round.roundIndex}] seed={round.seed}  校验问题={problems.Count}");
                for (int p = 0; p < problems.Count; p++) sb.AppendLine("   ! " + problems[p]);

                var nine = round.FindByTag(AnimalSpawnDirector.TagAllNine);
                var zero = round.FindByTag(AnimalSpawnDirector.TagAllZero);
                if (nine != null)
                {
                    sb.AppendLine($"   全9槽 #{nine.slotIndex}: {nine.target.Signature()}  ← {Describe(nine)}");
                }
                if (zero != null)
                {
                    sb.AppendLine($"   全0槽 #{zero.slotIndex}: {zero.target.Signature()}  (空配方)");
                }

                for (int s = 0; s < round.plans.Count; s++)
                {
                    var plan = round.plans[s];
                    if (plan.guaranteeTag == AnimalSpawnDirector.TagAllNine ||
                        plan.guaranteeTag == AnimalSpawnDirector.TagAllZero) continue;
                    sb.AppendLine($"   #{plan.slotIndex:00} {plan.kind,-7} {plan.target.Signature()}  {Describe(plan)}");
                }
            }

            Debug.Log(sb.ToString());
        }

        [ContextMenu("Roll 10 Rounds")]
        public void RollTenRounds()
        {
            roundCount = 10;
            RollRound();
        }

        private static string Describe(SpawnPlan plan)
        {
            if (plan == null || plan.animals == null || plan.animals.Count == 0) return "(无动物)";
            var parts = new string[plan.animals.Count];
            for (int i = 0; i < plan.animals.Count; i++)
            {
                var animal = plan.animals[i];
                parts[i] = animal.nameZh + "[" + animal.biome + "]";
            }
            return string.Join(" + ", parts);
        }
    }
}
