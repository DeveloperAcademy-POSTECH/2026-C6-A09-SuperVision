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
    let command = developmentTitleMailbox.popCommand {
        ReachUnityTransport.configure(right: true, running: false)
    }
    // A new course starts transparent; pause/resume preserves the current menu choice.
    if [1, 6, 9, 10, 12, 13, 15].contains(command) {
        UserDefaults.standard.set(0.0, forKey: "DYNO.Development.cliffOpacity")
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
private var developmentOpenWindows = Set<String>()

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
    if phase != developmentPreviousPhase {
        let previous = developmentPreviousPhase
        developmentPreviousPhase = phase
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
                // The cue must be connected before relative placement of the HUD.
                if [2, 3, 6, 7, 8, 9].contains(phase) { openOnce("development-pause") }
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

// Keep this symbol in Release as well: Unity's bridge must always link, but
// device-local development tuning must not affect production rendering.
@_cdecl("RC_DevelopmentSkyMistSetting")
public func developmentSkyMistSetting(_ setting: Int32) -> Float {
    let fallback: Float = setting == 0 ? -60 : 0
#if DYNO_DEVELOPMENT_LAUNCHER
    if setting == 2 {
        let d = UserDefaults.standard
        return d.integer(forKey: "DYNO.Development.phase") == 6 && d.bool(forKey: "DYNO.Development.menuPresent") ? 1 : 0
    }
    // A new tuning baseline: do not silently reuse the old +5°/40% saved values.
    // Subsequent adjustments still persist normally on this device.
    let key = setting == 0 ? "DYNO.Development.skyMistUpperDegrees.v2" : "DYNO.Development.skyMistOpacity.v2"
    let value = (UserDefaults.standard.object(forKey: key) as? NSNumber)?.floatValue ?? fallback
    guard value.isFinite else { return fallback }
    return setting == 0 ? min(10, max(-60, value)) : min(1, max(0, value))
#else
    return setting == 2 ? 0 : fallback
#endif
}

@_cdecl("RC_DevelopmentSkyMistApplied")
public func developmentSkyMistApplied(_ upperDegrees: Float, _ opacity: Float, _ ascent: Float, _ visible: Int32) {
#if DYNO_DEVELOPMENT_LAUNCHER
    guard upperDegrees.isFinite, opacity.isFinite, ascent.isFinite else { return }
    let d = UserDefaults.standard
    let now = Date().timeIntervalSince1970
    if now - d.double(forKey: "DYNO.Development.skyMistAppliedAt") < 1,
       abs(d.double(forKey: "DYNO.Development.skyMistAppliedUpperDegrees") - Double(upperDegrees)) < 0.001,
       abs(d.double(forKey: "DYNO.Development.skyMistAppliedOpacity") - Double(opacity)) < 0.001,
       abs(d.double(forKey: "DYNO.Development.skyMistAppliedAscent") - Double(ascent)) < 0.001,
       d.bool(forKey: "DYNO.Development.skyMistAppliedVisible") == (visible != 0) { return }
    d.set(Double(upperDegrees), forKey: "DYNO.Development.skyMistAppliedUpperDegrees")
    d.set(Double(opacity), forKey: "DYNO.Development.skyMistAppliedOpacity")
    d.set(Double(ascent), forKey: "DYNO.Development.skyMistAppliedAscent")
    d.set(visible != 0, forKey: "DYNO.Development.skyMistAppliedVisible")
    d.set(now, forKey: "DYNO.Development.skyMistAppliedAt")
#endif
}
