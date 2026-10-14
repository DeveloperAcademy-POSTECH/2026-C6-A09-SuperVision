//
//  PosePipelineChecks.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/12/26.
//

import Foundation
import simd

@MainActor enum PosePipelineChecks {
    static func run() throws {
        checkBenchSupport()
        let patient = DemoFixtures.patients()[0]
        var world = matrix_identity_float4x4; world.columns.3 = [0,0,-3,1]
        func pose(_ time: Double, posture: DummyPosture = DummyPosture()) -> PoseFrame {
            DummyPoseKinematics.sample(progress:(time/4).truncatingRemainder(dividingBy:1),posture:posture)
                .frame(timestamp:time,subjectID:patient.id,world:world,lost:false)
        }
        var camera = matrix_identity_float4x4; camera.columns.3.y=1.2
        checkPatientGuide(frame:pose(0),camera:camera)
        precondition(HeadRecognitionGuide.contains(pose(0),camera:camera))
        var away = camera; away.columns.3.x=2
        precondition(!HeadRecognitionGuide.contains(pose(0),camera:away), "Looking beside the patient cannot recognize them")
        var lost = pose(0); lost.state = .lost
        precondition(!HeadRecognitionGuide.contains(lost,camera:camera))
        var lowConfidence = pose(0); lowConfidence.joints[0].confidence=0.1
        precondition(lowConfidence.usable && lowConfidence.point(lowConfidence.joints[0].id) == nil)
        precondition(PoseAssessment.kneeAngle(pose(0))! < 125)
        precondition(PoseAssessment.kneeAngle(pose(2.4))! > 160)
        var engine = PoseAssessment()
        var samples: [PoseFrame] = []
        for index in 0...1100 {
            let frame = pose(Double(index)*0.02)
            engine.consume(frame); samples.append(frame)
            if engine.complete { break }
        }
        precondition(engine.reps.count == 5 && (18...19).contains(samples.last!.timestamp))
        let completed = engine.reps
        for index in 1101...1500 { engine.consume(pose(Double(index)*0.02)) }
        precondition(engine.reps == completed, "No sixth repetition")
        precondition(engine.reps.allSatisfy { $0.kneeVelocity > 0 && $0.duration > 0 && $0.peakTiming > 0 })
        var leaning = PoseAssessment(), rotated = PoseAssessment()
        let turn = simd_quatf(angle:Float.pi/2,axis:[0,1,0])
        for frame in samples {
            var a = pose(frame.timestamp,posture:DummyPosture(trunkLeanDegrees:10))
            leaning.consume(a)
            a.joints = a.joints.map { joint in
                var joint=joint; joint.position=PoseVector(turn.act(joint.position.simd)); return joint
            }
            rotated.consume(a)
        }
        precondition(leaning.reps.count == 5 && rotated.reps.count == 5)
        precondition(zip(leaning.reps,rotated.reps).allSatisfy { abs($0.trunkTilt-$1.trunkTilt) < 0.001 }, "Turning the patient does not change lateral lean")
        let recording = PoseRecording(frames:samples)
        let middle = recording.sample(at:1.01)!
        let expected = (recording.sample(at:1.0)!.point(.pelvis)! + recording.sample(at:1.02)!.point(.pelvis)!)/2
        precondition(simd_distance(middle.point(.pelvis)!,expected) < 0.0001, "Replay interpolates the recorded joints")
        precondition(recording.sample(at:-10) == samples.first && recording.sample(at:100) == samples.last)
        let normalized = recording.normalized(samples[0])
        precondition(abs(normalized.point(.pelvis)!.x) < 0.0001 && abs(normalized.point(.pelvis)!.z) < 0.0001)
        let framing = recording.replayFraming()
        precondition(samples.allSatisfy { frame in
            recording.normalized(frame).joints.allSatisfy { simd_distance($0.position.simd,framing.center) < framing.radius }
        }, "Every replay pose fits the same fixed orbit sphere, including maximum zoom")
        let encoded = try JSONEncoder().encode(recording)
        let decodedRecording = try JSONDecoder().decode(PoseRecording.self,from:encoded)
        precondition(decodedRecording == recording)
        let old = DemoFixtures.sessions(patient:patient)[0]
        let oldJSON = try JSONEncoder().encode(old)
        let decodedOld = try JSONDecoder().decode(MeasurementSession.self,from:oldJSON)
        precondition(decodedOld.poseRecording == nil)

        // Exercise a production-style source, with no dependency on PatientSimulationSource.
        let source = TestPoseSource(), repository = TestClinicalRepository(patient:patient)
        let store = ClinicalStore(liveSource:source,liveRepository:repository,automaticallyTicks:false)
        store.setDummyEnabled(false); store.mainWindowVisible=true
        store.selectPatient(patient); store.beginMeasurement(); source.emit(pose(0))
        precondition(store.patientGuideMode == .searching && store.patientOverlayVisible)
        for _ in 0..<7 { store.updateViewpoint(camera,delta:0.1) }
        precondition(store.phase == .detecting)
        store.updateViewpoint(away,delta:0.1)
        precondition(store.recognitionDwell == 0)
        for _ in 0..<10 { store.updateViewpoint(camera,delta:0.1) }
        precondition(store.phase == .detected && store.trackingRecognized)
        precondition(store.patientGuideMode == .locked && store.patientOverlayVisible)
        for _ in 0..<3 { store.updateViewpoint(away,delta:0.1) }
        precondition(store.guideAttention == .outside)
        for _ in 0..<3 { store.updateViewpoint(camera,delta:0.1) }
        precondition(store.guideAttention == .aligned)
        store.prepareMeasurement(); store.startTimer()
        source.onSignal?(.repetitionCount(99)); source.onSignal?(.elapsedTime(100))
        precondition(store.repetitions == 0 && store.elapsed == 0, "Legacy signals cannot overwrite a pose assessment")
        for frame in samples.dropFirst() { source.emit(frame) }
        precondition(store.phase == .recording && store.repetitions == 5)
        precondition(store.patientGuideMode == .hidden && !store.patientOverlayVisible,"Hide frame and joints before condition entry")
        precondition(store.resultMetrics == completed)
        precondition(store.saveMeasurement(conditions:SessionConditions()))
        precondition(store.selectedSession?.poseRecording?.frames.count == samples.count)
        precondition(store.selectedSession?.isDummy == false)
        precondition(store.selectedSession?.elapsed == recording.duration)
        precondition(store.patientGuideMode == .hidden)
        store.beginMeasurement(); source.emit(pose(0))
        for _ in 0..<10 { store.updateViewpoint(camera,delta:0.1) }
        store.prepareMeasurement(); store.startTimer()
        var interrupted = pose(0.1); interrupted.state = .lost
        source.emit(interrupted)
        precondition(store.phase == .stopped && !store.poseTrackingReady, "Tracking loss pauses and hides stale joints")
        precondition(!store.canStartTimer)
        source.emit(pose(0.2)); precondition(store.canStartTimer)
        store.startTimer(); store.viewpointLost()
        precondition(store.phase == .stopped && !store.canStartTimer && store.latestPose == nil)
        print("PASS: head-centered guide/dwell, pose-derived five stands + metrics, live-source contract, tracking loss, saved-frame interpolation + JSON compatibility")
    }
    private static func checkPatientGuide(frame: PoseFrame, camera: simd_float4x4) {
        let geometry = PatientGuideGeometry(frame)!
        for joint in frame.joints {
            let p = geometry.rotation.inverse.act(joint.position.simd-geometry.center)
            precondition(abs(p.x) < geometry.width/2 && abs(p.y) < geometry.height/2,"Patient frame encloses the recorded joints")
        }
        // Extending one arm or turning the torso cannot pull the frame sideways.
        var extended = frame
        if let index = extended.joints.firstIndex(where: { $0.id == .leftWrist }) {
            extended.joints[index].position.x += 0.9
        }
        let extendedGeometry = PatientGuideGeometry(extended)!
        let pelvis = frame.point(.pelvis)!
        precondition(abs(extendedGeometry.center.x-pelvis.x) < 0.00001)
        precondition(abs(extendedGeometry.center.z-pelvis.z) < 0.00001)
        precondition(extendedGeometry.width > geometry.width)
        for yaw: Float in [-1.2,0,1.2] {
            var rotated = extended
            let rotation = simd_quatf(angle:yaw,axis:[0,1,0])
            rotated.forward = PoseVector(rotation.act(frame.forward.simd))
            rotated.joints = extended.joints.map { joint in
                var joint = joint
                joint.position = PoseVector(pelvis+rotation.act(joint.position.simd-pelvis))
                return joint
            }
            let box = PatientGuideGeometry(rotated)!
            precondition(simd_distance(SIMD2<Float>(box.center.x,box.center.z),SIMD2<Float>(pelvis.x,pelvis.z)) < 0.00001)
            let heights = rotated.validJointIDs.compactMap { rotated.point($0)?.y }
            precondition(abs(box.center.y-(heights.min()!+heights.max()!)/2) < 0.00001,
                         "Equal top/bottom margins keep the frame vertically centered")
        }
        var turned = camera
        turned = simd_float4x4(simd_quatf(angle:0.6,axis:[0,1,0])); turned.columns.3=camera.columns.3
        precondition(geometry.viewOffset(camera:turned).score > geometry.viewOffset(camera:camera).score)
        let same = PatientGuideGeometry(frame)!
        precondition(same.center == geometry.center && same.width == geometry.width && same.height == geometry.height,"Head motion does not move the patient frame")
        var monitor = PatientGuideAttentionMonitor(), warning = camera, outside = camera
        warning.columns.3.x=0.75; outside.columns.3.x=2
        monitor.update(frame:frame,camera:outside,delta:0.02)
        monitor.update(frame:frame,camera:camera,delta:0.1)
        precondition(monitor.value == .aligned,"A brief head movement must not flash red")
        for _ in 0..<3 { monitor.update(frame:frame,camera:warning,delta:0.1) }
        precondition(monitor.value == .caution)
        var boundary = camera
        let depth = -(simd_inverse(camera) * SIMD4<Float>(geometry.center,1)).z
        boundary.columns.3.x = geometry.center.x + depth * HeadRecognitionGuide.halfWidth * 0.82
        for _ in 0..<10 { monitor.update(frame:frame,camera:boundary,delta:0.1) }
        precondition(monitor.value == .caution,"Hysteresis prevents flickering on the comfort boundary")
        for _ in 0..<3 { monitor.update(frame:frame,camera:outside,delta:0.1) }
        precondition(monitor.value == .outside && geometry.viewOffset(camera:outside).direction.x < 0)
        monitor.update(frame:nil,camera:camera,delta:0.1); precondition(monitor.value == .lost)
        monitor.update(frame:frame,camera:camera,delta:0.1); precondition(monitor.value == .aligned)
        for phase in [MeasurementPhase.recording,.finished,.unavailable,.idle] {
            precondition(PatientGuideMode.resolve(screen:.measurement,phase:phase,repetitions:0) == .hidden)
        }
        precondition(PatientGuideMode.resolve(screen:.measurement,phase:.stopped,repetitions:5) == .hidden)
        precondition(PatientGuideMode.resolve(screen:.measurement,phase:.stopped,repetitions:2) == .locked)
        precondition(PatientGuideMode.resolve(screen:.result,phase:.detected,repetitions:0) == .hidden)
        print("PASS: patient-anchored bounds, view-direction warnings, hysteresis/dwell, tracking loss, guide lifecycle")
    }
    private static func checkBenchSupport() {
        for support in DummyArmSupport.allCases {
            // Combine all available posture extremes; check the entire sit/stand/sit motion.
            for tilt in [-12.0,0,12] { for yaw in [-20.0,0,20] {
                for shift in [-0.08,0,0.08] { for lean in [-15.0,0,15] {
                    let posture = DummyPosture(pelvisTiltDegrees:tilt,pelvisRotationDegrees:yaw,weightShift:shift,trunkLeanDegrees:lean,armSupport:support)
                    var previous: DummyPoseKinematics?
                    for index in 0...500 {
                        let pose = DummyPoseKinematics.sample(progress:Double(index)/500,posture:posture)
                        precondition(pose.points.values.allSatisfy { $0.x.isFinite && $0.y.isFinite && $0.z.isFinite })
                        for (side,shoulder,elbow,wrist): (String,JointID,JointID,JointID) in [
                            ("L",.leftShoulder,.leftElbow,.leftWrist),("R",.rightShoulder,.rightElbow,.rightWrist)] where support.supports(side) {
                            let sh = pose.points[shoulder]!, el = pose.points[elbow]!, hand = pose.points[wrist]!
                            precondition(abs(simd_distance(sh,el)-DummyPoseKinematics.upperArmLength) < 0.0001,"Support cannot stretch the upper arm: \(posture), step \(index), reach \(simd_distance(sh,hand))")
                            precondition(abs(simd_distance(el,hand)-DummyPoseKinematics.forearmLength) < 0.0001,"Support cannot stretch the forearm")
                            precondition(hand.y >= DummyBenchGeometry.top+DummyBenchGeometry.handHalfThickness-0.0001,"Hands cannot sink through the bench")
                            let hanging = simd_quatf(from:SIMD3<Float>(0,0,1),to:simd_normalize(hand-el))
                            let palm = simd_slerp(hanging,simd_quatf(angle:0,axis:[0,1,0]),pose.handSupport[wrist] ?? 0)
                            let extent = SIMD3<Float>(palm.act([0.045,0,0]).y,palm.act([0,0.02,0]).y,palm.act([0,0,0.06]).y)
                            precondition(hand.y-simd_length(extent) >= DummyBenchGeometry.top-0.0001,"The rotated palm must clear the bench during release")
                            let localElbow = pose.torsoRotation.inverse.act(el-sh)
                            precondition(localElbow.z < 0.03,"The support elbow must not bend forwards past the shoulder")
                            precondition(side == "L" ? localElbow.x > 0 : localElbow.x < 0,"Elbows stay outside the torso")
                            if index == 0 || index == 500 {
                                precondition(simd_distance(hand,DummyBenchGeometry.handContact(left:side == "L",posture:posture)) < 0.0001,"Seated palms contact the bench on both sides")
                                precondition(pose.handSupport[wrist] == 1)
                            }
                            if index == 300 {
                                precondition(pose.handSupport[wrist] == 0 && hand.y > DummyBenchGeometry.top+0.20,"Standing hands release the bench")
                            }
                            if let previous {
                                precondition(simd_distance(el,previous.points[elbow]!) < 0.035,"Elbow cannot flip between adjacent animation frames")
                                precondition(simd_distance(hand,previous.points[wrist]!) < 0.035,"Hand release and recontact must be continuous")
                            }
                        }
                        previous = pose
                    }
                }}
            }}
            var engine = PoseAssessment()
            for index in 0...1100 {
                let pose = DummyPoseKinematics.sample(progress:(Double(index)*0.02/4).truncatingRemainder(dividingBy:1),posture:DummyPosture(armSupport:support))
                engine.consume(pose.frame(timestamp:Double(index)*0.02,subjectID:UUID(uuidString:"00000000-0000-0000-0000-000000000001")!,world:matrix_identity_float4x4,lost:false))
            }
            precondition(engine.reps.count == 5,"Bench support preserves the five-stand assessment")
        }
        print("PASS: bench palm contact, fixed arm lengths, elbow direction, smooth release/recontact across 324 support/posture combinations, five stands")
    }
}
@MainActor final class TestPoseSource: PoseTrackingSource {
    var onSignal: ((AnalysisSignal)->Void)?
    var onPoseFrame: ((PoseFrame)->Void)?
    var unavailableReason: String? { nil }
    func start(patient:Patient) {}
    func handle(_ command:AnalysisCommand) {}
    func stop() {}
    func emit(_ frame:PoseFrame) { onPoseFrame?(frame) }
}
