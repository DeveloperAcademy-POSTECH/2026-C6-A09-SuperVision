import Foundation
import CryptoKit

enum ReachWorkspaceIO {
    static func encoder() -> JSONEncoder {
        let encoder = JSONEncoder(); encoder.outputFormatting = [.prettyPrinted,.sortedKeys,.withoutEscapingSlashes]; return encoder
    }
    static func validate(_ raw: ReachRawRecord) throws {
        try ReachMeasurementProtocol.validate(version: raw.schemaVersion, identifier: raw.measurementProtocol)
        guard raw.measurementProtocol == .bilateralContinuousV1 || raw.affectedSide != nil else { throw ReachDataError.invalid("affected side") }
        let statuses = ["notStarted","inProgress","completed","interrupted","recalibrated","failed"]
        guard UUID(uuidString:raw.sessionID) != nil, UUID(uuidString:raw.attemptID) != nil,
              ISO8601DateFormatter().date(from:raw.createdAt) != nil, ISO8601DateFormatter().date(from:raw.updatedAt) != nil,
              statuses.contains(raw.workflowStatus), raw.arms.count == 2, Set(raw.arms.map(\.hand)).count == 2 else { throw ReachDataError.invalid("session header / arms") }
        guard raw.workflowStatus != "completed" || raw.requiredArmsCompleted else { throw ReachDataError.invalid("incomplete required arms") }
        try raw.frame?.validate()
        if raw.measurementProtocol == .unaffectedForwardKinematicsV1 {
            try raw.kinematicParameters?.validate()
            if let pose = raw.forwardReach {
                try pose.validate()
                guard pose.hand == raw.requiredHands.first, let frame = raw.frame,
                      try encoder().encode(pose.frame) == encoder().encode(frame), raw.kinematicParameters != nil else {
                    throw ReachDataError.invalid("unaffected recognition frame / hand")
                }
            }
            guard raw.arms.allSatisfy({ $0.observations.isEmpty && $0.events.isEmpty && $0.report == nil }) else {
                throw ReachDataError.invalid("recognition pose cannot contain a trajectory/report")
            }
        } else if raw.forwardReach != nil || raw.kinematicParameters != nil { throw ReachDataError.invalid("kinematics mixed into measured protocol") }
        for arm in raw.arms {
            if !raw.requiredHands.contains(arm.hand) {
                guard arm.workflowStatus == "notStarted", arm.observations.isEmpty, arm.events.isEmpty, arm.report == nil else {
                    throw ReachDataError.invalid("unmeasured arm contains data")
                }
            }
            guard statuses.contains(arm.workflowStatus) else { throw ReachDataError.invalid("arm status") }
            var previous = -1
            var ids = Set<String>()
            for p in arm.observations {
                guard p.hand == arm.hand, p.sequence > previous, ids.insert(p.id).inserted, p.time.isFinite, p.time>=0,
                      p.sourceTimeKnown == (p.sourceTime != nil), p.sourceTime?.isFinite != false, p.segmentID>=0, p.position?.vector.allFinite != false,
                      p.inclusion == "observed" || p.inclusion == "excluded",
                      raw.frame?.id == p.frameID, p.inclusion != "observed" || p.position != nil else { throw ReachDataError.invalid("raw observation") }
                if p.tracking.positionSource == "trackedPalmCenter" || p.jointMethod == "trackedPalmCenter" {
                    let count = p.tracking.trackedKnuckleCount
                    guard p.jointMethod == "trackedPalmCenter", p.tracking.positionSource == p.jointMethod, p.tracking.positionEstimated == false,
                          count.map({ (0...3).contains($0) }) != false,
                          p.inclusion != "observed" || (p.tracking.providerRunning == true && p.tracking.hasKnownMeasurementPosition) else {
                        throw ReachDataError.invalid("tracked palm evidence")
                    }
                }
                if p.jointMethod == "wristReferencedPalm" || p.tracking.positionSource == "wristReferencedPalm" ||
                    p.reason == "wristReferencedPalm" {
                    guard raw.measurementProtocol?.isMeasuredGameProtocol == true, p.inclusion == "excluded",
                          p.jointMethod == p.tracking.positionSource, p.tracking.positionEstimated == true,
                          p.reason != "wristReferencedPalm" || p.isWristReferencedPathPoint else {
                        throw ReachDataError.invalid("wrist-referenced estimate provenance")
                    }
                }
                if let context=p.boundaryContext {
                    guard context.startPosition.vector.allFinite, context.returnRadius.isFinite,context.returnRadius>0 else { throw ReachDataError.invalid("boundary context") }
                }
                previous = p.sequence
            }
            guard arm.events.allSatisfy({ $0.time.isFinite && $0.time>=0 }), arm.report?.hand == nil || arm.report?.hand == arm.hand else { throw ReachDataError.invalid("events / report hand") }
            if arm.workflowStatus == "completed" && raw.measurementProtocol != .unaffectedForwardKinematicsV1 {
                guard arm.report?.completed == true, arm.report?.routes.map(\.route) == (raw.measurementProtocol?.movementRoutes ?? ReachRoute.allCases) else { throw ReachDataError.invalid("completed routes") }
            }
        }
    }
    static func decodeRaw(_ data: Data) throws -> ReachRawRecord {
        let raw = try JSONDecoder().decode(ReachRawRecord.self,from:data); try validate(raw); return raw
    }
    static func decodeResult(_ data: Data) throws -> ReachWorkspaceResult {
        var result = try JSONDecoder().decode(ReachWorkspaceResult.self,from:data)
        try ReachMeasurementProtocol.validate(version: result.schemaVersion, identifier: result.measurementProtocol)
        guard result.measurementProtocol == .bilateralContinuousV1 || result.affectedSide != nil else { throw ReachDataError.invalid("affected side") }
        guard result.arms.count == 2, Set(result.arms.map(\.hand)).count == 2 else { throw ReachDataError.invalid("workspace arms") }
        if let comparison = result.sweepComparison {
            guard result.measurementProtocol == .bilateralContinuousV1, result.workflowStatus == "completed",
                  !result.isSynthetic, comparison.isValid else { throw ReachDataError.invalid("sweep comparison") }
        }
        try result.frame?.validate()
        if result.measurementProtocol == .unaffectedForwardKinematicsV1 {
            if let model = result.modeledReach {
                try model.validate()
                guard model.hand == result.measuredHand, model.frameID == result.frame?.id else { throw ReachDataError.invalid("kinematic frame / hand") }
            }
            guard result.workflowStatus != "completed" || result.modeledReach != nil,
                  result.arms.allSatisfy({ $0.workspace == nil && $0.assumedRegion == nil && $0.boundaryModel == nil && $0.completionReasons.isEmpty }) else {
                throw ReachDataError.invalid("modeled reach cannot contain measured/assumed trajectory geometry")
            }
        } else if result.modeledReach != nil { throw ReachDataError.invalid("kinematics mixed into measured result") }
        for arm in result.arms {
            let requiresBoth = result.measurementProtocol == nil || result.measurementProtocol == .bilateralContinuousV1
            if !requiresBoth && arm.hand != result.measuredHand {
                guard arm.workflowStatus == "notStarted", arm.completionReasons.isEmpty, arm.workspace == nil, arm.assumedRegion == nil, arm.boundaryModel == nil else {
                    throw ReachDataError.invalid("unmeasured arm contains results")
                }
            }
            if result.workflowStatus == "completed" && (requiresBoth || arm.hand == result.measuredHand) {
                guard arm.workflowStatus == "completed", result.measurementProtocol == .unaffectedForwardKinematicsV1 ||
                    arm.completionReasons.map(\.route) == (result.measurementProtocol?.movementRoutes ?? ReachRoute.allCases) else {
                    throw ReachDataError.invalid("incomplete result routes")
                }
            }
            if let assumed=arm.assumedRegion {
                try assumed.validate()
                guard assumed.hand==arm.hand,assumed.frameID==result.frame?.id else { throw ReachDataError.invalid("assumed-region frame / hand") }
            }
            if let boundary=arm.boundaryModel {
                do { try boundary.validate() } catch { throw ReachDataError.invalid("boundary model") }
                guard boundary.hand==arm.hand.rawValue,boundary.frameID==result.frame?.id,arm.assumedRegion != nil else { throw ReachDataError.invalid("boundary-model frame / hand") }
            }
            if let w = arm.workspace {
                try w.parameters.validate()
                guard w.algorithm == "ObservedTrajectoryGraph",w.algorithmVersion == 1,!w.fullVolumeReconstructed,
                      w.hand == arm.hand,w.frameID == result.frame?.id,
                      Set(w.points.map(\.observationID)).count == w.points.count,
                      w.points.allSatisfy({ $0.position.vector.allFinite }),
                      w.cells.allSatisfy({ $0.pointIndices.allSatisfy { w.points.indices.contains($0) } }) else { throw ReachDataError.invalid("workspace geometry") }
                let ids = Set(w.points.map(\.observationID))
                guard w.links.allSatisfy({ ids.contains($0.fromID) && ids.contains($0.toID) && $0.supportIDs.allSatisfy(ids.contains) }) else { throw ReachDataError.invalid("workspace links") }
            }
        }
        let expectedRange = result.derivedReachRange
        if let savedRange = result.reachRange, savedRange != expectedRange {
            throw ReachDataError.invalid("reachRange conflicts with source workspace")
        }
        result.reachRange = expectedRange
        return result
    }
}

// Revision directories hold v1 or v2 raw/results. Only current.json is replaced.
actor ReachWorkspaceStore {
    enum SaveMode: String, Codable { case checkpoint, final, derived }
    struct Pointer: Codable {
        var schemaVersion = 1
        var revision: String
        var previousRevision: String? = nil
    }
    // Sidecar metadata validates the exact bytes of each raw/workspace schema version.
    private struct SnapshotState: Codable {
        var schemaVersion = 1
        var mode: SaveMode
        var rawSHA256: String
        var workspaceSHA256: String
    }
    struct Receipt { var revision: String; var result: ReachWorkspaceResult? }
    struct Snapshot {
        var raw: ReachRawRecord
        var result: ReachWorkspaceResult?
        var mode: SaveMode
        var recoveredPrevious: Bool = false
        // Only an intact pointer (current or named previous) proves a published commit.
        var commitVerified: Bool = true
    }
    struct Listing {
        var folder: URL
        var mode: SaveMode
        var workflowStatus: String
        var measurementProtocol: ReachMeasurementProtocol?
        var commitVerified: Bool
        var label: String {
            if !commitVerified { return DynoLanguage.localized("저장 완료 확인 불가 · 기록") }
            if mode == .checkpoint { return DynoLanguage.localized("중간 기록 · 조회 전용") }
            if measurementProtocol == .unaffectedForwardKinematicsV1 { return workflowStatus == "completed" ? DynoLanguage.localized("건측 모델 추정 결과") : DynoLanguage.localized("건측 인식 중간 기록") }
            return workflowStatus == "completed" ? DynoLanguage.localized("완료 결과") : DynoLanguage.localized("일부 결과 · 조회 전용")
        }
    }
    let root: URL
    private let beforeWrite: (@Sendable () throws -> Void)?
    private var derivedCache: (UUID, ReachWorkspaceResult)?
    private var lastReadableRevision: [String: String] = [:]
    private(set) var workspaceBuildCount = 0
    private(set) var writeCount = 0
    init(root: URL = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0].appendingPathComponent("ReachMeasurements/v1"),
         beforeWrite: (@Sendable () throws -> Void)? = nil) {
        self.root = root; self.beforeWrite = beforeWrite
    }
    // `derived` preserves the old API for explicit legacy/partial result generation.
    // Production checkpoints never use it; protocol completion uses `final`.
    @discardableResult func save(_ raw: ReachRawRecord, assumedParameters: AssumedReachParameters = .init(), mode: SaveMode = .derived, requestID: UUID = UUID()) throws -> Receipt {
        var raw = raw
        if raw.measurementProtocol == .bilateralContinuousV1 { raw.affectedSide = nil }
        try ReachWorkspaceIO.validate(raw)
        if mode == .checkpoint && raw.workflowStatus == "completed" {
            throw ReachDataError.invalid("completed sessions require a final workspace save")
        }
        if mode == .final {
            guard raw.workflowStatus == "completed", raw.requiredArmsCompleted else {
                throw ReachDataError.invalid("final save requires all protocol movements")
            }
        }
        let result: ReachWorkspaceResult
        if mode == .checkpoint { result = Self.deferredResult(raw) }
        else if let cache = derivedCache, cache.0 == requestID { result = cache.1 }
        else {
            workspaceBuildCount += 1
            result = try ReachWorkspaceBuilder.build(raw, assumedParameters: assumedParameters)
            derivedCache = (requestID, result)
        }
        if raw.measurementProtocol == .bilateralContinuousV1 { raw.affectedSide = result.affectedSide }
        // Retain the computed result on IO failure, so retrying the same request does not rebuild.
        try beforeWrite?()
        let rawData = try ReachWorkspaceIO.encoder().encode(raw)
        let resultData = try ReachWorkspaceIO.encoder().encode(result)
        let metadata = SnapshotState(mode: mode, rawSHA256: Self.hash(rawData), workspaceSHA256: Self.hash(resultData))
        let folder = root.appendingPathComponent(raw.attemptID, isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let previous = try? JSONDecoder().decode(Pointer.self, from: Data(contentsOf: folder.appendingPathComponent("current.json")))
        let previousRevision = lastReadableRevision[raw.attemptID] ?? previous?.revision
        let name = UUID().uuidString
        let staging = folder.appendingPathComponent(".pending-" + name, isDirectory: true)
        let revision = folder.appendingPathComponent(name, isDirectory: true)
        try FileManager.default.createDirectory(at: staging, withIntermediateDirectories: true)
        do {
            try rawData.write(to: staging.appendingPathComponent("raw.json"), options: .atomic)
            try resultData.write(to: staging.appendingPathComponent("workspace.json"), options: .atomic)
            try ReachWorkspaceIO.encoder().encode(metadata).write(to: staging.appendingPathComponent("state.json"), options: .atomic)
            try FileManager.default.moveItem(at: staging, to: revision)
            let pointer = Pointer(revision: name, previousRevision: previousRevision)
            try ReachWorkspaceIO.encoder().encode(pointer).write(to: folder.appendingPathComponent("current.json"), options: .atomic)
            lastReadableRevision[raw.attemptID] = name
            writeCount += 1
            // Only delete obsolete revisions after the new pointer is committed.
            let keep = Set([name, previousRevision].compactMap { $0 })
            let revisions = try? FileManager.default.contentsOfDirectory(at: folder, includingPropertiesForKeys: nil)
            for obsolete in revisions ?? [] where UUID(uuidString: obsolete.lastPathComponent) != nil && !keep.contains(obsolete.lastPathComponent) {
                try? FileManager.default.removeItem(at: obsolete)
            }
            if mode != .checkpoint { derivedCache = nil }
            return Receipt(revision: name, result: mode == .checkpoint ? nil : result)
        } catch {
            try? FileManager.default.removeItem(at: staging)
            throw error
        }
    }
    private static func hash(_ data: Data) -> String { SHA256.hash(data: data).map { String(format: "%02x", $0) }.joined() }
    static func deferredResult(_ raw: ReachRawRecord) -> ReachWorkspaceResult {
        ReachWorkspaceResult(schemaVersion: raw.schemaVersion, measurementProtocol: raw.measurementProtocol, sessionID: raw.sessionID, attemptID: raw.attemptID, affectedSide: raw.affectedSide,
            createdAt: raw.createdAt, generatedAt: raw.updatedAt, isSynthetic: raw.isSynthetic,
            workflowStatus: raw.workflowStatus == "completed" ? "inProgress" : raw.workflowStatus, frame: raw.frame,
            arms: raw.arms.map { .init(hand: $0.hand, workflowStatus: $0.workflowStatus,
                completionReasons: $0.report?.routes ?? [], workspace: nil, assumedRegion: nil) })
    }
    // Use exactly the loader's validation/fallback rules. Invalid folders never become entries.
    // Modern snapshots validate hashes without rebuilding geometry; no graph build per listing.
    func listEntries() throws -> [Listing] {
        guard FileManager.default.fileExists(atPath: root.path) else { return [] }
        let folders = try FileManager.default.contentsOfDirectory(at: root, includingPropertiesForKeys: nil)
            .filter { UUID(uuidString: $0.lastPathComponent) != nil }
            .sorted { $0.lastPathComponent < $1.lastPathComponent }
        return folders.compactMap { folder in
            guard let snapshot = try? loadSnapshot(folder) else { return nil }
            return Listing(folder: folder, mode: snapshot.mode, workflowStatus: snapshot.raw.workflowStatus, measurementProtocol: snapshot.raw.measurementProtocol,
                           commitVerified: snapshot.commitVerified)
        }
    }
    func list() throws -> [URL] { try listEntries().map(\.folder) }

    struct PlayableMeasurement: Identifiable {
        var id: String { folder.lastPathComponent }
        let folder: URL
        let createdAt: Date
        let hand: AffectedHand
        var isBilateral = false
        var handLabel: String { isBilateral ? DynoLanguage.localized("양손") : hand.title }
    }

    /// Only committed, real, completed affected-side measurements can start a game.
    /// Reuse snapshot integrity/recovery checks instead of trusting directory names.
    func playableMeasurements() throws -> [PlayableMeasurement] {
        try listEntries().compactMap { entry in
            guard let result = try? loadPlayableMeasurement(entry.folder),
                  let date = ISO8601DateFormatter().date(from: result.createdAt),
                  let hand = result.gameArm?.hand else { return nil }
            return PlayableMeasurement(folder: entry.folder, createdAt: date, hand: hand,
                                       isBilateral: result.measurementProtocol == .bilateralContinuousV1)
        }.sorted { $0.createdAt == $1.createdAt ? $0.id < $1.id : $0.createdAt > $1.createdAt }
    }

    func loadPlayableMeasurement(_ folder: URL) throws -> ReachWorkspaceResult {
        let snapshot = try loadSnapshot(folder)
        guard snapshot.commitVerified, snapshot.mode != .checkpoint,
              !snapshot.raw.isSynthetic, snapshot.raw.requiredArmsCompleted,
              let result = snapshot.result, !result.isSynthetic,
              result.workflowStatus == "completed", result.measurementProtocol?.isMeasuredGameProtocol == true,
              let frame = result.frame, let arm = result.gameArm,
              arm.workflowStatus == "completed", arm.workspace?.frameID == frame.id else {
            throw ReachDataError.invalid("no playable measured workspace")
        }
        let boundary = arm.boundaryModel
        let usable = boundary?.isUsable == true && boundary?.frameID == frame.id && boundary?.hand == arm.hand.rawValue
        guard usable else {
            throw ReachDataError.invalid("no usable measured boundary")
        }
        return result
    }

    struct DeletionResult {
        var deletedIDs: Set<String> = []
        var failedCount = 0
    }

    /// Operate only on the confirmed list, never enumerate or clear the storage root.
    func deleteMeasurements(_ folders: [URL]) -> DeletionResult {
        var result = DeletionResult()
        for folder in Set(folders) {
            do {
                try deleteMeasurement(folder)
                result.deletedIDs.insert(folder.lastPathComponent)
            } catch {
                result.failedCount += 1
            }
        }
        return result
    }

    /// Remove only the explicitly selected attempt and all of its revisions.
    func deleteMeasurement(_ folder: URL) throws {
        guard UUID(uuidString: folder.lastPathComponent) != nil,
              folder.deletingLastPathComponent().standardizedFileURL.path == root.standardizedFileURL.path,
              folder.resolvingSymlinksInPath().deletingLastPathComponent().path == root.resolvingSymlinksInPath().path else {
            throw ReachDataError.invalid("storage location")
        }
        try FileManager.default.removeItem(at: folder)
        lastReadableRevision.removeValue(forKey: folder.lastPathComponent)
        derivedCache = nil
    }
    func load(_ folder: URL) throws -> (ReachRawRecord, ReachWorkspaceResult) {
        let snapshot = try loadSnapshot(folder)
        guard snapshot.commitVerified else { throw ReachDataError.invalid("snapshot commit cannot be verified; history only") }
        return (snapshot.raw, snapshot.result ?? Self.deferredResult(snapshot.raw))
    }
    func loadSnapshot(_ folder: URL) throws -> Snapshot {
        guard folder.deletingLastPathComponent().standardizedFileURL.path == root.standardizedFileURL.path else { throw ReachDataError.invalid("storage location") }
        let pointer: Pointer
        do {
            pointer = try JSONDecoder().decode(Pointer.self, from: Data(contentsOf: folder.appendingPathComponent("current.json")))
            guard pointer.schemaVersion == 1, UUID(uuidString: pointer.revision) != nil else { throw ReachDataError.invalid("revision pointer") }
        } catch {
            let candidates = try FileManager.default.contentsOfDirectory(at: folder, includingPropertiesForKeys: [.creationDateKey])
                .filter { UUID(uuidString: $0.lastPathComponent) != nil }
                .sorted { ((try? $0.resourceValues(forKeys: [.creationDateKey]).creationDate) ?? .distantPast) > ((try? $1.resourceValues(forKeys: [.creationDateKey]).creationDate) ?? .distantPast) }
            for candidate in candidates {
                if var restored = try? readRevision(folder, revision: candidate.lastPathComponent) {
                    restored.commitVerified = false
                    restored.recoveredPrevious = true; return restored
                }
            }
            throw error
        }
        do {
            let snapshot = try readRevision(folder, revision: pointer.revision)
            lastReadableRevision[folder.lastPathComponent] = pointer.revision
            return snapshot
        }
        catch {
            // New pointers name the previous committed revision. Legacy pointers did
            // not; in that case try the other retained revision, excluding .pending.
            let previous: [String]
            if let id = pointer.previousRevision { previous = [id] }
            else {
                previous = (try FileManager.default.contentsOfDirectory(at: folder, includingPropertiesForKeys: nil))
                    .map(\.lastPathComponent).filter { $0 != pointer.revision && UUID(uuidString: $0) != nil }
            }
            for id in previous where UUID(uuidString: id) != nil {
                if var restored = try? readRevision(folder, revision: id) {
                    restored.commitVerified = pointer.previousRevision == id
                    if restored.commitVerified { lastReadableRevision[folder.lastPathComponent] = id }
                    restored.recoveredPrevious = true; return restored
                }
            }
            throw error
        }
    }
    private func readRevision(_ folder: URL, revision: String) throws -> Snapshot {
        let directory = folder.appendingPathComponent(revision)
        let rawData = try Data(contentsOf: directory.appendingPathComponent("raw.json"))
        let resultData = try Data(contentsOf: directory.appendingPathComponent("workspace.json"))
        var raw = try ReachWorkspaceIO.decodeRaw(rawData)
        var result = try ReachWorkspaceIO.decodeResult(resultData)
        guard raw.attemptID == folder.lastPathComponent else { throw ReachDataError.invalid("attempt reference") }
        let stateURL = directory.appendingPathComponent("state.json")
        if FileManager.default.fileExists(atPath: stateURL.path) {
            let metadata = try JSONDecoder().decode(SnapshotState.self, from: Data(contentsOf: stateURL))
            guard metadata.schemaVersion == 1, metadata.rawSHA256 == Self.hash(rawData), metadata.workspaceSHA256 == Self.hash(resultData),
                  raw.sessionID == result.sessionID, raw.attemptID == result.attemptID,
                  raw.schemaVersion == result.schemaVersion, raw.measurementProtocol == result.measurementProtocol,
                  raw.affectedSide == result.affectedSide, raw.workflowStatus == result.workflowStatus else { throw ReachDataError.invalid("snapshot integrity") }
            if let model = result.modeledReach {
                guard model.measurementID == raw.forwardReach?.id,
                      model.calibrationPosition.x == raw.forwardReach?.position.x, model.calibrationPosition.y == raw.forwardReach?.position.y, model.calibrationPosition.z == raw.forwardReach?.position.z,
                      try ReachWorkspaceIO.encoder().encode(model.parameters) == ReachWorkspaceIO.encoder().encode(raw.kinematicParameters) else {
                    throw ReachDataError.invalid("kinematic calibration reference")
                }
            }
            if metadata.mode == .checkpoint {
                guard try ReachWorkspaceIO.encoder().encode(result) == ReachWorkspaceIO.encoder().encode(Self.deferredResult(raw)) else { throw ReachDataError.invalid("checkpoint contains a derived workspace") }
                if raw.measurementProtocol == .bilateralContinuousV1 { raw.affectedSide = nil }
                return Snapshot(raw: raw, result: nil, mode: .checkpoint)
            }
            if metadata.mode == .final {
                guard raw.workflowStatus == "completed", raw.requiredArmsCompleted,
                      result.workflowStatus == "completed" else { throw ReachDataError.invalid("incomplete final snapshot") }
            }
            // Early v4 snapshots saved a default left side. Read their comparison
            // after verifying the original bytes, without rewriting the snapshot.
            if raw.measurementProtocol == .bilateralContinuousV1 {
                let side = result.sweepComparison?.assumedAffectedHand.map(ReachAffectedSide.init)
                raw.affectedSide = side
                result.affectedSide = side
            }
            return Snapshot(raw: raw, result: result, mode: metadata.mode)
        }
        // Old v1 snapshots have no sidecar: retain the original raw/result validation.
        var rebuilt = try ReachWorkspaceBuilder.build(raw, parameters: result.arms.compactMap(\.workspace?.parameters).first ?? .init(),
            assumedParameters: result.arms.compactMap(\.assumedRegion?.parameters).first ?? .init())
        // Files written before boundaryModel existed stay valid; the derived field is additive.
        if result.arms.allSatisfy({ $0.boundaryModel == nil }) {
            for i in rebuilt.arms.indices { rebuilt.arms[i].boundaryModel = nil }
        }
        guard try ReachWorkspaceIO.encoder().encode(rebuilt) == ReachWorkspaceIO.encoder().encode(result) else { throw ReachDataError.invalid("raw/workspace mismatch") }
        return Snapshot(raw: raw, result: result, mode: .derived)
    }
}
