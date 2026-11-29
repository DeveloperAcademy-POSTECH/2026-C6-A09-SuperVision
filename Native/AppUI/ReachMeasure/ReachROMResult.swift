import Foundation
import simd

extension ROMCalibrationResult {
    /// Use committed optical workspace points plus tagged calibrated wrist estimates for the affected ROM path.
    /// Saved positions are already head-local. Convert −Z forward to the ROM model's +Z forward.
    static func from(record: ReachRawRecord, result: ReachWorkspaceResult) -> Self? {
        guard record.attemptID == result.attemptID, record.sessionID == result.sessionID,
              record.schemaVersion == result.schemaVersion, record.measurementProtocol == result.measurementProtocol,
              record.affectedSide == result.affectedSide,
              record.measurementProtocol != .unaffectedForwardKinematicsV1,
              record.measurementProtocol != .bilateralContinuousV1,
              let frameID = record.frame?.id, result.frame?.id == frameID else { return nil }
        let localFrame = ROMReferenceFrame(headPosition: .zero, headForward: [0, 0, -1])
        var captures: [ROMPlaneCapture] = []
        for arm in record.arms where record.requiredHands.contains(arm.hand) {
            guard let workspace = result.arm(arm.hand)?.workspace,
                  workspace.frameID == frameID else { continue }
            let accepted = Set(workspace.points.map(\.observationID))
            let side: ROMHandSide = arm.hand == .left ? .left : .right
            let observations = arm.observations.sorted { $0.sequence < $1.sequence }
            let routes: [(ReachRoute, ROMPlane)] = [(.horizontalSweep, .horizontal), (.frontalArc, .coronal), (.sagittalArc, .sagittal)]
            for (route, plane) in routes {
                var requirements = ROMCaptureRequirements()
                requirements.maximumSampleGap = ReachPalmPath.maximumRecoveryInterval
                var capture = ROMPlaneCapture(side: side, plane: plane, referenceFrame: localFrame, requirements: requirements)
                var previousStroke: Int?
                ReachPalmPath.forEachPoint(in: observations, hand: arm.hand, route: route, events: arm.events,
                                           accepted: { row in
                    row.frameID == frameID && (accepted.contains(row.id) ||
                        (record.measurementProtocol == .affectedThreePlaneV1 && row.isWristReferencedPathPoint))
                }) { row, point, stroke in
                    if previousStroke != stroke { capture.markTrackingGap() }
                    let appended = capture.append(localPalmCenter: [point.x, point.y, -point.z], timestamp: row.time)
                    previousStroke = appended ? stroke : nil
                }
                if !capture.samples.isEmpty { captures.append(capture) }
            }
        }
        guard !captures.isEmpty else { return nil }
        // This protocol has no separate seated base-palm observation.
        // The existing ROM reconstruction uses the lowest observed F/S height in that case.
        return Self(referenceFrame: localFrame, basePalmCentersLocal: [:], captures: captures)
    }
}
