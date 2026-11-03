//
//  DevelopmentLaunchRecovery.swift
//  SuperVision
//
//  Created by Minjae Kwon on 11/2/26.
//
import Foundation

// Process-local gate: a restored HUD may be the first scene after a crash.
// Clear transient gameplay state once, never settings or saved measurements.
final class DevelopmentLaunchRecoveryState {
    private var recovered = false
    func recover(defaults: UserDefaults) -> Bool {
        guard !recovered else { return false }
        recovered = true
        if Bundle.main.object(forInfoDictionaryKey: "PersonalizedCourseExperiment") as? Bool == true {
            defaults.set(true, forKey: "DYNO.Personalized.amplification")
        }
        for suffix in ["phase", "countdown", "updatedAt", "command", "remaining", "reason",
                       "completed", "total", "simulatedEnd", "menuPresent",
                       "titleReturnRequest", "titleReturnAcknowledged"] {
            defaults.removeObject(forKey: "DYNO.Development." + suffix)
        }
        return true
    }
}

#if os(visionOS)
import SwiftUI
import UnityFramework

@MainActor private let launchRecovery = DevelopmentLaunchRecoveryState()

struct DevelopmentLaunchRecovery: ViewModifier {
    var isTitle = false
    @Environment(\.openWindow) private var openWindow
    @Environment(\.dismissWindow) private var dismissWindow
    func body(content: Content) -> some View {
        content.task {
            guard launchRecovery.recover(defaults: .standard) else { return }
            ReachUnityTransport.configure(right: true, running: false)
            if !isTitle { openWindow(id: "rehab-settings") }
            for id in ["development-cue", "development-pause", "development-game-menu"] {
                dismissWindow(id: id)
            }
            print("[DevelopmentLaunch] Restored title; transient game windows cleared")
        }
    }
}
#endif
