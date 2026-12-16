using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace AirCroft.Editor
{
    /// <summary>
    /// Clean one-click Windows 64-bit build pipeline for AirCroft.
    /// Ensures VFX shaders/materials, sets resizable 1280x720 windowed defaults (Alt+Enter fullscreen),
    /// and outputs Builds/Windows/AirCroft.exe.
    /// </summary>
    public static class AirCroftBuildPipeline
    {
        private const string OutputDir = "Builds/Windows";
        private const string OutputExe = "Builds/Windows/AirCroft.exe";
        private const string SteamAppIdFileName = "steam_appid.txt";

        [MenuItem("AirCroft/Build/Build Windows 64-bit (Release)")]
        public static void BuildWindows64Release()
        {
            RunBuild(development: false);
        }

        [MenuItem("AirCroft/Build/Build Windows 64-bit (Development)")]
        public static void BuildWindows64Development()
        {
            RunBuild(development: true);
        }

        private static void RunBuild(bool development)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("[AirCroftBuildPipeline] Exit Play Mode before building.");
                return;
            }

            // 1. Pre-build shader & audio bank safety
            BuildVfxShaderEnsurer.EnsureBuildVfxAssets(logSummary: true);
            AirCroftAudioBankSetup.EnsureDefaultAudioBankInternal(logIfCreated: false);

            // 2. Configure standalone display & networking settings
            PlayerSettings.productName = "AirCroft";
            PlayerSettings.runInBackground = true;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 720;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.allowFullscreenSwitch = true;

            // 3. Collect enabled Build Settings scenes
            string[] scenes = EditorBuildSettings.scenes
                .Where(s => s != null && s.enabled && !string.IsNullOrEmpty(s.path))
                .Select(s => s.path)
                .ToArray();

            if (scenes.Length == 0)
            {
                Debug.LogError("[AirCroftBuildPipeline] No enabled scenes in EditorBuildSettings!");
                return;
            }

            Directory.CreateDirectory(OutputDir);

            BuildPlayerOptions options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = OutputExe,
                target = BuildTarget.StandaloneWindows64,
                options = development
                    ? (BuildOptions.Development | BuildOptions.AllowDebugging)
                    : BuildOptions.None
            };

            Debug.Log($"[AirCroftBuildPipeline] Starting Windows64 {(development ? "Development" : "Release")} build -> {Path.GetFullPath(OutputExe)} ({scenes.Length} scenes: {string.Join(", ", scenes)})");
            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;

            if (summary.result == BuildResult.Succeeded)
            {
                CopySteamAppIdToOutput();
                double mb = summary.totalSize / (1024.0 * 1024.0);
                Debug.Log($"[AirCroftBuildPipeline] BUILD SUCCEEDED in {summary.totalTime.TotalSeconds:F1}s | Size: {mb:F1} MB | Errors: {summary.totalErrors} | Warnings: {summary.totalWarnings} | Output: {Path.GetFullPath(OutputExe)}");
            }
            else
            {
                Debug.LogError($"[AirCroftBuildPipeline] BUILD FAILED ({summary.result}) | Errors: {summary.totalErrors} | Warnings: {summary.totalWarnings}");
            }
        }

        private static void CopySteamAppIdToOutput()
        {
            string sourcePath = Path.GetFullPath(SteamAppIdFileName);
            string destPath = Path.GetFullPath(Path.Combine(OutputDir, SteamAppIdFileName));
            if (!File.Exists(sourcePath))
            {
                Debug.LogWarning($"[AirCroftBuildPipeline] '{sourcePath}' not found; Steamworks will not initialize in standalone build without steam_appid.txt.");
                return;
            }

            File.Copy(sourcePath, destPath, overwrite: true);
            string appId = File.ReadAllText(destPath).Trim();
            Debug.Log($"[AirCroftBuildPipeline] Copied {SteamAppIdFileName} (AppID={appId}) -> {destPath}");
        }
    }
}
