//
//  ClinicalFlowChecks.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/12/26.
//

import Foundation

@main struct ClinicalFlowChecks {
    @MainActor static func main() throws {
        try LanguageChecks.run()

        try ProbPoseIntegrationChecks.run()
        PoseRuntimeChecks.run()

        ReplaySessionChecks.run()
        ReplayPlacementChecks.run()
        try ComponentBoundaryChecks.run()
        let animation = PatientSimulationSource()
        var emittedCounts: [Int] = []
        var recognizedCount = 0
        var animationAssessment = PoseAssessment()
        animation.onPoseFrame = { frame in
            guard animation.running else { return }
            let previous = animationAssessment.reps.count
            animationAssessment.consume(frame)
            if animationAssessment.reps.count > previous { emittedCounts.append(animationAssessment.reps.count) }
            if animationAssessment.complete { animation.handle(.measurementFinished) }
        }
        animation.onSignal = { signal in
            switch signal {
            case .recognized: recognizedCount += 1
            case .repetitionCount(let count): emittedCounts.append(count)
            default: break
            }
        }
        animation.start(patient: DemoFixtures.patients()[0])
        for _ in 0..<7 { animation.observeTarget(true, delta: 0.1) }
        precondition(recognizedCount == 0)
        animation.observeTarget(false, delta: 0.1)
        precondition(animation.dwell == 0)
        for _ in 0..<10 { animation.observeTarget(true, delta: 0.1) }
        precondition(recognizedCount == 1, "Recognition fires once after continuous dwell")
        animation.advance(elapsed: 0)
        precondition(animation.cycle == 0, "Recognition alone does not animate")
        animation.handle(.timerStarted)
        animation.advance(elapsed: 2.3)
        precondition(emittedCounts == [1])
        animation.handle(.timerStopped)
        let frozen = animation.cycle
        animation.advance(elapsed: 2.3)
        precondition(animation.cycle == frozen)
        animation.handle(.timerStarted)
        animation.advance(elapsed: 4.0)
        precondition(emittedCounts == [1], "Completing the sit must not count twice")
        animation.advance(elapsed: 22.3)
        precondition(emittedCounts == [1, 2, 3, 4, 5] && !animation.running, "Exactly five stands then stop")
        let completedCycle = animation.cycle
        animation.advance(elapsed: 120)
        animation.handle(.timerStarted)
        precondition(animation.cycle == completedCycle && !animation.running, "Completed assessment cannot run a sixth stand")
        animation.stop(); animation.resetPose()
        precondition(animation.cycle == 0 && !animation.recognized && !animation.running)
        let countsBeforePreview = emittedCounts
        animation.start(patient: DemoFixtures.patients()[0])
        animation.setPose(standing: true)
        precondition(animation.poseLabel == "선 자세 유지")
        animation.previewRepeating = true
        for _ in 0..<80 { animation.preview(delta: 0.1) }
        precondition(emittedCounts == countsBeforePreview, "Preview never emits a clinical repetition")
        animation.setPose(standing: false)
        precondition(animation.progress == 0 && !animation.previewRepeating)
        animation.trackingInterrupted = true
        for _ in 0..<10 { animation.observeTarget(true, delta: 0.1) }
        precondition(!animation.recognized && !animation.inRange, "Interrupted tracking cannot recognize a patient")
        animation.trackingInterrupted = false
        animation.recognize(); animation.observeTarget(false, delta: 0.1)
        precondition(animation.recognized && !animation.inRange, "Direction status continues updating after recognition")
        func bodyPart(_ points: [SIMD3<Float>], core: Bool = true) -> PatientClearZone.Region {
            PatientClearZone.Region(projection: PatientClearZone.project(points)!, isCore: core)
        }
        let bodyZone = [bodyPart([[-0.18, 0.9, -3], [0.18, 1.3, -3]]),
                        bodyPart([[-0.12, 1.4, -3], [0.12, 1.64, -3]])]
        let overBody = PatientClearZone.project([[-0.2, 0.8, -2], [0.2, 1.3, -2]])
        let safelyBeside = PatientClearZone.project([[0.20, 0.9, -3], [0.4, 1.3, -3]])
        precondition(PatientClearZone.mustHide(patient: bodyZone, panel: overBody), "Substantial coverage of actual body parts fades")
        precondition(!PatientClearZone.mustHide(patient: bodyZone, panel: safelyBeside))
        precondition(!PatientClearZone.mustHide(patient: bodyZone, panel: PatientClearZone.project([[0.17, 0.9, -3], [0.4, 1.3, -3]])), "A sliver at the body's edge does not fade")
        precondition(!PatientClearZone.mustHide(patient: bodyZone, panel: PatientClearZone.project([[-0.1, 1.32, -3], [0.1, 1.38, -3]])), "Empty gaps between body parts do not fade")
        precondition(!PatientClearZone.mustHide(patient: bodyZone, panel: PatientClearZone.project([[-0.5, 1.7, -3], [0.5, 1.78, -3]])), "Space above a seated head does not fade")
        precondition(!PatientClearZone.mustHide(patient: bodyZone, panel: PatientClearZone.project([[-0.4, 1.6, -4], [0.4, 2.6, -4]])), "A panel behind the patient does not obscure them")
        precondition(!PatientClearZone.mustHide(patient: bodyZone, panel: PatientClearZone.project([[0, 0, 0.1]])), "Uncertain geometry restores readability")
        let hysteresisBody = [bodyPart([[-0.2, 0, -2], [0.2, 2, -2]]),
                              bodyPart([[0.6, 0, -2], [1.0, 2, -2]], core: false),
                              bodyPart([[-1.0, 0, -2], [-0.6, 2, -2]], core: false)]
        let edgeCoverage = PatientClearZone.project([[0.05, 0, -1], [0.125, 1, -1]])
        precondition(!PatientClearZone.mustHide(patient: hysteresisBody, panel: edgeCoverage))
        precondition(PatientClearZone.mustHide(patient: hysteresisBody, panel: edgeCoverage, alreadyFaded: true), "Different entry/exit coverage avoids flickering")
        precondition(!PatientClearZone.mustHide(patient: hysteresisBody, panel: safelyBeside, alreadyFaded: true), "A cleared panel recovers")
        let directory = FileManager.default.temporaryDirectory.appendingPathComponent("SuperVisionChecks-\(UUID())")
        defer { try? FileManager.default.removeItem(at: directory) }
        let live = TestLiveSource()
        var time = DemoFixtures.date(2026, 10, 11)
        let store = ClinicalStore(liveSource: live, now: { time }, automaticallyTicks: false, demoDirectory: directory)
        store.setDummyEnabled(true)
        precondition(store.patients.count == 20 && store.repetitions == 0 && store.phase == .idle)
        precondition(Set(store.patients.map(\.name)).count == 20)
        precondition(store.filteredPatients.first?.name == "김민수")
        precondition(store.filteredPatients.first?.title == "김민수(68/남)")
        precondition(store.patients.allSatisfy { patient in
            store.sessions.filter { $0.patientID == patient.id }.allSatisfy { $0.date >= patient.admissionDate }
        }, "History dates must follow admission")
        store.debugSend(.recognized)
        precondition(store.phase == .idle, "Recognition cannot skip patient selection")
        let patient = store.patients[0]
        store.selectPatient(patient)
        store.beginMeasurement()
        precondition(store.phase == .detecting)
        store.debugSend(.recognitionFailed("test"))
        precondition(store.phase == .failed)
        store.debugSend(.recognizing)
        store.debugSend(.recognized)
        precondition(store.phase == .detected && !store.canStartTimer)
        store.prepareMeasurement()
        store.startTimer()
        time.addTimeInterval(3)
        store.tick()
        precondition(store.elapsed == 3 && store.phase == .running)
        store.debugSend(.elapsedTime(10))
        time.addTimeInterval(2)
        store.tick()
        precondition(store.elapsed == 12, "Manual time change must reset the running clock anchor")
        store.mainWindowClosed()
        precondition(store.phase == .stopped && store.elapsed == 12, "Closing the main window pauses the clock without discarding the measurement")
        store.startTimer()
        store.debugSend(.repetitionCount(5))
        store.debugSend(.feedback(.trunkTilt))
        precondition(store.phase == .running && store.feedback == .trunkTilt, "Five reps do not auto-complete")
        store.finishMeasurement()
        precondition(store.phase == .running, "Timer stop and finish are separate actions")
        store.debugSend(.elapsedTime(.nan))
        store.debugSend(.repetitionCount(-1))
        precondition(store.elapsed == 12 && store.repetitions == 5)
        store.stopTimer()
        store.debugGenerateResult()
        precondition(store.resultMetrics.count == 5 && store.canFinish)
        store.finishMeasurement()
        precondition(store.phase == .recording)
        store.cancelRecording()
        precondition(store.phase == .stopped && store.canFinish)
        store.finishMeasurement()
        let count = store.sessions.count
        precondition(store.saveMeasurement(conditions: SessionConditions(arm: .one, therapist: .minimal, note: "check")))
        precondition(store.screen == .result && store.sessions.count == count + 1)
        precondition(store.selectedSession?.elapsed == 12 && store.selectedSession?.isDummy == true)
        precondition(store.previousSession != nil)
        let saved = try DemoClinicalRepository(directory: directory).load()
        precondition(saved.sessions.count == count + 1)
        precondition(saved.sessions.allSatisfy(\.isDummy))
        store.beginMeasurement()
        precondition(store.phase == .detecting && store.elapsed == 0 && store.repetitions == 0)
        store.debugSend(.recognized); store.prepareMeasurement(); store.startTimer()
        store.setDummyEnabled(false)
        precondition(store.patients.isEmpty && store.selectedSession == nil && store.selectedPatient == nil)
        precondition(store.phase == .idle && store.elapsed == 0 && store.availabilityMessage != nil)
        store.debugSend(.recognized)
        precondition(store.phase == .idle, "Debug actions cannot affect live mode")
        store.setDummyEnabled(true)
        precondition(store.sessions.count == count + 1 && store.repetitions == 0)
        store.selectPatient(store.patients[0]); store.beginMeasurement()
        store.debugSend(.recognized); store.prepareMeasurement(); store.debugReset()
        precondition(store.phase == .detecting && store.feedback == .normal)
        store.setDummyEnabled(false)
        let oldCallback = live.onSignal
        precondition(oldCallback != nil)
        store.setDummyEnabled(true)
        store.selectPatient(store.patients[0]); store.beginMeasurement()
        oldCallback?(.unavailable("stale"))
        precondition(store.phase == .detecting, "Callbacks from a previous mode must be ignored")
        let newPatient = Patient(name: "새 환자", sex: .female, birthDate: DemoFixtures.date(1960, 1, 1), admissionDate: time, therapist: "담당자", clinicalNotes: "추가 테스트")
        precondition(store.addPatient(newPatient))
        store.search = "새 환자"
        precondition(store.filteredPatients.count == 1)
        var invalid = saved
        invalid.sessions[0].isDummy = false
        do { try DemoClinicalRepository(directory: directory).save(invalid); preconditionFailure("Real data entered demo store") }
        catch ClinicalDataError.invalidData {}
        let connected = TestLiveSource(connected: true)
        let realRepository = TestClinicalRepository(patient: patient)
        let realStore = ClinicalStore(liveSource: connected, liveRepository: realRepository, now: { time }, automaticallyTicks: false)
        realStore.setDummyEnabled(false)
        realStore.selectPatient(patient); realStore.beginMeasurement()
        connected.onSignal?(.recognized); realStore.prepareMeasurement(); realStore.startTimer()
        connected.onSignal?(.elapsedTime(18.4)); connected.onSignal?(.repetitionCount(5))
        realStore.stopTimer(); realStore.finishMeasurement()
        precondition(realStore.phase == .stopped && realStore.resultMetrics.isEmpty, "Live mode never synthesizes metrics")
        connected.onSignal?(.metrics(DemoFixtures.metrics(count: 5, elapsed: 18.4)))
        realStore.finishMeasurement()
        precondition(realStore.saveMeasurement(conditions: SessionConditions()))
        precondition(realStore.selectedSession?.isDummy == false)
        precondition(connected.commands == [.timerStarted, .timerStopped, .measurementFinished])
        precondition(realRepository.snapshot.sessions.count == 1)
        let auto = ClinicalStore(now: { time }, automaticallyTicks: false, demoDirectory: directory)
        auto.setDummyEnabled(true); auto.setSimulationMode(true)
        auto.mainWindowVisible = true
        precondition(auto.wantsPatientSpace, "Dummy exists before selecting a patient")
        auto.setPatientVisible(false); precondition(!auto.wantsPatientSpace)
        auto.setPatientVisible(true); precondition(auto.wantsPatientSpace)
        auto.selectPatient(auto.patients[0]); auto.beginMeasurement(); auto.patientSpaceOpen = true
        auto.simulation.recognize(); auto.prepareMeasurement(); auto.startTimer()
        time.addTimeInterval(2.3); auto.tick()
        let preservedCount = auto.repetitions; let preservedTime = auto.elapsed
        precondition(preservedCount == 1)
        auto.configureDummy { $0.offsetX = 0.25; $0.setPose(standing: true) }
        precondition(auto.phase == .stopped && auto.repetitions == preservedCount && auto.elapsed == preservedTime)
        precondition(!auto.canFinish, "An incomplete automatic five-stand assessment cannot be recorded")
        auto.configureDummy { $0.previewRepeating = true }
        precondition(!auto.canStartTimer)
        auto.configureDummy { $0.previewRepeating = false }
        auto.startTimer(); time.addTimeInterval(0.1); auto.tick()
        precondition(auto.repetitions == preservedCount, "Forcing a pose must not add a repetition on resume")
        auto.setDummyTrackingInterrupted(true)
        precondition(auto.phase == .stopped && !auto.canStartTimer)
        auto.setDummyTrackingInterrupted(false)
        precondition(auto.canStartTimer && auto.repetitions == preservedCount)
        auto.configureDummy {
            $0.posture.armSupport = .left
            $0.posture.pelvisTiltDegrees = 8
            $0.posture.pelvisRotationDegrees = -12
        }
        precondition(auto.simulation.posture.armSupport.supports("L") && !auto.simulation.posture.armSupport.supports("R"))
        precondition(auto.phase == .stopped && auto.repetitions == preservedCount && auto.elapsed >= preservedTime)
        auto.mainWindowClosed()
        precondition(auto.wantsPatientSpace && !auto.canStartTimer, "Closing the clinical window keeps the dummy but pauses assessment")
        auto.mainWindowVisible = true
        auto.recenterDummy()
        precondition(auto.simulation.offsetX == 0 && auto.simulation.offsetZ == 0 && auto.simulation.yawDegrees == 0)
        auto.beginMeasurement(); auto.simulation.recognize(); auto.prepareMeasurement(); auto.startTimer()
        precondition(auto.simulation.posture.pelvisTiltDegrees == 8 && auto.simulation.posture.armSupport == .left, "Patient posture options survive measurement reset")
        time.addTimeInterval(30); auto.tick()
        precondition(auto.repetitions == 5 && auto.phase == .recording && !auto.simulation.running)
        precondition((18...19).contains(auto.elapsed) && auto.resultMetrics.count == 5, "Stop at the fifth joint-confirmed stand")
        time.addTimeInterval(30); auto.tick()
        precondition(auto.repetitions == 5 && auto.phase == .recording)
        auto.cancelRecording(); auto.startTimer()
        precondition(auto.phase == .stopped && !auto.canStartTimer, "Closing the record cannot restart a completed assessment")
        for candidate: SIMD3<Float> in [[100, 100, 100], [0, 9, 0], [0, -3, -2], [-9, 0, 0]] {
            let position = DummyPlacement.constrained(candidate, around: [0, 1.6, 0])
            let distance = sqrt(position.x * position.x + position.z * position.z)
            precondition(position.y == 0 && distance >= 1.199 && distance <= 3.501)
        }
        var alpha: Float = 1
        alpha = PatientClearZone.fade(alpha, overlapping: true, delta: 0.02)
        precondition(alpha < 1 && alpha > 0.16, "First overlap fades gradually")
        for _ in 0..<100 { alpha = PatientClearZone.fade(alpha, overlapping: true, delta: 0.02) }
        precondition(alpha > 0.15 && alpha < 0.17, "Never abruptly disappear")
        for _ in 0..<100 { alpha = PatientClearZone.fade(alpha, overlapping: false, delta: 0.02) }
        precondition(alpha > 0.99, "Recover opacity smoothly")
        try PosePipelineChecks.run()
        print("PASS: initial-list dummy, ground/radius constraints, smooth translucent recovery, exactly five stands + auto record, pause/resume, preview isolation, native flow, save/reload, dummy/live separation")
    }
}

@MainActor final class TestLiveSource: AnalysisSource {
    var connected: Bool
    var commands: [AnalysisCommand] = []
    init(connected: Bool = false) { self.connected = connected }
    var onSignal: ((AnalysisSignal) -> Void)?
    var unavailableReason: String? { connected ? nil : "Test live source unavailable" }
    func start(patient: Patient) {}
    func handle(_ command: AnalysisCommand) { commands.append(command) }
    func stop() {}
}
@MainActor final class TestClinicalRepository: ClinicalRepository {
    var snapshot: ClinicalSnapshot
    var unavailableReason: String? { nil }
    init(patient: Patient) { snapshot = ClinicalSnapshot(patients: [patient], sessions: []) }
    func load() throws -> ClinicalSnapshot { snapshot }
    func save(_ snapshot: ClinicalSnapshot) throws { self.snapshot = snapshot }
}
