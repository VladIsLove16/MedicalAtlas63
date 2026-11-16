using System;
using System.IO;
using Atlas.Prototype;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Atlas.Prototype.Editor
{
    /// <summary>
    /// Repeatable editor-only Android build; no runtime dependency on UnityEditor.
    /// An APK build is not the same as a successful test on a physical device.
    /// </summary>
    public static class AtlasPrototypeBuild
    {
        private const string ScenePath = "Assets/Atlas/Prototype/Scenes/LearningPrototype.unity";

        [MenuItem("Tools/Medical Atlas/Build Learning Prototype APK")]
        public static void BuildAndroid()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
                throw new InvalidOperationException("LearningPrototype.unity does not exist. " +
                    "Run Tools > Medical Atlas > Create Learning Prototype first.");

            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
                throw new InvalidOperationException("Android Build Support is not installed in Unity Hub.");

            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android &&
                !EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android))
                throw new InvalidOperationException("Unity could not switch to Android build target.");

            EditorUserBuildSettings.buildAppBundle = false;

            var projectRoot = Directory.GetParent(Application.dataPath).FullName;
            var outputDir = Path.Combine(projectRoot, "Builds");
            var verificationDir = Path.Combine(projectRoot, "work", "verification");
            Directory.CreateDirectory(outputDir);
            Directory.CreateDirectory(verificationDir);
            var apkPath = Path.Combine(outputDir, "MedicalAtlasLearningPrototype.apk");
            var summaryPath = Path.Combine(verificationDir, "AndroidBuildSummary.txt");

            var options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = apkPath,
                target = BuildTarget.Android,
                options = BuildOptions.None
            };

            var report = BuildPipeline.BuildPlayer(options);
            var summary = report.summary;
            File.WriteAllText(summaryPath,
                "UTC: " + DateTime.UtcNow.ToString("O") + Environment.NewLine +
                "Unity: " + Application.unityVersion + Environment.NewLine +
                "Scene: " + ScenePath + Environment.NewLine +
                "Result: " + summary.result + Environment.NewLine +
                "Warnings: " + summary.totalWarnings + Environment.NewLine +
                "Errors: " + summary.totalErrors + Environment.NewLine +
                "Duration: " + summary.totalTime + Environment.NewLine +
                "Output: " + apkPath + Environment.NewLine);

            if (summary.result != BuildResult.Succeeded || !File.Exists(apkPath))
                throw new InvalidOperationException("Android build failed. Inspect Unity Editor.log and " +
                    summaryPath + " (result: " + summary.result + ").");

            Debug.Log("Medical Atlas Android APK created: " + apkPath +
                ". This build has NOT yet been tested on a physical Android device.");
        }
    }
}
