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

// Lock protects fault injection shared by the main actor and the storage actor.
final class DiskFault: @unchecked Sendable {
    private let lock = NSLock()
    private var fails = false
    func set(_ value: Bool) { lock.lock(); fails = value; lock.unlock() }
    func write() throws {
        lock.lock(); let fail = fails; lock.unlock()
        if fail { throw CocoaError(.fileWriteOutOfSpace) }
    }
}
@main struct ReachDataFlowChecks {
    @MainActor static func main() async throws {
        let temp = URL(fileURLWithPath: CommandLine.arguments[1], isDirectory: true)
        var now = 0.0
        var head = matrix_identity_float4x4; head.columns.3 = [0,1.35,0,1]
        let palm = SIMD3<Float>(-0.12,1.1,-0.45)
        let valid = HandTrackingState(providerRunning: true, handTracked: true, skeletonAvailable: true, wristTracked: true, middleFingerKnuckleTracked: true)
        func tick(_ s: ReachSession, _ p: SIMD3<Float>? = nil) {
            now += 0.033
            s.tick(now: now, dt: 0.033, palm: p, device: head, trackingState: p == nil ? HandTrackingState(handTracked: false) : valid)
        }
        func ready(_ s: ReachSession) {
            for _ in 0..<500 {
                if s.phase == .measuring { return }
                tick(s, palm)
                if s.phase == .positioning { s.confirmSeatReference() }
                if s.phase == .calibrating { s.confirmMovementStart() }
            }
            preconditionFailure("Failed to reach measurement")
        }
        func finishMovement(_ s: ReachSession) {
            ready(s)
            for _ in 0..<110 { tick(s, palm) }
            precondition(s.phase == .measuring, "Stationary data must not complete a route")
            s.requestDirectionComplete()
        }
        func success(_ result: Result<Void, Error>) throws { try result.get() }
        func pointCount(_ raw: ReachRawRecord) -> Int { raw.arms.reduce(0) { $0 + $1.observations.count } }
        func export(_ raw: ReachRawRecord, _ result: ReachWorkspaceResult, name: String) throws {
            guard CommandLine.arguments.count > 2 else { return }
            let destination = URL(fileURLWithPath: CommandLine.arguments[2], isDirectory: true).appendingPathComponent(name)
            try FileManager.default.createDirectory(at: destination, withIntermediateDirectories: true)
            try ReachWorkspaceIO.encoder().encode(raw).write(to: destination.appendingPathComponent("raw.json"))
            try ReachWorkspaceIO.encoder().encode(result).write(to: destination.appendingPathComponent("workspace.json"))
        }
        // Nonmeasurement phases are bounded events, not a 30Hz raw ledger.
        let s = ReachSession(); s.prepare(demo: false)
        tick(s, palm); s.confirmSeatReference()
        for _ in 0..<700 { tick(s, palm) }
        precondition(s.phase == .calibrating && s.rawObservations.isEmpty)
        let eventCount = s.recordedEvents.count
        for _ in 0..<1800 { tick(s, palm) }
        precondition(s.recordedEvents.count == eventCount && s.rawObservations.isEmpty)
        ready(s)
        let before = s.rawObservations.count
        for _ in 0..<120 { tick(s, palm) }
        precondition(s.rawObservations.count == before + 120 && s.rawObservations.last?.inclusion == "observed", "Keep stationary measurement frames")
        let segment = s.rawObservations.last!.segmentID
        s.toggleUserPause()
        let pausedCount = s.rawObservations.count, pausedEvents = s.recordedEvents.count
        for _ in 0..<1800 { tick(s, palm) }
        precondition(s.rawObservations.count == pausedCount && s.recordedEvents.count == pausedEvents)
        s.toggleUserPause(); tick(s, palm)
        precondition(s.rawObservations.last!.segmentID > segment)
        for _ in 0..<30 { tick(s) }
        precondition(s.rawObservations.suffix(30).allSatisfy { $0.inclusion == "excluded" && $0.position == nil })
        let lostSegment = s.rawObservations.last!.segmentID
        tick(s, palm)
        precondition(s.trackingGaps.last?.closedBy == "recovered" && s.rawObservations.last!.segmentID > lostSegment)
        precondition(s.recordedEvents.contains { $0.kind == "user_rest_started" } && s.recordedEvents.contains { $0.kind == "user_rest_ended" })
        let stopStart = s.rawObservations.count
        s.requestDirectionComplete()
        for _ in 0..<400 { tick(s, palm) }
        precondition(s.rawObservations.count == stopStart, "Next introduction cannot create raw observations")
        print("PASS: preparation/rest raw stays flat; stationary measurement, tracking loss/recovery and segment boundaries retained")

        // Await each boundary to prove one request/write per movement, with no derived work until three.
        let store = ReachWorkspaceStore(root: temp.appendingPathComponent("boundaries"))
        let session = ReachSession(), flow = ReachMeasurementCoordinator(session: session, store: store)
        flow.affectedSide = .right; flow.begin(demo: false); session.spaceIsOpen = true
        var completed = 0
        for hand in [session.hand] {
            precondition(session.hand == hand)
            for _ in ReachRoute.allCases {
                finishMovement(session); completed += 1
                // Duplicate completion actions while no longer measuring do nothing.
                session.requestDirectionComplete()
                precondition(flow.movementSaveRequestCount == completed)
                try success(await flow.flush())
                let writes = await store.writeCount, builds = await store.workspaceBuildCount
                precondition(writes == completed && builds == (completed == 3 ? 1 : 0))
                let folder = store.root.appendingPathComponent(flow.record!.attemptID)
                let loaded = try await store.loadSnapshot(folder)
                if completed < 3 {
                    precondition(loaded.mode == .checkpoint && loaded.result == nil)
                    if completed == 1 { try export(loaded.raw, ReachWorkspaceStore.deferredResult(loaded.raw), name: "checkpoint") }
                    precondition(ReachWorkspaceStore.deferredResult(loaded.raw).arms.allSatisfy { $0.workspace == nil && $0.assumedRegion == nil })
                } else { precondition(loaded.mode == .final && loaded.result?.workflowStatus == "completed") }
            }
            let next = try await flow.completeArmOrSession().get()
            precondition(!next && session.phase == .completed)
        }
        precondition(flow.result != nil && flow.storageState == .saved && flow.record?.affectedSide == .right)
        let finalRaw = flow.record!, finalFolder = store.root.appendingPathComponent(finalRaw.attemptID)
        let finalResult = try ReachWorkspaceBuilder.build(finalRaw)
        try export(finalRaw, finalResult, name: "final")
        let expectedJSON = try ReachWorkspaceIO.encoder().encode(finalResult), actualJSON = try ReachWorkspaceIO.encoder().encode(flow.result!)
        precondition(expectedJSON == actualJSON)
        let revisions = try FileManager.default.contentsOfDirectory(at: finalFolder, includingPropertiesForKeys: nil).filter { UUID(uuidString: $0.lastPathComponent) != nil }
        precondition(revisions.count == 2)
        print("PASS: three affected boundary requests/writes, one final workspace build, final JSON equivalence, latest/previous retention")

        // Simulate a crash: mutate the live second route without saving it, then load into a fresh coordinator.
        let recoveryStore = ReachWorkspaceStore(root: temp.appendingPathComponent("recovery"))
        let first = ReachSession(), firstFlow = ReachMeasurementCoordinator(session: first, store: recoveryStore)
        firstFlow.begin(demo: false); finishMovement(first); try success(await firstFlow.flush())
        let checkpoint = firstFlow.record!, checkpointFolder = recoveryStore.root.appendingPathComponent(checkpoint.attemptID)
        ready(first); for _ in 0..<90 { tick(first, palm) }
        precondition(first.rawObservations.contains { $0.route == .frontalArc })
        let recovered = ReachSession(), recoveredFlow = ReachMeasurementCoordinator(session: recovered, store: recoveryStore)
        await recoveredFlow.load(checkpointFolder)
        precondition(recoveredFlow.isViewingSavedRecord && recoveredFlow.result == nil)
        let viewed = try ReachWorkspaceIO.encoder().encode(recoveredFlow.record!)
        let noAdvance = try await recoveredFlow.completeArmOrSession().get()
        recoveredFlow.recalibrate(); recoveredFlow.capture()
        let viewedAfter = try ReachWorkspaceIO.encoder().encode(recoveredFlow.record!)
        precondition(!noAdvance && viewed == viewedAfter)
        recoveredFlow.begin(demo: false)
        precondition(recoveredFlow.record!.sessionID != checkpoint.sessionID && recoveredFlow.record!.attemptID != checkpoint.attemptID)
        precondition(recovered.phase == .positioning && recovered.routeIndex == 0 && recovered.hand == .left && recovered.rawObservations.isEmpty && recoveredFlow.record?.frame == nil)
        // Continue the still-live original process only (not the loaded history).
        first.requestDirectionComplete(); try success(await firstFlow.flush())
        let afterResume = try await recoveryStore.loadSnapshot(checkpointFolder)
        precondition(ReachSession.completedRouteCount(afterResume.raw.arms[0].report) == 2)
        print("PASS: loaded checkpoint is read-only, new measurement has fresh IDs/frame and no old raw; same live session still advances")

        // Corrupt latest revision: fall back to the previous committed snapshot, never .pending files.
        let pointer = try JSONDecoder().decode(ReachWorkspaceStore.Pointer.self, from: Data(contentsOf: checkpointFolder.appendingPathComponent("current.json")))
        try Data("{}".utf8).write(to: checkpointFolder.appendingPathComponent(pointer.revision).appendingPathComponent("raw.json"))
        let fallback = try await recoveryStore.loadSnapshot(checkpointFolder)
        precondition(fallback.recoveredPrevious && ReachSession.completedRouteCount(fallback.raw.arms[0].report) == 1)
        try Data("broken pointer".utf8).write(to: checkpointFolder.appendingPathComponent("current.json"))
        let pointerFallback = try await recoveryStore.loadSnapshot(checkpointFolder)
        precondition(pointerFallback.recoveredPrevious && ReachSession.completedRouteCount(pointerFallback.raw.arms[0].report) == 1)
        // Saving after fallback must retain the valid fallback, not the corrupt former current.
        let repaired = try await recoveryStore.save(afterResume.raw, mode: .checkpoint)
        try Data("{}".utf8).write(to: checkpointFolder.appendingPathComponent(repaired.revision).appendingPathComponent("raw.json"))
        let fallbackAgain = try await recoveryStore.loadSnapshot(checkpointFolder)
        precondition(fallbackAgain.recoveredPrevious && ReachSession.completedRouteCount(fallbackAgain.raw.arms[0].report) == 1)
        print("PASS: corrupt current revision/pointer recovers the previous valid snapshot and preserves that fallback on the next write")

        // Burst boundaries exercise the bounded queue. Only cumulative snapshots may supersede pending writes.
        let overlapStore = ReachWorkspaceStore(root: temp.appendingPathComponent("overlap"), beforeWrite: { Thread.sleep(forTimeInterval: 0.02) })
        let burst = ReachSession(), burstFlow = ReachMeasurementCoordinator(session: burst, store: overlapStore)
        burstFlow.begin(demo: false); burst.spaceIsOpen = true
        for hand in [burst.hand] {
            for _ in ReachRoute.allCases { finishMovement(burst) }
            _ = try await burstFlow.completeArmOrSession().get()
            precondition(burst.hand == hand)
        }
        try success(await burstFlow.flush())
        let newest = try await overlapStore.loadSnapshot(overlapStore.root.appendingPathComponent(burstFlow.record!.attemptID))
        let overlapWrites = await overlapStore.writeCount, overlapBuilds = await overlapStore.workspaceBuildCount
        precondition(burstFlow.movementSaveRequestCount == 3 && overlapWrites <= 3 && overlapBuilds == 1)
        precondition(newest.raw.workflowStatus == "completed" && pointCount(newest.raw) == pointCount(burstFlow.record!))
        print("PASS: overlapping boundary requests preserve newest cumulative final snapshot without stale overwrite")

        // A failed final write returns the actual error; retry uses the same cached calculation.
        let disk = DiskFault()
        let failureStore = ReachWorkspaceStore(root: temp.appendingPathComponent("failure"), beforeWrite: { try disk.write() })
        let failing = ReachSession(), failingFlow = ReachMeasurementCoordinator(session: failing, store: failureStore)
        failingFlow.begin(demo: false); failing.spaceIsOpen = true
        for i in 0..<3 {
            if i == 2 { disk.set(true) }
            finishMovement(failing)
            if i < 2 { try success(await failingFlow.flush()) }
        }
        let failedCompletion = await failingFlow.completeArmOrSession()
        switch failedCompletion { case .success: preconditionFailure("Final disk failure was swallowed"); case .failure(let error): precondition((error as? CocoaError)?.code == .fileWriteOutOfSpace) }
        precondition(failingFlow.result == nil && failingFlow.canRetrySave && failingFlow.hasUnsavedData)
        let failedCount = pointCount(failingFlow.record!), failedAttempt = failingFlow.record!.attemptID
        failingFlow.reset(); precondition(failingFlow.record?.attemptID == failedAttempt, "Unsaved data cannot be cleared")
        let buildsBeforeRetry = await failureStore.workspaceBuildCount
        disk.set(false)
        async let retryA = failingFlow.retrySave()
        async let retryB = failingFlow.retrySave()
        try success(await retryA); try success(await retryB)
        let buildsAfterRetry = await failureStore.workspaceBuildCount
        precondition(buildsBeforeRetry == 1 && buildsAfterRetry == 1 && failingFlow.result != nil && failingFlow.storageState == .saved)
        precondition(!failingFlow.hasUnsavedData && pointCount(failingFlow.record!) == failedCount)
        print("PASS: final failure surfaces CocoaError, blocks destructive reset, retains data, and concurrent retries do not rebuild or duplicate saves")

        // A failed intermediate write is superseded only by a cumulative newer snapshot.
        let checkpointFault = DiskFault(); checkpointFault.set(true)
        let checkpointStore = ReachWorkspaceStore(root: temp.appendingPathComponent("checkpoint-failure"), beforeWrite: { try checkpointFault.write() })
        let checkpointSession = ReachSession(), checkpointFlow = ReachMeasurementCoordinator(session: checkpointSession, store: checkpointStore)
        checkpointFlow.begin(demo: false); finishMovement(checkpointSession)
        switch await checkpointFlow.flush() { case .success: preconditionFailure("Checkpoint error swallowed"); case .failure: break }
        precondition(checkpointFlow.canRetrySave)
        checkpointFault.set(false); finishMovement(checkpointSession); try success(await checkpointFlow.flush())
        let replacement = try await checkpointStore.loadSnapshot(checkpointStore.root.appendingPathComponent(checkpointFlow.record!.attemptID))
        let checkpointBuilds = await checkpointStore.workspaceBuildCount
        precondition(ReachSession.completedRouteCount(replacement.raw.arms[0].report) == 2 && !checkpointFlow.hasUnsavedData && checkpointBuilds == 0)
        print("PASS: a newer cumulative checkpoint preserves routes from a failed earlier save without doing derived work")

        // Closing after left completion while the checkpoint fails must retain raw for retry.
        let closedFault = DiskFault(); closedFault.set(true)
        let closedStore = ReachWorkspaceStore(root: temp.appendingPathComponent("closed-failure"), beforeWrite: { try closedFault.write() })
        let closedSession = ReachSession(), closedFlow = ReachMeasurementCoordinator(session: closedSession, store: closedStore)
        closedFlow.begin(demo: false); closedSession.spaceIsOpen = true
        for _ in ReachRoute.allCases { finishMovement(closedSession) }
        closedSession.spaceClosed()
        switch await closedFlow.completeArmOrSession() { case .success: preconditionFailure("Closed checkpoint failure swallowed"); case .failure: break }
        let closedRaw = closedFlow.record!, closedCount = pointCount(closedRaw)
        precondition(closedSession.hand == .left && closedRaw.workflowStatus == "completed" && closedRaw.arms[1].workflowStatus == "notStarted")
        closedFlow.reset(); precondition(closedFlow.record?.attemptID == closedRaw.attemptID && closedFlow.hasUnsavedData)
        closedFault.set(false); try success(await closedFlow.retrySave())
        let closedSaved = try await closedStore.loadSnapshot(closedStore.root.appendingPathComponent(closedRaw.attemptID))
        precondition(pointCount(closedSaved.raw) == closedCount && closedFlow.storageState == .saved)
        print("PASS: space-close final failure keeps all affected raw, blocks reset and retries without starting right arm")

        // Explicit cancellation keeps the legacy interrupted status, and only completed routes resume.
        let stoppedStore = ReachWorkspaceStore(root: temp.appendingPathComponent("explicit-stop"))
        let stopped = ReachSession(), stoppedFlow = ReachMeasurementCoordinator(session: stopped, store: stoppedStore)
        stoppedFlow.begin(demo: false); finishMovement(stopped); try success(await stoppedFlow.flush())
        ready(stopped); for _ in 0..<40 { tick(stopped, palm) }
        stopped.finish(completed: false); _ = try await stoppedFlow.completeArmOrSession().get()
        let stoppedSnapshot = try await stoppedStore.loadSnapshot(stoppedStore.root.appendingPathComponent(stoppedFlow.record!.attemptID))
        precondition(stoppedSnapshot.raw.workflowStatus == "interrupted" && stoppedSnapshot.raw.arms[0].workflowStatus == "interrupted")
        precondition(stoppedSnapshot.raw.arms[0].observations.contains { $0.route == .frontalArc })
        let history = ReachMeasurementCoordinator(session: ReachSession(), store: stoppedStore)
        await history.load(stoppedStore.root.appendingPathComponent(stoppedFlow.record!.attemptID))
        precondition(history.isViewingSavedRecord && history.record!.arms[0].observations.count == stoppedSnapshot.raw.arms[0].observations.count)
        print("PASS: explicit stop preserves full interrupted history; no completed-only trimming or resumption")

        // Existing v1 files without state.json retain their original load/validation path.
        let legacyStore = ReachWorkspaceStore(root: temp.appendingPathComponent("legacy"))
        let fixture = URL(fileURLWithPath: #filePath).deletingLastPathComponent().deletingLastPathComponent().appendingPathComponent("Docs/ReachWorkspaceExamples/bilateral/raw.json")
        let legacyRaw = try ReachWorkspaceIO.decodeRaw(Data(contentsOf: fixture))
        precondition(legacyRaw.measurementProtocol == nil && legacyRaw.requiredHands.count == 2 && legacyRaw.requiredArmsCompleted)
        let legacyReceipt = try await legacyStore.save(legacyRaw)
        let legacyFolder = legacyStore.root.appendingPathComponent(legacyRaw.attemptID)
        try FileManager.default.removeItem(at: legacyFolder.appendingPathComponent(legacyReceipt.revision).appendingPathComponent("state.json"))
        let oldPointer = try JSONSerialization.data(withJSONObject: ["schemaVersion": 1, "revision": legacyReceipt.revision])
        try oldPointer.write(to: legacyFolder.appendingPathComponent("current.json"))
        let legacy = try await legacyStore.loadSnapshot(legacyFolder)
        precondition(legacy.mode == .derived && legacy.result != nil && legacy.raw.schemaVersion == 1)
        print("PASS: old v1 pointer/raw/workspace load unchanged; legacy bilateral raw schema 1/report schema 16 remain readable")
    }
}
