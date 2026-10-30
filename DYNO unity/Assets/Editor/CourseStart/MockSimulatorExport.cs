#if UNITY_EDITOR_OSX
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Profile;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using SuperVision.CourseStart;

public static class MockSimulatorExport
{
    public static void Run()
    {
        string folder = "Assets/CourseStartSimulatorTemporary";
        var originalSdk = PlayerSettings.VisionOS.sdkVersion;
        var originalProfile = BuildProfile.GetActiveBuildProfile();
        int result = 1;
        try
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.VisionOS) throw new Exception("Expected visionOS build target");
            Directory.CreateDirectory(folder);
            File.Copy("Assets/Editor/CourseStart/Fixtures/SyntheticWorkspace.json", folder + "/fixture.json", true);
            AssetDatabase.Refresh();
            var scene = EditorSceneManager.OpenScene("Assets/Scenes/ReachMeasurement_Preview.unity", OpenSceneMode.Single);
            foreach (var root in scene.GetRootGameObjects())
                if (root.name != "XR Origin (VR)" && root.name != "AR Session" && root.name != "XR Interaction Manager" && root.name != "Directional Light" && root.name != "Global Volume") UnityEngine.Object.DestroyImmediate(root);
            var preview = new GameObject("SIMULATED Course Preview").AddComponent<MockCourseStart>();
            preview.simulatorFixture = AssetDatabase.LoadAssetAtPath<TextAsset>(folder + "/fixture.json");
            preview.previewMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/MeasurementPreviewUnlit.mat");
            if (preview.previewMaterial == null) throw new Exception("Preview material missing");
            preview.autoStartPreview = false;
            preview.simulatorWorkflow = true;
            string scenePath = folder + "/Preview.unity"; EditorSceneManager.SaveScene(scene, scenePath);
            PlayerSettings.VisionOS.sdkVersion = Environment.GetEnvironmentVariable("MOCK_PREVIEW_SDK") == "device" ? VisionOSSdkVersion.Device : VisionOSSdkVersion.Simulator;
            BuildProfile.SetActiveBuildProfile(null);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] {scenePath}, target = BuildTarget.VisionOS, locationPathName = Environment.GetEnvironmentVariable("MOCK_SIM_EXPORT"), options = BuildOptions.Development });
            if (report.summary.result != BuildResult.Succeeded) throw new Exception("Export failed: " + report.summary.result);
            var plist = new UnityEditor.iOS.Xcode.PlistDocument();
            string plistPath = Path.Combine(Environment.GetEnvironmentVariable("MOCK_SIM_EXPORT"), "Info.plist");
            plist.ReadFromFile(plistPath); plist.root.SetBoolean("CourseStartPreview", true); plist.WriteToFile(plistPath);
            Debug.Log("MOCK_SIM_EXPORT_PASSED");
            result = 0;
        }
        catch (Exception e) { Debug.LogException(e); }
        finally { EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single); AssetDatabase.DeleteAsset(folder); PlayerSettings.VisionOS.sdkVersion = originalSdk; BuildProfile.SetActiveBuildProfile(originalProfile); AssetDatabase.SaveAssets(); }
        EditorApplication.Exit(result);
    }
}
#endif
