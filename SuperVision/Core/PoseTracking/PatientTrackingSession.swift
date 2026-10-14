//
//  PatientTrackingSession.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/12/26.
//

import Foundation
import Observation
import simd

/// Source-independent accepted pose and recognition/view-direction state.
/// The app coordinator decides when tracking is active; renderers only read this state.
@MainActor @Observable final class PatientTrackingSession {
    private(set) var latestPose: PoseFrame?
    private(set) var recognitionDwell = 0.0
    private(set) var targetInGuide = false
    private(set) var attention: PatientGuideAttention = .aligned
    @ObservationIgnored private var lastReceived: Date?
    @ObservationIgnored private var guideMonitor = PatientGuideAttentionMonitor()

    func isReady(at date: Date) -> Bool {
        latestPose?.usable == true && isRenderable(at: date)
    }

    func isRenderable(at date: Date) -> Bool {
        latestPose?.renderable == true && lastReceived.map { (0..<0.5).contains(date.timeIntervalSince($0)) } == true
    }

    @discardableResult func accept(_ frame: PoseFrame, subjectID: UUID?, at date: Date) -> Bool {
        guard frame.subjectID == subjectID, frame.timestamp.isFinite, frame.timestamp >= 0 else { return false }
        if let latestPose, frame.timestamp < latestPose.timestamp { return false }
        latestPose = frame; lastReceived = date
        return true
    }

    /// Returns true after the existing continuous 0.8-second recognition dwell.
    func updateViewpoint(_ camera: simd_float4x4, delta: Double, mode: PatientGuideMode, at date: Date) -> Bool {
        let ready = isReady(at: date)
        targetInGuide = ready && HeadRecognitionGuide.contains(latestPose, camera: camera)
        if mode == .locked {
            guideMonitor.update(frame: isRenderable(at: date) ? latestPose : nil, camera: camera, delta: delta)
            attention = guideMonitor.value
        } else {
            guideMonitor = PatientGuideAttentionMonitor(); attention = .aligned
        }
        guard mode == .searching else { return false }
        recognitionDwell = targetInGuide ? min(0.8, recognitionDwell + max(0, min(0.1, delta))) : 0
        return recognitionDwell >= 0.8
    }

    func viewpointLost() { reset(); attention = .lost }

    func reset() {
        latestPose = nil; lastReceived = nil; recognitionDwell = 0; targetInGuide = false
        guideMonitor = PatientGuideAttentionMonitor(); attention = .aligned
    }
}
