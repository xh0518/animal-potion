using PotionLab;
using UnityEngine;

namespace PotionShop
{
    /// <summary>
    /// 种植场景的持久背包：收获的草药写进 <see cref="ShopSession.LabHerbs"/>，
    /// 同时放进一个场景里的 <see cref="Backpack"/>，让新背包 UI 能看到。
    /// 切场景后由会话恢复，和工坊背包使用同一份草药记录。
    /// </summary>
    public static class FarmBagSync
    {
        private static Backpack bag;
        private static bool populated;

        public static Backpack Ensure()
        {
            if (bag == null)
            {
                bag = Object.FindObjectOfType<Backpack>(true);
                if (bag == null)
                {
                    var go = new GameObject("FarmBag");
                    bag = go.AddComponent<Backpack>();
                }
                populated = false;
            }

            if (!populated)
            {
                populated = true;
                var ids = ShopSession.LabHerbs;
                for (int i = 0; i < ids.Count; i++)
                {
                    if (ids[i] == InfiniteHerbId) continue;   // 绒球草只显示无限格那一格
                    AddItem(ids[i]);
                }
                EnsureInfiniteHerb(bag);
            }

            return bag;
        }

        public const string InfiniteHerbId = "H01";

        /// <summary>背包里固定放一格无限绒球草（数量和工坊一致，显示 ∞）。</summary>
        private static void EnsureInfiniteHerb(Backpack backpack)
        {
            if (backpack == null) return;

            IngredientItem existing = null;
            var items = backpack.Items;
            for (int i = 0; i < items.Count; i++)
            {
                var herb = items[i] as IngredientItem;
                if (herb != null && herb.herbId == InfiniteHerbId) { existing = herb; break; }
            }

            if (existing != null)
            {
                existing.infiniteCount = true;
                if (!existing.gameObject.activeSelf) existing.gameObject.SetActive(true);
                return;
            }

            var item = HerbFactory.CreateHerb(InfiniteHerbId, null, null, Vector3.zero);
            if (item == null) return;
            item.name = "Puffball_Infinite";
            item.infiniteCount = true;
            item.gameObject.SetActive(true);
            backpack.Store(item);
        }

        /// <summary>收获一株草药：写会话 + 放进背包。</summary>
        public static void Add(string herbId)
        {
            if (string.IsNullOrEmpty(herbId)) return;

            var backpack = Ensure();
            if (herbId == InfiniteHerbId)
            {
                // 绒球草已经是无限格，收获它不再重复占格 / 记进草药列表。
                EnsureInfiniteHerb(backpack);
                ShopSession.SaveNow();
                return;
            }
            bool existed = ShopSession.LabHerbs != null && ShopSession.LabHerbs.Contains(herbId);
            AddItem(herbId);
            if (!existed) ShopSession.LabHerbs.Add(herbId);
            // 新收录进背包的植物：背包按钮 + 该植物格子亮红点（只在种植场景显示）。
            if (!existed) ShopSession.MarkBagHerbNew(herbId);
            ShopSession.SaveNow();
        }

        private static void AddItem(string herbId)
        {
            if (bag == null || string.IsNullOrEmpty(herbId)) return;
            var item = HerbFactory.CreateHerb(herbId, null, bag.transform, Vector3.zero);
            if (item == null) return;
            item.gameObject.SetActive(true);
            bag.Store(item);
        }
    }
}
