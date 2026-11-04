import Foundation
import simd
@main struct ReachCheckFlowChecks {
 @MainActor static func main() {
  var checks=0
  func check(_ value:Bool,_ label:String){precondition(value,label);checks+=1;print("PASS",label)}
  let good=HandTrackingState(providerRunning:true,handTracked:true,skeletonAvailable:true,wristTracked:true,middleFingerKnuckleTracked:true)
  var head=matrix_identity_float4x4;head.columns.3=[0,1.35,0,1]
  for hand in AffectedHand.allCases {
   let s=ReachSession(),view=ReachVisualizationState()
   s.hand=hand;s.usesBallGuidance=true;s.usesHandPlacementPreparation=true
   s.observesBallStartBeforePlacement=true;s.startHoldBeforeFixingSeconds=3;s.usesSpatialCheckFeedback=true;s.usesBodyReferencedGuidance=true
   var callbacks=0, finalHadCompletedReport=false
   s.onMovementCompleted = { route in callbacks += 1; if route == .sagittalArc { finalHadCompletedReport = s.report?.completed == true } }
   s.prepare(demo:false);s.spaceIsOpen=true;s.confirmRecognitionReference(head)
   var now=1000.0
   let p=SIMD3<Float>(hand.sign*0.12,1.1,-0.45)
   func tick(_ point:SIMD3<Float>?) {now+=1.0/30;s.tick(now:now,dt:1.0/30,palm:point,device:head,environment:.demoClear,trackingState:point == nil ? HandTrackingState(handTracked:false):good)}
   for _ in 0..<300 {tick(p)}
   check(s.movementStartWorld==nil && !s.spatialGuidanceRequested,"no first-start bypass")
   s.requestSpatialGuidance()
   for route in ReachRoute.allCases {
    check(s.currentRoute==route,"motion order preserved")
    for _ in 0..<300 {tick(p);if s.showsStartRecognitionCheck {break}}
    check(s.showsStartRecognitionCheck && s.phase == .movementPreview,"real-hand dwell exposes start check before measuring")
    let first=view.frame(session:s).spatialProgress!
    check(first.state=="startRecognized" && first.feedbackKind=="startRecognized" && !first.feedbackID.isEmpty,"start check has authoritative one-shot feedback identity")
    check(first.motionProgress==0,"preparation never advances motion progress")
    let raw=s.rawObservations.count
    s.toggleUserPause();for _ in 0..<40 {tick(nil)}
    check(s.phase == .movementPreview && s.rawObservations.count==raw,"pause freezes check without sampling")
    s.toggleUserPause()
    for _ in 0..<120 {tick(p);if s.phase == .measuring {break}}
    check(s.phase == .measuring && s.rawObservations.count==raw,"check ends in actual measurement with no preparation samples")
    for _ in 0..<60 {tick(p)}
    check(s.motionProgress==0,"stationary actual hand never advances progress despite moving guide")
    let start=s.movementStartWorld!,origin=route.roundTripPoint(0,hand:hand)
    var moved=false,lossTested=false
    for i in 0..<300 {
     if s.showsMovementCompletionCheck {break}
     tick(start+(route.roundTripPoint(Float(min(Double(i)/180,1)),hand:hand)-origin)*0.25)
     moved = moved || s.motionProgress>0
     if i==50 {
      let progress=s.motionProgress
      for _ in 0..<4 {tick(nil)}
      check(s.motionProgress==progress && s.phase == .measuring,"missing hand freezes actual-motion progress without completing")
      lossTested=true
     }
     if !s.showsMovementCompletionCheck {check(s.motionProgress<1,"100 percent reserved for actual completion")}
    }
    check(moved && lossTested && s.showsMovementCompletionCheck,"real excursion and return reach completion feedback")
    let done=view.frame(session:s).spatialProgress!
    check(done.state=="movementCompleted" && done.motionProgress==1 && done.stage==ReachRoute.allCases.firstIndex(of:route),"completion shows previous motion check and full bar")
    check(done.feedbackKind=="movementCompleted" && done.feedbackID != first.feedbackID,"completion cue is distinct from start cue")
    let count=s.rawObservations.count
    for _ in 0..<15 {tick(nil)}
    check(s.showsMovementCompletionCheck && s.rawObservations.count==count,"completion check does not collect more hand samples")
    for _ in 0..<20 {tick(nil)}
    if route != .sagittalArc {check(s.phase == .calibrating && s.motionProgress==0,"next motion resets progress without a second button")}
   }
   check(s.phase == .completed && s.report?.completed == true && s.routeObservations.count==3,"final check ends in completed report")
   check(callbacks==3 && finalHadCompletedReport,"one final persistence notification after completed report exists")
   s.prepare(demo:false)
   check(s.feedbackID.isEmpty && s.motionProgress==0 && !s.showsMovementCompletionCheck,"retake clears checks and progress")
  }
  print("CHECK FLOW PASS:",checks)
 }
}
