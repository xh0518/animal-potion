using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace PotionLab.UI
{
    /// <summary>
    /// 给世界空间 uGUI 按钮补一层「徒手可点」的 3D 代理：
    ///  - 每个 Button 上挂 BoxCollider（厚度朝玩家一侧）+ XRSimpleInteractable；
    ///  - 徒手 HandPokeInteractor 捏合选中时调用按钮的 onClick；
    ///  - 只响徒手交互，避免和手柄射线的 UI 事件重复触发。
    /// 挂到任意 UI 的根上即可；运行时生成的按钮（例如图鉴格子）可调用
    /// <see cref="AddProxy(Button, bool, float)"/> 单独补。
    /// </summary>
    public class HandUIButtonBridge : MonoBehaviour
    {
        [Tooltip("只响应徒手交互（HandPokeInteractor），忽略手柄射线")]
        public bool onlyHandPoke = false;

        [Tooltip("碰撞盒朝玩家方向伸出的厚度（画布单位，1 单位 = 1 像素）")]
        public float depth = 24f;

        private void Start()
        {
            Build();
        }

        public void Build()
        {
            var buttons = GetComponentsInChildren<Button>(true);
            for (int i = 0; i < buttons.Length; i++)
                AddProxy(buttons[i], onlyHandPoke, depth);
        }

        /// <summary>给单个按钮补徒手点击代理；重复调用安全。</summary>
        public static void AddProxy(Button button, bool onlyHandPoke = false, float depth = 40f)
        {
            if (button == null) return;
            if (button.GetComponent<UIHandButtonProxy>() != null) return;

            var rt = button.transform as RectTransform;
            float w = rt != null && rt.rect.width > 1f ? rt.rect.width : 100f;
            float h = rt != null && rt.rect.height > 1f ? rt.rect.height : 100f;

            var collider = button.GetComponent<BoxCollider>();
            if (collider == null) collider = button.gameObject.AddComponent<BoxCollider>();
            collider.center = new Vector3(0f, 0f, -depth * 0.5f);
            collider.size = new Vector3(w * 1.30f, h * 1.30f, depth);

            // 放到 Default 层，保证手柄 / 徒手的物理射线都能打到（UI 层常被射线遮罩排除）。
            button.gameObject.layer = 0;

            var interactable = button.GetComponent<XRSimpleInteractable>();
            if (interactable == null) interactable = button.gameObject.AddComponent<XRSimpleInteractable>();

            var proxy = button.gameObject.AddComponent<UIHandButtonProxy>();
            proxy.button = button;
            proxy.onlyHandPoke = onlyHandPoke;
            interactable.selectEntered.AddListener(proxy.OnSelect);
            interactable.selectExited.AddListener(proxy.OnSelectExited);
            interactable.hoverEntered.AddListener(proxy.OnHoverEnter);
            interactable.hoverExited.AddListener(proxy.OnHoverExit);

            // 统一走 3D 代理，关掉 uGUI 的射线目标，避免手柄射线同时触发 UI 事件和代理（双触发）。
            foreach (var graphic in button.GetComponentsInChildren<Graphic>(true))
                graphic.raycastTarget = false;
        }
    }

    /// <summary>
    /// 把徒手 / 手柄 / 鼠标 / 眼追的 3D 选中转成 uGUI 按钮点击。
    /// 反馈：hover（含眼追）时按钮区域变白；按下时白得更亮并轻微缩放。
    /// </summary>
    public class UIHandButtonProxy : MonoBehaviour
    {
        public Button button;
        public bool onlyHandPoke = false;

        /// <summary>最近一次通过 XRI 代理触发的点击时间，供悬停点击防抖。</summary>
        public static float LastClickAt = -10f;

        [Header("反馈")]
        public Color highlightColor = Color.white;
        [Range(0f, 1f)] public float hoverAlpha = 0.55f;
        [Range(0f, 1f)] public float pressAlpha = 0.90f;
        public float feedbackSeconds = 0.16f;
        public float pressedScale = 0.94f;

        private Image highlight;
        private Vector3 baseScale;
        private Coroutine feedback;
        private bool hovered;
        private XRSimpleInteractable interactable;

        private Color defaultHighlightColor;

        private void Awake()
        {
            if (button == null) button = GetComponent<Button>();
            baseScale = transform.localScale;
            defaultHighlightColor = highlightColor;
            interactable = GetComponent<XRSimpleInteractable>();
            // 不再盖一层变色的高亮图（HandHighlight）；点击只保留缩小反馈。
        }

        private void OnDisable()
        {
            // 面板关闭 / 按钮被禁用时清掉悬停、按压状态，避免下次打开还停在“高亮/缩小”状态。
            EndHover();
            pressed = false;
            dragging = false;
            pressedInteractor = null;
            if (feedback != null)
            {
                StopCoroutine(feedback);
                feedback = null;
            }
            transform.localScale = baseScale;
        }

        private void BuildHighlight()
        {
            var src = button != null ? (button.targetGraphic as Image) : GetComponent<Image>();
            if (src == null) src = GetComponent<Image>();
            if (src == null) return;

            var go = new GameObject("HandHighlight", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(transform, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            highlight = go.GetComponent<Image>();
            highlight.sprite = src.sprite;
            highlight.type = src.type;
            highlight.preserveAspect = src.preserveAspect;
            highlight.raycastTarget = false;
            highlight.color = new Color(highlightColor.r, highlightColor.g, highlightColor.b, 0f);
        }

        public void OnHoverEnter(HoverEnterEventArgs args)
        {
            if (onlyHandPoke && !(args.interactorObject is HandPokeInteractor)) return;
            // 只播金色光点粒子；不再把按钮染成金色（之前“指针不在按钮上也变黄”的来源）。
            hovered = true;
            PlayHoverFx();
        }

        public void OnHoverExit(HoverExitEventArgs args)
        {
            EndHover();
        }

        private void EndHover()
        {
            hovered = false;
            highlightColor = defaultHighlightColor;
            if (feedback == null) SetAlpha(0f);
            StopHoverFx();
        }

        /// <summary>
        /// 外部强制清掉悬停/按压反馈（图鉴等界面重新显示时调用）：
        /// 快速点击后界面被隐藏，协程会被停掉，缩放/高亮可能停在中间状态。
        /// </summary>
        public void ResetFeedback()
        {
            EndHover();
            pressed = false;
            dragging = false;
            pressedInteractor = null;
            if (feedback != null)
            {
                StopCoroutine(feedback);
                feedback = null;
            }
            transform.localScale = baseScale;
        }

        // ── 悬停特效：指针移到按钮上时冒金色光点 ─────────────

        private ParticleSystem hoverFx;

        private void PlayHoverFx()
        {
            if (hoverFx == null) BuildHoverFx();
            if (hoverFx == null) return;
            if (hoverBurstDone) return;            // 同一次悬停只喷一波
            hoverBurstDone = true;
            PlaceHoverFx();
            if (!hoverFx.isPlaying) hoverFx.Play();
            int alive = hoverFx.particleCount;     // 同帧存活上限 5 个
            int emit = Mathf.Clamp(Mathf.Min(Random.Range(3, 6), 5 - alive), 0, 5);
            if (emit > 0) hoverFx.Emit(emit);
        }

        private bool hoverBurstDone;

        private void StopHoverFx()
        {
            hoverBurstDone = false;
            if (hoverFx != null && hoverFx.isPlaying)
                hoverFx.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        private void BuildHoverFx()
        {
            var go = new GameObject("ButtonHoverFx");
            var ps = go.AddComponent<ParticleSystem>();

            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.startLifetime = 0.8f;
            main.startSpeed = 0.16f;
            main.startSize = 0.022f;
            main.startColor = new Color(1f, 0.9f, 0.4f, 1f);
            main.gravityModifier = -0.05f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 5;    // 同屏最多 5 个

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;   // 只在悬停瞬间喷 3~5 个

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(0.22f, 0.07f, 0.005f);

            var color = ps.colorOverLifetime;
            color.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.95f, 0.6f), 0f), new GradientColorKey(new Color(1f, 0.75f, 0.2f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(0f, 1f) });
            color.color = grad;

            var rend = ps.GetComponent<ParticleSystemRenderer>();
            var shader = Shader.Find("Sprites/Default");
            var mat = new Material(shader);
            mat.mainTexture = DotTexture();
            rend.material = mat;
            rend.renderMode = ParticleSystemRenderMode.Billboard;

            hoverFx = ps;
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        /// <summary>生成一个圆形柔边贴图，让光点是圆点而不是方块。</summary>
        private static Texture2D dotTexture;
        private static Texture2D DotTexture()
        {
            if (dotTexture != null) return dotTexture;
            const int size = 32;
            dotTexture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f;
                    float dy = (y + 0.5f) / size * 2f - 1f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    byte a = (byte)(Mathf.Clamp01(1f - d) * 255f);
                    px[y * size + x] = new Color32(255, 255, 255, a);
                }
            }
            dotTexture.SetPixels32(px);
            dotTexture.Apply();
            return dotTexture;
        }

        private void LateUpdate()
        {
            // 兜底：interactable 已经没有任何交互器悬停（交互器被禁用、手丢失、面板切换等）时
            // 主动清掉悬停态，避免按钮一直保留高亮 / 金色粒子。
            if (hovered && interactable != null && interactable.isActiveAndEnabled
                && interactable.interactorsHovering.Count == 0)
            {
                EndHover();
            }

            if (hoverFx == null || !hovered) return;
            PlaceHoverFx();
        }

        private void PlaceHoverFx()
        {
            var cam = Camera.main;
            var rt = transform as RectTransform;
            Vector3 center = rt != null ? rt.TransformPoint(rt.rect.center) : transform.position;
            if (cam != null)
                center += (cam.transform.position - center).normalized * 0.03f;

            hoverFx.transform.position = center;
            if (cam != null)
                hoverFx.transform.rotation = Quaternion.LookRotation(center - cam.transform.position, Vector3.up);
        }

        [Header("拖动滚动（列表里的按钮：拖动=滚列表，松开=点击）")]
        public float dragThreshold = 0.08f;
        [Tooltip("滚动速度倍率（1 = 列表内容 1:1 跟手；越大越快）")]
        public float dragSensitivity = 1.6f;

        private ScrollRect scrollParent;
        private UnityEngine.XR.Interaction.Toolkit.Interactors.IXRSelectInteractor pressedInteractor;
        private Vector3 pressStart;
        private float pressStartNorm;
        private bool pressed;
        private bool dragging;

        private void Start()
        {
            if (scrollParent == null) scrollParent = GetComponentInParent<ScrollRect>();
        }

        public void OnSelect(SelectEnterEventArgs args)
        {
            if (onlyHandPoke && !(args.interactorObject is HandPokeInteractor)) return;

            PlayFeedback();

            // 不在滚动列表里的按钮（主菜单图标、返回键等）：按下就点，最好点。
            // 列表里的格子才需要「拖动=滚动，松开=点击」。
            // 列表内容不够长（滚不动）时也直接当点击，避免手抖被吞。
            if (scrollParent == null || !CanScroll())
            {
                if (button != null) { LastClickAt = Time.unscaledTime; PotionLab.SFX.Click(); button.onClick.Invoke(); }
                return;
            }

            pressedInteractor = args.interactorObject;
            pressed = true;
            dragging = false;
            pressStart = PointerPoint();
            pressStartNorm = scrollParent.verticalNormalizedPosition;
        }

        public void OnSelectExited(SelectExitEventArgs args)
        {
            if (scrollParent != null && pressed && !dragging && button != null) { LastClickAt = Time.unscaledTime; PotionLab.SFX.Click(); button.onClick.Invoke(); }
            pressed = false;
            dragging = false;
            pressedInteractor = null;
        }

        private Vector3 PointerPoint()
        {
            if (pressedInteractor == null) return Vector3.zero;
            var attach = pressedInteractor.GetAttachTransform(null);
            return attach != null ? attach.position : Vector3.zero;
        }

        /// <summary>列表内容是否真的能滚动；不能滚就按点击处理。</summary>
        private bool CanScroll()
        {
            if (scrollParent == null) return false;
            var content = scrollParent.content;
            var viewport = scrollParent.viewport != null ? scrollParent.viewport : scrollParent.transform as RectTransform;
            if (content == null || viewport == null) return false;
            return content.rect.height > viewport.rect.height + 1f;
        }

        private void Update()
        {
            if (!pressed || pressedInteractor == null) return;
            if (!CanScroll()) return;

            float dy = PointerPoint().y - pressStart.y;
            if (Mathf.Abs(dy) > dragThreshold && scrollParent != null)
            {
                scrollParent.verticalNormalizedPosition = Mathf.Clamp01(pressStartNorm - HandScrollDrag.NormalizedDelta(scrollParent, dy, dragSensitivity));
                // 只有列表真的滚动了才算拖动，否则松开仍然点击
                if (Mathf.Abs(scrollParent.verticalNormalizedPosition - pressStartNorm) > 0.002f) dragging = true;
            }
        }

        private void PlayFeedback()
        {
            if (feedback != null) StopCoroutine(feedback);
            SetAlpha(pressAlpha);
            transform.localScale = baseScale * pressedScale;
            feedback = StartCoroutine(RestoreAfter());
        }

        private System.Collections.IEnumerator RestoreAfter()
        {
            yield return new WaitForSeconds(feedbackSeconds);
            transform.localScale = baseScale;
            SetAlpha(hovered ? hoverAlpha : 0f);
            feedback = null;
        }

        private void SetAlpha(float alpha)
        {
            if (highlight == null) return;
            var c = highlightColor;
            highlight.color = new Color(c.r, c.g, c.b, alpha);
        }
    }
}
