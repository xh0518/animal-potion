#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.Android;
using UnityEngine;

namespace PotionShop.EditorTools
{
    /// <summary>
    /// 打包后修正 Android 自适应图标：
    /// Unity（本版本）生成不同密度时会把 ic_launcher_foreground / ic_launcher_background 的层搞反
    /// （xxxhdpi 是对的，低密度是反的），这里在 Gradle 工程导出后统一按源图重新写入，
    /// 保证所有密度都是 background = 渐变、foreground = 画面。
    /// </summary>
    public class AndroidIconFix : IPostGenerateGradleAndroidProject
    {
        public int callbackOrder => 0;

        private const string FgSource = "Assets/UI/AppIcon/game_icon_adaptive_fg.png";
        private const string BgSource = "Assets/UI/AppIcon/game_icon_adaptive_bg.png";

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            string res = FindLauncherRes(path);
            if (res == null)
            {
                Debug.LogWarning("[AndroidIconFix] 找不到 launcher res 目录：" + path);
                return;
            }
            if (!File.Exists(FgSource) || !File.Exists(BgSource))
            {
                Debug.LogWarning("[AndroidIconFix] 缺少自适应图标源文件");
                return;
            }

            byte[] fg = File.ReadAllBytes(FgSource);
            byte[] bg = File.ReadAllBytes(BgSource);
            int fixedCount = 0;
            foreach (var dir in Directory.GetDirectories(res, "mipmap-*"))
            {
                var fgFile = Path.Combine(dir, "ic_launcher_foreground.png");
                var bgFile = Path.Combine(dir, "ic_launcher_background.png");
                if (File.Exists(fgFile)) { File.WriteAllBytes(fgFile, fg); fixedCount++; }
                if (File.Exists(bgFile)) { File.WriteAllBytes(bgFile, bg); fixedCount++; }
            }
            Debug.Log("[AndroidIconFix] 已修正自适应图标图层文件 " + fixedCount + " 个，res=" + res);
        }

        private static string FindLauncherRes(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            string[] candidates =
            {
                Path.Combine(path, "src", "main", "res"),
                Path.Combine(path, "launcher", "src", "main", "res"),
            };
            foreach (var c in candidates)
                if (Directory.Exists(c) && Directory.Exists(Path.Combine(c, "mipmap-anydpi-v26"))) return c;

            var parent = Directory.GetParent(path);
            if (parent != null)
            {
                var p2 = Path.Combine(parent.FullName, "launcher", "src", "main", "res");
                if (Directory.Exists(p2)) return p2;
                var gp = parent.Parent;
                if (gp != null)
                {
                    var p3 = Path.Combine(gp.FullName, "launcher", "src", "main", "res");
                    if (Directory.Exists(p3)) return p3;
                }
            }
            return null;
        }
    }
}
#endif
