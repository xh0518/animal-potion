using System.Collections.Generic;
using PotionLab;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PotionShop
{
    /// <summary>
    /// 三个场景的串联入口：
    ///  - 在 BasicScene / FarmScene / PotionShopScene 里挂一个相机旁的「场景入口」面板；
    ///  - 切场景前把当前场景的药水库存同步进 <see cref="ShopSession"/>，切回来能接着卖；
    ///  - 在魔药工坊（BasicScene）里进入时，把会话里存着、但场景里没有的药水摆回展示区，
    ///    形成「工坊做药 → 商店售卖 → 种植园补种子」的闭环。
    /// </summary>
    public static class ShopSceneFlow
    {
        public const string LabSceneName = "BasicScene";
        public const string FarmSceneName = "FarmScene";
        public const string ShopSceneName = "PotionShopScene";

        /// <summary>Resources 下的场景入口面板预制体（由 ShopSceneBuilder 生成）。</summary>
        public const string NavigatorPrefabResource = "ShopSceneNavigator";

        public static readonly string[] LinkedScenes = { LabSceneName, FarmSceneName, ShopSceneName };

        private static bool installed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (installed) return;
            installed = true;

            Application.quitting += OnQuitting;
            SceneManager.sceneLoaded += OnSceneLoaded;
            EnsureFarmExtras();
            ResetLabTransientObjects();
            EnsureLabExtras();
            RestoreLabPotions();
        }

        private static void OnQuitting()
        {
            CaptureCurrentScene();
            var farmPersist = Object.FindObjectOfType<FarmPlotPersist>();
            if (farmPersist != null) farmPersist.Save();
            ShopSession.SaveNow();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            EnsureFarmExtras();
            ResetLabTransientObjects();
            EnsureLabExtras();
            RestoreLabPotions();
        }

        /// <summary>魔药工坊：背包取用桥（点击草药出现在研磨区桌面 + 新手 3 株绒球草）。</summary>
        private static void EnsureLabExtras()
        {
            if (SceneManager.GetActiveScene().name != LabSceneName) return;
            LabBackpackBridge.Ensure();
        }

        /// <summary>
        /// 种植园里挂上「种子库存桥」和共享库存徽标：
        /// 种一颗种子扣 1 颗、收一株植物 +1。
        /// </summary>
        private static void EnsureFarmExtras()
        {
            if (SceneManager.GetActiveScene().name != FarmSceneName) return;
            FarmSeedBridge.Ensure();
            FarmBagSync.Ensure();
            FarmPlotPersist.Ensure();
            FarmBackpackBridge.Ensure();
        }

        public static bool IsLinkedScene(string sceneName)
        {
            for (int i = 0; i < LinkedScenes.Length; i++)
                if (string.Equals(LinkedScenes[i], sceneName, System.StringComparison.Ordinal))
                    return true;
            return false;
        }

        /// <summary>切场景（会先同步当前场景状态）。</summary>
        public static void LoadScene(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName)) return;
            if (SceneManager.GetActiveScene().name == sceneName) return;

            CaptureCurrentScene();
            var farmPersist = Object.FindObjectOfType<FarmPlotPersist>();
            if (farmPersist != null) farmPersist.Save();
            ShopSession.SaveNow();
            Debug.Log("[ShopSceneFlow] 切换场景 → " + sceneName);
            SceneManager.LoadScene(sceneName);
        }

        /// <summary>把当前场景里的药水写回会话。</summary>
        public static void CaptureCurrentScene()
        {
            var shop = ShopPotionService.Instance;
            if (shop != null)
            {
                shop.SyncSession();
                return;
            }
            // 只有工坊(BasicScene)有需要收集的药瓶/草药。种植园等场景没有这些对象，
            // 如果在这里也调用 CaptureLabPotions()，空场景会把会话里的药水库存和草药列表覆盖成空
            // （表现为：工坊做好药 → 去种植园种一下 → 再进商店药水消失）。
            if (SceneManager.GetActiveScene().name != LabSceneName) return;
            CaptureLabPotions();
        }

        // ── 魔药工坊（BasicScene）────────────────────────────────

        /// <summary>
        /// 把工坊里的药瓶 + 草药收集成会话库存（含背包里隐藏的）。
        /// 草药排除已经投进缸体（被消耗）的。
        /// </summary>
        public static void CaptureLabPotions()
        {
            var manager = PotionLabManager.Instance;
            var found = Object.FindObjectsOfType<PotionBottle>(true);
            var herbs = Object.FindObjectsOfType<IngredientItem>(true);

            if (manager == null && (found == null || found.Length == 0) && (herbs == null || herbs.Length == 0)) return;

            var records = new List<PotionRecord>();
            var visited = new HashSet<int>();
            if (found != null)
            {
                foreach (var bottle in found)
                {
                    if (bottle == null) continue;
                    if (!visited.Add(bottle.GetInstanceID())) continue;
                    var rec = PotionRecord.From(bottle.Attributes, bottle.displayName);
                    rec.isNew = bottle.isNew;
                    records.Add(rec);
                }
            }

            var herbIds = new List<string>();
            if (herbs != null)
            {
                foreach (var herb in herbs)
                {
                    if (herb == null || string.IsNullOrEmpty(herb.herbId)) continue;
                    if (herb.State == IngredientState.InVat) continue; // 已投缸消耗
                    if (herb.infiniteCount) continue;                   // 无限绒球草：固定格，不进草药列表
                    herbIds.Add(herb.herbId);
                }
            }

            ShopSession.SetPotionStock(records, new List<PotionRecord>());
            ShopSession.SetLabHerbs(herbIds);
            Debug.Log($"[ShopSceneFlow] 工坊库存已同步：{records.Count} 瓶药水、{herbIds.Count} 株草药");
        }

        /// <summary>
        /// 进入魔药工坊时，把会话里的药水摆回展示区、草药放回背包（场景里已有对应对象则跳过）。
        /// </summary>
        /// <summary>
        /// 进入工坊时：先把场景里所有药瓶/草药收进会话（背包），再销毁这些残留对象，
        /// 随后由 RestoreLabPotions 按会话重建。避免多次测试残留几十个带刚体/粒子的药瓶拖慢帧率。
        /// </summary>
        public static void ResetLabTransientObjects()
        {
            if (SceneManager.GetActiveScene().name != LabSceneName) return;
            var manager = PotionLabManager.Instance;
            if (manager == null) return;

            // 场景里没有运行时残留的药水/草药（正常加载的工坊场景就是空的：道具都是运行时从会话重建的）。
            // 这时不能 CaptureLabPotions()，否则会把会话里保存的药水库存覆盖成空 —— 进一次工坊东西就全没了。
            var existingBottles = Object.FindObjectsOfType<PotionBottle>(true);
            var existingHerbs = Object.FindObjectsOfType<IngredientItem>(true);
            if (existingBottles.Length == 0 && existingHerbs.Length == 0)
            {
                if (manager.DisplayArea != null) manager.DisplayArea.ClearTracking();
                if (manager.Backpack != null) manager.Backpack.Clear();
                return;
            }

            CaptureLabPotions();

            int removed = 0;
            var bottles = existingBottles;
            for (int i = 0; i < bottles.Length; i++)
            {
                if (bottles[i] == null) continue;
                Object.DestroyImmediate(bottles[i].gameObject);
                removed++;
            }
            var herbs = existingHerbs;
            for (int i = 0; i < herbs.Length; i++)
            {
                if (herbs[i] == null) continue;
                Object.DestroyImmediate(herbs[i].gameObject);
                removed++;
            }

            if (manager.DisplayArea != null) manager.DisplayArea.ClearTracking();
            if (manager.Backpack != null) manager.Backpack.Clear();

            Debug.Log("[ShopSceneFlow] 场景重置：已收进会话并销毁残留道具 " + removed + " 个");
        }

        public static void RestoreLabPotions()
        {
            if (SceneManager.GetActiveScene().name != LabSceneName) return;

            var manager = PotionLabManager.Instance;
            if (manager == null) return;

            ShopSession.EnsureLoaded();

            // ── 药水 ──
            var existing = Object.FindObjectsOfType<PotionBottle>(true);
            if (manager.bottlePrefab != null && (existing == null || existing.Length == 0))
            {
                var records = ShopSession.BackpackPotions;
                if (records != null && records.Count > 0)
                {
                    for (int i = 0; i < records.Count; i++)
                    {
                        var record = records[i];
                        if (record == null) continue;
                        var bottle = Object.Instantiate(manager.bottlePrefab);
                        bottle.SetAttributes(record.ToAttributes());
                        if (!string.IsNullOrEmpty(record.displayName)) bottle.displayName = record.displayName;
                        bottle.isNew = record.isNew;

                        if (manager.DisplayArea != null) manager.DisplayArea.PlaceBottle(bottle);
                        else if (manager.Backpack != null) manager.Backpack.Store(bottle);
                    }
                    Debug.Log("[ShopSceneFlow] 已把 " + records.Count + " 瓶药水摆回工坊展示区");
                }
            }

            // ── 草药 ──
            var existingHerbs = Object.FindObjectsOfType<IngredientItem>(true);
            if (existingHerbs != null && existingHerbs.Length > 0) return;

            var herbIds = ShopSession.LabHerbs;
            if (herbIds == null || herbIds.Count == 0 || manager.Backpack == null) return;

            int restored = 0;
            for (int i = 0; i < herbIds.Count; i++)
            {
                if (string.IsNullOrEmpty(herbIds[i])) continue;
                // 绒球草（H01）由 LabBackpackBridge 固定放一格无限，不按列表重复恢复。
                if (herbIds[i] == LabBackpackBridge.StarterHerbId) continue;
                var item = HerbFactory.CreateHerb(herbIds[i], null, null, Vector3.zero);
                if (item == null) continue;
                item.name = "LabHerb_" + (i + 1) + "_" + herbIds[i];
                manager.Backpack.Store(item);
                restored++;
            }
            Debug.Log("[ShopSceneFlow] 已把 " + restored + " 株草药放回工坊背包");
        }

        // ── 场景入口面板 ─────────────────────────────────────────


    }
}
