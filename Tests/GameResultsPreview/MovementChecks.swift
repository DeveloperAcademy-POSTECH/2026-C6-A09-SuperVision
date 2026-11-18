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
  // A game-only run records its designated hand without inventing a measurement.
  var game = GameMovementSession(hand: "left")
  func observe(_ time: Double, _ position: SIMD3<Float> = [-0.2,1.2,-0.4], _ head: [Float]? = nil) {
   game.observe(worldPosition: position, head: head ?? identity, sourceTime: time, now: time, method: "trackedPalmCenter")
  }
  game.enter(phase: 1); observe(3)
  precondition(game.frame == nil)
  game.enter(phase: 3); observe(4)
  game.enter(phase: 6); observe(4.2)
  game.enter(phase: 3)
  var movedHead = identity; movedHead[12] = 1
  observe(4.4, [-0.3,1.3,-0.5], movedHead)
  game.enter(phase: 8)
  game.finalize(completed: 5, total: 12, remaining: 240, reason: 1, simulated: false, duration: 300)
  let firstResult = game.result!
  precondition(firstResult.hand == "left" && firstResult.samples.count == 2)
  precondition(firstResult.measurementAttemptID == nil && firstResult.measurementFrameID == nil)
  precondition(firstResult.schemaVersion == 2 && firstResult.coordinateAlignment == "game-start-horizontal-head")
  precondition(abs(firstResult.samples[1].position[0] + 0.3) < 0.0001, "Head frame must stay frozen")
  precondition(firstResult.samples.map(\.segment) == [0,1])
  try firstResult.validate()
  let decoded = try JSONDecoder().decode(GameMovementRecord.self, from: JSONEncoder().encode(firstResult))
  try decoded.validate()
  // Repeated Results and a brief Title during retry must not lose the next run.
  game.finalize(completed: 0, total: 0, remaining: 0, reason: 0, simulated: true, duration: 180)
  precondition(game.result == firstResult)
  game.enter(phase: 0); game.enter(phase: 1)
  precondition(game.result == nil && game.frame == nil)
  game.enter(phase: 3); observe(5)
  game.enter(phase: 8)
  game.finalize(completed: 1, total: 12, remaining: 0, reason: 2, simulated: false, duration: 180)
  precondition(game.result!.id != firstResult.id && game.result!.samples.count == 1)
  // Personal-measurement mode still retains its comparison identity.
  let measuredID = UUID().uuidString
  var measured = GameMovementSession(hand: "right", measurementAttemptID: measuredID, measurementFrameID: "initial")
  measured.enter(phase: 3)
  measured.observe(worldPosition: [0.2,1.2,-0.4], head: identity, sourceTime: 6, now: 6, method: "wrist")
  measured.enter(phase: 8)
  measured.finalize(completed: 1, total: 12, remaining: 20, reason: 1, simulated: false, duration: 180)
  precondition(measured.result!.measurementAttemptID == measuredID && measured.result!.schemaVersion == 1)
  try measured.result!.validate()
  print("PASS: head translation/yaw, real coordinates, deduplication, sampling, loss/method segments, stale/invalid rejection, independent attempts")
  print("PASS: game-only capture, designated hand, optional measurement identity, fixed frame, pause/retry/result retention, measured-mode compatibility")
 }
}
