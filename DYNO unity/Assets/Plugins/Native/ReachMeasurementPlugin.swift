import Foundation

// Low-frequency commands/status only. Hand coordinates stay entirely inside Unity.
@_cdecl("RC_MeasurementSetActive")
public func rcMeasurementSetActive(_ active: Int32) {
    let d = UserDefaults.standard
    d.set(active == 1, forKey: "RC.Measurement.active")
    d.removeObject(forKey: "RC.Measurement.command")
}
@_cdecl("RC_MeasurementPopCommand")
public func rcMeasurementPopCommand() -> Int32 {
    let d = UserDefaults.standard
    let command = d.integer(forKey: "RC.Measurement.command")
    d.removeObject(forKey: "RC.Measurement.command")
    return (1...6).contains(command) ? Int32(command) : 0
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
