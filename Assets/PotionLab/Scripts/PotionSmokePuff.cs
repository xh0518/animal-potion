using UnityEngine;

namespace PotionLab
{
    /// <summary>
    /// 3D 烟团：一个带柔和边缘 / 噪声的球体，随时间上升、膨胀、翻滚、淡入淡出。
    /// 由 PotionLabManager 在生成魔药时在缸体上方生成若干个。
    /// </summary>
    public class PotionSmokePuff : MonoBehaviour
    {
        [Tooltip("烟团存活时间（秒）。")]
        public float life = 1.0f;
        [Tooltip("延迟多少秒后开始出现。")]
        public float delay = 0f;
        [Tooltip("上升速度（米/秒）。")]
        public Vector3 velocity = new Vector3(0f, 0.18f, 0f);
        [Tooltip("横向漂移（米，按 t² 累积）。")]
        public Vector3 drift = Vector3.zero;
        [Tooltip("初始尺寸（米）。")]
        public float startScale = 0.22f;
        [Tooltip("结束尺寸（米）。")]
        public float endScale = 0.45f;
        [Tooltip("最大不透明度（0~1）。")]
        public float maxAlpha = 0.8f;
        [Tooltip("翻滚速度（度/秒）。")]
        public float spin = 16f;
        [Tooltip("噪声种子（不同烟团图案不同）。")]
        public float seed = 0f;

        private Renderer rend;
        private MaterialPropertyBlock block;
        private Vector3 origin;
        private float age;
        private static readonly int FadeId = Shader.PropertyToID("_Fade");
        private static readonly int SeedId = Shader.PropertyToID("_Seed");

        private void Awake()
        {
            rend = GetComponent<Renderer>();
            block = new MaterialPropertyBlock();
            origin = transform.position;
            if (Mathf.Approximately(seed, 0f)) seed = Random.value * 10f;
            transform.localScale = Vector3.one * startScale;
            Apply(0f);
        }

        private void Update()
        {
            age += Time.deltaTime;
            if (age < delay) { Apply(0f); return; }

            float t = Mathf.Clamp01((age - delay) / Mathf.Max(0.01f, life));
            transform.position = origin + velocity * t + drift * (t * t);
            float s = Mathf.Lerp(startScale, endScale, Mathf.Sqrt(t));
            transform.localScale = Vector3.one * s;
            transform.Rotate(new Vector3(spin * 0.6f, spin, spin * 0.4f) * Time.deltaTime, Space.Self);

            float fade = Mathf.Sin(t * Mathf.PI);
            Apply(fade * maxAlpha);

            if (age - delay >= life) Destroy(gameObject);
        }

        private void Apply(float alpha)
        {
            if (rend == null) return;
            block.SetFloat(FadeId, Mathf.Clamp01(alpha));
            block.SetFloat(SeedId, seed);
            rend.SetPropertyBlock(block);
        }
    }
}
