//
//  DevelopmentLauncherPlugin.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/30/26.
//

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
    if command == 2 { ReachUnityTransport.configure(right: true, running: false) }
    return Int32(command)
}

private var developmentPreviousPhase: Int32 = -1

@_cdecl("RC_DevelopmentPublish")
public func developmentPublish(_ phase: Int32, _ countdown: Int32) {
    guard developmentLauncherEnabled else { return }
    UserDefaults.standard.set(Date().timeIntervalSince1970, forKey: "DYNO.Development.updatedAt")
    UserDefaults.standard.set(Int(phase), forKey: "DYNO.Development.phase")
    UserDefaults.standard.set(Int(countdown), forKey: "DYNO.Development.countdown")
    if phase != developmentPreviousPhase {
        let previousPhase = developmentPreviousPhase
        developmentPreviousPhase = phase
        DispatchQueue.main.async {
            if phase == 3 || phase == 7 {
                if (phase == 3 && previousPhase != 6) || !UserDefaults.standard.bool(forKey: "DYNO.Development.panelVisible") {
                    EnvironmentValues().openWindow(id: "development-pause")
                }
            }
            else if phase != 6 { EnvironmentValues().dismissWindow(id: "development-pause") }
        }
    }
}

@_cdecl("RC_DevelopmentGripMode")
public func developmentGripMode() -> Int32 {
    guard developmentLauncherEnabled else { return 0 }
    return Int32(UserDefaults.standard.integer(forKey: "DYNO.Development.gripMode"))
}
