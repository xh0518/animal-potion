using System.Collections;
using PotionLab;
using UnityEngine;

namespace FarmScene
{
    /// <summary>
    /// 农场场景专用清理器：
    /// HandInteractionBootstrap 会在没有显式实例时自举并创建手部调试面板，
    /// 在种植场景里会挡住 HUD。这里只针对农场场景关闭 overlay 并销毁已生成的面板。
    /// </summary>
    public class FarmOverlayGuard : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoCreate()
        {
            if (FindObjectOfType<FarmManager>() == null) return;
            if (FindObjectOfType<FarmOverlayGuard>() != null) return;
            var go = new GameObject("FarmOverlayGuard");
            go.AddComponent<FarmOverlayGuard>();
        }

        private IEnumerator Start()
        {
            // 手部调试面板在 bootstrap.Start 中创建，等一帧再清，避免时序依赖。
            for (int i = 0; i < 4; i++)
            {
                yield return null;
                Apply();
            }
        }

        private static void Apply()
        {
            foreach (var bootstrap in Resources.FindObjectsOfTypeAll<HandInteractionBootstrap>())
            {
                if (bootstrap != null) bootstrap.showOverlay = false;
            }

            var panel = GameObject.Find("HandDebugCanvas");
            if (panel != null) Destroy(panel);
        }
    }
}
