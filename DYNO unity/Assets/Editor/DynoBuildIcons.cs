#if UNITY_EDITOR_OSX
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using UnityEditor.iOS.Xcode;

// Shared by fresh Unity exports and Apply SwiftUI to Existing visionOS Export.
internal static class DynoBuildIcons
{
    internal static readonly string[] Catalogs = { "DYNOAppIcon", "DYNODevelopmentIcon", "DYNOExperimentIcon" };

    internal static void Configure(PBXProject project, string appTarget)
    {
        foreach (string configuration in new[] { "Experiment", "AppStore" })
        {
            CloneReleaseConfiguration(project, configuration);
        }
        foreach (string target in new[] { project.TargetGuidByName("Unity-VisionOS"), project.TargetGuidByName("UnityFramework") })
        {
            project.SetBuildPropertyForConfig(project.BuildConfigByName(target, "AppStore"),
                "SWIFT_ACTIVE_COMPILATION_CONDITIONS", "$(inherited) DYNO_APP_STORE");
        }
        // Exclude fixture folders from the AppStore bundle, including exports that
        // were previously used for demos. Release retains the height-profile demo.
        project.SetBuildPropertyForConfig(project.BuildConfigByName(appTarget, "AppStore"),
            "EXCLUDED_SOURCE_FILE_NAMES", "$(inherited) DebugGameFixtures ReleaseGameProfiles");
        // ReleaseForRunning / ReleaseForProfiling are also production icons.
        project.SetBuildProperty(appTarget, "ASSETCATALOG_COMPILER_APPICON_NAME", "DYNOAppIcon");
        project.SetBuildPropertyForConfig(project.BuildConfigByName(appTarget, "Debug"),
            "ASSETCATALOG_COMPILER_APPICON_NAME", "DYNODevelopmentIcon");
        project.SetBuildPropertyForConfig(project.BuildConfigByName(appTarget, "Experiment"),
            "ASSETCATALOG_COMPILER_APPICON_NAME", "DYNOExperimentIcon");
    }

    private static void CloneReleaseConfiguration(PBXProject project, string configuration)
    {
        if (!project.BuildConfigNames().Contains(configuration))
        {
            // AddBuildConfig creates EMPTY settings, including GameAssembly and the
            // project itself. Clone Release in every configuration list before use.
            project.AddBuildConfig(configuration);
            string text = project.WriteToString();
            var lists = Regex.Matches(text, @"(?m)^\t\t[0-9A-F]+ /\* .*? \*/ = \{\n\t\t\tisa = XCConfigurationList;[\s\S]*?^\t\t\};");
            foreach (Match list in lists)
            {
                string release = Regex.Match(list.Value, @"([0-9A-F]{24}) /\* Release \*/").Groups[1].Value;
                string destinationID = Regex.Match(list.Value, @"([0-9A-F]{24}) /\* " + Regex.Escape(configuration) + @" \*/").Groups[1].Value;
                if (release.Length == 0 || destinationID.Length == 0)
                    throw new InvalidOperationException("Release/" + configuration + " configuration missing");
                string source = ConfigBlock(text, release);
                string destination = ConfigBlock(text, destinationID);
                text = text.Replace(destination, source.Replace(release, destinationID)
                    .Replace("/* Release */", "/* " + configuration + " */").Replace("name = Release;", "name = " + configuration + ";"));
            }
            if (lists.Count == 0) throw new InvalidOperationException("No Xcode configuration lists");
            project.ReadFromString(text);
        }
    }

    private static string ConfigBlock(string text, string guid)
    {
        var match = Regex.Match(text, @"(?m)^\t\t" + guid + @" /\* .*? \*/ = \{\n\t\t\tisa = XCBuildConfiguration;[\s\S]*?^\t\t\};");
        if (!match.Success) throw new InvalidOperationException("Xcode config not found: " + guid);
        return match.Value;
    }

    internal static void WriteSchemes(string exportRoot)
    {
        string folder = Path.Combine(exportRoot, "Unity-VisionOS.xcodeproj/xcshareddata/xcschemes");
        string source = Path.Combine(folder, "Unity-VisionOS.xcscheme");
        foreach (string config in new[] { "Debug", "Experiment", "AppStore" })
        {
            var scheme = XDocument.Load(source);
            foreach (var element in scheme.Descendants().Where(e => e.Attribute("buildConfiguration") != null))
                element.SetAttributeValue("buildConfiguration", config);
            string name = config == "Debug" ? "DYNO Development" : config == "AppStore" ? "DYNO App Store" : "DYNO Experiment";
            scheme.Save(Path.Combine(folder, name + ".xcscheme"));
        }
    }
}
#endif
