// Editor API doubles let us exercise the production exporter's failure paths
// without building a player or modifying the developer's Unity project.
using System;
using System.IO;

static class LauncherCleanupChecks
{
    static void Require(bool ok, string message)
    { if (!ok) throw new Exception(message); }

    static void Main(string[] args)
    {
        foreach (string test in new[] { "existing-folder", "missing-output", "existing-output", "wrong-target", "folder-is-file", "missing-fixture", "build-failure", "success" })
        {
            string root = Path.Combine(args[0], test);
            string project = Path.Combine(root, "Project");
            Directory.CreateDirectory(Path.Combine(project, "Assets"));
            Directory.SetCurrentDirectory(project);
            UnityEngine.Application.dataPath = Path.Combine(project, "Assets");
            UnityEditor.EditorApplication.ExitCode = -1;
            UnityEditor.AssetDatabase.Deleted = 0;
            UnityEditor.SceneManagement.EditorSceneManager.Closed = 0;
            UnityEditor.EditorUserBuildSettings.activeBuildTarget = test == "wrong-target" ? UnityEditor.BuildTarget.Other : UnityEditor.BuildTarget.VisionOS;
            var sdk = UnityEditor.PlayerSettings.VisionOS.sdkVersion = UnityEditor.VisionOSSdkVersion.Device;
            var profile = new UnityEditor.Build.Profile.BuildProfile();
            UnityEditor.Build.Profile.BuildProfile.SetActiveBuildProfile(profile);
            var scenes = new[] { new UnityEditor.EditorBuildSettingsScene("original", true) };
            UnityEditor.EditorBuildSettings.scenes = scenes;
            string temp = "Assets/DevelopmentLauncherTemporary";
            string output = Path.Combine(root, "Export");
            Environment.SetEnvironmentVariable("DYNO_LAUNCHER_EXPORT", test == "missing-output" ? null : output);
            Environment.SetEnvironmentVariable("DYNO_LAUNCHER_SDK", "simulator");
            if (test == "existing-output") Directory.CreateDirectory(output);
            if (test == "existing-folder")
            {
                Directory.CreateDirectory(temp);
                File.WriteAllText(temp + "/sentinel.txt", "user data");
                File.WriteAllText(temp + ".meta", "original guid");
            }
            if (test == "folder-is-file") File.WriteAllText(temp, "existing file");
            if (test != "missing-fixture")
            {
                string fixtures = Path.Combine(project, "Assets/Scenes");
                Directory.CreateDirectory(fixtures);
                File.WriteAllText(Path.Combine(fixtures, "LauncherSyntheticWorkspace.json"), "{}");
            }
            UnityEditor.BuildPipeline.Fail = test == "build-failure";
            DevelopmentLauncherExport.Run();
            Require(UnityEditor.EditorApplication.ExitCode == (test == "success" ? 0 : 1), test + ": exit status");
            Require(UnityEditor.PlayerSettings.VisionOS.sdkVersion == sdk, test + ": SDK restored");
            Require(ReferenceEquals(UnityEditor.Build.Profile.BuildProfile.GetActiveBuildProfile(), profile), test + ": profile restored");
            Require(ReferenceEquals(UnityEditor.EditorBuildSettings.scenes, scenes), test + ": scene list restored");
            bool owned = test == "missing-fixture" || test == "build-failure" || test == "success";
            Require(UnityEditor.AssetDatabase.Deleted == (owned ? 1 : 0), test + ": cleanup only owns newly created folder");
            Require(UnityEditor.SceneManagement.EditorSceneManager.Closed == (owned ? 1 : 0), test + ": rejected export preserves open scene");
            if (test == "existing-folder")
            {
                Require(File.ReadAllText(temp + "/sentinel.txt") == "user data", "Existing folder content survives");
                Require(File.ReadAllText(temp + ".meta") == "original guid", "Existing metadata survives");
            }
            else if (test == "folder-is-file") Require(File.ReadAllText(temp) == "existing file", "Existing file survives create failure");
            else Require(!Directory.Exists(temp), test + ": no temporary folder left");
            Console.WriteLine("PASS " + test);
        }
        Console.WriteLine("LAUNCHER_CLEANUP_CHECKS_PASSED: 8 cases");
    }
}

namespace UnityEngine
{
    public static class Application { public static bool isBatchMode = true; public static string dataPath; }
    public class GameObject { public GameObject() {} public GameObject(string name) {} public T AddComponent<T>() where T : new() { return new T(); } }
    public class Material {}
    public class TextAsset {}
    public static class Debug { public static void Log(object value) {} public static void LogException(Exception error) {} }
}
namespace SuperVision.CourseStart
{
    public class PlaceholderCourseView { public UnityEngine.Material material; public UnityEngine.GameObject holdPrefab, environmentPrefab; public CliffStyle cliffStyle = new CliffStyle(); }
    public class CliffStyle { public UnityEngine.GameObject summitRock; }
    public class DevelopmentCourseController { public UnityEngine.TextAsset syntheticInput; public PlaceholderCourseView courseView; }
}
public static class ReachMeasurementSetup { public const string ScenePath = "original-scene"; }
public static class ForestEnvironmentSceneSetup
{
    public static UnityEditor.EditorBuildSettingsScene[] MainAndForestScenes => new[]
    {
        new UnityEditor.EditorBuildSettingsScene(ReachMeasurementSetup.ScenePath, true),
        new UnityEditor.EditorBuildSettingsScene(SuperVision.CourseStart.ForestEnvironmentScene.Path, true)
    };
}
namespace UnityEditor
{
    public enum BuildTarget { VisionOS, Other }
    public enum VisionOSSdkVersion { Device, Simulator }
    public enum BuildOptions { Development }
    public static class PlayerSettings { public static class VisionOS { public static VisionOSSdkVersion sdkVersion; } }
    public static class EditorUserBuildSettings { public static BuildTarget activeBuildTarget; }
    public static class EditorApplication { public static int ExitCode; public static void Exit(int code) { ExitCode = code; } }
    public class EditorBuildSettingsScene { public EditorBuildSettingsScene(string path, bool enabled) {} }
    public static class EditorBuildSettings { public static EditorBuildSettingsScene[] scenes; }
    public static class AssetDatabase
    {
        public static int Deleted;
        public static void Refresh() {}
        public static void SaveAssets() {}
        public static T LoadAssetAtPath<T>(string path) where T : new() { return new T(); }
        public static bool DeleteAsset(string path)
        {
            Deleted++;
            if (Directory.Exists(path)) Directory.Delete(path, true);
            if (File.Exists(path + ".meta")) File.Delete(path + ".meta");
            return true;
        }
    }
    public struct BuildPlayerOptions { public string[] scenes; public BuildTarget target; public string locationPathName; public BuildOptions options; }
    public static class BuildPipeline
    {
        public static bool Fail;
        public static Build.Reporting.BuildReport BuildPlayer(BuildPlayerOptions options)
        {
            if (Fail) throw new InvalidOperationException("Simulated build failure");
            Directory.CreateDirectory(options.locationPathName);
            File.WriteAllText(Path.Combine(options.locationPathName, "ReachMeasureIntegration.json"), "{}");
            File.WriteAllText(Path.Combine(options.locationPathName, "UnityMetalMainApp.swift"), "ReachUnityRootView()\n.defaultSize(width: 520, height: 300)");
            return new Build.Reporting.BuildReport();
        }
    }
}
namespace UnityEditor.Build.Profile
{
    public class BuildProfile
    {
        static BuildProfile active;
        public static BuildProfile GetActiveBuildProfile() { return active; }
        public static void SetActiveBuildProfile(BuildProfile profile) { active = profile; }
    }
}
namespace UnityEditor.Build.Reporting
{
    public enum BuildResult { Succeeded }
    public class BuildReport { public BuildSummary summary = new BuildSummary(); }
    public class BuildSummary { public BuildResult result = BuildResult.Succeeded; }
}
namespace UnityEditor.SceneManagement
{
    public enum OpenSceneMode { Single }
    public enum NewSceneMode { Single }
    public enum NewSceneSetup { EmptyScene }
    public static class EditorSceneManager
    {
        public static int Closed;
        public static object OpenScene(string path, OpenSceneMode mode) { return new object(); }
        public static void SaveScene(object scene, string path) { File.WriteAllText(path, "temporary scene"); }
        public static void NewScene(NewSceneSetup setup, NewSceneMode mode) { Closed++; }
    }
}
namespace UnityEditor.iOS.Xcode
{
    public class PlistDocument
    {
        public PlistElement root = new PlistElement();
        public void ReadFromFile(string path) {}
        public void WriteToFile(string path) {}
    }
    public class PlistElement { public void SetBoolean(string key, bool value) {} }
}

public static class GloveEditorAssets { public static void Configure(SuperVision.CourseStart.PlaceholderCourseView view) {} }

public static class TitleSceneBuildProcessor
{
    public static void Configure(object scene)
    {
        if (!File.Exists("Assets/Scenes/LauncherSyntheticWorkspace.json"))
            throw new InvalidOperationException("Synthetic fixture missing");
    }
}
