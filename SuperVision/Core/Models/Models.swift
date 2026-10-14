//
//  Models.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/12/26.
//

import Foundation

enum PatientSex: String, CaseIterable, Codable, Identifiable {
    case female = "여자", male = "남자"
    var id: String { rawValue }
}

struct Patient: Identifiable, Codable, Equatable {
    var id = UUID()
    var name: String
    var sex: PatientSex
    var birthDate: Date
    var admissionDate: Date
    var therapist: String
    var clinicalNotes: String
    var age: Int { Calendar.current.dateComponents([.year], from: birthDate, to: Date()).year ?? 0 }
    var title: String { "\(name)(\(age)/\(sex == .male ? "남" : "여"))" }
}

enum ArmSupport: String, CaseIterable, Codable, Identifiable {
    case none = "없음", one = "한손", both = "양손"
    var id: String { rawValue }
}
enum TherapistAssist: String, CaseIterable, Codable, Identifiable {
    case none = "없음", minimal = "최소", moderate = "중간", maximal = "최대"
    var id: String { rawValue }
}
enum AssistiveDevice: String, CaseIterable, Codable, Identifiable {
    case none = "없음", cane = "지팡이", walker = "워커", other = "기타"
    var id: String { rawValue }
}
struct SessionConditions: Codable, Equatable {
    var arm: ArmSupport = .none
    var therapist: TherapistAssist = .none
    var device: AssistiveDevice = .none
    var note = ""
}

struct RepMetrics: Identifiable, Codable, Equatable {
    var number: Int
    var duration: Double
    var trunkTilt: Double
    var kneeVelocity: Double
    var peakTiming: Double
    var stabilization: Double
    /// Absent in older recordings; false means the model has no validated stabilization measure.
    var stabilizationAvailable: Bool? = nil
    /// Missing shoulders must not appear as a measured zero-degree tilt. Nil preserves old records.
    var trunkTiltAvailable: Bool? = nil
    var id: Int { number }
}
struct MeasurementSession: Identifiable, Codable, Equatable {
    var id = UUID()
    var patientID: UUID
    var date: Date
    var elapsed: Double
    var reps: [RepMetrics]
    var conditions: SessionConditions
    var isDummy: Bool
    var poseRecording: PoseRecording? = nil
    var trackingEngine: String? = nil
    var postureCalibration: String? = nil
    var calibration: STSCalibration? = nil
    /// Optional to preserve existing recordings. A manual result may contain fewer than five rises.
    var finishedManually: Bool? = nil
    var conditionsConfirmed: Bool? = nil
    var completedFiveRepetitions: Bool { reps.count == 5 }
    var average: Double { reps.isEmpty ? 0 : elapsed / Double(reps.count) }
    var averageTilt: Double { mean(reps.filter { $0.trunkTiltAvailable != false }.map(\.trunkTilt)) }
    var averageVelocity: Double { mean(reps.map(\.kneeVelocity)) }
    var averageStabilization: Double { mean(reps.map(\.stabilization)) }
    private func mean(_ values: [Double]) -> Double { values.reduce(0, +) / Double(max(1, values.count)) }
}

enum AppScreen: Equatable { case home, patients, addPatient, patient, measurement, result }
enum MeasurementPhase: String {
    case idle = "대기", detecting = "환자 인식 중", detected = "환자 인식 완료"
    case ready = "측정 준비", running = "측정 중", stopped = "타이머 종료"
    case recording = "측정 기록 입력", finished = "측정 완료"
    case failed = "환자 인식 실패", unavailable = "사용 불가"
}
enum MeasurementFeedback: String, CaseIterable, Identifiable {
    case normal = "정상", trunkTilt = "체간 기울기 증가", stabilization = "안정화 지연"
    var id: String { rawValue }
    var message: String {
        switch self {
        case .normal: return "관절을 추적하고 있습니다"
        case .trunkTilt: return "오른쪽 체간 기울기 증가"
        case .stabilization: return "기립 후 안정화 시간 30초 이상 경과"
        }
    }
}
enum AnalysisSignal {
    case recognizing, recognized, recognitionFailed(String)
    case repetitionCount(Int), elapsedTime(Double), feedback(MeasurementFeedback)
    case assessmentCompleted
    case metrics([RepMetrics]), unavailable(String)
}
enum AnalysisCommand: Equatable { case timerStarted, timerStopped, measurementFinished, capturePostureCalibration(standing: Bool) }
struct DebugEvent: Identifiable {
    var id = UUID()
    var date: Date
    var message: String
}

extension Double {
    var secondsText: String { String(format: "%.1fs", self) }
    var timerText: String {
        let centiseconds = Int(max(0, min(self, 86_400)) * 100)
        return String(format: "%02d:%02d:%02d", centiseconds / 6000, centiseconds / 100 % 60, centiseconds % 100)
    }
}
