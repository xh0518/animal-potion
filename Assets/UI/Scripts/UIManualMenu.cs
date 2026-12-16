using PotionShop;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PotionLab.UI
{
    /// <summary>
    /// 左手「抬手 + 握拳」呼出的主菜单：
    ///  - 上方 Button_map_1/2/3：魔药工坊 / 种植园 / 魔药商店 三个场景；
    ///  - 下方 Button_1/2/3/4：背包 / 技能 / 图鉴 / 设置；
    ///  - 背包按钮打开现有的 UIBag 面板，菜单收起；松手 / 再握拳时一并收起。
    /// 技能 / 图鉴 / 设置暂时通过 UnityEvent 预留，页面做好后挂上去即可。
    /// </summary>
    public class UIManualMenu : MonoBehaviour
    {
        [Header("场景按钮（Button_map_1/2/3）")]
        public Button labButton;      // 制作魔药场景
        public Button farmButton;     // 种植场景
        public Button shopButton;     // 商店场景

        [Header("当前场景箭头（Image_arrow）")]
        public GameObject labArrow;
        public GameObject farmArrow;
        public GameObject shopArrow;

        [Header("功能按钮（Button_1/2/3/4）")]
        public Button bagButton;      // 背包
        public Button skillsButton;   // 技能
        public Button codexButton;    // 图鉴
        public Button settingsButton; // 设置

        [Header("事件（可选，Inspector 里挂）")]
        public UnityEvent onMenuOpened;
        public UnityEvent onBag;
        public UnityEvent onSkills;
        public UnityEvent onCodex;
        public UnityEvent onSettings;

        private UIBagDisplay menuDisplay;
        private LeftHandBackpackGesture gesture;
        private GameObject bagInstance;
        private UIBagDisplay bagDisplay;
        private GameObject settingsInstance;
        private UIBagDisplay settingsDisplay;
        private bool gestureBound;

        private void Awake()
        {
            menuDisplay = GetComponent<UIBagDisplay>();
            AutoFindButtons();
            BindButtons();
            RefreshSceneIndicator();
            RefreshRedDots();
            BindGesture();
        }

        private void OnEnable()
        {
            RefreshSceneIndicator();
            RefreshRedDots();
            BindGesture();
        }

        private void OnDisable()
        {
            UnbindGesture();
        }

        private void OnDestroy()
        {
            UnbindGesture();
        }

        // ── 场景 ────────────────────────────────────────────────

        public void OpenLabScene() => ShopSceneFlow.LoadScene(ShopSceneFlow.LabSceneName);

        public void OpenFarmScene() => ShopSceneFlow.LoadScene(ShopSceneFlow.FarmSceneName);

        public void OpenShopScene() => ShopSceneFlow.LoadScene(ShopSceneFlow.ShopSceneName);

        // ── 功能按钮 ────────────────────────────────────────────

        /// <summary>打开背包面板，并把菜单收起。</summary>
        public void OpenBag()
        {
            onBag?.Invoke();

            // 背包按钮的红点由「还没看过的植物/魔药」决定：打开背包只是刷新一下，
            // 要点开详情、或道具被交付/取出后才会消失。
            RefreshRedDots();

            CloseCodex();
            EnsureBag();
            if (bagDisplay != null) bagDisplay.SetOpen(true);
            if (menuDisplay != null) menuDisplay.SetOpen(false);
        }

        public void OpenSkills()
        {
            onSkills?.Invoke();
            Debug.Log("[UIManual] 技能页待实现（把页面挂到 onSkills 上即可）。");
        }

        /// <summary>背包页的返回按钮：收起背包、重新显示主菜单。</summary>
        public void BackToMenu()
        {
            CloseBag();
            CloseSettings();
            CloseCodex();

            if (menuDisplay != null)
            {
                menuDisplay.SetOpen(true);
                RefreshSceneIndicator();
                RefreshRedDots();
            }

            onMenuOpened?.Invoke();
        }

        /// <summary>打开设置界面，并把菜单收起。</summary>
        public void OpenSettings()
        {
            onSettings?.Invoke();

            CloseCodex();
            EnsureSettings();
            if (settingsDisplay != null) settingsDisplay.SetOpen(true);
            if (menuDisplay != null) menuDisplay.SetOpen(false);
        }

        public void OpenCodex()
        {
            onCodex?.Invoke();

            // 图鉴按钮的红点由「还没看过的图鉴卡片」决定：打开图鉴只是刷新一下，
            // 要点开对应详情后才会消失。
            RefreshRedDots();

            var handbook = FindObjectOfType<UIHandbookView>(true);
            if (handbook != null)
            {
                handbook.Show();
                if (menuDisplay != null) menuDisplay.SetOpen(false);
            }
            else
            {
                Debug.Log("[UIManual] 场景里没有 UIHandbookView（检查 Resources/UIBagPrefabHolder.asset 的 handbookPrefab）。");
            }
        }

        // ── 内部 ────────────────────────────────────────────────

        private void AutoFindButtons()
        {
            if (labButton == null) labButton = FindButton("Canvas/Button_map_1");
            if (farmButton == null) farmButton = FindButton("Canvas/Button_map_2");
            if (shopButton == null) shopButton = FindButton("Canvas/Button_map_3");
            if (bagButton == null) bagButton = FindButton("Canvas/Button_1");
            if (skillsButton == null) skillsButton = FindButton("Canvas/Button_2");
            if (codexButton == null) codexButton = FindButton("Canvas/Button_3");
            if (settingsButton == null) settingsButton = FindButton("Canvas/Button_4");

            if (labArrow == null) labArrow = FindChild("Canvas/Button_map_1/Image_arrow");
            if (farmArrow == null) farmArrow = FindChild("Canvas/Button_map_2/Image_arrow");
            if (shopArrow == null) shopArrow = FindChild("Canvas/Button_map_3/Image_arrow");
        }

        private Button FindButton(string path)
        {
            var target = transform.Find(path);
            return target != null ? target.GetComponent<Button>() : null;
        }

        private GameObject FindChild(string path)
        {
            var target = transform.Find(path);
            return target != null ? target.gameObject : null;
        }

        private static bool IsFarmScene =>
            SceneManager.GetActiveScene().name == ShopSceneFlow.FarmSceneName;

        private static bool IsLabScene =>
            SceneManager.GetActiveScene().name == ShopSceneFlow.LabSceneName;

        private static bool IsShopScene =>
            SceneManager.GetActiveScene().name == ShopSceneFlow.ShopSceneName;

        /// <summary>
        /// 主菜单红点：
        ///  - 种植场景：新收录的植物（背包按钮）、新解锁的植物图鉴（图鉴按钮）；
        ///  - 工坊场景：新制作的魔药（背包按钮）；
        ///  - 商店场景：新解锁的动物图鉴（图鉴按钮）；
        ///  - 其他场景不显示。
        /// </summary>
        private void RefreshRedDots()
        {
            bool farm = IsFarmScene;
            bool lab = IsLabScene;
            bool shop = IsShopScene;
            bool bagDot = (farm && ShopSession.HasNewBagButton) || (lab && ShopSession.HasNewPotionButton);
            bool codexDot = (farm && ShopSession.HasNewCodexButton) || (shop && ShopSession.HasNewCodexAnimalButton);
            RedDot.Set(bagButton != null ? bagButton.transform : null, bagDot);
            RedDot.Set(codexButton != null ? codexButton.transform : null, codexDot);
        }

        /// <summary>只在玩家当前所在场景的那个按钮上显示 Image_arrow。</summary>
        private void RefreshSceneIndicator()
        {
            string active = SceneManager.GetActiveScene().name;
            SetActive(labArrow, active == ShopSceneFlow.LabSceneName);
            SetActive(farmArrow, active == ShopSceneFlow.FarmSceneName);
            SetActive(shopArrow, active == ShopSceneFlow.ShopSceneName);
        }

        private static void SetActive(GameObject target, bool active)
        {
            if (target != null && target.activeSelf != active) target.SetActive(active);
        }

        private void BindButtons()
        {
            Bind(labButton, OpenLabScene);
            Bind(farmButton, OpenFarmScene);
            Bind(shopButton, OpenShopScene);
            Bind(bagButton, OpenBag);
            Bind(skillsButton, OpenSkills);
            Bind(codexButton, OpenCodex);
            Bind(settingsButton, OpenSettings);
        }

        private static void Bind(Button button, UnityAction action)
        {
            if (button == null) return;
            button.onClick.RemoveListener(action);
            button.onClick.AddListener(action);
        }

        private void BindGesture()
        {
            if (gesture == null) gesture = FindObjectOfType<LeftHandBackpackGesture>();
            if (gesture == null || gestureBound) return;
            gesture.OnToggle += OnGestureToggle;
            gestureBound = true;
        }

        private void UnbindGesture()
        {
            if (gesture == null || !gestureBound) return;
            gesture.OnToggle -= OnGestureToggle;
            gestureBound = false;
        }

        private void OnGestureToggle(bool open)
        {
            if (open)
            {
                // 菜单回到前台时只显示菜单本身（子页面全部收起）。
                CloseBag();
                CloseSettings();
                CloseCodex();
                RefreshSceneIndicator();
                RefreshRedDots();
                onMenuOpened?.Invoke();
            }
            else
            {
                // 松手：一次性关闭所有界面（菜单 / 背包 / 设置 / 图鉴 / 图鉴详情 / 奖励）。
                CloseAllUI();
            }
        }

        private void CloseCodex()
        {
            var detail = FindObjectOfType<UIHandbookDetailView>(true);
            if (detail != null) detail.HideImmediate();

            var handbook = FindObjectOfType<UIHandbookView>(true);
            if (handbook != null) handbook.Hide();
        }

        /// <summary>把手松开后关闭所有浮出界面。</summary>
        public void CloseAllUI()
        {
            CloseBag();
            CloseSettings();
            CloseCodex();

            var reward = FindObjectOfType<UIRewardView>(true);
            if (reward != null) reward.Hide();
        }

        private void EnsureBag()
        {
            if (bagInstance != null) return;

            var holder = Resources.Load<UIBagPrefabHolder>("UIBagPrefabHolder");
            if (holder == null || holder.prefab == null)
            {
                Debug.LogWarning("[UIManual] 缺少 Resources/UIBagPrefabHolder.asset，或没有指定背包预制体。");
                return;
            }

            bagInstance = Instantiate(holder.prefab);
            bagInstance.name = "UIBagPage";

            bagDisplay = bagInstance.GetComponent<UIBagDisplay>();
            // 保留组件启用：bindToGesture 在预制体里已关掉，手势不会打开它，但打开后会跟手。

            // 背包页里的返回按钮：回到主菜单。
            var backButton = bagInstance.transform.Find("Canvas/Button_back");
            if (backButton != null)
            {
                var button = backButton.GetComponent<Button>();
                if (button != null)
                {
                    button.onClick.RemoveListener(BackToMenu);
                    button.onClick.AddListener(BackToMenu);
                }
            }
        }

        private void CloseBag()
        {
            if (bagDisplay != null) bagDisplay.SetOpen(false);
        }

        private void EnsureSettings()
        {
            if (settingsInstance != null) return;

            var holder = Resources.Load<UIBagPrefabHolder>("UIBagPrefabHolder");
            if (holder == null || holder.settingsPrefab == null)
            {
                Debug.LogWarning("[UIManual] 缺少 Resources/UIBagPrefabHolder.asset，或没有指定设置界面预制体。");
                return;
            }

            settingsInstance = Instantiate(holder.settingsPrefab);
            settingsInstance.name = "UISetUpPage";

            settingsDisplay = settingsInstance.GetComponent<UIBagDisplay>();

            // 设置页的返回按钮：回到主菜单。
            var backButton = settingsInstance.transform.Find("Canvas/Button_back");
            if (backButton != null)
            {
                var button = backButton.GetComponent<Button>();
                if (button != null)
                {
                    button.onClick.RemoveListener(BackToMenu);
                    button.onClick.AddListener(BackToMenu);
                }
            }
        }

        private void CloseSettings()
        {
            if (settingsDisplay != null) settingsDisplay.SetOpen(false);
        }
    }
}
