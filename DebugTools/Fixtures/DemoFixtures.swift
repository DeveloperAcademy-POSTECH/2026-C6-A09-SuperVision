//
//  DemoFixtures.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/12/26.
//

#if DEBUG
import Foundation
import simd

enum DemoFixtures {
    /// Explicit preview/test fixture; never replaces ordinary history or runs in Release.
    @MainActor static func installReplayPreview(directory: URL) throws -> UUID {
        let repository = DemoClinicalRepository(directory: directory)
        var snapshot = try repository.load()
        let patient = snapshot.patients[0]
        var assessment = PoseAssessment()
        var frames: [PoseFrame] = []
        for index in 0...1100 {
            let time = Double(index) * 0.02
            let frame = DummyPoseKinematics.sample(progress: (time / 4).truncatingRemainder(dividingBy: 1), posture: DummyPosture())
                .frame(timestamp: time, subjectID: patient.id, world: matrix_identity_float4x4, lost: false)
            assessment.consume(frame); frames.append(frame)
            if assessment.complete { break }
        }
        let session = MeasurementSession(patientID: patient.id, date: Date(), elapsed: frames.last!.timestamp,
            reps: assessment.reps, conditions: SessionConditions(), isDummy: true, poseRecording: PoseRecording(frames: frames))
        snapshot.sessions.insert(session, at: 0)
        try repository.save(snapshot)
        return session.id
    }
    static func date(_ year: Int, _ month: Int, _ day: Int) -> Date {
        Calendar.current.date(from: DateComponents(year: year, month: month, day: day)) ?? .distantPast
    }
    static func patients() -> [Patient] {
        let names = ["김민수", "이영희", "박정호", "최정숙", "정성훈", "강미경", "조현우", "윤순자", "장영수", "임혜진",
                     "한상철", "오경자", "서동현", "신영자", "권태식", "황미숙", "안재호", "송정희", "전병수", "홍명희"]
        let birthYears = [1958, 1954, 1961, 1952, 1964, 1959, 1950, 1947, 1956, 1960, 1949, 1953, 1962, 1945, 1955, 1957, 1951, 1948, 1943, 1963]
        let therapists = ["정수진", "박지훈", "이서연"]
        return (0..<20).map { i in
            Patient(id: UUID(uuidString: String(format: "00000000-0000-0000-0000-%012d", i + 1))!,
                    name: names[i], sex: i % 2 == 0 ? .male : .female,
                    birthDate: date(birthYears[i], 3 + i % 4, 8 + i % 12),
                    admissionDate: date(2026, 9, 28).addingTimeInterval(-Double(i) * 86400),
                    therapist: therapists[i % therapists.count],
                    clinicalNotes: ["기립 및 착석 동작 평가\n하지 근력·균형 훈련 경과 관찰", "보행 및 일상 동작 평가\n앉았다 일어서기 수행 변화 기록", "기능 회복 경과 평가\n기립 후 자세 안정성 관찰"][i % 3])
        }
    }
    static func metrics(count: Int, elapsed: Double) -> [RepMetrics] {
        guard count > 0 else { return [] }
        return (1...count).map { n in
            RepMetrics(number: n, duration: elapsed / Double(count), trunkTilt: [6.2, 7.4, 10.1, 9.9, 8.4][(n - 1) % 5],
                       kneeVelocity: [110.0, 94.0, 86.0, 94.0, 96.0][(n - 1) % 5],
                       peakTiming: 0.35 + Double(n % 3) * 0.05, stabilization: [0.6, 0.7, 0.8, 0.7, 0.7][(n - 1) % 5])
        }
    }
    static func sessions(patient: Patient) -> [MeasurementSession] {
        [date(2026, 10, 5), date(2026, 10, 3), date(2026, 9, 30)].enumerated().map { index, recorded in
            let elapsed = 19.0 + Double(index) * 1.2
            var reps = metrics(count: 5, elapsed: elapsed)
            for i in reps.indices { reps[i].trunkTilt = 11.2 + Double(index); reps[i].kneeVelocity = 84 - Double(index) * 4; reps[i].stabilization = 1.1 + Double(index) * 0.1 }
            return MeasurementSession(patientID: patient.id, date: recorded, elapsed: elapsed,
                reps: reps,
                conditions: SessionConditions(arm: .one, therapist: .minimal, note: "이전 측정 예시 · 합성 데이터"), isDummy: true)
        }
    }
}

#endif
