//
//  ClinicalStore.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/12/26.
//

import Foundation
import Observation
import simd

@MainActor @Observable final class ClinicalStore {
    private(set) var screen: AppScreen = .patients
    private(set) var phase: MeasurementPhase = .idle
    private(set) var dummyEnabled = false
    let replay = PoseReplaySession()
    @ObservationIgnored var spatialTransitioning = false
    @ObservationIgnored var spatialCamera: simd_float4x4?
    @ObservationIgnored var replayFloors: [ReplayFloorPatch] = []
    @ObservationIgnored var replayObstacles: [ReplayBounds] = []
    @ObservationIgnored var simulatedPatientBounds: ReplayBounds?
    private let records: ClinicalRecords
    private let measurement = MeasurementRun()
    private let tracking = PatientTrackingSession()
    var patients: [Patient] { records.patients }
    var sessions: [MeasurementSession] { records.sessions }
    private(set) var selectedPatient: Patient?
    private(set) var selectedSession: MeasurementSession?
    private(set) var repetitions: Int { get { measurement.repetitions } set { measurement.repetitions = newValue } }
    private(set) var elapsed: Double { get { measurement.elapsed } set { measurement.elapsed = newValue } }
    private(set) var feedback: MeasurementFeedback { get { measurement.feedback } set { measurement.feedback = newValue } }
    private(set) var resultMetrics: [RepMetrics] { get { measurement.metrics } set { measurement.metrics = newValue } }
    private(set) var events: [DebugEvent] = []
    private(set) var availabilityMessage: String?
    var errorMessage: String?
    var search = ""
    var newestFirst = true
    var automaticallyFinishesAtFive = true
    private(set) var endedManually = false
    var debugVisible = true
    var mainWindowVisible = false
    var latestPose: PoseFrame? { tracking.latestPose }
    var recognitionDwell: Double { tracking.recognitionDwell }
    var targetInGuide: Bool { tracking.targetInGuide }
    var guideAttention: PatientGuideAttention { tracking.attention }
    @ObservationIgnored private var ticking = false
    var patientGuideMode: PatientGuideMode { PatientGuideMode.resolve(screen:screen,phase:phase,repetitions:repetitions) }
    var guideDisplayAdjustment: PatientGuideAdjustment? {
        #if DEBUG
        return debugGuideAdjustment
        #else
        return nil
        #endif
    }
    var guideDisplayRevision: Int {
        #if DEBUG
        return debugGuideRevision
        #else
        return 0
        #endif
    }
    var patientOverlayVisible: Bool { patientGuideMode != .hidden }
    var patientGuideStatus: String {
        switch patientGuideMode {
        case .hidden: return "측정 종료 · 추적 표시 숨김"
        case .searching: return "시야 중앙 가이드에 환자의 전신을 맞춰주세요"
        case .locked:
            switch guideAttention {
            case .aligned: return "환자 고정 프레임 · 관절 추적"
            case .caution: return "환자를 시야 중앙으로 맞춰주세요"
            case .outside: return "환자 방향으로 고개를 돌려주세요"
            case .lost: return "관절 추적 끊김 · 환자 위치를 확인해주세요"
            }
        }
    }
    var hasPoseSource: Bool { source is any PoseTrackingSource }
    var hasSpatialPoseSource: Bool { source is any SpatialPoseTrackingSource }
    var requiresPostureCalibration: Bool { (source as? any PoseTrackingSource)?.requiresPostureCalibration == true }
    var calibrationStatus: String {
        switch measurement.calibrationStatus {
        case "READY": return measurement.calibratedReady ? "보정 완료 · 측정 시작 가능" : "보정 완료 · 다시 앉아주세요"
        case "MARK_SITTING": return "앉은 자세를 등록해주세요"
        case "MARK_STANDING": return "선 자세를 등록해주세요"
        case "INVALID_CALIBRATION_RECAPTURE": return "자세 차이가 충분하지 않습니다. 다시 등록해주세요"
        default: return "유효한 양쪽 다리 관절을 확인하며 자세 등록 중"
        }
    }
    var trackingRecognized: Bool { screen == .measurement && [.detected,.ready,.running,.stopped,.recording].contains(phase) }
    var poseTrackingReady: Bool { tracking.isReady(at: now()) }
    var poseOverlayReady: Bool { tracking.isRenderable(at: now()) }
    var wantsLivePatientSpace: Bool { !dummyEnabled && source is any SpatialPoseTrackingSource && mainWindowVisible && screen == .measurement && ![.unavailable,.recording,.finished].contains(phase) }
    var desiredSpatialSpace: String? {
        #if DEBUG
        if wantsPatientSpace { return "dummy-patient" }
        #endif
        return wantsLivePatientSpace || (replay.lifeSizeOpen && mainWindowVisible) ? "patient-tracking" : nil
    }
    var replayPatientBounds: ReplayBounds? {
        #if DEBUG
        if wantsPatientSpace { return simulatedPatientBounds }
        if dummyEnabled { return nil }
        #endif
        return latestPose.flatMap { frame in ReplayBounds(points:frame.joints.map { $0.position.simd },margin:0.15) }
    }
    func replayVisibilityChanged() {
        if !dummyEnabled, hasPoseSource, screen == .result, let patient = selectedPatient {
            (source as? any SpatialPoseTrackingSource)?.setReplayTracking(replay.lifeSizeOpen)
            if replay.lifeSizeOpen { tracking.reset(); source.start(patient:patient) } else { source.stop() }
        }
    }
    func updateLiveReplayEnvironment() {
        guard replay.lifeSizeOpen, let environment = (source as? any SpatialPoseTrackingSource)?.replayEnvironment() else { return }
        replayFloors = environment.floors; replayObstacles = environment.obstacles
    }
    var poseStatus: String {
        guard poseOverlayReady, let pose = latestPose else { return "관절 추적 대기·끊김" }
        let suffix = poseTrackingReady ? "측정 가능" : "8개 이상 필요"
        return "유효 관절 \(pose.validRequiredJointCount)/10 · \(suffix)"
    }
    @ObservationIgnored var mainWindowOwner: UUID?

    @ObservationIgnored private let liveSource: any AnalysisSource
    @ObservationIgnored private let liveRepository: any ClinicalRepository
    @ObservationIgnored private var source: any AnalysisSource
    @ObservationIgnored private let now: () -> Date
    @ObservationIgnored private var timerTask: Task<Void, Never>?
    @ObservationIgnored private var timerAnchor: Date?
    @ObservationIgnored private var elapsedAtAnchor: Double = 0
    @ObservationIgnored private var generation = UUID()
    @ObservationIgnored private let automaticallyTicks: Bool
    #if DEBUG
    let simulation = PatientSimulationSource()
    private(set) var automaticSimulation = false
    var showDummyPatient = true
    var patientSpaceOpen = false
    var patientSpaceOpening = false
    var patientSpaceSuppressed = false
    var placementRevision = 1
    var wantsPatientSpace: Bool { dummyEnabled && showDummyPatient && !patientSpaceSuppressed && (mainWindowVisible || patientSpaceOpen) }
    private var debugSource: any AnalysisSource { automaticSimulation ? simulation : manualSource }
    @ObservationIgnored private let manualSource = ManualAnalysisSource()
    @ObservationIgnored private let demoRepository: any ClinicalRepository
    #endif

    init(liveSource: (any AnalysisSource)? = nil,
         liveRepository: (any ClinicalRepository)? = nil,
         now: @escaping () -> Date = Date.init, automaticallyTicks: Bool = true,
         demoDirectory: URL? = nil) {
        let resolvedSource = liveSource ?? UnconnectedAnalysisSource()
        let resolvedRepository = liveRepository ?? UnconnectedClinicalRepository()
        self.liveSource = resolvedSource; self.source = resolvedSource
        self.liveRepository = resolvedRepository; self.records = ClinicalRecords(repository: resolvedRepository)
        self.now = now; self.automaticallyTicks = automaticallyTicks
        #if DEBUG
        demoRepository = DemoClinicalRepository(directory: demoDirectory)
        #if targetEnvironment(simulator)
        dummyEnabled = true; source = manualSource; records.useRepository(demoRepository)
        if ProcessInfo.processInfo.environment["SV_UI_TESTS"] != "1" || ProcessInfo.processInfo.environment["SV_SIMULATION_TEST"] == "1" {
            automaticSimulation = true; source = simulation
        } else { showDummyPatient = false }
        #endif
        #endif
        #if DEBUG
        if automaticSimulation && ProcessInfo.processInfo.environment["SV_UI_TESTS"] != "1" { debugVisible = false }
        #endif
        connectSource(); loadData()
        log(dummyEnabled ? "더미 데이터 ON · 디버그 모드 준비" : "실제 모드 · 연결 상태 확인")
    }

    var filteredPatients: [Patient] {
        records.filteredPatients(search: search, newestFirst: newestFirst)
    }
    var patientSessions: [MeasurementSession] { records.sessions(for: selectedPatient?.id) }
    var previousSession: MeasurementSession? {
        guard let current = selectedSession else { return nil }
        return patientSessions.first { $0.date < current.date && $0.id != current.id }
    }
    var canChangeRecognition: Bool { screen == .measurement && [.detecting, .failed, .detected, .ready].contains(phase) }
    var canStartTimer: Bool {
        guard phase == .ready || phase == .stopped else { return false }
        if hasPoseSource && (repetitions >= 5 || !poseTrackingReady) { return false }
        if requiresPostureCalibration && !measurement.calibratedReady { return false }
        #if DEBUG
        if dummyEnabled && automaticSimulation { return repetitions < 5 && mainWindowVisible && patientSpaceOpen && wantsPatientSpace && !simulation.trackingInterrupted && !simulation.previewRepeating }
        #endif
        return true
    }
    var canEditMeasurement: Bool { screen == .measurement && [.ready, .running, .stopped].contains(phase) }
    var canFinish: Bool {
        guard phase == .stopped && repetitions > 0 && elapsed > 0 else { return false }
        if hasPoseSource { return repetitions == 5 }
        #if DEBUG
        if dummyEnabled && automaticSimulation { return repetitions == 5 }
        #endif
        return true
    }
    var canEndManually: Bool {
        [.running,.stopped].contains(phase) && elapsed > 0
            && (hasPoseSource ? measurement.recording != nil : repetitions > 0)
    }
    var canGenerateResult: Bool { dummyEnabled && phase == .stopped && repetitions > 0 && elapsed > 0 }

    private func connectSource() {
        let token = generation
        source.onSignal = { [weak self] signal in
            guard let self, self.generation == token else { return }
            self.receive(signal)
        }
        if let poseSource = source as? any PoseTrackingSource {
            poseSource.onPoseFrame = { [weak self] frame in
                guard let self, self.generation == token else { return }
                self.receivePose(frame)
            }
        }
    }
    func updateViewpoint(_ camera: simd_float4x4, delta: Double) {
        #if DEBUG
        debugGuideCamera = (camera,now())
        if !debugGuideCameraAvailable { debugGuideCameraAvailable = true }
        #endif
        if tracking.updateViewpoint(camera, delta: delta, mode: patientGuideMode, at: now()) {
            receive(.recognized)
        }
    }
    func viewpointLost() {
        #if DEBUG
        debugGuideCamera = nil; debugGuideCameraAvailable = false
        if debugGuideAdjustment != nil { debugRestorePatientFrame() }
        #endif
        if phase == .running { stopTimer() }
        tracking.viewpointLost()
    }
    func setLiveSpaceActive(_ active: Bool) {
        (source as? any SpatialPoseTrackingSource)?.setSpaceActive(active)
        if !active {
            viewpointLost()
            if requiresPostureCalibration && phase != .recording && phase != .finished { measurement.invalidateCalibration() }
            if mainWindowVisible && screen == .measurement && ![.unavailable,.recording,.finished,.idle].contains(phase) {
                receive(.unavailable("추적 공간이 닫혔습니다. 다시 인식해주세요."))
            }
        }
    }
    func liveViewpoint() -> simd_float4x4? {
        (source as? any SpatialPoseTrackingSource)?.currentViewpoint()
    }
    func liveSpaceOpenFailed() {
        source.stop()
        receive(.unavailable("추적 공간을 열지 못했습니다. 다시 인식해주세요."))
    }
    func calibratePosture(standing: Bool) {
        guard requiresPostureCalibration, phase == .ready, repetitions == 0, poseTrackingReady else { return }
        measurement.requestCalibration(standing ? .standing : .sitting)
        source.handle(.capturePostureCalibration(standing: standing))
    }
    private func receivePose(_ frame: PoseFrame) {
        guard tracking.accept(frame, subjectID: selectedPatient?.id, at: now()) else { return }
        if requiresPostureCalibration && [.detecting,.detected,.ready,.stopped].contains(phase) {
            measurement.observePreparation(frame)
        }
        guard phase == .running else { return }
        switch measurement.consume(frame) {
        case .trackingLost: stopTimer()
        case .completed:
            guard automaticallyFinishesAtFive else { return }
            timerTask?.cancel(); timerTask = nil; timerAnchor = nil
            phase = .stopped
            finishMeasurement()
        case .ignored, .accepted: break
        }
    }
    private func loadData() {
        records.reload()
        availabilityMessage = records.unavailableReason ?? source.unavailableReason
    }
    private func log(_ message: String) {
        events.insert(DebugEvent(date: now(), message: message), at: 0)
        if events.count > 80 { events.removeLast(events.count - 80) }
    }
    func openPatients() { resetMeasurement(); screen = .patients; log("환자 명단 열기") }
    func openAddPatient() { resetMeasurement(); screen = .addPatient }
    func mainWindowClosed() {
        mainWindowVisible = false
        if phase == .running { stopTimer() }
        if source is any SpatialPoseTrackingSource { setLiveSpaceActive(false) }
        log("메인 창 닫힘 · 디버그에서 다시 열 수 있습니다")
    }
    func suspendLiveTracking() {
        if screen == .result, replay.lifeSizeOpen {
            source.stop(); replay.closeLifeSize(); return
        }
        guard source is any SpatialPoseTrackingSource, screen == .measurement,
              ![.recording,.finished].contains(phase) else { return }
        if phase == .running { stopTimer() }
        receive(.unavailable("앱이 백그라운드로 이동해 추적을 종료했습니다. 다시 인식해주세요."))
    }
    func openHome() { resetMeasurement(); selectedPatient = nil; selectedSession = nil; screen = .home }
    func selectPatient(_ patient: Patient) {
        guard patients.contains(where: { $0.id == patient.id }) else { return }
        resetMeasurement(); selectedPatient = patient; selectedSession = nil; screen = .patient
        log("환자 선택 · \(patient.name)")
    }
    func backToPatient() { resetMeasurement(); selectedSession = nil; screen = selectedPatient == nil ? .patients : .patient }
    @discardableResult func addPatient(_ patient: Patient) -> Bool {
        do {
            try records.addPatient(patient, at: now())
            log("환자 추가 · \(patient.name)"); return true
        } catch { errorMessage = error.localizedDescription; return false }
    }
    func beginMeasurement() {
        guard let selectedPatient else { return }
        resetMeasurement(); screen = .measurement; phase = .detecting
        #if DEBUG
        patientSpaceSuppressed = false
        if automaticSimulation && ProcessInfo.processInfo.environment["SV_UI_TESTS"] != "1" {
            simulation.settingsExpanded = false; debugVisible = false
        }
        #endif
        log("측정 시작 · 환자 인식 대기")
        if let reason = source.unavailableReason { phase = .unavailable; availabilityMessage = reason; log(reason); return }
        (source as? any SpatialPoseTrackingSource)?.setReplayTracking(false)
        source.start(patient: selectedPatient)
        measurement.configureCalibration(requiresPostureCalibration)
    }
    func prepareMeasurement() {
        guard phase == .detected else { return }
        phase = .ready; log("측정 준비 완료")
    }
    func startTimer() {
        guard canStartTimer else { return }
        phase = .running; timerAnchor = now(); elapsedAtAnchor = elapsed; resultMetrics = []
        if hasPoseSource { measurement.seed(with: latestPose) }
        log("타이머 시작")
        (source as? any PoseTrackingSource)?.setAssessmentClock(elapsed: elapsed, running: true)
        source.handle(.timerStarted)
        if automaticallyTicks {
            timerTask?.cancel()
            timerTask = Task { [weak self] in
                while !Task.isCancelled {
                    try? await Task.sleep(for: .milliseconds(20))
                    guard !Task.isCancelled else { return }
                    self?.tick()
                }
            }
        }
    }
    func tick() {
        guard phase == .running, let timerAnchor, !ticking else { return }
        ticking = true; defer { ticking = false }
        elapsed = min(86_400, max(0, elapsedAtAnchor + now().timeIntervalSince(timerAnchor)))
        #if DEBUG
        if automaticSimulation && patientSpaceOpen { simulation.advance(elapsed: elapsed) }
        #endif
        if phase == .running, hasPoseSource, !poseTrackingReady { stopTimer() }
    }
    func stopTimer() {
        guard phase == .running else { return }
        tick(); timerTask?.cancel(); timerTask = nil; timerAnchor = nil
        guard phase == .running else { return }
        phase = .stopped; log("타이머 종료 · \(elapsed.secondsText) · 측정 완료는 별도")
        measurement.pause()
        (source as? any PoseTrackingSource)?.setAssessmentClock(elapsed: elapsed, running: false)
        source.handle(.timerStopped)
    }
    func finishMeasurement() {
        guard canFinish else {
            errorMessage = phase == .running ? "타이머를 먼저 종료해주세요." : "반복 횟수와 경과 시간을 입력해주세요."
            return
        }
        if resultMetrics.count != repetitions {
            if hasPoseSource { resultMetrics = measurement.assessedMetrics }
            #if DEBUG
            if dummyEnabled && !hasPoseSource { resultMetrics = DemoFixtures.metrics(count: repetitions, elapsed: elapsed) }
            #endif
        }
        guard resultMetrics.count == repetitions else { errorMessage = "분석 결과가 아직 전달되지 않았습니다."; return }
        source.handle(.measurementFinished); source.stop(); phase = .recording; log("측정 완료 · 조건과 코멘트 입력")
    }
    @discardableResult func endMeasurementManually() -> Bool {
        guard canEndManually else { return false }
        if phase == .running { stopTimer() }
        // A final timer tick may already have completed the fifth stand automatically.
        guard phase == .stopped || phase == .recording else { return false }
        if hasPoseSource { resultMetrics = measurement.assessedMetrics }
        #if DEBUG
        if dummyEnabled && !hasPoseSource { resultMetrics = DemoFixtures.metrics(count:repetitions,elapsed:elapsed) }
        #endif
        guard resultMetrics.count == repetitions else {
            errorMessage = "분석 결과가 아직 전달되지 않았습니다."; return false
        }
        endedManually = true
        source.handle(.measurementFinished); source.stop(); phase = .recording
        log("수동 종료 · 결과 보기")
        return saveMeasurement(conditions:SessionConditions(),conditionsConfirmed:false)
    }
    func cancelRecording() { guard phase == .recording else { return }; phase = .stopped; log("기록 입력 닫기") }
    @discardableResult func saveMeasurement(conditions: SessionConditions, conditionsConfirmed: Bool = true) -> Bool {
        guard phase == .recording, let selectedPatient else { return false }
        let session = MeasurementSession(patientID: selectedPatient.id, date: now(), elapsed: elapsed,
            reps: resultMetrics, conditions: conditions, isDummy: dummyEnabled,
            poseRecording: measurement.recording,
            trackingEngine: requiresPostureCalibration ? "ProbPoseS+RaftStereo512/v7.4-default" : nil,
            postureCalibration: requiresPostureCalibration ? measurement.calibrationStatus : nil,
            calibration: requiresPostureCalibration ? measurement.calibration : nil,
            finishedManually: endedManually ? true : nil,
            conditionsConfirmed: conditionsConfirmed ? nil : false)
        do {
            try records.saveSession(session)
            selectedSession = session; replay.configure(session: session); phase = .finished; screen = .result
            log("측정 기록 저장 · \(dummyEnabled ? "더미 전용 저장소" : "실제 저장소")"); return true
        } catch { errorMessage = error.localizedDescription; return false }
    }
    func openSession(_ session: MeasurementSession) {
        guard session.patientID == selectedPatient?.id, sessions.contains(where: { $0.id == session.id }) else { return }
        resetMeasurement(); selectedSession = session; replay.configure(session: session); screen = .result; log("이전 측정 기록 열기")
    }
    func resetMeasurement() {
        #if DEBUG
        debugGuideCamera = nil; debugGuideCameraAvailable = false
        debugGuideAdjustment = nil; debugGuideRevision += 1
        debugGuideStatus = "환자 기준 자동 프레임"
        #endif
        errorMessage = nil
        timerTask?.cancel(); timerTask = nil; timerAnchor = nil; elapsedAtAnchor = 0
        source.stop(); source.onSignal = nil; generation = UUID(); connectSource()
        #if DEBUG
        simulation.resetPose()
        #endif
        measurement.reset(); tracking.reset(); replay.clear(); phase = .idle
        automaticallyFinishesAtFive = true; endedManually = false
    }
    /// All analysis paths feed this reducer; stale callbacks are rejected by connectSource's token.
    private func receive(_ signal: AnalysisSignal) {
        switch signal {
        case .assessmentCompleted:
            #if DEBUG
            guard dummyEnabled, automaticSimulation, automaticallyFinishesAtFive, phase == .running, repetitions == 5 else { return }
            // Do not call stopTimer here: its final tick would reenter the source callback.
            timerTask?.cancel(); timerTask = nil; timerAnchor = nil
            phase = .stopped; log("5회 검사 자동 완료")
            finishMeasurement()
            #else
            return
            #endif
        case .recognizing:
            guard canChangeRecognition else { return }; phase = .detecting; log("환자 인식 중")
        case .recognized:
            guard canChangeRecognition else { return }; phase = .detected; log("환자 인식 완료")
            #if DEBUG
            if automaticSimulation { simulation.markRecognized() }
            #endif
        case .recognitionFailed(let message):
            guard canChangeRecognition else { return }; phase = .failed; log("인식 실패 · \(message)")
        case .repetitionCount(let count):
            guard !hasPoseSource, canEditMeasurement, (0...100).contains(count) else { return }
            repetitions = count; resultMetrics = []; log("반복 횟수 · \(count)회")
        case .elapsedTime(let seconds):
            guard !hasPoseSource, canEditMeasurement, seconds.isFinite, (0...86_400).contains(seconds) else { return }
            elapsed = seconds; elapsedAtAnchor = seconds
            if phase == .running { timerAnchor = now() }
            resultMetrics = []; log("경과 시간 설정 · \(seconds.secondsText)")
        case .feedback(let value):
            guard canEditMeasurement else { return }; feedback = value; log("피드백 · \(value.rawValue)")
        case .metrics(let metrics):
            guard !hasPoseSource, phase == .stopped, metrics.count == repetitions,
                metrics.enumerated().allSatisfy({ index, m in
                    m.number == index + 1 && [m.duration, m.trunkTilt, m.kneeVelocity, m.peakTiming, m.stabilization].allSatisfy { $0.isFinite && $0 >= 0 }
                }) else { return }
            resultMetrics = metrics; log("회차별 분석 결과 수신 · \(metrics.count)회")
        case .unavailable(let message):
            if screen == .result && replay.lifeSizeOpen {
                source.stop(); replay.placementStatus = message; return
            }
            guard screen == .measurement else { return }; timerTask?.cancel(); timerTask = nil
            source.stop(); measurement.pause()
            timerAnchor = nil; phase = .unavailable; availabilityMessage = message; log(message)
        }
    }
    #if DEBUG
    private var debugGuideAdjustment: PatientGuideAdjustment?
    private var debugGuideRevision = 0
    private var debugGuideCameraAvailable = false
    @ObservationIgnored private var debugGuideCamera: (transform: simd_float4x4, date: Date)?
    private(set) var debugGuideStatus = "환자 기준 자동 프레임"
    var canDebugRecenterFrame: Bool {
        guard patientGuideMode != .hidden, debugGuideCameraAvailable, let camera = debugGuideCamera,
              (0..<0.5).contains(now().timeIntervalSince(camera.date)) else { return false }
        return patientGuideMode == .searching || poseOverlayReady
    }
    func debugRecenterPatientFrame() {
        guard canDebugRecenterFrame, let camera = debugGuideCamera else { return }
        if patientGuideMode == .locked {
            guard let geometry = PatientGuideGeometry(latestPose),
                  let adjustment = PatientGuideAdjustment(geometry:geometry,camera:camera.transform) else { return }
            debugGuideAdjustment = adjustment
        } else { debugGuideAdjustment = nil }
        debugGuideRevision += 1
        debugGuideStatus = "현재 시야 중앙으로 재정렬 완료"
        log(debugGuideStatus)
    }
    func debugRestorePatientFrame() {
        debugGuideAdjustment = nil; debugGuideRevision += 1
        debugGuideStatus = "환자 기준 자동 프레임"
    }
    /// Configuration changes stop measurement first; elapsed/count are preserved.
    func configureDummy(_ change: (PatientSimulationSource) -> Void) {
        if phase == .running { stopTimer() }
        simulation.previewRepeating = false
        change(simulation)
    }
    func recenterDummy() {
        configureDummy { $0.offsetX = 0; $0.offsetZ = 0; $0.yawDegrees = 0 }
        placementRevision += 1
    }
    func setDummyTrackingInterrupted(_ interrupted: Bool) {
        configureDummy { $0.trackingInterrupted = interrupted }
        simulation.observeTarget(false, delta: 0)
    }
    func setSimulationMode(_ automatic: Bool) {
        guard automaticSimulation != automatic else { return }
        resetMeasurement(); source.onSignal = nil; generation = UUID()
        automaticSimulation = automatic
        if automatic { showDummyPatient = true; patientSpaceSuppressed = false }
        source = dummyEnabled ? debugSource : liveSource
        connectSource()
        if screen == .measurement, let selectedPatient { phase = .detecting; source.start(patient: selectedPatient) }
        log(automatic ? "3D 자동 시뮬레이션" : "수동 신호 모드")
    }
    func patientSpaceClosed() {
        patientSpaceOpen = false; patientSpaceSuppressed = true
        simulation.settingsExpanded = false
        simulation.windowOpacity = [:]; simulation.panelsHiddenForPatient = false
        simulation.measurementPanelOpacity = 1
        if phase == .running { stopTimer() }
        simulation.observeTarget(false, delta: 0)
    }
    func setPatientVisible(_ visible: Bool) {
        showDummyPatient = visible; patientSpaceSuppressed = false
        if !visible { simulation.settingsExpanded = false }
        if !visible && phase == .running { stopTimer() }
    }
    func setDummyEnabled(_ enabled: Bool) {
        guard enabled != dummyEnabled else { return }
        resetMeasurement(); source.onSignal = nil; generation = UUID()
        dummyEnabled = enabled; source = enabled ? debugSource : liveSource
        if enabled { patientSpaceSuppressed = false }
        records.useRepository(enabled ? demoRepository : liveRepository)
        selectedPatient = nil; selectedSession = nil; search = ""; errorMessage = nil; screen = .patients
        connectSource(); loadData(); log("더미 데이터 \(enabled ? "ON" : "OFF") · 진행 중 측정 초기화")
    }
    func debugSend(_ signal: AnalysisSignal) {
        guard dummyEnabled, !automaticSimulation else { return }; manualSource.send(signal)
    }
    func debugGenerateResult() {
        guard canGenerateResult else { return }
        receive(.metrics(DemoFixtures.metrics(count: repetitions, elapsed: elapsed)))
    }
    func debugReset() {
        guard dummyEnabled else { return }
        let inMeasurement = screen == .measurement
        resetMeasurement(); if inMeasurement, let selectedPatient { phase = .detecting; source.start(patient: selectedPatient) }
        log("현재 측정 초기화")
    }
    #endif
}
