import Foundation
import Observation
import QuartzCore
import simd

@MainActor @Observable
final class ReachSession {
    enum Phase { case welcome, setup, positioning, calibrating, checking, spaceChecking, movementPreview, measuring, returning, trackingLost, posturePaused, completed, failed }
    var phase: Phase = .welcome {
        didSet {
            guard phase != oldValue else { return }
            log("phase_\(oldValue)_ended")
            log("phase_\(phase)_started")
        }
    }
    var hand: AffectedHand = .right
    var configuration = ReachConfiguration()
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
    // Transient preparation input only. It never enters raw.json or the workspace.
    private var preparationPositions: [(position: SIMD3<Float>, time: Double)] = []
    private var lastRecord: Double = 0
    private var stableTime: Double = 0
    private var stablePalm: SIMD3<Float>?
    private var lastRaw: (position: SIMD3<Float>, time: Double)?
    private var sampleStartForRoute = 0
    private var roundTripDetector = RoundTripDetector()
    private(set) var movementStartWorld: SIMD3<Float>?
    var movementReturnRadius: Float { roundTripDetector.returnRadius }
    private(set) var preparationNeedsReturn = false
    var canConfirmMovementStart: Bool {
        [.calibrating, .movementPreview].contains(phase) && !isUserPaused && palmWorld != nil && currentDevice != nil && !showHandRecovery
    }
    // Explicit readiness avoids requiring a tremor-free pose while the person watches instructions.
    func confirmMovementStart() {
        guard canConfirmMovementStart, let palm = palmWorld else { return }
        movementStartWorld = preparationPositions.last?.position ?? palm
        if initialHandWorld == nil { initialHandWorld = palm }
        stableTime = 0; checkProgress = 0; routeElapsed = 0; preparationNeedsReturn = false
        phase = .movementPreview
        log("movement_start_confirmed_by_user")
    }
    var movementReturnInstruction: String {
        if movementStartWorld == nil { return "손을 잠깐 편하게 두세요. 출발 영역을 잡아요." }
        if roundTripDetector.dwell > 0 { return "좋아요. 잠깐 머물러 주세요." }
        if roundTripDetector.returnObserved { return "파란 출발 영역 안으로 돌아오세요." }
        if roundTripDetector.hasExcursion { return "가능한 만큼 쓸고, 파란 출발 영역으로 돌아오세요." }
        return "편안하게 움직일 수 있는 만큼 크게 쓸어보세요."
    }
    private var events: [SessionEvent] = []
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
        if isDemo { return "시뮬레이션 손 · 실제 센서 인식이 아니에요" }
        if isUserPaused { return "휴식 중 · 기록하지 않아요" }
        if let reason = observationRejection { return reason }
        if let value = tracker.latest {
            let age = CACurrentMediaTime()-value.time
            if age > configuration.staleSeconds {
                return "손 좌표 갱신이 늦어지고 있어요 · \(Int(max(age,0)*1000)) ms 전 데이터 · 기록 제외"
            }
            if currentDevice == nil { return "손은 인식했어요 · 머리 위치를 확인 중이라 기록은 기다려요" }
        }
        return tracker.statusMessage
    }
    var feedback: String {
        if isUserPaused { return "잠시 쉬는 중 · 기록과 준비 시간이 멈췄어요" }
        if phase == .spaceChecking { return "주변 공간 확인 중 · 아직 기록하지 않아요" }
        if phase == .movementPreview { return "\(preparationRemaining)초 후 자동 시작 · 아직 기록하지 않아요" }
        if phase == .trackingLost || palmWorld == nil { return "손을 다시 인식하고 있어요 · 단계는 유지됩니다" }
        if phase == .posturePaused { return "수동 확인 중" }
        if phase == .checking || phase == .calibrating { return "손 인식 확인 중 · 아직 기록하지 않아요" }
        if phase == .returning { return "이번 방향 기록 완료 · 다음 방향으로 넘어갑니다" }

        return "내 속도로 탐색 중 · 멈춰 쉬어도 기록은 이어져요"
    }
    var title: String {
        switch phase {
        case .positioning: "원하는 자리에 앉아 정면을 봐주세요"
        case .calibrating: "손을 편한 위치에 놓아주세요"
        case .checking: "손을 조금 움직여보세요"
        case .spaceChecking: blockedRoutes.isEmpty ? "측정할 주변 공간을 확인하고 있어요" : "경로와 주변 물체가 겹쳐요"
        case .movementPreview: "\(preparationRemaining)초 후 동작을 시작해요"
        case .measuring: currentRoute.title
        case .returning: "이번 방향의 움직임을 기록했어요"
        case .trackingLost: "손 위치를 다시 확인하고 있어요"
        case .posturePaused: "동반자와 자세·추적을 확인해주세요"
        case .completed: "도달 위치를 기록했어요"
        case .failed: "측정을 시작할 수 없어요"
        default: "나에게 맞는 홀드 위치를 찾아요"
        }
    }
    var subtitle: String {
        switch phase {
        case .positioning: return "안내창을 옆으로 옮겨주세요. 정면을 보고 ‘여기서 측정 시작’을 누르면 지금 머리 위치와 방향을 기준으로 고정해요."
        case .calibrating: return "\(currentRoute.preparation) 영상을 본 뒤 편한 출발 위치에서 ‘이 위치에서 준비’를 눌러주세요."
        case .checking: return "손 위치 표시가 손을 따라오는지 확인해요. 공에 닿을 필요는 없어요."
        case .spaceChecking:
            if !environmentHasObservation { return "주변을 천천히 둘러봐주세요. 아직 감지된 면이 없어 탐색을 시작하지 않아요." }
            if !blockedRoutes.isEmpty { return "\(blockedSurfaceKinds.joined(separator: ", "))와 겹치는 경로가 있어요. 물건을 치워주세요. 의자를 옮겼다면 아래 버튼으로 처음부터 다시 보정해주세요." }
            return "감지한 면에서 경로 겹침을 확인 중이에요. 작은 물건과 팔이 지날 공간은 동반자가 함께 확인해주세요."
        case .trackingLost: return "손을 앞쪽으로 가져와주세요. 확인되면 자동으로 이어집니다."
        case .posturePaused: return "공간과 자세를 확인한 뒤 아래 재개 버튼을 눌러주세요. 원래 머리 위치로 돌아갈 필요는 없어요."
        case .returning: return "잠시 뒤 다음 방향을 안내해요. 손을 원위치에 맞추지 않아도 돼요."
        case .movementPreview: return "\(currentRoute.preparation) 안내가 끝나면 자동으로 기록해요. 준비 시간이 더 필요하면 ‘잠시 쉬기’를 눌러주세요."
        default: return "\(currentRoute.instruction) 초록 공은 내 손이에요. 팔꿈치와 어깨는 자연스럽게 사용하고, 더 움직이기 어렵다면 ‘다음 동작’ 또는 ‘결과 보기’를 눌러주세요."

        }
    }

    func prepare(demo: Bool) {
        startedAt = 0; lastTickTime = 0; restoredElapsed = 0; preparationPositions = []
        rawObservations = []; frameID = nil; segmentID = 0; lastSourceTime = nil
        roundTripDetector = RoundTripDetector(); movementStartWorld = nil; preparationNeedsReturn = false
        showHandRecovery = false; missingDisplayTime = 0; recoveryDisplayTime = 0
        isDemo = demo
        trackingFrames = []; trackingGaps = []; openTrackingGap = nil
        samples = []; report = nil; events = []; errorMessage = nil
        routeObservations = []; validTrackingSeconds = 0; missingTrackingSeconds = 0
        returnStartProgress = 1; routeEndReason = .pathExplored
        phase = .positioning; currentDevice = nil; baselineHead = .zero; routeIndex = 0; routeProgress = 0
        stableTime = 0; checkProgress = 0; stablePalm = nil; lastRaw = nil
        resumeRequested = false; sampleStartForRoute = 0
        palmWorld = nil; initialHandWorld = nil; isUserPaused = false; handSpeed = 0; headMovementNotice = false
        sweeps = .preview; environmentChecks = []; guideHistory = []; blockedRoutes = []; blockedSurfaceKinds = []
        scanClearTime = 0; scanProgress = 0; environmentHasObservation = false; detectedSurfaceCount = 0; lastEnvironmentKey = ""
        guideObstructed = false; environmentWarning = ""; trackingGap = false; observationRejection = nil
        resetObservationProgress()
    }

    func confirmSeatReference() {
        guard phase == .positioning, let device = currentDevice else { return }
        baselineHead = SIMD3<Float>(device.columns.3.x, device.columns.3.y, device.columns.3.z)
        var f = -SIMD3<Float>(device.columns.2.x, 0, device.columns.2.z)
        if simd_length(f) < 0.1 { f = [0, 0, -1] }
        forward = simd_normalize(f); right = simd_normalize(simd_cross(forward, [0, 1, 0]))
        baseline = baselineHead; frameID = UUID().uuidString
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
                if phase == .positioning || phase == .calibrating || phase == .checking {
                    palm = SIMD3<Float>(hand.sign * 0.12 + sin(Float(now) * 2) * 0.003, 1.23, -0.65)
                } else if ProcessInfo.processInfo.arguments.contains("--demo-still") {
                    // QA only: simulate the user's explicit completion after a stationary observation.
                    palm = initialHandWorld ?? baseline
                    if phase == .measuring && routeElapsed > 4 { requestDirectionComplete() }
                } else if phase == .measuring {
                    // Synthetic self-paced hand for QA, independent of the visual guide.
                    let teaching = currentRoute.roundTripPoint(Float(min(routeElapsed / 12, 1)), hand: hand)
                    // Synthetic dimensions only for explicit simulator QA, never real guidance.
                    let reference = SIMD3<Float>(teaching.x * 0.4, teaching.y * 0.45, teaching.z * 0.4)
                    palm = (initialHandWorld ?? baseline) + right * reference.x + SIMD3<Float>(0,reference.y,0) - forward * reference.z

                } else { palm = initialHandWorld ?? baseline }
            } else {
                tracker.refreshDevice(at: now)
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
                environment.surfaces.append(DetectedSurface(kind: "책상·테이블", worldFromSurface: table, width: 0.8, depth: 0.8))
            }
            if isDemo && ProcessInfo.processInfo.arguments.contains("--demo-no-surfaces") { environment.surfaces = [] }
            tick(now: now, dt: dt, palm: palm, device: device, environment: environment)
            do { try await Task.sleep(for: .milliseconds(33)) } catch { return }
        }
    }

    private func tick(now: Double, dt: Double, palm: SIMD3<Float>?, device: simd_float4x4?, environment: EnvironmentSnapshot? = nil, trackingState: HandTrackingState? = nil) {
        lastTickTime = now
        observationRejection = nil
        let state = trackingState ?? (isDemo ? HandTrackingState(providerRunning: true, handTracked: palm != nil,
            skeletonAvailable: palm != nil, wristTracked: palm != nil, middleFingerKnuckleTracked: palm != nil) : tracker.trackingState)
        currentTrackingState = state
        let observedPhase = phase
        let observedRoute = currentRoute
        let observedSegment = segmentID
        let observing = phase == .measuring && !isUserPaused
        var shouldAdvance = false
        var accepted = false
        var lossReason = TrackingLossReason.handUnavailable
        defer {
            updateRecoveryPresentation(dt: dt)
            if observing { recordTrackingQuality(now: now, dt: dt, accepted: accepted, reason: lossReason, state: state) }
            if [.calibrating, .movementPreview].contains(observedPhase), !isUserPaused,
               let palm = palmWorld, currentDevice != nil {
                preparationPositions.append((palm, now))
                preparationPositions.removeAll { now - $0.time > 0.2 }
                if preparationPositions.count > 16 { preparationPositions.removeFirst(preparationPositions.count - 16) }
            } else { preparationPositions.removeAll(keepingCapacity: true) }
            if observing, let frameID {
                let finite = palm.flatMap { $0.allFinite ? Position3D(localPosition($0)) : nil }
                let source = isDemo ? now : tracker.latest?.time
                let duplicate = source != nil && source == lastSourceTime
                let include = observing && accepted && !guideObstructed && !duplicate
                let reason = !accepted ? lossReason.rawValue : (guideObstructed ? "environmentConflict":(duplicate ? "duplicateSourceObservation":"valid"))
                let sequence = (rawObservations.last?.sequence ?? -1) + 1
                rawObservations.append(.init(id:"\(hand.rawValue)-\(sequence)",sequence:sequence,
                    time:max(0,now-startedAt),sourceTimeKnown:source != nil,sourceTime:source,hand:hand,route:observedRoute,phase:String(describing:observedPhase),
                    frameID:frameID,segmentID:observedSegment,position:finite,tracking:state,trackingFlags:ReachTrackingFlag.flags(state),inclusion:include ? "observed":"excluded",reason:reason,boundaryContext:observedPhase == .measuring ? movementStartWorld.map { start in
                        ReachBoundaryContext(startPosition:Position3D(localPosition(start)),excursionConfirmed:roundTripDetector.hasExcursion,
                            returnObserved:roundTripDetector.returnObserved,returnRadius:roundTripDetector.returnRadius)
                    }:nil))
                lastSourceTime = source
                if observing && !include { segmentID += 1 }
            }
            if shouldAdvance { completeMovement(reason: .automaticRoundTrip) }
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
        if isUserPaused {
            lastRaw = nil; handSpeed = 0; palmWorld = nil
            return
        }
        if phase == .movementPreview && !(isDemo && ProcessInfo.processInfo.arguments.contains("--demo-preview-only")) {
            guard let palm, palm.allFinite, currentDevice != nil,
                  state.handTracked != false, state.wristTracked != false, state.middleFingerKnuckleTracked != false,
                  state.skeletonAvailable != false, state.providerRunning != false else {
                if !trackingGap { log("tracking_gap_stage_retained", now) }
                trackingGap = true; palmWorld = nil; return
            }
            if trackingGap { log("tracking_recovered_without_resume_gate", now); trackingGap = false }
            palmWorld = palm
            preparationNeedsReturn = movementStartWorld.map { simd_distance(palm,$0) > max(0.05, movementReturnRadius) } ?? true
            // Pause, never bounce back to calibration or erase the chosen start automatically.
            // The person can return to the blue area, or explicitly choose a new start.
            if preparationNeedsReturn { return }
            palmWorld = palm
            if let p = palmWorld { targetWorld = p }
            handSpeed = 0
            routeElapsed += dt
            if routeElapsed >= 3 { beginMovement() }
            return
        }
        if phase == .completed { return }
        handSpeed = 0
        guard let palm, let device = currentDevice, palm.x.isFinite, palm.y.isFinite, palm.z.isFinite,
              state.providerRunning != false, state.handTracked != false, state.skeletonAvailable != false,
              state.wristTracked != false, state.middleFingerKnuckleTracked != false else {
            if currentDevice == nil { lossReason = .headUnavailable }
            else if state.providerRunning == false { lossReason = .providerUnavailable }
            else if state.handTracked == false { lossReason = .handNotTracked }
            else if state.skeletonAvailable == false { lossReason = .skeletonUnavailable }
            else if state.wristTracked == false { lossReason = .wristNotTracked }
            else if state.middleFingerKnuckleTracked == false { lossReason = .knuckleNotTracked }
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
            observationRejection = "갑작스러운 손 좌표 변화가 감지돼 이번 위치를 기록에서 제외했어요"
            if !trackingGap { log("outlier_dropped_stage_retained", now) }; trackingGap = true; return
        }
        if let oldRaw, now > oldRaw.time, now - oldRaw.time < 0.25 {
            handSpeed = simd_distance(palm, oldRaw.position) / Float(now - oldRaw.time)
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
            environmentWarning = !environmentHasObservation ? "주변 면 인식이 갱신 중이에요. 동반자와 공간을 확인해주세요." :
                (kinds.isEmpty ? "" : "손의 이동이 감지된 면과 가까워요. 물건을 치우거나 다른 쪽으로 움직여주세요.")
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
            targetWorld = palm
            guard isDemo else { break } // Real users finish watching the video before choosing their start.
            if let fixed = stablePalm, simd_distance(fixed, palm) < 0.03 { stableTime += dt }
            else { stablePalm = palm; stableTime = 0 }
            checkProgress = min(stableTime / 1.2, 1)
            if stableTime >= 1.2 {
                movementStartWorld = stablePalm ?? palm
                if initialHandWorld == nil { initialHandWorld = palm }
                stableTime = 0; checkProgress = 0; phase = .movementPreview; routeElapsed = 0
                log("movement_start_fixed_before_preparation", now)
            }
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
                kinds.insert("현재 손 주변의 면")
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
            shouldAdvance = record(palm, now)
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
        guard phase == .movementPreview, !isUserPaused, let start = movementStartWorld else { return }
        sampleStartForRoute = samples.count
        resetObservationProgress()
        lastRecord = 0; lastRaw = nil; lastSourceTime = nil; preparationPositions.removeAll(keepingCapacity: true)
        roundTripDetector = RoundTripDetector(); roundTripDetector.prime(start:start)
        phase = .measuring
        guideHistory.append(PersonalGuideSnapshot(route: currentRoute, bounds: sweeps, sourceSampleCount: samples.count))
        log("three_plane_observation_started_\(currentRoute.rawValue)")
    }
    func requestDirectionComplete() {
        guard phase == .measuring, !isUserPaused else { return }
        completeMovement(reason: .userConfirmed)
    }
    private func completeMovement(reason: RouteEndReason) {
        guard phase == .measuring, !isUserPaused else { return }
        closeTrackingGap("routeEnded")
        completeRoute(reason: reason)
        log("observation_ended_\(reason.rawValue)")
        let completedRoute = currentRoute
        log("movement_completed_\(completedRoute.rawValue)")
        if routeIndex == ReachRoute.allCases.count-1 {
            finish(completed: true)
            onMovementCompleted?(completedRoute)
            return
        }
        movementStartWorld = nil
        routeIndex += 1; routeProgress = 0; phase = .calibrating; stablePalm = nil; stableTime = 0
        sampleStartForRoute = samples.count
        sweeps = SweepLevels.exploration(in: samples)
        guideObstructed = false; environmentWarning = ""; lastRaw = nil
        resetObservationProgress()
        log("next_plane_preparation_started")
        onMovementCompleted?(completedRoute)
    }
    func toggleUserPause() {
        guard [.calibrating, .movementPreview, .measuring].contains(phase) else { return }
        if !isUserPaused { closeTrackingGap("userRest") }
        roundTripDetector.invalidateContinuity()
        if phase == .calibrating { stableTime = 0; stablePalm = nil; checkProgress = 0 }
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
                                   targetDistance: simd_distance(palm, targetWorld), environmentConflict: guideObstructed, headPosition: Position3D(headLocalPosition(palm)), positionReference: "initialHead", trackingState: currentTrackingState))
        guard !guideObstructed else { roundTripDetector.invalidateContinuity(); return false }
        let complete = roundTripDetector.observe(palm,time: now)
        movementStartWorld = roundTripDetector.start
        return complete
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
        value.sessionID = UUID() // Legacy per-arm report ID; parent record owns bilateral session/attempt identity.
        value.completionPolicy = "stable valid hand start fixed before each task introduction; 3-second non-recording preparation pauses on missing hand and recaptures start after leaving it; supported excursion outside adaptive 5-8cm return region by 2cm, observed return, 0.6s dwell and minimum 3s actual measurement; rest and missing data never complete a task; manual fallback retained; unvalidated engineering interaction thresholds, not clinical reach limits"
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
    static func completedArm(_ arm: ReachRawArm) -> ReachRawArm {
        var arm = arm
        let count = completedRouteCount(arm.report), routes = Set(ReachRoute.allCases.prefix(count))
        arm.observations = arm.observations.filter { routes.contains($0.route) }
        let lastRoute = ReachRoute.allCases.prefix(count).last
        let end = arm.events.last(where: { $0.kind == "movement_completed_\(lastRoute?.rawValue ?? "")" })?.time ?? arm.observations.last?.time ?? 0
        arm.events = arm.events.filter { $0.time <= end }
        if var report = arm.report {
            let oldCount = report.samples.count
            report.samples = report.samples.filter { routes.contains($0.route) }
            report.routes = report.routes.filter { routes.contains($0.route) && $0.endReason != .interrupted }
            report.events = arm.events
            report.guideHistory = report.guideHistory.filter { routes.contains($0.route) }
            report.environmentChecks = report.environmentChecks.filter { $0.time <= end }
            let frames = (report.trackingFrames ?? []).filter { routes.contains($0.route) }
            report.trackingFrames = frames
            report.trackingGaps = report.trackingGaps?.filter { routes.contains($0.route) }
            if oldCount != report.samples.count {
                var previous: Double?; var valid = 0.0, missing = 0.0
                for frame in frames {
                    let dt = min(0.06, max(0, previous.map { frame.time - $0 } ?? 0.033))
                    if frame.accepted { valid += dt } else { missing += dt }
                    previous = frame.time
                }
                report.validTrackingSeconds = valid; report.missingTrackingSeconds = missing
                report.regionEstimates = nil; report.spaceEnvelope = nil
            }
            report.completed = count == ReachRoute.allCases.count
            arm.report = report
        }
        arm.workflowStatus = count == ReachRoute.allCases.count ? "completed" : (count == 0 ? "notStarted" : "inProgress")
        return arm
    }
    func restoreCompleted(_ source: ReachRawArm, demo: Bool) {
        let arm = Self.completedArm(source)
        prepare(demo: demo)
        hand = arm.hand; rawObservations = arm.observations; events = arm.events
        samples = arm.report?.samples ?? []; routeObservations = arm.report?.routes ?? []
        trackingFrames = arm.report?.trackingFrames ?? []; trackingGaps = arm.report?.trackingGaps ?? []
        validTrackingSeconds = arm.report?.validTrackingSeconds ?? 0
        missingTrackingSeconds = arm.report?.missingTrackingSeconds ?? 0
        guideHistory = arm.report?.guideHistory ?? []; environmentChecks = arm.report?.environmentChecks ?? []
        configuration = arm.report?.configuration ?? configuration
        initialHandWorld = arm.report?.initialHandWorld?.vector
        restoredElapsed = max(rawObservations.last?.time ?? 0, events.last?.time ?? 0) + 0.033
        lastTickTime = restoredElapsed
        segmentID = (rawObservations.map(\.segmentID).max() ?? 0) + 1
        routeIndex = Self.completedRouteCount(arm.report); sampleStartForRoute = samples.count
        sweeps = SweepLevels.exploration(in: samples)
        log("recovery_completed_movements_restored")
        // A new world reference must be explicitly confirmed before tracking proceeds.
        phase = .positioning
    }
    func useRecoveryReference(_ frame: ReachFrame, initialHand: Position3D?) {
        initialHandWorld = initialHand?.vector
        useReference(frame)
        log("recovery_reference_manually_registered")
    }
    func spaceClosed() {
        spaceIsOpen = false
        tracker.stop()
        if active { finish(completed: false) }
    }
    func reset() { phase = .welcome; report = nil; errorMessage = nil }
}
