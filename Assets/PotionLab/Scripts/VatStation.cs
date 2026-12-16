using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PotionLab
{
    /// <summary>
    /// 整合缸体（静态、不可移动、带物理碰撞）。容量 3，上 2/3 为容量指示。
    /// 投入素材球 / 未研磨素材累加确定属性（黄）；满则弹开；清空不返还背包。
    /// </summary>
    public class VatStation : MonoBehaviour
    {
        public const int Capacity = 3;

        public PotionAttributes ConfirmedAttributes = new PotionAttributes();
        public int Count => contents.Count;
        public bool IsFull => Count >= Capacity;

        private readonly List<PotionAttributes> contents = new List<PotionAttributes>();
        private readonly List<IngredientItem> items = new List<IngredientItem>();
        private Renderer[] badgeRenderers;

        [Header("容量指示（Magic 预制件）")]
        public GameObject badgePrefab;
        [Tooltip("场景里手动摆放的 Magic 实例；指定后不再运行时生成")]
        public GameObject badgeRoot;
        private Image[] badgeBlacks;
        private Image[] badgeLights;

        private void Awake()
        {
            BuildBadge();
            UpdateBadge();
        }

        private void OnTriggerEnter(Collider other) => TryAccept(other, true);

        /// <summary>
        /// 与研磨钵同理：拖拽中的素材状态是 Held，Enter 事件会被丢弃，
        /// 松手后已身处缸口触发盒内不会再触发 Enter，用 Stay 兜底。
        /// </summary>
        private void OnTriggerStay(Collider other) => TryAccept(other, false);

        private void TryAccept(Collider other, bool allowBounce)
        {
            var item = other.GetComponentInParent<IngredientItem>();
            if (item == null || item.State != IngredientState.InFlight) return;
            if (IsFull)
            {
                // 满缸只在进入时弹开，Stay 阶段不再重复施加冲量。
                if (allowBounce) Bounce(item);
                return;
            }
            Accept(item);
        }

        private void Accept(IngredientItem item)
        {
            contents.Add(item.Current.Clone());
            items.Add(item);
            ConfirmedAttributes.Add(item.Current);
            ConfirmedAttributes.ClampAll();
            item.EnterVat();
            UpdateBadge();
        }

        private void Bounce(IngredientItem item)
        {
            var rb = item.Body;
            if (rb == null) return;
            Vector3 away = item.transform.position - transform.position;
            away.y = Mathf.Abs(away.y) + 0.5f;
            rb.velocity = away.normalized * 2.2f;
        }

        /// <summary>清空缸体。被消耗的材料不回背包，直接移除。</summary>
        public void ClearContents()
        {
            foreach (var it in items) if (it != null) Destroy(it.gameObject);
            items.Clear();
            contents.Clear();
            ConfirmedAttributes = new PotionAttributes();
            UpdateBadge();
        }

        private void BuildBadge()
        {
            // 场景里手动摆放的 Magic 实例优先（用户可直接在场景里调位置）
            if (badgeRoot != null)
            {
                CollectBadgeImages(badgeRoot);
                UpdateBadge();
                return;
            }
            if (badgePrefab != null)
            {
                // 用 Magic 预制件：3 个 Image_black 表示还需投入的数量，
                // 投满一格后点亮对应位置下方的 Image_light。
                var inst = Instantiate(badgePrefab, transform);
                inst.name = "MagicBadge";
                inst.transform.localPosition = new Vector3(0f, 0.26f, 0f);
                inst.transform.localRotation = Quaternion.identity;
                inst.transform.localScale = Vector3.one * 0.45f;
                var badgeCanvas = inst.GetComponentInChildren<Canvas>(true);
                if (badgeCanvas != null) badgeCanvas.worldCamera = Camera.main;
                CollectBadgeImages(inst);
                UpdateBadge();
                return;
            }

            badgeRenderers = new Renderer[Capacity];
            var root = new GameObject("CapacityBadge");
            root.transform.SetParent(transform, false);
            root.transform.localPosition = new Vector3(0f, 0.26f, 0f);
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            for (int i = 0; i < Capacity; i++)
            {
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.name = "Slot" + i;
                var c = cube.GetComponent<Collider>();
                if (c != null) Destroy(c);
                cube.transform.SetParent(root.transform, false);
                cube.transform.localPosition = new Vector3((i - 1) * 0.06f, 0f, 0f);
                cube.transform.localScale = Vector3.one * 0.035f;
                var r = cube.GetComponent<Renderer>();
                if (shader != null) r.material = new Material(shader);
                badgeRenderers[i] = r;
            }
        }

        private void CollectBadgeImages(GameObject root)
        {
            badgeBlacks = new Image[Capacity];
            badgeLights = new Image[Capacity];
            int bi = 0, li = 0;
            foreach (var img in root.GetComponentsInChildren<Image>(true))
            {
                if (img.name.StartsWith("Image_black")) { if (bi < Capacity) badgeBlacks[bi++] = img; }
                else if (img.name == "Image_light") { if (li < Capacity) badgeLights[li++] = img; }
            }
        }

        private void UpdateBadge()
        {
            if (badgeLights != null && badgeLights.Length > 0 && badgeLights[0] != null)
            {
                for (int i = 0; i < Capacity; i++)
                {
                    if (badgeBlacks[i] != null) badgeBlacks[i].enabled = i >= Count;
                    if (badgeLights[i] != null) badgeLights[i].enabled = i < Count;
                }
                return;
            }
            if (badgeRenderers == null) return;
            for (int i = 0; i < Capacity; i++)
            {
                if (badgeRenderers[i] == null) continue;
                badgeRenderers[i].material.color = i < Count
                    ? new Color(0.95f, 0.62f, 0.16f)
                    : new Color(0.35f, 0.35f, 0.4f);
            }
        }
    }
}