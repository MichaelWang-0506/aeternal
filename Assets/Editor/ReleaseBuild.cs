using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Aeternal.EditorTools
{
    /// <summary>
    /// The public build: product name, version and icon set (Apply), then a player built without
    /// the Development Build flag, so the debug shortcuts and the scripted playtest driver
    /// (#if DEVELOPMENT_BUILD) are not in it.
    /// Batch mode: -executeMethod Aeternal.EditorTools.ReleaseBuild.Build -releaseOut "path/Aeternal.app"
    /// </summary>
    public static class ReleaseBuild
    {
        public const string ProductName = "Aeternal";
        /// <summary>MAJOR.MINOR.PATCH; 0.x while the game is a demo. Shown on the main menu.</summary>
        public const string Version = "0.1.0";
        const string IconPath = "Assets/Branding/AppIcon.png";

        /// <summary>Sets the product name, the version and the application icon in Player Settings.</summary>
        [MenuItem("Aeternal/Apply Release Identity")]
        public static void Apply()
        {
            PlayerSettings.productName = ProductName;
            PlayerSettings.bundleVersion = Version;
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath);
            if (icon != null) PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
            else Debug.LogWarning($"[ReleaseBuild] No icon at {IconPath}; the default icon is kept.");
            AssetDatabase.SaveAssets();
            Debug.Log($"[ReleaseBuild] {PlayerSettings.productName} {PlayerSettings.bundleVersion} by {PlayerSettings.companyName}");
        }

        /// <summary>Builds the release player for the active platform to the -releaseOut path.</summary>
        [MenuItem("Aeternal/Build Release Player")]
        public static void Build()
        {
            Apply();
            string output = Argument("-releaseOut") ?? Path.Combine("Builds", ProductName, ProductName + Extension());
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));
            var options = new BuildPlayerOptions
            {
                scenes = Array.ConvertAll(Array.FindAll(EditorBuildSettings.scenes, s => s.enabled), s => s.path),
                locationPathName = output,
                target = EditorUserBuildSettings.activeBuildTarget,
                options = BuildOptions.None, // no Development Build: debug shortcuts and the playtest driver are compiled out
            };
            var report = BuildPipeline.BuildPlayer(options);
            Debug.Log($"[ReleaseBuild] {report.summary.result}: {output} ({report.summary.totalSize / (1024 * 1024)} MB, {report.summary.totalErrors} errors)");
            if (Application.isBatchMode) EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
        }

        static string Extension()
        {
            switch (EditorUserBuildSettings.activeBuildTarget)
            {
                case BuildTarget.StandaloneOSX: return ".app";
                case BuildTarget.StandaloneWindows:
                case BuildTarget.StandaloneWindows64: return ".exe";
                default: return "";
            }
        }

        static string Argument(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
    }
}
