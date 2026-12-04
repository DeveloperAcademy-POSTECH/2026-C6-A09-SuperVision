import Foundation
import simd
import Observation

@MainActor @Observable
final class ReachMeasurementCoordinator {
    enum ProtocolStage {
        case recognizingBothHands, recognitionComplete, affected
    }
    // Changes only for an explicit fresh measurement entry, never during startup phases.
    private(set) var entryRequestID = UUID()
    private(set) var protocolStage: ProtocolStage = .affected
    private(set) var recognizedHands: [AffectedHand: ReachHandObservation] = [:]
    private var pendingBilateralFrame: ReachFrame?
    private(set) var recognitionTime = 0.0
    static let recognitionHoldSeconds: Double = 1
    private let bothHandsRecognitionHoldSeconds = ReachMeasurementCoordinator.recognitionHoldSeconds
    private var bothHandsValidSince: Double?
    private var previousRecognitionTimes: [AffectedHand:Double] = [:]
    private var lastValidRecognitionTime: Double?
    private func resetRecognitionHold() {
        bothHandsValidSince = nil; previousRecognitionTimes = [:]; lastValidRecognitionTime = nil
    }
    enum StorageState: Equatable { case idle, saving, saved, failed(String) }
    private struct SaveRequest {
        let id = UUID()
        let raw: ReachRawRecord
        let mode: ReachWorkspaceStore.SaveMode
    }
    let session: ReachSession
    private(set) var record: ReachRawRecord?
    private(set) var result: ReachWorkspaceResult?
    var selectedResultHand: AffectedHand = .left
    var storageMessage = ""
    private(set) var storageState: StorageState = .idle
    // Saved records are read-only history; never use them as a live measurement.
    private(set) var isViewingSavedRecord = false
    private(set) var savedRecordCommitVerified = true
    var automaticGameLaunchError: String?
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

    var isCompletingLiveBilateralMeasurement: Bool {
        session.phase == .completed && !isViewingSavedRecord &&
            record?.measurementProtocol == .bilateralContinuousV1 && record?.requiredArmsCompleted == true
    }

    var completedBilateralResult: ReachWorkspaceResult? {
        guard isCompletingLiveBilateralMeasurement, savedRecordCommitVerified, !hasUnsavedData,
              let result, result.workflowStatus == "completed", result.attemptID == record?.attemptID else { return nil }
        return result
    }

    init(session: ReachSession, store: ReachWorkspaceStore = .init()) {
        self.session = session; self.store = store
        session.onRecalibration = { [weak self] in self?.recalibrate() }
        session.onMovementCompleted = { [weak self] route in self?.movementCompleted(route) }
        session.onSweepInterrupted = { [weak self] in self?.restartInterruptedSweep() }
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

    func beginContinuousBilateralRecognition(demo: Bool) {
        completedRequests.removeAll(); movementSaveRequestCount = 0; savedAttemptID = nil
        worldEpochID = UUID().uuidString
        let timestamp = ISO8601DateFormatter().string(from: Date())
        record = .init(schemaVersion: 4, measurementProtocol: .bilateralContinuousV1,
            sessionID: UUID().uuidString, attemptID: UUID().uuidString, affectedSide: nil,
            createdAt: timestamp, updatedAt: timestamp, isSynthetic: demo,
            workflowStatus: "inProgress", frame: nil,
            arms: AffectedHand.allCases.map {
                .init(hand: $0, workflowStatus: "notStarted", observations: [], events: [], report: nil)
            })
        result = nil; automaticGameLaunchError = nil; selectedResultHand = .left; storageState = .idle; storageMessage = ""
        isViewingSavedRecord = false; savedRecordCommitVerified = true
        pendingBilateralFrame = nil; recognizedHands = [:]; resetRecognitionHold()
        protocolStage = .recognizingBothHands
        session.hand = .left
        session.prepare(demo: demo)
        session.waitingForBothHands = true
    }

    func startContinuousMeasurement() {
        guard protocolStage == .recognitionComplete, session.active, session.spaceIsOpen,
              let frame = pendingBilateralFrame,
              let index = record?.arms.firstIndex(where: { $0.hand == .left }) else { return }
        pendingBilateralFrame = nil
        protocolStage = .affected
        record?.frame = frame
        record?.arms[index].workflowStatus = "inProgress"
        prepareContinuousArm(.left, frame: frame)
    }

    private func prepareContinuousArm(_ hand: AffectedHand, frame: ReachFrame) {
        session.waitingForBothHands = false
        session.hand = hand
        session.prepare(demo: session.isDemo)
        session.useReference(frame)
        needsRunnerRestart = true
        session.requestSpatialGuidance()
    }

    private func restartInterruptedSweep() {
        let hand = session.hand
        guard !isViewingSavedRecord, session.spaceIsOpen, session.phase == .measuring,
              var raw = record, raw.measurementProtocol == .bilateralContinuousV1,
              raw.workflowStatus == "inProgress", let frame = raw.frame,
              let index = raw.arms.firstIndex(where: { $0.hand == hand && $0.workflowStatus == "inProgress" }) else { return }
        raw.arms[index] = .init(hand: hand, workflowStatus: "inProgress", observations: [], events: [], report: nil)
        record = raw
        prepareContinuousArm(hand, frame: frame)
        session.announceSweepRetry()
    }

    var bilateralReachCaptured: Bool {
        pendingBilateralFrame != nil
    }
    func observeHands(_ hands: [AffectedHand: ReachHandObservation], now: Double, head: simd_float4x4? = nil) {
        recognizedHands = hands; recognitionTime = now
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
        if session.isUserPaused { resetRecognitionHold(); return }
        guard protocolStage == .recognizingBothHands, session.active, session.spaceIsOpen,
              AffectedHand.allCases.allSatisfy({ handIsValid($0) }) else { resetRecognitionHold(); return }
        if session.phase == .positioning {
            session.confirmRecognitionReference(head)
        }
        guard session.phase != .positioning else { return }
        guard let frame = session.measurementFrame(worldEpochID: worldEpochID) else { return }
        let pose = AffectedHand.allCases.compactMap { hand -> ReachRecognizedHand? in
            guard let value = hands[hand], let point = value.position, let time = value.time else { return nil }
            return .init(hand:hand,position:Position3D(session.headLocalPosition(point)),sourceTime:time,tracking:value.tracking)
        }
        guard (try? frame.validate()) != nil, pose.count == 2, pose.allSatisfy({ $0.position.z < 0 }),
              let left = pose.first(where: { $0.hand == .left }),
              let right = pose.first(where: { $0.hand == .right }),
              left.position.x < right.position.x else {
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
        pendingBilateralFrame = frame
        protocolStage = .recognitionComplete
        resetRecognitionHold()
    }

    func handIsValid(_ hand: AffectedHand) -> Bool {
        recognizedHands[hand]?.isValid(now:recognitionTime,maximumAge:session.configuration.staleSeconds) == true
    }
    func capture() {
        guard !isViewingSavedRecord, var raw = record, raw.workflowStatus == "inProgress" else { return }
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
        if protocolStage != .affected {
            pendingBilateralFrame = nil
            record = nil
            return .success(false)
        }
        if record?.measurementProtocol == .bilateralContinuousV1, session.hand == .left,
           session.report?.completed == true, session.spaceIsOpen, let frame = record?.frame {
            record?.arms[1].workflowStatus = "inProgress"
            prepareContinuousArm(.right, frame: frame)
            return .success(true)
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
        storageState = .saving; storageMessage = DynoLanguage.localized("측정은 기록됐어요 · 파일 저장 중…")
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
                            record?.affectedSide = derived.affectedSide
                            result = derived
                        }
                        storageMessage = request.mode == .final ? DynoLanguage.localized("최종 측정 데이터 저장 완료") : DynoLanguage.localized("완료한 동작까지 저장됐어요")
                    }
                } catch {
                    latestSaveError = error
                    // A pending newer snapshot supersedes this failure; otherwise retain it.
                    if !pending.contains(where: { $0.raw.attemptID == request.raw.attemptID }) {
                        failed[request.raw.attemptID] = request
                    }
                    storageMessage = DynoLanguage.formatted("저장 실패: %1$@ · 데이터를 유지하고 있어요. 다시 시도해주세요.", "\(error.localizedDescription)")
                }
            }
            worker = nil
            storageState = failed.isEmpty ? (savedAttemptID == record?.attemptID && savedAttemptID != nil ? .saved : .idle) : .failed(storageMessage)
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
        failed.removeAll(); storageState = .saving; storageMessage = DynoLanguage.localized("저장을 다시 시도하고 있어요…")
        startWorker()
        return await flush()
    }
    func recalibrate() {
        guard !isViewingSavedRecord else { return }
        if protocolStage == .affected {
            capture()
            if var old = record, old.workflowStatus == "inProgress" {
                old.workflowStatus = "recalibrated"
                enqueue(old, mode: .checkpoint)
            }
        }
        beginContinuousBilateralRecognition(demo: session.isDemo)
        needsRunnerRestart = true
    }
    func refreshSaved() async {
        do { savedAttempts = try await store.listEntries() }
        catch { storageMessage = DynoLanguage.formatted("저장 목록 오류: %1$@", "\(error.localizedDescription)") }
    }
    func load(_ url: URL) async {
        guard !session.active, !session.spaceIsOpen, !hasUnsavedData else { return }
        do {
            let snapshot = try await store.loadSnapshot(url)
            protocolStage = .affected; session.waitingForBothHands = false
            record = snapshot.raw
            // An intact revision without a trustworthy pointer may be an uncommitted orphan.
            // Keep its raw/report for history, but do not publish it as a final Unity result.
            result = snapshot.commitVerified ? snapshot.result : nil
            selectedResultHand = snapshot.raw.arms.first(where: { $0.report != nil })?.hand ?? snapshot.raw.affectedSide?.hand ?? .left
            isViewingSavedRecord = true; savedRecordCommitVerified = snapshot.commitVerified
            session.reset(); session.phase = .completed
            storageState = snapshot.commitVerified ? .saved : .idle
            storageMessage = snapshot.commitVerified
                ? (snapshot.recoveredPrevious ? DynoLanguage.localized("직전 정상 저장본을 불러왔어요.") : DynoLanguage.localized("저장 데이터를 불러왔어요."))
                : DynoLanguage.localized("파일은 확인했지만 저장 완료 여부를 확인할 수 없는 기록이에요. 최종 배치 결과로 사용하지 않아요.")
            if snapshot.mode == .checkpoint {
                storageMessage += DynoLanguage.localized(" 중간 기록은 조회만 가능해요. 새 측정은 처음부터 시작해요.")
            }
        } catch { storageState = .failed(error.localizedDescription); storageMessage = DynoLanguage.formatted("불러오기 실패: %1$@", "\(error.localizedDescription)") }
    }
    private func referenceLocked() {
        guard !isViewingSavedRecord, let fresh = session.measurementFrame(worldEpochID: worldEpochID) else { return }
        record?.frame = fresh
    }
    var selectedReport: ReachReport? { record?.arms.first { $0.hand == selectedResultHand }?.report }
    func reset(prepareNewEntry: Bool = true) {
        guard !hasUnsavedData else { storageMessage = DynoLanguage.localized("저장 중이거나 실패한 데이터가 있어요. 저장을 완료한 뒤 처음으로 돌아가주세요."); return }
        protocolStage = .affected; session.waitingForBothHands = false; pendingBilateralFrame = nil; recognizedHands = [:]
        record = nil; result = nil; automaticGameLaunchError = nil; isViewingSavedRecord = false; savedRecordCommitVerified = true
        storageState = .idle; storageMessage = ""; session.reset()
        if prepareNewEntry { entryRequestID = UUID() }
    }
}
