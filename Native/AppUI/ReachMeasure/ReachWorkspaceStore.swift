import Foundation

enum ReachWorkspaceIO {
    static func encoder() -> JSONEncoder {
        let encoder = JSONEncoder(); encoder.outputFormatting = [.prettyPrinted,.sortedKeys,.withoutEscapingSlashes]; return encoder
    }
    static func validate(_ raw: ReachRawRecord) throws {
        guard raw.schemaVersion == 1 else { throw ReachDataError.unsupportedVersion(raw.schemaVersion) }
        let statuses = ["notStarted","inProgress","completed","interrupted","recalibrated","failed"]
        guard UUID(uuidString:raw.sessionID) != nil, UUID(uuidString:raw.attemptID) != nil,
              ISO8601DateFormatter().date(from:raw.createdAt) != nil, ISO8601DateFormatter().date(from:raw.updatedAt) != nil,
              statuses.contains(raw.workflowStatus), raw.arms.count == 2, Set(raw.arms.map(\.hand)).count == 2 else { throw ReachDataError.invalid("session header / arms") }
        try raw.frame?.validate()
        for arm in raw.arms {
            guard statuses.contains(arm.workflowStatus) else { throw ReachDataError.invalid("arm status") }
            var previous = -1
            var ids = Set<String>()
            for p in arm.observations {
                guard p.hand == arm.hand, p.sequence > previous, ids.insert(p.id).inserted, p.time.isFinite, p.time>=0,
                      p.sourceTimeKnown == (p.sourceTime != nil), p.sourceTime?.isFinite != false, p.segmentID>=0, p.position?.vector.allFinite != false,
                      p.inclusion == "observed" || p.inclusion == "excluded",
                      raw.frame?.id == p.frameID, p.inclusion != "observed" || p.position != nil else { throw ReachDataError.invalid("raw observation") }
                if let context=p.boundaryContext {
                    guard context.startPosition.vector.allFinite, context.returnRadius.isFinite,context.returnRadius>0 else { throw ReachDataError.invalid("boundary context") }
                }
                previous = p.sequence
            }
            guard arm.events.allSatisfy({ $0.time.isFinite && $0.time>=0 }), arm.report?.hand == nil || arm.report?.hand == arm.hand else { throw ReachDataError.invalid("events / report hand") }
            if arm.workflowStatus == "completed" {
                guard arm.report?.completed == true, arm.report?.routes.map(\.route) == ReachRoute.allCases else { throw ReachDataError.invalid("completed routes") }
            }
        }
    }
    static func decodeRaw(_ data: Data) throws -> ReachRawRecord {
        let raw = try JSONDecoder().decode(ReachRawRecord.self,from:data); try validate(raw); return raw
    }
    static func decodeResult(_ data: Data) throws -> ReachWorkspaceResult {
        let result = try JSONDecoder().decode(ReachWorkspaceResult.self,from:data)
        guard result.schemaVersion == 1 else { throw ReachDataError.unsupportedVersion(result.schemaVersion) }
        guard result.arms.count == 2, Set(result.arms.map(\.hand)).count == 2 else { throw ReachDataError.invalid("workspace arms") }
        try result.frame?.validate()
        for arm in result.arms {
            if let assumed=arm.assumedRegion {
                try assumed.validate()
                guard assumed.hand==arm.hand,assumed.frameID==result.frame?.id else { throw ReachDataError.invalid("assumed-region frame / hand") }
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
        return result
    }
}

// Serial writer; revision directory + atomic pointer avoids partially paired raw/derived files.
actor ReachWorkspaceStore {
    struct Pointer: Codable { var schemaVersion = 1; var revision: String }
    let root: URL
    init(root: URL = FileManager.default.urls(for:.applicationSupportDirectory,in:.userDomainMask)[0].appendingPathComponent("ReachMeasurements/v1")) { self.root = root }
    func save(_ raw: ReachRawRecord, assumedParameters: AssumedReachParameters = .init()) throws {
        try ReachWorkspaceIO.validate(raw)
        let result = try ReachWorkspaceBuilder.build(raw,assumedParameters:assumedParameters)
        let folder = root.appendingPathComponent(raw.attemptID,isDirectory:true)
        try FileManager.default.createDirectory(at:folder,withIntermediateDirectories:true)
        let name = UUID().uuidString
        let staging = folder.appendingPathComponent(".pending-"+name,isDirectory:true)
        let revision = folder.appendingPathComponent(name,isDirectory:true)
        try FileManager.default.createDirectory(at:staging,withIntermediateDirectories:true)
        do {
            try ReachWorkspaceIO.encoder().encode(raw).write(to:staging.appendingPathComponent("raw.json"),options:.atomic)
            try ReachWorkspaceIO.encoder().encode(result).write(to:staging.appendingPathComponent("workspace.json"),options:.atomic)
            try FileManager.default.moveItem(at:staging,to:revision)
            try ReachWorkspaceIO.encoder().encode(Pointer(revision:name)).write(to:folder.appendingPathComponent("current.json"),options:.atomic)
            // Keep the previous revision for interrupted-write recovery; do not grow every checkpoint forever.
            let revisions = try FileManager.default.contentsOfDirectory(at:folder,includingPropertiesForKeys:[.creationDateKey])
                .filter { UUID(uuidString:$0.lastPathComponent) != nil }
                .sorted { ((try? $0.resourceValues(forKeys:[.creationDateKey]).creationDate) ?? .distantPast) > ((try? $1.resourceValues(forKeys:[.creationDateKey]).creationDate) ?? .distantPast) }
            for obsolete in revisions.filter({ $0.lastPathComponent != name }).dropFirst(1) { try? FileManager.default.removeItem(at:obsolete) }
        } catch { try? FileManager.default.removeItem(at:staging); throw error }
    }
    func list() throws -> [URL] {
        guard FileManager.default.fileExists(atPath:root.path) else { return [] }
        return try FileManager.default.contentsOfDirectory(at:root,includingPropertiesForKeys:nil)
            .filter { UUID(uuidString:$0.lastPathComponent) != nil && FileManager.default.fileExists(atPath:$0.appendingPathComponent("current.json").path) }
            .sorted { $0.lastPathComponent < $1.lastPathComponent }
    }
    func load(_ folder: URL) throws -> (ReachRawRecord,ReachWorkspaceResult) {
        guard folder.deletingLastPathComponent().standardizedFileURL.path == root.standardizedFileURL.path else { throw ReachDataError.invalid("storage location") }
        let pointer = try JSONDecoder().decode(Pointer.self,from:Data(contentsOf:folder.appendingPathComponent("current.json")))
        guard pointer.schemaVersion == 1, UUID(uuidString:pointer.revision) != nil else { throw ReachDataError.invalid("revision pointer") }
        let revision = folder.appendingPathComponent(pointer.revision)
        let raw = try ReachWorkspaceIO.decodeRaw(Data(contentsOf:revision.appendingPathComponent("raw.json")))
        let result = try ReachWorkspaceIO.decodeResult(Data(contentsOf:revision.appendingPathComponent("workspace.json")))
        guard raw.attemptID == folder.lastPathComponent else { throw ReachDataError.invalid("attempt reference") }
        let rebuilt = try ReachWorkspaceBuilder.build(raw,parameters:result.arms.compactMap(\.workspace?.parameters).first ?? .init(),assumedParameters:result.arms.compactMap(\.assumedRegion?.parameters).first ?? .init())
        guard try ReachWorkspaceIO.encoder().encode(rebuilt) == ReachWorkspaceIO.encoder().encode(result) else { throw ReachDataError.invalid("raw/workspace mismatch") }
        return (raw,result)
    }
}
