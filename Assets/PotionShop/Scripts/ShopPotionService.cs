using System.Collections.Generic;
using PotionLab;
using PotionLab.UI;
using Unity.XR.PXR;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine;

namespace PotionShop
{
    /// <summary>
    /// 售卖场景主体：把「背包 → 桌面 → 客人 → 动物 → 下一位客人」串起来，
    /// 并负责与 <see cref="ShopSession"/> 同步药水库存。
    ///
    /// 需求对应关系：
    ///  - 打开背包选中药水 → 自动摆到桌面（最多 6 瓶，超了不摆放）；
    ///  - 抓瓶移动，松手在桌面 → 收回背包；
    ///  - 松手在客人身上 → 交付，按药水六维判定满意度并发奖励；
    ///  - 交付后客人模型换成对应动物，动物走掉后再来新客人。
    /// </summary>
    public class ShopPotionService : MonoBehaviour
    {
        public static ShopPotionService Instance { get; private set; }

        [Header("引用")]
        public ShopPotionShelf shelf;
        public ShopCustomer customer;
        public ShopHud hud;
        public Backpack backpack;
        public ShopAnimalCatalog animalCatalog;
        public Transform bottleRoot;
        public PotionBottle bottlePrefab;

        [Header("运行参数")]
        [Tooltip("松手时离客人多近算「交付给药水」：世界 Z 至少到这条线（桌面远端之后）。")]
        public float deliveryMinZ = 1.15f;
        [Tooltip("交付判定的左右宽度（米）。")]
        public float deliveryHalfWidth = 0.62f;
        [Tooltip("交付判定的高度上限（米）。")]
        public float deliveryMaxY = 2.2f;

        private bool restored;

        public int ShelfCount => shelf != null ? shelf.Count : 0;
        public int ShelfCapacity => shelf != null ? shelf.Capacity : 0;
        public bool ShelfIsFull => shelf != null && shelf.IsFull;

        private void Awake()
        {
            Instance = this;
            if (shelf == null) shelf = FindObjectOfType<ShopPotionShelf>();
            if (customer == null) customer = FindObjectOfType<ShopCustomer>();
            if (hud == null) hud = FindObjectOfType<ShopHud>();
            if (backpack == null) backpack = FindObjectOfType<Backpack>();
            if (bottleRoot == null) bottleRoot = transform;

            // 动物目录不在 Awake 里同步加载：Resources 里的目录带着 180 个动物预制体的依赖，
            // 同步加载会把打开商店场景卡住一会儿。改到 Start 之后异步预热（见 PrewarmCatalogCo）。
        }

        private void Start()
        {
            if (customer != null && customer.animalCatalog == null && animalCatalog != null)
                customer.animalCatalog = animalCatalog;
            StartCoroutine(PrewarmCatalogCo());
            // 清掉场景里残留的旧药瓶（可能来自上次测试/异常退出），再按存档重建。
            foreach (var old in FindObjectsOfType<PotionBottle>(true))
                if (old != null) DestroyImmediate(old.gameObject);
            if (shelf != null) shelf.ClearTracking();
            if (backpack != null) backpack.Clear();

            StartCoroutine(RestoreFromSessionCo());
        }

        /// <summary>后台异步加载动物目录：打开场景先不卡，第一次交付前基本已经加载好。</summary>
        private System.Collections.IEnumerator PrewarmCatalogCo()
        {
            yield return new WaitForSecondsRealtime(0.3f);
            if (animalCatalog != null) yield break;
            var request = Resources.LoadAsync<ShopAnimalCatalog>("ShopAnimalCatalog");
            while (request != null && !request.isDone) yield return null;
            if (request == null) yield break;
            animalCatalog = request.asset as ShopAnimalCatalog;
            if (customer != null && customer.animalCatalog == null)
                customer.animalCatalog = animalCatalog;
        }

        private System.Collections.IEnumerator RestoreFromSessionCo()
        {
            yield return null;   // 等场景首帧完成
            if (restored) yield break;
            restored = true;

            ShopSession.EnsureLoaded();

            var shelfRecords = ShopSession.ShelfPotions;
            if (shelfRecords != null)
            {
                for (int i = 0; i < shelfRecords.Count; i++)
                {
                    var record = shelfRecords[i];
                    if (record == null) continue;
                    var bottle = CreateBottle(record.ToAttributes(), record.displayName, false);
                    int slot;
                    if (shelf == null || !shelf.TryPlace(bottle, out slot)) StoreBottleInBackpack(bottle);
                    if ((i & 1) == 1) yield return null;   // 每 2 瓶让出一帧
                }
            }

            var backpackRecords = ShopSession.BackpackPotions;
            if (backpackRecords != null)
            {
                for (int i = 0; i < backpackRecords.Count; i++)
                {
                    var record = backpackRecords[i];
                    if (record == null) continue;
                    var bottle = CreateBottle(record.ToAttributes(), record.displayName, false);
                    StoreBottleInBackpack(bottle);
                    if ((i % 4) == 3) yield return null;   // 每 4 瓶让出一帧
                }
            }

            // 注意：以前首次启动会把背包里的 3 瓶自动挪到柜台展示（FirstRunLoaded）。
            // 但玩家自己在工坊做出来的魔药也会被这样移出背包 → 商店背包里就不显示了。
            // 现在不再自动挪动：所有会话里的药水都留在背包，玩家点药水自动扔给客人。

            SyncSession();
            if (hud != null) hud.Refresh();
        }
        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        // ── 存档 / 恢复 ─────────────────────────────────────────

        /// <summary>场景开始：按会话存档把药水摆回桌面 / 背包。</summary>
        public void RestoreFromSession()
        {
            if (restored) return;
            restored = true;

            ShopSession.EnsureLoaded();

            var shelfRecords = ShopSession.ShelfPotions;
            if (shelfRecords != null)
            {
                for (int i = 0; i < shelfRecords.Count; i++)
                {
                    var record = shelfRecords[i];
                    if (record == null) continue;
                    var bottle = CreateBottle(record.ToAttributes(), record.displayName, false);
                    int slot;
                    if (shelf == null || !shelf.TryPlace(bottle, out slot))
                    {
                        // 没有桌面 / 桌面放不下：退回背包。
                        StoreBottleInBackpack(bottle);
                    }
                }
            }

            var backpackRecords = ShopSession.BackpackPotions;
            if (backpackRecords != null)
            {
                for (int i = 0; i < backpackRecords.Count; i++)
                {
                    var record = backpackRecords[i];
                    if (record == null) continue;
                    var bottle = CreateBottle(record.ToAttributes(), record.displayName, false);
                    StoreBottleInBackpack(bottle);
                }
            }

            // 首次进入：从背包自动摆 3 瓶做展示，避免桌面空着（之后仍按「选中药水才摆放」的规则）。
            // 注意：以前首次启动会把背包里的 3 瓶自动挪到柜台展示（FirstRunLoaded）。
            // 但玩家自己在工坊做出来的魔药也会被这样移出背包 → 商店背包里就不显示了。
            // 现在不再自动挪动：所有会话里的药水都留在背包，玩家点药水自动扔给客人。

            SyncSession();
            if (hud != null) hud.Refresh();
        }

        /// <summary>把场景里的药水状态写回会话（存档）。</summary>
        public void SyncSession()
        {
            var backpackRecords = new List<PotionRecord>();
            if (backpack != null)
            {
                var items = backpack.Items;
                for (int i = 0; i < items.Count; i++)
                {
                    var bottle = items[i] as PotionBottle;
                    if (bottle == null) continue;
                    var rec = PotionRecord.From(bottle.Attributes, bottle.displayName);
                    rec.isNew = bottle.isNew;
                    backpackRecords.Add(rec);
                }
            }

            var shelfRecords = new List<PotionRecord>();
            if (shelf != null)
            {
                var bottles = shelf.Bottles;
                for (int i = 0; i < bottles.Count; i++)
                {
                    if (bottles[i] == null) continue;
                    var rec = PotionRecord.From(bottles[i].Attributes, bottles[i].displayName);
                    rec.isNew = bottles[i].isNew;
                    shelfRecords.Add(rec);
                }
            }

            ShopSession.SetPotionStock(backpackRecords, shelfRecords);
        }

        // ── 生成 / 摆放 ─────────────────────────────────────────

        public PotionBottle CreateBottle(PotionAttributes attributes, string displayName, bool placeOnShelf)
        {
            PotionBottle bottle;
            if (bottlePrefab != null)
            {
                bottle = Instantiate(bottlePrefab, bottleRoot);
            }
            else
            {
                var go = new GameObject("PotionBottle");
                go.transform.SetParent(bottleRoot, false);
                bottle = go.AddComponent<PotionBottle>();
            }

            bottle.name = string.IsNullOrEmpty(displayName) ? "PotionBottle" : displayName;
            bottle.displayName = string.IsNullOrEmpty(displayName)
                ? ShopSession.DescribePotion(attributes)
                : displayName;
            bottle.SetAttributes(attributes);
            bottle.ClearSlot();

            var shopBottle = bottle.GetComponent<ShopBottle>();
            if (shopBottle == null) shopBottle = bottle.gameObject.AddComponent<ShopBottle>();
            shopBottle.service = this;

            if (placeOnShelf) PlaceOnShelf(bottle);
            return bottle;
        }

        /// <summary>背包格子点击接管：自动摆到桌面，超过 6 瓶不摆放。</summary>
        public bool PlaceFromBackpack(PotionBottle bottle)
        {
            if (bottle == null) return false;
            if (shelf == null)
            {
                if (hud != null) hud.ShowHint("场景缺少药水陈列区。");
                return false;
            }

            if (shelf.IsFull)
            {
                if (hud != null)
                    hud.ShowHint($"桌面最多摆放 {shelf.Capacity} 瓶药水，先把桌上的药水交给客人或收回背包。");
                return false;
            }

            if (backpack == null || !backpack.TryTake(bottle))
            {
                if (hud != null) hud.ShowHint("药水不在背包里。");
                return false;
            }

            if (!PlaceOnShelf(bottle))
            {
                StoreBottleInBackpack(bottle);
                return false;
            }

            SyncSession();
            if (hud != null) hud.ShowHint($"已摆放「{bottle.displayName}」（{shelf.Count}/{shelf.Capacity}）");
            return true;
        }

        /// <summary>背包里点药水：直接吸附到左手，跟随手部，甩手抛物线扔向客人。</summary>
        public bool TakeFromBackpackToHand(PotionBottle bottle)
        {
            if (bottle == null || backpack == null || !backpack.TryTake(bottle)) return false;

            bottle.gameObject.SetActive(true);
            if (shelf != null) shelf.Remove(bottle);

            var hand = FindLeftHand();
            if (hand == null)
            {
                StoreBottleInBackpack(bottle);
                if (hud != null) hud.ShowHint("没有检测到左手。");
                return false;
            }

            var grab = bottle.GetComponent<XRGrabInteractable>();
            if (grab != null) grab.enabled = false;
            foreach (var col in bottle.GetComponentsInChildren<Collider>(true))
                col.enabled = false;

            var thrower = bottle.GetComponent<PotionHandThrow>();
            if (thrower == null) thrower = bottle.gameObject.AddComponent<PotionHandThrow>();
            thrower.service = this;
            thrower.Begin(hand);

            SyncSession();
            if (hud != null) hud.ShowHint("药水已到手上：向前甩手，把药水扔给客人。");
            return true;
        }

        /// <summary>商店：背包选中药水 → 立刻关闭背包界面，自动抛物线扔向客人。</summary>
        public bool AutoThrowFromBackpack(PotionBottle bottle)
        {
            if (bottle == null || backpack == null) return false;

            // 客人不在等待（刚交付完 / 正在换下一位）→ 不发射，药水留在背包里。
            if (customer == null || !customer.IsWaiting)
            {
                if (hud != null) hud.ShowHint("现在没有可以接待的客人。");
                return false;
            }

            if (!backpack.TryTake(bottle)) return false;

            bottle.gameObject.SetActive(true);
            // 背包里 OnEnterBackpack 关掉了渲染器/碰撞/抓取，发射前先恢复（否则飞出去是隐形的，收回后也怪）。
            bottle.OnLeaveBackpack();
            if (shelf != null) shelf.Remove(bottle);

            var grab = bottle.GetComponent<XRGrabInteractable>();
            if (grab != null) grab.enabled = false;
            foreach (var col in bottle.GetComponentsInChildren<Collider>(true))
                col.enabled = false;

            var rb = bottle.GetComponent<Rigidbody>();
            if (rb == null) rb = bottle.gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = false;
            rb.useGravity = true;

            Vector3 from = LaunchPoint();
            Vector3 target = customer != null
                ? customer.transform.position + Vector3.up * 1.1f
                : from + Vector3.forward * 1.8f + Vector3.up * 0.6f;

            const float flightTime = 0.65f;
            Vector3 velocity = (target - from) / flightTime;
            velocity.y += 0.5f * Mathf.Abs(Physics.gravity.y) * flightTime;

            bottle.transform.position = from;
            rb.velocity = velocity;

            var fly = bottle.GetComponent<PotionAutoThrow>();
            if (fly == null) fly = bottle.gameObject.AddComponent<PotionAutoThrow>();
            // 重置飞行状态：同一瓶药被收回背包后再点，必须重新计时/结算。
            fly.Restart(this, target, flightTime);

            // 立刻关闭背包界面（主菜单在打开背包时已经收起，这里不再弹回来）。
            CloseBagUi();

            SyncSession();
            if (hud != null) hud.ShowHint("魔药已自动扔向客人。");
            return true;
        }

        private Vector3 LaunchPoint()
        {
            var hand = FindLeftHand();
            if (hand != null && hand.grabPoint != null) return hand.grabPoint.position;

            var cam = Camera.main;
            if (cam != null) return cam.transform.position + cam.transform.forward * 0.35f + Vector3.down * 0.2f;
            return transform.position + Vector3.up * 1.2f;
        }

        private void CloseBagUi()
        {
            var displays = FindObjectsOfType<UIBagDisplay>(true);
            for (int i = 0; i < displays.Length; i++)
            {
                if (displays[i] == null) continue;
                if (displays[i].gameObject.name.Contains("UIBagPage") ||
                    displays[i].gameObject.name.Contains("UISetUpPage"))
                    displays[i].SetOpen(false);
            }
        }

        private HandPokeDriver FindLeftHand()
        {
            var hands = FindObjectsOfType<HandPokeDriver>(true);
            for (int i = 0; i < hands.Length; i++)
                if (hands[i] != null && hands[i].hand == HandType.HandLeft)
                    return hands[i];
            return null;
        }

        private bool PlaceOnShelf(PotionBottle bottle)
        {
            if (bottle == null || shelf == null) return false;

            bottle.OnLeaveBackpack();
            var rb = bottle.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.velocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }

            int slot;
            if (!shelf.TryPlace(bottle, out slot)) return false;
            return true;
        }

        private void StoreBottleInBackpack(PotionBottle bottle)
        {
            if (bottle == null) return;
            bottle.ClearSlot();
            if (backpack != null) backpack.Store(bottle);
            else bottle.OnEnterBackpack();
        }

        // ── 抓取松手后的分流 ────────────────────────────────────

        public void OnBottleReleased(ShopBottle shopBottle)
        {
            if (shopBottle == null || shopBottle.Bottle == null) return;
            var bottle = shopBottle.Bottle;
            var position = bottle.transform.position;

            if (AcceptsDeliveryAt(position))
            {
                Deliver(shopBottle);
                return;
            }

            if (shelf != null && shelf.IsOverTable(position))
            {
                // 从背包拿到手上的药水（没有槽位）松手在柜台上 → 直接摆到空槽；
                // 原本就在柜台上的药水（有槽位）松手在桌面上 → 收回背包，保持"放回"的操作。
                if (!bottle.HasSlot && !shelf.IsFull)
                {
                    int placedSlot;
                    if (shelf.TryPlace(bottle, out placedSlot))
                    {
                        SyncSession();
                        if (hud != null)
                            hud.ShowHint($"已摆放「{bottle.displayName}」（{shelf.Count}/{shelf.Capacity}）");
                        return;
                    }
                }

                ReturnToBackpack(shopBottle);
                return;
            }

            // 松手在空处：回到原槽位，避免药水掉出桌面后消失。
            if (shelf != null && shelf.Contains(bottle))
            {
                int index = shelf.IndexOf(bottle);
                if (index >= 0)
                {
                    var pos = shelf.SlotPosition(index);
                    bottle.transform.position = pos;
                    bottle.SetSlot(pos, index);
                }
                if (hud != null) hud.ShowHint("松手位置无效：药水回到桌面。丢在桌面上会收回背包；朝客人抛出即可交付。");
                return;
            }

            ReturnToBackpack(shopBottle);
        }

        public void ReturnToBackpack(ShopBottle shopBottle)
        {
            if (shopBottle == null || shopBottle.Bottle == null) return;
            var bottle = shopBottle.Bottle;
            if (shelf != null) shelf.Remove(bottle);
            StoreBottleInBackpack(bottle);
            SyncSession();
            if (hud != null) hud.ShowHint("药水已收回背包。");
        }

        /// <summary>交付判定：瓶子松手时是否落在客人身上。</summary>
        public bool AcceptsDeliveryAt(Vector3 worldPosition)
        {
            if (customer == null || !customer.IsWaiting) return false;
            return worldPosition.z >= deliveryMinZ
                && Mathf.Abs(worldPosition.x) <= deliveryHalfWidth
                && worldPosition.y >= 0.05f
                && worldPosition.y <= deliveryMaxY;
        }

        /// <summary>交付一瓶药水：判定满意度、发奖励、触发动物替换。</summary>
        public DemandMatch Deliver(ShopBottle shopBottle)
        {
            if (shopBottle == null || shopBottle.Bottle == null) return default(DemandMatch);
            return Deliver(shopBottle.Bottle.Attributes, shopBottle.Bottle, shopBottle.gameObject);
        }

        public DemandMatch Deliver(PotionAttributes attributes, PotionBottle bottle = null, GameObject bottleObject = null)
        {
            if (customer == null || !customer.IsWaiting)
            {
                if (hud != null) hud.ShowHint("现在没有可以接待的客人。");
                return default(DemandMatch);
            }

            if (bottle != null && shelf != null) shelf.Remove(bottle);

            var match = customer.AcceptPotion(attributes);
            if (bottle != null) bottle.ClearSlot();

            if (bottleObject != null) Destroy(bottleObject);
            else if (bottle != null) Destroy(bottle.gameObject);

            SyncSession();
            if (hud != null) hud.ShowDelivery(match);
            return match;
        }

        /// <summary>调试 / 自动测试入口：直接交付一组属性（不经过抓取）。</summary>
        public DemandMatch SimulateDeliver(PotionAttributes attributes)
        {
            return Deliver(attributes, null, null);
        }
    }
}
