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

    static func isGame(_ phase: Int) -> Bool { [1, 2, 3, 5, 6, 7, 8, 9].contains(phase) }
    mutating func begin(now: Double) { watching = true; healthyAt = now; sawGame = false; interrupted = false }
    mutating func stop() { watching = false }
    mutating func applicationInterrupted() { if watching { interrupted = true } }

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
        guard canRestore, DevelopmentSessionPolicy.isGame(phase), !hasControls else {
            missingAt = nil; return nil
        }
        if missingAt == nil { missingAt = now }
        guard now - (missingAt ?? now) > 1, now - lastRescue > 2 else { return nil }
        lastRescue = now
        return [6, 8].contains(phase) ? "development-game-menu" : "development-pause"
    }
}
