//
//  PoseReplaySession.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/13/26.
//

import Foundation
import Observation

/// One transport shared by the embedded and spatial players. Renderers never own a clock.
@MainActor @Observable final class PoseReplaySession {
    var lifeSizeOpen = false {
        didSet { if lifeSizeOpen && !oldValue { placementRevision += 1; placementStatus = "바닥 확인 중" } }
    }
    private(set) var placementRevision = 0
    var placementStatus = "바닥 확인 중"
    private(set) var takeBounds = ReplayBounds(low:[-0.4,0,-0.4],high:[0.4,1.8,0.4])
    private(set) var sessionID: UUID?
    private(set) var framing: (center: SIMD3<Float>, radius: Float) = ([0,0.85,0],1)
    private(set) var recording: PoseRecording?
    private(set) var reps: [RepMetrics] = []
    private(set) var playing = false
    private(set) var position = 0.0
    private(set) var wholeSession = true
    private(set) var selectedRep = 1
    @ObservationIgnored private var task: Task<Void, Never>?
    @ObservationIgnored private let automaticallyTicks: Bool

    init(automaticallyTicks: Bool = true) { self.automaticallyTicks = automaticallyTicks }
    var available: Bool { recording?.frames.isEmpty == false }
    var duration: Double { recording?.duration ?? 0 }
    var range: ClosedRange<Double> {
        guard !wholeSession, let index = reps.firstIndex(where: { $0.number == selectedRep }) else {
            return 0...max(0.01, duration)
        }
        let start = min(duration, reps.prefix(index).reduce(0) { $0 + $1.duration })
        return start...max(start + 0.01, min(duration, start + reps[index].duration))
    }

    func configure(session: MeasurementSession) {
        guard sessionID != session.id else { return }
        clear()
        sessionID = session.id; recording = session.poseRecording; reps = session.reps
        framing = recording?.replayFraming() ?? ([0,0.85,0],1)
        if let recording, let bounds = ReplayBounds(points:recording.frames.filter(\.usable).flatMap { frame in
            let normalized = recording.normalized(frame)
            return normalized.validJointIDs.compactMap { normalized.point($0) }
        },margin:0.022) {
            takeBounds = bounds
        }
        selectedRep = session.reps.last?.number ?? 1
    }
    func clear() {
        closeLifeSize(); sessionID = nil; recording = nil; reps = []; position = 0; wholeSession = true; selectedRep = 1
    }
    func closeLifeSize() { lifeSizeOpen = false; pause() }
    func pause() { playing = false; task?.cancel(); task = nil }
    func restart() { pause(); position = range.lowerBound }
    func showWholeSession() { pause(); wholeSession = true; position = 0 }
    func selectRep(_ number: Int) {
        guard reps.contains(where: { $0.number == number }) else { return }
        pause(); selectedRep = number; wholeSession = false; position = range.lowerBound
    }
    func seek(_ time: Double) {
        guard time.isFinite else { return }
        pause(); position = min(range.upperBound, max(range.lowerBound, time))
    }
    func toggle() {
        guard available else { return }
        if playing { pause(); return }
        if position >= range.upperBound { position = range.lowerBound }
        playing = true
        guard automaticallyTicks else { return }
        task = Task { [weak self] in
            var last = Date()
            while !Task.isCancelled {
                try? await Task.sleep(for: .milliseconds(33))
                guard !Task.isCancelled else { return }
                let now = Date(), delta = now.timeIntervalSince(last); last = now
                self?.advance(by: delta)
                if self?.playing != true { return }
            }
        }
    }
    func advance(by delta: Double) {
        guard playing, delta.isFinite, delta >= 0 else { return }
        position = min(range.upperBound, position + delta)
        if position >= range.upperBound { pause() }
    }
}
