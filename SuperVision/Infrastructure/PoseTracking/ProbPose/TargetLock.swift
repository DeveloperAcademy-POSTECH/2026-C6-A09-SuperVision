//
//  TargetLock.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/13/26.
//

import Foundation

// Portable 2D association logic. No face recognition or persistent biometric ID is used.
// Keys are BodyJoint raw strings; coordinates are in the 512x512 left image.
struct PoseCandidateFeature {
    let points: [String: CGPoint]
    let confidence: Float
    // Relative-depth association cue. Never use this alone as a person identifier.
    let depthMeters: Float?

    init(points: [String: CGPoint], confidence: Float, depthMeters: Float? = nil) {
        self.points = points
        self.confidence = confidence
        self.depthMeters = depthMeters
    }

    func withDepth(_ depth: Float?) -> PoseCandidateFeature {
        PoseCandidateFeature(points: points, confidence: confidence, depthMeters: depth)
    }

    static func isTorso(_ key: String) -> Bool {
        let k = key.lowercased()
        return k.contains("shoulder") || k.contains("upleg") || k.contains("hip") ||
               k.contains("root") || k.contains("neck")
    }

    var torsoKeys: [String] { points.keys.filter(Self.isTorso) }

    var center: CGPoint {
        let torso = torsoKeys.compactMap { points[$0] }
        let values = torso.isEmpty ? Array(points.values) : torso
        guard !values.isEmpty else { return CGPoint(x: 256, y: 256) }
        let count = CGFloat(values.count)
        return CGPoint(x: values.reduce(CGFloat.zero) { $0 + $1.x } / count,
                       y: values.reduce(CGFloat.zero) { $0 + $1.y } / count)
    }

    // A size proxy derived from currently observed torso points, in 512px units.
    // Not an estimate of physical height and not usable for clinical scaling.
    var torsoSpan: CGFloat {
        let locations = torsoKeys.compactMap { points[$0] }
        guard locations.count >= 2 else { return 0 }
        var largest: CGFloat = 0
        for i in 0..<locations.count {
            for j in (i + 1)..<locations.count {
                largest = max(largest, hypot(locations[i].x - locations[j].x,
                                              locations[i].y - locations[j].y))
            }
        }
        return largest
    }

    var usableForAcquisition: Bool { points.count >= 5 && torsoKeys.count >= 2 }
    var usableForTracking: Bool { points.count >= 3 && torsoKeys.count >= 1 }
}

enum TargetTrackingState: String {
    case searching = "SEARCHING"
    case acquiring = "ACQUIRING"
    case locked = "LOCKED"
    case partial = "PARTIAL"
    case lost = "TARGET LOST"

    var isMeasuring: Bool { self == .locked || self == .partial }
}

struct TargetSelection {
    let index: Int?
    let state: TargetTrackingState
    let candidateCount: Int
    let reason: String
    // Dimensionless association cost; lower is better. NOT a probability/confidence.
    let matchCost: Double?
}

// v7: near-field association by SHARED torso landmarks, body-relative structure,
// and an OPTIONAL robust torso-depth cue. No biometrics or guaranteed identity.
// A partial pose may continue an existing lock; it can NEVER acquire a new ID.
// ProbPose is SINGLE-ROI; this tracker cannot distinguish overlapping people.
// It checks temporal consistency to reject some mismatches and occlusions.
struct TargetLockTracker {
    private struct Match {
        let index: Int
        let cost: CGFloat
        let sharedTorso: Int
        let partial: Bool
    }

    private var reference: PoseCandidateFeature?
    private var partialReference: PoseCandidateFeature?
    private var pending: PoseCandidateFeature?
    private var pendingCount = 0
    private var lostCount = 0
    private var partialCount = 0
    private(set) var state: TargetTrackingState = .searching

    mutating func reset() {
        reference = nil
        partialReference = nil
        pending = nil
        pendingCount = 0
        lostCount = 0
        partialCount = 0
        state = .searching
    }

    private func average(_ values: [CGPoint]) -> CGPoint {
        guard !values.isEmpty else { return .zero }
        let count = CGFloat(values.count)
        return CGPoint(x: values.reduce(0) { $0 + $1.x } / count,
                       y: values.reduce(0) { $0 + $1.y } / count)
    }

    private func matchingCost(_ old: PoseCandidateFeature, _ new: PoseCandidateFeature,
                              recovering: Bool) -> (cost: CGFloat, sharedTorso: Int)? {
        guard new.usableForTracking else { return nil }
        let shared = old.points.keys.filter { new.points[$0] != nil }
        let torso = shared.filter(PoseCandidateFeature.isTorso)
        // Need overlapping actual anatomical landmarks; appearance alone is insufficient.
        guard shared.count >= 3, !torso.isEmpty else { return nil }

        let oldCenter = average(torso.compactMap { old.points[$0] })
        let newCenter = average(torso.compactMap { new.points[$0] })
        let centerPx = hypot(oldCenter.x - newCenter.x, oldCenter.y - newCenter.y)
        let scale = max(110, old.torsoSpan, new.torsoSpan)
        // Near-camera poses occupy more pixels, so fixed 512px normalized gates
        // are too strict. Still exclude a clearly separated background person.
        let maxCenterPx = min(180, max(82, scale * (recovering ? 0.83 : 0.72)))
        guard centerPx <= maxCenterPx else { return nil }

        // Compare displacement-independent pose structure using common landmarks.
        // When the body is partially clipped, missing joints do not shift the center.
        let oldScale = max(100, old.torsoSpan)
        let newScale = max(100, new.torsoSpan)
        var weightedShape: CGFloat = 0
        var weights: CGFloat = 0
        for key in shared {
            guard let a = old.points[key], let b = new.points[key] else { continue }
            let aX = (a.x - oldCenter.x) / oldScale
            let aY = (a.y - oldCenter.y) / oldScale
            let bX = (b.x - newCenter.x) / newScale
            let bY = (b.y - newCenter.y) / newScale
            let w: CGFloat = PoseCandidateFeature.isTorso(key) ? 3 : 0.35
            weightedShape += hypot(aX - bX, aY - bY) * w
            weights += w
        }
        guard weights > 0 else { return nil }
        let shape = weightedShape / weights
        let isPartial = new.points.count < 5 || new.torsoKeys.count < 2 || torso.count < 2
        guard shape <= (isPartial ? 0.50 : 0.74) else { return nil }

        // Compare size only with >=2 shared torso landmarks; unlike full boxes,
        // this is not distorted merely because a knee/ankle fell out of frame.
        var sizePenalty: CGFloat = 0
        if torso.count >= 2 {
            let oldShared = PoseCandidateFeature(points: old.points.filter { torso.contains($0.key) },
                                                 confidence: old.confidence)
            let newShared = PoseCandidateFeature(points: new.points.filter { torso.contains($0.key) },
                                                 confidence: new.confidence)
            let a = oldShared.torsoSpan
            let b = newShared.torsoSpan
            if a >= 18 && b >= 18 {
                sizePenalty = abs(log(b / a))
                guard sizePenalty < (recovering ? 0.92 : 0.74) else { return nil }
            }
        }

        var depthPenalty: CGFloat = 0
        if let a = old.depthMeters, let b = new.depthMeters,
           a.isFinite, b.isFinite, a > 0, b > 0 {
            let diff = CGFloat(abs(a - b))
            // Depth is an association cue, not a validated metric measurement.
            // A large depth mismatch is especially risky when another person overlaps.
            let maxGap: CGFloat = recovering ? 0.95 : 0.70
            guard diff <= maxGap else { return nil }
            depthPenalty = min(2, diff / 0.5)
        }
        let cost = (centerPx / 165) * 0.55 + shape * 0.29 +
                   sizePenalty * 0.10 + depthPenalty * 0.06
        guard cost <= (isPartial ? 0.59 : (recovering ? 0.95 : 0.84)) else { return nil }
        return (cost, torso.count)
    }

    private func initialIndex(_ people: [PoseCandidateFeature]) -> Int? {
        let indices = people.indices.filter { people[$0].usableForAcquisition }
        return indices.min { ia, ib in
            func cost(_ p: PoseCandidateFeature) -> CGFloat {
                hypot(p.center.x - 256, p.center.y - 256) / 512
                  - CGFloat(min(p.points.count, 18)) * 0.01
                  - CGFloat(p.confidence) * 0.04
            }
            return cost(people[ia]) < cost(people[ib])
        }
    }

    mutating func select(from people: [PoseCandidateFeature]) -> TargetSelection {
        func output(_ index: Int?, _ message: String, _ cost: CGFloat? = nil) -> TargetSelection {
            TargetSelection(index: index, state: state, candidateCount: people.count,
                            reason: message, matchCost: cost.map { Double($0) })
        }

        if reference == nil {
            guard let idx = initialIndex(people) else {
                state = .searching
                pending = nil
                pendingCount = 0
                return output(nil, "No full torso pose to initialize lock")
            }
            let person = people[idx]
            if let pending, let match = matchingCost(pending, person, recovering: false),
               match.cost <= 0.42 {
                pendingCount += 1
            } else {
                pendingCount = 1
            }
            pending = person
            state = .acquiring
            guard pendingCount >= 3 else { return output(nil, "Confirming target \(pendingCount)/3") }
            reference = person
            partialReference = nil
            pending = nil
            pendingCount = 0
            state = .locked
            return output(idx, "Initial target locked")
        }

        guard let strongReference = reference else {
            state = .lost
            return output(nil, "Missing target reference")
        }
        // If a person was already missing for a long time, do not silently lock
        // onto whoever remains in view; explicit clinician re-selection is safer.
        if lostCount > 30 {
            state = .lost
            return output(nil, "Lost >30 processed frames; use Re-select target")
        }
        let recovering = state == .lost
        var matches: [Match] = []
        for i in people.indices {
            let candidate = people[i]
            guard candidate.usableForTracking else { continue }
            let ref = partialReference ?? strongReference
            let recentMatch = matchingCost(ref, candidate, recovering: recovering)
            // A partial chain must ALSO remain associated with the most recently
            // fully observed patient. Do not drift freely to a passing person.
            let baseMatch = matchingCost(strongReference, candidate, recovering: true)
            guard let base = baseMatch else { continue }
            let candidateMatch = recentMatch ?? base
            let cost = candidateMatch.cost * 0.65 + base.cost * 0.35
            let partial = candidate.points.count < 5 || candidate.torsoKeys.count < 2 ||
                          candidateMatch.sharedTorso < 2
            if partial && (cost > 0.54 || partialCount >= 30) { continue }
            matches.append(Match(index: i, cost: cost,
                                 sharedTorso: candidateMatch.sharedTorso, partial: partial))
        }
        matches.sort { $0.cost < $1.cost }
        if matches.count > 1 && matches[1].cost - matches[0].cost < 0.075 {
            state = .lost
            lostCount += 1
            pending = nil
            pendingCount = 0
            return output(nil, "Ambiguous overlapping people; identity not confirmed")
        }
        guard let best = matches.first else {
            state = .lost
            lostCount += 1
            pending = nil
            pendingCount = 0
            if people.isEmpty {
                return output(nil, "ProbPose ROI produced no usable pose")
            }
            let matchable = people.filter { $0.usableForTracking }.count
            if matchable == 0 {
                return output(nil, "ProbPose pose too partial: need >=3 joints including torso")
            }
            return output(nil, "Identity mismatch: \(matchable) trackable candidates; check clipping / position / scale / depth")
        }

        let selected = people[best.index]
        if recovering {
            if let pending, let match = matchingCost(pending, selected, recovering: true),
               match.cost < 0.42 {
                pendingCount += 1
            } else {
                pendingCount = 1
            }
            pending = selected
            let required = best.partial ? 3 : 2
            guard pendingCount >= required else {
                lostCount += 1
                return output(nil, "Reacquiring \(pendingCount)/\(required)", best.cost)
            }
        }

        state = best.partial ? .partial : .locked
        if best.partial {
            partialCount += 1
            partialReference = selected
        } else {
            reference = selected
            partialReference = nil
            partialCount = 0
        }
        pending = nil
        pendingCount = 0
        lostCount = 0
        return output(best.index,
                      best.partial ? "Partial body match (\(best.sharedTorso) shared torso)" :
                                     "Near-field body match (\(best.sharedTorso) shared torso)",
                      best.cost)
    }
}

enum AnkleVisibility: String {
    case visible = "VISIBLE"
    case edge = "EDGE: adjust downward"
    case missing = "MISSING"
    case noTarget = "NO TARGET"

    static func assess(point: CGPoint?, confidence: Float, frameSize: CGFloat = 512) -> AnkleVisibility {
        guard let point, confidence >= 0.3,
              (0..<frameSize).contains(point.x), (0..<frameSize).contains(point.y) else {
            return .missing
        }
        let margin = frameSize * 0.08
        if point.y >= frameSize - margin || point.y < margin ||
           point.x >= frameSize - margin || point.x < margin {
            return .edge
        }
        return .visible
    }
}

// Reject a clearly impossible 3D jump, but do NOT smooth or invent coordinates.
// A 3m/s gate is deliberately permissive for STS; this is not a clinical threshold.
struct WorldJointJumpGuard {
    private var last: [String: (SIMD3<Float>, Double)] = [:]
    mutating func reset() { last.removeAll() }

    mutating func accept(name: String, point: SIMD3<Float>, time: Double) -> Bool {
        if let previous = last[name] {
            let dt = time - previous.1
            if dt > 0 && dt < 0.6 {
                let change = point - previous.0
                let distance = sqrt(change.x * change.x + change.y * change.y + change.z * change.z)
                let limit = max(Float(0.16), Float(dt) * 3.0)
                guard distance <= limit else { return false }
            }
        }
        last[name] = (point, time)
        return true
    }
}
