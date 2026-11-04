#if UNITY_EDITOR_OSX
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Profile;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using SuperVision.CourseStart;

// Batch-only developer build; never overwrites the team measurement scene/profile.
public static class DevelopmentLauncherExport
{
    public static void Run()
    {
        const string folder = "Assets/DevelopmentLauncherTemporary";
        var sdk = PlayerSettings.VisionOS.sdkVersion;
        var profile = BuildProfile.GetActiveBuildProfile();
        var scenes = EditorBuildSettings.scenes;
        int exit = 1;
        bool createdTemporaryFolder = false;
        try
        {
            if (!Application.isBatchMode || EditorUserBuildSettings.activeBuildTarget != BuildTarget.VisionOS)
                throw new InvalidOperationException("Batch mode with -buildTarget VisionOS required");
            string output = Environment.GetEnvironmentVariable("DYNO_LAUNCHER_EXPORT");
            if (string.IsNullOrEmpty(output) || Directory.Exists(output) || Directory.Exists(folder))
                throw new InvalidOperationException("Fresh export and temporary folders required");
            Directory.CreateDirectory(folder);
            createdTemporaryFolder = true;
            AssetDatabase.Refresh();
            var scene = EditorSceneManager.OpenScene(ReachMeasurementSetup.ScenePath, OpenSceneMode.Single);
            TitleSceneBuildProcessor.Configure(scene);
            string scenePath = folder + "/Launcher.unity";
            EditorSceneManager.SaveScene(scene, scenePath);
            PlayerSettings.VisionOS.sdkVersion = Environment.GetEnvironmentVariable("DYNO_LAUNCHER_SDK") == "device" ? VisionOSSdkVersion.Device : VisionOSSdkVersion.Simulator;
            BuildProfile.SetActiveBuildProfile(null);
            // Reuse the existing measurement integration (resources and platform adapter).
            EditorBuildSettings.scenes = ForestEnvironmentSceneSetup.MainAndForestScenes;
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { scenePath, ForestEnvironmentScene.Path }, target = BuildTarget.VisionOS, locationPathName = output, options = BuildOptions.Development });
            if (report.summary.result != BuildResult.Succeeded || !File.Exists(Path.Combine(output, "ReachMeasureIntegration.json")))
                throw new InvalidOperationException("Measurement integration/export failed");
            Debug.Log("DEVELOPMENT_LAUNCHER_EXPORT_PASSED"); exit = 0;
        }
        catch (Exception error) { Debug.LogException(error); }
        finally
        {
            // A rejected export must not delete a folder owned by an earlier run or the user.
            if (createdTemporaryFolder)
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                AssetDatabase.DeleteAsset(folder);
            }
            PlayerSettings.VisionOS.sdkVersion = sdk;
            BuildProfile.SetActiveBuildProfile(profile); EditorBuildSettings.scenes = scenes;
            AssetDatabase.SaveAssets();
        }
        EditorApplication.Exit(exit);
    }
}
#endif
