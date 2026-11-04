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
  // The product uses actual observations for both holds and a separate guide clock.
  let rom = ReachSession()
  rom.usesBallGuidance = true
  rom.usesHeadFixedROM = true
  rom.usesHandPlacementPreparation = true
  rom.observesBallStartBeforePlacement = true
  rom.startHoldBeforeFixingSeconds = 1.5
  rom.usesSpatialCheckFeedback = true
  rom.checkFeedbackSeconds = 0.7
  rom.prepare(demo: false)
  rom.spaceIsOpen = true
  rom.confirmRecognitionReference(head)
  let home = SIMD3<Float>(0.24, 1.24, -0.42)
  var centered = good
  centered.wristTracked = false
  centered.middleFingerKnuckleTracked = false
  centered.positionSource = "trackedPalmCenter"
  centered.trackedKnuckleCount = 2
  centered.positionEstimated = false
  var time = 3000.0
  func observe(_ point: SIMD3<Float>?, count: Int = 1, source: Double? = nil) {
    for _ in 0..<count {
      time += 1.0/30
      rom.tick(now: time, dt: 1.0/30, palm: point, device: head, environment: .demoClear,
               trackingState: point == nil ? HandTrackingState(handTracked: false) : centered,
               sourceTime: source ?? time)
    }
  }
  observe(home, count: 300)
  rom.requestSpatialGuidance()
  var lowRateIDs = Set<String>()
  for route in ReachRoute.allCases {
    check(rom.currentRoute == route, "production order")
    observe(nil, count: 65)
    for _ in 0..<60 {
      time += 1.0/30
      rom.tick(now:time,dt:1.0/30,palm:home,device:head,environment:.demoClear,trackingState:good,sourceTime:time)
    }
    check(rom.movementStartWorld == nil, "legacy single/midpoint source cannot enter new production captures")
    observe([0.65, 1.3, -0.08], count: 60)
    check(rom.movementStartWorld == nil, "outside head view cannot set the start")
    for t in 0..<90 { observe(home + [0.16 * sin(Float(t) * 0.22), 0, 0]) }
    check(rom.movementStartWorld == nil, "a passing swing cannot set the start")
    observe(nil, count: 12)
    observe(home, count: 25)
    let held = rom.progressForSpatialBackdrop
    observe(nil, count: 4)
    check(held > 0.3 && abs(rom.progressForSpatialBackdrop - held) < 0.001, "short loss freezes the start gauge")
    observe(home, count: 12)
    check(rom.phase == .calibrating, "missing start time is not counted")
    observe(home, count: 45)
    check(rom.phase == .measuring, "stable visible palm opens recording without another button")
    let fixed = rom.movementStartWorld!
    let before = rom.ballGuidance.progress
    observe(nil, count: 25)
    check(rom.ballGuidance.progress > before && rom.rawObservations.last?.inclusion == "excluded", "lost palm does not stop guide or add observed data")
    observe(fixed, count: 410)
    check(rom.isAwaitingReturnHold && !rom.showsMovementCompletionCheck && rom.progressForSpatialBackdrop == 0, "guide alone never completes a stationary hand")
    let startIndex = rom.rawObservations.count
    let qualityIndex = rom.trackingFrames.count
    let lost = rom.missingTrackingSeconds
    for t in 0...30 {
      let point = fixed + SIMD3<Float>(Float(t) / 30 * 0.24, 0, 0)
      observe(point)
      observe(point, source: time) // 15 Hz hands, 30 Hz polling
    }
    let segment = rom.rawObservations.suffix(from: startIndex)
    check(segment.count == 31 && segment.allSatisfy { $0.inclusion == "observed" } &&
          Set(segment.map(\.segmentID)).count == 1, "fresh duplicate polls preserve a continuous observed segment")
    check(rom.trackingFrames.count - qualityIndex == 31 && rom.missingTrackingSeconds == lost,
          "fresh duplicates do not report false loss")
    lowRateIDs.formUnion(segment.map(\.id))
    for t in 0...30 { observe(fixed + [Float(30-t) / 30 * 0.24, 0, 0]) }
    let newest = time
    let beforeStale = rom.rawObservations.count
    observe(fixed, source: newest - 0.02)
    observe(fixed, source: newest)
    check(rom.rawObservations.count == beforeStale + 1 && rom.rawObservations.last?.inclusion == "excluded",
          "reordered packets are excluded and cannot rewind the watermark")
    time += 1.0/30
    rom.tick(now:time,dt:1.0/30,palm:nil,device:head,environment:.demoClear,trackingState:HandTrackingState())
    let afterLoss = rom.rawObservations.count
    let heldAcrossLoss = rom.progressForSpatialBackdrop
    observe(fixed, source: newest)
    check(rom.rawObservations.count == afterLoss && rom.progressForSpatialBackdrop == heldAcrossLoss,
          "missing source does not allow the same observation to be replayed")
    observe(fixed, count: 30)
    let gauge = rom.progressForSpatialBackdrop
    let source = time
    observe(fixed, count: 3, source: source)
    check(rom.progressForSpatialBackdrop == gauge, "fresh duplicate polls cannot fill a return hold")
    check(rom.progressForSpatialBackdrop > 0.1 && !rom.showsMovementCompletionCheck, "return uses a fresh three-second hold")
    observe(nil, count: 12)
    check(rom.progressForSpatialBackdrop == 0, "long dropout clears return hold")
    let duplicate = time
    observe(fixed, count: 100, source: duplicate)
    check(!rom.showsMovementCompletionCheck && rom.progressForSpatialBackdrop == 0, "replayed source cannot satisfy return")
    observe(fixed, count: 70)
    check(!rom.showsMovementCompletionCheck, "return must last three seconds")
    for _ in 0..<65 { observe(fixed); if rom.showsMovementCompletionCheck { break } }
    check(rom.showsMovementCompletionCheck, "fresh observed return completes this plane")
    observe(nil, count: 23)
  }
  check(rom.phase == .completed && rom.report?.completed == true, "all three planes advance to saved results")
  let raw = ReachRawRecord(schemaVersion:2,measurementProtocol:.affectedThreePlaneV1,
                           sessionID:UUID().uuidString,attemptID:UUID().uuidString,affectedSide:.right,
                           createdAt:"2026-11-04T00:00:00Z",updatedAt:"2026-11-04T00:01:00Z",
                           isSynthetic:true,workflowStatus:"completed",
                           frame:rom.measurementFrame(worldEpochID:"qa"),
                           arms:[.init(hand:.right,workflowStatus:"completed",observations:rom.rawObservations,events:[],report:rom.report),
                                 .init(hand:.left,workflowStatus:"notStarted",observations:[],events:[],report:nil)])
  let result = try! ReachWorkspaceBuilder.build(raw)
  let links = result.arms.first { $0.hand == .right }!.workspace!.links
  check(links.contains { $0.supportIDs.allSatisfy { lowRateIDs.contains($0) } }, "lower-rate sensor evidence supports derived workspace links")
  print("CHECK FLOW PASS:",checks)
 }
}
