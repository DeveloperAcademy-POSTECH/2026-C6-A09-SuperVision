"""Exercise the product Unity-to-native HUD publisher without opening system windows."""
from pathlib import Path
import subprocess
import tempfile

repo = Path(__file__).resolve().parents[1]
source = (repo / "DYNO unity/Assets/Plugins/Native/DevelopmentLauncherPlugin.swift").read_text()
start = source.index("private var developmentPreviousPhase:")
end = source.index('@_cdecl("RC_DevelopmentPublishSession")', start)
publisher = source[start:end].replace("UserDefaults.standard", "defaults")
harness = r'''
import Foundation
let defaults = UserDefaults(suiteName: "DYNO.PausePublisher." + UUID().uuidString)!
let measuredGameFlowEnabled = true
let developmentTitleMailbox = DevelopmentTitleMailbox(defaults: defaults)
final class UIApplication {
    enum State { case active, inactive }
    static let shared = UIApplication()
    var applicationState = State.active
}
var opened: [String] = []
var dismissed: [String] = []
struct EnvironmentValues {
    func openWindow(id: String, value: String) { opened.append(id) }
    func dismissWindow(id: String) { dismissed.append(id) }
}
'''
driver = r'''
@main struct Checks {
    static func flush() async { try? await Task.sleep(nanoseconds: 30_000_000) }
    static func main() async {
        developmentPublishEnvironmentReady(0)
        developmentPublish(5, 0)
        await flush()
        precondition(!opened.contains("development-pause"), "Loading/reveal phase must not create a pause window")
        // The Unity wrist HUD replaces the old native timer even when readiness changes.
        developmentPublishEnvironmentReady(1)
        developmentPublish(5, 0)
        await flush()
        precondition(!opened.contains("development-pause") && !opened.contains("development-cue"))
        for _ in 0..<10 { developmentPublish(5, 0) }
        await flush()
        precondition(opened.isEmpty, "Ready frames must not create empty native controls")
        for phase: Int32 in [2, 7, 9] {
            let count = opened.filter { $0 == "development-cue" }.count
            developmentPublish(phase, 0)
            await flush()
            precondition(opened.filter { $0 == "development-cue" }.count == count + 1, "Real cue opens")
            developmentPublish(phase, 0)
            await flush()
            precondition(opened.filter { $0 == "development-cue" }.count == count + 1, "No duplicate cue")
            developmentPublish(3, 0)
            await flush()
            precondition(!developmentOpenWindows.contains("development-cue"), "Playing closes cue")
            precondition(dismissed.contains("development-cue"))
        }
        developmentPublish(6, 0)
        await flush()
        precondition(opened.contains("development-game-menu"), "Pause menu remains usable")
        developmentPublishEnvironmentReady(0)
        developmentPublish(1, 0)
        await flush()
        precondition(dismissed.contains("development-pause"), "Restart removes the old HUD before loading")
        precondition(!opened.contains("development-pause"))
        developmentPublishEnvironmentReady(1)
        developmentPublish(1, 0)
        await flush()
        precondition(!opened.contains("development-pause"), "Restart must not resurrect retired timer")
        developmentPublish(8, 0)
        await flush()
        precondition(developmentOpenWindows.contains("development-game-menu"), "Results remain available")
        developmentPublishEnvironmentReady(0)
        developmentPublish(0, 0)
        await flush()
        precondition(!DevelopmentPausePolicy.isVisible(0, environmentReady: false))
        precondition(!opened.contains("development-pause"), "No phase resurrects retired timer")
        print("PAUSE_WINDOW_READINESS_PASS retired timer/cue lifecycle/no duplicates/restart/pause/results/title")
    }
}
'''
with tempfile.TemporaryDirectory(prefix="dyno-pause-publisher-", dir="/private/tmp") as folder:
    root = Path(folder)
    swift = root / "Checks.swift"
    swift.write_text(harness + publisher + driver)
    binary = root / "checks"
    subprocess.run(["xcrun", "swiftc", "-parse-as-library", "-module-cache-path", str(root / "cache"),
        str(repo / "Native/SwiftCore/DevelopmentTitleMailbox.swift"), str(swift), "-o", str(binary)], check=True)
    subprocess.run([str(binary)], check=True)
