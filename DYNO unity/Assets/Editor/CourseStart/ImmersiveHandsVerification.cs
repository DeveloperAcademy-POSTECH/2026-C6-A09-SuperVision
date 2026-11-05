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
            const string menu = ".upperLimbVisibility(measuring ? VisionOSUpperLimbVisibility : ([6, 8].contains(gamePhase) ? .visible : .hidden))";
            const string phase = "    @AppStorage(\"DYNO.Development.phase\") private var gamePhase = 0\n";
            const string hidden = ".upperLimbVisibility([6, 8].contains(gamePhase) ? .visible : hands)";
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssetPath("Packages/com.unity.xr.visionos/package.json");
            string template = File.ReadAllText(Path.Combine(package.resolvedPath, "Runtime/Plugins/visionos/UnityCompositorSpace.swift"));
            string legacy = SuperVisionVisionOSPostprocessor.ConfigureMeasurementImmersionCode(template, false);
            string fresh = SuperVisionVisionOSPostprocessor.ConfigureMeasurementImmersionCode(template, true);
            Check(legacy.Contains(visibility) && !legacy.Contains(hidden), "Legacy POC keeps configured visibility");
            Check(fresh.Contains(hidden) && !fresh.Contains(visibility), "Game profile shows physical hands during menus");
            Check(SuperVisionVisionOSPostprocessor.ConfigureMeasurementImmersionCode(legacy, true) == fresh,
                "Previously integrated output migrates to the fresh policy");
            Check(SuperVisionVisionOSPostprocessor.ConfigureMeasurementImmersionCode(fresh, true) == fresh,
                "Repeated integration is stable");
            string beforeMenus = legacy.Replace(visibility, previous);
            string withMenus = beforeMenus.Replace(previous, menu).Replace("    @SceneBuilder var body:", phase + "    @SceneBuilder var body:");
            Check(SuperVisionVisionOSPostprocessor.ConfigureMeasurementImmersionCode(beforeMenus, true) == fresh &&
                SuperVisionVisionOSPostprocessor.ConfigureMeasurementImmersionCode(withMenus, true) == fresh,
                "Previous single-scene hand policies migrate to fixed roles");
            const string game = "spaceID: \"CompositorSpace\", style: .mixed, hands: .hidden";
            Check(fresh.Contains(game) && fresh.Contains("spaceID: \"ReachMeasurementSpace\", style: .mixed, hands: .visible"),
                "Separate mixed spaces preserve the game reveal and visible measurement hands");
            string fixedFull = fresh.Replace(game, game.Replace(".mixed", ".full")).Replace(phase, "")
                .Replace(hidden, ".upperLimbVisibility(hands)");
            Check(SuperVisionVisionOSPostprocessor.ConfigureMeasurementImmersionCode(fixedFull, true) == fresh,
                "Previous fixed full game migrates to mixed game with menu hands");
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
