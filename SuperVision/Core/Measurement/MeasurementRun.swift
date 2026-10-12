//
//  MeasurementRun.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/12/26.
//

import Foundation
import Observation

/// One assessment's mutable data. Independent of windows, timers, repositories and pose sources.
@MainActor @Observable final class MeasurementRun {
    var repetitions = 0
    var elapsed: Double = 0
    var feedback: MeasurementFeedback = .normal
    var metrics: [RepMetrics] = []
    @ObservationIgnored private var assessment = PoseAssessment()
    @ObservationIgnored private(set) var frames: [PoseFrame] = []
    var assessedMetrics: [RepMetrics] { assessment.reps }
    var recording: PoseRecording? { frames.isEmpty ? nil : PoseRecording(frames: frames) }

    enum FrameOutcome { case ignored, trackingLost, accepted, completed }

    /// Sources share this path; callers decide how completion affects navigation and the clock.
    func consume(_ frame: PoseFrame) -> FrameOutcome {
        guard frame.usable else { assessment.pause(); return .trackingLost }
        if let last = frames.last, frame.timestamp <= last.timestamp { return .ignored }
        frames.append(frame)
        assessment.consume(frame)
        repetitions = assessment.reps.count
        guard assessment.complete else { return .accepted }
        elapsed = frame.timestamp; metrics = assessment.reps
        return .completed
    }

    func seed(with pose: PoseFrame?) {
        guard frames.isEmpty, var initial = pose, initial.usable else { return }
        initial.timestamp = elapsed
        _ = consume(initial)
    }

    func pause() { assessment.pause() }

    func reset() {
        repetitions = 0; elapsed = 0; feedback = .normal; metrics = []
        assessment = PoseAssessment(); frames = []
    }
}
