using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using PotionLab;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PotionShop
{
    /// <summary>
    /// 售卖场景自动化自测（Play 模式）。默认不启用，由编辑器菜单
    /// 「PotionShop/运行售卖流程自测」通过 PlayerPrefs 开关拉起。
    ///
    /// 覆盖需求里的关键链路：
    ///  背包 → 桌面（6 瓶上限）→ 丢桌面回背包 → 抓取交付 → 满意度判定 → 换动物 → 新客人 → 播种 / 生长 / 收获。
    /// 结果写到 &lt;project&gt;/Temp/shop_selftest_result.json。
    /// </summary>
    public class ShopSelfTest : MonoBehaviour
    {
        public const string RunFlagPrefsKey = "PotionShop.SelfTest.Run.v1";
        public const string ResultFileName = "shop_selftest_result.json";

        private readonly List<string> steps = new List<string>();
        private readonly List<string> errors = new List<string>();
        private string sessionSnapshot;
        private bool finished;

        [Tooltip("结尾额外做一次真实的跨场景切换（魔药商店 → 种植园），验证会话库存与场景入口。")]
        public bool runNavigationProbe = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (PlayerPrefs.GetInt(RunFlagPrefsKey, 0) != 1) return;
            if (SceneManager.GetActiveScene().name != ShopSceneFlow.ShopSceneName) return;
            PlayerPrefs.DeleteKey(RunFlagPrefsKey);
            PlayerPrefs.Save();
            if (FindObjectOfType<ShopSelfTest>() != null) return;
            var go = new GameObject("ShopSelfTest");
            go.AddComponent<ShopSelfTest>();
        }

        private void Start()
        {
            sessionSnapshot = PlayerPrefs.GetString(ShopSession.PrefsKey, string.Empty);
            StartCoroutine(Run());
        }

        private IEnumerator Run()
        {
            // 让场景里的 Awake / Start 先跑完（服务恢复药水、客人上場）。
            yield return null;
            yield return null;

            var service = ShopPotionService.Instance;
            var shelf = service != null ? service.shelf : null;
            var customer = service != null ? service.customer : null;
            var backpack = service != null ? service.backpack : null;

            Step("引用检查", service != null && shelf != null && customer != null && backpack != null,
                $"service={service != null} shelf={shelf != null} customer={customer != null} backpack={backpack != null}");
            // 种植区在 FarmScene：商店场景里不应该有苗床 / 种植地块。
            Step("商店场景不含种植区", GameObject.Find("PlantingBed") == null,
                "PlantingBed=" + (GameObject.Find("PlantingBed") != null));
            if (service == null || shelf == null || customer == null || bag(backpack) == 0)
            {
                Finish(false);
                yield break;
            }

            // ── 1. 客人已经带着需求上线 ──
            Step("客人需求上线", customer.CurrentDemand != null && customer.IsWaiting,
                "demand=" + (customer.CurrentDemand != null ? customer.CurrentDemand.bubble : "null"));
            Step("需求面板有文字", customer.demandPanel != null && !string.IsNullOrEmpty(customer.demandPanel.label.text),
                "panel=" + (customer.demandPanel != null ? customer.demandPanel.label.text : "null"));

            // ── 2. 六维雷达：药瓶上挂着弹窗雷达 ──
            var sample = FirstBackpackPotion(backpack);
            bool radarOk = sample != null && sample.transform.Find("PopupRadar") != null
                           && sample.transform.Find("PopupRadar").GetComponent<PotionLab.RadarChart>() != null;
            Step("药瓶带六维雷达", radarOk, "bottle=" + (sample != null ? sample.displayName : "null"));

            // ── 3. 背包 → 桌面，最多 6 瓶 ──
            int initialBag = bag(backpack);
            int placed = 0;
            for (int i = 0; i < 10; i++)
            {
                var potion = FirstBackpackPotion(backpack);
                if (potion == null) break;
                if (service.PlaceFromBackpack(potion)) placed++;
            }
            Step("选中药水自动摆桌", shelf.Count == 6, $"placedNow={placed} shelf={shelf.Count}/{shelf.Capacity} bag={bag(backpack)}");
            Step("桌面上限 6 瓶", shelf.Count == 6 && shelf.IsFull, $"shelf={shelf.Count}/{shelf.Capacity}");
            Step("超过上限不摆放", bag(backpack) >= 1 && shelf.Count == 6, $"bag={bag(backpack)}");

            // ── 4. 丢在桌面上 → 回背包 ──
            var dropTest = shelf.Bottles.Count > 0 ? shelf.Bottles[0] : null;
            int shelfBeforeDrop = shelf.Count;
            int bagBeforeDrop = bag(backpack);
            if (dropTest != null)
            {
                dropTest.transform.position = shelf.tableCenter;
                service.OnBottleReleased(GetShopBottle(dropTest));
            }
            Step("丢在桌面上收回背包", shelf.Count == shelfBeforeDrop - 1 && bag(backpack) == bagBeforeDrop + 1,
                $"shelf={shelf.Count} bag={bag(backpack)}");

            // 再摆回去，供交付使用
            var back = FirstBackpackPotion(backpack);
            if (back != null) service.PlaceFromBackpack(back);

            // ── 4.5 六维雷达：抓取 / 注视时激活弹窗雷达 ──
            var radarBottle = shelf.Bottles.Count > 0 ? shelf.Bottles[0] : null;
            if (radarBottle != null)
            {
                var radarRoot = radarBottle.transform.Find("PopupRadar");
                bool radarBuilt = radarRoot != null && radarRoot.GetComponent<PotionLab.RadarChart>() != null;
                bool radarShown = false;
                if (radarBuilt)
                {
                    var show = typeof(PotionLab.PotionBottle).GetMethod("SetRadarVisible",
                        System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic |
                        System.Reflection.BindingFlags.Instance);
                    if (show != null) show.Invoke(radarBottle, new object[] { true });
                    radarShown = radarRoot.gameObject.activeSelf;
                    if (show != null) show.Invoke(radarBottle, new object[] { false });
                }
                Step("抓取/注视时显示六维雷达", radarBuilt && radarShown,
                    $"built={radarBuilt} shown={radarShown} bottle={radarBottle.displayName}");
            }
            else
            {
                Error("桌面上没有药水，无法验证六维雷达");
            }

            // ── 5. 满意度判定（需求例子：可爱 >2 满意 / 1 普通 / <1 失望）──
            var cuteDemand = ShopDemandDatabase.Get("cute2");
            if (cuteDemand != null)
            {
                var over = ShopDemandDatabase.Evaluate(cuteDemand, ShopSession.MakePotion(2.1f, 0, 0, 0, 0, 0));
                var half = ShopDemandDatabase.Evaluate(cuteDemand, ShopSession.MakePotion(1.0f, 0, 0, 0, 0, 0));
                var low = ShopDemandDatabase.Evaluate(cuteDemand, ShopSession.MakePotion(0.8f, 0, 0, 0, 0, 0));
                Step("满意度：高于期望=满意", over.tier == SatisfactionTier.Satisfied, $"ratio={over.ratio:0.00} tier={over.tierName}");
                Step("满意度：50%=普通", half.tier == SatisfactionTier.Normal, $"ratio={half.ratio:0.00} tier={half.tierName}");
                Step("满意度：低于50%=失望", low.tier == SatisfactionTier.Disappointed, $"ratio={low.ratio:0.00} tier={low.tierName}");
            }
            else
            {
                Error("需求表里找不到 cute2");
            }

            // ── 6. 交付 → 换动物 → 奖励 ──
            customer.reactionSeconds = 0.4f;
            customer.animalDepartSeconds = 0.6f;
            customer.nextCustomerDelay = 0.2f;

            int coinsBefore = ShopSession.Coins;
            int seedsBefore = ShopSession.Seeds;
            int encounterBefore = customer.EncounterIndex;
            var deliverable = shelf.Bottles.Count > 0 ? shelf.Bottles[0] : null;
            DemandMatch match = default(DemandMatch);
            string animalId = null;
            if (deliverable != null)
            {
                // 走真实链路：把瓶子移到客人身上松手 → OnBottleReleased 判定交付。
                deliverable.transform.position = new Vector3(0f, 1.25f, 1.62f);
                var shopBottle = GetShopBottle(deliverable);
                service.OnBottleReleased(shopBottle);
                match = customer.LastMatch;
                animalId = customer.LastAnimal != null ? customer.LastAnimal.id : null;
            }

            var reward = ShopDemandDatabase.RewardFor(match.tier);
            Step("交付后客人换成动物", deliverable != null && customer.LastAnimal != null && customer.LastAnimalInstance != null,
                "animal=" + (animalId ?? "null") + " instance=" + (customer.LastAnimalInstance != null));
            Step("交付后面板给出满意度反馈",
                customer.demandPanel != null && customer.demandPanel.IsVisible && !string.IsNullOrEmpty(customer.LastBubbleText)
                && customer.LastBubbleText != customer.CurrentDemand.bubble,
                "panel=" + customer.LastBubbleText);
            Step("动物模型来自动物目录", customer.LastAnimal != null && customer.LastAnimal.prefab != null,
                "prefab=" + (customer.LastAnimal != null && customer.LastAnimal.prefab != null));
            Step("奖励已发放", ShopSession.Coins == coinsBefore + reward.coins && ShopSession.Seeds == seedsBefore + reward.seeds,
                $"tier={match.tierName} coins {coinsBefore}->{ShopSession.Coins} seeds {seedsBefore}->{ShopSession.Seeds}");
            Step("满意度计入统计", ShopSession.DeliveredCount >= 1, "delivered=" + ShopSession.DeliveredCount);

            // ── 7. 动物走掉 → 新客人 ──
            float wait = 0f;
            while (customer.IsWaiting == false && wait < 6f)
            {
                wait += Time.deltaTime;
                yield return null;
            }
            yield return new WaitForSeconds(0.5f);
            Step("动物离开后刷新新客人", customer.IsWaiting && customer.EncounterIndex == encounterBefore + 1,
                $"encounter {encounterBefore}->{customer.EncounterIndex} waiting={customer.IsWaiting}");
            Step("新客人有新的需求", customer.CurrentDemand != null && !string.IsNullOrEmpty(customer.CurrentDemand.bubble),
                "demand=" + (customer.CurrentDemand != null ? customer.CurrentDemand.id : "null"));

            // ── 8. 三场景串联（种植区在 FarmScene，本场景只负责售卖）──
            bool scenesInBuild = true;
            var names = new List<string>();
            for (int i = 0; i < SceneManager.sceneCountInBuildSettings; i++)
            {
                var path = SceneUtility.GetScenePathByBuildIndex(i);
                var name = Path.GetFileNameWithoutExtension(path);
                names.Add(name);
                if (!ShopSceneFlow.IsLinkedScene(name)) { }
            }
            scenesInBuild = names.Contains(ShopSceneFlow.LabSceneName)
                            && names.Contains(ShopSceneFlow.FarmSceneName)
                            && names.Contains(ShopSceneFlow.ShopSceneName);
            Step("三个场景都在 Build Settings", scenesInBuild, string.Join(", ", names));
            var nav = FindObjectOfType<ShopSceneNavigator>();
            Step("场景入口已移除", nav == null, nav == null ? "removed" : nav.name);

            Finish(errors.Count == 0);
        }

        private static int bag(Backpack backpack) => backpack != null ? backpack.Count : -1;

        private static PotionBottle FirstBackpackPotion(Backpack backpack)
        {
            if (backpack == null) return null;
            var items = backpack.Items;
            for (int i = 0; i < items.Count; i++)
            {
                var potion = items[i] as PotionBottle;
                if (potion != null) return potion;
            }
            return null;
        }

        private static ShopBottle GetShopBottle(PotionBottle bottle)
        {
            if (bottle == null) return null;
            var shopBottle = bottle.GetComponent<ShopBottle>();
            if (shopBottle == null) shopBottle = bottle.gameObject.AddComponent<ShopBottle>();
            if (shopBottle.service == null) shopBottle.service = ShopPotionService.Instance;
            return shopBottle;
        }

        private void Step(string name, bool ok, string detail)
        {
            steps.Add((ok ? "[PASS] " : "[FAIL] ") + name + " · " + detail);
            if (!ok) errors.Add(name + " · " + detail);
            Debug.Log("[ShopSelfTest] " + (ok ? "PASS " : "FAIL ") + name + " · " + detail);
        }

        private void Error(string message)
        {
            errors.Add(message);
            steps.Add("[FAIL] " + message);
            Debug.LogError("[ShopSelfTest] " + message);
        }

        private void Finish(bool ok)
        {
            if (finished) return;
            finished = true;

            var sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine("  \"ok\": " + (ok ? "true" : "false") + ",");
            sb.AppendLine("  \"scene\": \"" + SceneManager.GetActiveScene().name + "\",");
            sb.AppendLine("  \"pass\": " + (steps.Count - errors.Count) + ",");
            sb.AppendLine("  \"fail\": " + errors.Count + ",");
            sb.AppendLine("  \"steps\": [");
            for (int i = 0; i < steps.Count; i++)
            {
                sb.Append("    \"");
                sb.Append(steps[i].Replace("\\", "/").Replace("\"", "'"));
                sb.Append("\"");
                sb.AppendLine(i == steps.Count - 1 ? "" : ",");
            }
            sb.AppendLine("  ],");
            sb.AppendLine("  \"errors\": [");
            for (int i = 0; i < errors.Count; i++)
            {
                sb.Append("    \"");
                sb.Append(errors[i].Replace("\\", "/").Replace("\"", "'"));
                sb.Append("\"");
                sb.AppendLine(i == errors.Count - 1 ? "" : ",");
            }
            sb.AppendLine("  ]");
            sb.AppendLine("}");

            var path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Temp", ResultFileName));
            try
            {
                File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
                Debug.Log("[ShopSelfTest] 结果写入 " + path);
            }
            catch (System.Exception ex)
            {
                Debug.LogError("[ShopSelfTest] 写入结果失败：" + ex.Message);
            }

            // 结尾做一次真实跨场景验证；会话快照由探针在目标场景里还原。
            if (runNavigationProbe)
            {
                var probeGo = new GameObject("ShopNavProbe");
                DontDestroyOnLoad(probeGo);
                var probe = probeGo.AddComponent<ShopNavProbe>();
                probe.expectedScene = ShopSceneFlow.FarmSceneName;
                probe.shelfPotionsBefore = ShopSession.ShelfPotions.Count;
                probe.sessionSnapshot = sessionSnapshot;
                probe.Begin();
                Debug.Log("[ShopSelfTest] 开始跨场景验证：魔药商店 → 种植园");
                ShopSceneFlow.LoadScene(ShopSceneFlow.FarmSceneName);
                return;
            }

            // 还原测试前的会话存档（不污染用户的真实进度）。
            if (!string.IsNullOrEmpty(sessionSnapshot))
            {
                PlayerPrefs.SetString(ShopSession.PrefsKey, sessionSnapshot);
                PlayerPrefs.Save();
            }

#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }
    }
}
