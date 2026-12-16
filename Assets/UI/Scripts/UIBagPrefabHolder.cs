using UnityEngine;

namespace PotionLab.UI
{
    /// <summary>放在 Resources 里，给运行时自动生成背包 UI 用（避免每个场景手动拖预制体）。</summary>
    [CreateAssetMenu(fileName = "UIBagPrefabHolder", menuName = "PotionLab/UI/背包预制体引用")]
    public class UIBagPrefabHolder : ScriptableObject
    {
        [Tooltip("背包面板（菜单里的「背包」按钮打开它）")]
        public GameObject prefab;
        [Tooltip("左手握拳呼出的主菜单；留空时退回使用上面的背包面板")]
        public GameObject menuPrefab;
        [Tooltip("设置界面（菜单里的「设置」按钮打开它）")]
        public GameObject settingsPrefab;
        [Tooltip("奖励弹窗（收获草药 / 生成魔药 / 解锁新动物）")]
        public GameObject rewardPrefab;
        [Tooltip("图鉴（植物 / 动物）")]
        public GameObject handbookPrefab;
        [Tooltip("图鉴详情（点击图鉴格子打开）")]
        public GameObject detailsPrefab;
    }
}
