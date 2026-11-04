import Foundation

// Legacy single-scene exports use a dynamic setting. The integrated app selects
// its fixed mixed or full scene by ID when opening it.
enum ReachMeasurementImmersion {
    static func setMeasuring(_ measuring: Bool) {
        guard Bundle.main.object(forInfoDictionaryKey: "DevelopmentLauncher") as? Bool != true else { return }
        let defaults = UserDefaults.standard
        if defaults.bool(forKey: "RC.Measurement.mixedSpace") != measuring {
            defaults.set(measuring, forKey: "RC.Measurement.mixedSpace")
        }
    }
}
