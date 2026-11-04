import Foundation
import simd

extension ROMCalibrationResult {
    /// Use the committed workspace's accepted IDs, preserving gaps in its source observations.
    /// Saved positions are already head-local. Convert −Z forward to the ROM model's +Z forward.
    static func from(record: ReachRawRecord, result: ReachWorkspaceResult) -> Self? {
        guard record.attemptID == result.attemptID, record.sessionID == result.sessionID,
              record.schemaVersion == result.schemaVersion, record.measurementProtocol == result.measurementProtocol,
              record.affectedSide == result.affectedSide,
              record.measurementProtocol != .unaffectedForwardKinematicsV1,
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
                requirements.maximumSampleGap = 0.15
                var capture = ROMPlaneCapture(side: side, plane: plane, referenceFrame: localFrame, requirements: requirements)
                var previous: ReachRawObservation?
                for observation in observations where observation.route == route {
                    guard observation.hand == arm.hand, observation.frameID == frameID,
                          observation.inclusion == "observed", accepted.contains(observation.id),
                          observation.tracking.positionEstimated != true, let point = observation.position else {
                        capture.markTrackingGap()
                        previous = nil
                        continue
                    }
                    if previous?.segmentID != observation.segmentID || previous.map({ observation.sequence - $0.sequence != 1 }) == true {
                        capture.markTrackingGap()
                    }
                    if capture.append(localPalmCenter: [point.x, point.y, -point.z], timestamp: observation.time) {
                        previous = observation
                    } else {
                        capture.markTrackingGap()
                        previous = nil
                    }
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
