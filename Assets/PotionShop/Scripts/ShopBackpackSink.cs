using PotionLab;
using UnityEngine;

namespace PotionShop
{
    /// <summary>
    /// 售卖场景的背包格子接管：药水不再自动摆到桌面，而是像工坊一样
    /// 由 <see cref="BackpackPanel"/> 的默认逻辑「取到手上」，再由玩家放到柜台或交给客人。
    /// 这里保留空实现，避免旧场景里的引用丢失。
    /// </summary>
    public class ShopBackpackSink : MonoBehaviour, IBackpackSlotSink
    {
        public ShopPotionService service;

        public bool TryHandleSlotClick(Backpack backpack, IStorable item)
        {
            // 去掉柜台后：点药水直接吸附到左手，跟随手部，甩手扔向客人。
            var bottle = item as PotionBottle;
            if (bottle == null) return false;

            if (service == null) service = ShopPotionService.Instance;
            if (service == null) return false;

            return service.AutoThrowFromBackpack(bottle);
        }
    }
}
