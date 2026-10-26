//
//  STSPostureDetector.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/13/26.
//

import Foundation

struct STSCalibration: Codable, Equatable {
    var seatedKneeAngle: Float
    var seatedHipKneeHeight: Float
    var standingKneeAngle: Float
    var standingHipKneeHeight: Float
}

// Experimental STS event detector with participant-specific seated/standing calibration.
// Uses only accepted bilateral 3D hip, knee, ankle data (never HELD/predicted).
// This is not a clinically validated 5xSTS outcome measure.
enum STSPosture: String {
    case unknown = "UNKNOWN"
    case sitting = "SITTING"
    case standing = "STANDING"
    case transitioning = "TRANSITION"
    case unavailable = "UNAVAILABLE"
}

struct STSPostureResult {
    let posture: STSPosture
    let kneeAngleDegrees: Float?
    let hipKneeHeightMeters: Float?
    let riseCount: Int
    let completeCycles: Int
    let event: String
    let reason: String
    let calibrationStatus: String
}

struct STSPostureDetector {
    private struct Sample {
        var angle: Float
        var height: Float
    }
    private var seatedBaseline: Sample?
    private var standingBaseline: Sample?
    private var calibrationRequest: STSPosture?
    private var calibrationSamples: [Sample] = []
    private var confirmed: STSPosture = .unknown
    private var pending: STSPosture = .unknown
    private var pendingCount = 0
    private var lastValidTime: Double?
    private var hadValidSeatedBaseline = false
    private(set) var riseCount = 0
    private(set) var completeCycles = 0
    let stableFrames = 3
    let maxObservationGap: Double = 0.55

    var calibration: STSCalibration? {
        guard calibrationStatus == "READY", let seated = seatedBaseline, let standing = standingBaseline else { return nil }
        return STSCalibration(seatedKneeAngle: seated.angle, seatedHipKneeHeight: seated.height,
                              standingKneeAngle: standing.angle, standingHipKneeHeight: standing.height)
    }

    var calibrationStatus: String {
        if let request = calibrationRequest {
            return "CALIBRATING_\(request.rawValue)_\(calibrationSamples.count)/3"
        }
        if seatedBaseline == nil { return "MARK_SITTING" }
        if standingBaseline == nil { return "MARK_STANDING" }
        guard let seated = seatedBaseline, let standing = standingBaseline else { return "CALIBRATION_REQUIRED" }
        if standing.angle - seated.angle < 12 && standing.height - seated.height < 0.06 {
            return "INVALID_CALIBRATION_RECAPTURE"
        }
        return "READY"
    }

    mutating func reset() { self = STSPostureDetector() }

    /// Keep personal calibration, require a fresh seated state after a pause/gap.
    mutating func interrupt() {
        confirmed = .unknown; pending = .unknown; pendingCount = 0
        hadValidSeatedBaseline = false; lastValidTime = nil
        calibrationSamples.removeAll()
    }

    mutating func requestCalibration(_ pose: STSPosture) {
        guard pose == .sitting || pose == .standing else { return }
        calibrationRequest = pose
        calibrationSamples = []
        confirmed = .unknown
        pending = .unknown
        pendingCount = 0
        hadValidSeatedBaseline = false
    }

    mutating func update(tracked: Bool, joints: [JointID: SIMD3<Float>],
                         time: Double) -> STSPostureResult {
        let chains: [(JointID, JointID, JointID)] = [
            (.leftHip, .leftKnee, .leftAnkle),
            (.rightHip, .rightKnee, .rightAnkle)
        ]
        var angles: [Float] = []
        var heights: [Float] = []
        if tracked {
            for (hipName, kneeName, ankleName) in chains {
                guard let hip = joints[hipName], let knee = joints[kneeName],
                      let ankle = joints[ankleName] else { continue }
                guard let angle = Self.angleDegrees(hip - knee, ankle - knee) else { continue }
                angles.append(angle)
                heights.append(hip.y - knee.y)
            }
        }
        func result(_ posture: STSPosture, _ angle: Float?, _ height: Float?,
                    _ event: String, _ reason: String) -> STSPostureResult {
            STSPostureResult(posture: posture, kneeAngleDegrees: angle,
                             hipKneeHeightMeters: height, riseCount: riseCount,
                             completeCycles: completeCycles, event: event,
                             reason: reason, calibrationStatus: calibrationStatus)
        }
        guard angles.count == 2 else {
            pending = .unknown
            pendingCount = 0
            calibrationSamples.removeAll()
            if let prev = lastValidTime, time - prev > maxObservationGap {
                confirmed = .unknown
                hadValidSeatedBaseline = false
            }
            return result(.unavailable, nil, nil, "", "bilateral_3d_required")
        }
        if let prev = lastValidTime, time - prev > maxObservationGap {
            confirmed = .unknown
            pending = .unknown
            pendingCount = 0
            hadValidSeatedBaseline = false
            calibrationSamples.removeAll()
        }
        lastValidTime = time
        let angle = (angles[0] + angles[1]) * 0.5
        let height = (heights[0] + heights[1]) * 0.5

        // Explicitly calibrate BOTH end postures, collecting 3 reliable frames.
        // Do not silently learn from occluded or unverified points.
        if let request = calibrationRequest {
            calibrationSamples.append(Sample(angle: angle, height: height))
            if calibrationSamples.count >= stableFrames {
                let samples = calibrationSamples
                let mean = Sample(angle: samples.reduce(0) { $0 + $1.angle } / Float(samples.count),
                                  height: samples.reduce(0) { $0 + $1.height } / Float(samples.count))
                if request == .sitting { seatedBaseline = mean }
                else { standingBaseline = mean }
                calibrationRequest = nil
                calibrationSamples.removeAll()
                confirmed = .unknown
                hadValidSeatedBaseline = false
            }
            return result(.unknown, angle, height, "", "calibration_capture")
        }
        guard let seated = seatedBaseline, let standing = standingBaseline,
              calibrationStatus == "READY" else {
            return result(.unknown, angle, height, "", "calibration_required")
        }
        // Relative calibrated movement progress; neither fixed 150° knee angle
        // nor a global world-Y floor assumption works across all patients.
        var progress: Float = 0
        var weight: Float = 0
        if standing.angle - seated.angle >= 12 {
            progress += ((angle - seated.angle) / (standing.angle - seated.angle)) * 0.65
            weight += 0.65
        }
        if standing.height - seated.height >= 0.06 {
            progress += ((height - seated.height) / (standing.height - seated.height)) * 0.35
            weight += 0.35
        }
        guard weight > 0 else { return result(.unknown, angle, height, "", "invalid_calibration") }
        progress /= weight
        let candidate: STSPosture
        if progress >= 0.78 { candidate = .standing }
        else if progress <= 0.22 { candidate = .sitting }
        else { candidate = .transitioning }
        var event = ""
        if candidate == .sitting || candidate == .standing {
            if candidate == pending { pendingCount += 1 }
            else { pending = candidate; pendingCount = 1 }
            if pendingCount >= stableFrames && candidate != confirmed {
                if confirmed == .sitting && candidate == .standing && hadValidSeatedBaseline {
                    riseCount += 1
                    event = "rise_confirmed"
                } else if confirmed == .standing && candidate == .sitting && hadValidSeatedBaseline {
                    completeCycles += 1
                    event = "return_to_seat_confirmed"
                }
                confirmed = candidate
                if candidate == .sitting { hadValidSeatedBaseline = true }
            }
        } else {
            pending = .unknown
            pendingCount = 0
        }
        let state: STSPosture = candidate == .transitioning ? .transitioning :
            (pendingCount >= stableFrames ? confirmed : .transitioning)
        return result(state, angle, height, event,
                      candidate == .transitioning ? "between_calibrated_postures" :
                      (pendingCount >= stableFrames ? "calibrated_stable_3d" : "confirming"))
    }

    private static func angleDegrees(_ a: SIMD3<Float>, _ b: SIMD3<Float>) -> Float? {
        let la = sqrt(a.x*a.x + a.y*a.y + a.z*a.z)
        let lb = sqrt(b.x*b.x + b.y*b.y + b.z*b.z)
        guard la > 0.04, lb > 0.04 else { return nil }
        let dot = a.x*b.x + a.y*b.y + a.z*b.z
        let cosine = max(-Float(1), min(Float(1), dot / (la * lb)))
        return acos(cosine) * 180 / .pi
    }
}
