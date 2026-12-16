using PotionLab;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace PotionShop
{
    /// <summary>
    /// 魔药工坊的背包取用桥：
    ///  - 背包里的绒球草（H01）**只占一格、数量显示 ∞**（infiniteCount）；
    ///  - 点击 / 徒手取出时在研磨区桌面生成一株新的，背包里那一格不减少；
    ///  - 电脑端 / 无手控时放到研磨区桌面（<see cref="spotOffsets"/> 的槽位上，避开已有素材）。
    ///
    /// 取出后的草药是普通可抓取素材：抓起来拖动 / 丢到桌面都会留在桌面
    /// （<see cref="IngredientItem.returnToBackpackWhenResting"/> 默认关闭），掉出桌面才回背包。
    /// 由 <see cref="ShopSceneFlow"/> 在进入 BasicScene 时自动挂上。
    /// </summary>
    public class LabBackpackBridge : MonoBehaviour, IBackpackSlotSink, IBackpackSlotSinkHandTake
    {
        public const string StarterHerbId = "H01";

        [Tooltip("背包里的绒球草数量显示 ∞（只占一格）")]
        public bool infinitePuffball = true;

        [Header("研磨区桌面槽位（相对研磨钵的世界偏移）")]
        public Vector3[] spotOffsets =
        {
            new Vector3(0.20f, -0.02f, -0.14f),
            new Vector3(0.20f, -0.02f, 0.00f),
            new Vector3(0.20f, -0.02f, 0.14f),
            new Vector3(0.20f, -0.02f, 0.28f),
            new Vector3(0.20f, -0.02f, 0.42f),
            new Vector3(0.20f, -0.02f, 0.56f),
        };

        [Tooltip("槽位被占用时的检测半径。")]
        public float spotRadius = 0.055f;

        public static LabBackpackBridge Ensure()
        {
            var existing = FindObjectOfType<LabBackpackBridge>();
            if (existing != null) return existing;
            var go = new GameObject("LabBackpackBridge");
            return go.AddComponent<LabBackpackBridge>();
        }

        private void Start()
        {
            var panel = FindObjectOfType<BackpackPanel>();
            if (panel != null) panel.slotSink = this;

            var backpack = FindObjectOfType<Backpack>();
            if (backpack == null) return;

            EnsureInfiniteHerb(backpack);
        }

        // ── 点击背包 → 出现在研磨区桌面 ─────────────────────────

        public bool TryHandleSlotClick(Backpack backpack, IStorable item) =>
            TryHandleSlotClick(backpack, item, null, null);

        public bool TryHandleSlotClick(Backpack backpack, IStorable item,
            IXRSelectInteractor interactor, SelectEnterEventArgs args)
        {
            // 魔药：在工坊里点击背包中的魔药 → 打开魔药图鉴详情（Image_bg = ui_handbookdetails_5）。
            if (item is PotionBottle)
            {
                var detail = PotionLab.UI.UIHandbookDetailView.Instance;
                if (detail == null) detail = FindObjectOfType<PotionLab.UI.UIHandbookDetailView>(true);
                if (detail != null)
                {
                    detail.ShowItem(item);
                    return true;
                }
                return false;
            }

            var herb = item as IngredientItem;
            if (herb == null) return false; // 其他道具走默认取出逻辑

            // 绒球草：不消耗背包里的那一格，生成一株新的（背包数量保持 ∞）。
            if (herb.infiniteCount)
            {
                var spawned = HerbFactory.CreateHerb(StarterHerbId, null, null, Vector3.zero);
                if (spawned == null) return true;
                Vector3 spawnSpot = FindFreeSpot();
                if (!BackpackHandTake.TryTake(spawned, interactor, args))
                {
                spawned.SpawnAt(TablePlacement(spawned, spawnSpot));
                    spawned.transform.rotation = Quaternion.identity;
                }

                Debug.Log("[LabBackpack] 取出无限绒球草 → " +
                          (interactor is HandPokeInteractor ? "手上" : "研磨区桌面") +
                          "（背包仍 1 格 ∞）");
                return true;
            }

            if (backpack == null || !backpack.TryTake(herb)) return false;

            // 徒手：直接吸附到点击的那只手；否则退回旧行为，放到研磨区桌面。
            if (!BackpackHandTake.TryTake(herb, interactor, args))
            {
                Vector3 spot = FindFreeSpot();
                herb.SpawnAt(TablePlacement(herb, spot));
                herb.transform.rotation = Quaternion.identity;
            }

            EnsureInfiniteHerb(backpack);

            Debug.Log($"[LabBackpack] 取出「{herb.DisplayName}」→ " +
                      (interactor is HandPokeInteractor ? "手上" : "研磨区桌面") +
                      $"（背包仍 {CountHerbs(backpack)} 株）");
            return true;
        }

        private Vector3 FindFreeSpot()
        {
            var anchor = MortarAnchor();
            for (int i = 0; i < spotOffsets.Length; i++)
            {
                Vector3 pos = anchor + spotOffsets[i];
                if (!SpotOccupied(pos)) return pos;
            }
            // 全占满：放到第一个槽位，物理会把它们挤开。
            return anchor + spotOffsets[0];
        }

        /// <summary>在桌面（或已有素材顶部）直接摆正，不靠从空中落下；多了就往上叠。</summary>
        private Vector3 TablePlacement(IngredientItem item, Vector3 spot)
        {
            float topY = spot.y;
            if (Physics.Raycast(new Vector3(spot.x, spot.y + 0.8f, spot.z), Vector3.down, out RaycastHit hit, 2.5f, ~0, QueryTriggerInteraction.Ignore))
                topY = hit.point.y;

            // 同一 XZ 上已有素材：叠在它们顶上（金字塔式）。
            // 用「可视模型的顶部」而不是碰撞盒顶部：碰撞盒水平方向有 0.24m 的最小放大、
            // 竖直方向也偶尔会被动画/缩放带偏，按碰撞盒顶面摆会让上面那株悬空。
            var items = FindObjectsOfType<IngredientItem>();
            for (int i = 0; i < items.Length; i++)
            {
                var other = items[i];
                if (other == null || other == item || !other.gameObject.activeInHierarchy) continue;
                Vector3 d = other.transform.position - spot;
                // 只有「同一槽位」（叠放兜底）才往上叠；相邻槽位（间距 ~0.14）是平放，不能互相叠。
                if (d.x * d.x + d.z * d.z > spotRadius * spotRadius) continue;
                bool otherHas = false;
                Bounds otherBounds = default;
                var otherRenderers = other.GetComponentsInChildren<Renderer>(true);
                for (int r = 0; r < otherRenderers.Length; r++)
                {
                    var rr = otherRenderers[r];
                    if (rr == null || !rr.enabled || !rr.gameObject.activeInHierarchy) continue;
                    if (rr is ParticleSystemRenderer) continue;
                    if (!otherHas) { otherBounds = rr.bounds; otherHas = true; }
                    else otherBounds.Encapsulate(rr.bounds);
                }
                if (otherHas)
                {
                    topY = Mathf.Max(topY, otherBounds.max.y + 0.002f);
                }
                else
                {
                    var c = other.GetComponent<Collider>();
                    if (c != null) topY = Mathf.Max(topY, c.bounds.max.y);
                }
            }

            // 让可视模型的底部正好贴在 topY 上
            var renderers = item.GetComponentsInChildren<Renderer>(true);
            bool has = false;
            Bounds b = default;
            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (r is ParticleSystemRenderer) continue;
                if (!has) { b = r.bounds; has = true; } else b.Encapsulate(r.bounds);
            }
            float rootToBottom = has ? item.transform.position.y - b.min.y : 0.1f;
            return new Vector3(spot.x, topY + rootToBottom + 0.004f, spot.z);
        }

        private Vector3 MortarAnchor()
        {
            var manager = PotionLabManager.Instance;
            if (manager != null && manager.Mortar != null)
                return manager.Mortar.transform.position;

            var mortar = FindObjectOfType<MortarStation>();
            if (mortar != null) return mortar.transform.position;

            return transform.position + new Vector3(0.6f, 0.8f, 0.5f);
        }

        private bool SpotOccupied(Vector3 pos)
        {
            // 只看水平位置：药草放在桌面上时高度在 y≈0.85，不能再用 y=0.70 的球去测。
            var items = FindObjectsOfType<IngredientItem>();
            for (int i = 0; i < items.Length; i++)
            {
                var other = items[i];
                if (other == null || !other.gameObject.activeInHierarchy) continue;
                Vector3 d = other.transform.position - pos;
                if (d.x * d.x + d.z * d.z < spotRadius * spotRadius) return true;
            }

            return false;
        }

        // ── 绒球草供应 ──────────────────────────────────────────

        private static int CountHerbs(Backpack backpack)
        {
            int count = 0;
            var items = backpack.Items;
            for (int i = 0; i < items.Count; i++)
                if (items[i] is IngredientItem) count++;
            return count;
        }

        /// <summary>保证背包里有一格无限绒球草（H01，infiniteCount=true，数量显示 ∞）。</summary>
        private void EnsureInfiniteHerb(Backpack backpack)
        {
            if (backpack == null) return;

            IngredientItem existing = null;
            var items = backpack.Items;
            for (int i = 0; i < items.Count; i++)
            {
                var herb = items[i] as IngredientItem;
                if (herb != null && herb.herbId == StarterHerbId) { existing = herb; break; }
            }

            if (existing != null)
            {
                existing.infiniteCount = infinitePuffball;
                if (!existing.gameObject.activeSelf) existing.gameObject.SetActive(true);
                return;
            }

            var item = HerbFactory.CreateHerb(StarterHerbId, null, null, Vector3.zero);
            if (item == null) return;
            item.name = "Puffball_Infinite";
            item.infiniteCount = infinitePuffball;
            item.gameObject.SetActive(true);
            backpack.Store(item);
            Debug.Log("[LabBackpack] 背包放入无限绒球草（1 格，数量 ∞）");
        }
    }
}
