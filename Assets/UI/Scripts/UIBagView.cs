using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

namespace PotionLab.UI
{
    /// <summary>一条背包显示数据（不依赖场景里的物品对象，方便外部直接填充）。</summary>
    public struct UIBagItemEntry
    {
        public string displayName;
        public int quality;      // 0 普通 / 1 优秀 / 2 精英 / 3 史诗 / 4 传说
        public int count;
        public bool infinite;    // true 时数量显示 ∞
        public Sprite icon;
    }

    /// <summary>
    /// 背包 UI 控制器：页签（素材 / 魔药）+ 按品质填格子 + 数量 / 空状态。
    /// 数据来源二选一：
    ///  1. 场景里的 <see cref="Backpack"/>（自动读取 IStorable，按 ItemTable 取品质）；
    ///  2. 外部直接调用 <see cref="Show"/> 传入 <see cref="UIBagItemEntry"/> 列表。
    ///
    /// 规则：
    ///  - 同一道具默认合并成一格并显示数量（groupItems）；
    ///  - <see cref="IngredientItem.infiniteCount"/> 的道具数量显示 ∞；
    ///  - 没有道具的格子直接隐藏，不显示空位；
    ///  - 魔药页为空时显示 <see cref="emptyText"/>，其余情况隐藏。
    /// </summary>
    public class UIBagView : MonoBehaviour
    {
        [Header("数据源")]
        [Tooltip("留空时运行时自动 FindObjectOfType<Backpack>()")]
        public Backpack backpack;
        [Tooltip("留空时从 Resources/ItemTable 读取")]
        public ItemTable itemTable;
        [Tooltip("同一道具合并到一个格子并显示数量")]
        public bool groupItems = true;

        [Header("布局")]
        public RectTransform content;
        [Tooltip("超出已有格子数量时用于实例化的模板（不可激活）")]
        public UIBagSlotView slotTemplate;

        [Tooltip("点击格子时接管取出的逻辑（LabBackpackBridge / ShopBackpackSink 等）")]
        public MonoBehaviour slotSink;
        [Tooltip("空状态文字（魔药页没有道具时显示，其余情况隐藏）")]
        public TMP_Text emptyText;

        [Header("页签")]
        public Button materialTab;   // 素材 → 草药
        public Button potionTab;     // 魔药 → 药水
        public BackpackCategory category = BackpackCategory.Herb;

        [Header("页签选中效果")]
        [Tooltip("素材页签的底图（留空则取按钮的 Target Graphic）")]
        public Image materialTabImage;
        [Tooltip("魔药页签的底图（留空则取按钮的 Target Graphic）")]
        public Image potionTabImage;
        [Tooltip("选中页签用的贴图（默认 ui_bag_btn_2，青色）")]
        public Sprite tabActiveSprite;
        [Tooltip("未选中页签用的贴图（默认 ui_bag_btn_1，粉色）")]
        public Sprite tabIdleSprite;

        private class Entry
        {
            public IStorable item;
            public string name;
            public int quality;
            public int count;
            public bool infinite;
            public Sprite icon;
        }

        private readonly List<UIBagSlotView> slots = new List<UIBagSlotView>();
        private readonly List<IStorable> buffer = new List<IStorable>();
        private readonly List<Entry> entries = new List<Entry>();
        private bool buttonsBound;

        private void Awake()
        {
            Resolve();
            BindButtons();
            ConfigureTabButtons();
            ApplySceneTabs();
            UpdateTabVisuals();

            var scroll = GetComponentInChildren<ScrollRect>(true);
            if (scroll != null) HandScrollDrag.Ensure(scroll);
        }

        private void OnEnable()
        {
            Resolve();
            BindButtons();
            ConfigureTabButtons();
            ApplySceneTabs();
            UpdateTabVisuals();

            if (backpack != null)
            {
                backpack.OnChanged -= Refresh;
                backpack.OnChanged += Refresh;
            }
            Refresh();
        }

        private void OnDisable()
        {
            if (backpack != null) backpack.OnChanged -= Refresh;
        }

        /// <summary>
        /// 商店里背包只卖魔药：打开时直接停在「魔药」页，并隐藏素材/魔药两个页签按钮。
        /// 其他场景保留页签，打开时默认停在「素材」页。
        /// </summary>
        private void ApplySceneTabs()
        {
            bool shop = SceneManager.GetActiveScene().name == PotionShop.ShopSceneFlow.ShopSceneName;
            if (materialTab != null) materialTab.gameObject.SetActive(!shop);
            if (potionTab != null) potionTab.gameObject.SetActive(!shop);
            category = shop ? BackpackCategory.Prop : BackpackCategory.Herb;
        }

        // ── 外部 API ─────────────────────────────────────────────

        /// <summary>切到素材页并刷新。</summary>
        public void ShowMaterials() => SetCategory(BackpackCategory.Herb);

        /// <summary>切到魔药页并刷新。</summary>
        public void ShowPotions() => SetCategory(BackpackCategory.Prop);

        /// <summary>切换分类并刷新（同时切换页签高亮）。</summary>
        public void SetCategory(BackpackCategory newCategory)
        {
            category = newCategory;
            UpdateTabVisuals();
            Refresh();
        }

        /// <summary>用外部数据直接填格子（不走场景里的 Backpack）。</summary>
        public void Show(IList<UIBagItemEntry> items)
        {
            entries.Clear();
            if (items != null)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    var item = items[i];
                    entries.Add(new Entry
                    {
                        item = null,
                        name = item.displayName,
                        quality = item.quality,
                        count = item.count > 0 ? item.count : 1,
                        infinite = item.infinite,
                        icon = item.icon
                    });
                }
            }
            ApplyEntries();
        }

        /// <summary>按场景背包刷新当前分类。</summary>
        public void Refresh()
        {
            Resolve();
            EnsureSlots();

            // 场景里没有背包（例如预制体预览）时：编辑器里保留摆好的外观；运行时按空背包处理。
            if (backpack == null)
            {
                if (Application.isPlaying)
                {
                    for (int i = 0; i < slots.Count; i++)
                        slots[i].gameObject.SetActive(false);
                    if (emptyText != null)
                        emptyText.gameObject.SetActive(category == BackpackCategory.Prop);
                }
                else if (emptyText != null)
                {
                    emptyText.gameObject.SetActive(false);
                }
                RefreshTabDots();
                return;
            }

            BuildEntries();
            ApplyEntries();
            RefreshTabDots();
        }

        /// <summary>
        /// 页签红点：素材页 = 有未查看的新素材；魔药页 = 有未查看的新魔药。
        /// </summary>
        private void RefreshTabDots()
        {
            if (materialTab != null)
                RedDot.Set(materialTab.transform, PotionShop.ShopSession.HasNewBagButton);
            if (potionTab != null)
                RedDot.Set(potionTab.transform, PotionShop.ShopSession.HasNewPotionButton);
        }

        // ── 内部 ─────────────────────────────────────────────────

        private void Resolve()
        {
            if (backpack == null) backpack = FindObjectOfType<Backpack>();
            if (itemTable == null) itemTable = ItemTable.Load();
        }

        private void BindButtons()
        {
            if (buttonsBound) return;
            buttonsBound = true;

            if (materialTab != null)
            {
                materialTab.onClick.RemoveListener(ShowMaterials);
                materialTab.onClick.AddListener(ShowMaterials);
            }
            if (potionTab != null)
            {
                potionTab.onClick.RemoveListener(ShowPotions);
                potionTab.onClick.AddListener(ShowPotions);
            }
        }

        private void ResolveTabImages()
        {
            if (materialTabImage == null && materialTab != null)
                materialTabImage = materialTab.targetGraphic as Image;
            if (potionTabImage == null && potionTab != null)
                potionTabImage = potionTab.targetGraphic as Image;
        }

        /// <summary>页签按钮用颜色过渡做悬停/按下反馈，选中态由贴图切换表现。</summary>
        private void ConfigureTabButtons()
        {
            ConfigureTabButton(materialTab);
            ConfigureTabButton(potionTab);
        }

        private static void ConfigureTabButton(Button button)
        {
            if (button == null) return;

            button.transition = Selectable.Transition.ColorTint;
            var colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(0.96f, 0.96f, 0.96f, 1f);
            colors.pressedColor = new Color(0.84f, 0.84f, 0.84f, 1f);
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(0.6f, 0.6f, 0.6f, 0.5f);
            button.colors = colors;
        }

        /// <summary>选中的页签换高亮贴图，另一个换回未选中贴图。</summary>
        private void UpdateTabVisuals()
        {
            ResolveTabImages();

            bool herbSelected = category == BackpackCategory.Herb;
            if (materialTabImage != null && tabActiveSprite != null && tabIdleSprite != null)
                materialTabImage.sprite = herbSelected ? tabActiveSprite : tabIdleSprite;
            if (potionTabImage != null && tabActiveSprite != null && tabIdleSprite != null)
                potionTabImage.sprite = herbSelected ? tabIdleSprite : tabActiveSprite;
        }

        private void BuildEntries()
        {
            entries.Clear();
            buffer.Clear();
            backpack.GetItems(category, buffer);

            // 品质高的排前面：5 > 4 > 3 > 2 > 1；同品质按名字。
            buffer.Sort((a, b) =>
            {
                int qa = QualityOf(a);
                int qb = QualityOf(b);
                if (qa != qb) return qb.CompareTo(qa);
                return string.CompareOrdinal(a.DisplayName, b.DisplayName);
            });

            // 魔药每瓶属性都不同，必须一瓶一格，绝不合并。
            bool canGroup = groupItems && category != BackpackCategory.Prop;
            Dictionary<string, int> index = canGroup ? new Dictionary<string, int>() : null;
            for (int i = 0; i < buffer.Count; i++)
            {
                var item = buffer[i];
                if (item == null) continue;

                if (canGroup)
                {
                    string key = KeyOf(item);
                    if (index.TryGetValue(key, out int slotIndex))
                    {
                        var merged = entries[slotIndex];
                        merged.count++;
                        merged.infinite |= IsInfinite(item);
                        continue;
                    }
                    index[key] = entries.Count;
                }

                entries.Add(new Entry
                {
                    item = item,
                    name = item.DisplayName,
                    quality = QualityOf(item),
                    count = 1,
                    infinite = IsInfinite(item),
                    icon = null
                });
            }
        }

        private void ApplyEntries()
        {
            EnsureSlots();
            UpdateTabVisuals();

            for (int i = 0; i < slots.Count; i++)
            {
                if (i < entries.Count)
                {
                    slots[i].gameObject.SetActive(true);
                    var e = entries[i];
                    slots[i].SetItem(e.item, e.name, e.quality, e.count, e.infinite, e.icon);
                    // 种植场景：新收录进背包的植物格子亮红点；工坊：新制作的魔药格子亮红点。
                    string scene = SceneManager.GetActiveScene().name;
                    bool farm = scene == PotionShop.ShopSceneFlow.FarmSceneName;
                    bool lab = scene == PotionShop.ShopSceneFlow.LabSceneName;
                    bool newHerb = farm && e.item is IngredientItem herb
                                   && PotionShop.ShopSession.IsBagHerbNew(herb.herbId);
                    bool newPotion = lab && e.item is PotionBottle potion && potion.isNew;
                    slots[i].SetNewDot(newHerb || newPotion);
                }
                else
                {
                    // 道具不存在就不展示格子。
                    slots[i].gameObject.SetActive(false);
                }
            }

            if (emptyText != null)
                emptyText.gameObject.SetActive(category == BackpackCategory.Prop && entries.Count == 0);
        }

        private void EnsureSlots()
        {
            if (content == null) return;

            // 内容下已有格子视图就直接用，不重复实例化。
            if (slots.Count == 0)
            {
                foreach (Transform child in content)
                {
                    var view = child.GetComponent<UIBagSlotView>();
                    if (view != null) slots.Add(view);
                }
            }

            if (slotTemplate == null) return;

            // 道具比现有格子多时，按模板补齐。
            while (slots.Count < entries.Count)
            {
                var instance = Instantiate(slotTemplate, content, false);
                instance.gameObject.SetActive(true);
                slots.Add(instance);
            }

            for (int i = 0; i < slots.Count; i++) EnsureSlotClick(slots[i]);
        }

        /// <summary>给格子加 3D 点击代理（徒手 / 手柄 / 鼠标 / 眼追都能点，带白色 hover 反馈）。</summary>
        private void EnsureSlotClick(UIBagSlotView slot)
        {
            if (slot == null) return;
            var button = slot.GetComponent<Button>();
            if (button == null) button = slot.gameObject.AddComponent<Button>();
            button.targetGraphic = slot.frame != null ? slot.frame : slot.GetComponent<Graphic>();
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(() => OnSlotClicked(slot));
            HandUIButtonBridge.AddProxy(button, false, 40f);
        }


        private void OnSlotClicked(UIBagSlotView slot)
        {
            if (slot == null || slot.Item == null || backpack == null) return;


            // 种植场景：点开看过这株新植物后，清掉它格子上的红点；
            // 看过这株植物也算看过它的图鉴，图鉴红点一起消掉。
            if (SceneManager.GetActiveScene().name == PotionShop.ShopSceneFlow.FarmSceneName
                && slot.Item is IngredientItem newHerb)
            {
                if (PotionShop.ShopSession.IsBagHerbNew(newHerb.herbId))
                {
                    PotionShop.ShopSession.ClearBagHerbNew(newHerb.herbId);
                    slot.SetNewDot(false);
                }
                if (PotionShop.ShopSession.IsCodexHerbNew(newHerb.herbId))
                    PotionShop.ShopSession.ClearCodexHerbNew(newHerb.herbId);
                RefreshTabDots();
            }

            // 工坊：点开看过这瓶新魔药后，清掉它格子上的红点。
            if (SceneManager.GetActiveScene().name == PotionShop.ShopSceneFlow.LabSceneName
                && slot.Item is PotionBottle newPotion && newPotion.isNew)
            {
                newPotion.isNew = false;
                PotionShop.ShopSession.ClearPotionNew(newPotion.Attributes, newPotion.DisplayName);
                slot.SetNewDot(false);
                RefreshTabDots();
            }

            ResolveSlotSink();

            if (slotSink is IBackpackSlotSink sink)
            {
                sink.TryHandleSlotClick(backpack, slot.Item);
                return;
            }

            Debug.LogWarning("[UIBag] 格子点击没有接管口（slotSink 为空），物品未取出。");
        }

        /// <summary>
        /// 解析格子点击的接管口：优先用旧背包面板上配置的 sink；
        /// 场景里没有旧面板时（如种植园），直接找场景里实现了 IBackpackSlotSink 的组件。
        /// </summary>
        private void ResolveSlotSink()
        {
            if (slotSink != null) return;

            var legacy = FindObjectOfType<BackpackPanel>(true);
            if (legacy != null && legacy.slotSink != null)
            {
                slotSink = legacy.slotSink;
                return;
            }

            var all = FindObjectsOfType<MonoBehaviour>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] is IBackpackSlotSink)
                {
                    slotSink = all[i];
                    return;
                }
            }
        }

        /// <summary>同一道具的合并键：草药按 id + 是否素材球，药水按名字 + 六维。</summary>
        private static string KeyOf(IStorable item)
        {
            if (item is IngredientItem herb)
            {
                string id = string.IsNullOrEmpty(herb.herbId) ? herb.DisplayName : herb.herbId;
                return "H|" + id + "|" + (herb.IsBall ? "ball" : "herb");
            }

            if (item is PotionBottle bottle)
                return "P|" + bottle.DisplayName + "|" + AttributesKey(bottle.Attributes);

            return "O|" + item.DisplayName;
        }

        private static string AttributesKey(PotionAttributes attributes)
        {
            if (attributes == null) return string.Empty;
            var sb = new StringBuilder(PotionAttributes.AxisCount * 5);
            for (int i = 0; i < PotionAttributes.AxisCount; i++)
                sb.Append(attributes[i].ToString("F2", CultureInfo.InvariantCulture)).Append(',');
            return sb.ToString();
        }

        private static bool IsInfinite(IStorable item) =>
            item is IngredientItem herb && herb.infiniteCount;

        /// <summary>取一个 IStorable 的品质（1–5）：草药查表 id，药水优先用自身品质。</summary>
        private int QualityOf(IStorable item)
        {
            if (item == null) return 1;

            if (item is IngredientItem herbItem)
            {
                if (itemTable != null && !string.IsNullOrEmpty(herbItem.herbId))
                {
                    var def = itemTable.Get(herbItem.herbId);
                    if (def != null) return Mathf.Clamp(def.quality, 1, 5);
                }
                return 1;
            }

            if (item is PotionBottle bottle)
            {
                if (bottle.quality >= 1 && bottle.quality <= 5) return bottle.quality;

                if (itemTable != null)
                {
                    var def = itemTable.MatchPotion(bottle.Attributes);
                    if (def != null) return Mathf.Clamp(def.quality, 1, 5);
                }
                return PotionQuality.Of(bottle.Attributes);
            }

            return 1;
        }
    }
}
