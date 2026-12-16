using System.Collections.Generic;
using PotionLab;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace FarmScene
{
    public enum PlotState
    {
        Locked = 0,
        Empty = 1,
        Growing = 2,
        Mature = 3
    }

    /// <summary>
    /// 单个种植地块（20 株草药）。
    ///
    /// 状态：Locked → Empty → Growing → Mature。
    /// 每块地种下的草药从 <see cref="HerbCatalog"/> 里抽（按品质权重），决定：
    ///  - 嫩芽 / 成熟两个状态的模型；
    ///  - 六维属性（收割时可读）；
    ///  - 成熟需求：阳光 / 水分 + 成长时间（品质越高时间越长）。
    ///
    /// 成熟需求可扩展：<see cref="extraRequirements"/> 里预留了「id / 标签 / 阈值 / 当前值」，
    /// 以后加温度、月光等需求时，由对应系统写入 value，并在 <see cref="RequirementsMet"/> 里自然参与判定。
    /// </summary>
    [RequireComponent(typeof(XRSimpleInteractable))]
    public class FarmPlot : MonoBehaviour
    {
        [Header("可视化子物体")]
        public GameObject soilVisual;
        public GameObject plantVisual;
        public GameObject lockVisual;
        public GameObject highlightVisual;

        [Tooltip("植物模型的底部要放到的地块本地高度（0 = 地块根）。场景里 FieldBed 的土面在 0.317，植物不再陷在土里。")]
        public float plantSurfaceY = 0.317f;
        public FarmPlotStatus status;

        [Header("数值")]
        [Range(0f, 1f)] public float sun;
        [Range(0f, 1f)] public float water;

        [Tooltip("成熟后收割的作物名（种下后会被草药名覆盖）。")]
        public string cropId = "草药";

        [Header("草药（运行时按 HerbCatalog 装配）")]
        [Tooltip("指定草药 id；留空则按品质权重随机。")]
        public string forcedHerbId = "";
        [Tooltip("成长种子：同一 seed 抽到同一株（测试 / 复现用）；<0 表示随机。")]
        public int herbSeed = -1;

        [Header("成熟需求（扩展位）")]
        [Tooltip("新增需求：id / label / threshold / value / enabled。未来的系统只需写 value。")]
        public List<HerbCatalog.GrowthRequirement> extraRequirements = new List<HerbCatalog.GrowthRequirement>();

        [Tooltip("调试 / 自测用：>0 时覆盖成熟所需时间（秒）。")]
        public float debugGrowSecondsOverride = -1f;

        public PlotState State { get; private set; } = PlotState.Locked;

        // ── 草药 ────────────────────────────────────────────────
        public HerbCatalog.Entry Herb { get; private set; }
        public string HerbId => Herb != null ? Herb.id : null;
        public string HerbName => Herb != null ? Herb.nameZh : "草药";
        public string HerbTier => Herb != null ? Herb.tier : "";
        [Tooltip("品质 1–5（来自道具表格；草药目前为 1–4）。")]
        public int HerbQuality => Herb != null && Herb.quality > 0 ? Herb.quality : 1;
        public PotionAttributes HerbInitial => Herb != null ? Herb.initial : null;
        public PotionAttributes HerbGround => Herb != null ? Herb.ground : null;

        public float GrowSeconds => debugGrowSecondsOverride > 0f
            ? debugGrowSecondsOverride
            : (Herb != null ? Mathf.Max(0.01f, Herb.growSeconds) : 12f);
        public float SunNeed => Herb != null ? Mathf.Max(0.001f, Herb.sunNeed) : 1f;
        public float WaterNeed => Herb != null ? Mathf.Max(0.001f, Herb.waterNeed) : 1f;
        public float GrowTimer { get; private set; }

        /// <summary>成长时间进度（0–1）。</summary>
        public float TimeProgress => Mathf.Clamp01(GrowTimer / GrowSeconds);
        public float SunProgress => Mathf.Clamp01(sun / SunNeed);
        public float WaterProgress => Mathf.Clamp01(water / WaterNeed);

        /// <summary>总生长度 = 阳光 / 水分 / 时间 三者取最小（HUD 里显示这个）。</summary>
        public float Growth => Mathf.Min(SunProgress, Mathf.Min(WaterProgress, TimeProgress));

        public bool IsMature => State == PlotState.Mature;
        public bool CanPlant => State == PlotState.Empty;
        public bool SunMet => SunProgress >= 0.999f;
        public bool WaterMet => WaterProgress >= 0.999f;
        public bool TimeMet => TimeProgress >= 0.999f;

        /// <summary>栽培中的可视化（嫩芽或成熟模型）。</summary>
        public GameObject ActiveVisual { get; private set; }

        /// <summary>植物在世界空间的参考位置（收割判定 / 手部跟随）。</summary>
        public Vector3 PlantWorldPosition
        {
            get
            {
                var visual = ActiveVisual != null ? ActiveVisual : plantVisual;
                if (visual == null) return transform.position + Vector3.up * 0.18f;
                var renderers = visual.GetComponentsInChildren<Renderer>();
                if (renderers.Length == 0) return visual.transform.position + Vector3.up * 0.1f;
                var bounds = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
                return bounds.center;
            }
        }

        private XRSimpleInteractable interactable;
        private FarmManager manager;
        private Transform camTransform;
        private GameObject herbVisual;
        private GrabHighlight plantHighlight;
        private float targetScale = 1f;
        private float currentScale = 1f;

        private bool pulling;
        private Vector3 pullLocalOrigin;
        private Vector3 pullOffset;

        /// <summary>种下一株（<see cref="Plant"/> 成功后触发）。种子库存桥用这个事件扣种子。</summary>
        public static event System.Action<FarmPlot> Planted;

        /// <summary>收割完成（<see cref="CompleteHarvest"/>）触发，此时 <see cref="HerbName"/> 仍是刚收的那株。</summary>
        public static event System.Action<FarmPlot> Harvested;

        private void Awake()
        {
            interactable = GetComponent<XRSimpleInteractable>();
            interactable.selectEntered.AddListener(OnGrabStart);
            interactable.selectExited.AddListener(OnGrabRelease);
            interactable.hoverEntered.AddListener(OnHoverEnter);
            interactable.hoverExited.AddListener(OnHoverExit);

            // 地块的选中光点原本在地块根节点（远处看埋在土里），抬到土面上。
            var highlight = GetComponent<GrabHighlight>();
            if (highlight != null)
                highlight.sparkleOffset = new Vector3(0f, plantSurfaceY + 0.01f, 0f);
        }

        private void OnDestroy()
        {
            if (interactable != null)
            {
                interactable.selectEntered.RemoveListener(OnGrabStart);
                interactable.selectExited.RemoveListener(OnGrabRelease);
                interactable.hoverEntered.RemoveListener(OnHoverEnter);
                interactable.hoverExited.RemoveListener(OnHoverExit);
            }
        }

        public void SetState(PlotState state) => SetState(state, false);

        public void SetState(PlotState state, bool instant)
        {
            State = state;
            if (state == PlotState.Empty || state == PlotState.Locked)
            {
                sun = 0f;
                water = 0f;
                GrowTimer = 0f;
                ClearHerbVisuals();
            }
            ApplyVisuals();
            if (instant) ApplyGrowthScaleImmediate();
        }

        // ── 播种 ────────────────────────────────────────────────

        /// <summary>空置地块种下种子：抽一株草药并显示嫩芽模型。</summary>
        public bool Plant()
        {
            if (!CanPlant) return false;

            AssignHerb();
            State = PlotState.Growing;
            sun = 0f;
            water = 0f;
            GrowTimer = 0f;
            currentScale = 0.55f;
            targetScale = 0.55f;
            ApplyVisuals();
            RefreshStatus();
            FarmManager.Instance?.Hint($"种下「{HerbName}」（品质{HerbQuality}）：需要阳光 {(int)(SunNeed * 100)}%、" +
                                       $"水分 {(int)(WaterNeed * 100)}%，成长 {GrowSeconds:0} 秒。");
            Planted?.Invoke(this);
            return true;
        }

        /// <summary>从存档恢复成长进度（调用前需先 Plant）。</summary>
        public void RestoreProgress(float sunValue, float waterValue, float growTimerValue)
        {
            if (State != PlotState.Growing && State != PlotState.Mature) return;

            sun = Mathf.Clamp01(sunValue);
            water = Mathf.Clamp01(waterValue);
            GrowTimer = Mathf.Clamp(growTimerValue, 0f, GrowSeconds);

            if (Growth >= 1f)
            {
                SetState(PlotState.Mature, true);
                // 读档直接变成熟时，模型也要换成成熟体；否则状态是 Mature 但显示还是嫩芽。
                SwapToMatureVisual();
                ApplyVisuals();
            }
            else
            {
                State = PlotState.Growing;
                ApplyVisuals();
                RefreshStatus();
            }
        }

        private static readonly string[] ExcludedRandomHerbIds = { "H01" };

        private void AssignHerb()
        {
            var catalog = HerbCatalog.Load();
            Herb = null;
            if (catalog != null)
            {
                if (!string.IsNullOrEmpty(forcedHerbId)) Herb = catalog.Get(forcedHerbId);
                if (Herb == null)
                {
                    int seed = herbSeed >= 0 ? herbSeed : Random.Range(0, int.MaxValue);
                    // 绒球草（H01）固定在背包里无限提供，种植地不再随机长它。
                    Herb = catalog.PickForSeed(seed, ExcludedRandomHerbIds);
                }
            }

            if (Herb == null) Herb = new HerbCatalog.Entry { id = "H01", nameZh = "草药", tier = "普通" };

            cropId = Herb.nameZh;
            extraRequirements = new List<HerbCatalog.GrowthRequirement>();
            if (Herb.extraRequirements != null)
            {
                foreach (var req in Herb.extraRequirements)
                {
                    if (req == null) continue;
                    extraRequirements.Add(new HerbCatalog.GrowthRequirement
                    {
                        id = req.id,
                        label = req.label,
                        threshold = req.threshold,
                        value = 0f,
                        enabled = req.enabled
                    });
                }
            }

            ClearHerbVisuals();
            if (Herb.models != null && Herb.models.sprout != null)
            {
                herbVisual = Instantiate(Herb.models.sprout, transform);
                herbVisual.name = "HerbSprout_" + Herb.id;
                herbVisual.transform.localPosition = new Vector3(0f, plantSurfaceY, 0f);
                herbVisual.transform.localRotation = Quaternion.identity;
                herbVisual.transform.localScale = Vector3.one;
                foreach (var c in herbVisual.GetComponentsInChildren<Collider>(true)) Destroy(c);
                ActiveVisual = herbVisual;
            }
            else
            {
                ActiveVisual = plantVisual;
            }

            // 旧的蘑菇模型只在没有草药模型时兜底。
            if (plantVisual != null) plantVisual.SetActive(herbVisual == null);
        }

        private void ClearHerbVisuals()
        {
            if (herbVisual != null) DestroySafe(herbVisual);
            herbVisual = null;
            ActiveVisual = null;
            if (plantVisual != null) plantVisual.SetActive(false);
        }

        /// <summary>编辑器预览用 DestroyImmediate，运行时用 Destroy。</summary>
        private static void DestroySafe(Object target)
        {
            if (target == null) return;
            if (Application.isPlaying) Destroy(target);
            else DestroyImmediate(target);
        }

        // ── 阳光 / 水分 ─────────────────────────────────────────

        public void AddSun(float amount)
        {
            if (State != PlotState.Growing) return;
            sun = Mathf.Clamp01(sun + amount);
            RefreshStatus();
            CheckMaturity();
        }

        public void AddWater(float amount)
        {
            if (State != PlotState.Growing) return;
            water = Mathf.Clamp01(water + amount);
            RefreshStatus();
            CheckMaturity();
        }

        // ── 成熟判定（可扩展）────────────────────────────────────

        /// <summary>
        /// 全部成熟需求是否满足。以后新增需求只需要：
        /// 1) 给 <see cref="extraRequirements"/> 里对应项写入 value；
        /// 2) 如果要自定义算法，重写本方法（FarmPlot 不是 sealed）。
        /// </summary>
        protected virtual bool RequirementsMet()
        {
            if (!SunMet || !WaterMet || !TimeMet) return false;
            for (int i = 0; i < extraRequirements.Count; i++)
            {
                var req = extraRequirements[i];
                if (req == null || !req.enabled) continue;
                if (Mathf.Clamp01(req.value) < req.threshold) return false;
            }
            return true;
        }

        private void CheckMaturity()
        {
            if (State != PlotState.Growing) return;
            if (!RequirementsMet()) return;

            State = PlotState.Mature;
            GrowTimer = GrowSeconds;
            SwapToMatureVisual();
            targetScale = 1f;
            currentScale = 1f;
            ApplyVisuals();
            FarmManager.Instance?.Hint($"「{HerbName}」成熟了：握拳抓住植物向上拔，松手收割。");
        }

        private void SwapToMatureVisual()
        {
            if (Herb != null && Herb.models != null && Herb.models.mature != null)
            {
                ClearHerbVisuals();
                herbVisual = Instantiate(Herb.models.mature, transform);
                herbVisual.name = "HerbMature_" + Herb.id;
                herbVisual.transform.localPosition = new Vector3(0f, plantSurfaceY, 0f);
                herbVisual.transform.localRotation = Quaternion.identity;
                herbVisual.transform.localScale = Vector3.one;
                foreach (var c in herbVisual.GetComponentsInChildren<Collider>(true)) Destroy(c);
                ActiveVisual = herbVisual;
            }
            else if (herbVisual != null)
            {
                herbVisual.transform.localScale = Vector3.one;
            }
        }

        // ── 可视化 ──────────────────────────────────────────────

        private void ApplyVisuals()
        {
            bool locked = State == PlotState.Locked;
            bool planted = State == PlotState.Growing || State == PlotState.Mature;

            if (lockVisual != null) lockVisual.SetActive(locked);
            if (soilVisual != null) soilVisual.SetActive(planted);
            if (herbVisual != null) herbVisual.SetActive(planted);
            if (plantVisual != null && herbVisual == null) plantVisual.SetActive(planted);

            if (status != null) status.SetVisible(planted);
            if (highlightVisual != null && !CanPlant) highlightVisual.SetActive(false);

            RefreshStatus();
        }

        private void RefreshStatus()
        {
            if (status == null) return;
            status.Apply(sun, water, TimeProgress, State == PlotState.Mature,
                HerbName, HerbQuality, SunMet, WaterMet);
        }

        public void SetHighlight(bool on)
        {
            if (highlightVisual != null) highlightVisual.SetActive(on && CanPlant && !pulling);
        }

        private void Update()
        {
            if (State != PlotState.Growing) return;
            if (pulling) return;

            // 只有阳光 / 水分（以及未来的扩展需求）都满足时，成长时间才推进。
            bool growingConditions = SunMet && WaterMet;
            for (int i = 0; i < extraRequirements.Count && growingConditions; i++)
            {
                var req = extraRequirements[i];
                if (req != null && req.enabled && Mathf.Clamp01(req.value) < req.threshold) growingConditions = false;
            }

            if (growingConditions)
            {
                GrowTimer = Mathf.Min(GrowSeconds, GrowTimer + Time.deltaTime);
                targetScale = Mathf.Lerp(0.55f, 1f, TimeProgress);
                currentScale = Mathf.Lerp(currentScale, targetScale, 1f - Mathf.Exp(-8f * Time.deltaTime));
                if (ActiveVisual != null) ActiveVisual.transform.localScale = Vector3.one * currentScale;
                CheckMaturity();
                RefreshStatus();
            }

            if (camTransform == null)
            {
                var cam = Camera.main;
                if (cam != null) camTransform = cam.transform;
            }
        }

        private void ApplyGrowthScaleImmediate()
        {
            if (ActiveVisual != null) ActiveVisual.transform.localScale = Vector3.one * currentScale;
        }

        private void LateUpdate()
        {
            if (camTransform == null)
            {
                var cam = Camera.main;
                if (cam != null) camTransform = cam.transform;
            }
            if (camTransform == null) return;

            if (lockVisual != null && lockVisual.activeSelf)
                lockVisual.transform.rotation = Quaternion.LookRotation(
                    camTransform.position - lockVisual.transform.position, Vector3.up);

            if (status != null && status.gameObject.activeSelf)
            {
                var t = status.transform;
                // 本引擎 world-space Canvas 的正面在 -Z：让 -Z 朝向相机，文字才不会左右镜像。
                t.rotation = Quaternion.LookRotation(t.position - camTransform.position, Vector3.up);
            }
        }

        private void OnGrabStart(SelectEnterEventArgs args)
        {
            manager = manager != null ? manager : FarmManager.Instance;
            if (manager == null) return;

            switch (State)
            {
                case PlotState.Locked:
                    manager.Hint("这块地还没解锁：使用右侧「解锁」按钮消耗技能点开放。");
                    break;
                case PlotState.Empty:
                    manager.Hint("点击空地块，随机种下一株草药。");
                    break;
                case PlotState.Growing:
                    manager.Hint($"「{HerbName}」生长中：阳光 {Mathf.RoundToInt(SunProgress * 100)}%、" +
                                 $"水分 {Mathf.RoundToInt(WaterProgress * 100)}%、时间 {Mathf.RoundToInt(TimeProgress * 100)}%。");
                    break;
                case PlotState.Mature:
                    // 远距离抓住成熟植物，松手直接收进背包。
                    manager.Hint("抓住成熟植物，松手收进背包。");
                    break;
            }
        }

        private void OnHoverEnter(HoverEnterEventArgs args)
        {
            // 空地块：显示黄色选中高亮（和拖种子时同一块 Highlight）；
            // 已种植：植物本身的 GrabHighlight 光点。
            SetHighlight(true);
            SetPlantHighlight(true);
        }

        private void OnHoverExit(HoverExitEventArgs args)
        {
            SetHighlight(false);
            SetPlantHighlight(false);
        }

        /// <summary>选中/悬停时让植物本身发光并飘出光点。</summary>
        private void SetPlantHighlight(bool on)
        {
            if (herbVisual == null) return;
            if (plantHighlight == null)
            {
                plantHighlight = herbVisual.GetComponent<GrabHighlight>();
                if (plantHighlight == null)
                {
                    plantHighlight = herbVisual.AddComponent<GrabHighlight>();
                    plantHighlight.sparkleRadius = 0.12f;
                }
            }
            plantHighlight.SetHighlight(on);
        }

        private void OnGrabRelease(SelectExitEventArgs args)
        {
            manager = manager != null ? manager : FarmManager.Instance;
            if (manager == null) return;
            if (State == PlotState.Mature) manager.Harvest(this);
            else if (State == PlotState.Empty) Plant();
        }

        // ── 收割（握拳上拔）────────────────────────────────────

        public void BeginPull(Vector3 handPosition)
        {
            var visual = ActiveVisual != null ? ActiveVisual : plantVisual;
            if (visual == null || State != PlotState.Mature) return;
            pulling = true;
            pullOffset = visual.transform.position - handPosition;
            pullLocalOrigin = visual.transform.localPosition;
            if (status != null) status.SetVisible(false);
        }

        public void MovePull(Vector3 handPosition)
        {
            var visual = ActiveVisual != null ? ActiveVisual : plantVisual;
            if (!pulling || visual == null) return;
            visual.transform.position = handPosition + pullOffset;
        }

        public void CancelPull()
        {
            if (!pulling) return;
            pulling = false;
            var visual = ActiveVisual != null ? ActiveVisual : plantVisual;
            if (visual != null)
            {
                // 还原到拔之前的位置（植物 / 占位模型的落地高度不同，不能写死 0.013）。
                visual.transform.localPosition = pullLocalOrigin;
                visual.transform.localRotation = Quaternion.identity;
                visual.transform.localScale = Vector3.one;
            }
            if (status != null) status.SetVisible(true);
        }

        /// <summary>收割完成：植物消失，地块回到空置。</summary>
        public void CompleteHarvest()
        {
            pulling = false;
            Harvested?.Invoke(this); // 事件里仍能读到刚收的草药名 / 六维
            State = PlotState.Empty;
            sun = 0f;
            water = 0f;
            GrowTimer = 0f;
            ClearHerbVisuals();
            ApplyVisuals();
            if (highlightVisual != null) highlightVisual.SetActive(false);
        }

        /// <summary>种子落在该地块上的水平距离（用于落点判定）。</summary>
        public float DistanceToTop(Vector3 worldPosition)
        {
            Vector2 a = new Vector2(transform.position.x, transform.position.z);
            Vector2 b = new Vector2(worldPosition.x, worldPosition.z);
            return Vector2.Distance(a, b);
        }
    }
}
