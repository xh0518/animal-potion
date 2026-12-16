using PotionShop;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace PotionLab.UI
{
    /// <summary>
    /// 含「抬左手握拳呼出背包」的场景里，自动生成新的 UIBag UI，并关掉旧的 3D 背包面板。
    /// 不需要每个场景手动摆预制体；切场景时会重新生成。
    /// </summary>
    public static class UIBagBootstrap
    {
        private const string HolderResourcePath = "UIBagPrefabHolder";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Initialize()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            EnsureRewardUi();
            EnsureHandbookUi();
            EnsureDetailsUi();

            if (Object.FindObjectOfType<UIBagDisplay>(true) != null) return;

            // 三个串联场景都要能呼出菜单；没有手势组件的场景（种植园）在这里补一个。
            var gesture = Object.FindObjectOfType<LeftHandBackpackGesture>(true);
            if (gesture == null && ShopSceneFlow.IsLinkedScene(scene.name))
                gesture = CreateGesture();
            if (gesture == null) return;

            var holder = Resources.Load<UIBagPrefabHolder>(HolderResourcePath);
            if (holder == null)
            {
                Debug.LogWarning("[UIBag] 缺少 Resources/UIBagPrefabHolder.asset。");
                return;
            }

            // 优先用主菜单（UIManual）；没有配置时退回旧背包面板。
            var prefab = holder.menuPrefab != null ? holder.menuPrefab : holder.prefab;
            if (prefab == null)
            {
                Debug.LogWarning("[UIBag] UIBagPrefabHolder 没有指定菜单或背包预制体。");
                return;
            }

            var ui = Object.Instantiate(prefab);
            ui.name = holder.menuPrefab != null ? "UIManualUI" : "UIBagUI";

            EnsureEventSystem();
        }

        /// <summary>奖励弹窗：所有串联场景自动生成一个，收获 / 生成 / 解锁时弹出。</summary>
        private static void EnsureRewardUi()
        {
            if (Object.FindObjectOfType<UIRewardView>(true) != null) return;

            var holder = Resources.Load<UIBagPrefabHolder>(HolderResourcePath);
            if (holder == null || holder.rewardPrefab == null) return;

            var ui = Object.Instantiate(holder.rewardPrefab);
            ui.name = "UIRewardUI";

            EnsureEventSystem();
        }

        /// <summary>图鉴：所有串联场景自动生成一个（默认隐藏），主菜单「图鉴」按钮打开。</summary>
        private static void EnsureHandbookUi()
        {
            if (Object.FindObjectOfType<UIHandbookView>(true) != null) return;

            var holder = Resources.Load<UIBagPrefabHolder>(HolderResourcePath);
            if (holder == null || holder.handbookPrefab == null) return;

            var ui = Object.Instantiate(holder.handbookPrefab);
            ui.name = "UIHandbookUI";

            EnsureEventSystem();
        }

        /// <summary>图鉴详情：所有串联场景自动生成一个（默认隐藏）。</summary>
        private static void EnsureDetailsUi()
        {
            if (Object.FindObjectOfType<UIHandbookDetailView>(true) != null) return;

            var holder = Resources.Load<UIBagPrefabHolder>(HolderResourcePath);
            if (holder == null || holder.detailsPrefab == null) return;

            var ui = Object.Instantiate(holder.detailsPrefab);
            ui.name = "UIHandbookDetailsUI";

            EnsureEventSystem();
        }

        /// <summary>世界空间 UI 需要 EventSystem 才能点页签；没有就补一个 XR UI Input Module。</summary>
        private static void EnsureEventSystem()
        {
            if (Object.FindObjectOfType<EventSystem>(true) != null) return;

            var go = new GameObject("EventSystem");
            go.AddComponent<EventSystem>();
            var module = go.AddComponent<XRUIInputModule>();
            module.enableBuiltinActionsAsFallback = true;
        }

        /// <summary>给没有手势组件的场景（种植园）补一个左手握拳呼出组件。</summary>
        private static LeftHandBackpackGesture CreateGesture()
        {
            var go = new GameObject("BackpackGesture");
            var gesture = go.AddComponent<LeftHandBackpackGesture>();

            // PXR 关节坐标在 XR Origin 的追踪空间里，和 HandInteraction 用同一个原点。
            var origin = Object.FindObjectOfType<Unity.XR.CoreUtils.XROrigin>();
            if (origin != null) gesture.trackingSpace = origin.transform;

            return gesture;
        }
    }
}
