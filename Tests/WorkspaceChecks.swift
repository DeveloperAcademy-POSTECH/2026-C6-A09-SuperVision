// Adapted for the user-approved measurement/results-only scope, 2026-10-29.
import Foundation
import simd
@MainActor final class HandTrackingService {
    struct PalmObservation { var palm: SIMD3<Float>; var time: Double; var correction: ReachPalmCorrection? = nil }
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
        print("PASS frozen-frame transforms, sparse evidence, paired corruption and v1 recorded histories")
    }
}
