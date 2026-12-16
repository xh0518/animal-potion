using PotionLab;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace PotionShop
{
    /// <summary>
    /// 手持药水时的投掷抛物线预览：
    /// 根据当前手/瓶子的移动速度估算出手速度，按重力采样一串小球点，方便朝远处的客人抛。
    /// 只在被抓住时显示；松开即隐藏，实际飞行由 XRGrabInteractable 的 throwOnDetach 完成。
    /// </summary>
    [RequireComponent(typeof(PotionBottle))]
    public class ThrowArcPreview : MonoBehaviour
    {
        [Tooltip("抛物线上的小球点数。")]
        public int dotCount = 22;
        [Tooltip("相邻小球的时间间隔（秒）。")]
        public float step = 0.05f;
        [Tooltip("小球直径（米）。")]
        public float dotSize = 0.020f;
        [Tooltip("落点小球相对普通小球的放大倍数。")]
        public float landingDotScale = 1.8f;
        [Tooltip("与 ShopBottle.throwVelocityScale 保持一致，让预览和实际抛出速度接近。")]
        public float velocityScale = 1.35f;
        public Color color = new Color(1.00f, 0.86f, 0.20f, 1.00f);

        private XRGrabInteractable grab;
        private Rigidbody rb;
        private PotionBottle bottle;
        private Transform arcRoot;
        private Transform[] dots;
        private Material dotMaterial;
        private float dotScale = 0.02f;

        private Vector3 lastPosition;
        private float lastTime;
        private Vector3 velocity;
        private bool hasLast;

        private void Awake()
        {
            grab = GetComponent<XRGrabInteractable>();
            rb = GetComponent<Rigidbody>();
            bottle = GetComponent<PotionBottle>();
            BuildDots();

            if (grab != null)
            {
                grab.selectEntered.AddListener(OnGrabbed);
                grab.selectExited.AddListener(OnReleased);
            }
            SetVisible(false);
        }

        private void OnDestroy()
        {
            if (grab != null)
            {
                grab.selectEntered.RemoveListener(OnGrabbed);
                grab.selectExited.RemoveListener(OnReleased);
            }
            if (dotMaterial != null) Destroy(dotMaterial);
        }

        private void OnGrabbed(SelectEnterEventArgs args)
        {
            hasLast = false;
            velocity = Vector3.zero;
            // 弹窗雷达在瓶子上方，正好会挡住抛物线；投掷瞄准时先收起，松手后恢复。
            if (bottle != null)
            {
                bottle.SuppressRadar = true;
                bottle.SetRadarVisible(false);
            }
            SetVisible(true);
        }

        private void OnReleased(SelectExitEventArgs args)
        {
            if (bottle != null) bottle.SuppressRadar = false;
            SetVisible(false);
            hasLast = false;
            velocity = Vector3.zero;
        }

        private void Update()
        {
            if (grab == null || !grab.isSelected)
            {
                SetVisible(false);
                return;
            }

            // 优先用刚体速度（VelocityTracking 抓取时由 XRI 驱动），否则用位移差分兜底。
            Vector3 raw = Vector3.zero;
            if (rb != null && !rb.isKinematic) raw = rb.velocity;
            if (raw.sqrMagnitude < 0.01f)
            {
                float now = Time.time;
                if (hasLast && now > lastTime)
                    raw = (transform.position - lastPosition) / (now - lastTime);
            }

            float smooth = 1f - Mathf.Exp(-14f * Time.deltaTime);
            velocity = hasLast ? Vector3.Lerp(velocity, raw, smooth) : raw;
            lastPosition = transform.position;
            lastTime = Time.time;
            hasLast = true;

            DrawDots(transform.position, velocity * velocityScale);
            SetVisible(true);
        }

        private void DrawDots(Vector3 start, Vector3 throwVelocity)
        {
            if (dots == null || dots.Length == 0) return;

            Vector3 p = start;
            Vector3 v = throwVelocity;
            int used = 0;
            bool landed = false;

            for (int i = 0; i < dots.Length; i++)
            {
                if (i > 0)
                {
                    Vector3 next = p + v * step;
                    v += Physics.gravity * step;

                    if (Physics.Linecast(p, next, out var hit, ~(1 << 2), QueryTriggerInteraction.Ignore) &&
                        hit.collider != null &&
                        hit.collider.transform != transform &&
                        !hit.collider.transform.IsChildOf(transform))
                    {
                        p = hit.point;
                        landed = true;
                    }
                    else
                    {
                        p = next;
                    }

                    if (p.y < 0.05f)
                    {
                        p.y = 0.05f;
                        landed = true;
                    }
                }

                var dot = dots[used];
                dot.position = p;
                float scale = dotScale * (landed && used > 0 ? landingDotScale : 1f);
                dot.localScale = Vector3.one * scale;
                dot.gameObject.SetActive(true);
                used++;

                if (landed) break;
            }

            for (int i = used; i < dots.Length; i++)
                dots[i].gameObject.SetActive(false);
        }

        private void BuildDots()
        {
            dotScale = Mathf.Max(0.005f, dotSize);
            arcRoot = new GameObject("ThrowArcDots").transform;
            arcRoot.SetParent(transform, false);

            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            dotMaterial = new Material(shader);
            if (dotMaterial.HasProperty("_BaseColor")) dotMaterial.SetColor("_BaseColor", color);
            if (dotMaterial.HasProperty("_Color")) dotMaterial.SetColor("_Color", color);

            dots = new Transform[Mathf.Max(2, dotCount)];
            for (int i = 0; i < dots.Length; i++)
            {
                var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                sphere.name = "ArcDot" + i;
                var col = sphere.GetComponent<Collider>();
                if (col != null) Destroy(col);
                var renderer = sphere.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = dotMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                sphere.transform.SetParent(arcRoot, false);
                sphere.transform.localScale = Vector3.one * dotScale;
                sphere.SetActive(false);
                dots[i] = sphere.transform;
            }
        }

        private void SetVisible(bool visible)
        {
            if (arcRoot != null && arcRoot.gameObject.activeSelf != visible)
                arcRoot.gameObject.SetActive(visible);
        }
    }
}
