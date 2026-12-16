using UnityEngine;
using UnityEngine.SceneManagement;

namespace PotionShop
{
    /// <summary>场景入口面板：显示当前场景并高亮。</summary>
    public class ShopSceneNavigator : MonoBehaviour
    {
        public ShopNavButton[] buttons;

        private void Start()
        {
            Refresh();
        }

        public void Refresh()
        {
            string active = SceneManager.GetActiveScene().name;
            if (buttons == null || buttons.Length == 0) buttons = GetComponentsInChildren<ShopNavButton>(true);
            for (int i = 0; i < buttons.Length; i++)
            {
                if (buttons[i] == null) continue;
                buttons[i].SetCurrent(string.Equals(buttons[i].sceneName, active));
            }
        }
    }
}
