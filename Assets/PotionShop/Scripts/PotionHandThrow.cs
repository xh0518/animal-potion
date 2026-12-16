using PotionLab;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace PotionShop
{
    /// <summary>
    /// 商店：从背包拿出的药水吸附在手上，跟随手移动；
    /// 手快速前甩时按抛物线扔向客人，进入客人判定区直接交付。
    /// </summary>
    public class PotionHandThrow : MonoBehaviour
    {
        public ShopPotionService service;

        [Tooltip("手移动速度超过该值视为甩手投掷")]
        public float throwHandSpeed = 1.2f;

        [Tooltip("抛物线飞到客人的时间")]
        public float flightTime = 0.7f;

        [Tooltip("至少拿在手上多久才允许投掷")]
        public float minHoldTime = 0.15f;

        private HandPokeDriver hand;
        private PotionBottle bottle;
        private Rigidbody rb;
        private bool thrown;
        private bool resolved;
        private Vector3 lastHandPos;
        private float heldAt;

        public void Begin(HandPokeDriver handDriver)
        {
            hand = handDriver;
            bottle = GetComponent<PotionBottle>();
            rb = GetComponent<Rigidbody>();
            heldAt = Time.time;
            thrown = false;
            resolved = false;
            lastHandPos = HandPosition();
            transform.position = lastHandPos;

            if (rb != null)
            {
                rb.isKinematic = true;
                rb.useGravity = false;
            }
        }

        private Vector3 HandPosition()
        {
            if (hand == null) return transform.position;
            if (hand.grabPoint != null) return hand.grabPoint.position;
            return hand.transform.position;
        }

        private void Update()
        {
            if (resolved) return;

            if (thrown)
            {
                CheckDelivery();
                return;
            }

            if (hand == null) return;

            Vector3 pos = HandPosition();
            transform.position = pos;

            if (Time.time - heldAt > minHoldTime)
            {
                float speed = (pos - lastHandPos).magnitude / Mathf.Max(Time.deltaTime, 1e-4f);
                if (speed > throwHandSpeed)
                {
                    Throw(pos);
                    return;
                }
            }

            lastHandPos = pos;
        }

        private void Throw(Vector3 from)
        {
            thrown = true;

            if (rb == null)
            {
                Resolve();
                return;
            }

            rb.isKinematic = false;
            rb.useGravity = true;
            rb.velocity = ComputeArc(from);
        }

        private Vector3 ComputeArc(Vector3 from)
        {
            var customer = service != null ? service.customer : null;
            Vector3 target = customer != null
                ? customer.transform.position + Vector3.up * 1.1f
                : from + Vector3.forward * 1.6f + Vector3.up * 0.8f;

            float t = Mathf.Max(0.2f, flightTime);
            Vector3 velocity = (target - from) / t;
            velocity.y += 0.5f * Mathf.Abs(Physics.gravity.y) * t;
            return velocity;
        }

        private void CheckDelivery()
        {
            if (service != null && service.AcceptsDeliveryAt(transform.position))
            {
                Resolve();
                return;
            }

            if (transform.position.y < 0.02f || transform.position.z > 3f)
                Resolve();
        }

        private void Resolve()
        {
            if (resolved) return;
            resolved = true;

            if (service != null && service.AcceptsDeliveryAt(transform.position))
            {
                var shopBottle = GetComponent<ShopBottle>();
                if (shopBottle != null) service.Deliver(shopBottle);
                else service.Deliver(bottle != null ? bottle.Attributes : default(PotionAttributes), bottle, gameObject);
                return;
            }

            // 没扔中：收回背包。
            var miss = GetComponent<ShopBottle>();
            if (service != null && miss != null)
            {
                service.ReturnToBackpack(miss);
                return;
            }

            if (service != null && bottle != null)
            {
                service.ReturnToBackpack(null);
            }
            gameObject.SetActive(false);
        }
    }
}
