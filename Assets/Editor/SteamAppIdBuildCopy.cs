using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Steam only starts for a build that was launched through Steam, or that has steam_appid.txt next to it.
// Steamworks.NET doesn't copy that file into builds, so without this, players' Steam names never show
// (PlayerNames falls back to Unity's generated ones). Once the game has its own App ID on Steam and is launched
// from there, this file isn't needed in builds anymore.
public class SteamAppIdBuildCopy : IPostprocessBuildWithReport
{
    private const string fileName = "steam_appid.txt";

    public int callbackOrder => 0;

    public void OnPostprocessBuild(BuildReport report)
    {
        BuildTarget target = report.summary.platform;
        if (target != BuildTarget.StandaloneWindows && target != BuildTarget.StandaloneWindows64
            && target != BuildTarget.StandaloneLinux64 && target != BuildTarget.StandaloneOSX)
            return;

        string source = Path.Combine(Directory.GetCurrentDirectory(), fileName);
        if (!File.Exists(source))
        {
            Debug.LogWarning($"[Steam] No {fileName} in the project folder, so Steam names won't show in this build.");
            return;
        }

        // Next to the .exe (or the .app on a Mac)
        string buildFolder = Path.GetDirectoryName(report.summary.outputPath);
        if (string.IsNullOrEmpty(buildFolder)) return;

        File.Copy(source, Path.Combine(buildFolder, fileName), true);
        Debug.Log($"[Steam] Copied {fileName} into the build.");
    }
}
