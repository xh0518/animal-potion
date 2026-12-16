using System.Collections;
using PotionLab;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace PotionShop
{
    /// <summary>
    /// 售卖场景里的药水瓶行为：接管松手后的去向。
    ///  - 朝客人抛出（松开时有速度）→ 飞行中进入客人判定区即交付；
    ///  - 松手在客人身上 → 交付；
    ///  - 松手在柜台上 → 从背包拿的（无槽位）摆到空槽；原本在柜台的收回背包；
    ///  - 其它位置 → 回到原槽位 / 背包，不会把药水丢到虚空中永久消失。
    /// 六维雷达仍由 <see cref="PotionBottle"/> 自带的 hover / select 逻辑负责。
    /// </summary>
    [RequireComponent(typeof(PotionBottle))]
    public class ShopBottle : MonoBehaviour
    {
        public ShopPotionService service;
        public PotionBottle Bottle { get; private set; }

        [Header("投掷")]
        [Tooltip("允许把药水抛向客人。")]
        public bool enableThrow = true;
        [Tooltip("抛出速度倍率；与 ThrowArcPreview.velocityScale 保持一致。")]
        public float throwVelocityScale = 1.35f;
        [Tooltip("XRI 抛出的速度平滑时间（秒）。")]
        public float throwSmoothingDuration = 0.10f;
        [Tooltip("松开时刚体速度超过该值才视为抛出，否则按放下处理（米/秒）。")]
        public float throwMinSpeed = 1.0f;
        [Tooltip("抛出后最多观察多久，超时按落点结算（秒）。")]
        public float flightTimeout = 4.0f;

        private XRGrabInteractable grab;
        private Rigidbody rb;
        private bool resolving;

        private void Awake()
        {
            Bottle = GetComponent<PotionBottle>();
            grab = GetComponent<XRGrabInteractable>();
            rb = GetComponent<Rigidbody>();
            if (Bottle != null)
            {
                // 售卖场景由本组件决定归位 / 入包 / 交付，PotionBottle 不再自动回槽。
                Bottle.snapBackOnRelease = false;
                Bottle.Released += OnReleased;
            }
        }

        private void Start()
        {
            if (grab != null && enableThrow)
            {
                grab.throwOnDetach = true;
                grab.throwVelocityScale = throwVelocityScale;
                grab.throwSmoothingDuration = throwSmoothingDuration;
            }

            var arc = GetComponent<ThrowArcPreview>();
            if (arc == null) arc = gameObject.AddComponent<ThrowArcPreview>();
            if (arc != null) arc.velocityScale = throwVelocityScale;
        }

        private void OnDestroy()
        {
            if (Bottle != null) Bottle.Released -= OnReleased;
        }

        private void OnReleased(PotionBottle bottle)
        {
            if (service == null) service = ShopPotionService.Instance;
            if (service == null) return;
            if (resolving) return;
            StartCoroutine(ResolveRelease());
        }

        /// <summary>
        /// 松手后先等 XRI 在 LateUpdate 写入抛出速度：
        /// 有速度就进入“飞行观察”，途中进入客人判定区直接交付；
        /// 速度不够 / 落地 / 超时则按落点走原来的摆放 / 回包逻辑。
        /// </summary>
        private IEnumerator ResolveRelease()
        {
            resolving = true;

            yield return null;                    // 等 XRI Detach 写入速度
            yield return new WaitForFixedUpdate();

            if (grab != null && grab.isSelected)
            {
                resolving = false;
                yield break;
            }

            float speed = rb != null && !rb.isKinematic ? rb.velocity.magnitude : 0f;
            if (speed >= throwMinSpeed)
            {
                float t = 0f;
                while (t < flightTimeout)
                {
                    if (Bottle == null || service == null) { resolving = false; yield break; }
                    if (grab != null && grab.isSelected) { resolving = false; yield break; }

                    if (service.AcceptsDeliveryAt(transform.position))
                    {
                        service.Deliver(this);
                        resolving = false;
                        yield break;
                    }

                    if (t > 0.25f)
                    {
                        if (rb == null || rb.isKinematic) break;
                        if (rb.velocity.magnitude < 0.20f) break;
                        if (transform.position.y < 0.05f) break;
                    }

                    t += Time.deltaTime;
                    yield return null;
                }
            }

            resolving = false;
            if (Bottle != null && service != null)
                service.OnBottleReleased(this);
        }
    }
}
