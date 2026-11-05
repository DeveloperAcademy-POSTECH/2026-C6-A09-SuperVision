import Foundation
import simd
@main struct ReachSpatialProgressChecks {
 @MainActor static func main() throws {
  var count=0
  let encoder=JSONEncoder();encoder.outputFormatting=[.sortedKeys]
  func check(_ value:Bool,_ name:String){precondition(value,name);count+=1;print("PASS \(name)")}
  let output=URL(fileURLWithPath:CommandLine.arguments[1]);try FileManager.default.createDirectory(at:output,withIntermediateDirectories:true)
  for hand in AffectedHand.allCases {
   for route in ReachRoute.allCases {
    let p=ReachSpatialPlacement(),config=ReachBallPathConfiguration.defaults(for:route)
    let start=config.position(route:route,hand:hand,progress:0),anchor=p.anchor(start:start,configuration:config)
    let other=config.position(route:route,hand:hand == .left ? .right:.left,progress:0)
    let mirror=p.anchor(start:other,configuration:config)
    check(abs(anchor.x+mirror.x)<0.00001 && abs(anchor.y-mirror.y)<0.00001,"mirrored static panel \(hand) \(route)")
    for i in 0...100 {
     let ball=config.position(route:route,hand:hand,progress:Double(i)/100)
     // Projection from captured head: the panel's lower edge stays above the ball.
     precondition(ball.y / -ball.z < (anchor.y-0.0375) / -anchor.z)
    }
    check(true,"completion panel clears entire ball path in projection \(route)")
    check(p.instructionPosition==SIMD3<Float>(0,0,-0.85),"instruction remains in initial front regardless of side/route")
   }
  }
  var now=100.0;let good=HandTrackingState(providerRunning:true,handTracked:true,skeletonAvailable:true,wristTracked:true,middleFingerKnuckleTracked:true)
  var head=matrix_identity_float4x4;head.columns.3=[0,1.35,0,1]
  let palm=SIMD3<Float>(0.12,1.1,-0.45)
  let s=ReachSession(),view=ReachVisualizationState();s.usesBallGuidance=true
  func frame(_ enabled:Bool=true)->UnityDisplayFrame {view.frame(session:s,includeSpatialProgress:enabled)}
  func tick(_ point:SIMD3<Float>?){now+=1.0/30;s.tick(now:now,dt:1.0/30,palm:point,device:head,environment:.demoClear,trackingState:point == nil ? HandTrackingState(handTracked:false):good)}
  func frames(_ n:Int,_ point:SIMD3<Float>?){for _ in 0..<n{tick(point)}}
  check(frame().spatialProgress?.visible == false,"welcome has no phantom spatial state")
  s.prepare(demo:false);s.spaceIsOpen=true;s.waitingForBothHands=true
  check(frame().spatialProgress?.visible == false,"#73 recognition remains separate")
  s.waitingForBothHands=false
  for _ in 0..<600 {
   tick(palm);if s.phase == .positioning{s.confirmSeatReference()}
   if s.phase == .calibrating && !s.instructionReady{s.instructionPresented(id:s.instructionID)}
   if s.canStartFirstMovement{break}
  }
  let first=frame().spatialProgress!
  check(first.visible && first.state=="preparing" && first.stage==0 && first.bars==[0,0,0],"ready is not measuring and progress stays zero")
  check(first.status.contains("측정 시작"),"first ready status references existing 2D control")
  s.startFirstMovement();frames(25,palm)
  let movingPacket=frame(),moving=movingPacket.spatialProgress!,originalAnchor=moving.anchor,originalInstruction=moving.instructionAnchor
  check(moving.state=="measuring" && moving.instruction=="공을 따라 손을 움직이세요." && moving.tracking=="normal","guidance derives from actual recording phase")
  check(moving.bars==[0,0,0] && !moving.completed.contains(true),"recording never partially fills completion slots")
  let raw=try encoder.encode(s.rawObservations),samples=try encoder.encode(s.samples)
  let a=frame().spatialProgress!,b=frame().spatialProgress!
  check(a.stream==b.stream && b.sequence>a.sequence && b.generatedAt>=a.generatedAt,"full snapshots carry generation and monotonic sequence")
  check(try encoder.encode(s.rawObservations)==raw && encoder.encode(s.samples)==samples,"UI snapshots never change raw or calculations")
  frames(20,nil);let lost=frame().spatialProgress!
  check(lost.state=="trackingLost" && lost.tracking=="lost" && lost.instruction.contains("다시"),"tracking loss distinct and explicit")
  frames(30,palm);check(frame().spatialProgress?.tracking=="normal","fresh recovery restores normal state")
  s.toggleUserPause();frames(10,nil);let paused=frame().spatialProgress!
  check(paused.state=="paused" && paused.tracking=="paused" && paused.instruction.contains("쉬는"),"intentional pause wins over missing tracking")
  s.toggleUserPause();frames(30,palm);check(frame().spatialProgress?.state=="measuring","resume returns to current recording state")
  frames(650,palm);let parked=frame().spatialProgress!
  check(s.ballGuidance.state == .finished && parked.state=="measuring" && !parked.completed[0] && parked.bars==[0,0,0],"ball finish never completes the spatial stage")
  check(parked.anchor==originalAnchor,"UI never follows animated ball")
  for route in ReachRoute.allCases {
   if route != .horizontalSweep {
    let prep=frame().spatialProgress!
    check(prep.instructionAnchor==originalInstruction,"instruction stays in initial front at next movement")
    check(prep.state=="preparing" && prep.stage==s.routeIndex && prep.completed[s.routeIndex-1] && prep.bars[s.routeIndex]==0,"next instruction waits with prior completion")
    frames(150,palm);check(s.phase == .calibrating && frame().spatialProgress?.state=="preparing","preparation gate cannot be painted as measuring")
    s.instructionPresented(id:s.instructionID)
    for _ in 0..<200 {tick(palm);if s.phase == .measuring {break}}
    check(frame().spatialProgress?.state=="measuring","automatic preparation transition updates snapshot")
   }
   let start=s.movementStartWorld!,origin=route.roundTripPoint(0,hand:s.hand)
   var excursion=false,zeroBeforeCompletion=true,fixedFront=true
   for i in 0..<240 {
    if s.phase != .measuring {break}
    tick(start+(route.roundTripPoint(Float(min(Double(i)/30/6,1)),hand:s.hand)-origin)*0.25)
    excursion = excursion || s.rawObservations.last?.boundaryContext?.excursionConfirmed == true
    let snapshot=frame().spatialProgress!
    if !snapshot.completed[s.routeIndex] { zeroBeforeCompletion = zeroBeforeCompletion && snapshot.bars[s.routeIndex]==0 }
    fixedFront = fixedFront && snapshot.instructionAnchor==originalInstruction
   }
   check(fixedFront && zeroBeforeCompletion,"actual excursion/return never fills slots or moves front instruction")
   let after=frame().spatialProgress!
   check(after.bars==after.completed.map { Float($0 ? 1:0) },"exactly the completed movements fill the three slots")
   check(excursion && s.routeObservations.last?.endReason == .automaticRoundTrip,"actual-hand excursion drives original completion \(route)")
  }
  let headBefore=head;head.columns.3.x+=0.2;tick(palm)
  check(frame().spatialProgress?.instructionAnchor==originalInstruction,"head motion does not re-anchor the front instruction")
  head=headBefore
  let complete=frame().spatialProgress!
  check(complete.state=="completed" && complete.completed==[true,true,true] && complete.bars==[1,1,1],"three actual completions fill all three slots")
  check(frame(false).spatialProgress?.visible == false,"historical result view explicitly suppresses live UI")
  s.spaceIsOpen=false;check(frame().spatialProgress?.visible == false,"closing space clears visibility")
  s.prepare(demo:false);s.spaceIsOpen=true
  check(frame().spatialProgress?.completed==[false,false,false] && frame().spatialProgress?.attempt != first.attempt,"retake clears old attempt state")
  s.waitingForBothHands=true;check(frame().spatialProgress?.visible == false,"unaffected flow cannot inherit affected folders")
  // Export real Swift DTO fixtures for actual Unity UI/receiver checks, not patient files.
  try encoder.encode(movingPacket).write(to:output.appendingPathComponent("display.json"))
  for (name,snapshot) in [("preparing",first),("measuring",moving),("lost",lost),("paused",paused),("completed",complete)] {
   try encoder.encode(snapshot).write(to:output.appendingPathComponent(name+".json"))
  }
  print("SPATIAL PROGRESS CHECKS: \(count), FAILURES: 0")
 }
}
