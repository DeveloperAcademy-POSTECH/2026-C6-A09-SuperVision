#if UNITY_EDITOR_OSX
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.iOS.Xcode;
using UnityEngine;

// Run against a disposable existing export: DYNO_ICONS_EXPORT=<path> Unity
// -batchmode -buildTarget VisionOS -executeMethod DynoBuildIconsChecks.Run.
public static class DynoBuildIconsChecks
{
    public static void Run()
    {
        int exit = 1;
        string personalized = Environment.GetEnvironmentVariable("DYNO_PERSONALIZED");
        try
        {
            string root = Environment.GetEnvironmentVariable("DYNO_ICONS_EXPORT");
            if (string.IsNullOrEmpty(root)) throw new InvalidOperationException("DYNO_ICONS_EXPORT required");
            // Reproduce the historical EXP leak into Release.
            Environment.SetEnvironmentVariable("DYNO_PERSONALIZED", "1");
            SuperVisionVisionOSPostprocessor.Apply(root);
            string path = Path.Combine(root, "Unity-VisionOS.xcodeproj/project.pbxproj");
            string first = File.ReadAllText(path);
            SuperVisionVisionOSPostprocessor.Apply(root);
            if (File.ReadAllText(path) != first) throw new Exception("Repeated Apply changed project");
            var project = new PBXProject(); project.ReadFromFile(path);
            string target = project.TargetGuidByName("Unity-VisionOS");
            foreach (string config in project.BuildConfigNames())
            {
                string expected = config == "Debug" ? "DYNODevelopmentIcon" :
                    config == "Experiment" ? "DYNOExperimentIcon" : "DYNOAppIcon";
                string actual = project.GetBuildPropertyForConfig(project.BuildConfigByName(target, config),
                    "ASSETCATALOG_COMPILER_APPICON_NAME");
                if (actual != expected) throw new Exception(config + ": " + actual);
            }
            Debug.Log("DYNO_BUILD_ICONS_PASSED: personalized option, all configurations, repeated Apply");
            exit = 0;
        }
        catch (Exception error) { Debug.LogException(error); }
        finally { Environment.SetEnvironmentVariable("DYNO_PERSONALIZED", personalized); }
        EditorApplication.Exit(exit);
    }
}
#endif
