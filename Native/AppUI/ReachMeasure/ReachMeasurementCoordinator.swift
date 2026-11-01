import Foundation
import simd
import Observation

@MainActor @Observable
final class ReachMeasurementCoordinator {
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
    private(set) var canResumeSaved = false
    private(set) var requiresReferenceRegistration = false
    var needsRunnerRestart = false
    var savedAttempts: [URL] = []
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
    private var recoveryFrame: ReachFrame?
    var canRetrySave: Bool { !failed.isEmpty && worker == nil }
    var hasUnsavedData: Bool { worker != nil || !pending.isEmpty || !failed.isEmpty }

    init(session: ReachSession, store: ReachWorkspaceStore = .init()) {
        self.session = session; self.store = store
        session.onRecalibration = { [weak self] in self?.recalibrate() }
        session.onMovementCompleted = { [weak self] route in self?.movementCompleted(route) }
        session.onReferenceLocked = { [weak self] in self?.referenceLocked() }
    }
    func begin(demo: Bool) {
        completedRequests.removeAll(); movementSaveRequestCount = 0; savedAttemptID = nil
        worldEpochID = UUID().uuidString
        let now = ISO8601DateFormatter().string(from: Date())
        record = .init(sessionID: UUID().uuidString, attemptID: UUID().uuidString, affectedSide: affectedSide,
            createdAt: now, updatedAt: now, isSynthetic: demo, workflowStatus: "inProgress", frame: nil,
            arms: AffectedHand.allCases.map { .init(hand: $0, workflowStatus: $0 == .left ? "inProgress" : "notStarted", observations: [], events: [], report: nil) })
        result = nil; selectedResultHand = .left; storageState = .idle; storageMessage = ""
        canResumeSaved = false; requiresReferenceRegistration = false; recoveryFrame = nil
        session.hand = .left; session.prepare(demo: demo)
    }
    func capture() {
        guard var raw = record, raw.workflowStatus == "inProgress" else { return }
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
        guard let raw = record, raw.workflowStatus == "inProgress" else { return }
        let key = "\(raw.attemptID)/\(session.hand.rawValue)/\(route.rawValue)"
        guard completedRequests.insert(key).inserted else { return }
        movementSaveRequestCount += 1
        capture()
        guard var snapshot = record else { return }
        let final = snapshot.arms.allSatisfy { $0.workflowStatus == "completed" }
        if final { snapshot.workflowStatus = "completed"; record = snapshot }
        enqueue(snapshot, mode: final ? .final : .checkpoint)
    }
    // The sensor runner must be stopped before switching arms. Final persistence is awaited,
    // but the actor performs computation/IO off the main actor and the UI can show "saving".
    func completeArmOrSession() async -> Result<Bool, Error> {
        guard record?.workflowStatus == "inProgress" || record?.workflowStatus == "completed" else { return .success(false) }
        if session.hand == .left, session.report?.completed == true, let frame = record?.frame {
            record?.arms[1].workflowStatus = "inProgress"
            let demo = session.isDemo
            session.hand = .right; session.prepare(demo: demo); session.useReference(frame)
            return .success(true)
        }
        if record?.workflowStatus == "inProgress" {
            // An explicit stop/recalibration keeps diagnostic data, but recovery only
            // reinstates completed routes. It does not compute a partial workspace.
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
        storageState = .saving; storageMessage = "측정은 기록됐어요 · 파일 저장 중…"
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
                        if let derived = receipt.result { result = derived }
                        storageMessage = request.mode == .final ? "최종 측정 데이터 저장 완료" : "완료한 동작까지 저장됐어요"
                    }
                } catch {
                    latestSaveError = error
                    // A pending newer snapshot supersedes this failure; otherwise retain it.
                    if !pending.contains(where: { $0.raw.attemptID == request.raw.attemptID }) {
                        failed[request.raw.attemptID] = request
                    }
                    storageMessage = "저장 실패: \(error.localizedDescription) · 데이터를 유지하고 있어요. 다시 시도해주세요."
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
        failed.removeAll(); storageState = .saving; storageMessage = "저장을 다시 시도하고 있어요…"
        startWorker()
        return await flush()
    }
    func recalibrate() {
        capture()
        if var raw = record {
            raw.workflowStatus = "recalibrated"
            raw.updatedAt = ISO8601DateFormatter().string(from: Date())
            enqueue(raw, mode: .checkpoint)
            let oldSession = raw.sessionID, side = raw.affectedSide, demo = raw.isSynthetic
            affectedSide = side; begin(demo: demo); record?.sessionID = oldSession
            needsRunnerRestart = true
        } else { session.prepare(demo: session.isDemo) }
    }
    func refreshSaved() async {
        do { savedAttempts = try await store.list() }
        catch { storageMessage = "저장 목록 오류: \(error.localizedDescription)" }
    }
    func load(_ url: URL) async {
        guard !session.active, !session.spaceIsOpen, !hasUnsavedData else { return }
        do {
            let snapshot = try await store.loadSnapshot(url)
            record = snapshot.raw; result = snapshot.result; affectedSide = snapshot.raw.affectedSide
            selectedResultHand = snapshot.raw.arms.first(where: { $0.report != nil })?.hand ?? .left
            canResumeSaved = snapshot.mode == .checkpoint && snapshot.raw.frame != nil &&
                snapshot.raw.arms.contains { ReachSession.completedRouteCount($0.report) < ReachRoute.allCases.count }
            session.phase = .completed; storageState = .saved
            storageMessage = snapshot.recoveredPrevious ? "직전 정상 저장본을 복원했어요." : "저장 데이터를 불러왔어요."
            if canResumeSaved { storageMessage += " 완료한 동작은 보존하고 진행 중이던 동작은 다시 측정해요. 같은 자리와 자세에서 기준을 다시 확인해야 해요." }
        } catch { storageState = .failed(error.localizedDescription); storageMessage = "불러오기 실패: \(error.localizedDescription)" }
    }
    func prepareRecovery() throws {
        guard canResumeSaved, var raw = record, let frame = raw.frame, !hasUnsavedData else { throw ReachDataError.registrationRequired }
        // An interrupted diagnostic snapshot can contain an unfinished route. Never restore it.
        for i in raw.arms.indices { raw.arms[i] = ReachSession.completedArm(raw.arms[i]) }
        guard let arm = raw.arms.first(where: { ReachSession.completedRouteCount($0.report) < ReachRoute.allCases.count }) else { throw ReachDataError.invalid("no remaining movement") }
        raw.workflowStatus = "inProgress"; record = raw; result = nil; recoveryFrame = frame
        worldEpochID = UUID().uuidString; requiresReferenceRegistration = true; canResumeSaved = false
        session.hand = arm.hand; session.restoreCompleted(arm, demo: raw.isSynthetic)
        storageState = .idle
        storageMessage = "복구 준비: 이전과 같은 자리·머리 방향을 확인한 뒤 기준을 고정해주세요. 위치를 맞출 수 없다면 처음부터 측정해주세요."
    }
    func recoveryOpeningFailed(_ message: String) {
        canResumeSaved = true; session.phase = .completed; storageMessage = message
    }
    private func referenceLocked() {
        guard let fresh = session.measurementFrame(worldEpochID: worldEpochID) else { return }
        if let old = recoveryFrame {
            // Explicit manual re-registration only; never reuse an old world transform silently.
            var registered = fresh; registered.id = old.id
            record?.frame = registered
            for index in record?.arms.indices ?? 0..<0 {
                if var report = record?.arms[index].report {
                    if let initial = report.initialHandWorld {
                        let m = old.canonicalWorldFromMeasurement, d = initial.vector - SIMD3<Float>(m[12],m[13],m[14])
                        let local = SIMD3<Float>(simd_dot(d,[m[0],m[1],m[2]]),d.y,simd_dot(d,[m[8],m[9],m[10]]))
                        report.initialHandWorld = Position3D(session.worldPosition(local))
                    }
                    report.baselineWorld = Position3D(session.baseline); report.baselineHeadWorld = report.baselineWorld
                    report.rightWorld = Position3D(session.right); report.forwardWorld = Position3D(session.forward)
                    record?.arms[index].report = report
                }
            }
            session.useRecoveryReference(registered, initialHand: record?.arms.first(where: { $0.hand == session.hand })?.report?.initialHandWorld)
            requiresReferenceRegistration = false; recoveryFrame = nil
        } else { record?.frame = fresh }
    }
    var selectedReport: ReachReport? { record?.arms.first { $0.hand == selectedResultHand }?.report }
    func reset() {
        guard !hasUnsavedData else { storageMessage = "저장 중이거나 실패한 데이터가 있어요. 저장을 완료한 뒤 처음으로 돌아가주세요."; return }
        record = nil; result = nil; canResumeSaved = false; requiresReferenceRegistration = false; recoveryFrame = nil
        storageState = .idle; storageMessage = ""; session.reset()
    }
}
