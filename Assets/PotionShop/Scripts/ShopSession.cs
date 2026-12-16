using System;
using System.Collections.Generic;
using System.Globalization;
using PotionLab;
using UnityEngine;

namespace PotionShop
{
    /// <summary>存档用的一瓶药水（六维 + 显示名 + 道具表格里的魔药 id + 品质）。</summary>
    [Serializable]
    public class PotionRecord
    {
        public float[] values = new float[PotionAttributes.AxisCount];
        public string displayName;
        [Tooltip("道具表格（ItemTable）里最近匹配的魔药定义 id，空表示旧存档。")]
        public string itemId;
        [Tooltip("品质 1–5（按六维总和自动计算）。")]
        public int quality = 1;
        [Tooltip("新制作、还没在背包里点开看过的魔药（红点用）。")]
        public bool isNew;

        public static PotionRecord From(PotionAttributes attributes, string name = null)
        {
            var record = new PotionRecord();
            if (attributes != null) Array.Copy(attributes.Values, record.values, PotionAttributes.AxisCount);
            record.displayName = string.IsNullOrEmpty(name)
                ? ShopSession.DescribePotion(attributes)
                : name;
            record.quality = PotionQuality.Of(attributes);

            var table = ItemTable.Load();
            var def = table != null ? table.MatchPotion(attributes) : null;
            record.itemId = def != null ? def.id : null;
            return record;
        }

        public PotionAttributes ToAttributes()
        {
            var attributes = new PotionAttributes();
            if (values != null)
            {
                for (int i = 0; i < PotionAttributes.AxisCount && i < values.Length; i++)
                    attributes[i] = values[i];
            }
            return attributes;
        }
    }

    [Serializable]
    public class ShopSessionSave
    {
        public int version = 1;
        public int coins;
        public int seeds;
        public int herbs;
        public int satisfied;
        public int normal;
        public int disappointed;
        public int delivered;
        public List<PotionRecord> backpackPotions = new List<PotionRecord>();
        public List<PotionRecord> shelfPotions = new List<PotionRecord>();
        [Tooltip("旧版本新存档里塞的 7 瓶测试魔药是否已清理（只清一次）")]
        public bool starterPotionsCleared;

        [Tooltip("魔药工坊背包里的草药 id（H01..H20），离开工坊时同步，回来时还原。")]
        public List<string> labHerbs = new List<string>();

        [Tooltip("已解锁的动物图鉴 id（ShopAnimalCatalog 里的 id）。")]
        public List<string> unlockedAnimals = new List<string>();

        [Tooltip("已解锁的植物图鉴 id（H01..H20）；只在成熟收割时记录。")]
        public List<string> unlockedHerbs = new List<string>();

        [Tooltip("背包里新收录、还没点开看过的植物 id（种植场景红点）。")]
        public List<string> newBagHerbs = new List<string>();

        [Tooltip("新解锁、还没点开看过的植物图鉴 id（种植场景红点）。")]
        public List<string> newCodexHerbs = new List<string>();

        [Tooltip("主菜单「背包」按钮上的红点（打开背包后清除）。")]
        public bool newBagButton;

        [Tooltip("主菜单「图鉴」按钮上的红点（打开图鉴后清除）。")]
        public bool newCodexButton;

        [Tooltip("主菜单「背包」按钮上的魔药红点（工坊制作新魔药时亮起，打开背包后清除）。")]
        public bool newPotionButton;

        [Tooltip("新解锁、还没点开看过的动物图鉴 id（商店场景红点）。")]
        public List<string> newCodexAnimals = new List<string>();

        [Tooltip("主菜单「图鉴」按钮上的动物红点（商店解锁新动物时亮起，打开图鉴后清除）。")]
        public bool newCodexAnimalButton;
    }

    /// <summary>
    /// 三个场景（魔药工坊 BasicScene / 种植园 FarmScene / 魔药商店 PotionShopScene）
    /// 共用的会话数据：金币、种子、草药、满意度统计，以及药水库存。
    ///
    /// 数据落到 PlayerPrefs，切场景不丢；<see cref="ShopSceneFlow"/> 负责在场景加载 / 卸载时
    /// 把场景里的药瓶同步进 / 出这里的库存，实现「作坊做药 → 商店上架」的串联。
    /// </summary>
    public static class ShopSession
    {
        public const string PrefsKey = "PotionShop.Session.v1";

        private static ShopSessionSave save;
        private static bool loaded;

        /// <summary>本次加载是否来自「从未玩过」的首次启动（用于给柜台自动摆几瓶展示药水）。</summary>
        public static bool FirstRunLoaded { get; private set; }

        /// <summary>金币、种子、草药或满意度变化时触发（HUD 用）。</summary>
        public static event Action OnChanged;

        public static ShopSessionSave Save
        {
            get
            {
                EnsureLoaded();
                return save;
            }
        }

        public static int Coins => Save.coins;
        public static int Seeds => Save.seeds;
        public static int Herbs => Save.herbs;
        public static int SatisfiedCount => Save.satisfied;
        public static int NormalCount => Save.normal;
        public static int DisappointedCount => Save.disappointed;
        public static int DeliveredCount => Save.delivered;

        public static List<PotionRecord> BackpackPotions => Save.backpackPotions;
        public static List<PotionRecord> ShelfPotions => Save.shelfPotions;

        /// <summary>魔药工坊背包里的草药 id（与农田的草药数量分开记账）。</summary>
        public static List<string> LabHerbs => Save.labHerbs;

        /// <summary>离开 / 回到魔药工坊时同步背包草药。</summary>
        public static void SetLabHerbs(IEnumerable<string> herbIds)
        {
            Save.labHerbs = herbIds != null ? new List<string>(herbIds) : new List<string>();
            SaveNow();
        }

        // ── 动物图鉴 ────────────────────────────────────────────

        /// <summary>已解锁的动物 id（图鉴）。</summary>
        public static List<string> UnlockedAnimals => Save.unlockedAnimals;

        public static int UnlockedAnimalCount => Save.unlockedAnimals != null ? Save.unlockedAnimals.Count : 0;

        /// <summary>
        /// 首次解锁一只动物图鉴时才返回 true，并亮图鉴红点；
        /// 重复获得（已解锁）直接返回 false，不触发红点。交付时用这个。
        /// </summary>
        public static bool UnlockAnimalAndMarkNew(string animalId)
        {
            if (!TryUnlockAnimal(animalId)) return false;
            MarkCodexAnimalNew(animalId);
            return true;
        }

        public static bool IsAnimalUnlocked(string animalId)
        {
            return !string.IsNullOrEmpty(animalId) && Save.unlockedAnimals != null
                   && Save.unlockedAnimals.Contains(animalId);
        }

        /// <summary>解锁一只新动物；返回 true 表示这次是首次解锁（用来弹「解锁新图鉴」）。</summary>
        public static bool TryUnlockAnimal(string animalId)
        {
            if (string.IsNullOrEmpty(animalId)) return false;
            if (Save.unlockedAnimals == null) Save.unlockedAnimals = new List<string>();
            if (Save.unlockedAnimals.Contains(animalId)) return false;

            Save.unlockedAnimals.Add(animalId);
            SaveNow();
            return true;
        }

        // ── 植物图鉴（只统计成熟） ───────────────────────────────

        public static List<string> UnlockedHerbs => Save.unlockedHerbs;

        public static int UnlockedHerbCount => Save.unlockedHerbs != null ? Save.unlockedHerbs.Count : 0;

        /// <summary>
        /// 首次解锁一株植物图鉴时才返回 true，并亮图鉴红点；
        /// 重复获得（已解锁）直接返回 false，不触发红点。收获时用这个。
        /// </summary>
        public static bool UnlockHerbAndMarkNew(string herbId)
        {
            if (!TryUnlockHerb(herbId)) return false;
            MarkCodexHerbNew(herbId);
            return true;
        }

        public static bool IsHerbUnlocked(string herbId)
        {
            return !string.IsNullOrEmpty(herbId) && Save.unlockedHerbs != null
                   && Save.unlockedHerbs.Contains(herbId);
        }

        /// <summary>记录一株成熟草药进图鉴；返回 true 表示首次解锁。</summary>
        public static bool TryUnlockHerb(string herbId)
        {
            if (string.IsNullOrEmpty(herbId)) return false;
            if (Save.unlockedHerbs == null) Save.unlockedHerbs = new List<string>();
            if (Save.unlockedHerbs.Contains(herbId)) return false;

            Save.unlockedHerbs.Add(herbId);
            SaveNow();
            return true;
        }

        // ── 种植场景红点（新收录的植物 / 新解锁的植物图鉴） ─────

        /// <summary>主菜单「背包」按钮是否需要红点（还有没看过的植物）。</summary>
        public static bool HasNewBagButton => Save.newBagHerbs != null && Save.newBagHerbs.Count > 0;

        /// <summary>主菜单「图鉴」按钮是否需要红点（还有没看过的植物图鉴）。</summary>
        public static bool HasNewCodexButton => Save.newCodexHerbs != null && Save.newCodexHerbs.Count > 0;

        /// <summary>
        /// 道具从背包被取出（交付 / 使用 / 销毁前取出）时调用：清掉它对应的新红点标记。
        /// </summary>
        public static void OnItemRemovedFromBag(IStorable item)
        {
            if (item == null) return;
            if (item is IngredientItem herb)
            {
                ClearBagHerbNew(herb.herbId);
            }
            else if (item is PotionBottle bottle)
            {
                ClearPotionNew(bottle.Attributes, bottle.DisplayName);
            }
        }

        public static bool IsBagHerbNew(string herbId)
        {
            return !string.IsNullOrEmpty(herbId) && Save.newBagHerbs != null && Save.newBagHerbs.Contains(herbId);
        }

        public static bool IsCodexHerbNew(string herbId)
        {
            return !string.IsNullOrEmpty(herbId) && Save.newCodexHerbs != null && Save.newCodexHerbs.Contains(herbId);
        }

        /// <summary>收获了一株「背包里原来没有」的植物：背包按钮 + 该植物格子亮红点。</summary>
        public static void MarkBagHerbNew(string herbId)
        {
            if (string.IsNullOrEmpty(herbId)) return;
            if (Save.newBagHerbs == null) Save.newBagHerbs = new List<string>();
            if (!Save.newBagHerbs.Contains(herbId)) Save.newBagHerbs.Add(herbId);
            Save.newBagButton = true;
            SaveNow();
        }

        /// <summary>新解锁了一株植物图鉴：图鉴按钮 + 对应植物卡片亮红点。只有首次解锁才生效。</summary>
        public static void MarkCodexHerbNew(string herbId)
        {
            if (string.IsNullOrEmpty(herbId)) return;
            if (!IsHerbUnlocked(herbId)) return;   // 重复获得（已解锁）不再给图鉴红点
            if (Save.newCodexHerbs == null) Save.newCodexHerbs = new List<string>();
            if (!Save.newCodexHerbs.Contains(herbId)) Save.newCodexHerbs.Add(herbId);
            Save.newCodexButton = true;
            SaveNow();
        }

        public static void ClearBagHerbNew(string herbId)
        {
            if (string.IsNullOrEmpty(herbId) || Save.newBagHerbs == null) return;
            if (Save.newBagHerbs.Remove(herbId)) SaveNow();
        }

        public static void ClearCodexHerbNew(string herbId)
        {
            if (string.IsNullOrEmpty(herbId) || Save.newCodexHerbs == null) return;
            if (Save.newCodexHerbs.Remove(herbId)) SaveNow();
        }

        /// <summary>打开背包后清掉「背包」按钮上的红点（格子里的红点仍保留到点开该植物）。</summary>
        public static void ClearBagButtonNew()
        {
            if (!Save.newBagButton) return;
            Save.newBagButton = false;
            SaveNow();
        }

        /// <summary>打开图鉴后清掉「图鉴」按钮上的红点（卡片上的红点仍保留到点开该植物）。</summary>
        public static void ClearCodexButtonNew()
        {
            if (!Save.newCodexButton) return;
            Save.newCodexButton = false;
            SaveNow();
        }

        // ── 商店解锁新动物的图鉴红点 ────────────────────────────

        /// <summary>主菜单「图鉴」按钮是否需要红点（还有没看过的动物图鉴）。</summary>
        public static bool HasNewCodexAnimalButton =>
            Save.newCodexAnimals != null && Save.newCodexAnimals.Count > 0;

        /// <summary>是否有新解锁、还没看过的动物图鉴（商店里打开图鉴时自动切到动物页）。</summary>
        public static bool HasNewCodexAnimals =>
            Save.newCodexAnimals != null && Save.newCodexAnimals.Count > 0;

        public static bool IsCodexAnimalNew(string animalId)
        {
            return !string.IsNullOrEmpty(animalId) && Save.newCodexAnimals != null
                   && Save.newCodexAnimals.Contains(animalId);
        }

        /// <summary>交付生成了一只新动物：图鉴按钮 + 对应动物卡片亮红点。只有首次解锁才生效。</summary>
        public static void MarkCodexAnimalNew(string animalId)
        {
            if (string.IsNullOrEmpty(animalId)) return;
            if (!IsAnimalUnlocked(animalId)) return;   // 重复获得（已解锁）不再给图鉴红点
            if (Save.newCodexAnimals == null) Save.newCodexAnimals = new List<string>();
            if (!Save.newCodexAnimals.Contains(animalId)) Save.newCodexAnimals.Add(animalId);
            Save.newCodexAnimalButton = true;
            SaveNow();
        }

        public static void ClearCodexAnimalNew(string animalId)
        {
            if (string.IsNullOrEmpty(animalId) || Save.newCodexAnimals == null) return;
            if (Save.newCodexAnimals.Remove(animalId)) SaveNow();
        }

        /// <summary>打开图鉴后清掉「图鉴」按钮上的动物红点（卡片红点保留到点开该动物）。</summary>
        public static void ClearCodexAnimalButtonNew()
        {
            if (!Save.newCodexAnimalButton) return;
            Save.newCodexAnimalButton = false;
            SaveNow();
        }

        // ── 工坊制作魔药的红点 ──────────────────────────────────

        /// <summary>主菜单「背包」按钮是否需要红点（还有没看过的魔药）。</summary>
        public static bool HasNewPotionButton
        {
            get
            {
                var list = Save.backpackPotions;
                if (list == null) return false;
                for (int i = 0; i < list.Count; i++)
                    if (list[i] != null && list[i].isNew) return true;
                return false;
            }
        }

        /// <summary>标记一瓶刚制作出来的魔药为「新」：背包格子 + 背包按钮亮红点。</summary>
        public static void MarkNewPotion(PotionRecord record)
        {
            if (record != null) record.isNew = true;
            Save.newPotionButton = true;
            SaveNow();
        }

        /// <summary>打开背包后清掉「背包」按钮上的魔药红点（格子里的红点保留到点开那瓶魔药）。</summary>
        public static void ClearPotionButtonNew()
        {
            if (!Save.newPotionButton) return;
            Save.newPotionButton = false;
            SaveNow();
        }

        /// <summary>点开看过某瓶新魔药后，清掉对应存档记录的「新」标记。</summary>
        public static void ClearPotionNew(PotionAttributes attributes, string displayName)
        {
            var list = Save.backpackPotions;
            if (list == null || attributes == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                var r = list[i];
                if (r == null || !r.isNew) continue;
                if (!string.IsNullOrEmpty(displayName) && r.displayName != displayName) continue;
                bool same = true;
                for (int a = 0; a < PotionAttributes.AxisCount; a++)
                {
                    float rv = r.values != null && a < r.values.Length ? r.values[a] : 0f;
                    if (Mathf.Abs(rv - attributes[a]) > 0.001f) { same = false; break; }
                }
                if (!same) continue;
                r.isNew = false;
                SaveNow();
                return;
            }
        }

        public static bool HasSave
        {
            get { return PlayerPrefs.HasKey(PrefsKey); }
        }

        public static void EnsureLoaded()
        {
            if (loaded) return;
            loaded = true;
            Load();
        }

        private static void Load()
        {
            save = null;
            FirstRunLoaded = !PlayerPrefs.HasKey(PrefsKey);
            if (PlayerPrefs.HasKey(PrefsKey))
            {
                var json = PlayerPrefs.GetString(PrefsKey, string.Empty);
                if (!string.IsNullOrEmpty(json))
                {
                    try { save = JsonUtility.FromJson<ShopSessionSave>(json); }
                    catch (Exception ex) { Debug.LogWarning("[ShopSession] 读取存档失败：" + ex.Message); }
                }
            }

            if (save == null) save = CreateNewSave();
            if (save.backpackPotions == null) save.backpackPotions = new List<PotionRecord>();
            if (save.shelfPotions == null) save.shelfPotions = new List<PotionRecord>();
            if (save.labHerbs == null) save.labHerbs = new List<string>();
            if (save.unlockedAnimals == null) save.unlockedAnimals = new List<string>();
            if (save.unlockedHerbs == null) save.unlockedHerbs = new List<string>();
            if (save.newBagHerbs == null) save.newBagHerbs = new List<string>();
            if (save.newCodexHerbs == null) save.newCodexHerbs = new List<string>();
            if (save.newCodexAnimals == null) save.newCodexAnimals = new List<string>();

            // 清理旧存档里已经失效的「新图鉴」标记（必须仍是已解锁的条目）。
            if (save.newCodexHerbs != null)
                save.newCodexHerbs.RemoveAll(id => string.IsNullOrEmpty(id) || !save.unlockedHerbs.Contains(id));
            if (save.newCodexAnimals != null)
                save.newCodexAnimals.RemoveAll(id => string.IsNullOrEmpty(id) || !save.unlockedAnimals.Contains(id));

            // 一次性清理：旧版本的新存档会塞 7 瓶起步测试魔药，这里把还没动过的那些删掉。
            if (!save.starterPotionsCleared)
            {
                save.starterPotionsCleared = true;
                int removed = RemoveStarterTestPotions(save.backpackPotions) + RemoveStarterTestPotions(save.shelfPotions);
                SaveNow();
                if (removed > 0)
                    Debug.Log("[ShopSession] 已清理旧存档里的 " + removed + " 瓶起步测试魔药");
            }
        }

        /// <summary>旧版本新存档里的 7 瓶起步测试魔药（六维数值，保留 1 位小数）。</summary>
        private static readonly float[][] StarterTestPotions =
        {
            new[] { 6.5f, 1.5f, 1.0f, 4.0f, 0.5f, 1.0f },
            new[] { 2.0f, 5.5f, 1.0f, 2.0f, 3.0f, 2.0f },
            new[] { 1.0f, 1.0f, 6.0f, 5.0f, 0.5f, 0.5f },
            new[] { 2.0f, 2.0f, 2.0f, 2.0f, 2.0f, 2.0f },
            new[] { 6.0f, 6.0f, 6.0f, 6.0f, 6.0f, 6.0f },
            new[] { 0.5f, 0.5f, 0.5f, 0.5f, 6.0f, 1.0f },
            new[] { 1.0f, 3.0f, 2.0f, 3.0f, 1.0f, 6.0f },
        };

        private static int RemoveStarterTestPotions(List<PotionRecord> list)
        {
            if (list == null || list.Count == 0) return 0;
            int removed = 0;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var rec = list[i];
                if (rec == null || rec.values == null || rec.values.Length < PotionAttributes.AxisCount) continue;
                bool isStarter = false;
                for (int s = 0; s < StarterTestPotions.Length && !isStarter; s++)
                {
                    var sig = StarterTestPotions[s];
                    bool same = true;
                    for (int axis = 0; axis < PotionAttributes.AxisCount; axis++)
                    {
                        if (Mathf.Abs(rec.values[axis] - sig[axis]) > 0.01f) { same = false; break; }
                    }
                    if (same) isStarter = true;
                }
                if (!isStarter) continue;
                list.RemoveAt(i);
                removed++;
            }
            return removed;
        }

        private static ShopSessionSave CreateNewSave()
        {
            // 首次进入：给一批起步资源，保证不种地也能立刻体验售卖流程。
            var fresh = new ShopSessionSave
            {
                coins = 0,
                seeds = 6,
                herbs = 0
            };
            // 不再放起步测试魔药：新存档是空的，药水只能自己种草药、做出来。
            return fresh;
        }

        public static PotionAttributes MakePotion(float cute, float elegant, float power, float land, float sky, float ocean)
        {
            var attributes = new PotionAttributes();
            attributes[PotionAxis.Cute] = cute;
            attributes[PotionAxis.Elegant] = elegant;
            attributes[PotionAxis.Power] = power;
            attributes[PotionAxis.Land] = land;
            attributes[PotionAxis.Sky] = sky;
            attributes[PotionAxis.Ocean] = ocean;
            return attributes;
        }

        /// <summary>
        /// 给药水起名：优先使用统一「道具表格」里最近匹配的魔药定义（例如「可爱药水」「空白药水」）；
        /// 表格缺失时回退到「最高一维 + 药水」。
        /// </summary>
        public static string DescribePotion(PotionAttributes attributes)
        {
            if (attributes == null) return "空白药水";

            var table = ItemTable.Load();
            if (table != null)
            {
                var def = table.MatchPotion(attributes);
                if (def != null) return def.DisplayName;
            }

            if (attributes.IsZero()) return "空白药水";
            int best = 0;
            for (int i = 1; i < PotionAttributes.AxisCount; i++)
                if (attributes[i] > attributes[best]) best = i;
            return PotionAttributes.AxisNames[best] + "药水";
        }

        public static void ResetSession(bool clearPrefs = true)
        {
            if (clearPrefs) PlayerPrefs.DeleteKey(PrefsKey);
            save = CreateNewSave();
            loaded = true;
            SaveNow();
            OnChanged?.Invoke();
        }

        /// <summary>奖励发放：金币 / 种子 / 草药 + 满意度计数。返回给玩家看的一行摘要。</summary>
        public static string ApplyReward(RewardEntry reward, SatisfactionTier tier)
        {
            var s = Save;
            if (reward != null)
            {
                s.coins += Mathf.Max(0, reward.coins);
                s.seeds += Mathf.Max(0, reward.seeds);
                s.herbs += Mathf.Max(0, reward.herbs);
            }

            switch (tier)
            {
                case SatisfactionTier.Satisfied: s.satisfied++; break;
                case SatisfactionTier.Normal: s.normal++; break;
                default: s.disappointed++; break;
            }
            s.delivered++;

            SaveNow();
            OnChanged?.Invoke();
            return ShopDemandDatabase.RewardText(reward);
        }

        public static bool TryConsumeSeed(int amount = 1)
        {
            if (amount <= 0) return true;
            if (Save.seeds < amount) return false;
            Save.seeds -= amount;
            SaveNow();
            OnChanged?.Invoke();
            return true;
        }

        public static void AddSeeds(int amount)
        {
            if (amount == 0) return;
            Save.seeds = Mathf.Max(0, Save.seeds + amount);
            SaveNow();
            OnChanged?.Invoke();
        }

        public static void AddHerbs(int amount)
        {
            if (amount == 0) return;
            Save.herbs = Mathf.Max(0, Save.herbs + amount);
            SaveNow();
            OnChanged?.Invoke();
        }

        public static void AddCoins(int amount)
        {
            if (amount == 0) return;
            Save.coins = Mathf.Max(0, Save.coins + amount);
            SaveNow();
            OnChanged?.Invoke();
        }

        /// <summary>整体替换药水库存（场景同步用）。</summary>
        public static void SetPotionStock(IEnumerable<PotionRecord> backpackPotions, IEnumerable<PotionRecord> shelfPotions)
        {
            var s = Save;
            s.backpackPotions = backpackPotions != null
                ? new List<PotionRecord>(backpackPotions)
                : new List<PotionRecord>();
            s.shelfPotions = shelfPotions != null
                ? new List<PotionRecord>(shelfPotions)
                : new List<PotionRecord>();
            SaveNow();
        }

        public static void SaveNow()
        {
            if (save == null) return;
            try { PlayerPrefs.SetString(PrefsKey, JsonUtility.ToJson(save)); }
            catch (Exception ex) { Debug.LogWarning("[ShopSession] 写入存档失败：" + ex.Message); }
            PlayerPrefs.Save();
        }

        /// <summary>调试 / 自测用：把六维拼成可读签名。</summary>
        public static string Signature(PotionAttributes attributes)
        {
            if (attributes == null) return "-";
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < PotionAttributes.AxisCount; i++)
            {
                if (i > 0) sb.Append(':');
                sb.Append(attributes[i].ToString("0.0", CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }
    }
}
