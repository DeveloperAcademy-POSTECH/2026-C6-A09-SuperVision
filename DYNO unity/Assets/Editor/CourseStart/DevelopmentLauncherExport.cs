#if UNITY_EDITOR_OSX
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Profile;
using UnityEditor.Build.Reporting;
using UnityEditor.iOS.Xcode;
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
            File.Copy(Path.Combine(Directory.GetParent(Application.dataPath).Parent.FullName, "Docs/ReachWorkspaceExamples/bilateral/workspace.json"), folder + "/fixture.json");
            AssetDatabase.Refresh();
            var scene = EditorSceneManager.OpenScene(ReachMeasurementSetup.ScenePath, OpenSceneMode.Single);
            var root = new GameObject("Development launcher course");
            var view = root.AddComponent<PlaceholderCourseView>();
            view.material = AssetDatabase.LoadAssetAtPath<Material>("Assets/MeasurementPreviewUnlit.mat");
            if (view.material == null) throw new InvalidOperationException("Preview material missing");
            view.holdPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Hold_Base.prefab");
            if (view.holdPrefab == null) throw new InvalidOperationException("Team hold prefab missing");
            view.environmentPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Environment/ClimbEnvironment.prefab");
            view.cliffStyle.summitRock = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ThirdParty/KenneyNature/rock_largeA.fbx");
            GloveEditorAssets.Configure(view);
            var controller = root.AddComponent<DevelopmentCourseController>();
            controller.syntheticInput = AssetDatabase.LoadAssetAtPath<TextAsset>(folder + "/fixture.json");
            controller.courseView = view;
            string scenePath = folder + "/Launcher.unity";
            EditorSceneManager.SaveScene(scene, scenePath);
            PlayerSettings.VisionOS.sdkVersion = Environment.GetEnvironmentVariable("DYNO_LAUNCHER_SDK") == "device" ? VisionOSSdkVersion.Device : VisionOSSdkVersion.Simulator;
            BuildProfile.SetActiveBuildProfile(null);
            // Reuse the existing measurement integration (resources and platform adapter).
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ReachMeasurementSetup.ScenePath, true) };
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { scenePath }, target = BuildTarget.VisionOS, locationPathName = output, options = BuildOptions.Development });
            if (report.summary.result != BuildResult.Succeeded || !File.Exists(Path.Combine(output, "ReachMeasureIntegration.json")))
                throw new InvalidOperationException("Measurement integration/export failed");
            var entries = Directory.GetFiles(output, "UnityMetalMainApp.swift", SearchOption.AllDirectories);
            if (entries.Length != 1) throw new InvalidOperationException("Unexpected app entry point");
            string entry = File.ReadAllText(entries[0]);
            if (!entry.Contains("ReachUnityRootView()")) throw new InvalidOperationException("Measurement entry point missing");
            entry = entry.Replace("ReachUnityRootView()", "RehabSettingsBridgePOCView()");
            const string anchor = ".defaultSize(width: 520, height: 300)";
            int sceneIndex = entry.IndexOf(anchor, StringComparison.Ordinal);
            if (sceneIndex < 0 || entry.IndexOf(anchor, sceneIndex + anchor.Length, StringComparison.Ordinal) >= 0)
                throw new InvalidOperationException("Unexpected results window declaration");
            string pauseScene = "\n" +
                "        WindowGroup(id: \"development-cue\") { DevelopmentGameCueWindow() }\n" +
                "            .windowStyle(.plain)\n" +
                "            .windowResizability(.contentSize)\n" +
                "        WindowGroup(id: \"development-pause\") { DevelopmentPausePanel() }\n" +
                "            .windowStyle(.plain)\n" +
                "            .windowResizability(.contentSize)\n" +
                "            .defaultWindowPlacement { _, context in\n" +
                "                if let cue = context.windows.first(where: { $0.id == \"development-cue\" }) {\n" +
                "                    return WindowPlacement(.trailing(cue), size: CGSize(width: 188, height: 240))\n" +
                "                }\n" +
                "                return WindowPlacement()\n" +
                "            }\n" +
                "        WindowGroup(id: \"development-game-menu\") { DevelopmentGameMenuWindow() }\n" +
                "            .windowStyle(.plain)\n" +
                "            .windowResizability(.contentSize)\n" +
                "            .defaultWindowPlacement { _, context in\n" +
                "                if let timer = context.windows.first(where: { $0.id == \"development-pause\" }) {\n" +
                "                    return WindowPlacement(.leading(timer), size: CGSize(width: 520, height: 600))\n" +
                "                }\n" +
                "                return WindowPlacement()\n" +
                "            }\n";
            entry = entry.Insert(sceneIndex + anchor.Length, pauseScene);
            File.WriteAllText(entries[0], entry);
            var plist = new PlistDocument(); string info = Path.Combine(output, "Info.plist");
            plist.ReadFromFile(info); plist.root.SetBoolean("DevelopmentLauncher", true); plist.WriteToFile(info);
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
