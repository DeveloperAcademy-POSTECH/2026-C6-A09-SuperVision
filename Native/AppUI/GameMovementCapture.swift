import Foundation
import Combine
import QuartzCore
import simd
import UnityFramework

/// Reuses existing real-hand sensor packets; recording never drives the game or amplification.
@MainActor final class GameMovementCapture: ObservableObject {
    static let shared = GameMovementCapture()
    private var task: Task<Void, Never>?
    private var selected: ReachWorkspaceResult?
    private var session: GameMovementSession?
    private var phase = -1
    private var titleSince: Double?
    @Published private(set) var result: GameMovementRecord?
    @Published private(set) var points: [GameResultPoint] = []
    @Published private(set) var recordingHand: String?

    func begin(result: ReachWorkspaceResult?) {
        stop()
        selected = result; session = nil; phase = -1; titleSince = nil
        points = []; self.result = nil; recordingHand = nil
        UserDefaults.standard.removeObject(forKey: "DYNO.Development.movementHand")
        task = Task { [weak self] in
            while !Task.isCancelled {
                self?.tick()
                do { try await Task.sleep(for: .milliseconds(50)) }
                catch { return }
            }
        }
    }

    func stop() { task?.cancel(); task = nil }

    private func tick() {
        let d = UserDefaults.standard
        let next = d.integer(forKey: "DYNO.Development.phase")
        if next == 0 && phase > 0 { titleSince = CACurrentMediaTime() }
        if next != 0 { titleSince = nil }
        if let titleSince, CACurrentMediaTime()-titleSince >= 1 { stop(); return }
        if next != phase {
            if [1, 10].contains(next) {
                session = nil; points = []; result = nil; recordingHand = nil
            }
            session?.enter(phase: next)
            phase = next
        }
        // A retry briefly passes through Title. Keep the recorder alive until explicit
        // title cleanup, so replay does not lose capture or reuse the previous record.
        if next == 8 {
            session?.finalize(completed: d.integer(forKey: "DYNO.Development.completed"),
                total: d.integer(forKey: "DYNO.Development.total"),
                remaining: d.double(forKey: "DYNO.Development.remaining"),
                reason: d.integer(forKey: "DYNO.Development.reason"),
                simulated: d.bool(forKey: "DYNO.Development.simulatedEnd"),
                duration: d.object(forKey: "DYNO.Development.duration") == nil ? 180 : d.double(forKey: "DYNO.Development.duration"))
            if let finished = session?.result, result?.id != finished.id {
                result = finished
                points = finished.samples.map { GameResultPoint(x: Double($0.position[0]), y: Double($0.position[1]), z: Double($0.position[2])) }
            }
            return
        }
        guard next == 3 else { return }
        if session == nil {
            let hand: AffectedHand
            if let selected {
                guard let measuredHand = selected.gameArm?.hand ?? selected.measuredHand else { return }
                hand = measuredHand
            } else {
                guard let index = d.object(forKey: "DYNO.Development.movementHand") as? Int,
                      index == 0 || index == 1 else { return }
                hand = index == 0 ? .left : .right
            }
            recordingHand = hand.rawValue
            session = GameMovementSession(hand: hand.rawValue, measurementAttemptID: selected?.attemptID,
                measurementFrameID: selected?.frame?.id)
            session?.enter(phase: next)
        }
        guard let name = recordingHand, let hand = AffectedHand(rawValue: name) else { return }
        let now = CACurrentMediaTime(), (data, received) = ReachUnityTransport.readSensors()
        guard let sensor = try? JSONDecoder().decode(UnitySensorFrame.self, from: data),
              sensor.immersiveReady, sensor.headValid, unityMatrix(sensor.head) != nil,
              let observation = HandTrackingService.observations(frame: sensor, received: received, now: now)[hand],
              observation.isValid(now: now, maximumAge: 0.15), let palm = observation.position,
              let sourceTime = observation.time else { session?.interrupt(); return }
        session?.observe(worldPosition: palm, head: sensor.head, sourceTime: sourceTime, now: now,
            method: observation.tracking.positionSource ?? "trackedPalmCenter")
    }
}
