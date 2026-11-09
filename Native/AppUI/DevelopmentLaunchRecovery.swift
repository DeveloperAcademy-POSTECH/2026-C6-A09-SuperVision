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
                       "titleReturnRequest", "titleReturnAcknowledged", "retainedSession",
                       "systemSuspended", "interruptionGeneration"] {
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
    var windowID: String = "rehab-settings"
    @State private var windowOwner = UUID()
    @Environment(\.openWindow) private var openWindow
    @Environment(\.dismissWindow) private var dismissWindow
    @Environment(\.dismissImmersiveSpace) private var dismissSpace
    @Environment(\.scenePhase) private var scenePhase
    func body(content: Content) -> some View {
        content.task {
            DevelopmentSessionRecovery.shared.start(open: { id in
                openWindow(id: id, value: id)
            },
                close: { dismissWindow(id: $0) }, dismissSpace: { await dismissSpace() })
            DevelopmentSessionRecovery.shared.window(windowID, owner: windowOwner, phase: scenePhase, registering: true)
            if !isTitle && UserDefaults.standard.bool(forKey: "DYNO.Development.nativeRecovery") {
                openWindow(id: "rehab-settings", value: "rehab-settings"); dismissWindow(id: windowID)
            }
            // Gameplay controls are created as part of every normal game start.
            // Treating their first appearance as an application relaunch clears
            // the command we just sent and stops hand tracking.  Only the title
            // surface owns process-start cleanup.
            guard isTitle, launchRecovery.recover(defaults: .standard) else { return }
            DevelopmentSessionRecovery.shared.gameEnded()
            ReachUnityTransport.configure(right: true, running: false)
            if !isTitle { openWindow(id: "rehab-settings", value: "rehab-settings") }
            for id in ["development-cue", "development-pause", "development-game-menu"] {
                dismissWindow(id: id)
            }
            print("[DevelopmentLaunch] Restored title; transient game windows cleared")
        }
        .onChange(of: scenePhase) { _, value in
            DevelopmentSessionRecovery.shared.window(windowID, owner: windowOwner, phase: value)
            if value == .active && !isTitle && UserDefaults.standard.bool(forKey: "DYNO.Development.nativeRecovery") {
                openWindow(id: "rehab-settings", value: "rehab-settings"); dismissWindow(id: windowID)
            }
        }
        .onDisappear { DevelopmentSessionRecovery.shared.window(windowID, owner: windowOwner, phase: .background) }
    }
}
#endif
