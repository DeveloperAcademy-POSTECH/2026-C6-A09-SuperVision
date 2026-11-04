#if UNITY_EDITOR_OSX
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Profile;
using UnityEngine;

// Export migration regressions: existing mixed/full outputs must receive #50 too.
public static class ImmersiveHandsVerification
{
    public static void Run()
    {
        var profile = BuildProfile.GetActiveBuildProfile();
        var scenes = EditorBuildSettings.scenes;
        int exit = 1;
        try
        {
            const string visibility = ".upperLimbVisibility(VisionOSUpperLimbVisibility)";
            const string previous = ".upperLimbVisibility(measuring ? VisionOSUpperLimbVisibility : .hidden)";
            const string hidden = ".upperLimbVisibility(measuring ? VisionOSUpperLimbVisibility : ([6, 8].contains(gamePhase) ? .visible : .hidden))";
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssetPath("Packages/com.unity.xr.visionos/package.json");
            string template = File.ReadAllText(Path.Combine(package.resolvedPath, "Runtime/Plugins/visionos/UnityCompositorSpace.swift"));
            string legacy = SuperVisionVisionOSPostprocessor.ConfigureMeasurementImmersionCode(template, false);
            string fresh = SuperVisionVisionOSPostprocessor.ConfigureMeasurementImmersionCode(template, true);
            Check(legacy.Contains(visibility) && !legacy.Contains(hidden), "Legacy POC keeps configured visibility");
            Check(fresh.Contains(hidden) && !fresh.Contains(visibility), "Title profile scopes hiding to full");
            Check(SuperVisionVisionOSPostprocessor.ConfigureMeasurementImmersionCode(legacy, true) == fresh,
                "Previously integrated output migrates to the fresh policy");
            Check(SuperVisionVisionOSPostprocessor.ConfigureMeasurementImmersionCode(fresh, true) == fresh,
                "Repeated integration is stable");
            string oldHands = fresh.Replace(hidden, previous).Replace("    @AppStorage(\"DYNO.Development.phase\") private var gamePhase = 0\n", "");
            Check(SuperVisionVisionOSPostprocessor.ConfigureMeasurementImmersionCode(oldHands, true) == fresh,
                "Previous #50 output migrates to menu policy");
            Check(fresh.Split(new[] { "private var gamePhase" }, StringSplitOptions.None).Length == 2,
                "Menu phase state inserted exactly once");
            bool rejected = false;
            try { SuperVisionVisionOSPostprocessor.ConfigureMeasurementImmersionCode(template.Replace(visibility, ""), true); }
            catch (InvalidOperationException) { rejected = true; }
            Check(rejected, "Unexpected package visibility declaration is rejected");

            string output = Environment.GetEnvironmentVariable("DYNO_HANDS_EXPORT");
            if (string.IsNullOrEmpty(output)) throw new InvalidOperationException("DYNO_HANDS_EXPORT is required");
            BuildProfile.SetActiveBuildProfile(null);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ReachMeasurementSetup.ScenePath, true) };
            SuperVisionVisionOSPostprocessor.Apply(output);
            var compositor = Directory.GetFiles(output, "UnityCompositorSpace.swift", SearchOption.AllDirectories);
            Check(compositor.Length == 1, "One real compositor output");
            string applied = File.ReadAllText(compositor[0]);
            SuperVisionVisionOSPostprocessor.Apply(output);
            Check(File.ReadAllText(compositor[0]) == applied && applied.Contains(hidden),
                "Real existing output migrates once and remains stable");
            Debug.Log("IMMERSIVE_HANDS_VERIFIED: legacy profile preserved; fresh/existing outputs agree; repeat stable; unknown template rejected; real export migrated twice");
            exit = 0;
        }
        catch (Exception error) { Debug.LogException(error); }
        finally
        {
            BuildProfile.SetActiveBuildProfile(profile);
            EditorBuildSettings.scenes = scenes;
        }
        EditorApplication.Exit(exit);
    }

    static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
#endif
