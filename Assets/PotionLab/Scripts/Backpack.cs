using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace PotionLab
{
    /// <summary>背包分页分类（对应设计图右侧三个标签：药草 / 战利品 / 道具）。</summary>
    public enum BackpackCategory
    {
        Herb = 0,      // 药草：素材 / 素材球
        Loot = 1,      // 战利品：预留
        Prop = 2       // 道具：已生成的药水
    }

    /// <summary>可放入背包的物品（素材 / 素材球 / 已生成的药水）。</summary>
    public interface IStorable
    {
        string DisplayName { get; }
        BackpackCategory Category { get; }
        void OnEnterBackpack();
        void OnLeaveBackpack();
    }

    /// <summary>
    /// 背包格子点击的接管口。默认点击 = 取到手里；售卖场景用它改成
    /// 「选中药水 → 自动摆到桌面（满 6 瓶则不摆放）」。
    /// 实现方负责完成 TryTake 与摆放，并自行提示失败原因。
    /// </summary>
    public interface IBackpackSlotSink
    {
        /// <summary>返回 true 表示已接管这次点击（无论成功与否，格子系统都不再走默认取出）。</summary>
        bool TryHandleSlotClick(Backpack backpack, IStorable item);
    }

    /// <summary>
    /// 支持「取出后直接吸附到手」的背包格子接管口。徒手模式下由格子自身的
    /// select 事件把交互器一起传进来，收纳物随后由同一只手的捏合直接抓住。
    /// </summary>
    public interface IBackpackSlotSinkHandTake
    {
        bool TryHandleSlotClick(Backpack backpack, IStorable item,
            IXRSelectInteractor interactor,
            UnityEngine.XR.Interaction.Toolkit.SelectEnterEventArgs args);
    }

    /// <summary>
    /// 逻辑背包。玩家不可移动、无实体背包 UI：物品退回时隐藏并收纳，
    /// 提供计数与重新取出接口。需求中"丢到桌面即回背包""占用格先挪障碍回背包"都走这里。
    /// </summary>
    public class Backpack : MonoBehaviour
    {
        private readonly List<IStorable> items = new List<IStorable>();

        /// <summary>收纳或取出时触发，通知背包 UI 刷新格子。</summary>
        public event System.Action OnChanged;

        public int Count => items.Count;
        public IReadOnlyList<IStorable> Items => items;

        public bool Contains(IStorable item) => item != null && items.Contains(item);

        /// <summary>取某一分类下收纳的物品（按收纳顺序）。</summary>
        public void GetItems(BackpackCategory category, List<IStorable> results)
        {
            results.Clear();
            foreach (var it in items)
                if (it != null && it.Category == category)
                    results.Add(it);
        }

        public void Store(IStorable item)
        {
            if (item == null || items.Contains(item)) return;
            items.Add(item);
            item.OnEnterBackpack();
            OnChanged?.Invoke();
        }

        public bool TryTake(IStorable item)
        {
            if (item == null || !items.Remove(item)) return false;
            item.OnLeaveBackpack();
            // 道具被取出（交付 / 使用 / 销毁前取出）→ 清掉它的「新」红点标记。
            PotionShop.ShopSession.OnItemRemovedFromBag(item);
            OnChanged?.Invoke();
            return true;
        }

        public void Clear()
        {
            for (int i = items.Count - 1; i >= 0; i--) items[i].OnLeaveBackpack();
            items.Clear();
            OnChanged?.Invoke();
        }
    }
}