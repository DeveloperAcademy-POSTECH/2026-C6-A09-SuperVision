import Foundation
import simd
import Observation

@MainActor @Observable
final class ReachMeasurementCoordinator {
    enum ProtocolStage { case choosingAffectedSide, recognizingBothHands, recognitionComplete, affected }
    // Changes only for an explicit fresh measurement entry, never during startup phases.
    private(set) var entryRequestID = UUID()
    private(set) var protocolStage: ProtocolStage = .affected
    private(set) var recognizedHands: [AffectedHand: ReachHandObservation] = [:]
    private var choosesSideAfterBothHands = false
    private var pendingBilateralReach: ReachForwardReachMeasurement?
    var selectedAffectedHand: AffectedHand?
    private(set) var recognitionTime = 0.0
    // Runtime requests a short continuous both-hands acquisition. Legacy isolated
    // callers can retain single-pose capture without changing stored data semantics.
    static let recognitionHoldSeconds: Double = 1
    var bothHandsRecognitionHoldSeconds: Double = 0
    private var bothHandsValidSince: Double?
    private var previousRecognitionTimes: [AffectedHand:Double] = [:]
    private var lastValidRecognitionTime: Double?
    private func resetRecognitionHold() {
        bothHandsValidSince = nil; previousRecognitionTimes = [:]; lastValidRecognitionTime = nil
    }
    private(set) var forwardReach: ReachForwardReachMeasurement?
    private(set) var unaffectedRecord: ReachRawRecord?
    private(set) var unaffectedResult: ReachWorkspaceResult?
    var affectedHand: AffectedHand { affectedSide == .left ? .left : .right }
    var unaffectedHand: AffectedHand { affectedSide == .left ? .right : .left }
    enum StorageState: Equatable { case idle, saving, saved, failed(String) }
    private struct SaveRequest {
        let id = UUID()
        let raw: ReachRawRecord
        let mode: ReachWorkspaceStore.SaveMode
    }
    let session: ReachSession
    var affectedSide: ReachAffectedSide = .left
    private(set) var record: ReachRawRecord?
    private(set) var result: ReachWorkspaceResult?
    var selectedResultHand: AffectedHand = .left
    var storageMessage = ""
    private(set) var storageState: StorageState = .idle
    // Saved records are read-only history; never use them as a live measurement.
    private(set) var isViewingSavedRecord = false
    private(set) var savedRecordCommitVerified = true
    var needsRunnerRestart = false
    var savedAttempts: [ReachWorkspaceStore.Listing] = []
    private let store: ReachWorkspaceStore
    private var worker: Task<Void, Never>?
    private var pending: [SaveRequest] = []
    // Keep failed snapshots, including archived attempts, until an explicit retry succeeds.
    private var failed: [String: SaveRequest] = [:]
    private var savedAttemptID: String?
    private(set) var movementSaveRequestCount = 0
    private var latestSaveError: Error?
    private var completedRequests = Set<String>()
    private var worldEpochID = UUID().uuidString
    var currentWorldEpochID: String { worldEpochID }
    var canRetrySave: Bool { !failed.isEmpty && worker == nil }
    var hasUnsavedData: Bool { worker != nil || !pending.isEmpty || !failed.isEmpty }

    init(session: ReachSession, store: ReachWorkspaceStore = .init()) {
        self.session = session; self.store = store
        session.onRecalibration = { [weak self] in self?.recalibrate() }
        session.onMovementCompleted = { [weak self] route in self?.movementCompleted(route) }
        session.onReferenceLocked = { [weak self] in self?.referenceLocked() }
        session.onRecognitionTick = { [weak self] now, head in
            guard let self, self.session.isDemo else { return }
            var valid = HandTrackingState(providerRunning:true,handTracked:true,skeletonAvailable:true,wristTracked:true,middleFingerKnuckleTracked:true)
            valid.positionSource = "trackedPalmCenter"
            valid.trackedKnuckleCount = 3
            valid.positionEstimated = false
            self.observeHands(Dictionary(uniqueKeysWithValues: AffectedHand.allCases.map {
                ($0, ReachHandObservation(position:[$0.sign*0.12,1.23,-0.65],time:now,tracking:valid))
            }), now:now, head:head)
        }
    }
    func begin(demo: Bool) {
        protocolStage = .affected; session.waitingForBothHands = false; forwardReach = nil
        unaffectedRecord = nil; unaffectedResult = nil
        let measuredHand: AffectedHand = affectedSide == .left ? .left : .right
        completedRequests.removeAll(); movementSaveRequestCount = 0; savedAttemptID = nil
        worldEpochID = UUID().uuidString
        let now = ISO8601DateFormatter().string(from: Date())
        record = .init(schemaVersion: 2, measurementProtocol: .affectedThreePlaneV1, sessionID: UUID().uuidString, attemptID: UUID().uuidString, affectedSide: affectedSide,
            createdAt: now, updatedAt: now, isSynthetic: demo, workflowStatus: "inProgress", frame: nil,
            arms: AffectedHand.allCases.map { .init(hand: $0, workflowStatus: $0 == measuredHand ? "inProgress" : "notStarted", observations: [], events: [], report: nil) })
        result = nil; selectedResultHand = measuredHand; storageState = .idle; storageMessage = ""
        isViewingSavedRecord = false; savedRecordCommitVerified = true
        session.hand = measuredHand; session.prepare(demo: demo)
    }
    // Legacy simultaneous recognition API retained for older callers and compatibility tests.
    func beginWithUnaffected(demo: Bool) {
        choosesSideAfterBothHands = false
        begin(demo: demo)
        startRecognition(demo: demo)
    }
    func beginBilateralRecognitionThenSelection(demo: Bool) {
        beginWithUnaffected(demo: demo)
        choosesSideAfterBothHands = true
        bothHandsRecognitionHoldSeconds = max(Self.recognitionHoldSeconds,bothHandsRecognitionHoldSeconds)
    }
    var bilateralReachCaptured: Bool { pendingBilateralReach != nil }
    func confirmAffectedSelection() {
        guard protocolStage == .choosingAffectedSide, session.active, session.spaceIsOpen,
              let hand = selectedAffectedHand, var captured = pendingBilateralReach,
              let healthy = captured.recognitionHands.first(where: { $0.hand != hand }) else { return }
        affectedSide = hand == .left ? .left : .right
        captured.hand = healthy.hand; captured.position = healthy.position
        captured.forwardDistance = -healthy.position.z
        captured.headToHandDistance = simd_length(healthy.position.vector)
        guard (try? captured.validate()) != nil else { return }
        record?.affectedSide = affectedSide; selectedResultHand = healthy.hand
        record?.arms = AffectedHand.allCases.map { .init(hand:$0,workflowStatus:$0 == healthy.hand ? "completed":"notStarted",observations:[],events:[],report:nil) }
        forwardReach = captured; record?.forwardReach = captured; record?.frame = captured.frame
        record?.workflowStatus = "completed"; record?.updatedAt = ISO8601DateFormatter().string(from:Date())
        protocolStage = .recognitionComplete; pendingBilateralReach = nil
        if let raw = record { unaffectedRecord = raw; enqueue(raw,mode:.final) }
    }
    private func startRecognition(demo: Bool) {
        let groupID = record?.sessionID ?? UUID().uuidString
        worldEpochID = UUID().uuidString
        completedRequests.removeAll(); movementSaveRequestCount = 0; savedAttemptID = nil
        let now = ISO8601DateFormatter().string(from:Date())
        record = .init(schemaVersion:3,measurementProtocol:.unaffectedForwardKinematicsV1,kinematicParameters:.init(),
            sessionID:groupID,attemptID:UUID().uuidString,affectedSide:affectedSide,createdAt:now,updatedAt:now,isSynthetic:demo,
            workflowStatus:"inProgress",frame:nil,arms:AffectedHand.allCases.map { .init(hand:$0,workflowStatus:$0 == unaffectedHand ? "inProgress":"notStarted",observations:[],events:[],report:nil) })
        unaffectedRecord = nil; unaffectedResult = nil; result = nil
        storageState = .idle; storageMessage = ""; selectedResultHand = unaffectedHand
        forwardReach = nil; pendingBilateralReach = nil; selectedAffectedHand = nil; recognizedHands = [:]; resetRecognitionHold()
        protocolStage = .recognizingBothHands
        session.hand = unaffectedHand; session.prepare(demo: demo); session.waitingForBothHands = true
    }
    func observeHands(_ hands: [AffectedHand: ReachHandObservation], now: Double, head: simd_float4x4? = nil) {
        recognizedHands = hands; recognitionTime = now
        if session.usesHeadFixedROM {
            // Use level forward depth, so looking down cannot turn a lap pose into a reach.
            guard let head else { recognizedHands = [:]; resetRecognitionHold(); return }
            let forward = -SIMD2(head.columns.2.x, head.columns.2.z)
            guard simd_length(forward) > 0.1 else { recognizedHands = [:]; resetRecognitionHold(); return }
            let heading = simd_normalize(forward)
            recognizedHands = hands.filter { _, observation in
                guard observation.tracking.isDirectGuidancePoint,
                      let palm = observation.position, ReachSession.isHandVisible(palm, from: head) else { return false }
                let offset = SIMD2(palm.x - head.columns.3.x, palm.z - head.columns.3.z)
                return simd_dot(offset, heading) >= 0.32 && palm.y - head.columns.3.y >= ReachSession.lowestReadyPalmHeight
            }
        }
        if choosesSideAfterBothHands && session.isUserPaused { resetRecognitionHold(); return }
        guard protocolStage == .recognizingBothHands, session.active, session.spaceIsOpen,
              AffectedHand.allCases.allSatisfy({ handIsValid($0) }) else { resetRecognitionHold(); return }
        if session.phase == .positioning {
            if let head { session.confirmRecognitionReference(head) } else { session.confirmSeatReference() }
        }
        guard session.phase != .positioning else { return }
        guard let frame = session.measurementFrame(worldEpochID: worldEpochID),
              let selected = hands[unaffectedHand]?.position else { return }
        let position = session.headLocalPosition(selected)
        let pose = AffectedHand.allCases.compactMap { hand -> ReachRecognizedHand? in
            guard let value = hands[hand], let point = value.position, let time = value.time else { return nil }
            return .init(hand:hand,position:Position3D(session.headLocalPosition(point)),sourceTime:time,tracking:value.tracking)
        }
        let measurement = ReachForwardReachMeasurement(hand:unaffectedHand,position:Position3D(position),forwardDistance:-position.z,
            headToHandDistance:simd_length(position),frame:frame,capturedAt:ISO8601DateFormatter().string(from:Date()),
            monotonicTime:now,maximumSourceAge:session.configuration.staleSeconds,recognitionHands:pose)
        guard (try? measurement.validate()) != nil else {
            resetRecognitionHold()
            return
        }
        if bothHandsRecognitionHoldSeconds > 0 {
            if let previous = lastValidRecognitionTime, now-previous > session.configuration.staleSeconds { resetRecognitionHold() }
            // Repeated cached samples cannot satisfy the continuous recognition window.
            if !previousRecognitionTimes.isEmpty && !AffectedHand.allCases.allSatisfy({ hand in
                guard let time = hands[hand]?.time, let previous = previousRecognitionTimes[hand] else { return false }
                return time > previous
            }) { return }
            previousRecognitionTimes = Dictionary(uniqueKeysWithValues:pose.map { ($0.hand,$0.sourceTime) })
            lastValidRecognitionTime = now
            if bothHandsValidSince == nil { bothHandsValidSince = now }
            guard now-bothHandsValidSince! >= bothHandsRecognitionHoldSeconds else { return }
        }
        if choosesSideAfterBothHands {
            pendingBilateralReach = measurement
            protocolStage = .choosingAffectedSide
            resetRecognitionHold()
            return
        }
        forwardReach = measurement; protocolStage = .recognitionComplete
        // Keep the sensor session gated: no healthy-arm trajectory or repeated movement.
        record?.forwardReach = measurement; record?.frame = measurement.frame
        record?.workflowStatus = "completed"; record?.updatedAt = measurement.capturedAt
        if let index = record?.arms.firstIndex(where: { $0.hand == measurement.hand }) { record?.arms[index].workflowStatus = "completed" }
        if let raw = record { unaffectedRecord = raw; enqueue(raw,mode:.final) }
    }
    private func startAffected(after measurement: ReachForwardReachMeasurement) {
        let demo = session.isDemo, epoch = worldEpochID, previous = record, stored = unaffectedResult
        begin(demo:demo); forwardReach = measurement; worldEpochID = epoch
        record?.sessionID = previous?.sessionID ?? record!.sessionID
        unaffectedRecord = previous; unaffectedResult = stored
        record?.frame = measurement.frame; session.useReference(measurement.frame)
        needsRunnerRestart = true
    }
    func handIsValid(_ hand: AffectedHand) -> Bool {
        recognizedHands[hand]?.isValid(now:recognitionTime,maximumAge:session.configuration.staleSeconds) == true
    }
    func capture() {
        guard !isViewingSavedRecord, var raw = record, raw.workflowStatus == "inProgress" else { return }
        if raw.measurementProtocol == .unaffectedForwardKinematicsV1 { return }
        if raw.frame == nil, let frame = session.measurementFrame(worldEpochID: worldEpochID) { raw.frame = frame }
        guard let index = raw.arms.firstIndex(where: { $0.hand == session.hand }) else { return }
        raw.arms[index].observations = session.rawObservations
        raw.arms[index].events = session.recordedEvents
        raw.arms[index].report = session.report ?? session.progressReport()
        raw.arms[index].workflowStatus = session.report.map { $0.completed ? "completed" : "interrupted" } ??
            (session.phase == .failed ? "failed" : "inProgress")
        raw.updatedAt = ISO8601DateFormatter().string(from: Date())
        record = raw
    }
    private func movementCompleted(_ route: ReachRoute) {
        guard !isViewingSavedRecord, let raw = record, raw.workflowStatus == "inProgress" else { return }
        let key = "\(raw.attemptID)/\(session.hand.rawValue)/\(route.rawValue)"
        guard completedRequests.insert(key).inserted else { return }
        movementSaveRequestCount += 1
        capture()
        guard var snapshot = record else { return }
        let final = snapshot.requiredArmsCompleted
        if final { snapshot.workflowStatus = "completed"; record = snapshot }
        enqueue(snapshot, mode: final ? .final : .checkpoint)
    }
    // The sensor runner must be stopped before finalizing. Final persistence is awaited,
    // but the actor performs computation/IO off the main actor and the UI can show "saving".
    func completeArmOrSession() async -> Result<Bool, Error> {
        guard !isViewingSavedRecord else { return .success(false) }
        if choosesSideAfterBothHands && [.recognizingBothHands,.choosingAffectedSide].contains(protocolStage) {
            // The user opted not to persist a measurement before affected-side confirmation.
            pendingBilateralReach = nil; selectedAffectedHand = nil; record = nil
            return .success(false)
        }
        if protocolStage != .affected {
            if record?.workflowStatus == "inProgress" {
                record?.workflowStatus = session.phase == .failed ? "failed" : "interrupted"
                record?.updatedAt = ISO8601DateFormatter().string(from:Date())
                if let index = record?.arms.firstIndex(where: { $0.hand == unaffectedHand }) { record?.arms[index].workflowStatus = "interrupted" }
                if let raw = record { unaffectedRecord = raw; enqueue(raw,mode:.checkpoint) }
            }
            switch await flush() { case .success: return .success(false); case .failure(let error): return .failure(error) }
        }
        guard record?.workflowStatus == "inProgress" || record?.workflowStatus == "completed" else { return .success(false) }
        if record?.workflowStatus == "inProgress" {
            // A closed space or explicit stop preserves diagnostic data as a checkpoint.
            // This record is history only after restart; no partial workspace is built.
            capture()
            record?.workflowStatus = session.phase == .failed ? "failed" : "interrupted"
            if let raw = record { enqueue(raw, mode: .checkpoint) }
        }
        selectedResultHand = record?.arms.first(where: { $0.report != nil })?.hand ?? .left
        switch await flush() {
        case .success: return .success(false)
        case .failure(let error): return .failure(error)
        }
    }
    private func enqueue(_ raw: ReachRawRecord, mode: ReachWorkspaceStore.SaveMode) {
        // One active write, at most one pending cumulative snapshot per attempt.
        // Coalescing cannot discard completed routes because newer snapshots contain them.
        pending.removeAll { $0.raw.attemptID == raw.attemptID }
        failed.removeValue(forKey: raw.attemptID)
        pending.append(SaveRequest(raw: raw, mode: mode))
        storageState = .saving; storageMessage = dynoText("측정은 기록됐어요 · 파일 저장 중…", "Measurement recorded · Saving…")
        startWorker()
    }
    private func startWorker() {
        guard worker == nil, !pending.isEmpty else { return }
        worker = Task {
            while !pending.isEmpty {
                let request = pending.removeFirst()
                do {
                    let receipt = try await store.save(request.raw, mode: request.mode, requestID: request.id)
                    if record?.attemptID == request.raw.attemptID {
                        savedAttemptID = request.raw.attemptID
                        if let derived = receipt.result {
                            if request.raw.measurementProtocol == .unaffectedForwardKinematicsV1 { unaffectedResult = derived; unaffectedRecord = request.raw }
                            else { result = derived }
                        }
                        storageMessage = request.raw.measurementProtocol == .unaffectedForwardKinematicsV1 && request.mode == .final ? dynoText("건측 모델 기반 추정 공간 저장 완료", "Unaffected-side model estimate saved") : request.mode == .final ? dynoText("최종 측정 데이터 저장 완료", "Final measurement saved") : dynoText("완료한 동작까지 저장됐어요", "Completed movements saved")
                    }
                } catch {
                    latestSaveError = error
                    // A pending newer snapshot supersedes this failure; otherwise retain it.
                    if !pending.contains(where: { $0.raw.attemptID == request.raw.attemptID }) {
                        failed[request.raw.attemptID] = request
                    }
                    storageMessage = dynoText("저장 실패: \(error.localizedDescription) · 데이터를 유지하고 있어요. 다시 시도해주세요.", "Couldn’t save: \(error.localizedDescription) · Your data is still here. Try again.")
                }
            }
            // Presentation time for Figma's recognized hands -> checkmark sequence.
            // Persistence already finished; no synthetic measurements are introduced.
            let feedbackAttempt = record?.attemptID
            if failed.isEmpty, protocolStage == .recognitionComplete, unaffectedResult != nil {
                try? await Task.sleep(for: .milliseconds(1800))
            }
            worker = nil
            storageState = failed.isEmpty ? (savedAttemptID == record?.attemptID && savedAttemptID != nil ? .saved : .idle) : .failed(storageMessage)
            if !Task.isCancelled, feedbackAttempt == record?.attemptID, failed.isEmpty, protocolStage == .recognitionComplete, let measurement = forwardReach,
               unaffectedResult != nil, session.active, session.spaceIsOpen {
                startAffected(after:measurement)
            }
        }
    }
    @discardableResult func flush() async -> Result<Void, Error> {
        while let task = worker { await task.value }
        if !failed.isEmpty { return .failure(latestSaveError ?? ReachDataError.invalid(storageMessage)) }
        return .success(())
    }
    @discardableResult func retrySave() async -> Result<Void, Error> {
        // Do not enqueue the same failed request while a retry is already running.
        if worker != nil { return await flush() }
        guard !failed.isEmpty else { return .success(()) }
        pending.append(contentsOf: failed.values.sorted { $0.raw.attemptID < $1.raw.attemptID })
        failed.removeAll(); storageState = .saving; storageMessage = dynoText("저장을 다시 시도하고 있어요…", "Trying to save again…")
        startWorker()
        return await flush()
    }
    func recalibrate() {
        guard !isViewingSavedRecord else { return }
        if protocolStage != .affected {
            if var old = record, old.workflowStatus == "inProgress" {
                old.workflowStatus = "recalibrated"; old.updatedAt = ISO8601DateFormatter().string(from:Date()); enqueue(old,mode:.checkpoint)
            }
            startRecognition(demo: session.isDemo); needsRunnerRestart = true; return
        }
        capture()
        if var raw = record {
            raw.workflowStatus = "recalibrated"
            raw.updatedAt = ISO8601DateFormatter().string(from: Date())
            enqueue(raw, mode: .checkpoint)
            let oldSession = raw.sessionID, side = raw.affectedSide, demo = raw.isSynthetic
            let healthy = unaffectedRecord, model = unaffectedResult, pose = forwardReach
            affectedSide = side; begin(demo: demo); record?.sessionID = oldSession
            unaffectedRecord = healthy; unaffectedResult = model; forwardReach = pose
            needsRunnerRestart = true
        } else { session.prepare(demo: session.isDemo) }
    }
    func refreshSaved() async {
        do { savedAttempts = try await store.listEntries() }
        catch { storageMessage = dynoText("저장 목록 오류: \(error.localizedDescription)", "Couldn’t open the saved list: \(error.localizedDescription)") }
    }
    func load(_ url: URL) async {
        guard !session.active, !session.spaceIsOpen, !hasUnsavedData else { return }
        do {
            let snapshot = try await store.loadSnapshot(url)
            protocolStage = .affected; session.waitingForBothHands = false
            record = snapshot.raw
            // An intact revision without a trustworthy pointer may be an uncommitted orphan.
            // Keep its raw/report for history, but do not publish it as a final Unity result.
            let healthy = snapshot.raw.measurementProtocol == .unaffectedForwardKinematicsV1
            unaffectedRecord = healthy ? snapshot.raw : nil
            unaffectedResult = healthy && snapshot.commitVerified ? snapshot.result : nil
            forwardReach = healthy ? snapshot.raw.forwardReach : nil
            result = !healthy && snapshot.commitVerified ? snapshot.result : nil
            affectedSide = snapshot.raw.affectedSide
            selectedResultHand = snapshot.raw.arms.first(where: { $0.report != nil })?.hand ?? (snapshot.raw.affectedSide == .left ? .left : .right)
            isViewingSavedRecord = true; savedRecordCommitVerified = snapshot.commitVerified
            session.reset(); session.phase = .completed
            storageState = snapshot.commitVerified ? .saved : .idle
            storageMessage = snapshot.commitVerified
                ? (snapshot.recoveredPrevious ? dynoText("직전 정상 저장본을 불러왔어요.", "Loaded the last confirmed save.") : dynoText("저장 데이터를 불러왔어요.", "Measurement loaded."))
                : dynoText("파일은 확인했지만 저장 완료 여부를 확인할 수 없는 기록이에요. 최종 배치 결과로 사용하지 않아요.", "This record has no confirmed save and can’t be used for final hold placement.")
            if snapshot.mode == .checkpoint {
                storageMessage += dynoText(" 중간 기록은 조회만 가능해요. 새 측정은 처음부터 시작해요.", " Incomplete records are read-only. New measurements start from the beginning.")
            }
        } catch { storageState = .failed(error.localizedDescription); storageMessage = dynoText("불러오기 실패: \(error.localizedDescription)", "Couldn’t load: \(error.localizedDescription)") }
    }
    private func referenceLocked() {
        guard !isViewingSavedRecord, let fresh = session.measurementFrame(worldEpochID: worldEpochID) else { return }
        record?.frame = fresh
    }
    var selectedReport: ReachReport? { record?.arms.first { $0.hand == selectedResultHand }?.report }
    func reset(prepareNewEntry: Bool = true) {
        guard !hasUnsavedData else { storageMessage = dynoText("저장 중이거나 실패한 데이터가 있어요. 저장을 완료한 뒤 처음으로 돌아가주세요.", "A save is pending or failed. Finish saving before going back."); return }
        protocolStage = .affected; session.waitingForBothHands = false; pendingBilateralReach = nil; selectedAffectedHand = nil; recognizedHands = [:]; forwardReach = nil; unaffectedRecord = nil; unaffectedResult = nil
        record = nil; result = nil; isViewingSavedRecord = false; savedRecordCommitVerified = true
        storageState = .idle; storageMessage = ""; session.reset()
        if prepareNewEntry { entryRequestID = UUID() }
    }
}
