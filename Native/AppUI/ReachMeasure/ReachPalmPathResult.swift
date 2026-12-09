import Foundation
import Observation
import simd

/// Measurement-local coordinates in metres. Only the renderer applies the frozen world transform.
struct ReachPalmPathResult: Encodable {
    struct Path: Encodable {
        var points: [Position3D] = []
        var strokes: [Int] = []
        var firstMark: Position3D?
        var secondMark: Position3D?
        var hasDimension = false
        var centimeters: Int?
    }
    let key: String
    let worldFromMeasurement: [Float]
    let paths: [Path]
    let isBilateral: Bool

    init?(record: ReachRawRecord, result: ReachWorkspaceResult) {
        guard record.measurementProtocol?.isMeasuredGameProtocol == true, record.measurementProtocol == result.measurementProtocol,
              record.attemptID == result.attemptID, record.sessionID == result.sessionID,
              record.affectedSide == result.affectedSide, record.workflowStatus == "completed", result.workflowStatus == "completed",
              let frame = record.frame, (try? frame.validate()) != nil, result.frame?.id == frame.id, result.frame?.worldEpochID == frame.worldEpochID,
              result.frame?.canonicalWorldFromMeasurement == frame.canonicalWorldFromMeasurement else { return nil }
        key = record.attemptID + "/" + result.generatedAt
        worldFromMeasurement = frame.canonicalWorldFromMeasurement
        let bilateral = record.measurementProtocol == .bilateralContinuousV1
        isBilateral = bilateral
        let entries: [(AffectedHand, ReachRoute)]
        if bilateral {
            entries = AffectedHand.allCases.map { ($0, .continuousSweep) }
        } else {
            guard let hand = result.measuredHand else { return nil }
            entries = ReachRoute.allCases.map { (hand, $0) }
        }
        paths = entries.map { hand, route in
            var path = Path()
            guard let saved = result.arm(hand)?.workspace, saved.frameID == frame.id,
                  let arm = record.arms.first(where: { $0.hand == hand && $0.workflowStatus == "completed" }) else { return path }
            let acceptedIDs = Set(saved.points.map(\.observationID))
            let rows = arm.observations.filter { $0.route == route && $0.frameID == frame.id }
            let startLandmark = arm.report?.movementStartLandmark
            var start: Position3D?, left: Position3D?, right: Position3D?, top: Position3D?
            ReachPalmPath.forEachPoint(in: rows, hand: arm.hand, route: route, events: arm.events,
                accepted: { acceptedIDs.contains($0.id) || $0.isWristReferencedPathPoint }) { row, point, stroke in
                    let sample = Position3D(point)
                    path.points.append(sample)
                    path.strokes.append(stroke)
                    if bilateral {
                        // A wrist fallback can remain visible in the trail, but only a direct
                        // sample of the same landmark as the start can define its height.
                        guard let startLandmark, row.tracking.directGuidanceLandmark == startLandmark else { return }
                    }
                    if start == nil, let fixed = row.boundaryContext?.startPosition, fixed.vector.allFinite { start = fixed }
                    if route == .horizontalSweep {
                        if point.x < (left?.x ?? .infinity) { left = sample }
                        if point.x > (right?.x ?? -.infinity) { right = sample }
                    } else if point.y > (top?.y ?? -.infinity) {
                        top = sample
                    }
                }
            guard !path.points.isEmpty else { return path }
            if route == .horizontalSweep, let left, let right {
                path.firstMark = left; path.secondMark = right
                path.centimeters = Int(((right.x - left.x) * 100).rounded())
            } else if route != .horizontalSweep, let start, let top {
                let peak = top.y >= start.y ? top : start
                path.firstMark = start; path.secondMark = peak
                path.centimeters = Int(((peak.y - start.y) * 100).rounded())
            }
            path.hasDimension = path.centimeters != nil
            return path
        }
    }
}

@MainActor @Observable final class ReachPathReview {
    static let shared = ReachPathReview()
    private(set) var result: ReachPalmPathResult?
    private(set) var inOriginalSpace = false
    // `inOriginalSpace` reflects the current immersive-space lifecycle and can
    // change after a result has already been drawn. Keep the presentation fact
    // separately so the result window does not claim that it showed numbers
    // only while the spatial path is still visible.
    private(set) var wasRenderedInOriginalSpace = false
    var selection = 0

    func prepare(record: ReachRawRecord, result saved: ReachWorkspaceResult, inOriginalSpace: Bool) {
        if result?.key != record.attemptID + "/" + saved.generatedAt {
            result = ReachPalmPathResult(record: record, result: saved)
            selection = result?.paths.firstIndex { $0.centimeters != nil } ?? 0
            wasRenderedInOriginalSpace = false
        }
        self.inOriginalSpace = inOriginalSpace && result != nil
    }

    func markRenderedInOriginalSpace() {
        guard inOriginalSpace, result != nil else { return }
        wasRenderedInOriginalSpace = true
    }

    func leaveSpace() { inOriginalSpace = false }
}
