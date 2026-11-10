import Foundation
import simd

/// Observations only. Never used for scoring, game targets, amplification, or measurement completion.
struct GameMovementRecord: Codable, Equatable {
    struct Sample: Codable, Equatable {
        var time: Double
        var sourceTime: Double
        var segment: Int
        var position: [Float]
        var jointMethod: String
    }
    var id = UUID().uuidString
    var schemaVersion = 1
    var measurementAttemptID: String
    var measurementFrameID: String
    var hand: String
    var createdAt = ISO8601DateFormatter().string(from: Date())
    var coordinateAlignment = "game-start-horizontal-head-aligned-to-initial-measurement"
    var assumptions = ["Participant remains seated in the same posture; head-relative realignment is approximate, not persistent world registration."]
    var gameWorldFromMeasurement: [Float] = []
    var units = "m"
    var samples: [Sample] = []
    var completedHolds = 0
    var totalHolds = 0
    var remainingSeconds = 0.0
    var endReason = 0
    var simulated = false
    var scoringPolicy = "holds10-completion50-remainingSeconds1-v2"
    var score = 0
    func validate() throws {
        guard schemaVersion == 1, UUID(uuidString: id) != nil, UUID(uuidString: measurementAttemptID) != nil,
              !measurementFrameID.isEmpty, ["left", "right"].contains(hand), units == "m",
              gameWorldFromMeasurement.count == 16, gameWorldFromMeasurement.allSatisfy(\.isFinite),
              remainingSeconds.isFinite, (0...180).contains(remainingSeconds),
              completedHolds >= 0, totalHolds >= completedHolds else { throw CocoaError(.coderInvalidValue) }
        var previous = -Double.infinity
        for sample in samples {
            guard sample.time.isFinite, sample.time >= 0, sample.sourceTime.isFinite,
                  sample.sourceTime > previous, sample.segment >= 0,
                  sample.position.count == 3, sample.position.allSatisfy(\.isFinite),
                  ["wrist", "trackedPalmCenter"].contains(sample.jointMethod) else { throw CocoaError(.coderInvalidValue) }
            previous = sample.sourceTime
        }
    }
}

struct GameMovementAccumulator {
    var record: GameMovementRecord
    init(record: GameMovementRecord) { self.record = record }
    private var lastSource: Double?
    private var firstSource: Double?
    private var segment = 0
    private var lastMethod: String?
    private var interrupted = false
    // Fixed 10 Hz bounds memory (~1800 points/session), independent of display refresh.
    mutating func interrupt() { interrupted = true }
    mutating func observe(position: SIMD3<Float>, sourceTime: Double, now: Double, method: String) {
        guard position.x.isFinite, position.y.isFinite, position.z.isFinite, sourceTime.isFinite, now.isFinite,
              now >= sourceTime, now-sourceTime < 0.15 else { interrupt(); return }
        if let lastSource {
            guard sourceTime > lastSource else { return }
            if sourceTime-lastSource < 0.1 { return }
            if sourceTime-lastSource > 0.4 { interrupted = true }
        }
        if interrupted || (lastMethod != nil && lastMethod != method) { segment += 1 }
        interrupted = false
        if firstSource == nil { firstSource = sourceTime }
        record.samples.append(.init(time: sourceTime-firstSource!, sourceTime: sourceTime, segment: segment,
                                    position: [position.x, position.y, position.z], jointMethod: method))
        lastSource = sourceTime; lastMethod = method
    }
}

/// Same horizontal head-frame convention used by the game: +x right, +y up, -z forward.
struct GameMovementCoordinates {
    let matrix: [Float]
    init?(head: [Float]) {
        guard head.count == 16, head.allSatisfy(\.isFinite) else { return nil }
        let horizontalForward = SIMD3<Float>(-head[8], 0, -head[10])
        guard simd_length(horizontalForward) > 0.1 else { return nil }
        let f = simd_normalize(horizontalForward), r = simd_cross(f, SIMD3<Float>(0,1,0))
        matrix = [r.x,r.y,r.z,0, 0,1,0,0, -f.x,-f.y,-f.z,0, head[12],head[13],head[14],1]
    }
    func local(_ world: SIMD3<Float>) -> SIMD3<Float> {
        let m = matrix, d = world-SIMD3<Float>(m[12],m[13],m[14])
        return [simd_dot(d,[m[0],m[1],m[2]]), d.y, simd_dot(d,[m[8],m[9],m[10]])]
    }
}
