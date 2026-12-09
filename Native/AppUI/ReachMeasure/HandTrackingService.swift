import Foundation
import Observation
import QuartzCore
import simd
import UnityFramework

// Platform adapter only: ReachSession remains the original measurement state machine.
struct UnityVector: Codable {
    var x: Float; var y: Float; var z: Float
    init(_ value: SIMD3<Float>) { x = value.x; y = value.y; z = value.z }
    var value: SIMD3<Float> { [x,y,z] }
}
struct UnityHandFrame: Decodable {
    var sourceAge: Float; var tracked: Bool; var skeletonKnown: Bool; var skeletonAvailable: Bool; var wristValid: Bool; var knuckleValid: Bool
    var wrist: UnityVector; var knuckle: UnityVector
    var trackedPalmCenter: UnityVector?
    var wristReferencedPalmValid: Bool?
    var wristReferencedPalmCenter: UnityVector?
    var defaultComparisonPalmValid: Bool?
    var defaultComparisonPalm: UnityVector?
    var trackedKnuckleCount: Int?
    var sourceTime: Double?
}
struct UnityPlaneFrame: Decodable {
    var id: String; var kind: String; var matrix: [Float]; var width: Float; var depth: Float
}
struct UnitySensorFrame: Decodable {
    var narrationAttempt: String?; var completedCue: Int?
    var immersiveReady: Bool; var providerRunning: Bool; var headValid: Bool; var head: [Float]
    var left: UnityHandFrame; var right: UnityHandFrame
    var planesRunning: Bool; var planes: [UnityPlaneFrame]
    var handPermission: Int; var worldPermission: Int; var error: String
}
func unityMatrix(_ m: [Float]) -> simd_float4x4? {
    guard m.count == 16, m.allSatisfy(\.isFinite) else { return nil }
    return simd_float4x4(columns: ([m[0],m[1],m[2],m[3]], [m[4],m[5],m[6],m[7]],
                                 [m[8],m[9],m[10],m[11]], [m[12],m[13],m[14],m[15]]))
}
@MainActor @Observable final class HandTrackingService {
    struct PalmObservation { var palm: SIMD3<Float>; var time: Double; var correction: ReachPalmCorrection? = nil }
    private(set) var hands: [AffectedHand: ReachHandObservation] = [:]
    private(set) var latest: PalmObservation?
    private(set) var trackingState = HandTrackingState()
    private(set) var deviceTransform: simd_float4x4?
    private(set) var errorMessage: String?
    private(set) var statusMessage = DynoLanguage.localized("Unity의 손·주변 공간 추적을 준비하고 있어요")
    private(set) var environmentSnapshot = EnvironmentSnapshot(isRunning: false, surfaces: [])
    private var hand: AffectedHand = .right
    private var running = false
    private let diagnosticsEnabled = ProcessInfo.processInfo.arguments.contains("--reach-device-diagnostics")
    private var diagnosticNextLog = 0.0
    private var diagnosticLastPacket: Double?
    private var diagnosticLastValidHand: Double?
    private var diagnosticLastValidReceipt: Double?
    // Logging only. "valid hand" means a fresh selected-hand source and valid head/points.
    private func diagnose(time: Double, received: Double, bytes: Int, stage: String) {
        guard diagnosticsEnabled, time >= diagnosticNextLog else { return }
        diagnosticNextLog = time + 1
        func age(_ value: Double?) -> String { value.map { String(format: "%.3f", time-$0) } ?? "never" }
        print("[ReachDevice][Tracking] stage=\(stage) running=\(running) hand=\(hand.rawValue) bytes=\(bytes) packetAge=\(time-received) lastDecodedAt=\(diagnosticLastPacket.map { String($0) } ?? "never") lastDecodedAge=\(age(diagnosticLastPacket)) lastValidHandReceivedAt=\(diagnosticLastValidReceipt.map { String($0) } ?? "never") lastValidSourceAge=\(age(diagnosticLastValidHand)) head=\(deviceTransform != nil) status=\(statusMessage)")
    }

    func start(hand: AffectedHand) async throws {
        self.hand = hand; running = true; hands = [:]; latest = nil; errorMessage = nil
        diagnosticLastPacket = nil; diagnosticLastValidHand = nil; diagnosticLastValidReceipt = nil; diagnosticNextLog = 0
        ReachUnityTransport.configure(right: hand == .right, running: true)
        refreshDevice(at: CACurrentMediaTime())
    }
    func refreshDevice(at time: Double, allowWristReference: Bool = false) {
        guard running else { return }
        let (data, received) = ReachUnityTransport.readSensors()
        guard time >= received, time-received < 0.25,
              let frame = try? JSONDecoder().decode(UnitySensorFrame.self, from: data) else {
            hands = [:]; latest = nil; deviceTransform = nil; trackingState = HandTrackingState()
            environmentSnapshot = EnvironmentSnapshot(isRunning: false, surfaces: [])
            statusMessage = DynoLanguage.localized("Unity 추적 좌표의 갱신을 기다리고 있어요")
            let reason = data.isEmpty ? "transport-empty" : (time < received ? "receipt-after-tick" : (time-received >= 0.25 ? "transport-stale" : "decode-failed"))
            diagnose(time:time, received:received, bytes:data.count, stage:reason)
            return
        }
        hands = Self.observations(frame: frame, received: received, now: time)
        if diagnosticsEnabled { diagnosticLastPacket = received }
        if frame.handPermission == 2 { errorMessage = DynoLanguage.localized("손 추적 권한이 거부됐어요. 기기 설정에서 손 추적 접근을 허용해주세요.") }
        if frame.worldPermission == 2 { errorMessage = DynoLanguage.localized("주변 공간 접근이 거부됐어요. 기기 설정에서 주변 공간 접근을 허용해주세요.") }
        if !frame.error.isEmpty { errorMessage = frame.error }
        deviceTransform = frame.headValid ? unityMatrix(frame.head) : nil
        let selected = hand == .right ? frame.right : frame.left
        let observation = hands[hand]
        trackingState = observation?.tracking ?? HandTrackingState()
        if let observation, observation.isValid(now: time, maximumAge: 0.15),
           let position = observation.position, let timestamp = observation.time {
            var correction: ReachPalmCorrection?
            if trackingState.directGuidanceLandmark == .wrist {
                let measured = selected.wristReferencedPalmValid == true
                if measured || selected.defaultComparisonPalmValid == true,
                   let palm = (measured ? selected.wristReferencedPalmCenter : selected.defaultComparisonPalm)?.value {
                    let candidate = ReachPalmCorrection(offset: Position3D(palm - position), source: measured ? .measured : .defaultLength)
                    if candidate.isValid { correction = candidate }
                }
            }
            latest = PalmObservation(palm: position, time: timestamp, correction: correction)
            statusMessage = DynoLanguage.formatted("%1$@ 손 위치를 인식하고 있어요", DynoLanguage.isEnglish ? hand.title.lowercased() : hand.title)
        } else if allowWristReference, frame.immersiveReady, deviceTransform != nil, let timestamp = selected.sourceTime,
                  trackingState.providerRunning == true, trackingState.handTracked == true,
                  trackingState.skeletonAvailable == true, trackingState.wristTracked == true,
                  let count = selected.trackedKnuckleCount, (0...1).contains(count),
                  selected.sourceAge.isFinite, selected.sourceAge >= 0, selected.sourceAge < 0.15,
                  ReachGeometry.isFresh(now: time, timestamp: timestamp, maximumAge: 0.15),
                  selected.wristReferencedPalmValid == true, let palm = selected.wristReferencedPalmCenter?.value,
                  palm.allFinite, selected.wrist.value.allFinite,
                  (0.009...0.14).contains(simd_distance(palm, selected.wrist.value)) {
            // Keep bilateral observations strict. Only the selected measurement stream
            // carries this lower-confidence point, and the session decides where it is usable.
            trackingState.positionSource = "wristReferencedPalm"
            trackingState.positionEstimated = true
            latest = PalmObservation(palm: palm, time: timestamp)
            statusMessage = DynoLanguage.formatted("%1$@ 손목을 기준으로 손바닥을 추적하고 있어요", DynoLanguage.isEnglish ? hand.title.lowercased() : hand.title)
        } else {
            latest = nil
            if !frame.providerRunning { statusMessage = DynoLanguage.localized("Unity XR Hands 공급자 시작을 기다리고 있어요") }
            else if !selected.tracked {
                let other = hand == .right ? frame.left : frame.right
                statusMessage = other.tracked ? DynoLanguage.formatted("반대 손이 감지됐어요 · 선택한 %1$@을 확인해주세요", DynoLanguage.isEnglish ? hand.title.lowercased() : hand.title) : DynoLanguage.formatted("선택한 %1$@을 확인하고 있어요", DynoLanguage.isEnglish ? hand.title.lowercased() : hand.title)
            }
            else if !selected.skeletonKnown || !selected.skeletonAvailable { statusMessage = DynoLanguage.localized("손은 보이지만 관절 위치를 확인하고 있어요") }
            else if !selected.sourceAge.isFinite || selected.sourceAge < 0 || selected.sourceAge >= 0.15 { statusMessage = DynoLanguage.localized("손의 원본 관측 갱신을 기다리고 있어요") }
            else { statusMessage = DynoLanguage.localized("손등이나 손목이 보이도록 손을 돌려 주세요") }
        }
        if diagnosticsEnabled {
            let freshHand = latest.map { ReachGeometry.isFresh(now:time, timestamp:$0.time, maximumAge:0.25) } ?? false
            if frame.providerRunning, deviceTransform != nil, freshHand { diagnosticLastValidHand = latest?.time; diagnosticLastValidReceipt = received }
            let stage = !frame.providerRunning ? "native-provider-not-running" :
                (deviceTransform == nil ? "head-invalid" :
                (!selected.tracked ? "selected-hand-not-tracked" :
                (!selected.skeletonKnown || !selected.skeletonAvailable ? "skeleton-unavailable" :
                (!freshHand ? "source-stale-or-invalid" : "accepted"))))
            diagnose(time:time, received:received, bytes:data.count, stage:stage)
        }
        environmentSnapshot = EnvironmentSnapshot(isRunning: frame.planesRunning, surfaces: frame.planes.compactMap { p in
            guard let matrix = unityMatrix(p.matrix), p.width.isFinite, p.depth.isFinite, p.width > 0.02, p.depth > 0.02 else { return nil }
            return DetectedSurface(id: surfaceID(p.id), kind: p.kind,
                                   worldFromSurface: matrix, width: p.width, depth: p.depth)
        })
    }
    // Unity already publishes both hands in the same packet. Never configure a second provider.
    static func observations(frame: UnitySensorFrame, received: Double, now: Double) -> [AffectedHand: ReachHandObservation] {
        guard frame.immersiveReady, ReachGeometry.isFresh(now: now, timestamp: received, maximumAge: 0.25) else { return [:] }
        let headValid = frame.headValid && unityMatrix(frame.head) != nil
        return Dictionary(uniqueKeysWithValues: AffectedHand.allCases.map { hand in
            let source = hand == .left ? frame.left : frame.right
            let wristOnly = source.trackedKnuckleCount == 0 && source.wristValid
            let state = HandTrackingState(providerRunning: frame.providerRunning && frame.handPermission != 2 && frame.worldPermission != 2 && frame.error.isEmpty,
                handTracked: source.skeletonKnown ? source.tracked : nil,
                skeletonAvailable: source.skeletonKnown ? source.skeletonAvailable : nil,
                wristTracked: source.skeletonKnown && source.skeletonAvailable ? source.wristValid : nil,
                middleFingerKnuckleTracked: source.skeletonKnown && source.skeletonAvailable ? source.knuckleValid : nil,
                positionSource: wristOnly ? "wrist" : "trackedPalmCenter", positionEstimated: false, trackedKnuckleCount: source.trackedKnuckleCount ?? 0)
            let center = wristOnly ? source.wrist.value : source.trackedPalmCenter?.value
            let current = source.sourceAge.isFinite && source.sourceAge >= 0 && source.sourceAge < 0.15 &&
                source.sourceTime.map { ReachGeometry.isFresh(now: now, timestamp: $0, maximumAge: 0.15) } == true
            let usable = headValid && current && state.hasKnownMeasurementPosition && center?.allFinite == true
            return (hand, ReachHandObservation(position: usable ? center : nil, time: source.sourceTime, tracking: state))
        })
    }
    func stop() {
        running = false; ReachUnityTransport.configure(right: hand == .right,running: false)
        hands = [:]; latest = nil; deviceTransform = nil; trackingState = HandTrackingState()
        environmentSnapshot = EnvironmentSnapshot(isRunning: false,surfaces: [])
    }
}

// AR Foundation TrackableId is 32 hex digits with a separator, not an ARKit UUID string.
private func surfaceID(_ source: String) -> UUID {
    let hex = source.filter { $0.isHexDigit }
    guard hex.count == 32 else { return UUID() }
    let a = Array(hex)
    let value = [String(a[0..<8]),String(a[8..<12]),String(a[12..<16]),String(a[16..<20]),String(a[20..<32])].joined(separator: "-")
    return UUID(uuidString: value) ?? UUID()
}
