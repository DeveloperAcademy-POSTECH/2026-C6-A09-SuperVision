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
    private var maxTilt = 0.0, maxVelocity = 0.0, peakTiming = 0.0
    var complete: Bool { reps.count == 5 }
    mutating func pause() { stableSince=nil; lastTime=nil; lastAngle=nil }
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
        guard !complete, frame.usable, let angle = Self.kneeAngle(frame), let hip = frame.point(.pelvis),
              let left = frame.point(.leftAnkle), let right = frame.point(.rightAnkle),
              let ls = frame.point(.leftShoulder), let rs = frame.point(.rightShoulder) else {
            stableSince = nil; lastTime = nil; lastAngle = nil; return
        }
        if let lastTime, frame.timestamp <= lastTime { return }
        let height = hip.y - (left.y + right.y) / 2
        if seatedHeight == nil, angle < 125 { seatedHeight = height }
        let torso = (ls + rs) / 2 - hip
        // Measure lateral lean in the patient's shoulder plane, regardless of world-facing yaw.
        let shoulderAxis = SIMD3<Float>(ls.x-rs.x,0,ls.z-rs.z)
        if simd_length(shoulderAxis) > 0.001 {
            let lateral = abs(simd_dot(torso,simd_normalize(shoulderAxis)))
            maxTilt = max(maxTilt, Double(atan2(lateral,max(0.001,torso.y))) * 180 / .pi)
        }
        if let lastTime, let lastAngle, frame.timestamp - lastTime <= 0.25 {
            let velocity = max(0, (angle - lastAngle) / (frame.timestamp - lastTime))
            if velocity > maxVelocity { maxVelocity = velocity; peakTiming = frame.timestamp - repStart }
        }
        lastTime = frame.timestamp; lastAngle = angle
        guard let seatedHeight else { return }
        if height < seatedHeight + 0.10 && angle < 125 { armed = true; stableSince = nil }
        if armed && height >= seatedHeight + 0.25 && angle >= 160 {
            if stableSince == nil { stableSince = frame.timestamp }
            if frame.timestamp - (stableSince ?? frame.timestamp) >= 0.10 - 0.000001 {
                reps.append(RepMetrics(number: reps.count + 1, duration: frame.timestamp - repStart,
                    trunkTilt: maxTilt, kneeVelocity: maxVelocity, peakTiming: peakTiming,
                    stabilization: frame.timestamp - (stableSince ?? frame.timestamp)))
                repStart = frame.timestamp; armed = false; stableSince = nil
                maxTilt = 0; maxVelocity = 0; peakTiming = 0
            }
        } else { stableSince = nil }
    }
}
