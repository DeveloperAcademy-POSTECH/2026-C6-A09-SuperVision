import Foundation
import CryptoKit
import simd
import ReachGuidanceNative
@main struct ReachCheckFlowChecks {
 @MainActor static func main() async throws {
  var checks=0
  func check(_ value:Bool,_ label:String){precondition(value,label);checks+=1;print("PASS",label)}
  let flow = RC_ReachCreateFlow()!
  defer { RC_ReachDestroyFlow(flow) }
  var captures = 0
  for sample in 0...40 { captures += Int(RC_ReachObserveHold(flow, Double(sample)/30, 0, 0, 0)) }
  check(captures == 1, "one continuous hold emits exactly one recognition event")
  check(RC_ReachFinishCheck(flow, 1, 0) == 0 && RC_ReachBeginTravel(flow, 0, 0) == 0,
        "neither an old completion tick nor unfinished direction speech can advance a recognized arm")
  check(RC_ReachBeginTravel(flow, 0, 1) == 1 && RC_ReachBeginTravel(flow, 0, 1) == 0,
        "duplicate direction acknowledgements start measuring once")
  check(RC_ReachFinishManually(flow) == 1 && RC_ReachFinishManually(flow) == 0 &&
        RC_ReachFinishCheck(flow, 0.05, 0.05) == 1 && RC_ReachFinishCheck(flow, 1, 0) == 0,
        "manual completion and repeated confirmation ticks publish arm completion once")
  let good=HandTrackingState(providerRunning:true,handTracked:true,skeletonAvailable:true,wristTracked:true,middleFingerKnuckleTracked:true)
  var head=matrix_identity_float4x4;head.columns.3=[0,1.35,0,1]
  // Drive the real bilateral coordinator with fresh samples through the new
  // on-screen sequence. There is no synthetic completion or UI side selection.
  do {
    let database = URL(fileURLWithPath: CommandLine.arguments[1]).appendingPathComponent("bilateral")
    let fixtureFolder = CommandLine.arguments.dropFirst(2).first.map { URL(fileURLWithPath: $0, isDirectory: true) }
    func exportPanel(_ name: String, _ frame: UnityDisplayFrame) throws {
      guard let fixtureFolder, let panel = frame.spatialProgress else { return }
      try FileManager.default.createDirectory(at: fixtureFolder, withIntermediateDirectories: true)
      let encoder = JSONEncoder()
      try encoder.encode(panel).write(to: fixtureFolder.appendingPathComponent(name + ".json"))
      if name == "preparing" {
        try encoder.encode(frame).write(to: fixtureFolder.appendingPathComponent("display.json"))
      }
    }
    let store = ReachWorkspaceStore(root: database)
    let session = ReachSession()
    var completedPreparationAttempt: String?
    var completedMovementAttempt: String?
    var completedRetryAttempt: String?
    session.narrationFinished = { [weak session] cue in
      guard let attempt = session?.presentationAttemptID else { return false }
      return (completedPreparationAttempt == attempt && cue == ReachCueIndex.preparation(0)) ||
             (completedMovementAttempt == attempt && cue == ReachCueIndex.movement(0)) ||
             (completedRetryAttempt == attempt && cue == ReachCueIndex.sweepRetry)
    }
    let measurement = ReachMeasurementCoordinator(session: session, store: store)
    measurement.beginContinuousBilateralRecognition(demo: false)
    let attempt = measurement.record?.attemptID
    check(measurement.record?.measurementProtocol == .bilateralContinuousV1 && measurement.record?.schemaVersion == 4,
          "fresh recognition begins directly with a v4 attempt")
    session.spaceIsOpen = true
    var state = good
    state.positionSource = "trackedPalmCenter"
    state.positionEstimated = false
    state.trackedKnuckleCount = 3
    var now = 2000.0
    for _ in 0...32 {
      now += 1.0/30
      let hands = Dictionary(uniqueKeysWithValues: AffectedHand.allCases.map { hand in
        (hand, ReachHandObservation(position: [hand.sign * 0.12, 1.23, -0.65], time: now, tracking: state))
      })
      measurement.observeHands(hands, now: now, head: head)
    }
    check(measurement.protocolStage == .recognitionComplete && measurement.bilateralReachCaptured,
          "bilateral recognition goes to feedback without a side selection")
    let confirmation = ReachVisualizationState.shared.frame(session: session, includeSpatialProgress: false, previewFirstBall: true)
    check(confirmation.hasGuidanceBall && confirmation.guidanceProgress == 0 && confirmation.spatialProgress?.visible == false &&
          !session.spatialGuidanceRequested && session.rawObservations.isEmpty,
          "the first ball appears during bilateral confirmation before the spatial cue or recording")
    measurement.startContinuousMeasurement()
    check(measurement.record?.attemptID == attempt && measurement.record?.forwardReach == nil && !measurement.hasUnsavedData,
          "recognition keeps the same attempt and creates no legacy recording")
    check(session.hand == .left && session.currentRoute == .continuousSweep && session.measurementRoutes.count == 1,
          "left hand starts with exactly one continuous motion")
    let firstFrame = ReachVisualizationState.shared.frame(session: session)
    let firstSpatialFrame = firstFrame.spatialProgress
    check(session.spatialGuidanceRequested && firstSpatialFrame?.visible == true && firstSpatialFrame?.state == "preparing",
          "the bilateral check hands off directly to the left-hand spatial guide")
    check(firstFrame.guidanceBall == confirmation.guidanceBall, "the ball stays in place when left-hand guidance begins")
    try exportPanel("preparing", firstFrame)
    session.toggleUserPause()
    try exportPanel("paused", ReachVisualizationState.shared.frame(session: session))
    session.toggleUserPause()
    let sharedFrame = session.frameID
    let leftPresentation = session.presentationAttemptID
    let center = ReachContinuousSweep.start
    check(center.x == 0 && center.y < 0 && center.z < 0 &&
          ReachContinuousSweep.position(progress: 1, hand: .right) == center &&
          ReachContinuousSweep.position(progress: 1, hand: .left) == center,
          "both hands start and end at the same low center")
    let mirrored = (0...240).allSatisfy { step in
      let right = ReachContinuousSweep.position(progress: Double(step)/240, hand: .right)
      let left = ReachContinuousSweep.position(progress: Double(step)/240, hand: .left)
      return right.x >= 0 && left.x == -right.x && left.y == right.y && left.z == right.z && right.z < 0
    }
    check(mirrored, "each sweep stays forward and on its own side")
    let peak = (0...1000).map { ReachContinuousSweep.position(progress: Double($0)/1000, hand: .right).y }.max()!
    check(abs(peak - center.y - 1) < 0.001, "the guide rises 100 cm from its start on both sides")
    let previousOutside = SIMD3<Float>(0.66, -0.26, -0.34)
    let outside = ReachContinuousSweep.position(progress: ReachContinuousSweep.returnStart / ReachContinuousSweep.duration, hand: .right)
    let outwardRotation = atan2(outside.x, -outside.z) - atan2(previousOutside.x, -previousOutside.z)
    check(abs(outwardRotation * 180 / .pi - 5) < 0.02 && abs(outside.y - previousOutside.y) < 0.0001 &&
          abs(hypot(outside.x, outside.z) - hypot(previousOutside.x, previousOutside.z)) < 0.0001,
          "outer turn gains five degrees without changing height or radius")
    func tick(_ palm: SIMD3<Float>?) {
      now += 1.0/30
      session.tick(now: now, dt: 1.0/30, palm: palm, device: head, environment: .demoClear,
                   trackingState: palm == nil ? HandTrackingState(handTracked: false) : state, sourceTime: now)
    }
    for hand in AffectedHand.allCases {
      let home = session.worldPosition(center)
      check(session.spatialGuidanceRequested && session.ballPosition == home && session.hand == hand,
            "each hand appears at low center in the same open space")
      let preparingFrame = ReachVisualizationState.shared.frame(session: session)
      let preparing = preparingFrame.spatialProgress
      let preview = preparingFrame.pathPreview
      let followsBallPath = preview.count > 2 && preview.enumerated().allSatisfy { index, point in
        let progress = Double(index) / Double(preview.count - 1)
        return point == ReachDisplayPoint(session.worldPosition(ReachContinuousSweep.position(progress: progress, hand: hand)))
      }
      check(followsBallPath && preview.first == preparingFrame.guidanceBall && preview.last == preview.first && !preparingFrame.showTrail,
            "the stationary ball previews the current hand's exact closed path without an observed trail")
      check(ReachVisualizationState.shared.frame(session: session, includeSpatialProgress: false).pathPreview.isEmpty,
            "a hidden spatial instruction also hides the path preview")
      let handInstruction = hand == .left ? "공을 향해 왼손을 뻗으세요." : "공을 향해 오른손을 뻗으세요."
      check(preparing?.instruction == handInstruction && preparing?.narration == handInstruction &&
            preparing?.narrationClip == (hand == .left ? .leftHand : .rightHand) && preparing?.showsPanelCheck == false,
            "screen and voice name the current hand before recognition")
      for _ in 0..<60 { tick(home) }
      check(session.phase == .calibrating && session.movementStartWorld == nil && session.rawObservations.isEmpty,
            "two seconds of a valid hand before the cue ends cannot fix or record the start")
      completedPreparationAttempt = session.presentationAttemptID
      tick(home)
      for _ in 0..<30 { tick(home) }
      check(session.movementStartWorld == nil, "the sample on the acknowledgement tick does not count toward the new second")
      tick(nil)
      for _ in 0..<30 { tick(home) }
      check(session.movementStartWorld == nil, "loss of hand tracking restarts the full second")
      for _ in 0..<100 where !session.showsStartRecognitionCheck { tick(home) }
      let ready = ReachVisualizationState.shared.frame(session: session).spatialProgress
      check(ready?.state == "startRecognized" && ready?.showsPanelCheck == true && ready?.panelFill == 0 && ready?.narration.isEmpty == true &&
            ready?.feedbackKind == "recognition" && ready?.feedbackID.isEmpty == false,
            "holding for a full second displays the check with the recognition sound before movement")
      for _ in 0..<60 { tick(home) }
      let announcingFrame = ReachVisualizationState.shared.frame(session: session)
      let announcing = announcingFrame.spatialProgress
      check(announcingFrame.pathPreview == preview, "the arrows stay visible during the movement cue")
      check(announcing?.state == "movementInstruction" && announcing?.instruction == ReachGuidanceCopy.moveWithinComfort &&
            announcing?.narration == ReachGuidanceCopy.moveWithinComfort && announcing?.narrationClip == .movement && announcing?.panelFill == 0 &&
            session.ballPosition == home && session.rawObservations.isEmpty,
            "the comfort cue plays while the ball stays at its start and recording is idle")
      completedMovementAttempt = session.presentationAttemptID
      tick(home)
      check(session.phase == .measuring, "the finished comfort cue releases the guide and recording")
      check(ReachVisualizationState.shared.frame(session: session).pathPreview == preview, "the arrows stay visible when the ball departs")
      for _ in 0..<35 { tick(home) }
      let movingFrame = ReachVisualizationState.shared.frame(session: session)
      let moving = movingFrame.spatialProgress
      check(movingFrame.pathPreview == preview && movingFrame.showTrail && !movingFrame.trail.isEmpty,
            "the guide arrows and the observed hand trail coexist during measurement")
      check(moving?.instruction == ReachGuidanceCopy.moveWithinComfort && moving?.narration.isEmpty == true && moving?.narrationClip == nil &&
            moving?.showsPanelCheck == false && (moving?.panelFill ?? 0) > 0,
            "the guide moves and fills the panel while the comfort instruction remains visible")
      check(!session.showsMovementCompletionCheck, "stationary hand cannot complete a sweep")
      if hand == .left {
        try exportPanel("measuring", movingFrame)
      }
      for _ in 0..<360 where !session.isGuidingReturn { tick(home) }
      check(session.isGuidingReturn && session.ballGuidance.state != .finished &&
            ReachVisualizationState.shared.frame(session: session).pathPreview == preview,
            "the arrows stay visible while the ball is returning")
      for _ in 0..<360 where session.ballGuidance.state != .finished { tick(home) }
      let guideFinished = ReachVisualizationState.shared.frame(session: session)
      check(session.phase == .measuring && guideFinished.guidanceState == "finished" && guideFinished.pathPreview.isEmpty && guideFinished.showTrail,
            "the arrows disappear when the ball guide ends, while hand tracking can continue")
      for _ in 0..<500 where !session.showsReturnReminder { tick(home) }
      let returning = ReachVisualizationState.shared.frame(session: session).spatialProgress
      check(returning?.narrationClip == .returnToStart && returning?.narration == ReachGuidanceCopy.returnReminder,
            "the start-position recording is selected only when the return reminder is due")
      do {
        let originalAttempt = session.presentationAttemptID
        let recordID = measurement.record?.attemptID
        let otherArm = measurement.record?.arms.first(where: { $0.hand != hand })
        let completedSaves = measurement.movementSaveRequestCount
        tick(home + SIMD3<Float>(hand.sign * 0.02, 0, 0))
        tick(nil)
        if hand == .left { try exportPanel("lost", ReachVisualizationState.shared.frame(session: session)) }
        tick(home + SIMD3<Float>(hand.sign * 0.04, 0, 0))
        let recovered = ReachVisualizationState.shared.frame(session: session)
        check(session.phase == .measuring && session.presentationAttemptID == originalAttempt &&
              recovered.showTrail && Set(recovered.trailSegments).count == 1,
              "a short loss that still draws one continuous stroke can recover")
        if hand == .left {
          let jump = home + SIMD3<Float>(-0.20, 0, 0)
          tick(jump)
          tick(jump)
        } else {
          for _ in 0..<16 { tick(nil) }
        }
        let retry = ReachVisualizationState.shared.frame(session: session)
        check(retry.spatialProgress?.state == "sweepRetry" && retry.spatialProgress?.handLabel == hand.title &&
              retry.spatialProgress?.instruction == ReachGuidanceCopy.sweepRetry &&
              retry.spatialProgress?.narration == ReachGuidanceCopy.sweepRetry && retry.spatialProgress?.narrationClip == .retry &&
              retry.spatialProgress?.feedbackKind == "sweepRetry" &&
              retry.hasGuidanceBall && retry.pathPreview.isEmpty && !retry.showTrail && session.ballPosition == home,
              "an unbridgeable jump or loss clears the broken trail and shows the current hand's retry panel")
        let preservedArm = measurement.record?.arms.first(where: { $0.hand != hand })
        let sameOtherArm = try ReachWorkspaceIO.encoder().encode(otherArm) == ReachWorkspaceIO.encoder().encode(preservedArm)
        check(session.presentationAttemptID != originalAttempt && session.frameID == sharedFrame && measurement.record?.attemptID == recordID &&
              sameOtherArm &&
              measurement.movementSaveRequestCount == completedSaves && session.rawObservations.isEmpty,
              "retry takes a new capture in the same record and preserves the other arm")
        for _ in 0..<50 { tick(home) }
        check(session.isAnnouncingSweepRetry && session.movementStartWorld == nil, "retry waits until its announcement has been spoken")
        completedRetryAttempt = session.presentationAttemptID
        tick(home)
        check(!session.isAnnouncingSweepRetry && session.phase == .calibrating, "retry returns to the same hand's placement cue")
        check(ReachVisualizationState.shared.frame(session: session).pathPreview == preview,
              "the same hand's path reappears when retry returns to preparation")
        completedPreparationAttempt = session.presentationAttemptID
        for _ in 0..<65 { tick(home) }
        check(session.isAnnouncingMovement && session.rawObservations.isEmpty, "the retry goes through a fresh hold, check, and movement cue")
        completedMovementAttempt = session.presentationAttemptID
        tick(home)
        check(session.phase == .measuring, "the new observation starts after its movement cue")
      }
      for frame in 1...380 where !session.showsMovementCompletionCheck {
        let progress = min(1, Double(frame)/300)
        let point = ReachContinuousSweep.position(progress: progress, hand: hand)
        let measured = hand == .left ? center + (point - center) * SIMD3<Float>(0.83, 0.83, 1) : point
        tick(session.worldPosition(measured))
      }
      check(session.showsMovementCompletionCheck, "one real return finishes the arm")
      let finished = ReachVisualizationState.shared.frame(session: session)
      check(finished.spatialProgress?.panelFill == 1 && finished.spatialProgress?.showsPanelCheck == true && finished.pathPreview.isEmpty,
            "a confirmed return publishes completion without a path preview")
      check(finished.spatialProgress?.hideInstructionPanel == (hand == .right) &&
            finished.spatialProgress?.feedbackKind == "movementCompleted",
            "only the last arm hides its completion panel, while each arm keeps its completion tone")
      for _ in 0..<40 where session.phase != .completed { tick(home) }
      check(session.report?.routes.map(\.route) == [.continuousSweep], "per-arm report contains only one motion")
      let advances = try await measurement.completeArmOrSession().get()
      check(advances == (hand == .left), "only the left arm automatically transitions")
      if hand == .left {
        check(session.hand == .right && session.frameID == sharedFrame && session.presentationAttemptID != leftPresentation,
              "right hand uses the same frame but restarts guidance and narration")
        try await measurement.flush().get()
        let folder = database.appendingPathComponent(measurement.record!.attemptID)
        let checkpoint = try await store.loadSnapshot(folder)
        check(checkpoint.mode == .checkpoint && checkpoint.raw.affectedSide == nil,
              "the left-arm checkpoint has no provisional side before the right arm finishes")
        check(measurement.completedBilateralResult == nil, "a single saved arm cannot start the windowless handoff")
      }
    }
    guard let raw = measurement.record, let result = measurement.result else { preconditionFailure("missing bilateral result") }
    try exportPanel("completed", ReachVisualizationState.shared.frame(session: session))
    check(raw.requiredArmsCompleted && result.schemaVersion == 4 && measurement.movementSaveRequestCount == 2,
          "two arm completions commit one bilateral result")
    check(measurement.completedBilateralResult?.attemptID == raw.attemptID,
          "the committed live result is eligible for the windowless handoff")
    let viewing = ReachMeasurementCoordinator(session: ReachSession(), store: store)
    await viewing.load(database.appendingPathComponent(raw.attemptID))
    check(viewing.isViewingSavedRecord && viewing.result?.attemptID == raw.attemptID && viewing.completedBilateralResult == nil,
          "opening the same record from history cannot schedule the live handoff")
    check(raw.affectedSide == .left && result.affectedSide == .left,
          "final save publishes the computed side to the live raw record and workspace together")
    let paths = ReachPalmPathResult(record: raw, result: result)
    check(paths?.isBilateral == true && paths?.paths.count == 2 &&
          paths?.paths.allSatisfy { $0.points.count > 50 && $0.points.count == $0.strokes.count } == true &&
          result.arms.allSatisfy { ($0.workspace?.points.count ?? 0) > 50 },
          "each hand keeps its own observed strokes")
    for (index, hand) in AffectedHand.allCases.enumerated() {
      guard let path = paths?.paths[index], let arm = raw.arms.first(where: { $0.hand == hand }),
            let landmark = arm.report?.movementStartLandmark,
            let start = path.firstMark, let peak = path.secondMark else { preconditionFailure("missing hand height") }
      let acceptedIDs = Set(result.arm(hand)?.workspace?.points.map(\.observationID) ?? [])
      let directRows = arm.observations.filter {
        acceptedIDs.contains($0.id) && $0.isObservedPalmPoint && $0.tracking.directGuidanceLandmark == landmark
      }
      let expectedStart = directRows.first?.boundaryContext?.startPosition
      let expectedPeak = directRows.compactMap(\.position).map(\.y).max()
      check(path.hasDimension && start == expectedStart && peak.y == expectedPeak &&
            path.centimeters == Int(((peak.y - start.y) * 100).rounded()),
            "display height is the accepted same-landmark rise for \(hand)")
    }
    let snapshot = try await store.loadSnapshot(database.appendingPathComponent(raw.attemptID))
    check(snapshot.commitVerified && snapshot.raw.arms.allSatisfy { arm in
      arm.observations.allSatisfy { $0.hand == arm.hand && $0.route == .continuousSweep && $0.frameID == sharedFrame }
    }, "committed v4 snapshot retains pose-frame provenance and hand isolation")
    guard let saved = snapshot.result, let comparison = saved.sweepComparison else { preconditionFailure("missing directional comparison") }
    check(comparison.landmark == .trackedPalmCenter && snapshot.raw.arms.allSatisfy { $0.report?.movementStartLandmark == .trackedPalmCenter },
          "the held start and comparison landmark both round-trip in the saved pair")
    func withReach(_ leftUp: Float, _ leftOut: Float, _ rightUp: Float, _ rightOut: Float) -> ReachWorkspaceResult {
      var result = saved
      result.sweepComparison = ReachSweepComparison(guideRevision: comparison.guideRevision,
                                                    left: .init(upwardsMeters: leftUp, outwardsMeters: leftOut),
                                                    right: .init(upwardsMeters: rightUp, outwardsMeters: rightOut), landmark: comparison.landmark)
      result.affectedSide = result.automaticAffectedHand.map(ReachAffectedSide.init)
      return result
    }
    func loadGameBoundary(_ result: ReachWorkspaceResult) throws -> Int32 {
      guard let frame = result.frame, let selection = result.gameSelection() else { preconditionFailure("missing game selection") }
      try MeasuredClimbInput.select(hand: selection.arm.hand.rawValue, frameID: frame.id, boundary: selection.amplification)
      let loadStatus = rcReachAmpLoadSelected(selection.arm.hand == .left ? 0 : 1)
      check(loadStatus == (selection.amplification == nil ? 0 : 1), "the game receives exactly the selected boundary")
      return rcReachAmpModelHand()
    }
    check(try loadGameBoundary(saved) == 0, "completed bilateral data installs the left boundary")
    check(try loadGameBoundary(withReach(0.75, 0.42, 0.82, 0.41)) == 0,
          "an exact seven-centimeter upward deficit by itself installs the left boundary")
    check(try loadGameBoundary(withReach(0.78, 0.45, 0.80, 0.40)) == 1,
          "an exact five-centimeter outward deficit by itself installs the right boundary")
    // #280: the side is always chosen automatically; small or conflicting differences no longer
    // leave the game without an amplified arm.
    check(try loadGameBoundary(withReach(0.72, 0.45, 0.82, 0.40)) == 0,
          "conflicting qualifying directions pick the arm with the larger scaled deficit (left)")
    check(try loadGameBoundary(withReach(0.82, 0.40, 0.72, 0.45)) == 1,
          "conflicting qualifying directions pick the arm with the larger scaled deficit (right)")
    check(try loadGameBoundary(withReach(0.75, 0.40, 0.819, 0.449)) == 0,
          "differences below both cutoffs still pick the shorter arm (left)")
    check(try loadGameBoundary(withReach(0.80, 0.43, 0.78, 0.42)) == 1,
          "differences below both cutoffs still pick the shorter arm (right)")
    let tied = withReach(0.80, 0.42, 0.80, 0.42)
    check(tied.sweepComparison?.assumedAffectedHand == nil && tied.automaticAffectedHand == .left &&
          ReachSweepComparison.shorterBoundaryHand(left: tied.arm(.left)!.boundaryModel!, right: tied.arm(.right)!.boundaryModel!) == .left,
          "an exact sweep tie falls back to the boundary models (the narrower left sweep)")
    check(try loadGameBoundary(tied) == 0, "a sweep tie still installs the boundary of the arm the models choose")
    // #280: equal arms are a tie every time. Before, rounding noise (and, for the boundary models,
    // the dictionary order of a given app launch) picked left, right or no arm for the same record.
    check(withReach(0.73, 0.45, 0.80, 0.40).sweepComparison?.assumedAffectedHand == nil,
          "conflicting deficits that cancel out are a tie, not a pick by rounding")
    check(withReach(0.80, 0.42, 0.8005, 0.42).sweepComparison?.assumedAffectedHand == nil,
          "a sweep difference under 1 mm is a tie")
    check(withReach(0.80, 0.42, 0.803, 0.42).sweepComparison?.assumedAffectedHand == .left,
          "a sweep difference of 3 mm still picks the shorter arm")
    guard let rightModel = saved.arm(.right)?.boundaryModel else { preconditionFailure("missing right boundary") }
    let halfTurn = Int((180 / rightModel.parameters.binDegrees).rounded())
    /// The right model mirrored onto the left arm. Each observed radius moves to the next observed
    /// direction (same total, different radius per direction), then shifts by `shift` metres.
    func mirroredLeft(shift: Float, reversed: Bool = false) -> ReachBoundaryModel {
      var model = rightModel
      model.hand = "left"
      let observed = model.bins.indices.filter { model.bins[$0].status == "observed" }
      let radii = observed.map { model.bins[$0].radius }
      for (n, index) in observed.enumerated() {
        var azimuth = -model.bins[index].azimuthIndex
        if azimuth >= halfTurn { azimuth -= 2 * halfTurn }
        model.bins[index].azimuthIndex = azimuth
        model.bins[index].radius = radii[(n + 1) % radii.count] + shift
      }
      if reversed { model.bins.reverse() }
      return model
    }
    check(Set(rightModel.bins.filter { $0.status == "observed" }.map(\.radius)).count > 1,
          "boundary tie setup: the observed radii differ between directions")
    check(ReachSweepComparison.shorterBoundaryHand(left: mirroredLeft(shift: 0), right: rightModel) == nil &&
          ReachSweepComparison.shorterBoundaryHand(left: mirroredLeft(shift: 0, reversed: true), right: rightModel) == nil,
          "equal boundary totals are a tie in any bin order")
    check(ReachSweepComparison.shorterBoundaryHand(left: mirroredLeft(shift: -0.0005), right: rightModel) == nil,
          "a boundary difference under 1 mm per direction is a tie")
    check(ReachSweepComparison.shorterBoundaryHand(left: mirroredLeft(shift: -0.002), right: rightModel) == .left &&
          ReachSweepComparison.shorterBoundaryHand(left: mirroredLeft(shift: 0.002), right: rightModel) == .right,
          "a boundary difference of 2 mm per direction picks the shorter arm")
    var missingBoundary = saved
    missingBoundary.arms[missingBoundary.arms.firstIndex(where: { $0.hand == .left })!].boundaryModel = nil
    let installedWithoutCandidateBoundary = try loadGameBoundary(missingBoundary)
    check(missingBoundary.gameSelection()?.arm.hand == .right && installedWithoutCandidateBoundary == -1,
          "a missing candidate boundary uses the other arm for placement only")
    var oldSnapshot = saved
    oldSnapshot.sweepComparison = ReachSweepComparison(guideRevision: "bilateral-continuous-outward-5deg-v1",
                                                       left: comparison.left, right: comparison.right, landmark: comparison.landmark)
    let previousGeometry = try ReachWorkspaceIO.decodeResult(ReachWorkspaceIO.encoder().encode(oldSnapshot))
    check(previousGeometry.sweepComparison?.assumedAffectedHand == nil && previousGeometry.automaticAffectedHand == nil &&
          previousGeometry.gameSelection()?.amplification == nil,
          "an incompatible guide cannot use the boundary tie-breaker")
    oldSnapshot.sweepComparison = nil
    check(oldSnapshot.automaticAffectedHand == nil && oldSnapshot.gameSelection()?.amplification == nil,
          "missing sweep evidence keeps both hands at one-to-one")
    var fewShared = tied
    for index in fewShared.arms.indices {
      guard var model = fewShared.arms[index].boundaryModel else { continue }
      // Keep only upward bins on the left and only downward bins on the right: no shared direction.
      model.bins = model.bins.filter { fewShared.arms[index].hand == .left ? $0.elevationIndex > 0 : $0.elevationIndex < 0 }
      fewShared.arms[index].boundaryModel = model
    }
    check(fewShared.automaticAffectedHand == nil && fewShared.gameSelection()?.amplification == nil,
          "a comparable tie without shared boundary directions keeps both hands at one-to-one")
    let playable = try await store.playableMeasurements()
    check(playable.count == 1 && playable[0].isBilateral, "bilateral result is available to the saved game flow")

    // App Store reuse checks use the completed v4 bilateral attempt above.
    // Keep this store isolated from the game-boundary comparison fixtures below.
    let historyRoot = database.deletingLastPathComponent().appendingPathComponent("history")
    let history = ReachWorkspaceStore(root: historyRoot)
    let emptyHistory = try await history.playableMeasurements()
    check(emptyHistory.isEmpty, "a new installation has no playable measurement")
    var insufficient = raw
    insufficient.attemptID = UUID().uuidString
    for index in insufficient.arms.indices { insufficient.arms[index].observations = [] }
    try await history.save(insufficient, mode: .final)
    let insufficientHistory = try await history.playableMeasurements()
    check(insufficientHistory.isEmpty, "completed records without usable boundaries cannot launch")
    try await history.deleteMeasurement(historyRoot.appendingPathComponent(insufficient.attemptID))
    let playableRaw = raw
    try await history.save(playableRaw, mode: .final)
    let entries = try await history.playableMeasurements()
    check(entries.count == 1 && entries[0].id == raw.attemptID && entries[0].isBilateral,
          "a completed bilateral measurement becomes the menu's saved result")
    let loadedPlayable = try await history.loadPlayableMeasurement(entries[0].folder)
    check(loadedPlayable.attemptID == raw.attemptID, "the selected bilateral result loads for play")
    var synthetic = playableRaw
    synthetic.attemptID = UUID().uuidString
    synthetic.isSynthetic = true
    try await history.save(synthetic, mode: .final)
    var checkpoint = raw
    checkpoint.attemptID = UUID().uuidString
    checkpoint.workflowStatus = "interrupted"
    let unfinishedHand = checkpoint.arms.firstIndex { $0.hand == .right }!
    checkpoint.arms[unfinishedHand].workflowStatus = "notStarted"
    checkpoint.arms[unfinishedHand].observations = []
    checkpoint.arms[unfinishedHand].events = []
    checkpoint.arms[unfinishedHand].report = nil
    try await history.save(checkpoint, mode: .checkpoint)
    let filtered = try await history.playableMeasurements()
    precondition(filtered.count == 1)

    // Repeated games use the newest valid result, including after relaunch.
    // A newer interrupted or synthetic attempt must not replace it.
    let baseDate = ISO8601DateFormatter().date(from: playableRaw.createdAt)!
    var newer = playableRaw
    newer.attemptID = UUID().uuidString
    newer.createdAt = ISO8601DateFormatter().string(from: baseDate.addingTimeInterval(60))
    try await history.save(newer, mode: .final)
    checkpoint.createdAt = ISO8601DateFormatter().string(from: baseDate.addingTimeInterval(120))
    synthetic.createdAt = checkpoint.createdAt
    try await history.save(checkpoint, mode: .checkpoint)
    try await history.save(synthetic, mode: .final)
    let reopened = ReachWorkspaceStore(root: historyRoot)
    let latestEntries = try await reopened.playableMeasurements()
    precondition(latestEntries.map(\.id) == [newer.attemptID, playableRaw.attemptID])
    for _ in 0..<2 {
        let reused = try await reopened.loadPlayableMeasurement(latestEntries[0].folder)
        precondition(reused.attemptID == newer.attemptID)
    }
    try await history.deleteMeasurement(latestEntries[0].folder)
    let fallback = try await history.playableMeasurements()
    precondition(fallback.first?.id == playableRaw.attemptID)
    do {
        try await history.deleteMeasurement(database)
        preconditionFailure("Deleting outside the history root must fail")
    } catch {}
    try await history.deleteMeasurement(entries[0].folder)
    let afterDelete = try await history.playableMeasurements()
    precondition(afterDelete.isEmpty)
    do {
        _ = try await history.loadPlayableMeasurement(entries[0].folder)
        preconditionFailure("Deleted records must not launch from cached selection")
    } catch {}

    // Bulk deletion is limited to the confirmed visible attempts. Hidden
    // checkpoints/demo records and later arrivals must survive.
    try await history.save(playableRaw, mode: .final)
    var another = playableRaw
    another.attemptID = UUID().uuidString
    try await history.save(another, mode: .final)
    let confirmed = try await history.playableMeasurements()
    precondition(confirmed.count == 2)
    var later = playableRaw
    later.attemptID = UUID().uuidString
    try await history.save(later, mode: .final)
    let bulk = await history.deleteMeasurements(confirmed.map(\.folder))
    precondition(bulk.failedCount == 0 && bulk.deletedIDs == Set(confirmed.map(\.id)))
    let survivors = try await history.playableMeasurements()
    precondition(survivors.count == 1 && survivors[0].id == later.attemptID)
    let remainingEntries = try await history.listEntries()
    precondition(Set(remainingEntries.map { $0.folder.lastPathComponent }) == [synthetic.attemptID, checkpoint.attemptID, later.attemptID])
    for entry in confirmed {
        precondition(!FileManager.default.fileExists(atPath: entry.folder.path), "All revisions of deleted attempts must be removed")
    }
    let partial = await history.deleteMeasurements([survivors[0].folder, database])
    precondition(partial.failedCount == 1 && partial.deletedIDs == [later.attemptID])
    precondition(FileManager.default.fileExists(atPath: database.path), "Out-of-root deletion must be rejected")
    let nowEmpty = try await history.playableMeasurements()
    precondition(nowEmpty.isEmpty)

    print("PASS latest bilateral result survives relaunch, repeated play, incomplete/synthetic attempts and targeted deletion")

    func markWrist(_ observation: inout ReachRawObservation) {
      observation.jointMethod = "wrist"
      observation.tracking.positionSource = "wrist"
      observation.tracking.trackedKnuckleCount = 0
      observation.tracking.middleFingerKnuckleTracked = false
    }
    var wristRecord = raw
    for arm in wristRecord.arms.indices {
      wristRecord.arms[arm].report?.movementStartLandmark = .wrist
      for row in wristRecord.arms[arm].observations.indices where wristRecord.arms[arm].observations[row].isObservedPalmPoint {
        markWrist(&wristRecord.arms[arm].observations[row])
      }
    }
    let wrists = try ReachWorkspaceBuilder.build(wristRecord)
    check(wrists.sweepComparison?.landmark == .wrist && wrists.affectedSide == .left,
          "both arms can qualify when both starts and all direct coordinates are wrists")

    let rightArm = raw.arms.firstIndex { $0.hand == .right }!
    var mixedArms = raw
    mixedArms.arms[rightArm] = wristRecord.arms[rightArm]
    mixedArms.attemptID = UUID().uuidString
    let mixedReceipt = try await store.save(mixedArms, mode: .final)
    let mixedAttempt = database.appendingPathComponent(mixedArms.attemptID)
    let mixed = try await store.loadSnapshot(mixedAttempt)
    check(mixed.raw.affectedSide == nil && mixed.result?.sweepComparison == nil && mixed.result?.gameSelection()?.amplification == nil &&
          mixed.result?.arms.allSatisfy { $0.workspace?.points.isEmpty == false } == true,
          "a palm arm and a wrist arm both save their workspaces without producing an amplification candidate")
    guard let mixedResult = mixed.result else { preconditionFailure("missing saved mixed-landmark workspace") }
    check(try loadGameBoundary(mixedResult) == -1, "the game uses one-to-one tracking for a saved mixed-landmark measurement")
    let mixedFolder = mixedAttempt.appendingPathComponent(mixedReceipt.revision)
    for file in ["raw.json", "workspace.json"] {
      let data = try Data(contentsOf: mixedFolder.appendingPathComponent(file))
      let json = try JSONSerialization.jsonObject(with: data) as! [String: Any]
      check(json["affectedSide"] is NSNull, "the mixed-landmark record persists explicit null in \(file)")
    }

    var switched = raw
    let points = switched.arms[rightArm].observations
    let peakRow = points.indices.filter { points[$0].isObservedPalmPoint }.max {
      points[$0].position!.y < points[$1].position!.y
    }!
    markWrist(&switched.arms[rightArm].observations[peakRow])
    check(try ReachWorkspaceBuilder.build(switched).sweepComparison == nil,
          "switching from palm at the start to a wrist near the peak blocks comparison")
    // Replay the same palm trajectory as a rotating wrist. The start offset
    // deliberately differs from later offsets, so adding a constant cannot pass.
    func wristReplay(_ input: ReachRawRecord, hand: AffectedHand, source: ReachPalmCorrection.Source) -> ReachRawRecord {
      var replay = input
      replay.attemptID = UUID().uuidString
      let index = replay.arms.firstIndex { $0.hand == hand }!
      let length: Float = source == .defaultLength ? 0.04 : 0.065
      let startOffset = SIMD3<Float>(0, 0, -length)
      replay.arms[index].report?.movementStartLandmark = .wrist
      replay.arms[index].report?.startPalmCorrection = .init(offset: Position3D(startOffset), source: source)
      for i in replay.arms[index].observations.indices {
        var row = replay.arms[index].observations[i]
        guard row.isObservedPalmPoint, let palm = row.position, let start = row.boundaryContext?.startPosition else { continue }
        let angle = Float(i) * 0.012
        let offset = length * SIMD3<Float>(sin(angle) * hand.sign, cos(angle), 0)
        markWrist(&row)
        row.palmCorrection = .init(offset: Position3D(offset), source: source)
        row.position = Position3D(palm.vector - offset)
        row.boundaryContext?.startPosition = Position3D(start.vector - startOffset)
        replay.arms[index].observations[i] = row
      }
      return replay
    }
    for hand in AffectedHand.allCases {
      let source: ReachPalmCorrection.Source = hand == .left ? .measured : .defaultLength
      let replay = wristReplay(raw, hand: hand, source: source)
      _ = try await store.save(replay, mode: .final)
      let loaded = try await store.loadSnapshot(database.appendingPathComponent(replay.attemptID))
      guard let normalized = loaded.result, let values = normalized.sweepComparison else {
        preconditionFailure("correctable mixed measurements must survive reload")
      }
      let actual = hand == .left ? values.left : values.right
      let expected = hand == .left ? comparison.left : comparison.right
      check(abs(actual.upwardsMeters - expected.upwardsMeters) < 0.00001 &&
            abs(actual.outwardsMeters - expected.outwardsMeters) < 0.00001 &&
            values.landmark == .trackedPalmCenter && normalized.arm(hand)?.boundaryUsesPalmCorrections == true,
            "rotating wrist on the "+hand.rawValue+" reproduces both palm distances")
      let gameHand = try loadGameBoundary(normalized)
      check(loaded.raw.affectedSide == .left && normalized.affectedSide == .left && gameHand == 0,
            "saved and reloaded "+hand.rawValue+" wrist selects the same game hand")
      let storedArm = loaded.raw.arms.first { $0.hand == hand }!
      check(storedArm.report?.movementStartLandmark == .wrist && storedArm.report?.startPalmCorrection?.source == source &&
            storedArm.observations.contains { $0.jointMethod == "wrist" && $0.palmCorrection?.source == source },
            "raw wrist positions and correction source survive reload")
      var noStart = replay
      let index = noStart.arms.firstIndex { $0.hand == hand }!
      noStart.arms[index].report?.startPalmCorrection = nil
      check(try ReachWorkspaceBuilder.build(noStart).sweepComparison == nil, "missing wrist orientation at the held start keeps 1:1")
    }
    // Keep the same registered start on both palms, with a different landmark at one peak.
    let offset = SIMD3<Float>(0, 0.04, 0)
    switched.arms[rightArm].observations[peakRow].palmCorrection = .init(offset: Position3D(offset), source: .defaultLength)
    switched.arms[rightArm].observations[peakRow].position = Position3D(points[peakRow].position!.vector - offset)
    let recoveredPeak = try ReachWorkspaceBuilder.build(switched)
    check(recoveredPeak.affectedSide == raw.affectedSide &&
          abs(recoveredPeak.sweepComparison!.right.upwardsMeters - comparison.right.upwardsMeters) < 0.00001,
          "a landmark switch near the peak is comparable when that frame has a correction")

    var unknownStart = raw
    unknownStart.arms[rightArm].report?.movementStartLandmark = nil
    check(try ReachWorkspaceBuilder.build(unknownStart).sweepComparison == nil,
          "a legacy arm without start-landmark evidence cannot be reclassified")

    // #280: a clear deficit (0.60) and a small but real one (0.82, about 1 cm) pick the shorter arm.
    // Equal arms (0.83, the left sweep's own scale) are a tie, and so is a result that cannot be
    // compared (synthetic): both store JSON null. Before, equal arms got whichever arm rounding chose.
    for (scale, side, isSynthetic) in [(Float(0.60), ReachAffectedSide.right as ReachAffectedSide?, false), (0.82, .right, false), (0.83, nil, false), (0.83, nil, true)] {
      var input = raw
      input.attemptID = UUID().uuidString
      input.isSynthetic = isSynthetic
      let rightIndex = input.arms.firstIndex { $0.hand == .right }!
      for row in input.arms[rightIndex].observations.indices {
        guard var position = input.arms[rightIndex].observations[row].position,
              let start = input.arms[rightIndex].observations[row].boundaryContext?.startPosition else { continue }
        position.x = start.x + (position.x - start.x) * scale
        position.y = start.y + (position.y - start.y) * scale
        input.arms[rightIndex].observations[row].position = position
      }
      if scale == 0.83 && !isSynthetic {
        let mixedTie = try ReachWorkspaceBuilder.build(wristReplay(input, hand: .right, source: .defaultLength))
        guard let values = mixedTie.sweepComparison, let left = mixedTie.arm(.left)?.boundaryModel,
              let right = mixedTie.arm(.right)?.boundaryModel else { preconditionFailure("missing normalized tie models") }
        check(values.assumedAffectedHand == nil && mixedTie.automaticAffectedHand == nil &&
              ReachSweepComparison.shorterBoundaryHand(left: left, right: right) == nil,
              "equal palm sweeps remain tied after wrist normalization and shared-direction comparison")
        // Change only forward reach: upward/outward distances stay tied, shared radii differ.
        var deeper = input
        for i in deeper.arms[rightIndex].observations.indices {
          guard let point = deeper.arms[rightIndex].observations[i].position,
                let start = deeper.arms[rightIndex].observations[i].boundaryContext?.startPosition else { continue }
          deeper.arms[rightIndex].observations[i].position?.z = start.z + (point.z - start.z) * 1.2
        }
        let expected = try ReachWorkspaceBuilder.build(deeper)
        let corrected = try ReachWorkspaceBuilder.build(wristReplay(deeper, hand: .right, source: .measured))
        check(corrected.sweepComparison?.assumedAffectedHand == nil && expected.affectedSide != nil &&
              corrected.affectedSide == expected.affectedSide,
              "normalized sweep tie selects the all-palm winner from common directional radii")
      }
      let receipt = try await store.save(input, mode: .final)
      let expectedSide = side
      check(receipt.result?.affectedSide == expectedSide,
            "the saved side follows the measured difference (scale \(scale), synthetic \(isSynthetic))")
      let attempt = database.appendingPathComponent(input.attemptID)
      let folder = attempt.appendingPathComponent(receipt.revision)
      let rawFile = folder.appendingPathComponent("raw.json")
      let resultFile = folder.appendingPathComponent("workspace.json")
      for file in [rawFile, resultFile] {
        let json = try JSONSerialization.jsonObject(with: Data(contentsOf: file)) as! [String: Any]
        check(expectedSide.map { json["affectedSide"] as? String == $0.rawValue } ?? (json["affectedSide"] is NSNull),
              "both persisted files contain the calculated side or explicit JSON null")
      }
      let loaded = try await store.loadSnapshot(attempt)
      check(loaded.raw.affectedSide == expectedSide && loaded.result?.affectedSide == expectedSide,
            "stored v4 side round-trips in the paired snapshot")
      if let expectedSide {
        // Simulate the old v4 format with a default left side in both signed files.
        var previousRaw = loaded.raw
        var previousResult = loaded.result!
        previousRaw.affectedSide = .left
        previousResult.affectedSide = .left
        let rawData = try ReachWorkspaceIO.encoder().encode(previousRaw)
        let resultData = try ReachWorkspaceIO.encoder().encode(previousResult)
        try rawData.write(to: rawFile)
        try resultData.write(to: resultFile)
        func hash(_ data: Data) -> String { SHA256.hash(data: data).map { String(format: "%02x", $0) }.joined() }
        try JSONSerialization.data(withJSONObject: ["schemaVersion": 1, "mode": "final", "rawSHA256": hash(rawData),
                                                     "workspaceSHA256": hash(resultData)])
          .write(to: folder.appendingPathComponent("state.json"))
        let old = try await store.loadSnapshot(attempt)
        check(old.commitVerified && old.raw.affectedSide == expectedSide && old.result?.affectedSide == expectedSide,
              "a default left value resolves from a saved comparison with known landmarks")
        previousRaw.arms[rightArm].report?.movementStartLandmark = nil
        previousResult.sweepComparison?.landmark = nil
        let legacyRaw = try ReachWorkspaceIO.encoder().encode(previousRaw)
        let legacyResult = try ReachWorkspaceIO.encoder().encode(previousResult)
        try legacyRaw.write(to: rawFile)
        try legacyResult.write(to: resultFile)
        try JSONSerialization.data(withJSONObject: ["schemaVersion": 1, "mode": "final", "rawSHA256": hash(legacyRaw),
                                                     "workspaceSHA256": hash(legacyResult)])
          .write(to: folder.appendingPathComponent("state.json"))
        let legacy = try await store.loadSnapshot(attempt)
        check(legacy.commitVerified && legacy.raw.affectedSide == nil && legacy.result?.affectedSide == nil &&
              legacy.result?.gameSelection() != nil && legacy.result?.gameSelection()?.amplification == nil,
              "older v4 results without landmark provenance still load for placement without using the saved side")
      } else if let export = ProcessInfo.processInfo.environment["REACH_BILATERAL_QA_EXPORT"] {
        let files = URL(fileURLWithPath: export)
        try FileManager.default.createDirectory(at: files, withIntermediateDirectories: true)
        try Data(contentsOf: rawFile).write(to: files.appendingPathComponent("undecided-raw.json"))
        try Data(contentsOf: resultFile).write(to: files.appendingPathComponent("undecided-workspace.json"))
      }
    }
    if let folder = ProcessInfo.processInfo.environment["REACH_BILATERAL_QA_EXPORT"] {
      let files = URL(fileURLWithPath: folder)
      try FileManager.default.createDirectory(at: files, withIntermediateDirectories: true)
      try ReachWorkspaceIO.encoder().encode(raw).write(to: files.appendingPathComponent("raw.json"))
      try ReachWorkspaceIO.encoder().encode(result).write(to: files.appendingPathComponent("workspace.json"))
    }
  }
  print("CHECK FLOW PASS:",checks)
 }
}
