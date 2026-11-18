import Foundation
import QuartzCore

@main struct CaptureChecks {
    @MainActor static func main() throws {
        let d = UserDefaults.standard
        let keys = ["phase", "movementHand", "completed", "total", "remaining", "reason", "simulatedEnd", "duration"]
            .map { "DYNO.Development." + $0 }
        let old = Dictionary(uniqueKeysWithValues: keys.map { ($0, d.object(forKey: $0)) })
        let capture = GameMovementCapture.shared
        defer {
            capture.stop()
            for key in keys {
                if let value = old[key] ?? nil { d.set(value, forKey: key) } else { d.removeObject(forKey: key) }
            }
        }
        let head: [Float] = [1,0,0,0,0,1,0,0,0,0,1,0,0,1.4,0,1]
        func publish(leftX: Double, rightX: Double, age: Double = 0.001, headValid: Bool = true) throws {
            let now = CACurrentMediaTime()
            func hand(_ x: Double) -> [String: Any] {
                let p: [String: Double] = ["x": x, "y": 1.2, "z": -0.4]
                return ["sourceAge": age, "sourceTime": now-age, "trackedKnuckleCount": 3,
                    "trackedPalmCenter": p, "tracked": true, "skeletonKnown": true,
                    "skeletonAvailable": true, "wristValid": true, "knuckleValid": true, "wrist": p, "knuckle": p]
            }
            let payload: [String: Any] = ["immersiveReady": true, "providerRunning": true,
                "headValid": headValid, "head": head, "left": hand(leftX), "right": hand(rightX),
                "planesRunning": false, "planes": [], "handPermission": 1, "worldPermission": 1, "error": ""]
            let bytes = try JSONSerialization.data(withJSONObject: payload)
            String(decoding: bytes, as: UTF8.self).withCString { rcReachPublishSensors($0) }
        }
        func phase(_ value: Int) { d.set(value, forKey: "DYNO.Development.phase"); capture.tick() }
        d.set(300, forKey: "DYNO.Development.duration")
        d.set(240, forKey: "DYNO.Development.remaining")
        d.set(5, forKey: "DYNO.Development.completed")
        d.set(12, forKey: "DYNO.Development.total")
        d.set(1, forKey: "DYNO.Development.reason")
        d.set(false, forKey: "DYNO.Development.simulatedEnd")
        capture.begin(result: nil)
        phase(1)
        developmentPublishMovementHand(0)
        try publish(leftX: -0.2, rightX: 9, age: 0.12)
        phase(3)
        phase(6)
        try publish(leftX: -9, rightX: 9)
        capture.tick() // Paused observations must not be captured.
        try publish(leftX: -0.3, rightX: 9)
        phase(3)
        phase(8)
        let first = capture.result!
        precondition(capture.recordingHand == "left" && capture.points.count == 2)
        precondition(capture.points.allSatisfy { $0.x > -1 && $0.x < 0 }, "Only the game's left hand is recorded")
        precondition(first.measurementAttemptID == nil && first.measurementFrameID == nil)
        try first.validate()
        // The same task survives retry through Title, captures the newly designated right hand,
        // and publishes a fresh result instead of the last game's cloud.
        phase(0); phase(1)
        precondition(capture.points.isEmpty && capture.result == nil)
        developmentPublishMovementHand(1)
        try publish(leftX: -9, rightX: 0.4, age: 0.5)
        phase(3)
        try publish(leftX: -9, rightX: 0.4, headValid: false)
        capture.tick()
        try publish(leftX: -9, rightX: 0.4)
        capture.tick()
        phase(8)
        precondition(capture.recordingHand == "right" && capture.points.count == 1)
        precondition(abs(capture.points[0].x - 0.4) < 0.0001)
        precondition(capture.result!.id != first.id)
        try capture.result!.validate()
        developmentPublishMovementHand(-1)
        precondition(d.object(forKey: "DYNO.Development.movementHand") == nil)
        print("PASS: actual capture + transport + hand adapter; no-measurement launch, assigned hand only, pause, stale/head-invalid rejection, retry, published result")
    }
}
