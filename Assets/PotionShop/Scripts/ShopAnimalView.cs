using UnityEngine;

namespace PotionShop
{
    /// <summary>
    /// 交付后刷出的动物：先待机，再沿一个方向走开并缩小消失。
    /// 用 Update 驱动而不是协程，方便编辑器里手动确认 / 自动测试。
    /// </summary>
    public class ShopAnimalView : MonoBehaviour
    {
        public Vector3 moveDirection = Vector3.right;
        public float moveDistance = 2.4f;
        public float duration = 2.8f;
        public float endScale = 0.25f;
        public float bobAmplitude = 0.02f;
        public float bobFrequency = 5f;

        [Header("玩家周围随机游走")]
        [Tooltip("游走速度（米/秒）。")]
        public float roamSpeed = 0.45f;
        [Tooltip("转向速度。")]
        public float roamTurnSpeed = 5f;
        [Tooltip("到达一个点后停顿的随机时间范围（秒）。")]
        public float roamMinPause = 0.5f;
        public float roamMaxPause = 1.5f;
        [Tooltip("游走多少秒后自动走远消失。")]
        public float roamDuration = 30f;
        [Tooltip("走远的时间（秒）。")]
        public float departSeconds = 2.8f;
        [Tooltip("走远的距离（米）。")]
        public float departDistance = 6f;

        private float timer;
        private bool running;
        private Vector3 startPosition;
        private Vector3 startScale;
        private Animator animator;

        private bool roaming;
        private Transform roamCenter;
        private float roamRadius;
        private float roamBaseY;
        private Vector3 roamTarget;
        private bool hasRoamTarget;
        private float pauseLeft;
        private float roamElapsed;

        public bool IsRunning => running;
        public float Progress => duration > 0.001f ? Mathf.Clamp01(timer / duration) : 1f;

        private void Awake()
        {
            animator = GetComponentInChildren<Animator>();
            startScale = transform.localScale;
            PlayState("Idle_A");
        }

        /// <summary>开始走开。</summary>
        public void Begin(Vector3 worldDirection, float seconds = -1f)
        {
            roaming = false;
            moveDirection = worldDirection.sqrMagnitude > 0.0001f ? worldDirection.normalized : Vector3.right;
            if (seconds > 0f) duration = seconds;
            startPosition = transform.position;
            startScale = transform.localScale;
            timer = 0f;
            running = true;
            PlayState("Walk");
        }

        /// <summary>在 center（通常是玩家）周围随机走动，直到外部调用 Begin 让它走开。</summary>
        public void BeginRoam(Transform center, float radius, float seconds = -1f)
        {
            running = false;
            roaming = true;
            roamCenter = center;
            roamRadius = Mathf.Max(0.25f, radius);
            roamBaseY = transform.position.y;
            hasRoamTarget = false;
            roamElapsed = 0f;
            pauseLeft = Random.Range(0.2f, 0.8f);
            PickRoamTarget();
            PlayState("Walk");
        }

        private void PickRoamTarget()
        {
            Vector3 c = roamCenter != null ? roamCenter.position : transform.position;
            float angle = Random.Range(0f, Mathf.PI * 2f);
            float dist = Random.Range(roamRadius * 0.35f, roamRadius);
            roamTarget = new Vector3(c.x + Mathf.Cos(angle) * dist, roamBaseY, c.z + Mathf.Sin(angle) * dist);
            hasRoamTarget = true;
            PlayState("Walk");
        }

        private void UpdateRoam()
        {
            // 游走时间到了（或 roamDuration<=0 表示不停留）：朝远离玩家的方向走开，走完后销毁自己。
            roamElapsed += Time.deltaTime;
            if (roamDuration <= 0f || roamElapsed >= roamDuration)
            {
                Vector3 away = Vector3.right;
                if (roamCenter != null)
                {
                    Vector3 d = transform.position - roamCenter.position;
                    d.y = 0f;
                    if (d.sqrMagnitude > 0.0001f) away = d.normalized;
                }
                moveDistance = departDistance;
                Begin(away, departSeconds);
                return;
            }

            if (!hasRoamTarget)
            {
                if (pauseLeft > 0f)
                {
                    pauseLeft -= Time.deltaTime;
                    if (pauseLeft <= 0f) PickRoamTarget();
                    return;
                }
                PickRoamTarget();
                return;
            }

            Vector3 pos = transform.position;
            Vector3 to = roamTarget - pos;
            to.y = 0f;
            float dist = to.magnitude;
            if (dist < 0.06f)
            {
                pauseLeft = Random.Range(roamMinPause, roamMaxPause);
                hasRoamTarget = false;
                PlayState("Idle_A");
                return;
            }

            Vector3 dir = to / dist;
            Vector3 step = dir * Mathf.Min(roamSpeed * Time.deltaTime, dist);
            transform.position = new Vector3(pos.x + step.x, roamBaseY, pos.z + step.z);
            Quaternion targetRot = Quaternion.LookRotation(dir, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot,
                1f - Mathf.Exp(-roamTurnSpeed * Time.deltaTime));
        }

        private void Update()
        {
            if (roaming) { UpdateRoam(); return; }
            if (!running) return;

            timer += Time.deltaTime;
            float k = duration > 0.001f ? Mathf.Clamp01(timer / duration) : 1f;
            float eased = Mathf.SmoothStep(0f, 1f, k);

            transform.position = startPosition
                + moveDirection * (moveDistance * eased)
                + Vector3.up * (Mathf.Abs(Mathf.Sin(k * Mathf.PI * bobFrequency)) * bobAmplitude);

            float scale = Mathf.Lerp(1f, endScale, eased * eased);
            transform.localScale = startScale * scale;

            if (k >= 1f)
            {
                running = false;
                Destroy(gameObject);   // 走远消失
            }
        }

        private void PlayState(string stateName)
        {
            if (animator == null || animator.runtimeAnimatorController == null) return;
            if (!animator.HasState(0, Animator.StringToHash(stateName))) return;
            animator.Play(stateName, 0, 0f);
        }

        /// <summary>把动物缩放到指定身高、脚底落在 anchor 上（与顾客模型同一套归一化）。</summary>
        public static GameObject Spawn(GameObject prefab, Transform parent, Vector3 position, float height,
            Quaternion rotation, Material overrideMaterial = null)
        {
            if (prefab == null) return null;

            var instance = Instantiate(prefab, position, rotation, parent);
            instance.name = prefab.name + "_Spawned";

            // Quirky Series 的原材质 shader 在 URP 下会渲染成洋红，统一换成按贴图重建的材质。
            if (overrideMaterial != null)
            {
                foreach (var renderer in instance.GetComponentsInChildren<Renderer>(true))
                    renderer.sharedMaterial = overrideMaterial;
            }

            var renderers = instance.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return instance;

            var bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);

            float scale = height / Mathf.Max(0.0001f, bounds.size.y);
            var t = instance.transform;
            t.localScale = Vector3.Scale(t.localScale, new Vector3(scale, scale, scale));

            // 重新量一次底部再贴地（缩放会改变包围盒）。
            bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            var p = t.position;
            t.position = new Vector3(p.x, p.y - bounds.min.y, p.z);
            return instance;
        }
    }
}
