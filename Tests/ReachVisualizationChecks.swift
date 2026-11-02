import Foundation
import simd
@main struct VisualizationChecks {
 @MainActor static func main() throws {
  let good=HandTrackingState(providerRunning:true,handTracked:true,skeletonAvailable:true,wristTracked:true,middleFingerKnuckleTracked:true)
  func sample(_ n:Int,_ segment:Int=0,_ included:Bool=true,_ phase:String="measuring") -> ReachRawObservation {
   .init(id:"p\(n)",sequence:n,time:Double(n)/30,sourceTimeKnown:false,sourceTime:nil,hand:.left,route:.horizontalSweep,phase:phase,frameID:"frame",segmentID:segment,position:Position3D([Float(n),0,-0.5]),tracking:good,trackingFlags:[],inclusion:included ? "observed":"excluded",reason:"test")
  }
  let fixture=[sample(0,0,true,"calibrating"),sample(1),sample(2),sample(3,0,false),sample(4,1),sample(5,1)]
  let trace=ReachVisualizationState.trajectory(fixture,hand:.left,route:.horizontalSweep,world:{$0+[2,3,4]})
  precondition(trace.0.count==4 && trace.0.first!.x==3 && trace.0.first!.z==3.5)
  precondition(trace.1[0]==trace.1[1] && trace.1[1] != trace.1[2])
  let long=ReachVisualizationState.trajectory((0..<10000).map{sample($0)},hand:.left,route:.horizontalSweep,world:{$0})
  precondition(long.0.count==1024 && long.0.first!.x==0 && long.0.last!.x==9999)
  precondition(ReachVisualizationState.trajectory(fixture,hand:.right,route:.frontalArc,world:{$0}).0.isEmpty)
  var time=0.0;let palm=SIMD3<Float>(-0.12,1.1,-0.45)
  var head=matrix_identity_float4x4;head.columns.3=[0,1.35,0,1]
  let session=ReachSession();session.prepare(demo:false);session.spaceIsOpen=true
  let view=ReachVisualizationState();precondition(view.mode == .none)
  func tick(_ p:SIMD3<Float>?) {time+=1.0/30;session.tick(now:time,dt:1.0/30,palm:p,device:head,environment:.demoClear,trackingState:p == nil ? HandTrackingState(handTracked:false):good)}
  tick(palm);precondition(view.frame(session:session).hasPalm && view.frame(session:session).trail.isEmpty)
  for _ in 0..<600 {
   if session.phase == .measuring {break};tick(palm)
   if session.phase == .positioning {session.confirmSeatReference()}
   if session.phase == .calibrating {session.confirmMovementStart()}
  }
  precondition(session.phase == .measuring)
  for i in 0..<20 {tick(palm+SIMD3<Float>(Float(i)*0.005,0,0))}
  precondition(!view.frame(session:session).hasPalm && view.frame(session:session).trail.isEmpty)
  let encoder=JSONEncoder();encoder.outputFormatting=[.sortedKeys]
  let before=try encoder.encode(session.rawObservations),elapsed=session.routeElapsed
  view.mode = .dashed;let a=view.frame(session:session)
  precondition(a.showTrail && !a.hasPalm && !a.trail.isEmpty)
  view.mode = .none;precondition(view.frame(session:session).trail.isEmpty)
  view.mode = .dashed;precondition(view.frame(session:session).trail==a.trail)
  let after=try encoder.encode(session.rawObservations);precondition(after==before)
  precondition(session.routeElapsed==elapsed && session.phase == .measuring)
  view.mode = .none
  for _ in 0..<12 {tick(palm+SIMD3<Float>(0.05,0,0))}
  precondition(view.frame(session:session).trail.isEmpty)
  view.mode = .dashed;precondition(view.frame(session:session).trail.count>a.trail.count)
  tick(nil);tick(palm);tick(palm)
  precondition(Set(view.frame(session:session).trailSegments).count>1)
  session.toggleUserPause();precondition(!view.frame(session:session).hasPalm);session.toggleUserPause()
  session.requestDirectionComplete();let next=view.frame(session:session)
  precondition(next.trail.isEmpty && next.trailKey.isEmpty)
  for _ in 0..<600 {
   if session.phase == .measuring {break};tick(palm)
   if session.phase == .calibrating {session.confirmMovementStart()}
  }
  let nextMovement=view.frame(session:session)
  precondition(session.phase == .measuring && nextMovement.trail.isEmpty && nextMovement.trailKey != a.trailKey)
  print("PASS default B, preparation circle, measuring hide, A/B/raw/time invariance, B-to-A full history, gap segments, reset, bounded full-span world coordinates")
 }
}
