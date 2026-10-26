//
//  PoseAssessment.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/12/26.
//

import Foundation
import simd

/// Visualization-grade kinematics, shared by dummy and live pose adapters. Not a validated clinical algorithm.
struct PoseAssessment {
    private(set) var reps: [RepMetrics] = []
    private var seatedHeight: Float?
    private var armed = true
    private var stableSince: Double?
    private var lastTime: Double?
    private var lastAngle: Double?
    private var repStart = 0.0
    private var hasTrunkObservation = false
    private var maxTilt = 0.0, maxVelocity = 0.0, peakTiming = 0.0
    var complete: Bool { reps.count == 5 }
    var requiresCalibration = false
    private var postureDetector = STSPostureDetector()
    private(set) var posture: STSPosture = .unknown
    var calibrationStatus: String { postureDetector.calibrationStatus }
    var calibration: STSCalibration? { postureDetector.calibration }
    var calibratedReady: Bool { calibrationStatus == "READY" && posture == .sitting }
    mutating func pause() {
        stableSince=nil; lastTime=nil; lastAngle=nil
        postureDetector.interrupt(); posture = .unknown
    }
    mutating func requestCalibration(_ pose: STSPosture) {
        guard reps.isEmpty else { return }
        postureDetector.requestCalibration(pose); posture = .unknown
    }
    mutating func invalidateCalibration() { postureDetector.reset(); posture = .unknown }
    @discardableResult mutating func observePosture(_ frame: PoseFrame) -> STSPostureResult {
        var points: [JointID: SIMD3<Float>] = [:]
        for id in JointID.allCases { points[id] = frame.point(id) }
        let result = postureDetector.update(tracked: frame.usable, joints: points,
                                            time: frame.captureTimestamp ?? frame.timestamp)
        posture = result.posture
        return result
    }
    static func kneeAngle(_ frame: PoseFrame) -> Double? {
        func angle(_ a: JointID, _ b: JointID, _ c: JointID) -> Double? {
            guard let p = frame.point(a), let q = frame.point(b), let r = frame.point(c),
                  simd_length(p-q) > 0.001, simd_length(r-q) > 0.001 else { return nil }
            return Double(acos(max(-1, min(1, simd_dot(simd_normalize(p-q), simd_normalize(r-q)))))) * 180 / .pi
        }
        guard let left = angle(.leftHip,.leftKnee,.leftAnkle), let right = angle(.rightHip,.rightKnee,.rightAnkle) else { return nil }
        return (left + right) / 2
    }
    mutating func consume(_ frame: PoseFrame) {
        let calibrated = requiresCalibration ? observePosture(frame) : nil
        guard !complete, frame.usable else { return }
        // A valid rise event must survive missing upper-body landmarks. Optional metrics
        // are collected independently; lower-body evidence still comes from both legs.
        if let hip = frame.point(.pelvis), let ls = frame.point(.leftShoulder), let rs = frame.point(.rightShoulder) {
            let torso = (ls + rs) / 2 - hip
            let shoulderAxis = SIMD3<Float>(ls.x-rs.x,0,ls.z-rs.z)
            if simd_length(shoulderAxis) > 0.001 {
                let lateral = abs(simd_dot(torso,simd_normalize(shoulderAxis)))
                maxTilt = max(maxTilt, Double(atan2(lateral,max(0.001,torso.y))) * 180 / .pi)
                hasTrunkObservation = true
            }
        }
        guard let angle = Self.kneeAngle(frame), let hip = frame.point(.pelvis),
              let left = frame.point(.leftAnkle), let right = frame.point(.rightAnkle) else {
            stableSince = nil; lastTime = nil; lastAngle = nil; return
        }
        if let lastTime, frame.timestamp <= lastTime { return }
        let height = hip.y - (left.y + right.y) / 2
        if seatedHeight == nil, angle < 125 { seatedHeight = height }
        if let lastTime, let lastAngle, frame.timestamp - lastTime <= 0.25 {
            let velocity = max(0, (angle - lastAngle) / (frame.timestamp - lastTime))
            if velocity > maxVelocity { maxVelocity = velocity; peakTiming = frame.timestamp - repStart }
        }
        lastTime = frame.timestamp; lastAngle = angle
        if let calibrated {
            if calibrated.event == "rise_confirmed" {
                appendRep(at: frame.timestamp, stabilization: 0)
            }
            return
        }
        guard let seatedHeight else { return }
        if height < seatedHeight + 0.10 && angle < 125 { armed = true; stableSince = nil }
        if armed && height >= seatedHeight + 0.25 && angle >= 160 {
            if stableSince == nil { stableSince = frame.timestamp }
            if frame.timestamp - (stableSince ?? frame.timestamp) >= 0.10 - 0.000001 {
                appendRep(at: frame.timestamp, stabilization: frame.timestamp - (stableSince ?? frame.timestamp))
            }
        } else { stableSince = nil }
    }
    private mutating func appendRep(at time: Double, stabilization: Double) {
        reps.append(RepMetrics(number: reps.count + 1, duration: time - repStart,
            trunkTilt: maxTilt, kneeVelocity: maxVelocity, peakTiming: peakTiming,
            stabilization: stabilization, stabilizationAvailable: !requiresCalibration,
            trunkTiltAvailable: hasTrunkObservation))
        repStart = time; armed = false; stableSince = nil
        maxTilt = 0; maxVelocity = 0; peakTiming = 0; hasTrunkObservation = false
    }
}
