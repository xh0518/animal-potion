using UnityEngine;

namespace PotionLab.UI
{
    /// <summary>
    /// 把世界空间 UI 面板放到「左手手心上方」并跟随（没有手时回退到相机前方）。
    /// 面板正面在 -Z，所以朝向用 LookRotation(panel - camera) 让 -Z 对着相机。
    /// 主菜单 / 背包 / 设置用 UIBagDisplay 的跟手逻辑；图鉴 / 详情 / 奖励用这里。
    /// </summary>
    public static class HandPanelPlacement
    {
        public static HandPokeDriver FindLeftHand()
        {
            var hands = Object.FindObjectsOfType<HandPokeDriver>(true);
            for (int i = 0; i < hands.Length; i++)
                if (hands[i] != null && hands[i].gameObject.name.Contains("Left"))
                    return hands[i];
            return null;
        }

        /// <summary>摆放并返回是否跟手（false = 回退到相机前方）。</summary>
        public static bool Place(Transform panel, float fixedScale, float handScale,
            float distance, Vector3 offset, float handRight = 0.42f, float handUp = 0.06f, float handAway = 0.06f)
        {
            var cam = Camera.main;
            if (panel == null || cam == null) return false;

            // 所有界面都不跟手：直接固定在头部视线前方（用 fixedScale）。
            panel.position = cam.transform.position
                             + cam.transform.right * offset.x
                             + cam.transform.up * offset.y
                             + cam.transform.forward * distance;
            panel.localScale = Vector3.one * Mathf.Max(0.0001f, fixedScale);
            panel.rotation = Quaternion.LookRotation(panel.position - cam.transform.position, Vector3.up);
            return false;
        }    }
}
