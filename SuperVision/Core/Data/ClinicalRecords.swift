//
//  ClinicalRecords.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/12/26.
//

import Foundation
import Observation

/// Owns repository snapshots. Publishes changes only after persistence succeeds.
/// Navigation and measurement timing belong to the app coordinator, not this store.
@MainActor @Observable final class ClinicalRecords {
    private(set) var patients: [Patient] = []
    private(set) var sessions: [MeasurementSession] = []
    private(set) var unavailableReason: String?
    @ObservationIgnored private var repository: any ClinicalRepository

    init(repository: any ClinicalRepository) { self.repository = repository }

    func useRepository(_ repository: any ClinicalRepository) {
        self.repository = repository
        // Clear the previous mode immediately; never expose live records in demo mode or vice versa.
        patients = []; sessions = []; unavailableReason = nil
    }

    func reload() {
        unavailableReason = repository.unavailableReason
        do {
            let snapshot = try repository.load()
            patients = snapshot.patients; sessions = snapshot.sessions
        } catch {
            patients = []; sessions = []; unavailableReason = error.localizedDescription
        }
    }

    func filteredPatients(search: String, newestFirst: Bool) -> [Patient] {
        let list = patients.filter { search.isEmpty || $0.name.localizedCaseInsensitiveContains(search) }
        return newestFirst
            ? list.sorted { $0.admissionDate == $1.admissionDate ? $0.name < $1.name : $0.admissionDate > $1.admissionDate }
            : list.sorted { $0.name < $1.name }
    }

    func sessions(for patientID: UUID?) -> [MeasurementSession] {
        sessions.filter { $0.patientID == patientID }.sorted { $0.date > $1.date }
    }

    func addPatient(_ patient: Patient, at date: Date) throws {
        if let reason = repository.unavailableReason { throw ClinicalRecordError.unavailable(reason) }
        guard !patient.name.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty,
              !patient.therapist.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty,
              patient.birthDate <= date, patient.admissionDate <= date else {
            throw ClinicalRecordError.invalidPatient
        }
        var updated = patients; updated.insert(patient, at: 0)
        try repository.save(ClinicalSnapshot(patients: updated, sessions: sessions))
        patients = updated
    }

    func saveSession(_ session: MeasurementSession) throws {
        var updated = sessions; updated.insert(session, at: 0)
        try repository.save(ClinicalSnapshot(patients: patients, sessions: updated))
        sessions = updated
    }
}

enum ClinicalRecordError: LocalizedError {
    case invalidPatient, unavailable(String)
    var errorDescription: String? {
        switch self {
        case .invalidPatient: return "이름·담당 치료사와 날짜를 확인해주세요."
        case .unavailable(let message): return message
        }
    }
}
