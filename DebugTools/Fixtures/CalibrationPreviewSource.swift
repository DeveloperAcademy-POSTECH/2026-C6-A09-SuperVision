//
//  CalibrationPreviewSource.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/13/26.
//

import Foundation
import simd

#if DEBUG
/// Explicit UI-test input only. Never selected by production or the normal demo toggle.
@MainActor final class CalibrationPreviewSource: PoseTrackingSource {
    var onSignal: ((AnalysisSignal) -> Void)?
    var onPoseFrame: ((PoseFrame) -> Void)?
    var unavailableReason: String? { nil }
    let requiresPostureCalibration = true
    private var task: Task<Void, Never>?
    private var clock = PoseCaptureClock()
    private var standingUntil = 0.0
    private var running = false
    func start(patient: Patient) {
        stop()
        clock.set(elapsed: 0, running: false, at: ProcessInfo.processInfo.systemUptime)
        onSignal?(.recognized)
        task = Task { [weak self] in
            while !Task.isCancelled {
                guard let self else { return }
                let now = ProcessInfo.processInfo.systemUptime
                let elapsed = clock.timestamp(capturedAt: now, revision: clock.revision) ?? 0
                let progress = running ? (elapsed / 2).truncatingRemainder(dividingBy: 1) : (now < standingUntil ? 0.6 : 0)
                var world = matrix_identity_float4x4; world.columns.3 = [0,0,-2,1]
                var frame = DummyPoseKinematics.sample(progress: progress, posture: DummyPosture())
                    .frame(timestamp: elapsed, subjectID: patient.id, world: world, lost: false)
                if ProcessInfo.processInfo.environment["SV_PARTIAL_POSE_TEST"] == "1" {
                    frame.joints.removeAll { [.head,.leftShoulder,.neck].contains($0.id) }
                }
                frame.captureTimestamp = now
                onPoseFrame?(frame)
                try? await Task.sleep(for: .milliseconds(50))
            }
        }
    }
    func setAssessmentClock(elapsed: Double, running: Bool) {
        self.running = running
        clock.set(elapsed: elapsed, running: running, at: ProcessInfo.processInfo.systemUptime)
    }
    func handle(_ command: AnalysisCommand) {
        if case .capturePostureCalibration(let standing) = command {
            standingUntil = standing ? ProcessInfo.processInfo.systemUptime + 1 : 0
        }
    }
    func stop() { task?.cancel(); task = nil; running = false; standingUntil = 0 }
}
#endif
