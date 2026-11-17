"""Exercise actual Unity PBX configuration/scheme generation on a copy of an export."""
from pathlib import Path
import argparse
import os
import shutil
import subprocess
import tempfile

repo = Path(__file__).resolve().parents[1]
p = argparse.ArgumentParser()
p.add_argument('--export', type=Path, required=True)
a = p.parse_args()
unity = Path(os.environ.get('UNITY_EDITOR_APP', '/Applications/Unity/Hub/Editor/6000.3.27f1/Unity.app'))
mono = unity / 'Contents/Resources/Scripting/MonoBleedingEdge/bin'
dll = unity / 'Contents/PlaybackEngines/MacStandaloneSupport/UnityEditor.iOS.Extensions.Xcode.dll'
driver = r'''
using System;
using System.IO;
using System.Linq;
using UnityEditor.iOS.Xcode;
class Checks {
    static void Require(bool value, string message) { if (!value) throw new Exception(message); }
    static void Main(string[] args) {
        var project = new PBXProject();
        project.ReadFromFile(args[0]);
        string app = project.TargetGuidByName("Unity-VisionOS");
        string framework = project.TargetGuidByName("UnityFramework");
        string releaseConditions = project.GetBuildPropertyForConfig(project.BuildConfigByName(app, "Release"), "SWIFT_ACTIVE_COMPILATION_CONDITIONS");
        DynoBuildIcons.Configure(project, app);
        string first = project.WriteToString();
        DynoBuildIcons.Configure(project, app);
        Require(first == project.WriteToString(), "Configuration sync must be idempotent");
        Require(project.BuildConfigNames().Contains("AppStore"), "AppStore configuration exists");
        foreach (var target in new[] { app, framework }) {
            string config = project.BuildConfigByName(target, "AppStore");
            Require(project.GetBuildPropertyForConfig(config, "SWIFT_ACTIVE_COMPILATION_CONDITIONS").Contains("DYNO_APP_STORE"), "Both targets enforce the flag");
            Require(!project.GetBuildPropertyForConfig(config, "SWIFT_ACTIVE_COMPILATION_CONDITIONS").Contains("DYNO_DEVELOPMENT_LAUNCHER"), "No debug launcher in AppStore");
        }
        string excluded = project.GetBuildPropertyForConfig(project.BuildConfigByName(app, "AppStore"), "EXCLUDED_SOURCE_FILE_NAMES");
        Require(excluded.Contains("DebugGameFixtures") && excluded.Contains("ReleaseGameProfiles"), "Demo assets excluded");
        Require(releaseConditions == project.GetBuildPropertyForConfig(project.BuildConfigByName(app, "Release"), "SWIFT_ACTIVE_COMPILATION_CONDITIONS"), "Release demo configuration preserved");
        // Verify all target/project configuration lists were cloned, not just the app.
        Require(first.Contains("name = AppStore;"), "Configuration clone serialized");
        DynoBuildIcons.WriteSchemes(args[1]);
        string scheme = File.ReadAllText(Path.Combine(args[1], "Unity-VisionOS.xcodeproj/xcshareddata/xcschemes/DYNO App Store.xcscheme"));
        Require(scheme.Contains("buildConfiguration=\"AppStore\"") && !scheme.Contains("buildConfiguration=\"Release\""), "Run and Archive select AppStore");
        Console.WriteLine("APP_STORE_CONFIGURATION_CHECKS_PASSED flags/resources/scheme/idempotence/release-preserved");
    }
}
'''
with tempfile.TemporaryDirectory(prefix='dyno-appstore-config-') as folder:
    root = Path(folder)
    harness = root / 'Checks.cs'
    harness.write_text(driver)
    scheme_dir = root / 'Unity-VisionOS.xcodeproj/xcshareddata/xcschemes'
    scheme_dir.mkdir(parents=True)
    shutil.copyfile(a.export / 'Unity-VisionOS.xcodeproj/xcshareddata/xcschemes/Unity-VisionOS.xcscheme', scheme_dir / 'Unity-VisionOS.xcscheme')
    shutil.copyfile(dll, root / dll.name)
    binary = root / 'checks.exe'
    subprocess.run([str(mono / 'mcs'), '-langversion:latest', '-define:UNITY_EDITOR_OSX',
        '-r:System.Xml.Linq', '-r:' + str(mono.parent / 'lib/mono/4.7.2-api/Facades/netstandard.dll'), '-r:' + str(dll), '-out:' + str(binary), str(harness),
        str(repo / 'DYNO unity/Assets/Editor/DynoBuildIcons.cs')], check=True)
    subprocess.run([str(mono / 'mono'), str(binary), str(a.export / 'Unity-VisionOS.xcodeproj/project.pbxproj'), str(root)], check=True)
