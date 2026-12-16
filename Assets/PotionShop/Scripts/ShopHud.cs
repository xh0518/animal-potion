using TMPro;
using UnityEngine;

namespace PotionShop
{
    /// <summary>
    /// 相机左下角的状态条：金币 / 种子 / 草药 / 满意度统计 + 最近一条操作提示。
    /// 文字用 world-space Canvas（1000px = 1m），面板由编辑器脚本摆好，本组件只负责刷新内容。
    /// </summary>
    public class ShopHud : MonoBehaviour
    {
        [Header("文本")]
        public TextMeshProUGUI statsText;
        public TextMeshProUGUI hintText;
        public TextMeshProUGUI titleText;

        [Header("提示")]
        public float hintDuration = 5f;

        private float hintTimer;
        private string lastHint = "把背包里的药水摆上桌，交给客人试试看。";

        private void OnEnable()
        {
            ShopSession.OnChanged += Refresh;
            Refresh();
        }

        private void OnDisable()
        {
            ShopSession.OnChanged -= Refresh;
        }

        private void Start()
        {
            if (hintText != null) hintText.text = lastHint;
            Refresh();
        }

        private void Update()
        {
            if (hintTimer <= 0f) return;
            hintTimer -= Time.deltaTime;
            if (hintText != null)
            {
                float alpha = hintTimer < 0.8f ? Mathf.Clamp01(hintTimer / 0.8f) : 1f;
                var color = hintText.color;
                color.a = alpha;
                hintText.color = color;
            }
        }

        public void Refresh()
        {
            ShopSession.EnsureLoaded();
            if (statsText != null)
            {
                statsText.text =
                    $"金币 {ShopSession.Coins}    种子 {ShopSession.Seeds}    草药 {ShopSession.Herbs}\n" +
                    $"满意 {ShopSession.SatisfiedCount} · 普通 {ShopSession.NormalCount} · 失望 {ShopSession.DisappointedCount}";
            }

            if (titleText != null)
            {
                var customer = FindObjectOfType<ShopCustomer>();
                int index = customer != null ? customer.EncounterIndex : 0;
                titleText.text = index > 0 ? $"魔药商店 · 第 {index} 位客人" : "魔药商店";
            }
        }

        public void ShowHint(string message, float duration = -1f)
        {
            if (string.IsNullOrEmpty(message)) return;
            lastHint = message;
            hintTimer = duration > 0f ? duration : hintDuration;
            if (hintText != null)
            {
                hintText.text = message;
                var color = hintText.color;
                color.a = 1f;
                hintText.color = color;
            }
            Debug.Log("[ShopHud] " + message);
        }

        /// <summary>交付后的一行反馈（同时刷新统计数据）。</summary>
        public void ShowDelivery(DemandMatch match)
        {
            Refresh();
            string text = $"{match.tierName}：{match.breakdown} → " + ShopDemandDatabase.RewardText(match.reward);
            ShowHint(text, hintDuration);
        }
    }
}
