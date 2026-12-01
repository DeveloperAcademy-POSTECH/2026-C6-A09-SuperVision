//
//  ReachAmplificationBridge.swift
//  SuperVision
//
//  Created by Minjae Kwon on 11/14/26.
//

import Foundation
import simd

// Unity → Swift C ABI for boundary-based reach amplification.
// All positions are in the measurement frame: meters, origin = initial head,
// +x right, +y up, -z forward. The caller converts Unity world positions with its
// own head frame at game start: local = (d·right, d.y, −d·forwardHorizontal), d = p − head.
// The measured boundary assumes the user sits where they sat during measurement.
// One amplifier instance: the paretic hand only. Show the other hand 1:1.

/// Reads boundary models from workspace.json files written by ReachWorkspaceStore.
public enum ReachBoundaryStore {
    private struct Envelope: Decodable {
        struct Arm: Decodable { var hand: String; var boundaryModel: ReachBoundaryModel? }
        var measurementProtocol: String?
        var affectedSide: String?
        var isSynthetic: Bool
        var workflowStatus: String
        var generatedAt: String
        var arms: [Arm]
    }
    private struct Pointer: Decodable { var revision: String }

    public static func defaultRoot() -> URL {
        FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
            .appendingPathComponent("ReachMeasurements/v1", isDirectory: true)
    }

    /// The model of `hand` ("left"/"right"), or of the affected side when `hand` is nil.
    public static func model(workspaceJSON data: Data, hand: String? = nil) throws -> ReachBoundaryModel? {
        let envelope = try JSONDecoder().decode(Envelope.self, from: data)
        // Bilateral amplification uses the arm explicitly selected by the app
        // from the directional comparison.
        guard envelope.measurementProtocol != "unaffected-forward-kinematics-v1",
              envelope.measurementProtocol != "bilateral-continuous-v1" else { return nil }
        guard let affected = envelope.affectedSide else { return nil }
        let side = hand ?? affected
        guard let model = envelope.arms.first(where: { $0.hand == side })?.boundaryModel else { return nil }
        try model.validate()
        guard model.hand == side else { throw ReachBoundaryError.invalid("arm hand") }
        return model.isUsable ? model : nil
    }

    /// Newest completed, non-synthetic measurement with a usable model for `hand`.
    /// Folders without a readable current revision are skipped (no recovery here).
    public static func latestModel(root: URL = defaultRoot(), hand: String? = nil) -> ReachBoundaryModel? {
        guard let folders = try? FileManager.default.contentsOfDirectory(at: root, includingPropertiesForKeys: nil) else { return nil }
        var best: (generatedAt: String, model: ReachBoundaryModel)?
        for folder in folders where UUID(uuidString: folder.lastPathComponent) != nil {
            guard let pointerData = try? Data(contentsOf: folder.appendingPathComponent("current.json")),
                  let pointer = try? JSONDecoder().decode(Pointer.self, from: pointerData),
                  UUID(uuidString: pointer.revision) != nil,
                  let data = try? Data(contentsOf: folder.appendingPathComponent(pointer.revision).appendingPathComponent("workspace.json")),
                  let envelope = try? JSONDecoder().decode(Envelope.self, from: data),
                  envelope.workflowStatus == "completed", !envelope.isSynthetic,
                  let model = try? model(workspaceJSON: data, hand: hand) else { continue }
            if best == nil || envelope.generatedAt > best!.generatedAt { best = (envelope.generatedAt, model) }
        }
        return best?.model
    }
}

// The result window selects its own committed arm before opening the game. Retain the
// value across in-game restarts; a missing boundary means ordinary 1:1 hand tracking.
public enum MeasuredClimbInput {
    private static let lock = NSLock()
    nonisolated(unsafe) private static var selected: (hand: Int32, model: ReachBoundaryModel?, workspace: Data?)?

    public static func select(hand: String, frameID: String, boundary: ReachBoundaryModel?, workspace: Data? = nil) throws {
        guard hand == "left" || hand == "right", !frameID.isEmpty else { throw ReachBoundaryError.invalid("measured arm") }
        if let boundary {
            try boundary.validate()
            guard boundary.hand == hand, boundary.frameID == frameID else { throw ReachBoundaryError.invalid("measured frame") }
        }
        lock.withLock { selected = (hand == "left" ? 0 : 1, boundary?.isUsable == true ? boundary : nil, workspace) }
    }

    static var workspace: Data? { lock.withLock { selected?.workspace } }

    static func install(hand: Int32) -> Int32 {
        let input = lock.withLock { selected }
        guard let input, input.hand == hand else { return -1 }
        return ReachAmplificationRuntime.install(input.model)
    }
}

@_cdecl("RC_ReadSelectedMeasurement")
public func readSelectedMeasurement(_ buffer: UnsafeMutablePointer<UInt8>?, _ capacity: Int32) -> Int32 {
    guard let data = MeasuredClimbInput.workspace, let size = Int32(exactly: data.count) else { return 0 }
    if let buffer, capacity >= size { data.copyBytes(to: buffer, count: data.count) }
    return size
}

@_cdecl("RC_ReachAmpLoadSelected")
public func rcReachAmpLoadSelected(_ hand: Int32) -> Int32 { MeasuredClimbInput.install(hand: hand) }

enum ReachAmplificationRuntime {
    static let lock = NSLock()
    nonisolated(unsafe) static var amplifier = ReachBoundaryAmplifier()
    nonisolated(unsafe) static var storageRoot = ReachBoundaryStore.defaultRoot()

    static func handName(_ code: Int32) -> String? {
        switch code { case 0: "left"; case 1: "right"; default: nil }
    }
    static func install(_ model: ReachBoundaryModel?) -> Int32 {
        lock.lock(); defer { lock.unlock() }
        amplifier.setModel(model)
        return amplifier.model == nil ? 0 : 1
    }
}

/// Loads the newest completed measurement. hand: -1 = affected side, 0 = left, 1 = right.
/// Returns 1 when a usable boundary model is installed, 0 when none (amplification off).
@_cdecl("RC_ReachAmpLoadLatest")
public func rcReachAmpLoadLatest(_ hand: Int32) -> Int32 {
    let root = ReachAmplificationRuntime.lock.withLock { ReachAmplificationRuntime.storageRoot }
    return ReachAmplificationRuntime.install(ReachBoundaryStore.latestModel(root: root, hand: ReachAmplificationRuntime.handName(hand)))
}

/// Arm of the installed model (the hand to amplify): 0 left, 1 right, -1 none.
@_cdecl("RC_ReachAmpModelHand")
public func rcReachAmpModelHand() -> Int32 {
    switch ReachAmplificationRuntime.lock.withLock({ ReachAmplificationRuntime.amplifier.model?.hand }) {
    case "left": 0
    case "right": 1
    default: -1
    }
}

/// Loads a model from workspace.json text (e.g. a synthetic development fixture).
/// Returns 1 installed, 0 no usable model, -1 invalid JSON/model.
@_cdecl("RC_ReachAmpLoadWorkspaceJSON")
public func rcReachAmpLoadWorkspaceJSON(_ json: UnsafePointer<CChar>?, _ hand: Int32) -> Int32 {
    guard let json else { return -1 }
    let data = Data(bytes: json, count: strlen(json))
    guard let model = try? ReachBoundaryStore.model(workspaceJSON: data, hand: ReachAmplificationRuntime.handName(hand)) else {
        _ = ReachAmplificationRuntime.install(nil)
        return (try? JSONSerialization.jsonObject(with: data)) == nil ? -1 : 0
    }
    return ReachAmplificationRuntime.install(model)
}

/// maxGain: the constant G during a reach (paper 1.4, DYNO 1.3). onsetFraction: G stays 1 until the hand has
/// moved this fraction of R toward the target (0 = paper).
/// marginBase/marginExtra (m): boundary-hold tolerance, base + extra × (1 − confidence).
@_cdecl("RC_ReachAmpConfigure")
public func rcReachAmpConfigure(_ maxGain: Float, _ onsetFraction: Float, _ marginBase: Float, _ marginExtra: Float) {
    guard maxGain.isFinite, maxGain >= 1, onsetFraction.isFinite, onsetFraction >= 0, onsetFraction < 1,
          marginBase.isFinite, marginBase >= 0, marginExtra.isFinite, marginExtra >= 0 else { return }
    ReachAmplificationRuntime.lock.withLock {
        ReachAmplificationRuntime.amplifier.configuration.maxGain = maxGain
        ReachAmplificationRuntime.amplifier.configuration.onsetFraction = onsetFraction
        ReachAmplificationRuntime.amplifier.configuration.marginBase = marginBase
        ReachAmplificationRuntime.amplifier.configuration.marginExtra = marginExtra
    }
}

/// centers: count × (x, y, z), radii: count values. Ignored during a reach (returns 0).
@_cdecl("RC_ReachAmpSetHolds")
public func rcReachAmpSetHolds(_ centers: UnsafePointer<Float>?, _ radii: UnsafePointer<Float>?, _ count: Int32) -> Int32 {
    var holds: [ReachBoundaryAmplifier.Hold] = []
    if count > 0, let centers, let radii {
        for i in 0..<Int(count) {
            holds.append(.init(center: [centers[i * 3], centers[i * 3 + 1], centers[i * 3 + 2]], radius: radii[i]))
        }
    }
    return ReachAmplificationRuntime.lock.withLock { ReachAmplificationRuntime.amplifier.setHolds(holds) ? 1 : 0 }
}

/// Paretic palm at `time` (monotonic seconds). tracked = 0 when the hand is not tracked.
/// output[0...2] = offset to add to the real palm: virtual − filtered palm, in the measurement
/// frame. It is a vector, not a position. Taken against the filtered palm, so the filter's lag
/// never reaches the glove: with G = 1 the offset is zero. output[3] = current gain.
/// Returns phase: 0 idle, 1 resting, 2 reaching; -1 invalid arguments.
@_cdecl("RC_ReachAmpUpdate")
public func rcReachAmpUpdate(_ x: Float, _ y: Float, _ z: Float, _ time: Double, _ tracked: Int32,
                             _ output: UnsafeMutablePointer<Float>?) -> Int32 {
    guard let output else { return -1 }
    ReachAmplificationRuntime.lock.lock(); defer { ReachAmplificationRuntime.lock.unlock() }
    guard tracked != 0 else {
        ReachAmplificationRuntime.amplifier.handNotTracked(time: time)
        output[0] = 0; output[1] = 0; output[2] = 0; output[3] = 1
        return ReachAmplificationRuntime.amplifier.phase.rawValue
    }
    let result = ReachAmplificationRuntime.amplifier.update(hand: [x, y, z], time: time)
    output[0] = result.offset.x; output[1] = result.offset.y; output[2] = result.offset.z
    output[3] = result.gain
    return result.phase.rawValue
}

/// The virtual palm touched/gripped a hold: end the reach, fade the offset as the hand moves.
@_cdecl("RC_ReachAmpEndReach")
public func rcReachAmpEndReach() {
    ReachAmplificationRuntime.lock.withLock { ReachAmplificationRuntime.amplifier.endReach() }
}

/// holding = 1: the virtual paretic hand grabbed a hold → freeze the offset while held.
/// holding = 0: released → the frozen offset fades as the hand moves.
@_cdecl("RC_ReachAmpSetHolding")
public func rcReachAmpSetHolding(_ holding: Int32) {
    ReachAmplificationRuntime.lock.withLock {
        if holding != 0 { ReachAmplificationRuntime.amplifier.beginHold() } else { ReachAmplificationRuntime.amplifier.endHold() }
    }
}

/// Two-hand holds. `y` is the unaffected palm's height (measurement frame, m).
/// enabled = 1: the paretic glove is never amplified above it (or above the real paretic palm when
/// that is higher). enabled = 2: also lifted to it when lower, so both gloves reach the hold level.
/// enabled = 0: no limit. Changing it never moves the glove by itself.
@_cdecl("RC_ReachAmpSetVerticalLimit")
public func rcReachAmpSetVerticalLimit(_ y: Float, _ enabled: Int32) {
    ReachAmplificationRuntime.lock.withLock {
        ReachAmplificationRuntime.amplifier.setTwoHandHeight(enabled != 0 && y.isFinite ? y : nil, matches: enabled == 2)
    }
}

/// Drop any offset immediately (title return, pause, recalibration).
@_cdecl("RC_ReachAmpReset")
public func rcReachAmpReset() {
    ReachAmplificationRuntime.lock.withLock { ReachAmplificationRuntime.amplifier.reset() }
}

/// 1 when the on-screen debug displays (status text above the glove, real-palm dot, HOLD TEST
/// overlay, hold text markers) should be shown: the Xcode Debug configuration only. The
/// postprocessor adds the DEBUG compilation condition to the Debug configuration of the app and
/// UnityFramework targets, so any Release configuration returns 0. Amplification never depends on it.
@_cdecl("RC_ReachAmpShowsDebug")
public func rcReachAmpShowsDebug() -> Int32 {
    #if DEBUG
    return 1
    #else
    return 0
    #endif
}

/// Boundary distance from (sx, sy, sz) along (dx, dy, dz), for hold placement and debug drawing.
/// output[0] = distance (m), output[1] = confidence. Returns 1 known, 0 unknown/no model, -1 invalid.
@_cdecl("RC_ReachAmpBoundaryRayDistance")
public func rcReachAmpBoundaryRayDistance(_ sx: Float, _ sy: Float, _ sz: Float, _ dx: Float, _ dy: Float, _ dz: Float,
                                          _ output: UnsafeMutablePointer<Float>?) -> Int32 {
    guard let output else { return -1 }
    let model = ReachAmplificationRuntime.lock.withLock { ReachAmplificationRuntime.amplifier.model }
    guard let hit = model?.rayDistance(from: [sx, sy, sz], direction: [dx, dy, dz]) else { return 0 }
    output[0] = hit.distance; output[1] = hit.confidence
    return 1
}

/// Snapshot at course creation. The title and this override share the export's development
/// condition; a stored development preference has no effect in a production configuration.
@_cdecl("RC_ReachAmpDevelopmentDisabled")
public func rcReachAmpDevelopmentDisabled() -> Int32 {
    #if DYNO_DEVELOPMENT_LAUNCHER
    return UserDefaults.standard.bool(forKey: "DYNO.Development.disableAmplification") ? 1 : 0
    #else
    return 0
    #endif
}
