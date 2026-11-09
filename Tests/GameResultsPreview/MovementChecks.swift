import Foundation
import simd
@main struct MovementChecks {
 static func main() throws {
  let identity: [Float] = [1,0,0,0,0,1,0,0,0,0,1,0,0,1.4,0,1]
  let frame = GameMovementCoordinates(head: identity)!
  precondition(simd_distance(frame.local([0.2,1.6,-0.5]), [0.2,0.2,-0.5]) < 0.0001)
  var yaw = identity; yaw[0] = 0; yaw[2] = -1; yaw[8] = 1; yaw[10] = 0
  precondition(simd_distance(GameMovementCoordinates(head: yaw)!.local([-0.5,1.6,-0.2]),[0.2,0.2,-0.5]) < 0.0001)
  precondition(GameMovementCoordinates(head: []) == nil)
  var record = GameMovementRecord(measurementAttemptID: UUID().uuidString, measurementFrameID: "initial", hand: "left")
  record.gameWorldFromMeasurement = frame.matrix
  var a = GameMovementAccumulator(record: record)
  a.observe(position: [0.2,0,-0.4], sourceTime: 1, now: 1, method: "trackedPalmCenter")
  a.observe(position: [9,9,9], sourceTime: 1, now: 1, method: "trackedPalmCenter")
  a.observe(position: [9,9,9], sourceTime: 1.05, now: 1.05, method: "trackedPalmCenter")
  precondition(a.record.samples.count == 1)
  a.interrupt()
  a.observe(position: [0.3,0,-0.4], sourceTime: 1.2, now: 1.2, method: "trackedPalmCenter")
  a.observe(position: [0.3,0,-0.4], sourceTime: 1.4, now: 1.4, method: "wrist")
  precondition(a.record.samples.map(\.segment) == [0,1,2])
  a.observe(position: [.nan,0,0], sourceTime: 1.6, now: 1.6, method: "wrist")
  a.observe(position: [0,0,0], sourceTime: 1.8, now: 2, method: "wrist") // stale
  precondition(a.record.samples.count == 3)
  a.observe(position: [0,0,0], sourceTime: 2.5, now: 2.5, method: "wrist")
  precondition(a.record.samples.last!.segment == 3)
  try a.record.validate()
  let fresh = GameMovementAccumulator(record: record)
  precondition(fresh.record.samples.isEmpty && a.record.samples.count == 4)
  print("PASS: head translation/yaw, real coordinates, deduplication, sampling, loss/method segments, stale/invalid rejection, independent attempts")
 }
}
