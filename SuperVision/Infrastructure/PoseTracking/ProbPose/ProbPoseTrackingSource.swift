//
//  ProbPoseTrackingSource.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/13/26.
//

#if os(visionOS) && !targetEnvironment(simulator)
import ARKit
import CoreImage
import CoreML
import QuartzCore
import VisionEntitlementServices

/// Owns one camera/world session. Outputs current accepted observations, without HELD or smoothing.
@available(visionOS 26.0, *)
@MainActor final class ProbPoseTrackingSource: SpatialPoseTrackingSource {
    var onSignal: ((AnalysisSignal) -> Void)?
    var onPoseFrame: ((PoseFrame) -> Void)?
    let requiresPostureCalibration = true
    private var patientID: UUID?
    private var active = false
    private var task: Task<Void, Never>?
    private var session: ARKitSession?
    private var world: WorldTrackingProvider?
    private var planes: PlaneDetectionProvider?
    private var replayMode = false
    private var generation = UUID()
    private var clock = PoseCaptureClock()
    private var pixelBufferPool: CVPixelBufferPool?
    private let ciContext = CIContext()
    private let jointSampler = JointDisparitySampler()
    private let polarity = DisparityPolarity.negative
    // Keep model instances between measurements; release camera tasks and histories on stop.
    private let raftWorker = RaftInferenceWorker()
    private let poseWorker = PoseInferenceWorker()

    var unavailableReason: String? {
        guard CameraFrameProvider.isSupported, WorldTrackingProvider.isSupported else {
            return "이 기기에서는 실시간 스테레오 카메라 추적을 사용할 수 없습니다."
        }
        guard EnterpriseLicenseDetails.shared.licenseStatus == .valid,
              EnterpriseLicenseDetails.shared.isApproved(for: .mainCameraAccess) else {
            return "실제 카메라 라이선스가 없거나 유효하지 않습니다. 팀원이 사용한 라이선스와 서명을 확인해주세요."
        }
        return nil
    }

    func start(patient: Patient) {
        stop(); patientID = patient.id
        clock.set(elapsed: 0, running: false, at: CACurrentMediaTime())
        startIfNeeded()
    }
    func handle(_ command: AnalysisCommand) {}
    func setAssessmentClock(elapsed: Double, running: Bool) {
        clock.set(elapsed: elapsed, running: running, at: CACurrentMediaTime())
    }
    func setSpaceActive(_ active: Bool) {
        self.active = active
        if active { startIfNeeded() }
        else { cancelRuntime() }
    }
    func currentViewpoint() -> simd_float4x4? {
        guard let anchor = world?.queryDeviceAnchor(atTimestamp: CACurrentMediaTime()), anchor.isTracked else { return nil }
        return anchor.originFromAnchorTransform
    }
    func setReplayTracking(_ active: Bool) { replayMode = active }
    func replayEnvironment() -> ReplayEnvironment? {
        guard replayMode else { return nil }
        var floors: [ReplayFloorPatch] = [], obstacles: [ReplayBounds] = []
        for anchor in planes?.allAnchors ?? [] {
            let extent = anchor.geometry.extent
            let transform = anchor.originFromAnchorTransform * extent.anchorFromExtentTransform
            if anchor.surfaceClassification == .floor {
                floors.append(ReplayFloorPatch(transform: transform, width: extent.width, depth: extent.height))
            } else {
                let points: [SIMD3<Float>] = [-extent.width/2,extent.width/2].flatMap { x in
                    [-extent.height/2,extent.height/2].map { z in
                        let p = transform * SIMD4<Float>(x,0,z,1); return SIMD3(p.x,p.y,p.z)
                    }
                }
                if var bounds = ReplayBounds(points: points), bounds.high.y > 0.1 {
                    bounds.low.y = min(0,bounds.low.y); obstacles.append(bounds)
                }
            }
        }
        return ReplayEnvironment(floors: floors, obstacles: obstacles)
    }
    func stop() { patientID = nil; cancelRuntime() }
    private func cancelRuntime() {
        generation = UUID(); task?.cancel(); task = nil
        session?.stop(); session = nil; world = nil; planes = nil
    }
    private func startIfNeeded() {
        guard active, let patientID, task == nil else { return }
        if let reason = unavailableReason { onSignal?(.unavailable(reason)); return }
        let token = generation
        task = Task { [weak self] in await self?.run(subjectID: patientID, token: token) }
    }
    private func run(subjectID: UUID, token: UUID) async {
        let camera = CameraFrameProvider(), world = WorldTrackingProvider(), session = ARKitSession()
        self.world = world; self.session = session
        defer {
            session.stop()
            if generation == token { self.world = nil; self.session = nil; task = nil }
        }
        do {
            var providers: [any DataProvider] = [camera, world]
            var required = CameraFrameProvider.requiredAuthorizations + WorldTrackingProvider.requiredAuthorizations
            if replayMode && PlaneDetectionProvider.isSupported {
                let planes = PlaneDetectionProvider(alignments: [.horizontal]); self.planes = planes
                providers.append(planes); required += PlaneDetectionProvider.requiredAuthorizations
            }
            required = Array(Set(required))
            let statuses = await session.requestAuthorization(for: required)
            guard statuses.values.allSatisfy({ $0 == .allowed }) else {
                fail("카메라 또는 공간 추적 권한이 거부되었습니다. 설정에서 권한을 허용해주세요.", token: token); return
            }
            guard generation == token, !Task.isCancelled else { return }
            try await session.run(providers)
            guard let format = CameraVideoFormat.supportedVideoFormats(for: .main, cameraPositions: [.left, .right])
                .first(where: { $0.cameraRectification == .stereoCorrected }),
                  let updates = camera.cameraFrameUpdates(for: format) else {
                fail("보정된 좌우 카메라 영상을 받을 수 없습니다.", token: token); return
            }
            var target = TargetLockTracker(), jumps = WorldJointJumpGuard(), depthGuard = JointDepthConsistencyGate()
            var memory: [BodyJoint: SIMD3<Float>] = [:]
            var previousCapture = -Double.infinity
            var consecutiveFailures = 0
            for await frame in updates {
                guard !Task.isCancelled, generation == token else { return }
                guard let left = frame.sample(for: .left), let right = frame.sample(for: .right) else { continue }
                let capture = left.parameters.midExposureTimestamp - timeAsleep()
                let arrival = CACurrentMediaTime(), revision = clock.revision
                // A capture-time anchor is required. Arrival-time fallback shifts joints during head motion.
                guard capture.isFinite, capture > previousCapture,
                      (0...0.5).contains(arrival - capture),
                      abs(left.parameters.midExposureTimestamp - right.parameters.midExposureTimestamp) < 0.02,
                      let anchor = world.queryDeviceAnchor(atTimestamp: capture), anchor.isTracked else {
                    emitLost(subjectID: subjectID, time: arrival, revision: revision, token: token); continue
                }
                previousCapture = capture
                let l = left.buffer.withUnsafeBuffer { rescaleImage(pixelBuffer: $0) }
                let r = right.buffer.withUnsafeBuffer { rescaleImage(pixelBuffer: $0) }
                guard let l, let r, l.scale == r.scale, l.cropX == r.cropX, l.cropY == r.cropY else {
                    emitLost(subjectID: subjectID, time: capture, revision: revision, token: token); continue
                }
                // Calibration belongs to this exact rectified sample. Do not reuse
                // the first frame's intrinsics/extrinsics across camera updates.
                let calibration = StereoCalibration(leftIntrinsics: left.parameters.intrinsics,
                    leftExtrinsics: left.parameters.extrinsics, rightExtrinsics: right.parameters.extrinsics,
                    scale: l.scale, cropX: l.cropX, cropY: l.cropY)
                let transform = anchor.originFromAnchorTransform * calibration.deviceFromCamera
                let region = searchRegion(for: memory, calibration: calibration, originFromCamera: transform)
                async let detected = poseWorker.detect(image: l, region: region)
                let prediction: OwnedDisparity
                do {
                    prediction = try await raftWorker.predict(left: l, right: r)
                } catch {
                    guard generation == token, !Task.isCancelled else { return }
                    consecutiveFailures += 1
                    emitLost(subjectID: subjectID, time: capture, revision: revision, token: token)
                    if consecutiveFailures >= 3 { fail("깊이 모델 실행에 반복해서 실패했습니다. 다시 인식해주세요.", token: token); return }
                    continue
                }
                let predicted = try await detected
                guard generation == token, !Task.isCancelled else { return }
                consecutiveFailures = 0
                let visible = predicted.filter {
                    $0.confidence.isFinite && $0.confidence >= ProbPoseEstimator.minimumConfidence &&
                    $0.point.x.isFinite && $0.point.y.isFinite &&
                    (0..<512).contains($0.point.x) && (0..<512).contains($0.point.y)
                }
                let features: [PoseCandidateFeature] = visible.isEmpty ? [] : [PoseCandidateFeature(
                    points: Dictionary(uniqueKeysWithValues: visible.map { ($0.name.rawValue, $0.point) }),
                    confidence: visible.map(\.confidence).reduce(0, +) / Float(visible.count),
                    depthMeters: estimateTorsoDepth(joints: visible, disparity: prediction.value,
                                                   calibration: calibration, polarity: polarity))]
                let selection = target.select(from: features)
                let selected = selection.index == nil ? [] : visible
                var accepted: [BodyJoint: SIMD3<Float>] = [:]
                var output: [String: ValidatedPosePoint] = [:]
                let inverse = transform.inverse
                let priority: [BodyJoint: Int] = [.leftShoulder: 0, .rightShoulder: 1, .leftHip: 2,
                    .rightHip: 3, .leftElbow: 4, .rightElbow: 5, .leftKnee: 6, .rightKnee: 7,
                    .leftWrist: 8, .rightWrist: 9, .leftAnkle: 10, .rightAnkle: 11]
                for joint in selected.sorted(by: { (priority[$0.name] ?? 20) < (priority[$1.name] ?? 20) }) {
                    let samples = jointSampler.sample(map: prediction.value, at: joint.point,
                                                      calibration: calibration, polarity: polarity)
                    var disparity = samples.legacyDisparity
                    var expected: Float?, age: Double?
                    if let previous = depthGuard.recent(joint.name, at: capture) {
                        let point = inverse * SIMD4<Float>(previous.world, 1)
                        if point.z.isFinite, point.z > 0 {
                            expected = point.z; age = capture - previous.timestamp
                            disparity = jointSampler.guidedSample(samples, expectedDepth: point.z,
                                tolerance: depthGuard.allowedDepthChange(after: age!),
                                calibration: calibration, polarity: polarity)?.disparity
                        }
                    }
                    guard let disparity, let z = calibration.depthMeters(for: disparity, polarity: polarity),
                          let cameraPoint = calibration.cameraPoint(pixel: joint.point, disparity: disparity, polarity: polarity) else {
                        depthGuard.reject(joint.name); depthGuard.interruptRecovery(joint.name); continue
                    }
                    let p = transform * SIMD4<Float>(cameraPoint, 1)
                    let position = SIMD3<Float>(p.x, p.y, p.z)
                    let decision = depthGuard.evaluate(joint: joint.name, world: position, observedDepth: z,
                        expectedDepth: expected, previousAge: age, frameAccepted: accepted)
                    guard decision.accepted else { depthGuard.reject(joint.name); continue }
                    guard depthGuard.allowRecovery(joint.name) else { continue }
                    guard jumps.accept(name: joint.name.rawValue, point: position, time: capture) else {
                        depthGuard.reject(joint.name); continue
                    }
                    accepted[joint.name] = position
                    output[joint.name.rawValue] = ValidatedPosePoint(position: position, confidence: joint.confidence)
                    depthGuard.recordAccepted(joint: joint.name, world: position, time: capture)
                }
                let observed = Set(selected.map(\.name))
                for joint in BodyJoint.allCases where !observed.contains(joint) { depthGuard.interruptRecovery(joint) }
                memory.merge(accepted) { _, new in new }
                guard revision == clock.revision else { continue }
                guard let timestamp = clock.timestamp(capturedAt: capture, revision: revision),
                      CACurrentMediaTime() - capture < 0.5 else {
                    emitLost(subjectID: subjectID, time: CACurrentMediaTime(), revision: clock.revision, token: token); continue
                }
                var poseFrame = ProbPoseFrameMapper.frame(points: output, subjectID: subjectID,
                    timestamp: timestamp, captureTime: capture, tracked: selection.state.isMeasuring)
                poseFrame.continuityID = revision
                onPoseFrame?(poseFrame)
            }
            if !Task.isCancelled { fail("카메라 영상 수신이 종료되었습니다. 다시 인식해주세요.", token: token) }
        } catch {
            fail("카메라·공간 추적을 시작하지 못했습니다. 권한과 서명을 확인해주세요.", token: token)
        }
    }
    private func fail(_ message: String, token: UUID) {
        guard generation == token, !Task.isCancelled else { return }
        onSignal?(.unavailable(message))
    }
    private func emitLost(subjectID: UUID, time: Double, revision: Int, token: UUID) {
        guard generation == token, !Task.isCancelled,
              let timestamp = clock.timestamp(capturedAt: time, revision: revision) else { return }
        onPoseFrame?(PoseFrame(timestamp: timestamp, captureTimestamp: time, subjectID: subjectID, state: .lost, joints: []))
    }
    private func rescaleImage(pixelBuffer: CVPixelBuffer) -> OwnedCameraImage? {
        if (pixelBufferPool == nil) {
            // Allocate said pool
            let attrs: [String: Any] = [
                kCVPixelBufferPixelFormatTypeKey as String: kCVPixelFormatType_32BGRA,
                kCVPixelBufferWidthKey as String: 512,
                kCVPixelBufferHeightKey as String: 512,
                kCVPixelBufferIOSurfacePropertiesKey as String: [:]
            ]
            CVPixelBufferPoolCreate(nil, nil, attrs as CFDictionary, &pixelBufferPool);
        }

        guard let pool = pixelBufferPool else {
            return nil;
        }

        CVPixelBufferLockBaseAddress(pixelBuffer, .readOnly)
        defer { CVPixelBufferUnlockBaseAddress(pixelBuffer, .readOnly) }

        let sourceWidth = CVPixelBufferGetWidth(pixelBuffer)
        let sourceHeight = CVPixelBufferGetHeight(pixelBuffer)

        let cropSize = min(sourceWidth, sourceHeight)
        let cropX = (sourceWidth - cropSize) / 2
        let cropY = (sourceHeight - cropSize) / 2

        // cropY is top-left image metadata. Core Image uses a bottom-left origin;
        // these differ by one pixel when the removed height is odd.
        let cropRect = CGRect(x: cropX, y: sourceHeight - cropY - cropSize, width: cropSize, height: cropSize)
        let croppedImage = CIImage(cvPixelBuffer: pixelBuffer).cropped(to: cropRect)

        // Translate to origin BEFORE scaling
        let scale = 512.0 / CGFloat(cropSize)
        let translate = CGAffineTransform(translationX: -cropRect.origin.x, y: -cropRect.origin.y)
        let scaleTransform = CGAffineTransform(scaleX: scale, y: scale)

        let ciImage = croppedImage.transformed(by: translate.concatenating(scaleTransform))

        var outputBuffer: CVPixelBuffer?
        CVPixelBufferPoolCreatePixelBuffer(nil, pool, &outputBuffer)

        guard let output = outputBuffer else {
            print("Failed to allocate CVPixelBuffer from CVPixelBufferPool")
            return nil
        }

        ciContext.render(ciImage, to: output, bounds: CGRect(x: 0, y: 0, width: 512, height: 512), colorSpace: CGColorSpaceCreateDeviceRGB())

        return OwnedCameraImage(buffer: output, scale: 512.0 / Float(cropSize), cropX: cropX, cropY: cropY)
    }

    private func estimateTorsoDepth(joints: [Joint2D], disparity: MLMultiArray,
                                    calibration: StereoCalibration,
                                    polarity: DisparityPolarity) -> Float? {
        let torso: Set<BodyJoint> = [.leftShoulder, .rightShoulder, .leftHip, .rightHip]
        var values: [Float] = []
        for joint in joints {
            guard torso.contains(joint.name),
                  joint.confidence >= ProbPoseEstimator.minimumConfidence,
                  (0..<512).contains(joint.point.x),
                  (0..<512).contains(joint.point.y) else { continue }
            let sample = jointSampler.sample(map: disparity, at: joint.point,
                                             calibration: calibration, polarity: polarity)
            if let disparity = sample.coherentDisparity ?? sample.legacyDisparity,
               let depth = calibration.depthMeters(for: disparity, polarity: polarity) {
                values.append(depth)
            }
        }
        guard values.count >= 2 else { return nil }
        values.sort()
        let median = values[values.count / 2]
        let agreeing = values.filter { abs($0 - median) <= 0.25 }
        guard agreeing.count >= 2 else { return nil }
        return agreeing[agreeing.count / 2]
    }

    // Seconds the device has spent asleep since boot: the gap between the continuous and the absolute clock.
    private func timeAsleep() -> TimeInterval {
        // The clocks are read one after the other, so the difference can come out slightly negative
        // on a device that hasn't slept.
        let continuous = TimeInterval(clock_gettime_nsec_np(CLOCK_MONOTONIC_RAW))
        let absolute = TimeInterval(clock_gettime_nsec_np(CLOCK_UPTIME_RAW))
        return max(0, continuous - absolute) / 1_000_000_000
    }

    // Returns where in the left image to look for the person: around where their remembered joints
    // project into this frame, or the whole image when there's nothing to go on.
    private func searchRegion(for bodyMemory: [BodyJoint: SIMD3<Float>],
                              calibration: StereoCalibration?,
                              originFromCamera: simd_float4x4?) -> CGRect {
        let wholeImage = CGRect(x: 0, y: 0, width: 512, height: 512)

        guard let calibration, let originFromCamera, bodyMemory.count >= 4 else {
            return ProbPoseEstimator.region(forBoundingBox: wholeImage)
        }

        let cameraFromOrigin = originFromCamera.inverse
        let pixels = bodyMemory.values.compactMap { position -> CGPoint? in
            let cameraPoint = cameraFromOrigin * SIMD4<Float>(position, 1)
            return calibration.pixel(forCameraPoint: SIMD3<Float>(cameraPoint.x, cameraPoint.y, cameraPoint.z))
        }
        guard pixels.count >= 4 else {
            return ProbPoseEstimator.region(forBoundingBox: wholeImage)
        }

        let xs = pixels.map(\.x)
        let ys = pixels.map(\.y)
        var box = CGRect(x: xs.min()!, y: ys.min()!, width: xs.max()! - xs.min()!, height: ys.max()! - ys.min()!)
        // Joints sit inside the body's outline, so grow the box to cover the head, hands, and feet.
        box = box.insetBy(dx: -box.width * 0.1, dy: -box.height * 0.1)

        // A box this small or large comes from a bad projection rather than a person.
        guard max(box.width, box.height) >= 64, max(box.width, box.height) <= 4096 else {
            return ProbPoseEstimator.region(forBoundingBox: wholeImage)
        }
        return ProbPoseEstimator.region(forBoundingBox: box)
    }

}
#endif
