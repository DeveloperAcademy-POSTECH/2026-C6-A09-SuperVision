import Foundation
import SwiftUI

// Enabled exclusively by the development launcher's export flag.
private var developmentLauncherEnabled: Bool {
    Bundle.main.object(forInfoDictionaryKey: "DevelopmentLauncher") as? Bool == true
}

@_cdecl("RC_DevelopmentPopCommand")
public func developmentPopCommand() -> Int32 {
    guard developmentLauncherEnabled else { return 0 }
    let defaults = UserDefaults.standard
    let command = defaults.integer(forKey: "DYNO.Development.command")
    defaults.removeObject(forKey: "DYNO.Development.command")
    return Int32(command)
}

@_cdecl("RC_DevelopmentPublish")
public func developmentPublish(_ phase: Int32, _ countdown: Int32) {
    guard developmentLauncherEnabled else { return }
    UserDefaults.standard.set(Date().timeIntervalSince1970, forKey: "DYNO.Development.updatedAt")
    UserDefaults.standard.set(Int(phase), forKey: "DYNO.Development.phase")
    UserDefaults.standard.set(Int(countdown), forKey: "DYNO.Development.countdown")
}

@_cdecl("RC_DevelopmentOpenPause")
public func developmentOpenPause() {
    guard developmentLauncherEnabled else { return }
    DispatchQueue.main.async { EnvironmentValues().openWindow(id: "rehab-settings") }
}
