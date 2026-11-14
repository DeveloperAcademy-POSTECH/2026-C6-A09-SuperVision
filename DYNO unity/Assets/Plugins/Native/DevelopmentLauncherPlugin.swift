//
//  DevelopmentLauncherPlugin.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/30/26.
//

import Foundation
import SwiftUI
import UIKit

// These exported C symbols are the Unity ↔ Swift game bridge. Their historical
// names stay ABI-compatible, but they are production features for both Debug and
// Release measured-game flows, not the Debug-only direct launcher.
private var measuredGameFlowEnabled: Bool {
    Bundle.main.object(forInfoDictionaryKey: "MeasuredGameFlow") as? Bool == true
}

private let developmentTitleMailbox = DevelopmentTitleMailbox()

@_cdecl("RC_DevelopmentPopCommand")
public func developmentPopCommand() -> Int32 {
    guard measuredGameFlowEnabled else { return 0 }
    var command = developmentTitleMailbox.popCommand {
        ReachUnityTransport.configure(right: true, running: false)
    }
    // 16: native recovery cleanup. Nobody is watching the old game any more, so
    // Unity returns to the title at once instead of playing the exit sequence.
    if command == 2 && developmentTitleMailbox.isRecoveryCleanup { command = 16 }
    // A new course starts transparent; pause/resume preserves the current menu choice.
    if [1, 6, 9, 10, 12, 13, 15].contains(command) {
        UserDefaults.standard.set(0.0, forKey: "DYNO.Development.cliffOpacity")
        UserDefaults.standard.set(false, forKey: DevelopmentPausePolicy.environmentReadyKey)
    }
    return command
}

// Called by Unity on the frame after ReturnToTitle, after deferred Destroy has run.
@_cdecl("RC_DevelopmentAcknowledgeTitleReturn")
public func developmentAcknowledgeTitleReturn() {
    guard measuredGameFlowEnabled, developmentTitleMailbox.acknowledge() else { return }
    // The app closes these windows only after accepting this acknowledgment.
    DispatchQueue.main.async { developmentOpenWindows.removeAll() }
}

// System pause is independent of the ordinary command slot and survives until
// Unity resumes. It cannot be overwritten by a late pause/menu command.
@_cdecl("RC_DevelopmentInterruptionGeneration")
public func developmentInterruptionGeneration() -> Int32 {
    let d = UserDefaults.standard
    return d.bool(forKey: "DYNO.Development.systemSuspended")
        ? Int32(clamping: d.integer(forKey: "DYNO.Development.interruptionGeneration")) : 0
}

private var developmentRetainedPublication: DevelopmentRetainedSession?
@_cdecl("RC_DevelopmentPublishRetention")
public func developmentPublishRetention(_ session: Int32, _ generation: Int32, _ ready: Int32, _ suspended: Int32) {
    guard measuredGameFlowEnabled else { return }
    let value = DevelopmentRetainedSession(session: session, generation: generation, ready: ready != 0, suspended: suspended != 0)
    guard value != developmentRetainedPublication else { return }
    developmentRetainedPublication = value
    if let data = try? JSONEncoder().encode(value) {
        UserDefaults.standard.set(data, forKey: DevelopmentRetainedSession.key)
    }
}

private var developmentPreviousPhase: Int32 = -1
private var developmentPreviousEnvironmentReady = false
private var developmentOpenWindows = Set<String>()

// Unity publishes this before its phase snapshot. Loading a scene isn't enough:
// the forest reveal must finish inside a ready immersive space first.
@_cdecl("RC_DevelopmentPublishEnvironmentReady")
public func developmentPublishEnvironmentReady(_ ready: Int32) {
    guard measuredGameFlowEnabled else { return }
    let value = ready != 0
    if UserDefaults.standard.bool(forKey: DevelopmentPausePolicy.environmentReadyKey) != value {
        UserDefaults.standard.set(value, forKey: DevelopmentPausePolicy.environmentReadyKey)
    }
}

@_cdecl("RC_DevelopmentPublish")
public func developmentPublish(_ phase: Int32, _ countdown: Int32) {
    guard measuredGameFlowEnabled else { return }
    if UserDefaults.standard.bool(forKey: "DYNO.Development.nativeRecovery") {
        // A late player frame must not reopen the abandoned game's controls.
        if phase == 0 { developmentPreviousPhase = 0 }
        return
    }
    UserDefaults.standard.set(Date().timeIntervalSince1970, forKey: "DYNO.Development.updatedAt")
    UserDefaults.standard.set(Int(phase), forKey: "DYNO.Development.phase")
    UserDefaults.standard.set(Int(countdown), forKey: "DYNO.Development.countdown")
    // Keep the results window available until cleanup has been acknowledged.
    if phase == 0 && developmentTitleMailbox.ownsWindows { return }
    if phase != 0 { developmentTitleMailbox.beganGame() }
    if UserDefaults.standard.bool(forKey: "DYNO.Development.systemSuspended") {
        DispatchQueue.main.async { developmentOpenWindows.removeAll() }
        return
    }
    let environmentReady = UserDefaults.standard.bool(forKey: DevelopmentPausePolicy.environmentReadyKey)
    if phase != developmentPreviousPhase || environmentReady != developmentPreviousEnvironmentReady {
        let previous = developmentPreviousPhase
        developmentPreviousPhase = phase
        developmentPreviousEnvironmentReady = environmentReady
        DispatchQueue.main.async {
            // Keep scene sessions (and their placements) for the whole game visit.
            // Preparing/Dissolving are also visited by Restart; they are not exits.
            let inGame = [1, 2, 3, 5, 6, 7, 8, 9, 10].contains(phase)
            func openOnce(_ id: String) {
                let key = "DYNO.Development.windowPresent." + id
                if let present = UserDefaults.standard.object(forKey: key) as? Bool, !present {
                    developmentOpenWindows.remove(id)
                }
                if developmentOpenWindows.insert(id).inserted { EnvironmentValues().openWindow(id: id, value: id) }
            }
            if inGame {
                openOnce("development-cue")
                // The phase can stay Dissolving while the forest becomes visible.
                if DevelopmentPausePolicy.isVisible(Int(phase), environmentReady: environmentReady) {
                    openOnce("development-pause")
                } else if developmentOpenWindows.remove("development-pause") != nil {
                    EnvironmentValues().dismissWindow(id: "development-pause")
                }
                if [6, 8].contains(phase) {
                    if !UserDefaults.standard.bool(forKey: "DYNO.Development.menuPresent") {
                        developmentOpenWindows.remove("development-game-menu")
                    }
                    openOnce("development-game-menu")
                }
            } else {
                if UIApplication.shared.applicationState == .active &&
                    (phase == 4 || (phase == 0 && [1, 2, 3, 5, 6, 7, 8, 9].contains(previous))) {
                    EnvironmentValues().openWindow(id: "rehab-settings", value: "rehab-settings")
                }
                for id in developmentOpenWindows { EnvironmentValues().dismissWindow(id: id) }
                developmentOpenWindows.removeAll()
            }
        }
    }
}

@_cdecl("RC_DevelopmentPublishSession")
public func developmentPublishSession(_ remaining: Float, _ reason: Int32, _ completed: Int32, _ total: Int32, _ simulated: Int32) {
    // Preserve develop's ABI and clear extended state when a legacy course starts.
    developmentPublishSessionV2(remaining, reason, completed, total, simulated, 0, 180, 0)
}

// Version the extended snapshot instead of changing the shared five-argument ABI.
// One publication avoids resetting the visible timer/rest state between calls.
@_cdecl("RC_DevelopmentPublishSessionV2")
public func developmentPublishSessionV2(_ remaining: Float, _ reason: Int32, _ completed: Int32, _ total: Int32, _ simulated: Int32, _ ropePhase: Int32, _ seconds: Int32, _ checkpointFlag: Int32) {
    guard measuredGameFlowEnabled else { return }
    let d = UserDefaults.standard
    d.set(max(1, Int(seconds)), forKey: "DYNO.Development.duration")
    d.set(checkpointFlag != 0, forKey: "DYNO.Development.showCheckpointFlag")
    d.set(Int(ropePhase), forKey: "DYNO.Development.ropePhase")
    d.set(remaining, forKey: "DYNO.Development.remaining")
    d.set(Int(reason), forKey: "DYNO.Development.reason")
    d.set(Int(completed), forKey: "DYNO.Development.completed")
    d.set(Int(total), forKey: "DYNO.Development.total")
    d.set(simulated == 1, forKey: "DYNO.Development.simulatedEnd")
}

@_cdecl("RC_DevelopmentVolume")
public func developmentVolume(_ channel: Int32) -> Float {
    let key = channel == 0 ? "DYNO.Development.musicVolume" : "DYNO.Development.effectsVolume"
    guard let value = UserDefaults.standard.object(forKey: key) as? NSNumber else { return channel == 0 ? 0.7 : 0.8 }
    return min(1, max(0, value.floatValue))
}

@_cdecl("RC_DevelopmentForestFlags")
public func developmentForestFlags() -> Int32 {
#if DEBUG
    let defaults = UserDefaults.standard
    let hideGrass = defaults.object(forKey: "DYNO.Development.hideGrass") as? Bool ?? true
    let hideTrees = defaults.object(forKey: "DYNO.Development.hideTrees") as? Bool ?? true
    return (hideGrass ? 1 : 0) | (hideTrees ? 2 : 0)
#else
    return 0
#endif
}

@_cdecl("RC_DevelopmentGripMode")
public func developmentGripMode() -> Int32 {
    guard measuredGameFlowEnabled else { return 0 }
    return Int32(UserDefaults.standard.integer(forKey: "DYNO.Development.gripMode"))
}

@_cdecl("RC_DevelopmentCliffOpacity")
public func developmentCliffOpacity() -> Float {
    let value = UserDefaults.standard.object(forKey: "DYNO.Development.cliffOpacity") as? NSNumber
    return min(1, max(0, value?.floatValue ?? 0))
}
