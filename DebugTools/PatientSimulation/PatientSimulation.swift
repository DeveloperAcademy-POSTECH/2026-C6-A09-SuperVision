//
//  PatientSimulation.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/12/26.
//

#if DEBUG
import Foundation
import Observation
import simd

enum DummyArmSupport: String, CaseIterable, Identifiable {
    case none = "없음", left = "왼팔", right = "오른팔", both = "양팔"
    var id: String { rawValue }
    func supports(_ side: String) -> Bool { self == .both || (self == .left && side == "L") || (self == .right && side == "R") }
}

/// Patient-relative sides; settings alter the avatar, not clinical analysis results.
struct DummyPosture: Equatable {
    var pelvisTiltDegrees = 0.0
    var pelvisRotationDegrees = 0.0
    var weightShift = 0.0
    var trunkLeanDegrees = 0.0
    var armSupport: DummyArmSupport = .none
}

/// Known motion emits world-space joints; shared analysis owns counts and results.
@MainActor @Observable final class PatientSimulationSource: PoseTrackingSource {
    var onSignal: ((AnalysisSignal) -> Void)?
    @ObservationIgnored var onPoseFrame: ((PoseFrame) -> Void)?
    @ObservationIgnored var worldTransform = matrix_identity_float4x4
    private var subjectID = UUID()
    var unavailableReason: String? { nil }
    var speed = 1.0
    var posture = DummyPosture()
    var postureValidationStatus = "자세 적용 대기"
    @ObservationIgnored var windowCorners: [String: [SIMD3<Float>]] = [:]
    var windowOpacity: [String: Double] = [:]
    var windowProtectionStatus = "창 위치 확인 대기"
    private(set) var cycle = 0.0
    private(set) var dwell = 0.0
    private(set) var inRange = false
    private(set) var recognized = false
    private(set) var running = false
    var settingsExpanded = false
    var offsetX = 0.0
    var offsetZ = 0.0
    var yawDegrees = 0.0
    var trackingInterrupted = false
    var previewRepeating = false
    var occlusionAvoidanceCount = 0
    var panelsHiddenForPatient = false
    var measurementPanelOpacity = 1.0
    var placementStatus = "더미를 핀치해서 이동하세요 · 1.2~3.5m"
    var trackingStatus = "공간 열기 대기"
    private var lastElapsed = 0.0
    private var measurementCycle = 0.0
    private var completed = false
    private var active = false
    var progress: Double { cycle - floor(cycle) }
    var poseLabel: String {
        switch progress {
        case ..<0.15: return "앉은 자세"
        case ..<0.3: return "몸통 앞으로 기울이기"
        case ..<0.55: return "일어서기"
        case ..<0.7: return "선 자세 유지"
        default: return "다시 앉기"
        }
    }
    func start(patient: Patient) { resetPose(); subjectID = patient.id; active = true; publishPose() }
    func handle(_ command: AnalysisCommand) {
        switch command {
        case .timerStarted:
            guard !completed else { return }
            cycle = measurementCycle; running = true; previewRepeating = false
        case .timerStopped: running = false; previewRepeating = false
        case .measurementFinished: completed = true; running = false; previewRepeating = false
        case .capturePostureCalibration: break
        }
    }
    func stop() { previewRepeating = false; running = false; active = false; dwell = 0; inRange = false }
    func resetPose() {
        previewRepeating = false; trackingInterrupted = false
        cycle = 0; measurementCycle = 0; completed = false
        dwell = 0; inRange = false; recognized = false; running = false; lastElapsed = 0
    }
    func observeTarget(_ inside: Bool, delta: Double) {
        inRange = inside && !trackingInterrupted
        guard active, !recognized else { return }
        let inside = inRange
        dwell = inside ? min(0.8, dwell + max(0, min(delta, 0.1))) : 0
        if dwell >= 0.8 { recognize() }
    }
    func recognize() {
        guard active, !recognized, !trackingInterrupted else { return }
        recognized = true; dwell = 0.8; onSignal?(.recognized)
    }
    func markRecognized() { recognized=true; dwell=0.8 }
    /// Preview/forced poses never emit synthetic clinical counts.
    func setPose(standing: Bool) {
        previewRepeating = false
        cycle = floor(cycle) + (standing ? 0.6 : 0)
    }
    func preview(delta: Double) {
        guard previewRepeating, !running else { return }
        cycle += max(0, min(delta, 0.1)) * min(2, max(0.25, speed)) / 4
    }
    func advance(elapsed: Double) {
        guard running, !trackingInterrupted else { return }
        // Small pose steps also make delayed simulator ticks deterministic. The common
        // joint analyzer stops this loop at the fifth stand, not an animation-cycle counter.
        while running && lastElapsed < elapsed - 0.000001 {
            let step = min(0.02, elapsed-lastElapsed)
            lastElapsed += step
            measurementCycle += step * min(2,max(0.25,speed))/4
            cycle = measurementCycle
            publishPose()
        }
    }
    func publishPose() {
        guard active else { return }
        onPoseFrame?(DummyPoseKinematics.sample(progress:progress,posture:posture)
            .frame(timestamp:lastElapsed,subjectID:subjectID,world:worldTransform,lost:trackingInterrupted))
    }
}
#endif

#if DEBUG
/// Projected, camera-relative rectangles (x/depth and y/depth), independent of pixel resolution.
/// Uses the rendered pose's individual body parts, without chair or empty-space padding.
struct PatientClearZone {
    /// Exponential easing is frame-rate independent and remains partially visible.
    static func fade(_ current: Float, overlapping: Bool, delta: Double) -> Float {
        let target: Float = overlapping ? 0.16 : 1
        return current + (target - current) * Float(1 - exp(-max(0, delta) / 0.24))
    }
    struct Rect {
        var minX: Float; var maxX: Float; var minY: Float; var maxY: Float
        var area: Float { max(0, maxX - minX) * max(0, maxY - minY) }
        func intersection(_ other: Rect) -> Rect {
            Rect(minX: max(minX, other.minX), maxX: min(maxX, other.maxX),
                 minY: max(minY, other.minY), maxY: min(maxY, other.maxY))
        }
    }
    struct Projection {
        var rect: Rect
        var nearDepth: Float
        var farDepth: Float
    }
    struct Region {
        var projection: Projection
        var isCore: Bool
    }
    static func project(_ cameraPoints: [SIMD3<Float>]) -> Projection? {
        guard !cameraPoints.isEmpty,
              cameraPoints.allSatisfy({ $0.x.isFinite && $0.y.isFinite && $0.z.isFinite && $0.z < -0.05 }) else { return nil }
        let x = cameraPoints.map { $0.x / -$0.z }; let y = cameraPoints.map { $0.y / -$0.z }
        let depths = cameraPoints.map { -$0.z }
        return Projection(rect: Rect(minX: x.min()!, maxX: x.max()!, minY: y.min()!, maxY: y.max()!),
                          nearDepth: depths.min()!, farDepth: depths.max()!)
    }
    static func mustHide(patient: [Region], panel: Projection?, alreadyFaded: Bool = false) -> Bool {
        // Uncertain geometry must not make an otherwise readable window disappear.
        guard let panel else { return false }
        var coveredArea: Float = 0
        let bodyArea = patient.reduce(Float(0)) { $0 + $1.projection.rect.area }
        guard bodyArea > 0 else { return false }
        for part in patient {
            // A window entirely behind this part cannot obscure it.
            guard panel.nearDepth < part.projection.farDepth - 0.03 else { continue }
            let intersection = part.projection.rect.intersection(panel.rect)
            // Ignore edge contact and thin slivers (about half a degree in each axis).
            guard intersection.maxX - intersection.minX >= 0.01,
                  intersection.maxY - intersection.minY >= 0.01 else { continue }
            coveredArea += intersection.area
            let fraction = intersection.area / max(0.000001, part.projection.rect.area)
            if part.isCore && fraction >= (alreadyFaded ? 0.20 : 0.30) { return true }
        }
        // Smaller release threshold prevents flickering at a moving body's edge.
        return coveredArea / bodyArea >= (alreadyFaded ? 0.06 : 0.10)
    }
}

/// Ground-plane constraint shared by the pinch gesture and regression checks.
enum DummyPlacement {
    static func constrained(_ position: SIMD3<Float>, around head: SIMD3<Float>) -> SIMD3<Float> {
        let dx = position.x - head.x, dz = position.z - head.z
        let distance = sqrt(dx * dx + dz * dz)
        let radius = min(3.5, max(1.2, distance))
        if distance < 0.001 { return [head.x, 0, head.z - 1.2] }
        return [head.x + dx / distance * radius, 0, head.z + dz / distance * radius]
    }
}
#endif
