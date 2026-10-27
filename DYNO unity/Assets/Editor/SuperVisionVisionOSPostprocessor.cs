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

    private sealed class SwiftSource
    {
        public string SourcePath;
        public string ProjectPath;
        public string TargetGuid;
    }

    [PostProcessBuild(1000)]
    public static void OnPostprocessBuild(BuildTarget target, string pathToBuiltProject)
    {
        if (target != BuildTarget.VisionOS) return;
        Apply(pathToBuiltProject);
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

    private static void Apply(string buildPath)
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

        // Validate App entrypoint before mutating project or copying anything.
        string oldEntry = File.ReadAllText(entrypoints[0]);
        string newEntry = AddWindowGroups(oldEntry);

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

        // Write Xcode project once, after registration. Keep generated Unity @main intact.
        if (newReferences > 0) project.WriteToFile(pbxPath);
        if (newEntry != oldEntry) File.WriteAllText(entrypoints[0], newEntry);

        // Do not double-register Swift native plugins imported by Unity.
        string finalPbx = File.ReadAllText(pbxPath);
        if (!finalPbx.Contains("GestureReachPlugin.swift") ||
            !finalPbx.Contains("RehabBridgeProbePlugin.swift"))
        {
            Debug.LogWarning("[SuperVisionPostprocess] Check Unity native plugins in UnityFramework. " +
                "GestureReachPlugin.swift or RehabBridgeProbePlugin.swift not found in pbxproj.");
        }

        Debug.Log("[SuperVisionPostprocess] OK: AppUI=" + appCount +
            ", SwiftCore=" + coreCount + ", newReferences=" + newReferences +
            "; WindowGroups are present; output=" + exportRoot);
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

    private static string AddWindowGroups(string contents)
    {
        if (!Regex.IsMatch(contents, @"\bvar\s+body\s*:\s*some\s+Scene\b"))
            throw new InvalidOperationException(
                "Cannot find 'var body: some Scene' in UnityMetalMainApp.swift.");

        bool hasSettings = Regex.IsMatch(contents,
            "WindowGroup\\s*\\(\\s*id\\s*:\\s*\"rehab-settings\"");
        bool hasResults = Regex.IsMatch(contents,
            "WindowGroup\\s*\\(\\s*id\\s*:\\s*\"rehab-results\"");
        if (hasSettings && hasResults) return contents;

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
        return contents.Insert(match.Index + match.Length, newCode);
    }
}
#endif
