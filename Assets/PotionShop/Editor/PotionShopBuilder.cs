using UnityEditor;

namespace PotionShop.Editor
{
    /// <summary>
    /// 兼容旧菜单入口：真正的搭建逻辑在 <see cref="ShopSceneBuilder"/>。
    /// </summary>
    public static class PotionShopBuilder
    {
        [MenuItem("PotionShop/搭建售卖场景（旧入口）", false, 2)]
        public static void Build()
        {
            ShopSceneBuilder.Build();
        }
    }
}
