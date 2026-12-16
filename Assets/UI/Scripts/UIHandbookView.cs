using System.Collections.Generic;
using PotionLab;
using PotionShop;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace PotionLab.UI
{
    /// <summary>
    /// 图鉴（UIHandbook 预制体）：植物图鉴 / 动物图鉴两个页签。
    ///  - 未解锁：模型置灰 + 显示 Image_lock，点击不能查看详情；
    ///  - 已解锁：点击格子，在右侧 Panel_goods 显示放大的 3D 模型 + 名字 / 品质；
    ///  - 排序：品质 5 &gt; 4 &gt; 3 &gt; 2 &gt; 1，同品质已解锁在前；
    ///  - 植物只统计成熟状态（收割时由 FarmManager 记录）；动物在商店交付时解锁。
    /// 由 <see cref="UIBagBootstrap"/> 自动生成（隐藏），主菜单「图鉴」按钮打开。
    /// </summary>
    public class UIHandbookView : MonoBehaviour
    {
        public enum Tab
        {
            Plants = 0,
            Animals = 1
        }

        [Header("引用")]
        public Canvas canvas;
        [Tooltip("Scroll View/Viewport/Content（GridLayoutGroup）")]
        public Transform content;
        [Tooltip("右侧详情面板 Panel_goods")]
        public UIBagSlotView detailSlot;
        public UIBagItemPreview detailPreview;
        public GameObject detailLock;
        public Button plantTab;
        public Button animalTab;
        public Button backButton;

        [Header("摆放")]
        public float worldScale = 0.0011f;
        public float distance = 1.2f;
        public Vector3 offset = new Vector3(0f, -0.02f, 0f);

        [Tooltip("跟手时的缩放（手边距离近，缩到约 0.6 米宽）")]
        public float handScale = 0.00062f;

        [Header("格子")]
        public int cellTextureSize = 128;
        public Color lockedTint = new Color(0.55f, 0.55f, 0.55f, 1f);

        public static UIHandbookView Instance { get; private set; }

        private sealed class CodexEntry
        {
            public string id;
            public string displayName;
            public int quality;
            public bool unlocked;
            public GameObject model;
            public PotionAttributes attributes;
            public Material previewMaterial;
            public ShopAnimalCatalog.Entry animal;
        }

        private sealed class Cell
        {
            public GameObject root;
            public UIBagSlotView slot;
            public UIBagItemPreview preview;
            public GameObject lockObj;
            public Image frame;
            public Button button;
            public int entryIndex = -1;
            public bool rendered;
        }

        private const int Columns = 5;
        private const float CellW = 147f;
        private const float CellH = 203f;
        private const float Gap = 10f;
        private const float RowH = CellH + Gap;

        private readonly List<Cell> cells = new List<Cell>();
        private readonly List<CodexEntry> entries = new List<CodexEntry>();
        private readonly List<Cell> pendingPreviews = new List<Cell>();
        private bool animalCatalogPrewarmed;
        private Transform cellTemplate;
        private ScrollRect scrollRect;
        private RectTransform viewport;
        private TMP_Text detailName;
        private Tab tab = Tab.Plants;
        private int selected = -1;
        private float lastScrollY = -1f;
        private bool built;
        private bool visible;
        private readonly List<GameObject> hiddenOnShow = new List<GameObject>();

        private void Awake()
        {
            Instance = this;

            if (canvas == null) canvas = GetComponentInChildren<Canvas>(true);
            if (canvas != null) canvas.worldCamera = Camera.main;

            if (content == null && canvas != null)
            {
                var t = canvas.transform.Find("Scroll View/Viewport/Content");
                if (t != null) content = t;
            }
            if (detailSlot == null && canvas != null)
            {
                var t = canvas.transform.Find("Panel_goods");
                if (t != null) detailSlot = t.GetComponent<UIBagSlotView>();
            }
            if (detailPreview == null && detailSlot != null)
            {
                var t = detailSlot.transform.Find("Panel_3d_effect");
                if (t != null) detailPreview = t.GetComponent<UIBagItemPreview>();
            }
            if (detailLock == null && detailSlot != null)
            {
                var t = detailSlot.transform.Find("Image_lock");
                if (t != null) detailLock = t.gameObject;
            }
            if (plantTab == null && canvas != null)
            {
                var t = canvas.transform.Find("Button_1");
                if (t != null) plantTab = t.GetComponent<Button>();
            }
            if (animalTab == null && canvas != null)
            {
                var t = canvas.transform.Find("Button_2");
                if (t != null) animalTab = t.GetComponent<Button>();
            }
            if (backButton == null && canvas != null)
            {
                var t = canvas.transform.Find("Button_back");
                if (t != null) backButton = t.GetComponent<Button>();
            }

            if (canvas != null)
            {
                var scrollT = canvas.transform.Find("Scroll View");
                if (scrollT != null)
                {
                    scrollRect = scrollT.GetComponent<ScrollRect>();
                    viewport = scrollRect != null ? scrollRect.viewport : null;
                    if (scrollRect != null)
            {
                scrollRect.onValueChanged.AddListener(_ => UpdatePool());
                HandScrollDrag.Ensure(scrollRect);
            }
                }
            }

            if (backButton != null)
            {
                backButton.onClick.RemoveListener(Close);
                backButton.onClick.AddListener(Close);
            }
            if (plantTab != null)
            {
                plantTab.onClick.RemoveAllListeners();
                plantTab.onClick.AddListener(ShowPlants);
            }
            if (animalTab != null)
            {
                animalTab.onClick.RemoveAllListeners();
                animalTab.onClick.AddListener(ShowAnimals);
            }

            // 详情面板原本在画布外（x=803），把它挪到可见的右侧。
            if (detailSlot != null)
            {
                var rt = detailSlot.transform as RectTransform;
                if (rt != null) rt.anchoredPosition = new Vector2(428f, -50f);
                detailSlot.gameObject.SetActive(true);
            }
            if (detailLock != null) detailLock.SetActive(true);

            BuildDetailName();
            Hide();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void ShowPlants() => ShowTab(Tab.Plants);

        public void ShowAnimals() => ShowTab(Tab.Animals);

        public void Show()
        {
            if (canvas == null) return;
            visible = true;
            Place();
            canvas.gameObject.SetActive(true);
            HideSceneNav();
            // 打开图鉴后顺手在后台把动物目录加载好（切到动物页时就不用再等这次加载）。
            if (!animalCatalogPrewarmed)
            {
                animalCatalogPrewarmed = true;
                StartCoroutine(PrewarmAnimalCatalog());
            }
            // 商店里解锁了新动物：打开图鉴时直接切到动物页，方便看到红点。
            Tab target = tab;
            if (SceneManager.GetActiveScene().name == ShopSceneFlow.ShopSceneName && ShopSession.HasNewCodexAnimals)
                target = Tab.Animals;
            ShowTab(target);
            ResetCellFeedback();
            // 打开图鉴后 0.2s 内不接受"打开详情"的点击，避免呼出图鉴的那一下顺手把详情也点开了。
            detailReadyAt = Time.unscaledTime + detailOpenDelay;
        }

        private System.Collections.IEnumerator PrewarmAnimalCatalog()
        {
            yield return null;   // 先让图鉴界面显示出来
            // 等界面稳定一会儿再预载，并且用 LoadAsync：
            // 之前一打开就同步 Resources.Load 整个动物目录（180 个预制体的依赖），
            // 主线程会卡住一会儿。
            yield return new WaitForSecondsRealtime(0.25f);
            if (!visible || animalCatalog != null) yield break;

            var request = Resources.LoadAsync<ShopAnimalCatalog>("ShopAnimalCatalog");
            while (request != null && !request.isDone) yield return null;
            if (request != null) animalCatalog = request.asset as ShopAnimalCatalog;
        }

        private ShopAnimalCatalog animalCatalog;

        /// <summary>打开图鉴后到允许打开详情之间的冷却（秒）。</summary>
        public float detailOpenDelay = 0.2f;
        private float detailReadyAt;

        /// <summary>
        /// 图鉴重新显示时，把所有格子按钮的按压缩放/悬停/选中框恢复干净，
        /// 避免"快速点进详情再退出后某张卡一直是缩小 + 变色"。
        /// </summary>
        private void ResetCellFeedback()
        {
            if (canvas == null) return;
            var proxies = canvas.GetComponentsInChildren<UIHandButtonProxy>(true);
            for (int i = 0; i < proxies.Length; i++)
                if (proxies[i] != null) proxies[i].ResetFeedback();
        }

        /// <summary>返回按钮：只返回上一层（主菜单），不是关掉全部。</summary>
        public void Close()
        {
            Hide();
            var menu = FindObjectOfType<UIManualMenu>(true);
            if (menu != null) menu.BackToMenu();
        }

        public void Hide()
        {
            visible = false;
            pendingPreviews.Clear();
            if (canvas != null) canvas.gameObject.SetActive(false);
            RestoreSceneNav();
        }

        /// <summary>打开图鉴时收起场景入口面板，避免挡住页签。</summary>
        private void HideSceneNav()
        {
            RestoreSceneNav();
            var nav = GameObject.Find("SceneNavigator");
            if (nav == null) return;
            nav.SetActive(false);
            hiddenOnShow.Add(nav);
        }

        private void RestoreSceneNav()
        {
            for (int i = 0; i < hiddenOnShow.Count; i++)
                if (hiddenOnShow[i] != null) hiddenOnShow[i].SetActive(true);
            hiddenOnShow.Clear();
        }

        // ── 数据 ────────────────────────────────────────────────

        private void ShowTab(Tab newTab)
        {
            tab = newTab;
            BuildEntries();
            SetupPool();
            if (scrollRect != null) scrollRect.verticalNormalizedPosition = 1f;
            UpdatePool();
            lastScrollY = content is RectTransform cr ? cr.anchoredPosition.y : 0f;
            SelectFirstUnlocked();
            UpdateTabTint();
            RefreshTabDots();
        }

        /// <summary>
        /// 页签红点：植物图鉴 = 有未查看的新植物；动物图鉴 = 有未查看的新动物。
        /// </summary>
        private void RefreshTabDots()
        {
            if (plantTab != null) RedDot.Set(plantTab.transform, ShopSession.HasNewCodexButton);
            if (animalTab != null) RedDot.Set(animalTab.transform, ShopSession.HasNewCodexAnimalButton);
        }

        private void BuildEntries()
        {
            entries.Clear();

            if (tab == Tab.Plants)
            {
                var table = ItemTable.Load();
                if (table != null)
                {
                    foreach (var def in table.Herbs)
                    {
                        entries.Add(new CodexEntry
                        {
                            id = def.id,
                            displayName = def.DisplayName,
                            quality = def.quality,
                            unlocked = ShopSession.IsHerbUnlocked(def.id),
                            model = def.models != null ? def.models.mature : null,
                            attributes = def.ground
                        });
                    }
                }
            }
            else
            {
                var catalog = animalCatalog != null ? animalCatalog : Resources.Load<ShopAnimalCatalog>("ShopAnimalCatalog");
                animalCatalog = catalog;
                if (catalog != null && catalog.entries != null)
                {
                    foreach (var entry in catalog.entries)
                    {
                        if (entry == null) continue;
                        entries.Add(new CodexEntry
                        {
                            id = entry.id,
                            displayName = entry.DisplayName,
                            quality = entry.quality,
                            unlocked = ShopSession.IsAnimalUnlocked(entry.id),
                            animal = entry,
                            attributes = entry.attributes
                        });
                    }
                }
            }

            // 解锁 > 未解锁；同状态再按品质 5>4>3>2>1；最后按名字。
            entries.Sort((a, b) =>
            {
                if (a.unlocked != b.unlocked) return a.unlocked ? -1 : 1;
                if (a.quality != b.quality) return b.quality.CompareTo(a.quality);
                return string.CompareOrdinal(a.displayName, b.displayName);
            });
        }

        /// <summary>
        /// 只创建屏幕能看到的几行格子（+2 行缓冲），滚动时复用这些格子动态换内容。
        /// 180 只动物不会一次性实例化模型 / 材质。
        /// </summary>
        private void SetupPool()
        {
            if (content == null) return;

            var contentRect = content as RectTransform;
            if (contentRect != null)
            {
                var grid = content.GetComponent<GridLayoutGroup>();
                if (grid != null) grid.enabled = false;

                // 关掉 ContentSizeFitter，否则它会按已停用的 Grid 算出高度 0，ScrollRect 就滚不动。
                var fitter = content.GetComponent<ContentSizeFitter>();
                if (fitter != null) fitter.enabled = false;

                contentRect.anchorMin = new Vector2(0f, 1f);
                contentRect.anchorMax = new Vector2(0f, 1f);
                contentRect.pivot = new Vector2(0f, 1f);
                contentRect.anchoredPosition = Vector2.zero;

                int rows = Mathf.Max(1, Mathf.CeilToInt(entries.Count / (float)Columns));
                contentRect.sizeDelta = new Vector2(
                    Columns * CellW + (Columns - 1) * Gap,
                    rows * CellH + (rows - 1) * Gap);
            }

            if (!built)
            {
                built = true;
                for (int i = 0; i < content.childCount; i++)
                    cells.Add(WrapCell(content.GetChild(i).gameObject));
            }

            if (cells.Count == 0) return;

            float viewH = viewport != null ? viewport.rect.height : 434f;
            int needed = Mathf.FloorToInt(viewH / RowH) * Columns;
            needed = Mathf.Clamp(needed, Columns * 2, Columns * 6);

            var template = cells[0].root.transform;
            while (cells.Count < needed)
            {
                var clone = Instantiate(template.gameObject, content);
                clone.name = "CodexCell_" + cells.Count;
                cells.Add(WrapCell(clone));
            }

            for (int i = 0; i < cells.Count; i++)
            {
                var cell = cells[i];
                cell.entryIndex = -1;
                cell.rendered = false;
                if (cell.preview != null) cell.preview.Hide();

                var rt = cell.root.transform as RectTransform;
                if (rt != null)
                {
                    rt.anchorMin = new Vector2(0f, 1f);
                    rt.anchorMax = new Vector2(0f, 1f);
                    rt.pivot = new Vector2(0f, 1f);
                    rt.sizeDelta = new Vector2(CellW, CellH);
                }
                // 悬停效果统一走 UIHandButtonProxy 的金色光点粒子（AddProxy 内部挂好）。
                HandUIButtonBridge.AddProxy(cell.button, false, 40f);
            }
        }

        private Cell WrapCell(GameObject root)
        {
            var cell = new Cell { root = root };
            cell.slot = root.GetComponent<UIBagSlotView>();
            var previewT = root.transform.Find("Panel_3d_effect");
            cell.preview = previewT != null ? previewT.GetComponent<UIBagItemPreview>() : null;
            if (cell.preview != null)
            {
                cell.preview.textureSize = cellTextureSize;
                // 图鉴一屏十几张卡片，每帧全都重渲染太贵：降低刷新频率。
                cell.preview.animInterval = 0.16f;
            }

            var lockT = root.transform.Find("Image_lock");
            cell.lockObj = lockT != null ? lockT.gameObject : null;
            cell.frame = cell.slot != null && cell.slot.frame != null
                ? cell.slot.frame
                : (root.transform.Find("Image_frame") as RectTransform)?.GetComponent<Image>();

            var button = root.GetComponent<Button>();
            if (button == null) button = root.AddComponent<Button>();
            cell.button = button;
            button.targetGraphic = cell.frame;
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(() => OnCellClicked(cell));
            return cell;
        }

        private void Update()
        {
            if (!visible || scrollRect == null) return;
            ProcessPendingPreviews();
            float y = content is RectTransform contentRect ? contentRect.anchoredPosition.y : 0f;
            if (Mathf.Abs(y - lastScrollY) < 0.5f) return;
            lastScrollY = y;
            UpdatePool();
        }

        /// <summary>
        /// 3D 预览逐帧生成：切页签时先只填卡片（名字/品质/锁/红点），
        /// 预览模型每帧最多渲染一个，避免一帧里实例化+渲染十几个动物模型造成卡顿。
        /// </summary>
        private void ProcessPendingPreviews()
        {
            if (pendingPreviews.Count == 0) return;

            int budget = 1;
            while (budget-- > 0 && pendingPreviews.Count > 0)
            {
                var cell = pendingPreviews[0];
                pendingPreviews.RemoveAt(0);
                if (cell == null || cell.root == null || !cell.root.activeSelf) continue;
                int index = cell.entryIndex;
                if (index < 0 || index >= entries.Count) continue;
                var entry = entries[index];
                if (cell.preview == null || entry.model == null) continue;

                if (entry.previewMaterial == null && entry.animal != null)
                    entry.previewMaterial = ShopAnimalMaterials.For(entry.animal);

                cell.preview.ShowPrefab(entry.model, entry.previewMaterial);
                if (cell.preview.image != null)
                    cell.preview.image.color = entry.unlocked ? Color.white : lockedTint;
                cell.rendered = true;
            }
        }
        private void UpdatePool()
        {
            if (cells.Count == 0) return;

            float scroll = content is RectTransform contentRect ? Mathf.Max(0f, contentRect.anchoredPosition.y) : 0f;
            int firstRow = Mathf.Max(0, Mathf.FloorToInt(scroll / RowH));
            int first = firstRow * Columns;
            // 只显示完整落在视口里的行；第 3 行（部分露出的）不激活，
            // 避免出现「右下角多出来一张卡片」。
            float viewH = viewport != null ? viewport.rect.height : 434f;
            int fullRows = Mathf.Max(1, Mathf.FloorToInt(viewH / RowH));

            for (int k = 0; k < cells.Count; k++)
            {
                var cell = cells[k];
                int index = first + k;
                int indexRow = index / Columns;
                bool inRows = indexRow >= firstRow && indexRow < firstRow + fullRows;
                if (index >= entries.Count || !inRows || cell.root == null)
                {
                    cell.entryIndex = -1;
                    cell.rendered = false;
                    pendingPreviews.Remove(cell);
                    if (cell.preview != null) cell.preview.Hide();
                    if (cell.root != null) cell.root.SetActive(false);
                    continue;
                }

                cell.root.SetActive(true);
                int col = index % Columns;
                int row = index / Columns;
                var rt = cell.root.transform as RectTransform;
                if (rt != null) rt.anchoredPosition = new Vector2(col * (CellW + Gap), -row * RowH);

                if (cell.entryIndex == index && cell.rendered) continue;

                var entry = entries[index];
                cell.entryIndex = index;

                if (cell.slot != null)
                    cell.slot.SetItem(entry.displayName, Mathf.Clamp(entry.quality, 1, 5), 1, null);
                if (cell.lockObj != null) cell.lockObj.SetActive(!entry.unlocked);

                // 新解锁的图鉴卡片红点：植物只在种植场景显示；动物只在商店场景显示。
                if (cell.slot != null)
                {
                    string scene = SceneManager.GetActiveScene().name;
                    bool newCard = tab == Tab.Plants
                        ? scene == ShopSceneFlow.FarmSceneName && ShopSession.IsCodexHerbNew(entry.id)
                        : scene == ShopSceneFlow.ShopSceneName && ShopSession.IsCodexAnimalNew(entry.id);
                    cell.slot.SetNewDot(newCard);
                }

                // 模型引用便宜，先拿；材质创建和 3D 渲染交给 ProcessPendingPreviews 逐帧做。
                if (entry.model == null && entry.animal != null) entry.model = entry.animal.prefab;

                if (cell.preview != null)
                {
                    cell.rendered = false;
                    cell.preview.Hide();
                    if (entry.model != null && !pendingPreviews.Contains(cell))
                        pendingPreviews.Add(cell);
                }
            }
        }
        private void OnCellClicked(Cell cell)
        {
            if (cell == null || cell.entryIndex < 0 || cell.entryIndex >= entries.Count) return;
            if (Time.unscaledTime < detailReadyAt) return; // 图鉴刚打开，先等一下再进详情
            var entry = entries[cell.entryIndex];
            if (!entry.unlocked) return; // 未解锁不可查看

            // 点开看过这张卡片后清掉红点（任何场景下看过都算，避免换个场景又出现红点）。
            if (tab == Tab.Plants)
            {
                if (ShopSession.IsCodexHerbNew(entry.id))
                {
                    ShopSession.ClearCodexHerbNew(entry.id);
                    if (cell.slot != null) cell.slot.SetNewDot(false);
                }
            }
            else if (ShopSession.IsCodexAnimalNew(entry.id))
            {
                ShopSession.ClearCodexAnimalNew(entry.id);
                if (cell.slot != null) cell.slot.SetNewDot(false);
            }
            RefreshTabDots();

            if (entry.model == null && entry.animal != null) entry.model = entry.animal.prefab;
            if (entry.previewMaterial == null && entry.animal != null) entry.previewMaterial = ShopAnimalMaterials.For(entry.animal);

            selected = cell.entryIndex;
            ShowDetail(entry);

            // 打开图鉴详情界面（展示台 + 模型 + 名字 + 六维雷达）。
            var detailView = UIHandbookDetailView.Instance;
            if (detailView != null) detailView.Show(entry.displayName, entry.quality, entry.model, entry.attributes, tab == Tab.Animals, entry.previewMaterial);
        }

        private void SelectFirstUnlocked()
        {
            for (int i = 0; i < entries.Count; i++)
            {
                if (!entries[i].unlocked) continue;
                selected = i;
                ShowDetail(entries[i]);
                return;
            }

            selected = -1;
            if (detailSlot != null) detailSlot.gameObject.SetActive(false);
            if (detailLock != null) detailLock.SetActive(true);
            if (detailName != null) { detailName.text = string.Empty; detailName.gameObject.SetActive(true); }
        }

        private void ShowDetail(CodexEntry entry)
        {
            if (detailSlot != null)
            {
                detailSlot.gameObject.SetActive(true);
                detailSlot.SetItem(entry.displayName, Mathf.Clamp(entry.quality, 1, 5), 1, null);
            }
            if (detailPreview != null)
            {
                detailPreview.ShowPrefab(entry.model, entry.previewMaterial);
                if (detailPreview.image != null) detailPreview.image.color = Color.white;
            }
            if (detailLock != null) detailLock.SetActive(false);
            if (detailName != null)
            {
                detailName.text = entry.displayName + "  ·  品质" + entry.quality;
                detailName.gameObject.SetActive(true);
            }
        }

        // ── 布局 / 外观 ─────────────────────────────────────────

        private void UpdateTabTint()
        {
            if (plantTab != null) plantTab.image.color = tab == Tab.Plants ? Color.white : new Color(0.7f, 0.7f, 0.7f, 1f);
            if (animalTab != null) animalTab.image.color = tab == Tab.Animals ? Color.white : new Color(0.7f, 0.7f, 0.7f, 1f);
        }

        private void BuildDetailName()
        {
            if (detailSlot == null || canvas == null) return;
            var font = FindFont();
            if (font == null) return;

            var go = new GameObject("DetailName", typeof(RectTransform), typeof(CanvasRenderer));
            go.transform.SetParent(canvas.transform, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(428f, -178f);
            rt.sizeDelta = new Vector2(260f, 56f);

            detailName = go.AddComponent<TextMeshProUGUI>();
            detailName.font = font;
            detailName.fontSize = 24f;
            detailName.alignment = TextAlignmentOptions.Center;
            detailName.color = Color.white;
            detailName.text = string.Empty;
        }

        private TMP_FontAsset FindFont()
        {
            if (canvas == null) return TMP_Settings.defaultFontAsset;
            foreach (var tmp in canvas.GetComponentsInChildren<TMP_Text>(true))
                if (tmp != null && tmp.font != null) return tmp.font;
            return TMP_Settings.defaultFontAsset;
        }

        private void Place()
        {
            if (canvas == null) return;
            HandPanelPlacement.Place(canvas.transform, worldScale, handScale, distance, offset);
        }
    }
}
