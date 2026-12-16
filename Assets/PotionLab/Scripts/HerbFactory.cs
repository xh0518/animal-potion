using UnityEngine;

namespace PotionLab
{
    /// <summary>
    /// 按草药 id 在运行时装配一个可交互的素材（<see cref="IngredientItem"/>）。
    /// 六维自动取 <see cref="HerbAttributeDatabase"/>：<c>Base</c> = 初始六维，<c>Cap</c> = 研磨后六维。
    ///
    /// 这样游戏里不需要为 20 株草药各做一份手配预制体：
    /// <code>
    /// var item = HerbFactory.CreateHerb("H19", herbVisualPrefab, tableTransform, new Vector3(0, 0.02f, 0));
    /// </code>
    /// </summary>
    public static class HerbFactory
    {
        /// <summary>按 id 创建；找不到数据时返回 null。</summary>
        public static IngredientItem CreateHerb(string herbId, GameObject visualPrefab, Transform parent, Vector3 localPosition)
        {
            var entry = HerbAttributeDatabase.Get(herbId);
            if (entry == null)
            {
                Debug.LogWarning("[HerbFactory] 未知草药 id: " + herbId);
                return null;
            }
            return CreateHerb(entry, visualPrefab, parent, localPosition);
        }

        public static IngredientItem CreateHerb(HerbAttributeDatabase.HerbEntry entry, GameObject visualPrefab, Transform parent, Vector3 localPosition)
        {
            if (entry == null) return null;

            var root = new GameObject("Herb_" + entry.id);
            if (parent != null) root.transform.SetParent(parent, false);
            root.transform.localPosition = localPosition;
            root.transform.localRotation = Quaternion.identity;

            // 优先用 20 株草药各自的「成熟 / 材质球 / 研磨」模型；没有目录时才退回通用预制体。
            var catalog = HerbCatalog.Load();
            var catalogEntry = catalog != null ? catalog.Get(entry.id) : null;
            var models = catalogEntry != null ? catalogEntry.models : null;

            var visual = SpawnVisual(models != null && models.mature != null ? models.mature : visualPrefab,
                root.transform, "HerbVisual");
            var ball = SpawnVisual(models != null ? models.ball : null, root.transform, "BallVisual", false);
            var grind = SpawnVisual(models != null ? models.grind : null, root.transform, "GrindVisual", false);

            EnsureCollider(root, visual);

            var item = root.AddComponent<IngredientItem>();
            item.displayName = entry.nameZh;
            item.herbId = entry.id;
            item.Base = entry.InitialAttributes;
            item.Cap = entry.GroundAttributes;
            item.Current = item.Base.Clone();
            item.herbVisual = visual;
            item.ballVisual = ball;
            item.grindVisual = grind;

            return item;
        }

        /// <summary>生成纯视觉子物体（去掉碰撞体，抓取用根节点上的 BoxCollider）。</summary>
        private static GameObject SpawnVisual(GameObject prefab, Transform parent, string name, bool active = true)
        {
            if (prefab == null) return null;
            var visual = Object.Instantiate(prefab, parent);
            visual.name = name;
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            visual.transform.localScale = Vector3.one;
            foreach (var collider in visual.GetComponentsInChildren<Collider>(true)) Object.Destroy(collider);
            visual.SetActive(active);
            return visual;
        }

        /// <summary>按档位批量生成（普通 / 优秀 / 精英 / 传说）。</summary>
        public static int CreateByTier(string tierNameZh, GameObject visualPrefab, Transform parent, Vector3 origin, float spacing)
        {
            var list = HerbAttributeDatabase.GetByTier(tierNameZh);
            for (int i = 0; i < list.Count; i++)
            {
                CreateHerb(list[i], visualPrefab, parent, origin + new Vector3(spacing * i, 0f, 0f));
            }
            return list.Count;
        }

        /// <summary>XR 抓取需要一个碰撞体；没有现成的就按可视模型包围盒拟合一个。</summary>
        private static void EnsureCollider(GameObject root, GameObject visual)
        {
            if (root.GetComponentInChildren<Collider>() != null) return;

            var box = root.AddComponent<BoxCollider>();
            if (visual == null)
            {
                box.size = Vector3.one * 0.05f;
                return;
            }

            var renderers = visual.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
            {
                box.size = Vector3.one * 0.05f;
                return;
            }

            var bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);

            var t = root.transform;
            var scale = t.lossyScale;
            box.center = t.InverseTransformPoint(bounds.center);
            box.size = new Vector3(
                bounds.size.x / Mathf.Max(scale.x, 1e-5f),
                bounds.size.y / Mathf.Max(scale.y, 1e-5f),
                bounds.size.z / Mathf.Max(scale.z, 1e-5f));
            // 水平方向只比模型略大一点点（0.13m，原来 0.24m 会互相顶开桌面上的相邻草药）；
            // 竖直方向贴合模型高度 —— 碰撞盒顶面 = 模型顶面，堆叠时不会比模型高出一截而悬空。
            const float minHorizontalWorld = 0.13f;
            box.size = new Vector3(
                Mathf.Max(box.size.x, minHorizontalWorld / Mathf.Max(Mathf.Abs(scale.x), 1e-5f)),
                box.size.y,
                Mathf.Max(box.size.z, minHorizontalWorld / Mathf.Max(Mathf.Abs(scale.z), 1e-5f)));
        }
    }
}
