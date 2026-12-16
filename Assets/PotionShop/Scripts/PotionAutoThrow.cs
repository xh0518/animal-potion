using PotionLab;
using UnityEngine;

namespace PotionShop
{
    /// <summary>
    /// 商店里从背包选中药水后自动抛物线飞向客人。
    /// 飞行中进入客人判定区即交付；到达飞行时间时强制落到客人判定点并交付，
    /// 保证「选中药水一定送到客人身上」。
    /// </summary>
    public class PotionAutoThrow : MonoBehaviour
    {
        public ShopPotionService service;
        public Vector3 target;
        public float flightTime = 0.65f;
        public float timeout = 3f;

        private float elapsed;
        private bool resolved;

        /// <summary>重新开始一次飞行（同一瓶药被反复自动投掷时必须重置，否则第二次不会结算）。</summary>
        public void Restart(ShopPotionService svc, Vector3 targetPoint, float time)
        {
            service = svc;
            target = targetPoint;
            flightTime = time;
            elapsed = 0f;
            resolved = false;
        }

        private void Update()
        {
            if (resolved) return;

            elapsed += Time.deltaTime;

            if (service != null && service.AcceptsDeliveryAt(transform.position))
            {
                ResolveDeliver();
                return;
            }

            // 保证命中：到时间还没进判定区，直接落到客人判定点再交付。
            if (service != null && elapsed >= flightTime)
            {
                transform.position = target;
                ResolveDeliver();
                return;
            }

            if (elapsed >= timeout || transform.position.y < 0.02f)
            {
                resolved = true;
                ReturnToBag();
            }
        }

        private void ResolveDeliver()
        {
            if (resolved) return;
            resolved = true;

            if (service == null) return;

            // 客人不在等待（刚交付完 / 正在换下一位）→ 药水收回背包，
            // 不能留它在场景里穿模、下坠、最后消失。
            if (service.customer == null || !service.customer.IsWaiting)
            {
                ReturnToBag();
                return;
            }

            var shopBottle = GetComponent<ShopBottle>();
            if (shopBottle != null)
            {
                service.Deliver(shopBottle);
                return;
            }

            var bottle = GetComponent<PotionBottle>();
            service.Deliver(bottle != null ? bottle.Attributes : default(PotionAttributes), bottle, gameObject);
        }

        private void ReturnToBag()
        {
            var shopBottle = GetComponent<ShopBottle>();
            if (service != null && shopBottle != null)
            {
                service.ReturnToBackpack(shopBottle);
                return;
            }

            var bottle = GetComponent<PotionBottle>();
            if (bottle != null) bottle.OnEnterBackpack();
            else gameObject.SetActive(false);
        }
    }
}
