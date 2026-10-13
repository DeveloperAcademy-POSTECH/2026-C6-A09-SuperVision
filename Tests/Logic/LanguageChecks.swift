//
//  LanguageChecks.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/13/26.
//

import Foundation
import Observation

@MainActor enum LanguageChecks {
    static func run() throws {
        let suite = "SuperVision.LanguageChecks.\(UUID())"
        let defaults = UserDefaults(suiteName: suite)!
        defer { defaults.removePersistentDomain(forName: suite) }
        let isolated = AppLanguageSettings(defaults: defaults)
        precondition(isolated.language == .korean)
        isolated.select(.english)
        precondition(AppLanguageSettings(defaults: defaults).language == .english)
        let original = AppLanguageSettings.shared.language
        defer { AppLanguageSettings.shared.select(original) }
        AppLanguageSettings.shared.select(.korean)
        let encoder = JSONEncoder(); encoder.outputFormatting = [.sortedKeys]
        let saved = DemoFixtures.sessions(patient: DemoFixtures.patients()[0])[0]
        let before = try encoder.encode(saved)
        let change = DispatchSemaphore(value: 0)
        withObservationTracking { _ = L("환자 명단") } onChange: { change.signal() }
        AppLanguageSettings.shared.select(.english)
        precondition(change.wait(timeout: .now()) == .success)
        precondition(L("환자 명단") == "Patients")
        precondition(L("총 \(20)명") == "20 patients")
        precondition(T("반복 횟수 · 3회") == "Repetitions · 3")
        precondition(T("환자 선택 · 김민수") == "Selected patient · 김민수")
        precondition(T("바닥 고정 · 거리 1.5m · 이동 범위 1.2~3.5m") == "Grounded · distance 1.5 m · range 1.2–3.5 m")
        precondition(T(ArmSupport.one.rawValue) == "One hand")
        let posture = "왼팔 지지 · 벤치 접촉 1/1 · 발 바닥 고정"
        precondition(T(posture) == "Left arm support · bench contact 1/1 · Feet grounded")
        let after = try encoder.encode(saved)
        precondition(after == before, "Language must not migrate persisted Korean enum raw values")
        let decoded = try JSONDecoder().decode(MeasurementSession.self, from: before)
        precondition(decoded == saved)
        AppLanguageSettings.shared.select(.korean)
        precondition(L("총 \(20)명") == "총 20명")
        precondition(T(posture) == posture)
        print("PASS: Korean default, persisted language, reactive translation, interpolated values, existing record compatibility")
    }
}
