using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit;

namespace PotionLab
{
    /// <summary>
    /// 抓取高亮：物体被 XRGrabInteractable 选中（近抓或远抓）时给渲染器加自发光，
    /// 松手后恢复。挂在可抓取物体（素材、药瓶、地块）上即可。
    /// </summary>
    public class GrabHighlight : MonoBehaviour
    {
        [Tooltip("高亮自发光颜色")]
        public Color highlightColor = new Color(1f, 0.82f, 0.25f, 1f);
        [Tooltip("留空自动收集子物体渲染器")]
        public Renderer[] renderers;
        [Tooltip("选中时环绕的光点半径（米）")]
        public float sparkleRadius = 0.28f;
        [Tooltip("光点的局部偏移：默认在物体原点；地块这类大物体需要抬到土面高度。")]
        public Vector3 sparkleOffset = Vector3.zero;

        private MaterialPropertyBlock block;
        private ParticleSystem sparkle;
        private XRBaseInteractable grab;

        private void Awake()
        {
            if (renderers == null || renderers.Length == 0)
                renderers = GetComponentsInChildren<Renderer>(true);
            grab = GetComponent<XRBaseInteractable>();
            if (grab == null) grab = GetComponentInParent<XRBaseInteractable>();
            block = new MaterialPropertyBlock();
        }

        private void BuildSparkle()
        {
            var go = new GameObject("HighlightSparkle");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = sparkleOffset;
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.startColor = new Color(1f, 0.88f, 0.35f, 1f);
            main.startSize = 0.025f;
            main.startLifetime = 0.9f;
            main.startSpeed = 0.08f;
            main.maxParticles = 24;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.loop = true;
            var emission = ps.emission;
            emission.rateOverTime = 10f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = sparkleRadius;
            shape.radiusThickness = 0.4f;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.95f, 0.6f), 0f), new GradientColorKey(new Color(1f, 0.8f, 0.2f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;
            var rend = ps.GetComponent<ParticleSystemRenderer>();
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            rend.material = new Material(shader);
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            sparkle = ps;
        }

        private void OnEnable()
        {
            if (grab == null)
            {
                grab = GetComponent<XRBaseInteractable>();
                if (grab == null) grab = GetComponentInParent<XRBaseInteractable>();
            }
            if (grab != null)
            {
                grab.selectEntered.AddListener(OnSelectEntered);
                grab.selectExited.AddListener(OnSelectExited);
                grab.hoverEntered.AddListener(OnHoverEntered);
                grab.hoverExited.AddListener(OnHoverExited);
            }
        }

        private void OnDisable()
        {
            if (grab == null) return;
            grab.selectEntered.RemoveListener(OnSelectEntered);
            grab.selectExited.RemoveListener(OnSelectExited);
            grab.hoverEntered.RemoveListener(OnHoverEntered);
            grab.hoverExited.RemoveListener(OnHoverExited);
        }

        private void OnSelectEntered(SelectEnterEventArgs args) => SetHighlight(true);
        private void OnSelectExited(SelectExitEventArgs args) => SetHighlight(false);
        private void OnHoverEntered(HoverEnterEventArgs args) => SetHighlight(true);
        private void OnHoverExited(HoverExitEventArgs args) => SetHighlight(false);

        public void SetHighlight(bool on)
        {
            if (renderers == null) return;
            foreach (var r in renderers)
            {
                if (r == null) continue;
                var mat = r.material;
                if (on)
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", highlightColor * 1.3f);
                }
                else
                {
                    mat.SetColor("_EmissionColor", Color.black);
                }
            }
            if (on && sparkle == null) BuildSparkle();
            if (sparkle != null)
            {
                if (on) sparkle.Play();
                else sparkle.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }
    }
}
