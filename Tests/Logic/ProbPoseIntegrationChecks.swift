//
//  ProbPoseIntegrationChecks.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/13/26.
//

import Foundation
import simd

@MainActor enum ProbPoseIntegrationChecks {
    static func run() throws {
        var clock = PoseCaptureClock()
        clock.set(elapsed: 0, running: false, at: 10)
        let prepared = clock.revision
        precondition(clock.timestamp(capturedAt: 12, revision: prepared) == 0)
        clock.set(elapsed: 0, running: true, at: 20)
        precondition(clock.timestamp(capturedAt: 19, revision: prepared) == nil)
        precondition(clock.timestamp(capturedAt: 19, revision: clock.revision) == nil)
        precondition(clock.timestamp(capturedAt: 22, revision: clock.revision) == 2)
        clock.set(elapsed: 2.1, running: false, at: 23)
        precondition(clock.timestamp(capturedAt: 30, revision: clock.revision) == 2.1)
        clock.set(elapsed: 2.1, running: true, at: 40)
        precondition(abs(clock.timestamp(capturedAt: 41, revision: clock.revision)! - 3.1) < 0.00001)

        let patient = DemoFixtures.patients()[0]
        var mapped = pose(patientID: patient.id, standing: false, elapsed: 0, capture: 1)
        precondition(mapped.usable && mapped.point(.neck) != nil && mapped.point(.pelvis) != nil)
        precondition(mapped.point(.leftFoot) == nil && mapped.point(.rightFoot) == nil)
        precondition(mapped.forward.z > 0.99)
        precondition(mapped.joints.first(where: { $0.id == .neck })?.confidence == 0.8)
        var resumed = mapped; mapped.continuityID = 1; resumed.continuityID = 2
        resumed.timestamp = 0.2
        resumed.joints[0].position.x += 1
        let boundaryRecording = PoseRecording(frames: [mapped, resumed])
        precondition(boundaryRecording.sample(at: 0.1) == mapped, "Pause boundaries cannot invent replay motion")
        mapped.joints.removeAll { $0.id == .leftAnkle }
        precondition(mapped.usable && mapped.point(.leftAnkle) == nil, "90% may proceed without inventing a missing ankle")
        checkPartialTracking(patient: patient)
        try checkManualFinishing(patient: patient)

        let directory = FileManager.default.temporaryDirectory.appendingPathComponent("ProbPoseChecks-\(UUID())")
        defer { try? FileManager.default.removeItem(at: directory) }
        let repository = LocalClinicalRepository(directory: directory)
        let empty = try repository.load()
        precondition(empty.patients.isEmpty)
        try repository.save(ClinicalSnapshot(patients: [patient], sessions: []))
        let source = CalibratedCheckSource()
        var date = Date()
        let store = ClinicalStore(liveSource: source, liveRepository: repository, now: { date }, automaticallyTicks: false)
        store.setDummyEnabled(false)
        store.selectPatient(patient); store.beginMeasurement()
        source.onSignal?(.recognized); store.prepareMeasurement()
        var capture = 100.0
        func emit(_ standing: Bool, _ elapsed: Double = 0, lost: Bool = false) {
            capture += 0.1; date.addTimeInterval(0.1)
            var frame = pose(patientID: patient.id, standing: standing, elapsed: elapsed, capture: capture)
            if lost { frame.state = .lost; frame.joints = [] }
            source.onPoseFrame?(frame)
        }
        emit(false)
        precondition(!store.canStartTimer, "Live measurements require both personal baselines")
        store.calibratePosture(standing: false)
        for _ in 0..<4 { emit(false) }
        store.calibratePosture(standing: true)
        for _ in 0..<4 { emit(true) }
        precondition(!store.canStartTimer && store.repetitions == 0)
        for _ in 0..<4 { emit(false) }
        precondition(store.canStartTimer)
        store.startTimer()
        for i in 1...3 { emit(true, Double(i) * 0.1) }
        precondition(store.repetitions == 1, "Calibrated standing below 160 degrees must count")
        emit(false, 0.4, lost: true)
        precondition(store.phase == .stopped && !store.canStartTimer)
        // Paused standing must not count or permit a restart from a half-completed movement.
        for _ in 0..<4 { emit(true, store.elapsed) }
        precondition(store.repetitions == 1 && !store.canStartTimer)
        for _ in 0..<4 { emit(false, store.elapsed) }
        precondition(store.canStartTimer)
        store.startTimer()
        var elapsed = 2.0
        for rep in 2...5 {
            for _ in 0..<4 { elapsed += 0.1; emit(true, elapsed) }
            if rep < 5 { for _ in 0..<4 { elapsed += 0.1; emit(false, elapsed) } }
        }
        precondition(store.phase == .recording && store.repetitions == 5)
        precondition(store.resultMetrics.allSatisfy { $0.stabilizationAvailable == false })
        precondition(store.saveMeasurement(conditions: SessionConditions()))
        let reloaded = try LocalClinicalRepository(directory: directory).load()
        precondition(reloaded.sessions.count == 1 && reloaded.sessions[0].isDummy == false)
        precondition(reloaded.sessions[0].trackingEngine != nil && reloaded.sessions[0].poseRecording != nil)
        precondition(reloaded.sessions[0].poseRecording!.frames.allSatisfy { $0.subjectID == patient.id && $0.usable })
        precondition(reloaded.sessions[0].poseRecording!.sample(at: 1) != nil)
        store.mainWindowVisible = true
        store.replay.lifeSizeOpen = true; store.replayVisibilityChanged()
        precondition(source.replayMode && store.desiredSpatialSpace == "patient-tracking")
        emit(false, 0)
        precondition(store.latestPose?.timestamp == 0,
                     "Fresh patient tracking for floor replay must not be rejected against the finished assessment clock")
        store.replay.closeLifeSize(); store.replayVisibilityChanged()
        precondition(!source.replayMode)
        var bad = reloaded; bad.sessions[0].isDummy = true
        do { try repository.save(bad); preconditionFailure("Synthetic records entered real storage") }
        catch LocalClinicalError.invalidSnapshot {}
        bad = reloaded; bad.sessions[0].patientID = UUID()
        do { try repository.save(bad); preconditionFailure("Orphan session entered real storage") }
        catch LocalClinicalError.invalidSnapshot {}
        // Optional capture/engine/availability fields preserve old recording compatibility.
        var json = try JSONSerialization.jsonObject(with: JSONEncoder().encode(reloaded.sessions[0])) as! [String: Any]
        json.removeValue(forKey: "trackingEngine"); json.removeValue(forKey: "postureCalibration")
        _ = try JSONDecoder().decode(MeasurementSession.self, from: JSONSerialization.data(withJSONObject: json))
        store.beginMeasurement(); store.mainWindowVisible = true
        store.setLiveSpaceActive(true)
        source.onSignal?(.recognized); store.prepareMeasurement()
        store.setLiveSpaceActive(false)
        precondition(store.phase == .unavailable && !store.wantsLivePatientSpace,
                     "Unexpected immersive dismissal must allow a fresh open on retry")
        store.beginMeasurement()
        precondition(store.phase == .detecting && store.wantsLivePatientSpace)
        store.suspendLiveTracking()
        precondition(store.phase == .unavailable)
        print("PASS: capture clock boundaries, validated mapping, calibrated sub-160° five stands, pause/loss, real persistence/reload/replay, demo isolation")
    }

    private static func checkManualFinishing(patient: Patient) throws {
        for targetCount in [0,1,5] {
            let directory = FileManager.default.temporaryDirectory.appendingPathComponent("ManualFinish-\(UUID())")
            defer { try? FileManager.default.removeItem(at:directory) }
            let repository = LocalClinicalRepository(directory:directory)
            try repository.save(ClinicalSnapshot(patients:[patient],sessions:[]))
            let source = CalibratedCheckSource(); var date = Date(); var capture = 10.0
            let store = ClinicalStore(liveSource:source,liveRepository:repository,now:{ date },automaticallyTicks:false)
            store.setDummyEnabled(false); store.selectPatient(patient); store.beginMeasurement()
            source.onSignal?(.recognized); store.prepareMeasurement()
            var elapsed = 0.0
            func emit(_ standing: Bool) {
                date.addTimeInterval(0.1); capture += 0.1
                if store.phase == .running { elapsed += 0.1 }
                source.onPoseFrame?(pose(patientID:patient.id,standing:standing,elapsed:elapsed,capture:capture))
                store.tick()
            }
            emit(false); store.calibratePosture(standing:false)
            for _ in 0..<3 { emit(false) }
            store.calibratePosture(standing:true)
            for _ in 0..<3 { emit(true) }
            for _ in 0..<3 { emit(false) }
            store.automaticallyFinishesAtFive = false; store.startTimer()
            precondition(store.phase == .running && !store.canEndManually)
            if targetCount == 0 { emit(false) }
            else {
                for rep in 1...targetCount {
                    for _ in 0..<3 { emit(true) }
                    if rep < targetCount { for _ in 0..<3 { emit(false) } }
                }
            }
            precondition(store.phase == .running && store.repetitions == targetCount,
                         "Manual mode must remain running even after the fifth rise")
            precondition(store.endMeasurementManually())
            precondition(store.screen == .result && store.phase == .finished)
            let session = store.selectedSession!
            precondition(session.finishedManually == true && session.conditionsConfirmed == false)
            precondition(session.reps.count == targetCount && session.elapsed > 0)
            precondition(session.poseRecording != nil && session.reps == store.resultMetrics)
            let saved = try repository.load()
            precondition(saved.sessions[0] == session)
            precondition(!store.endMeasurementManually(), "A second tap must not duplicate a saved result")
            emit(true)
            precondition(store.repetitions == targetCount && store.selectedSession == session)
        }
        print("PASS: calibrated manual finish with 0/1/5 rises, five-rise auto toggle, immediate result/persistence/replay, absent conditions, duplicate/late callback rejection")
    }

    private static func checkPartialTracking(patient: Patient) {
        let full = pose(patientID: patient.id, standing: false, elapsed: 0, capture: 1)
        var camera = matrix_identity_float4x4; camera.columns.3 = [0,1.2,3,1]
        // Every pair of absent required landmarks still meets 80%; optional extras never
        // inflate the denominator. Below 80% still renders current points without readiness.
        for a in 0..<PoseFrame.requiredJoints.count {
            for b in (a+1)..<PoseFrame.requiredJoints.count {
                var partial = full
                partial.joints.removeAll { [PoseFrame.requiredJoints[a], PoseFrame.requiredJoints[b]].contains($0.id) }
                precondition(partial.usable && partial.validRequiredJointCount == 8)
                precondition(HeadRecognitionGuide.contains(partial, camera: camera))
                precondition(PatientGuideGeometry(partial) != nil)
            }
        }
        var sparse = full; sparse.joints.removeAll { [.head,.leftShoulder,.rightShoulder].contains($0.id) }
        precondition(!sparse.usable && sparse.renderable && sparse.validRequiredJointCount == 7)
        let tracking = PatientTrackingSession(); let date = Date()
        tracking.accept(sparse, subjectID: patient.id, at: date)
        precondition(tracking.isRenderable(at: date) && !tracking.isReady(at: date))
        precondition(!tracking.isRenderable(at: date.addingTimeInterval(0.5)))
        var invalid = full; invalid.joints[0].confidence = .infinity
        precondition(invalid.point(invalid.joints[0].id) == nil)
        invalid = full; invalid.timestamp = .nan
        precondition(!invalid.usable && !invalid.renderable)

        let source = CalibratedCheckSource()
        let store = ClinicalStore(liveSource: source, liveRepository: TestClinicalRepository(patient: patient), automaticallyTicks: false)
        store.setDummyEnabled(false); store.selectPatient(patient); store.beginMeasurement()
        var capture = 10.0
        func emit(_ standing: Bool, time: Double = 0, missing: [JointID] = [.head,.leftShoulder]) {
            capture += 0.1
            var frame = pose(patientID: patient.id, standing: standing, elapsed: time, capture: capture)
            frame.joints.removeAll { missing.contains($0.id) || (missing.contains(.leftShoulder) && $0.id == .neck) }
            source.onPoseFrame?(frame)
        }
        emit(false)
        for _ in 0..<10 { store.updateViewpoint(camera, delta: 0.1) }
        precondition(store.phase == .detected && store.poseOverlayReady)
        store.prepareMeasurement(); store.calibratePosture(standing: false)
        for _ in 0..<3 { emit(false) }
        store.calibratePosture(standing: true)
        for _ in 0..<3 { emit(true) }
        for _ in 0..<3 { emit(false) }
        precondition(store.canStartTimer && store.latestPose?.validRequiredJointCount == 8)
        store.startTimer()
        let beforeRecenter = store.latestPose
        let beforeClock = store.elapsed
        store.updateViewpoint(camera, delta: 0.1)
        precondition(store.canDebugRecenterFrame)
        store.debugRecenterPatientFrame()
        let adjusted = store.guideDisplayAdjustment!.applying(to:PatientGuideGeometry(beforeRecenter)!)
        let centerInHead = camera.inverse * SIMD4<Float>(adjusted.center,1)
        precondition(abs(centerInHead.x) < 0.00001 && abs(centerInHead.y) < 0.00001)
        precondition(store.phase == .running && store.elapsed == beforeClock && store.latestPose == beforeRecenter)
        store.debugRestorePatientFrame()
        precondition(store.guideDisplayAdjustment == nil && store.phase == .running)
        // Two missing ankles may keep the clock running, but cannot produce a rise.
        for i in 1...3 { emit(true, time: Double(i)*0.1, missing: [.leftAnkle,.rightAnkle]) }
        precondition(store.phase == .running && store.repetitions == 0)
        var time = 0.3
        for _ in 0..<3 { time += 0.1; emit(false, time: time) }
        for rep in 1...5 {
            for _ in 0..<3 { time += 0.1; emit(true, time: time) }
            if rep < 5 { for _ in 0..<3 { time += 0.1; emit(false, time: time) } }
        }
        precondition(store.phase == .recording && store.repetitions == 5)
        precondition(store.resultMetrics.first?.trunkTiltAvailable == true)
        precondition(store.resultMetrics.dropFirst().allSatisfy { $0.trunkTiltAvailable == false })
        precondition(store.saveMeasurement(conditions: SessionConditions()))
        let recording = store.selectedSession!.poseRecording!
        let replay = recording.sample(at: recording.duration)!
        precondition(replay.renderable && replay.point(.head) == nil && replay.point(.leftShoulder) == nil)
        precondition(recording.replayFraming().radius.isFinite)
        store.beginMeasurement(); source.onSignal?(.recognized); store.prepareMeasurement(); emit(false, missing: [.head,.leftShoulder,.rightShoulder])
        precondition(!store.canStartTimer && store.poseOverlayReady)
        precondition(store.guideDisplayAdjustment == nil && !store.canDebugRecenterFrame,
                     "A new assessment cannot reuse the preceding viewpoint/adjustment")
        store.updateViewpoint(camera, delta: 0.1); store.debugRecenterPatientFrame()
        precondition(store.guideDisplayAdjustment != nil, "Partial live pose can recenter its display frame")
        store.viewpointLost()
        precondition(!store.canDebugRecenterFrame && store.guideDisplayAdjustment == nil)
        print("PASS: all 45 missing-pair 80% gates, 70% partial display, freshness, partial recognition/calibration/five rises/save/replay, no rises from missing legs")
    }

    static func pose(patientID: UUID, standing: Bool, elapsed: Double, capture: Double) -> PoseFrame {
        var points: [String: ValidatedPosePoint] = [:]
        let hipY: Float = standing ? 1.0 : 0.55
        let hipZ: Float = standing ? 0 : 0.35
        for (name, x): (String, Float) in [("left", 0.15), ("right", -0.15)] {
            points[name+"Hip"] = ValidatedPosePoint(position: [x, hipY, hipZ], confidence: 0.9)
            points[name+"Knee"] = ValidatedPosePoint(position: [x, 0.55, standing ? 0.13 : 0], confidence: 0.9)
            points[name+"Ankle"] = ValidatedPosePoint(position: [x, 0.1, 0], confidence: 0.9)
            points[name+"Shoulder"] = ValidatedPosePoint(position: [x * 1.5, hipY + 0.5, hipZ], confidence: name == "left" ? 0.8 : 0.9)
        }
        points["nose"] = ValidatedPosePoint(position: [0, hipY + 0.8, hipZ], confidence: 0.9)
        return ProbPoseFrameMapper.frame(points: points, subjectID: patientID,
            timestamp: elapsed, captureTime: capture, tracked: true)
    }
}

@MainActor private final class CalibratedCheckSource: SpatialPoseTrackingSource {
    var onSignal: ((AnalysisSignal) -> Void)?
    var onPoseFrame: ((PoseFrame) -> Void)?
    let requiresPostureCalibration = true
    var replayMode = false
    var unavailableReason: String? { nil }
    func start(patient: Patient) {}
    func handle(_ command: AnalysisCommand) {}
    func stop() {}
    func setSpaceActive(_ active: Bool) {}
    func currentViewpoint() -> simd_float4x4? { matrix_identity_float4x4 }
    func setReplayTracking(_ active: Bool) { replayMode = active }
}
