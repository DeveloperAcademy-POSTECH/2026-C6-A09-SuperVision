//
//  DevelopmentLaunchRecoveryChecks.swift
//  SuperVision
//
//  Created by Minjae Kwon on 11/2/26.
//
import Foundation

@main struct DevelopmentLaunchRecoveryChecks {
    static func main() {
        let suite = "SuperVision.LaunchRecovery.Checks." + UUID().uuidString
        let defaults = UserDefaults(suiteName: suite)!
        defer { defaults.removePersistentDomain(forName: suite) }
        let recovery = DevelopmentLaunchRecoveryState()
        defaults.set(2, forKey: "DYNO.Development.phase")
        defaults.set(3, forKey: "DYNO.Development.countdown")
        defaults.set(1, forKey: "DYNO.Development.command")
        defaults.set("old-request", forKey: "DYNO.Development.titleReturnRequest")
        defaults.set(true, forKey: "DYNO.Development.menuPresent")
        defaults.set(true, forKey: "DYNO.Development.disableAmplification")
        defaults.set(0.5, forKey: "DYNO.Development.cliffOpacity")
        defaults.set(1, forKey: "DYNO.Development.gripMode")
        defaults.set("measurement", forKey: "ReachMeasurement.current")
        precondition(recovery.recover(defaults: defaults))
        precondition(defaults.integer(forKey: "DYNO.Development.phase") == 0)
        precondition(defaults.object(forKey: "DYNO.Development.command") == nil)
        precondition(defaults.object(forKey: "DYNO.Development.titleReturnRequest") == nil)
        precondition(!defaults.bool(forKey: "DYNO.Development.menuPresent"))
        precondition(defaults.bool(forKey: "DYNO.Development.disableAmplification"))
        precondition(defaults.double(forKey: "DYNO.Development.cliffOpacity") == 0.5)
        precondition(defaults.integer(forKey: "DYNO.Development.gripMode") == 1)
        precondition(defaults.string(forKey: "ReachMeasurement.current") == "measurement")
        // A HUD appearing during this process must not reset a live game.
        defaults.set(3, forKey: "DYNO.Development.phase")
        precondition(!recovery.recover(defaults: defaults))
        precondition(defaults.integer(forKey: "DYNO.Development.phase") == 3)
        print("DEVELOPMENT_LAUNCH_RECOVERY_CHECKS_PASSED")
    }
}
