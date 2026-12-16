using System.Text;
using TransmigrationBureau.MR;
using Unity.XR.PXR;
using UnityEditor;
using UnityEngine;

namespace TransmigrationBureau.EditorTools
{
    /// <summary>
    /// 混合现实（透视背景）的一键工程配置。
    /// PXR_ProjectSetting 里的 videoSeeThrough / mrSafeguard 决定打包时写进 AndroidManifest 的
    /// enable_vst / enable_mr_safeguard，只有重新打 APK 才会生效。
    /// </summary>
    public static class MixedRealitySetup
    {
        private const string ProjectSettingPath = "Assets/Resources/PXR_ProjectSetting.asset";

        [MenuItem("MixedReality/开启透视工程设置 (Video Seethrough + MR Safeguard)", false, 10)]
        public static void Enable()
        {
            var config = Resources.Load<PXR_ProjectSetting>("PXR_ProjectSetting");
            if (config == null)
            {
                Debug.LogError("[MR] 找不到 " + ProjectSettingPath + "，请先导入 PICO SDK 并初始化 XR 设置。");
                return;
            }

            bool changed = !config.videoSeeThrough || !config.mrSafeguard;
            config.videoSeeThrough = true;   // 打包写入 enable_vst=1
            config.mrSafeguard = true;       // 快走出安全区时切回透视画面，而不是黑屏边界
            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();

            Debug.Log(changed
                ? "[MR] 已开启 Video Seethrough + MR Safeguard。重新打 APK 后生效。"
                : "[MR] 透视工程设置已经是开启状态。");
        }

        [MenuItem("MixedReality/关闭透视工程设置 (恢复纯 VR)", false, 11)]
        public static void Disable()
        {
            var config = Resources.Load<PXR_ProjectSetting>("PXR_ProjectSetting");
            if (config == null)
            {
                Debug.LogError("[MR] 找不到 " + ProjectSettingPath);
                return;
            }

            config.videoSeeThrough = false;
            config.mrSafeguard = false;
            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();
            Debug.Log("[MR] 已关闭透视工程设置；运行时脚本仍可单独开关，但打包产物不再声明 enable_vst。");
        }

        [MenuItem("MixedReality/给当前场景主相机挂透视组件", false, 20)]
        public static void AttachToSceneCamera()
        {
            var camera = Camera.main;
            if (camera == null)
            {
                Debug.LogError("[MR] 当前场景没有打 MainCamera 标签的相机。");
                return;
            }

            if (camera.GetComponent<MixedRealityPassthrough>() != null)
            {
                Debug.Log("[MR] 主相机 " + camera.name + " 上已经有 MixedRealityPassthrough。");
                return;
            }

            Undo.AddComponent<MixedRealityPassthrough>(camera.gameObject);
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log("[MR] 已给 " + camera.name + " 挂上 MixedRealityPassthrough，记得保存场景。" +
                      "（不挂也能用：运行时脚本会自动挂到主相机。）");
        }

        [MenuItem("MixedReality/检查当前 MR 配置", false, 30)]
        public static void Inspect()
        {
            var sb = new StringBuilder();
            var config = Resources.Load<PXR_ProjectSetting>("PXR_ProjectSetting");
            sb.AppendLine("=== 混合现实配置检查 ===");
            sb.AppendLine("当前平台：" + EditorUserBuildSettings.activeBuildTarget +
                          "（透视只在 Android 真机生效）");
            if (config == null)
            {
                sb.AppendLine("PXR_ProjectSetting：缺失");
            }
            else
            {
                sb.AppendLine("Video Seethrough（enable_vst）：" + config.videoSeeThrough);
                sb.AppendLine("MR Safeguard（enable_mr_safeguard）：" + config.mrSafeguard);
            }

            var camera = Camera.main;
            if (camera == null)
            {
                sb.AppendLine("主相机：当前场景没有 MainCamera 标签的相机");
            }
            else
            {
                sb.AppendLine("主相机：" + camera.name +
                              "  clearFlags=" + camera.clearFlags +
                              "  背景=" + camera.backgroundColor);
                var component = camera.GetComponent<MixedRealityPassthrough>();
                sb.AppendLine("透视组件：" + (component != null ? "已挂载（真机上会切成透明底）" : "未挂载（运行时自动挂）"));
            }

            Debug.Log(sb.ToString());
        }
    }
}
