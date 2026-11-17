//
//  DevelopmentSessionPolicy.swift
//  SuperVision
//
//  Created by Minjae Kwon on 11/5/26.
//
import Foundation

// Native recovery must keep working when Unity's player loop has stopped.
struct DevelopmentSessionPolicy {
    private(set) var watching = false
    private var healthyAt = 0.0
    private var sawGame = false
    private var interrupted = false
    private var spaceMissingSince: Double?
    private var spaceLossReported = false
    static let spaceLossSeconds = 1.0

    static func isGame(_ phase: Int) -> Bool { [1, 2, 3, 5, 6, 7, 8, 9].contains(phase) }
    // A slow Unity frame during entry must not uncover the title. Recovery owns
    // the timeout and explicitly returns phase to zero when a game is abandoned.
    static func titleGameIsPresent(previous: Bool, phase: Int, heartbeatFresh: Bool,
                                   nativeRecovery: Bool) -> Bool {
        guard !nativeRecovery, phase != 0 else { return false }
        return heartbeatFresh ? isGame(phase) : previous
    }
    mutating func begin(now: Double) {
        watching = true; healthyAt = now; sawGame = false; interrupted = false
        spaceMissingSince = nil; spaceLossReported = false
    }
    // Rendering is deliberately stopped while system UI covers an attached space.
    // Keep the run and grant fresh frames a full grace period after it returns.
    mutating func renderingTemporarilyPaused(now: Double) { healthyAt = now }
    mutating func stop() { watching = false }
    mutating func applicationInterrupted() { if watching { interrupted = true } }

    // The game's space can close while the app is inactive (over Home), after the
    // inactivity notification found it still attached. Report a sustained loss once,
    // whatever the app's activity: closing the game's controls is safe over Home.
    // Short gaps while visionOS changes scenes, and our own transitions, don't count.
    mutating func spaceLost(now: Double, spaceAttached: Bool, transitioning: Bool) -> Bool {
        guard watching, !transitioning, !spaceAttached else { spaceMissingSince = nil; return false }
        if spaceMissingSince == nil { spaceMissingSince = now }
        guard !spaceLossReported, now - (spaceMissingSince ?? now) >= Self.spaceLossSeconds else { return false }
        spaceLossReported = true
        return true
    }

    mutating func needsRecovery(now: Double, phase: Int, heartbeatFresh: Bool,
                                appActive: Bool, spaceActive: Bool, transitioning: Bool) -> Bool {
        guard watching, !transitioning else { return false }
        // Don't open windows over Home. Allow fresh frames to arrive on foreground return.
        guard appActive else { interrupted = true; healthyAt = now; return false }
        if interrupted {
            watching = false
            return true
        }
        if spaceActive && heartbeatFresh && Self.isGame(phase) {
            sawGame = true; healthyAt = now; return false
        }
        let grace: Double = [1, 2, 5, 9].contains(phase) ? 8 : 2
        if (sawGame && heartbeatFresh && phase == 0) || now - healthyAt >= grace {
            watching = false
            return true
        }
        return false
    }
}

// Each window has a scene delegate, but Unity has one application lifecycle.
struct DevelopmentSceneActivityPolicy {
    enum Activity: Int { case background, inactive, active }
    enum Event: Equatable { case foreground, active, inactive, background }
    private var foreground = false
    private var active = false

    // A compositor doesn't take keyboard/window focus. Losing the last ordinary
    // window must not suspend Unity while its immersive scene is still foregrounded.
    static func preservingImmersion(_ activity: Activity, immersive: Bool) -> Activity {
        immersive && activity == .inactive ? .active : activity
    }

    mutating func update(_ scenes: [Activity]) -> [Event] {
        let nextForeground = scenes.contains { $0 != .background }
        let nextActive = scenes.contains(.active)
        var events: [Event] = []
        if !foreground && nextForeground { events.append(.foreground) }
        if !active && nextActive { events.append(.active) }
        if active && !nextActive { events.append(.inactive) }
        if foreground && !nextForeground { events.append(.background) }
        foreground = nextForeground; active = nextActive
        return events
    }
}

struct DevelopmentControlsPolicy {
    private var missingAt: Double?
    private var lastRescue = -Double.infinity
    mutating func surfaceToRestore(now: Double, phase: Int, canRestore: Bool, hasControls: Bool) -> String? {
        guard canRestore, [6, 8].contains(phase), !hasControls else {
            missingAt = nil; return nil
        }
        if missingAt == nil { missingAt = now }
        guard now - (missingAt ?? now) > 1, now - lastRescue > 2 else { return nil }
        lastRescue = now
        return "development-game-menu"
    }
}
