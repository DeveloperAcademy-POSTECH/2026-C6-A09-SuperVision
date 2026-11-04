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
  rom.startHoldBeforeFixingSeconds = ReachSession.guidedHoldSeconds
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
  func observe(_ point: SIMD3<Float>?, count: Int = 1, source: Double? = nil, environment: EnvironmentSnapshot = .demoClear) {
    for _ in 0..<count {
      time += 1.0/30
      rom.tick(now: time, dt: 1.0/30, palm: point, device: head, environment: environment,
               trackingState: point == nil ? HandTrackingState(handTracked: false) : centered,
               sourceTime: source ?? time)
    }
  }
  observe(home, count: 300)
  var completedCue = -1
  rom.narrationFinished = { $0 <= completedCue }
  rom.requestSpatialGuidance()
  var previousGuideEndpoint: SIMD3<Float>?
  var lowRateIDs = Set<String>()
  for route in ReachRoute.allCases {
    check(rom.currentRoute == route, "production order")
    let stage = rom.routeIndex
    let waitingPosition = rom.ballPosition
    if let previousGuideEndpoint { check(waitingPosition == previousGuideEndpoint, "no position jump during the next spoken approach") }
    observe(nil, count: 90)
    check(rom.ballPosition == waitingPosition && rom.ballStartObservationElapsed == 0,
          "approach stays still throughout its spoken cue")
    completedCue = ReachCueIndex.approach(stage)
    observe(nil, count: 72)
    check(rom.isObservingBallStart && rom.ballPosition != waitingPosition, "0.8x approach is still moving after 2.4s")
    observe(nil, count: 5)
    check(!rom.isObservingBallStart, "approach has finished at 2.5s")
    for _ in 0..<60 {
      time += 1.0/30
      rom.tick(now:time,dt:1.0/30,palm:home,device:head,environment:.demoClear,trackingState:good,sourceTime:time)
    }
    check(rom.movementStartWorld == nil, "legacy single/midpoint source cannot enter new production captures")
    let selectedHand = rom.hand
    for side in AffectedHand.allCases {
      rom.hand = side
      let isLowCue = route == .sagittalArc
      var facing = simd_float4x4(simd_quatf(angle: isLowCue ? 0 : -side.sign * .pi / 3, axis: [0, 1, 0]))
      facing.columns.3 = head.columns.3
      time += 1.0/30
      rom.tick(now: time, dt: 1.0/30, palm: nil, device: facing, environment: .demoClear, sourceTime: time)
      let reaching = isLowCue ? SIMD3<Float>(side.sign * 0.17, 1.05, -0.36) : [side.sign * 0.50, 1.15, -0.09]
      check(rom.isHandPlacedTowardsBall(reaching, head: [0, 1.35, 0]), "a limited reach towards the low or lateral cue qualifies on either side")
    }
    rom.hand = selectedHand
    observe([0.15, 1.24, -0.18], count: 75)
    observe([0.15, 0.91, -0.50], count: 75)
    check(rom.movementStartWorld == nil && rom.progressForSpatialBackdrop == 0, "visible folded arms and low resting palms cannot fill the start hold")
    observe([0.65, 1.3, -0.08], count: 60)
    check(rom.movementStartWorld == nil, "outside head view cannot set the start")
    observe(nil, count: 12)
    observe(home, count: 6)
    for t in 0..<90 { observe(home + [0.16 * sin(Float(t) * 0.22), 0, 0]) }
    check(rom.movementStartWorld == nil, "a repeated fast swing inside the 18cm radius cannot set the start")
    observe(nil, count: 12)
    // Small successive steps separate ordinary drift from a sudden sensor jump.
    observe(home, count: 12)
    for step in 1...34 { observe(home + [Float(step) * 0.005, 0, 0]) }
    check(rom.progressForSpatialBackdrop > 0.70, "17cm of gradual start drift preserves the hold")
    observe(home + [0.185, 0, 0])
    check(rom.progressForSpatialBackdrop == 0, "start drift beyond 18cm starts a new hold")
    observe(nil, count: 12)
    observe(home, count: 25)
    let held = rom.progressForSpatialBackdrop
    observe(nil, count: 4)
    check(held > 0.3 && abs(rom.progressForSpatialBackdrop - held) < 0.001, "short loss freezes the start gauge")
    observe(home, count: 12)
    check(rom.phase == .calibrating, "missing start time is not counted")
    observe(home, count: 24)
    check(rom.phase == .calibrating && rom.progressForSpatialBackdrop > 0.95, "start stays pending just before two observed seconds")
    observe(home, count: 3)
    check(rom.showsStartRecognitionCheck, "two observed seconds lock the start")
    observe(home, count: 22)
    let preparedPosition = rom.ballPosition
    let samplesBeforeSpeech = rom.rawObservations.count
    observe(home, count: 300)
    check(rom.isAnnouncingMovement && rom.ballPosition == preparedPosition &&
          rom.rawObservations.count == samplesBeforeSpeech &&
          ReachVisualizationState.shared.frame(session: rom).spatialProgress?.state == "movementInstruction",
          "long or queued narration leaves the red guide still and starts no recording")
    completedCue = ReachCueIndex.movement(stage)
    observe(home, count: 2)
    check(rom.phase == .measuring, "finished movement cue releases recording without another button")
    let fixed = rom.movementStartWorld!
    var tableTransform = matrix_identity_float4x4
    tableTransform.columns.3 = SIMD4(fixed.x, fixed.y - 0.05, fixed.z, 1)
    let nearTable = EnvironmentSnapshot(isRunning: true, surfaces: [
      DetectedSurface(kind: "table", worldFromSurface: tableTransform, width: 0.8, depth: 0.8)
    ])
    let beforeTable = rom.ballGuidance.progress
    observe(fixed, count: 15, environment: nearTable)
    check(rom.ballGuidance.progress > beforeTable && rom.rawObservations.last?.reason == "environmentConflict" &&
          rom.rawObservations.last?.inclusion == "excluded", "guide moves while palm samples 5cm above a table are excluded")
    let beforeLoss = rom.ballGuidance.progress
    observe(nil, count: 15, environment: nearTable)
    check(rom.ballGuidance.progress > beforeLoss && rom.rawObservations.last?.position == nil &&
          rom.rawObservations.last?.inclusion == "excluded", "losing the hand during a plane conflict cannot strand the guide or add observed data")
    let beforePlaneLoss = rom.ballGuidance.progress
    observe(fixed, count: 15, environment: EnvironmentSnapshot(isRunning: true, surfaces: []))
    check(rom.ballGuidance.progress == beforePlaneLoss && rom.rawObservations.last?.inclusion == "excluded",
          "losing all surrounding surfaces still pauses the guide and excludes the samples")
    if stage == 0 {
      // A participant can swing out and back too early, then sit at the start.
      for step in 0...30 { observe(fixed + [Float(step) / 30 * 0.24, 0, 0]) }
      for step in 0...30 { observe(fixed + [Float(30 - step) / 30 * 0.24, 0, 0]) }
      check(!rom.showsMovementCompletionCheck && !rom.isGuidingReturn, "an outbound crossing cannot finish the plane")
    }
    let guideWait = stage == 2 ? rom.ballConfiguration.duration : ReachBallPathConfiguration.guidedReturnStart
    observe(fixed, count: Int(ceil((guideWait - rom.ballGuidance.elapsed) * 30)) + 4)
    check(rom.isGuidingReturn && !rom.showsMovementCompletionCheck, "a stationary hand never completes when the guide turns or finishes")
    check(ReachVisualizationState.shared.frame(session: rom).spatialProgress?.instruction == ReachGuidanceCopy.returning,
          "the inbound guide prompts a return without a dwell")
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
    let radius = rom.movementReturnRadius
    let outside = fixed + [radius + 0.025, 0, 0]
    let inside = fixed + [radius - 0.01, 0, 0]
    for step in 1...10 { observe(fixed + [(0.24 * Float(10-step) + (radius + 0.025) * Float(step)) / 10, 0, 0]) }
    check(!rom.showsMovementCompletionCheck, "an actual excursion still outside the return region waits")
    let newest = time
    let beforeStale = rom.rawObservations.count
    observe(inside, source: newest - 0.02)
    observe(inside, source: newest)
    check(rom.rawObservations.count == beforeStale + 1 && rom.rawObservations.last?.inclusion == "excluded" && !rom.showsMovementCompletionCheck,
          "reordered packets and duplicate polls cannot confirm re-entry")
    observe(outside)
    observe(inside, environment: nearTable)
    check(rom.rawObservations.last?.reason == "environmentConflict" && !rom.showsMovementCompletionCheck,
          "a return near a detected surface cannot mark the plane complete")
    observe(nil, count: 12)
    check(!rom.showsMovementCompletionCheck, "loss after a supported excursion is not evidence of return")
    if stage < 2 { check(rom.ballGuidance.progress < 1, "the real hand can return before the guide finishes") }
    else { check(rom.ballGuidance.progress == 1, "a guide already at its endpoint still waits for the real hand") }
    observe(inside)
    check(rom.showsMovementCompletionCheck && rom.rawObservations.last?.inclusion == "observed" &&
          rom.rawObservations.last?.boundaryContext?.returnObserved == true, "first eligible observed return completes immediately")
    previousGuideEndpoint = rom.ballPosition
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
