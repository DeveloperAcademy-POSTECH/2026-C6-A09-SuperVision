"""Run the real postprocessor's pure source transforms, without invoking Unity builds."""
from pathlib import Path
import os
import subprocess
import tempfile

repo = Path(__file__).resolve().parents[1]
unity = Path(os.environ.get("UNITY_EDITOR_APP", "/Applications/Unity/Hub/Editor/6000.3.27f1/Unity.app"))
mono = unity / "Contents/Resources/Scripting/MonoBleedingEdge/bin"
source = (repo / "DYNO unity/Assets/Editor/SuperVisionVisionOSPostprocessor.cs").read_text()
methods = source[source.index("    internal static string AddTitleGameWindows("):source.index("    private static string AddWindowGroups(")]
driver = r'''
static void Require(bool value, string reason) { if (!value) throw new Exception(reason); }
static void Main() {
    string entry = "WindowGroup(id: \"rehab-settings\") {\n    RehabSettingsBridgePOCView()\n}\n.defaultSize(width: 600, height: 360)\nWindowGroup(id: \"rehab-results\") {\n    Results()\n}\n.defaultSize(width: 520, height: 300)";
    string integrated = AddTitleGameWindows(entry);
    Require(integrated == AddTitleGameWindows(integrated), "Repeated integration must be identical");
    Require(integrated.Contains("WindowGroup(id: \"rehab-settings\", for: String.self)"), "Stable title identity");
    Require(integrated.Contains("defaultValue: { \"rehab-settings\" }"), "Launch and return reuse the same Title");
    foreach (string id in new[] { "development-cue", "development-pause", "development-game-menu" }) {
        Require(integrated.Split(new[] { "DevelopmentGameControlScene(id: \"" + id + "\")" }, StringSplitOptions.None).Length == 2, "One control scene per ID");
        Require(!integrated.Contains("WindowGroup(id: \"" + id + "\")"), "Old groups migrated");
    }
    Require(integrated.Contains(".restorationBehavior(DevelopmentWindowRestoration.behavior)"), "Avoid restoring a prior HUD placement on supported systems");
    Require(!integrated.Contains(".leading(timer)"), "Menu placement cannot reference the just-closed HUD");
    int timer = integrated.IndexOf("DevelopmentGameControlScene(id: \"development-pause\")", StringComparison.Ordinal);
    int menu = integrated.IndexOf("DevelopmentGameControlScene(id: \"development-game-menu\")", StringComparison.Ordinal);
    string timerScene = integrated.Substring(timer, menu-timer);
    Require(timerScene.Contains("WindowPlacement(.trailing(cue), size: CGSize(width: 428, height: 240))"),
        "Timer keeps the cue anchor and reserves extra horizontal placement clearance");
    Require(timerScene.Contains(".windowResizability(.contentSize)"), "Visible timer keeps fitting its original content");
    Require(integrated.Substring(menu).Contains("WindowPlacement(size: CGSize(width: 520, height: 600))"), "Pause menu keeps system default placement");
    string legacy = entry + "\nWindowGroup(id: \"development-cue\") { DevelopmentGameCueWindow() }\nWindowGroup(id: \"development-pause\") { DevelopmentPausePanel() }\nWindowGroup(id: \"development-game-menu\") { DevelopmentGameMenuWindow() }";
    Require(AddTitleGameWindows(legacy) == AddTitleGameWindows(AddTitleGameWindows(legacy)), "Existing exports migrate once");
    Require(AddTitleGameWindows(legacy).Contains("CGSize(width: 428, height: 240)"), "Existing exports gain the same right-side timer default");

    bool rejected = false;
    try { AddTitleGameWindows(entry + "\nWindowGroup(id: \"development-cue\") {}"); } catch (InvalidOperationException) { rejected = true; }
    Require(rejected, "Incomplete scene declarations rejected");
    string lifecycle = "class UnitySwiftUISceneDelegate {\n    // Original initialization preserved\n    void a() { unity.didBecomeActive() }\n    void b() { unity.willResignActive() }\n    void c() { unity.didEnterBackground() }\n    void d() { unity.willEnterForeground() }\n}";
    string aggregate = ConfigureSceneActivityCode(lifecycle);
    Require(aggregate == ConfigureSceneActivityCode(aggregate), "Delegate integration idempotent");
    Require(aggregate.Contains("Original initialization preserved") && aggregate.Contains("Self.activity.update(states)"), "Keep delegate, aggregate scenes");
    Require(aggregate.Contains("sceneDidDisconnect"), "Disconnected windows leave aggregate");
    Require(aggregate.Contains("preservingImmersion"), "Foreground inactive compositor keeps Unity active while a window closes");
    Require(aggregate.Contains("DevelopmentSessionRecovery.shared.applicationInterrupted()"), "Record aggregate inactivity before Unity stops, even without UIApplication notifications");
    Require(aggregate.Contains("updateActivity(scene, .background)"), "Window background routed through policy");
    rejected = false;
    try { ConfigureSceneActivityCode("class ChangedVendorDelegate {}"); } catch (InvalidOperationException) { rejected = true; }
    Require(rejected, "Unknown vendor delegate rejected");
    Console.WriteLine("SESSION_RECOVERY_EXPORT_CHECKS_PASSED stable-window-values/delegate/upgrade/idempotence/rejection");
}
'''
with tempfile.TemporaryDirectory(prefix="dyno-recovery-export-") as folder:
    root = Path(folder)
    harness = root / "Checks.cs"
    harness.write_text("using System;\nusing System.Linq;\nusing System.Text.RegularExpressions;\nstatic class Checks {\n" + methods + driver + "\n}\n")
    binary = root / "checks.exe"
    subprocess.run([str(mono / "mcs"), "-langversion:latest", "-out:" + str(binary), str(harness)], check=True)
    subprocess.run([str(mono / "mono"), str(binary)], check=True)
