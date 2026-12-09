import Foundation
import Observation
import QuartzCore
import simd
import ReachGuidanceNative

private final class GuidedFlowHandle {
    let pointer = RC_ReachCreateFlow()!
    deinit { RC_ReachDestroyFlow(pointer) }
}

@MainActor @Observable
final class ReachSession {
    enum Phase { case welcome, setup, positioning, calibrating, checking, movementPreview, measuring, completed, failed }
    var phase: Phase = .welcome {
        didSet {
            guard phase != oldValue else { return }
            // Rewatching preparation returns to guidance for the same movement/view.
            if phase == .calibrating && oldValue != .movementPreview { resetInstruction() }
            log("phase_\(oldValue)_ended")
            log("phase_\(phase)_started")
        }
    }
    var hand: AffectedHand = .right
    var configuration = ReachConfiguration()
    var presentationAttemptID: String? {
        guard frameID != nil else { return nil }
        return ballAttempt.uuidString
    }
    static let startMarkerRadius: Float = 0.045
    private let guidedFlow = GuidedFlowHandle()
    private(set) var showsReturnReminder = false
    static let lowestReadyPalmHeight: Float = -0.38 // relative to the seated head, in metres
    // A packet observed before the current placement cue cannot fix the next start.
    private var lastGuidedPreparationTime = -Double.infinity
    private var sweepPreparationCueAcknowledged = false
    private(set) var isAnnouncingSweepRetry = false
    private var sweepStroke = ReachPalmPath.StrokeTracker()
    private var lastSweepPathTime: Double?
    var isGuidingReturn: Bool {
        phase == .measuring && ballGuidance.elapsed >= ReachContinuousSweep.returnStart
    }
    var isSweepGuideMoving: Bool {
        phase == .measuring && !isUserPaused &&
            (ballGuidance.state == .outbound || ballGuidance.state == .returning)
    }
    var progressForSpatialBackdrop: Double {
        if showsMovementCompletionCheck { return 1 }
        guard phase == .measuring else { return 0 }
        return min(0.97, ballGuidance.progress)
    }

    // Bilateral readiness specifically asks for both hands in front of the wearer.
    static func isHandVisible(_ point: SIMD3<Float>, from device: simd_float4x4) -> Bool {
        let local = device.inverse * SIMD4(point, 1)
        let depth = -local.z
        guard depth > 0 else { return false }
        let yaw = abs(atan2(local.x, depth))
        let pitch = abs(atan2(local.y, hypot(local.x, depth)))
        return yaw <= 55 * .pi / 180 && pitch <= 45 * .pi / 180
    }
    @ObservationIgnored var narrationFinished: ((Int) -> Bool)?
    var isAnnouncingMovement: Bool {
        phase == .movementPreview && !isUserPaused && !showsStartRecognitionCheck
    }
    var movementTrackingHint: String? {
        if currentDevice == nil { return DynoLanguage.localized("고개를 들고 공을 다시 바라봐 주세요.") }
        return nil
    }
    var pendingMovementTrackingHint: String? {
        return narrationFinished?(ReachCueIndex.movement(Self.stage)) == false ? nil : movementTrackingHint
    }
    private var preparationHint: String?
    private var preparationHintSince = 0.0
    var visiblePreparationHint: String? {
        lastTickTime - preparationHintSince >= 1.25 ? preparationHint : nil
    }
    private func setPreparationHint(_ hint: String?, at now: Double) {
        if preparationHint != hint { preparationHint = hint; preparationHintSince = now }
    }
    // Presentation-only check intervals; no check or tone can complete a movement.
    let checkFeedbackSeconds: Double = 0.9
    private(set) var completedMovementFeedback: ReachRoute?
    private var completionBallLocalPosition: SIMD3<Float>?
    private(set) var feedbackID = ""
    private(set) var feedbackKind = ""
    var showsMovementCompletionCheck: Bool { completedMovementFeedback != nil }
    private func emitCheck(_ kind: String) {
        feedbackID = "\(ballAttempt)/\(hand.rawValue)/\(currentRoute.rawValue)/\(kind)"; feedbackKind = kind
    }
    var showsStartRecognitionCheck: Bool {
        phase == .movementPreview && !isUserPaused && routeElapsed < checkFeedbackSeconds
    }

    func isHandPlacedTowardsBall(_ palm: SIMD3<Float>, head: SIMD3<Float>) -> Bool {
        let shoulder = headLocalPosition(head) +
            (guidanceBodyReference?.shoulder ?? ReachGuidanceBodyReference.make(hand: hand).shoulder)
        let reach = headLocalPosition(palm) - shoulder
        return RC_ReachPointsToward(RCReachPoint(reach), RCReachPoint(ReachContinuousSweep.start - shoulder)) != 0
    }
    // Only reject a rapid transverse or retreating sample when the sensor has
    // already observed its direction. A first observation has no velocity condition.
    private func isSweepingPastGuide(from previous: SIMD3<Float>?, to palm: SIMD3<Float>, interval: Double) -> Bool {
        guard let previous, interval > 0, interval <= 0.15 else { return false }
        return RC_ReachSweeping(RCReachPoint(palm - previous), RCReachPoint(ballPosition - previous), interval) != 0
    }

    private(set) var guidanceBodyReference: ReachGuidanceBodyReference?
    // Optional calibrated shoulder is supplied in the INITIAL frozen head frame.
    func configureBodyGuidance(shoulder: SIMD3<Float>? = nil) {
        let reference = ReachGuidanceBodyReference.make(hand: hand, shoulder: shoulder)
        guidanceBodyReference = reference
    }
    private(set) var ballGuidance = ReachBallGuidance()
    private var ballKey = ""
    private var ballAttempt = UUID()
    var ballPosition: SIMD3<Float> {
        if showsMovementCompletionCheck, let position = completionBallLocalPosition { return worldPosition(position) }
        return worldPosition(ReachContinuousSweep.position(progress: ballGuidance.progress, hand: hand))
    }
    private(set) var spatialGuidanceRequested = false
    var canRequestSpatialGuidance: Bool {
        spaceIsOpen && !waitingForBothHands && frameID != nil &&
            !isUserPaused && !spatialGuidanceRequested && phase == .checking
    }
    func requestSpatialGuidance() {
        guard canRequestSpatialGuidance else { return }
        spatialGuidanceRequested = true
        phase = .calibrating
    }
    private func updateBallGuidance(now: Double) {
        let visible = spatialGuidanceRequested && spaceIsOpen && !waitingForBothHands &&
            [.calibrating, .movementPreview, .measuring].contains(phase)
        let key = visible ? "\(ballAttempt)/\(hand.rawValue)/\(currentRoute.rawValue)" : ""
        if key != ballKey { ballGuidance.reset(); ballKey = key }
        guard visible else { return }
        let advancing = phase == .measuring && currentDevice != nil && !isUserPaused
        let elapsed = RC_ReachGuideClock(guidedFlow.pointer, now, advancing ? 1 : 0)
        ballGuidance.setElapsed(elapsed, advancing: advancing)
        showsReturnReminder = phase == .measuring && RC_ReachNeedsReminder(guidedFlow.pointer, ReachContinuousSweep.duration) != 0
    }
    var isDemo = false
    var spaceIsOpen = false
    var isOpening = false
    var mainWindowHidden = false
    var errorMessage: String?
    private(set) var targetWorld = SIMD3<Float>(0, 1.1, -0.5)
    private(set) var palmWorld: SIMD3<Float>?
    private(set) var baseline = SIMD3<Float>.zero // Frozen initial head origin.
    private(set) var initialHandWorld: SIMD3<Float>?
    private(set) var isUserPaused = false
    private(set) var showHandRecovery = false
    private var missingDisplayTime: Double = 0
    private var recoveryDisplayTime: Double = 0
    private(set) var right = SIMD3<Float>(1, 0, 0)
    private(set) var forward = SIMD3<Float>(0, 0, -1)
    private(set) var baselineHead = SIMD3<Float>.zero
    private var currentDevice: simd_float4x4?
    var canConfirmSeat: Bool { currentDevice != nil }
    private static let stage = 0
    private(set) var samples: [ReachSample] = []
    private(set) var report: ReachReport?
    private(set) var routeObservations: [RouteObservation] = []
    private(set) var validTrackingSeconds: Double = 0
    private(set) var missingTrackingSeconds: Double = 0
    private(set) var handSpeed: Float = 0
    private(set) var headMovementNotice = false
    private(set) var sweeps: SweepLevels = .preview
    private(set) var environmentHasObservation = false
    private(set) var detectedSurfaceCount = 0
    private var environmentChecks: [EnvironmentCheck] = []
    private var guideHistory: [PersonalGuideSnapshot] = []
    private var latestEnvironment = EnvironmentSnapshot(isRunning: false, surfaces: [])
    private var lastEnvironmentKey = ""
    private(set) var guideObstructed = false
    private(set) var environmentWarning = ""
    private(set) var trackingFrames: [TrackingFrame] = []
    private(set) var trackingGaps: [TrackingGap] = []
    private var openTrackingGap: Int?
    private var currentTrackingState = HandTrackingState()
    private var trackingGap = false
    private var observationRejection: String?
    private var tracker = HandTrackingService()
    private var startedAt: Double = 0
    private var previousTick: Double = 0
    private var lastTickTime: Double = 0
    private var preparationSource: Double?
    private func resetInstruction() {
        interruptPreparation()
    }
    private func interruptPreparation() {
        setPreparationHint(nil, at: lastTickTime)
        preparationSource = nil; RC_ReachBreakHold(guidedFlow.pointer)
    }
    private func fixMovementStart(_ start: SIMD3<Float>, landmark: ReachMeasurementLandmark) {
        movementStartWorld = start
        movementStartLandmark = landmark
        if initialHandWorld == nil { initialHandWorld = start }
        routeElapsed = 0
        phase = .movementPreview
        log("movement_start_fixed_automatically")
        emitCheck("recognition")
    }
    // Opt-in, rate-limited diagnostics; not persisted as patient raw/workspace data.
    struct AutomaticCompletionDiagnostic: Encodable {
        var time: Double
        var frameID: String?
        var isSynthetic: Bool
        var hand: AffectedHand
        var route: ReachRoute
        var blocker: String
        var tracking: HandTrackingState
        var sourceAge: Double?
        var tickInterval: Double?
        var environmentHasObservation: Bool
        var surfaceCount: Int
        var detector: RoundTripDetector.Diagnostic
    }
    private(set) var automaticCompletionDiagnostic: AutomaticCompletionDiagnostic?
    private var lastAutomaticDiagnosticLog = -Double.infinity
    private var lastRecord: Double = 0
    private var lastRaw: (position: SIMD3<Float>, time: Double)?
    private var sampleStartForRoute = 0
    private var roundTripDetector = RoundTripDetector()
    private(set) var movementStartWorld: SIMD3<Float>?
    private var startPalmCorrection: ReachPalmCorrection?
    private var movementStartLandmark: ReachMeasurementLandmark?
    var movementReturnRadius: Float { RC_ReachReturnRadius() }
    private var events: [SessionEvent] = []
    var waitingForBothHands = false
    var onRecognitionTick: ((Double, simd_float4x4?) -> Void)?
    var onRecalibration: (() -> Void)?
    var onMovementCompleted: ((ReachRoute) -> Void)?
    var onSweepInterrupted: (() -> Void)?
    var onReferenceLocked: (() -> Void)?
    private(set) var rawObservations: [ReachRawObservation] = []
    var recordedEvents: [SessionEvent] { events }
    private(set) var frameID: String?
    private var segmentID = 0
    private var lastSourceTime: Double?
    func measurementFrame(worldEpochID: String) -> ReachFrame? {
        guard let frameID else { return nil }
        return ReachFrame(id:frameID,worldEpochID:worldEpochID,origin:baseline,right:right,forward:forward)
    }
    func useReference(_ frame: ReachFrame) {
        let m = frame.canonicalWorldFromMeasurement
        frameID = frame.id; baseline = [m[12],m[13],m[14]]; baselineHead = baseline
        right = [m[0],m[1],m[2]]; forward = [-m[8],-m[9],-m[10]]
        configureBodyGuidance()
        phase = .checking; log("shared_bilateral_reference_restored")
    }

    private var routeElapsed: Double = 0
    private var acknowledgementStart = SIMD3<Float>.zero
    private var acknowledgementHand = SIMD3<Float>.zero

    var measurementRoutes: [ReachRoute] {
        [.continuousSweep]
    }
    let currentRoute: ReachRoute = .continuousSweep
    var active: Bool { ![.welcome, .setup, .completed, .failed].contains(phase) }
    var trackingDetail: String {
        if isDemo { return DynoLanguage.localized("시뮬레이션 손 · 실제 센서 인식이 아니에요") }
        if isUserPaused { return DynoLanguage.localized("휴식 중 · 기록하지 않아요") }
        if let reason = observationRejection { return reason }
        if let value = tracker.latest {
            let age = CACurrentMediaTime()-value.time
            if age > configuration.staleSeconds {
                return DynoLanguage.formatted("손 좌표 갱신이 늦어지고 있어요 · %1$@ ms 전 데이터 · 기록 제외", "\(Int(max(age,0)*1000))")
            }
            if currentDevice == nil { return DynoLanguage.localized("손은 인식했어요 · 머리 위치를 확인 중이라 기록은 기다려요") }
        }
        return tracker.statusMessage
    }
    func prepare(demo: Bool) {
        resetInstruction()
        startedAt = 0; lastTickTime = 0
        RC_ReachResetFlow(guidedFlow.pointer); showsReturnReminder = false
        rawObservations = []; frameID = nil; segmentID = 0; lastSourceTime = nil; lastGuidedPreparationTime = -.infinity
        sweepPreparationCueAcknowledged = false
        isAnnouncingSweepRetry = false; sweepStroke = .init(); lastSweepPathTime = nil
        roundTripDetector = RoundTripDetector(); movementStartWorld = nil; movementStartLandmark = nil; startPalmCorrection = nil
        automaticCompletionDiagnostic = nil; lastAutomaticDiagnosticLog = -Double.infinity
        showHandRecovery = false; missingDisplayTime = 0; recoveryDisplayTime = 0
        isDemo = demo
        trackingFrames = []; trackingGaps = []; openTrackingGap = nil
        samples = []; report = nil; events = []; errorMessage = nil
        routeObservations = []; validTrackingSeconds = 0; missingTrackingSeconds = 0
        completedMovementFeedback = nil; completionBallLocalPosition = nil
        feedbackID = ""; feedbackKind = ""
        ballAttempt = UUID(); ballKey = ""; ballGuidance.reset(); spatialGuidanceRequested = false
        phase = .positioning; currentDevice = nil; baselineHead = .zero
        lastRaw = nil
        sampleStartForRoute = 0
        palmWorld = nil; initialHandWorld = nil; isUserPaused = false; handSpeed = 0; headMovementNotice = false
        sweeps = .preview; environmentChecks = []; guideHistory = []
        environmentHasObservation = false; detectedSurfaceCount = 0; lastEnvironmentKey = ""
        guideObstructed = false; environmentWarning = ""; trackingGap = false; observationRejection = nil
        resetObservationProgress()
    }

    // Full-flow recognition supplies the head transform from the same provider packet.
    // Reuse the original frozen-head coordinate construction without changing #69's action.
    func confirmRecognitionReference(_ device: simd_float4x4) {
        guard phase == .positioning, (0..<4).allSatisfy({ column in (0..<4).allSatisfy { device[column][$0].isFinite } }) else { return }
        currentDevice = device; confirmSeatReference()
    }
    func confirmSeatReference() {
        guard phase == .positioning, let device = currentDevice else { return }
        baselineHead = SIMD3<Float>(device.columns.3.x, device.columns.3.y, device.columns.3.z)
        var f = -SIMD3<Float>(device.columns.2.x, 0, device.columns.2.z)
        if simd_length(f) < 0.1 { f = [0, 0, -1] }
        forward = simd_normalize(f); right = simd_normalize(simd_cross(forward, [0, 1, 0]))
        baseline = baselineHead; frameID = UUID().uuidString
        configureBodyGuidance()
        phase = .checking; lastRaw = nil
        log("initial_head_reference_locked")
        onReferenceLocked?()
    }
    func headLocalPosition(_ world: SIMD3<Float>) -> SIMD3<Float> {
        let d = world - baselineHead
        return [simd_dot(d, right), d.y, -simd_dot(d, forward)]
    }

    func run() async {
        let now = CACurrentMediaTime()
        startedAt = now; previousTick = now; lastRecord = now; lastTickTime = now
        defer { tracker.stop() }
        if !isDemo {
            do { try await tracker.start(hand: hand) }
            catch is CancellationError { return }
            catch { errorMessage = error.localizedDescription; phase = .failed; return }
        }
        while !Task.isCancelled && spaceIsOpen {
            let now = CACurrentMediaTime()
            let dt = min(max(now - previousTick, 0), 0.06)
            previousTick = now
            if let error = tracker.errorMessage, !isDemo {
                errorMessage = error; phase = .failed; return
            }
            if phase == .completed || phase == .failed { return }
            var palm: SIMD3<Float>?
            let device: simd_float4x4?
            if isDemo {
                var transform = matrix_identity_float4x4
                transform.columns.3 = SIMD4<Float>(0, 1.35, 0, 1)
                device = transform
                if phase == .calibrating {
                    palm = worldPosition(ReachContinuousSweep.start)
                } else if phase == .positioning || phase == .checking {
                    palm = SIMD3<Float>(hand.sign * 0.12 + sin(Float(now) * 2) * 0.003, 1.23, -0.65)
                } else if ProcessInfo.processInfo.arguments.contains("--demo-still") {
                    // QA only: simulate the user's explicit completion after a stationary observation.
                    palm = initialHandWorld ?? baseline
                    if phase == .measuring && routeElapsed > 4 { requestDirectionComplete() }
                } else if phase == .measuring {
                    // Use the same fixed blue start at both ends of the synthetic round trip.
                    palm = demoPalmPosition(progress: Float(min(routeElapsed / ReachContinuousSweep.duration, 1)))

                } else { palm = initialHandWorld ?? baseline }
            } else {
                tracker.refreshDevice(at: now, allowWristReference: phase == .measuring)
                device = tracker.deviceTransform
                if let value = tracker.latest, ReachGeometry.isFresh(now: now, timestamp: value.time, maximumAge: configuration.staleSeconds) {
                    palm = value.palm
                } else { palm = nil }
            }
            // Explicit synthetic loss only for simulator QA; real observations are untouched.
            if isDemo && ProcessInfo.processInfo.arguments.contains("--demo-tracking-gaps") && phase == .measuring {
                let elapsed = now-startedAt
                if [14.0,30.0,46.0].contains(where: { elapsed >= $0 && elapsed < $0+1 }) { palm = nil }
            }
            var environment = isDemo ? EnvironmentSnapshot.demoClear : tracker.environmentSnapshot
            if isDemo && (ProcessInfo.processInfo.arguments.contains("--demo-obstacle") ||
                (ProcessInfo.processInfo.arguments.contains("--demo-obstacle-clears") && now-startedAt < 9)) {
                var table = matrix_identity_float4x4
                table.columns.3 = SIMD4<Float>(palm ?? baseline, 1)
                environment.surfaces.append(DetectedSurface(kind: DynoLanguage.localized("책상·테이블"), worldFromSurface: table, width: 0.8, depth: 0.8))
            }
            if isDemo && ProcessInfo.processInfo.arguments.contains("--demo-no-surfaces") { environment.surfaces = [] }
            tick(now: now, dt: dt, palm: palm, device: device, environment: environment, worldCorrection: isDemo ? nil : tracker.latest?.correction)
            do { try await Task.sleep(for: .milliseconds(33)) } catch { return }
        }
    }

    // Synthetic dimensions only. Real observations and movement definitions are untouched.
    func demoPalmPosition(progress: Float) -> SIMD3<Float> {
        worldPosition(ReachContinuousSweep.position(progress: Double(progress), hand: hand))
    }

    private func tick(now: Double, dt: Double, palm: SIMD3<Float>?, device: simd_float4x4?, environment: EnvironmentSnapshot? = nil, trackingState: HandTrackingState? = nil, sourceTime: Double? = nil, worldCorrection: ReachPalmCorrection? = nil) {
        let tickInterval = lastTickTime > 0 ? now-lastTickTime : nil
        lastTickTime = now
        observationRejection = nil
        if waitingForBothHands { onRecognitionTick?(now, device) }
        var state = trackingState ?? (isDemo ? HandTrackingState(providerRunning: true, handTracked: palm != nil,
            skeletonAvailable: palm != nil, wristTracked: palm != nil, middleFingerKnuckleTracked: palm != nil) : tracker.trackingState)
        if isDemo && trackingState == nil {
            state.positionSource = "trackedPalmCenter"
            state.positionEstimated = false
            state.trackedKnuckleCount = palm == nil ? 0 : 3
        }
        let landmark = state.directGuidanceLandmark
        let localCorrection = worldCorrection.flatMap { correction -> ReachPalmCorrection? in
            guard landmark == .wrist, correction.isValid else { return nil }
            let delta = correction.offset.vector
            return ReachPalmCorrection(offset: Position3D([simd_dot(delta, right), delta.y, -simd_dot(delta, forward)]), source: correction.source)
        }
        let supportedSource = landmark != nil
        currentTrackingState = state
        let preparationTime = sourceTime ?? tracker.latest?.time ?? now
        let observedPhase = phase
        let observedRoute = currentRoute
        let observedSegment = segmentID
        let observing = phase == .measuring && !isUserPaused
        let source = sourceTime ?? (isDemo ? now : tracker.latest?.time)
        let wristPathSource = observing && state.isWristReferencedPalm
        var acceptedWristEstimate = false
        var repeatedSourceFrame = false
        var evaluatedReturnRadius: Float?
        var shouldAdvance = false
        var accepted = false
        var lossReason = TrackingLossReason.handUnavailable
        defer {
            let time = max(0, now - startedAt)
            var needsSweepRetry = observing &&
                lastSweepPathTime.map { time - $0 > ReachPalmPath.maximumRecoveryInterval } == true
            updateRecoveryPresentation(dt: dt)
            if observing && !repeatedSourceFrame {
                if !accepted { RC_ReachClearDeparture(guidedFlow.pointer) }
                recordTrackingQuality(now: now, dt: dt, accepted: accepted, reason: lossReason, state: state)
            }
            if observing, !repeatedSourceFrame, let frameID {
                let recordPosition = state.positionSource == "wristReferencedPalm" && !acceptedWristEstimate ? nil : palm
                let finite = recordPosition.flatMap { $0.allFinite ? Position3D(localPosition($0)) : nil }
                let duplicate = source != nil && source == lastSourceTime
                let include = accepted && !duplicate
                let reason: String
                if acceptedWristEstimate { reason = "wristReferencedPalm" }
                else if !accepted { reason = state.positionEstimated == true && !wristPathSource ? "estimatedDisplayOnly" : lossReason.rawValue }
                else { reason = duplicate ? "duplicateSourceObservation" : "valid" }
                let sequence = (rawObservations.last?.sequence ?? -1) + 1
                let row = ReachRawObservation(id:"\(hand.rawValue)-\(sequence)",sequence:sequence,
                    time:time,sourceTimeKnown:source != nil,sourceTime:source,hand:hand,route:observedRoute,phase:String(describing:observedPhase),
                    frameID:frameID,segmentID:observedSegment,position:finite,jointMethod:state.positionSource ?? "wrist-middleFingerKnuckle midpoint",tracking:state,trackingFlags:ReachTrackingFlag.flags(state),inclusion:include ? "observed":"excluded",reason:reason,boundaryContext:observedPhase == .measuring ? movementStartWorld.map { start in
                        ReachBoundaryContext(startPosition:Position3D(localPosition(start)),excursionConfirmed:roundTripDetector.hasExcursion,
                            returnObserved:shouldAdvance,returnRadius:evaluatedReturnRadius ?? movementReturnRadius)
                    }:nil, palmCorrection: include ? localCorrection : nil)
                rawObservations.append(row)
                if let point = sweepStroke.append(row) {
                    lastSweepPathTime = time
                    needsSweepRetry = needsSweepRetry || point.stroke > 1
                }
                // Keep the high-water mark across lost, stale, or reordered packets.
                if supportedSource || wristPathSource, palm?.allFinite == true, let source, source.isFinite, source <= now, source > (lastSourceTime ?? -.infinity) {
                    lastSourceTime = source
                }
                if observing && !include { segmentID += 1 }
            }
            if observedPhase == .measuring && !repeatedSourceFrame {
                updateAutomaticDiagnostic(now:now,tickInterval:tickInterval,accepted:accepted,reason:lossReason,state:state,completed:shouldAdvance && !needsSweepRetry)
            }
            if needsSweepRetry, let onSweepInterrupted {
                onSweepInterrupted()
            } else {
                if shouldAdvance { completeMovement(reason: .automaticRoundTrip) }
                updateBallGuidance(now: now)
            }
        }
        latestEnvironment = environment ?? (isDemo ? .demoClear : tracker.environmentSnapshot)
        environmentHasObservation = latestEnvironment.hasObservation; detectedSurfaceCount = latestEnvironment.surfaces.count
        if let device {
            let p = device.columns.3
            if p.x.isFinite && p.y.isFinite && p.z.isFinite { currentDevice = device }
            else { currentDevice = nil }
        } else { currentDevice = nil }
        if phase == .positioning {
            palmWorld = palm.flatMap { p in p.x.isFinite && p.y.isFinite && p.z.isFinite ? p : nil }
            if let p = palmWorld { targetWorld = p }
            if isDemo && now - startedAt > 1 { confirmSeatReference() }
            return
        }
        if waitingForBothHands { return }
        if showsMovementCompletionCheck {
            // No hand samples, new start candidate, or ball clock during completion feedback.
            let activeTime = !isUserPaused && currentDevice != nil ? dt : 0
            if RC_ReachFinishCheck(guidedFlow.pointer, activeTime, checkFeedbackSeconds) != 0 {
                completedMovementFeedback = nil
                finish(completed: true)
                onMovementCompleted?(currentRoute)
            }
            return
        }
        if isUserPaused {
            lastGuidedPreparationTime = now
            interruptPreparation()
            lastRaw = nil; handSpeed = 0; palmWorld = nil
            return
        }
        if isAnnouncingSweepRetry {
            if narrationFinished?(ReachCueIndex.sweepRetry) != false { isAnnouncingSweepRetry = false }
            return
        }
        if phase == .movementPreview {
            // Start is already locked. The confirmation display cannot add hand samples.
            routeElapsed = RC_ReachRecognitionClock(guidedFlow.pointer, currentDevice != nil ? dt : 0)
            beginMovement()
            return
        }
        if phase == .calibrating {
            guard spatialGuidanceRequested else {
                lastGuidedPreparationTime = now
                interruptPreparation()
                palmWorld = nil
                return
            }
            if !sweepPreparationCueAcknowledged {
                guard narrationFinished?(ReachCueIndex.preparation(Self.stage)) != false else { return }
                sweepPreparationCueAcknowledged = true
                lastGuidedPreparationTime = now
            }
            let valid = source.map { ReachGeometry.isFresh(now: now, timestamp: $0, maximumAge: 0.15) } == true &&
                palm?.allFinite == true && currentDevice != nil &&
                state.providerRunning != false && state.handTracked != false && state.skeletonAvailable != false &&
                state.hasMeasurementPosition &&
                ReachGeometry.isFresh(now: now, timestamp: preparationTime, maximumAge: configuration.staleSeconds)
            guard valid, let landmark, let palm, let device = currentDevice else {
                setPreparationHint(currentDevice == nil ? DynoLanguage.localized("고개를 들고 공을 바라봐 주세요.") : nil, at: now)
                preparationSource = nil
                RC_ReachBreakHold(guidedFlow.pointer)
                palmWorld = nil
                if !trackingGap { log("tracking_gap_stage_retained", now) }
                trackingGap = true
                return
            }
            guard preparationTime > lastGuidedPreparationTime else { return }
            lastGuidedPreparationTime = preparationTime
            if let previous = preparationSource, preparationTime <= previous { return }
            let interval = preparationSource.map { preparationTime - $0 } ?? 0
            if interval > 0.30 { interruptPreparation() }
            preparationSource = preparationTime
            let head = SIMD3<Float>(device.columns.3.x, device.columns.3.y, device.columns.3.z)
            if trackingGap { log("tracking_recovered_without_resume_gate", now); trackingGap = false }
            let previousPalm = palmWorld
            palmWorld = palm; targetWorld = palm
            let known = state.providerRunning == true && state.handTracked == true && state.skeletonAvailable == true && state.hasKnownMeasurementPosition
            setPreparationHint(nil, at: now)
            guard known, isHandPlacedTowardsBall(palm, head: head),
                  !isSweepingPastGuide(from: previousPalm, to: palm, interval: interval) else {
                RC_ReachBreakHold(guidedFlow.pointer)
                return
            }
            if RC_ReachObserveHold(guidedFlow.pointer, preparationTime, palm.x, palm.y, palm.z) != 0 {
                startPalmCorrection = localCorrection
                fixMovementStart(palm, landmark: landmark)
            }
            return
        }
        if phase == .completed { return }
        handSpeed = 0
        if observing, let source {
            let fresh = ReachGeometry.isFresh(now: now, timestamp: source, maximumAge: 0.15)
            if fresh && source == lastSourceTime && (supportedSource || wristPathSource) && state.providerRunning == true &&
                palm?.allFinite == true && currentDevice != nil {
                // The poll outran the sensor. There is no new sample or tracking gap.
                repeatedSourceFrame = true
                return
            }
            if !fresh || lastSourceTime.map({ source < $0 }) == true {
                lossReason = .staleObservation
                missingTrackingSeconds += dt
                roundTripDetector.invalidateContinuity()
                palmWorld = nil
                trackingGap = true
                return
            }
        }
        guard !observing || (source != nil && state.providerRunning == true),
              supportedSource || wristPathSource, let palm, let device = currentDevice, palm.x.isFinite, palm.y.isFinite, palm.z.isFinite,
              state.providerRunning != false, state.handTracked != false, state.skeletonAvailable != false,
              state.hasMeasurementPosition || wristPathSource else {
            if currentDevice == nil { lossReason = .headUnavailable }
            else if state.providerRunning == false { lossReason = .providerUnavailable }
            else if state.handTracked == false { lossReason = .handNotTracked }
            else if state.skeletonAvailable == false { lossReason = .skeletonUnavailable }
            else if state.wristTracked == false { lossReason = .wristNotTracked }
            else if state.middleFingerKnuckleTracked == false { lossReason = .knuckleNotTracked }
            else if observing && source == nil { lossReason = .staleObservation }
            else if observing && state.providerRunning != true { lossReason = .providerUnavailable }
            else if palm != nil { lossReason = .invalidCoordinates }
            else if let value = tracker.latest, now-value.time > configuration.staleSeconds { lossReason = .staleObservation }
            if phase == .measuring { missingTrackingSeconds += dt; roundTripDetector.invalidateContinuity() }
            palmWorld = nil
            if !trackingGap { log("tracking_gap_stage_retained", now) }
            trackingGap = true
            return
        }
        // Drop teleport-like frame outliers. Use the next fresh frame as a new raw reference.
        let oldRaw = lastRaw; lastRaw = (palm, now)
        if let oldRaw, now - oldRaw.time < 0.15,
           simd_distance(palm, oldRaw.position) > 0.08 {
            if phase == .measuring { missingTrackingSeconds += dt; roundTripDetector.invalidateContinuity() }
            lossReason = .positionJump
            palmWorld = nil
            observationRejection = DynoLanguage.localized("갑작스러운 손 좌표 변화가 감지돼 이번 위치를 기록에서 제외했어요")
            if !trackingGap { log("outlier_dropped_stage_retained", now) }; trackingGap = true; return
        }
        if let oldRaw, now > oldRaw.time, now - oldRaw.time < 0.25 {
            handSpeed = simd_distance(palm, oldRaw.position) / Float(now - oldRaw.time)
        }
        if wristPathSource {
            // Current tracked wrist + the most recent measured palm offset. It may extend the
            // drawn path and derived ROM, but can never fix a start, excursion or return.
            acceptedWristEstimate = true
            lossReason = .knuckleNotTracked
            missingTrackingSeconds += dt
            palmWorld = palm
            roundTripDetector.invalidateContinuity()
            return
        }
        accepted = true; lossReason = .valid
        if phase == .measuring { validTrackingSeconds += dt }
        palmWorld = palm
        let head = SIMD3<Float>(device.columns.3.x, device.columns.3.y, device.columns.3.z)
        if trackingGap { log("tracking_recovered_without_resume_gate", now); trackingGap = false }
        // Head translation is only an observation, not a reliable torso-posture detector.
        headMovementNotice = simd_distance(head, baselineHead) > configuration.headTranslationLimit
        if phase == .measuring {
            let previous = oldRaw.map { now - $0.time <= 0.25 ? $0.position : palm } ?? palm
            let kinds = EnvironmentGeometry.handConflicts(from: previous, to: palm,
                surfaces: latestEnvironment.surfaces, margin: configuration.obstacleMargin)
            guideObstructed = !environmentHasObservation || !kinds.isEmpty
            environmentWarning = !environmentHasObservation ? DynoLanguage.localized("주변 면 인식이 갱신 중이에요. 동반자와 공간을 확인해주세요.") :
                (kinds.isEmpty ? "" : DynoLanguage.localized("손의 이동이 감지된 면과 가까워요. 물건을 치우거나 다른 쪽으로 움직여주세요."))
            let key = "advisory-\(guideObstructed)-\(kinds)"
            if key != lastEnvironmentKey {
                environmentChecks.append(EnvironmentCheck(time: now-startedAt,
                    outcome: guideObstructed ? "inSessionHandProximityAdvisory" : "inSessionDetectedPlanesNoConflict",
                    routes: guideObstructed ? [currentRoute] : [], surfaceKinds: kinds))
                lastEnvironmentKey = key
            }
        }
        if phase == .measuring {
            routeElapsed += dt
            targetWorld = palm
            record(palm, now)
            if roundTripDetector.hasExcursion, let start = movementStartWorld {
                evaluatedReturnRadius = movementReturnRadius
                shouldAdvance = RC_ReachObserveSweepReturn(guidedFlow.pointer, simd_distance(palm, start),
                                                            ReachContinuousSweep.returnStart) != 0
            }
        }
    }

    func recalibrateSeat() {
        guard active else { return }
        if let onRecalibration {
            if isUserPaused { log("user_rest_ended"); isUserPaused = false }
            log("recalibration_requested"); onRecalibration(); return
        }
        let demo = isDemo; prepare(demo: demo)
        startedAt = CACurrentMediaTime(); previousTick = startedAt; lastRecord = startedAt
        log("seat_recalibration_all_observations_cleared")
    }
    private func resetObservationProgress() {
        routeElapsed = 0
    }
    func beginMovement() {
        guard phase == .movementPreview, !isUserPaused, let start = movementStartWorld,
              spatialGuidanceRequested, movementTrackingHint == nil else { return }
        let directionFinished = narrationFinished?(ReachCueIndex.movement(Self.stage)) != false
        guard RC_ReachBeginTravel(guidedFlow.pointer, checkFeedbackSeconds, directionFinished ? 1 : 0) != 0 else { return }
        sampleStartForRoute = samples.count
        resetObservationProgress()
        lastRecord = 0; lastRaw = nil; lastSourceTime = nil
        roundTripDetector = RoundTripDetector(); roundTripDetector.prime(start:start)
        automaticCompletionDiagnostic = nil
        phase = .measuring
        lastSweepPathTime = max(0, lastTickTime - startedAt)
        guideHistory.append(PersonalGuideSnapshot(route: currentRoute, bounds: sweeps, sourceSampleCount: samples.count))
        log("continuous_sweep_started")
    }
    func announceSweepRetry() {
        isAnnouncingSweepRetry = true
        emitCheck("sweepRetry")
    }
    func requestDirectionComplete() {
        guard phase == .measuring, !isUserPaused else { return }
        guard RC_ReachFinishManually(guidedFlow.pointer) != 0 else { return }
        completeMovement(reason: .userConfirmed)
    }
    private func completeMovement(reason: RouteEndReason) {
        guard phase == .measuring, !isUserPaused else { return }
        showsReturnReminder = false
        closeTrackingGap("routeEnded")
        completeRoute(reason: reason)
        log("observation_ended_\(reason.rawValue)")
        let completedRoute = currentRoute
        log("movement_completed_\(completedRoute.rawValue)")
        completionBallLocalPosition = ReachContinuousSweep.position(progress: ballGuidance.progress, hand: hand)
        completedMovementFeedback = completedRoute
        emitCheck("movementCompleted")
        phase = .calibrating
    }
    func toggleUserPause() {
        guard [.calibrating, .movementPreview, .measuring].contains(phase) else { return }
        if !isUserPaused { closeTrackingGap("userRest") }
        roundTripDetector.invalidateContinuity()
        RC_ReachRestFlow(guidedFlow.pointer)
        interruptPreparation()
        isUserPaused.toggle(); lastRaw = nil; handSpeed = 0; palmWorld = nil
        log(isUserPaused ? "user_rest_started" : "user_rest_ended")
    }

    func worldPosition(_ local: SIMD3<Float>) -> SIMD3<Float> {
        baseline + right * local.x + SIMD3<Float>(0, local.y, 0) - forward * local.z
    }
    func localPosition(_ world: SIMD3<Float>) -> SIMD3<Float> {
        let d = world - baseline
        return [simd_dot(d, right), d.y, -simd_dot(d, forward)]
    }
    private func record(_ palm: SIMD3<Float>, _ now: Double) {
        guard now - lastRecord >= 0.09 else { return }
        lastRecord = now
        samples.append(ReachSample(time: now - startedAt, route: currentRoute,
                                   position: Position3D(localPosition(palm)), target: Position3D(localPosition(targetWorld)),
                                   targetDistance: simd_distance(palm, targetWorld), environmentConflict: false, headPosition: Position3D(headLocalPosition(palm)), positionReference: "initialHead", trackingState: currentTrackingState))
        _ = roundTripDetector.observe(palm, time: now)
        movementStartWorld = roundTripDetector.start
    }
    private func updateAutomaticDiagnostic(now: Double, tickInterval: Double?, accepted: Bool,
        reason: TrackingLossReason, state: HandTrackingState, completed: Bool) {
        let detector = roundTripDetector.diagnostic(at:now)
        let blocker: String
        if isUserPaused { blocker = "userPaused" }
        else if !accepted { blocker = reason.rawValue }
        else if completed { blocker = "completed" }
        else if !detector.hasExcursion { blocker = "insufficientExcursion" }
        else { blocker = isGuidingReturn ? "awaitingObservedStartReentry" : "guideOutbound" }
        let diagnostic = AutomaticCompletionDiagnostic(time:max(0,now-startedAt),frameID:frameID,isSynthetic:isDemo,hand:hand,route:currentRoute,
            blocker:blocker,tracking:state,sourceAge:isDemo ? nil:tracker.latest.map { max(0,now-$0.time) },
            tickInterval:tickInterval,environmentHasObservation:environmentHasObservation,surfaceCount:detectedSurfaceCount,detector:detector)
        automaticCompletionDiagnostic = diagnostic
        #if DEBUG
        if ProcessInfo.processInfo.arguments.contains("--reach-auto-diagnostics"),
           completed || now-lastAutomaticDiagnosticLog >= 1 {
            lastAutomaticDiagnosticLog = now
            if let data = try? JSONEncoder().encode(diagnostic) {
                print("[ReachAuto] " + String(decoding:data,as:UTF8.self))
            }
        }
        #endif
    }

    private func updateRecoveryPresentation(dt: Double) {
        guard !isUserPaused, [.checking, .calibrating, .movementPreview, .measuring].contains(phase) else {
            showHandRecovery = false; missingDisplayTime = 0; recoveryDisplayTime = 0; return
        }
        if palmWorld == nil {
            recoveryDisplayTime = 0; missingDisplayTime += dt
            if missingDisplayTime >= 0.7 { showHandRecovery = true }
        } else {
            missingDisplayTime = 0
            if showHandRecovery {
                recoveryDisplayTime += dt
                if recoveryDisplayTime >= 0.35 { showHandRecovery = false; recoveryDisplayTime = 0 }
            }
        }
    }
    private func recordTrackingQuality(now: Double, dt: Double, accepted: Bool, reason: TrackingLossReason, state: HandTrackingState) {
        let time = max(0, now-startedAt)
        let age = isDemo ? nil : tracker.latest.map { max(0,now-$0.time) }
        trackingFrames.append(TrackingFrame(time: time, route: currentRoute, accepted: accepted,
            reason: reason, state: state, observationAge: age))
        if accepted { closeTrackingGap("recovered"); return }
        if openTrackingGap == nil {
            trackingGaps.append(TrackingGap(route: currentRoute, startTime: max(0,time-dt), endTime: time,
                duration: min(dt,time), reasons: [reason]))
            openTrackingGap = trackingGaps.count-1
        } else if let i = openTrackingGap {
            trackingGaps[i].endTime = time
            trackingGaps[i].duration = max(0,time-trackingGaps[i].startTime)
            if !trackingGaps[i].reasons.contains(reason) { trackingGaps[i].reasons.append(reason) }
        }
    }
    private func closeTrackingGap(_ cause: String) {
        if let i = openTrackingGap { trackingGaps[i].closedBy = cause }
        openTrackingGap = nil
    }
    private func log(_ kind: String, _ now: Double? = nil) {
        if phase == .measuring && ReachPalmPath.breaksStroke(kind) { sweepStroke.breakStroke() }
        segmentID += 1
        events.append(SessionEvent(time: max((now ?? lastTickTime) - startedAt, 0), kind: kind))
    }
    private func completeRoute(reason: RouteEndReason) {
        let values = Array(samples.dropFirst(sampleStartForRoute))
        routeObservations.removeAll { $0.route == currentRoute }
        routeObservations.append(RouteObservation(route: currentRoute, endReason: reason,
            exploredFraction: nil, sampleCount: values.count,
            observedDistance: ReachGeometry.supportedDistance(in: values), nearTargetFraction: nil))
    }
    func finish(completed: Bool) {
        guard report == nil else { return }
        closeTrackingGap("sessionEnded")
        if isUserPaused { log("user_rest_ended"); isUserPaused = false }
        if !completed && !samples.dropFirst(sampleStartForRoute).isEmpty { completeRoute(reason: .interrupted) }
        log(completed ? "routine_completed" : "session_interrupted")
        report = makeReport(completed: completed, includeEstimates: true)
        phase = .completed; palmWorld = nil; isUserPaused = false
    }
    // Checkpoints need report state for continuation, not a derived ReachWorkspace.
    func progressReport() -> ReachReport { makeReport(completed: false, includeEstimates: false) }
    private func makeReport(completed: Bool, includeEstimates: Bool) -> ReachReport {
        var value = ReachReport(hand: hand, isDemo: isDemo, completed: completed, configuration: configuration,
                             baselineWorld: Position3D(baseline), rightWorld: Position3D(right), forwardWorld: Position3D(forward),
                             samples: samples, events: events,
                             routes: routeObservations, validTrackingSeconds: validTrackingSeconds, missingTrackingSeconds: missingTrackingSeconds)
        value.palmMethod = rawObservations.first(where:{$0.inclusion == "observed"})?.jointMethod ?? "wrist-middleFingerKnuckle midpoint"
        value.sessionID = UUID() // Legacy per-arm report ID; parent record owns bilateral session/attempt identity.
        value.guidePolicy = ReachContinuousSweep.guidePolicy
        value.completionPolicy = "after the placement cue, one continuous second of fresh directional palm observations fixes the start. Recording and guide movement begin after the movement cue finishes. Completion requires observed excursion and a valid return to within 10 cm of that start once the guide enters its final arc."
        value.sweepLevels = SweepLevels.exploration(in: samples); value.environmentChecks = environmentChecks
        value.guideHistory = guideHistory
        value.trackingFrames = trackingFrames; value.trackingGaps = trackingGaps
        value.trackingQualityPolicy = "active measurement only; frame state is the latest provider/joint flags (null means unknown); time is seconds since session start; gaps span rejected polling intervals and close at their last observed invalid frame, not inferred spatial positions; preparation and deliberate rest excluded; no interpolation of missing hand positions; inference envelopes do not establish missing-space reachability"
        value.baselineHeadWorld = Position3D(baselineHead)
        value.initialHandWorld = initialHandWorld.map(Position3D.init)
        value.movementStartLandmark = movementStartLandmark
        value.startPalmCorrection = startPalmCorrection
        if includeEstimates {
            value.regionEstimates = ReachRegion.estimate(samples)
            value.spaceEnvelope = ReachEnvelope.estimate(samples)
        }
        return value
    }
    func spaceClosed() {
        spaceIsOpen = false
        tracker.stop()
        if active { finish(completed: false) }
    }
    func reset() { phase = .welcome; report = nil; errorMessage = nil }
}
