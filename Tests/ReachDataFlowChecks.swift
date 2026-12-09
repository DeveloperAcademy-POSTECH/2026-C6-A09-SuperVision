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
        let root = URL(fileURLWithPath: CommandLine.arguments[1], isDirectory: true)
        let encoder = ReachWorkspaceIO.encoder()
        var head = matrix_identity_float4x4
        head.columns.3 = [0, 1.35, 0, 1]
        var tracking = HandTrackingState(providerRunning: true, handTracked: true, skeletonAvailable: true,
                                         wristTracked: true, middleFingerKnuckleTracked: true)
        tracking.positionSource = "trackedPalmCenter"
        tracking.trackedKnuckleCount = 3
        tracking.positionEstimated = false
        var now = 100.0

        func recognize(_ flow: ReachMeasurementCoordinator) {
            for _ in 0..<35 {
                now += 1.0 / 30
                let observations = Dictionary(uniqueKeysWithValues: AffectedHand.allCases.map { hand in
                    (hand, ReachHandObservation(position: [hand.sign * 0.12, 1.23, -0.65], time: now, tracking: tracking))
                })
                flow.observeHands(observations, now: now, head: head)
            }
            precondition(flow.bilateralReachCaptured)
            flow.startContinuousMeasurement()
        }

        func start(_ store: ReachWorkspaceStore) -> ReachMeasurementCoordinator {
            let flow = ReachMeasurementCoordinator(session: ReachSession(), store: store)
            flow.beginContinuousBilateralRecognition(demo: false)
            flow.session.spaceIsOpen = true
            recognize(flow)
            return flow
        }

        var replayWristHand: AffectedHand?
        func tick(_ session: ReachSession, _ palm: SIMD3<Float>?) {
            now += 1.0 / 30
            var state = palm == nil ? HandTrackingState(handTracked: false) : tracking
            var point = palm
            var correction: ReachPalmCorrection?
            if let palm, session.hand == replayWristHand {
                let offset = SIMD3<Float>(0, 0.04, 0)
                state.positionSource = "wrist"
                state.trackedKnuckleCount = 0
                state.middleFingerKnuckleTracked = false
                point = palm - offset
                correction = ReachPalmCorrection(offset: Position3D(offset), source: .defaultLength)
            }
            session.tick(now: now, dt: 1.0 / 30, palm: point, device: head, environment: .demoClear,
                         trackingState: state, sourceTime: now, worldCorrection: correction)
        }

        func ready(_ session: ReachSession) {
            let home = session.worldPosition(ReachContinuousSweep.start)
            for _ in 0..<90 where session.phase != .measuring { tick(session, home) }
            precondition(session.phase == .measuring && session.rawObservations.isEmpty)
        }

        func finishArm(_ session: ReachSession) {
            ready(session)
            let home = ReachContinuousSweep.start
            for frame in 1...400 where !session.showsMovementCompletionCheck {
                let progress = Double(frame) / (30 * ReachContinuousSweep.duration)
                let target = ReachContinuousSweep.position(progress: progress, hand: session.hand)
                let measured = session.hand == .left ? home + (target - home) * 0.84 : target
                tick(session, session.worldPosition(measured))
            }
            precondition(session.showsMovementCompletionCheck, "the real hand path returns and completes the sweep")
            for _ in 0..<40 where session.phase != .completed { tick(session, session.worldPosition(home)) }
            precondition(session.report?.routes.map(\.endReason) == [.automaticRoundTrip])
        }

        func folder(_ flow: ReachMeasurementCoordinator, _ store: ReachWorkspaceStore) -> URL {
            store.root.appendingPathComponent(flow.record!.attemptID)
        }

        func export(_ raw: ReachRawRecord, _ result: ReachWorkspaceResult, _ name: String) throws {
            guard CommandLine.arguments.count > 2 else { return }
            let destination = URL(fileURLWithPath: CommandLine.arguments[2], isDirectory: true).appendingPathComponent(name)
            try FileManager.default.createDirectory(at: destination, withIntermediateDirectories: true)
            try encoder.encode(raw).write(to: destination.appendingPathComponent("raw.json"))
            try encoder.encode(result).write(to: destination.appendingPathComponent("workspace.json"))
        }

        let disk = DiskFault()
        let store = ReachWorkspaceStore(root: root.appendingPathComponent("save"), beforeWrite: { try disk.write() })
        let flow = start(store)
        finishArm(flow.session)
        let movesToRight = try await flow.completeArmOrSession().get()
        precondition(movesToRight && flow.session.hand == .right)
        try await flow.flush().get()
        let attempt = folder(flow, store)
        let checkpoint = try await store.loadSnapshot(attempt)
        precondition(checkpoint.mode == .checkpoint && checkpoint.result == nil)
        precondition(checkpoint.raw.arms[0].report?.completed == true && checkpoint.raw.affectedSide == nil)
        try export(checkpoint.raw, ReachWorkspaceStore.deferredResult(checkpoint.raw), "checkpoint")

        disk.set(true)
        finishArm(flow.session)
        switch await flow.completeArmOrSession() {
        case .success: preconditionFailure("final disk failure was swallowed")
        case .failure(let error): precondition((error as? CocoaError)?.code == .fileWriteOutOfSpace)
        }
        precondition(flow.canRetrySave && flow.hasUnsavedData && flow.result == nil)
        let retained = try encoder.encode(flow.record)
        flow.reset()
        let afterReset = try encoder.encode(flow.record)
        precondition(retained == afterReset, "failed writes retain all observations")
        let buildsBeforeRetry = await store.workspaceBuildCount
        disk.set(false)
        async let retryA = flow.retrySave()
        async let retryB = flow.retrySave()
        try await retryA.get()
        try await retryB.get()
        let buildsAfterRetry = await store.workspaceBuildCount
        let writes = await store.writeCount
        precondition(buildsBeforeRetry == 1 && buildsAfterRetry == 1 && writes == 2)
        precondition(flow.storageState == .saved && !flow.hasUnsavedData && flow.movementSaveRequestCount == 2)
        let final = try await store.loadSnapshot(attempt)
        precondition(final.mode == .final && final.raw.requiredArmsCompleted)
        try export(final.raw, final.result!, "final")
        print("PASS two arm completions, checkpoint and final save, failed write retention, concurrent retry without rebuilding")

        let replayStore = ReachWorkspaceStore(root: root.appendingPathComponent("mixed-landmarks"))
        let replay = start(replayStore)
        replayWristHand = .right
        for _ in AffectedHand.allCases {
            finishArm(replay.session)
            _ = try await replay.completeArmOrSession().get()
        }
        replayWristHand = nil
        let mixed = try await replayStore.loadSnapshot(folder(replay, replayStore))
        let wristArm = mixed.raw.arms.first { $0.hand == .right }!
        let samples = wristArm.observations.filter(\.isObservedPalmPoint)
        precondition(wristArm.report?.movementStartLandmark == .wrist &&
                     wristArm.report?.startPalmCorrection?.source == .defaultLength && !samples.isEmpty &&
                     samples.allSatisfy { $0.jointMethod == "wrist" && $0.palmCorrection?.source == .defaultLength })
        precondition(mixed.result?.sweepComparison?.landmark == .trackedPalmCenter &&
                     mixed.result?.affectedSide == .left && mixed.result?.affectedSide == final.result?.affectedSide)
        print("PASS live wrist start and sweep corrections survive a bilateral recording, final save and load")

        let pointer = try JSONDecoder().decode(ReachWorkspaceStore.Pointer.self,
                                               from: Data(contentsOf: attempt.appendingPathComponent("current.json")))
        try Data("{}".utf8).write(to: attempt.appendingPathComponent(pointer.revision).appendingPathComponent("raw.json"))
        let recovered = try await store.loadSnapshot(attempt)
        precondition(recovered.recoveredPrevious && recovered.commitVerified && recovered.mode == .checkpoint)
        let history = ReachMeasurementCoordinator(session: ReachSession(), store: store)
        await history.load(attempt)
        let readOnly = try encoder.encode(history.record)
        history.capture()
        history.recalibrate()
        let resumed = try await history.completeArmOrSession().get()
        let afterReadOnly = try encoder.encode(history.record)
        precondition(!resumed && history.isViewingSavedRecord && readOnly == afterReadOnly)
        print("PASS corrupted final recovers the previous checkpoint, which remains read-only")

        let checkpointDisk = DiskFault()
        checkpointDisk.set(true)
        let checkpointStore = ReachWorkspaceStore(root: root.appendingPathComponent("failed-checkpoint"),
                                                  beforeWrite: { try checkpointDisk.write() })
        let replacementFlow = start(checkpointStore)
        finishArm(replacementFlow.session)
        let transitions = try await replacementFlow.completeArmOrSession().get()
        precondition(transitions)
        if case .success = await replacementFlow.flush() { preconditionFailure("checkpoint error was swallowed") }
        precondition(replacementFlow.canRetrySave)
        checkpointDisk.set(false)
        finishArm(replacementFlow.session)
        let stillMeasuring = try await replacementFlow.completeArmOrSession().get()
        precondition(!stillMeasuring && !replacementFlow.hasUnsavedData)
        let replacement = try await checkpointStore.loadSnapshot(folder(replacementFlow, checkpointStore))
        precondition(replacement.raw.requiredArmsCompleted && replacement.mode == .final)
        print("PASS final cumulative save preserves the arm from a failed checkpoint")

        let stopStore = ReachWorkspaceStore(root: root.appendingPathComponent("stop"))
        let stopped = start(stopStore)
        finishArm(stopped.session)
        _ = try await stopped.completeArmOrSession().get()
        let session = stopped.session
        ready(session)
        let startPoint = session.worldPosition(ReachContinuousSweep.start)
        for _ in 0..<20 { tick(session, startPoint) }
        session.spaceClosed()
        let closed = try await stopped.completeArmOrSession().get()
        let stoppedSnapshot = try await stopStore.loadSnapshot(folder(stopped, stopStore))
        precondition(!closed && stoppedSnapshot.raw.workflowStatus == "interrupted" && stoppedSnapshot.result == nil)
        precondition(stoppedSnapshot.raw.arms[0].report?.completed == true &&
                     stoppedSnapshot.raw.arms[1].workflowStatus == "interrupted" &&
                     !stoppedSnapshot.raw.arms[1].observations.isEmpty)
        print("PASS interruption saves both completed and partial arm evidence")

        let paused = start(stopStore).session
        ready(paused)
        let home = paused.worldPosition(ReachContinuousSweep.start)
        tick(paused, home)
        let rowsBeforePause = paused.rawObservations.count
        paused.toggleUserPause()
        for _ in 0..<30 { tick(paused, home) }
        precondition(rowsBeforePause > 0 && paused.rawObservations.count == rowsBeforePause)
        print("PASS deliberate rest contributes no observations")

        let recalibrationStore = ReachWorkspaceStore(root: root.appendingPathComponent("recalibration"))
        let recalibration = start(recalibrationStore)
        ready(recalibration.session)
        tick(recalibration.session, recalibration.session.worldPosition(ReachContinuousSweep.start))
        let oldFolder = folder(recalibration, recalibrationStore)
        let oldFrame = recalibration.session.frameID
        recalibration.session.recalibrateSeat()
        try await recalibration.flush().get()
        let archived = try await recalibrationStore.loadSnapshot(oldFolder)
        precondition(archived.raw.workflowStatus == "recalibrated" && archived.raw.frame?.id == oldFrame)
        precondition(!archived.raw.arms[0].observations.isEmpty && recalibration.record?.attemptID != archived.raw.attemptID)
        recognize(recalibration)
        precondition(recalibration.session.frameID != oldFrame && recalibration.session.rawObservations.isEmpty)
        print("PASS recalibration archives the old capture and starts with an independent frame")
    }
}
