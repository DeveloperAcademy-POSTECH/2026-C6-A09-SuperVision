//
//  DevelopmentTitleMailbox.swift
//  SuperVision
//
//  Created by Minjae Kwon on 11/1/26.
//
import Foundation

// Unity-thread consumer. The app writes one UUID value; it never pairs two mutable keys.
final class DevelopmentTitleMailbox {
    private let defaults: UserDefaults
    private var consumed: String?
    private var pending: String?
    private var consumedRecovery: String?
    private var pendingRecovery = false
    private(set) var ownsWindows = false
    // The consumed request is a native recovery cleanup: the player has already
    // left the game, so Unity skips the exit sequence. Cleared by acknowledge().
    var isRecoveryCleanup: Bool { pending != nil && pendingRecovery }

    init(defaults: UserDefaults = .standard) { self.defaults = defaults }

    func consume() -> Bool {
        if let request = defaults.string(forKey: "DYNO.Development.recoveryCleanup"), request != consumedRecovery {
            consumedRecovery = request; pending = request; pendingRecovery = true; ownsWindows = true
            return true
        }
        guard let request = defaults.string(forKey: "DYNO.Development.titleReturnRequest"),
              request != consumed else { return false }
        consumed = request
        pending = request
        pendingRecovery = false
        ownsWindows = true
        return true
    }

    // Both result UUID requests and legacy title commands must stop the same transport.
    func popCommand(stopTracking: () -> Void) -> Int32 {
        let command: Int32
        if consume() {
            command = 2
        } else {
            command = Int32(defaults.integer(forKey: "DYNO.Development.command"))
            defaults.removeObject(forKey: "DYNO.Development.command")
        }
        if command == 2 { stopTracking() }
        return command
    }

    // Must run before consuming the next request, on the frame after cleanup.
    func acknowledge() -> Bool {
        guard let request = pending else { return false }
        defaults.set(request, forKey: "DYNO.Development.titleReturnAcknowledged")
        if pendingRecovery && defaults.string(forKey: "DYNO.Development.recoveryCleanup") == request {
            defaults.removeObject(forKey: "DYNO.Development.recoveryCleanup")
        }
        pendingRecovery = false
        pending = nil
        return true
    }

    func beganGame() { ownsWindows = false }
}

// Shared by the native window bridge and SwiftUI HUD. Phase values are the Unity ABI.
public enum DevelopmentPausePolicy {
    public static let environmentReadyKey = "DYNO.Development.environmentReady"
    public static func canPause(_ phase: Int) -> Bool { [1, 2, 3, 5, 9, 10].contains(phase) }
    public static func isVisible(_ phase: Int, environmentReady: Bool) -> Bool {
        environmentReady && (canPause(phase) || [6, 7, 8].contains(phase))
    }
    public static func canInteract(_ phase: Int) -> Bool { canPause(phase) || [6, 8].contains(phase) }
}
