import Foundation
import Observation
import QuartzCore
import simd
import ReachGuidanceNative

private final class GuidedFlowHandle {
    let pointer = RC_ReachCreateFlow()!
    deinit { RC_ReachDestroyFlow(pointer) }
}

enum InstructionPlaybackEvent {
    case started(UUID), completed(UUID), failed(UUID)
}

@MainActor @Observable
final class ReachSession {
    enum Phase { case welcome, setup, positioning, calibrating, checking, spaceChecking, movementPreview, measuring, returning, trackingLost, posturePaused, completed, failed }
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
    // UI policy only. Isolated #69 callers retain their original self-paced start.
    var usesBallGuidance = false
    var usesHeadFixedROM = false
    static let guidedHoldSeconds: Double = 1
    static let startMarkerRadius: Float = 0.045
    private let guidedFlow = GuidedFlowHandle()
    private(set) var showsReturnReminder = false
    static let lowestReadyPalmHeight: Float = -0.38 // relative to the seated head, in metres
    // A packet observed before the current placement cue cannot fix the next start.
    private var lastGuidedPreparationTime = -Double.infinity
    var isGuidingReturn: Bool {
        usesHeadFixedROM && phase == .measuring && ballGuidance.elapsed >= ReachBallPathConfiguration.guidedReturnStart
    }
    var progressForSpatialBackdrop: Double {
        if showsStartRecognitionCheck || showsMovementCompletionCheck { return 1 }
        return phase == .measuring ? ballGuidance.progress : 0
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
    // Figma 690:1241: recognize a hand towards the guide; no video or contact gate.
    var usesHandPlacementPreparation = false
    // Product preparation: follow the cue from initial head-front to the route start.
    // Presentation only; this position is never an observed hand sample.
    // Opt-in preserves the isolated legacy measurement API.
    var observesBallStartBeforePlacement = false
    var ballStartObservationSeconds: Double = 2
    private var approachDuration: Double {
        usesHeadFixedROM ? ballStartObservationSeconds / ReachBallPathConfiguration.guidedSpeedScale : ballStartObservationSeconds
    }
    @ObservationIgnored var narrationFinished: ((Int) -> Bool)?
    var isAnnouncingMovement: Bool {
        usesHeadFixedROM && phase == .movementPreview && !isUserPaused && !showsStartRecognitionCheck
    }
    var movementTrackingHint: String? {
        guard usesHeadFixedROM else { return nil }
        if currentDevice == nil { return dynoText("고개를 들고 공을 다시 바라봐 주세요.", "Lift your head and look at the ball again.") }
        return nil
    }
    var pendingMovementTrackingHint: String? {
        narrationFinished?(ReachCueIndex.movement(routeIndex)) == false ? nil : movementTrackingHint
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
    var usesSpatialCheckFeedback = false
    var checkFeedbackSeconds: Double = 0.9
    private(set) var completedMovementFeedback: ReachRoute?
    private var completionFeedbackElapsed: Double = 0
    private var completionBallLocalPosition: SIMD3<Float>?
    private(set) var feedbackID = ""
    private(set) var feedbackKind = ""
    var showsMovementCompletionCheck: Bool { completedMovementFeedback != nil }
    var displayedRouteIndex: Int { completedMovementFeedback.flatMap { ReachRoute.allCases.firstIndex(of:$0) } ?? routeIndex }
    private func emitCheck(_ kind: String) {
        feedbackID = "\(ballAttempt)/\(hand.rawValue)/\(currentRoute.rawValue)/\(kind)"; feedbackKind = kind
    }
    // Product policy: dwell is observed BEFORE fixing a start, then record immediately.
    // Zero retains the original isolated protocol's short start + introduction delay.
    var startHoldBeforeFixingSeconds: Double = 0
    private var holdsBeforeFixingStart: Bool { usesHandPlacementPreparation && startHoldBeforeFixingSeconds > 0 }
    private(set) var ballStartObservationElapsed: Double = 0
    var isObservingBallStart: Bool {
        observesBallStartBeforePlacement && spatialGuidanceRequested &&
        [.checking,.spaceChecking,.calibrating].contains(phase) &&
        ballStartObservationElapsed < max(0,approachDuration)
    }
    var spatialPresentationAllowed: Bool { !observesBallStartBeforePlacement || spatialGuidanceRequested }
    var demonstratesEachMovement = false
    private(set) var demonstration = ReachBallGuidance()
    private var demonstrationFinished = false
    var isShowingDemonstration: Bool { demonstratesEachMovement && phase == .calibrating && !demonstrationFinished }
    var showsStartRecognitionCheck: Bool {
        guard usesHandPlacementPreparation, phase == .movementPreview, !isUserPaused else { return false }
        if usesHeadFixedROM { return routeElapsed < checkFeedbackSeconds }
        return routeElapsed < (usesSpatialCheckFeedback ? checkFeedbackSeconds : 1) && !preparationNeedsReturn && palmWorld != nil && !showHandRecovery
    }
    var displayedBallGuidance: ReachBallGuidance { isShowingDemonstration ? demonstration : ballGuidance }

    var ballPreparationDirectionToleranceDegrees: Float = 35
    var ballPreparationDepthTolerance: Float = 0.10
    func isHandPlacedTowardsBall(_ palm: SIMD3<Float>, head: SIMD3<Float>) -> Bool {
        if usesHeadFixedROM {
            // Use the actual 3D direction of this plane's ball in the frozen body
            // frame. The shoulder proxy distinguishes a reach from a folded hand.
            let shoulder = headLocalPosition(head) +
                (guidanceBodyReference?.shoulder ?? ReachGuidanceBodyReference.make(hand: hand).shoulder)
            let reach = headLocalPosition(palm) - shoulder
            let towardBall = ballConfiguration.position(route: currentRoute, hand: hand, progress: 0) - shoulder
            return RC_ReachPointsToward(RCReachPoint(reach), RCReachPoint(towardBall)) != 0
        }
        // A wide cue's lateral endpoint is not a required patient reach target.
        var cue = ballConfiguration.position(route: currentRoute, hand: hand, progress: 0)
        if usesBodyReferencedGuidance {
            cue = ballConfiguration.center; cue.x *= hand.sign
        }
        let guide = worldPosition(cue) - head
        let observed = palm - head
        let distance = simd_length(guide), reach = simd_length(observed)
        guard guide.allFinite, observed.allFinite, distance > 0.01, reach > 0.01 else { return false }
        let along = simd_dot(observed, guide / distance)
        return along > 0 && along <= distance + ballPreparationDepthTolerance &&
            along / reach >= cos(ballPreparationDirectionToleranceDegrees * .pi / 180)
    }
    // Only reject a rapid transverse or retreating sample when the sensor has
    // already observed its direction. A first observation has no velocity condition.
    private func isSweepingPastGuide(from previous: SIMD3<Float>?, to palm: SIMD3<Float>, interval: Double) -> Bool {
        guard let previous, interval > 0, interval <= 0.15 else { return false }
        return RC_ReachSweeping(RCReachPoint(palm - previous), RCReachPoint(ballPosition - previous), interval) != 0
    }

    private var handPlacementReady: Bool {
        guard let palm = palmWorld, let device = currentDevice else { return false }
        return isHandPlacedTowardsBall(palm, head: [device.columns.3.x, device.columns.3.y, device.columns.3.z])
    }
    var usesBodyReferencedGuidance = false
    private(set) var guidanceBodyReference: ReachGuidanceBodyReference?
    // Optional calibrated shoulder is supplied in the INITIAL frozen head frame.
    func configureBodyGuidance(shoulder: SIMD3<Float>? = nil) {
        guard usesBodyReferencedGuidance else { return }
        let reference = ReachGuidanceBodyReference.make(hand: hand, shoulder: shoulder)
        guidanceBodyReference = reference
        ballPaths = Dictionary(uniqueKeysWithValues: ReachRoute.allCases.map { ($0, reference.path(for: $0, hand: hand)) })
    }
    var ballPaths: [ReachRoute: ReachBallPathConfiguration] = [:]
    private(set) var ballGuidance = ReachBallGuidance()
    private var ballKey = ""
    private var ballAttempt = UUID()
    private var firstMovementRequested = false
    private(set) var firstMovementReady = false
    var ballConfiguration: ReachBallPathConfiguration {
        usesHeadFixedROM ? .headFixed : (ballPaths[currentRoute] ?? .defaults(for:currentRoute))
    }
    var ballPosition: SIMD3<Float> {
        if showsMovementCompletionCheck, let position = completionBallLocalPosition { return worldPosition(position) }
        let start = ballConfiguration.position(route:currentRoute,hand:hand,progress:0)
        if isObservingBallStart {
            let center = SIMD3<Float>(0, ballConfiguration.center.y, ballConfiguration.center.z)
            let t = Float(min(1, max(0, ballStartObservationElapsed / max(0.001, approachDuration))))
            if usesHeadFixedROM { return worldPosition(ballConfiguration.approachPosition(route: currentRoute, hand: hand, progress: Double(t), from: completionBallLocalPosition)) }
            return worldPosition(center + (start - center) * t)
        }
        return worldPosition(ballConfiguration.position(route:currentRoute,hand:hand,progress:displayedBallGuidance.progress))
    }
    private(set) var spatialGuidanceRequested = false
    var canRequestSpatialGuidance: Bool {
        usesBallGuidance && spaceIsOpen && !waitingForBothHands && frameID != nil && routeIndex == 0 &&
        !isUserPaused && !spatialGuidanceRequested && [.checking,.spaceChecking,.calibrating,.movementPreview].contains(phase)
    }
    // User intent opens the spatial flow, not a shortcut through measurement gates.
    func requestSpatialGuidance() {
        guard canRequestSpatialGuidance else { return }
        spatialGuidanceRequested = true
        firstMovementRequested = true
        // The product already captured both hands and locked its head reference. During the
        // eye-following cue, a second palm acquisition would silently block hand instructions.
        // Placement still checks fresh joints and the reach direction.
        if usesHeadFixedROM && (phase == .checking || phase == .spaceChecking) { phase = .calibrating }
        if canStartFirstMovement { beginMovement() }
    }
    var canStartFirstMovement: Bool { usesBallGuidance && spaceIsOpen && !waitingForBothHands && routeIndex == 0 && firstMovementReady && canConfirmMovementStart && !preparationNeedsReturn }
    func startFirstMovement() {
        guard canStartFirstMovement else { return }
        spatialGuidanceRequested = true; firstMovementRequested = true; beginMovement()
    }
    private func updateBallGuidance(now: Double, valid: Bool) {
        let visible = spatialPresentationAllowed && usesBallGuidance && spaceIsOpen && !waitingForBothHands && ([.calibrating,.movementPreview,.measuring].contains(phase) || (spatialGuidanceRequested && [.checking,.spaceChecking].contains(phase)))
        let key = visible ? "\(ballAttempt)/\(hand.rawValue)/\(currentRoute.rawValue)" : ""
        if key != ballKey { ballGuidance.reset(); ballKey = key }
        guard visible else { return }
        if isShowingDemonstration {
            demonstration.update(now: now, advancing: currentDevice != nil && !isUserPaused, configuration: ballConfiguration)
            if demonstration.state == .finished { demonstrationFinished = true; interruptPreparation() }
        }
        // The timed ROM guide continues through excluded palm samples and surface proximity.
        if usesHeadFixedROM {
            let advancing = phase == .measuring && currentDevice != nil && !isUserPaused
            let elapsed = RC_ReachGuideClock(guidedFlow.pointer, now, advancing ? 1 : 0)
            ballGuidance.setElapsed(elapsed, advancing: advancing, configuration: ballConfiguration)
            showsReturnReminder = phase == .measuring && RC_ReachNeedsReminder(guidedFlow.pointer, ballConfiguration.duration) != 0
        } else {
            ballGuidance.update(now:now,advancing:phase == .measuring && valid && !isUserPaused,configuration:ballConfiguration)
        }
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
    var preparationRemaining: Int { max(1, Int(ceil(3-routeElapsed))) }
    private(set) var right = SIMD3<Float>(1, 0, 0)
    private(set) var forward = SIMD3<Float>(0, 0, -1)
    private(set) var baselineHead = SIMD3<Float>.zero
    private var currentDevice: simd_float4x4?
    var canConfirmSeat: Bool { currentDevice != nil }
    private(set) var routeIndex = 0
    private(set) var routeProgress: Double = 0
    private(set) var motionProgress: Float = 0 // actual excursion/return evidence, never guide time
    private(set) var samples: [ReachSample] = []
    private(set) var report: ReachReport?
    private(set) var checkProgress: Double = 0
    private(set) var routeObservations: [RouteObservation] = []
    private(set) var validTrackingSeconds: Double = 0
    private(set) var missingTrackingSeconds: Double = 0
    private(set) var handSpeed: Float = 0
    private(set) var headMovementNotice = false
    private(set) var sweeps: SweepLevels = .preview
    private(set) var environmentHasObservation = false
    private(set) var detectedSurfaceCount = 0
    private(set) var blockedRoutes: [ReachRoute] = []
    private(set) var blockedSurfaceKinds: [String] = []
    private(set) var scanProgress: Double = 0
    private var environmentChecks: [EnvironmentCheck] = []
    private var guideHistory: [PersonalGuideSnapshot] = []
    private var latestEnvironment = EnvironmentSnapshot(isRunning: false, surfaces: [])
    private var scanClearTime: Double = 0
    private var lastEnvironmentKey = ""
    private(set) var guideObstructed = false
    // An environmental plane is advisory in the three-plane ROM protocol. Hand and head tracking
    // are independent of whether a table, wall or ceiling is currently visible to plane detection.
    private var environmentBlocksMeasurement: Bool { !usesHeadFixedROM && guideObstructed }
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
    private var restoredElapsed: Double = 0
    // Bounded, transient preparation observations; never patient raw/workspace samples.
    private var preparationPositions: [(position: SIMD3<Float>, time: Double)] = []
    private var startCandidate = AutomaticStartCandidate()
    private var preparationSource: Double?
    private var preparationValidSince: Double?
    private(set) var instructionID = UUID()
    private(set) var instructionReady = false
    private var textInstruction = false
    private var textInstructionElapsed: Double = 0
    private var instructionPlaybackID: UUID?
    private var instructionPlaying = false
    @discardableResult func handleInstructionPlayback(_ event: InstructionPlaybackEvent, id: UUID) -> Bool {
        guard id == instructionID, [.calibrating, .movementPreview].contains(phase) else { return false }
        switch event {
        case .started(let playback):
            guard playback != instructionPlaybackID else { return false }
            instructionPlaybackID = playback; instructionPlaying = true
            instructionReady = false; textInstruction = false; textInstructionElapsed = 0
            interruptPreparation()
            movementStartWorld = nil; preparationNeedsReturn = false; routeElapsed = 0
            if phase == .movementPreview { phase = .calibrating }
            return true
        case .completed(let playback):
            guard playback == instructionPlaybackID, instructionPlaying, phase == .calibrating else { return false }
            instructionPlaying = false; instructionReady = true
            return true
        case .failed(let playback):
            guard playback == instructionPlaybackID, instructionPlaying, phase == .calibrating else { return false }
            instructionPlaying = false; instructionReady = false
            textInstruction = true; textInstructionElapsed = 0
            interruptPreparation()
            return true
        }
    }
    // Direct presentation input for model tests; runtime media uses per-playback events.
    func instructionPresented(id: UUID, unavailable: Bool = false) {
        guard id == instructionID, phase == .calibrating else { return }
        let playback = UUID()
        guard handleInstructionPlayback(.started(playback), id:id) else { return }
        handleInstructionPlayback(unavailable ? .failed(playback) : .completed(playback), id:id)
    }
    private func resetInstruction() {
        demonstration.reset(); demonstrationFinished = false
        instructionID = UUID(); instructionReady = false; textInstruction = false; textInstructionElapsed = 0
        instructionPlaybackID = nil; instructionPlaying = false
        interruptPreparation()
    }
    private func interruptPreparation() {
        setPreparationHint(nil, at: lastTickTime)
        preparationPositions.removeAll(keepingCapacity: true); startCandidate.reset()
        preparationSource = nil; preparationValidSince = nil; RC_ReachBreakHold(guidedFlow.pointer)
    }
    private func fixMovementStart(_ start: SIMD3<Float>, automatic: Bool) {
        guard !instructionPlaying else { return }
        movementStartWorld = start
        if initialHandWorld == nil { initialHandWorld = start }
        stableTime = 0; checkProgress = 0; routeElapsed = 0; preparationNeedsReturn = false
        phase = .movementPreview
        log(automatic ? "movement_start_fixed_automatically" : "movement_start_confirmed_by_user")
        if usesSpatialCheckFeedback { emitCheck(usesHeadFixedROM ? "recognition" : "startRecognized") }
        if automatic && holdsBeforeFixingStart && !usesSpatialCheckFeedback { beginMovement() }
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
    private var stableTime: Double = 0
    private var stablePalm: SIMD3<Float>?
    private var lastRaw: (position: SIMD3<Float>, time: Double)?
    private var sampleStartForRoute = 0
    private var roundTripDetector = RoundTripDetector()
    private(set) var movementStartWorld: SIMD3<Float>?
    var movementReturnRadius: Float {
        usesHeadFixedROM ? RC_ReachReturnRadius() : roundTripDetector.returnRadius
    }
    private(set) var preparationNeedsReturn = false
    var canConfirmMovementStart: Bool {
        if observesBallStartBeforePlacement && (!spatialGuidanceRequested || isObservingBallStart) { return false }
        return [.calibrating, .movementPreview].contains(phase) && !isShowingDemonstration && !instructionPlaying && (usesHandPlacementPreparation ? handPlacementReady : (!textInstruction || instructionReady)) && !isUserPaused && palmWorld != nil && currentDevice != nil && !showHandRecovery
    }
    // Explicit readiness avoids requiring a tremor-free pose while the person watches instructions.
    func confirmMovementStart() {
        guard !usesHeadFixedROM, !holdsBeforeFixingStart, canConfirmMovementStart, let palm = palmWorld else { return }
        let recent = preparationPositions.map(\.position)
        fixMovementStart(recent.isEmpty ? palm : AutomaticStartCandidate.median(recent), automatic: false)
    }
    var movementReturnInstruction: String {
        if movementStartWorld == nil { return dynoText("손을 잠깐 편하게 두세요. 출발 영역을 잡아요.", "Rest your hand briefly to set the start area.") }
        if roundTripDetector.dwell > 0 { return dynoText("좋아요. 잠깐 머물러 주세요.", "Nice. Stay there for a moment.") }
        if roundTripDetector.returnObserved { return dynoText("파란 출발 영역 안으로 돌아오세요.", "Return to the blue start area.") }
        if roundTripDetector.hasExcursion { return dynoText("가능한 만큼 쓸고, 파란 출발 영역으로 돌아오세요.", "Sweep as far as feels comfortable, then return to the blue start area.") }
        return dynoText("편안하게 움직일 수 있는 만큼 크게 쓸어보세요.", "Sweep as far as you can comfortably.")
    }
    private var events: [SessionEvent] = []
    var waitingForBothHands = false
    var onRecognitionTick: ((Double, simd_float4x4?) -> Void)?
    var onRecalibration: (() -> Void)?
    var onMovementCompleted: ((ReachRoute) -> Void)?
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
    private var resumeRequested = false
    private var returnStartProgress: Double = 1
    private var routeEndReason: RouteEndReason = .pathExplored

    private var routeElapsed: Double = 0
    private var returnElapsed: Double = 0
    private var acknowledgementStart = SIMD3<Float>.zero
    private var acknowledgementHand = SIMD3<Float>.zero

    var currentRoute: ReachRoute { ReachRoute.allCases[min(routeIndex, ReachRoute.allCases.count-1)] }
    var progress: Double {
        if phase == .completed { return 1 }
        let stage = phase == .returning ? 0.9 : 0.2
        return min((Double(routeIndex) + stage) / Double(ReachRoute.allCases.count), 1)
    }
    var active: Bool { ![.welcome, .setup, .completed, .failed].contains(phase) }
    var currentDistance: Float { palmWorld.map { simd_distance($0, baseline) } ?? 0 }
    var targetGap: Float? { palmWorld.map { simd_distance($0, targetWorld) } }
    var observedDistance: Float { ReachGeometry.supportedDistance(in: samples) }
    var recording: Bool { phase == .measuring && palmWorld != nil && !isUserPaused }
    var trackingFraction: Double {
        let total = validTrackingSeconds + missingTrackingSeconds
        return total > 0 ? validTrackingSeconds / total : 0
    }
    var trackingDetail: String {
        if isDemo { return dynoText("시뮬레이션 손 · 실제 센서 인식이 아니에요", "Simulated hand · No live sensor input") }
        if isUserPaused { return dynoText("휴식 중 · 기록하지 않아요", "On a break · Recording paused") }
        if let reason = observationRejection { return reason }
        if let value = tracker.latest {
            let age = CACurrentMediaTime()-value.time
            if age > configuration.staleSeconds {
                return dynoText("손 좌표 갱신이 늦어지고 있어요 · \(Int(max(age,0)*1000)) ms 전 데이터 · 기록 제외", "Tracking is delayed · Data is \(Int(max(age,0)*1000)) ms old and excluded")
            }
            if currentDevice == nil { return dynoText("손은 인식했어요 · 머리 위치를 확인 중이라 기록은 기다려요", "Hand detected · Waiting for head tracking") }
        }
        return tracker.statusMessage
    }
    var feedback: String {
        if isUserPaused { return dynoText("잠시 쉬는 중 · 기록과 준비 시간이 멈췄어요", "On a break · Recording and countdown paused") }
        if phase == .spaceChecking { return dynoText("주변 공간 확인 중 · 아직 기록하지 않아요", "Checking surroundings · Recording hasn’t started") }
        if phase == .movementPreview { return dynoText("\(preparationRemaining)초 후 자동 시작 · 아직 기록하지 않아요", "Starting in \(preparationRemaining) sec · Recording hasn’t started") }
        if phase == .trackingLost || palmWorld == nil { return dynoText("손을 다시 인식하고 있어요 · 단계는 유지됩니다", "Finding your hand again · Your place is saved") }
        if phase == .posturePaused { return dynoText("수동 확인 중", "Checking manually") }
        if phase == .checking || phase == .calibrating { return dynoText("손 인식 확인 중 · 아직 기록하지 않아요", "Checking your hand · Recording hasn’t started") }
        if phase == .returning { return dynoText("이번 방향 기록 완료 · 다음 방향으로 넘어갑니다", "Direction recorded · Moving to the next one") }

        return dynoText("내 속도로 탐색 중 · 멈춰 쉬어도 기록은 이어져요", "Explore at your own pace · Recording continues when you rest")
    }
    var title: String {
        switch phase {
        case .positioning: dynoText("원하는 자리에 앉아 정면을 봐주세요", "Sit where you’re comfortable and face forward")
        case .calibrating: dynoText("손을 편한 위치에 놓아주세요", "Rest your hand in a comfortable position")
        case .checking: dynoText("손을 조금 움직여보세요", "Move your hand a little")
        case .spaceChecking: blockedRoutes.isEmpty ? dynoText("측정할 주변 공간을 확인하고 있어요", "Checking room for the measurement") : dynoText("경로와 주변 물체가 겹쳐요", "An object is in the movement path")
        case .movementPreview: dynoText("\(preparationRemaining)초 후 동작을 시작해요", "Starting the movement in \(preparationRemaining) sec")
        case .measuring: currentRoute.title
        case .returning: dynoText("이번 방향의 움직임을 기록했어요", "Movement recorded for this direction")
        case .trackingLost: dynoText("손 위치를 다시 확인하고 있어요", "Checking your hand position again")
        case .posturePaused: dynoText("동반자와 자세·추적을 확인해주세요", "Check your posture and tracking with your companion")
        case .completed: dynoText("도달 위치를 기록했어요", "Reach position recorded")
        case .failed: dynoText("측정을 시작할 수 없어요", "Measurement can’t start")
        default: dynoText("나에게 맞는 홀드 위치를 찾아요", "Finding hold positions that suit your reach")
        }
    }
    var subtitle: String {
        switch phase {
        case .positioning: return dynoText("안내창을 옆으로 옮겨주세요. 정면을 보고 ‘여기서 측정 시작’을 누르면 지금 머리 위치와 방향을 기준으로 고정해요.", "Move this window aside. Face forward and tap Start Here to set your position.")
        case .calibrating: return dynoText("\(currentRoute.preparation) 영상을 본 뒤 손을 편한 출발 위치에 두면 자동으로 준비해요.", "\(currentRoute.preparation) After the video, rest your hand at the starting point.")
        case .checking: return dynoText("손 위치 표시가 손을 따라오는지 확인해요. 공에 닿을 필요는 없어요.", "Check that the marker follows your hand. You can stay clear of the ball.")
        case .spaceChecking:
            if !environmentHasObservation { return dynoText("주변을 천천히 둘러봐주세요. 아직 감지된 면이 없어 탐색을 시작하지 않아요.", "Slowly look around. We’ll start once a surface is detected.") }
            if !blockedRoutes.isEmpty { return dynoText("\(blockedSurfaceKinds.joined(separator: ", "))와 겹치는 경로가 있어요. 물건을 치워주세요. 의자를 옮겼다면 아래 버튼으로 처음부터 다시 보정해주세요.", "Clear these surfaces from your path: \(blockedSurfaceKinds.joined(separator: ", ")). If you move your chair, recalibrate below.") }
            return dynoText("감지한 면에서 경로 겹침을 확인 중이에요. 작은 물건과 팔이 지날 공간은 동반자가 함께 확인해주세요.", "Checking detected surfaces for obstacles. Ask your companion to check for small objects and arm clearance.")
        case .trackingLost: return dynoText("손을 앞쪽으로 가져와주세요. 확인되면 자동으로 이어집니다.", "Bring your hand forward. We’ll resume once it’s detected.")
        case .posturePaused: return dynoText("공간과 자세를 확인한 뒤 아래 재개 버튼을 눌러주세요. 원래 머리 위치로 돌아갈 필요는 없어요.", "Check the space and your posture, then tap Resume. You can keep your current head position.")
        case .returning: return dynoText("잠시 뒤 다음 방향을 안내해요. 손을 원위치에 맞추지 않아도 돼요.", "The next direction is coming up. You can leave your hand where it is.")
        case .movementPreview: return dynoText("\(currentRoute.preparation) 안내가 끝나면 자동으로 기록해요. 준비 시간이 더 필요하면 ‘잠시 쉬기’를 눌러주세요.", "\(currentRoute.preparation) Recording starts after guidance. Tap Take a Break if you need more time.")
        default: return dynoText("\(currentRoute.instruction) 초록 공은 내 손이에요. 팔꿈치와 어깨는 자연스럽게 사용하고, 더 움직이기 어렵다면 ‘다음 동작’ 또는 ‘결과 보기’를 눌러주세요.", "\(currentRoute.instruction) The green ball follows your hand. Move naturally and tap Next Movement or View Results when you’re ready.")

        }
    }

    func prepare(demo: Bool) {
        resetInstruction()
        startedAt = 0; lastTickTime = 0; restoredElapsed = 0; preparationPositions = []
        motionProgress = 0
        RC_ReachResetFlow(guidedFlow.pointer); showsReturnReminder = false
        rawObservations = []; frameID = nil; segmentID = 0; lastSourceTime = nil; lastGuidedPreparationTime = -.infinity
        roundTripDetector = RoundTripDetector(); movementStartWorld = nil; preparationNeedsReturn = false
        automaticCompletionDiagnostic = nil; lastAutomaticDiagnosticLog = -Double.infinity
        showHandRecovery = false; missingDisplayTime = 0; recoveryDisplayTime = 0
        isDemo = demo
        trackingFrames = []; trackingGaps = []; openTrackingGap = nil
        samples = []; report = nil; events = []; errorMessage = nil
        routeObservations = []; validTrackingSeconds = 0; missingTrackingSeconds = 0
        returnStartProgress = 1; routeEndReason = .pathExplored
        ballStartObservationElapsed = 0
        completedMovementFeedback = nil; completionFeedbackElapsed = 0; completionBallLocalPosition = nil
        feedbackID = ""; feedbackKind = ""
        ballAttempt = UUID(); ballKey = ""; ballGuidance.reset(); spatialGuidanceRequested = false; firstMovementRequested = false; firstMovementReady = false
        phase = .positioning; currentDevice = nil; baselineHead = .zero; routeIndex = 0; routeProgress = 0
        stableTime = 0; checkProgress = 0; stablePalm = nil; lastRaw = nil
        resumeRequested = false; sampleStartForRoute = 0
        palmWorld = nil; initialHandWorld = nil; isUserPaused = false; handSpeed = 0; headMovementNotice = false
        sweeps = .preview; environmentChecks = []; guideHistory = []; blockedRoutes = []; blockedSurfaceKinds = []
        scanClearTime = 0; scanProgress = 0; environmentHasObservation = false; detectedSurfaceCount = 0; lastEnvironmentKey = ""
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
        phase = .checking; stableTime = 0; stablePalm = nil; lastRaw = nil
        log("initial_head_reference_locked")
        onReferenceLocked?()
    }
    func headLocalPosition(_ world: SIMD3<Float>) -> SIMD3<Float> {
        let d = world - baselineHead
        return [simd_dot(d, right), d.y, -simd_dot(d, forward)]
    }

    func run() async {
        let now = CACurrentMediaTime()
        startedAt = now - restoredElapsed; previousTick = now; lastRecord = now; lastTickTime = now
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
                if phase == .calibrating && usesHeadFixedROM {
                    palm = [hand.sign * 0.30, 1.23, -0.42]
                } else if phase == .positioning || phase == .calibrating || phase == .checking {
                    palm = SIMD3<Float>(hand.sign * 0.12 + sin(Float(now) * 2) * 0.003, 1.23, -0.65)
                } else if ProcessInfo.processInfo.arguments.contains("--demo-still") {
                    // QA only: simulate the user's explicit completion after a stationary observation.
                    palm = initialHandWorld ?? baseline
                    if phase == .measuring && routeElapsed > 4 { requestDirectionComplete() }
                } else if phase == .measuring {
                    // Use the same fixed blue start at both ends of the synthetic round trip.
                    palm = demoPalmPosition(progress: Float(min(routeElapsed / 12, 1)))

                } else { palm = initialHandWorld ?? baseline }
            } else {
                tracker.refreshDevice(at: now, allowWristReference: usesHeadFixedROM && phase == .measuring)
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
                environment.surfaces.append(DetectedSurface(kind: dynoText("책상·테이블", "Table or desk"), worldFromSurface: table, width: 0.8, depth: 0.8))
            }
            if isDemo && ProcessInfo.processInfo.arguments.contains("--demo-no-surfaces") { environment.surfaces = [] }
            tick(now: now, dt: dt, palm: palm, device: device, environment: environment)
            do { try await Task.sleep(for: .milliseconds(33)) } catch { return }
        }
    }

    // Synthetic dimensions only. Real observations and movement definitions are untouched.
    func demoPalmPosition(progress: Float) -> SIMD3<Float> {
        let delta = currentRoute.roundTripPoint(progress, hand: hand) - currentRoute.roundTripPoint(0, hand: hand)
        let offset = SIMD3<Float>(delta.x * 0.4, delta.y * 0.45, delta.z * 0.4)
        return (movementStartWorld ?? initialHandWorld ?? baseline) + right * offset.x + SIMD3<Float>(0,offset.y,0) - forward * offset.z
    }

    private func tick(now: Double, dt: Double, palm: SIMD3<Float>?, device: simd_float4x4?, environment: EnvironmentSnapshot? = nil, trackingState: HandTrackingState? = nil, sourceTime: Double? = nil) {
        firstMovementReady = false
        let tickInterval = lastTickTime > 0 ? now-lastTickTime : nil
        lastTickTime = now
        observationRejection = nil
        if waitingForBothHands { onRecognitionTick?(now, device) }
        var state = trackingState ?? (isDemo ? HandTrackingState(providerRunning: true, handTracked: palm != nil,
            skeletonAvailable: palm != nil, wristTracked: palm != nil, middleFingerKnuckleTracked: palm != nil) : tracker.trackingState)
        if usesHeadFixedROM && isDemo && trackingState == nil {
            state.positionSource = "trackedPalmCenter"
            state.positionEstimated = false
            state.trackedKnuckleCount = palm == nil ? 0 : 3
        }
        let supportedSource = !usesHeadFixedROM || state.isDirectGuidancePoint
        currentTrackingState = state
        let preparationTime = sourceTime ?? tracker.latest?.time ?? now
        if phase == .calibrating, textInstruction, !isUserPaused {
            textInstructionElapsed += min(max(dt, 0), 0.06)
            if textInstructionElapsed >= 3 { instructionReady = true }
        }
        let observedPhase = phase
        let observedRoute = currentRoute
        let observedSegment = segmentID
        let observing = phase == .measuring && !isUserPaused
        let source = sourceTime ?? (isDemo ? now : tracker.latest?.time)
        let wristPathSource = usesHeadFixedROM && observing && state.isWristReferencedPalm
        var acceptedWristEstimate = false
        var repeatedSourceFrame = false
        var evaluatedReturnRadius: Float?
        var shouldAdvance = false
        var accepted = false
        var lossReason = TrackingLossReason.handUnavailable
        defer {
            if isObservingBallStart && !showsMovementCompletionCheck && spaceIsOpen && currentDevice != nil && !isUserPaused &&
               (!usesHeadFixedROM || routeIndex > 0 || narrationFinished?(ReachCueIndex.opening) != false) {
                if usesHeadFixedROM {
                    ballStartObservationElapsed = RC_ReachApproachClock(guidedFlow.pointer, dt, approachDuration)
                } else { ballStartObservationElapsed += min(max(dt,0),0.06) }
            }
            updateRecoveryPresentation(dt: dt)
            if observing && !repeatedSourceFrame { recordTrackingQuality(now: now, dt: dt, accepted: accepted, reason: lossReason, state: state) }
            if [.calibrating, .movementPreview].contains(observedPhase), !isUserPaused,
               let palm = palmWorld, currentDevice != nil {
                preparationPositions.append((palm, now))
                preparationPositions.removeAll { now - $0.time > 0.7 }
                if preparationPositions.count > 32 { preparationPositions.removeFirst(preparationPositions.count - 32) }
            } else { preparationPositions.removeAll(keepingCapacity: true) }
            if observing, !repeatedSourceFrame, let frameID {
                let recordPosition = state.positionSource == "wristReferencedPalm" && !acceptedWristEstimate ? nil : palm
                let finite = recordPosition.flatMap { $0.allFinite ? Position3D(localPosition($0)) : nil }
                let duplicate = source != nil && source == lastSourceTime
                let include = observing && accepted && !environmentBlocksMeasurement && !duplicate
                let reason: String
                if acceptedWristEstimate { reason = "wristReferencedPalm" }
                else if !accepted { reason = state.positionEstimated == true && !wristPathSource ? "estimatedDisplayOnly" : lossReason.rawValue }
                else if environmentBlocksMeasurement { reason = "environmentConflict" }
                else { reason = duplicate ? "duplicateSourceObservation" : "valid" }
                let sequence = (rawObservations.last?.sequence ?? -1) + 1
                rawObservations.append(.init(id:"\(hand.rawValue)-\(sequence)",sequence:sequence,
                    time:max(0,now-startedAt),sourceTimeKnown:source != nil,sourceTime:source,hand:hand,route:observedRoute,phase:String(describing:observedPhase),
                    frameID:frameID,segmentID:observedSegment,position:finite,jointMethod:state.positionSource ?? "wrist-middleFingerKnuckle midpoint",tracking:state,trackingFlags:ReachTrackingFlag.flags(state),inclusion:include ? "observed":"excluded",reason:reason,boundaryContext:observedPhase == .measuring ? movementStartWorld.map { start in
                        ReachBoundaryContext(startPosition:Position3D(localPosition(start)),excursionConfirmed:roundTripDetector.hasExcursion,
                            returnObserved:shouldAdvance || roundTripDetector.returnObserved,returnRadius:evaluatedReturnRadius ?? movementReturnRadius)
                    }:nil))
                if usesHeadFixedROM {
                    // Keep the high-water mark across lost, stale, or reordered packets.
                    if supportedSource || wristPathSource, palm?.allFinite == true, let source, source.isFinite, source <= now, source > (lastSourceTime ?? -.infinity) {
                        lastSourceTime = source
                    }
                } else { lastSourceTime = source }
                if observing && !include { segmentID += 1 }
            }
            if observedPhase == .measuring && !repeatedSourceFrame {
                updateAutomaticDiagnostic(now:now,tickInterval:tickInterval,accepted:accepted,reason:lossReason,state:state,completed:shouldAdvance)
            }
            if shouldAdvance { completeMovement(reason: .automaticRoundTrip) }
            updateBallGuidance(now:now,valid:(accepted || state.positionEstimated == true && palmWorld != nil) && !guideObstructed && observedRoute == currentRoute && ReachGeometry.isFresh(now:now,timestamp:preparationTime,maximumAge:configuration.staleSeconds))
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
            let next: Int
            if usesHeadFixedROM {
                next = Int(RC_ReachFinishCheck(guidedFlow.pointer, Int32(routeIndex), activeTime, checkFeedbackSeconds))
            } else {
                completionFeedbackElapsed += min(max(activeTime, 0), 0.06)
                next = completionFeedbackElapsed >= checkFeedbackSeconds ? routeIndex + 1 : -1
            }
            if next >= 0 {
                completedMovementFeedback = nil
                advanceCompletedMovement(to: next)
            }
            return
        }
        if isUserPaused {
            if usesHeadFixedROM { lastGuidedPreparationTime = now }
            interruptPreparation()
            lastRaw = nil; handSpeed = 0; palmWorld = nil
            return
        }
        if usesHeadFixedROM && phase == .movementPreview {
            // Start is already locked. The confirmation display cannot add hand samples.
            routeElapsed = RC_ReachRecognitionClock(guidedFlow.pointer, currentDevice != nil ? dt : 0)
            beginMovement()
            return
        }
        if [.calibrating, .movementPreview].contains(phase) {
            if observesBallStartBeforePlacement && (!spatialGuidanceRequested || isObservingBallStart) {
                if usesHeadFixedROM { lastGuidedPreparationTime = now }
                interruptPreparation(); palmWorld = nil; return
            }
            let actualFreshSource = !usesHeadFixedROM || source.map { ReachGeometry.isFresh(now: now, timestamp: $0, maximumAge: 0.15) } == true
            let valid = actualFreshSource && supportedSource && palm?.allFinite == true && currentDevice != nil &&
                state.providerRunning != false && state.handTracked != false && state.skeletonAvailable != false &&
                state.hasMeasurementPosition &&
                ReachGeometry.isFresh(now: now, timestamp: preparationTime, maximumAge: configuration.staleSeconds)
            guard valid, let palm, let device = currentDevice else {
                if usesHeadFixedROM {
                    setPreparationHint(currentDevice == nil ? dynoText("고개를 들고 공을 바라봐 주세요.", "Lift your head and look at the ball.") : nil, at: now)
                    preparationPositions.removeAll(keepingCapacity: true)
                    preparationSource = nil
                    RC_ReachBreakHold(guidedFlow.pointer)
                } else { interruptPreparation() }
                palmWorld = nil
                if !trackingGap { log("tracking_gap_stage_retained", now) }; trackingGap = true
                return
            }
            if usesHeadFixedROM {
                guard preparationTime > lastGuidedPreparationTime else { return }
                lastGuidedPreparationTime = preparationTime
            }
            if let previous = preparationSource, preparationTime <= previous { return }
            let interval = preparationSource.map { preparationTime - $0 } ?? 0
            if interval > (usesHeadFixedROM ? 0.30 : configuration.staleSeconds) { interruptPreparation() }
            preparationSource = preparationTime
            let head = SIMD3<Float>(device.columns.3.x,device.columns.3.y,device.columns.3.z)
            if !usesHeadFixedROM, let previous = preparationPositions.last,
               preparationTime - previous.time < 0.15 && simd_distance(palm, previous.position) > 0.08 {
                interruptPreparation(); palmWorld = nil; trackingGap = true; return
            }
            if trackingGap { log("tracking_recovered_without_resume_gate", now); trackingGap = false }
            let previousPalm = palmWorld
            palmWorld = palm; targetWorld = palm
            if phase == .calibrating {
                // Positive joint flags are required only for automatic readiness. Explicit
                // manual fallback retains the existing canConfirmMovementStart behavior.
                let known = state.providerRunning == true && state.handTracked == true && state.skeletonAvailable == true && state.hasKnownMeasurementPosition
                if usesHeadFixedROM {
                    setPreparationHint(nil, at: now)
                    guard known, isHandPlacedTowardsBall(palm, head: head),
                          !isSweepingPastGuide(from: previousPalm, to: palm, interval: interval) else {
                        RC_ReachBreakHold(guidedFlow.pointer)
                        return
                    }
                    if RC_ReachObserveHold(guidedFlow.pointer, preparationTime, palm.x, palm.y, palm.z) != 0 {
                        fixMovementStart(palm, automatic: true)
                    }
                    return
                }
                let inFront = simd_dot(palm-head, forward) > 0
                let comfortableLow = currentRoute != .sagittalArc || palm.y < head.y
                if !isShowingDemonstration && (usesHandPlacementPreparation ? isHandPlacedTowardsBall(palm, head: head) : instructionReady) && !instructionPlaying && known && inFront && comfortableLow && !showHandRecovery,
                   environmentHasObservation && !latestEnvironment.surfaces.contains(where: { $0.intersects(from:palm,to:palm,margin:configuration.obstacleMargin) }) {
                    if let start = startCandidate.observe(palm, head:head, time:preparationTime, requiredDuration:holdsBeforeFixingStart ? startHoldBeforeFixingSeconds : 0.6) {
                        fixMovementStart(start, automatic:true)
                    }
                } else { startCandidate.reset() }
                return
            }
            preparationNeedsReturn = movementStartWorld.map { simd_distance(palm,$0) > max(0.05, movementReturnRadius) } ?? true
            if preparationNeedsReturn { preparationValidSince = nil; return }
            if preparationValidSince == nil { preparationValidSince = preparationTime }
            // Reacquisition contributes no countdown until fresh observations are sustained.
            guard preparationTime - preparationValidSince! >= 0.35 else { return }
            routeElapsed += min(max(interval,0),0.06)
            if routeElapsed >= (usesSpatialCheckFeedback ? checkFeedbackSeconds : 3) {
                firstMovementReady = true
                if !usesBallGuidance || routeIndex > 0 || firstMovementRequested { beginMovement() }
            }
            return
        }
        if phase == .completed { return }
        handSpeed = 0
        if !usesHeadFixedROM, phase == .measuring, state.positionEstimated == true, let palm, palm.allFinite, currentDevice != nil,
           state.providerRunning == true, state.handTracked == true {
            palmWorld = palm; lastRaw = nil
            missingTrackingSeconds += dt; roundTripDetector.invalidateContinuity()
            lossReason = .handUnavailable
            return
        }
        if usesHeadFixedROM && observing, let source {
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
        guard !usesHeadFixedROM || !observing || (source != nil && state.providerRunning == true),
              supportedSource || wristPathSource, let palm, let device = currentDevice, palm.x.isFinite, palm.y.isFinite, palm.z.isFinite,
              state.providerRunning != false, state.handTracked != false, state.skeletonAvailable != false,
              state.hasMeasurementPosition || wristPathSource else {
            if currentDevice == nil { lossReason = .headUnavailable }
            else if state.providerRunning == false { lossReason = .providerUnavailable }
            else if state.handTracked == false { lossReason = .handNotTracked }
            else if state.skeletonAvailable == false { lossReason = .skeletonUnavailable }
            else if state.wristTracked == false { lossReason = .wristNotTracked }
            else if state.middleFingerKnuckleTracked == false { lossReason = .knuckleNotTracked }
            else if usesHeadFixedROM && observing && source == nil { lossReason = .staleObservation }
            else if usesHeadFixedROM && observing && state.providerRunning != true { lossReason = .providerUnavailable }
            else if palm != nil { lossReason = .invalidCoordinates }
            else if let value = tracker.latest, now-value.time > configuration.staleSeconds { lossReason = .staleObservation }
            if phase == .measuring { missingTrackingSeconds += dt; roundTripDetector.invalidateContinuity() }
            palmWorld = nil
            if [.calibrating, .checking].contains(phase) { stableTime = 0; checkProgress = 0; stablePalm = nil }
            if phase == .spaceChecking { scanClearTime = 0; scanProgress = 0 }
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
            if phase == .calibrating { stableTime = 0; stablePalm = nil; checkProgress = 0 }
            palmWorld = nil
            observationRejection = dynoText("갑작스러운 손 좌표 변화가 감지돼 이번 위치를 기록에서 제외했어요", "A sudden change in the hand position was excluded from the recording.")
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
        if phase == .posturePaused {
            targetWorld = baseline
            if resumeRequested {
                headMovementNotice = false
                phase = .spaceChecking; scanClearTime = 0; routeProgress = 0; stableTime = 0; resumeRequested = false
                returnStartProgress = 1; routeEndReason = .pathExplored
                lastRaw = nil; resetObservationProgress()
                log("posture_confirmed_route_restarted", now)
            }
            return
        }
        if [.measuring, .returning].contains(phase) {
            let previous = oldRaw.map { now - $0.time <= 0.25 ? $0.position : palm } ?? palm
            let kinds = EnvironmentGeometry.handConflicts(from: previous, to: palm,
                surfaces: latestEnvironment.surfaces, margin: configuration.obstacleMargin)
            guideObstructed = !environmentHasObservation || !kinds.isEmpty
            // Every blocked sensor tick breaks continuity, including ticks between legacy samples.
            if environmentBlocksMeasurement { roundTripDetector.invalidateContinuity() }
            environmentWarning = !environmentHasObservation ? dynoText("주변 면 인식이 갱신 중이에요. 동반자와 공간을 확인해주세요.", "Updating surface tracking. Check the space with your companion.") :
                (kinds.isEmpty ? "" : dynoText("손의 이동이 감지된 면과 가까워요. 물건을 치우거나 다른 쪽으로 움직여주세요.", "Your hand is close to a surface. Clear the space or move in another direction."))
            let key = "advisory-\(routeIndex)-\(guideObstructed)-\(kinds)"
            if key != lastEnvironmentKey {
                environmentChecks.append(EnvironmentCheck(time: now-startedAt,
                    outcome: guideObstructed ? "inSessionHandProximityAdvisory" : "inSessionDetectedPlanesNoConflict",
                    routes: guideObstructed ? [currentRoute] : [], surfaceKinds: kinds))
                lastEnvironmentKey = key
            }
        }
        switch phase {
        case .calibrating:
            break // Handled by the fresh-observation preparation gate above.
        case .checking:
            if initialHandWorld == nil { initialHandWorld = palm }
            // Recognition is about fresh tracking, not a minimum movement capability.
            stableTime += dt; checkProgress = min(stableTime / configuration.recognitionSeconds, 1)
            targetWorld = palm
            if stableTime >= configuration.recognitionSeconds {
                phase = .spaceChecking; stableTime = 0; scanClearTime = 0; checkProgress = 1
                sampleStartForRoute = samples.count; resetObservationProgress(); log("recognition_checked", now)
            }
        case .spaceChecking:
            targetWorld = palm
            let pending = [currentRoute]
            var kinds: Set<String> = []
            blockedRoutes = pending.filter { route in
                let found = conflicts(for: route); kinds.formUnion(found); return !found.isEmpty
            }
            if latestEnvironment.surfaces.contains(where: { $0.intersects(from: palm, to: palm, margin: configuration.obstacleMargin) }) {
                if !blockedRoutes.contains(currentRoute) { blockedRoutes.insert(currentRoute, at: 0) }
                kinds.insert(dynoText("현재 손 주변의 면", "Surfaces near your hand"))
            }
            blockedSurfaceKinds = kinds.sorted()
            let outcome = !environmentHasObservation ? "unobserved" : (blockedRoutes.isEmpty ? "detectedPlanesNoConflict" : "blocked")
            let key = "\(routeIndex)-\(outcome)-\(blockedSurfaceKinds)-\(blockedRoutes)"
            if key != lastEnvironmentKey {
                environmentChecks.append(EnvironmentCheck(time: now-startedAt, outcome: outcome, routes: blockedRoutes, surfaceKinds: blockedSurfaceKinds))
                lastEnvironmentKey = key
            }
            if environmentHasObservation && blockedRoutes.isEmpty { scanClearTime += dt }
            else { scanClearTime = 0 }
            scanProgress = min(scanClearTime/configuration.spaceScanSeconds, 1)
            if scanProgress >= 1 {
                phase = .calibrating; stablePalm = nil; stableTime = 0; movementStartWorld = nil; sampleStartForRoute = samples.count; resetObservationProgress()
                log("detected_plane_check_completed", now)
            }
        case .measuring:
            routeElapsed += dt
            // The marker shows the hand; the teaching animation never drives measurement.
            targetWorld = palm
            let detectorCompleted = record(palm, now)
            if usesHeadFixedROM {
                if roundTripDetector.hasExcursion, let start = movementStartWorld {
                    let radius = movementReturnRadius
                    evaluatedReturnRadius = radius
                    shouldAdvance = RC_ReachObserveReturn(guidedFlow.pointer, simd_distance(palm, start),
                                                        ReachBallPathConfiguration.guidedReturnStart) != 0
                }
            } else { shouldAdvance = detectorCompleted }
        case .movementPreview, .returning:
            targetWorld = palm
        default: break
        }

    }

    private func conflicts(for route: ReachRoute) -> [String] {
        EnvironmentGeometry.conflicts(route: route, baseline: baseline, right: right, forward: forward,
            configuration: configuration, hand: hand, sweeps: sweeps, surfaces: latestEnvironment.surfaces)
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
        routeElapsed = 0; returnElapsed = 0
    }
    func beginMovement() {
        guard phase == .movementPreview, !instructionPlaying, !isUserPaused, let start = movementStartWorld,
              movementTrackingHint == nil,
              !usesBallGuidance || routeIndex > 0 || firstMovementRequested else { return }
        if usesHeadFixedROM {
            let directionFinished = narrationFinished?(ReachCueIndex.movement(routeIndex)) != false
            guard RC_ReachBeginTravel(guidedFlow.pointer, checkFeedbackSeconds, directionFinished ? 1 : 0) != 0 else { return }
        }
        sampleStartForRoute = samples.count
        motionProgress = 0
        resetObservationProgress()
        lastRecord = 0; lastRaw = nil; lastSourceTime = nil; preparationPositions.removeAll(keepingCapacity: true)
        roundTripDetector = RoundTripDetector(); roundTripDetector.prime(start:start)
        automaticCompletionDiagnostic = nil
        phase = .measuring
        guideHistory.append(PersonalGuideSnapshot(route: currentRoute, bounds: sweeps, sourceSampleCount: samples.count))
        log("three_plane_observation_started_\(currentRoute.rawValue)")
    }
    func requestDirectionComplete() {
        guard phase == .measuring, !isUserPaused else { return }
        if usesHeadFixedROM, RC_ReachFinishManually(guidedFlow.pointer) == 0 { return }
        completeMovement(reason: .userConfirmed)
    }
    private func completeMovement(reason: RouteEndReason) {
        guard phase == .measuring, !isUserPaused else { return }
        showsReturnReminder = false
        motionProgress = 1
        closeTrackingGap("routeEnded")
        completeRoute(reason: reason)
        log("observation_ended_\(reason.rawValue)")
        let completedRoute = currentRoute
        log("movement_completed_\(completedRoute.rawValue)")
        completionBallLocalPosition = ballConfiguration.position(route: completedRoute, hand: hand, progress: displayedBallGuidance.progress)
        if usesSpatialCheckFeedback {
            completedMovementFeedback = completedRoute
            completionFeedbackElapsed = 0; emitCheck("movementCompleted")
            phase = .calibrating
            // Intermediate routes checkpoint now. The last route must publish only
            // after finish builds its completed report, preserving final-save eligibility.
            if routeIndex < ReachRoute.allCases.count-1 { onMovementCompleted?(completedRoute) }
            return
        }
        advanceCompletedMovement(to: routeIndex + 1)
        onMovementCompleted?(completedRoute)
    }
    private func advanceCompletedMovement(to next: Int) {
        if next == ReachRoute.allCases.count {
            finish(completed: true)
            if usesSpatialCheckFeedback { onMovementCompleted?(currentRoute) }
            return
        }
        RC_ReachResetFlow(guidedFlow.pointer); showsReturnReminder = false
        movementStartWorld = nil
        ballStartObservationElapsed = 0
        lastGuidedPreparationTime = lastTickTime
        routeIndex = next; routeProgress = 0; motionProgress = 0; phase = .calibrating; stablePalm = nil; stableTime = 0
        sampleStartForRoute = samples.count
        sweeps = SweepLevels.exploration(in: samples)
        guideObstructed = false; environmentWarning = ""; lastRaw = nil
        interruptPreparation(); resetObservationProgress()
        log("next_plane_preparation_started")
    }
    func toggleUserPause() {
        guard [.calibrating, .movementPreview, .measuring].contains(phase) else { return }
        if !isUserPaused { closeTrackingGap("userRest") }
        roundTripDetector.invalidateContinuity()
        RC_ReachRestFlow(guidedFlow.pointer)
        if phase == .calibrating { stableTime = 0; stablePalm = nil; checkProgress = 0 }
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
    private func record(_ palm: SIMD3<Float>, _ now: Double) -> Bool {
        guard now - lastRecord >= 0.09 else { return false }
        lastRecord = now
        samples.append(ReachSample(time: now - startedAt, route: currentRoute,
                                   position: Position3D(localPosition(palm)), target: Position3D(localPosition(targetWorld)),
                                   targetDistance: simd_distance(palm, targetWorld), environmentConflict: environmentBlocksMeasurement, headPosition: Position3D(headLocalPosition(palm)), positionReference: "initialHead", trackingState: currentTrackingState))
        guard !environmentBlocksMeasurement else { roundTripDetector.invalidateContinuity(); return false }
        let complete = roundTripDetector.observe(palm,time: now)
        let evidence = roundTripDetector.diagnostic(at:now)
        var progress = min(Float(0.49), 0.5 * evidence.peak / max(0.001,evidence.returnRadius + 0.02))
        if evidence.hasExcursion {
            progress = 0.5
            if evidence.returnObserved, let distance = evidence.distance {
                progress += 0.4 * min(1,max(0,(evidence.peak-distance)/max(0.001,evidence.peak-evidence.returnRadius)))
                progress += 0.1 * Float(min(1,max(0,evidence.dwell / 0.6)))
            }
        }
        motionProgress = complete && !usesHeadFixedROM ? 1 : max(motionProgress,min(0.99,progress))
        movementStartWorld = roundTripDetector.start
        return complete
    }
    private func updateAutomaticDiagnostic(now: Double, tickInterval: Double?, accepted: Bool,
        reason: TrackingLossReason, state: HandTrackingState, completed: Bool) {
        let detector = roundTripDetector.diagnostic(at:now)
        let blocker: String
        if isUserPaused { blocker = "userPaused" }
        else if !accepted { blocker = reason.rawValue }
        else if !usesHeadFixedROM && !environmentHasObservation { blocker = "environmentUnobserved" }
        else if environmentBlocksMeasurement { blocker = "environmentConflict" }
        else if completed { blocker = "completed" }
        else if !detector.hasExcursion { blocker = "insufficientExcursion" }
        else if usesHeadFixedROM { blocker = isGuidingReturn ? "awaitingObservedStartReentry" : "guideOutbound" }
        else if !detector.returnObserved { blocker = "returnNotObserved" }
        else if (detector.distance ?? .infinity) > detector.returnRadius { blocker = "outsideReturnRegion" }
        else if detector.dwell < 0.6 { blocker = "returnDwellPending" }
        else if (detector.elapsed ?? 0) < 3 { blocker = "minimumDurationPending" }
        else { blocker = "awaitingDetectorSample" }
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
        guard !isUserPaused, [.checking, .calibrating, .spaceChecking, .movementPreview, .measuring].contains(phase) else {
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
        segmentID += 1
        events.append(SessionEvent(time: max((now ?? lastTickTime) - startedAt, 0), kind: kind))
    }
    private func completeRoute(reason: RouteEndReason? = nil) {
        let values = Array(samples.dropFirst(sampleStartForRoute))
        let near = values.filter { $0.targetDistance <= configuration.followDistance }.count
        routeObservations.removeAll { $0.route == currentRoute }
        let effectivePhase = phase
        let fraction = reason == .interrupted && effectivePhase == .measuring ? routeProgress : returnStartProgress
        routeObservations.append(RouteObservation(route: currentRoute, endReason: reason ?? routeEndReason,
            exploredFraction: currentRoute.isThreePlane ? nil : fraction, sampleCount: values.count,
            observedDistance: ReachGeometry.supportedDistance(in: values),
            nearTargetFraction: currentRoute.isThreePlane ? nil : (values.isEmpty ? 0 : Double(near) / Double(values.count))))
    }
    func pauseForPosture() {
        guard active, phase != .posturePaused else { return }
        // Keep the immutable raw ledger, but exclude this abandoned segment from the workspace.
        let retained = samples.prefix(sampleStartForRoute).last?.time ?? -1
        for i in rawObservations.indices where rawObservations[i].time > retained && rawObservations[i].route == currentRoute {
            rawObservations[i].inclusion = "excluded"; rawObservations[i].reason = "postureCorrectionAbandonedRoute"
        }
        // Discard the in-progress route; a posture correction must not inflate the reach estimate.
        if sampleStartForRoute < samples.count { samples.removeSubrange(sampleStartForRoute...) }
        closeTrackingGap("manualPosturePause")
        phase = .posturePaused; targetWorld = baseline; stableTime = 0; handSpeed = 0
        resumeRequested = false; log("posture_correction_pause")
    }
    func requestResume() { resumeRequested = true; stableTime = 0 }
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
        value.guidePolicy = ReachRoute.measurementProtocol
        let preparationPolicy = holdsBeforeFixingStart
            ? "stable fresh-hand dwell before fixing start (\(startHoldBeforeFixingSeconds)s); start fixation begins measurement after optional non-recording check feedback; "
            : "robust fresh-hand automatic start with explicit manual fallback; 3-second non-recording preparation after start fixation; "
        value.completionPolicy = (usesHandPlacementPreparation ? "fresh recognized hand towards guidance ball, without video or contact gate; " : "one instruction playback or text fallback; ") + preparationPolicy + "preparation pauses on tracking loss/rest/exit; start remains fixed until explicit reset; supported excursion outside adaptive 5-8cm return region by 2cm, observed return, 0.6s dwell and minimum 3s actual measurement; rest and missing data never complete a task; manual completion fallback retained; unvalidated engineering interaction thresholds, not clinical reach limits"
        if usesHeadFixedROM {
            value.completionPolicy = "one continuous second of fresh directional palm observations fixes the start, including during the preparation cue; head-referenced guide, supported excursion and fresh observed palm center within 10 cm of the start during the return leg; no return dwell"
        }
        value.sweepLevels = SweepLevels.exploration(in: samples); value.environmentChecks = environmentChecks
        value.guideHistory = guideHistory
        value.trackingFrames = trackingFrames; value.trackingGaps = trackingGaps
        value.trackingQualityPolicy = "active measurement only; frame state is the latest provider/joint flags (null means unknown); time is seconds since session start; gaps span rejected polling intervals and close at their last observed invalid frame, not inferred spatial positions; preparation and deliberate rest excluded; no interpolation of missing hand positions; inference envelopes do not establish missing-space reachability"
        value.baselineHeadWorld = Position3D(baselineHead)
        value.initialHandWorld = initialHandWorld.map(Position3D.init)
        if includeEstimates {
            value.regionEstimates = ReachRegion.estimate(samples)
            value.spaceEnvelope = ReachEnvelope.estimate(samples)
        }
        return value
    }
    static func completedRouteCount(_ report: ReachReport?) -> Int {
        guard let report else { return 0 }
        var count = 0
        for route in ReachRoute.allCases {
            guard report.routes.contains(where: { $0.route == route && [.automaticRoundTrip, .userConfirmed].contains($0.endReason) }) else { break }
            count += 1
        }
        return count
    }
    func spaceClosed() {
        spaceIsOpen = false
        tracker.stop()
        if active { finish(completed: false) }
    }
    func reset() { phase = .welcome; report = nil; errorMessage = nil }
}

// Readiness engineering tolerances, separate from the unchanged round-trip detector.
// 0.6s of distinct observations, 3.5cm tremor envelope, 2.5cm net drift.
struct AutomaticStartCandidate {
    private var observations: [(p: SIMD3<Float>, head: SIMD3<Float>, time: Double)] = []
    mutating func reset() { observations.removeAll(keepingCapacity: true) }
    static func median(_ points: [SIMD3<Float>]) -> SIMD3<Float> {
        func axis(_ i: Int) -> Float { let v=points.map{$0[i]}.sorted(); return v[v.count/2] }
        return [axis(0),axis(1),axis(2)]
    }
    mutating func observe(_ p: SIMD3<Float>, head: SIMD3<Float>, time: Double, requiredDuration: Double = 0.6) -> SIMD3<Float>? {
        let duration = requiredDuration.isFinite ? min(10,max(0.6,requiredDuration)) : 0.6
        let window = max(0.7,duration+0.1)
        guard p.allFinite, head.allFinite, time.isFinite else { reset(); return nil }
        if let last=observations.last {
            guard time > last.time else { return nil }
            if time-last.time > 0.25 || simd_distance(p,last.p)>0.08 || simd_distance(head,last.head)>0.08 { reset() }
        }
        observations.append((p,head,time));observations.removeAll { time-$0.time>window }
        let capacity=max(32,Int(ceil(window*120)))
        if observations.count>capacity { observations.removeFirst(observations.count-capacity) }
        guard observations.count>=8, time-observations[0].time>=duration else { return nil }
        let points=observations.map(\.p), center=Self.median(points)
        let n=max(1,points.count/3)
        guard points.allSatisfy({simd_distance($0,center)<=0.035}),
              simd_distance(Self.median(Array(points.prefix(n))),Self.median(Array(points.suffix(n))))<=0.025,
              observations.allSatisfy({simd_distance($0.head,observations.last!.head)<=0.035}) else { return nil }
        return center
    }
}
