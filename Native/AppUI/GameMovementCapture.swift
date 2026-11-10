import Foundation
import QuartzCore
import simd
import UnityFramework

/// Reuses the existing bilateral sensor packets. Never starts a second tracking provider.
@MainActor final class GameMovementCapture {
    static let shared = GameMovementCapture()
    private var task: Task<Void, Never>?
    private var accumulator: GameMovementAccumulator?
    private var selected: ReachWorkspaceResult?
    private var gameFrame: GameMovementCoordinates?
    private var phase = -1
    private var finalizedID: String?
    private(set) var result: GameMovementRecord?
    private(set) var points: [GameResultPoint] = []

    func begin(result: ReachWorkspaceResult?) {
        task?.cancel(); selected = result; accumulator = nil; gameFrame = nil
        phase = -1; points = []; self.result = nil; finalizedID = nil
        guard result != nil else { return }
        task = Task { [weak self] in
            while !Task.isCancelled {
                self?.tick()
                try? await Task.sleep(for: .milliseconds(50))
            }
        }
    }
    private func tick() {
        guard let selected, let initialFrame = selected.frame else { return }
        let defaults = UserDefaults.standard
        let next = defaults.integer(forKey: "DYNO.Development.phase")
        if next == 0 && phase > 0 { task?.cancel(); task = nil; return }
        if next != phase {
            if [1, 10].contains(next) {
                accumulator = nil; gameFrame = nil; points = []; result = nil; finalizedID = nil
            }
            if next != 3 { accumulator?.interrupt() }
            phase = next
        }
        if next == 8 { finalizeIfNeeded(); return }
        guard next == 3 else { return }
        let now = CACurrentMediaTime(), (data, received) = ReachUnityTransport.readSensors()
        guard let sensor = try? JSONDecoder().decode(UnitySensorFrame.self, from: data),
              sensor.immersiveReady, sensor.headValid, unityMatrix(sensor.head) != nil,
              let observation = HandTrackingService.observations(frame: sensor, received: received, now: now)[selected.measuredHand],
              observation.isValid(now: now, maximumAge: 0.15), let palm = observation.position,
              let sourceTime = observation.time else { accumulator?.interrupt(); return }
        if gameFrame == nil {
            guard let frame = GameMovementCoordinates(head: sensor.head) else { return }
            gameFrame = frame
            var record = GameMovementRecord(measurementAttemptID: selected.attemptID, measurementFrameID: initialFrame.id,
                                            hand: selected.measuredHand.rawValue)
            record.gameWorldFromMeasurement = frame.matrix
            accumulator = GameMovementAccumulator(record: record)
        }
        guard let frame = gameFrame else { return }
        let p = frame.local(palm)
        accumulator?.observe(position: p, sourceTime: sourceTime, now: now, method: observation.tracking.positionSource ?? "trackedPalmCenter")
    }
    private func finalizeIfNeeded() {
        guard var record = accumulator?.record, finalizedID != record.id else { return }
        let d = UserDefaults.standard
        record.completedHolds = d.integer(forKey: "DYNO.Development.completed")
        record.totalHolds = d.integer(forKey: "DYNO.Development.total")
        record.remainingSeconds = d.double(forKey: "DYNO.Development.remaining")
        record.endReason = d.integer(forKey: "DYNO.Development.reason")
        record.simulated = d.bool(forKey: "DYNO.Development.simulatedEnd")
        record.score = GameResultSummary(completed: record.completedHolds, total: record.totalHolds, remainingSeconds: record.remainingSeconds, didFinish: record.endReason == 3,
            durationSeconds: d.object(forKey: "DYNO.Development.duration") == nil ? 180 : d.double(forKey: "DYNO.Development.duration")).score
        points = record.samples.map { GameResultPoint(x: Double($0.position[0]), y: Double($0.position[1]), z: Double($0.position[2])) }
        result = record
        finalizedID = record.id

    }
}
