using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.iOS.Xcode;
using UnityEngine;

public static class FloatingMergeIdentityChecks
{
    public static void Run()
    {
        string root = Path.Combine(Path.GetTempPath(), "dyno-identity-" + Guid.NewGuid());
        string priorDemo = Environment.GetEnvironmentVariable("DYNO_FLOATING_DEMO");
        string priorPersonal = Environment.GetEnvironmentVariable("DYNO_PERSONALIZED");
        try
        {
            Directory.CreateDirectory(root);
            var configure = typeof(SuperVisionVisionOSPostprocessor).GetMethod("ConfigureAppIdentity", BindingFlags.NonPublic | BindingFlags.Static);
            foreach (string mode in new[] { "normal", "demo", "personalized", "both" })
            {
                Environment.SetEnvironmentVariable("DYNO_FLOATING_DEMO", mode == "demo" || mode == "both" ? "1" : null);
                Environment.SetEnvironmentVariable("DYNO_PERSONALIZED", mode == "personalized" || mode == "both" ? "1" : null);
                var plist = new PlistDocument(); plist.Create();
                plist.root.SetString("CFBundleVersion", "742");
                plist.WriteToFile(Path.Combine(root, "Info.plist"));
                var project = new PBXProject();
                project.ReadFromFile(Environment.GetEnvironmentVariable("DYNO_IDENTITY_PBX_FIXTURE"));
                string target = project.GetUnityMainTargetGuid();
                configure.Invoke(null, new object[] { root, project, target });
                configure.Invoke(null, new object[] { root, project, target });
                plist.ReadFromFile(Path.Combine(root, "Info.plist"));
                bool personal = mode == "personalized" || mode == "both";
                string expectedID = personal ? "com.dyno.personalized18" : mode == "demo" ? "dev.supervision.floatingdemo" : "com.SuperVision.DYNO";
                string expectedName = personal ? "DYNO Generated 18" : mode == "demo" ? "DYNO Floating Demo" : "DYNO";
                Check(project.GetBuildPropertyForAnyConfig(target, "PRODUCT_BUNDLE_IDENTIFIER") == expectedID, mode + " bundle");
                Check(plist.root["CFBundleDisplayName"].AsString() == expectedName, mode + " name");
                Check(plist.root["CFBundleVersion"].AsString() == (mode == "demo" ? "23" : "742"), mode + " version");
            }
            Debug.Log("FLOATING_MERGE_IDENTITY_CHECKS_PASSED: normal, demo, personalized, precedence, repeated postprocess");
            EditorApplication.Exit(0);
        }
        catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
        finally
        {
            Environment.SetEnvironmentVariable("DYNO_FLOATING_DEMO", priorDemo);
            Environment.SetEnvironmentVariable("DYNO_PERSONALIZED", priorPersonal);
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }
    static void Check(bool value, string message) { if (!value) throw new Exception(message); }
}
