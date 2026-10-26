//
//  PoseCaptureClock.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/13/26.
//

import Foundation

/// Maps capture uptime to assessment seconds and rejects work crossing a clock boundary.
struct PoseCaptureClock {
    private var elapsed = 0.0
    private var anchor = 0.0
    private var running = false
    private(set) var revision = 0

    mutating func set(elapsed: Double, running: Bool, at time: Double) {
        self.elapsed = max(0, elapsed); self.running = running; anchor = time
        revision += 1
    }

    func timestamp(capturedAt time: Double, revision: Int) -> Double? {
        guard revision == self.revision, time.isFinite, time >= anchor else { return nil }
        return elapsed + (running ? time - anchor : 0)
    }
}
