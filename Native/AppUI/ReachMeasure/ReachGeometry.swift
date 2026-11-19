import Foundation
import ReachGuidanceNative
import simd

extension RCReachPoint {
    init(_ point: SIMD3<Float>) { self.init(x: point.x, y: point.y, z: point.z) }
}

enum AffectedHand: String, Codable, CaseIterable, Identifiable {
    case left, right
    var id: String { rawValue }
    var title: String { self == .left ? dynoText("왼손", "Left hand") : dynoText("오른손", "Right hand") }
    var sign: Float { self == .left ? -1 : 1 }
}

enum ReachRoute: String, Codable, CaseIterable, Identifiable {
    case horizontalSweep, frontalArc, sagittalArc
    // Kept for decoding previous reports; the current flow has only these three tasks.
    case reachForward, reachUp, reachOutward, reachInward, reachDown
    case verticalFront, verticalOutward, verticalSide, verticalInward
    case horizontalLow, horizontalMiddle, horizontalHigh
    static let allCases: [ReachRoute] = [.horizontalSweep, .frontalArc, .sagittalArc]
    // Existing report string carries protocol identity without adding JSON fields.
    static let measurementProtocol = "ReachMeasure/three-plane-v2; left then right; fresh-hand robust automatic preparation after one instruction playback or text fallback; sagittal low-forward-up-and-return; head-fixed +x right +y up -z forward; no imposed shoulder angle or reach height"
    var id: String { rawValue }
    var isThreePlane: Bool { Self.allCases.contains(self) }
    var isRangeFinding: Bool { rangeDirection != nil }
    var isVertical: Bool { [.verticalFront, .verticalOutward, .verticalSide, .verticalInward].contains(self) }
    var family: String { isThreePlane ? dynoText("세 평면의 손 궤적", "Hand Paths in Three Planes") : (isRangeFinding ? dynoText("나의 도달 방향 확인", "Explore Your Reach") : (isVertical ? dynoText("나의 세로 경계 탐색", "Explore Vertical Reach") : dynoText("나의 높이별 가로 탐색", "Explore Side-to-Side Reach"))) }
    var rangeDirection: ReachDirection? {
        switch self {
        case .reachForward: .forward
        case .reachUp: .upward
        case .reachOutward: .outward
        case .reachInward: .inward
        case .reachDown: .downward
        default: nil
        }
    }
    var instruction: String {
        switch self {
        case .horizontalSweep: dynoText("팔 쪽 옆에서 시작해 몸 앞을 지나 반대쪽으로 크게 쓸어보세요. 가능한 높이에서 팔을 자연스럽게 뻗어요.", "Start at your side and sweep across your body. Keep your arm at a comfortable height.")
        case .frontalArc: dynoText("팔 쪽 옆에서 위로 올리고 반대쪽으로 큰 호를 그려보세요. 머리 위가 어렵다면 닿는 높이까지만 움직여요.", "Start at your side and sweep up and across. Go only as high as feels comfortable.")
        case .sagittalArc: dynoText("편한 낮은 위치에서 팔을 앞으로 들어 올린 뒤 같은 위치로 내려보세요. 가능한 높이까지만 움직여요.", "Lift your arm forward from a comfortable low position, then lower it along the same path.")
        case .reachForward: dynoText("편안한 범위에서 손을 정면 앞으로 보내고, 팔꿈치를 자연스럽게 펴보세요.", "Reach straight ahead as far as feels comfortable. Let your elbow extend naturally.")
        case .reachUp: dynoText("손을 앞쪽 위로 올려, 내가 편안하게 도달할 수 있는 높은 곳을 찾아보세요.", "Reach forward and up to a height that feels comfortable.")
        case .reachOutward: dynoText("편안한 범위에서 손을 측정하는 팔 쪽 바깥으로 보내보세요.", "Reach out to the side of the arm being measured.")
        case .reachInward: dynoText("편안한 범위에서 손을 몸 앞을 가로질러 반대쪽으로 보내보세요.", "Reach across the front of your body as far as feels comfortable.")
        case .reachDown: dynoText("다리와 의자를 피해 손을 앞쪽 아래로 내려, 편안하게 닿는 곳을 찾아보세요.", "Reach down and forward, clear of your legs and chair.")
        case .verticalFront: dynoText("정면에서 편안하게 닿는 낮은 곳부터 높은 곳까지 호를 그려보세요.", "Trace an arc in front of you from low to high.")
        case .verticalOutward: dynoText("바깥 대각선에서 낮은 곳부터 높은 곳까지 큰 호를 그려보세요.", "Trace an arc outward at an angle, from low to high.")
        case .verticalSide: dynoText("팔 쪽 옆 공간에서 아래부터 위까지 넓게 쓸어보세요.", "Sweep up at the side of the arm being measured.")
        case .verticalInward: dynoText("몸 앞을 가로지르는 대각선에서 아래부터 위까지 쓸어보세요.", "Sweep up at an angle across the front of your body.")
        case .horizontalLow: dynoText("낮은 높이에서 왼쪽부터 오른쪽으로, 편하게 뻗을 수 있는 바깥 경계를 훑어보세요.", "Sweep from left to right at a low, comfortable height.")
        case .horizontalMiddle: dynoText("중간 높이에서 오른쪽부터 왼쪽으로, 편안하게 닿는 범위를 훑어보세요.", "Sweep from right to left at a comfortable middle height.")
        case .horizontalHigh: dynoText("높은 곳에서 편안한 범위만 좌우로 훑어보세요. 이 높이가 어렵다면 손을 낮춰도 괜찮아요.", "Sweep side to side as high as feels comfortable. You can lower your hand.")
        }
    }
    var preparation: String {
        switch self {
        case .horizontalSweep: dynoText("측정하는 팔 쪽 옆의 편한 높이에서 시작해요. 반대쪽까지 꼭 도달할 필요는 없어요.", "Start at a comfortable height beside the arm being measured. You can stop before reaching the other side.")
        case .frontalArc: dynoText("팔 쪽 옆에서 시작해요. 위를 지나 반대쪽으로 향하는 모양만 참고하고 가능한 만큼 움직여요.", "Start at your side, then reach up and across as far as feels comfortable.")
        case .sagittalArc: dynoText("손이 보이는 몸 앞쪽의 편한 낮은 위치에서 시작해요. 몸 옆으로 완전히 내릴 필요는 없어요.", "Start low in front of you with your hand visible. You can keep your arm slightly raised.")
        default: instruction
        }
    }
    var viewpoint: String {
        switch self {
        case .horizontalSweep: dynoText("위에서 본 동작", "Top View")
        case .frontalArc: dynoText("앞에서 본 동작", "Front View")
        default: dynoText("옆에서 본 동작", "Side View")
        }
    }
    /// Unitless teaching sketch only. Never used as a world target or a reachable-space estimate.
    func illustrationPoint(_ progress: Float, hand: AffectedHand) -> SIMD3<Float> {
        let t = min(max(progress, 0), 1), a = Float.pi * t
        switch self {
        case .horizontalSweep: return [hand.sign * cos(a), 0, -sin(a)]
        case .frontalArc: return [hand.sign * cos(a), sin(a), 0]
        case .sagittalArc: return [0, -cos(a), -sin(a)]
        default: return .zero
        }
    }
    /// One self-paced outward-and-return example; never a target or success test.
    func roundTripPoint(_ progress: Float, hand: AffectedHand) -> SIMD3<Float> {
        let t = min(max(progress,0),1)
        return illustrationPoint(t <= 0.5 ? t*2 : (1-t)*2, hand: hand)
    }
    var title: String {
        switch self {
        case .horizontalSweep: dynoText("수평으로 크게 쓸기", "Side-to-side sweep")
        case .frontalArc: dynoText("정면에서 큰 호 그리기", "Overhead arc")
        case .sagittalArc: dynoText("앞으로 들어 올렸다 내리기", "Lift forward and lower")
        case .reachForward: dynoText("앞으로 뻗기", "Reach forward")
        case .reachUp: dynoText("위로 뻗기", "Reach up")
        case .reachOutward: dynoText("바깥으로 뻗기", "Reach outward")
        case .reachInward: dynoText("안쪽으로 뻗기", "Reach across")
        case .reachDown: dynoText("아래로 뻗기", "Reach down")
        case .verticalFront: dynoText("정면 위아래", "Up and down in front")
        case .verticalOutward: dynoText("바깥 대각선 위아래", "Up and down diagonally outward")
        case .verticalSide: dynoText("바깥 옆 위아래", "Up and down at the side")
        case .verticalInward: dynoText("안쪽 대각선 위아래", "Up and down diagonally inward")
        case .horizontalLow: dynoText("낮은 높이 좌우", "Low side-to-side sweep")
        case .horizontalMiddle: dynoText("중간 높이 좌우", "Mid-height side-to-side sweep")
        case .horizontalHigh: dynoText("높은 높이 좌우", "High side-to-side sweep")
        }
    }
    // Hand-origin reference guides, not shoulder calibration or a clinical RWS protocol.
    func offset(progress: Float, hand: AffectedHand, sweeps: SweepLevels = .preview) -> SIMD3<Float> {
        let t = min(max(progress, 0), 1)
        if isThreePlane { return .zero } // Teaching sketches do not impose physical coordinates.
        if isRangeFinding { return .zero }
        if isVertical {
            let angle: Float = switch self {
            case .verticalOutward: .pi / 4
            case .verticalSide: .pi * 5 / 12
            case .verticalInward: -.pi / 4
            default: 0
            }
            // A visual scaffold from the user's observations, not a fitted reachable surface.
            if t < 0.12 {
                let u = t / 0.12
                return [0, sweeps.low * u * u * (3 - 2*u), 0]
            }
            let u = (t - 0.12) / 0.88
            let directionX = hand.sign * sin(angle)
            let side = directionX < 0 ? -sweeps.left : sweeps.right
            let height = sweeps.low + (sweeps.high - sweeps.low) * (1 - cos(.pi * u)) / 2
            return [directionX * side * sin(.pi * u), height, -cos(angle) * sweeps.depth * sin(.pi * u)]
        }
        let y: Float = switch self {
        case .horizontalLow: sweeps.low
        case .horizontalHigh: sweeps.high
        default: (sweeps.low + sweeps.high) / 2
        }
        let u = self == .horizontalMiddle ? 1 - t : t
        // A curved sweep invites reaching around the boundary rather than translating along a bar.
        return [sweeps.left + (sweeps.right - sweeps.left) * u, y, -sweeps.depth * sin(.pi * u)]
    }
}

struct SweepLevels: Codable {
    var low: Float
    var high: Float
    var left: Float
    var right: Float
    var depth: Float
    var hasObservedRange: Bool
    static let preview = SweepLevels(low: 0, high: 0, left: 0, right: 0, depth: 0, hasObservedRange: false)
    static func exploration(in samples: [ReachSample]) -> SweepLevels {
        // Require three consecutive valid observations; a lone spike must not stretch a guide.
        // No hold or dwell is required: continuous movement also produces these windows.
        var supported: [SIMD3<Float>] = []
        for i in samples.indices where i >= 2 {
            let window = Array(samples[(i-2)...i])
            guard window.allSatisfy({ !$0.environmentConflict && $0.route == window[0].route && $0.position.vector.allFinite }),
                  window[2].time > window[0].time, window[2].time-window[0].time <= 0.4 else { continue }
            let p = window.map { $0.position.vector }
            // Positive/negative directional minima across each window reject single-frame extremes.
            supported.append([p.map(\.x).min()!, p.map(\.y).min()!, p.map(\.z).min()!])
            supported.append([p.map(\.x).max()!, p.map(\.y).max()!, p.map(\.z).max()!])
        }
        guard !supported.isEmpty else { return .preview }
        // Component extrema supported by all three points, not one extreme in the window.
        let headReferenced = samples.contains { $0.positionReference == "initialHead" }
        var low: Float = headReferenced ? supported[1].y : 0
        var high: Float = headReferenced ? supported[0].y : 0
        var left: Float = headReferenced ? supported[1].x : 0
        var right: Float = headReferenced ? supported[0].x : 0
        var depth: Float = 0
        var nearZ: Float = supported[0].z
        var farZ: Float = supported[1].z
        for i in stride(from: 0, to: supported.count, by: 2) {
            let minima = supported[i], maxima = supported[i+1]
            left = min(left, maxima.x); right = max(right, minima.x)
            low = min(low, maxima.y); high = max(high, minima.y); depth = max(depth, -maxima.z)
            nearZ = max(nearZ, minima.z); farZ = min(farZ, maxima.z)
        }
        if headReferenced {
            if high < low { let center = (high+low)/2; low = center; high = center }
            if right < left { let center = (right+left)/2; left = center; right = center }
        }
        return SweepLevels(low: low, high: high, left: left, right: right, depth: depth,
                           hasObservedRange: max(high-low, max(right-left, headReferenced ? max(0, nearZ-farZ) : depth)) >= 0.015)
    }
}

extension SIMD3 where Scalar == Float {
    var allFinite: Bool { x.isFinite && y.isFinite && z.isFinite }
}

enum ReachDirection: String, CaseIterable, Identifiable {
    case forward, outward, inward, upward, downward
    var id: String { rawValue }
    func vector(hand: AffectedHand) -> SIMD3<Float> {
        switch self {
        case .forward: [0,0,-1]
        case .outward: [hand.sign,0,0]
        case .inward: [-hand.sign,0,0]
        case .upward: [0,1,0]
        case .downward: [0,-1,0]
        }
    }
    var title: String {
        switch self {
        case .forward: dynoText("앞쪽", "Front")
        case .outward: dynoText("바깥쪽", "Outward")
        case .inward: dynoText("안쪽", "Inward")
        case .upward: dynoText("위쪽", "Top")
        case .downward: dynoText("아래쪽", "Down")
        }
    }
}

struct ReachConfiguration: Codable {
    var obstacleMargin: Float = 0.08
    var spaceScanSeconds: Double = 3
    var staleSeconds: Double = 0.25
    var recognitionSeconds: Double = 2
    var headTranslationLimit: Float = 0.1
    var followDistance: Float = 0.09 // Report proximity to the guide; never gates movement.
    var acknowledgementSeconds: Double = 1.2

}

struct Position3D: Codable, Equatable {
    var x: Float
    var y: Float
    var z: Float
    init(_ v: SIMD3<Float>) { x = v.x; y = v.y; z = v.z }
    var vector: SIMD3<Float> { [x, y, z] }
}
struct HandTrackingState: Codable, Equatable {
    var providerRunning: Bool? = nil
    var handTracked: Bool? = nil
    var skeletonAvailable: Bool? = nil
    var wristTracked: Bool? = nil
    var middleFingerKnuckleTracked: Bool? = nil
    // Optional additive metadata: nil preserves pre-existing midpoint records.
    var positionSource: String? = nil
    var positionEstimated: Bool? = nil
    var trackedKnuckleCount: Int? = nil
    var isDirectGuidancePoint: Bool {
        let wristOnly = positionSource == "wrist" && trackedKnuckleCount == 0
        return (positionSource == "trackedPalmCenter" || wristOnly) && hasKnownMeasurementPosition
    }
    var hasKnownMeasurementPosition: Bool {
        guard positionEstimated != true else { return false }
        switch positionSource {
        case "trackedPalmCenter": return handTracked == true && skeletonAvailable == true && (1...3).contains(trackedKnuckleCount ?? 0)
        case "wrist": return wristTracked == true
        case "middleFingerKnuckle": return middleFingerKnuckleTracked == true
        case nil: return wristTracked == true && middleFingerKnuckleTracked == true
        default: return false
        }
    }
    var hasMeasurementPosition: Bool {
        guard positionEstimated != true else { return false }
        switch positionSource {
        case "trackedPalmCenter": return handTracked == true && skeletonAvailable == true && (1...3).contains(trackedKnuckleCount ?? 0)
        case "wrist": return wristTracked == true
        case "middleFingerKnuckle": return middleFingerKnuckleTracked == true
        case nil: return wristTracked != false && middleFingerKnuckleTracked != false
        default: return false
        }
    }
}
enum TrackingLossReason: String, Codable {
    case valid, handUnavailable, providerUnavailable, handNotTracked, skeletonUnavailable
    case wristNotTracked, knuckleNotTracked, staleObservation, headUnavailable, invalidCoordinates, positionJump
    var title: String {
        switch self {
        case .valid: dynoText("유효 관찰", "Valid sample")
        case .handUnavailable: dynoText("손 좌표 없음", "No hand position")
        case .providerUnavailable: dynoText("손 추적 중단", "Hand tracking stopped")
        case .handNotTracked: dynoText("손 추적 누락", "Hand tracking lost")
        case .skeletonUnavailable: dynoText("관절 정보 없음", "No joint data")
        case .wristNotTracked: dynoText("손목 추적 누락", "Wrist tracking lost")
        case .knuckleNotTracked: dynoText("가운데손가락 시작 관절 누락", "Middle finger base not detected")
        case .staleObservation: dynoText("손 좌표 갱신 지연", "Hand position update delayed")
        case .headUnavailable: dynoText("머리 좌표 누락", "Head position not detected")
        case .invalidCoordinates: dynoText("유효하지 않은 좌표", "Invalid position")
        case .positionJump: dynoText("급격한 좌표 변화 제외", "Sudden position change excluded")
        }
    }
}
struct TrackingFrame: Codable {
    var time: Double
    var route: ReachRoute
    var accepted: Bool
    var reason: TrackingLossReason
    var state: HandTrackingState
    var observationAge: Double?
}
struct TrackingGap: Codable, Identifiable {
    var id = UUID()
    var route: ReachRoute
    var startTime: Double
    var endTime: Double
    var duration: Double
    var reasons: [TrackingLossReason]
    var closedBy: String? = nil
}
struct ReachSample: Codable, Identifiable {
    var id = UUID()
    var time: Double
    var route: ReachRoute
    var position: Position3D
    var target: Position3D
    var targetDistance: Float
    var environmentConflict: Bool = false
    var headPosition: Position3D? = nil
    var positionReference: String? = nil
    var trackingState: HandTrackingState? = nil
}
struct SessionEvent: Codable { var time: Double; var kind: String }
enum RouteEndReason: String, Codable {
    case automaticRoundTrip, pathExplored, followingNotConfirmed, observationPaused, returnedByUser, timeLimit, userConfirmed, interrupted
    var title: String {
        switch self {
        case .automaticRoundTrip: dynoText("왕복 패턴 감지 · 자동 전환", "Return movement detected · Moving on")
        case .pathExplored: dynoText("확장 안내 완료", "Extended guidance complete")
        case .followingNotConfirmed: dynoText("공과 간격 유지 · 관찰 종료", "Distance from ball held · Recording ended")
        case .observationPaused: dynoText("움직임 잠시 유지 · 관찰 종료", "Movement held · Recording ended")
        case .returnedByUser: dynoText("손 복귀 · 관찰 종료", "Hand returned · Recording ended")
        case .timeLimit: dynoText("관찰 시간 종료", "Recording time ended")
        case .userConfirmed: dynoText("동작 기록 완료", "Movement recorded")
        case .interrupted: dynoText("진행 중 종료", "Stopped early")
        }
    }
}
struct RouteObservation: Codable, Identifiable {
    var route: ReachRoute
    var endReason: RouteEndReason
    var exploredFraction: Double?
    var sampleCount: Int
    var observedDistance: Float
    var nearTargetFraction: Double?
    var id: String { route.rawValue }
}
struct PersonalGuideSnapshot: Codable {
    var route: ReachRoute
    var bounds: SweepLevels
    var sourceSampleCount: Int
}
struct ReachReport: Codable {
    var schemaVersion = 16
    var guidePolicy = "selected-hand horizontal, frontal and sagittal sweeps in that order, adapted from Herrera et al. Fig.4/7; unitless teaching sketch with automatic 3-second preparation before each task; no fixed world endpoint, shoulder angle or adult-sized guide; observed hand paths only; no ellipsoid fitting"
    var completionPolicy = "initial hand-recognition gate once; automatic 3-second non-recording task introductions without hand reacquisition gates; short stable start averaging; supported excursion outside the return region by 2cm and observed return plus 0.6s dwell advances automatically; adaptive 5–8cm return radius (20% of peak) and minimum 3s observation are unvalidated engineering thresholds; rest and missing data never complete a task; optional manual finish for insufficient motion/return; no clinical limit or full-path-success claim"
    var environmentPolicy = "detected finite planes with clearance margin; unknown space blocks initial start; actual hand positions and consecutive segments are checked; in-session warnings flag samples without resetting measurement; no predicted freehand path or full-body collision avoidance"
    var sweepLevels: SweepLevels = .preview
    var guideHistory: [PersonalGuideSnapshot] = []
    var environmentChecks: [EnvironmentCheck] = []
    var measurementMode = "self-paced out-and-return three-plane observation; automatic preparation is not recorded; green marker follows actual hand, not an autonomous target; completion ends sampling before transition; outward and return observations are both retained; automatic observed round-trip heuristic with optional manual fallback; no clinical physical-return validation, endpoint success, imposed motion speed or time-limit completion"
    var postureMonitoring = "companion observation; no automatic trunk compensation or tracking-error validation"
    var sessionID = UUID()
    var date = Date()
    var hand: AffectedHand
    var isDemo: Bool
    var completed: Bool
    var configuration: ReachConfiguration
    var palmMethod = "ARKit wrist-middleFingerKnuckle midpoint; estimated palm center"
    var coordinateSystem = "meters; position, target and headPosition are relative to explicitly captured initial head with frozen horizontal yaw axes; +x right, +y gravity-up, -z forward; initialHandWorld is metadata only, never the coordinate origin; world reconstruction uses baselineWorld == baselineHeadWorld"
    var baselineHeadWorld: Position3D? = nil
    var initialHandWorld: Position3D? = nil
    var trackingFrames: [TrackingFrame]? = nil
    var trackingGaps: [TrackingGap]? = nil
    var trackingQualityPolicy: String? = nil
    var regionEstimates: [ReachRegion]? = nil
    var spaceEnvelope: ReachEnvelope? = nil
    var baselineWorld: Position3D
    var rightWorld: Position3D
    var forwardWorld: Position3D
    var samples: [ReachSample]
    var events: [SessionEvent]
    var routes: [RouteObservation] = []
    var validTrackingSeconds: Double = 0
    var missingTrackingSeconds: Double = 0
}
enum ReachGeometry {
    /// Projection is visual guidance only; every valid hand point is still recorded off-path.
    static func nearestProgress(to point: SIMD3<Float>, route: ReachRoute, hand: AffectedHand, sweeps: SweepLevels = .preview) -> Double {
        if route.isRangeFinding { return 0 }
        var nearest: Float = .infinity
        var result = 0.0
        for i in 0...200 {
            let t = Float(i) / 200
            let distance = simd_distance(point, route.offset(progress: t, hand: hand, sweeps: sweeps))
            if distance < nearest { nearest = distance; result = Double(t) }
        }
        // Refine the nearest coarse interval so the marker does not jump in 1/200 steps.
        var lower = max(0, Float(result) - 0.005)
        var upper = min(1, Float(result) + 0.005)
        for _ in 0..<12 {
            let a = lower + (upper - lower) / 3
            let b = upper - (upper - lower) / 3
            let da = simd_distance_squared(point, route.offset(progress: a, hand: hand, sweeps: sweeps))
            let db = simd_distance_squared(point, route.offset(progress: b, hand: hand, sweeps: sweeps))
            if da < db { upper = b } else { lower = a }
        }
        return Double((lower + upper) / 2)
    }
    /// Display-only response; raw observations and reach calculations must bypass it.
    static func displayBlend(deltaTime: Double) -> Float {
        Float(1 - exp(-max(0, deltaTime) / 0.045))
    }
    static func percentile(_ values: [Float], fraction: Float = 0.95) -> Float {
        guard !values.isEmpty else { return 0 }
        let sorted = values.sorted()
        return sorted[Int(Float(sorted.count - 1) * min(max(fraction, 0), 1))]
    }
    static func supportedDistance(in samples: [ReachSample]) -> Float {
        var distance: Float = 0
        for i in samples.indices where i >= 2 {
            let window = samples[(i-2)...i]
            guard window.allSatisfy({ !$0.environmentConflict && $0.route == samples[i].route && $0.position.vector.allFinite }),
                  samples[i].time > samples[i-2].time, samples[i].time-samples[i-2].time <= 0.4 else { continue }
            distance = max(distance, window.map { simd_length($0.position.vector) }.min() ?? 0)
        }
        return distance
    }
    static func directionalDistance(_ route: ReachDirection, samples: [ReachSample], hand: AffectedHand) -> Float {
        let bounds = SweepLevels.exploration(in: samples)
        return switch route {
        case .forward: bounds.depth
        case .outward: hand == .right ? bounds.right : -bounds.left
        case .inward: hand == .right ? -bounds.left : bounds.right
        case .upward: bounds.high
        case .downward: -bounds.low
        }
    }

    static func isFresh(now: Double, timestamp: Double, maximumAge: Double) -> Bool {
        now >= timestamp && now - timestamp <= maximumAge
    }
}

/// Display-only projected envelopes. The interior is inferred, never placement evidence.
struct ReachRegion: Codable {
    var route: ReachRoute
    var vertices: [Position3D]
    static func plane(_ p: SIMD3<Float>, route: ReachRoute) -> SIMD2<Float> {
        switch route {
        case .horizontalSweep: [p.x, p.z]
        case .frontalArc: [p.x, p.y]
        default: [p.z, p.y]
        }
    }
    static func estimate(_ samples: [ReachSample]) -> [ReachRegion] {
        ReachRoute.allCases.compactMap { route in
            let values = samples.filter { $0.route == route }
            var points: [SIMD3<Float>] = []
            if values.count >= 3 {
                for i in 2..<values.count {
                    let window = Array(values[(i-2)...i])
                    guard window.allSatisfy({ !$0.environmentConflict && $0.headPosition != nil }),
                          window[2].time > window[0].time, window[2].time-window[0].time <= 0.4 else { continue }
                    points += window.compactMap(\.headPosition).map(\.vector).filter { $0.x.isFinite && $0.y.isFinite && $0.z.isFinite }
                }
            }
            guard points.count >= 9 else { return nil }
            let projected: [SIMD2<Float>] = points.map { plane($0, route: route) }
            let unique: Set<SIMD2<Float>> = Set(projected)
            let sorted: [SIMD2<Float>] = unique.sorted { a, b in
                if a.x == b.x { return a.y < b.y }
                return a.x < b.x
            }
            guard sorted.count >= 3 else { return nil }
            func cross(_ a: SIMD2<Float>, _ b: SIMD2<Float>, _ c: SIMD2<Float>) -> Float {
                (b.x-a.x)*(c.y-a.y)-(b.y-a.y)*(c.x-a.x)
            }
            func half(_ input: [SIMD2<Float>]) -> [SIMD2<Float>] {
                var result: [SIMD2<Float>] = []
                for p in input {
                    while result.count >= 2 && cross(result[result.count-2], result.last!, p) <= 0 { result.removeLast() }
                    result.append(p)
                }
                return result
            }
            var lower = half(sorted), upper = half(Array(sorted.reversed()))
            lower.removeLast(); upper.removeLast()
            let hull = lower + upper
            guard hull.count >= 3 else { return nil }
            let area = abs(hull.indices.reduce(Float(0)) { value, i in
                let a = hull[i], b = hull[(i+1)%hull.count]
                return value + a.x*b.y-b.x*a.y
            })/2
            guard area >= 0.0025 else { return nil } // display degeneracy threshold, not clinical
            let groups = Dictionary(grouping: points) { plane($0, route: route) }
            return ReachRegion(route: route, vertices: hull.compactMap { p in
                guard let originals = groups[p] else { return nil }
                // The selected vertex is always an actual supported observation.
                let sorted = originals.sorted {
                    let a = route == .horizontalSweep ? $0.y : (route == .frontalArc ? $0.z : $0.x)
                    let b = route == .horizontalSweep ? $1.y : (route == .frontalArc ? $1.z : $1.x)
                    return a < b
                }
                return Position3D(sorted[sorted.count/2])
            })
        }
    }
}


struct ObservedCell: Hashable {
    var x: Int; var y: Int; var z: Int
    static let size: Float = 0.04
    var minimum: SIMD3<Float> { SIMD3<Float>(Float(x),Float(y),Float(z))*Self.size }
    static func supported(in samples: [ReachSample]) -> [ObservedCell] {
        var cells = Set<ObservedCell>()
        for i in samples.indices where i >= 2 {
            let window = samples[(i-2)...i]
            guard window.allSatisfy({ !$0.environmentConflict && $0.route == samples[i].route && $0.headPosition != nil }),
                  samples[i].time > samples[i-2].time, samples[i].time-samples[i-2].time <= 0.4 else { continue }
            for sample in window {
                guard let p = sample.headPosition?.vector, p.x.isFinite, p.y.isFinite, p.z.isFinite else { continue }
                cells.insert(ObservedCell(x: Int(floor(p.x/Self.size)),y: Int(floor(p.y/Self.size)),z: Int(floor(p.z/Self.size))))
            }
        }
        return cells.sorted { a,b in a.x != b.x ? a.x < b.x : (a.y != b.y ? a.y < b.y : a.z < b.z) }
    }
}


/// Convex display envelope through supported observations. Interiors are inferred,
/// not validated reachable, safe or collision-free space. Never a hold-placement input.
struct ReachEnvelope: Codable {
    var vertices: [Position3D]
    var triangles: [[Int]]
    static func estimate(_ samples: [ReachSample]) -> ReachEnvelope? {
        var bins: [String: SIMD3<Float>] = [:]
        for i in samples.indices where i >= 2 {
            let window = samples[(i-2)...i]
            guard window.allSatisfy({ s in
                guard !s.environmentConflict, s.route == samples[i].route, let p = s.headPosition?.vector else { return false }
                return p.x.isFinite && p.y.isFinite && p.z.isFinite
            }), samples[i].time > samples[i-2].time, samples[i].time-samples[i-2].time <= 0.4 else { continue }
            for sample in window {
                let p = sample.headPosition!.vector
                let q = p/0.015
                let key = "\(Int(floor(q.x))):\(Int(floor(q.y))):\(Int(floor(q.z)))"
                if bins[key] == nil { bins[key] = p }
            }
        }
        let points = bins.values.sorted { a,b in a.x != b.x ? a.x < b.x : (a.y != b.y ? a.y < b.y : a.z < b.z) }
        guard points.count >= 4 else { return nil }
        let a = 0
        guard let b = points.indices.max(by: { simd_distance_squared(points[$0],points[a]) < simd_distance_squared(points[$1],points[a]) }),
              simd_distance(points[a],points[b]) >= 0.02 else { return nil }
        let line = points[b]-points[a]
        guard let c = points.indices.max(by: { simd_length_squared(simd_cross(points[$0]-points[a],line)) < simd_length_squared(simd_cross(points[$1]-points[a],line)) }) else { return nil }
        let normal = simd_cross(points[b]-points[a],points[c]-points[a])
        guard simd_length(normal) > 0.0001 else { return nil }
        let unit = simd_normalize(normal)
        guard let d = points.indices.max(by: { abs(simd_dot(points[$0]-points[a],unit)) < abs(simd_dot(points[$1]-points[a],unit)) }),
              abs(simd_dot(points[d]-points[a],unit)) >= 0.015 else { return nil }
        let inside = (points[a]+points[b]+points[c]+points[d])/4
        func oriented(_ indices: [Int]) -> [Int] {
            let x = points[indices[0]], y = points[indices[1]], z = points[indices[2]]
            return simd_dot(simd_cross(y-x,z-x),inside-x) <= 0 ? indices : [indices[0],indices[2],indices[1]]
        }
        var faces = [[a,b,c],[a,d,b],[a,c,d],[b,d,c]].map(oriented)
        for i in points.indices where ![a,b,c,d].contains(i) {
            let visible = faces.indices.filter { f in
                let face = faces[f], x = points[face[0]]
                let n = simd_cross(points[face[1]]-x,points[face[2]]-x)
                return simd_dot(n,points[i]-x) > 0.00001*simd_length(n)
            }
            if visible.isEmpty { continue }
            var edges: [String: (Int,Int,Int)] = [:]
            for f in visible {
                let face = faces[f]
                for j in 0..<3 {
                    let u = face[j], v = face[(j+1)%3]
                    let key = "\(min(u,v)):\(max(u,v))"
                    let count = edges[key]?.2 ?? 0
                    edges[key] = (u,v,count+1)
                }
            }
            let removed = Set(visible)
            faces = faces.enumerated().filter { !removed.contains($0.offset) }.map(\.element)
            for edge in edges.values where edge.2 == 1 { faces.append(oriented([edge.0,edge.1,i])) }
        }
        let used = Array(Set(faces.flatMap { $0 })).sorted()
        let map = Dictionary(uniqueKeysWithValues: used.enumerated().map { ($0.element,$0.offset) })
        return ReachEnvelope(vertices: used.map { Position3D(points[$0]) },triangles: faces.map { $0.map { map[$0]! } })
    }
}


/// Automatic interaction heuristic, not a clinical movement/maximum-reach test.
struct RoundTripDetector {
    private(set) var start: SIMD3<Float>?
    private var began: Double = 0
    private var initial: [(SIMD3<Float>, Double)] = []
    private var last: (Double, Float)?
    private var distances: [Float] = []
    private var peak: Float = 0
    private var returnTravel: Float = 0
    private(set) var returnObserved = false
    private(set) var dwell: Double = 0
    var returnRadius: Float { min(0.08, max(0.05, peak * 0.2)) }
    var hasExcursion: Bool { peak >= returnRadius + 0.02 }
    // Read-only diagnostics. These values never enter measurement JSON or change thresholds.
    struct Diagnostic: Encodable {
        var start: Position3D?
        var distance: Float?
        var peak: Float
        var returnRadius: Float
        var hasExcursion: Bool
        var returnTravel: Float
        var returnObserved: Bool
        var dwell: Double
        var elapsed: Double?
        var observationInterval: Double?
    }
    private var observationInterval: Double?
    func diagnostic(at time: Double) -> Diagnostic {
        Diagnostic(start:start.map(Position3D.init),distance:last?.1,peak:peak,returnRadius:returnRadius,
            hasExcursion:hasExcursion,returnTravel:returnTravel,returnObserved:returnObserved,dwell:dwell,
            elapsed:start != nil && began.isFinite ? max(0,time-began):nil,observationInterval:observationInterval)
    }
    // Prime a pre-measurement stable start, but begin the minimum-duration clock
    // only with the first actual measurement observation (preparation does not count).
    mutating func prime(start: SIMD3<Float>) { self = Self(); self.start = start; began = .nan }
    mutating func invalidateContinuity() {
        last = nil; distances = []; returnTravel = 0; returnObserved = false; dwell = 0
        if start == nil { initial = [] }
    }
    mutating func observe(_ p: SIMD3<Float>, time: Double) -> Bool {
        guard p.x.isFinite && p.y.isFinite && p.z.isFinite else { invalidateContinuity(); return false }
        guard let start else {
            if let previous = initial.last, time <= previous.1 || time - previous.1 > 0.4 { initial = [] }
            initial.append((p,time))
            guard initial.count >= 3 else { return false }
            let mean = initial.reduce(SIMD3<Float>.zero) { $0 + $1.0 } / Float(initial.count)
            // Average a short stable observation; do not chase a hand that already started moving.
            self.start = initial.allSatisfy { simd_distance($0.0,mean) <= 0.025 } ? mean : initial[0].0
            began = initial[0].1; last = nil; initial = []
            return false
        }
        if began.isNaN { began = time }
        observationInterval = last.map { time-$0.0 }
        if let last, time <= last.0 || time-last.0 > 0.4 { invalidateContinuity() }
        let distance = simd_distance(p,start)
        let step = last.map { min(max(time-$0.0,0),0.4) } ?? 0
        if let last { returnTravel += max(0,last.1-distance) }
        last = (time,distance)
        distances.append(distance); if distances.count > 3 { distances.removeFirst() }
        guard distances.count == 3 else { return false }
        let supported = distances.min()!
        if supported > peak { peak = supported; returnTravel = 0; returnObserved = false }
        guard hasExcursion else { return false }
        if returnTravel >= min(0.025,peak*0.3), distance < peak*0.7 { returnObserved = true }
        if returnObserved && distances.max()! <= returnRadius { dwell += step } else { dwell = 0 }
        return time-began >= 3 && dwell >= 0.6
    }
}

// A provider observation for one hand. Validity is evaluated independently per source timestamp.
struct ReachHandObservation {
    var position: SIMD3<Float>?
    var time: Double?
    var tracking: HandTrackingState
    func isValid(now: Double, maximumAge: Double) -> Bool {
        guard let position, position.allFinite, let time else { return false }
        let legacyPair = tracking.positionSource != "trackedPalmCenter" && tracking.wristTracked == true &&
            tracking.middleFingerKnuckleTracked == true && tracking.positionEstimated != true
        return tracking.providerRunning == true && tracking.handTracked == true && tracking.skeletonAvailable == true &&
            (tracking.isDirectGuidancePoint || legacyPair) &&
            ReachGeometry.isFresh(now: now, timestamp: time, maximumAge: maximumAge)
    }
}

// One recognition pose, never a movement trajectory. Head-relative distances are not arm lengths.
struct ReachRecognizedHand: Codable {
    var hand: AffectedHand
    var position: Position3D
    var sourceTime: Double
    var tracking: HandTrackingState
}
struct ReachForwardReachMeasurement: Codable {
    var id = UUID().uuidString
    var hand: AffectedHand
    var position: Position3D
    var forwardDistance: Float
    var headToHandDistance: Float
    var frame: ReachFrame
    var capturedAt: String
    var monotonicTime: Double
    var maximumSourceAge: Double
    var recognitionHands: [ReachRecognizedHand]
    var recognitionProtocol: String? = nil
    var affectedRecognitionTime: Double? = nil
    var maximumExtensionVerified = false
    var interpretation = "User instructed to extend both arms forward maximally; elbow/shoulder extension is not observed. Distances are relative to initial head, not anatomical arm length."
    func validate() throws {
        try frame.validate()
        guard UUID(uuidString:id) != nil, ISO8601DateFormatter().date(from:capturedAt) != nil,
              position.vector.allFinite, forwardDistance.isFinite, forwardDistance > 0,
              abs(forwardDistance + position.z) < 0.00001,
              headToHandDistance.isFinite, abs(headToHandDistance - simd_length(position.vector)) < 0.00001,
              monotonicTime.isFinite, maximumSourceAge.isFinite, maximumSourceAge > 0, maximumSourceAge <= 1,
              !maximumExtensionVerified, recognitionHands.count == 2, Set(recognitionHands.map(\.hand)).count == 2 else {
            throw ReachDataError.invalid("forward reach measurement")
        }
        let sequential = recognitionProtocol == "sequential-affected-first-v1"
        guard recognitionProtocol == nil || sequential else { throw ReachDataError.invalid("recognition protocol") }
        if sequential {
            guard let firstTime = affectedRecognitionTime, firstTime.isFinite, firstTime < monotonicTime else { throw ReachDataError.invalid("recognition order") }
        } else if affectedRecognitionTime != nil { throw ReachDataError.invalid("legacy recognition time") }
        for value in recognitionHands {
            let observationTime = sequential && value.hand != hand ? affectedRecognitionTime! : monotonicTime
            guard value.position.z < 0,
                  ReachHandObservation(position:value.position.vector,time:value.sourceTime,tracking:value.tracking).isValid(now:observationTime,maximumAge:maximumSourceAge) else {
                throw ReachDataError.invalid("simultaneous hand recognition")
            }
        }
        guard let left = recognitionHands.first(where: { $0.hand == .left }),
              let right = recognitionHands.first(where: { $0.hand == .right }), sequential || left.position.x < right.position.x else {
            throw ReachDataError.invalid("parallel forward recognition pose")
        }
        guard let selected = recognitionHands.first(where: { $0.hand == hand }), simd_distance(selected.position.vector, position.vector) < 0.00001 else {
            throw ReachDataError.invalid("forward reach hand")
        }
    }
}

// Display-only body reference in the frozen initial-head frame, metres.
// Head/device tracking does not provide a measured shoulder. Optional externally
// calibrated shoulder input is accepted, but never required or inferred from #73's model.
struct ReachGuidanceBodyReference {
    var shoulder: SIMD3<Float>
    var source: String
    var radius: Float
    var forwardOffset: Float
    static func make(hand: AffectedHand, shoulder: SIMD3<Float>? = nil,
                     halfShoulderWidth: Float = 0.18, headToShoulderDrop: Float = 0.22,
                     radius: Float = 0.50, forwardOffset: Float = 0.75) -> Self {
        let provided = shoulder.flatMap { $0.allFinite && $0.x * hand.sign > 0 && $0.y < 0 ? $0 : nil }
        return .init(shoulder: provided ?? [hand.sign * halfShoulderWidth, -headToShoulderDrop, 0],
                     source: provided == nil ? "estimated relative to initial head; not measured anatomy" : "externally calibrated shoulder in initial-head frame",
                     radius: radius, forwardOffset: forwardOffset)
    }
    func path(for route: ReachRoute, hand: AffectedHand) -> ReachBallPathConfiguration {
        var path = ReachBallPathConfiguration.defaults(for: route)
        // A forward-shifted teaching arc prevents the cue from passing through the
        // inferred torso. Its size is an adjustable visual prior, not arm length/ROM.
        path.center = [shoulder.x * hand.sign, shoulder.y, shoulder.z - forwardOffset]
        path.radius = radius
        path.speed *= radius / 0.16 // preserve the previous per-movement cycle time
        return path
    }
}

enum ReachCueIndex {
    static let opening = 0
    static func preparation(_ stage: Int) -> Int { 2 * stage + 1 }
    static func movement(_ stage: Int) -> Int { preparation(stage) + 1 }


}

// #75 display-only scaffold. Never a measurement target, reach estimate or detector input.
struct ReachBallPathConfiguration {
    var radius: Float = 0.16
    var speed: Float = 0.07 // metres/second, constant along each circular arc
    var startDelay: Double = 0.5
    var center = SIMD3<Float>(0.10, -0.25, -0.40) // frozen head frame; x mirrored for left
    private(set) var usesHeadFixedPath = false
    static let guidedSpeedScale: Double = 0.8
    private static let legSeconds = RC_ReachLegSeconds()
    private static let dwellSeconds = RC_ReachEndpointDwell()
    static var guidedReturnStart: Double { legSeconds + dwellSeconds }
    static var headFixed: Self {
        var path = Self()
        path.usesHeadFixedPath = true
        path.radius = 0.8
        path.startDelay = 0
        path.center = [0, -0.10, -path.radius]
        return path
    }
    static func defaults(for route: ReachRoute) -> Self {
        var value = Self()
        if route == .frontalArc { value.speed = 0.06 }
        if route == .sagittalArc { value.speed = 0.06; value.center = [0.16,-0.20,-0.40] }
        return value
    }
    var isValid: Bool { radius.isFinite && radius > 0 && speed.isFinite && speed > 0 && startDelay.isFinite && startDelay >= 0 && center.allFinite }
    var duration: Double {
        usesHeadFixedPath ? 2 * Self.legSeconds + Self.dwellSeconds : Double(2 * Float.pi * radius / speed)
    }
    func position(route: ReachRoute, hand: AffectedHand, progress: Double) -> SIMD3<Float> {
        if usesHeadFixedPath {
            guard let stage = ReachRoute.allCases.firstIndex(of: route) else { return center }
            let point = RC_ReachBallPoint(Int32(stage), hand.sign, radius, progress)
            return [point.x, point.y, point.z]
        }
        var origin = center; origin.x *= hand.sign
        return origin + route.roundTripPoint(Float(progress),hand:hand) * radius
    }

    /// Each new cue begins where the previous guide stopped so there is no
    /// jump while the next instruction is being spoken.
    func approachPosition(route: ReachRoute, hand: AffectedHand, progress: Double, from previousPosition: SIMD3<Float>? = nil) -> SIMD3<Float> {
        var origin = previousPosition ?? center
        if previousPosition == nil, let index = ReachRoute.allCases.firstIndex(of: route), index > 0 {
            origin = position(route: ReachRoute.allCases[index - 1], hand: hand, progress: 1)
        }
        let start = position(route: route, hand: hand, progress: 0)
        let point = RC_ReachApproachPoint(RCReachPoint(origin), RCReachPoint(start), progress)
        return [point.x, point.y, point.z]
    }
}
struct ReachBallGuidance {
    enum State: String { case waiting, delaying, outbound, returning, finished, paused }
    private(set) var elapsed = 0.0
    private(set) var state: State = .waiting
    private(set) var progress = 0.0
    private var previousTime: Double?
    private var wasAdvancing = false
    mutating func reset() { self = Self() }
    mutating func update(now: Double, advancing: Bool, configuration: ReachBallPathConfiguration) {
        guard now.isFinite, configuration.isValid else { previousTime = nil; wasAdvancing = false; return }
        if let previousTime, now >= previousTime, now-previousTime <= 0.25, advancing && wasAdvancing {
            elapsed += now-previousTime
        }
        previousTime = now; wasAdvancing = advancing
        setElapsed(elapsed, advancing: advancing, configuration: configuration)
    }
    mutating func setElapsed(_ seconds: Double, advancing: Bool, configuration: ReachBallPathConfiguration) {
        elapsed = seconds
        progress = min(1,max(0,(elapsed-configuration.startDelay)/configuration.duration))
        if progress >= 1 { state = .finished }
        else if !advancing { state = elapsed == 0 ? .waiting : .paused }
        else if elapsed < configuration.startDelay { state = .delaying }
        else { state = progress < 0.5 ? .outbound : .returning }
    }
}

// Affected measurement only. Healthy recognition continues using the strict midpoint.
// Lock one REAL tracked joint per run. A recent two-joint offset can bridge brief
// primary-joint occlusion for DISPLAY ONLY; the positionEstimated flag excludes it
// from actual observations, workspace boundaries, start capture and completion.
struct ReachMeasurementHandResolver {
    enum Reference: String { case wrist, middleFingerKnuckle }
    private(set) var reference: Reference?
    private var offset: SIMD3<Float>?
    private var calibratedAt: Double?
    static let maximumEstimateAge: Double = 0.25
    mutating func reset() { self = Self() }
    mutating func resolve(wrist: SIMD3<Float>?, knuckle: SIMD3<Float>?, time: Double) -> (position: SIMD3<Float>, source: String, estimated: Bool)? {
        guard time.isFinite else { return nil }
        let wrist = wrist.flatMap { $0.allFinite ? $0 : nil }
        let knuckle = knuckle.flatMap { $0.allFinite ? $0 : nil }
        if reference == nil {
            if wrist != nil { reference = .wrist }
            else if knuckle != nil { reference = .middleFingerKnuckle }
        }
        if let wrist, let knuckle {
            let value = wrist - knuckle
            if simd_length(value) >= 0.01 && simd_length(value) <= 0.25 {
                offset = value; calibratedAt = time
            } else { offset = nil; calibratedAt = nil }
        }
        let point = reference == .wrist ? wrist : knuckle
        guard let reference else { return nil }
        if let point { return (point, reference.rawValue, false) }
        guard let offset, let calibratedAt, time >= calibratedAt,
              time-calibratedAt <= Self.maximumEstimateAge else { return nil }
        let alternate = reference == .wrist ? knuckle.map { $0 + offset } : wrist.map { $0 - offset }
        return alternate.map { ($0, reference.rawValue, true) }
    }
}

/// Presentation delay only; requesting guidance still uses the session's original gates.
struct ReachIntroductionCountdown {
    let duration: Double = 5
    private(set) var elapsed: Double = 0
    private var fired = false
    var secondsRemaining: Int { max(0, Int(ceil(duration-elapsed-0.000001))) }
    mutating func advance(seconds: Double, active: Bool, ready: Bool) -> Bool {
        guard !fired, active, seconds.isFinite, seconds >= 0 else { return false }
        elapsed = min(duration, elapsed + seconds)
        guard elapsed + 0.000001 >= duration, ready else { return false }
        fired = true; return true
    }
}
