// SuperVision — visionOS export integration (v2).
// Canonical Swift sources:
//   Native/AppUI/**/*.swift     -> Unity-VisionOS target
//   Native/SwiftCore/**/*.swift -> UnityFramework target
// UnityProject/Assets/**/Plugins/Native/*.swift are managed by Unity's native plugin importer.
// Editor-only source; never compile into the application itself.
#if UNITY_EDITOR_OSX
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.Build.Profile;
using UnityEditor.iOS.Xcode;
using UnityEngine;

public static class SuperVisionVisionOSPostprocessor
{
    private const string AppTargetName = "Unity-VisionOS";
    private const string FrameworkTargetName = "UnityFramework";
    private const string AppUIFolder = "Native/AppUI";
    private const string SwiftCoreFolder = "Native/SwiftCore";
    private const string RequiredAppUIView = "RehabBridgeProbeViews.swift";
    private const string OldAppUIProjectPath = "SuperVision/RehabBridgeProbeViews.swift";
    private const string WindowMarker = "// SUPERVISION AUTO WINDOW GROUPS";
    private const string PlainSplashWindowMarker = "// SUPERVISION SPLASH PLAIN WINDOW";
    private const string AppDisplayName = "DYNO";
    private const string AppBundleIdentifier = "com.SuperVision.DYNO";
    // Direct dummy-course launcher code is compiled only in Xcode's Debug configuration.
    private const string DevelopmentLauncherCompilationCondition = "DYNO_DEVELOPMENT_LAUNCHER";

    private sealed class SwiftSource
    {
        public string SourcePath;
        public string ProjectPath;
        public string TargetGuid;
    }

    [PostProcessBuild(11000)]
    public static void OnPostprocessBuild(BuildTarget target, string pathToBuiltProject)
    {
        if (target != BuildTarget.VisionOS) return;
        try { Apply(pathToBuiltProject); }
        catch (Exception error) { Debug.LogException(error); throw new UnityEditor.Build.BuildFailedException("ReachMeasure/SwiftUI integration failed: " + error.Message); }
    }

    [MenuItem("Tools/SuperVision/Apply SwiftUI to Existing visionOS Export...")]
    public static void ApplyToExistingExport()
    {
        string folder = EditorUtility.OpenFolderPanel(
            "Select Unity-generated visionOS Xcode export folder", "", "");
        if (string.IsNullOrEmpty(folder)) return;

        try
        {
            Apply(folder);
            EditorUtility.DisplayDialog(
                "SuperVision", "Swift files and WindowGroups synchronized. Open Xcode to build.", "OK");
        }
        catch (Exception ex)
        {
            Debug.LogError("[SuperVisionPostprocess] " + ex);
            EditorUtility.DisplayDialog("SuperVision — Integration failed", ex.Message, "OK");
        }
    }

    // Refresh Swift, resources and compositor settings without rebuilding unchanged IL2CPP.
    public static void SyncMeasurementExportBatch()
    {
        var previousProfile = BuildProfile.GetActiveBuildProfile();
        var previousScenes = EditorBuildSettings.scenes;
        try
        {
            string path = Environment.GetEnvironmentVariable("C6_MEASUREMENT_EXPORT");
            if (string.IsNullOrEmpty(path)) throw new InvalidOperationException("Missing C6_MEASUREMENT_EXPORT");
            BuildProfile.SetActiveBuildProfile(null);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ReachMeasurementSetup.ScenePath, true) };
            Apply(path);
            Apply(path); // Also verify idempotent registration on the real export.
        }
        catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); return; }
        finally
        {
            EditorBuildSettings.scenes = previousScenes;
            BuildProfile.SetActiveBuildProfile(previousProfile);
        }
        EditorApplication.Exit(0);
    }

    internal static void Apply(string buildPath)
    {
        // Requires <repository>/UnityProject (not a detached Unity project elsewhere).
        string repoRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
        string appFolder = Path.Combine(repoRoot, AppUIFolder);
        string coreFolder = Path.Combine(repoRoot, SwiftCoreFolder);

        string requiredUIView = Path.Combine(appFolder, RequiredAppUIView);
        if (!File.Exists(requiredUIView))
            throw new FileNotFoundException(
                "Required SwiftUI entry file not found at Native/AppUI/" + RequiredAppUIView +
                ". Keep Native and UnityProject next to each other in the Git repository.",
                requiredUIView);

        string exportRoot = Path.GetFullPath(buildPath);
        if (!Directory.Exists(exportRoot))
            throw new DirectoryNotFoundException("Xcode export folder not found: " + exportRoot);

        string[] xcodeProjects = Directory.GetDirectories(
            exportRoot, "*.xcodeproj", SearchOption.TopDirectoryOnly);
        if (xcodeProjects.Length != 1)
            throw new InvalidOperationException(
                "Expected exactly one .xcodeproj in export root: " + exportRoot +
                " (found " + xcodeProjects.Length + ").");

        string pbxPath = Path.Combine(xcodeProjects[0], "project.pbxproj");
        if (!File.Exists(pbxPath))
            throw new FileNotFoundException("Missing project.pbxproj", pbxPath);

        RequireCurrentMeasurementInterop(exportRoot);

        // Scope mixed immersion and environment permission to the measurement export.
        // The climbing profile retains its original rendering mode and permissions.
        var profile = BuildProfile.GetActiveBuildProfile();
        var scenes = profile != null && profile.overrideGlobalScenes ? profile.scenes : EditorBuildSettings.scenes;
        bool measurementOnly = ForestEnvironmentSceneSetup.IsMeasurementWithForest(
            scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray());
        if (measurementOnly)
        {
            string cppRoot = Path.Combine(exportRoot, "Il2CppOutputProject/Source/il2cppOutput");
            bool containsBridge = Directory.Exists(cppRoot) && Directory.EnumerateFiles(cppRoot, "*.cpp")
                .Any(file => File.ReadAllText(file).Contains("ReachUnityPlatformBridge"));
            bool containsNativeAccess = Directory.Exists(cppRoot) && Directory.EnumerateFiles(cppRoot, "*.cpp")
                .Any(file => File.ReadAllText(file).Contains("ReachVisionOSNativeAccess"));
            if (!containsBridge || !containsNativeAccess) throw new InvalidOperationException(
                "This export does not contain the full ReachMeasure Unity adapter. Export the updated Unity measurement Scene again; copying Swift files alone cannot update IL2CPP code.");
            if (!Directory.EnumerateFiles(cppRoot, "Assembly-CSharp*.cpp")
                    .Any(file => File.ReadAllText(file).Contains("RC_ReachSpeakClip")) ||
                !File.Exists(Path.Combine(exportRoot, "Libraries/Plugins/Native/ReachGuidanceFlow.mm")))
                throw new InvalidOperationException(
                    "This export predates recorded reach narration. Re-export the measurement scene from Unity before syncing Swift.");
            bool containsCourse = Directory.EnumerateFiles(cppRoot, "*.cpp")
                .Any(file => File.ReadAllText(file).Contains("DevelopmentCourseController"));
            if (!containsCourse) throw new InvalidOperationException(
                "This export has no title game controller. Rebuild the Unity measurement Scene; Swift-only reapply cannot add game content.");
            ConfigureMeasurementExport(exportRoot);
        }

        ConfigureMeasurementImmersionSelection(exportRoot, measurementOnly);
        foreach (string path in Directory.GetFiles(exportRoot, "UnitySwiftUISceneDelegate.swift", SearchOption.AllDirectories))
            File.WriteAllText(path, ConfigureSceneActivityCode(File.ReadAllText(path)));
        string[] compositorRenderers = Directory.GetFiles(
            exportRoot, "UnityAppController+Rendering+visionOS.mm", SearchOption.AllDirectories);
        if (compositorRenderers.Length != 1)
            throw new InvalidOperationException(
                "Expected exactly one UnityAppController+Rendering+visionOS.mm, found " + compositorRenderers.Length +
                ". Unity's visionOS compositor source changed; do not patch its background render loop automatically.");
        File.WriteAllText(compositorRenderers[0],
            ConfigureCompositorBackgroundPauseCode(File.ReadAllText(compositorRenderers[0])));

        string[] entrypoints = Directory.GetFiles(
            exportRoot, "UnityMetalMainApp.swift", SearchOption.AllDirectories);
        if (entrypoints.Length != 1)
            throw new InvalidOperationException(
                "Expected exactly one UnityMetalMainApp.swift, found " + entrypoints.Length +
                ". Unity XR package may have changed; do not modify @main automatically.");

        var project = new PBXProject();
        project.ReadFromFile(pbxPath);
        string appTarget = project.TargetGuidByName(AppTargetName);
        string frameworkTarget = project.TargetGuidByName(FrameworkTargetName);
        if (string.IsNullOrEmpty(appTarget) || string.IsNullOrEmpty(frameworkTarget))
            throw new InvalidOperationException(
                "Expected Xcode targets '" + AppTargetName + "' and '" + FrameworkTargetName +
                "'. Check target names in the Unity-generated Xcode project.");

        // Expose the Unity native guidance API to the app's Swift measurement recorder.
        const string guidanceHeaders = "SuperVision/ReachGuidanceNative";
        string headers = Path.Combine(exportRoot, guidanceHeaders);
        Directory.CreateDirectory(headers);
        File.Copy(Path.Combine(Application.dataPath, "Plugins/Native/ReachGuidanceFlow.h"), Path.Combine(headers, "ReachGuidanceFlow.h"), true);
        File.Copy(Path.Combine(repoRoot, "Native/Interop/ReachGuidance/module.modulemap"), Path.Combine(headers, "module.modulemap"), true);
        project.UpdateBuildProperty(appTarget, "SWIFT_INCLUDE_PATHS", new[] { "$(SRCROOT)/" + guidanceHeaders }, null);

        ConfigureAppIdentity(exportRoot, project, appTarget);
        ConfigureDevelopmentLauncherCompilation(project, appTarget, frameworkTarget);

        // Validate App entrypoint before mutating project or copying anything.
        string oldEntry = File.ReadAllText(entrypoints[0]);
        string newEntry = AddWindowGroups(oldEntry);
        if (measurementOnly)
        {
            newEntry = newEntry.Replace(".defaultSize(width: 600, height: 360)", ".defaultSize(width: 880, height: 750)")
                .Replace("ReachUnityRootView()", "RehabSettingsBridgePOCView()");
            newEntry = AddTitleGameWindows(newEntry);
        }

        RemoveRetiredMeasurementSources(project, exportRoot);
        const string probePlugin = "Libraries/Plugins/Native/RehabBridgeProbePlugin.swift";
        if (project.ContainsFileByProjectPath(probePlugin))
            File.Copy(Path.Combine(Application.dataPath, "Plugins/Native/RehabBridgeProbePlugin.swift"),
                Path.Combine(exportRoot, probePlugin), true);

        var sources = new List<SwiftSource>();
        AddSources(project, appFolder, "SuperVision/AppUI", appTarget, sources);
        AddSources(project, coreFolder, "SuperVision/SwiftCore", frameworkTarget, sources);

        // Refuse to silently create duplicate file references when a previous manual
        // Xcode integration registered the same name under a different path.
        string existingPbx = File.ReadAllText(pbxPath);
        foreach (SwiftSource source in sources)
        {
            if (!project.ContainsFileByProjectPath(source.ProjectPath) &&
                existingPbx.IndexOf(Path.GetFileName(source.SourcePath),
                    StringComparison.Ordinal) >= 0)
            {
                throw new InvalidOperationException(
                    "Potential duplicate Swift source already present in Xcode project: " +
                    Path.GetFileName(source.SourcePath) + ". Use a fresh Unity export, " +
                    "or remove the existing manual reference before retrying.");
            }
        }

        // Copy latest Git-managed source on every run (even if file is already registered).
        int appCount = 0;
        int coreCount = 0;
        int newReferences = 0;
        foreach (SwiftSource source in sources)
        {
            string outputPath = Path.Combine(exportRoot,
                source.ProjectPath.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath));
            File.Copy(source.SourcePath, outputPath, true);

            if (!project.ContainsFileByProjectPath(source.ProjectPath))
            {
                string fileGuid = project.AddFile(source.ProjectPath, source.ProjectPath,
                    PBXSourceTree.Source);
                project.AddFileToBuild(source.TargetGuid, fileGuid);
                newReferences++;
            }

            if (source.TargetGuid == appTarget) appCount++;
            else coreCount++;
        }

        SyncFolderReference(project, exportRoot,
            Path.Combine(repoRoot, "Native/Assets/DebugGameFixtures"),
            "SuperVision/DebugGameFixtures", appTarget);
        SyncFolderReference(project, exportRoot,
            Path.Combine(repoRoot, "Native/Assets/ReleaseGameProfiles"),
            "SuperVision/ReleaseGameProfiles", appTarget);

        foreach (string icon in DynoBuildIcons.Catalogs)
            SyncAssetCatalog(project, exportRoot,
                Path.Combine(repoRoot, "Native/Assets/" + icon + ".xcassets"),
                "SuperVision/" + icon + ".xcassets", appTarget);
        SyncFolderReference(project, exportRoot,
            Path.Combine(repoRoot, "Native/Assets/AppAudio"),
            "SuperVision/AppAudio", appTarget);
        const string languageSource = "SuperVision/AppUI/DYNOAppCapabilities.swift";
        string languageGuid = project.FindFileGuidByProjectPath(languageSource);
        project.RemoveFileFromBuild(frameworkTarget, languageGuid);
        project.AddFileToBuild(frameworkTarget, languageGuid);

        string[] stringCatalogs = { "Interface.xcstrings", "InfoPlist.xcstrings" };
        foreach (string name in stringCatalogs)
        {
            string path = "SuperVision/" + name;
            File.Copy(Path.Combine(repoRoot, "Native/Assets", name), Path.Combine(exportRoot, path), true);
            string guid = project.FindFileGuidByProjectPath(path);
            if (string.IsNullOrEmpty(guid))
                guid = project.AddFile(path, path, PBXSourceTree.Source);
            project.RemoveFileFromBuild(appTarget, guid);
            project.AddFileToBuildSection(appTarget, project.GetResourcesBuildPhaseByTarget(appTarget), guid);
        }

        // Render the same prefab inside the native title's layout. Re-export on
        // every build so prefab edits also update the bundled native preview.
        const string titleDioramaPath = "SuperVision/Resources/TitleDiorama.json";
        TitleDioramaExporter.Export(Path.Combine(exportRoot, titleDioramaPath));
        if (!project.ContainsFileByProjectPath(titleDioramaPath))
        {
            string guid = project.AddFile(titleDioramaPath, titleDioramaPath, PBXSourceTree.Source);
            project.AddFileToBuild(appTarget, guid);
        }
        if (measurementOnly)
        {
            SyncAssetCatalog(project, exportRoot,
                Path.Combine(repoRoot, "Native/Assets/ReachMeasure.xcassets"),
                "SuperVision/ReachMeasure.xcassets", appTarget);
        }

        // Write Xcode project once, after registration. Keep generated Unity @main intact.
        // Unity 6 exports unknown extensions as generic files. Xcode needs the
        // catalog file type to compile .lproj tables for each supported language.
        string serialized = project.WriteToString();
        foreach (string name in stringCatalogs)
            serialized = serialized.Replace("lastKnownFileType = file; name = " + name + ";",
                "lastKnownFileType = text.json.xcstrings; name = " + name + ";");
        File.WriteAllText(pbxPath, serialized);
        DynoBuildIcons.WriteSchemes(exportRoot);
        if (newEntry != oldEntry) File.WriteAllText(entrypoints[0], newEntry);

        // Do not double-register Swift native plugins imported by Unity.
        string finalPbx = File.ReadAllText(pbxPath);
        if (!finalPbx.Contains("GestureReachPlugin.swift") ||
            !finalPbx.Contains("RehabBridgeProbePlugin.swift"))
        {
            Debug.LogWarning("[SuperVisionPostprocess] Check Unity native plugins in UnityFramework. " +
                "GestureReachPlugin.swift or RehabBridgeProbePlugin.swift not found in pbxproj.");
        }

        if (measurementOnly)
        {
            File.WriteAllText(Path.Combine(exportRoot, "ReachMeasureIntegration.json"),
                "{\"flow\":\"ReachMeasure-measurement-results\",\"reportSchema\":16,\"handValidity\":\"ARKit-native\",\"renderer\":\"Unity\",\"ui\":\"original-SwiftUI\"}");
        }

        Debug.Log("[SuperVisionPostprocess] OK: AppUI=" + appCount +
            ", SwiftCore=" + coreCount + ", newReferences=" + newReferences +
            "; WindowGroups are present; output=" + exportRoot);
    }

    // An older player can still reference the retired native measurement API from IL2CPP.
    // Reject a Swift-only update before removing the Swift implementation from that export.
    internal static void RequireCurrentMeasurementInterop(string exportRoot)
    {
        string cppRoot = Path.Combine(exportRoot, "Il2CppOutputProject/Source/il2cppOutput");
        if (Directory.Exists(cppRoot) &&
            Directory.EnumerateFiles(cppRoot, "Assembly-CSharp*.cpp").Any(file =>
                File.ReadLines(file).Any(line => line.Contains("DEFAULT_CALL RC_MeasurementSetActive("))))
            throw new InvalidOperationException(
                "This export's IL2CPP code still uses the removed measurement plugin. Re-export from Unity into a new folder before building in Xcode.");
    }

    // Exact previously managed sources and resources. Incremental exports otherwise retain
    // deleted Swift sources and their PBXSourcesBuildPhase entries from the previous build.
    internal static void RemoveRetiredMeasurementSources(PBXProject project, string exportRoot)
    {
        foreach (string path in new[] {
            "SuperVision/AppUI/ReachMeasure/ReachRegionView.swift",
            "SuperVision/AppUI/ReachMeasure/TrackingGapSummary.swift",
            "SuperVision/AppUI/ReachMeasure/MovementInstructionVideo.swift",
            "SuperVision/AppUI/ReachMeasure/MovementSketch.swift",
            "Libraries/Plugins/Native/ReachMeasurementPlugin.swift",
            "SuperVision/ReachInstructionVideos"
        })
        {
            string guid = project.FindFileGuidByProjectPath(path);
            if (!string.IsNullOrEmpty(guid))
            {
                foreach (string targetName in new[] { AppTargetName, FrameworkTargetName })
                {
                    string target = project.TargetGuidByName(targetName);
                    if (!string.IsNullOrEmpty(target)) project.RemoveFileFromBuild(target, guid);
                }
                project.RemoveFile(guid);
            }
            string output = Path.Combine(exportRoot, path.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(output)) File.Delete(output);
        }
    }

    private static void AddSources(PBXProject project, string folder,
        string destinationBase, string targetGuid, List<SwiftSource> sources)
    {
        if (!Directory.Exists(folder)) return;

        string[] files = Directory.GetFiles(folder, "*.swift", SearchOption.AllDirectories)
            .OrderBy(x => x, StringComparer.Ordinal).ToArray();
        foreach (string file in files)
        {
            string relative = file.Substring(folder.Length)
                .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .Replace('\\', '/');
            string destination = destinationBase + "/" + relative;

            // Compatibility with the v1 postprocessor on an already-generated export.
            if (destinationBase == "SuperVision/AppUI" &&
                relative == RequiredAppUIView &&
                project.ContainsFileByProjectPath(OldAppUIProjectPath))
                destination = OldAppUIProjectPath;

            sources.Add(new SwiftSource {
                SourcePath = file,
                ProjectPath = destination,
                TargetGuid = targetGuid
            });
        }
    }

    private static void ConfigureAppIdentity(string exportRoot, PBXProject project, string appTarget)
    {
        string infoPath = Path.Combine(exportRoot, "Info.plist");
        var plist = new PlistDocument(); plist.ReadFromFile(infoPath);
        bool personalized = Environment.GetEnvironmentVariable("DYNO_PERSONALIZED")=="1";
        bool floatingDemo = !personalized && Environment.GetEnvironmentVariable("DYNO_FLOATING_DEMO")=="1";
        string displayName = floatingDemo ? "DYNO Floating Demo" : AppDisplayName;
        plist.root.SetString("CFBundleDisplayName", personalized ? "DYNO Generated 18" : displayName);
        plist.root.SetString("CFBundleName", displayName);
        // Preserve the build number selected in Unity Player Settings.
        plist.root.values.Remove("CFBundlePrimaryIcon");
        PlistElementDict icons = plist.root.values.ContainsKey("CFBundleIcons")
            ? plist.root["CFBundleIcons"].AsDict()
            : plist.root.CreateDict("CFBundleIcons");
        icons.SetString("CFBundlePrimaryIcon", "$(ASSETCATALOG_COMPILER_APPICON_NAME)");
        string temporaryInfo = infoPath + ".dyno-identity.tmp";
        File.WriteAllText(temporaryInfo, plist.WriteToString());
        File.Replace(temporaryInfo, infoPath, null);

        project.SetBuildProperty(appTarget, "PRODUCT_BUNDLE_IDENTIFIER", personalized ? "com.dyno.personalized18" :
            floatingDemo ? "dev.supervision.floatingdemo" : AppBundleIdentifier);
        DynoBuildIcons.Configure(project, appTarget);
    }

    private static void ConfigureDevelopmentLauncherCompilation(PBXProject project, string appTarget, string frameworkTarget)
    {
        // Keep the feature source in Git for repeatable local QA, while making the
        // production binary incapable of compiling its entry points.  Define the
        // condition on both targets because SwiftCore owns the synthetic-fixture
        // bridge and AppUI owns the visible development launcher.
        foreach (string target in new[] { appTarget, frameworkTarget })
        {
            string debugConfig = project.BuildConfigByName(target, "Debug");
            if (string.IsNullOrEmpty(debugConfig))
            {
                continue;
            }

            project.SetBuildPropertyForConfig(debugConfig, "SWIFT_ACTIVE_COMPILATION_CONDITIONS",
                "$(inherited) DEBUG " + DevelopmentLauncherCompilationCondition);
        }
    }

    private static bool SyncAssetCatalog(PBXProject project, string exportRoot, string source, string destinationPath, string targetGuid)
    {
        if (!Directory.Exists(source)) throw new DirectoryNotFoundException(source);
        foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            string relative = file.Substring(source.Length).TrimStart(Path.DirectorySeparatorChar);
            string output = Path.Combine(exportRoot, destinationPath, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            File.Copy(file, output, true);
        }
        if (project.ContainsFileByProjectPath(destinationPath)) return false;
        string guid = project.AddFile(destinationPath, destinationPath, PBXSourceTree.Source);
        project.AddFileToBuild(targetGuid, guid);
        return true;
    }

    private static bool SyncFolderReference(PBXProject project, string exportRoot, string source, string destinationPath, string targetGuid)
    {
        if (!Directory.Exists(source)) throw new DirectoryNotFoundException(source);
        foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            string relative = file.Substring(source.Length).TrimStart(Path.DirectorySeparatorChar);
            string output = Path.Combine(exportRoot, destinationPath, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            File.Copy(file, output, true);
        }
        if (project.ContainsFileByProjectPath(destinationPath)) return false;
        string guid = project.AddFolderReference(destinationPath, destinationPath, PBXSourceTree.Source);
        project.AddFileToBuild(targetGuid, guid);
        return true;
    }

    private static void ConfigureMeasurementExport(string root)
    {
        string infoPath = Path.Combine(root, "Info.plist");
        var plist = new PlistDocument(); plist.ReadFromFile(infoPath);
        // This is a production capability: real measurements can transition to the
        // game in every build configuration.  It is intentionally distinct from
        // the Debug-only development launcher compilation condition above.
        plist.root.values.Remove("DevelopmentLauncher");
        plist.root.SetBoolean("MeasuredGameFlow", true);
        plist.root.SetBoolean("PersonalizedCourseExperiment", Environment.GetEnvironmentVariable("DYNO_PERSONALIZED")=="1");
        plist.root.SetString("NSWorldSensingUsageDescription", "주변 면을 인식해 측정 경로와 홀드 후보가 물체와 겹치는지 확인합니다.");
        plist.root.SetString("NSHandsTrackingUsageDescription", "손목과 손가락 관절을 추적해 실제 손의 도달 위치를 측정합니다.");
        var manifest = plist.root["UIApplicationSceneManifest"].AsDict();
        manifest.SetString("UIApplicationPreferredDefaultSceneSessionRole", "UIWindowSceneSessionRoleApplication");
        var configurations = manifest["UISceneConfigurations"].AsDict();
        if (!configurations.values.ContainsKey("CPSceneSessionRoleImmersiveSpaceApplication"))
            throw new InvalidOperationException("Unity visionOS package postprocessing did not create an immersive scene. Activate visionOS / Metal with Compositor before exporting; for batch runs use -buildTarget VisionOS.");
        var immersive = configurations["CPSceneSessionRoleImmersiveSpaceApplication"].AsArray();
        foreach (var item in immersive.values) item.AsDict().SetString("UISceneInitialImmersionStyle", "UIImmersionStyleMixed");
        // visionOS 3.2 leaves its XML writer open after flushing. Atomically replace
        // the completed plist instead of opening that same inode for another writer.
        string temporaryInfo = infoPath + ".reachmeasure.tmp";
        File.WriteAllText(temporaryInfo, plist.WriteToString());
        File.Replace(temporaryInfo, infoPath, null);
        foreach (string path in Directory.GetFiles(root, "VisionOSSettings.swift", SearchOption.AllDirectories))
        {
            string code = File.ReadAllText(path);
            // This method is called only for the dedicated measurement export.
            // Mixed is still a Full Space and retains Unity's compositor/ARKit providers.
            const string immersion = @"(var VisionOSImmersionStyle: ImmersionStyle = )\.\w+";
            const string upperLimb = @"(var VisionOSUpperLimbVisibility: Visibility = )\.\w+";
            if (!Regex.IsMatch(code, immersion) || !Regex.IsMatch(code, upperLimb))
                throw new InvalidOperationException("Unity visionOS settings changed; review measurement passthrough and real-hand visibility.");
            code = Regex.Replace(code, immersion, "$1.mixed");
            code = Regex.Replace(code, upperLimb, "$1.visible");
            File.WriteAllText(path, code);
        }
    }

    private static void ConfigureMeasurementImmersionSelection(string root, bool useGameAndMeasurementSpaces)
    {
        foreach (string path in Directory.GetFiles(root, "UnityCompositorSpace.swift", SearchOption.AllDirectories))
        {
            File.WriteAllText(path, ConfigureMeasurementImmersionCode(File.ReadAllText(path), useGameAndMeasurementSpaces));
        }
    }

    internal static string ConfigureMeasurementImmersionCode(string code, bool useGameAndMeasurementSpaces)
    {
        if (!code.Contains("// SUPERVISION MEASUREMENT IMMERSION"))
        {
            const string declaration = "@SceneBuilder\nvar unityVisionOSCompositorSpace: some Scene {";
            const string selection = ".immersionStyle(selection: .constant(VisionOSImmersionStyle), in: VisionOSImmersionStyle)";
            if (!code.Contains(declaration) || !code.Contains(selection))
                throw new InvalidOperationException("Unity compositor Scene changed; review mixed/full integration before exporting.");
            code = code.Replace(declaration,
                "// SUPERVISION MEASUREMENT IMMERSION\n" +
                "struct ReachUnityCompositorScene: Scene {\n" +
                "    @AppStorage(\"RC.Measurement.mixedSpace\") private var measuring = false\n" +
                "    @SceneBuilder var body: some Scene {");
            code = code.Replace(selection,
                // Unity's Metal compositor submits its own drawable. It cannot use visionOS's
                // progressive portal render context, so keep the system style to mixed/full
                // and perform the gradual entry with Unity's prepared-scene reveal instead.
                ".immersionStyle(selection: Binding(get: { measuring ? .mixed : VisionOSImmersionStyle }, set: { _ in }), in: .mixed, .full)");
            code += "\n}\n\n@SceneBuilder\nvar unityVisionOSCompositorSpace: some Scene { ReachUnityCompositorScene() }\n";
        }
        if (!useGameAndMeasurementSpaces) return code;

        const string fixedRoles = "// SUPERVISION FIXED SPACE ROLES";
        const string phase = "    @AppStorage(\"DYNO.Development.phase\") private var gamePhase = 0";
        const string fixedGame = "spaceID: \"CompositorSpace\", style: .full, hands: .hidden";
        const string mixedGame = "spaceID: \"CompositorSpace\", style: .mixed, hands: .hidden";
        const string gameHands = ".upperLimbVisibility([6, 8].contains(gamePhase) ? .visible : hands)";
        if (!code.Contains(fixedRoles))
        {
            const string storage = "    @AppStorage(\"RC.Measurement.mixedSpace\") private var measuring = false";
            const string configuredHands = ".upperLimbVisibility(VisionOSUpperLimbVisibility)";
            const string runtimeHands = ".upperLimbVisibility(measuring ? VisionOSUpperLimbVisibility : .hidden)";
            const string menuHands = ".upperLimbVisibility(measuring ? VisionOSUpperLimbVisibility : ([6, 8].contains(gamePhase) ? .visible : .hidden))";
            const string runtimeStyle = ".immersionStyle(selection: Binding(get: { measuring ? .mixed : VisionOSImmersionStyle }, set: { _ in }), in: .mixed, .full)";
            const string previousStyle = ".immersionStyle(selection: Binding(get: { measuring ? .mixed : .full }, set: { _ in }), in: .mixed, .full)";
            const string singleScene = "var unityVisionOSCompositorSpace: some Scene { ReachUnityCompositorScene() }";
            if (!code.Contains(storage) || !code.Contains(singleScene) ||
                (!code.Contains(runtimeStyle) && !code.Contains(previousStyle)) ||
                (!code.Contains(configuredHands) && !code.Contains(runtimeHands) && !code.Contains(menuHands)))
                throw new InvalidOperationException("Unrecognized Unity space declaration; cannot guarantee measurement passthrough.");
            code = code.Replace(phase + "\n", "")
                .Replace(storage, "    " + fixedRoles + "\n    let spaceID: String\n    let style: ImmersionStyle\n    let hands: Visibility")
                .Replace("ImmersiveSpace(id: \"CompositorSpace\")", "ImmersiveSpace(id: spaceID)")
                .Replace("PolySpatialWindow(UUID(), \"CompositorSpace\",", "PolySpatialWindow(UUID(), spaceID,")
                .Replace(runtimeStyle, ".immersionStyle(selection: .constant(style), in: style)")
                .Replace(previousStyle, ".immersionStyle(selection: .constant(style), in: style)")
                .Replace(configuredHands, ".upperLimbVisibility(hands)")
                .Replace(runtimeHands, ".upperLimbVisibility(hands)")
                .Replace(menuHands, ".upperLimbVisibility(hands)")
                .Replace(singleScene,
                    "var unityVisionOSCompositorSpace: some Scene {\n" +
                    "    ReachUnityCompositorScene(spaceID: \"ReachMeasurementSpace\", style: .mixed, hands: .visible)\n" +
                    "    ReachUnityCompositorScene(" + mixedGame + ")\n}");
        }
        // Migrate previously exported fixed-role scenes as well as fresh templates.
        if (!code.Contains(phase)) code = code.Replace(fixedRoles, fixedRoles + "\n" + phase);
        code = code.Replace(fixedGame, mixedGame).Replace(".upperLimbVisibility(hands)", gameHands);
        return code;
    }

    internal static string AddTitleGameWindows(string entry)
    {
        entry = Regex.Replace(entry,
            "WindowGroup\\(id: \\\"rehab-settings\\\"\\) \\{(?<body>[\\s\\S]*?)\\n(?<indent>[ \\t]*)\\}",
            match => "WindowGroup(id: \"rehab-settings\", for: String.self) { _ in" + match.Groups["body"].Value +
                "\n" + match.Groups["indent"].Value + "} defaultValue: { \"rehab-settings\" }");
        const string titleValue = "defaultValue: { \"rehab-settings\" }";
        if (!entry.Contains(titleValue)) throw new InvalidOperationException("Title scene identity changed; review title placement integration.");
        if (!entry.Contains(".restorationBehavior(DevelopmentWindowRestoration.behavior)"))
            entry = entry.Replace(titleValue, titleValue + "\n        .restorationBehavior(DevelopmentWindowRestoration.behavior)");
        string[] ids = { "development-cue", "development-pause", "development-game-menu", "development-checkpoint-tutorial" };
        int present = ids.Count(id => entry.Contains("WindowGroup(id: \"" + id + "\")") || entry.Contains("DevelopmentGameControlScene(id: \"" + id + "\")") || entry.Contains("Window(\"" + id + "\", id: \"" + id + "\")"));
        if (present == ids.Length) return ConfigureUniqueGameWindows(entry);
        // v2 exports had the three existing game control scenes. Keep them usable
        // with Apply SwiftUI by appending the new independent tutorial scene.
        if (present == ids.Length - 1 && !entry.Contains("development-checkpoint-tutorial"))
        {
            // Insert beside the results scene, inside App.body. The final brace
            // closes the App type, so inserting there creates invalid Swift.
            const string resultsAnchor = ".defaultSize(width: 520, height: 300)";
            int resultsEnd = entry.IndexOf(resultsAnchor, StringComparison.Ordinal);
            if (resultsEnd < 0 || entry.IndexOf(resultsAnchor, resultsEnd + resultsAnchor.Length, StringComparison.Ordinal) >= 0)
                throw new InvalidOperationException("Cannot locate results scene for checkpoint tutorial migration");
            entry = entry.Insert(resultsEnd + resultsAnchor.Length,
                "\n        DevelopmentGameControlScene(id: \"development-checkpoint-tutorial\") { DevelopmentCheckpointTutorialWindow() }\n" +
                "        .windowStyle(.plain)\n" +
                "        .windowResizability(.contentSize)\n");
            return ConfigureUniqueGameWindows(entry);
        }
        if (present != 0) throw new InvalidOperationException("Incomplete title game window registration; export to a fresh folder");
        const string anchor = ".defaultSize(width: 520, height: 300)";
        int sceneIndex = entry.IndexOf(anchor, StringComparison.Ordinal);
        if (sceneIndex < 0 || entry.IndexOf(anchor, sceneIndex + anchor.Length, StringComparison.Ordinal) >= 0)
            throw new InvalidOperationException("Unexpected results window declaration");
        string pauseScene = "\n" +
            "        WindowGroup(id: \"development-cue\") { DevelopmentGameCueWindow() }\n" +
            "        .windowStyle(.plain)\n" +
            "        .windowResizability(.contentSize)\n" +
            "        WindowGroup(id: \"development-pause\") { DevelopmentPausePanel() }\n" +
            "        .windowStyle(.plain)\n" +
            "        .windowResizability(.contentSize)\n" +
            "        .defaultWindowPlacement { _, context in\n" +
            "            if let cue = context.windows.first(where: { $0.id == \"development-cue\" }) {\n" +
            "                return WindowPlacement(.trailing(cue), size: CGSize(width: 188, height: 240))\n" +
            "            }\n" +
            "            return WindowPlacement()\n" +
            "        }\n" +
            "        WindowGroup(id: \"development-game-menu\") { DevelopmentGameMenuWindow() }\n" +
            "        .windowStyle(.plain)\n" +
            "        .windowResizability(.contentSize)\n" +
            "        .defaultWindowPlacement { _, context in\n" +
            "            if let timer = context.windows.first(where: { $0.id == \"development-pause\" }) {\n" +
            "                return WindowPlacement(.leading(timer), size: CGSize(width: 520, height: 600))\n" +
            "            }\n" +
            "            return WindowPlacement()\n" +
            "        }\n" +
            "        WindowGroup(id: \"development-checkpoint-tutorial\") { DevelopmentCheckpointTutorialWindow() }\n" +
            "        .windowStyle(.plain)\n" +
            "        .windowResizability(.contentSize)\n";
        entry = entry.Insert(sceneIndex + anchor.Length, pauseScene);
        return ConfigureUniqueGameWindows(entry);
    }

    private static string ConfigureUniqueGameWindows(string entry)
    {
        foreach (var pair in new[] {
            new[] { "development-cue", "DevelopmentGameCueWindow" },
            new[] { "development-pause", "DevelopmentPausePanel" },
            new[] { "development-game-menu", "DevelopmentGameMenuWindow" },
            new[] { "development-checkpoint-tutorial", "DevelopmentCheckpointTutorialWindow" } })
        {
            string id = pair[0];
            entry = entry.Replace("WindowGroup(id: \"" + id + "\")", "DevelopmentGameControlScene(id: \"" + id + "\")");
            entry = entry.Replace("Window(\"" + id + "\", id: \"" + id + "\")", "DevelopmentGameControlScene(id: \"" + id + "\")");
        }
        entry = entry.Replace(".developmentSecondaryScene()", "");
        // Reserve extra width only while visionOS chooses the timer's placement.
        // contentSize still fits the visible panel to 188 points; the larger
        // placement footprint moves its center farther right of the same cue.
        // Normalize the full declaration so existing exports migrate too.
        const string timerDeclaration = "DevelopmentGameControlScene(id: \"development-pause\")";
        const string menuDeclaration = "DevelopmentGameControlScene(id: \"development-game-menu\")";
        int timerStart = entry.IndexOf(timerDeclaration, StringComparison.Ordinal);
        int menuStart = entry.IndexOf(menuDeclaration, StringComparison.Ordinal);
        if (timerStart < 0 || menuStart <= timerStart)
            throw new InvalidOperationException("Game control scene order changed; review timer placement integration.");
        string timerScene = timerDeclaration + " { DevelopmentPausePanel() }\n" +
            "        .windowStyle(.plain)\n" +
            "        .windowResizability(.contentSize)\n" +
            "        .defaultWindowPlacement { _, context in\n" +
            "            if let cue = context.windows.first(where: { $0.id == \"development-cue\" }) {\n" +
            "                return WindowPlacement(.trailing(cue), size: CGSize(width: 428, height: 240))\n" +
            "            }\n" +
            "            return WindowPlacement()\n" +
            "        }\n        ";
        entry = entry.Remove(timerStart, menuStart - timerStart).Insert(timerStart, timerScene);
        // A system X can disconnect the HUD before placement is applied.
        // Never return a WindowProxy relative to the window being closed.
        entry = Regex.Replace(entry,
            @"(DevelopmentGameControlScene\(id: ""development-game-menu""\)[\s\S]*?\.defaultWindowPlacement\s*\{)[\s\S]*?\n        \}",
            "$1 _, _ in\n            WindowPlacement(size: CGSize(width: 520, height: 600))\n        }");
        return entry;
    }

    // Unity's visionOS compositor loop normally keeps repainting after resigning active.
    // That is incompatible with a real headset background transition: visionOS revokes
    // the Metal drawable while the loop is still submitting work. Unity may immediately
    // unpause itself while UIApplication is still reported as active, so this needs an
    // explicit native gate rather than relying on UnityPause alone.
    internal static string ConfigureCompositorBackgroundPauseCode(string code)
    {
        const string marker = "// SUPERVISION BACKGROUND COMPOSITOR GATE";
        const string legacyMarker = "// SUPERVISION PAUSED BACKGROUND COMPOSITOR";
        const string vendorLoop = @"        if(_didResignActive)
        {
            UnityDisplayLinkCallback(0.0);
            [self repaint];
        }
        else if (!UnityIsPaused())";
        const string legacyPatchedLoop = @"        // SUPERVISION PAUSED BACKGROUND COMPOSITOR
        // The delegate explicitly pauses Unity before its drawable is revoked.
        // Do not let the compositor's resign-active loop submit another frame.
        if(_didResignActive && !UnityIsPaused())
        {
            UnityDisplayLinkCallback(0.0);
            [self repaint];
        }
        else if (!UnityIsPaused())";

        if (code.Contains(marker))
        {
            if (!code.Contains("_SuperVisionBackgroundRenderingPaused") ||
                !code.Contains("setSuperVisionBackgroundRenderingPaused:"))
                throw new InvalidOperationException("Managed compositor background gate changed unexpectedly.");
            return code;
        }
        // Upgrade an export produced by the first pause-only fix to the explicit
        // render gate below. A fresh Unity export still contains vendorLoop.
        if (code.Contains(legacyMarker))
        {
            if (!code.Contains(legacyPatchedLoop))
                throw new InvalidOperationException("Legacy compositor pause patch changed unexpectedly.");
            code = code.Replace(legacyPatchedLoop, vendorLoop);
        }
        if (!code.Contains(vendorLoop))
            throw new InvalidOperationException(
                "Unity visionOS compositor background loop changed; review pause integration before exporting.");
        const string dispatchFlag = "static bool _ShouldDispatchRepaint = false;";
        if (!code.Contains(dispatchFlag))
            throw new InvalidOperationException("Unity visionOS compositor dispatch flag changed; cannot install background gate.");
        code = code.Replace(dispatchFlag, dispatchFlag + "\nstatic bool _SuperVisionBackgroundRenderingPaused = false;");

        const string engineReady = @"    if (self.engineLoadState == kUnityEngineLoadStateNotStarted)
        return;

    auto isRendererRunning";
        const string gatedEngineReady = @"    if (self.engineLoadState == kUnityEngineLoadStateNotStarted)
        return;

    // SUPERVISION BACKGROUND COMPOSITOR GATE
    // Scene lifecycle owns this flag because UIApplication can still report active
    // while visionOS has already revoked the compositor drawable.
    if (_SuperVisionBackgroundRenderingPaused)
        return;

    auto isRendererRunning";
        if (!code.Contains(engineReady))
            throw new InvalidOperationException("Unity visionOS compositor entry changed; cannot install background gate.");
        code = code.Replace(engineReady, gatedEngineReady);

        const string bridgeStart = @"@implementation UnityVisionOSCompositorBridge

+ (void)setLayerRenderer:";
        const string gatedBridgeStart = @"@implementation UnityVisionOSCompositorBridge

+ (void)setSuperVisionBackgroundRenderingPaused:(NSNumber*)value
{
    _SuperVisionBackgroundRenderingPaused = value.boolValue;
    if (!_SuperVisionBackgroundRenderingPaused && _ShouldDispatchRepaint &&
        _UnityAppController.engineLoadState >= kUnityEngineLoadStateAppReady)
        [_UnityAppController repaintDisplayLink];
}

+ (void)setLayerRenderer:";
        if (!code.Contains(bridgeStart))
            throw new InvalidOperationException("Unity visionOS compositor bridge changed; cannot install background gate.");
        return code.Replace(bridgeStart, gatedBridgeStart);
    }

    // A closed HUD must not send applicationDidEnterBackground while the compositor
    // or another window is active. Keep the original Unity delegate and initialization.
    internal static string ConfigureSceneActivityCode(string code)
    {
        const string marker = "// SUPERVISION AGGREGATE SCENE ACTIVITY";
        // Unity's generated scene delegate only imports SwiftUI.  The framework
        // owns the public pause API, so add its module explicitly before using it
        // below.  Keep this upgrade-safe: Unity can regenerate the delegate on
        // every Device SDK build.
        if (!Regex.IsMatch(code, @"(?m)^[ \t]*import[ \t]+UnityFramework[ \t]*$"))
        {
            MatchCollection imports = Regex.Matches(code, @"(?m)^[ \t]*import[ \t]+\S+[ \t]*$");
            int insertion = imports.Count == 0 ? 0 : imports[imports.Count - 1].Index + imports[imports.Count - 1].Length;
            code = code.Insert(insertion, (insertion == 0 ? "" : "\n") + "import UnityFramework\n");
        }
        if (code.Contains(marker))
        {
            int start = code.IndexOf("\n    " + marker, StringComparison.Ordinal);
            int closing = code.LastIndexOf('}');
            if (start < 0 || closing < start) throw new InvalidOperationException("Aggregate scene delegate changed.");
            code = code.Remove(start, closing - start);
        }
        // Normalize the callbacks on fresh AND previously patched exports. Merely
        // replacing the managed helpers leaves old aggregate-only callbacks unwired.
        // Scope by callback name: foreground and resign-active both use .inactive,
        // but only resign-active should invoke the immersive pause helper.
        foreach (var pair in new[] {
            new[] { "sceneDidBecomeActive", "didBecomeActive", ".active", "immersiveSceneDidBecomeActive(scene); " },
            new[] { "sceneWillResignActive", "willResignActive", ".inactive", "immersiveSceneWillResignActive(scene); " },
            new[] { "sceneDidEnterBackground", "didEnterBackground", ".background", "immersiveSceneDidEnterBackground(scene); " },
            new[] { "sceneWillEnterForeground", "willEnterForeground", ".inactive", "" } })
        {
            string pattern = @"(\bfunc\s+" + pair[0] + @"\s*\(\s*_\s+scene\s*:\s*UIScene\s*\)\s*\{)([^{}]*)(\})";
            MatchCollection callbacks = Regex.Matches(code, pattern);
            if (callbacks.Count != 1)
                throw new InvalidOperationException("Unity scene lifecycle callback changed: " + pair[0]);
            Match callback = callbacks[0];
            string aggregate = "updateActivity(scene, " + pair[2] + ")";
            string replacement = pair[3] + aggregate;
            string body = Regex.Replace(callback.Groups[2].Value, @"\s+", "");
            if (body != "unity." + pair[1] + "()" &&
                body != Regex.Replace(aggregate, @"\s+", "") &&
                body != Regex.Replace(replacement, @"\s+", ""))
                throw new InvalidOperationException("Unity scene lifecycle callback body changed: " + pair[0]);
            code = code.Remove(callback.Index, callback.Length).Insert(callback.Index,
                callback.Groups[1].Value + "\n        " + replacement + "\n    }");
        }
        int end = code.LastIndexOf('}');
        if (end < 0) throw new InvalidOperationException("Unity scene delegate class missing");
        return code.Insert(end, @"
    // SUPERVISION AGGREGATE SCENE ACTIVITY
    private static var activity = DevelopmentSceneActivityPolicy()
    private func isImmersiveScene(_ scene: UIScene) -> Bool {
        scene.session.role.rawValue == ""CPSceneSessionRoleImmersiveSpaceApplication""
    }
    // UIKit can keep the title window foreground-active while visionOS has
    // already revoked the immersive compositor drawable.  Gate that renderer
    // from the immersive scene callback itself; the aggregate window policy is
    // intentionally too permissive for this hardware-level transition.
    private func immersiveSceneDidBecomeActive(_ scene: UIScene) {
        guard isImmersiveScene(scene) else { return }
        // A surviving title window can suppress aggregate activation. Restore
        // Unity focus as well as rendering so Input System receives foreground.
        unity.didBecomeActive()
        UnityFramework.getInstance()?.pause(false)
        print(""[SuperVisionCompositor] immersive-active; rendering resumed"")
        setCompositorRenderingPaused(false)
    }
    private func immersiveSceneWillResignActive(_ scene: UIScene) {
        guard isImmersiveScene(scene) else { return }
        // System UI can take focus while the compositor is still running.
        // Keep servicing its frames; only background revokes the drawable.
        print(""[SuperVisionCompositor] immersive-inactive; preserving renderer"")
    }
    private func immersiveSceneDidEnterBackground(_ scene: UIScene) {
        guard isImmersiveScene(scene) else { return }
        print(""[SuperVisionCompositor] immersive-background; framework paused"")
        setCompositorRenderingPaused(true)
        UnityFramework.getInstance()?.pause(true)
    }
    private func updateActivity(_ scene: UIScene, _ nextActivity: DevelopmentSceneActivityPolicy.Activity?) {
        var states = UIApplication.shared.connectedScenes.filter { $0 !== scene }.map { item -> DevelopmentSceneActivityPolicy.Activity in
            let activity: DevelopmentSceneActivityPolicy.Activity
            switch item.activationState {
            case .foregroundActive: activity = .active
            case .foregroundInactive: activity = .inactive
            default: activity = .background
            }
            return DevelopmentSceneActivityPolicy.preservingImmersion(activity,
                immersive: isImmersiveScene(item))
        }
        if let nextActivity {
            states.append(DevelopmentSceneActivityPolicy.preservingImmersion(nextActivity,
                immersive: isImmersiveScene(scene)))
        }
        for event in Self.activity.update(states) {
            switch event {
            case .foreground:
                unity.willEnterForeground()
                UnityFramework.getInstance()?.pause(false)
            case .active:
                unity.didBecomeActive()
                UnityFramework.getInstance()?.pause(false)
                setCompositorRenderingPaused(false)
            case .inactive:
                setCompositorRenderingPaused(true)
                DevelopmentSessionRecovery.shared.applicationInterrupted(); unity.willResignActive()
            case .background:
                // `Application.runInBackground` is a policy hint.  On a real
                // headset the compositor can revoke the drawable before Unity's
                // normal background callback completes, leaving a render loop
                // that repeatedly submits to an invalid Metal connection. Pause
                // the framework first, then forward the standard lifecycle event.
                setCompositorRenderingPaused(true)
                UnityFramework.getInstance()?.pause(true)
                unity.didEnterBackground()
            }
        }
    }
    private func setCompositorRenderingPaused(_ paused: Bool) {
        let bridge = NSClassFromString(""UnityVisionOSCompositorBridge"") as? NSObject.Type
        bridge?.perform(Selector((""setSuperVisionBackgroundRenderingPaused:"")),
                        with: NSNumber(value: paused))
    }
    func sceneDidDisconnect(_ scene: UIScene) { updateActivity(scene, nil) }
");
    }

    private static string AddWindowGroups(string contents)
    {
        if (!Regex.IsMatch(contents, @"\bvar\s+body\s*:\s*some\s+Scene\b"))
            throw new InvalidOperationException(
                "Cannot find 'var body: some Scene' in UnityMetalMainApp.swift.");

        bool hasSettings = Regex.IsMatch(contents,
            "WindowGroup\\s*\\(\\s*id\\s*:\\s*\"rehab-settings\"");
        bool hasResults = Regex.IsMatch(contents,
            "WindowGroup\\s*\\(\\s*id\\s*:\\s*\"rehab-results\"");
        if (hasSettings && hasResults) return ConfigureSplashWindow(contents);

        var anchor = new Regex(@"(?m)^(?<indent>[ \t]*)unityVisionOSCompositorSpace[ \t]*$");
        MatchCollection matches = anchor.Matches(contents);
        if (matches.Count != 1)
            throw new InvalidOperationException(
                "Expected one bare 'unityVisionOSCompositorSpace' line, found " + matches.Count +
                ". Review Unity-generated App entrypoint; do not automatically rewrite @main.");

        Match match = matches[0];
        string indent = match.Groups["indent"].Value;
        string newCode = "\n" + indent + WindowMarker + "\n";
        if (!hasSettings)
        {
            newCode += "\n" + indent + "WindowGroup(id: \"rehab-settings\") {\n" +
                       indent + "    RehabSettingsBridgePOCView()\n" +
                       indent + "}\n" +
                       indent + ".defaultSize(width: 600, height: 360)\n";
        }
        if (!hasResults)
        {
            newCode += "\n" + indent + "WindowGroup(id: \"rehab-results\") {\n" +
                       indent + "    RehabResultsBridgePOCView()\n" +
                       indent + "}\n" +
                       indent + ".defaultSize(width: 520, height: 300)\n";
        }
        return ConfigureSplashWindow(contents.Insert(match.Index + match.Length, newCode));
    }

    // The splash has no panel or glass. Apply this idempotently so it also updates an
    // existing Xcode export when the postprocessor is run again.
    private static string ConfigureSplashWindow(string contents)
    {
        if (contents.Contains(PlainSplashWindowMarker)) return contents;

        const string settingsWindow = "WindowGroup(id: \"rehab-settings\")";
        const string resultsWindow = "WindowGroup(id: \"rehab-results\")";
        int settingsIndex = contents.IndexOf(settingsWindow, StringComparison.Ordinal);
        int resultsIndex = contents.IndexOf(resultsWindow, StringComparison.Ordinal);
        int sizeIndex = settingsIndex < 0 ? -1 : contents.IndexOf(".defaultSize(", settingsIndex, StringComparison.Ordinal);
        if (settingsIndex < 0 || sizeIndex < 0 || (resultsIndex >= 0 && sizeIndex > resultsIndex))
            throw new InvalidOperationException("Cannot configure the SuperVision splash window; rehab-settings declaration changed.");

        int lineStart = contents.LastIndexOf('\n', sizeIndex) + 1;
        int indentEnd = lineStart;
        while (indentEnd < contents.Length && (contents[indentEnd] == ' ' || contents[indentEnd] == '\t')) indentEnd++;
        string indent = contents.Substring(lineStart, indentEnd - lineStart);
        string settings = indent + PlainSplashWindowMarker + "\n" +
            indent + ".windowStyle(.plain)\n" +
            indent + ".windowResizability(.contentSize)\n";
        return contents.Insert(lineStart, settings);
    }
}
#endif
