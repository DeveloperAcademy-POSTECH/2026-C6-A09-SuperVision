import Foundation

let defaults = UserDefaults.standard
let prefix = "DYNO.Development."
let names = ["skyMistUpperDegrees", "skyMistOpacity", "skyMistUpperDegrees.v2", "skyMistOpacity.v2",
             "phase", "menuPresent", "skyMistAppliedUpperDegrees", "skyMistAppliedOpacity",
             "skyMistAppliedAt", "skyMistAppliedAscent", "skyMistAppliedVisible"]
let keys = names.map { prefix + $0 }
let prior = keys.map { defaults.object(forKey: $0) }
defer {
    for (i, key) in keys.enumerated() {
        if let value = prior[i] { defaults.set(value, forKey: key) }
        else { defaults.removeObject(forKey: key) }
    }
}
func set(_ name: String, _ value: Any) { defaults.set(value, forKey: prefix + name) }
func number(_ name: String) -> Double { defaults.double(forKey: prefix + name) }
func check(_ angle: Float, _ opacity: Float) {
    precondition(abs(developmentSkyMistSetting(0) - angle) < 0.001)
    precondition(abs(developmentSkyMistSetting(1) - opacity) < 0.001)
}
for key in keys { defaults.removeObject(forKey: key) }
// Existing installations must get the requested new baseline, not an old saved choice.
set("skyMistUpperDegrees", 5); set("skyMistOpacity", 0.4)
check(-60, 0)
precondition(developmentSkyMistSetting(2) == 0)
set("skyMistUpperDegrees.v2", -15); set("skyMistOpacity.v2", 0.65)
set("phase", 6); set("menuPresent", true)
#if DYNO_DEVELOPMENT_LAUNCHER
check(-15, 0.65)
precondition(developmentSkyMistSetting(2) == 1)
set("phase", 3); precondition(developmentSkyMistSetting(2) == 0)
set("phase", 6); set("menuPresent", false); precondition(developmentSkyMistSetting(2) == 0)
set("skyMistUpperDegrees.v2", 0); set("skyMistOpacity.v2", 0); check(0, 0)
set("skyMistUpperDegrees.v2", -999); set("skyMistOpacity.v2", 999); check(-60, 1)
set("skyMistUpperDegrees.v2", 999); set("skyMistOpacity.v2", -999); check(10, 0)
set("skyMistUpperDegrees.v2", "invalid"); set("skyMistOpacity.v2", "invalid"); check(-60, 0)
developmentSkyMistApplied(-20, 0.8, 1, 1)
precondition(number("skyMistAppliedUpperDegrees") == -20)
precondition(abs(number("skyMistAppliedOpacity") - 0.8) < 0.001)
precondition(number("skyMistAppliedAscent") == 1)
precondition(defaults.bool(forKey: prefix + "skyMistAppliedVisible"))
// A paused-transition or hidden dome must not be reported as a completed sky.
developmentSkyMistApplied(-20, 0.8, 0.2, 0)
precondition(abs(number("skyMistAppliedAscent") - 0.2) < 0.001)
precondition(!defaults.bool(forKey: prefix + "skyMistAppliedVisible"))
developmentSkyMistApplied(-60, 0, 1, 1)
precondition(number("skyMistAppliedOpacity") == 0)
developmentSkyMistApplied(.nan, .infinity, 0, 0)
precondition(number("skyMistAppliedUpperDegrees") == -60)
print("SKY_MIST_DEBUG_PASS legacy defaults, persisted edits, zero, bounds, invalid data, pause/resume and actual render-state feedback")
#else
check(-60, 0)
precondition(developmentSkyMistSetting(2) == 0)
developmentSkyMistApplied(-20, 1, 1, 1)
precondition(defaults.object(forKey: prefix + "skyMistAppliedAt") == nil)
print("SKY_MIST_RELEASE_PASS development overrides and preview disabled")
#endif
precondition(number("skyMistUpperDegrees") == 5 && number("skyMistOpacity") == 0.4)
