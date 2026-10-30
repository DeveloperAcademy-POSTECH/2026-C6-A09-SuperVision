import Foundation
import SwiftUI

private enum RehabProbeKeys {
    static let pendingMode = "RC.Probe.pendingMode"
    static let lastMode = "RC.Probe.lastMode"
    static let resultCount = "RC.Probe.resultCount"
    static let resultSource = "RC.Probe.resultSource"
    static let resultSequence = "RC.Probe.resultSequence"
    static let debugHold = "RC.Probe.debugHold"
}

@_cdecl("RC_ProbeReset")
public func rcProbeReset() {
    rcMeasurementSetActive(0)
    let defaults = UserDefaults.standard
    defaults.removeObject(forKey: RehabProbeKeys.pendingMode)
    defaults.removeObject(forKey: RehabProbeKeys.resultCount)
    defaults.removeObject(forKey: RehabProbeKeys.resultSource)
    defaults.removeObject(forKey: RehabProbeKeys.resultSequence)
    defaults.removeObject(forKey: RehabProbeKeys.debugHold)
    print("[RehabNative] Ready")
}

@_cdecl("RC_ProbePopMode")
public func rcProbePopMode() -> Int32 {
    let defaults = UserDefaults.standard
    let mode = defaults.integer(forKey: RehabProbeKeys.pendingMode)
    guard (1...3).contains(mode) else { return 0 }
    defaults.removeObject(forKey: RehabProbeKeys.pendingMode)
    print("[RehabNative] Consumed course mode=\(mode)")
    return Int32(mode)
}

@_cdecl("RC_ProbePopDebugHold")
public func rcProbePopDebugHold() -> Int32 {
#if targetEnvironment(simulator)
    let defaults = UserDefaults.standard
    guard defaults.bool(forKey: RehabProbeKeys.debugHold) else { return 0 }
    defaults.removeObject(forKey: RehabProbeKeys.debugHold)
    return 1
#else
    return 0
#endif
}

@_cdecl("RC_ProbeIsSimulator")
public func rcProbeIsSimulator() -> Int32 {
#if targetEnvironment(simulator)
    return 1
#else
    return 0
#endif
}

// Backwards-compatible entry point, if an old C# caller still uses it.
@_cdecl("RC_ProbeComplete")
public func rcProbeComplete(_ completedCount: Int32) {
    publishCompletion(completedCount, source: "real")
}

@_cdecl("RC_ProbeCompleteWithSource")
public func rcProbeCompleteWithSource(_ completedCount: Int32, _ isDebug: Int32) {
    publishCompletion(completedCount, source: isDebug == 1 ? "simulated" : "real")
}

private func publishCompletion(_ count: Int32, source: String) {
    let defaults = UserDefaults.standard
    let nextSequence = defaults.integer(forKey: RehabProbeKeys.resultSequence) + 1
    defaults.set(Int(count), forKey: RehabProbeKeys.resultCount)
    defaults.set(source, forKey: RehabProbeKeys.resultSource)
    defaults.set(nextSequence, forKey: RehabProbeKeys.resultSequence)
    print("[RehabNative] Completed count=\(count), source=\(source), seq=\(nextSequence)")

    DispatchQueue.main.async {
        EnvironmentValues().openWindow(id: "rehab-results")
        NotificationCenter.default.post(
            name: Notification.Name("RC.Probe.completed"), object: nil
        )
    }
}
