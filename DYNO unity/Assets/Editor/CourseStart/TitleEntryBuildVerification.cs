#if UNITY_EDITOR_OSX
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Profile;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using SuperVision.CourseStart;

// Reproduce the team's ordinary measurement-profile build, with Development Build disabled.
public static class TitleEntryBuildVerification
{
    public static void Run()
    {
        var profile = BuildProfile.GetActiveBuildProfile();
        var scenes = EditorBuildSettings.scenes;
        var sdk = PlayerSettings.VisionOS.sdkVersion;
        int exit = 1;
        try
        {
            string output = Environment.GetEnvironmentVariable("DYNO_TITLE_EXPORT");
            if (!Application.isBatchMode || EditorUserBuildSettings.activeBuildTarget != BuildTarget.VisionOS ||
                string.IsNullOrEmpty(output) || Directory.Exists(output))
                throw new InvalidOperationException("Batch VisionOS and a fresh DYNO_TITLE_EXPORT directory required");
            if(Environment.GetEnvironmentVariable("DYNO_PERSONALIZED")=="1")GeneratedCourseChecks.Verify();
            var scene = EditorSceneManager.OpenScene(ReachMeasurementSetup.ScenePath);
            TitleSceneBuildProcessor.Configure(scene);
            TitleSceneBuildProcessor.Configure(scene);
            var controllers = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<DevelopmentCourseController>(true)).ToArray();
            if (controllers.Length != 1 || controllers[0].syntheticInput == null || controllers[0].courseView == null)
                throw new InvalidOperationException("Title composition must be complete and idempotent");
            // Discard the in-memory check. Build the unchanged source scene through IProcessSceneWithReport.
            EditorSceneManager.OpenScene(ReachMeasurementSetup.ScenePath);
            BuildProfile.SetActiveBuildProfile(null);
            EditorBuildSettings.scenes = ForestEnvironmentSceneSetup.MainAndForestScenes;
            PlayerSettings.VisionOS.sdkVersion = Environment.GetEnvironmentVariable("DYNO_TITLE_SDK") == "device"
                ? VisionOSSdkVersion.Device : VisionOSSdkVersion.Simulator;
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { ReachMeasurementSetup.ScenePath, ForestEnvironmentScene.Path }, target = BuildTarget.VisionOS,
                locationPathName = output, options = BuildOptions.None
            });
            if (report.summary.result != BuildResult.Succeeded || (report.summary.options & BuildOptions.Development) != 0)
                throw new InvalidOperationException("Ordinary export failed or Development Build was enabled");
            var entry = Directory.GetFiles(output, "UnityMetalMainApp.swift", SearchOption.AllDirectories).Single();
            string original = File.ReadAllText(entry);
            SuperVisionVisionOSPostprocessor.Apply(output);
            SuperVisionVisionOSPostprocessor.Apply(output);
            if (File.ReadAllText(entry) != original || original.Contains("ReachUnityRootView()"))
                throw new InvalidOperationException("Repeated integration changed the title entry");
            foreach (string id in new[] { "rehab-settings", "development-cue", "development-pause", "development-game-menu", "development-checkpoint-tutorial" })
                if (original.Split(new[] { id == "rehab-settings" ? "WindowGroup(id: \"" + id + "\", for: String.self)" : "DevelopmentGameControlScene(id: \"" + id + "\")" }, StringSplitOptions.None).Length != 2)
                    throw new InvalidOperationException("Missing or duplicate window: " + id);
            Debug.Log("TITLE_ENTRY_ORDINARY_EXPORT_PASSED: non-development measurement scene, game dependencies, idempotent integration");
            exit = 0;
        }
        catch (Exception error) { Debug.LogException(error); }
        finally
        {
            BuildProfile.SetActiveBuildProfile(profile);
            EditorBuildSettings.scenes = scenes;
            PlayerSettings.VisionOS.sdkVersion = sdk;
            AssetDatabase.SaveAssets();
        }
        EditorApplication.Exit(exit);
    }
}
#endif
