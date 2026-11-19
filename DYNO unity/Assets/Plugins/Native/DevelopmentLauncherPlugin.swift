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

// One native system-font atlas per process, reused for every timer update.
// The Unity render thread never waits synchronously for the main thread.
private let wristFontLock = NSLock()
private var wristFontRequested = false
private var wristFontPNG: Data?
@_cdecl("RC_WristCopyFontAtlas")
public func wristCopyFontAtlas(_ output: UnsafeMutablePointer<UInt8>?, _ capacity: Int32) -> Int32 {
    wristFontLock.lock()
    if let data = wristFontPNG {
        defer { wristFontLock.unlock() }
        guard let output, capacity >= data.count else { return -Int32(data.count) }
        data.copyBytes(to: output, count: data.count)
        return Int32(data.count)
    }
    let request = !wristFontRequested
    wristFontRequested = true
    wristFontLock.unlock()
    if request {
        DispatchQueue.main.async {
            let format = UIGraphicsImageRendererFormat()
            format.scale = 1; format.opaque = false
            let renderer = UIGraphicsImageRenderer(size: CGSize(width: 1024, height: 128), format: format)
            let attrs: [NSAttributedString.Key: Any] = [
                .font: UIFont.monospacedDigitSystemFont(ofSize: 80, weight: .medium),
                .foregroundColor: UIColor.white
            ]
            let data = renderer.pngData { _ in
                for (index, character) in "0123456789:".enumerated() {
                    let text = String(character) as NSString
                    let size = text.size(withAttributes: attrs)
                    text.draw(at: CGPoint(x: CGFloat(index * 64) + (64 - size.width) / 2,
                                          y: (128 - size.height) / 2), withAttributes: attrs)
                }
            }
            wristFontLock.lock(); wristFontPNG = data; wristFontLock.unlock()
        }
    }
    return 0 // Not ready: retain the legible fallback and retry later.
}

// Explicit simulator-only visual/input fixture. Never substitutes patient hand input.
@_cdecl("RC_WristHUDPreview")
public func wristHUDPreview() -> Int32 {
#if DEBUG && targetEnvironment(simulator)
    let args = ProcessInfo.processInfo.arguments
    if args.contains("--wrist-hud-autotest") { return 2 }
    return args.contains("--wrist-hud-preview") ? 1 : 0
#else
    return 0
#endif
}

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
        UserDefaults.standard.removeObject(forKey: "DYNO.Development.checkpointTutorialCompleted")
        developmentCheckpointTutorialShown = false
        DispatchQueue.main.async {
            if developmentOpenWindows.remove("development-checkpoint-tutorial") != nil {
                EnvironmentValues().dismissWindow(id: "development-checkpoint-tutorial")
            }
        }
    }
#if !DYNO_DEVELOPMENT_LAUNCHER
    if command == 17 { return 0 }
#endif
    return command
}

// Called by Unity on the frame after ReturnToTitle, after deferred Destroy has run.
@_cdecl("RC_DevelopmentAcknowledgeTitleReturn")
public func developmentAcknowledgeTitleReturn() {
    guard measuredGameFlowEnabled, developmentTitleMailbox.acknowledge() else { return }
    // The app closes these windows only after accepting this acknowledgment.
    DispatchQueue.main.async {
        if developmentOpenWindows.remove("development-checkpoint-tutorial") != nil {
            EnvironmentValues().dismissWindow(id: "development-checkpoint-tutorial")
        }
        developmentOpenWindows.removeAll()
    }
}

// System pause is independent of the ordinary command slot and survives until
// Unity resumes. It cannot be overwritten by a late pause/menu command.
@_cdecl("RC_DevelopmentInterruptionGeneration")
public func developmentInterruptionGeneration() -> Int32 {
    let d = UserDefaults.standard
    return d.bool(forKey: "DYNO.Development.systemSuspended")
        ? Int32(clamping: d.integer(forKey: "DYNO.Development.interruptionGeneration")) : 0
}

// Unlike the generation, this remains useful before Unity's interruption
// observer has received its next frame. The hand bridge uses it only to avoid
// reviving a provider that native recovery has just stopped; an explicit
// `ReachUnityTransport.configure(..., running: true)` for resume still wins.
@_cdecl("RC_DevelopmentSystemSuspended")
public func developmentSystemSuspended() -> Int32 {
    UserDefaults.standard.bool(forKey: "DYNO.Development.systemSuspended") ? 1 : 0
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
private var developmentCheckpointTutorialShown = false
private var developmentCheckpointTutorialOpenAt = -Double.infinity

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
            // Preparing/Dissolving are also visited by Restart; they are not exits.
            // Native cues exist only while they have content; the menu keeps its placement.
            let inGame = [1, 2, 3, 5, 6, 7, 8, 9, 10].contains(phase)
            func openOnce(_ id: String) {
                let key = "DYNO.Development.windowPresent." + id
                if let present = UserDefaults.standard.object(forKey: key) as? Bool, !present {
                    developmentOpenWindows.remove(id)
                }
                if developmentOpenWindows.insert(id).inserted { EnvironmentValues().openWindow(id: id, value: id) }
            }
            if inGame {
                // Only countdown/start/end cues have native content.
                if ![2, 7, 9].contains(phase) {
                    if developmentOpenWindows.remove("development-cue") != nil {
                        EnvironmentValues().dismissWindow(id: "development-cue")
                    }
                } else {
                    openOnce("development-cue")
                }
                developmentOpenWindows.remove("development-pause")
                EnvironmentValues().dismissWindow(id: "development-pause")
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
@_cdecl("RC_DevelopmentTutorialSkipAvailable")
public func developmentTutorialSkipAvailable(_ available: Int32) {
#if DYNO_DEVELOPMENT_LAUNCHER
    let defaults = UserDefaults.standard
    let key = "DYNO.Development.canSkipTutorial"
    if defaults.bool(forKey: key) != (available != 0) { defaults.set(available != 0, forKey: key) }
#endif
}

// Recording follows the game's selected arm even when no personal measurement was loaded.
@_cdecl("RC_DevelopmentPublishMovementHand")
public func developmentPublishMovementHand(_ hand: Int32) {
    let d = UserDefaults.standard
    let key = "DYNO.Development.movementHand"
    guard hand == 0 || hand == 1 else { d.removeObject(forKey: key); return }
    if d.object(forKey: key) as? Int != Int(hand) { d.set(Int(hand), forKey: key) }
}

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

// Called synchronously by gameplay at the first summit landing, before
// another movement frame. Completion is only acknowledged by the tutorial button.
@_cdecl("RC_DevelopmentBeginCheckpointTutorial")
public func developmentBeginCheckpointTutorial() -> Int32 {
    let d = UserDefaults.standard
    guard measuredGameFlowEnabled, !d.bool(forKey: "DYNO.Development.checkpointTutorialCompleted") else { return 0 }
    let id = "development-checkpoint-tutorial"
    let now = ProcessInfo.processInfo.systemUptime
    let present = d.bool(forKey: "DYNO.Development.windowPresent." + id)
    if developmentCheckpointTutorialShown && (present || now - developmentCheckpointTutorialOpenAt < 1) { return 1 }
    developmentCheckpointTutorialShown = true
    developmentCheckpointTutorialOpenAt = now
    DispatchQueue.main.async {
        let id = "development-checkpoint-tutorial"
        guard !d.bool(forKey: "DYNO.Development.nativeRecovery"),
              d.integer(forKey: "DYNO.Development.phase") == 3 else { return }
        if !present { developmentOpenWindows.remove(id) }
        guard developmentOpenWindows.insert(id).inserted else { return }
        EnvironmentValues().openWindow(id: id, value: id)
    }
    return 1
}

@_cdecl("RC_DevelopmentCheckpointTutorialCompleted")
public func developmentCheckpointTutorialCompleted() -> Int32 {
    UserDefaults.standard.bool(forKey: "DYNO.Development.checkpointTutorialCompleted") ? 1 : 0
}

@_cdecl("RC_PlayerFootplateVisible")
public func playerFootplateVisible() -> Int32 {
    (UserDefaults.standard.object(forKey: "DYNO.playerFootplateVisible") as? Bool ?? true) ? 1 : 0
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

@_cdecl("RC_DynoInterfaceUsesEnglish")
public func dynoInterfaceUsesEnglish() -> Int32 {
    UserDefaults.standard.string(forKey: "DYNO.InterfaceLanguage") == "en" ? 1 : 0
}
