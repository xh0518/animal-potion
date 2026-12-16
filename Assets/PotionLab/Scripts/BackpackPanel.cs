using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace PotionLab
{
    /// <summary>
    /// 背包面板（设计图：左侧 4+4+2 共 10 格，右侧药草/战利品/道具三个分类标签）。
    /// 纯 3D 世界空间面板：底板用立方体，格子和标签是 XRSimpleInteractable，
    /// 因此电脑端鼠标指针与真机右手射线都能直接点击，无需 EventSystem。
    /// 呼出时出现在身前并面向玩家；点已占用格把物品取出（自动抓到手中），点标签切分类。
    /// </summary>
    public class BackpackPanel : MonoBehaviour
    {
        [Header("引用")]
        public LeftHandBackpackGesture gesture;
        public Backpack backpack;
        public PCPointerInteractor pcPointer;

        [Tooltip("可选：点击格子时的接管口（实现 IBackpackSlotSink）。售卖场景用它把「选中药水」改成自动摆到桌面。")]
        public MonoBehaviour slotSink;

        [Header("布局（米）")]
        public int columns = 4;
        public int rows = 3;
        public int slotCount = 10;
        public float slotSize = 0.11f;
        public float spacing = 0.135f;
        public float tabWidth = 0.17f;
        public float tabHeight = 0.09f;

        [Header("外观")]
        public Color panelColor = new Color(0.42f, 0.60f, 0.78f);
        public Color slotColor = new Color(0.66f, 0.12f, 0.86f);
        public Color slotEmptyColor = new Color(0.62f, 0.62f, 0.68f, 0.35f);
        public Color tabActiveColor = new Color(0.96f, 0.82f, 0.27f);
        public Color tabIdleColor = new Color(0.30f, 0.52f, 0.92f);

        [Header("呼出位置（相对相机）")]
        public Vector3 spawnOffset = new Vector3(-0.12f, -0.05f, 1.18f);

        [Header("跟手")]
        [Tooltip("左手驱动（由 HandInteractionBootstrap 自动接线）。手被追踪时面板跟随左手。")]
        public HandPokeDriver leftHand;
        [Tooltip("面板相对左手掌心的世界偏移（上抬高度 / 朝远离玩家方向前移）。")]
        public Vector3 handOffset = new Vector3(0f, 0.12f, 0.10f);
        [Tooltip("跟手平滑速度，越大越跟手。")]
        public float followSharpness = 14f;
        [Tooltip("跟手时的整体缩放（手边距离近，缩小一点才不挡视野）。")]
        public Vector3 handHeldScale = new Vector3(0.55f, 0.55f, 0.55f);

        private static readonly BackpackCategory[] TabOrder =
        {
            BackpackCategory.Herb, BackpackCategory.Loot, BackpackCategory.Prop
        };
        private static readonly string[] TabNames = { "药草", "战利品", "道具" };

        private Transform panelRoot;
        private Transform slotsRoot;
        private Transform tabsRoot;
        private Canvas textCanvas;
        private TextMeshProUGUI hintLabel;

        // 所有文字共用一个 world-space Canvas：像素密度 1000px/米，
        // 0.03m 字高 = 30px，与雷达图标签同一套经过验证的换算。
        private const float PxPerMeter = 1000f;
        // 本引擎 world-space Canvas 须 -Z 面朝相机文字才不镜像，故内容统一放在 -Z（相机侧）。
        private const float TextZ = -0.030f;

        private readonly List<BackpackSlot> slots = new List<BackpackSlot>();
        private readonly List<TabButton> tabs = new List<TabButton>();
        private readonly List<IStorable> categoryItems = new List<IStorable>();
        private BackpackCategory activeCategory = BackpackCategory.Herb;
        private bool built;
        private bool isOpen;

        private Material unlitMat;
        private TMP_FontAsset font;

        private sealed class BackpackSlot
        {
            public XRSimpleInteractable interactable;
            public Renderer frame;
            public Transform iconAnchor;
            public TextMeshProUGUI nameLabel;
            public IStorable bound;
        }

        private sealed class TabButton
        {
            public XRSimpleInteractable interactable;
            public Renderer frame;
            public TextMeshProUGUI label;
            public BackpackCategory category;
        }

        private void Awake()
        {
            if (backpack == null) backpack = PotionLabManager.Instance != null
                ? PotionLabManager.Instance.Backpack : FindObjectOfType<Backpack>();
            if (gesture == null) gesture = FindObjectOfType<LeftHandBackpackGesture>();
            BuildPanel();
            SetOpen(false);
        }

        private void OnEnable()
        {
            if (gesture != null) gesture.OnToggle += SetOpen;
            if (backpack != null) backpack.OnChanged += Refresh;
        }

        private void OnDisable()
        {
            if (gesture != null) gesture.OnToggle -= SetOpen;
            if (backpack != null) backpack.OnChanged -= Refresh;
        }

        // ── 搭建 ────────────────────────────────────────────────

        private void BuildPanel()
        {
            if (built) return;
            built = true;

            unlitMat = CreateUnlitMaterial();
            font = TMP_Settings.defaultFontAsset;

            panelRoot = new GameObject("BackpackPanel").transform;
            panelRoot.SetParent(transform, false);
            panelRoot.gameObject.SetActive(false);

            float gridW = (columns - 1) * spacing + slotSize + 0.10f;
            float gridH = (rows - 1) * spacing + slotSize + 0.12f;
            float panelW = gridW + tabWidth + 0.16f;
            float panelH = gridH + 0.08f;

            MakeBackplate(panelRoot, panelW, panelH, panelColor, Vector3.zero);

            // 内容统一放在面板朝相机一侧（-Z），避免被不透明底板遮挡或与底板共面 z-fighting。
            const float contentZ = -0.018f;
            slotsRoot = new GameObject("Slots").transform;
            slotsRoot.SetParent(panelRoot, false);
            slotsRoot.localPosition = new Vector3(0f, 0f, contentZ);
            tabsRoot = new GameObject("Tabs").transform;
            tabsRoot.SetParent(panelRoot, false);
            tabsRoot.localPosition = new Vector3(0f, 0f, contentZ - 0.004f);

            BuildTextCanvas(panelRoot, panelW, panelH);

            // -Z 面朝相机时局部 +X 即屏幕右侧：标签放局部 +X，格子整体偏 -X（与设计图一致）。
            float slotsCenterX = -tabWidth * 0.5f;
            float topY = (rows - 1) * 0.5f * spacing;
            for (int i = 0; i < slotCount; i++)
            {
                int r = i / columns;
                int c = i % columns;
                var pos = new Vector3(
                    slotsCenterX + (c - (columns - 1) * 0.5f) * spacing,
                    topY - r * spacing, 0f);
                slots.Add(MakeSlot(slotsRoot, i, pos));
            }

            // 分类标签竖排在屏幕右侧（局部 +X）。
            float tabX = gridW * 0.5f + 0.05f;
            for (int t = 0; t < TabOrder.Length; t++)
            {
                var pos = new Vector3(tabX, (1 - t) * 0.14f - 0.02f, 0f);
                tabs.Add(MakeTab(tabsRoot, TabOrder[t], TabNames[t], pos));
            }

            // 底部提示。
            hintLabel = MakePanelText(panelRoot, "Hint", "左手抬手握拳呼出 · 松手收起 · 点格子取出",
                22f, new Vector3(slotsCenterX, -panelH * 0.5f + 0.035f, TextZ - 0.004f),
                0.46f, 0.03f);
        }

        /// <summary>背包面板当前是否展开（供 HUD / 自测判断）。</summary>
        public bool IsPanelOpen => isOpen;

        /// <summary>创建承载全部文字的 world-space Canvas，像素密度 PxPerMeter。</summary>
        private void BuildTextCanvas(Transform parent, float panelW, float panelH)
        {
            var go = new GameObject("TextCanvas",
                typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(parent, false);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = Camera.main;
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(panelW * PxPerMeter, panelH * PxPerMeter);
            rt.pivot = new Vector2(0.5f, 0.5f);
            go.transform.localScale = Vector3.one / PxPerMeter;
            go.transform.localPosition = Vector3.zero;
            textCanvas = canvas;
        }

        /// <summary>
        /// 在面板坐标（米）下创建文字。坐标原点为面板中心，x/y 与 slot/tab 一致，
        /// z 为面板前方的内容深度。
        /// </summary>
        private TextMeshProUGUI MakePanelText(Transform parent, string name, string text,
            float fontSizePx, Vector3 panelPosMeters, float widthMeters, float heightMeters)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var trt = go.GetComponent<RectTransform>();
            trt.anchorMin = new Vector2(0.5f, 0.5f);
            trt.anchorMax = new Vector2(0.5f, 0.5f);
            trt.pivot = new Vector2(0.5f, 0.5f);
            trt.sizeDelta = new Vector2(widthMeters * PxPerMeter, heightMeters * PxPerMeter);
            // Canvas 自身缩放 1/1000，所以局部坐标按像素给，世界位置仍是米。
            trt.anchoredPosition3D = new Vector3(
                panelPosMeters.x * PxPerMeter,
                panelPosMeters.y * PxPerMeter,
                panelPosMeters.z * PxPerMeter);
            var tmp = go.GetComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.text = text;
            tmp.fontSize = fontSizePx;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.enableWordWrapping = false;
            tmp.color = new Color(0.16f, 0.14f, 0.16f, 1f);
            tmp.raycastTarget = false;
            return tmp;
        }

        private void MakeBackplate(Transform parent, float w, float h, Color color, Vector3 localPos)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Backplate";
            DestroyCollider(go);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = new Vector3(w, h, 0.02f);
            var r = go.GetComponent<Renderer>();
            ApplyColor(r, color);
        }

        private BackpackSlot MakeSlot(Transform parent, int index, Vector3 localPos)
        {
            var root = new GameObject("Slot" + index).transform;
            root.SetParent(parent, false);
            root.localPosition = localPos;

            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = "Frame";
            cube.transform.SetParent(root, false);
            cube.transform.localScale = new Vector3(slotSize, slotSize, 0.012f);
            var frame = cube.GetComponent<Renderer>();
            ApplyColor(frame, slotEmptyColor);

            var interactable = cube.AddComponent<XRSimpleInteractable>();
            interactable.selectEntered.AddListener(args => OnSlotClicked(index, args));

            // 物品缩略图挂点：位于格子上半部，朝相机一侧 3cm。图标按格子大小自动缩放。
            var anchor = new GameObject("IconAnchor").transform;
            anchor.SetParent(root, false);
            anchor.localPosition = new Vector3(0f, 0.014f, -0.030f);

            // 文字直接挂 Canvas（面板坐标），避免叠加 Slot 根的偏移。
            var label = MakePanelText(textCanvas.transform, "Name", "道具名字", 17f,
                new Vector3(localPos.x, localPos.y - slotSize * 0.5f - 0.017f, TextZ),
                slotSize + 0.035f, 0.024f);

            return new BackpackSlot
            {
                interactable = interactable,
                frame = frame,
                iconAnchor = anchor,
                nameLabel = label
            };
        }

        private TabButton MakeTab(Transform parent, BackpackCategory category, string text, Vector3 localPos)
        {
            // 标签根不缩放：文字作为根的子物体，避免继承方块 0.012 的 z 缩放被压扁。
            var root = new GameObject("Tab_" + category).transform;
            root.SetParent(parent, false);
            root.localPosition = localPos;

            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = "Frame";
            cube.transform.SetParent(root, false);
            cube.transform.localScale = new Vector3(tabWidth, tabHeight, 0.012f);
            var frame = cube.GetComponent<Renderer>();
            ApplyColor(frame, tabIdleColor);

            var interactable = cube.AddComponent<XRSimpleInteractable>();
            interactable.selectEntered.AddListener(_ => SelectCategory(category));

            var label = MakePanelText(textCanvas.transform, "Label", text, 28f,
                new Vector3(localPos.x, localPos.y, TextZ), tabWidth, tabHeight);
            label.color = Color.white;

            return new TabButton
            {
                interactable = interactable,
                frame = frame,
                label = label,
                category = category
            };
        }

        private Material ColoredMaterial(Color color)
        {
            if (unlitMat == null) return null;

            var m = new Material(unlitMat);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            m.color = color;
            return m;
        }

        /// <summary>
        /// 取一个可用的无光照材质。APK 里 URP/Unlit 可能被剥离，Shader.Find 返回 null 时
        /// 直接 new Material(null) 会抛异常并把整个 BuildPanel 打断（面板永远不出现），
        /// 所以这里逐级回退，保证面板一定能搭出来。
        /// </summary>
        private static Material CreateUnlitMaterial()
        {
            string[] candidates =
            {
                "Universal Render Pipeline/Unlit",
                "Universal Render Pipeline/Lit",
                "Unlit/Color",
                "Sprites/Default",
                "Mobile/Diffuse"
            };

            foreach (var name in candidates)
            {
                var shader = Shader.Find(name);
                if (shader == null) continue;
                try { return new Material(shader); }
                catch { }
            }

            Debug.LogError("[BackpackPanel] 找不到可用的 Shader，面板将使用默认材质（颜色可能不对）。");
            return null;
        }

        private void ApplyColor(Renderer renderer, Color color)
        {
            if (renderer == null) return;
            var mat = ColoredMaterial(color);
            if (mat != null) renderer.material = mat;
        }

        private static void DestroyCollider(GameObject go)
        {
            var c = go.GetComponent<Collider>();
            if (c != null) Destroy(c);
        }

        // ── 开合 ────────────────────────────────────────────────

        public void SetOpen(bool open)
        {
            if (isOpen == open && panelRoot != null && panelRoot.gameObject.activeSelf == open)
                return;
            isOpen = open;

            if (panelRoot == null) return;
            panelRoot.gameObject.SetActive(open);
            if (open)
            {
                if (HandAvailable) SnapToHand();
                else PlaceInFrontOfPlayer();
                Refresh();
            }
            else
            {
                ClearIcons();
            }
        }

        private void PlaceInFrontOfPlayer()
        {
            var cam = Camera.main != null ? Camera.main.transform : null;
            if (cam == null) { panelRoot.localPosition = new Vector3(0f, 1.2f, 1f); return; }

            panelRoot.localScale = Vector3.one;
            // 略偏玩家左侧，给右手留出操作空间。
            panelRoot.position = cam.position
                + cam.right * spawnOffset.x
                + cam.up * spawnOffset.y
                + cam.forward * spawnOffset.z;
            FaceCamera();
        }

        private void Update()
        {
            if (!isOpen || panelRoot == null) return;

            // 有左手时面板跟手；手丢失则停在最后位置，不会突然跳回眼前。
            if (HandAvailable)
            {
                Vector3 target = HandTargetPosition();
                float t = 1f - Mathf.Exp(-followSharpness * Time.deltaTime);
                panelRoot.position = Vector3.Lerp(panelRoot.position, target, t);
                panelRoot.localScale = Vector3.Lerp(panelRoot.localScale, handHeldScale, t);
            }

            FaceCamera();
        }

        private bool HandAvailable =>
            leftHand != null && leftHand.Tracked && leftHand.palm != null;

        /// <summary>面板挂在左手前方（远离玩家一侧）、略高于掌心，像举着一块板。</summary>
        private Vector3 HandTargetPosition()
        {
            Vector3 anchor = leftHand.palm.position;
            var cam = Camera.main != null ? Camera.main.transform : null;

            Vector3 awayFromPlayer = cam != null ? (anchor - cam.position).normalized : Vector3.forward;
            Vector3 pos = anchor + Vector3.up * handOffset.y + awayFromPlayer * handOffset.z;

            // 离脸太近会糊住整个视野，强制推到 0.35m 以外。
            if (cam != null)
            {
                Vector3 toPanel = pos - cam.position;
                const float minDistance = 0.35f;
                if (toPanel.magnitude < minDistance)
                    pos = cam.position + toPanel.normalized * minDistance;
            }

            return pos;
        }

        private void SnapToHand()
        {
            if (panelRoot == null) return;
            panelRoot.position = HandTargetPosition();
            panelRoot.localScale = handHeldScale;
            FaceCamera();
        }

                /// <summary>让面板文字所在面朝向相机（与雷达图同一套经过验证的 billboard 朝向）。</summary>
        private void FaceCamera()
        {
            var cam = Camera.main;
            if (cam == null) return;
            panelRoot.rotation = Quaternion.LookRotation(panelRoot.position - cam.transform.position, Vector3.up);
        }

        // ── 内容刷新 ────────────────────────────────────────────

        public void SelectCategory(BackpackCategory category)
        {
            activeCategory = category;
            Refresh();
        }

        public void Refresh()
        {
            if (!isOpen || backpack == null) return;
            backpack.GetItems(activeCategory, categoryItems);

            for (int i = 0; i < slots.Count; i++)
            {
                var slot = slots[i];
                bool occupied = i < categoryItems.Count;
                slot.bound = occupied ? categoryItems[i] : null;
                slot.frame.material.color = occupied ? slotColor : slotEmptyColor;
                slot.nameLabel.text = occupied ? slot.bound.DisplayName : string.Empty;
                slot.interactable.enabled = occupied;
                BuildIcon(slot);
            }

            foreach (var tab in tabs)
            {
                bool active = tab.category == activeCategory;
                tab.frame.material.color = active ? tabActiveColor : tabIdleColor;
                tab.label.color = active ? Color.black : Color.white;
            }

            if (hintLabel != null)
                hintLabel.text = $"{TabNames[(int)activeCategory]}  {categoryItems.Count}/{slotCount} · 点格子取出";
        }

        private void ClearIcons()
        {
            foreach (var slot in slots)
            {
                slot.bound = null;
                for (int c = slot.iconAnchor.childCount - 1; c >= 0; c--)
                    DestroyImmediate(slot.iconAnchor.GetChild(c).gameObject);
            }
        }

        /// <summary>
        /// 在格内生成物品缩略图：不克隆带业务组件的物品根（其 [RequireComponent] 会让
        /// 被删的物理/交互组件被引擎自动补回），而是新建空容器、只克隆纯可视子物体，
        /// 再按格内可用空间等比缩放。
        /// </summary>
        private void BuildIcon(BackpackSlot slot)
        {
            for (int c = slot.iconAnchor.childCount - 1; c >= 0; c--)
                DestroyImmediate(slot.iconAnchor.GetChild(c).gameObject);
            if (slot.bound == null) return;

            var mb = slot.bound as MonoBehaviour;
            if (mb == null) return;
            bool ball = (slot.bound as IngredientItem) != null && ((IngredientItem)slot.bound).IsBall;

            var icon = new GameObject("Icon");
            icon.transform.SetParent(slot.iconAnchor, false);

            // 只克隆纯可视根（HerbVisual / BallVisual），不触碰业务根及其组件。
            Transform herb = mb.transform.Find("HerbVisual");
            Transform ballT = mb.transform.Find("BallVisual");
            Transform source = ball ? ballT : herb;
            if (source == null) source = ball ? herb : ballT;
            if (source == null)
            {
                // 药水等其它物品：取第一个「纯视觉」渲染子树——其自身到物品根之间不含
                // 物理/交互/业务组件，避免克隆到带 [RequireComponent] 依赖而无法清理的根。
                Renderer fallback = null;
                foreach (var r in mb.GetComponentsInChildren<Renderer>(true))
                {
                    if (r == null || !r.gameObject.activeInHierarchy) continue;
                    if (r.GetComponentInParent<RadarChart>() != null) continue;
                    bool clean = r.GetComponent<Rigidbody>() == null
                              && r.GetComponent<XRBaseInteractable>() == null
                              && r.GetComponent<Collider>() == null;
                    if (clean) { source = r.transform; break; }
                    if (fallback == null) fallback = r;
                }
                if (source == null && fallback != null) source = fallback.transform;
            }
            if (source != null)
            {
                var vis = Instantiate(source.gameObject, icon.transform, false);
                vis.name = source.name;
                vis.SetActive(true);
                // 防御性清理：可视层理论上无物理/交互组件。若因依赖无法立即删除则保留
                // （纯图标不参与射线/更新，无副作用），不能让清理异常中断图标构建。
                foreach (var c in vis.GetComponentsInChildren<Collider>(true).ToList())
                    if (!TryDestroy(c)) c.enabled = false;
                foreach (var r in vis.GetComponentsInChildren<Rigidbody>(true).ToList())
                    if (!TryDestroy(r)) { r.isKinematic = true; r.useGravity = false; }
                // 药水入背包时会把原渲染器 enabled=false，克隆体需重新启用，否则图标不可见。
                foreach (var r in vis.GetComponentsInChildren<Renderer>(true)) r.enabled = true;
            }

            icon.transform.localPosition = Vector3.zero;
            icon.transform.localRotation = Quaternion.identity;
            icon.transform.localScale = Vector3.one;

            // 按渲染包围盒等比缩放进格内（约为格子的 78%）。
            var renderers = icon.GetComponentsInChildren<Renderer>(true);
            Bounds bounds;
            if (renderers.Length > 0)
            {
                bounds = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++)
                    if (renderers[i].gameObject.activeInHierarchy) bounds.Encapsulate(renderers[i].bounds);
            }
            else
            {
                bounds = new Bounds(icon.transform.position, Vector3.one * 0.1f);
            }

            float maxDim = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z, 0.001f);
            float targetSize = slotSize * 0.78f;
            float scale = targetSize / maxDim;

            // 把模型中心对齐到挂点，再应用等比缩放。
            var visCenter = icon.transform.InverseTransformPoint(bounds.center);
            var child = icon.transform.childCount > 0 ? icon.transform.GetChild(0) : null;
            if (child != null) child.localPosition -= visCenter;
            icon.transform.localScale = Vector3.one * scale;
            icon.SetActive(true);
        }

        /// <summary>尝试立即删除组件；被 [RequireComponent] 依赖而无法删除时返回 false。</summary>
        private static bool TryDestroy(Object o)
        {
            if (o == null) return true;
            try { DestroyImmediate(o); return true; }
            catch { return false; }
        }

        // ── 取出 ────────────────────────────────────────────────

        private void OnSlotClicked(int index, SelectEnterEventArgs args)
        {
            if (backpack == null || index >= categoryItems.Count) return;
            var item = categoryItems[index];
            if (item == null) return;

            // 徒手模式：由格子把「点击用的那只手」传下去，取出后直接吸附到手上。
            var handSink = slotSink as IBackpackSlotSinkHandTake;
            if (handSink != null &&
                handSink.TryHandleSlotClick(backpack, item, args.interactorObject, args))
            {
                Refresh();
                return;
            }

            var sink = slotSink as IBackpackSlotSink;
            if (sink != null && sink.TryHandleSlotClick(backpack, item))
            {
                Refresh();
                return;
            }

            if (!backpack.TryTake(item)) return;
            if (!BackpackHandTake.TryTake(item, args.interactorObject, args)) PutIntoHand(item);
        }

        /// <summary>取出后延迟一帧抓取：等格子自身的 select 事件在本帧派发完毕，避免抢占交互器。</summary>
        private System.Collections.IEnumerator GrabNextFrame(IStorable item)
        {
            yield return null;
            var mb = item as MonoBehaviour;
            var pcMode = pcPointer != null ? pcPointer.GetComponent<PCControlMode>() : null;
            if (pcMode == null) pcMode = FindObjectOfType<PCControlMode>();
            if (pcMode != null && pcMode.IsPCMode && mb != null)
            {
                var interactable = mb.GetComponent<IXRSelectInteractable>();
                if (interactable != null) pcMode.ExternalGrab(interactable);
            }
        }

        /// <summary>
        /// 取出后放到玩家身前并立即抓住：电脑端让鼠标指针发起抓取，真机则物品落在右手前方，
        /// 玩家用射线/手直接抓。OnLeaveBackpack 已恢复其物理与可交互状态。
        /// </summary>
        private void PutIntoHand(IStorable item)
        {
            var mb = item as MonoBehaviour;
            if (mb == null) return;

            var cam = Camera.main != null ? Camera.main.transform : null;
            Vector3 pos;
            if (cam != null)
                pos = cam.position + cam.forward * 0.55f + cam.right * 0.15f + cam.up * -0.05f;
            else
                pos = panelRoot.position + panelRoot.forward * 0.3f;

            mb.transform.SetPositionAndRotation(pos, Quaternion.identity);

            var ingredient = item as IngredientItem;
            if (ingredient != null)
            {
                // 真机（徒手/手柄）不走鼠标抓取状态机：物品放在身前，玩家用射线捏合去抓。
                // 状态标成 OnTable，否则会一直卡在 InBackpack（掉出桌面就永久丢失）。
                ingredient.State = IngredientState.OnTable;
                if (ingredient.Body != null)
                {
                    ingredient.Body.velocity = Vector3.zero;
                    ingredient.Body.angularVelocity = Vector3.zero;
                }
            }

            // 只有电脑模式才走"延迟一帧抓到鼠标指针"的路径。
            var pcMode = FindObjectOfType<PCControlMode>();
            if (pcMode != null && pcMode.IsPCMode)
                StartCoroutine(GrabNextFrame(item));
        }
    }
}
