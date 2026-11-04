// Adapted for the user-approved measurement/results-only scope, 2026-10-29.
import Foundation
import simd
@MainActor final class HandTrackingService {
    struct PalmObservation { var palm: SIMD3<Float>; var time: Double }
    var statusMessage = "test tracking status"
    var trackingState = HandTrackingState()
    var environmentSnapshot = EnvironmentSnapshot.demoClear
    var latest: PalmObservation?; var deviceTransform: simd_float4x4?; var errorMessage: String?
    func start(hand: AffectedHand) async throws {}
    func stop() {}
    func refreshDevice(at time: Double, allowWristReference: Bool = false) {}
}
@main struct SessionChecks {
    @MainActor static func main() {
        var head = matrix_identity_float4x4
        head.columns.3 = [0,1.35,0,1]
        let palm: SIMD3<Float> = [0.12,1.1,-0.45]
        var now = 0.0
        func frame(_ s: ReachSession, _ p: SIMD3<Float>?, environment: EnvironmentSnapshot? = nil, state: HandTrackingState? = nil) {
            now += 0.033; s.tick(now: now, dt: 0.033, palm: p, device: head, environment: environment, trackingState: state)
        }
        func prepared() -> ReachSession {
            let s = ReachSession(); s.prepare(demo: false)
            frame(s,nil); s.confirmSeatReference()
            for _ in 0..<205 { frame(s,palm) }
            precondition(s.phase == .calibrating && s.samples.isEmpty, "Watching instructions never auto-starts measurement")
            s.confirmMovementStart()
            precondition(s.phase == .movementPreview && s.samples.isEmpty)
            return s
        }
        func startAfterPreparation(_ s: ReachSession) {
            if s.phase == .calibrating { for _ in 0..<20 { frame(s,palm) }; s.confirmMovementStart() }
            for _ in 0..<140 { frame(s,palm) }
            precondition(s.phase == .measuring)
        }
        let jitter = prepared()
        let chosenStart = jitter.movementStartWorld
        for i in 0..<20 { frame(jitter,palm+[Float(i)*0.005,0,0]) }
        precondition(jitter.phase == .movementPreview && jitter.preparationNeedsReturn && jitter.movementStartWorld == chosenStart && jitter.samples.isEmpty, "Preparation drift pauses rather than recalibrating or recording")
        frame(jitter,nil); jitter.confirmMovementStart()
        precondition(jitter.movementStartWorld == chosenStart, "Missing hands cannot set a start")
        let newStart = palm+SIMD3<Float>(0.09,0,0)
        frame(jitter,newStart); jitter.confirmMovementStart()
        precondition(jitter.movementStartWorld == newStart && !jitter.preparationNeedsReturn)
        for _ in 0..<100 { frame(jitter,newStart) }
        precondition(jitter.phase == .movementPreview, "Recenter still needs 0.35s reacquisition plus 3 valid preparation seconds")
        for _ in 0..<15 { frame(jitter,newStart) }
        precondition(jitter.phase == .measuring, "Explicit recenter resumes after fresh tracking without a tremor-free pose gate")
        let stableUI = prepared(); startAfterPreparation(stableUI)
        let uiCount = stableUI.samples.count
        for _ in 0..<5 { frame(stableUI,nil) }
        precondition(!stableUI.showHandRecovery && stableUI.samples.count == uiCount && !stableUI.recording, "Brief loss suppresses recording immediately without replacing the task UI")
        frame(stableUI,palm)
        for _ in 0..<23 { frame(stableUI,nil) }
        precondition(stableUI.showHandRecovery)
        for _ in 0..<5 { frame(stableUI,palm) }
        precondition(stableUI.showHandRecovery, "Brief glimpses cannot chatter the recovery display")
        for _ in 0..<6 { frame(stableUI,palm) }
        precondition(!stableUI.showHandRecovery)
        let beforeSeat = ReachSession(); beforeSeat.prepare(demo: false)
        frame(beforeSeat,palm)
        precondition(beforeSeat.phase == .positioning && beforeSeat.palmWorld == palm && beforeSeat.targetWorld == palm && beforeSeat.samples.isEmpty, "A detected hand is immediately visible before head-origin confirmation, without recording")
        frame(beforeSeat,nil)
        precondition(beforeSeat.palmWorld == nil && beforeSeat.samples.isEmpty, "Lost preflight hands are not held as fresh or recorded")
        let seat = ReachSession(); seat.prepare(demo: false)
        seat.confirmSeatReference()
        precondition(seat.phase == .positioning)
        frame(seat,nil); seat.confirmSeatReference()
        precondition(seat.phase == .checking && seat.baseline == seat.baselineHead)
        let preview = prepared()
        preview.toggleUserPause()
        for _ in 0..<300 { frame(preview,palm) }
        precondition(preview.phase == .movementPreview && preview.samples.isEmpty, "Rest freezes preparation and sampling")
        preview.toggleUserPause(); startAfterPreparation(preview)
        let still = prepared(); startAfterPreparation(still)
        for _ in 0..<1000 { frame(still,palm) }
        precondition(still.phase == .measuring && still.routeIndex == 0, "Stillness never infers physical completion")
        precondition(still.baseline == still.baselineHead && still.baseline != palm, "Hand resting position is never the origin")
        precondition(still.samples.allSatisfy { $0.position == $0.headPosition && $0.positionReference == "initialHead" })
        precondition(simd_distance(still.worldPosition(still.localPosition(palm)),palm) < 0.00001, "Head-frame observations reconstruct the same world position")
        let lockedHead = still.baselineHead, fixedWorld = still.worldPosition([0.2,0.1,-0.3]), lockedForward = still.forward
        let originalHead = head
        head.columns.3.x += 0.3
        head.columns.0 = [0,0,-1,0]; head.columns.2 = [1,0,0,0]
        frame(still,palm)
        precondition(still.baseline == lockedHead && still.forward == lockedForward && still.worldPosition([0.2,0.1,-0.3]) == fixedWorld)
        head = originalHead
        let count = still.samples.count
        still.toggleUserPause()
        for _ in 0..<90 { frame(still,palm+[0.3,0.3,0]) }
        still.requestDirectionComplete()
        precondition(still.phase == .measuring && still.routeIndex == 0 && still.samples.count == count && !still.recording)
        still.toggleUserPause(); frame(still,palm)
        precondition(still.recording, "Rest resumes without a return-to-origin or tracking-outlier gate")
        for _ in 0..<60 { frame(still,nil) }
        frame(still,palm)
        precondition(still.phase == .measuring && still.palmWorld != nil)
        let beforeNext = still.samples.count
        still.requestDirectionComplete()
        precondition(still.phase == .calibrating && still.currentRoute == .frontalArc, "One next action transitions directly without acknowledgement")
        for _ in 0..<60 { frame(still,palm) }
        precondition(still.samples.count == beforeNext, "Preparation movements are not recorded")
        still.confirmMovementStart()
        for _ in 0..<115 { frame(still,palm) }
        precondition(still.phase == .measuring, "Next movement starts after fresh reacquisition and valid preparation")
        let otherRest = ReachSession(); otherRest.prepare(demo: false)
        frame(otherRest,nil); otherRest.confirmSeatReference()
        for _ in 0..<250 { frame(otherRest,palm+[0.2,-0.2,0.1]) }
        precondition(otherRest.baseline == still.baseline && otherRest.localPosition(palm) == still.localPosition(palm), "A different initial hand location cannot change coordinates")
        let protocolRun = prepared(); startAfterPreparation(protocolRun)
        for index in 0..<3 {
            precondition(protocolRun.routeIndex == index && protocolRun.phase == .measuring)
            for i in 0...90 {
                let p = protocolRun.currentRoute.roundTripPoint(Float(i)/90, hand: .right)
                frame(protocolRun,palm+SIMD3<Float>(p.x*0.4,p.y*0.45,p.z*0.4))
            }
            protocolRun.requestDirectionComplete()
            if index < 2 { startAfterPreparation(protocolRun) }
        }
        precondition(protocolRun.report?.completed == true && protocolRun.report?.routes.map(\.route) == ReachRoute.allCases)
        precondition(protocolRun.report?.schemaVersion == 16 && protocolRun.report?.guideHistory.count == 3)
        precondition(protocolRun.report?.baselineWorld == protocolRun.report?.baselineHeadWorld)
        let missing = prepared(); startAfterPreparation(missing)
        for _ in 0..<10 { frame(missing,nil) }
        let missingCount = missing.samples.count
        missing.requestDirectionComplete()
        for _ in 0..<200 { frame(missing,nil) }
        precondition(missing.phase == .calibrating && missing.routeIndex == 1 && missing.samples.count == missingCount, "Later introductions advance without repeating hand recognition, but never invent positions")
        for _ in 0..<20 { frame(missing,palm) }; missing.confirmMovementStart()
        for _ in 0..<160 { frame(missing,palm) }
        precondition(missing.phase == .measuring && missing.palmWorld != nil)
        missing.finish(completed: false)
        let automatic = prepared(); startAfterPreparation(automatic)
        for route in 0..<3 {
            precondition(automatic.routeIndex == route && automatic.phase == .measuring)
            for i in 0..<110 { frame(automatic,palm+[Float(i)/110*0.25,0,0]) }
            for i in 0..<110 { frame(automatic,palm+[0.25*(1-Float(i)/110),0,0]) }
            for _ in 0..<32 { frame(automatic,palm) }
            if route < 2 {
                precondition(automatic.phase == .calibrating && automatic.routeIndex == route+1, "Round trips advance without a Next action")
                startAfterPreparation(automatic)
            }
        }
        precondition(automatic.report?.completed == true && automatic.report?.routes.allSatisfy { $0.endReason == .automaticRoundTrip } == true)
        precondition(automatic.report?.trackingFrames?.last?.route == .sagittalArc, "The completion frame is stored before automatic finalization")
        let quality = prepared(); startAfterPreparation(quality)
        let beforeQuality = quality.samples.count
        let missingJoint = HandTrackingState(providerRunning: true, handTracked: true, skeletonAvailable: true, wristTracked: true, middleFingerKnuckleTracked: false)
        let validJoints = HandTrackingState(providerRunning: true, handTracked: true, skeletonAvailable: true, wristTracked: true, middleFingerKnuckleTracked: true)
        for _ in 0..<30 { frame(quality,nil,state: missingJoint) }
        precondition(quality.samples.count == beforeQuality && quality.trackingGaps.count == 1)
        precondition(quality.trackingGaps[0].duration > 0.98 && quality.trackingGaps[0].duration < 1.0)
        precondition(quality.trackingFrames.suffix(30).allSatisfy { !$0.accepted && $0.reason == .knuckleNotTracked && $0.state.middleFingerKnuckleTracked == false })
        frame(quality,palm,state: validJoints)
        precondition(quality.trackingGaps[0].closedBy == "recovered" && quality.samples.last?.trackingState == validJoints)
        quality.toggleUserPause()
        let framesBeforeRest = quality.trackingFrames.count
        for _ in 0..<30 { frame(quality,nil,state: missingJoint) }
        precondition(quality.trackingFrames.count == framesBeforeRest, "Deliberate rest is not sensor loss")
        quality.toggleUserPause()
        frame(quality,nil,state: missingJoint); quality.requestDirectionComplete()
        precondition(quality.trackingGaps.last?.closedBy == "routeEnded")
        let framesBeforePreview = quality.trackingFrames.count
        for _ in 0..<10 { frame(quality,nil,state: missingJoint) }
        precondition(quality.trackingFrames.count == framesBeforePreview, "Preparation is not measured tracking loss")
        startAfterPreparation(quality)
        frame(quality,nil,state: HandTrackingState(providerRunning: true, handTracked: false))
        quality.finish(completed: false)
        precondition(quality.report?.trackingGaps?.count == 3 && quality.report?.trackingGaps?.last?.route == .frontalArc)
        precondition(quality.report?.trackingGaps?.last?.closedBy == "sessionEnded")
        precondition(quality.report?.trackingFrames?.count == quality.trackingFrames.count && quality.report?.trackingGaps?.count == 3, "Per-route loss and joint states remain in the result")
        var tablePose = matrix_identity_float4x4
        tablePose.columns.3 = SIMD4<Float>(palm,1)
        let obstacle = EnvironmentSnapshot(isRunning: true, surfaces: [DetectedSurface(kind: "table", worldFromSurface: tablePose, width: 1, depth: 1)])
        let blocked = ReachSession(); blocked.prepare(demo: false); frame(blocked,nil); blocked.confirmSeatReference()
        for _ in 0..<300 { frame(blocked,palm,environment: obstacle) }
        precondition(blocked.phase == .spaceChecking && !blocked.blockedRoutes.isEmpty && blocked.samples.isEmpty)
        for _ in 0..<100 { frame(blocked,palm) }
        startAfterPreparation(blocked)
        for _ in 0..<4 { frame(blocked,palm,environment: obstacle) }
        precondition(blocked.phase == .measuring && blocked.guideObstructed && blocked.samples.last?.environmentConflict == true)
        let unknown = ReachSession(); unknown.prepare(demo: false); frame(unknown,nil); unknown.confirmSeatReference()
        for _ in 0..<300 { frame(unknown,palm,environment: EnvironmentSnapshot(isRunning: true, surfaces: [])) }
        precondition(unknown.phase == .spaceChecking && unknown.samples.isEmpty)
        print("Passed canonical frozen head coordinates, initial-hand independence, explicit readiness, paused countdown/recenter, single-action transitions, rest/resume, hand readiness/recovery and environment checks")
    }
}
