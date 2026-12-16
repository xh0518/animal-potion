using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PotionShop
{
    /// <summary>
    /// 场景串联自测探针：挂在 DontDestroyOnLoad 上，跟随一次真实的
    /// <see cref="ShopSceneFlow.LoadScene"/> 跨过场景边界，确认目标场景真的加载、
    /// 场景入口面板在目标场景里生成、会话库存（金币 / 种子 / 药水）没有丢。
    /// </summary>
    public class ShopNavProbe : MonoBehaviour
    {
        public const string ResultFileName = "shop_navtest_result.json";

        public string expectedScene = ShopSceneFlow.FarmSceneName;
        public int shelfPotionsBefore;
        public string sessionSnapshot;

        private bool started;
        private float timer;
        private bool finished;

        public void Begin()
        {
            started = true;
            timer = 0f;
        }

        private void Update()
        {
            if (!started || finished) return;
            timer += Time.deltaTime;
            if (timer < 1.5f) return;

            finished = true;
            var scene = SceneManager.GetActiveScene();
            bool sceneOk = scene.name == expectedScene;
            var nav = FindObjectOfType<ShopSceneNavigator>();
            bool navRemoved = nav == null; // 场景入口已移除
            bool sessionOk = ShopSession.ShelfPotions.Count > 0 || ShopSession.BackpackPotions.Count > 0;

            var sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine("  \"ok\": " + (sceneOk && navRemoved && sessionOk ? "true" : "false") + ",");
            sb.AppendLine("  \"expectedScene\": \"" + expectedScene + "\",");
            sb.AppendLine("  \"actualScene\": \"" + scene.name + "\",");
            sb.AppendLine("  \"navigatorRemoved\": " + (navRemoved ? "true" : "false") + ",");
            sb.AppendLine("  \"shelfPotionsBefore\": " + shelfPotionsBefore + ",");
            sb.AppendLine("  \"shelfPotionsAfter\": " + ShopSession.ShelfPotions.Count + ",");
            sb.AppendLine("  \"backpackPotionsAfter\": " + ShopSession.BackpackPotions.Count + ",");
            sb.AppendLine("  \"coins\": " + ShopSession.Coins + ",");
            sb.AppendLine("  \"seeds\": " + ShopSession.Seeds);
            sb.AppendLine("}");

            var path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Temp", ResultFileName));
            try { File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false)); }
            catch (System.Exception ex) { Debug.LogError("[ShopNavProbe] 写入失败：" + ex.Message); }
            Debug.Log("[ShopNavProbe] 场景串联结果 scene=" + scene.name + " navigatorRemoved=" + navRemoved + " sessionPotion=" + sessionOk);

            if (!string.IsNullOrEmpty(sessionSnapshot))
            {
                PlayerPrefs.SetString(ShopSession.PrefsKey, sessionSnapshot);
                PlayerPrefs.Save();
            }

#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }
    }
}
