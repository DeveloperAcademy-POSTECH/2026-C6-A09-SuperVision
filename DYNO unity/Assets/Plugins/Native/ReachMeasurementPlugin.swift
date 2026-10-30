import Foundation

// Low-frequency commands/status only. Hand coordinates stay entirely inside Unity.
@_cdecl("RC_MeasurementSetActive")
public func rcMeasurementSetActive(_ active: Int32) {
    let d = UserDefaults.standard
    d.set(active == 1, forKey: "RC.Measurement.active")
    d.set(-1, forKey: "RC.Measurement.phase")
    d.set(false, forKey: "RC.Measurement.paused")
    d.removeObject(forKey: "RC.Measurement.command")
}
@_cdecl("RC_MeasurementPopCommand")
public func rcMeasurementPopCommand() -> Int32 {
    let d = UserDefaults.standard
    let command = d.integer(forKey: "RC.Measurement.command")
    d.removeObject(forKey: "RC.Measurement.command")
    return (1...9).contains(command) ? Int32(command) : 0
}
@_cdecl("RC_MeasurementPublish")
public func rcMeasurementPublish(_ state: Int32, _ count: Int32, _ tracked: Int32, _ simulated: Int32) {
    let d = UserDefaults.standard
    d.set(Int(state), forKey: "RC.Measurement.state")
    d.set(Int(count), forKey: "RC.Measurement.count")
    d.set(tracked == 1, forKey: "RC.Measurement.tracked")
    d.set(simulated == 1, forKey: "RC.Measurement.simulated")
}
@_cdecl("RC_MeasurementPublishMessage")
public func rcMeasurementPublishMessage(_ text: UnsafePointer<CChar>?, _ right: Int32) {
    let d = UserDefaults.standard
    d.set(text.map { String(cString: $0) } ?? "", forKey: "RC.Measurement.message")
    d.set(right == 1, forKey: "RC.Measurement.right")
}


// Phase -1 is the legacy free-trajectory preview; 0...5 are ReachMovementFlow.Phase.
@_cdecl("RC_MeasurementPublishFlow")
public func rcMeasurementPublishFlow(_ phase: Int32, _ movement: Int32, _ remaining: Int32,
    _ title: UnsafePointer<CChar>?, _ guidance: UnsafePointer<CChar>?) {
    let d = UserDefaults.standard
    d.set(Int(phase), forKey: "RC.Measurement.phase")
    d.set(Int(movement), forKey: "RC.Measurement.movement")
    d.set(Int(remaining), forKey: "RC.Measurement.remaining")
    d.set(title.map { String(cString: $0) } ?? "", forKey: "RC.Measurement.title")
    d.set(guidance.map { String(cString: $0) } ?? "", forKey: "RC.Measurement.guidance")
}


@_cdecl("RC_MeasurementPublishQuality")
public func rcMeasurementPublishQuality(_ paused: Int32, _ gaps: Int32, _ missing: Float, _ rest: Float) {
    let d = UserDefaults.standard
    d.set(paused == 1, forKey: "RC.Measurement.paused")
    d.set(Int(gaps), forKey: "RC.Measurement.gapCount")
    d.set(Double(missing), forKey: "RC.Measurement.missingSeconds")
    d.set(Double(rest), forKey: "RC.Measurement.restSeconds")
}
