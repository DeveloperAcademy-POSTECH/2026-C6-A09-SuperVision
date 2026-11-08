import Foundation
import simd

@main struct ReachSingleJointFlowChecks {
    @MainActor static func main() async throws {
        var count = 0
        func check(_ good: Bool, _ name: String) { precondition(good,name); count += 1; print("PASS",name) }
        var head = matrix_identity_float4x4; head.columns.3 = [0,1.35,0,1]
        let root = URL(fileURLWithPath:CommandLine.arguments[1],isDirectory:true)
        for side in ReachAffectedSide.allCases {
            for source in ["wrist","middleFingerKnuckle"] {
                let actual = HandTrackingState(providerRunning:true,handTracked:true,skeletonAvailable:true,
                    wristTracked:source == "wrist",middleFingerKnuckleTracked:source == "middleFingerKnuckle",
                    positionSource:source,positionEstimated:false)
                let estimated = HandTrackingState(providerRunning:true,handTracked:true,skeletonAvailable:true,
                    wristTracked:source != "wrist",middleFingerKnuckleTracked:source != "middleFingerKnuckle",
                    positionSource:source,positionEstimated:true)
                let s = ReachSession()
                s.usesBallGuidance = true; s.usesHandPlacementPreparation = true
                s.usesBodyReferencedGuidance = true; s.startHoldBeforeFixingSeconds = 0.6
                s.usesSpatialCheckFeedback = false
                let store = ReachWorkspaceStore(root:root.appendingPathComponent(side.rawValue+"-"+source))
                let flow = ReachMeasurementCoordinator(session:s,store:store); flow.affectedSide = side; flow.begin(demo:false)
                s.spaceIsOpen = true; s.confirmRecognitionReference(head)
                var time = 100.0
                let palm = SIMD3<Float>(s.hand.sign*0.12,1.1,-0.45)
                func tick(_ point: SIMD3<Float>?, _ state: HandTrackingState? = nil) {
                    time += 1.0/30
                    s.tick(now:time,dt:1.0/30,palm:point,device:head,environment:.demoClear,trackingState:state ?? actual)
                }
                check(s.canRequestSpatialGuidance,"single-joint source retains explicit initial Start \(side) \(source)")
                // Estimated coordinates are presentation data, never start-position evidence.
                for _ in 0..<180 {tick(palm,estimated)}
                check(s.movementStartWorld == nil && s.samples.isEmpty,"estimate cannot capture an actual start \(source)")
                s.requestSpatialGuidance()
                for route in ReachRoute.allCases {
                    for _ in 0..<600 {if s.phase == .measuring {break};tick(palm)}
                    check(s.phase == .measuring && s.currentRoute == route,"actual single joint starts \(side) \(source) \(route)")
                    check(s.movementStartWorld != nil,"actual single joint establishes stable start")
                    let rawBefore = s.rawObservations.count, measuredBefore = s.samples.count
                    let start = s.movementStartWorld!, origin = route.roundTripPoint(0,hand:s.hand)
                    for i in 0..<240 {
                        let t = Float(min(Double(i)/180,1))
                        tick(start+(route.roundTripPoint(t,hand:s.hand)-origin)*0.25,estimated)
                    }
                    let estimates = Array(s.rawObservations.dropFirst(rawBefore))
                    check(s.phase == .measuring && s.currentRoute == route,"estimated whole path cannot complete \(route)")
                    check(s.samples.count == measuredBefore,"estimated positions excluded from report samples")
                    check(estimates.count == 240 && estimates.allSatisfy { $0.inclusion == "excluded" && $0.tracking.positionEstimated == true && $0.jointMethod == source },"estimated raw provenance remains explicit and excluded")
                    check(s.palmWorld != nil,"estimated position can still drive display")
                    for i in 0..<270 {
                        if s.phase != .measuring {break}
                        let t = Float(min(Double(i)/180,1))
                        tick(start+(route.roundTripPoint(t,hand:s.hand)-origin)*0.25)
                    }
                    check(s.routeObservations.last?.route == route && s.routeObservations.last?.endReason == .automaticRoundTrip,"actual single joint completes original round trip \(route)")
                }
                check(s.phase == .completed && s.routeObservations.count == 3,"single-joint session completes all three motions")
                try await flow.flush().get()
                _ = try await flow.completeArmOrSession().get()
                check(flow.savedRecordCommitVerified && flow.storageState == .saved,"single-joint result commits successfully")
                let record = flow.record!, arm = record.arms.first { $0.hand == s.hand }!
                let loaded = try await store.loadSnapshot(store.root.appendingPathComponent(record.attemptID))
                var modern = loaded.raw
                let a = modern.arms.firstIndex(where: { $0.hand == s.hand })!
                let i = modern.arms[a].observations.firstIndex(where: { $0.inclusion == "observed" })!
                var tracked = actual
                tracked.positionSource = "trackedPalmCenter"
                tracked.wristTracked = false
                tracked.middleFingerKnuckleTracked = false
                tracked.trackedKnuckleCount = 2
                modern.arms[a].observations[i].tracking = tracked
                modern.arms[a].observations[i].jointMethod = "trackedPalmCenter"
                try ReachWorkspaceIO.validate(modern)
                modern.arms[a].observations[i].tracking.trackedKnuckleCount = 1
                try ReachWorkspaceIO.validate(modern)
                modern.arms[a].observations[i].tracking.trackedKnuckleCount = 0
                check((try? ReachWorkspaceIO.validate(modern)) == nil, "observed palm without a tracked MCP cannot be loaded")
                modern.arms[a].observations[i].inclusion = "excluded"
                modern.arms[a].observations[i].tracking.trackedKnuckleCount = nil
                try ReachWorkspaceIO.validate(modern)
                check(loaded.mode == .final && loaded.raw.attemptID == record.attemptID,"saved single-joint attempt restores")
                check(arm.observations.filter { $0.inclusion == "observed" }.allSatisfy { $0.jointMethod == source && $0.tracking.positionSource == source && $0.tracking.positionEstimated == false },"saved actual raw records anatomical source")
                check(arm.report?.palmMethod == source,"report declares its actual anatomical reference")
                let estimatedIDs = Set(arm.observations.filter { $0.tracking.positionEstimated == true }.map(\.id))
                let workspace = loaded.result!.arms.first { $0.hand == s.hand }!.workspace!
                check(!workspace.points.isEmpty && workspace.points.allSatisfy { !estimatedIDs.contains($0.observationID) },"workspace contains actual source points and no estimates")
                let restored = loaded.raw.arms.first { $0.hand == s.hand }!
                check(restored.observations.contains { $0.tracking.positionEstimated == true && $0.inclusion == "excluded" },"restore retains explicit excluded estimates")
                check(record.arms.first { $0.hand != s.hand }?.observations.isEmpty == true,"single-joint affected data does not fabricate opposite arm")
            }
        }
        // The new affected method cannot weaken the healthy recognition gate.
        let both = HandTrackingState(providerRunning:true,handTracked:true,skeletonAvailable:true,wristTracked:true,middleFingerKnuckleTracked:true)
        let partial = HandTrackingState(providerRunning:true,handTracked:true,skeletonAvailable:true,wristTracked:true,middleFingerKnuckleTracked:false,positionSource:"wrist",positionEstimated:false)
        let s = ReachSession()
        let healthy = ReachMeasurementCoordinator(session:s,store:.init(root:root.appendingPathComponent("healthy")))
        healthy.bothHandsRecognitionHoldSeconds = 0.6; healthy.beginWithUnaffected(demo:false);s.spaceIsOpen = true
        var time = 500.0
        func hands(_ tracking:HandTrackingState) -> [AffectedHand:ReachHandObservation] {
            Dictionary(uniqueKeysWithValues:AffectedHand.allCases.map { ($0,ReachHandObservation(position:[$0.sign*0.18,1.1,-0.6],time:time,tracking:tracking)) })
        }
        for _ in 0..<120 {time += 1.0/30;healthy.observeHands(hands(partial),now:time,head:head)}
        check(healthy.forwardReach == nil && healthy.protocolStage == .recognizingBothHands,"healthy recognition still rejects partial-joint poses")
        for _ in 0..<40 {time += 1.0/30;healthy.observeHands(hands(both),now:time,head:head)}
        check(healthy.forwardReach != nil && healthy.protocolStage == .recognitionComplete,"healthy recognition still captures both-joint forward pose")
        print("SINGLE JOINT FLOW CHECKS:",count)
    }
}
