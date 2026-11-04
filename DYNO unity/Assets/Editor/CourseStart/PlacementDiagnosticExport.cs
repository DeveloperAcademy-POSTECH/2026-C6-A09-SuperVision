#if UNITY_EDITOR_OSX
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Profile;
using UnityEditor.Build.Reporting;
using UnityEngine;
using SuperVision.CourseStart;

// Explicit diagnostic build only. The normal app has no recorder or diagnostic define.
public static class PlacementDiagnosticExport
{
    public static void Run()
    {
        var profile=BuildProfile.GetActiveBuildProfile();
        var scenes=EditorBuildSettings.scenes;
        var sdk=PlayerSettings.VisionOS.sdkVersion;
        var product=PlayerSettings.productName;
        var identifier=PlayerSettings.GetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.VisionOS);
        int exit=1;
        try {
            var output=Environment.GetEnvironmentVariable("DYNO_DIAGNOSTIC_EXPORT");
            if(!Application.isBatchMode || EditorUserBuildSettings.activeBuildTarget!=BuildTarget.VisionOS || string.IsNullOrEmpty(output) || Directory.Exists(output))
                throw new InvalidOperationException("Fresh diagnostic export path and batch VisionOS required");
            BuildProfile.SetActiveBuildProfile(null);
            EditorBuildSettings.scenes=ForestEnvironmentSceneSetup.MainAndForestScenes;
            PlayerSettings.VisionOS.sdkVersion=VisionOSSdkVersion.Device;
            PlayerSettings.productName="DYNO Pose 47";
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.VisionOS,"dev.supervision.pose47");
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes=new[]{ReachMeasurementSetup.ScenePath,ForestEnvironmentScene.Path},target=BuildTarget.VisionOS,locationPathName=output,
                options=BuildOptions.None,extraScriptingDefines=Environment.GetEnvironmentVariable("DYNO_POSE_OBSERVE_ONLY")=="1"
                    ?new[]{"DYNO_PLACEMENT_DIAGNOSTICS","DYNO_POSE_OBSERVE_ONLY"}:new[]{"DYNO_PLACEMENT_DIAGNOSTICS"}
            });
            if(report.summary.result!=BuildResult.Succeeded)throw new Exception("Diagnostic export failed");
            Debug.Log("PLACEMENT_DIAGNOSTIC_EXPORT_PASSED recorder=v3-input-application");exit=0;
        } catch(Exception e) { Debug.LogException(e); }
        finally {
            PlayerSettings.productName=product;
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.VisionOS,identifier);
            PlayerSettings.VisionOS.sdkVersion=sdk;
            BuildProfile.SetActiveBuildProfile(profile);EditorBuildSettings.scenes=scenes;
            AssetDatabase.SaveAssets();
        }
        EditorApplication.Exit(exit);
    }
}
#endif
