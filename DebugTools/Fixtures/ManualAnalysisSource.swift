//
//  ManualAnalysisSource.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/12/26.
//

import Foundation

#if DEBUG
@MainActor final class ManualAnalysisSource: AnalysisSource {
    var onSignal: ((AnalysisSignal) -> Void)?
    var unavailableReason: String? { nil }
    func start(patient: Patient) {} // Intentionally no automatic recognition or repetition timer.
    func handle(_ command: AnalysisCommand) {}
    func stop() {}
    func send(_ signal: AnalysisSignal) { onSignal?(signal) }
}
#endif
