using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using Debug = UnityEngine.Debug;

namespace PotionLab.EditorBuild
{
    public static class AndroidCIBuilder
    {
        const string ResultPath = "Temp/android_build_result.txt";
        const string StartedPath = "Temp/android_build_started.txt";
        const string ApkDir = "Builds/Android";
        const string ApkName = "TransmigrationBureau.apk";

        public static void KickOff()
        {
            try { File.Delete(ResultPath); } catch { }
            EditorApplication.delayCall += Run;
            File.WriteAllText(StartedPath, DateTime.Now.ToString("o"));
            Debug.Log("[AndroidCIBuilder] build scheduled");
        }

        static void Run()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                var scenes = EditorBuildSettings.scenes
                    .Where(s => s.enabled && !string.IsNullOrEmpty(s.path))
                    .Select(s => s.path)
                    .ToArray();
                if (scenes.Length == 0)
                    throw new Exception("No enabled scenes in EditorBuildSettings");
                if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                    throw new Exception("Active build target is " + EditorUserBuildSettings.activeBuildTarget + ", expected Android");

                Directory.CreateDirectory(ApkDir);
                string apkPath = Path.GetFullPath(Path.Combine(ApkDir, ApkName));

                var options = new BuildPlayerOptions
                {
                    scenes = scenes,
                    locationPathName = apkPath,
                    target = BuildTarget.Android,
                    options = BuildOptions.None
                };

                Debug.Log("[AndroidCIBuilder] Start Android build -> " + apkPath +
                          "; scenes=" + string.Join(",", scenes));
                BuildReport report = BuildPipeline.BuildPlayer(options);
                sw.Stop();

                BuildSummary summary = report.summary;
                var sb = new StringBuilder();
                sb.AppendLine("BUILD_DONE");
                sb.AppendLine("result=" + summary.result);
                sb.AppendLine("succeeded=" + (summary.result == BuildResult.Succeeded));
                sb.AppendLine("durationSec=" + sw.Elapsed.TotalSeconds.ToString("F1"));
                sb.AppendLine("apkPath=" + apkPath);
                sb.AppendLine("apkExists=" + File.Exists(apkPath));
                if (File.Exists(apkPath))
                    sb.AppendLine("apkSizeMB=" + (new FileInfo(apkPath).Length / 1024.0 / 1024.0).ToString("F2"));
                sb.AppendLine("errors=" + summary.totalErrors + " warnings=" + summary.totalWarnings);
                File.WriteAllText(ResultPath, sb.ToString());
                Debug.Log("[AndroidCIBuilder] " + sb.ToString().Replace("\n", " | "));
            }
            catch (Exception e)
            {
                sw.Stop();
                File.WriteAllText(ResultPath,
                    "BUILD_EXCEPTION\ndurationSec=" + sw.Elapsed.TotalSeconds.ToString("F1") + "\n" + e);
                Debug.LogError("[AndroidCIBuilder] " + e);
            }
        }
    }
}
