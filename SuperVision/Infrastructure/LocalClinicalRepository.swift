//
//  LocalClinicalRepository.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/13/26.
//

import Foundation

/// Real records have their own protected sandbox file, never the demo store.
@MainActor final class LocalClinicalRepository: ClinicalRepository {
    var unavailableReason: String? { nil }
    let fileURL: URL

    init(directory: URL? = nil) {
        let directory = directory ?? FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
            .appendingPathComponent("SuperVision-Clinical", isDirectory: true)
        fileURL = directory.appendingPathComponent("clinical-records-v1.json")
    }

    func load() throws -> ClinicalSnapshot {
        guard FileManager.default.fileExists(atPath: fileURL.path) else {
            return ClinicalSnapshot(patients: [], sessions: [])
        }
        let snapshot = try JSONDecoder().decode(ClinicalSnapshot.self, from: Data(contentsOf: fileURL))
        try validate(snapshot)
        return snapshot
    }

    func save(_ snapshot: ClinicalSnapshot) throws {
        try validate(snapshot)
        try FileManager.default.createDirectory(at: fileURL.deletingLastPathComponent(), withIntermediateDirectories: true)
        let data = try JSONEncoder().encode(snapshot)
        #if os(visionOS)
        try data.write(to: fileURL, options: [.atomic, .completeFileProtection])
        #else
        try data.write(to: fileURL, options: .atomic)
        #endif
    }

    private func validate(_ snapshot: ClinicalSnapshot) throws {
        let ids = Set(snapshot.patients.map(\.id))
        guard ids.count == snapshot.patients.count,
              Set(snapshot.sessions.map(\.id)).count == snapshot.sessions.count,
              snapshot.sessions.allSatisfy({ !$0.isDummy && ids.contains($0.patientID) }) else {
            throw LocalClinicalError.invalidSnapshot
        }
    }
}

enum LocalClinicalError: LocalizedError {
    case invalidSnapshot
    var errorDescription: String? { "환자·기록 연결이 올바르지 않거나 더미 기록이 포함되어 있습니다." }
}
