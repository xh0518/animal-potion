using PotionLab;
using PotionLab.UI;
using UnityEngine;

namespace PotionShop
{
    /// <summary>
    /// 柜台对面的客人：自带需求气泡；收到药水后按六维判定满意度、发奖励，
    /// 并把客人模型换成对应的动物；动物走掉后再迎来下一位客人。
    ///
    /// 生命周期用 Update 里的状态机驱动（不用协程），方便自动测试与编辑器排查：
    ///   Waiting（等药水）→ Reacting（换动物 + 气泡反馈）→ Departing（动物走开）→ Pausing（准备下一位）
    /// </summary>
    public class ShopCustomer : MonoBehaviour
    {
        public enum Phase
        {
            Waiting,
            Reacting,
            Roaming,
            Departing,
            Pausing
        }

        [Header("模型")]
        [Tooltip("客人模型（场景里已有的孩子节点）。")]
        public GameObject humanModel;
        [Tooltip("动物 / 客人生成的父节点（留空用自身）。")]
        public Transform spawnAnchor;
        [Tooltip("客人模型身高（用于归一化与气泡高度参考）。")]
        public float humanHeight = 1.55f;
        [Tooltip("刷出的动物身高。")]
        public float animalHeight = 1.3f;
        public ShopAnimalCatalog animalCatalog;

        [Header("需求面板")]
        [Tooltip("新的需求展示面板（替代已废弃的气泡）。")]
        public ShopDemandPanel demandPanel;
        [Tooltip("面板相对客人的偏移。")]
        public Vector3 bubbleOffset = new Vector3(-0.62f, 1.72f, -0.02f);
        [Tooltip("已废弃的旧气泡，仅保留字段给旧场景/搭建工具兼容，运行时不再使用。")]
        public ShopSpeechBubble bubble;

        [Header("节奏（秒）")]
        public float reactionSeconds = 2.0f;
        [Tooltip("交付后动物在玩家周围随机活动的时间（秒）。")]
        public float roamSeconds = 30f;
        [Tooltip("随机活动的半径（围绕玩家，米）。")]
        public float roamRadius = 1.6f;
        public float animalDepartSeconds = 2.8f;
        [Tooltip("走远消失时移动的距离（米）。")]
        public float animalDepartDistance = 6f;
        public float nextCustomerDelay = 0.7f;
        [Tooltip("动物往哪边走开（世界方向；能找到玩家时会改为远离玩家的方向）。")]
        public Vector3 animalDepartDirection = new Vector3(1f, 0f, 0.15f);

        [Header("需求")]
        public int seed = 2026;

        public bool IsWaiting => phase == Phase.Waiting;
        public Phase CurrentPhase => phase;
        public DemandDefinition CurrentDemand { get; private set; }
        public int EncounterIndex { get; private set; }
        public ShopAnimalCatalog.Entry LastAnimal { get; private set; }
        public DemandMatch LastMatch { get; private set; }
        public GameObject LastAnimalInstance { get; private set; }
        public string LastBubbleText { get; private set; }

        private Phase phase = Phase.Pausing;
        private float timer;
        private string lastDemandId;

        private void Start()
        {
            if (demandPanel != null) demandPanel.SetFollow(transform, bubbleOffset);
            NextCustomer();
        }

        private void Update()
        {
            timer += Time.deltaTime;
            switch (phase)
            {
                case Phase.Reacting:
                    // 动物出现 2 秒后就刷新下一位客人；上一只动物自己继续游走 / 走远 / 销毁。
                    if (timer >= reactionSeconds) NextCustomer();
                    break;

                case Phase.Departing:
                    if (timer >= animalDepartSeconds) FinishDeparture();
                    break;

                case Phase.Pausing:
                    if (timer >= nextCustomerDelay) NextCustomer();
                    break;
            }
        }

        // ── 客人到来 ────────────────────────────────────────────

        public void NextCustomer()
        {
            EncounterIndex++;
            CurrentDemand = ShopDemandDatabase.PickDemand(seed + EncounterIndex * 97, lastDemandId);
            lastDemandId = CurrentDemand != null ? CurrentDemand.id : null;

            if (humanModel != null) humanModel.SetActive(true);
            if (demandPanel != null)
            {
                // 面板里除了性格描述，还要写清楚「哪个属性要达到多少」。
                var text = CurrentDemand != null ? ShopDemandDatabase.DemandBubbleText(CurrentDemand) : "……";
                demandPanel.SetText(text);
                LastBubbleText = text;
            }

            phase = Phase.Waiting;
            timer = 0f;
        }

        // ── 交付 ────────────────────────────────────────────────

        /// <summary>
        /// 接收一瓶药水：判定满意度、发放奖励、启动「换动物 → 走掉 → 下一位」序列。
        /// 返回本次判定结果。
        /// </summary>
        public DemandMatch AcceptPotion(PotionAttributes attributes)
        {
            if (!IsWaiting)
            {
                Debug.LogWarning("[ShopCustomer] 当前不在等待状态，忽略本次交付。");
                return LastMatch;
            }

            var match = ShopDemandDatabase.Evaluate(CurrentDemand, attributes);
            LastMatch = match;

            // 奖励照常发放，只是气泡里不再显示金币/种子/草药的明细；
            // 只保留满意度和生成的物种。
            ShopSession.ApplyReward(match.reward, match.tier);
            string headline = match.tier == SatisfactionTier.Satisfied ? "太棒了！"
                            : match.tier == SatisfactionTier.Normal ? "还满意。"
                            : "有点失望…";
            var bubbleText = headline;
            LastBubbleText = bubbleText;
            if (demandPanel != null) demandPanel.SetText(bubbleText);

            if (humanModel != null) humanModel.SetActive(false);

            SpawnAnimal(attributes, match.tier);

            // 动物也有 1–5 品质：交付后把「变成了谁 + 品质」补在气泡里。
            if (LastAnimal != null)
            {
                LastBubbleText = bubbleText + "\n" + LastAnimal.DisplayName + " · " + LastAnimal.QualityLabel;
                if (demandPanel != null) demandPanel.SetText(LastBubbleText);
            }

            // 首次见到这只动物 → 解锁图鉴，并弹出「解锁新图鉴」奖励窗；
            // 同时给对应图鉴卡片 + 外部图鉴按钮亮红点（只在商店场景显示）。
            if (LastAnimal != null)
            {
                // 只有首次解锁才亮图鉴红点；重复交付同一种动物不会再亮。
                bool firstUnlock = ShopSession.UnlockAnimalAndMarkNew(LastAnimal.id);
                if (firstUnlock && LastAnimalInstance != null)
                    UIRewardView.Instance?.ShowAnimal(LastAnimal, LastAnimalInstance);
            }

            phase = Phase.Reacting;
            timer = 0f;
            return match;
        }

        /// <summary>药水是否达成当前客人的要求：需求里每一项的实际值都 >= 阈值（恰好达到也算达成）。</summary>
        private bool MeetsDemand(PotionAttributes attributes)
        {
            if (CurrentDemand == null || !CurrentDemand.IsValid || attributes == null) return false;
            for (int i = 0; i < CurrentDemand.requirements.Length; i++)
            {
                var req = CurrentDemand.requirements[i];
                if (req == null) continue;
                if (attributes[(int)req.Axis] < req.threshold - 0.0001f) return false;
            }
            return true;
        }

        private void SpawnAnimal(PotionAttributes attributes, SatisfactionTier tier)
        {
            LastAnimal = null;
            LastAnimalInstance = null;

            if (animalCatalog == null)
            {
                // 异步预热还没完成时兜底同步加载一次（正常流程不会走到这里）。
                animalCatalog = Resources.Load<ShopAnimalCatalog>("ShopAnimalCatalog");
            }
            if (animalCatalog == null)
            {
                Debug.LogWarning("[ShopCustomer] 缺少动物目录，无法把客人换成动物。");
                return;
            }

            var pick = ShopAnimalMatcher.Pick(animalCatalog, attributes);
            LastAnimal = pick.entry;
            if (pick.entry == null || pick.entry.prefab == null)
            {
                Debug.LogWarning("[ShopCustomer] 药水没有匹配到带模型的动物：" + pick.reason);
                return;
            }

            var anchor = spawnAnchor != null ? spawnAnchor : transform;
            // 动物面向玩家（-Z），和客人模型一致。
            LastAnimalInstance = ShopAnimalView.Spawn(
                pick.entry.prefab,
                anchor,
                anchor.position,
                animalHeight,
                Quaternion.Euler(0f, 180f, 0f),
                ShopAnimalMaterials.For(pick.entry));

            if (LastAnimalInstance != null)
            {
                var view = LastAnimalInstance.GetComponent<ShopAnimalView>();
                if (view == null) view = LastAnimalInstance.AddComponent<ShopAnimalView>();
                view.moveDirection = animalDepartDirection;
                view.duration = animalDepartSeconds;
                // 动物的游走 / 走远 / 销毁由它自己计时，和客人轮换互不阻塞。
                // 达成要求（需求的每一项都 >= 阈值）：在玩家周围停留 roamSeconds 秒再走；
                // 没达成：roamDuration=0 → 立即离开。
                view.roamDuration = MeetsDemand(attributes) ? roamSeconds : 0f;
                view.departSeconds = animalDepartSeconds;
                view.departDistance = animalDepartDistance;
                var cam = Camera.main;
                view.BeginRoam(cam != null ? cam.transform : transform, roamRadius);
            }
        }

        /// <summary>反应气泡结束后，动物在玩家周围随机活动 roamSeconds 秒。</summary>
        private void BeginRoaming()
        {
            if (demandPanel != null) demandPanel.Hide();

            if (LastAnimalInstance != null)
            {
                var view = LastAnimalInstance.GetComponent<ShopAnimalView>();
                if (view == null) view = LastAnimalInstance.AddComponent<ShopAnimalView>();
                var cam = Camera.main;
                view.BeginRoam(cam != null ? cam.transform : transform, roamRadius);
            }

            phase = Phase.Roaming;
            timer = 0f;
        }

        private void BeginDeparture()
        {
            if (demandPanel != null) demandPanel.Hide();

            if (LastAnimalInstance != null)
            {
                var view = LastAnimalInstance.GetComponent<ShopAnimalView>();
                if (view == null) view = LastAnimalInstance.AddComponent<ShopAnimalView>();

                // 远离玩家走开（找不到相机时退回配置的世界方向）。
                Vector3 away = animalDepartDirection;
                var cam = Camera.main;
                if (cam != null)
                {
                    Vector3 d = LastAnimalInstance.transform.position - cam.transform.position;
                    d.y = 0f;
                    if (d.sqrMagnitude > 0.01f) away = d.normalized;
                }

                view.moveDistance = animalDepartDistance;
                view.Begin(away, animalDepartSeconds);
            }

            phase = Phase.Departing;
            timer = 0f;
        }

        private void FinishDeparture()
        {
            if (LastAnimalInstance != null)
            {
                Destroy(LastAnimalInstance);
                LastAnimalInstance = null;
            }

            phase = Phase.Pausing;
            timer = 0f;
        }

        /// <summary>自动测试 / 调试：立刻结束当前序列并迎接下一位客人。</summary>
        public void ForceNextCustomer()
        {
            if (LastAnimalInstance != null)
            {
                Destroy(LastAnimalInstance);
                LastAnimalInstance = null;
            }
            if (demandPanel != null) demandPanel.Hide();
            NextCustomer();
        }

        /// <summary>交付判定：世界坐标是否落在客人身上（由 ShopPotionService 调用）。</summary>
        public bool AcceptsDeliveryAt(Vector3 worldPosition, float minZ, float halfWidth, float maxY)
        {
            if (!IsWaiting) return false;
            return worldPosition.z >= minZ
                && Mathf.Abs(worldPosition.x) <= halfWidth
                && worldPosition.y >= 0.05f
                && worldPosition.y <= maxY;
        }

        /// <summary>编辑器预览：把气泡摆到客人旁边（不依赖 Update）。</summary>
        public void SnapBubble()
        {
            if (demandPanel == null) return;
            demandPanel.SetFollow(transform, bubbleOffset);
            demandPanel.SnapNow();
        }
    }
}
