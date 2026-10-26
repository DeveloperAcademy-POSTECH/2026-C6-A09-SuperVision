//
//  ComponentBoundaryChecks.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/12/26.
//

import Foundation
import Observation
import simd

/// Verify the extracted owners' failure isolation and observation, beyond happy-path UI flows.
@MainActor enum ComponentBoundaryChecks {
    static func run() throws {
        let patient = DemoFixtures.patients()[0]
        let repository = BoundaryRepository(patient: patient)
        let records = ClinicalRecords(repository: repository)
        records.reload()
        var added = patient; added.id = UUID(); added.name = "경계 검사 환자"
        repository.rejectSave = true
        do { try records.addPatient(added, at: .distantFuture); preconditionFailure("Save must fail") }
        catch { precondition(records.patients == [patient], "Failed persistence cannot publish a phantom patient") }
        let session = DemoFixtures.sessions(patient: patient)[0]
        do { try records.saveSession(session); preconditionFailure("Save must fail") }
        catch { precondition(records.sessions.isEmpty, "Failed persistence cannot publish a phantom result") }
        repository.rejectSave = false
        try records.addPatient(added, at: .distantFuture)
        precondition(records.patients.count == 2)
        let disconnected = UnconnectedClinicalRepository()
        records.useRepository(disconnected)
        precondition(records.patients.isEmpty && records.sessions.isEmpty, "Switching modes immediately clears the old snapshot")
        records.reload()
        precondition(records.unavailableReason != nil)

        // SwiftUI observes existing facade properties through the composed observable owners.
        let store = ClinicalStore(liveRepository: repository, automaticallyTicks: false)
        let patientChange = DispatchSemaphore(value: 0)
        withObservationTracking { _ = store.filteredPatients.count } onChange: { patientChange.signal() }
        var another = patient; another.id = UUID(); another.name = "관찰 검사 환자"
        precondition(store.addPatient(another))
        precondition(patientChange.wait(timeout: .now()) == .success, "Nested patient mutations must invalidate existing views")

        let tracking = PatientTrackingSession()
        var world = matrix_identity_float4x4; world.columns.3 = [0,0,-3,1]
        let frame = DummyPoseKinematics.sample(progress: 0, posture: DummyPosture())
            .frame(timestamp: 1, subjectID: patient.id, world: world, lost: false)
        let instant = Date()
        let failedRepository = BoundaryRepository(patient:patient), failedSource = TestPoseSource()
        var failedDate = instant
        let failedStore = ClinicalStore(liveSource:failedSource,liveRepository:failedRepository,now:{ failedDate },automaticallyTicks:false)
        failedStore.setDummyEnabled(false); failedStore.selectPatient(patient); failedStore.beginMeasurement()
        failedSource.onSignal?(.recognized); failedStore.prepareMeasurement()
        var initial = frame; initial.timestamp = 0; failedSource.emit(initial)
        failedStore.startTimer(); failedDate.addTimeInterval(0.2); failedStore.tick()
        failedRepository.rejectSave = true
        precondition(!failedStore.endMeasurementManually())
        precondition(failedStore.screen == .measurement && failedStore.phase == .recording && failedStore.errorMessage != nil)
        precondition(failedStore.selectedSession == nil && failedStore.sessions.isEmpty,
                     "Failed manual result persistence must not display a falsely saved result")
        precondition(tracking.accept(frame, subjectID: patient.id, at: instant))
        precondition(tracking.isReady(at: instant.addingTimeInterval(0.49)))
        precondition(!tracking.isReady(at: instant.addingTimeInterval(0.51)))
        var stale = frame; stale.timestamp = 0
        precondition(!tracking.accept(stale, subjectID: patient.id, at: instant.addingTimeInterval(1)))
        precondition(!tracking.isReady(at: instant.addingTimeInterval(1)), "Rejected frames cannot refresh freshness")
        precondition(!tracking.accept(frame, subjectID: UUID(), at: instant))
        tracking.viewpointLost()
        precondition(tracking.latestPose == nil && tracking.attention == .lost)

        let run = MeasurementRun()
        let countChange = DispatchSemaphore(value: 0)
        withObservationTracking { _ = run.repetitions } onChange: { countChange.signal() }
        for index in 0...1100 {
            let time = Double(index) * 0.02
            let pose = DummyPoseKinematics.sample(progress: (time / 4).truncatingRemainder(dividingBy: 1), posture: DummyPosture())
                .frame(timestamp: time, subjectID: patient.id, world: world, lost: false)
            if run.consume(pose) == .completed { break }
        }
        precondition(countChange.wait(timeout: .now()) == .success)
        precondition(run.repetitions == 5 && run.metrics.count == 5 && run.recording != nil)
        let saved = run.recording!
        run.reset()
        precondition(run.recording == nil && run.repetitions == 0 && run.metrics.isEmpty)
        precondition(!saved.frames.isEmpty, "Reset cannot erase a previously captured recording value")
        print("PASS: component persistence failure isolation, mode separation, nested observation, pose freshness/rejection, assessment recording ownership")
    }
}

@MainActor private final class BoundaryRepository: ClinicalRepository {
    var unavailableReason: String? { nil }
    var rejectSave = false
    private var snapshot: ClinicalSnapshot
    init(patient: Patient) { snapshot = ClinicalSnapshot(patients: [patient], sessions: []) }
    func load() throws -> ClinicalSnapshot { snapshot }
    func save(_ snapshot: ClinicalSnapshot) throws {
        if rejectSave { throw ClinicalDataError.unavailable }
        self.snapshot = snapshot
    }
}
