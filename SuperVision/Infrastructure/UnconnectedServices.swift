//
//  UnconnectedServices.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/12/26.
//

import Foundation

/// TAPEngine is an offline point-tracking experiment, not a live clinical measurement pipeline.
@MainActor final class UnconnectedAnalysisSource: AnalysisSource {
    var onSignal: ((AnalysisSignal) -> Void)?
    var unavailableReason: String? {
        #if targetEnvironment(simulator)
        "시뮬레이터에서는 실제 카메라를 사용할 수 없습니다. 더미 데이터를 켜주세요."
        #else
        "실시간 카메라·환자 인식·측정 기능이 아직 연결되지 않았습니다."
        #endif
    }
    func start(patient: Patient) { onSignal?(.unavailable(unavailableReason ?? "실제 분석 기능 미연결")) }
    func handle(_ command: AnalysisCommand) {}
    func stop() {}
}

@MainActor final class UnconnectedClinicalRepository: ClinicalRepository {
    var unavailableReason: String? { ClinicalDataError.unavailable.localizedDescription }
    func load() throws -> ClinicalSnapshot { throw ClinicalDataError.unavailable }
    func save(_ snapshot: ClinicalSnapshot) throws { throw ClinicalDataError.unavailable }
}
