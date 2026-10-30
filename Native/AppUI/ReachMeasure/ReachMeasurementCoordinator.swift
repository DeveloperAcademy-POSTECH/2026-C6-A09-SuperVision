import Foundation
import Observation

@MainActor @Observable
final class ReachMeasurementCoordinator {
    let session: ReachSession
    var affectedSide: ReachAffectedSide = .left
    private(set) var record: ReachRawRecord?
    private(set) var result: ReachWorkspaceResult?
    var selectedResultHand: AffectedHand = .left
    var storageMessage = ""
    var needsRunnerRestart = false
    var savedAttempts: [URL] = []
    private let store: ReachWorkspaceStore
    private var saveTail: Task<Void,Never>?
    private var lastCheckpoint = Date.distantPast
    private var worldEpochID = UUID().uuidString
    init(session: ReachSession, store: ReachWorkspaceStore = .init()) {
        self.session = session; self.store = store
        session.onRecalibration = { [weak self] in self?.recalibrate() }
    }
    func begin(demo: Bool) {
        // Conservative registration token per attempt; never reuse a prior space registration.
        worldEpochID = UUID().uuidString
        let now = ISO8601DateFormatter().string(from:Date())
        record = .init(sessionID:UUID().uuidString,attemptID:UUID().uuidString,affectedSide:affectedSide,createdAt:now,updatedAt:now,
            isSynthetic:demo,workflowStatus:"inProgress",frame:nil,
            arms:AffectedHand.allCases.map { .init(hand:$0,workflowStatus:$0 == .left ? "inProgress":"notStarted",observations:[],events:[],report:nil) })
        result = nil; selectedResultHand = .left
        session.hand = .left; session.prepare(demo:demo)
    }
    func capture() {
        guard var raw = record, raw.workflowStatus == "inProgress" else { return }
        if raw.frame == nil, let frame = session.measurementFrame(worldEpochID:worldEpochID) { raw.frame = frame }
        guard let index = raw.arms.firstIndex(where: { $0.hand == session.hand }) else { return }
        raw.arms[index].observations = session.rawObservations
        raw.arms[index].events = session.recordedEvents
        raw.arms[index].report = session.report
        raw.arms[index].workflowStatus = session.report.map { $0.completed ? "completed":"interrupted" } ?? (session.phase == .failed ? "failed":"inProgress")
        raw.updatedAt = ISO8601DateFormatter().string(from:Date())
        record = raw
    }
    // Called only after the old sensor runner has finished and tracker.stop() has run.
    func completeArmOrSession() -> Bool {
        capture()
        guard var raw = record, raw.workflowStatus == "inProgress" else { return false }
        if session.hand == .left, session.report?.completed == true, let frame = raw.frame {
            checkpoint()
            raw.arms[1].workflowStatus = "inProgress"; record = raw
            let demo = session.isDemo
            session.hand = .right; session.prepare(demo:demo); session.useReference(frame)
            return true
        }
        raw.workflowStatus = session.phase == .failed ? "failed" : (raw.arms.allSatisfy { $0.workflowStatus == "completed" } ? "completed":"interrupted")
        record = raw
        result = try? ReachWorkspaceBuilder.build(raw)
        selectedResultHand = raw.arms.first(where: { $0.report != nil })?.hand ?? .left
        checkpoint()
        return false
    }
    func periodicCheckpoint() {
        guard record?.workflowStatus == "inProgress", Date().timeIntervalSince(lastCheckpoint)>=2 else { return }
        capture(); checkpoint()
    }
    func checkpoint() {
        guard let raw = record else { return }
        lastCheckpoint = Date()
        let previous = saveTail
        saveTail = Task {
            await previous?.value
            do { try await store.save(raw); storageMessage = "측정 데이터 저장됨" }
            catch { storageMessage = "저장 실패: \(error.localizedDescription)" }
        }
    }
    func recalibrate() {
        capture()
        if var raw = record {
            raw.workflowStatus = "recalibrated"
            raw.updatedAt = ISO8601DateFormatter().string(from:Date())
            record = raw; checkpoint()
            let oldSession = raw.sessionID, side = raw.affectedSide, demo = raw.isSynthetic
            affectedSide = side; begin(demo:demo)
            record?.sessionID = oldSession
            needsRunnerRestart = true
        } else { session.prepare(demo:session.isDemo) }
    }
    func flush() async { await saveTail?.value }
    func refreshSaved() async {
        do { savedAttempts = try await store.list() }
        catch { storageMessage = "저장 목록 오류: \(error.localizedDescription)" }
    }
    func load(_ url: URL) async {
        guard !session.active, !session.spaceIsOpen else { return }
        do {
            let (raw,derived) = try await store.load(url)
            record = raw; result = derived; affectedSide = raw.affectedSide
            selectedResultHand = raw.arms.first(where: { $0.report != nil })?.hand ?? .left
            session.phase = .completed
            storageMessage = "저장 결과를 불러왔어요. 새 공간에서 사용하려면 기준 재등록이 필요해요."
        } catch { storageMessage = "불러오기 실패: \(error.localizedDescription)" }
    }
    var selectedReport: ReachReport? { record?.arms.first { $0.hand == selectedResultHand }?.report }
    func reset() { record = nil; result = nil; session.reset() }
}
