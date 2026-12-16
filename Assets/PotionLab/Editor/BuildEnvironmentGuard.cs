using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Two independent build failures come from a bad TMP/TEMP in the editor process:
//
// 1) Burst (bcl.exe, a .NET app) cannot create its temporary response file and
//    GenerateNativePluginsForAssemblies dies with
//    "Burst internal compiler error: System.UnauthorizedAccessException".
// 2) The Android Release build runs gradle's lintVitalAnalyzeRelease, which asks
//    java.io.tmpdir for a folder to unpack its fake kotlinc binary. Java on
//    Windows reads TMP/TEMP (it ignores TMPDIR), and the Gradle daemon inherits
//    the editor's values, so a stale path such as <project>\Temp\burst_tmp that
//    no longer exists makes lint fail with
//    "Internal error: Unexpected lint invalid arguments".
//
// Keep TMP/TEMP pointing at an existing, writable directory for this editor
// process and every child it spawns (Burst, IL2CPP, Gradle, ...).
[InitializeOnLoad]
static class BuildEnvironmentGuard
{
    const string Tag = "[BuildEnvironmentGuard] ";

    static BuildEnvironmentGuard()
    {
        RepairTempVariables("editor load");
    }

    // Repair again right before every player build: tooling can rewrite TMP/TEMP
    // during a session, and the children spawned by the build inherit whatever is
    // set at that moment.
    public static void RepairTempVariables(string trigger)
    {
        try
        {
            string fallback = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp");

            bool repaired = EnsureUsableTemp("TMP", fallback, trigger);
            repaired |= EnsureUsableTemp("TEMP", fallback, trigger);

            if (repaired)
            {
                Debug.Log(Tag + "TMP/TEMP repaired before " + trigger +
                          "; temp directory is now " + DescribeTemp());
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning(Tag + "Could not repair TMP/TEMP: " + e.Message);
        }
    }

    static bool EnsureUsableTemp(string name, string fallback, string trigger)
    {
        string current = Environment.GetEnvironmentVariable(name);
        if (IsUsableDirectory(current)) return false;

        Directory.CreateDirectory(fallback);
        if (!IsUsableDirectory(fallback))
        {
            Debug.LogWarning(Tag + name + " points at an unusable directory ('" +
                             (current ?? "<empty>") + "') and the fallback '" + fallback +
                             "' is unusable too; builds may fail when creating temporary files.");
            return false;
        }

        Environment.SetEnvironmentVariable(name, fallback);
        Debug.LogWarning(Tag + name + " was '" + (current ?? "<empty>") +
                         "', which does not exist or is not writable; set to '" + fallback +
                         "' before " + trigger + " so Burst/IL2CPP/Gradle can create temporary files.");
        return true;
    }

    static string DescribeTemp()
    {
        return "TMP='" + Environment.GetEnvironmentVariable("TMP") + "', TEMP='" +
               Environment.GetEnvironmentVariable("TEMP") + "'";
    }

    static bool IsUsableDirectory(string dir)
    {
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return false;

        string probe = null;
        try
        {
            probe = Path.Combine(dir, "tuanjie_temp_probe_" + Guid.NewGuid().ToString("N") + ".tmp");
            File.WriteAllText(probe, "probe");
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (probe != null)
            {
                try { File.Delete(probe); } catch { }
            }
        }
    }
}

// Runs before every player build so the repair also covers tooling that mangled
// TMP/TEMP after the domain was loaded.
public class BuildEnvironmentGuardBuildHook : IPreprocessBuildWithReport
{
    public int callbackOrder => 0;

    public void OnPreprocessBuild(BuildReport report)
    {
        BuildEnvironmentGuard.RepairTempVariables("build " + report.summary.platform);
    }
}
