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
        if (!project.BuildConfigNames().Contains("Experiment"))
        {
            // AddBuildConfig creates EMPTY settings, including GameAssembly and the
            // project itself. Clone Release in every configuration list before use.
            project.AddBuildConfig("Experiment");
            string text = project.WriteToString();
            var lists = Regex.Matches(text, @"(?m)^\t\t[0-9A-F]+ /\* .*? \*/ = \{\n\t\t\tisa = XCConfigurationList;[\s\S]*?^\t\t\};");
            foreach (Match list in lists)
            {
                string release = Regex.Match(list.Value, @"([0-9A-F]{24}) /\* Release \*/").Groups[1].Value;
                string experiment = Regex.Match(list.Value, @"([0-9A-F]{24}) /\* Experiment \*/").Groups[1].Value;
                if (release.Length == 0 || experiment.Length == 0)
                    throw new InvalidOperationException("Release/Experiment configuration missing");
                string source = ConfigBlock(text, release);
                string destination = ConfigBlock(text, experiment);
                text = text.Replace(destination, source.Replace(release, experiment)
                    .Replace("/* Release */", "/* Experiment */").Replace("name = Release;", "name = Experiment;"));
            }
            if (lists.Count == 0) throw new InvalidOperationException("No Xcode configuration lists");
            project.ReadFromString(text);
        }
        // ReleaseForRunning / ReleaseForProfiling are also production icons.
        project.SetBuildProperty(appTarget, "ASSETCATALOG_COMPILER_APPICON_NAME", "DYNOAppIcon");
        project.SetBuildPropertyForConfig(project.BuildConfigByName(appTarget, "Debug"),
            "ASSETCATALOG_COMPILER_APPICON_NAME", "DYNODevelopmentIcon");
        project.SetBuildPropertyForConfig(project.BuildConfigByName(appTarget, "Experiment"),
            "ASSETCATALOG_COMPILER_APPICON_NAME", "DYNOExperimentIcon");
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
        foreach (string config in new[] { "Debug", "Experiment" })
        {
            var scheme = XDocument.Load(source);
            foreach (var element in scheme.Descendants().Where(e => e.Attribute("buildConfiguration") != null))
                element.SetAttributeValue("buildConfiguration", config);
            string name = config == "Debug" ? "DYNO Development" : "DYNO Experiment";
            scheme.Save(Path.Combine(folder, name + ".xcscheme"));
        }
    }
}
#endif
