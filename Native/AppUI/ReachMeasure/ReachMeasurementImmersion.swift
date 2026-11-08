import Foundation

// Legacy single-scene exports use a dynamic setting. The integrated app selects
// the measurement or climbing scene by ID when opening it.
enum ReachMeasurementImmersion {
    static func setMeasuring(_ measuring: Bool) {
        let defaults = UserDefaults.standard
        if defaults.bool(forKey: "RC.Measurement.mixedSpace") != measuring {
            defaults.set(measuring, forKey: "RC.Measurement.mixedSpace")
        }
    }
}
