import Foundation

// Shared with the generated CompositorSpace scene's AppStorage binding.
// Full immersion remains the app default; only a measurement attempt requests passthrough.
enum ReachMeasurementImmersion {
    static func setMeasuring(_ measuring: Bool) {
        let defaults = UserDefaults.standard
        if defaults.bool(forKey: "RC.Measurement.mixedSpace") != measuring {
            defaults.set(measuring, forKey: "RC.Measurement.mixedSpace")
        }
    }
}
