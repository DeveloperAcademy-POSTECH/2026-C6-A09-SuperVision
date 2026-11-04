import Foundation
import simd
@main struct HandPlacementChecks {
 @MainActor static func main() {
  var count=0
  func check(_ ok:Bool,_ name:String){precondition(ok,name);count+=1;print("PASS",name)}
  let good=HandTrackingState(providerRunning:true,handTracked:true,skeletonAvailable:true,wristTracked:true,middleFingerKnuckleTracked:true)
  var head=matrix_identity_float4x4;head.columns.3=[0,1.35,0,1]
  for hand in AffectedHand.allCases {
   let s=ReachSession();s.usesBallGuidance=true;s.usesHandPlacementPreparation=true;s.hand=hand;s.prepare(demo:false);s.spaceIsOpen=true;s.confirmRecognitionReference(head)
   var time=100.0
   let palm=SIMD3<Float>(hand.sign * 0.12,1.1,-0.45)
   func tick(_ p:SIMD3<Float>?,tracked:Bool=true){time+=1.0/30;s.tick(now:time,dt:1.0/30,palm:p,device:head,environment:.demoClear,trackingState:tracked ? good:HandTrackingState(providerRunning:true,handTracked:false))}
   check(s.isHandPlacedTowardsBall(palm,head:[0,1.35,0]),"hand towards guide \(hand)")
   check(!s.isHandPlacedTowardsBall([0,1.35,0.5],head:[0,1.35,0]),"behind head rejected")
   check(!s.isHandPlacedTowardsBall([1,1.1,-0.05],head:[0,1.35,0]),"wrong direction rejected")
   for _ in 0..<300{tick(palm);if s.phase == .calibrating{break}}
   check(s.phase == .calibrating,"existing environment checks precede hand preparation")
   for _ in 0..<80{tick([1,1.1,-0.05])}
   check(s.phase == .calibrating,"off-direction hand cannot fix start")
   for _ in 0..<12{tick(palm)}
   for _ in 0..<15{tick(nil,tracked:false)}
   check(s.movementStartWorld==nil,"tracking loss cannot capture partial candidate")
   for _ in 0..<40{tick(palm)}
   check(s.phase == .movementPreview && s.movementStartWorld != nil,"fresh stable hand fixes actual start without media")
   check(!s.instructionReady,"no fabricated video completion")
   for _ in 0..<150{tick(palm)}
   check(s.canStartFirstMovement && s.phase == .movementPreview,"first movement still waits for button")
   s.startFirstMovement();check(s.phase == .measuring,"first button starts measurement")
   check(s.samples.isEmpty,"preparation is not measured trajectory")
  }
  for hand in AffectedHand.allCases {
   let s=ReachSession();s.usesBallGuidance=true;s.usesHandPlacementPreparation=true;s.demonstratesEachMovement=true;s.usesBodyReferencedGuidance=true;s.hand=hand;s.prepare(demo:false);s.spaceIsOpen=true;s.confirmRecognitionReference(head)
   var clock=200.0
   let palm=SIMD3<Float>(hand.sign * 0.12,1.1,-0.45)
   func tick(_ p:SIMD3<Float>?) {clock+=1.0/30;s.tick(now:clock,dt:1.0/30,palm:p,device:head,environment:.demoClear,trackingState:p == nil ? HandTrackingState(providerRunning:true,handTracked:false):good)}
   for route in ReachRoute.allCases {
    for _ in 0..<300 {if s.phase == .calibrating {break};tick(palm)}
    check(s.currentRoute==route && s.isShowingDemonstration,"each movement starts with independent demonstration")
    let rawCount=s.rawObservations.count
    for _ in 0..<90 {tick(nil)}
    check(s.demonstration.progress>0 && s.phase == .calibrating && s.movementStartWorld==nil,"demonstration runs without a hand and cannot capture start")
    check(s.rawObservations.count==rawCount,"demonstration cannot append raw measurement")
    let progress=s.demonstration.progress;s.toggleUserPause();for _ in 0..<30 {tick(nil)}
    check(s.demonstration.progress==progress,"user pause freezes demonstration")
    s.toggleUserPause()
    for _ in 0..<900 {if !s.isShowingDemonstration {break};tick(nil)}
    check(s.phase == .calibrating && s.ballGuidance.progress==0,"demo ends at start without starting measurement")
    for _ in 0..<180 {tick(palm);if s.showsStartRecognitionCheck {break}}
    check(s.showsStartRecognitionCheck && s.rawObservations.count==rawCount,"recognized actual start displays check without measurement data")
    for _ in 0..<180 {tick(palm);if s.phase == .measuring || s.canStartFirstMovement {break}}
    if route == .horizontalSweep {check(s.canStartFirstMovement,"first still requires button");s.startFirstMovement()}
    check(s.phase == .measuring && s.ballGuidance.progress==0,"measurement uses separate reset guide clock")
    let start=s.movementStartWorld!,first=route.roundTripPoint(0,hand:hand)
    for i in 0..<240 {if s.phase != .measuring {break};let t=Float(min(Double(i)/180,1));tick(start+(route.roundTripPoint(t,hand:hand)-first)*0.25)}
    check(s.routeObservations.last?.endReason == .automaticRoundTrip,"real hand detector remains sole automatic completion")
   }
   check(s.phase == .completed && s.routeObservations.count==3,"three actual movements complete session")
  }
  for hand in AffectedHand.allCases {
   let s=ReachSession();s.usesBallGuidance=true;s.usesHandPlacementPreparation=true;s.usesBodyReferencedGuidance=true;s.demonstratesEachMovement=false;s.hand=hand;s.prepare(demo:false);s.spaceIsOpen=true;s.confirmRecognitionReference(head)
   var clock=1000.0;let palm=SIMD3<Float>(hand.sign*0.12,1.1,-0.45)
   func tick(_ p:SIMD3<Float>?) {clock+=1.0/30;s.tick(now:clock,dt:1.0/30,palm:p,device:head,environment:.demoClear,trackingState:p == nil ? HandTrackingState(providerRunning:true,handTracked:false):good)}
   for route in ReachRoute.allCases {
    let count=s.rawObservations.count;var sawCheck=false;var sawDemo=false
    for _ in 0..<600 {
     sawDemo = sawDemo || s.isShowingDemonstration
     if s.showsStartRecognitionCheck {sawCheck=true}
     if s.phase == .measuring || s.canStartFirstMovement {break}
     tick(palm)
    }
    check(!sawDemo,"runtime never inserts a separate demonstration")
    check(sawCheck,"hand preparation check remains without demo")
    check(s.ballGuidance.progress==0 && s.rawObservations.count==count,"preparation neither moves ball nor records measured hand")
    if route == .horizontalSweep {s.startFirstMovement()}
    check(s.phase == .measuring,"actual measurement starts without waiting for a demo")
    for _ in 0..<45 {tick(palm)}
    check(s.ballGuidance.progress>0 && s.rawObservations.count>count,"moving ball and actual hand recording run together")
    let start=s.movementStartWorld!,first=route.roundTripPoint(0,hand:hand)
    for i in 0..<240 {if s.phase != .measuring {break};let t=Float(min(Double(i)/180,1));tick(start+(route.roundTripPoint(t,hand:hand)-first)*0.25)}
    check(s.routeObservations.last?.endReason == .automaticRoundTrip,"simultaneous guide retains real-hand completion")
   }
   check(s.phase == .completed,"runtime completes all three actual movements")
  }
  for hand in AffectedHand.allCases {
   let s=ReachSession();s.usesBallGuidance=true;s.usesHandPlacementPreparation=true;s.usesBodyReferencedGuidance=true;s.hand=hand;s.prepare(demo:false);s.spaceIsOpen=true;s.confirmRecognitionReference(head)
   check(s.canRequestSpatialGuidance && !s.canStartFirstMovement,"Start can open spatial preparation before measurement readiness")
   s.requestSpatialGuidance()
   check(s.spatialGuidanceRequested && s.phase != .measuring && s.rawObservations.isEmpty,"Start hides 2D without recording early")
   let packet=ReachVisualizationState().frame(session:s)
   check(packet.hasGuidanceBall && packet.spatialProgress?.visible == true,"spatial ball and single panel visible during preparation")
   var clock=2000.0
   for _ in 0..<60 {clock+=1.0/30;s.tick(now:clock,dt:1.0/30,palm:nil,device:head,environment:.demoClear,trackingState:HandTrackingState(providerRunning:true,handTracked:false))}
   check(s.phase != .measuring && s.ballGuidance.progress==0,"no tracking cannot move guide or start measurement")
   let palm=SIMD3<Float>(hand.sign*0.12,1.1,-0.45)
   for _ in 0..<600 {clock+=1.0/30;s.tick(now:clock,dt:1.0/30,palm:palm,device:head,environment:.demoClear,trackingState:good);if s.phase == .measuring {break}}
   check(s.phase == .measuring && s.spatialGuidanceRequested,"ready begins measurement without reopening 2D")
   s.prepare(demo:false);check(!s.spatialGuidanceRequested,"new attempt restores initial 2D start policy")
  }
  // Product policy: explicit first Start, a 2-second center-to-start visual cue, then
  // fresh actual-hand preparation. No visual cue position is ever measured.
  for hand in AffectedHand.allCases {
   let s=ReachSession();s.usesBallGuidance=true;s.usesHandPlacementPreparation=true;s.observesBallStartBeforePlacement=true;s.startHoldBeforeFixingSeconds=3;s.usesBodyReferencedGuidance=true;s.hand=hand;s.prepare(demo:false);s.spaceIsOpen=true;s.confirmRecognitionReference(head)
   var clock=4000.0;let palm=SIMD3<Float>(hand.sign*0.12,1.1,-0.45)
   func tick(_ p:SIMD3<Float>?,headValid:Bool=true) {clock+=1.0/30;s.tick(now:clock,dt:1.0/30,palm:p,device:headValid ? head:nil,environment:.demoClear,trackingState:p == nil ? HandTrackingState(providerRunning:true,handTracked:false):good)}
   for _ in 0..<400 {tick(palm)}
   check(s.phase == .calibrating && s.movementStartWorld==nil && s.rawObservations.isEmpty,"fresh hand never bypasses user's first Start")
   var packet=ReachVisualizationState().frame(session:s)
   check(!packet.hasGuidanceBall && packet.spatialProgress?.visible == false,"no Unity panel duplicates the first 2D Start screen")
   s.requestSpatialGuidance();let position=s.ballPosition
   check(abs(s.localPosition(position).x)<0.00001,"visual preparation begins at initial head-front center")
   for _ in 0..<30 {tick(palm)}
   packet=ReachVisualizationState().frame(session:s)
   check(s.isObservingBallStart && s.movementStartWorld==nil && s.ballPosition != position,"first second follows center-to-start ball without capturing start")
   check(packet.spatialProgress?.state=="observingStart" && packet.spatialProgress?.instruction=="공을 눈으로 따라가세요.","look instruction is a distinct visible preparation state")
   let elapsed=s.ballStartObservationElapsed;for _ in 0..<30 {tick(nil,headValid:false)}
   check(s.ballStartObservationElapsed==elapsed,"missing head pauses visual preparation clock")
   for _ in 0..<35 {tick(nil)}
   packet=ReachVisualizationState().frame(session:s)
   check(!s.isObservingBallStart && s.movementStartWorld==nil && s.rawObservations.isEmpty,"two-second visual cue alone cannot produce a hand start or samples")
   check(simd_distance(s.localPosition(s.ballPosition),s.ballConfiguration.position(route:s.currentRoute,hand:hand,progress:0))<0.00001,"visual approach ends at exact route start")
   check(packet.spatialProgress?.instruction=="공을 향해 팔을 뻗어주세요","reach instruction appears even before the hand enters view")
   for _ in 0..<12 {tick(palm)}
   packet=ReachVisualizationState().frame(session:s)
   check(packet.spatialProgress?.instruction=="공을 향해 팔을 뻗어주세요","reach prompt follows visual cue before actual start recognition")
   for _ in 0..<10 {tick(palm)}
   for _ in 0..<10 {tick(nil)}
   check(s.movementStartWorld==nil,"tracking loss discards incomplete start acquisition")
   for _ in 0..<75 {tick(palm)}
   check(s.movementStartWorld==nil && s.rawObservations.isEmpty,"three-second dwell occurs before creating start or recording")
   for _ in 0..<200 {tick(palm);if s.movementStartWorld != nil {break}}
   check(s.phase == .measuring && s.movementStartWorld==palm,"start fixation and measurement begin on the same tick after real-hand dwell")
   let start=s.movementStartWorld!,origin=s.currentRoute.roundTripPoint(0,hand:hand)
   for i in 0..<240 {if s.phase != .measuring {break};tick(start+(s.currentRoute.roundTripPoint(Float(min(Double(i)/180,1)),hand:hand)-origin)*0.25)}
   check(s.routeIndex==1 && s.isObservingBallStart && s.movementStartWorld==nil,"next motion resets visual preparation without a second button")
   check(s.routeObservations.first?.endReason == .automaticRoundTrip,"original actual-hand completion remains intact")
   for route in [ReachRoute.frontalArc,.sagittalArc] {
    let count=s.rawObservations.count
    for _ in 0..<200 {tick(palm);if s.movementStartWorld != nil {break}}
    check(s.currentRoute==route && s.movementStartWorld != nil && s.phase == .measuring,"later motion also starts immediately when dwell fixes real start")
    check(s.rawObservations.count==count,"later preparation collects no measurement samples before start fixation")
    let start=s.movementStartWorld!,origin=route.roundTripPoint(0,hand:hand)
    for i in 0..<240 {if s.phase != .measuring {break};tick(start+(route.roundTripPoint(Float(min(Double(i)/180,1)),hand:hand)-origin)*0.25)}
    check(s.routeObservations.last?.endReason == .automaticRoundTrip,"wider visual guide does not replace actual hand completion")
   }
   check(s.phase == .completed && s.routeObservations.count==3,"product dwell policy completes all three affected motions")
   s.prepare(demo:false);check(!s.spatialGuidanceRequested && s.ballStartObservationElapsed==0,"retake resets manual Start and visual clock")
  }
  // Same-packet fresh observations from both sides are required for the product's
  // short recognition window; loss/staleness resets it, duplicate frames cannot fill it.
  for side in ReachAffectedSide.allCases {
   let s=ReachSession(),flow=ReachMeasurementCoordinator(session:ReachSession())
   s.usesHeadFixedROM = true
   let coordinator=ReachMeasurementCoordinator(session:s,store:.init(root:URL(fileURLWithPath:CommandLine.arguments[1]).appendingPathComponent("recognition-"+side.rawValue)));coordinator.affectedSide=side;coordinator.bothHandsRecognitionHoldSeconds=0.6;coordinator.beginWithUnaffected(demo:false);s.spaceIsOpen=true
   var clock=5000.0
   var trackedPalm = good
   trackedPalm.positionSource = "trackedPalmCenter"
   trackedPalm.trackedKnuckleCount = 2
   trackedPalm.positionEstimated = false
   func hands(_ both:Bool=true,_ stale:Bool=false)->[AffectedHand:ReachHandObservation] {
    var values:[AffectedHand:ReachHandObservation]=[.left:.init(position:[-0.18,1.05,-0.65],time:clock,tracking:trackedPalm)]
    if both {values[.right] = .init(position:[0.18,1.05,-0.65],time:stale ? clock-1:clock,tracking:trackedPalm)}
    return values
   }
   for (point, label) in [(SIMD3<Float>(0.15,1.23,-0.16),"near chest"),([0.15,0.88,-0.50],"on lap"),([0.8,1.18,-0.35],"out of view")] {
    for _ in 0..<30 {
     clock+=1.0/30
     var observations = hands()
     observations[.right]?.position = point
     coordinator.observeHands(observations, now:clock, head:head)
    }
    check(coordinator.forwardReach == nil && coordinator.handIsValid(.left) && !coordinator.handIsValid(.right), "a tracked hand \(label) cannot light its indicator or complete bilateral readiness")
   }
   for _ in 0..<30 {
    clock+=1.0/30
    var legacy = hands()
    legacy[.left]?.tracking = good
    coordinator.observeHands(legacy, now:clock, head:head)
   }
   check(!coordinator.handIsValid(.left) && coordinator.forwardReach == nil, "live bilateral readiness needs the observed palm center on each hand")
   for _ in 0..<40 {clock+=1.0/30;coordinator.observeHands(hands(false),now:clock,head:head)}
   check(coordinator.forwardReach==nil && coordinator.protocolStage == .recognizingBothHands,"one hand cannot complete both-hand recognition")
   for _ in 0..<40 {clock+=1.0/30;coordinator.observeHands(hands(true,true),now:clock,head:head)}
   check(coordinator.forwardReach==nil,"stale opposite hand cannot complete recognition")
   for _ in 0..<10 {clock+=1.0/30;coordinator.observeHands(hands(),now:clock,head:head)}
   coordinator.observeHands(hands(false),now:clock,head:head)
   for _ in 0..<10 {clock+=1.0/30;coordinator.observeHands(hands(),now:clock,head:head)}
   check(coordinator.forwardReach==nil,"tracking loss resets continuous recognition window")
   for _ in 0..<20 {clock+=1.0/30;coordinator.observeHands(hands(),now:clock,head:head)}
   check(coordinator.protocolStage == .recognitionComplete && coordinator.forwardReach?.hand == coordinator.unaffectedHand,"both fresh forward hands capture correct unaffected side")
   flow.affectedSide=side;flow.begin(demo:false)
   check(flow.session.hand==coordinator.affectedHand,"selected affected side survives affected protocol initialization")
  }
  let left=ReachGuidanceBodyReference.make(hand:.left),right=ReachGuidanceBodyReference.make(hand:.right)
  check(left.source.contains("estimated") && right.source.contains("estimated"),"absent shoulder uses explicitly labelled prior")
  let calibrated=ReachGuidanceBodyReference.make(hand:.left,shoulder:[-0.2,-0.3,0.03])
  check(calibrated.source.contains("externally") && calibrated.shoulder == [-0.2,-0.3,0.03],"optional calibrated shoulder is preserved")
  check(ReachGuidanceBodyReference.make(hand:.left,shoulder:[Float.nan,0,0]).source.contains("estimated"),"invalid shoulder cannot poison guide")
  for route in ReachRoute.allCases {
   let a=left.path(for:route,hand:.left),b=right.path(for:route,hand:.right)
   let old=ReachBallPathConfiguration.defaults(for:route)
   check(a.radius > old.radius && abs(a.radius/a.speed-old.radius/old.speed)<0.00001,"wide teaching arc preserves cycle time")
   for i in 0...20 {
    let p=a.position(route:route,hand:.left,progress:Double(i)/20),q=b.position(route:route,hand:.right,progress:Double(i)/20)
    check(simd_distance(p,[-q.x,q.y,q.z])<0.00001,"left/right anatomical guide mirror")
    check(p.z<0 && p.allFinite,"guide stays ahead of the frozen head frame")
   }
  }
  let fixed=ReachSession();fixed.usesBodyReferencedGuidance=true;fixed.prepare(demo:false);fixed.spaceIsOpen=true;fixed.confirmRecognitionReference(head)
  check(fixed.isHandPlacedTowardsBall([0,1.1,-0.25],head:[0,1.35,0]),"limited forward hand need not reach wide cue endpoint")
  let before=fixed.ballPosition
  var moved=head;moved.columns.3.x+=0.3
  fixed.tick(now:500,dt:1.0/30,palm:[0.12,1.1,-0.45],device:moved,environment:.demoClear,trackingState:good)
  check(fixed.ballPosition==before,"live head movement cannot drag calibrated guide")
  print("HAND PLACEMENT CHECKS:",count)
 }
}
