import Foundation
import simd
import ReachGuidanceNative
@main struct ReachCheckFlowChecks {
 @MainActor static func main() {
  var checks=0
  func check(_ value:Bool,_ label:String){precondition(value,label);checks+=1;print("PASS",label)}
  let flow = RC_ReachCreateFlow()!
  defer { RC_ReachDestroyFlow(flow) }
  var captures = 0
  for sample in 0...40 { captures += Int(RC_ReachObserveHold(flow, Double(sample)/30, 0, 0, 0)) }
  check(captures == 1, "one continuous hold emits exactly one recognition event")
  check(RC_ReachFinishCheck(flow, 0, 1, 0) == -1 && RC_ReachBeginTravel(flow, 0, 0) == 0,
        "neither an old completion tick nor unfinished direction speech can advance a recognized plane")
  check(RC_ReachBeginTravel(flow, 0, 1) == 1 && RC_ReachBeginTravel(flow, 0, 1) == 0,
        "duplicate direction acknowledgements start measuring once")
  check(RC_ReachFinishManually(flow) == 1 && RC_ReachFinishManually(flow) == 0 &&
        RC_ReachFinishCheck(flow, 0, 0.05, 0.05) == 1 && RC_ReachFinishCheck(flow, 0, 1, 0) == -1,
        "manual completion and repeated confirmation ticks publish the next plane once")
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
  // A single observed qualifying palm fixes each start; the guide uses its own clock.
  let rom = ReachSession()
  rom.usesBallGuidance = true
  rom.usesHeadFixedROM = true
  rom.usesHandPlacementPreparation = true
  rom.observesBallStartBeforePlacement = true
  rom.startHoldBeforeFixingSeconds = ReachSession.guidedHoldSeconds
  rom.usesSpatialCheckFeedback = true
  rom.checkFeedbackSeconds = 0.9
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
  func observeWristReference(_ point: SIMD3<Float>) {
    let direct = centered
    centered.positionSource = "wristReferencedPalm"
    centered.positionEstimated = true
    centered.wristTracked = true
    centered.trackedKnuckleCount = 0
    observe(point)
    centered = direct
  }
  observe(nil, count: 30, environment: EnvironmentSnapshot(isRunning: false, surfaces: []))
  check(rom.phase == .checking, "test cold start has a frozen frame without a second palm/space scan")
  var completedCue = -1
  rom.narrationFinished = { $0 <= completedCue }
  rom.requestSpatialGuidance()
  check(rom.phase == .calibrating, "initial following prompt progresses on speech and head tracking without a hand")
  var previousGuideEndpoint: SIMD3<Float>?
  var lowRateIDs = Set<String>()
  for route in ReachRoute.allCases {
    check(rom.currentRoute == route, "production order")
    let stage = rom.routeIndex
    centered.positionSource = stage == 2 ? "wrist" : "trackedPalmCenter"
    centered.trackedKnuckleCount = stage == 2 ? 0 : 1
    centered.wristTracked = stage == 2
    let waitingPosition = rom.ballPosition
    if let previousGuideEndpoint { check(simd_distance(waitingPosition, previousGuideEndpoint) < 0.01, "next approach begins smoothly at the previous endpoint") }
    if stage == 0 {
      observe(nil, count: 90)
      check(rom.ballPosition == waitingPosition && rom.ballStartObservationElapsed == 0, "opening narration precedes first approach")
      completedCue = ReachCueIndex.opening
    }
    let beforeEnd = Int((2.3 - rom.ballStartObservationElapsed) * 30)
    observe(nil, count: beforeEnd)
    check(rom.isObservingBallStart && rom.ballPosition != waitingPosition, "next guide reaches its start without waiting on the next hand prompt")
    while rom.isObservingBallStart { observe(home) }
    check(rom.movementStartWorld == nil, "a visible hand during the approach cannot fix a start")
    let heldOverPacket = time
    observe(home, source: heldOverPacket)
    check(rom.movementStartWorld == nil, "a fresh but replayed approach frame cannot auto-start this plane")
    observe(home, count: 30)
    check(rom.movementStartWorld == nil, "a 0.97-second hold during speech is still incomplete")
    observe(nil, source: time) // the invalid frame can repeat the last optical timestamp
    observe(home, count: 29)
    check(rom.movementStartWorld == nil, "tracking loss immediately before one second restarts the hold")
    observe(nil, count: 47)
    check(ReachVisualizationState.shared.frame(session:rom).spatialProgress?.instruction == ReachGuidanceCopy.preparation,
          "missing palm retains the original hand instruction on all three planes")
    var blockedSurface = matrix_identity_float4x4
    blockedSurface.columns.3 = SIMD4(home.x,home.y - 0.04,home.z,1)
    let blockedStart = EnvironmentSnapshot(isRunning:true, surfaces:[DetectedSurface(kind:"table",worldFromSurface:blockedSurface,width:1,depth:1)])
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
      if route == .frontalArc {
        let elevated = SIMD3<Float>(side.sign * 0.39, 1.35, -0.12)
        check(rom.isHandPlacedTowardsBall(elevated, head: [0,1.35,0]), "elevated frontal reach counts real height as well as horizontal extension on both sides")
      }
      check(rom.isHandPlacedTowardsBall(reaching, head: [0, 1.35, 0]), "a limited reach towards the low or lateral cue qualifies on either side")
    }
    rom.hand = selectedHand
    observe([0.15, 1.24, -0.18], count: 75)
    observe([0.15, 0.85, -0.10], count: 75)
    check(rom.movementStartWorld == nil && rom.progressForSpatialBackdrop == 0, "visible folded arms and low resting palms cannot set the start")
    let lateral = SIMD3<Float>(0.65, 1.3, -0.08)
    if route != .sagittalArc {
      check(!ReachSession.isHandVisible(lateral, from: head) &&
            rom.isHandPlacedTowardsBall(lateral, head: [0,1.35,0]),
            "a genuine side reach remains eligible beyond the front-facing camera cone")
    }
    observe([-0.45, 1.24, 0.04])
    check(rom.movementStartWorld == nil, "a hand reaching away from the ball cannot set the start")
    if route == .sagittalArc {
      observe([0.18, 1.75, -0.08])
      check(rom.movementStartWorld == nil, "an upward-only gesture does not point toward the low sagittal ball")
    }
    observe(nil, count: 12)
    observe(home, source: time - 0.16)
    check(rom.movementStartWorld == nil, "a stale palm cannot start a plane")
    let recognized: SIMD3<Float>
    if stage == 0 {
      let beforeCrossing = SIMD3<Float>(0.23, 1.13, -0.27)
      let crossing = SIMD3<Float>(0.23, 1.13, -0.305)
      recognized = [0.30, 1.13, -0.27]
      observe(beforeCrossing)
      observe(crossing)
      check(rom.isHandPlacedTowardsBall(crossing, head: [0, 1.35, 0]) && rom.movementStartWorld == nil,
            "a rapid transverse swipe through an otherwise eligible pose cannot fix the start")
      observe(nil)
      observe(beforeCrossing)
    } else { recognized = home }
    observeWristReference(recognized)
    check(rom.movementStartWorld == nil, "an estimated wrist-based palm at the correct target cannot set the start")
    let unmapped = EnvironmentSnapshot(isRunning: false, surfaces: [])
    let startEnvironment = stage == 0 ? blockedStart : unmapped
    observe(recognized, count: 17, environment: startEnvironment)
    check(rom.movementStartWorld == nil, "a partial hold never fixes the start")
    observeWristReference(recognized)
    observe(recognized, count: 16, environment: startEnvironment)
    check(rom.movementStartWorld == nil, "wrist-only evidence interrupts the optical hold")
    observe(nil)
    observe(recognized, environment: startEnvironment)
    let frozenSource = time
    observe(recognized, count: 38, source: frozenSource, environment: startEnvironment)
    check(rom.movementStartWorld == nil, "polling one old hand packet cannot complete the hold")
    observe(recognized, count: 30, environment: startEnvironment)
    check(rom.movementStartWorld == nil, "less than a second of fresh reach after a gap does not advance")
    observe(recognized, count: 2, environment: startEnvironment)
    check(rom.movementStartWorld == recognized && rom.showsStartRecognitionCheck && completedCue < ReachCueIndex.preparation(stage),
          "a full second of fresh directional palms fixes the start while preparation speech is still playing")
    let checked = ReachVisualizationState.shared.frame(session: rom).spatialProgress
    check(checked?.state == "startRecognized" && checked?.feedbackKind == "recognition" && checked?.feedbackID.isEmpty == false,
          "the check and confirmation chime are published in the same snapshot")
    let positionBeforeSpeech = rom.ballPosition
    let observationsBeforeSpeech = rom.rawObservations.count
    observe(nil, count: 120)
    check(rom.phase == .movementPreview && rom.movementStartWorld == recognized && rom.ballPosition == positionBeforeSpeech,
          "a hand that disappears after the recognition check retains its recognized start")
    observe(nil, count: 120)
    let spoken = ReachVisualizationState.shared.frame(session: rom).spatialProgress
    check(rom.phase == .movementPreview && rom.ballPosition == positionBeforeSpeech && rom.rawObservations.count == observationsBeforeSpeech &&
          spoken?.state == "movementInstruction" && spoken?.instruction == ReachGuidanceCopy.movement(route),
          "each plane speaks its direction before either guide travel or recording")
    completedCue = ReachCueIndex.movement(stage)
    observe(recognized, count: 3, environment: unmapped)
    check(rom.phase == .measuring && rom.feedbackKind == "recognition" && rom.feedbackID == checked?.feedbackID,
          "finished movement narration releases the ball without waiting for a plane scan")
    let fixed = rom.movementStartWorld!
    var tableTransform = matrix_identity_float4x4
    tableTransform.columns.3 = SIMD4(fixed.x, fixed.y - 0.05, fixed.z, 1)
    let nearTable = EnvironmentSnapshot(isRunning: true, surfaces: [
      DetectedSurface(kind: "table", worldFromSurface: tableTransform, width: 0.8, depth: 0.8)
    ])
    let beforeTable = rom.ballGuidance.progress
    observe(fixed, count: 15, environment: nearTable)
    let nearSurfacePoints = rom.rawObservations.suffix(15).filter { $0.inclusion == "observed" }
    check(rom.ballGuidance.progress > beforeTable && nearSurfacePoints.count >= 14 &&
          rom.samples.last?.environmentConflict == false, "tracked palm positions beside a table contribute to ROM")
    let nearTrail = ReachVisualizationState.shared.frame(session:rom).trail
    check(nearTrail.count >= nearSurfacePoints.count, "accepted surface positions are visible in the trail")
    let beforeLoss = rom.ballGuidance.progress
    observe(nil, count: 15, environment: nearTable)
    check(rom.ballGuidance.progress > beforeLoss && rom.rawObservations.last?.position == nil &&
          rom.rawObservations.last?.inclusion == "excluded", "losing the hand during a plane conflict cannot strand the guide or add observed data")
    let beforePlaneLoss = rom.ballGuidance.progress
    observe(fixed, count: 15, environment: EnvironmentSnapshot(isRunning: true, surfaces: []))
    check(rom.ballGuidance.progress > beforePlaneLoss && rom.rawObservations.last?.inclusion == "observed",
          "a missing plane map cannot hide a real tracked palm or freeze the moving guide")
    if stage == 0 {
      for step in 1...24 { observeWristReference(fixed + [Float(step) * 0.01, 0, 0]) }
      check(rom.rawObservations.last?.reason == "wristReferencedPalm" &&
            rom.rawObservations.last?.inclusion == "excluded" &&
            rom.rawObservations.last?.boundaryContext?.excursionConfirmed == false,
            "a real wrist can describe the in-motion path without establishing an actual palm excursion")
      for step in (0..<24).reversed() { observeWristReference(fixed + [Float(step) * 0.01, 0, 0]) }
      observe(fixed)
    }
    let observationsBeforeInvalid = rom.rawObservations.count
    let confirmedState = centered
    observe(fixed, source: time, environment: nearTable) // repeat the last native packet
    observe(fixed, source: time - 0.5, environment: nearTable)
    centered.trackedKnuckleCount = 0
    centered.wristTracked = false
    observe(fixed, environment: nearTable)
    centered = confirmedState; centered.positionEstimated = true
    observe(fixed, environment: nearTable)
    centered = confirmedState; centered.providerRunning = nil
    observe(fixed, environment: nearTable)
    centered = confirmedState
    check(rom.rawObservations.dropFirst(observationsBeforeInvalid).allSatisfy { $0.inclusion == "excluded" },
          "unconfirmed joints, estimated poses, unknown provider, stale and duplicate packets never enter the surface trace")
    if stage == 0 {
      // A participant can swing out and back too early, then sit at the start.
      for step in 0...30 { observe(fixed + [Float(step) / 30 * 0.24, 0, 0]) }
      for step in 0...30 { observe(fixed + [Float(30 - step) / 30 * 0.24, 0, 0]) }
      check(!rom.showsMovementCompletionCheck && !rom.isGuidingReturn, "an outbound crossing cannot finish the plane")
    }
    while rom.ballGuidance.elapsed < 8.0 { observe(fixed) }
    check(!rom.showsReturnReminder, "far-end dwell never issues a return reminder")
    let guideWait = ReachBallPathConfiguration.guidedReturnStart
    observe(fixed, count: Int(ceil((guideWait - rom.ballGuidance.elapsed) * 30)) + 4)
    check(rom.isGuidingReturn && !rom.showsMovementCompletionCheck, "a stationary hand never completes when the guide turns or finishes")
    check(ReachVisualizationState.shared.frame(session: rom).spatialProgress?.instruction == ReachGuidanceCopy.movement(route),
          "the inbound guide keeps the same movement instruction")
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
    let marker = ReachVisualizationState.shared.frame(session: rom)
    check(marker.showStartMarker && abs(marker.radius - 0.045) < 0.00001 && abs(radius - 0.10) < 0.00001,
          "visible nine-centimetre sphere retains its size with an independent ten-centimetre completion radius")
    let outside = fixed + [radius + 0.002, 0, 0]
    let inside = fixed + [stage == 1 ? radius : radius - 0.002, 0, 0]
    for step in 1...10 { observe(fixed + [(0.24 * Float(10-step) + (radius + 0.025) * Float(step)) / 10, 0, 0]) }
    check(!rom.showsMovementCompletionCheck, "an actual excursion still outside the return region waits")
    let newest = time
    let beforeStale = rom.rawObservations.count
    observe(inside, source: newest - 0.02)
    observe(inside, source: newest)
    check(rom.rawObservations.count == beforeStale + 1 && rom.rawObservations.last?.inclusion == "excluded" && !rom.showsMovementCompletionCheck,
          "reordered packets and duplicate polls cannot confirm re-entry")
    observe(outside)
    observe(nil, count: 12)
    check(!rom.showsMovementCompletionCheck, "loss after a supported excursion is not evidence of return")
    if stage > 0 {
      while rom.ballGuidance.elapsed < rom.ballConfiguration.duration + 2.94 { observe(nil) }
      check(rom.ballGuidance.progress == 1 && !rom.showsReturnReminder, "guide is stopped and still silent just before the three-second deadline")
    }
    if stage == 2 {
      observe(nil, count: 3)
      let reminder = ReachVisualizationState.shared.frame(session: rom).spatialProgress
      check(rom.showsReturnReminder && reminder?.instruction == ReachGuidanceCopy.returnReminder &&
            reminder?.remindsReturn == true, "even with no tracked hand the stopped guide requests one return cue")
    } else { check(!rom.showsReturnReminder, "early valid returns need no reminder") }
    if stage != 1 {
      observeWristReference(inside)
      check(!rom.showsMovementCompletionCheck && rom.rawObservations.last?.reason == "wristReferencedPalm",
            "wrist-based estimates inside the return sphere cannot finish a plane")
    }
    var lookingUp = simd_float4x4(simd_quatf(angle: .pi / 2, axis: [1, 0, 0]))
    lookingUp.columns.3 = head.columns.3
    check(!ReachSession.isHandVisible(inside, from: lookingUp), "fixture looks upward and the measured return is outside the old camera cone")
    time += 1.0 / 30
    rom.tick(now: time, dt: 1.0/30, palm: inside, device: lookingUp, environment: nearTable,
             trackingState: centered, sourceTime: time)
    check(rom.showsMovementCompletionCheck && rom.rawObservations.last?.inclusion == "observed" &&
          rom.rawObservations.last?.boundaryContext?.returnObserved == true, "first eligible observed return completes immediately")
    check(!rom.showsReturnReminder, "a completed return clears the reminder immediately")
    previousGuideEndpoint = rom.ballPosition
    observe(nil, count: Int(ceil(rom.checkFeedbackSeconds * 30)) + 2)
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
  // The persisted workspace supplies the allowed endpoint IDs. Only a brief hand-only gap
  // contributes its endpoint chord to the final result; long gaps have no path or duration credit.
  var sparse = raw
  func sample(_ seq: Int, _ timestamp: Double, _ x: Float?) -> ReachRawObservation {
    var row = rom.rawObservations.first { $0.inclusion == "observed" }!
    row.id = "right-\(seq)"; row.sequence = seq; row.segmentID = seq; row.time = timestamp
    row.sourceTime = timestamp; row.route = .horizontalSweep; row.position = x.map { Position3D([$0, 0.2, -0.5]) }
    row.inclusion = x == nil ? "excluded" : "observed"; row.reason = x == nil ? "knuckleNotTracked" : "valid"
    return row
  }
  sparse.arms[0].observations = [sample(0,0,0), sample(1,0.04,nil), sample(2,0.30,0.1),
                                 sample(3,0.34,nil), sample(4,1.00,0.2)]
  let sparseWorkspace = try! ReachWorkspaceBuilder.build(sparse)
  let sparseResult = ROMCalibrationResult.from(record:sparse, result:sparseWorkspace)!.captures[0]
  check(sparseResult.samples.map(\.startsNewSegment) == [true,false,true] &&
        abs(sparseResult.summary.duration - 0.30) < 0.0001 &&
        abs(sparseResult.summary.pathLengthMeters - 0.10) < 0.0001,
        "final ROM credits the bounded endpoint chord without adding samples or spanning long omissions")
  var wristRow = sample(1,0.1,0.06)
  wristRow.inclusion = "excluded"; wristRow.reason = "wristReferencedPalm"; wristRow.jointMethod = wristRow.reason
  wristRow.tracking.positionSource = wristRow.jointMethod; wristRow.tracking.positionEstimated = true
  wristRow.tracking.trackedKnuckleCount = 0; wristRow.tracking.wristTracked = true
  sparse.arms[0].observations[1] = wristRow
  try! ReachWorkspaceIO.validate(sparse)
  let withWrist = try! ReachWorkspaceBuilder.build(sparse)
  let wristCapture = ROMCalibrationResult.from(record:sparse, result:withWrist)!.captures[0]
  check(withWrist.affectedArm?.workspace?.points.count == 3 && wristCapture.samples.count == 4 &&
        !wristCapture.samples[1].startsNewSegment && abs(wristCapture.samples[1].localPalmCenter.x-0.06) < 0.001,
        "calibrated tracked wrist enters final ROM while direct optical evidence stays separate")
  check(ReachPalmPathResult(record: sparse, result: withWrist)?.paths[0].points.count == 4,
        "world result includes the same calibrated wrist evidence as ROM")
  var measured = raw
  let starts: [SIMD3<Float>] = [[-0.19,-0.19,-0.4],[0.26,-0.24,-0.43],[0.16,-0.31,-0.50]]
  let ends: [SIMD3<Float>] = [[0.33,-0.11,-0.52],[-0.08,0.14,-0.37],[0.2,-0.02,-0.18]]
  var pathRows: [ReachRawObservation] = []
  for (index, route) in ReachRoute.allCases.enumerated() {
    for k in 0...24 {
        var row = sample(index * 25 + k, Double(index * 25 + k)/30, 0)
        row.route = route; row.segmentID = index
        var point = starts[index] + (ends[index] - starts[index]) * Float(k)/24
        let fraction = Float(k)/24
        if index == 0 { point.y -= 0.055 * sin(.pi * fraction) }
        if index == 1 {
            point.x = 0.26 * cos(.pi * fraction)
            point.y = starts[index].y + 0.38 * sin(.pi * fraction)
        }
        if route == .sagittalArc {
            // A low point after the start must remain visible below the height ruler.
            point.y -= 0.18 * sin(.pi * fraction)
        }
        // The first captured movement sample need not equal the fixed start after narration.
        if index > 0 && k == 0 { point.y += 0.04 }
        row.position = Position3D(point)
        row.boundaryContext?.startPosition = Position3D(starts[index])
        pathRows.append(row)
    }
  }
  measured.arms[0].observations = pathRows
  let measuredWorkspace = try! ReachWorkspaceBuilder.build(measured)
  let review = ReachPalmPathResult(record:measured, result:measuredWorkspace)!
  check(review.paths.map(\.centimeters) == [52,38,29], "width is the x extent and heights start at each captured palm, not 3D endpoint distances")
  check(review.paths[0].firstMark?.vector == starts[0] && review.paths[1].firstMark?.vector == starts[1] &&
        review.paths.allSatisfy { $0.hasDimension && $0.points.count == $0.strokes.count }, "ruler endpoints and continuity belong to the selected plane")
  let forward = review.paths[2]
  let lowestY = forward.points.map(\.y).min()!
  check(lowestY < starts[2].y - 0.04 && forward.firstMark?.vector == starts[2] &&
        abs(forward.secondMark!.y - ends[2].y) < 0.00001 && forward.centimeters == 29,
        "forward height uses the fixed start and peak even when a later point falls more than 4 cm below the start")
  let missing = ReachPalmPathResult(record:sparse, result:withWrist)!
  check(missing.paths[1].centimeters == nil && !missing.paths[1].hasDimension, "no evidence leaves the measurement unavailable")
  var otherEpoch = measuredWorkspace
  otherEpoch.frame?.worldEpochID = "different"
  check(ReachPalmPathResult(record:measured, result:otherEpoch) == nil, "a mismatched world frame cannot be displayed")
  if let output = ProcessInfo.processInfo.environment["REACH_RESULT_QA_JSON"] {
      try! JSONEncoder().encode(review).write(to: URL(fileURLWithPath:output))
  }
  sparse.arms[0].observations[1].tracking.wristTracked = false
  check((try? ReachWorkspaceIO.validate(sparse)) == nil &&
        ROMCalibrationResult.from(record:sparse,result:withWrist)!.captures[0].samples.count == 3,
        "a wrist estimate without a tracked wrist cannot enter stored or final ROM")
  print("CHECK FLOW PASS:",checks)
 }
}
