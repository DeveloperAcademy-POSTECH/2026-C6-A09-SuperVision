//
//  ClinicalData.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/12/26.
//

import Foundation

/// Implement this boundary to connect live detection. Callbacks run on the main actor.
@MainActor protocol AnalysisSource: AnyObject {
    var onSignal: ((AnalysisSignal) -> Void)? { get set }
    var unavailableReason: String? { get }
    func start(patient: Patient)
    func handle(_ command: AnalysisCommand)
    func stop()
}



@MainActor protocol ClinicalRepository: AnyObject {
    var unavailableReason: String? { get }
    func load() throws -> ClinicalSnapshot
    func save(_ snapshot: ClinicalSnapshot) throws
}
struct ClinicalSnapshot: Codable {
    var patients: [Patient]
    var sessions: [MeasurementSession]
}
enum ClinicalDataError: LocalizedError {
    case unavailable, invalidData
    var errorDescription: String? {
        switch self {
        case .unavailable: return "실제 환자·기록 저장소가 아직 연결되지 않았습니다."
        case .invalidData: return "더미 저장소에는 더미 측정 결과만 저장할 수 있습니다."
        }
    }
}
