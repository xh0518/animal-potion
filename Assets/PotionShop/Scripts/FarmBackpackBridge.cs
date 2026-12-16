using PotionLab;
using PotionLab.UI;
using UnityEngine;

namespace PotionShop
{
    /// <summary>
    /// 种植园的背包格子接管：点击素材（草药 / 药泥 / 素材球）或魔药 → 打开图鉴详情。
    /// 素材用 ui_handbookdetails_1（plantBg），魔药用 ui_handbookdetails_5（potionBg）。
    /// </summary>
    public class FarmBackpackBridge : MonoBehaviour, IBackpackSlotSink
    {
        public static FarmBackpackBridge Ensure()
        {
            var existing = FindObjectOfType<FarmBackpackBridge>(true);
            if (existing != null) return existing;
            var go = new GameObject("FarmBackpackBridge");
            return go.AddComponent<FarmBackpackBridge>();
        }

        public bool TryHandleSlotClick(Backpack backpack, IStorable item)
        {
            if (item == null) return false;
            if (!(item is IngredientItem) && !(item is PotionBottle)) return false;

            var detail = UIHandbookDetailView.Instance;
            if (detail == null) detail = FindObjectOfType<UIHandbookDetailView>(true);
            if (detail == null) return false;

            detail.ShowItem(item);
            return true;
        }
    }
}
