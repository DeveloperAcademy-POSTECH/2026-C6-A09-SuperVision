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
@main struct WorkspaceChecks {
    @MainActor static func main() async throws {
        func check(_ condition: Bool,_ message: String = "check") throws { precondition(condition,message) }
        let folder = URL(fileURLWithPath:CommandLine.arguments[1],isDirectory:true)
        let store = ReachWorkspaceStore(root:folder.appendingPathComponent("store"))
        var head = matrix_identity_float4x4; head.columns.3 = [0,1.35,0,1]
        let palm = SIMD3<Float>(-0.12,1.1,-0.45)
        var now=0.0
        func tick(_ session: ReachSession,_ p: SIMD3<Float>?) { now += 0.033; session.tick(now:now,dt:0.033,palm:p,device:head) }
        func ready(_ session: ReachSession) {
            var count=0
            while session.phase != .measuring && count<500 { tick(session,palm); if session.phase == .calibrating { session.confirmMovementStart() }; count+=1 }
            precondition(session.phase == .measuring && session.movementStartWorld != nil)
        }
        for side in ReachAffectedSide.allCases {
            let s = ReachSession()
            // Use one shared session in the real coordinator.
            let flow = ReachMeasurementCoordinator(session:s,store:store)
            flow.affectedSide=side; flow.begin(demo:false); s.spaceIsOpen = true
            precondition(s.hand.rawValue == side.rawValue)
            tick(s,palm); s.confirmSeatReference()
            let originalFrame = s.measurementFrame(worldEpochID:"test-world")!
            for hand in [s.hand] {
                precondition(s.hand == hand)
                for route in ReachRoute.allCases {
                    precondition(s.currentRoute == route)
                    ready(s)
                    let fixed = s.movementStartWorld!
                    for _ in 0..<120 { tick(s,palm) }
                    precondition(s.phase == .measuring,"No excursion cannot complete")
                    precondition(s.movementStartWorld == fixed)
                    s.toggleUserPause(); let before = s.samples.count
                    for _ in 0..<12 { tick(s,nil) }
                    s.requestDirectionComplete(); precondition(s.samples.count==before && s.phase == .measuring)
                    s.toggleUserPause()
                    for i in 0..<110 { tick(s,palm+[Float(i)*0.25/110,0,0]) }
                    for _ in 0..<5 { tick(s,nil) }
                    for i in 0..<110 { tick(s,palm+[0.25*(1-Float(i)/110),0,0]) }
                    for _ in 0..<32 { tick(s,palm) }
                    precondition(s.routeObservations.last?.endReason == .automaticRoundTrip)
                }
                let next = try await flow.completeArmOrSession().get()
                precondition(!next && s.phase == .completed && s.frameID == originalFrame.id)
            }
            let raw = flow.record!, result=flow.result!
            precondition(raw.affectedSide==side && raw.workflowStatus=="completed" && raw.arms.count==2)
            precondition(raw.requiredArmsCompleted && raw.schemaVersion == 2 && raw.measurementProtocol == .affectedThreePlaneV1)
            precondition(Set(raw.arms.flatMap(\.observations).map(\.frameID)) == [originalFrame.id])
            var missingProtocol = raw; missingProtocol.measurementProtocol = nil
            precondition((try? ReachWorkspaceIO.decodeRaw(ReachWorkspaceIO.encoder().encode(missingProtocol))) == nil)
            var wrongVersion = raw; wrongVersion.schemaVersion = 1
            precondition((try? ReachWorkspaceIO.decodeRaw(ReachWorkspaceIO.encoder().encode(wrongVersion))) == nil)
            var incomplete = raw; incomplete.arms[incomplete.arms.firstIndex { $0.hand == s.hand }!].workflowStatus = "inProgress"
            precondition((try? ReachWorkspaceIO.decodeRaw(ReachWorkspaceIO.encoder().encode(incomplete))) == nil)
            var fabricated = raw; fabricated.arms[fabricated.arms.firstIndex { $0.hand != s.hand }!].workflowStatus = "completed"
            precondition((try? ReachWorkspaceIO.decodeRaw(ReachWorkspaceIO.encoder().encode(fabricated))) == nil)
            var mixedRaw = raw
            let healthyIndex = mixedRaw.arms.firstIndex { $0.hand != s.hand }!
            var healthyObservation = mixedRaw.arms.first { $0.hand == s.hand }!.observations.first!
            healthyObservation.hand = mixedRaw.arms[healthyIndex].hand
            mixedRaw.arms[healthyIndex].observations = [healthyObservation]
            precondition((try? ReachWorkspaceIO.decodeRaw(ReachWorkspaceIO.encoder().encode(mixedRaw))) == nil, "healthy observations cannot be attached to an affected-only attempt")
            var fabricatedResult = result; fabricatedResult.arms[fabricatedResult.arms.firstIndex { $0.hand != s.hand }!].workflowStatus = "completed"
            precondition((try? ReachWorkspaceIO.decodeResult(ReachWorkspaceIO.encoder().encode(fabricatedResult))) == nil)
            let a=try ReachWorkspaceIO.encoder().encode(ReachWorkspaceBuilder.build(raw)), b=try ReachWorkspaceIO.encoder().encode(ReachWorkspaceBuilder.build(raw))
            precondition(a==b,"Deterministic derivation")
            await flow.flush()
            try await store.save(raw)
            let loaded=try await store.load(folder.appendingPathComponent("store").appendingPathComponent(raw.attemptID))
            try check(ReachWorkspaceIO.encoder().encode(loaded.0)==ReachWorkspaceIO.encoder().encode(raw))
            precondition(loaded.1.affectedSide==side)
            // App Store history accepts real completed data and rejects demo/checkpoint data.
            let history = ReachWorkspaceStore(root: folder.appendingPathComponent("history-" + side.rawValue))
            let emptyHistory = try await history.playableMeasurements()
            precondition(emptyHistory.isEmpty)
            // The flow fixture above travels along one axis, so its boundary is
            // intentionally insufficient. Add broad sensor positions for this QA case.
            var playableRaw = raw
            let measuredIndex = playableRaw.arms.firstIndex { $0.hand == s.hand }!
            var historyObservations: [ReachRawObservation] = []
            let historyTracking = HandTrackingState(providerRunning: true, handTracked: true, skeletonAvailable: true, wristTracked: true, middleFingerKnuckleTracked: true)
            let historyCenter = SIMD3<Float>(s.hand == .left ? -0.24 : 0.24, -0.25, 0)
            for (routeIndex, route) in ReachRoute.allCases.enumerated() {
                func historyPosition(_ index: Int) -> SIMD3<Float> {
                    let angle = Float(index) / 110 * Float.pi
                    switch route {
                    case .horizontalSweep: return historyCenter + [0.55 * cos(angle), 0, -0.72 * sin(angle)]
                    case .frontalArc: return historyCenter + [0.55 * cos(angle), 0.42 * sin(angle), 0]
                    default: return historyCenter + [0, 0.42 * cos(angle), -0.72 * sin(angle)]
                    }
                }
                for index in 0...110 {
                    let sequence = historyObservations.count
                    historyObservations.append(.init(id: "history-\(sequence)", sequence: sequence,
                        time: Double(sequence) * 0.033, sourceTimeKnown: false, sourceTime: nil,
                        hand: s.hand, route: route, phase: "measuring", frameID: raw.frame!.id,
                        segmentID: routeIndex, position: Position3D(historyPosition(index)), tracking: historyTracking,
                        trackingFlags: ReachTrackingFlag.flags(historyTracking), inclusion: "observed", reason: "valid",
                        boundaryContext: .init(startPosition: Position3D(historyPosition(0)), excursionConfirmed: index >= 8,
                                               returnObserved: index >= 103, returnRadius: 0.05)))
                }
            }
            playableRaw.arms[measuredIndex].observations = historyObservations
            try await history.save(raw, mode: .final)
            let insufficientHistory = try await history.playableMeasurements()
            precondition(insufficientHistory.isEmpty, "Insufficient boundaries cannot enable Load")
            try await history.save(playableRaw, mode: .final)
            let entries = try await history.playableMeasurements()
            precondition(entries.count == 1 && entries[0].id == raw.attemptID)
            let playable = try await history.loadPlayableMeasurement(entries[0].folder)
            precondition(playable.attemptID == raw.attemptID)
            var synthetic = playableRaw
            synthetic.attemptID = UUID().uuidString
            synthetic.isSynthetic = true
            try await history.save(synthetic, mode: .final)
            var checkpoint = raw
            checkpoint.attemptID = UUID().uuidString
            checkpoint.workflowStatus = "interrupted"
            try await history.save(checkpoint, mode: .checkpoint)
            let filtered = try await history.playableMeasurements()
            precondition(filtered.count == 1)

            // Repeated games use the newest valid result, including after relaunch.
            // A newer interrupted or synthetic attempt must not replace it.
            let baseDate = ISO8601DateFormatter().date(from: playableRaw.createdAt)!
            var newer = playableRaw
            newer.attemptID = UUID().uuidString
            newer.createdAt = ISO8601DateFormatter().string(from: baseDate.addingTimeInterval(60))
            try await history.save(newer, mode: .final)
            checkpoint.createdAt = ISO8601DateFormatter().string(from: baseDate.addingTimeInterval(120))
            synthetic.createdAt = checkpoint.createdAt
            try await history.save(checkpoint, mode: .checkpoint)
            try await history.save(synthetic, mode: .final)
            let reopened = ReachWorkspaceStore(root: folder.appendingPathComponent("history-" + side.rawValue))
            let latestEntries = try await reopened.playableMeasurements()
            precondition(latestEntries.map(\.id) == [newer.attemptID, playableRaw.attemptID])
            for _ in 0..<2 {
                let reused = try await reopened.loadPlayableMeasurement(latestEntries[0].folder)
                precondition(reused.attemptID == newer.attemptID)
            }
            try await history.deleteMeasurement(latestEntries[0].folder)
            let fallback = try await history.playableMeasurements()
            precondition(fallback.first?.id == playableRaw.attemptID)
            do {
                try await history.deleteMeasurement(folder)
                preconditionFailure("Deleting outside the history root must fail")
            } catch {}
            try await history.deleteMeasurement(entries[0].folder)
            let afterDelete = try await history.playableMeasurements()
            precondition(afterDelete.isEmpty)
            do {
                _ = try await history.loadPlayableMeasurement(entries[0].folder)
                preconditionFailure("Deleted records must not launch from cached selection")
            } catch {}

            // Bulk deletion is limited to the confirmed visible attempts. Hidden
            // checkpoints/demo records and later arrivals must survive.
            try await history.save(playableRaw, mode: .final)
            var another = playableRaw
            another.attemptID = UUID().uuidString
            try await history.save(another, mode: .final)
            let confirmed = try await history.playableMeasurements()
            precondition(confirmed.count == 2)
            var later = playableRaw
            later.attemptID = UUID().uuidString
            try await history.save(later, mode: .final)
            let bulk = await history.deleteMeasurements(confirmed.map(\.folder))
            precondition(bulk.failedCount == 0 && bulk.deletedIDs == Set(confirmed.map(\.id)))
            let survivors = try await history.playableMeasurements()
            precondition(survivors.count == 1 && survivors[0].id == later.attemptID)
            let remainingEntries = try await history.listEntries()
            precondition(Set(remainingEntries.map { $0.folder.lastPathComponent }) == [synthetic.attemptID, checkpoint.attemptID, later.attemptID])
            for entry in confirmed {
                precondition(!FileManager.default.fileExists(atPath: entry.folder.path), "All revisions of deleted attempts must be removed")
            }
            let partial = await history.deleteMeasurements([survivors[0].folder, folder])
            precondition(partial.failedCount == 1 && partial.deletedIDs == [later.attemptID])
            precondition(FileManager.default.fileExists(atPath: folder.path), "Out-of-root deletion must be rejected")
            let nowEmpty = try await history.playableMeasurements()
            precondition(nowEmpty.isEmpty)

            let healthy = raw.arms.first { $0.hand != s.hand }!
            precondition(healthy.workflowStatus == "notStarted" && healthy.observations.isEmpty && healthy.events.isEmpty && healthy.report == nil)
            precondition(result.arm(healthy.hand)?.workspace == nil && result.arm(healthy.hand)?.assumedRegion == nil && result.arm(healthy.hand)?.boundaryModel == nil)
            if side == .right {
                try ReachWorkspaceIO.encoder().encode(raw).write(to:folder.appendingPathComponent("affected-raw.json"))
                var fixture = result; fixture.isSynthetic = true
                try ReachWorkspaceIO.encoder().encode(fixture).write(to:folder.appendingPathComponent("affected-workspace.json"))
            }
        }
        // Preparation time must never satisfy the 3-second measurement clock.
        var detector=RoundTripDetector(); detector.prime(start:.zero)
        precondition(!detector.observe(.zero,time:100))
        for i in 1...3 { precondition(!detector.observe([0.25,0,0],time:100+Double(i)*0.1)) }
        var didComplete=false
        for i in 4...34 {
            let t=100+Double(i)*0.1, complete=detector.observe(.zero,time:t)
            if t<103 { precondition(!complete,"Preparation cannot satisfy minimum measurement duration") }
            didComplete = didComplete || complete
        }
        precondition(didComplete)
        // Minimal synthetic partial trajectory for teammates; no actual patient data.
        let sessionID=UUID().uuidString, attemptID=UUID().uuidString, frame=ReachFrame(worldEpochID:"synthetic-world",origin:[0,1.3,0],right:[1,0,0],forward:[0,0,-1])
        let state=HandTrackingState(providerRunning:true,handTracked:true,skeletonAvailable:true,wristTracked:true,middleFingerKnuckleTracked:true)
        var observations=(0..<3).map { i in ReachRawObservation(id:"o\(i)",sequence:i,time:Double(i)*0.1,sourceTimeKnown:false,sourceTime:nil,hand:.left,route:.horizontalSweep,phase:"measuring",frameID:frame.id,segmentID:0,position:Position3D([Float(i)*0.03,-0.3,-0.4]),tracking:state,trackingFlags:ReachTrackingFlag.flags(state),inclusion:"observed",reason:"valid") }
        observations.append(.init(id:"excluded",sequence:3,time:0.3,sourceTimeKnown:false,sourceTime:nil,hand:.left,route:.horizontalSweep,phase:"measuring",frameID:frame.id,segmentID:1,position:Position3D([8,8,8]),tracking:state,trackingFlags:ReachTrackingFlag.flags(state),inclusion:"excluded",reason:"positionJump"))
        var raw=ReachRawRecord(sessionID:sessionID,attemptID:attemptID,affectedSide:.right,createdAt:"2026-10-29T00:00:00Z",updatedAt:"2026-10-29T00:01:00Z",isSynthetic:true,workflowStatus:"interrupted",frame:frame,arms:[.init(hand:.left,workflowStatus:"interrupted",observations:observations,events:[],report:nil),.init(hand:.right,workflowStatus:"notStarted",observations:[],events:[],report:nil)])
        let r=try ReachWorkspaceBuilder.build(raw), w=r.arm(.left)!.workspace!
        precondition(w.points.count==3 && w.links.count==2 && !w.fullVolumeReconstructed && w.maximumHeight!<0)
        try check(w.query(Position3D([0.015,-0.3,-0.4]),frameID:frame.id).state=="interpolated")
        try check(w.query(Position3D([0,-0.3,-0.4]),frameID:frame.id).state=="observed")
        try check(w.query(Position3D([8,8,8]),frameID:frame.id).state=="excluded")
        try check(w.query(Position3D([0,0,0]),frameID:frame.id).state=="unknown")
        try check(w.query(Position3D([0.015,-0.285,-0.4]),frameID:frame.id).state=="unknown","Index cell is not reachable volume")
        let rotated = ReachFrame(worldEpochID:"rotated",origin:[1,2,3],right:[0,0,-1],forward:[-1,0,0])
        let rotatedWorld = try rotated.unityWorld(Position3D([0.2,0.1,-0.3]),registeredWorldEpochID:"rotated")
        precondition(simd_distance(rotatedWorld.vector,[0.7,2.1,-2.8])<0.00001)
        let unity=try frame.unityWorld(Position3D([0.1,-0.3,-0.4]),registeredWorldEpochID:"synthetic-world")
        precondition(simd_distance(unity.vector,[0.1,1,0.4])<0.00001)
        do { _ = try frame.unityWorld(Position3D(.zero),registeredWorldEpochID:"new-world"); preconditionFailure() } catch ReachDataError.registrationRequired {}
        do { _ = try w.query(Position3D(.zero),frameID:"wrong"); preconditionFailure() } catch ReachDataError.registrationRequired {}
        try ReachWorkspaceIO.encoder().encode(raw).write(to:folder.appendingPathComponent("partial-raw.json"))
        try ReachWorkspaceIO.encoder().encode(r).write(to:folder.appendingPathComponent("partial-workspace.json"))
        raw.arms[0].observations[1].segmentID=7
        try check(ReachWorkspaceBuilder.build(raw).arms[0].workspace!.links.isEmpty,"No links across rest/loss boundaries")
        raw.arms[0].observations=Array(observations.prefix(2))
        try check(ReachWorkspaceBuilder.build(raw).arms[0].workspace!.status=="trajectoryOnly")
        // Paired-file corruption is surfaced rather than silently interpreted.
        try await store.save(raw)
        let stored = folder.appendingPathComponent("store").appendingPathComponent(raw.attemptID)
        let pointer = try JSONDecoder().decode(ReachWorkspaceStore.Pointer.self,from:Data(contentsOf:stored.appendingPathComponent("current.json")))
        let workspaceFile = stored.appendingPathComponent(pointer.revision).appendingPathComponent("workspace.json")
        try Data("{}".utf8).write(to:workspaceFile)
        do { _ = try await store.load(stored); preconditionFailure("Corrupt file accepted") } catch {}
        raw.schemaVersion=99
        do { try ReachWorkspaceIO.validate(raw); preconditionFailure() } catch ReachDataError.unsupportedVersion(99) {}
        // Recalibration archives prior data and restarts the selected right side with a fresh frame.
        let s=ReachSession()
        let c=ReachMeasurementCoordinator(session:s,store:store); c.affectedSide = .right; c.begin(demo:false); tick(s,palm);s.confirmSeatReference();ready(s);tick(s,palm)
        let oldFrame=s.frameID, oldAttempt=c.record!.attemptID
        s.recalibrateSeat(); precondition(c.record!.attemptID != oldAttempt && s.hand == .right && s.phase == .positioning)
        tick(s,palm);s.confirmSeatReference();precondition(s.frameID != oldFrame)
        await c.flush()
        let archived = try await store.load(folder.appendingPathComponent("store").appendingPathComponent(oldAttempt))
        precondition(archived.0.workflowStatus == "recalibrated" && archived.0.frame?.id == oldFrame && !archived.0.arms[1].observations.isEmpty)
        ready(s);tick(s,palm);c.capture()
        // Observation IDs are arm/sequence scoped; frame and attempt identify evidence across recordings.
        let oldEvidence = Set(archived.0.arms.flatMap(\.observations).map { "\($0.frameID)/\($0.id)" })
        let newObservations = c.record!.arms.flatMap(\.observations)
        precondition(!newObservations.isEmpty && oldEvidence.isDisjoint(with: newObservations.map { "\($0.frameID)/\($0.id)" }))
        precondition(newObservations.allSatisfy { $0.frameID != oldFrame && $0.hand == .right } && c.record!.arms[0].observations.isEmpty)
        if CommandLine.arguments.count > 2 {
            let examples=URL(fileURLWithPath:CommandLine.arguments[2])
            for name in ["partial","bilateral"] {
                let bundle=examples.appendingPathComponent(name)
                let raw=try ReachWorkspaceIO.decodeRaw(Data(contentsOf:bundle.appendingPathComponent("raw.json")))
                let workspace=try ReachWorkspaceIO.decodeResult(Data(contentsOf:bundle.appendingPathComponent("workspace.json")))
                let derived=try ReachWorkspaceBuilder.build(raw)
                try check(ReachWorkspaceIO.encoder().encode(workspace)==ReachWorkspaceIO.encoder().encode(derived),"Example raw/workspace pair")
                precondition(raw.schemaVersion == 1 && raw.measurementProtocol == nil && workspace.measurementProtocol == nil)
                let legacyStore = ReachWorkspaceStore(root: folder.appendingPathComponent("legacy-"+name))
                let previous = try await legacyStore.save(raw)
                let latest = try await legacyStore.save(raw)
                let legacyFolder = legacyStore.root.appendingPathComponent(raw.attemptID)
                try FileManager.default.removeItem(at: legacyFolder.appendingPathComponent(previous.revision).appendingPathComponent("state.json"))
                try Data("{}".utf8).write(to: legacyFolder.appendingPathComponent(latest.revision).appendingPathComponent("raw.json"))
                let recovered = try await legacyStore.loadSnapshot(legacyFolder)
                precondition(recovered.recoveredPrevious && recovered.commitVerified && recovered.raw.measurementProtocol == nil)
                let history = ReachMeasurementCoordinator(session: ReachSession(), store: legacyStore)
                await history.load(legacyFolder)
                precondition(history.isViewingSavedRecord && (history.selectedReport != nil) == raw.arms.contains { $0.report != nil })
                try check(ReachWorkspaceIO.encoder().encode(history.record!) == ReachWorkspaceIO.encoder().encode(recovered.raw), "legacy history never invents a missing report")
                if name == "bilateral" {
                    var legacyPartial = raw; legacyPartial.attemptID = UUID().uuidString
                    legacyPartial.affectedSide = .right; legacyPartial.workflowStatus = "interrupted"
                    legacyPartial.arms[1] = .init(hand: .right, workflowStatus: "notStarted", observations: [], events: [], report: nil)
                    _ = try await legacyStore.save(legacyPartial)
                    let partialHistory = ReachMeasurementCoordinator(session: ReachSession(), store: legacyStore)
                    await partialHistory.load(legacyStore.root.appendingPathComponent(legacyPartial.attemptID))
                    precondition(partialHistory.isViewingSavedRecord && partialHistory.selectedResultHand == .left && partialHistory.selectedReport?.hand == .left, "legacy partial history selects the available report even when the affected side is right")
                }

                try check(ReachWorkspaceIO.encoder().encode(recovered.result!) == ReachWorkspaceIO.encoder().encode(derived), "v1 recovery keeps the original bilateral geometry")

            }
        }
        print("PASS affected-only flow for both selections, legacy bilateral fixtures, affected side, common frame, pre-start, automatic round trips, rest/loss, deterministic graph, sparse/unknown/excluded, JSON/store, transform guards, recalibration")
    }
}
