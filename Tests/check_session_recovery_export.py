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
static void Main(string[] args) {
    string entry = "WindowGroup(id: \"rehab-settings\") {\n    RehabSettingsBridgePOCView()\n}\n.defaultSize(width: 600, height: 360)\nWindowGroup(id: \"rehab-results\") {\n    Results()\n}\n.defaultSize(width: 520, height: 300)";
    string integrated = AddTitleGameWindows(entry);
    Require(integrated == AddTitleGameWindows(integrated), "Repeated integration must be identical");
    Require(integrated.Contains("WindowGroup(id: \"rehab-settings\", for: String.self)"), "Stable title identity");
    Require(integrated.Contains("defaultValue: { \"rehab-settings\" }"), "Launch and return reuse the same Title");
    foreach (string id in new[] { "development-cue", "development-pause", "development-game-menu", "development-checkpoint-tutorial" }) {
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
    // A full App catches migration into the type instead of its Scene body.
    string legacyApp = "import SwiftUI\nstruct MigrationPreview: App {\n    var body: some Scene {\n" + legacy + "\n    }\n}\n";
    string migratedApp = AddTitleGameWindows(legacyApp);
    Require(AddTitleGameWindows(migratedApp) == migratedApp, "Full App migration is idempotent");
    System.IO.File.WriteAllText(args[0], migratedApp);

    bool rejected = false;
    try { AddTitleGameWindows(entry + "\nWindowGroup(id: \"development-cue\") {}"); } catch (InvalidOperationException) { rejected = true; }
    Require(rejected, "Incomplete scene declarations rejected");
    string lifecycle = "import SwiftUI\n\nclass UnitySwiftUISceneDelegate {\n    // Original initialization preserved\n    func sceneDidBecomeActive(_ scene: UIScene) { unity.didBecomeActive() }\n    func sceneWillResignActive(_ scene: UIScene) { unity.willResignActive() }\n    func sceneDidEnterBackground(_ scene: UIScene) { unity.didEnterBackground() }\n    func sceneWillEnterForeground(_ scene: UIScene) { unity.willEnterForeground() }\n}";
    string aggregate = ConfigureSceneActivityCode(lifecycle);
    Require(aggregate == ConfigureSceneActivityCode(aggregate), "Delegate integration idempotent");
    Require(aggregate.Contains("Original initialization preserved") && aggregate.Contains("Self.activity.update(states)"), "Keep delegate, aggregate scenes");
    Require(aggregate.Contains("import UnityFramework"), "Generated delegate imports the framework pause API");
    Require(aggregate.StartsWith("import SwiftUI\nimport UnityFramework\n"), "Framework import follows Unity's generated imports");
    Require(aggregate.Contains("sceneDidDisconnect"), "Disconnected windows leave aggregate");
    Require(aggregate.Contains("preservingImmersion"), "Foreground inactive compositor keeps Unity active while a window closes");
    Require(aggregate.Contains("DevelopmentSessionRecovery.shared.applicationInterrupted()"), "Record aggregate inactivity before Unity stops, even without UIApplication notifications");
    Require(aggregate.Contains("updateActivity(scene, .background)"), "Window background routed through policy");
    Require(aggregate.Contains("UnityFramework.getInstance()?.pause(true)"), "Background explicitly pauses Unity before its drawable is revoked");
    Require(aggregate.Contains("UnityFramework.getInstance()?.pause(false)"), "Foreground and active lifecycle resumes Unity");
    Require(aggregate.Contains("setCompositorRenderingPaused(true)") && aggregate.Contains("setCompositorRenderingPaused(false)"),
        "Scene lifecycle explicitly gates compositor rendering");
    var inactiveBody = aggregate.Substring(aggregate.IndexOf("private func immersiveSceneWillResignActive"), aggregate.IndexOf("private func immersiveSceneDidEnterBackground") - aggregate.IndexOf("private func immersiveSceneWillResignActive"));
    Require(!inactiveBody.Contains("setCompositorRenderingPaused(true)") && !inactiveBody.Contains("pause(true)"),
        "System UI focus loss must not stop a still-running compositor");
    var activeBody = aggregate.Substring(aggregate.IndexOf("private func immersiveSceneDidBecomeActive"), aggregate.IndexOf("private func immersiveSceneWillResignActive") - aggregate.IndexOf("private func immersiveSceneDidBecomeActive"));
    Require(activeBody.Contains("pause(false)") && activeBody.Contains("setCompositorRenderingPaused(false)"),
        "Returning from system UI resumes gameplay and compositor");
    // Reproduce an older export: managed aggregate helpers exist, but the
    // lifecycle callbacks only forward aggregate activity (no immersive hooks).
    string legacyDelegate = lifecycle.Replace("unity.didBecomeActive()", "updateActivity(scene, .active)")
        .Replace("unity.willResignActive()", "updateActivity(scene, .inactive)")
        .Replace("unity.didEnterBackground()", "updateActivity(scene, .background)")
        .Replace("unity.willEnterForeground()", "updateActivity(scene, .inactive)");
    int legacyEnd = legacyDelegate.LastIndexOf('}');
    legacyDelegate = legacyDelegate.Insert(legacyEnd,
        "\n    // SUPERVISION AGGREGATE SCENE ACTIVITY\n    private func updateActivity(_ scene: UIScene, _ state: Int) {}\n");
    string upgradedDelegate = ConfigureSceneActivityCode(legacyDelegate);
    Require(upgradedDelegate == aggregate, "Legacy export gains the same wired callbacks as a fresh export");
    Require(upgradedDelegate == ConfigureSceneActivityCode(upgradedDelegate), "Legacy upgrade remains idempotent");
    foreach (string callback in new[] { "DidBecomeActive", "WillResignActive", "DidEnterBackground" }) {
        var body = Regex.Match(upgradedDelegate, @"func scene" + callback + @"\([^)]*\)\s*\{([^{}]*)\}").Groups[1].Value;
        Require(body.Split(new[] { "immersiveScene" + callback + "(scene)" }, StringSplitOptions.None).Length == 2,
            "Exactly one immersive recovery call inside scene" + callback);
        Require(body.IndexOf("immersiveScene", StringComparison.Ordinal) < body.IndexOf("updateActivity", StringComparison.Ordinal),
            "Immersive recovery precedes aggregate activity");
    }
    string foregroundBody = Regex.Match(upgradedDelegate, @"func sceneWillEnterForeground\([^)]*\)\s*\{([^{}]*)\}").Groups[1].Value;
    Require(foregroundBody.Trim() == "updateActivity(scene, .inactive)", "Foreground must not acquire a resign-active pause hook");
    rejected = false;
    try { ConfigureSceneActivityCode(legacyDelegate.Replace("updateActivity(scene, .active)", "customActivation()")); }
    catch (InvalidOperationException) { rejected = true; }
    Require(rejected, "Unexpected legacy callback body rejected instead of silently overwritten");
    rejected = false;
    try { ConfigureSceneActivityCode("class ChangedVendorDelegate {}"); } catch (InvalidOperationException) { rejected = true; }
    Require(rejected, "Unknown vendor delegate rejected");

    string compositor = "static bool _ShouldDispatchRepaint = false;\n- (void)repaintCompositorLayer\n{\n    if (self.engineLoadState == kUnityEngineLoadStateNotStarted)\n        return;\n\n    auto isRendererRunning = true;\n    else\n    {\n        if(_didResignActive)\n        {\n            UnityDisplayLinkCallback(0.0);\n            [self repaint];\n        }\n        else if (!UnityIsPaused())\n        {\n            UnityPause(1);\n        }\n    }\n}\n@implementation UnityVisionOSCompositorBridge\n\n+ (void)setLayerRenderer:(id)value {}\n@end";
    string guardedCompositor = ConfigureCompositorBackgroundPauseCode(compositor);
    Require(guardedCompositor == ConfigureCompositorBackgroundPauseCode(guardedCompositor), "Compositor pause integration idempotent");
    Require(guardedCompositor.Contains("SUPERVISION BACKGROUND COMPOSITOR GATE"), "Compositor patch is marked");
    Require(guardedCompositor.Contains("_SuperVisionBackgroundRenderingPaused"), "Lifecycle owns an explicit compositor render gate");
    Require(guardedCompositor.Contains("setSuperVisionBackgroundRenderingPaused:"), "Swift lifecycle can update the compositor gate");
    rejected = false;
    try { ConfigureCompositorBackgroundPauseCode("void changedCompositorLoop() {}"); } catch (InvalidOperationException) { rejected = true; }
    Require(rejected, "Unknown compositor loop rejected");
    Console.WriteLine("SESSION_RECOVERY_EXPORT_CHECKS_PASSED stable-window-values/delegate/upgrade/idempotence/rejection");
}
'''
with tempfile.TemporaryDirectory(prefix="dyno-recovery-export-") as folder:
    root = Path(folder)
    harness = root / "Checks.cs"
    harness.write_text("using System;\nusing System.Linq;\nusing System.Text.RegularExpressions;\nstatic class Checks {\n" + methods + driver + "\n}\n")
    binary = root / "checks.exe"
    subprocess.run([str(mono / "mcs"), "-langversion:latest", "-out:" + str(binary), str(harness)], check=True)
    migrated = root / "MigratedApp.swift"
    subprocess.run([str(mono / "mono"), str(binary), str(migrated)], check=True)
    subprocess.run(['xcrun', 'swiftc', '-frontend', '-parse', str(migrated)], check=True)
