//
//  DemoClinicalRepository.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/12/26.
//

import Foundation

#if DEBUG
/// A separate sandbox file: never shares the live patient store or tracking experiment's exports.
@MainActor final class DemoClinicalRepository: ClinicalRepository {
    let fileURL: URL
    var unavailableReason: String? { nil }
    init(directory: URL? = nil) {
        let root = directory ?? FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
            .appendingPathComponent("SuperVision-Demo", isDirectory: true)
        fileURL = root.appendingPathComponent("dummy-clinical-data-v2.json")
    }
    func load() throws -> ClinicalSnapshot {
        if FileManager.default.fileExists(atPath: fileURL.path) {
            let result = try JSONDecoder().decode(ClinicalSnapshot.self, from: Data(contentsOf: fileURL))
            guard result.sessions.allSatisfy(\.isDummy) else { throw ClinicalDataError.invalidData }
            return result
        }
        let patients = DemoFixtures.patients()
        return ClinicalSnapshot(patients: patients, sessions: patients.flatMap(DemoFixtures.sessions))
    }
    func save(_ snapshot: ClinicalSnapshot) throws {
        guard snapshot.sessions.allSatisfy(\.isDummy) else { throw ClinicalDataError.invalidData }
        try FileManager.default.createDirectory(at: fileURL.deletingLastPathComponent(), withIntermediateDirectories: true)
        try JSONEncoder().encode(snapshot).write(to: fileURL, options: .atomic)
    }
}
#endif
